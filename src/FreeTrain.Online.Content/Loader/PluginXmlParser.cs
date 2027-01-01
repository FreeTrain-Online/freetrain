using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Xml;
using System.Xml.Linq;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content.Loader;

public static class PluginXmlParser
{
    public const int MaxXmlBytes = 8 * 1024 * 1024;
    private static readonly Regex SetIdRegex = new("^[a-z0-9][a-z0-9._-]{0,95}$", RegexOptions.CultureInvariant);
    private static readonly Regex LocaleRegex = new("^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$", RegexOptions.CultureInvariant);
    internal static bool IsLocaleTag(string tag) => LocaleRegex.IsMatch(tag);
    private static readonly Regex EncodingDeclRegex = new(@"<\?xml[^>]*encoding\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DtdOrEntityRegex = new(@"<!\s*(?:DOCTYPE|ENTITY)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex XIncludeRegex = new(@"http://www\.w3\.org/2001/XInclude", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static readonly FrozenSet<string> CategoryRequiredTypes = new[]
    {
        "commercial", "varHeightBuilding", "HalfVoxelStructure", "station",
        "railStationary", "railSignal", "blockSystemSignal", "passMonitorSignal", "monitoringPoint", "electricPole", "specialRail",
        "road", "DummyCar", "land", "specialStructure"
    }.ToFrozenSet(StringComparer.Ordinal);

    public static readonly FrozenSet<string> ReservedCoreTypes = new[]
    {
        "contribution", "menu", "dockingContent", "newGame",
        "trainController", "accountGenre", "spriteFactory", "spriteLoader",
        "ColorLibrary", "anonymous"
    }.ToFrozenSet(StringComparer.Ordinal);

    public static readonly FrozenSet<string> LocalizationFields = new[]
    {
        "title", "author", "name", "group", "subgroup", "design", "description", "company", "type"
    }.ToFrozenSet(StringComparer.Ordinal);

    public static readonly FrozenSet<string> KnownContributionTypes = new[]
    {
        "picture", "commercial", "varHeightBuilding", "HalfVoxelStructure",
        "station", "railStationary", "railSignal", "blockSystemSignal", "passMonitorSignal", "monitoringPoint", "electricPole",
        "specialRail", "road", "DummyCar", "land", "trainCar", "train",
        "colorMapTrainPicture", "trainDepartureBell", "bgm", "specialStructure", "colorScheme",
        // Core-only reserved types
        "contribution", "menu", "dockingContent", "newGame", "trainController",
        "accountGenre", "spriteFactory", "spriteLoader", "ColorLibrary", "anonymous",
        // Optional-set extension types
        "GenericStructure", "roadAccessory", "terrainOnlyNewGame"
    }.ToFrozenSet(StringComparer.Ordinal);

    public static readonly FrozenSet<string> KnownClassSelectors = new[]
    {
        // Factories
        "freetrain.framework.plugin.FixedClassContributionFactory",
        "freetrain.framework.plugin.DynamicContributionFactory",
        "freetrain.contributions.sound.BGMFactoryContributionFactory",
        "freetrain.contributions.train.TrainContributionFactory",
        "freetrain.world.rail.signal.RailSignalContributionFactory",
        // Land builders
        "freetrain.contributions.land.StaticLandBuilder",
        "freetrain.contributions.land.RandomLandBuilder",
        "freetrain.contributions.fence.FenceBuilder",
        "freetrain.contributions.fence.FenceRemover",
        "freetrain.world.land.forest.ForestBuilder",
        "freetrain.world.land.rice.RiceFieldBuilder",
        "freetrain.world.land.vinylhouse.XVinylHouseBuilder",
        "freetrain.world.land.vinylhouse.YVinylHouseBuilder",
        "freetrain.world.land.creek.eikichiya.CreekBuilder",
        // Train cars & trains
        "freetrain.contributions.train.SymTrainCarImpl",
        "freetrain.contributions.train.AsymTrainCarImpl",
        "freetrain.contributions.train.ReverseTrainCarImpl",
        "freetrain.contributions.train.ColoredTrainCarImpl",
        "freetrain.world.rail.cttrain.ColorTestTrainCar",
        "freetrain.contributions.train.ParamTrainImpl",
        "freetrain.contributions.train.PatternTrainImpl",
        // Roads
        "freetrain.contributions.road.StandardRoadContribution",
        "freetrain.contributions.road.A3RoadContribution",
        // Special rail
        "freetrain.world.rail.BridgeRailContributionImpl",
        "freetrain.world.rail.StealSupportedRailContributionImpl",
        "freetrain.world.rail.TunnelRailContributionImpl",
        "freetrain.world.rail.garage.TrainGarageContributionImpl",
        // Special structure
        "freetrain.world.soccerstadium.ContributionImpl",
        "freetrain.world.soccerstadium.StructureContributionImpl",
        "freetrain.world.terrain.terrace.TerraceContributionImpl",
        // Populations
        "freetrain.contributions.population.ResidentialPopulation",
        "freetrain.contributions.population.OfficePopulation",
        "freetrain.contributions.population.ShopperPopulation",
        "freetrain.contributions.population.RestaurantPopulation",
        "freetrain.contributions.population.AgriculturalPopulation",
        "freetrain.contributions.population.BarPopulation",
        "freetrain.contributions.population.BusinessInnPopulation",
        "freetrain.contributions.population.LeisureHotelPopulation",
        "freetrain.contributions.population.LeisureLandPopulation",
        "freetrain.contributions.population.SchoolPopulation",
        "freetrain.contributions.population.PersistentPopulation",
        "freetrain.contributions.population.ConstantPopulation",
        "freetrain.contributions.population.MultiplierPopulation",
        "freetrain.contributions.population.CombinationPopulation",
        "freetrain.contributions.population.HourlyPopulation",
        "freetrain.world.soccerstadium.PopulationImpl",
        // Core controllers, menus, docking, sprite factories/loaders, newGame
        "freetrain.world.rail.tattc.TATTrainControllerPlugIn",
        "freetrain.framework.graphics.ColorMappedSpriteFactoryContributionImpl",
        "freetrain.framework.graphics.HueTransformSpriteFactoryContributionImpl",
        "freetrain.framework.graphics.SimpleSpriteFactoryContributionImpl",
        "freetrain.framework.graphics.DefaultSpriteLoaderContributionImpl",
        "freetrain.contributions.others.EmptyNewGameContributionImpl",
        "freetrain.tools.terrainloader.TerrainOnlyNewGameContribution",
        "freetrain.world.accounting.genre.AccountGenre",
        "freetrain.world.road.accessory.RoadAccessoryContribution",
        "freetrain.world.road.dummycar.DummyCarContribution",
        "freetrain.world.rail.pole.MenuContributionImpl",
        "freetrain.world.rail.signal.MenuContributionImpl",
        "freetrain.world.rail.speedlimit.MenuContributionImpl",
        "freetrain.world.development.DevelopConfigurePlugin",
        "freetrain.world.rail.cttrain.ColorConfigCommand",
        "freetrain.world.accounting.AccountSummaryWindow",
        "freetrain.world.subsidiaries.MarketWindow",
        "freetrain.controllers.rail.TrainControllerDialog",
        "freetrain.controllers.rail.TrainInformationWindow",
        "freetrain.tools.capture.MenuContributionImpl",
        "freetrain.contributions.structs.GenericStructureContribution",
        "freetrain.world.structs.hv.HalfVoxelContribution",
        "freetrain.contributions.rail.StationContribution",
        "freetrain.contributions.rail.RailStationaryContribution",
        "freetrain.contributions.structs.CommercialStructureContribution",
        "freetrain.contributions.structs.VarHeightBuildingContribution",
        "freetrain.contributions.common.PictureContribution",
        "freetrain.contributions.common.ColorLibrary",
        "freetrain.contributions.sound.BGMContribution",
        "freetrain.contributions.sound.DepartureBellContribution",
        "freetrain.contributions.train.ColoredTrainPictureContribution",
        "freetrain.world.rail.electricpole.ElectricPoleContribution",
        "freetrain.world.rail.signal.RailSignalContribution",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static string NormalizeSafeRelativePath(string raw, string owner)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw new InvalidDataException($"{owner}: empty path.");
        var normalized = raw.Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains(':') || normalized.Contains('\0'))
            throw new InvalidDataException($"{owner}: absolute or invalid path '{raw}'.");
        var parts = normalized.Split('/', StringSplitOptions.None);
        var clean = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (part == "." && clean.Count == 0 && parts.Length == 1) return ".";
            if (part is "" or "." or "..")
                throw new InvalidDataException($"{owner}: path traversal or empty segment in '{raw}'.");
            clean.Add(part);
        }
        return string.Join('/', clean);
    }

