using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Session;
using Microsoft.AspNetCore.Http.Features;

namespace FreeTrain.Online.Server;

public static class ImportJobEndpoints
{
    private sealed record CreateRequest(string? FileName, long SizeBytes, string? Locale, long? ExpectedWorldEpoch,
        bool SubstituteTrains = false, bool SubstituteObjects = false);
    private sealed record StartRequest(string? Sha256);
    private sealed record ConfirmRequest(long? ExpectedWorldEpoch, string? Digest);

    public static void AddLegacyImports(this IServiceCollection services, LegacyImportOptions options, string saveDirectory,
        IReadOnlyList<string> pluginDirectories, string? pluginCache)
    {
        options.Validate();
        var store = new LocalImportStore(options.Directory ?? Path.Combine(saveDirectory, "imports"));
        services.AddSingleton<IImportStagingStore>(store);
        services.AddSingleton<IImportJobRunner>(s => options.Runner == LegacyImportOptions.InProcess
            ? new InProcessImportRunner(store, s.GetService<PluginRegistryHolder>() ?? new(OptionalPluginRegistry.Empty), s.GetRequiredService<ILogger<InProcessImportRunner>>())
            : new SubprocessImportRunner(store, options, pluginDirectories, pluginCache, s.GetRequiredService<ILogger<SubprocessImportRunner>>()));
        services.AddSingleton(s => new ImportJobs(store, s.GetRequiredService<IImportJobRunner>(), options,
            s.GetRequiredService<NetworkSession>(), s.GetRequiredService<ILogger<ImportJobs>>()));
        services.AddHostedService(s => s.GetRequiredService<ImportJobs>());
    }

