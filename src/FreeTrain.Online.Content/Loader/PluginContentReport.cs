using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content.Loader;

public enum ContentReportKind { Development, Population, All }

public enum ContentReportFormat { Markdown, Csv, Json, Html }

public sealed record ContentReportPack(string Id, string Version, string ContentKey);

/// <summary>
/// One city structure or land builder as the server binds it. <see cref="Price"/> is the
/// declared unit price: per floor for variable-height buildings and per tile for land.
/// <see cref="PricePerTile"/> is the automatic development sort key (CityBuilderPools).
/// </summary>
public sealed record ContentReportEntry(
    string PackId,
    string PluginId,
    string ContributionId,
    string SourceType,
    string Kind,
    string Name,
    string SourceName,
    int SizeX,
    int SizeY,
    int MinimumHeight,
    int MaximumHeight,
    long Price,
    long PricePerTile,
    bool ComputerCannotBuild,
    bool PlayerCannotBuild,
    string? Pool,
    int? Rank,
    string? Exclusion,
    int? LandValueMinimum,
    int? LandValueMaximum,
    string? PopulationKind,
    string? Population,
    int? Residents,
    int? ResidentsAtMaximumHeight,
    ImmutableArray<string> Categories);

public sealed record ContentReport(
    string Locale,
    ImmutableArray<ContentReportPack> Packs,
    ImmutableArray<ContentReportEntry> Entries)
{
    /// <summary>Structures pool by rank, then the variable-height pool by rank, then excluded entries.</summary>
    public IEnumerable<ContentReportEntry> DevelopmentOrder =>
        Entries.OrderBy(e => e.Pool switch { PluginContentReport.StructuresPool => 0, PluginContentReport.VariablePool => 1, _ => 2 })
            .ThenBy(e => e.Rank ?? int.MaxValue)
            .ThenBy(e => e.Kind, StringComparer.Ordinal)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .ThenBy(e => e.ContributionId, StringComparer.Ordinal);

    /// <summary>Entries with a population, largest residents (at maximum height) first.</summary>
    public IEnumerable<ContentReportEntry> PopulationOrder =>
        Entries.Where(e => e.Population != null)
            .OrderByDescending(e => e.ResidentsAtMaximumHeight ?? 0)
            .ThenByDescending(e => e.Residents ?? 0)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .ThenBy(e => e.ContributionId, StringComparer.Ordinal);
}

/// <summary>
/// Economics report over prepared plugin packs: automatic development order (price per tile)
/// and building population. Replaces the legacy report/*.xsl scripts. Bindings come from
/// <see cref="CityProfiles.ReadDefinitions"/> and ranks from <see cref="CityBuilderPools"/>, so
/// the numbers match the server exactly for the bundled pack.
/// </summary>
public static class PluginContentReport
{
    public const string StructuresPool = "structures";
    public const string VariablePool = "variable";
    private const int MaximumLandValueScan = 10_000_000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static ContentReportKind ParseKind(string value) => value.Trim().ToLowerInvariant() switch
    {
        "development" or "price" or "prices" => ContentReportKind.Development,
        "population" => ContentReportKind.Population,
        "all" => ContentReportKind.All,
        _ => throw new ArgumentException($"Unsupported report kind '{value}'. Expected development, population, or all.")
    };

    public static ContentReportFormat ParseFormat(string value) => value.Trim().ToLowerInvariant() switch
    {
        "md" or "markdown" => ContentReportFormat.Markdown,
        "csv" => ContentReportFormat.Csv,
        "json" => ContentReportFormat.Json,
        "html" or "htm" => ContentReportFormat.Html,
        _ => throw new ArgumentException($"Unsupported report format '{value}'. Expected markdown, csv, json, or html.")
    };

