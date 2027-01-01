using System.Text.Json;
using System.Threading.Channels;
using FreeTrain.Online.Persistence.Legacy;
using Microsoft.AspNetCore.Http.Features;

namespace FreeTrain.Online.Server;

// P10-08/09: progress for the import requests (staged legacy jobs, D4 partial analyse/confirm).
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
    /// <summary>A staged job's phases (ImportJobWorker); its confirmation is <see cref="LegacyLoad"/>.</summary>
    public static readonly string[] LegacyConvert = ["read", "map", "resolve", "cascade", "report", "terrain", "railway", "stations", "city", "fleet", "economy", "encode"];
    public static readonly string[] LegacyLoad = ["load", "apply"];
    public static readonly string[] PartialAnalyse = ["scan", "verify"];
    public static readonly string[] PartialConfirm = ["scan", "load", "apply"];

    public const string ContentType = "application/x-ndjson; charset=utf-8";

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
        context.Response.ContentType = ContentType;
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        await context.Response.StartAsync(context.RequestAborted);
        pump = Pump();
    }

    /// <summary>Called by the work (any thread) as a phase starts. Unknown phases are not reported.</summary>
    public void Report(string phase)
    {
        if (!Streaming || !phases.Contains(phase)) return;
        var (step, fraction) = Position(phases, phase);
        lines.Writer.TryWrite(JsonSerializer.Serialize(new { progress = new { phase, step, steps = phases.Length, fraction } }));
    }

    /// <summary>The 1-based step of a phase and the weighted share of the work before it.</summary>
    public static (int Step, double Fraction) Position(string[] phases, string phase)
    {
        var index = Array.IndexOf(phases, phase);
        return (index + 1, Math.Round(phases.Take(index).Sum(p => Weights[p]) / phases.Sum(p => Weights[p]), 3));
    }

    /// <summary>The wire error of a failed import step, or null for an unexpected exception.</summary>
    public static (object Body, int Status)? Failure(Exception ex) => ex switch
    {
        OperationCanceledException => (new { code = "cancelled" }, 409),
        WorldLimitException => (new { code = ex.Message }, 413),
        OutOfMemoryException => (new { code = NetworkSession.OutOfMemoryCode }, 503),
        UnauthorizedAccessException => (new { code = "forbidden" }, 403),
        InvalidOperationException => (new { code = ex.Message is "staleEpoch" or NetworkSession.WorldLoadingCode ? ex.Message : "queueFull" }, 409),
        InvalidDataException when ex.Message is "incompatibleSave" or "saveTooLarge" => (new { code = ex.Message }, ex.Message == "saveTooLarge" ? 413 : 400),
        LegacySaveFormatException or LegacyConversionException or InvalidDataException or ArgumentException => (new { code = "invalidSave", detail = Reason(ex) }, 400),
        _ => null,
    };

    /// <summary>Why a save was refused, in English, for the player who chose it; null when the exception has no words of its own.</summary>
    public static string? Reason(Exception ex)
    {
        // SaveCodec wraps the cause in "invalidSave".
        var message = (ex is InvalidDataException { InnerException: { } cause } ? cause : ex).Message;
        return Wordless.Contains(message) || !message.Contains(' ') ? null : message; // One word is a code.
    }
    private static readonly string[] Wordless =
        [new JsonException().Message, new ArgumentException().Message, new NullReferenceException().Message, new InvalidOperationException().Message];

    public async Task<IResult> Finish(object body, int status = StatusCodes.Status200OK)
    {
        // Without a started stream the status line is still free to carry the outcome.
        if (pump is null) return Results.Json(body, statusCode: status);
        lines.Writer.TryWrite(JsonSerializer.Serialize(status == StatusCodes.Status200OK ? new { result = body } : (object)new { error = body },
            JsonSerializerOptions.Web));
        lines.Writer.TryComplete();
        await pump;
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
