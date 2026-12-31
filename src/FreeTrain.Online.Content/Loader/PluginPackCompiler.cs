using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace FreeTrain.Online.Content.Loader;

public sealed record PreparedMediaRef(string Url, string Sha256, long Bytes);

public sealed record PreparedPackSummary(
    string Id,
    string Version,
    string ContentKey,
    string CacheDirectory,
    string CatalogPath,
    string CatalogHash,
    string PreparedPackJsonPath,
    string PreparedPackHash,
    string ProfilesPath,
    ImmutableArray<PluginLoadIssue> Warnings);

public sealed record CheckResult(
    ImmutableArray<PluginSetManifest> Sets,
    int PluginCount,
    int ContributionCount,
    ImmutableArray<PluginLoadIssue> Errors,
    ImmutableArray<PluginLoadIssue> Warnings)
{
    public bool Ok => Errors.IsEmpty;
}

/// <summary>
/// Single unified C# plugin loader shared by the server and the freetrain-plugins CLI.
/// Reads plugin-set.xml and plugin.xml directly, validates strictly, compiles typed records
/// and render recipes, derives day/night/effect PNGs, and caches under &lt;cache&gt;/&lt;set&gt;/&lt;content-key&gt;/.
/// </summary>
public static partial class PluginPackCompiler
{
    public const string LoaderVersion = "freetrain-plugin-loader/25";
    /// <summary>
    /// Version of what an optional (non-bundled) pack prepares beyond the catalog: GenericStructure
    /// children, profile fragments, browse.json, recipe shards and rules.json. Part of an optional
    /// pack's content key only, so the bundled key, catalog and pinned hashes stay unchanged.
    /// </summary>
    public const string OptionalOutputsVersion = "freetrain-optional-outputs/4";
    private static readonly JsonSerializerOptions PrettyJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly JsonSerializerOptions CompactJson = new(JsonSerializerDefaults.Web);

    // Core-bound engine resources in content/core/res/
    private static readonly (string Resource, string? NightResource)[] CorePictures =
    [
        ("ugslope.png", null),
        ("BridgePier.png", null),
        ("FatPlatform.png", null),
        ("YardChip.png", null),
        // ExAV loads it with loadTimeIndependentSystemSurface: the night does not darken it.
        ("caution.png", "caution.png"),
        ("RailRoads.png", "RailRoads_n.png"),
        ("ConstructionFence.png", null),
        ("ConstructionGround.png", null),
        ("ConstructionBones.png", null),
        ("ConstructionWall.png", null),
        ("Cliff.png", null),
    ];

    private static readonly (string ContribId, string PluginId, string Resource, string ActualFile)[] SpecialRailPictures =
    [
        ("{874B8BFD-1EF4-4828-9C5A-D0EA1049D28D}", "org.kohsuke.freetrain.rail", "BridgeRail.bmp", "BridgeRail.png"),
        ("{874B8BFD-1EF4-4828-9C5A-D0EA1049D28D}", "org.kohsuke.freetrain.rail", "BridgePier.bmp", "BridgePier.png"),
        ("{7FD493FF-D6A7-4a13-A471-FB737641D8A0}", "org.kohsuke.freetrain.rail", "StealSupportedRail.bmp", "StealSupportedRail.png"),
        ("{3E66FC7A-2B58-4182-8A8E-2D5A01BE78E5}", "org.kohsuke.freetrain.rail", "TunnelRail.bmp", "TunnelRail.png"),
        ("{93481807-D998-46d7-B1BE-CB2B5D086D67}", "org.kohsuke.freetrain.rail.garage", "garage.bmp", "garage.png"),
    ];