    /// <summary>
    /// Prepares each set (later sets may depend on earlier ones, as at server startup) into a
    /// temporary cache and builds one report over all of them.
    /// </summary>
    public static (ContentReport Report, ImmutableArray<PluginLoadIssue> Warnings) BuildFromSets(
        IReadOnlyList<string> setDirectories, string? coreDirectory = null, string? locale = null, string? cacheDirectory = null)
    {
        if (setDirectories.Count == 0) throw new ArgumentException("At least one plugin set directory is required.");
        var ownsCache = string.IsNullOrWhiteSpace(cacheDirectory);
        var cache = ownsCache ? Path.Combine(Path.GetTempPath(), "ft-report-" + Guid.NewGuid().ToString("N")) : Path.GetFullPath(cacheDirectory!);
        Directory.CreateDirectory(cache);
        try
        {
            var summaries = new List<PreparedPackSummary>();
            foreach (var dir in setDirectories)
                summaries.Add(PluginPackCompiler.PrepareSet(dir, cache, coreDirectory, referencePacks: summaries.ToArray()));
            var report = Build(summaries.Select(s => s.CatalogPath).ToArray(), locale);
            return (report, [.. summaries.SelectMany(s => s.Warnings)]);
        }
        finally
        {
            if (ownsCache)
                try { Directory.Delete(cache, recursive: true); } catch { }
        }
    }

    /// <summary>Builds the report from prepared <c>catalog.json</c> files (any pack, bundled or not).</summary>
    public static ContentReport Build(IReadOnlyList<string> catalogPaths, string? locale = null, CityDevelopmentSettings? settings = null)
    {
        var language = string.IsNullOrWhiteSpace(locale) ? "en" : locale.Trim();
        var developmentSettings = settings ?? CityDevelopmentSettings.NewCity;
        var packs = new List<ContentReportPack>();
        var structures = new List<CityStructureDefinition>();
        var ground = new List<CityGroundDefinition>();
        var info = new Dictionary<DefinitionReference, (PreparedDefinition Definition, CityContentBinding Binding, string Name, string SourceName, ImmutableArray<string> Categories)>();

        foreach (var path in catalogPaths)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = doc.RootElement;
            var packId = root.GetProperty("packId").GetString()!;
            if (packs.Any(p => p.Id == packId)) throw new ArgumentException($"Plugin pack '{packId}' was given more than once.");
            packs.Add(new(packId, root.GetProperty("version").GetString()!,
                root.TryGetProperty("contentKey", out var key) ? key.GetString() ?? "" : ""));

            var definitions = root.GetProperty("contributions").EnumerateArray().Select(PreparedContentCatalog.DefinitionFromRow).ToArray();
            var recipes = new Dictionary<string, RenderRecipe>(StringComparer.Ordinal);
            foreach (var row in root.GetProperty("renderRecipes").EnumerateArray())
            {
                var recipe = PreparedContentCatalog.RenderRecipeFromRow(row);
                recipes[recipe.Id] = recipe;
            }
            var set = CityProfiles.ReadDefinitions(packId, definitions, id => recipes.GetValueOrDefault(id));
            var byId = definitions.ToDictionary(d => d.Id, StringComparer.Ordinal);
            var localizations = root.TryGetProperty("localizations", out var l) && l.ValueKind == JsonValueKind.Object ? l : default;

            foreach (var binding in set.Bindings)
            {
                var d = byId[binding.Reference.ContributionId];
                var (sourceName, field) = DisplayName(d.Declaration);
                var name = Localize(localizations, d.PluginId, d.Id, field, language) ?? sourceName;
                info[binding.Reference] = (d, binding, name, sourceName, Categories(d.Declaration));
            }
            structures.AddRange(set.Structures);
            ground.AddRange(set.Ground);
        }

        var pools = CityBuilderPools.From(structures, ground);
        var ranks = new Dictionary<DefinitionReference, (string Pool, int Rank)>();
        for (var i = 0; i < pools.Structures.Length; i++) ranks[pools.Structures[i].Reference] = (StructuresPool, i + 1);
        for (var i = 0; i < pools.Variable.Length; i++) ranks[pools.Variable[i].Reference] = (VariablePool, i + 1);

