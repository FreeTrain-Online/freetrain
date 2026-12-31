namespace FreeTrain.Online.Persistence;

// One writer per save directory. IDs are mapped here, never accepted as paths.
public sealed class SaveStorage : IDisposable
{
    private readonly string directory;
    private readonly FileStream lease;
    private readonly SemaphoreSlim writes = new(1);
    private readonly Dictionary<string, (DateTimeOffset UpdatedAt, SavePreview? Preview)> previews = new();
    public static readonly string[] Slots = ["checkpoint", "slot1", "slot2", "slot3"];
    public SaveStorage(string directory)
    {
        this.directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(this.directory);
        lease = new FileStream(Path.Combine(this.directory, ".writer.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    private string PathFor(string id) => Slots.Contains(id, StringComparer.Ordinal)
        ? Path.Combine(directory, id + ".json") : throw new InvalidDataException("invalidSlot");
    public bool Exists(string id) => File.Exists(PathFor(id));
    public DateTimeOffset? UpdatedAt(string id) => File.Exists(PathFor(id)) ? File.GetLastWriteTimeUtc(PathFor(id)) : null;
    public (DateTimeOffset? UpdatedAt, SavePreview? Preview) Describe(string id, bool includePreview)
    {
        if (!includePreview) return (UpdatedAt(id), null);
        var path = PathFor(id);
        lock (previews)
        {
            var updatedAt = UpdatedAt(id);
            if (updatedAt is null) { previews.Remove(id); return (null, null); }
            if (previews.TryGetValue(id, out var cached) && cached.UpdatedAt == updatedAt) return cached;
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                // The path can be replaced while the file is open. Date the preview using the same file.
                updatedAt = File.GetLastWriteTimeUtc(file.SafeFileHandle);
                var preview = SavePreview.Read(file);
                previews[id] = (updatedAt.Value, preview);
                return (updatedAt, preview);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (updatedAt, null); }
        }
    }
    // For a damaged or retired checkpoint only; startup keeps a good one it cannot use. Called before writers run.
    public void DiscardCheckpoint() => File.Delete(PathFor("checkpoint"));
    // Bounded opaque input only. Reading a file does not make its format supported.
    public byte[] Read(string id)
    {
        var path = PathFor(id);
        using var file = File.OpenRead(path);
        if (file.Length > SaveCodec.MaximumBytes) throw new InvalidDataException("saveTooLarge");
        var bytes = new byte[(int)file.Length]; file.ReadExactly(bytes);
        return bytes;
    }
    public async Task Write(string id, ReadOnlyMemory<byte> bytes)
    {
        var path = PathFor(id);
        if (bytes.Length > SaveCodec.MaximumBytes) throw new InvalidDataException("saveTooLarge");
        await writes.WaitAsync();
        var temporary = Path.Combine(directory, ".save-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough)) { await file.WriteAsync(bytes); file.Flush(flushToDisk: true); }
            File.Move(temporary, path, overwrite: true);
            lock (previews) previews.Remove(id);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); writes.Release(); }
    }
    /// <summary>Puts a save aside under a name no slot uses, for the operator; returns the file name.</summary>
    public async Task<string> SetAside(ReadOnlyMemory<byte> bytes)
    {
        var name = $"set-aside-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.json";
        await File.WriteAllBytesAsync(Path.Combine(directory, name), bytes);
        return name;
    }
    public void Dispose() { lease.Dispose(); writes.Dispose(); }
}