    /// <summary>
    /// Case-insensitive path lookup within a root directory that rejects symlinks, escapes, and case collisions.
    /// </summary>
    public static string ResolveSafeFile(string baseDirectory, string relativePath, string owner)
    {
        var clean = NormalizeSafeRelativePath(relativePath, owner);
        var current = Path.GetFullPath(baseDirectory);
        var rootFull = current;
        foreach (var segment in clean.Split('/'))
        {
            if (!Directory.Exists(current))
                throw new InvalidDataException($"{owner}: missing directory for '{relativePath}'.");
            var entries = Directory.EnumerateFileSystemEntries(current)
                .Where(e => string.Equals(Path.GetFileName(e), segment, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (entries.Count == 0)
                throw new InvalidDataException($"{owner}: missing file '{relativePath}'.");
            if (entries.Count > 1)
                throw new InvalidDataException($"{owner}: ambiguous case-insensitive path '{relativePath}' (two files differ only in case).");
            var next = entries[0];
            var info = File.GetAttributes(next);
            if ((info & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"{owner}: symlink is not allowed at '{relativePath}'.");
            var nextFull = Path.GetFullPath(next);
            if (!nextFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.Ordinal) && nextFull != rootFull)
                throw new InvalidDataException($"{owner}: path escapes root directory '{relativePath}'.");
            current = nextFull;
        }
        if (!File.Exists(current))
            throw new InvalidDataException($"{owner}: '{relativePath}' is not a regular file.");
        return current;
    }

    public static void CheckDirectoryCaseCollisions(string directory, List<PluginLoadIssue> issues, string relativePrefix = "")
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            var name = Path.GetFileName(entry);
            var rel = string.IsNullOrEmpty(relativePrefix) ? name : relativePrefix + "/" + name;
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
            {
                issues.Add(new("error", rel, null, null, "Symlinks are not allowed inside plugin sets."));
                continue;
            }
            if (!seen.TryAdd(name, rel))
                issues.Add(new("error", rel, null, null, $"Case-insensitive filename collision with '{seen[name]}'."));
            if (Directory.Exists(entry))
                CheckDirectoryCaseCollisions(entry, issues, rel);
        }
    }

