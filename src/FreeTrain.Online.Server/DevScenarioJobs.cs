using System.Diagnostics;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Session;

namespace FreeTrain.Online.Server;

// State: idle, building, loading, completed, failed or cancelled. Complete is
// false for a city returned with its buildings still under construction; Cached
// is true once a cached save was found. Error is set only when failed:
// staleEpoch (the world changed during the build), saveFailed (another save
// transfer was running) or scenarioFailed.
public sealed record DevScenarioStatus(string State, string? Size, int? Seed, bool? Complete, bool Cached, double Progress, string? Error, double ElapsedSeconds);

// Developer scenarios (FreeTrainOnline:DevScenarios:Enabled; off by default).
// One Owner-started build at a time. The finished world is written as a save and
// loaded exactly like an uploaded one, so epoch checks, roles and the
// broadcast to connected players are the save path's own.
public sealed class DevScenarioJobs(NetworkSession session, DevScenarioCache cache, ILogger? logger = null)
{
    private readonly object gate = new();
    private readonly Stopwatch elapsed = new();
    private DevScenarioStatus status = new("idle", null, null, null, false, 0, null, 0);
    private CancellationTokenSource? cancellation;
    public Task Running { get; private set; } = Task.CompletedTask;

    public DevScenarioStatus Status
    { get { lock (gate) return status with { ElapsedSeconds = elapsed.Elapsed.TotalSeconds }; } }

    public DevScenarioStatus Start(string size, int seed, bool complete, long epoch, ParticipantContext participant)
    {
        if (!DevScenarios.Offers(size)) throw new ArgumentException("Unknown developer scenario.", nameof(size));
        if (participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
        lock (gate)
        {
            if (status.State is "building" or "loading") throw new InvalidOperationException("creationBusy");
            if (session.WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
            cancellation?.Dispose();
            var cancel = cancellation = new CancellationTokenSource();
            status = new("building", size, seed, complete, false, 0, null, 0);
            elapsed.Restart();
            Running = Task.Run(() => Run(size, seed, complete, epoch, participant, cancel.Token));
            return status;
        }
    }

    // Only a build can be cancelled; once loading has started the load completes.
    public DevScenarioStatus Cancel(ParticipantContext participant)
    {
        if (participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
        lock (gate) { if (status.State == "building") cancellation?.Cancel(); }
        return Status;
    }

    public void Stop() { lock (gate) cancellation?.Cancel(); }

    private async Task Run(string size, int seed, bool complete, long epoch, ParticipantContext participant, CancellationToken cancel)
    {
        try
        {
            logger?.LogInformation("Building developer scenario {Size} (seed {Seed}, complete {Complete}).", size, seed, complete);
            var (bytes, cached) = cache.Get(size, seed, complete, new Reporter(this), cancel);
            lock (gate)
            {
                cancel.ThrowIfCancellationRequested();
                status = status with { State = "loading", Progress = 1, Cached = cached };
            }
            await session.LoadSave(bytes, epoch, participant);
            Finish("completed", null);
            logger?.LogInformation("Loaded developer scenario {Size} after {Seconds:F1}s.", size, elapsed.Elapsed.TotalSeconds);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { Finish("cancelled", null); }
        catch (InvalidOperationException ex) when (ex.Message is "staleEpoch" or "saveFailed" or NetworkSession.WorldLoadingCode) { Finish("failed", ex.Message); }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Developer scenario {Size} failed.", size);
            Finish("failed", "scenarioFailed");
        }
    }

    private void Finish(string state, string? error)
    { lock (gate) { status = status with { State = state, Error = error }; elapsed.Stop(); } }

    private sealed class Reporter(DevScenarioJobs jobs) : IProgress<double>
    {
        public void Report(double value)
        { lock (jobs.gate) { if (jobs.status.State == "building") jobs.status = jobs.status with { Progress = value }; } }
    }
}

public static class DevScenarioEndpoints
{
    public const string EnabledKey = "FreeTrainOnline:DevScenarios:Enabled";

    public static void MapDevScenarios(this WebApplication app, NetworkSession session, Func<HttpContext, ParticipantContext?> identity)
    {
        var cache = app.Services.GetService<DevScenarioCache>() ?? DevScenarioCache.Create(
            app.Configuration.GetSection("FreeTrainOnline:DevScenarios").Get<DevScenarioOptions>() ?? new());
        var jobs = new DevScenarioJobs(session, cache, app.Services.GetService<ILogger<DevScenarioJobs>>());
        app.Lifetime.ApplicationStopping.Register(jobs.Stop);
        IResult Owner(HttpContext context, Func<ParticipantContext, IResult> action)
        {
            var participant = identity(context);
            if (participant == null) return Results.Unauthorized();
            if (participant.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            try { return action(participant); }
            catch (UnauthorizedAccessException) { return Results.StatusCode(403); }
            catch (ArgumentException) { return Results.BadRequest(new { code = "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message is "staleEpoch" ? "staleEpoch" : "creationBusy" }, statusCode: 409); }
        }
        app.MapGet("/api/dev/scenarios", (HttpContext context) => identity(context) == null ? Results.Unauthorized()
            : Results.Json(new { sizes = DevScenarios.Sizes, defaultSeed = DevScenarios.DefaultSeed, job = jobs.Status }, NetworkSession.Json));
        app.MapPost("/api/dev/scenarios/build", (HttpContext context) => Owner(context, participant =>
        {
            var query = context.Request.Query;
            if (!long.TryParse(query["expectedWorldEpoch"], out var epoch) || epoch < 0) throw new ArgumentException("epoch");
            int seed = DevScenarios.DefaultSeed; bool complete = true;
            if (query.ContainsKey("seed") && !int.TryParse(query["seed"], out seed)) throw new ArgumentException("seed");
            if (query.ContainsKey("complete") && !bool.TryParse(query["complete"], out complete)) throw new ArgumentException("complete");
            return Results.Json(jobs.Start(query["size"].ToString(), seed, complete, epoch, participant), NetworkSession.Json, statusCode: 202);
        }));
        app.MapPost("/api/dev/scenarios/cancel", (HttpContext context) => Owner(context,
            participant => Results.Json(jobs.Cancel(participant), NetworkSession.Json)));
    }
}
