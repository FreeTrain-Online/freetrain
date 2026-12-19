using System.Collections.Immutable;
using System.Text.Json;

namespace FreeTrain.Online.Content;

// P8-13: the stock market's bundled data, prepared by scripts/content_stock_market.py
// from typelist.xml, companies.xml and events.xml in manifest load order. Inert until
// the P8-14 economy consumes it; every index and enumeration uses this order (ECON-D020).
public sealed record PreparedStockSettings(int OpenHour, int CloseHour, string? EventSpansText,
    ImmutableArray<int> EventSpans, bool Debug);
public sealed record PreparedStockDataFile(string File, string Path, string SourceSha256, string Encoding, string Root,
    int BusinessTypes, int Companies, int Events);
public sealed record PreparedBusinessType(string Id, string Name, string File, double AccountFixed, long MarketScale,
    int Cycle, int Amplitude, int ExDependency, int Progressivity, int WeightBrand, int WeightMarketing, int WeightQuality);
public sealed record PreparedStockCompany(string Id, string Name, string Type, string File, long Capital, long Sales,
    int Brand, int Marketing, int Quality, int Rationality, int Development, int StockTotal, int StockShare);

public enum StockTargetKind { Economy, Business, Company }
public enum StockEffectField { Trend, MarketScale, Capital, Sales, Brand, Marketing, Quality, Rationality, Development, StockTotal, StockShare }

public abstract record PreparedStockTarget;
public sealed record PreparedSingleTarget(StockTargetKind Kind, string? Rid) : PreparedStockTarget;
/// <summary>A RandomTable target: <c>ForEach</c> (ForEachTable) or weighted <c>Branches</c> (BranchedTable).</summary>
public sealed record PreparedRandomTarget(StockTargetKind? ForEach, ImmutableArray<PreparedBranch<PreparedStockTarget>> Branches) : PreparedStockTarget;
public sealed record PreparedBranch<T>(int Weight, ImmutableArray<T> Items);

public abstract record PreparedStockEffect;
public sealed record PreparedSingleEffect(StockEffectField Field, bool ByRatio, double Value, double Dispersion, int? Days) : PreparedStockEffect;
public sealed record PreparedRandomEffect(ImmutableArray<PreparedBranch<PreparedStockEffect>> Branches) : PreparedStockEffect;

public abstract record PreparedStockAction;
public sealed record PreparedSingleAction(ImmutableArray<PreparedStockTarget> Targets, ImmutableArray<PreparedStockEffect> Effects,
    string? Description) : PreparedStockAction;
public sealed record PreparedRandomAction(ImmutableArray<PreparedBranch<PreparedStockAction>> Branches) : PreparedStockAction;

/// <summary><c>FollowEvents</c> is null without a <c>&lt;follow_events&gt;</c> element and empty for an empty one.</summary>
public sealed record PreparedStockEvent(string Id, string File, int Frequency, ImmutableArray<PreparedStockAction> Actions,
    ImmutableArray<PreparedStockAction>? FollowEvents);

public sealed class PreparedStockMarket
{
    public const string PluginId = "jp.co.tripod.chiname.financial.stockmarket";
    public const string ContributionId = "{7DA77890-54E8-43EB-C477-F9B7C7F6F31C}";
    public PreparedStockSettings Settings { get; }
    public ImmutableArray<PreparedStockDataFile> DataFiles { get; }
    public ImmutableArray<PreparedBusinessType> BusinessTypes { get; }
    public ImmutableArray<PreparedStockCompany> Companies { get; }
    public ImmutableArray<PreparedStockEvent> Events { get; }
    private readonly ImmutableDictionary<string, PreparedBusinessType> types;
    private readonly ImmutableDictionary<string, PreparedStockCompany> companies;

    public PreparedBusinessType? FindBusinessType(string id) => types.GetValueOrDefault(id);
    public PreparedStockCompany? FindCompany(string id) => companies.GetValueOrDefault(id);

