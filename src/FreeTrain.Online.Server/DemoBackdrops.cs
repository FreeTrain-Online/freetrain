using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

public sealed class DemoCameraWaypointOptions
{
    public double X { get; init; }
    public double Y { get; init; }
    public double? Z { get; init; }
    public double Zoom { get; init; } = 1.0;
    public int DwellMs { get; init; } = 2000;
}

public sealed class DemoCameraOptions
{
    /// <summary>Panning speed in map tiles per second between waypoints.</summary>
    public double Speed { get; init; } = 2.0;
    /// <summary>How the tour repeats: "fade", "cycle", or "pingPong".</summary>
    public string Loop { get; init; } = "fade";
    public DemoCameraWaypointOptions[] Waypoints { get; init; } = [];
}

public sealed class DemoBackdropEntryOptions
{
    public string? Id { get; init; }
    public string SavePath { get; init; } = "";
    public string Season { get; init; } = "spring";
    public bool Night { get; init; }
    public int? HeightCut { get; init; }
    public int? MotionMinutes { get; init; }
    public int? MsPerMinute { get; init; }
    public DemoCameraOptions? Camera { get; init; }
}

public sealed class DemoBackdropsOptions
{
    public const string Section = "FreeTrainOnline:DemoBackdrops";
    public bool Enabled { get; init; } = true;
    /// <summary>Optional path to a JSON file matching this configuration shape.</summary>
    public string? ConfigPath { get; init; }
    /// <summary>Default simulated minutes of train motion recorded at startup (0 = static trains).</summary>
    public int MotionMinutes { get; init; } = 900;
    /// <summary>Real-time milliseconds per simulated minute during playback (default 50 = 1x live speed).</summary>
    public int MsPerMinute { get; init; } = 50;
    public DemoBackdropEntryOptions[] Entries { get; init; } = [];
}

public sealed record DemoCameraWaypointRead(double X, double Y, double Z, double Zoom, int DwellMs);
public sealed record DemoCameraRead(double Speed, string Loop, DemoCameraWaypointRead[] Waypoints);
public sealed record DemoManifestEntryRead(
    string Id,
    string Url,
    string Sha256,
    int Bytes,
    string Season,
    bool Night,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? HeightCut,
    DemoCameraRead Camera);
public sealed record DemoManifestRead(DemoManifestEntryRead[] Entries);
public sealed record DemoMotionRead(int DurationMinutes, int MsPerMinute, TrainMotionStepRead[] Steps);
public sealed record DemoBackdropPayloadRead(
    int SchemaVersion,
    SnapshotMessage Snapshot,
    PackedTerrainRead PackedTerrain,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DemoMotionRead? Motion);

/// <summary>
/// Prepares visual-only snapshots and boot-time recorded train motion clips from real FTO Save 16 files
/// restricted to core bundled plugins only. Pre-compressed and content-addressed for immutable browser caching.
/// </summary>
public sealed class DemoBackdropRegistry
{
    public const int MaximumVisualBytes = 16 * 1024 * 1024;
    public const int WarnVisualBytes = 6 * 1024 * 1024;
    public const int MaximumMotionMinutes = 3600;
    private static readonly string[] ValidSeasons = ["spring", "summer", "autumn", "winter"];
    private static readonly string[] ValidLoops = ["fade", "cycle", "pingPong"];
    private static readonly JsonSerializerOptions ConfigJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Dictionary<string, byte[]> payloads;
    private readonly ConcurrentDictionary<(string Hash, string Encoding), byte[]> compressedCache = new();
    public DemoManifestRead Manifest { get; }

    public static DemoBackdropRegistry Empty { get; } = new(new([]), new(StringComparer.Ordinal));

    private DemoBackdropRegistry(DemoManifestRead manifest, Dictionary<string, byte[]> payloads)
    {
        Manifest = manifest;
        this.payloads = payloads;
    }

    public byte[]? ReadPayload(string hash, IEnumerable<string?> acceptEncodingHeaders, out string? contentEncoding)
    {
        contentEncoding = null;
        if (!payloads.TryGetValue(hash, out var data)) return null;
        var preferred = PluginRegistryHolder.SelectEncoding(acceptEncodingHeaders);
        if (preferred == null || data.Length < 1024) return data;
        var compressed = compressedCache.GetOrAdd((hash, preferred), static (_, state) => Compress(state.Data, state.Encoding), (Data: data, Encoding: preferred));
        if (compressed.Length >= data.Length) return data;
        contentEncoding = preferred;
        return compressed;
    }

