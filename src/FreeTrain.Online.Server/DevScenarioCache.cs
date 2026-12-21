using System.Security.Cryptography;
using System.Text;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

public sealed class DevScenarioOptions
{
    // Maps the /api/dev/scenarios endpoints (off by default).
    public bool Enabled { get; init; }
    // Where built scenario saves are kept (default: freetrain-dev-scenarios in
    // the system temporary directory). Set to "none" to always build.
    public string? CacheDirectory { get; init; }
}

// Built developer scenario saves, reused while nothing that determines them
// changes. The key covers the request, the save format, the bundled catalog and
// the build identity (MVID) of every assembly the scene is built from. Builds
// are deterministic, so an MVID changes exactly when that assembly's code does,
// and a cached world never comes from older rules or format. A cached file that
// no longer reads is discarded and rebuilt. The newest MaximumEntries are kept.
public sealed class DevScenarioCache(string? directory, ILogger? logger = null)
{
    public const int MaximumEntries = 8;
    public string? Directory => directory;

    public static DevScenarioCache Create(DevScenarioOptions options, ILogger? logger = null) =>
        new(options.CacheDirectory switch
        {
            null or "" => Path.Combine(Path.GetTempPath(), "freetrain-dev-scenarios"),
            "none" => null,
            var path => Path.GetFullPath(path)
        }, logger);

    static readonly string AssemblyBuild = string.Join("\n",
        new[] { typeof(DevScenarios), typeof(MixedSessionState), typeof(TerrainProfiles), typeof(SaveCodec), typeof(WireJson) }
            .Select(t => t.Assembly).Distinct().Select(a => $"{a.GetName().Name} {a.ManifestModule.ModuleVersionId}")
            .Append(PreparedContentCatalog.Bundled.CatalogHash)
            .Append($"save {SaveCodec.Version}"));

    static string BuildKey() => string.Join("\n",
        TerrainProfiles.Active.Packs.Select(p => $"{p.Id} {p.Version}").Append(AssemblyBuild));

    public static string FileName(string size, int seed, bool complete)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"freetrain.dev-scenario/1\n{size}\n{seed}\n{complete}\n{BuildKey()}")))[..16];
        return $"{size}-{seed}-{(complete ? "complete" : "unfinished")}-{key}.json";
    }

    // The scenario's save, and whether it came from the cache.
    public (byte[] Save, bool Cached) Get(string size, int seed, bool complete, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var path = directory == null ? null : Path.Combine(directory, FileName(size, seed, complete));
        if (path != null && Read(path) is {} cached) { progress?.Report(1); return (cached, true); }
        var save = SaveCodec.Write(DevScenarios.Build(size, seed, complete, progress, cancel));
        if (path != null) Store(path, save);
        return (save, false);
    }

    byte[]? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            if (SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed == null) throw new InvalidDataException("notMixed");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            logger?.LogWarning("Discarding cached developer scenario {Path} ({Reason}).", path, ex.Message);
            try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }

    void Store(string path, byte[] save)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            System.IO.Directory.CreateDirectory(directory!);
            File.WriteAllBytes(temporary, save);
            File.Move(temporary, path, overwrite: true);
            foreach (var old in new DirectoryInfo(directory!).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Skip(MaximumEntries))
                old.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning("Could not cache developer scenario {Path} ({Reason}).", path, ex.Message);
            try { File.Delete(temporary); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