    public static XDocument ParseStrictUtf8Xml(byte[] raw, string owner, bool allowMissingEncodingDecl = false)
    {
        if (raw.Length > MaxXmlBytes)
            throw new InvalidDataException($"{owner}: XML exceeds {MaxXmlBytes} byte limit.");
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        string text;
        try
        {
            var span = raw.AsSpan();
            if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF) span = span[3..];
            text = utf8.GetString(span);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException($"{owner}: file is not valid UTF-8.");
        }
        if (DtdOrEntityRegex.IsMatch(text))
            throw new InvalidDataException($"{owner}: DOCTYPE and ENTITY declarations are not allowed.");
        if (XIncludeRegex.IsMatch(text))
            throw new InvalidDataException($"{owner}: XInclude is not allowed.");
        var enc = EncodingDeclRegex.Match(text[..Math.Min(text.Length, 256)]);
        if (enc.Success)
        {
            var declared = enc.Groups[1].Value.Trim();
            if (!declared.Equals("utf-8", StringComparison.OrdinalIgnoreCase) && !declared.Equals("utf8", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{owner}: XML must declare encoding=\"utf-8\" (found '{declared}').");
        }
        else if (!allowMissingEncodingDecl)
        {
            throw new InvalidDataException($"{owner}: XML must declare encoding=\"utf-8\".");
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var sr = new StringReader(text);
        using var reader = XmlReader.Create(sr, settings);
        return XDocument.Load(reader, LoadOptions.SetLineInfo);
    }

    public static PluginSetManifest ParsePluginSet(string rootDirectory)
    {
        var root = Path.GetFullPath(rootDirectory);
        var manifestPath = ResolveSafeFile(root, "plugin-set.xml", root);
        var doc = ParseStrictUtf8Xml(File.ReadAllBytes(manifestPath), "plugin-set.xml");
        var el = doc.Root ?? throw new InvalidDataException("plugin-set.xml: missing root element.");
        if (el.Name.LocalName != "plugin-set")
            throw new InvalidDataException($"plugin-set.xml:{LineOf(el)}: expected root <plugin-set>.");
        if (el.Attribute("schemaVersion")?.Value != "1")
            throw new InvalidDataException($"plugin-set.xml:{LineOf(el)}: schemaVersion must be \"1\".");
        var id = el.Attribute("id")?.Value ?? "";
        var version = el.Attribute("version")?.Value ?? "";
        if (!SetIdRegex.IsMatch(id))
            throw new InvalidDataException($"plugin-set.xml:{LineOf(el)}: invalid set id '{id}'.");
        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException($"plugin-set.xml:{LineOf(el)}: version is required.");

        var pluginsEl = el.Element("plugins") ?? throw new InvalidDataException("plugin-set.xml: missing <plugins> element.");
        var pluginsRootRaw = pluginsEl.Attribute("root")?.Value ?? "";
        var pluginsRoot = pluginsRootRaw == "." ? "." : NormalizeSafeRelativePath(pluginsRootRaw, "plugin-set.xml");
        var discovery = pluginsEl.Attribute("discovery")?.Value ?? "";
        if (discovery != "immediate-children")
            throw new InvalidDataException($"plugin-set.xml:{LineOf(pluginsEl)}: discovery must be \"immediate-children\".");
        var encoding = pluginsEl.Attribute("encoding")?.Value ?? "utf-8";
        if (!encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"plugin-set.xml:{LineOf(pluginsEl)}: unsupported encoding '{encoding}'. Convert the plugin manifests to UTF-8 and remove the attribute.");

        var creditsEl = el.Element("credits") ?? throw new InvalidDataException("plugin-set.xml: missing <credits> element.");
        var defaultLocale = creditsEl.Attribute("defaultLocale")?.Value ?? "";
        var locales = new Dictionary<string, PluginCredit>(StringComparer.Ordinal);
        foreach (var loc in creditsEl.Elements("locale"))
        {
            var lang = loc.Attribute("lang")?.Value ?? "";
            if (string.IsNullOrWhiteSpace(lang) || !LocaleRegex.IsMatch(lang) || locales.ContainsKey(lang))
                throw new InvalidDataException($"plugin-set.xml:{LineOf(loc)}: invalid or duplicate credits locale '{lang}'.");
            var title = (loc.Element("title")?.Value ?? "").Trim();
            var text = (loc.Element("text")?.Value ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(text))
                throw new InvalidDataException($"plugin-set.xml:{LineOf(loc)}: incomplete credits for locale '{lang}'.");
            locales[lang] = new PluginCredit(title, text);
        }
        if (string.IsNullOrWhiteSpace(defaultLocale) || !locales.ContainsKey(defaultLocale))
            throw new InvalidDataException($"plugin-set.xml:{LineOf(creditsEl)}: defaultLocale '{defaultLocale}' is missing from credits.");

        var notices = new List<string>();
        foreach (var n in el.Elements("notice"))
        {
            var p = NormalizeSafeRelativePath(n.Attribute("path")?.Value ?? "", "plugin-set.xml");
            // Notices are served as UTF-8 text, so any other encoding would reach players garbled.
            if (!Utf8.IsValid(File.ReadAllBytes(ResolveSafeFile(root, p, "plugin-set.xml"))))
                throw new InvalidDataException($"plugin-set.xml:{LineOf(n)}: notice '{p}' is not valid UTF-8. Convert it to UTF-8.");
            notices.Add(p);
        }
        if (notices.Count == 0)
            throw new InvalidDataException("plugin-set.xml: at least one <notice> element is required.");

        var exclusions = el.Elements("exclude").Select(x => new PluginSetExclusion(
            (x.Attribute("plugin")?.Value ?? "").Trim(),
            (x.Attribute("reason")?.Value ?? "").Trim())).ToImmutableArray();
        foreach (var ex in exclusions)
            if (string.IsNullOrWhiteSpace(ex.PluginId))
                throw new InvalidDataException("plugin-set.xml: <exclude> requires plugin attribute.");

        var includes = el.Elements("xml-include").Select(x => new PluginSetXmlInclude(
            NormalizeSafeRelativePath(x.Attribute("manifest")?.Value ?? "", "plugin-set.xml"),
            (x.Attribute("entity")?.Value ?? "").Trim(),
            NormalizeSafeRelativePath(x.Attribute("path")?.Value ?? "", "plugin-set.xml"))).ToImmutableArray();

        return new PluginSetManifest(root, id, version, pluginsRoot, discovery,
            new PluginCredits(defaultLocale, locales), notices.ToImmutableArray(), exclusions, includes);
    }

    public static ParsedPluginManifest ParsePluginManifest(
        string pluginId,
        string pluginDir,
        string sourcePath,
        bool isCoreSet,
        CategoryTree categories,
        List<PluginLoadIssue> issues)
    {
        var manifestPath = Path.Combine(pluginDir, "plugin.xml");
        if ((File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException($"{sourcePath}: symlink is not allowed at 'plugin.xml'.");
        var raw = File.ReadAllBytes(manifestPath);
        XDocument doc;
        try
        {
            doc = ParseStrictUtf8Xml(raw, sourcePath);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            issues.Add(new("error", sourcePath, ex is XmlException xe ? xe.LineNumber : null, null, ex.Message));
            return new ParsedPluginManifest(pluginId, pluginDir, sourcePath, "", "", "", "", [], [], [], null, new XElement("plug-in"));
        }

        var root = doc.Root!;
        if (root.Name.LocalName != "plug-in")
            issues.Add(new("error", sourcePath, LineOf(root), null, $"Root element must be <plug-in> (found <{root.Name.LocalName}>)."));

        var titles = root.Elements("title").ToList();
        var authors = root.Elements("author").ToList();
        if (titles.Count != 1) issues.Add(new("error", sourcePath, LineOf(root), null, $"Expected exactly 1 <title> element (found {titles.Count})."));
        if (authors.Count > 1 || (!isCoreSet && authors.Count != 1)) issues.Add(new("error", sourcePath, LineOf(root), null, $"Expected 1 <author> element (found {authors.Count})."));
        var title = titles.FirstOrDefault()?.Value.Trim() ?? "";
        var author = authors.FirstOrDefault()?.Value.Trim() ?? "";
        var homepages = root.Elements("homepage").ToList();
        if (homepages.Count > 1) issues.Add(new("error", sourcePath, LineOf(homepages[1]), null, "At most one <homepage> element is allowed."));
        var homepage = homepages.FirstOrDefault()?.Value.Trim() ?? "";
        var version = root.Element("version")?.Value.Trim() ?? "";

        var dependencies = new List<string>();
        foreach (var dep in root.Elements("depend"))
        {
            var on = (dep.Attribute("on")?.Value ?? "").Trim();
            if (string.IsNullOrEmpty(on))
                issues.Add(new("error", sourcePath, LineOf(dep), null, "<depend> requires a non-empty 'on' attribute."));
            else
                dependencies.Add(on);
        }

        var contribEls = root.Elements("contribution").ToList();
        if (contribEls.Count == 0)
            issues.Add(new("error", sourcePath, LineOf(root), null, "Plugin must declare at least one <contribution>."));

        var contributions = new List<TypedContribution>();
        var factories = new List<CoreMetaContributionRecord>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var contribXmlById = new Dictionary<string, XElement>(StringComparer.Ordinal);

        foreach (var cel in contribEls)
        {
            var line = LineOf(cel);
            var type = (cel.Attribute("type")?.Value ?? "").Trim();
            var id = (cel.Attribute("id")?.Value ?? "").Trim();
            if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(id))
            {
                issues.Add(new("error", sourcePath, line, id, "<contribution> requires non-empty 'type' and 'id' attributes."));
                continue;
            }
            if (!seenIds.Add(id))
            {
                issues.Add(new("error", sourcePath, line, id, $"Duplicate contribution id '{id}' in plugin."));
                continue;
            }
            contribXmlById[id] = cel;

            if (!KnownContributionTypes.Contains(type))
            {
                issues.Add(new("error", sourcePath, line, id, $"Unknown or unsupported contribution type '{type}'."));
                continue;
            }
            if (!isCoreSet && ReservedCoreTypes.Contains(type))
            {
                issues.Add(new("error", sourcePath, line, id, $"Contribution type '{type}' is reserved for core plugins."));
                continue;
            }

            // Validate <class name="..."/> selectors if present
            var classEl = cel.Element("class");
            var className = classEl?.Attribute("name")?.Value.Trim() ?? "";
            if (!string.IsNullOrEmpty(className) && !KnownClassSelectors.Contains(className))
            {
                issues.Add(new("error", sourcePath, LineOf(classEl!), id, $"Unknown <class name=\"{className}\"/> selector."));
                continue;
            }

            // Validate categories on the 12 catalog types
            var catList = new List<CategoryMembership>();
            foreach (var catEl in cel.Elements("category"))
            {
                var byId = (catEl.Attribute("byid")?.Value ?? "").Trim();
                var hideAttr = catEl.Attribute("hide")?.Value.Trim();
                var hide = string.Equals(hideAttr, "true", StringComparison.OrdinalIgnoreCase);
                if (hideAttr != null && !hideAttr.Equals("true", StringComparison.OrdinalIgnoreCase) && !hideAttr.Equals("false", StringComparison.OrdinalIgnoreCase))
                    issues.Add(new("error", sourcePath, LineOf(catEl), id, $"Invalid category hide attribute '{hideAttr}'."));
                if (string.IsNullOrEmpty(byId) || !categories.ValidIds.Contains(byId))
                    issues.Add(new("error", sourcePath, LineOf(catEl), id, $"Unknown category byid=\"{byId}\"."));
                else
                    catList.Add(new CategoryMembership(byId, hide));
            }
            // ExAV lists road accessories in their own window and no set files them. The catalog shows
            // only filed designs, so one without a category goes to 道路関連物 (Road Accessories), beside the cars.
            if (type == "roadAccessory" && catList.Count == 0 && categories.ValidIds.Contains("81"))
                catList.Add(new CategoryMembership("81", false));
            if (CategoryRequiredTypes.Contains(type) && catList.Count == 0)
                issues.Add(new("error", sourcePath, line, id, $"Contribution type '{type}' requires at least one direct <category byid=\"...\"/> child."));

            try
            {
                if (type == GenericStructureExpansion.Type)
                {
                    var (parent, children) = GenericStructureExpansion.Parse(cel, id, pluginId, sourcePath, line,
                        catList.ToImmutableArray(), ParsePopulation(cel.Element("population"), sourcePath, id, issues));
                    contributions.Add(parent);
                    foreach (var child in children)
                    {
                        if (!seenIds.Add(child.Id))
                            issues.Add(new("error", sourcePath, line, child.Id, $"Generated contribution id '{child.Id}' collides with another contribution in the plugin."));
                        else
                            contributions.Add(child);
                    }
                    continue;
                }
                var parsed = ParseTypedContribution(cel, id, pluginId, type, className, sourcePath, line, catList.ToImmutableArray(), pluginDir, issues);
                if (parsed is CoreMetaContributionRecord cm && type == "contribution")
                    factories.Add(cm);
                else if (parsed != null)
                    contributions.Add(parsed);
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or OverflowException or ArgumentException)
            {
                issues.Add(new("error", sourcePath, line, id, ex.Message));
            }
        }

        // Validate <localizations>
        PluginLocalizations? localizations = null;
        var locBlocks = root.Elements("localizations").ToList();
        if (locBlocks.Count > 1)
            issues.Add(new("error", sourcePath, LineOf(locBlocks[1]), null, "Duplicate <localizations> block."));
        else if (locBlocks.Count == 1)
            localizations = ParseLocalizations(locBlocks[0], root, contribXmlById, sourcePath, issues);

        return new ParsedPluginManifest(
            pluginId, pluginDir, sourcePath, title, author, homepage, version,
            dependencies.ToImmutableArray(), contributions.ToImmutableArray(), factories.ToImmutableArray(),
            localizations, root);
    }

    private static TypedContribution? ParseTypedContribution(
        XElement cel, string id, string pluginId, string type, string className,
        string sourcePath, int line, ImmutableArray<CategoryMembership> cats,
        string pluginDir, List<PluginLoadIssue> issues)
    {
        string Str(string tag, string fallback = "") => (cel.Element(tag)?.Value ?? fallback).Trim();
        string? OptStr(string tag) => cel.Element(tag)?.Value.Trim();
        int Int(string tag, int min = int.MinValue, int max = int.MaxValue)
        {
            var raw = cel.Element(tag)?.Value.Trim() ?? throw new InvalidDataException($"Missing <{tag}>.");
            var v = int.Parse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (v < min || v > max) throw new InvalidDataException($"<{tag}> value {v} out of range [{min}..{max}].");
            return v;
        }
        int OptInt(string tag, int fallback, int min = int.MinValue, int max = int.MaxValue)
        {
            var el = cel.Element(tag);
            if (el == null) return fallback;
            var v = int.Parse(el.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (v < min || v > max) throw new InvalidDataException($"<{tag}> value {v} out of range [{min}..{max}].");
            return v;
        }
        long Long(string tag) => long.Parse(cel.Element(tag)?.Value.Trim() ?? throw new InvalidDataException($"Missing <{tag}>."), NumberStyles.Integer, CultureInfo.InvariantCulture);
        (int X, int Y) Pair(string tag)
        {
            var raw = cel.Element(tag)?.Value.Trim() ?? throw new InvalidDataException($"Missing <{tag}>.");
            var p = raw.Split(',');
            if (p.Length != 2) throw new InvalidDataException($"<{tag}> expected 'x,y', got '{raw}'.");
            return (int.Parse(p[0].Trim(), CultureInfo.InvariantCulture), int.Parse(p[1].Trim(), CultureInfo.InvariantCulture));
        }

        switch (type)
        {
            case "picture":
            {
                var picEl = cel.Element("picture") ?? throw new InvalidDataException("Missing <picture> element.");
                return new PictureContributionRecord(id, pluginId, sourcePath, line, ParsePictureSpec(picEl, pluginDir, sourcePath, id, issues));
            }
            case "commercial":
            {
                var (sx, sy) = Pair("size");
                var h = Int("height", 1, 256);
                var price = Long("price");
                var pop = ParsePopulation(cel.Element("population"), sourcePath, id, issues);
                var spr = cel.Element("sprite") ?? throw new InvalidDataException("Missing <sprite>.");
                return new CommercialContributionRecord(id, pluginId, sourcePath, line, cats,
                    Str("name"), Str("group"), OptStr("subgroup"), price, sx, sy, h,
                    cel.Element("computerCannotBuild") != null, cel.Element("playerCannotBuild") != null, pop, spr);
            }
            case "varHeightBuilding":
            {
                var (sx, sy) = Pair("size");
                var minH = OptInt("minHeight", 1, 1, 256);
                var maxH = Int("maxHeight", minH, 256);
                var price = Long("price");
                var pop = ParsePopulation(cel.Element("population"), sourcePath, id, issues);
                var pics = cel.Element("pictures") ?? throw new InvalidDataException("Missing <pictures>.");
                return new VarHeightBuildingContributionRecord(id, pluginId, sourcePath, line, cats,
                    Str("name"), Str("group"), OptStr("subgroup"), price, sx, sy, minH, maxH,
                    cel.Element("computerCannotBuild") != null, cel.Element("playerCannotBuild") != null, pop, pics);
            }
            case "HalfVoxelStructure":
            {
                var h = Int("height", 0, 256);
                var price = Long("price");
                var pop = ParsePopulation(cel.Element("population"), sourcePath, id, issues);
                var spr = cel.Element("sprite") ?? throw new InvalidDataException("Missing <sprite>.");
                return new HalfVoxelContributionRecord(id, pluginId, sourcePath, line, cats,
                    Str("name"), Str("group"), OptStr("subgroup"), price, h,
                    cel.Element("computerCannotBuild") != null, cel.Element("playerCannotBuild") != null, pop, spr);
            }
            case "station":
            {
                var (sx, sy) = Pair("size");
                var h = Int("height", 1, 256);
                var price = Long("price");
                var opCost = cel.Element("operationCost") != null ? Long("operationCost") : 0;
                var spr = cel.Element("sprite") ?? throw new InvalidDataException("Missing <sprite>.");
                return new StationContributionRecord(id, pluginId, sourcePath, line, cats,
                    Str("name"), Str("group"), price, opCost, sx, sy, h, spr);
            }
            case "railStationary":
            {
                var (sx, sy) = Pair("size");
                var h = Int("height", 1, 256);
                var price = Long("price");
                var spr = cel.Element("sprite") ?? throw new InvalidDataException("Missing <sprite>.");
                return new RailStationaryContributionRecord(id, pluginId, sourcePath, line, cats,
                    Str("name"), Str("group"), price, sx, sy, h, spr);
            }
            case "railSignal" or "blockSystemSignal" or "passMonitorSignal" or "monitoringPoint":
            {
                var side = Str("side");
                if (side is not ("left" or "right")) throw new InvalidDataException($"<side> must be 'left' or 'right' (got '{side}').");
                var pic = cel.Element("picture") ?? throw new InvalidDataException("Missing <picture>.");
                return new RailSignalContributionRecord(id, pluginId, sourcePath, line, cats, Str("name"), side, pic, type);
            }
            case "electricPole":
            {
                var spr = cel.Element("sprite") ?? throw new InvalidDataException("Missing <sprite>.");
                return new ElectricPoleContributionRecord(id, pluginId, sourcePath, line, cats, Str("name"), spr);
            }
            case "specialRail":
            {
                if (string.IsNullOrEmpty(className)) throw new InvalidDataException("<specialRail> requires <class name=\"...\"/>.");
                return new SpecialRailContributionRecord(id, pluginId, className, sourcePath, line, cats, Str("name"));
            }
            case "road":
            {
                if (string.IsNullOrEmpty(className)) throw new InvalidDataException("<road> requires <class name=\"...\"/>.");
                var styleEl = cel.Element("style");
                var style = styleEl?.Attribute("name")?.Value.Trim() ?? styleEl?.Attribute("Type")?.Value.Trim() ?? "street";
                var sidewalk = styleEl?.Attribute("sidewalk")?.Value.Trim() ?? styleEl?.Attribute("Sidewalk")?.Value.Trim() ?? "shoulder";
                var lanes = int.Parse(styleEl?.Attribute("lanes")?.Value.Trim() ?? styleEl?.Attribute("CarLanes")?.Value.Trim() ?? "2", CultureInfo.InvariantCulture);
                // Corners cut straight across make a staircase of them look like a straight diagonal road.
                var corners = styleEl?.Attribute("corners")?.Value.Trim() ?? "round";
                if (corners is not ("round" or "straight")) throw new InvalidDataException($"Road corners must be \"round\" or \"straight\", not \"{corners}\".");
                if (corners == "straight" && className != "freetrain.contributions.road.StandardRoadContribution")
                    throw new InvalidDataException("Only StandardRoadContribution has corner pictures that can be \"straight\".");
                // The second sheet shapes corners and streets where diagonal roads run and join.
                var diagonal = cel.Element("diagonal");
                var junctions = diagonal?.Attribute("junctions")?.Value.Trim() ?? "plain";
                if (junctions is not ("plain" or "shaped")) throw new InvalidDataException($"Diagonal junctions must be \"plain\" or \"shaped\", not \"{junctions}\".");
                if (diagonal != null)
                {
                    if (className != "freetrain.contributions.road.StandardRoadContribution")
                        throw new InvalidDataException("Only StandardRoadContribution can have a <diagonal> sheet.");
                    if (corners == "straight")
                        throw new InvalidDataException("A road has either straight corners or a <diagonal> sheet, not both.");
                    diagonal = diagonal.Element("picture") ?? throw new InvalidDataException("<diagonal> requires a <picture>.");
                }
                var pic = cel.Element("picture") ?? throw new InvalidDataException("Missing <picture>.");
                return new RoadContributionRecord(id, pluginId, className, sourcePath, line, cats,
                    Str("name"), Str("description"), style, sidewalk, lanes, corners == "straight", diagonal, junctions == "shaped", pic);
            }
            case "DummyCar":
            {
                var spr = cel.Element("sprite") ?? throw new InvalidDataException("Missing <sprite>.");
                return new DummyCarContributionRecord(id, pluginId, sourcePath, line, cats, Str("name"), OptStr("group"), spr);
            }
            case "land":
            {
                if (string.IsNullOrEmpty(className)) throw new InvalidDataException("<land> requires <class name=\"...\"/>.");
                var price = cel.Element("price") != null ? Long("price") : 0;
                int gx = 1, gy = 1;
                if (cel.Element("grid") != null) (gx, gy) = Pair("grid");
                int? count = cel.Element("count") != null ? Int("count", 1, 256) : null;
                int? density = cel.Element("density") != null ? Int("density", 0, ForestTerrain.MaxDensity) : null;
                var pop = ParsePopulation(cel.Element("population"), sourcePath, id, issues);
                return new LandContributionRecord(id, pluginId, className, sourcePath, line, cats,
                    Str("name"), Str("group"), price, gx, gy, count, density,
                    cel.Element("computerCannotBuild") != null, cel.Element("playerCannotBuild") != null, pop, cel);
            }
            case "trainCar":
            {
                if (string.IsNullOrEmpty(className)) throw new InvalidDataException("<trainCar> requires <class name=\"...\"/>.");
                var baseRef = cel.Element("base")?.Attribute("carRef")?.Value.Trim();
                int cap = 0, seated = 0;
                if (className != "freetrain.contributions.train.ReverseTrainCarImpl" &&
                    className != "freetrain.world.rail.cttrain.ColorTestTrainCar")
                {
                    cap = Int("capacity", 0, 10000);
                    seated = OptInt("seatedcapacity", 0, 0, 10000);
                }
                return new TrainCarContributionRecord(id, pluginId, className, sourcePath, line, cap, seated, baseRef, cel);
            }
            case "train":
            {
                var impl = string.IsNullOrEmpty(className) ? "freetrain.contributions.train.ParamTrainImpl" : className;
                var price = Int("price", 0);
                var speed = Str("speed");
                var fare = Int("fare", 0);
                var amenity = OptInt("amenity", 100, 0, 1000);
                // ExAV silently reads an unknown range as "short"; reject it here so that a typo is reported.
                var tripRange = Str("triprange", "short");
                if (tripRange is not ("short" or "middle" or "long"))
                    throw new InvalidDataException($"<triprange> must be 'short', 'middle' or 'long' (got '{tripRange}').");
                string? head = null, body = null, tail = null;
                Dictionary<int, ImmutableArray<string>>? patterns = null;
                if (impl == "freetrain.contributions.train.ParamTrainImpl")
                {
                    var comp = cel.Element("composition") ?? throw new InvalidDataException("Missing <composition>.");
                    head = comp.Element("head")?.Attribute("carRef")?.Value.Trim();
                    body = comp.Element("body")?.Attribute("carRef")?.Value.Trim() ?? throw new InvalidDataException("Train composition requires <body>.");
                    tail = comp.Element("tail")?.Attribute("carRef")?.Value.Trim();
                }
                else if (impl == "freetrain.contributions.train.PatternTrainImpl")
                {
                    var cfg = cel.Element("config") ?? throw new InvalidDataException("Missing <config>.");
                    var carMap = new Dictionary<char, string>();
                    foreach (var car in cfg.Elements("car"))
                    {
                        var ch = car.Attribute("char")?.Value ?? "";
                        var cRef = car.Attribute("ref")?.Value.Trim() ?? "";
                        if (ch.Length != 1 || string.IsNullOrEmpty(cRef) || !carMap.TryAdd(ch[0], cRef))
                            throw new InvalidDataException("Invalid or duplicate pattern <car>.");
                    }
                    patterns = new();
                    foreach (var comp in cfg.Elements("composition"))
                    {
                        var symbols = string.Concat(comp.Value.Where(c => !char.IsWhiteSpace(c)));
                        if (symbols.Length is < 1 or > 100 || patterns.ContainsKey(symbols.Length))
                            throw new InvalidDataException("Invalid or duplicate pattern <composition>.");
                        patterns[symbols.Length] = symbols.Select(s => carMap.TryGetValue(s, out var r)
                            ? r : throw new InvalidDataException($"Undefined pattern char '{s}'.")).ToImmutableArray();
                    }
                    if (patterns.Count == 0) throw new InvalidDataException("Missing train <composition> patterns.");
                }
                else
                {
                    throw new InvalidDataException($"Unsupported train implementation '{impl}'.");
                }
                return new TrainContributionRecord(id, pluginId, impl, sourcePath, line,
                    Str("company"), Str("type"), Str("name"), Str("author"), Str("description"),
                    price, speed, fare, amenity, tripRange, head, body, tail, patterns, cel);
            }
            case "colorMapTrainPicture":
                return new ColorMapTrainPictureContributionRecord(id, pluginId, sourcePath, line, Str("name"), Str("author"), cel);
            case "trainDepartureBell":
            {
                var href = cel.Element("sound")?.Attribute("href")?.Value.Trim() ?? throw new InvalidDataException("Missing <sound href=\"...\"/>.");
                ResolveSafeFile(pluginDir, href, sourcePath);
                return new TrainDepartureBellContributionRecord(id, pluginId, sourcePath, line, Str("name"), href);
            }
            case "bgm":
            {
                var hrefElement = cel.Element("href");
                var href = NormalizeSafeRelativePath(Str("href"), sourcePath);
                var full = ResolveSafeFile(pluginDir, href, sourcePath);
                var metadata = hrefElement?.Attribute("metadata")?.Value.Trim();
                BgmRecording? recording = null;
                switch (Path.GetExtension(href).ToLowerInvariant())
                {
                    case ".mid" or ".midi" when metadata == null:
                        break;
                    case ".opus" when !string.IsNullOrEmpty(metadata):
                        if (href.IndexOfAny(['?', '#', '%']) >= 0 || href.Any(char.IsControl))
                            throw new InvalidDataException($"Invalid BGM media path '{href}'.");
                        recording = ReadBgmRecording(pluginDir, metadata, id, href, full, sourcePath);
                        break;
                    default:
                        throw new InvalidDataException("BGM requires an Opus <href metadata=\"...\"> or a legacy MIDI <href>.");
                }
                return new BgmContributionRecord(id, pluginId, sourcePath, line, Str("name"), Str("author"), href, recording);
            }
            case "specialStructure":
                if (string.IsNullOrEmpty(className)) throw new InvalidDataException("<specialStructure> requires <class name=\"...\"/>.");
                return new SpecialStructureContributionRecord(id, pluginId, className, sourcePath, line, cats, Str("name"), cel);
            case "colorScheme":
            {
                var (colors, tiles) = ParseColorScheme(cel, pluginDir, sourcePath);
                return new ColorSchemeContributionRecord(id, pluginId, sourcePath, line, Str("name"), colors, tiles);
            }
            case "ColorLibrary":
            {
                var colors = new List<(byte R, byte G, byte B)>();
                foreach (var el in cel.Elements("element"))
                {
                    colors.Add(ParseRgb(el.Attribute("color")?.Value.Trim() ?? throw new InvalidDataException("Missing color attribute in ColorLibrary.")));
                }
                return new ColorLibraryContributionRecord(id, pluginId, sourcePath, line, Str("name"), colors.ToImmutableArray());
            }
            case "contribution":
            {
                var targetName = Str("name");
                var targetImpl = cel.Element("implementation")?.Attribute("name")?.Value.Trim();
                return new CoreMetaContributionRecord(id, pluginId, type, className, sourcePath, line,
                    targetName, targetName, targetImpl, null, 0, 0, 0, 0, 0, cel, cats);
            }
            case "menu" or "dockingContent" or "newGame" or "trainController" or "accountGenre" or "spriteFactory" or "spriteLoader" or "anonymous":
            {
                var impl = !string.IsNullOrEmpty(className) ? className : type switch
                {
                    "accountGenre" => "freetrain.world.accounting.genre.AccountGenre",
                    _ => ""
                };
                var pop = ParsePopulation(cel.Element("population"), sourcePath, id, issues);
                int cap = OptInt("capacity", 0, 0);
                int sx = 0, sy = 0, h = 0;
                if (cel.Element("size") != null) (sx, sy) = Pair("size");
                if (cel.Element("height") != null) h = OptInt("height", 0, 0, 256);
                long price = cel.Element("price") != null ? Long("price") : 0;
                return new CoreMetaContributionRecord(id, pluginId, type, impl, sourcePath, line,
                    OptStr("name"), null, null, pop, cap, sx, sy, h, price, cel, cats);
            }
            case "terrainOnlyNewGame":
            {
                var (sx, sy) = Pair("size");
                int h = Int("height", 1, WorldCreationProfile.MaxLevels), water = Int("waterLevel", 0, h - 1);
                if (sx is < 1 or > WorldCreationProfile.MaxSide || sy is < 1 or > WorldCreationProfile.MaxSide || (long)sx * sy > WorldCreationProfile.MaxCells)
                    throw new InvalidDataException($"<size> {sx},{sy} exceeds the world size limits.");
                var href = cel.Element("image")?.Attribute("href")?.Value.Trim() ?? throw new InvalidDataException("Missing <image href>.");
                if (new FileInfo(ResolveSafeFile(pluginDir, href, sourcePath)).Length is < 1 or > WorldCreationProfile.MaxImageBytes)
                    throw new InvalidDataException($"Heightmap image '{href}' is empty or too large.");
                return new FixedHeightmapContributionRecord(id, pluginId,
                    !string.IsNullOrEmpty(className) ? className : "freetrain.tools.terrainloader.TerrainOnlyNewGameContribution",
                    sourcePath, line, OptStr("name"), Str("description"), Str("author"), href, sx, sy, h, water);
            }
            case "roadAccessory":
            {
                var impl = !string.IsNullOrEmpty(className) ? className : "freetrain.world.road.accessory.RoadAccessoryContribution";
                return new OptionalContributionRecord(id, pluginId, type, impl, sourcePath, line, cats, OptStr("name"), cel);
            }
            default:
                issues.Add(new("error", sourcePath, line, id, $"Unhandled contribution type '{type}'."));
                return null;
        }
    }

    private static (byte R, byte G, byte B) ParseRgb(string raw)
    {
        var parts = raw.Split(',');
        if (parts.Length != 3 ||
            !byte.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var b))
            throw new InvalidDataException($"Invalid RGB color '{raw}'.");
        return (r, g, b);
    }

    private static (ColorSchemeColors Colors, ImmutableSortedDictionary<string, string> Tiles) ParseColorScheme(
        XElement cel, string pluginDir, string sourcePath)
    {
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        var tiles = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var el in cel.Elements())
        {
            var tag = el.Name.LocalName;
            if (tag == "name") continue;
            // titleBar is optional, so a misspelled element must not pass as an omitted one.
            if (tag is not ("menuBar" or "windowBackground" or "primaryButton" or "alternativeButton" or "inactiveButton" or "titleBar"))
                throw new InvalidDataException($"Unknown color scheme element <{tag}>.");
            var color = el.Attribute("color")?.Value.Trim();
            var src = el.Attribute("src")?.Value.Trim();
            if (color == null == (src == null))
                throw new InvalidDataException($"<{tag}> requires either color=\"r,g,b\" or src=\"tile.png\".");
            var (r, g, b) = src != null ? TileColor(ResolveSafeFile(pluginDir, src, sourcePath), src) : ParseRgb(color!);
            if (src != null) tiles[tag] = NormalizeSafeRelativePath(src, sourcePath);
            if (!colors.TryAdd(tag, $"#{r:x2}{g:x2}{b:x2}")) throw new InvalidDataException($"Duplicate <{tag}>.");
        }
        if (string.IsNullOrWhiteSpace(cel.Element("name")?.Value)) throw new InvalidDataException("Missing <name>.");
        string Color(string tag) => colors.GetValueOrDefault(tag) ?? throw new InvalidDataException($"Missing <{tag} color=\"r,g,b\"/>.");
        if (!colors.ContainsKey("titleBar") && tiles.TryGetValue("primaryButton", out var primaryTile)) tiles["titleBar"] = primaryTile;
        return (new(Color("menuBar"), Color("windowBackground"), Color("primaryButton"), Color("alternativeButton"),
            Color("inactiveButton"), colors.GetValueOrDefault("titleBar") ?? Color("primaryButton")), tiles.ToImmutable());
    }

    /// <summary>A tile's average color, which the browser shows until the bitmap has loaded.</summary>
    private static (byte R, byte G, byte B) TileColor(string file, string src)
    {
        var rgb = PluginImageCodec.DecodePng(File.ReadAllBytes(file), requireRgb8: true, owner: src).Rgb;
        var sums = new long[3];
        for (var i = 0; i < rgb.Length; i++) sums[i % 3] += rgb[i];
        byte Mean(int channel) => (byte)Math.Round(sums[channel] * 3.0 / rgb.Length);
        return (Mean(0), Mean(1), Mean(2));
    }

    private static BgmRecording ReadBgmRecording(string pluginDir, string metadata, string id, string href, string audioPath, string owner)
    {
        var metadataPath = ResolveSafeFile(pluginDir, metadata, owner);
        try
        {
            using var jsonStream = File.OpenRead(metadataPath);
            using var json = JsonDocument.Parse(jsonStream);
            var root = json.RootElement;
            if (root.GetProperty("sampleRate").GetInt32() != 48000)
                throw new InvalidDataException($"BGM metadata '{metadata}' must use a sampleRate of 48000.");

            var matches = root.GetProperty("tracks").EnumerateArray()
                .Where(row => row.GetProperty("id").GetString() == id && row.GetProperty("recording").GetString() == href)
                .ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException($"BGM metadata '{metadata}' must contain one entry for '{id}' and '{href}'.");

            var track = matches[0];
            var period = track.GetProperty("periodFrames").GetInt32();
            var margin = track.GetProperty("marginFrames").GetInt32();
            if (margin <= 0 || period <= margin || period + 2L * margin > int.MaxValue)
                throw new InvalidDataException($"Invalid BGM loop frames in '{metadata}' for '{href}'.");

            using var audio = File.OpenRead(audioPath);
            Span<byte> header = stackalloc byte[64];
            var prefix = header[..audio.ReadAtLeast(header, header.Length, false)];
            if (!prefix.StartsWith("OggS"u8) || prefix.IndexOf("OpusHead"u8) < 0)
                throw new InvalidDataException($"BGM file '{href}' must be an Ogg Opus recording.");
            audio.Position = 0;
            var sha = Convert.ToHexStringLower(SHA256.HashData(audio));
            if (audio.Length != track.GetProperty("bytes").GetInt64() || sha != track.GetProperty("sha256").GetString())
                throw new InvalidDataException($"BGM recording '{href}' does not match the byte count or SHA-256 in '{metadata}'.");

            string? ReadCredit(string field) => track.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
            return new BgmRecording(period, margin, sha, audio.Length,
                Bank: ReadCredit("bank"),
                Renderer: ReadCredit("renderer"), RendererVersion: ReadCredit("rendererVersion"));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException)
        {
            throw new InvalidDataException($"Invalid BGM metadata '{metadata}' for '{href}': {ex.Message}", ex);
        }
    }

    internal static ParsedPictureSpec ParsePictureSpec(XElement picEl, string pluginDir, string sourcePath, string contribId, List<PluginLoadIssue> issues)
    {
        var baseSrc = picEl.Attribute("src")?.Value.Trim() ?? "";
        if (string.IsNullOrEmpty(baseSrc))
            throw new InvalidDataException("Missing <picture src=\"...\"/>.");
        ValidatePictureFile(pluginDir, baseSrc, sourcePath, contribId, issues);

        var overrides = picEl.Elements("override").ToList();
        string? baseNight = null;
        if (overrides.Count > 0 && overrides[0].Attribute("when")?.Value.Trim() == "night")
        {
            baseNight = overrides[0].Attribute("src")?.Value.Trim();
            if (string.IsNullOrEmpty(baseNight)) throw new InvalidDataException("Night <override> requires src attribute.");
            ValidatePictureFile(pluginDir, baseNight, sourcePath, contribId, issues);
        }

        var seasons = new List<PictureOverrideSpec>();
        foreach (var ov in overrides)
        {
            var when = (ov.Attribute("when")?.Value ?? "").Trim();
            if (when == "night") continue;
            if (when is not ("spring" or "summer" or "autumn" or "fall" or "winter"))
                throw new InvalidDataException($"Unknown picture override when=\"{when}\".");
            var ovSrc = ov.Attribute("src")?.Value.Trim();
            if (!string.IsNullOrEmpty(ovSrc)) ValidatePictureFile(pluginDir, ovSrc, sourcePath, contribId, issues);
            var nested = ov.Elements("override").ToList();
            string? ovNight = null;
            if (nested.Count > 0 && nested[0].Attribute("when")?.Value.Trim() == "night")
            {
                ovNight = nested[0].Attribute("src")?.Value.Trim();
                if (string.IsNullOrEmpty(ovNight)) throw new InvalidDataException("Nested night <override> requires src attribute.");
                ValidatePictureFile(pluginDir, ovNight, sourcePath, contribId, issues);
            }
            seasons.Add(new PictureOverrideSpec(when, string.IsNullOrEmpty(ovSrc) ? null : ovSrc, ovNight));
        }
        return new ParsedPictureSpec(baseSrc, baseNight, seasons.ToImmutableArray());
    }

    private static void ValidatePictureFile(string pluginDir, string src, string sourcePath, string contribId, List<PluginLoadIssue> issues)
    {
        try
        {
            ResolveSafeFile(pluginDir, src, sourcePath);
        }
        catch (InvalidDataException ex)
        {
            issues.Add(new("error", sourcePath, null, contribId, ex.Message));
        }
    }

    public static Population? ParsePopulation(XElement? node, string sourcePath, string contribId, List<PluginLoadIssue> issues)
    {
        if (node == null) return null;
        var clsEl = node.Element("class") ?? throw new InvalidDataException("<population> missing <class name=\"...\"/>.");
        var cls = (clsEl.Attribute("name")?.Value ?? "").Trim();
        if (!KnownClassSelectors.Contains(cls))
        {
            issues.Add(new("error", sourcePath, LineOf(clsEl), contribId, $"Unknown population <class name=\"{cls}\"/>."));
            return null;
        }
        var kind = cls.Split('.')[^1];
        if (cls == "freetrain.world.soccerstadium.PopulationImpl")
            return new Population("StadiumPopulation", Base: 10, Entering: 10);
        if (kind == "CombinationPopulation")
        {
            var subs = node.Elements("population").Select(p => ParsePopulation(p, sourcePath, contribId, issues)).OfType<Population>().ToImmutableArray();
            return new Population(kind, Children: subs);
        }
        var baseVal = int.Parse((node.Element("base")?.Value ?? "0").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        return new Population(kind, baseVal);
    }

    private static PluginLocalizations ParseLocalizations(
        XElement block, XElement manifestRoot, Dictionary<string, XElement> contribById,
        string sourcePath, List<PluginLoadIssue> issues)
    {
        var schema = block.Attribute("schemaVersion")?.Value;
        var srcLocale = block.Attribute("sourceLocale")?.Value;
        if (schema != "1" || srcLocale != "en" || block.Attributes().Count() != 2)
            issues.Add(new("error", sourcePath, LineOf(block), null, "<localizations> requires schemaVersion=\"1\" and sourceLocale=\"en\"."));

        var locales = new Dictionary<string, Dictionary<string, LocalizationEntry>>(StringComparer.Ordinal);
        foreach (var loc in block.Elements())
        {
            var lang = loc.Attribute("lang")?.Value ?? "";
            if (loc.Name.LocalName != "locale" || loc.Attributes().Count() != 1 || !LocaleRegex.IsMatch(lang) || lang == "en" || locales.ContainsKey(lang))
            {
                issues.Add(new("error", sourcePath, LineOf(loc), null, $"Invalid or duplicate <locale lang=\"{lang}\">."));
                continue;
            }
            var entries = new Dictionary<string, LocalizationEntry>(StringComparer.Ordinal);
            foreach (var item in loc.Elements())
            {
                var line = LineOf(item);
                var field = item.Attribute("field")?.Value ?? "";
                var contrib = item.Attribute("contribution")?.Value;
                var source = item.Attribute("source")?.Value;
                var expectedAttrCount = contrib != null ? 3 : 2;
                if (item.Name.LocalName != "text" || !LocalizationFields.Contains(field) || item.HasElements ||
                    source == null || item.Attributes().Count() != expectedAttrCount)
                {
                    issues.Add(new("error", sourcePath, line, contrib, "Invalid <text> localization element."));
                    continue;
                }
                XElement? targetNode;
                if (contrib != null)
                {
                    if (!contribById.TryGetValue(contrib, out targetNode))
                    {
                        issues.Add(new("error", sourcePath, line, contrib, $"Localization references unknown contribution '{contrib}'."));
                        continue;
                    }
                }
                else
                {
                    if (field is not ("title" or "author" or "description"))
                    {
                        issues.Add(new("error", sourcePath, line, null, $"Localization field '{field}' requires a contribution attribute."));
                        continue;
                    }
                    targetNode = manifestRoot;
                }
                var originalEl = targetNode.Elements(field).FirstOrDefault();
                var original = originalEl?.Value.Trim();
                var translated = item.Value.Trim();
                if (original == null || original != source)
                {
                    issues.Add(new("error", sourcePath, line, contrib,
                        $"Stale localization for '{field}': source=\"{source}\" does not match current English \"{original ?? "<missing>"}\"."));
                    continue;
                }
                if (string.IsNullOrEmpty(translated))
                {
                    issues.Add(new("error", sourcePath, line, contrib, $"Empty translation for '{field}'."));
                    continue;
                }
                var key = contrib != null ? $"{contrib}/{field}" : field;
                if (!entries.TryAdd(key, new LocalizationEntry(original, translated)))
                    issues.Add(new("error", sourcePath, line, contrib, $"Duplicate localization entry '{lang}/{key}'."));
            }
            locales[lang] = entries;
        }
        return new PluginLocalizations("en", locales);
    }

    /// <summary>
    /// Topologically orders plugins by &lt;depend on="..."/&gt;, preserving deterministic tie-break order.
    /// Reports missing dependencies and cycles into <paramref name="issues"/>.
    /// </summary>
    public static List<ParsedPluginManifest> OrderByDependencies(
        IReadOnlyList<ParsedPluginManifest> plugins,
        IReadOnlySet<string> externalPluginIds,
        List<PluginLoadIssue> issues)
    {
        var byId = plugins.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 0=unvisited, 1=visiting, 2=done
        var ordered = new List<ParsedPluginManifest>(plugins.Count);
        var stack = new List<string>();

        void Visit(ParsedPluginManifest plugin)
        {
            var s = state.GetValueOrDefault(plugin.Id);
            if (s == 2) return;
            if (s == 1)
            {
                var start = stack.IndexOf(plugin.Id);
                var cycle = string.Join(" -> ", stack.Skip(start).Append(plugin.Id));
                issues.Add(new("error", plugin.SourcePath, null, null, $"Cyclic plugin dependency: {cycle}."));
                return;
            }
            state[plugin.Id] = 1;
            stack.Add(plugin.Id);
            foreach (var dep in plugin.Dependencies)
            {
                if (byId.TryGetValue(dep, out var target))
                    Visit(target);
                else if (!externalPluginIds.Contains(dep))
                    issues.Add(new("error", plugin.SourcePath, null, null, $"Missing plugin dependency '{dep}'."));
            }
            stack.RemoveAt(stack.Count - 1);
            state[plugin.Id] = 2;
            ordered.Add(plugin);
        }

        // Preserve alphabetical/discovery order for deterministic tie-breaks (system first if present, matching ExAV).
        foreach (var plugin in plugins.OrderBy(p => p.Id == "system" ? 0 : 1).ThenBy(p => p.Id, StringComparer.Ordinal))
            Visit(plugin);

        return ordered;
    }

    public static int LineOf(XObject obj) => obj is IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : 0;
}