    internal PreparedStockMarket(
        PreparedStockSettings settings,
        ImmutableArray<PreparedStockDataFile> dataFiles,
        ImmutableArray<PreparedBusinessType> businessTypes,
        ImmutableArray<PreparedStockCompany> companies,
        ImmutableArray<PreparedStockEvent> events)
    {
        Settings = settings;
        DataFiles = dataFiles;
        BusinessTypes = businessTypes;
        Companies = companies;
        Events = events;
        types = Unique(BusinessTypes, b => b.Id, "business type");
        this.companies = Unique(Companies, c => c.Id, "company");
    }

    internal PreparedStockMarket(JsonElement root)
    {
        if (root.GetProperty("schemaVersion").GetInt32() != 1 || Text(root, "status") != "prepared; gameplay-unavailable" ||
            Text(root, "pluginId") != PluginId || Text(root, "contributionId") != ContributionId)
            throw Invalid("identity");
        var settings = root.GetProperty("settings");
        var hours = settings.GetProperty("businessHour");
        var spans = settings.GetProperty("eventSpans");
        Settings = new(hours.GetProperty("open").GetInt32(), hours.GetProperty("close").GetInt32(),
            spans.GetProperty("text").ValueKind == JsonValueKind.Null ? null : Text(spans, "text"),
            [.. spans.GetProperty("slots").EnumerateArray().Select(s => s.GetInt32())], settings.GetProperty("debug").GetBoolean());
        if (Settings.OpenHour is < 0 or > 24 || Settings.CloseHour is < 0 or > 24 || Settings.EventSpans.Length != 8 ||
            Settings.EventSpans.Any(s => s < 0))
            throw Invalid("settings");
        DataFiles = [.. root.GetProperty("dataFiles").EnumerateArray().Select(f => new PreparedStockDataFile(Text(f, "file"),
            Text(f, "path"), Text(f, "sourceSha256"), Text(f, "encoding"), Text(f, "root"), f.GetProperty("businessTypes").GetInt32(),
            f.GetProperty("companies").GetInt32(), f.GetProperty("events").GetInt32()))];
        BusinessTypes = [.. root.GetProperty("businessTypes").EnumerateArray().Select(b =>
        {
            var w = b.GetProperty("weights");
            return new PreparedBusinessType(Text(b, "id"), Text(b, "name"), Text(b, "file"), b.GetProperty("accountFixed").GetDouble(),
                b.GetProperty("marketScale").GetInt64(), b.GetProperty("cycle").GetInt32(), b.GetProperty("amplitude").GetInt32(),
                b.GetProperty("exDependency").GetInt32(), b.GetProperty("progressivity").GetInt32(), w.GetProperty("brand").GetInt32(),
                w.GetProperty("marketing").GetInt32(), w.GetProperty("quality").GetInt32());
        })];
        types = Unique(BusinessTypes, b => b.Id, "business type");
        // Trend.randomGenerate(amp*RANGE/2, amp*RANGE/2, cycle/2) in BusinessType's constructor.
        if (BusinessTypes.Any(b => !TrendStepsValid(b.Cycle / 2) || b.Amplitude < 0 || (long)b.Amplitude * 100000 > int.MaxValue))
            throw Invalid("business type trend");
        Companies = [.. root.GetProperty("companies").EnumerateArray().Select(c =>
        {
            var a = c.GetProperty("capacity");
            var s = c.GetProperty("stock");
            return new PreparedStockCompany(Text(c, "id"), Text(c, "name"), Text(c, "type"), Text(c, "file"),
                c.GetProperty("capital").GetInt64(), c.GetProperty("sales").GetInt64(), a.GetProperty("brand").GetInt32(),
                a.GetProperty("marketing").GetInt32(), a.GetProperty("quality").GetInt32(), a.GetProperty("rationality").GetInt32(),
                a.GetProperty("development").GetInt32(), s.GetProperty("total").GetInt32(), s.GetProperty("share").GetInt32());
        })];
        companies = Unique(Companies, c => c.Id, "company");
        if (Companies.Any(c => !types.ContainsKey(c.Type))) throw Invalid("company type");
        Events = [.. root.GetProperty("events").EnumerateArray().Select(e => new PreparedStockEvent(Text(e, "id"), Text(e, "file"),
            e.GetProperty("frequency").GetInt32(), Actions(e.GetProperty("actions")),
            e.GetProperty("followEvents").ValueKind == JsonValueKind.Null ? null : Actions(e.GetProperty("followEvents"))))];
        Unique(Events, e => e.Id, "event");
        var counts = root.GetProperty("counts");
        if (Events.Any(e => e.Frequency is < 0 or > 7) ||
            counts.GetProperty("businessTypes").GetInt32() != BusinessTypes.Length ||
            counts.GetProperty("companies").GetInt32() != Companies.Length ||
            counts.GetProperty("events").GetInt32() != Events.Length ||
            DataFiles.Sum(f => f.BusinessTypes) != BusinessTypes.Length || DataFiles.Sum(f => f.Companies) != Companies.Length)
            throw Invalid("counts");
    }