        var entries = new List<ContentReportEntry>();
        foreach (var s in structures)
        {
            var (d, binding, name, sourceName, categories) = info[s.Reference];
            var kind = s.Kind switch
            {
                CityStructureKind.Fixed => "fixed",
                CityStructureKind.Variable => "variable",
                CityStructureKind.Half => "half-voxel",
                _ => "stadium"
            };
            var exclusion = s.Kind switch
            {
                CityStructureKind.Half => "half-voxel structures are not developed",
                CityStructureKind.Stadium => "special structure",
                _ => s.ComputerCannotBuild ? "computerCannotBuild" : null
            };
            var atMaximum = s.PopulationAt(s.MaximumHeight);
            entries.Add(Entry(s.Reference, d, binding, kind, name, sourceName, s.SizeX, s.SizeY, s.MinimumHeight, s.MaximumHeight,
                s.UnitPrice, s.PricePerArea, exclusion, s.Population, s.Kind == CityStructureKind.Variable, atMaximum?.Residents, categories));
        }
        foreach (var g in ground)
        {
            // Fences, forests, creeks and the bulldozer are land builders too; only list the
            // ones that take part in development or carry a population.
            if (g.ComputerCannotBuild && g.Population == null) continue;
            var (d, binding, name, sourceName, categories) = info[g.Reference];
            entries.Add(Entry(g.Reference, d, binding, "land", name, sourceName, 1, 1, 0, 0,
                g.Price, g.Price, g.ComputerCannotBuild ? "computerCannotBuild" : null, g.Population, false, g.Population?.Residents, categories));
        }

        return new ContentReport(language, [.. packs], [.. entries]);

