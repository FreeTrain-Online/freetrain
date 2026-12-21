using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content.Loader;

namespace FreeTrain.Online.Content;

public sealed record PreparedDefinition(string Id, string PluginId, string Type, JsonElement Declaration, string Implementation = "", string SourcePath = "");
public sealed record PreparedAudioAsset(string SourcePath, string Sha256, string MediaPath);
public sealed record RenderRecipe(string Id, string PluginId, string Handler, JsonElement Data);
public sealed record PreparedPicture(string Id, bool HasPreparedVariants, JsonElement Data);

// Inert authoring data, deliberately separate from WorldProfiles. Finding a
// declaration in this registry never authorizes an unimplemented game handler.
public sealed class PreparedContentCatalog
{
    public const string BundledPackId = "exav-stable-bundled";
    public const string SourceRevision = "883cf7d81cf49db25ff38cd3a25d0f140afe31a0";
    private readonly FrozenDictionary<string, PreparedDefinition> definitions;
    private readonly FrozenDictionary<string, PreparedPicture> pictures;
    private readonly FrozenDictionary<string, RenderRecipe> renderRecipes;
    private readonly FrozenDictionary<string, PreparedAudioAsset> audio;
    private static readonly Lazy<(PreparedContentCatalog Catalog, PreparedPackSummary Pack)> bundled = new(LoadFromDisk);
    public static PreparedContentCatalog Bundled => bundled.Value.Catalog;
    public static PreparedPackSummary BundledPack => bundled.Value.Pack;
    public string PackId { get; }
    public string Version { get; }
    public string CatalogHash { get; }
    public string ContentKey { get; }
    public ImmutableArray<string> PluginOrder { get; }
    public ImmutableArray<PreparedDefinition> Definitions { get; }
    /// <summary>Contribution-factory registrations; instances carry a factory's name as their type.</summary>
    public ImmutableArray<PreparedDefinition> Factories { get; }
    public ImmutableArray<PreparedPicture> Pictures { get; }
    public ImmutableArray<RenderRecipe> RenderRecipes { get; }
    /// <summary>P8-13 stock market business types, companies and events in manifest load order.
    /// Only the bundled pack has one.</summary>
    public PreparedStockMarket StockMarket => stockMarket ?? throw new InvalidOperationException("Only the bundled pack has a stock market.");
    private readonly PreparedStockMarket? stockMarket;
    /// <summary>True for an optional pack read from its <c>rules.json</c> (no render media).</summary>
    public bool IsRules { get; }
    public bool GameplayAvailable => false;

    public PreparedDefinition? FindDefinition(string packId, string id) =>
        packId == PackId ? definitions.GetValueOrDefault(id) : null;
    public PreparedPicture? FindPicture(string packId, string id) =>
        packId == PackId ? pictures.GetValueOrDefault(id) : null;

    public RenderRecipe? FindRenderRecipe(string packId, string id) =>
        packId == PackId ? renderRecipes.GetValueOrDefault(id) : null;

    internal PreparedAudioAsset BellResource(string id, string href)
    {
        var d = definitions[id];
        var path = d.SourcePath[..(d.SourcePath.LastIndexOf('/') + 1)] + href;
        return audio.TryGetValue(path,out var asset) ? asset : throw new ArgumentException("Missing prepared departure bell audio.");
    }