    private ImmutableArray<PreparedStockAction> Actions(JsonElement rows) => [.. rows.EnumerateArray().Select(Action)];

    private PreparedStockAction Action(JsonElement row) => Text(row, "kind") switch
    {
        "action" => SingleAction(row),
        "randomAction" => new PreparedRandomAction(Branches(row, "actions", Action)),
        _ => throw Invalid("action kind"),
    };

    private PreparedSingleAction SingleAction(JsonElement row)
    {
        var targets = Targets(row.GetProperty("targets"));
        var effects = Effects(row.GetProperty("effects"));
        // ArrayedTarget casts each element to SingleTarget (EconomicalEvent.cs).
        if (targets.Length > 1 && targets.Any(t => t is PreparedRandomTarget)) throw Invalid("target array");
        var kinds = Kinds(targets);
        if (!AllEffects(effects).All(e => kinds.All(k => Applies(e.Field, k)))) throw Invalid("effect target");
        var description = row.GetProperty("description");
        return new(targets, effects, description.ValueKind == JsonValueKind.Null ? null : description.GetString());
    }

    private ImmutableArray<PreparedStockTarget> Targets(JsonElement rows) => [.. rows.EnumerateArray().Select(Target)];

    private PreparedStockTarget Target(JsonElement row)
    {
        switch (Text(row, "kind"))
        {
            case "economy": return new PreparedSingleTarget(StockTargetKind.Economy, null);
            case "business":
                return types.ContainsKey(Text(row, "rid")) ? new PreparedSingleTarget(StockTargetKind.Business, Text(row, "rid")) : throw Invalid("rid");
            case "company":
                return companies.ContainsKey(Text(row, "rid")) ? new PreparedSingleTarget(StockTargetKind.Company, Text(row, "rid")) : throw Invalid("rid");
            case "randomTarget" when row.TryGetProperty("forEach", out var each):
                return new PreparedRandomTarget(each.GetString() switch
                {
                    "business" => StockTargetKind.Business,
                    "company" => StockTargetKind.Company,
                    _ => throw Invalid("forEach"),
                }, []);
            case "randomTarget":
                var branches = Branches(row, "targets", Target);
                if (branches.Any(b => b.Items.Length > 1 && b.Items.Any(t => t is PreparedRandomTarget))) throw Invalid("target array");
                return new PreparedRandomTarget(null, branches);
            default: throw Invalid("target kind");
        }
    }

    private ImmutableArray<PreparedStockEffect> Effects(JsonElement rows) => [.. rows.EnumerateArray().Select(Effect)];

