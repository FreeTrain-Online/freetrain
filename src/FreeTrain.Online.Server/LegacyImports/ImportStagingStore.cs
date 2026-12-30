using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace FreeTrain.Online.Server;

/// <summary>Holds each job's input, metadata, status and output. Missing jobs read as null.</summary>
public interface IImportStagingStore
{
    Task Create(ImportJobMeta meta, CancellationToken cancellation = default);
    Task<ImportJobMeta?> ReadMeta(string jobId, CancellationToken cancellation = default);
    Task<ImportJobStatus?> ReadStatus(string jobId, CancellationToken cancellation = default);
    Task WriteStatus(string jobId, ImportJobStatus status, CancellationToken cancellation = default);
    /// <summary>Streams the upload into the job and returns its SHA-256. More or fewer bytes than
    /// <paramref name="expectedBytes"/> is an <see cref="InvalidDataException"/> and leaves no input.</summary>
    Task<string> WriteInput(string jobId, Stream source, long expectedBytes, CancellationToken cancellation = default);
    /// <summary>Replaces a zip archive by the one save in it, and returns that save's SHA-256 and extension; null for
    /// any other input. Throws <see cref="InvalidDataException"/>: <c>saveArchive</c> if the archive does not hold
    /// exactly one readable save, <c>saveTooLarge</c> if the save exceeds <paramref name="maximumBytes"/>.</summary>
    Task<(string Sha256, string Extension)?> UnpackInput(string jobId, long maximumBytes, CancellationToken cancellation = default);
    /// <summary>The input as a seekable stream.</summary>
    Task<Stream> OpenInput(string jobId, CancellationToken cancellation = default);
    Task WriteOutput(string jobId, ImportJobResult result, ReadOnlyMemory<byte> save, CancellationToken cancellation = default);
    Task<ImportJobResult?> ReadResult(string jobId, CancellationToken cancellation = default);
    Task<byte[]> ReadSave(string jobId, CancellationToken cancellation = default);
    Task Delete(string jobId);
    Task<IReadOnlyList<string>> List();
}

/// <summary>One directory per job.</summary>
public sealed class LocalImportStore(string directory) : IImportStagingStore
{
    private const string Input = "input.bin", Meta = "meta.json", Status = "status.json", Result = "report.json", Save = "world.save.json";
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    private readonly string directory = Path.GetFullPath(directory);

    /// <summary>Job IDs become directory names, so nothing else is accepted as one.</summary>
    public static bool IsJobId(string? id) => id is { Length: 32 } && id.All(char.IsAsciiHexDigitLower);
    public string JobDirectory(string jobId) =>
        IsJobId(jobId) ? Path.Combine(directory, jobId) : throw new ArgumentException("Not an import job ID.", nameof(jobId));
    private string PathFor(string jobId, string name) => Path.Combine(JobDirectory(jobId), name);

    public async Task Create(ImportJobMeta meta, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(JobDirectory(meta.JobId));
        await Write(PathFor(meta.JobId, Meta), JsonSerializer.SerializeToUtf8Bytes(meta, Json), cancellation);
        await WriteStatus(meta.JobId, new(ImportJobState.Created), cancellation);
    }

    public Task<ImportJobMeta?> ReadMeta(string jobId, CancellationToken cancellation = default) => Read<ImportJobMeta>(PathFor(jobId, Meta), cancellation);
    public Task<ImportJobStatus?> ReadStatus(string jobId, CancellationToken cancellation = default) => Read<ImportJobStatus>(PathFor(jobId, Status), cancellation);
    public Task<ImportJobResult?> ReadResult(string jobId, CancellationToken cancellation = default) => Read<ImportJobResult>(PathFor(jobId, Result), cancellation);
    public Task WriteStatus(string jobId, ImportJobStatus status, CancellationToken cancellation = default) =>
        Write(PathFor(jobId, Status), JsonSerializer.SerializeToUtf8Bytes(status, Json), cancellation);