    public static string LocateCoreDirectory(string? hint = null)
    {
        if (!string.IsNullOrWhiteSpace(hint) && File.Exists(Path.Combine(hint, "CategoryTree.xml")))
            return Path.GetFullPath(hint);
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var direct = Path.Combine(start, "content", "core");
            if (File.Exists(Path.Combine(direct, "CategoryTree.xml"))) return Path.GetFullPath(direct);
            var coreDirect = Path.Combine(start, "CoreContent");
            if (File.Exists(Path.Combine(coreDirect, "CategoryTree.xml"))) return Path.GetFullPath(coreDirect);
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "content", "core");
                if (File.Exists(Path.Combine(candidate, "CategoryTree.xml"))) return candidate;
                dir = dir.Parent;
            }
        }
        throw new DirectoryNotFoundException("Could not locate core content directory (content/core/CategoryTree.xml).");
    }

    public static string LocateBundledPluginsDirectory(string? hint = null)
    {
        if (!string.IsNullOrWhiteSpace(hint) && File.Exists(Path.Combine(hint, "plugin-set.xml")))
            return Path.GetFullPath(hint);
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var direct = Path.Combine(start, "plugins");
            if (File.Exists(Path.Combine(direct, "plugin-set.xml"))) return Path.GetFullPath(direct);
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "plugins");
                if (File.Exists(Path.Combine(candidate, "plugin-set.xml"))) return candidate;
                dir = dir.Parent;
            }
        }
        throw new DirectoryNotFoundException("Could not locate bundled plugins directory (plugins/plugin-set.xml).");
    }

    /// <summary>
    /// Computes the content key = SHA-256 of the loader version + every source byte in the set
    /// (plus core geometry/category/res bytes for the bundled set and the identities of reference packs).
    /// </summary>
    public static string ComputeContentKey(
        string setRoot, string? coreDirForBundled = null, IReadOnlyList<PreparedPackSummary>? referencePacks = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Feed(string label, byte[] data)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(label + "\0"));
            hash.AppendData(data);
            hash.AppendData("\n"u8);
        }

        Feed("loader", Encoding.UTF8.GetBytes(LoaderVersion));
        // Optional-pack outputs evolve without changing the bundled key (and so its catalog bytes).
        if (coreDirForBundled == null) Feed("optional-outputs", Encoding.UTF8.GetBytes(OptionalOutputsVersion));
        var rootFull = Path.GetFullPath(setRoot);
        foreach (var file in EnumerateSourceFiles(rootFull))
        {
            var rel = Path.GetRelativePath(rootFull, file).Replace('\\', '/');
            Feed("set:" + rel, File.ReadAllBytes(file));
        }
        if (coreDirForBundled != null)
        {
            var coreFull = Path.GetFullPath(coreDirForBundled);
            foreach (var file in EnumerateSourceFiles(coreFull))
            {
                var rel = Path.GetRelativePath(coreFull, file).Replace('\\', '/');
                Feed("core:" + rel, File.ReadAllBytes(file));
            }
        }
        if (referencePacks != null)
            foreach (var pack in referencePacks)
                Feed("reference:" + pack.Id, Encoding.UTF8.GetBytes(pack.ContentKey));

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static IEnumerable<string> EnumerateSourceFiles(string root)
    {
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith('.') && !f.Contains($"{Path.DirectorySeparatorChar}."))
            .OrderBy(f => Path.GetRelativePath(root, f).Replace('\\', '/'), StringComparer.Ordinal);
    }

    /// <summary>
    /// Validates one or more plugin sets without starting a server or writing cache outputs.
    /// Reports all errors and out-of-bounds crop warnings with exact file, line, and contribution IDs.
    /// </summary>
    public static CheckResult CheckSets(IReadOnlyList<string> setDirectories, string? coreDirectory = null)
    {
        var coreDir = LocateCoreDirectory(coreDirectory);
        var categories = CategoryTree.Load(Path.Combine(coreDir, "CategoryTree.xml"));
        var errors = new List<PluginLoadIssue>();
        var warnings = new List<PluginLoadIssue>();
        var sets = new List<PluginSetManifest>();
        var allPluginIds = new HashSet<string>(StringComparer.Ordinal);
        var allContribIds = new HashSet<string>(StringComparer.Ordinal);
        var allPictures = new Dictionary<string, CompiledPicture>(StringComparer.Ordinal);
        var allAssetDims = new Dictionary<string, (int Width, int Height)>(StringComparer.Ordinal);
        var allDefs = new Dictionary<string, TypedContribution>(StringComparer.Ordinal);
        var allRecipes = new Dictionary<string, CompiledRecipe>(StringComparer.Ordinal);
        int pluginCount = 0, contribCount = 0;

        foreach (var rawDir in setDirectories)
        {
            PluginSetManifest set;
            try
            {
                set = PluginXmlParser.ParsePluginSet(rawDir);
                sets.Add(set);
            }
            catch (Exception ex)
            {
                errors.Add(new("error", Path.Combine(rawDir, "plugin-set.xml"), null, null, ex.Message));
                continue;
            }

            var isBundled = set.Id == PreparedContentCatalog.BundledPackId;
            PluginXmlParser.CheckDirectoryCaseCollisions(set.RootDirectory, errors);

            var discovered = DiscoverAndParseSet(set, isBundled, categories, allPluginIds, allContribIds, errors);
            var ordered = PluginXmlParser.OrderByDependencies(discovered, allPluginIds, errors);
            foreach (var p in ordered) allPluginIds.Add(p.Id);
            pluginCount += ordered.Count;

            // Validate images & decode every referenced picture sheet
            if (isBundled)
                RegisterCorePictures(coreDir, ordered, allPictures, allAssetDims, null, errors);

            foreach (var plugin in ordered)
            {
                foreach (var c in plugin.Contributions)
                {
                    contribCount++;
                    allDefs[c.Id] = c;
                    if (c is PictureContributionRecord pic)
                        RegisterPluginPicture(pic.Id, pic.Picture, pic.SourcePath, pic.Line, plugin, !isBundled, allPictures, allAssetDims, null, errors);
                    else
                        RegisterInlinePictureIfPresent(c, plugin, !isBundled, allPictures, allAssetDims, null, errors);
                }
            }
            if (isBundled)
            {
                try { StockMarketLoader.Load(coreDir); }
                catch (Exception ex) { errors.Add(new("error", "core/stockmarket/stockmarket.xml", null, null, ex.Message)); }
            }

            if (errors.Count == 0)
            {
                var compiler = new RenderRecipeCompiler(allPictures, allAssetDims, allDefs, warnings);
                try
                {
                    var compiled = compiler.CompileAll(ordered.SelectMany(p => p.Contributions).ToList(), allRecipes);
                    foreach (var r in compiled) allRecipes[r.Id] = r;
                    if (isBundled)
                    {
                        foreach (var r in compiler.CompileSystemGeometry(Path.Combine(coreDir, "system-geometry.json")))
                            allRecipes[r.Id] = r;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(new("error", set.RootDirectory, null, null, ex.Message));
                }
            }
        }

        return new CheckResult(sets.ToImmutableArray(), pluginCount, contribCount, errors.ToImmutableArray(), warnings.ToImmutableArray());
    }

    /// <summary>
    /// Prepares a plugin set into &lt;cacheRoot&gt;/&lt;set-id&gt;/&lt;content-key&gt;/, reusing an existing valid cache entry if present.
    /// </summary>
    public static PreparedPackSummary PrepareSet(
        string setDirectory,
        string cacheRoot,
        string? coreDirectory = null,
        string? readOnlyCacheRoot = null,
        IReadOnlyList<PreparedPackSummary>? referencePacks = null)
    {
        var coreDir = LocateCoreDirectory(coreDirectory);
        var set = PluginXmlParser.ParsePluginSet(setDirectory);
        var isBundled = set.Id == PreparedContentCatalog.BundledPackId;
        var contentKey = ComputeContentKey(set.RootDirectory, isBundled ? coreDir : null, referencePacks);

        // Check pre-warmed read-only cache first, then writable cache
        foreach (var candidateRoot in new[] { readOnlyCacheRoot, cacheRoot })
        {
            if (string.IsNullOrWhiteSpace(candidateRoot)) continue;
            var cachedDir = Path.Combine(Path.GetFullPath(candidateRoot), set.Id, contentKey);
            if (TryLoadValidCachedSummary(cachedDir, set.Id, set.Version, contentKey, out var cached))
            {
                WriteLatestPointer(cacheRoot, cached!);
                try { Directory.SetLastWriteTimeUtc(cachedDir, DateTime.UtcNow); } // In use: see PruneOldVersions.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* read-only cache */ }
                return cached!;
            }
        }

        // Cache miss: build full prepared pack into a temp dir and atomically move into place
        var categories = CategoryTree.Load(Path.Combine(coreDir, "CategoryTree.xml"));
        var errors = new List<PluginLoadIssue>();
        var warnings = new List<PluginLoadIssue>();
        PluginXmlParser.CheckDirectoryCaseCollisions(set.RootDirectory, errors);

        var externalPluginIds = new HashSet<string>(StringComparer.Ordinal);
        var externalContribIds = new HashSet<string>(StringComparer.Ordinal);
        var pictures = new Dictionary<string, CompiledPicture>(StringComparer.Ordinal);
        var assetDims = new Dictionary<string, (int Width, int Height)>(StringComparer.Ordinal);
        var sourceBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, TypedContribution>(StringComparer.Ordinal);
        var externalRecipes = new Dictionary<string, CompiledRecipe>(StringComparer.Ordinal);
        var referenceSurfaces = new Dictionary<string, (PreparedPackSummary Pack, PreparedMediaRef Image, string SourcePath)>(StringComparer.Ordinal);

        if (referencePacks != null)
        {
            foreach (var rp in referencePacks)
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(rp.CatalogPath));
                foreach (var p in doc.RootElement.GetProperty("plugins").EnumerateArray())
                    externalPluginIds.Add(p.GetProperty("id").GetString()!);
                foreach (var c in doc.RootElement.GetProperty("contributions").EnumerateArray())
                {
                    var id = c.GetProperty("id").GetString()!;
                    externalContribIds.Add(id);
                    if (c.GetProperty("type").GetString() == "ColorLibrary" && c.TryGetProperty("colors", out var colors))
                    {
                        definitions.Add(id, new ColorLibraryContributionRecord(
                            id, c.GetProperty("pluginId").GetString()!, c.GetProperty("sourcePath").GetString()!,
                            0, c.GetProperty("name").GetString()!,
                            colors.EnumerateArray().Select(rgb => (rgb[0].GetByte(), rgb[1].GetByte(), rgb[2].GetByte())).ToImmutableArray()));
                    }
                }

                var dimensions = doc.RootElement.GetProperty("assets").EnumerateArray()
                    .Where(a => a.TryGetProperty("width", out _))
                    .ToDictionary(a => a.GetProperty("path").GetString()!,
                        a => (a.GetProperty("width").GetInt32(), a.GetProperty("height").GetInt32()), StringComparer.Ordinal);
                string RegisterSurface(JsonElement surface)
                {
                    var path = surface.GetProperty("path").GetString()!;
                    var image = surface.GetProperty("image").Deserialize<PreparedMediaRef>(CompactJson)!;
                    referenceSurfaces.TryAdd(image.Url, (rp, image, path));
                    assetDims.TryAdd(image.Url, dimensions[path]);
                    return image.Url;
                }

                foreach (var pic in doc.RootElement.GetProperty("pictures").EnumerateArray())
                {
                    var id = pic.GetProperty("id").GetString()!;
                    var variants = pic.GetProperty("variants").EnumerateArray().Select(v =>
                        new CompiledPictureVariant(v.GetProperty("season").GetString()!,
                            RegisterSurface(v.GetProperty("day")), v.GetProperty("day").GetProperty("treatment").GetString()!,
                            RegisterSurface(v.GetProperty("night")), v.GetProperty("night").GetProperty("treatment").GetString()!))
                        .ToImmutableArray();
                    pictures.TryAdd(id, new CompiledPicture(id, pic.GetProperty("pluginId").GetString()!, variants));
                }
            }
        }

        var discovered = DiscoverAndParseSet(set, isBundled, categories, externalPluginIds, externalContribIds, errors);
        var ordered = PluginXmlParser.OrderByDependencies(discovered, externalPluginIds, errors);

        if (isBundled)
            RegisterCorePictures(coreDir, ordered, pictures, assetDims, sourceBytes, errors);

        foreach (var plugin in ordered)
        {
            foreach (var c in plugin.Contributions)
            {
                definitions[c.Id] = c;
                if (c is PictureContributionRecord pic)
                    RegisterPluginPicture(pic.Id, pic.Picture, pic.SourcePath, pic.Line, plugin, !isBundled, pictures, assetDims, sourceBytes, errors);
                else
                    RegisterInlinePictureIfPresent(c, plugin, !isBundled, pictures, assetDims, sourceBytes, errors);
            }
        }

        StockMarketLoader.StockMarketLoadResult? stockMarket = null;
        if (isBundled)
        {
            try { stockMarket = StockMarketLoader.Load(coreDir); }
            catch (Exception ex) { errors.Add(new("error", "core/stockmarket/stockmarket.xml", null, null, ex.Message)); }
        }

        if (errors.Count > 0) throw new PluginLoadException(errors);

        var compiler = new RenderRecipeCompiler(pictures, assetDims, definitions, warnings);
        var allContribs = ordered.SelectMany(p => p.Contributions).ToList();
        var recipes = compiler.CompileAll(allContribs, externalRecipes);
        if (isBundled)
            recipes.AddRange(compiler.CompileSystemGeometry(Path.Combine(coreDir, "system-geometry.json")));

        var finalDir = Path.Combine(Path.GetFullPath(cacheRoot), set.Id, contentKey);
        Directory.CreateDirectory(Path.GetDirectoryName(finalDir)!);
        var tempDir = finalDir + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(tempDir);

        try
        {
            var urlPrefix = $"/api/content/{set.Id}/{contentKey}/";
            var manifestFiles = new Dictionary<string, PluginFile>(StringComparer.Ordinal);

            PreparedMediaRef WriteFile(string relPath, byte[] data, string? contentType = null)
            {
                var full = Path.Combine(tempDir, relPath.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, data);
                var sha = Sha256Hex(data);
                manifestFiles[relPath] = new PluginFile(sha, data.Length, contentType);
                return new PreparedMediaRef(urlPrefix + relPath, sha, data.Length);
            }

            // 1. Copy notices
            var noticesOut = new List<PluginNotice>();
            foreach (var noticeRel in set.NoticePaths)
            {
                var src = PluginXmlParser.ResolveSafeFile(set.RootDirectory, noticeRel, "plugin-set.xml");
                var bytes = File.ReadAllBytes(src);
                var destRel = "notices/" + noticeRel;
                var m = WriteFile(destRel, bytes, "text/plain; charset=utf-8");
                noticesOut.Add(new PluginNotice(noticeRel, m.Url, m.Sha256));
            }

            // 2. Decode and derive day/night/effect PNGs and alpha masks
            var decodedCache = new Dictionary<string, DecodedImage>(StringComparer.Ordinal);
            DecodedImage GetDecoded(string path)
            {
                if (!decodedCache.TryGetValue(path, out var img))
                {
                    img = PluginImageCodec.DecodeAuto(sourceBytes[path], requireRgb8Png: false, owner: path);
                    PluginImageCodec.ApplyBundledAdaptations(path, img.Rgb, img.Width, img.Height);
                    decodedCache[path] = img;
                }
                return img;
            }

            byte[] ReadReferenceSurface(PreparedPackSummary pack, PreparedMediaRef image)
            {
                var prefix = $"/api/content/{pack.Id}/{pack.ContentKey}/";
                if (!image.Url.StartsWith(prefix, StringComparison.Ordinal))
                    throw new InvalidDataException($"{pack.Id}: invalid reference picture URL '{image.Url}'.");
                var file = PluginXmlParser.ResolveSafeFile(pack.CacheDirectory, image.Url[prefix.Length..], pack.Id);
                var bytes = File.ReadAllBytes(file);
                if (bytes.LongLength != image.Bytes || Sha256Hex(bytes) != image.Sha256)
                    throw new InvalidDataException($"{pack.Id}: reference picture media changed at '{image.Url}'.");
                return bytes;
            }

            var surfaceCache = new Dictionary<(string Path, bool AutoNight), byte[]>();
            byte[] GetSurface(string path, bool autoNight)
            {
                if (!surfaceCache.TryGetValue((path, autoNight), out var s))
                {
                    if (referenceSurfaces.TryGetValue(path, out var reference))
                    {
                        var (width, height, rgba) = PluginImageCodec.DecodePngRgba(
                            ReadReferenceSurface(reference.Pack, reference.Image), reference.SourcePath);
                        if (assetDims[path] != (width, height))
                            throw new InvalidDataException($"{reference.Pack.Id}: invalid reference picture dimensions for '{reference.SourcePath}'.");
                        s = rgba;
                    }
                    else
                    {
                        var img = GetDecoded(path);
                        s = PluginImageCodec.BuildSurface(img.Rgb, img.Width, img.Height, autoNight);
                    }
                    surfaceCache[(path, autoNight)] = s;
                }
                return s;
            }

            var baseMedia = new Dictionary<(string Path, bool AutoNight), PreparedMediaRef>();
            var assetsJson = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);

            PreparedMediaRef EnsureBaseSurface(string path, bool autoNight)
            {
                if (baseMedia.TryGetValue((path, autoNight), out var existing)) return existing;
                if (referenceSurfaces.TryGetValue(path, out var reference))
                {
                    var prefix = $"/api/content/{reference.Pack.Id}/{reference.Pack.ContentKey}/";
                    var bytes = ReadReferenceSurface(reference.Pack, reference.Image);
                    var destination = $"media/references/{reference.Pack.Id}/{reference.Image.Url[prefix.Length..]}";
                    var media = WriteFile(destination, bytes, "image/png");
                    baseMedia[(path, autoNight)] = media;
                    return media;
                }
                var img = GetDecoded(path);
                var rgba = GetSurface(path, autoNight);
                var pngBytes = PluginImageCodec.EncodeRgbaPng(img.Width, img.Height, rgba);
                var tag = autoNight ? "night" : "day";
                var relPath = $"media/{SanitizeAssetPath(path)}.{tag}.{Sha256Hex(pngBytes)[..16]}.png";
                var m = WriteFile(relPath, pngBytes);
                baseMedia[(path, autoNight)] = m;
                if (!assetsJson.TryGetValue(path, out var assetRec))
                {
                    assetRec = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["path"] = path,
                        ["mediaType"] = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(),
                        ["status"] = "converted-surface",
                        ["width"] = img.Width,
                        ["height"] = img.Height,
                    };
                    assetsJson[path] = assetRec;
                }
                assetRec[tag] = new { url = m.Url, sha256 = m.Sha256, bytes = m.Bytes };
                return m;
            }

            // Ensure all picture variants have base day/night media
            var picturesJson = new List<object>(pictures.Count);
            var pictureJsonById = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var pic in pictures.Values)
            {
                // A reference picture is already registered by its own catalog.
                if (referenceSurfaces.ContainsKey(pic.Variants[0].DayPath)) continue;
                var variantsOut = new List<object>(4);
                foreach (var v in pic.Variants)
                {
                    var dayM = EnsureBaseSurface(v.DayPath, false);
                    var nightAuto = v.NightTreatment == "automatic-night-rgb888-v1";
                    var nightM = EnsureBaseSurface(v.NightPath, nightAuto);
                    variantsOut.Add(new
                    {
                        season = v.Season,
                        day = new { path = v.DayPath, treatment = v.DayTreatment, image = new { url = dayM.Url, sha256 = dayM.Sha256, bytes = dayM.Bytes } },
                        night = new { path = v.NightPath, treatment = v.NightTreatment, image = new { url = nightM.Url, sha256 = nightM.Sha256, bytes = nightM.Bytes } }
                    });
                }
                var pictureJson = new { id = pic.Id, pluginId = pic.PluginId, status = "prepared-picture", variants = variantsOut };
                picturesJson.Add(pictureJson);
                pictureJsonById[pic.Id] = pictureJson;
            }

            // Special bundled sheets: LandProperty.png and SpeedLimit/*SpeedIcon.png
            if (isBundled)
            {
                foreach (var (pid, fname) in new[]
                {
                    ("system", "LandProperty.png"),
                    ("SpeedLimit", "LowSpeedIcon.png"),
                    ("SpeedLimit", "MediumSpeedIcon.png"),
                    ("SpeedLimit", "FastSpeedIcon.png"),
                })
                {
                    var pl = ordered.FirstOrDefault(p => p.Id == pid);
                    if (pl == null) continue;
                    var full = PluginXmlParser.ResolveSafeFile(pl.DirectoryPath, fname, pl.SourcePath);
                    var key = $"plugins/{pid}/{fname}";
                    sourceBytes[key] = File.ReadAllBytes(full);
                    EnsureBaseSurface(key, false);
                    EnsureBaseSurface(key, true);
                }
            }

            // Copy WAV bells and Opus BGM recordings
            var musicTracksJson = new List<object>();
            foreach (var plugin in ordered)
            {
                foreach (var bell in plugin.Contributions.OfType<TrainDepartureBellContributionRecord>())
                {
                    var full = PluginXmlParser.ResolveSafeFile(plugin.DirectoryPath, bell.SoundHref, bell.SourcePath);
                    var bytes = File.ReadAllBytes(full);
                    var rel = $"media/{plugin.Id}/{Path.GetFileName(full)}";
                    var m = WriteFile(rel, bytes, "audio/wav");
                    var assetPath = $"plugins/{plugin.Id}/{bell.SoundHref}";
                    assetsJson[assetPath] = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["path"] = assetPath,
                        ["mediaType"] = "wav",
                        ["status"] = "retained-native",
                        ["author"] = plugin.Author,
                        ["native"] = new { url = m.Url, sha256 = m.Sha256, bytes = m.Bytes }
                    };
                }
                foreach (var bgm in plugin.Contributions.OfType<BgmContributionRecord>())
                {
                    var full = PluginXmlParser.ResolveSafeFile(plugin.DirectoryPath, bgm.Href, bgm.SourcePath);
                    var bytes = File.ReadAllBytes(full);
                    var assetPath = $"plugins/{plugin.Id}/{bgm.Href}";
                    if (bgm.Recording is not { } recording)
                    {
                        assetsJson[assetPath] = new(StringComparer.Ordinal)
                        {
                            ["path"] = assetPath, ["mediaType"] = "mid", ["status"] = "retained-midi",
                            ["native"] = new { sha256 = Sha256Hex(bytes), bytes = bytes.Length }
                        };
                        continue;
                    }

                    var m = WriteFile($"media/{plugin.Id}/bgm/{bgm.Href}", bytes, "audio/ogg");
                    if (m.Sha256 != recording.Sha256 || m.Bytes != recording.Bytes)
                        throw new PluginLoadException([new("error", bgm.SourcePath, bgm.Line, bgm.Id,
                            $"BGM recording '{bgm.Href}' changed during preparation.")]);
                    assetsJson[assetPath] = new(StringComparer.Ordinal)
                    {
                        ["path"] = assetPath, ["mediaType"] = "opus", ["status"] = "retained-native", ["native"] = m
                    };
                    musicTracksJson.Add(new
                    {
                        id = bgm.Id, pluginId = plugin.Id, url = m.Url, sha256 = m.Sha256, bytes = m.Bytes,
                        periodFrames = recording.PeriodFrames, marginFrames = recording.MarginFrames,
                        renderer = recording.Renderer, rendererVersion = recording.RendererVersion,
                        bank = recording.Bank
                    });
                }
            }

            // Copy color scheme tiles unchanged: UI art has no color key and no night variant. The browser puts
            // these URLs in CSS, so their names come from the hash and never need escaping.
            var tileUrls = new Dictionary<(string PluginId, string Src), string>();
            foreach (var plugin in ordered)
                foreach (var src in plugin.Contributions.OfType<ColorSchemeContributionRecord>().SelectMany(s => s.Tiles.Values).Distinct(StringComparer.Ordinal))
                {
                    var bytes = File.ReadAllBytes(PluginXmlParser.ResolveSafeFile(plugin.DirectoryPath, src, plugin.SourcePath));
                    tileUrls[(plugin.Id, src)] = WriteFile($"media/tiles/{Sha256Hex(bytes)[..16]}.png", bytes, "image/png").Url;
                }

            // Render effect surfaces & alpha masks
            var surfaceSets = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var masks = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var effectMediaCache = new Dictionary<string, PreparedMediaRef>(StringComparer.Ordinal);
            var maskCache = new Dictionary<string, string>(StringComparer.Ordinal);

            string EnsureSurfaceSet(string pictureId, SpriteEffect fx)
            {
                var fxJson = SerializeEffect(fx);
                var setId = Sha256Hex(Encoding.UTF8.GetBytes(pictureId + "|" + fxJson));
                if (surfaceSets.ContainsKey(setId)) return setId;

                var pic = pictures[pictureId];
                var bindings = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var v in pic.Variants)
                {
                    foreach (var (mode, path, autoNight) in new[] { ("day", v.DayPath, false), ("night", v.NightPath, v.NightTreatment == "automatic-night-rgb888-v1") })
                    {
                        PreparedMediaRef media;
                        var (width, height) = assetDims[path];
                        var sourcePath = referenceSurfaces.TryGetValue(path, out var reference) ? reference.SourcePath : path;
                        if (fx.Kind == "simple")
                        {
                            media = EnsureBaseSurface(path, autoNight);
                        }
                        else
                        {
                            var cacheKey = $"{path}|{autoNight}|{mode}|{fxJson}";
                            if (!effectMediaCache.TryGetValue(cacheKey, out media!))
                            {
                                var rgba = PluginImageCodec.ApplyEffect(GetSurface(path, autoNight), fx, mode == "night");
                                var pngBytes = PluginImageCodec.EncodeRgbaPng(width, height, rgba);
                                var tag = "effect-" + Sha256Hex(Encoding.UTF8.GetBytes(cacheKey))[..16];
                                var rel = $"media/{SanitizeAssetPath(sourcePath)}.{tag}.png";
                                media = WriteFile(rel, pngBytes);
                                effectMediaCache[cacheKey] = media;
                            }
                        }
                        bindings[$"{v.Season}/{mode}"] = new
                        {
                            image = new { url = media.Url, sha256 = media.Sha256, bytes = media.Bytes },
                            width,
                            height,
                            sourcePath
                        };
                    }
                }
                surfaceSets[setId] = bindings;
                return setId;
            }

            foreach (var recipe in recipes)
            {
                foreach (var frame in recipe.Frames)
                {
                    if (frame.Status == "invisible" || frame.PictureId == null || frame.Rectangle == null) continue;
                    frame.SurfaceSet = EnsureSurfaceSet(frame.PictureId, frame.Effect);
                    frame.BaseSurfaceSet = EnsureSurfaceSet(frame.PictureId, SpriteEffect.Simple);
                    frame.Masks = new Dictionary<string, string>(StringComparer.Ordinal);
                    var pic = pictures[frame.PictureId];
                    int rx = frame.Rectangle[0], ry = frame.Rectangle[1], rw = frame.Rectangle[2], rh = frame.Rectangle[3];
                    foreach (var v in pic.Variants)
                    {
                        foreach (var (mode, path, autoNight) in new[] { ("day", v.DayPath, false), ("night", v.NightPath, v.NightTreatment == "automatic-night-rgb888-v1") })
                        {
                            var key = $"{v.Season}/{mode}";
                            if (frame.InvalidVariants?.Contains(key) == true) continue;
                            var cropKey = $"{path}|{autoNight}|{rx},{ry},{rw},{rh}";
                            if (!maskCache.TryGetValue(cropKey, out var maskId))
                            {
                                var rows = PluginImageCodec.BuildAlphaRows(GetSurface(path, autoNight), assetDims[path].Width, rx, ry, rw, rh);
                                maskId = Sha256Hex(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rows, CompactJson)));
                                masks[maskId] = rows;
                                maskCache[cropKey] = maskId;
                            }
                            frame.Masks[key] = maskId;
                        }
                    }
                }
            }

            // 3. Serialize catalog.json (typed + browser-compatible prepared pack)
            var localizationsOut = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var p in ordered)
            {
                if (p.Localizations == null) continue;
                localizationsOut[p.Id] = new
                {
                    packId = set.Id,
                    sourceRevision = PreparedContentCatalog.SourceRevision,
                    sourceLocale = p.Localizations.SourceLocale,
                    locales = p.Localizations.Locales.ToDictionary(
                        l => l.Key,
                        l => l.Value.ToDictionary(kv => kv.Key, kv => new { source = kv.Value.Source, text = kv.Value.Text }))
                };
            }

            var contributionsJson = allContribs.Select(SerializeTypedContribution).ToArray();
            var recipesJson = recipes.Select(SerializeRecipe).ToArray();
            var catalogObj = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["schemaVersion"] = 2,
                ["packId"] = set.Id,
                ["version"] = set.Version,
                ["contentKey"] = contentKey,
                ["status"] = "prepared; not selected by a world profile",
                ["source"] = new { revision = PreparedContentCatalog.SourceRevision, subtree = "trunk", engineVersion = "2.1.1.12" },
                ["pluginOrder"] = ordered.Select(p => p.Id).ToArray(),
                ["plugins"] = ordered.Select(p => new
                {
                    id = p.Id,
                    path = p.SourcePath,
                    scope = "in-scope",
                    title = p.Title,
                    author = p.Author,
                    homepage = p.Homepage,
                    version = p.Version,
                    dependencies = p.Dependencies.ToArray()
                }).ToArray(),
                ["excluded"] = set.Exclusions.Select(e => new { pluginId = e.PluginId, reason = e.Reason }).ToArray(),
                ["factories"] = ordered.SelectMany(p => p.Factories).Select(f => new
                {
                    id = f.Id,
                    pluginId = f.PluginId,
                    type = f.Type,
                    sourcePath = f.SourcePath,
                    implementation = new { name = f.Implementation },
                    targetName = f.FactoryTargetName,
                    targetImplementation = f.FactoryTargetImplementation,
                    declaration = XmlToRawObject(f.RawXml)
                }).ToArray(),
                ["contributions"] = contributionsJson,
                ["pictures"] = picturesJson,
                ["assets"] = assetsJson.Values.ToArray(),
                ["renderRecipes"] = recipesJson,
                ["surfaceSets"] = surfaceSets,
                ["masks"] = masks,
                ["localizations"] = localizationsOut,
                ["notices"] = noticesOut.Select(n => new { path = n.Path, url = n.Url, sha256 = n.Sha256 }).ToArray(),
                ["musicTracks"] = musicTracksJson,
                ["selections"] = Array.Empty<object>(),
            };
            if (stockMarket != null)
                catalogObj["stockMarket"] = SerializeStockMarket(stockMarket);

            var catalogBytes = JsonSerializer.SerializeToUtf8Bytes(catalogObj, CompactJson);
            var catalogMedia = WriteFile("catalog.json", catalogBytes, "application/json");

            // 4. Generate web client profiles.json directly from typed records (for bundled set)
            var profilesBytes = isBundled
                ? BuildWebProfilesJson(set, ordered, allContribs, recipes, categories, stockMarket, assetsJson, pictures, GetDecoded, GetSurface, baseMedia, tileUrls)
                : BuildOptionalProfilesJson(set, ordered, allContribs, recipes, tileUrls);
            var profilesMedia = WriteFile("profiles.json", profilesBytes, "application/json");
            PreparedMediaRef? browseMedia = null;
            if (!isBundled)
                browseMedia = WriteOptionalOutputs(set, contentKey, ordered, allContribs, contributionsJson, recipes, recipesJson, pictureJsonById,
                    surfaceSets, masks, localizationsOut, noticesOut, musicTracksJson, assetsJson, WriteFile);

            // 5. Write prepared-pack.json
            var preparedPackObj = new
            {
                schemaVersion = 1,
                id = set.Id,
                version = set.Version,
                contentKey,
                loaderVersion = LoaderVersion,
                catalogHash = catalogMedia.Sha256,
                catalogUrl = catalogMedia.Url,
                profilesUrl = profilesMedia.Url,
                profilesHash = profilesMedia.Sha256,
                sourceRevision = isBundled ? PreparedContentCatalog.SourceRevision : set.Version,
                profile = isBundled ? "bundled-v2" : "external-plugin-set",
                credits = set.Credits,
                notices = noticesOut,
                dependencies = Array.Empty<object>(),
                files = manifestFiles
            };
            var preparedPackBytes = browseMedia == null
                ? JsonSerializer.SerializeToUtf8Bytes(preparedPackObj, PrettyJson)
                : WithBrowse(JsonSerializer.SerializeToUtf8Bytes(preparedPackObj, PrettyJson), browseMedia);
            File.WriteAllBytes(Path.Combine(tempDir, "prepared-pack.json"), preparedPackBytes);

            // An existing entry is either another process's identical result or damaged; replace only the latter.
            if (Directory.Exists(finalDir) && !TryLoadValidCachedSummary(finalDir, set.Id, set.Version, contentKey, out _))
                Directory.Delete(finalDir, true);
            if (!Directory.Exists(finalDir))
            {
                try { Directory.Move(tempDir, finalDir); }
                catch (IOException) when (Directory.Exists(finalDir)) { Directory.Delete(tempDir, true); }
            }
            else
            {
                Directory.Delete(tempDir, true);
            }

            var summary = new PreparedPackSummary(
                set.Id, set.Version, contentKey, finalDir,
                Path.Combine(finalDir, "catalog.json"), catalogMedia.Sha256,
                Path.Combine(finalDir, "prepared-pack.json"), Sha256Hex(File.ReadAllBytes(Path.Combine(finalDir, "prepared-pack.json"))),
                Path.Combine(finalDir, "profiles.json"), warnings.ToImmutableArray());
            WriteLatestPointer(cacheRoot, summary);
            PruneOldVersions(Path.GetDirectoryName(finalDir)!, contentKey);
            return summary;
        }
        catch
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            throw;
        }
    }

    private static bool TryLoadValidCachedSummary(string cachedDir, string id, string version, string contentKey, out PreparedPackSummary? summary)
    {
        summary = null;
        var manifestPath = Path.Combine(cachedDir, "prepared-pack.json");
        var catalogPath = Path.Combine(cachedDir, "catalog.json");
        var profilesPath = Path.Combine(cachedDir, "profiles.json");
        if (!File.Exists(manifestPath) || !File.Exists(catalogPath) || !File.Exists(profilesPath)) return false;
        try
        {
            var raw = File.ReadAllBytes(manifestPath);
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.GetProperty("schemaVersion").GetInt32() != 1 ||
                root.GetProperty("id").GetString() != id ||
                root.GetProperty("version").GetString() != version ||
                root.GetProperty("contentKey").GetString() != contentKey ||
                root.GetProperty("loaderVersion").GetString() != LoaderVersion)
                return false;
            var catalogHash = root.GetProperty("catalogHash").GetString()!;
            // Check every file, not only the catalog: a damaged entry is a cache miss and is compiled again.
            var files = root.GetProperty("files").Deserialize<Dictionary<string, PluginFile>>(JsonSerializerOptions.Web)!;
            if (!files.TryGetValue("catalog.json", out var catalogFile) || catalogFile.Sha256 != catalogHash) return false;
            foreach (var (path, file) in files)
            {
                var bytes = File.ReadAllBytes(Path.Combine(cachedDir, path));
                if (bytes.LongLength != file.Bytes || Sha256Hex(bytes) != file.Sha256) return false;
            }
            summary = new PreparedPackSummary(id, version, contentKey, cachedDir, catalogPath, catalogHash,
                manifestPath, Sha256Hex(raw), profilesPath, []);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static List<ParsedPluginManifest> DiscoverAndParseSet(
        PluginSetManifest set, bool isBundled, CategoryTree categories,
        HashSet<string> existingPluginIds, HashSet<string> existingContribIds, List<PluginLoadIssue> issues)
    {
        var pluginsDir = set.PluginsRoot == "." ? set.RootDirectory : Path.Combine(set.RootDirectory, set.PluginsRoot);
        if (!Directory.Exists(pluginsDir))
        {
            issues.Add(new("error", "plugin-set.xml", null, null, $"Plugins root '{set.PluginsRoot}' does not exist."));
            return [];
        }
        var excluded = set.Exclusions.Select(e => e.PluginId).ToHashSet(StringComparer.Ordinal);
        var discovered = new List<ParsedPluginManifest>();
        var localPluginIds = new HashSet<string>(StringComparer.Ordinal);
        var localContribIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var dir in Directory.EnumerateDirectories(pluginsDir).OrderBy(d => d, StringComparer.Ordinal))
        {
            var pluginId = Path.GetFileName(dir);
            if (pluginId.StartsWith('.') || excluded.Contains(pluginId)) continue;
            var manifests = Directory.EnumerateFiles(dir)
                .Where(f => Path.GetFileName(f).Equals("plugin.xml", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (manifests.Count == 0) continue;
            if (manifests.Count > 1)
            {
                issues.Add(new("error", pluginId, null, null, "Ambiguous case-insensitive plugin.xml files."));
                continue;
            }
            if (existingPluginIds.Contains(pluginId) || !localPluginIds.Add(pluginId))
            {
                issues.Add(new("error", $"{pluginId}/plugin.xml", null, null, $"Duplicate plugin id '{pluginId}'."));
                continue;
            }
            var sourcePath = $"plugins/{pluginId}/plugin.xml";
            var parsed = PluginXmlParser.ParsePluginManifest(pluginId, dir, sourcePath, isBundled, categories, issues);
            foreach (var c in parsed.Contributions)
            {
                if (existingContribIds.Contains(c.Id) || !localContribIds.Add(c.Id))
                    issues.Add(new("error", sourcePath, c.Line, c.Id, $"Duplicate contribution id '{c.Id}' across loaded plugins."));
            }
            discovered.Add(parsed);
        }
        return discovered;
    }

    private static void RegisterCorePictures(
        string coreDir, List<ParsedPluginManifest> ordered,
        Dictionary<string, CompiledPicture> pictures, Dictionary<string, (int, int)> assetDims,
        Dictionary<string, byte[]>? sourceBytes, List<PluginLoadIssue> errors)
    {
        var resDir = Path.Combine(coreDir, "res");
        foreach (var (res, nightRes) in CorePictures)
        {
            var dayPath = "core/res/" + res;
            var dayRaw = File.ReadAllBytes(Path.Combine(resDir, res));
            var dayImg = PluginImageCodec.DecodeAuto(dayRaw, false, dayPath);
            assetDims[dayPath] = (dayImg.Width, dayImg.Height);
            if (sourceBytes != null) sourceBytes[dayPath] = dayRaw;

            string nightPath = dayPath, nightTreatment = "automatic-night-rgb888-v1";
            if (nightRes != null)
            {
                nightPath = "core/res/" + nightRes;
                nightTreatment = "authored";
                if (!assetDims.ContainsKey(nightPath))
                {
                    var nRaw = File.ReadAllBytes(Path.Combine(resDir, nightRes));
                    var nImg = PluginImageCodec.DecodeAuto(nRaw, false, nightPath);
                    assetDims[nightPath] = (nImg.Width, nImg.Height);
                    if (sourceBytes != null) sourceBytes[nightPath] = nRaw;
                }
            }

            var variants = new[] { "spring", "summer", "autumn", "winter" }
                .Select(s => new CompiledPictureVariant(s, dayPath, "authored", nightPath, nightTreatment))
                .ToImmutableArray();
            pictures[$"{{8AD4EF28-CBEF-4C73-A8FF-5772B87EF005}}:{res}"] = new($"{{8AD4EF28-CBEF-4C73-A8FF-5772B87EF005}}:{res}", "system", variants);
        }

        // Special-rail contribution-bound pictures & terrace literal picture
        var byPlugin = ordered.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var (cid, pid, resName, actualFile) in SpecialRailPictures)
        {
            if (!byPlugin.TryGetValue(pid, out var plugin)) continue;
            try
            {
                var full = PluginXmlParser.ResolveSafeFile(plugin.DirectoryPath, actualFile, plugin.SourcePath);
                var relPath = $"plugins/{pid}/{actualFile}";
                var raw = File.ReadAllBytes(full);
                var img = PluginImageCodec.DecodeAuto(raw, false, relPath);
                assetDims[relPath] = (img.Width, img.Height);
                if (sourceBytes != null) sourceBytes[relPath] = raw;
                var variants = new[] { "spring", "summer", "autumn", "winter" }
                    .Select(s => new CompiledPictureVariant(s, relPath, "authored", relPath, "automatic-night-rgb888-v1"))
                    .ToImmutableArray();
                pictures[$"{cid}:{resName}"] = new($"{cid}:{resName}", pid, variants);
            }
            catch (Exception ex) { errors.Add(new("error", plugin.SourcePath, null, cid, ex.Message)); }
        }
        if (byPlugin.TryGetValue("org.kohsuke.freetrain.terrain.terrace", out var terracePlugin))
        {
            var full = PluginXmlParser.ResolveSafeFile(terracePlugin.DirectoryPath, "terrace.png", terracePlugin.SourcePath);
            var relPath = "plugins/org.kohsuke.freetrain.terrain.terrace/terrace.png";
            var raw = File.ReadAllBytes(full);
            var img = PluginImageCodec.DecodeAuto(raw, false, relPath);
            assetDims[relPath] = (img.Width, img.Height);
            if (sourceBytes != null) sourceBytes[relPath] = raw;
            var variants = new[] { "spring", "summer", "autumn", "winter" }
                .Select(s => new CompiledPictureVariant(s, relPath, "authored", relPath, "automatic-night-rgb888-v1"))
                .ToImmutableArray();
            pictures["{2A333E1B-7AA0-4A96-A054-DAEEEB84F953}"] = new("{2A333E1B-7AA0-4A96-A054-DAEEEB84F953}", terracePlugin.Id, variants);
        }
    }

    private static void RegisterInlinePictureIfPresent(
        TypedContribution c, ParsedPluginManifest plugin, bool strictRgb8Png,
        Dictionary<string, CompiledPicture> pictures, Dictionary<string, (int, int)> assetDims,
        Dictionary<string, byte[]>? sourceBytes, List<PluginLoadIssue> errors)
    {
        // A GenericStructure child draws its parent's inline picture, registered once under the parent.
        if (c is CommercialContributionRecord { Generated: not null } or VarHeightBuildingContributionRecord { Generated: not null }) return;
        var xml = c switch
        {
            CommercialContributionRecord x => x.SpriteXml,
            VarHeightBuildingContributionRecord x => x.PicturesXml,
            HalfVoxelContributionRecord x => x.SpriteXml,
            StationContributionRecord x => x.SpriteXml,
            RailStationaryContributionRecord x => x.SpriteXml,
            RailSignalContributionRecord x => x.PictureXml,
            ElectricPoleContributionRecord x => x.SpriteXml,
            RoadContributionRecord x => x.PictureXml,
            DummyCarContributionRecord x => x.SpriteXml,
            LandContributionRecord x => x.RawXml,
            TrainCarContributionRecord x => x.RawXml,
            ColorMapTrainPictureContributionRecord x => x.RawXml,
            CoreMetaContributionRecord x => x.RawXml,
            OptionalContributionRecord x => x.RawXml,
            GenericStructureContributionRecord x => x.RawXml,
            _ => null
        };
        Register(c.Id, xml);
        // A road's second sheet; its first may be a reference to another plugin's picture.
        if (c is RoadContributionRecord { DiagonalXml: { } diagonal }) Register($"{c.Id}/diagonal", diagonal);

        void Register(string pictureId, XElement? node)
        {
            if (node == null) return;
            var inlinePic = node.Name.LocalName == "picture" && node.Attribute("src") != null
                ? node
                : node.Descendants("picture").FirstOrDefault(e => e.Attribute("src") != null);
            if (inlinePic == null) return;
            try
            {
                var spec = PluginXmlParser.ParsePictureSpec(inlinePic, plugin.DirectoryPath, c.SourcePath, c.Id, errors);
                RegisterPluginPicture(pictureId, spec, c.SourcePath, c.Line, plugin, strictRgb8Png, pictures, assetDims, sourceBytes, errors);
            }
            catch (Exception ex)
            {
                errors.Add(new("error", c.SourcePath, c.Line, c.Id, ex.Message));
            }
        }
    }

    private static void RegisterPluginPicture(
        string picId, ParsedPictureSpec spec, string sourcePath, int line, ParsedPluginManifest plugin, bool strictRgb8Png,
        Dictionary<string, CompiledPicture> pictures, Dictionary<string, (int, int)> assetDims,
        Dictionary<string, byte[]>? sourceBytes, List<PluginLoadIssue> errors)
    {
        string LoadImg(string src)
        {
            var full = PluginXmlParser.ResolveSafeFile(plugin.DirectoryPath, src, sourcePath);
            var rel = $"plugins/{plugin.Id}/{Path.GetRelativePath(plugin.DirectoryPath, full).Replace('\\', '/')}";
            if (!assetDims.ContainsKey(rel))
            {
                var raw = File.ReadAllBytes(full);
                var img = PluginImageCodec.DecodeAuto(raw, strictRgb8Png, rel);
                assetDims[rel] = (img.Width, img.Height);
                if (sourceBytes != null) sourceBytes[rel] = raw;
            }
            return rel;
        }

        try
        {
            var seasonSpec = new (string? Day, string? Night)[4];
            seasonSpec[0] = (LoadImg(spec.Src), spec.NightSrc != null ? LoadImg(spec.NightSrc) : null);
            foreach (var ov in spec.SeasonOverrides)
            {
                var idx = ov.When switch { "spring" => 0, "summer" => 1, "autumn" or "fall" => 2, "winter" => 3, _ => 0 };
                var d = ov.Src != null ? LoadImg(ov.Src) : seasonSpec[idx].Day;
                var n = ov.NightSrc != null ? LoadImg(ov.NightSrc) : seasonSpec[idx].Night;
                seasonSpec[idx] = (d, n);
            }
            string[] names = ["spring", "summer", "autumn", "winter"];
            var variants = new CompiledPictureVariant[4];
            for (var s = 0; s < 4; s++)
            {
                var (d, n) = seasonSpec[s];
                var effDay = d ?? variants[0].DayPath;
                var effNight = n ?? (d != null ? effDay : variants[0].NightPath);
                var effNightTreatment = n != null ? "authored" : (d != null ? "automatic-night-rgb888-v1" : variants[0].NightTreatment);
                variants[s] = new CompiledPictureVariant(names[s], effDay, "authored", effNight, effNightTreatment);
            }
            pictures[picId] = new CompiledPicture(picId, plugin.Id, variants.ToImmutableArray());
        }
        catch (Exception ex)
        {
            errors.Add(new("error", sourcePath, line, picId, ex.Message));
        }
    }

    private static byte[] BuildWebProfilesJson(
        PluginSetManifest set,
        List<ParsedPluginManifest> ordered,
        List<TypedContribution> contribs,
        List<CompiledRecipe> recipes,
        CategoryTree categories,
        StockMarketLoader.StockMarketLoadResult? stockMarket,
        Dictionary<string, Dictionary<string, object>> assetsJson,
        Dictionary<string, CompiledPicture> pictures,
        Func<string, DecodedImage> getDecoded,
        Func<string, bool, byte[]> getSurface,
        Dictionary<(string Path, bool AutoNight), PreparedMediaRef> baseMedia,
        IReadOnlyDictionary<(string PluginId, string Src), string> tileUrls)
    {
        var packId = set.Id;
        var requiredPacks = new[] { new { id = packId, version = set.Version } };
        object Def(string id, string? recipeId = null) => new { packId, contributionId = id, recipeId = recipeId ?? id };
        object StockBind(string id) => new { packId, version = set.Version, contributionId = id };
        var recipeById = recipes.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var pluginById = ordered.ToDictionary(p => p.Id, StringComparer.Ordinal);

        // 1. terrain-profile
        var terrainDefs = new List<object>
        {
            new { reference = Def("system:terrain/mountain", "geometry:quarter-mountain-1"), kind = "mountain", treeSpriteCount = 0, treeDensity = 0, price = 0L }
        };
        foreach (var r in recipes.Where(r => r.Handler is "forest" or "terrace" or "creek"))
        {
            terrainDefs.Add(new
            {
                reference = Def(r.Id),
                kind = r.Handler == "forest" ? "mountain" : r.Handler,
                treeSpriteCount = r.Handler == "forest" ? int.Parse(r.Fields["count"].ToString()!, CultureInfo.InvariantCulture) : 0,
                treeDensity = r.Handler == "forest" ? int.Parse(r.Fields["density"].ToString()!, CultureInfo.InvariantCulture) : 0,
                price = r.Handler == "forest" ? long.Parse(r.Fields["price"].ToString()!, CultureInfo.InvariantCulture) : 0L
            });
        }
        var terrainProfile = new { ruleset = "terrain-state-1", contentVersion = "terrain-content-1", requiredPacks, definitions = terrainDefs };

        // 2. railway-profile + stationary-types + road-cars
        var railBindings = new List<object>();
        void AddRail(string id, string handler, int variant = -1) => railBindings.Add(new { reference = Def(id), handler, variant });
        for (var i = 0; i < 60; i++) AddRail($"system:pattern/{i}", i < 12 ? "normal" : i < 28 ? "junction" : "slope", i);
        AddRail("system:pier", "pier", 0);
        AddRail("system:pier/slopeNE", "pier", 1);
        for (var d = 0; d < 8; d += 2)
            for (var i = 2; i < 4; i++)
            {
                var p = d / 2 * 4 + i;
                AddRail($"system:pattern/slope-support-{p}", "slopesupport", d + i - 2);
                AddRail($"system:pattern/underground-slope-support-{p}", "slopewall", d + i - 2);
            }
        foreach (var sr in contribs.OfType<SpecialRailContributionRecord>())
        {
            var kind = sr.Implementation.Split('.')[^1] switch
            {
                "BridgeRailContributionImpl" => "bridge",
                "StealSupportedRailContributionImpl" => "girder",
                "TunnelRailContributionImpl" => "tunnel",
                "TrainGarageContributionImpl" => "garage",
                _ => null
            };
            if (kind != null) AddRail(sr.Id, kind);
        }
        var signalHandlers = contribs.OfType<RailSignalContributionRecord>().ToDictionary(s => s.Id, s => s.RailHandler);
        foreach (var r in recipes.Where(r => r.Handler is "electric-pole" or "signal"))
            AddRail(r.Id, r.Handler == "signal" ? signalHandlers[r.Id] : "pole");
        const string crossingId = "{F4380415-A2F2-41d8-8FCD-ED25A470A84D}";
        AddRail(crossingId, "crossing");
        var bridgeId = contribs.OfType<SpecialRailContributionRecord>()
            .First(s => s.Implementation.EndsWith("BridgeRailContributionImpl", StringComparison.Ordinal)).Id;
        for (var i = 0; i < 4; i++)
            railBindings.Add(new { reference = Def($"system:bridge-pier/{i}", bridgeId), handler = "pier", variant = i + 2 });

        var groupCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var stationaryTypes = new List<object>();
        foreach (var st in contribs.OfType<RailStationaryContributionRecord>())
        {
            var group = st.Group ?? "";
            var variant = groupCounts[group] = groupCounts.GetValueOrDefault(group) + 1;
            var dims = new { sizeX = st.SizeX, sizeY = st.SizeY, height = st.Height, price = st.Price };
            railBindings.Add(new { reference = Def(st.Id), handler = "stationary", variant = -1, stationary = dims });
            stationaryTypes.Add(new { id = st.Id, pluginId = st.PluginId, group, translations = Translations(pluginById, st.PluginId, st.Id, "group"), variant, sizeX = st.SizeX, sizeY = st.SizeY, height = st.Height, price = st.Price });
        }
        foreach (var r in recipes.Where(r => r.Id.StartsWith("system:construction/", StringComparison.Ordinal)))
            AddRail(r.Id, "constructionart");

        var roadCars = new List<object>();
        foreach (var dc in contribs.OfType<DummyCarContributionRecord>())
        {
            var r = recipeById[dc.Id];
            var colors = Convert.ToInt32(r.Fields["colors"]);
            var swatches = new int[]?[colors];
            for (var c = 0; c < colors; c++)
            {
                var frame = r.Frames.First(f => Convert.ToInt32(f.Selector["color"]) == c);
                if (frame.Effect.Kind == "simple") swatches[c] = [255, 0, 0];
                else if (frame.Effect.Kind == "color-map" && frame.Effect.Maps != null)
                {
                    var m = frame.Effect.Maps.FirstOrDefault(x => x.Sr == 255 && x.Sg == 0 && x.Sb == 0);
                    swatches[c] = m != null ? [m.Tr, m.Tg, m.Tb] : null;
                }
            }
            railBindings.Add(new { reference = Def(dc.Id), handler = "dummycar", variant = -1, colors });
            roadCars.Add(new { reference = Def(dc.Id), pluginId = dc.PluginId, original = dc.PluginId.StartsWith("online.freetrain.", StringComparison.Ordinal), name = dc.Name,
                translations = Translations(pluginById, dc.PluginId, dc.Id, "name"), colors, swatches });
        }
        // Road accessories (RoadAccessoryContribution): a name and two orientations, no colours or price.
        var roadAccessories = new List<object>();
        foreach (var ra in contribs.Where(c => c.Type == "roadAccessory"))
        {
            railBindings.Add(new { reference = Def(ra.Id), handler = "roadaccessory", variant = -1 });
            roadAccessories.Add(new { reference = Def(ra.Id), pluginId = ra.PluginId, name = ra.Name ?? "" });
        }
        var railwayProfile = new
        {
            ruleset = "mixed-railway-1",
            contentVersion = "mixed-railway-content-1",
            requiredPacks,
            trafficOwner = Def("system:traffic", "geometry:traffic-components-1"),
            slopeOwner = Def("system:slope", "geometry:eight-cell-slope-1"),
            bindings = railBindings
        };

        // 3. fleet-profile + stock-catalog
        var carsById = contribs.OfType<TrainCarContributionRecord>().ToDictionary(c => c.Id, StringComparer.Ordinal);
        (int Normal, int Seated) CarCap(string cid)
        {
            var cur = carsById[cid];
            while (cur.BaseCarRef != null) cur = carsById[cur.BaseCarRef];
            return (cur.Capacity, cur.SeatedCapacity);
        }
        var fleetTrains = new List<object>();
        var stockCatalog = new List<object>();
        foreach (var tr in contribs.OfType<TrainContributionRecord>())
        {
            var patterns = tr.Patterns != null ? tr.Patterns.Values.Select(v => v.ToArray()).ToArray() : Array.Empty<string[]>();
            var bind = StockBind(tr.Id);
            fleetTrains.Add(new { binding = bind, pricePerCar = tr.Price, head = tr.HeadCarRef, body = tr.BodyCarRef, tail = tr.TailCarRef, patterns });
            var sp = tr.Speed.ToLowerInvariant();
            var minutes = sp switch { "slow" => 4, "medium" => 3, "fast" => 2, "superb" => 1, _ => int.Parse(sp, CultureInfo.InvariantCulture) };
            var lengths = Enumerable.Range(1, 100).Where(n => (tr.BodyCarRef != null || patterns.Any(p => p.Length == n)) && (long)tr.Price * n <= int.MaxValue).ToArray();
            stockCatalog.Add(new
            {
                id = tr.Id, pluginId = tr.PluginId, binding = bind,
                company = tr.Company, type = tr.TrainType, name = tr.Name, author = tr.Author, description = tr.Description,
                translations = Translations(pluginById, tr.PluginId, tr.Id, "company", "type", "name", "author", "description"),
                minutes, fare = tr.Fare, amenity = Math.Clamp(tr.Amenity, 50, 200), lengths
            });
        }
        var fleetProfile = new
        {
            colorTemplates = contribs.OfType<ColorMapTrainPictureContributionRecord>().Select(c => Def(c.Id)).ToArray(),
            requiredPacks,
            cars = contribs.OfType<TrainCarContributionRecord>().Select(c =>
            {
                var (n, s) = CarCap(c.Id);
                return new { reference = Def(c.Id), normal = n, seated = s };
            }).ToArray(),
            trains = fleetTrains,
            providers = contribs.OfType<CoreMetaContributionRecord>()
                .Where(c => c.Type == "trainController" && c.Implementation == "freetrain.world.rail.tattc.TATTrainControllerPlugIn")
                .Select(c => new { binding = StockBind(c.Id), kind = "timetable" }).ToArray()
        };

        // 4. stock-market
        object? stockMarketOut = null;
        if (stockMarket != null)
        {
            var m = stockMarket.Market;
            static IEnumerable<string> News(string prefix, ImmutableArray<PreparedStockAction> rows)
            {
                for (var k = 0; k < rows.Length; k++)
                {
                    if (rows[k] is PreparedSingleAction sa)
                    {
                        if (sa.News) yield return $"{prefix}/{k}/description";
                    }
                    else if (rows[k] is PreparedRandomAction ra)
                    {
                        for (var i = 0; i < ra.Branches.Length; i++)
                            foreach (var key in News($"{prefix}/{k}/branches/{i}/actions", ra.Branches[i].Items))
                                yield return key;
                    }
                }
            }
            stockMarketOut = new
            {
                binding = requiredPacks[0],
                businessTypes = m.BusinessTypes.Select(t => new { id = t.Id }).ToArray(),
                companies = m.Companies.Select(c => new { id = c.Id, type = c.Type }).ToArray(),
                events = m.Events.Select(e => new { id = e.Id, frequency = e.Frequency, news = News($"event/{e.Id}/actions", e.Actions).ToArray() }).ToArray()
            };
        }

        // 5. station-profile
        var stationProfile = new
        {
            definitions = contribs.OfType<StationContributionRecord>().Select(s => new { reference = Def(s.Id), sizeX = s.SizeX, sizeY = s.SizeY, height = s.Height }).ToArray(),
            bells = contribs.OfType<TrainDepartureBellContributionRecord>().Select(b => Def(b.Id)).ToArray()
        };

        // 6. city-profile
        static object? PopObj(FreeTrain.Online.Simulation.Population? p)
        {
            if (p == null) return null;
            if (p.Kind == "StadiumPopulation") return new { kind = "StadiumPopulation", @base = 10, factor = 1, entering = 10, children = Array.Empty<object>(), tables = Array.Empty<object>() };
            return new { kind = p.Kind, @base = p.Kind == "CombinationPopulation" ? 0 : p.Base, factor = 1, entering = 0, children = p.Children.IsDefaultOrEmpty ? Array.Empty<object>() : p.Children.Select(PopObj).ToArray(), tables = Array.Empty<object>() };
        }
        object FixedOrVariableStructure(string id, string kind, int sizeX, int sizeY, int minHeight, int maxHeight,
            long price, FreeTrain.Online.Simulation.Population? population, bool computerCannotBuild, GenericStructureChild? generated)
        {
            var row = new Dictionary<string, object?>
            {
                ["reference"] = Def(id), ["kind"] = kind, ["sizeX"] = sizeX, ["sizeY"] = sizeY,
                ["minimumHeight"] = minHeight, ["maximumHeight"] = maxHeight, ["unitPrice"] = price.ToString(CultureInfo.InvariantCulture),
                ["population"] = PopObj(population), ["computerCannotBuild"] = computerCannotBuild, ["halfVariants"] = Array.Empty<object>(),
            };
            if (generated != null)
            {
                row["generatedFrom"] = generated.ParentId;
                row["color"] = generated.Color;
                row["sprite"] = generated.Sprite;
            }
            return row;
        }
        var cityStructures = new List<object>();
        foreach (var c in contribs)
        {
            if (c is CommercialContributionRecord com)
                cityStructures.Add(FixedOrVariableStructure(com.Id, "fixed", com.SizeX, com.SizeY, com.Height, com.Height,
                    com.Price, com.Population, com.ComputerCannotBuild, com.Generated));
            else if (c is VarHeightBuildingContributionRecord vh)
                cityStructures.Add(FixedOrVariableStructure(vh.Id, "variable", vh.SizeX, vh.SizeY, vh.MinHeight, vh.MaxHeight,
                    vh.Price, vh.Population, vh.ComputerCannotBuild, vh.Generated));
            else if (c is HalfVoxelContributionRecord hv)
                cityStructures.Add(new
                {
                    reference = Def(hv.Id), kind = "half", sizeX = 1, sizeY = 1, minimumHeight = hv.Height, maximumHeight = hv.Height,
                    unitPrice = hv.Price.ToString(CultureInfo.InvariantCulture), population = PopObj(hv.Population), computerCannotBuild = hv.ComputerCannotBuild,
                    halfVariants = recipeById[hv.Id].Frames.Select(f => new
                    {
                        direction = Convert.ToInt32(f.Selector["direction"]),
                        side = 1 - Convert.ToInt32(f.Selector["side"]),
                        color = Convert.ToInt32(f.Selector["color"])
                    }).ToArray()
                });
            else if (c is CoreMetaContributionRecord cm && cm.Implementation == "freetrain.world.soccerstadium.StructureContributionImpl")
                cityStructures.Add(new { reference = Def(cm.Id), kind = "stadium", sizeX = cm.SizeX, sizeY = cm.SizeY, minimumHeight = cm.Height, maximumHeight = cm.Height, unitPrice = cm.Price.ToString(CultureInfo.InvariantCulture), population = PopObj(cm.Population), computerCannotBuild = false, halfVariants = Array.Empty<object>(), capacity = cm.Capacity });
        }
        var cityGround = contribs.OfType<LandContributionRecord>().Select(l =>
        {
            var r = recipeById[l.Id];
            var sels = r.Handler == "random-land" ? ((string[])r.Fields["lands"]).Select(id => Def(id)).ToArray() : Array.Empty<object>();
            return new
            {
                reference = Def(l.Id), handler = r.Handler, selections = sels, price = l.Price.ToString(CultureInfo.InvariantCulture),
                gridX = l.GridX, gridY = l.GridY, population = PopObj(l.Population), computerCannotBuild = l.ComputerCannotBuild,
                remover = l.Implementation.EndsWith("FenceRemover", StringComparison.Ordinal)
            };
        }).ToArray();
        var cityProfile = new
        {
            requiredPacks,
            propertyDefinition = Def("system:land-property"),
            fenceHostDefinition = Def("system:fence-dummy", "geometry:fence-dummy-1"),
            structures = cityStructures,
            ground = cityGround,
            roads = contribs.OfType<RoadContributionRecord>().Select(r => Def(r.Id)).ToArray(),
            roadExtensions = new[] { "roadAccessory", "DummyCar" }.Select(type => new
            {
                sourceType = type,
                definitions = contribs.Where(c => c.Type == type).Select(c => Def(c.Id)).ToArray()
            }).ToArray()
        };

        // 7. Special system art bundles: speed-limit-icons, land-property-art, crossing-art
        var speedIcons = new Dictionary<string, object>(StringComparer.Ordinal);
        string[] speedNames = ["Low", "Medium", "Fast"];
        for (var i = 0; i < speedNames.Length; i++)
        {
            var path = $"plugins/SpeedLimit/{speedNames[i]}SpeedIcon.png";
            if (!baseMedia.TryGetValue((path, false), out var m)) continue;
            var img = getDecoded(path);
            var mask = PluginImageCodec.BuildAlphaRows(getSurface(path, false), img.Width, 0, 0, img.Width, img.Height);
            speedIcons[speedNames[i].ToLowerInvariant()] = new { id = $"{{CFC7C99B-4EDE-493B-9DD1-26863390290{i + 1}}}", image = new { url = m.Url, sha256 = m.Sha256, bytes = m.Bytes }, width = img.Width, height = img.Height, mask };
        }

        object? landArt = null;
        if (baseMedia.TryGetValue(("plugins/system/LandProperty.png", false), out var lpDay) &&
            baseMedia.TryGetValue(("plugins/system/LandProperty.png", true), out var lpNight))
        {
            var lMasks = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var lSets = new Dictionary<string, object>(StringComparer.Ordinal);
            var lFrameMasks = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (mode, media, auto) in new[] { ("day", lpDay, false), ("night", lpNight, true) })
            {
                var rows = PluginImageCodec.BuildAlphaRows(getSurface("plugins/system/LandProperty.png", auto), 32, 0, 0, 32, 16);
                var mh = Sha256Hex(Encoding.UTF8.GetBytes(string.Join('\n', rows)));
                lMasks[mh] = rows;
                foreach (var season in new[] { "spring", "summer", "autumn", "winter" })
                {
                    var k = $"{season}/{mode}";
                    lSets[k] = new { image = new { url = media.Url, sha256 = media.Sha256, bytes = media.Bytes }, width = 32, height = 16, sourcePath = "plugins/system/LandProperty.png" };
                    lFrameMasks[k] = mh;
                }
            }
            landArt = new { sourceRevision = PreparedContentCatalog.SourceRevision, sets = lSets, masks = lMasks, frameMasks = lFrameMasks };
        }

        object? crossingArt = null;
        if (pictures.TryGetValue(crossingId, out var cPic))
        {
            var cSets = new Dictionary<string, object>(StringComparer.Ordinal);
            var cMasks = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var cFrames = new List<object>();
            var cAlpha = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var v in cPic.Variants)
            {
                foreach (var (mode, path, auto) in new[] { ("day", v.DayPath, false), ("night", v.NightPath, v.NightTreatment == "automatic-night-rgb888-v1") })
                {
                    var m = baseMedia[(path, auto)];
                    var k = $"{v.Season}/{mode}";
                    cSets[k] = new { image = new { url = m.Url, sha256 = m.Sha256, bytes = m.Bytes }, width = 128, height = 104, sourcePath = path };
                    if (!cAlpha.ContainsKey(m.Sha256))
                        cAlpha[m.Sha256] = PluginImageCodec.BuildAlphaRows(getSurface(path, auto), 128, 0, 0, 128, 104);
                }
            }
            for (var axis = 0; axis < 2; axis++)
                foreach (var front in new[] { false, true })
                    for (var state = 0; state < 4; state++)
                    {
                        var x = 32 * ((axis == 0 ? 2 : 0) + (front ? 0 : 1));
                        var y = 24 * state + (state == 0 ? 0 : 8);
                        var h = state == 0 ? 32 : 24;
                        var fm = new Dictionary<string, string>(StringComparer.Ordinal);
                        foreach (var v in cPic.Variants)
                        {
                            foreach (var (mode, path, auto) in new[] { ("day", v.DayPath, false), ("night", v.NightPath, v.NightTreatment == "automatic-night-rgb888-v1") })
                            {
                                var m = baseMedia[(path, auto)];
                                var rows = cAlpha[m.Sha256].Skip(y).Take(h).Select(r => r.Substring(x, 32)).ToArray();
                                var mh = Sha256Hex(Encoding.UTF8.GetBytes(string.Join('\n', rows)));
                                cMasks[mh] = rows;
                                fm[$"{v.Season}/{mode}"] = mh;
                            }
                        }
                        cFrames.Add(new
                        {
                            key = $"{axis}/{(front ? "front" : "rear")}/{state}", pictureId = crossingId,
                            rectangle = new[] { x, y, 32, h }, anchor = new[] { 0, state == 0 ? 16 : 8 }, cell = new[] { 0, 0, 0 },
                            stage = front ? 50 : 10, selector = new { axis, state }, status = "ready",
                            surfaceSet = crossingId, baseSurfaceSet = crossingId, masks = fm
                        });
                    }
            crossingArt = new { sourceRevision = PreparedContentCatalog.SourceRevision, sets = cSets, masks = cMasks, frames = cFrames };
        }

        // 8. Category tree & plugin manifests
        var categoryTreeOut = categories.Nodes.Select(n => new
        {
            id = n.Id, names = n.Names,
            icon = n.Icon != null ? new { src = n.Icon.Src, index = n.Icon.Index } : null
        }).ToArray();

        var pluginManifests = new
        {
            packId, version = set.Version, sourceRevision = PreparedContentCatalog.SourceRevision, engineVersion = "2.1.1.12",
            plugins = ordered.Select(p => new { id = p.Id, homepage = p.Homepage, version = p.Version }).ToArray(),
            excluded = set.Exclusions.Select(e => new { id = e.PluginId, title = e.PluginId, author = "", reason = e.Reason }).ToArray()
        };

        var bundle = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["terrainProfile"] = terrainProfile,
            ["railwayProfile"] = railwayProfile,
            ["stationaryTypes"] = stationaryTypes,
            ["roadCars"] = roadCars,
            ["roadAccessories"] = roadAccessories,
            ["speedLimitIcons"] = speedIcons,
            ["fleetProfile"] = fleetProfile,
            ["stockCatalog"] = stockCatalog,
            ["stockMarket"] = stockMarketOut,
            ["stationProfile"] = stationProfile,
            ["cityProfile"] = cityProfile,
            ["genericStructures"] = contribs.OfType<GenericStructureContributionRecord>()
                .Select(gs => GenericStructureProfile(gs, Def(gs.Id))).ToArray(),
            ["landPropertyArt"] = landArt,
            ["crossingArt"] = crossingArt,
            ["categoryTree"] = categoryTreeOut,
            ["pluginManifests"] = pluginManifests,
            ["colorSchemes"] = ColorSchemeRows(contribs, pluginById, tileUrls),
        };
        return JsonSerializer.SerializeToUtf8Bytes(bundle, CompactJson);
    }

    /// <summary>A contribution's translated fields by language tag, from its plugin's localizations block. The row
    /// itself has the English source text; a language or field without a translation is absent.</summary>
    private static SortedDictionary<string, Dictionary<string, string>> Translations(
        IReadOnlyDictionary<string, ParsedPluginManifest> pluginById, string pluginId, string contributionId, params string[] fields)
    {
        var result = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        if (!pluginById.TryGetValue(pluginId, out var plugin) || plugin.Localizations is not { } localizations) return result;
        foreach (var (locale, entries) in localizations.Locales)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in fields)
                if (entries.TryGetValue($"{contributionId}/{field}", out var entry)) texts[field] = entry.Text;
            if (texts.Count > 0) result[locale] = texts;
        }
        return result;
    }

    /// <summary>The browser's color scheme choices, in registration order. Bundled and optional packs share this row shape.</summary>
    private static object[] ColorSchemeRows(IEnumerable<TypedContribution> contribs, IReadOnlyDictionary<string, ParsedPluginManifest> pluginById,
        IReadOnlyDictionary<(string PluginId, string Src), string> tileUrls) =>
        contribs.OfType<ColorSchemeContributionRecord>().Select(s => (object)new
        {
            id = s.Id, name = s.Name, translations = Translations(pluginById, s.PluginId, s.Id, "name"), colors = s.Colors,
            tiles = s.Tiles.ToDictionary(t => t.Key, t => tileUrls[(s.PluginId, t.Value)], StringComparer.Ordinal)
        }).ToArray();

    private static object? SerializePopulation(FreeTrain.Online.Simulation.Population? p)
    {
        if (p == null) return null;
        return new
        {
            kind = p.Kind,
            @base = p.Base,
            factor = p.Factor,
            entering = p.Entering,
            children = p.Children.IsDefaultOrEmpty ? Array.Empty<object?>() : p.Children.Select(SerializePopulation).ToArray()
        };
    }

    private static object SerializeTypedContribution(TypedContribution c)
    {
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["id"] = c.Id,
            ["pluginId"] = c.PluginId,
            ["type"] = c.Type,
            ["status"] = "prepared; gameplay-unavailable",
            ["sourcePath"] = c.SourcePath,
            ["implementation"] = new { name = c.Implementation },
            ["name"] = c.Name,
            ["group"] = c.Group,
            ["subgroup"] = c.Subgroup,
            ["description"] = c.Description,
            ["author"] = c.Author,
            ["categories"] = c.Categories.Select(cat => new { byid = cat.ById, hide = cat.Hide }).ToArray()
        };
        switch (c)
        {
            case CommercialContributionRecord com:
                dict["price"] = com.Price; dict["size"] = new[] { com.SizeX, com.SizeY }; dict["height"] = com.Height;
                dict["computerCannotBuild"] = com.ComputerCannotBuild; dict["playerCannotBuild"] = com.PlayerCannotBuild;
                dict["population"] = SerializePopulation(com.Population);
                SerializeGenerated(dict, com.Generated);
                break;
            case VarHeightBuildingContributionRecord vh:
                dict["price"] = vh.Price; dict["size"] = new[] { vh.SizeX, vh.SizeY }; dict["minHeight"] = vh.MinHeight; dict["maxHeight"] = vh.MaxHeight;
                dict["computerCannotBuild"] = vh.ComputerCannotBuild; dict["playerCannotBuild"] = vh.PlayerCannotBuild;
                dict["population"] = SerializePopulation(vh.Population);
                SerializeGenerated(dict, vh.Generated);
                break;
            case GenericStructureContributionRecord gs:
                // Selector record: what the catalog card and the legacy resolver read. Its children
                // are {id}-{color}:{sprite} for every color and sprite index.
                // Let the catalog use the localized group when the manifest has no explicit name.
                dict["name"] = gs.RawXml.Element("name")?.Value.Trim();
                dict["design"] = gs.Design;
                dict["structureKind"] = gs.Variable ? "variable" : "fixed";
                dict["price"] = gs.Price; dict["size"] = new[] { gs.SizeX, gs.SizeY };
                dict["minHeight"] = gs.MinHeight; dict["maxHeight"] = gs.MaxHeight;
                dict["colors"] = gs.Colors; dict["sprites"] = gs.Sprites;
                dict["directions"] = gs.Directions.ToArray(); dict["opposite"] = gs.Opposite.ToArray();
                dict["computerCannotBuild"] = gs.ComputerCannotBuild; dict["playerCannotBuild"] = gs.PlayerCannotBuild;
                dict["population"] = SerializePopulation(gs.Population);
                break;
            case HalfVoxelContributionRecord hv:
                dict["price"] = hv.Price; dict["height"] = hv.Height;
                dict["computerCannotBuild"] = hv.ComputerCannotBuild; dict["playerCannotBuild"] = hv.PlayerCannotBuild;
                dict["population"] = SerializePopulation(hv.Population);
                break;
            case StationContributionRecord st:
                dict["price"] = st.Price; dict["operationCost"] = st.OperationCost; dict["size"] = new[] { st.SizeX, st.SizeY }; dict["height"] = st.Height;
                break;
            case RailStationaryContributionRecord rs:
                dict["price"] = rs.Price; dict["size"] = new[] { rs.SizeX, rs.SizeY }; dict["height"] = rs.Height;
                break;
            case RoadContributionRecord rd:
                dict["style"] = rd.Style; dict["sidewalk"] = rd.Sidewalk; dict["lanes"] = rd.Lanes;
                if (rd.StraightCorners) dict["corners"] = "straight";
                if (rd.DiagonalXml != null) dict["diagonal"] = true;
                break;
            case LandContributionRecord l:
                dict["price"] = l.Price; dict["grid"] = new[] { l.GridX, l.GridY };
                dict["computerCannotBuild"] = l.ComputerCannotBuild; dict["playerCannotBuild"] = l.PlayerCannotBuild;
                if (l.Population != null) dict["population"] = SerializePopulation(l.Population);
                if (l.Count.HasValue) dict["count"] = l.Count.Value;
                if (l.Density.HasValue) dict["density"] = l.Density.Value;
                break;
            case TrainCarContributionRecord tc:
                dict["capacity"] = tc.Capacity; dict["seatedcapacity"] = tc.SeatedCapacity;
                if (tc.BaseCarRef != null) dict["baseCarRef"] = tc.BaseCarRef;
                break;
            case TrainContributionRecord tr:
                dict["company"] = tr.Company; dict["trainType"] = tr.TrainType; dict["price"] = tr.Price;
                dict["speed"] = tr.Speed; dict["fare"] = tr.Fare; dict["amenity"] = tr.Amenity; dict["triprange"] = tr.TripRange;
                dict["headCarRef"] = tr.HeadCarRef; dict["bodyCarRef"] = tr.BodyCarRef; dict["tailCarRef"] = tr.TailCarRef;
                if (tr.Patterns != null) dict["patterns"] = tr.Patterns.ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value.ToArray());
                break;
            case ColorLibraryContributionRecord palette:
                dict["colors"] = palette.Colors.Select(rgb => new[] { (int)rgb.R, rgb.G, rgb.B }).ToArray();
                break;
            case TrainDepartureBellContributionRecord b:
                dict["soundHref"] = b.SoundHref;
                break;
            case BgmContributionRecord bgm:
                dict["href"] = bgm.Href;
                break;
            case ColorSchemeContributionRecord scheme:
                dict["colors"] = scheme.Colors;
                if (!scheme.Tiles.IsEmpty) dict["tiles"] = scheme.Tiles;
                break;
            case CoreMetaContributionRecord cm:
                if (cm.Capacity > 0) dict["capacity"] = cm.Capacity;
                if (cm.SizeX > 0) dict["size"] = new[] { cm.SizeX, cm.SizeY };
                if (cm.Height > 0) dict["height"] = cm.Height;
                if (cm.Price != 0) dict["price"] = cm.Price;
                if (cm.Population != null) dict["population"] = SerializePopulation(cm.Population);
                dict["declaration"] = XmlToRawObject(cm.RawXml);
                break;
        }
        return dict;
    }

    private static object SerializeRecipe(CompiledRecipe r) => new
    {
        id = r.Id,
        pluginId = r.PluginId,
        sourcePath = r.SourcePath,
        handler = r.Handler,
        sourceSymbol = r.SourceSymbol,
        status = r.Status,
        fields = r.Fields,
        sourceCorrection = r.SourceCorrection,
        frames = r.Frames.Select(SerializeFrame).ToArray()
    };

    private static void SerializeGenerated(Dictionary<string, object?> dict, GenericStructureChild? generated)
    {
        if (generated == null) return;
        dict["generatedFrom"] = generated.ParentId;
        dict["color"] = generated.Color;
        dict["direction"] = generated.Sprite;
    }

    private static object SerializeFrame(CompiledFrame f)
    {
        if (f.Status == "invisible")
            return new { key = f.Key, cell = f.Cell, status = "invisible", selector = f.Selector };
        return new
        {
            key = f.Key,
            pictureId = f.PictureId,
            rectangle = f.Rectangle,
            anchor = f.Anchor,
            cell = f.Cell,
            stage = f.Stage,
            effect = SerializeEffectObj(f.Effect),
            selector = f.Selector,
            status = f.Status,
            invalidVariants = f.InvalidVariants,
            surfaceSet = f.SurfaceSet,
            baseSurfaceSet = f.BaseSurfaceSet,
            masks = f.Masks
        };
    }

    private static object SerializeEffectObj(SpriteEffect fx) => fx.Kind switch
    {
        "color-map" => new { kind = "color-map", maps = fx.Maps!.Select(m => new { source = new[] { (int)m.Sr, m.Sg, m.Sb }, target = new[] { (int)m.Tr, m.Tg, m.Tb } }).ToArray() },
        "hue" => new { kind = "hue", targets = fx.HueTargets!.Select(t => t.HasValue ? new[] { (int)t.Value.R, t.Value.G, t.Value.B } : null).ToArray() },
        _ => new { kind = "simple" }
    };

    private static string SerializeEffect(SpriteEffect fx) => JsonSerializer.Serialize(SerializeEffectObj(fx), CompactJson);

    private static object SerializeStockMarket(StockMarketLoader.StockMarketLoadResult res)
    {
        var m = res.Market;
        static object SerTarget(PreparedStockTarget t) => t switch
        {
            PreparedSingleTarget s => s.Kind == StockTargetKind.Economy ? new { kind = "economy" } : new { kind = s.Kind.ToString().ToLowerInvariant(), rid = s.Rid },
            PreparedRandomTarget r => r.ForEach.HasValue
                ? new { kind = "randomTarget", forEach = r.ForEach.Value.ToString().ToLowerInvariant() }
                : new { kind = "randomTarget", branches = r.Branches.Select(b => new { weight = b.Weight, targets = b.Items.Select(SerTarget).ToArray() }).ToArray() },
            _ => throw new InvalidOperationException()
        };
        static object SerEffect(PreparedStockEffect e) => e switch
        {
            PreparedSingleEffect s => new { kind = "effect", field = s.Field.ToString().ToLowerInvariant(), by = s.ByRatio ? "ratio" : "absolute", value = s.Value, dispersion = s.Dispersion, days = s.Days },
            PreparedRandomEffect r => new { kind = "randomEffect", branches = r.Branches.Select(b => new { weight = b.Weight, effects = b.Items.Select(SerEffect).ToArray() }).ToArray() },
            _ => throw new InvalidOperationException()
        };
        static object SerAction(PreparedStockAction a) => a switch
        {
            PreparedSingleAction s => new { kind = "action", targets = s.Targets.Select(SerTarget).ToArray(), effects = s.Effects.Select(SerEffect).ToArray(), news = s.News },
            PreparedRandomAction r => new { kind = "randomAction", branches = r.Branches.Select(b => new { weight = b.Weight, actions = b.Items.Select(SerAction).ToArray() }).ToArray() },
            _ => throw new InvalidOperationException()
        };
        return new
        {
            schemaVersion = 1,
            status = "prepared; gameplay-unavailable",
            source = PreparedStockMarket.SourceId,
            settings = new
            {
                businessHour = new { open = m.Settings.OpenHour, close = m.Settings.CloseHour },
                eventSpans = new { text = m.Settings.EventSpansText, slots = m.Settings.EventSpans.ToArray() },
                debug = m.Settings.Debug
            },
            dataFiles = m.DataFiles.Select(f => new { file = f.File, path = f.Path, sourceSha256 = f.SourceSha256, encoding = f.Encoding, root = f.Root, businessTypes = f.BusinessTypes, companies = f.Companies, events = f.Events }).ToArray(),
            excludedFiles = res.ExcludedFiles.Select(e => new { path = e.Path, sourceSha256 = e.Sha256 }).ToArray(),
            counts = new { businessTypes = m.BusinessTypes.Length, companies = m.Companies.Length, events = m.Events.Length },
            businessTypes = m.BusinessTypes.Select(b => new { id = b.Id, file = b.File, accountFixed = b.AccountFixed, marketScale = b.MarketScale, cycle = b.Cycle, amplitude = b.Amplitude, exDependency = b.ExDependency, progressivity = b.Progressivity, weights = new { brand = b.WeightBrand, marketing = b.WeightMarketing, quality = b.WeightQuality } }).ToArray(),
            companies = m.Companies.Select(c => new { id = c.Id, type = c.Type, file = c.File, capital = c.Capital, sales = c.Sales, capacity = new { brand = c.Brand, marketing = c.Marketing, quality = c.Quality, rationality = c.Rationality, development = c.Development }, stock = new { total = c.StockTotal, share = c.StockShare } }).ToArray(),
            events = m.Events.Select(e => new { id = e.Id, file = e.File, frequency = e.Frequency, actions = e.Actions.Select(SerAction).ToArray(), followEvents = e.FollowEvents?.Select(SerAction).ToArray() }).ToArray()
        };
    }

    private static object XmlToRawObject(XElement el) => new
    {
        tag = el.Name.LocalName,
        attributes = el.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal),
        text = string.Concat(el.Nodes().OfType<XText>().Select(t => t.Value)).Trim(),
        children = el.Elements().Select(XmlToRawObject).ToArray()
    };

    /// <summary>Every edit of a pack compiles into a new directory, up to hundreds of megabytes each. Deletes
    /// the pack's other versions that no start has used for a day; a server that runs from one is thereby safe
    /// for that long. The two most recent versions are always kept.</summary>
    private static void PruneOldVersions(string packDirectory, string currentKey)
    {
        try
        {
            var limit = DateTime.UtcNow.AddDays(-1);
            var others = new DirectoryInfo(packDirectory).EnumerateDirectories()
                .Where(d => d.LinkTarget == null && d.Name != currentKey && IsVersionName(d.Name))
                .OrderByDescending(d => d.LastWriteTimeUtc).ToArray();
            foreach (var old in others.Skip(1).Where(d => d.LastWriteTimeUtc < limit)) old.Delete(recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort: the cache still works */ }
    }
    // A content key, or the ".tmp-" directory an interrupted compilation left behind.
    private static bool IsVersionName(string name) => name.Length >= 64 && name.AsSpan(0, 64).IndexOfAnyExcept("0123456789abcdef") < 0 &&
        (name.Length == 64 || name.AsSpan(64).StartsWith(".tmp-"));

    private static void WriteLatestPointer(string cacheRoot, PreparedPackSummary summary)
    {
        try
        {
            var fullRoot = Path.GetFullPath(cacheRoot);
            Directory.CreateDirectory(fullRoot);
            var pointerPath = Path.Combine(fullRoot, $"{summary.Id}.latest.json");
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                id = summary.Id,
                version = summary.Version,
                contentKey = summary.ContentKey,
                cacheDirectory = summary.CacheDirectory,
                catalogPath = summary.CatalogPath,
                catalogHash = summary.CatalogHash,
                profilesPath = summary.ProfilesPath,
                preparedPackJsonPath = summary.PreparedPackJsonPath
            }, PrettyJson);
            var tmp = pointerPath + ".tmp-" + Guid.NewGuid().ToString("N")[..6];
            File.WriteAllBytes(tmp, payload);
            File.Move(tmp, pointerPath, overwrite: true);
        }
        catch { /* best-effort pointer for offline test runners; read-only caches skip */ }
    }

    private static string SanitizeAssetPath(string path) => path.Replace('\\', '/').TrimStart('/');
    private static string Sha256Hex(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