        ContentReportEntry Entry(DefinitionReference reference, PreparedDefinition d, CityContentBinding binding, string kind,
            string name, string sourceName, int sizeX, int sizeY, int minimum, int maximum, long price, long pricePerTile,
            string? exclusion, Population? population, bool perFloor, int? residentsAtMaximum, ImmutableArray<string> categories)
        {
            var ranked = ranks.TryGetValue(reference, out var r) ? r : ((string Pool, int Rank)?)null;
            var window = ranked != null ? LandValueWindow(pricePerTile, developmentSettings) : null;
            return new ContentReportEntry(reference.PackId, d.PluginId, d.Id, d.Type, kind, name, sourceName,
                sizeX, sizeY, minimum, maximum, price, pricePerTile, binding.ComputerCannotBuild, binding.PlayerCannotBuild,
                ranked?.Pool, ranked?.Rank, ranked != null ? null : exclusion ?? "not a development candidate",
                window?.Minimum, window?.Maximum,
                population?.Kind, population == null ? null : DescribePopulation(population) + (perFloor ? " per floor" : ""),
                population?.Residents, population == null ? null : residentsAtMaximum, categories);
        }
    }

    /// <summary>
    /// Land values whose development price window (<see cref="CityChoice.PriceWindow"/>, or
    /// <see cref="CityDevelopment.PriceWindow"/> without balanced growth) contains <paramref name="pricePerTile"/>. Ignores the source's halving-search quirks.
    /// </summary>
    public static (int Minimum, int Maximum)? LandValueWindow(long pricePerTile, CityDevelopmentSettings settings)
    {
        int? low = null, high = null;
        var q = pricePerTile / 10000.0;
        var start = settings.LandPriceScale > 0
            ? (int)Math.Clamp(Math.Floor(Math.Min(q - 15, q / (settings.BalancedGrowth ? CityChoice.PriceRange : 1.2)) / settings.LandPriceScale) - 2, 0, MaximumLandValueScan)
            : 0;
        for (var land = start; land <= MaximumLandValueScan; land++)
        {
            (long Minimum, long Maximum) window;
            try { window = settings.BalancedGrowth ? CityChoice.PriceWindow(land, settings) : CityDevelopment.PriceWindow(land, settings); }
            catch (Exception) { break; }
            if (window.Minimum > pricePerTile) break;
            if (pricePerTile <= window.Maximum)
            {
                low ??= land;
                high = land;
            }
        }
        return low is int a && high is int b ? (a, b) : null;
    }

    public static string DescribePopulation(Population p) => p.Kind switch
    {
        "CombinationPopulation" => p.Children.IsDefaultOrEmpty ? "Combination (empty)" : string.Join(" + ", p.Children.Select(DescribePopulation)),
        "MultiplierPopulation" => $"({DescribePopulation(p.Children[0])}) × {p.Factor.ToString(CultureInfo.InvariantCulture)}",
        "PersistentPopulation" => $"Persistent ({DescribePopulation(p.Children[0])})",
        "StadiumPopulation" => $"Stadium (out {N(p.Base)}, in {N(p.Entering)})",
        _ => $"{ShortKind(p.Kind)} {N(p.Base)}"
    };

    private static string ShortKind(string kind) =>
        kind.EndsWith("Population", StringComparison.Ordinal) && kind.Length > "Population".Length ? kind[..^"Population".Length] : kind;

    private static (string Text, string Field) DisplayName(JsonElement declaration)
    {
        var name = Str(declaration, "name");
        return string.IsNullOrEmpty(name) ? (Str(declaration, "group"), "group") : (name, "name");
    }

    // Typed declarations carry string properties; untyped ones (e.g. the anonymous stadium)
    // keep the raw element tree, so fall back to the first matching child element's text.
    private static string Str(JsonElement e, string property)
    {
        if (e.ValueKind != JsonValueKind.Object) return "";
        if (e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString()!;
        if (e.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            foreach (var child in children.EnumerateArray())
                if (child.ValueKind == JsonValueKind.Object && child.TryGetProperty("tag", out var tag) && tag.GetString() == property &&
                    child.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                    return text.GetString()!.Trim();
        return "";
    }

    private static ImmutableArray<string> Categories(JsonElement declaration) =>
        declaration.ValueKind == JsonValueKind.Object && declaration.TryGetProperty("categories", out var c) && c.ValueKind == JsonValueKind.Array
            ? [.. c.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("byid", out _))
                .Select(x => x.GetProperty("byid").GetString() ?? "").Where(x => x.Length > 0)]
            : [];

    private static string? Localize(JsonElement localizations, string pluginId, string id, string field, string locale)
    {
        if (localizations.ValueKind != JsonValueKind.Object || !localizations.TryGetProperty(pluginId, out var plugin)) return null;
        if (plugin.TryGetProperty("sourceLocale", out var src) && src.GetString() == locale) return null;
        if (!plugin.TryGetProperty("locales", out var locales) || !locales.TryGetProperty(locale, out var table)) return null;
        if (!table.TryGetProperty($"{id}/{field}", out var entry) || !entry.TryGetProperty("text", out var text)) return null;
        var value = text.GetString();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    // ---- rendering ----------------------------------------------------------

    public static string Render(ContentReport report, ContentReportKind kind, ContentReportFormat format) => format switch
    {
        ContentReportFormat.Csv => RenderCsv(report, kind),
        ContentReportFormat.Json => RenderJson(report, kind),
        ContentReportFormat.Html => RenderHtml(report, kind),
        _ => RenderMarkdown(report, kind)
    };

    private const string DevelopmentIntro =
        "Automatic development keeps two pools (fixed buildings plus land builders, and variable-height buildings), " +
        "each sorted by price per tile. A site is offered the candidates whose price per tile falls inside the price " +
        "window of its land value, so the land value column shows where each candidate can appear (settings of a new city).";

    private const string PopulationIntro =
        "Residents is the population's base figure. Variable-height buildings multiply it by the number of floors.";

    private static readonly string[] DevelopmentHeaders =
        ["#", "Pool", "Name", "Plugin", "Size", "Floors", "Price", "Price/tile", "Land value", "Population", "ID"];

    private static readonly string[] PopulationHeaders =
        ["Name", "Plugin", "Kind", "Population", "Residents", "At max floors", "ID"];

    private static string[] DevelopmentCells(ContentReportEntry e) =>
    [
        e.Rank?.ToString(CultureInfo.InvariantCulture) ?? "—",
        e.Pool ?? $"— ({e.Exclusion})",
        e.Name,
        e.PluginId,
        e.Kind == "land" ? "tile" : $"{e.SizeX}×{e.SizeY}",
        Floors(e),
        N(e.Price) + (e.Kind == "variable" ? "/floor" : e.Kind == "land" ? "/tile" : ""),
        N(e.PricePerTile),
        e.LandValueMinimum is int lo && e.LandValueMaximum is int hi ? (lo == hi ? N(lo) : $"{N(lo)}–{N(hi)}") : "—",
        e.Population ?? "—",
        e.ContributionId
    ];

    private static string[] PopulationCells(ContentReportEntry e) =>
    [
        e.Name,
        e.PluginId,
        e.Kind,
        e.Population ?? "—",
        e.Residents is int r ? N(r) : "—",
        e.Kind == "variable" && e.ResidentsAtMaximumHeight is int m ? $"{N(m)} ({e.MaximumHeight} floors)" : "—",
        e.ContributionId
    ];

    private static string Floors(ContentReportEntry e) => e.Kind switch
    {
        "land" => "—",
        "variable" => $"{e.MinimumHeight}–{e.MaximumHeight}",
        _ => e.MinimumHeight.ToString(CultureInfo.InvariantCulture)
    };

    private static string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string PackLine(ContentReport report) =>
        string.Join(", ", report.Packs.Select(p => $"{p.Id} v{p.Version}" + (p.ContentKey.Length >= 12 ? $" ({p.ContentKey[..12]})" : "")));

    private static string RenderMarkdown(ContentReport report, ContentReportKind kind)
    {
        var sb = new StringBuilder();
        sb.Append("# FreeTrain plugin content report\n\n");
        sb.Append($"Packs: {PackLine(report)} · Locale: `{report.Locale}`\n");
        if (kind != ContentReportKind.Population)
        {
            var rows = report.DevelopmentOrder.ToArray();
            sb.Append("\n## Automatic development order\n\n").Append(DevelopmentIntro).Append('\n');
            sb.Append($"\n{rows.Count(e => e.Pool == StructuresPool)} structure and {rows.Count(e => e.Pool == VariablePool)} variable-height candidates; {rows.Count(e => e.Pool == null)} excluded.\n\n");
            MarkdownTable(sb, DevelopmentHeaders, rows.Select(DevelopmentCells));
        }
        if (kind != ContentReportKind.Development)
        {
            var rows = report.PopulationOrder.ToArray();
            sb.Append("\n## Building population\n\n").Append(PopulationIntro).Append('\n');
            sb.Append($"\n{rows.Length} definitions with population; {report.Entries.Count(e => e.Population == null)} without.\n\n");
            MarkdownTable(sb, PopulationHeaders, rows.Select(PopulationCells));
        }
        return sb.ToString();
    }

    private static void MarkdownTable(StringBuilder sb, string[] headers, IEnumerable<string[]> rows)
    {
        static string Cell(string s) => s.Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        sb.Append("| ").Append(string.Join(" | ", headers.Select(Cell))).Append(" |\n");
        sb.Append('|').Append(string.Concat(headers.Select(_ => " --- |"))).Append('\n');
        foreach (var row in rows)
            sb.Append("| ").Append(string.Join(" | ", row.Select(Cell))).Append(" |\n");
    }

    private static readonly string[] CsvHeaders =
    [
        "pack", "plugin", "id", "sourceType", "kind", "name", "sourceName", "sizeX", "sizeY", "minHeight", "maxHeight",
        "price", "pricePerTile", "computerCannotBuild", "playerCannotBuild", "pool", "rank", "exclusion",
        "landValueMin", "landValueMax", "populationKind", "population", "residents", "residentsAtMaxHeight", "categories"
    ];

    private static string RenderCsv(ContentReport report, ContentReportKind kind)
    {
        var sb = new StringBuilder();
        static string Field(string? s) =>
            s == null ? "" : s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        static string I(long? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "";
        static string B(bool v) => v ? "true" : "false";
        sb.Append(string.Join(',', CsvHeaders)).Append("\r\n");
        var rows = kind == ContentReportKind.Population ? report.PopulationOrder : report.DevelopmentOrder;
        foreach (var e in rows)
        {
            string?[] cells =
            [
                e.PackId, e.PluginId, e.ContributionId, e.SourceType, e.Kind, e.Name, e.SourceName,
                I(e.SizeX), I(e.SizeY), I(e.MinimumHeight), I(e.MaximumHeight), I(e.Price), I(e.PricePerTile),
                B(e.ComputerCannotBuild), B(e.PlayerCannotBuild), e.Pool, I(e.Rank), e.Exclusion,
                I(e.LandValueMinimum), I(e.LandValueMaximum), e.PopulationKind, e.Population, I(e.Residents),
                I(e.ResidentsAtMaximumHeight), string.Join(' ', e.Categories)
            ];
            sb.Append(string.Join(',', cells.Select(Field))).Append("\r\n");
        }
        return sb.ToString();
    }

    private static string RenderJson(ContentReport report, ContentReportKind kind)
    {
        var payload = new Dictionary<string, object?>
        {
            ["locale"] = report.Locale,
            ["packs"] = report.Packs,
        };
        if (kind != ContentReportKind.Population) payload["development"] = report.DevelopmentOrder.ToArray();
        if (kind != ContentReportKind.Development) payload["population"] = report.PopulationOrder.ToArray();
        return JsonSerializer.Serialize(payload, JsonOptions) + "\n";
    }

    private static string RenderHtml(ContentReport report, ContentReportKind kind)
    {
        var sb = new StringBuilder();
        static string H(string s) => WebUtility.HtmlEncode(s);
        sb.Append("<!doctype html>\n<html lang=\"").Append(H(report.Locale)).Append("\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>FreeTrain plugin content report</title>\n");
        sb.Append("<style>").Append(TableCss).Append("</style>\n</head><body>\n");
        sb.Append("<h1>FreeTrain plugin content report</h1>\n");
        sb.Append("<p>Packs: ").Append(H(PackLine(report))).Append(" · Locale: <code>").Append(H(report.Locale)).Append("</code></p>\n");
        if (kind != ContentReportKind.Population)
        {
            sb.Append("<h2>Automatic development order</h2>\n<p>").Append(H(DevelopmentIntro)).Append("</p>\n");
            HtmlTable(sb, DevelopmentHeaders, report.DevelopmentOrder.Select(e => (DevelopmentCells(e), e.Pool == null)), [0, 6, 7, 8]);
        }
        if (kind != ContentReportKind.Development)
        {
            sb.Append("<h2>Building population</h2>\n<p>").Append(H(PopulationIntro)).Append("</p>\n");
            HtmlTable(sb, PopulationHeaders, report.PopulationOrder.Select(e => (PopulationCells(e), false)), [4, 5]);
        }
        sb.Append("</body></html>\n");
        return sb.ToString();
    }

    internal const string TableCss =
        "body{font:14px/1.4 system-ui,sans-serif;margin:24px;background:#e1e7e1;color:#162c2b}" +
        "table.report{border-collapse:collapse;background:#fff;margin:8px 0 16px}" +
        "table.report th,table.report td{border:1px solid #a7b9b7;padding:2px 6px;vertical-align:top}" +
        "table.report th{background:#162c2b;color:#fff;text-align:left}" +
        "table.report td.num{text-align:right;white-space:nowrap}" +
        "table.report tr.excluded td{color:#6b7c7a}" +
        "table.report code{font-size:.8em}";

    internal static void HtmlTable(StringBuilder sb, string[] headers, IEnumerable<(string[] Cells, bool Muted)> rows, int[] numericColumns)
    {
        static string H(string s) => WebUtility.HtmlEncode(s);
        sb.Append("<table class=\"report\"><thead><tr>");
        foreach (var h in headers) sb.Append("<th>").Append(H(h)).Append("</th>");
        sb.Append("</tr></thead><tbody>\n");
        foreach (var (cells, muted) in rows)
        {
            sb.Append(muted ? "<tr class=\"excluded\">" : "<tr>");
            for (var i = 0; i < cells.Length; i++)
            {
                var isId = headers[i] == "ID";
                sb.Append(numericColumns.Contains(i) ? "<td class=\"num\">" : "<td>")
                    .Append(isId ? "<code>" + H(cells[i]) + "</code>" : H(cells[i])).Append("</td>");
            }
            sb.Append("</tr>\n");
        }
        sb.Append("</tbody></table>\n");
    }

    /// <summary>Development columns for one plugin's entries, as used by the gallery index.</summary>
    internal static void GalleryTable(StringBuilder sb, IEnumerable<ContentReportEntry> entries)
    {
        string[] headers = ["Name", "Kind", "Size", "Floors", "Price", "Price/tile", "Pool #", "Land value", "Population", "ID"];
        var rows = entries.Select(e =>
        {
            var c = DevelopmentCells(e);
            return (new[] { c[2], e.Kind, c[4], c[5], c[6], c[7], e.Pool != null ? $"{e.Pool} #{e.Rank}" : $"— ({e.Exclusion})", c[8], c[9], c[10] }, e.Pool == null);
        });
        HtmlTable(sb, headers, rows, [4, 5, 7]);
    }
}