    public static PreparedContentCatalog Read(ReadOnlyMemory<byte> data, string expectedHash)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(data.Span));
        if (actual != expectedHash) throw new ArgumentException("Prepared catalog hash mismatch.");
        using var document = JsonDocument.Parse(data);
        return new(document.RootElement, actual);
    }

    /// <summary>One prepared <c>contributions</c> row as an inert definition (any pack, not only the bundled one).</summary>
    public static PreparedDefinition DefinitionFromRow(JsonElement row) =>
        new(row.GetProperty("id").GetString()!, row.GetProperty("pluginId").GetString()!, row.GetProperty("type").GetString()!,
            row.TryGetProperty("declaration", out var declaration) ? declaration.Clone() : row.Clone(),
            row.TryGetProperty("implementation", out var implementation) ? implementation.GetProperty("name").GetString()! : "",
            row.TryGetProperty("sourcePath", out var sourcePath) ? sourcePath.GetString()! : "");

    /// <summary>One prepared <c>renderRecipes</c> row (any pack, not only the bundled one).</summary>
    public static RenderRecipe RenderRecipeFromRow(JsonElement row) =>
        new(row.GetProperty("id").GetString()!, row.GetProperty("pluginId").GetString()!, row.GetProperty("handler").GetString()!, row.Clone());

    private PreparedContentCatalog(JsonElement root, string hash)
    {
        if (root.GetProperty("schemaVersion").GetInt32() != 2 ||
            root.GetProperty("packId").GetString() != BundledPackId ||
            root.GetProperty("version").GetString() != "2" ||
            root.GetProperty("source").GetProperty("revision").GetString() != SourceRevision ||
            root.GetProperty("source").GetProperty("subtree").GetString() != "trunk" ||
            root.GetProperty("status").GetString() != "prepared; not selected by a world profile")
            throw new ArgumentException("Unsupported prepared catalog identity.");
        PackId = BundledPackId; Version = "2"; CatalogHash = hash;
        ContentKey = root.TryGetProperty("contentKey", out var ck) ? ck.GetString()! : hash;
        PluginOrder = root.GetProperty("pluginOrder").EnumerateArray().Select(p => p.GetString()!).ToImmutableArray();
        var pluginIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plugin in root.GetProperty("plugins").EnumerateArray())
        {
            var id = plugin.GetProperty("id").GetString()!;
            if (!pluginIds.Add(id) || plugin.GetProperty("scope").GetString() != "in-scope" ||
                plugin.GetProperty("dependencies").EnumerateArray().Any(d =>
                    !PluginOrder.Contains(d.GetString()!) || PluginOrder.IndexOf(d.GetString()!) >= PluginOrder.IndexOf(id)))
                throw new ArgumentException("Invalid prepared plugin dependencies.");
        }
        if (PluginOrder.Length != pluginIds.Count || PluginOrder.Distinct(StringComparer.Ordinal).Count() != pluginIds.Count ||
            PluginOrder.Any(id => !pluginIds.Contains(id)))
            throw new ArgumentException("Invalid prepared plugin order.");
        Definitions = root.GetProperty("contributions").EnumerateArray().Select(row =>
        {
            var plugin = row.GetProperty("pluginId").GetString()!;
            if (!pluginIds.Contains(plugin) || row.GetProperty("status").GetString() != "prepared; gameplay-unavailable")
                throw new ArgumentException("Invalid prepared definition.");
            return DefinitionFromRow(row);
        }).ToImmutableArray();
        Factories = root.TryGetProperty("factories", out var factories) ? factories.EnumerateArray().Select(row =>
        {
            var plugin = row.GetProperty("pluginId").GetString()!;
            if (!pluginIds.Contains(plugin)) throw new ArgumentException("Invalid prepared factory.");
            return new PreparedDefinition(row.GetProperty("id").GetString()!, plugin, row.GetProperty("type").GetString()!,
                row.TryGetProperty("declaration", out var dec) ? dec.Clone() : row.Clone(),
                row.GetProperty("implementation").GetProperty("name").GetString()!,
                row.GetProperty("sourcePath").GetString()!);
        }).ToImmutableArray() : [];
        Pictures = root.GetProperty("pictures").EnumerateArray().Select(row =>
            new PreparedPicture(row.GetProperty("id").GetString()!, row.GetProperty("status").GetString() == "prepared-picture", row.Clone()))
            .ToImmutableArray();
        if (Definitions.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != Definitions.Length ||
            Pictures.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != Pictures.Length)
            throw new ArgumentException("Duplicate prepared registry identity.");
        definitions = Definitions.ToFrozenDictionary(d => d.Id, StringComparer.Ordinal);
        audio = root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("mediaType").GetString() == "wav" && a.TryGetProperty("native",out _))
            .Select(a => new PreparedAudioAsset(a.GetProperty("path").GetString()!,a.GetProperty("native").GetProperty("sha256").GetString()!,
                a.GetProperty("native").GetProperty("url").GetString()!)).ToFrozenDictionary(a => a.SourcePath,StringComparer.Ordinal);
        pictures = Pictures.ToFrozenDictionary(p => p.Id, StringComparer.Ordinal);
        RenderRecipes = root.GetProperty("renderRecipes").EnumerateArray().Select(row =>
        {
            var id = row.GetProperty("id").GetString()!;
            var plugin = row.GetProperty("pluginId").GetString()!;
            if (!pluginIds.Contains(plugin) || (!definitions.ContainsKey(id) && !id.StartsWith("system:", StringComparison.Ordinal)))
                throw new ArgumentException("Invalid render recipe identity.");
            foreach (var frame in row.GetProperty("frames").EnumerateArray())
            {
                var status = frame.GetProperty("status").GetString();
                if (status == "invisible") continue;
                if (status is not ("ready" or "invalid-source-crop") ||
                    !pictures.ContainsKey(frame.GetProperty("pictureId").GetString()!) ||
                    frame.GetProperty("rectangle").GetArrayLength() != 4 ||
                    frame.GetProperty("anchor").GetArrayLength() != 2 ||
                    frame.GetProperty("cell").GetArrayLength() != 3 ||
                    !root.GetProperty("surfaceSets").TryGetProperty(frame.GetProperty("surfaceSet").GetString()!, out _) ||
                    !root.GetProperty("surfaceSets").TryGetProperty(frame.GetProperty("baseSurfaceSet").GetString()!, out _))
                    throw new ArgumentException("Invalid render frame binding.");
            }
            return new RenderRecipe(id, plugin, row.GetProperty("handler").GetString()!, row.Clone());
        }).ToImmutableArray();
        if (RenderRecipes.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != RenderRecipes.Length ||
            Definitions.Any(d => !RenderRecipes.Any(r => r.Id == d.Id)))
            throw new ArgumentException("Missing or duplicate render recipe.");
        renderRecipes = RenderRecipes.ToFrozenDictionary(r => r.Id, StringComparer.Ordinal);
        foreach (var alias in root.GetProperty("selections").EnumerateArray())
            if (!definitions.ContainsKey(alias.GetProperty("target").GetString()!))
                throw new ArgumentException("Unresolved prepared selection.");
        stockMarket = new PreparedStockMarket(root.GetProperty("stockMarket"));
    }

    /// <summary>
    /// An optional pack's gameplay records from its prepared <c>rules.json</c>: typed contributions
    /// (GenericStructure children included) and recipes whose frames keep only status and selector.
    /// A pack prepared before rules existed is read the same way from its whole <c>catalog.json</c>.
    /// Never the bundled pack.
    /// </summary>
    public static PreparedContentCatalog ReadRules(ReadOnlyMemory<byte> data, string expectedPackId, string expectedVersion, string catalogHash)
    {
        using var document = JsonDocument.Parse(data);
        return new(document.RootElement, expectedPackId, expectedVersion, catalogHash);
    }

    private PreparedContentCatalog(JsonElement root, string packId, string version, string catalogHash)
    {
        if (root.GetProperty("schemaVersion").GetInt32() is not (1 or 2) || packId == BundledPackId ||
            root.GetProperty("packId").GetString() != packId || root.GetProperty("version").GetString() != version)
            throw new ArgumentException("Unsupported prepared rules identity.");
        IsRules = true;
        PackId = packId; Version = version; CatalogHash = catalogHash;
        ContentKey = root.TryGetProperty("contentKey", out var key) ? key.GetString()! : catalogHash;
        var pluginIds = root.GetProperty("plugins").EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        PluginOrder = root.TryGetProperty("pluginOrder", out var order)
            ? order.EnumerateArray().Select(p => p.GetString()!).ToImmutableArray()
            : root.GetProperty("plugins").EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToImmutableArray();
        if (PluginOrder.Length != pluginIds.Count || PluginOrder.Any(id => !pluginIds.Contains(id)))
            throw new ArgumentException("Invalid prepared rules plugin order.");
        Definitions = root.GetProperty("contributions").EnumerateArray().Select(row =>
        {
            if (!pluginIds.Contains(row.GetProperty("pluginId").GetString()!)) throw new ArgumentException("Invalid prepared rules definition.");
            return DefinitionFromRow(row);
        }).ToImmutableArray();
        Factories = [];
        Pictures = root.GetProperty("pictures").EnumerateArray().Select(row =>
            new PreparedPicture(row.GetProperty("id").GetString()!, row.GetProperty("status").GetString() == "prepared-picture", row.Clone()))
            .ToImmutableArray();
        if (Definitions.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != Definitions.Length ||
            Pictures.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != Pictures.Length)
            throw new ArgumentException("Duplicate prepared rules identity.");
        definitions = Definitions.ToFrozenDictionary(d => d.Id, StringComparer.Ordinal);
        pictures = Pictures.ToFrozenDictionary(p => p.Id, StringComparer.Ordinal);
        audio = (root.TryGetProperty("assets", out var assets) ? assets.EnumerateArray() : default)
            .Where(a => a.TryGetProperty("mediaType", out var type) && type.GetString() == "wav" && a.TryGetProperty("native", out _))
            .Select(a => new PreparedAudioAsset(a.GetProperty("path").GetString()!, a.GetProperty("native").GetProperty("sha256").GetString()!,
                a.GetProperty("native").GetProperty("url").GetString()!)).ToFrozenDictionary(a => a.SourcePath, StringComparer.Ordinal);
        RenderRecipes = root.GetProperty("renderRecipes").EnumerateArray().Select(row =>
        {
            var id = row.GetProperty("id").GetString()!;
            if (!definitions.ContainsKey(id))
                throw new ArgumentException("Invalid prepared rules recipe identity.");
            return RenderRecipeFromRow(row);
        }).ToImmutableArray();
        if (RenderRecipes.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != RenderRecipes.Length ||
            RenderRecipes.Length != Definitions.Length)
            throw new ArgumentException("Missing or duplicate prepared rules recipe.");
        renderRecipes = RenderRecipes.ToFrozenDictionary(r => r.Id, StringComparer.Ordinal);
    }

    public static (PreparedContentCatalog Catalog, PreparedPackSummary Pack) LoadBundledFromDisk(
        string? pluginsDir = null, string? coreDir = null, string? cacheDir = null, string? readOnlyCacheDir = null)
    {
        var resolvedPlugins = PluginPackCompiler.LocateBundledPluginsDirectory(pluginsDir);
        var resolvedCore = PluginPackCompiler.LocateCoreDirectory(coreDir);
        var resolvedCache = !string.IsNullOrWhiteSpace(cacheDir)
            ? Path.GetFullPath(cacheDir)
            : Environment.GetEnvironmentVariable("FREETRAIN_PLUGIN_CACHE")
                ?? Path.Combine(Path.GetTempPath(), "freetrain-plugin-cache");
        var resolvedRoCache = readOnlyCacheDir
            ?? Environment.GetEnvironmentVariable("FREETRAIN_PLUGIN_READONLY_CACHE")
            ?? (Directory.Exists(Path.Combine(AppContext.BaseDirectory, "plugin-cache"))
                ? Path.Combine(AppContext.BaseDirectory, "plugin-cache") : null);
        var summary = PluginPackCompiler.PrepareSet(resolvedPlugins, resolvedCache, resolvedCore, resolvedRoCache);
        var catalog = Read(File.ReadAllBytes(summary.CatalogPath), summary.CatalogHash);
        return (catalog, summary);
    }

    private static (PreparedContentCatalog Catalog, PreparedPackSummary Pack) LoadFromDisk() => LoadBundledFromDisk();
}
