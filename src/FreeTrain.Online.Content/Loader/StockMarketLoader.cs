using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FreeTrain.Online.Content.Loader;

/// <summary>
/// Direct C# loader for the core stock market's UTF-8 data files
/// (content/core/stockmarket/{stockmarket,typelist,companies,events}.xml),
/// preserving identical validation rules (ECON-D020/D021/D022).
/// </summary>
public static class StockMarketLoader
{
    private const int TrendRange = 100000;
    private const int UpdatesPerDay = 6;
    private const int StepCoeff = 10;
    private const long SafeJsonInt = (1L << 53) - 1;
    private static readonly int[] DefaultSpans = [0, 30, 20, 10, 8, 4, 2, 1];
    private static readonly Regex DecimalRegex = new(@"^-?\d+(?:\.\d+)?$", RegexOptions.CultureInvariant);

    private static readonly FrozenDictionary<string, StockEffectField> FieldMap = new Dictionary<string, StockEffectField>(StringComparer.Ordinal)
    {
        ["trend"] = StockEffectField.Trend,
        ["marketscale"] = StockEffectField.MarketScale,
        ["capital"] = StockEffectField.Capital,
        ["sales"] = StockEffectField.Sales,
        ["brand"] = StockEffectField.Brand,
        ["marketing"] = StockEffectField.Marketing,
        ["quality"] = StockEffectField.Quality,
        ["rationality"] = StockEffectField.Rationality,
        ["development"] = StockEffectField.Development,
        ["stocktotal"] = StockEffectField.StockTotal,
        ["stockshare"] = StockEffectField.StockShare,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public sealed record StockMarketLoadResult(PreparedStockMarket Market, ImmutableArray<(string Path, string Sha256)> ExcludedFiles);

    public static StockMarketLoadResult Load(string coreDirectory)
    {
        var stockDir = Path.Combine(Path.GetFullPath(coreDirectory), "stockmarket");
        var manifestPath = PluginXmlParser.ResolveSafeFile(stockDir, "stockmarket.xml", "core/stockmarket/stockmarket.xml");
        var manifestDoc = PluginXmlParser.ParseStrictUtf8Xml(File.ReadAllBytes(manifestPath), "core/stockmarket/stockmarket.xml");
        var decl = manifestDoc.Root is { Name.LocalName: "stockMarket" } rootEl
            ? rootEl
            : throw new InvalidDataException("Stock market content: expected <stockMarket> root in core/stockmarket/stockmarket.xml.");

        var settings = ParseSettings(decl);
        var dataNodes = decl.Elements("data").ToList();
        if (dataNodes.Count == 0) throw new InvalidDataException("Stock market content: no <data> files.");

        var types = new List<PreparedBusinessType>();
        var typeIds = new HashSet<string>(StringComparer.Ordinal);
        var companies = new List<PreparedStockCompany>();
        var companyIds = new HashSet<string>(StringComparer.Ordinal);
        var rawEvents = new List<(XElement Node, string File)>();
        var dataFiles = new List<PreparedStockDataFile>();
        var loadedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in dataNodes)
        {
            var fileName = node.Attribute("file")?.Value.Trim() ?? throw new InvalidDataException("Stock market content: missing data file name.");
            var fullPath = PluginXmlParser.ResolveSafeFile(stockDir, fileName, "core/stockmarket/stockmarket.xml");
            var relPath = $"core/stockmarket/{Path.GetFileName(fullPath)}";
            loadedPaths.Add(Path.GetFileName(fullPath));
            var raw = File.ReadAllBytes(fullPath);
            var sha = Convert.ToHexStringLower(SHA256.HashData(raw));
            var doc = PluginXmlParser.ParseStrictUtf8Xml(raw, relPath);
            var root = doc.Root ?? throw new InvalidDataException($"Stock market content: empty XML in {relPath}.");

            int btCount = 0, coCount = 0, evCount = 0;
            if (root.Name.LocalName == "companies")
            {
                foreach (var child in root.Elements())
                {
                    if (child.Name.LocalName == "business")
                    {
                        var bt = ParseBusinessType(child, fileName);
                        if (!typeIds.Add(bt.Id)) throw new InvalidDataException($"Stock market content: duplicate business type id '{bt.Id}'.");
                        types.Add(bt);
                        btCount++;
                    }
                    else if (child.Name.LocalName == "company")
                    {
                        var co = ParseCompany(child, fileName, typeIds);
                        if (!companyIds.Add(co.Id)) throw new InvalidDataException($"Stock market content: duplicate company id '{co.Id}'.");
                        companies.Add(co);
                        coCount++;
                    }
                    else
                    {
                        throw new InvalidDataException($"Stock market content: unsupported <{child.Name.LocalName}> in {relPath}.");
                    }
                }
            }
            else if (root.Name.LocalName == "events")
            {
                rawEvents.Clear(); // EventManager.loadData clears frequency lists per <events> doc.
                foreach (var child in root.Elements())
                {
                    if (child.Name.LocalName != "define" || child.Attribute("type")?.Value != "event")
                        throw new InvalidDataException($"Stock market content: unsupported <{child.Name.LocalName}> in {relPath}.");
                    rawEvents.Add((child, fileName));
                    evCount++;
                }
            }
            else
            {
                throw new InvalidDataException($"Stock market content: unsupported root <{root.Name.LocalName}> in {relPath}.");
            }
            dataFiles.Add(new PreparedStockDataFile(fileName, relPath, sha, "utf-8", root.Name.LocalName, btCount, coCount, evCount));
        }

        var eventParser = new EventParser(typeIds, companyIds);
        var events = new List<PreparedStockEvent>(rawEvents.Count);
        var eventIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (node, file) in rawEvents)
        {
            var ev = eventParser.ParseEvent(node, file);
            if (!eventIds.Add(ev.Id)) throw new InvalidDataException($"Stock market content: duplicate event id '{ev.Id}'.");
            events.Add(ev);
        }

