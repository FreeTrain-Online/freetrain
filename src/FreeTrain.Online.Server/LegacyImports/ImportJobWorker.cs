using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;

namespace FreeTrain.Online.Server;

/// <summary>Converts one staged job: analysis and conversion in one pass, reported through the job's status.</summary>
internal static class ImportJobWorker
{
    /// <summary>Runs a queued job to <see cref="ImportJobState.Ready"/> or <see cref="ImportJobState.Failed"/>.
    /// Cancellation leaves the status as it was; whoever cancels deletes the job.</summary>
    public static async Task Run(IImportStagingStore store, string jobId, OptionalPluginRegistry registry, Action<Exception> unexpected, CancellationToken cancellation)
    {
        var meta = await store.ReadMeta(jobId, cancellation) ?? throw new InvalidOperationException($"Import job {jobId} has no metadata.");
        var status = new ImportJobStatus(ImportJobState.Running, (await store.ReadStatus(jobId, cancellation))?.SourceSha256, Steps: ImportProgress.LegacyConvert.Length);
        void Report(string phase)
        {
            var (step, fraction) = ImportProgress.Position(ImportProgress.LegacyConvert, phase);
            status = status with { Phase = phase, Step = step, Fraction = fraction };
            store.WriteStatus(jobId, status, cancellation).GetAwaiter().GetResult();
        }
        try
        {
            var catalog = LegacyImportCommand.ImportCatalog(registry);
            var fileName = meta.FileName;
            if (await store.UnpackInput(jobId, meta.MaximumBytes, cancellation) is var (sha256, extension))
            {
                status = status with { SourceSha256 = sha256 };
                // The report names the uploaded file, with the extension the save has in the archive.
                fileName = Path.GetFileNameWithoutExtension(fileName);
                if (!fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) fileName += extension;
            }
            await using var input = new CancellableStream(await store.OpenInput(jobId, cancellation), cancellation);
            var analysis = LegacyImportAnalysis.Run(input, fileName, catalog, LegacyPortDefinitions.FromProfile(registry.Profile),
                limits: LegacyReadLimits.ForFileBytes(meta.MaximumBytes), progress: Report, cancellation: cancellation,
                mapped: model => new WorldLimits(meta.MaximumMapCells).Require(new(model.Size.X, model.Size.Y, model.Size.Z)),
                substitutes: meta.Substitute.Any ? new LegacySubstitutes(meta.Substitute, catalog, registry.Profile) : null);
            if (!analysis.Plan.Valid) throw new InvalidDataException("invalidImportPlan");
            var report = analysis.Report;
            if (status.SourceSha256 is { } uploaded && uploaded != report.Source.Sha256) throw new InvalidDataException("sourceChanged");
            // The confirming server's own load admits the save.
            var world = LegacyPortWorldBuilder.Build(analysis.Plan, catalog, registry.Profile, report.Source.Sha256, cancellation, Report, admit: false);
            await store.WriteOutput(jobId, new(report.Source.Sha256, JsonSerializer.SerializeToElement(report, JsonSerializerOptions.Web), report.ToText(meta.Locale),
                report.Kept, report.Removed, Importable: true, world.Save.Length, Convert.ToHexStringLower(SHA256.HashData(world.Save)),
                ImportJobIdentity.ServerBuild, ImportJobIdentity.CatalogHash(registry), JsonSerializer.SerializeToElement(world.Notes, JsonSerializerOptions.Web))
                { Substituted = report.Substituted ?? [] }, world.Save, cancellation);
            await store.WriteStatus(jobId, status with { State = ImportJobState.Ready, SourceSha256 = report.Source.Sha256, Phase = null, Step = status.Steps, Fraction = 1 }, cancellation);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var (code, detail) = Failure(ex);
            if (code == "importFailed") unexpected(ex);
            await store.WriteStatus(jobId, status with { State = ImportJobState.Failed, ErrorCode = code, ErrorDetail = detail }, cancellation);
        }
    }

    /// <summary>What a failed job reports. The detail is for a file the importer could not follow.</summary>
    internal static (string Code, string? Detail) Failure(Exception ex) => ex switch
    {
        WorldLimitException limit => (limit.Message, null),
        LegacySaveFormatException { Code: "fileLimit" } => ("saveTooLarge", ex.Message),
        InvalidDataException { Message: "saveArchive" or "saveTooLarge" } => (ex.Message, null),
        // Nothing is wrong with the file: its world holds more than a save can.
        LegacyConversionException { InnerException: { } inner } when MixedWire.IsObjectLimit(inner) => ("worldObjectLimit", null),
        LegacySaveFormatException or LegacyConversionException or InvalidDataException => ("invalidSave", ex.Message),
        OutOfMemoryException => ("importOutOfMemory", null),
        _ => ("importFailed", null),
    };

    /// <summary><c>--import-job DIR [--exit-with-parent] [--plugin-dir DIR]... [--plugin-cache DIR]</c>: converts the job
    /// staged in a <see cref="LocalImportStore"/> directory. The outcome is in the job's status, not the exit code.</summary>
    public static int RunCommand(string[] args)
    {
        try
        {
            var (directories, _, cache, rest) = PluginStartup.ParseArgumentsWithOptions(args);
            var tethered = rest.Contains("--exit-with-parent");
            rest = rest.Where(a => a != "--exit-with-parent").ToArray();
            if (rest is not ["--import-job", var job] || !LocalImportStore.IsJobId(Path.GetFileName(Path.TrimEndingDirectorySeparator(job))))
                throw new ArgumentException("usage: --import-job JOB-DIRECTORY [--exit-with-parent] [--plugin-dir DIR]... [--plugin-cache DIR]");
            if (tethered)
                // The server holds the other end of standard input. When it closes, nobody wants the result.
                new Thread(() => { while (Console.In.Read() >= 0) { } Environment.Exit(3); }) { IsBackground = true }.Start();
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(job));
            var registry = PluginStartup.Load(directories, cacheDirectory: cache).GetAwaiter().GetResult();
            Run(new LocalImportStore(Path.GetDirectoryName(path)!), Path.GetFileName(path), registry, Console.Error.WriteLine, CancellationToken.None).GetAwaiter().GetResult();
            return 0;
        }
        catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 2; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException)
        { Console.Error.WriteLine(ex.Message); return 1; }
    }

    /// <summary>Lets an in-process conversion stop inside the read of a large file; the later phases check between steps.</summary>
    private sealed class CancellableStream(Stream inner, CancellationToken cancellation) : Stream
    {
        public override int Read(Span<byte> buffer) { cancellation.ThrowIfCancellationRequested(); return inner.Read(buffer); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