    public Task<string> WriteInput(string jobId, Stream source, long expectedBytes, CancellationToken cancellation = default) =>
        Receive(PathFor(jobId, Input), source, expectedBytes, cancellation);

    public async Task<(string Sha256, string Extension)?> UnpackInput(string jobId, long maximumBytes, CancellationToken cancellation = default)
    {
        string path = PathFor(jobId, Input), unpacked = path + ".unpacked", hash, extension;
        await using (var file = await OpenInput(jobId, cancellation))
        {
            var signature = new byte[4];
            if (await file.ReadAtLeastAsync(signature, 4, throwOnEndOfStream: false, cancellation) < 4 || !signature.AsSpan().SequenceEqual("PK\u0003\u0004"u8)) return null;
            using var archive = new ZipArchive(file, ZipArchiveMode.Read);
            // web/src/lib/save-archive.ts chooses the same way. Hidden files include the ._ files macOS adds.
            var saves = archive.Entries.Where(e => SaveExtension(e) != null && !e.Name.StartsWith('.')).Take(2).ToArray();
            if (saves is not [{ IsEncrypted: false } save]) throw new InvalidDataException("saveArchive");
            if (save.Length > maximumBytes) throw new InvalidDataException("saveTooLarge");
            extension = SaveExtension(save)!;
            await using var content = await save.OpenAsync(cancellation);
            hash = await Receive(unpacked, content, save.Length, cancellation);
        }
        File.Move(unpacked, path, overwrite: true);
        return (hash, extension);
    }

    // Only the extension is compared: older archives hold names in the encoding of the system that made them.
    private static string? SaveExtension(ZipArchiveEntry entry) =>
        new[] { ".ftgd", ".ftgt", ".json" }.FirstOrDefault(e => entry.FullName.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    private static async Task<string> Receive(string path, Stream source, long expectedBytes, CancellationToken cancellation)
    {
        var partial = path + ".part";
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 0, FileOptions.Asynchronous))
            {
                var chunk = new byte[81920];
                long total = 0;
                int count;
                while ((count = await source.ReadAsync(chunk, cancellation)) > 0)
                {
                    total += count;
                    if (total > expectedBytes) throw new InvalidDataException("saveTooLarge");
                    hash.AppendData(chunk, 0, count);
                    await file.WriteAsync(chunk.AsMemory(0, count), cancellation);
                }
                if (total != expectedBytes) throw new InvalidDataException("uploadIncomplete");
            }
            File.Move(partial, path, overwrite: true);
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        finally { File.Delete(partial); }
    }

    public Task<Stream> OpenInput(string jobId, CancellationToken cancellation = default) =>
        Task.FromResult<Stream>(new FileStream(PathFor(jobId, Input), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 0));

    public async Task WriteOutput(string jobId, ImportJobResult result, ReadOnlyMemory<byte> save, CancellationToken cancellation = default)
    {
        await Write(PathFor(jobId, Save), save, cancellation);
        await Write(PathFor(jobId, Result), JsonSerializer.SerializeToUtf8Bytes(result, Json), cancellation);
        // The input is not read again, and it is by far the largest file.
        File.Delete(PathFor(jobId, Input));
    }

    public Task<byte[]> ReadSave(string jobId, CancellationToken cancellation = default) => File.ReadAllBytesAsync(PathFor(jobId, Save), cancellation);

    public Task Delete(string jobId)
    {
        var path = JobDirectory(jobId);
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> List() => Task.FromResult<IReadOnlyList<string>>(!Directory.Exists(directory) ? [] :
        Directory.EnumerateDirectories(directory).Select(d => Path.GetFileName(d)!).Where(IsJobId).Order(StringComparer.Ordinal).ToArray());

    // Another process may read or replace these files at any time, so they change only by rename.
    private static async Task Write(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
    {
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, bytes, cancellation);
        File.Move(temporary, path, overwrite: true);
    }

    private static async Task<T?> Read<T>(string path, CancellationToken cancellation) where T : class
    {
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return await JsonSerializer.DeserializeAsync<T>(file, Json, cancellation);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }
}
