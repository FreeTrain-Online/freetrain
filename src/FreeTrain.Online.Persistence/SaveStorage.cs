using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;

namespace FreeTrain.Online.Persistence;

// One writer per save directory. IDs are mapped here, never accepted as paths.
// The checkpoint is plain JSON: it is rewritten every 30 seconds, and operators restore or move it by name.
// The manual slots (slot1, slot2, …) are kept for long, so they are gzip files; plain ones written before are still read.
public sealed class SaveStorage : IDisposable
{
    private readonly string directory;
    private readonly FileStream lease;
    private readonly SemaphoreSlim writes = new(1);
    private readonly Dictionary<string, (DateTimeOffset UpdatedAt, SavePreview? Preview)> previews = new();
    public const string Checkpoint = "checkpoint";
    public const int DefaultMaximumSlots = 20;
    public int MaximumSlots { get; }
    public SaveStorage(string directory, int maximumSlots = DefaultMaximumSlots)
    {
        MaximumSlots = maximumSlots;
        this.directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(this.directory);
        lease = new FileStream(Path.Combine(this.directory, ".writer.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    // The number in a slot ID, or 0 for anything else.
    private static int SlotNumber(string id) =>
        id.StartsWith("slot", StringComparison.Ordinal) && int.TryParse(id.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
        id == SlotId(number) ? number : 0;
    private static string SlotId(int number) => "slot" + number.ToString(CultureInfo.InvariantCulture);
    private string PlainPath(string id) => id == Checkpoint || SlotNumber(id) > 0
        ? Path.Combine(directory, id + ".json") : throw new InvalidDataException("invalidSlot");
    private string PathFor(string id)
    {
        var plain = PlainPath(id);
        if (id == Checkpoint) return plain;
        // Both exist after an interrupted save, or when an operator or an earlier release put a plain file back: the newer
        // one counts. A missing file has the oldest possible time.
        var packed = plain + ".gz";
        return File.Exists(plain) && File.GetLastWriteTimeUtc(plain) > File.GetLastWriteTimeUtc(packed) ? plain : packed;
    }
    private IEnumerable<int> SlotNumbers() => Directory.EnumerateFiles(directory, "slot*.json*").Select(path =>
    {
        var name = Path.GetFileName(path);
        var end = name.EndsWith(".json.gz", StringComparison.Ordinal) ? 8 : name.EndsWith(".json", StringComparison.Ordinal) ? 5 : name.Length;
        return SlotNumber(name[..^end]);
    }).Where(number => number > 0).Distinct();
    /// <summary>The manual slots in use, in the order they were created.</summary>
    public string[] Slots() => SlotNumbers().Order().Select(SlotId).ToArray();
    /// <summary>Refuses a further slot at the limit. Saving over a slot in use is always possible.</summary>
    public void RequireFreeSlot() { if (SlotNumbers().Count() >= MaximumSlots) throw new InvalidOperationException("slotLimit"); }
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
                SavePreview? preview;
                try { preview = SavePreview.Read(ReadAll(file, IsPacked(path))); }
                catch (InvalidDataException) { preview = null; } // Damaged or too large; loading reports it.
                previews[id] = (updatedAt.Value, preview);
                return (updatedAt, preview);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (updatedAt, null); }
        }
    }
    // For a damaged or retired checkpoint only; startup keeps a good one it cannot use. Called before writers run.
    public void DiscardCheckpoint() => File.Delete(PathFor(Checkpoint));
    // Bounded opaque input only. Reading a file does not make its format supported.
    public byte[] Read(string id)
    {
        var path = PathFor(id);
        using var file = File.OpenRead(path);
        return ReadAll(file, IsPacked(path));
    }
    private static bool IsPacked(string path) => path.EndsWith(".gz", StringComparison.Ordinal);
    private static byte[] ReadAll(FileStream file, bool packed)
    {
        if (file.Length > SaveCodec.MaximumBytes) throw new InvalidDataException("saveTooLarge");
        if (!packed) { var plain = new byte[(int)file.Length]; file.ReadExactly(plain); return plain; }
        // A gzip file ends with the size of its content: one buffer of that size, not a growing one, for a large save.
        if (file.Length < 18) throw new InvalidDataException("invalidSave");
        Span<byte> trailer = stackalloc byte[4];
        file.Seek(-4, SeekOrigin.End); file.ReadExactly(trailer); file.Seek(0, SeekOrigin.Begin);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(trailer);
        if (length > SaveCodec.MaximumBytes) throw new InvalidDataException("saveTooLarge");
        using var gzip = new GZipStream(file, CompressionMode.Decompress, leaveOpen: true);
        try
        {
            var bytes = new byte[(int)length]; gzip.ReadExactly(bytes);
            return gzip.ReadByte() < 0 ? bytes : throw new InvalidDataException("invalidSave");
        }
        catch (EndOfStreamException ex) { throw new InvalidDataException("invalidSave", ex); }
    }
    public async Task Write(string id, ReadOnlyMemory<byte> bytes)
    {
        _ = PlainPath(id);
        await writes.WaitAsync();
        try
        {
            if (id != Checkpoint && !Exists(id)) RequireFreeSlot();
            await Replace(id, bytes);
        }
        finally { writes.Release(); }
    }
    /// <summary>Writes a save to a new slot after all others; returns its ID.</summary>
    public async Task<string> WriteNew(ReadOnlyMemory<byte> bytes)
    {
        await writes.WaitAsync();
        try
        {
            RequireFreeSlot();
            var id = SlotId(SlotNumbers().DefaultIfEmpty().Max() + 1);
            await Replace(id, bytes);
            return id;
        }
        finally { writes.Release(); }
    }
    /// <summary>Removes a manual slot. The checkpoint belongs to the server and cannot be deleted.</summary>
    public async Task Delete(string id)
    {
        if (SlotNumber(id) == 0) throw new InvalidDataException("invalidSlot");
        await writes.WaitAsync();
        try
        {
            if (!Exists(id)) throw new FileNotFoundException();
            // Both files, or the older one would come back as this slot.
            var plain = PlainPath(id);
            File.Delete(plain); File.Delete(plain + ".gz");
            lock (previews) previews.Remove(id);
        }
        finally { writes.Release(); }
    }
    // Under the writes semaphore.
    private async Task Replace(string id, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length > SaveCodec.MaximumBytes) throw new InvalidDataException("saveTooLarge");
        var plain = PlainPath(id);
        var packed = id != Checkpoint;
        var temporary = Path.Combine(directory, ".save-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            // Every write goes to the disk at once, so the many small ones of the compressor are collected.
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                packed ? 1 << 20 : 4096, FileOptions.WriteThrough))
            {
                if (packed)
                    await Task.Run(() => { using var gzip = new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true); gzip.Write(bytes.Span); });
                else await file.WriteAsync(bytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, packed ? plain + ".gz" : plain, overwrite: true);
            lock (previews) previews.Remove(id);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        // The older plain file of this slot. If it stays, the newer one still counts.
        if (packed) try { File.Delete(plain); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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
