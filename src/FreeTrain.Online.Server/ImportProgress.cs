using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Features;

namespace FreeTrain.Online.Server;

// P10-08/09: progress for the import requests (legacy analyse/confirm, D4 partial analyse/confirm).
// With ?progress=1 the response is NDJSON: one {"progress":{"phase","step","steps","fraction"}} line as each
// phase starts, then one {"result":…} or {"error":{"code",…}} line. Checks that need no work (authority, epoch,
// size, digest) answer with an HTTP status before the stream starts. Without the flag the response is the
// plain JSON result or error, as before. Closing the request cancels the work (RequestAborted).
internal sealed class ImportProgress
{
    // Relative phase weights: wall milliseconds of the offline 0.4 city import (22 MiB in, 17 MiB Save 15
    // out) on the reference Mac, 17 December 2026 (LegacyImportCommand --timings). "load" is the admission
    // decode plus the live snapshot; "verify" is the D4 dry-run admission; "scan" is the D4 reference pass.
    private static readonly Dictionary<string, double> Weights = new(StringComparer.Ordinal)
    {
        ["read"] = 270, ["map"] = 80, ["resolve"] = 35, ["cascade"] = 40, ["report"] = 80,
        ["terrain"] = 1240, ["railway"] = 25, ["stations"] = 10, ["city"] = 50, ["fleet"] = 10, ["economy"] = 1170,
        ["encode"] = 950, ["scan"] = 300, ["verify"] = 2000, ["load"] = 2400, ["apply"] = 200,
    };
    public static readonly string[] LegacyAnalyse = ["read", "map", "resolve", "cascade", "report"];
    public static readonly string[] LegacyConfirm = [.. LegacyAnalyse, "terrain", "railway", "stations", "city", "fleet", "economy", "encode", "load", "apply"];
    public static readonly string[] PartialAnalyse = ["scan", "verify"];
    public static readonly string[] PartialConfirm = ["scan", "load", "apply"];

    private readonly HttpContext context;
    private readonly string[] phases;
    private readonly Channel<string> lines = Channel.CreateUnbounded<string>(new() { SingleReader = true });
    private Task? pump;
    public bool Streaming { get; }

    public ImportProgress(HttpContext context, string[] phases)
    {
        this.context = context; this.phases = phases;
        Streaming = context.Request.Query["progress"] == "1";
    }

    public async Task Start()
    {
        if (!Streaming) return;
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/x-ndjson; charset=utf-8";
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        await context.Response.StartAsync(context.RequestAborted);
        pump = Pump();
    }

    /// <summary>Called by the work (any thread) as a phase starts. Unknown phases are not reported.</summary>
    public void Report(string phase)
    {
        var index = Array.IndexOf(phases, phase);
        if (!Streaming || index < 0) return;
        var total = phases.Sum(p => Weights[p]);
        var fraction = Math.Round(phases.Take(index).Sum(p => Weights[p]) / total, 3);
        lines.Writer.TryWrite(JsonSerializer.Serialize(new { progress = new { phase, step = index + 1, steps = phases.Length, fraction } }));
    }

    public async Task<IResult> Finish(object body, int status = StatusCodes.Status200OK)
    {
        if (!Streaming) return Results.Json(body, statusCode: status);
        lines.Writer.TryWrite(JsonSerializer.Serialize(status == StatusCodes.Status200OK ? new { result = body } : (object)new { error = body },
            JsonSerializerOptions.Web));
        lines.Writer.TryComplete();
        await pump!;
        return Results.Empty;
    }

    private async Task Pump()
    {
        try
        {
            await foreach (var line in lines.Reader.ReadAllAsync())
            {
                await context.Response.WriteAsync(line + "\n", context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client went away (Cancel). The work stops through RequestAborted.
        }
    }
}
