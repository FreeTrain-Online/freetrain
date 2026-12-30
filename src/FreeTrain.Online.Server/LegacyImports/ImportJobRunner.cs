using System.ComponentModel;
using System.Diagnostics;

namespace FreeTrain.Online.Server;

/// <summary>Executes a queued job with this server's build and plugin set.</summary>
public interface IImportJobRunner
{
    /// <summary>Completes when the worker has stopped, also after cancellation. The outcome is in the job's
    /// status; a worker that stopped without one leaves it queued or running. Throws
    /// <see cref="InsufficientMemoryException"/> if it stopped for lack of memory.</summary>
    Task Run(string jobId, CancellationToken cancellation);
}

public sealed class InProcessImportRunner(IImportStagingStore store, PluginRegistryHolder registry, ILogger<InProcessImportRunner> logger) : IImportJobRunner
{
    public Task Run(string jobId, CancellationToken cancellation) => Task.Run(() => ImportJobWorker.Run(store, jobId, registry.Current,
        ex => logger.LogError(ex, "Import job {JobId} failed.", jobId), cancellation), cancellation);
}

/// <summary>Runs this same program as <c>--import-job</c>, so the live server's heap never holds the legacy graph.</summary>
public sealed class SubprocessImportRunner(LocalImportStore store, LegacyImportOptions options, IReadOnlyList<string> pluginDirectories,
    string? pluginCache, ILogger<SubprocessImportRunner> logger) : IImportJobRunner
{
    private const int LoggedLines = 50;
    // SIGKILL. Nobody else stops the worker that way: a container at its memory limit does.
    private const int KilledExitCode = 137;

    public async Task Run(string jobId, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var process = Process.Start(StartInfo(jobId)) ?? throw new InvalidOperationException("The import worker did not start.");
        // The live game keeps priority over the conversion.
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException) { }
        var errors = Log(process.StandardError, jobId);
        try { await process.WaitForExitAsync(cancellation); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        var outOfMemory = await errors || process.ExitCode == KilledExitCode;
        if (process.ExitCode == 0) return;
        logger.LogError("The import worker for job {JobId} exited with code {Code}.", jobId, process.ExitCode);
        if (outOfMemory) throw new InsufficientMemoryException("The import worker ran out of memory.");
    }

    private ProcessStartInfo StartInfo(string jobId)
    {
        var start = new ProcessStartInfo { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
        var assembly = typeof(SubprocessImportRunner).Assembly.Location;
        var host = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(assembly) + (OperatingSystem.IsWindows() ? ".exe" : ""));
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" || !File.Exists(host))
        {
            start.FileName = Environment.ProcessPath ?? "dotnet";
            start.ArgumentList.Add(assembly);
        }
        else start.FileName = host;
        foreach (var argument in new[] { "--import-job", store.JobDirectory(jobId), "--exit-with-parent" }) start.ArgumentList.Add(argument);
        foreach (var directory in pluginDirectories) { start.ArgumentList.Add("--plugin-dir"); start.ArgumentList.Add(directory); }
        if (pluginCache is not null) { start.ArgumentList.Add("--plugin-cache"); start.ArgumentList.Add(pluginCache); }
        // The worker parses an untrusted file and needs none of the server's settings, which include access keys.
        foreach (var name in start.Environment.Keys.Where(k => k.StartsWith("FreeTrainOnline", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(name);
        start.Environment["DOTNET_gcServer"] = "0";
        if (options.WorkerMemoryBytes > 0) start.Environment["DOTNET_GCHeapHardLimit"] = options.WorkerMemoryBytes.ToString("X");
        return start;
    }

    // The runtime ends a process at its heap limit with this message; no handler of the worker runs.
    private async Task<bool> Log(StreamReader reader, string jobId)
    {
        var outOfMemory = false;
        for (var line = 0; await reader.ReadLineAsync() is { } text; line++)
        {
            outOfMemory |= text.Contains("out of memory", StringComparison.OrdinalIgnoreCase) || text.Contains(nameof(OutOfMemoryException), StringComparison.Ordinal);
            if (line < LoggedLines) logger.LogWarning("Import worker {JobId}: {Line}", jobId, text);
        }
        return outOfMemory;
    }
}
