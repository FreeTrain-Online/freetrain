using FreeTrain.Online.Persistence.Legacy;
using System.Security.Cryptography;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;

namespace FreeTrain.Online.Server;

/// <summary>A refused job request; the code goes to the client.</summary>
public sealed class ImportJobException(string code, int status, string? activeJobId = null) : Exception(code)
{
    public int Status => status;
    /// <summary>The job that is in the way, so an Owner whose page was reloaded can find or cancel it.</summary>
    public string? ActiveJobId => activeJobId;
}

/// <summary>The one legacy import a server holds at a time. Creating a job replaces an idle one; a job that is
/// uploading, converting or loading must finish or be cancelled first. From the conversion until the converted
/// map is confirmed or given up, the live city is stopped and out of memory (<see cref="WorldLoading"/>).</summary>
public sealed class ImportJobs(IImportStagingStore store, IImportJobRunner runner, LegacyImportOptions options, NetworkSession session,
    ILogger<ImportJobs> logger) : BackgroundService
{
    // A reload or a short network failure must not end the review.
    internal static readonly TimeSpan OwnerAbsence = TimeSpan.FromMinutes(1);

    /// <summary>The stopped city while the Owner reads a ready job's report.</summary>
    private sealed class Review(string jobId, WorldLoading world)
    {
        public string JobId => jobId;
        public WorldLoading World => world;
        public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;
        public DateTimeOffset OwnerSeen { get; set; } = DateTimeOffset.UtcNow;
    }
    private sealed class Activity(string jobId, bool cancellable)
    {
        public string JobId => jobId;
        public bool Cancellable => cancellable;
        public CancellationTokenSource Cancellation { get; } = new();
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // Serializes the decisions; the work itself runs outside it, marked by `active`.
    private readonly SemaphoreSlim gate = new(1);
    private volatile Activity? active;
    private volatile Review? review;
    private volatile bool stopping;

    public LegacyImportOptions Options => options;
    internal bool Working => active is not null;

    public async Task<ImportJobMeta> Create(string fileName, long sizeBytes, string locale, int maximumMapCells, LegacySubstitutionOptions? substitute = null)
    {
        if (sizeBytes > Math.Min(options.MaximumBytes, SaveCodec.MaximumBytes)) throw new ImportJobException("saveTooLarge", 413);
        await gate.WaitAsync();
        try
        {
            if (active is { } busy) throw new ImportJobException("queueFull", 409, busy.JobId);
            foreach (var previous in await store.List()) await store.Delete(previous);
            await EndReview();
            var now = DateTimeOffset.UtcNow;
            var meta = new ImportJobMeta(Guid.CreateVersion7().ToString("N"), fileName, sizeBytes, locale, options.MaximumBytes, maximumMapCells, now, now + options.Retention)
                { Substitute = substitute ?? LegacySubstitutionOptions.None };
            await store.Create(meta);
            return meta;
        }
        finally { gate.Release(); }
    }

    public async Task<(ImportJobMeta Meta, ImportJobStatus Status)?> Find(string jobId, CancellationToken cancellation = default) =>
        LocalImportStore.IsJobId(jobId) && await store.ReadMeta(jobId, cancellation) is { } meta && await store.ReadStatus(jobId, cancellation) is { } status
            ? (meta, status) : null;

    public Task<ImportJobResult?> Result(string jobId, CancellationToken cancellation = default) => store.ReadResult(jobId, cancellation);

    private async Task<(Activity, ImportJobMeta, ImportJobStatus)> Begin(string jobId, bool cancellable, params ImportJobState[] states)
    {
        await gate.WaitAsync();
        try
        {
            if (await Find(jobId) is not { } job) throw new ImportJobException("missingJob", 404);
            if (active is { } busy) throw new ImportJobException("queueFull", 409, busy.JobId);
            if (!states.Contains(job.Status.State)) throw new ImportJobException("invalidJobState", 409);
            return (active = new(jobId, cancellable), job.Meta, job.Status);
        }
        finally { gate.Release(); }
    }

    private void End(Activity activity)
    {
        active = null;
        activity.Finished.SetResult();
    }

    /// <summary>Receives the input. A failed or interrupted upload can be repeated.</summary>
    public async Task<string> Upload(string jobId, Func<ImportJobMeta, Stream> source, CancellationToken cancellation)
    {
        var (activity, meta, _) = await Begin(jobId, cancellable: true, ImportJobState.Created, ImportJobState.Uploaded);
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, activity.Cancellation.Token);
            await store.WriteStatus(jobId, new(ImportJobState.Created), linked.Token);
            var hash = await store.WriteInput(jobId, source(meta), meta.SizeBytes, linked.Token);
            await store.WriteStatus(jobId, new(ImportJobState.Uploaded, hash), linked.Token);
            return hash;
        }
        finally { End(activity); }
    }

    /// <summary>Queues the conversion and stops the live city.</summary>
    public async Task Start(string jobId, string? sha256, ParticipantContext? participant = null)
    {
        var (activity, _, status) = await Begin(jobId, cancellable: true, ImportJobState.Uploaded);
        WorldLoading? world = null;
        try
        {
            if (sha256 is not null && !string.Equals(sha256, status.SourceSha256, StringComparison.OrdinalIgnoreCase)) throw new ImportJobException("staleCandidate", 409);
            try { world = session.BeginLoading(session.WorldEpoch, participant, WorldLoading.Import); }
            catch (InvalidOperationException ex) { throw new ImportJobException(ex.Message, 409); }
            await store.WriteStatus(jobId, status with { State = ImportJobState.Queued });
        }
        catch
        {
            if (world != null) await session.EndLoading(world);
            End(activity);
            throw;
        }
        _ = Convert(activity, world);
    }

    private async Task Convert(Activity activity, WorldLoading world)
    {
        var jobId = activity.JobId;
        var ready = false;
        try
        {
            logger.LogInformation("Converting legacy import {JobId}.", jobId);
            var code = "importFailed";
            try
            {
                await session.Suspend(world);
                if (options.Runner == LegacyImportOptions.Subprocess) NetworkSession.ReturnMemory();
                await runner.Run(jobId, activity.Cancellation.Token);
            }
            catch (InsufficientMemoryException) { code = "importOutOfMemory"; }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Import job {JobId} failed.", jobId); }
            // A worker that was killed or ran out of memory could not say so itself.
            if (await store.ReadStatus(jobId) is { State: ImportJobState.Queued or ImportJobState.Running } unfinished)
                await store.WriteStatus(jobId, unfinished with { State = ImportJobState.Failed, ErrorCode = code });
            var state = (await store.ReadStatus(jobId))?.State;
            ready = state == ImportJobState.Ready;
            logger.LogInformation("Legacy import {JobId} ended: {State}.", jobId, state);
        }
        catch (OperationCanceledException) { logger.LogInformation("Legacy import {JobId} cancelled.", jobId); }
        catch (Exception ex) { logger.LogError(ex, "The state of import job {JobId} could not be written.", jobId); }
        finally
        {
            if (ready) review = new(jobId, world);
            // A stopping server starts again from the checkpoint; there is nobody to restore the city for.
            else if (!stopping) await EndLoading(world);
            End(activity);
        }
    }

    private async Task EndLoading(WorldLoading world)
    {
        try { await session.EndLoading(world); }
        catch (Exception ex) { logger.LogCritical(ex, "The stopped game could not continue."); }
    }

    // Under the gate.
    private async Task EndReview()
    {
        if (review is not { } ended) return;
        review = null;
        await EndLoading(ended.World);
    }

    /// <summary>Lets the city continue if nobody confirms the map in time. The job stays ready.</summary>
    internal async Task CheckReview(DateTimeOffset now)
    {
        if (review is null) return;
        await gate.WaitAsync();
        try
        {
            if (active is not null || review is not { } waiting) return;
            if (waiting.World.Participant is not { } owner || session.IsConnected(owner.ParticipantId)) waiting.OwnerSeen = now;
            if (now - waiting.Since < options.ReviewTime && now - waiting.OwnerSeen < OwnerAbsence) return;
            logger.LogInformation("Legacy import {JobId} was not confirmed in time; the game continues.", waiting.JobId);
            await EndReview();
        }
        finally { gate.Release(); }
    }

    /// <summary>Loads a ready job's save through <paramref name="load"/>, then deletes the job. If the load
    /// fails the job stays ready, and a city stopped for it stays stopped.</summary>
    public async Task<ImportJobResult> Confirm(string jobId, string? digest, string catalogHash, Func<byte[], WorldLoading?, Task> load)
    {
        var (activity, _, _) = await Begin(jobId, cancellable: false, ImportJobState.Ready);
        try
        {
            var result = await store.ReadResult(jobId) ?? throw new ImportJobException("missingJob", 404);
            if (digest != result.Digest || result.ServerBuild != ImportJobIdentity.ServerBuild || result.CatalogHash != catalogHash)
                throw new ImportJobException("staleCandidate", 409);
            var save = await store.ReadSave(jobId);
            if (System.Convert.ToHexStringLower(SHA256.HashData(save)) != result.SaveSha256) throw new InvalidDataException("invalidSave");
            var loading = load(save, review?.World);
            save = []; // Only the load keeps it.
            await loading;
            review = null;
            await store.Delete(jobId);
            return result;
        }
        finally { End(activity); }
    }

    /// <summary>Stops the job's upload or conversion and deletes it. Returns false if there is no such job.</summary>
    public async Task<bool> Delete(string jobId)
    {
        await gate.WaitAsync();
        try
        {
            if (await Find(jobId) is null) return false;
            if (active is { } running && running.JobId == jobId)
            {
                if (!running.Cancellable) throw new ImportJobException("queueFull", 409, jobId);
                await running.Cancellation.CancelAsync();
                await running.Finished.Task;
            }
            await store.Delete(jobId);
            if (review?.JobId == jobId) await EndReview();
            return true;
        }
        finally { gate.Release(); }
    }

    /// <summary>The job the live city is stopped for or that is being worked on, if any.</summary>
    public string? ActiveJobId => active?.JobId ?? review?.JobId;

    // ------------------------------------------------------------------ cleanup

    public override async Task StartAsync(CancellationToken cancellation)
    {
        // Only a finished conversion outlives the server that staged it.
        await Sweep(job => job.Status.State != ImportJobState.Ready);
        await base.StartAsync(cancellation);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        var swept = DateTimeOffset.UtcNow;
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var now = DateTimeOffset.UtcNow;
                await CheckReview(now);
                if (now - swept < TimeSpan.FromHours(1)) continue;
                swept = now;
                await Sweep(_ => false);
            }
        }
        catch (OperationCanceledException) { }
    }

    public override async Task StopAsync(CancellationToken cancellation)
    {
        stopping = true;
        if (active is { Cancellable: true } running)
        {
            await running.Cancellation.CancelAsync();
            await running.Finished.Task.WaitAsync(cancellation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        await base.StopAsync(cancellation);
    }

    internal async Task Sweep(Func<(ImportJobMeta Meta, ImportJobStatus Status), bool> abandoned)
    {
        await gate.WaitAsync();
        try
        {
            foreach (var jobId in await store.List())
            {
                if (active?.JobId == jobId) continue;
                try
                {
                    if (await Find(jobId) is { } job && job.Meta.ExpiresAt > DateTimeOffset.UtcNow && !abandoned(job)) continue;
                }
                catch (System.Text.Json.JsonException) { }
                await store.Delete(jobId);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { logger.LogWarning(ex, "Old legacy imports could not be deleted."); }
        finally { gate.Release(); }
    }
}