    private PreparedStockEffect Effect(JsonElement row)
    {
        if (Text(row, "kind") == "randomEffect") return new PreparedRandomEffect(Branches(row, "effects", Effect));
        if (Text(row, "kind") != "effect") throw Invalid("effect kind");
        var field = Text(row, "field") switch
        {
            "trend" => StockEffectField.Trend, "marketscale" => StockEffectField.MarketScale,
            "capital" => StockEffectField.Capital, "sales" => StockEffectField.Sales, "brand" => StockEffectField.Brand,
            "marketing" => StockEffectField.Marketing, "quality" => StockEffectField.Quality,
            "rationality" => StockEffectField.Rationality, "development" => StockEffectField.Development,
            "stocktotal" => StockEffectField.StockTotal, "stockshare" => StockEffectField.StockShare,
            _ => throw Invalid("effect field"),
        };
        var by = Text(row, "by");
        if (by is not ("ratio" or "absolute")) throw Invalid("effect by");
        var days = row.GetProperty("days");
        int? d = days.ValueKind == JsonValueKind.Null ? null : days.GetInt32();
        // Trend.calcStepCount: zero steps divide by zero (ECON-D022).
        if ((field == StockEffectField.Trend) != d.HasValue || (d is { } n && !TrendStepsValid(n)))
            throw Invalid("effect days");
        return new PreparedSingleEffect(field, by == "ratio", row.GetProperty("value").GetDouble(), row.GetProperty("dispersion").GetDouble(), d);
    }

    private static ImmutableArray<PreparedBranch<T>> Branches<T>(JsonElement row, string items, Func<JsonElement, T> read)
    {
        ImmutableArray<PreparedBranch<T>> result = [.. row.GetProperty("branches").EnumerateArray().Select(b =>
            new PreparedBranch<T>(b.GetProperty("weight").GetInt32(), [.. b.GetProperty(items).EnumerateArray().Select(read)]))];
        if (result.IsEmpty || result.Any(b => b.Weight < 1) || result.Sum(b => (long)b.Weight) > int.MaxValue) throw Invalid("random table");
        return result;
    }

    private static IEnumerable<PreparedSingleEffect> AllEffects(IEnumerable<PreparedStockEffect> effects) => effects.SelectMany(e => e switch
    {
        PreparedSingleEffect s => [s],
        PreparedRandomEffect r => AllEffects(r.Branches.SelectMany(b => b.Items)),
        _ => throw Invalid("effect"),
    });

    private static HashSet<StockTargetKind> Kinds(IEnumerable<PreparedStockTarget> targets) => [.. targets.SelectMany(t => t switch
    {
        PreparedSingleTarget s => [s.Kind],
        PreparedRandomTarget { ForEach: { } each } => [each],
        PreparedRandomTarget r => Kinds(r.Branches.SelectMany(b => b.Items)),
        _ => throw Invalid("target"),
    })];

    /// <summary>Trend.calcStepCount in Int32: (days × 6)² / 10 must neither overflow nor be zero (ECON-D022).</summary>
    public static bool TrendStepsValid(int days)
    {
        var first = Math.Abs((long)days * 6);
        return first <= 46340 && first * first / 10 > 0;   // 46,340² is the largest square within Int32
    }

    /// <summary>SingleTarget's getters: the economy has a trend; marketscale is a business field; the rest are company fields.</summary>
    public static bool Applies(StockEffectField field, StockTargetKind kind) => kind switch
    {
        StockTargetKind.Economy => field == StockEffectField.Trend,
        StockTargetKind.Business => field is StockEffectField.Trend or StockEffectField.MarketScale,
        _ => field != StockEffectField.MarketScale,
    };

    private static ImmutableDictionary<string, T> Unique<T>(ImmutableArray<T> rows, Func<T, string> key, string what)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, T>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (!builder.TryAdd(key(row), row)) throw Invalid("duplicate " + what);
        return builder.ToImmutable();
    }

    private static string Text(JsonElement row, string name) => row.GetProperty(name).GetString() ?? throw Invalid(name);
    private static ArgumentException Invalid(string what) => new("Invalid prepared stock market " + what + ".");
}