    private static byte[] Compress(byte[] data, string encoding)
    {
        using var output = new MemoryStream();
        if (encoding == "br")
        {
            using var brotli = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true);
            brotli.Write(data, 0, data.Length);
        }
        else
        {
            using var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
            gzip.Write(data, 0, data.Length);
        }
        return output.ToArray();
    }

    public static DemoBackdropRegistry Load(DemoBackdropsOptions options, ILogger? logger = null)
    {
        if (!options.Enabled) return Empty;
        var baseDir = Directory.GetCurrentDirectory();
        var effective = options;
        if (!string.IsNullOrWhiteSpace(options.ConfigPath))
        {
            var configPath = Path.GetFullPath(options.ConfigPath, baseDir);
            if (!File.Exists(configPath))
            {
                logger?.LogWarning("Demo backdrop config file not found at {Path}; falling back to bundled default.", configPath);
            }
            else
            {
                var parsed = JsonSerializer.Deserialize<DemoBackdropsOptions>(File.ReadAllText(configPath), ConfigJson)
                    ?? throw new InvalidOperationException($"Empty demo backdrop config at {configPath}.");
                effective = parsed;
                baseDir = Path.GetDirectoryName(configPath) ?? baseDir;
                if (!effective.Enabled) return Empty;
            }
        }

        var entries = effective.Entries;
        if (entries.Length == 0)
        {
            var defaultPath = LocateDefaultShowcaseSave();
            if (defaultPath == null)
            {
                logger?.LogWarning("Bundled default demo showcase map was not found; demo backdrops disabled.");
                return Empty;
            }
            entries = [DefaultShowcaseEntry(defaultPath)];
        }

        var manifestEntries = new List<DemoManifestEntryRead>(entries.Length);
        var payloadMap = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            var rawId = string.IsNullOrWhiteSpace(entry.Id)
                ? Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(entry.SavePath))
                : entry.Id.Trim();
            if (string.IsNullOrWhiteSpace(rawId)) rawId = $"backdrop-{i + 1}";
            var id = rawId;
            for (var n = 2; !usedIds.Add(id); n++) id = $"{rawId}-{n}";

            try
            {
                var savePath = Path.GetFullPath(entry.SavePath, baseDir);
                var prepared = PrepareEntry(id, entry, savePath, effective.MotionMinutes, effective.MsPerMinute, logger);
                manifestEntries.Add(prepared.Manifest);
                payloadMap[prepared.Manifest.Sha256] = prepared.Bytes;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Skipping demo backdrop '{Id}' ({SavePath}): {Reason}", id, entry.SavePath, ex.Message);
            }
        }

        // If admin-configured entries all failed, fall back to the bundled default so the gate stays visual.
        if (manifestEntries.Count == 0 && effective.Entries.Length > 0 && LocateDefaultShowcaseSave() is { } fallbackPath)
        {
            try
            {
                var fallback = PrepareEntry("default", DefaultShowcaseEntry(fallbackPath), fallbackPath, effective.MotionMinutes, effective.MsPerMinute, logger);
                manifestEntries.Add(fallback.Manifest);
                payloadMap[fallback.Manifest.Sha256] = fallback.Bytes;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Bundled default demo backdrop fallback failed: {Reason}", ex.Message);
            }
        }

        return new(new(manifestEntries.ToArray()), payloadMap);
    }

    public static (DemoManifestEntryRead Manifest, byte[] Bytes) PrepareFromSaveBytes(
        string id,
        ReadOnlySpan<byte> saveBytes,
        DemoBackdropEntryOptions entry,
        int defaultMotionMinutes = 900,
        int defaultMsPerMinute = 50,
        ILogger? logger = null)
    {
        var season = (entry.Season ?? "spring").Trim().ToLowerInvariant();
        if (!ValidSeasons.Contains(season))
            throw new InvalidOperationException($"Invalid demo backdrop season '{entry.Season}'.");
        var motionMinutes = Math.Clamp(entry.MotionMinutes ?? defaultMotionMinutes, 0, MaximumMotionMinutes);
        var msPerMinute = Math.Clamp(entry.MsPerMinute ?? defaultMsPerMinute, 10, 500);

        // Enforce core bundled plugin assets only: optional packs are deliberately excluded.
        var loaded = SaveCodec.ReadWorld(
            saveBytes,
            terrainResolver: (ruleset, contentVersion, packs) =>
                TerrainProfiles.Bundled.Covers(ruleset, contentVersion, packs) ? TerrainProfiles.Bundled : null,
            railwayResolver: (ruleset, contentVersion, packs) =>
                ruleset == ProtocolIdentity.MixedRuleset && contentVersion == ProtocolIdentity.MixedContent &&
                RailwayProfiles.Bundled.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, packs)
                    ? RailwayProfiles.Bundled : null);

        if (loaded.Reference != null)
            throw new InvalidOperationException("Legacy reference worlds are not supported as demo backdrops.");

        SnapshotMessage snapshot;
        PackedTerrainRead packedTerrain;
        DemoMotionRead? motion = null;
        int width, height, levels, waterLevel;
        List<Location> interestPoints = [];

        if (loaded.Mixed is { } mixed)
        {
            var world = mixed.World;
            width = world.Terrain.Space.HorizontalSize;
            height = world.Terrain.Space.VerticalSize;
            levels = world.Terrain.Space.Levels;
            waterLevel = world.Terrain.WaterLevel;

            foreach (var v in world.Voxels) interestPoints.Add(v.Position);
            if (interestPoints.Count == 0 && world.City != null)
                foreach (var s in world.City.State.Structures) interestPoints.Add(s.Location);

            // Capture t=0 live snapshot BEFORE stepping the throwaway simulation.
            // LiveSnapshot already omits the accounting journal and city heat buffers;
            // widen requiredPacks to the server's active set (W1) so bundled-only demo maps
            // validate cleanly even when optional packs are enabled on the server.
            var live = MixedWire.LiveSnapshot(mixed, epoch: 1);
            var activePacks = ContentProfiles.Active.Terrain.Packs
                .Select(p => new RequiredPackRead(p.Id, p.Version)).ToArray();
            var visualMixed = live.LiveMixed! with
            {
                Rescues = [],
                Waiting = null,
            };
            packedTerrain = PackedTerrain.Capture(mixed.CaptureTerrain());
            var railwayEntities = MixedWire.RailwayEntities(world);
            snapshot = live with
            {
                WorldEpoch = 1,
                Paused = true,
                RequiredPacks = activePacks,
                Terrain = null,
                Entities = railwayEntities,
                LiveMixed = visualMixed,
            };

            if (motionMinutes > 0 && (world.Fleet?.Trains.Any(t => t.State != TrainOperationalState.Unplaced) ?? false))
                motion = RecordDemoMotion(mixed, motionMinutes, msPerMinute, logger);
        }
        else if (loaded.Terrain is { } terrain)
        {
            width = terrain.World.Space.HorizontalSize;
            height = terrain.World.Space.VerticalSize;
            levels = terrain.World.Space.Levels;
            waterLevel = terrain.World.WaterLevel;

            packedTerrain = PackedTerrain.Capture(terrain);
            var full = TerrainWire.Snapshot(terrain, epoch: 1);
            var activePacks = ContentProfiles.Active.Terrain.Packs
                .Select(p => new RequiredPackRead(p.Id, p.Version)).ToArray();
            snapshot = full with
            {
                WorldEpoch = 1,
                Paused = true,
                RequiredPacks = activePacks,
                Terrain = null,
                Entities = [],
            };
        }
        else
        {
            throw new InvalidOperationException("Unsupported save format for demo backdrop.");
        }

        var heightCut = entry.HeightCut is { } cut ? Math.Clamp(cut, 0, levels - 1) : (int?)null;
        var camera = BuildCamera(entry.Camera, width, height, waterLevel, interestPoints);

        var payload = new DemoBackdropPayloadRead(1, snapshot, packedTerrain, motion);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, NetworkSession.Json);
        if (bytes.Length > MaximumVisualBytes)
            throw new InvalidOperationException($"Demo backdrop '{id}' visual payload ({bytes.Length / 1024} KB) exceeds maximum ({MaximumVisualBytes / 1024} KB).");
        if (bytes.Length > WarnVisualBytes || width > 256 || height > 256)
            logger?.LogWarning("Demo backdrop '{Id}' is large ({Width}x{Height}, {KB} KB uncompressed); smaller showcase maps load faster on the login screen.",
                id, width, height, bytes.Length / 1024);

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var manifest = new DemoManifestEntryRead(id, $"/api/demo/{sha256}.json", sha256, bytes.Length, season, entry.Night, heightCut, camera);
        logger?.LogInformation("Prepared demo backdrop '{Id}' ({Width}x{Height}, {KB} KB visual, {Steps} train motion steps, {Waypoints} camera waypoints)",
            id, width, height, bytes.Length / 1024, motion?.Steps.Length ?? 0, camera.Waypoints.Length);
        return (manifest, bytes);
    }

    private static (DemoManifestEntryRead Manifest, byte[] Bytes) PrepareEntry(
        string id,
        DemoBackdropEntryOptions entry,
        string savePath,
        int defaultMotionMinutes,
        int defaultMsPerMinute,
        ILogger? logger)
    {
        if (!File.Exists(savePath)) throw new FileNotFoundException("Demo save file not found.", savePath);
        var saveBytes = ReadSaveFileBytes(savePath);
        return PrepareFromSaveBytes(id, saveBytes, entry, defaultMotionMinutes, defaultMsPerMinute, logger);
    }

    private static byte[] ReadSaveFileBytes(string path)
    {
        if (path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            using var file = File.OpenRead(path);
            using var gz = new GZipStream(file, CompressionMode.Decompress);
            return ReadBounded(gz, SaveCodec.MaximumBytes);
        }
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var jsonEntry = zip.Entries.SingleOrDefault(e => e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("Demo zip archive must contain exactly one .json save file.");
            using var stream = jsonEntry.Open();
            return ReadBounded(stream, SaveCodec.MaximumBytes);
        }
        using var raw = File.OpenRead(path);
        return ReadBounded(raw, SaveCodec.MaximumBytes);
    }

    private static byte[] ReadBounded(Stream stream, int maxBytes)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (ms.Length + read > maxBytes) throw new InvalidDataException("Demo save exceeds maximum allowed size.");
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }

    private static DemoMotionRead? RecordDemoMotion(MixedSessionState state, int minutes, int msPerMinute, ILogger? logger)
    {
        var recorder = new TrainMotionRecorder(maxSteps: int.MaxValue, maxCars: int.MaxValue);
        var startMinute = state.Clock.Time.AbsoluteMinute;
        var recordedMinutes = 0;
        for (var m = 0; m < minutes; m++)
        {
            if (!state.CanAdvance) break;
            var before = state.World;
            try
            {
                state.AdvanceOneMinute();
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Demo train motion recording stopped early at minute {Minute}: {Reason}", m, ex.Message);
                break;
            }
            recorder.Record(before, state);
            recordedMinutes = m + 1;
        }
        var rawSteps = recorder.SnapshotSteps();
        if (rawSteps.Length == 0 || recordedMinutes == 0) return null;
        // Re-base step minutes to 0..recordedMinutes so client playback loops cleanly from t = 0.
        var rebased = new TrainMotionStepRead[rawSteps.Length];
        for (var i = 0; i < rawSteps.Length; i++)
        {
            var s = rawSteps[i];
            rebased[i] = s with { Minute = Math.Max(0, s.Minute - startMinute) };
        }
        return new(recordedMinutes, msPerMinute, rebased);
    }

    private static DemoCameraRead BuildCamera(
        DemoCameraOptions? options,
        int width,
        int height,
        int waterLevel,
        List<Location> interestPoints)
    {
        var speed = options?.Speed ?? 2.0;
        if (!double.IsFinite(speed) || speed <= 0 || speed > 50)
            throw new InvalidOperationException($"Invalid demo camera speed {speed}; expected (0, 50].");
        var loop = string.IsNullOrWhiteSpace(options?.Loop) ? "fade" : options.Loop.Trim();
        if (!ValidLoops.Contains(loop))
            throw new InvalidOperationException($"Invalid demo camera loop mode '{loop}'; expected fade, cycle, or pingPong.");

        if (options?.Waypoints is { Length: > 0 } configured)
        {
            var waypoints = configured.Select(w =>
            {
                if (!double.IsFinite(w.X) || !double.IsFinite(w.Y) || (w.Z.HasValue && !double.IsFinite(w.Z.Value)))
                    throw new InvalidOperationException("Demo camera waypoint coordinates must be finite numbers.");
                if (!double.IsFinite(w.Zoom) || w.Zoom < 0.25 || w.Zoom > 4.0)
                    throw new InvalidOperationException($"Invalid demo camera zoom {w.Zoom}; expected [0.25, 4.0].");
                if (w.DwellMs < 0 || w.DwellMs > 60_000)
                    throw new InvalidOperationException($"Invalid demo camera dwellMs {w.DwellMs}; expected [0, 60000].");
                return new DemoCameraWaypointRead(w.X, w.Y, w.Z ?? waterLevel, w.Zoom, w.DwellMs);
            }).ToArray();
            return new(speed, loop, waypoints);
        }

        // Default scenic pan derived automatically from the map's railway/city footprint (or map center).
        var space = new WorldSpace(width, height, 16);
        var center = space.ToLocation(new(width / 2, height / 2, waterLevel));
        if (interestPoints.Count >= 4)
        {
            var minX = interestPoints.Min(p => p.X);
            var maxX = interestPoints.Max(p => p.X);
            var minY = interestPoints.Min(p => p.Y);
            var maxY = interestPoints.Max(p => p.Y);
            var midX = (minX + maxX) / 2.0;
            var midY = (minY + maxY) / 2.0;
            var spanX = Math.Max(4, (maxX - minX) * 0.35);
            var spanY = Math.Max(4, (maxY - minY) * 0.35);
            return new(speed, loop, [
                new(midX - spanX, midY - spanY * 0.5, waterLevel, 1.0, 2500),
                new(midX + spanX, midY - spanY * 0.5, waterLevel, 1.0, 1500),
                new(midX + spanX * 0.5, midY + spanY, waterLevel, 1.0, 1500),
                new(midX - spanX * 0.5, midY + spanY * 0.5, waterLevel, 1.0, 1500),
            ]);
        }
        return new(speed, loop, [new(center.X, center.Y, waterLevel, 1.0, 2500)]);
    }

    private static DemoBackdropEntryOptions DefaultShowcaseEntry(string savePath) => new()
    {
        Id = "default",
        SavePath = savePath,
        Season = "spring",
        Night = false,
        Camera = new DemoCameraOptions
        {
            Speed = 1.5,
            Loop = "fade",
            Waypoints =
            [
                // 1. Downtown Hub: Tokyo Station, skyscrapers, Station Blvd & express/local tracks
                new() { X = 126, Y = 122, Z = 5, Zoom = 1.25, DwellMs = 2800 },
                // 2. Coastal Bay Pier Bridge, waterfront seawall promenade & container port
                new() { X = 112, Y = 144, Z = 5, Zoom = 1.25, DwellMs = 1200 },
                // 3. Elevated Steel Girder Viaduct, Soccer Stadium & Osaka Castle Park
                new() { X = 104, Y = 116, Z = 5, Zoom = 1.25, DwellMs = 1200 },
                // 4. Hillside Commuter Suburbs & forested foothills
                new() { X = 126, Y = 92, Z = 5.5, Zoom = 1.25, DwellMs = 1200 },
                // 5. Countryside Valley: rice paddies, winding creek, greenhouses & rural local line
                new() { X = 158, Y = 132, Z = 5, Zoom = 1.25, DwellMs = 1200 },
            ],
        },
    };

    public static string? LocateDefaultShowcaseSave()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "DemoContent", "default-showcase.json.gz");
        if (File.Exists(bundled)) return bundled;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "content", "demo", "default-showcase.json.gz");
            if (File.Exists(candidate)) return candidate;
        }
        var cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), "content", "demo", "default-showcase.json.gz");
        return File.Exists(cwdCandidate) ? cwdCandidate : null;
    }
}

public static class DemoBackdropEndpoints
{
    public static void MapDemoBackdrops(this WebApplication app)
    {
        var registry = app.Services.GetRequiredService<DemoBackdropRegistry>();
        app.MapGet("/api/demo", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-cache";
            return Results.Json(registry.Manifest, NetworkSession.Json);
        });
        app.MapGet("/api/demo/{hash}.json", (string hash, HttpContext context) =>
        {
            if (hash.Length != 64 || !hash.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
                return Results.NotFound();
            var data = registry.ReadPayload(hash, context.Request.Headers.AcceptEncoding, out var contentEncoding);
            if (data == null) return Results.NotFound();
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            context.Response.Headers.Append("Vary", "Accept-Encoding");
            if (contentEncoding != null) context.Response.Headers.ContentEncoding = contentEncoding;
            return Results.Bytes(data, "application/json");
        });
    }
}