        var excluded = new List<(string Path, string Sha256)>();
        foreach (var file in Directory.EnumerateFiles(stockDir, "*.xml").OrderBy(p => p, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("stockmarket.xml", StringComparison.OrdinalIgnoreCase) || loadedPaths.Contains(name)) continue;
            var sha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
            excluded.Add(($"core/stockmarket/{name}", sha));
        }

        var market = new PreparedStockMarket(settings, dataFiles.ToImmutableArray(), types.ToImmutableArray(), companies.ToImmutableArray(), events.ToImmutableArray());
        return new StockMarketLoadResult(market, excluded.ToImmutableArray());
    }

    private static PreparedStockSettings ParseSettings(XElement decl)
    {
        var nodes = decl.Elements("settings").ToList();
        if (nodes.Count != 1) throw new InvalidDataException("Stock market content: expected one <settings>.");
        int open = 9, close = 17;
        string? spanText = null;
        var slots = (int[])DefaultSpans.Clone();
        foreach (var ch in nodes[0].Elements())
        {
            if (ch.Name.LocalName == "businessHour")
            {
                if (ch.Attribute("open")?.Value is { } o) open = Math.Clamp(ParseInt(o, "businessHour open"), 0, 24);
                if (ch.Attribute("close")?.Value is { } c) close = Math.Clamp(ParseInt(c, "businessHour close"), 0, 24);
            }
            else if (ch.Name.LocalName == "eventSpans")
            {
                spanText = ch.Value;
                slots = ParseSpans(spanText);
            }
            else
            {
                throw new InvalidDataException($"Stock market content: unsupported setting <{ch.Name.LocalName}>.");
            }
        }
        return new PreparedStockSettings(open, close, spanText, slots.ToImmutableArray(), decl.Element("debug") != null);
    }

    private static int[] ParseSpans(string text)
    {
        var slots = (int[])DefaultSpans.Clone();
        var terms = text.Trim().Split(',');
        int n = terms.Length - 1, i = 1;
        while (n >= 0 && i < 7)
        {
            var term = terms[n--];
            if (string.IsNullOrEmpty(term)) throw new InvalidDataException("Stock market content: empty eventSpans term.");
            var last = char.ToLowerInvariant(term[^1]);
            var (scale, digits) = last switch
            {
                'y' => (365, term[..^1]),
                'm' => (30, term[..^1]),
                'd' => (1, term[..^1]),
                _ => (1, term)
            };
            var value = (long)ParseInt(digits, "eventSpans term") * scale;
            if (value < 0 || value > int.MaxValue) throw new InvalidDataException($"Stock market content: eventSpans term out of range '{term}'.");
            slots[i++] = (int)value;
        }
        return slots;
    }

    private static PreparedBusinessType ParseBusinessType(XElement node, string file)
    {
        var id = Attr(node, "id", "business");
        var name = Attr(node, "name", "business");
        var what = "business " + id;
        foreach (var c in node.Elements())
            if (c.Name.LocalName is not ("account" or "market" or "weight"))
                throw new InvalidDataException($"Stock market content: unknown <{c.Name.LocalName}> in {what}.");
        var account = One(node, "account", what);
        var market = One(node, "market", what);
        var weight = One(node, "weight", what);
        var cycle = ParseInt(Attr(market, "cycle", what), what + " cycle");
        var amplitude = ParseInt(Attr(market, "amplitude", what), what + " amplitude");
        if (amplitude < 0 || (long)amplitude * TrendRange > int.MaxValue)
            throw new InvalidDataException($"Stock market content: amplitude out of range in {what}.");
        RequireNonZeroSteps(cycle / 2, what + " cycle");
        return new PreparedBusinessType(
            id, name, file,
            ParseDouble(Attr(account, "fixed", what), what + " fixed"),
            ParseSafeLong(Attr(market, "scale", what), what + " scale"),
            cycle, amplitude,
            ParseInt(Attr(market, "ex_dependency", what), what + " ex_dependency"),
            ParseInt(Attr(market, "progressivity", what), what + " progressivity"),
            ParseInt(Attr(weight, "brand", what), what + " brand"),
            ParseInt(Attr(weight, "marketing", what), what + " marketing"),
            ParseInt(Attr(weight, "quality", what), what + " quality"));
    }

    private static PreparedStockCompany ParseCompany(XElement node, string file, HashSet<string> types)
    {
        var id = Attr(node, "id", "company");
        var name = Attr(node, "name", "company");
        var what = "company " + id;
        var kind = Attr(node, "type", what);
        if (!types.Contains(kind)) throw new InvalidDataException($"Stock market content: unknown company type '{kind}' in {what}.");
        foreach (var c in node.Elements())
            if (c.Name.LocalName is not ("performance" or "capacity" or "stock"))
                throw new InvalidDataException($"Stock market content: unknown <{c.Name.LocalName}> in {what}.");
        var perf = One(node, "performance", what);
        var cap = One(node, "capacity", what);
        var stock = One(node, "stock", what);
        return new PreparedStockCompany(
            id, name, kind, file,
            ParseSafeLong(Attr(perf, "capital", what), what + " capital"),
            ParseSafeLong(Attr(perf, "sales", what), what + " sales"),
            ParseInt(Attr(cap, "brand", what), what + " brand"),
            ParseInt(Attr(cap, "marketing", what), what + " marketing"),
            ParseInt(Attr(cap, "quality", what), what + " quality"),
            ParseInt(Attr(cap, "rationality", what), what + " rationality"),
            ParseInt(Attr(cap, "development", what), what + " development"),
            ParseInt(Attr(stock, "total", what), what + " stock total"),
            ParseInt(Attr(stock, "share", what), what + " stock share"));
    }

    private sealed class EventParser(HashSet<string> businesses, HashSet<string> companies)
    {
        public PreparedStockEvent ParseEvent(XElement node, string file)
        {
            var id = Attr(node, "id", "event define");
            var what = "event " + id;
            var freqEl = One(node, "frequency", what);
            var freq = ParseInt(freqEl.Value, what + " frequency");
            if (freq is < 0 or > 7) throw new InvalidDataException($"Stock market content: frequency outside 0..7 in {what}.");
            var follows = node.Elements("follow_events").ToList();
            if (follows.Count > 1) throw new InvalidDataException($"Stock market content: multiple <follow_events> in {what}.");
            var actions = ParseActions(node, what, ignoreFrequencyAndFollow: true);
            ImmutableArray<PreparedStockAction>? followActions = follows.Count == 1 ? ParseActions(follows[0], what + " follow_events", false) : null;
            return new PreparedStockEvent(id, file, freq, actions, followActions);
        }

        private ImmutableArray<PreparedStockAction> ParseActions(XElement node, string what, bool ignoreFrequencyAndFollow)
        {
            var rows = new List<PreparedStockAction>();
            foreach (var c in node.Elements())
            {
                if (c.Name.LocalName == "action")
                {
                    rows.Add(ParseSingleAction(c, what));
                }
                else if (c.Name.LocalName == "randomize")
                {
                    if (c.Attribute("for_each") != null) throw new InvalidDataException($"Stock market content: for_each outside target in {what}.");
                    rows.Add(new PreparedRandomAction(ParseBranches(c, (b, w) => ParseActions(b, w, false), ["action", "randomize"], what)));
                }
                else if (!(ignoreFrequencyAndFollow && c.Name.LocalName is "frequency" or "follow_events"))
                {
                    throw new InvalidDataException($"Stock market content: unsupported <{c.Name.LocalName}> in {what}.");
                }
            }
            return rows.ToImmutableArray();
        }

        private PreparedSingleAction ParseSingleAction(XElement node, string what)
        {
            foreach (var c in node.Elements())
            {
                if (c.Name.LocalName is not ("target" or "effect" or "randomize" or "description"))
                    throw new InvalidDataException($"Stock market content: unsupported <{c.Name.LocalName}> in action of {what}.");
                if (c.Name.LocalName == "randomize" && c.Attribute("type")?.Value is not ("target" or "effect"))
                    throw new InvalidDataException($"Stock market content: invalid randomize type in action of {what}.");
            }
            var targets = ParseTargets(node, what);
            var effects = ParseEffects(node, what);
            var kinds = CollectTargetKinds(targets);
            CheckEffectFields(effects, kinds, what);
            var descriptions = node.Elements("description").ToList();
            if (descriptions.Count > 1) throw new InvalidDataException($"Stock market content: multiple descriptions in {what}.");
            return new PreparedSingleAction(targets, effects, descriptions.Count == 1 ? descriptions[0].Value : null);
        }

        private ImmutableArray<PreparedStockTarget> ParseTargets(XElement node, string what)
        {
            var rows = new List<PreparedStockTarget>();
            foreach (var c in node.Elements())
            {
                if (c.Name.LocalName == "target")
                {
                    var kind = Attr(c, "type", what + " target");
                    if (kind == "economy")
                    {
                        rows.Add(new PreparedSingleTarget(StockTargetKind.Economy, null));
                        continue;
                    }
                    if (kind is not ("business" or "company"))
                        throw new InvalidDataException($"Stock market content: unsupported target type '{kind}' in {what}.");
                    var rid = Attr(c, "rid", what + " target");
                    var valid = kind == "business" ? businesses.Contains(rid) : companies.Contains(rid);
                    if (!valid) throw new InvalidDataException($"Stock market content: unknown {kind} rid '{rid}' in {what}.");
                    if (c.HasElements) throw new InvalidDataException($"Stock market content: unsupported nested target in {what}.");
                    rows.Add(new PreparedSingleTarget(kind == "business" ? StockTargetKind.Business : StockTargetKind.Company, rid));
                }
                else if (c.Name.LocalName == "randomize" && c.Attribute("type")?.Value == "target")
                {
                    var each = c.Attribute("for_each")?.Value;
                    if (each != null)
                    {
                        if (each is not ("business" or "company") || c.HasElements)
                            throw new InvalidDataException($"Stock market content: invalid for_each in {what}.");
                        rows.Add(new PreparedRandomTarget(each == "business" ? StockTargetKind.Business : StockTargetKind.Company, []));
                    }
                    else
                    {
                        rows.Add(new PreparedRandomTarget(null, ParseBranches(c, ParseTargets, ["target", "randomize"], what)));
                    }
                }
            }
            if (rows.Count > 1 && rows.Any(r => r is PreparedRandomTarget))
                throw new InvalidDataException($"Stock market content: random target inside target array in {what}.");
            return rows.ToImmutableArray();
        }

        private ImmutableArray<PreparedStockEffect> ParseEffects(XElement node, string what)
        {
            var rows = new List<PreparedStockEffect>();
            foreach (var c in node.Elements())
            {
                if (c.Name.LocalName == "effect")
                {
                    var fieldName = Attr(c, "on", what + " effect");
                    if (!FieldMap.TryGetValue(fieldName, out var field))
                        throw new InvalidDataException($"Stock market content: invalid effect field '{fieldName}' in {what}.");
                    var by = Attr(c, "by", what + " effect");
                    if (by is not ("ratio" or "absolute"))
                        throw new InvalidDataException($"Stock market content: invalid effect by '{by}' in {what}.");
                    var val = ParseDouble(Attr(c, "value", what + " effect"), what + " value");
                    var disp = ParseDouble(Attr(c, "dispersion", what + " effect"), what + " dispersion");
                    int? days = null;
                    if (field == StockEffectField.Trend)
                    {
                        var d = ParseInt(Attr(c, "days", what + " effect"), what + " days");
                        RequireNonZeroSteps(d, what + " trend effect");
                        days = d;
                    }
                    rows.Add(new PreparedSingleEffect(field, by == "ratio", val, disp, days));
                }
                else if (c.Name.LocalName == "randomize" && c.Attribute("type")?.Value == "effect")
                {
                    if (c.Attribute("for_each") != null) throw new InvalidDataException($"Stock market content: for_each outside target in {what}.");
                    rows.Add(new PreparedRandomEffect(ParseBranches(c, ParseEffects, ["effect", "randomize"], what)));
                }
            }
            return rows.ToImmutableArray();
        }

        private ImmutableArray<PreparedBranch<T>> ParseBranches<T>(XElement node, Func<XElement, string, ImmutableArray<T>> parse, string[] allowed, string what)
        {
            var rows = new List<PreparedBranch<T>>();
            long totalWeight = 0;
            foreach (var c in node.Elements())
            {
                if (c.Name.LocalName != "branch") throw new InvalidDataException($"Stock market content: unsupported <{c.Name.LocalName}> in random table of {what}.");
                foreach (var child in c.Elements())
                    if (!allowed.Contains(child.Name.LocalName))
                        throw new InvalidDataException($"Stock market content: unsupported <{child.Name.LocalName}> in branch of {what}.");
                var weight = c.Attribute("weight")?.Value is { } w ? ParseInt(w, what + " branch weight") : 1;
                if (weight < 1) throw new InvalidDataException($"Stock market content: branch weight below 1 in {what}.");
                totalWeight += weight;
                rows.Add(new PreparedBranch<T>(weight, parse(c, what)));
            }
            if (rows.Count == 0 || totalWeight > int.MaxValue)
                throw new InvalidDataException($"Stock market content: invalid random table in {what}.");
            return rows.ToImmutableArray();
        }

        private static HashSet<StockTargetKind> CollectTargetKinds(ImmutableArray<PreparedStockTarget> targets)
        {
            var set = new HashSet<StockTargetKind>();
            foreach (var t in targets)
            {
                if (t is PreparedSingleTarget s) set.Add(s.Kind);
                else if (t is PreparedRandomTarget r)
                {
                    if (r.ForEach is { } fe) set.Add(fe);
                    else foreach (var b in r.Branches) set.UnionWith(CollectTargetKinds(b.Items));
                }
            }
            return set;
        }

        private static void CheckEffectFields(ImmutableArray<PreparedStockEffect> effects, HashSet<StockTargetKind> kinds, string what)
        {
            foreach (var e in effects)
            {
                if (e is PreparedSingleEffect se)
                {
                    foreach (var k in kinds)
                    {
                        var ok = k switch
                        {
                            StockTargetKind.Economy => se.Field == StockEffectField.Trend,
                            StockTargetKind.Business => se.Field is StockEffectField.Trend or StockEffectField.MarketScale,
                            StockTargetKind.Company => se.Field != StockEffectField.MarketScale,
                            _ => false
                        };
                        if (!ok) throw new InvalidDataException($"Stock market content: {se.Field} does not apply to {k} in {what}.");
                    }
                }
                else if (e is PreparedRandomEffect re)
                {
                    foreach (var b in re.Branches) CheckEffectFields(b.Items, kinds, what);
                }
            }
        }
    }

    private static XElement One(XElement node, string tag, string what)
    {
        var list = node.Elements(tag).ToList();
        if (list.Count != 1) throw new InvalidDataException($"Stock market content: expected one <{tag}> in {what}.");
        return list[0];
    }

    private static string Attr(XElement node, string name, string what) =>
        node.Attribute(name)?.Value ?? throw new InvalidDataException($"Stock market content: missing {name} in {what}.");

    private static int ParseInt(string raw, string what)
    {
        if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            throw new InvalidDataException($"Stock market content: invalid integer for {what}: '{raw}'.");
        return v;
    }

    private static long ParseSafeLong(string raw, string what)
    {
        if (!long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) || Math.Abs(v) > SafeJsonInt)
            throw new InvalidDataException($"Stock market content: invalid/out-of-range int64 for {what}: '{raw}'.");
        return v;
    }

    private static double ParseDouble(string raw, string what)
    {
        if (!DecimalRegex.IsMatch(raw))
            throw new InvalidDataException($"Stock market content: invalid decimal for {what}: '{raw}'.");
        return double.Parse(raw, CultureInfo.InvariantCulture);
    }

    private static void RequireNonZeroSteps(int days, string what)
    {
        var first = (long)days * UpdatesPerDay;
        var sq = first * first;
        if (sq < int.MinValue || sq > int.MaxValue || (sq / StepCoeff) <= 0)
            throw new InvalidDataException($"Stock market content: invalid/zero trend steps (ECON-D022) for {what}.");
    }
}