    public static void MapLegacyImports(this WebApplication app, ImportJobs jobs, NetworkSession session, Func<HttpContext, ParticipantContext?> identity)
    {
        async Task<IResult> Owner(HttpContext context, Func<ParticipantContext, Task<IResult>> action)
        {
            var participant = identity(context);
            if (participant == null) return Results.Unauthorized();
            if (participant.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            try { return await action(participant); }
            catch (ImportJobException ex) { return Results.Json(new { code = ex.Message, activeJobId = ex.ActiveJobId }, statusCode: ex.Status); }
            catch (JsonException) { return Results.BadRequest(new { code = "invalidInput" }); }
            catch (BadHttpRequestException ex) { return Results.Json(new { code = ex.StatusCode == 413 ? "saveTooLarge" : "invalidInput" }, statusCode: ex.StatusCode); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Results.Json(new { code = "saveFailed" }, statusCode: 503); }
        }
        static async Task<T?> Body<T>(HttpContext context) where T : class
        {
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = NetworkEndpoints.MaximumMessageBytes;
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            return body.Length == 0 ? null : JsonSerializer.Deserialize<T>(body.GetBuffer().AsSpan(0, (int)body.Length), JsonSerializerOptions.Web);
        }
        string CatalogHash(HttpContext context) =>
            ImportJobIdentity.CatalogHash(context.RequestServices.GetService<PluginRegistryHolder>()?.Current ?? OptionalPluginRegistry.Empty);
        const string root = "/api/saves/legacy/jobs";

        app.MapPost(root, Task<IResult> (HttpContext context) => Owner(context, async _ =>
        {
            if (await Body<CreateRequest>(context) is not { FileName: { Length: > 0 and <= 255 } name, SizeBytes: > 0, ExpectedWorldEpoch: >= 0 } request)
                return Results.BadRequest(new { code = "invalidInput" });
            if (session.WorldEpoch != request.ExpectedWorldEpoch) return Results.Json(new { code = "staleEpoch" }, statusCode: 409);
            var meta = await jobs.Create(name, request.SizeBytes, request.Locale is { Length: > 0 and <= 35 } locale ? locale : "en", session.Limits.MaximumMapCells,
                new(request.SubstituteTrains, request.SubstituteObjects));
            return Results.Json(new { jobId = meta.JobId, expiresAt = meta.ExpiresAt,
                upload = new { strategy = "put", url = $"{root}/{meta.JobId}/upload", maxBytes = meta.SizeBytes } }, statusCode: 201);
        }));

        app.MapPut(root + "/{jobId}/upload", (HttpContext context, string jobId) => Owner(context, async _ =>
        {
            try
            {
                var sha256 = await jobs.Upload(jobId, meta =>
                {
                    if (context.Request.ContentLength is { } length && length != meta.SizeBytes)
                        throw new InvalidDataException(length > meta.SizeBytes ? "saveTooLarge" : "uploadIncomplete");
                    return context.Request.Body;
                }, context.RequestAborted);
                return Results.Json(new { sha256 });
            }
            catch (OperationCanceledException) { return Results.Json(new { code = "cancelled" }, statusCode: 409); }
            catch (InvalidDataException ex) { return Results.Json(new { code = ex.Message }, statusCode: ex.Message == "saveTooLarge" ? 413 : 400); }
        }));

        app.MapPost(root + "/{jobId}/start", (HttpContext context, string jobId) => Owner(context, async participant =>
        {
            await jobs.Start(jobId, (await Body<StartRequest>(context))?.Sha256, participant);
            return Results.Json(new { state = ImportJobState.Queued }, statusCode: 202);
        }));

        static object Progress(ImportJobStatus status) => new { phase = status.Phase, step = status.Step, steps = status.Steps, fraction = status.Fraction };
        static object Error(ImportJobStatus status) => new { code = status.ErrorCode, detail = status.ErrorDetail };

        app.MapGet(root + "/{jobId}", (HttpContext context, string jobId) => Owner(context, async _ =>
        {
            if (await jobs.Find(jobId, context.RequestAborted) is not var (meta, status)) return Results.NotFound(new { code = "missingJob" });
            return Results.Json(new
            {
                jobId, state = status.State, fileName = meta.FileName, sizeBytes = meta.SizeBytes, expiresAt = meta.ExpiresAt,
                progress = status.Phase is null ? null : Progress(status),
                error = status.State == ImportJobState.Failed ? Error(status) : null,
                result = status.State == ImportJobState.Ready ? await jobs.Result(jobId, context.RequestAborted) : null,
            });
        }));

        // The same NDJSON lines as the other import requests (ImportProgress). Closing this request only stops
        // watching; DELETE cancels the job.
        app.MapGet(root + "/{jobId}/events", (HttpContext context, string jobId) => Owner(context, async _ =>
        {
            if (await jobs.Find(jobId, context.RequestAborted) is null) return Results.NotFound(new { code = "missingJob" });
            context.Response.ContentType = ImportProgress.ContentType;
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            try
            {
                string? reported = null;
                while (true)
                {
                    var status = (await jobs.Find(jobId, context.RequestAborted))?.Status;
                    object? last = status?.State switch
                    {
                        null => new { error = new { code = "cancelled" } },
                        ImportJobState.Failed => new { error = Error(status) },
                        ImportJobState.Ready => new { result = await jobs.Result(jobId, context.RequestAborted) },
                        _ => null,
                    };
                    if (last is null && status!.Phase == reported) { await Task.Delay(200, context.RequestAborted); continue; }
                    await context.Response.WriteAsync(JsonSerializer.Serialize(last ?? new { progress = Progress(status!) }, JsonSerializerOptions.Web) + "\n", context.RequestAborted);
                    await context.Response.Body.FlushAsync(context.RequestAborted);
                    if (last is not null) return Results.Empty;
                    reported = status!.Phase;
                }
            }
            catch (OperationCanceledException) { return Results.Empty; }
        }));

        app.MapPost(root + "/{jobId}/confirm", (HttpContext context, string jobId) => Owner(context, async participant =>
        {
            if (await Body<ConfirmRequest>(context) is not { ExpectedWorldEpoch: >= 0 and var epoch, Digest: not null } request)
                return Results.BadRequest(new { code = "invalidInput" });
            if (session.WorldEpoch != epoch) return Results.Json(new { code = "staleEpoch" }, statusCode: 409);
            var progress = new ImportProgress(context, ImportProgress.LegacyLoad);
            try
            {
                // The stream starts once the job is known to match; before that a refusal is an HTTP status.
                var result = await jobs.Confirm(jobId, request.Digest, CatalogHash(context), async (save, world) =>
                {
                    await progress.Start();
                    var load = session.LoadSave(save, epoch, participant, context.RequestAborted, progress.Report, world);
                    save = []; // A failed load may need its memory for the city.
                    await load;
                });
                return await progress.Finish(new { status = "confirmed", report = result.Report, text = result.Text, notes = result.Notes });
            }
            catch (Exception ex) when (ImportProgress.Failure(ex) is { } failure)
            {
                if (ex is OutOfMemoryException) app.Logger.LogError(ex, "Loading a converted save ran out of memory.");
                return await progress.Finish(failure.Body, failure.Status);
            }
        }));

        // For an Owner whose page does not know the job that stopped the game.
        app.MapDelete(root + "/active", Task<IResult> (HttpContext context) => Owner(context, async _ =>
            jobs.ActiveJobId is { } jobId && await jobs.Delete(jobId) ? Results.NoContent() : Results.NotFound(new { code = "missingJob" })));

        app.MapDelete(root + "/{jobId}", (HttpContext context, string jobId) => Owner(context, async _ =>
            await jobs.Delete(jobId) ? Results.NoContent() : Results.NotFound(new { code = "missingJob" })));
    }
}
