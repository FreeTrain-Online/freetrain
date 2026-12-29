using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FreeTrain.Online.Persistence;

/// <summary>The wording of the save reports in one language. The catalogs are the web client's
/// <c>web/src/locales/&lt;tag&gt;/reports.json</c>, embedded at build time, so adding a language needs no C# change.
/// <c>web/scripts/check-locales.ts</c> checks their keys and parameters. See doc/localization.md.</summary>
public sealed partial class ReportText
{
    public const string SourceLocale = "en";
    private const string Prefix = "Reports/";
    private static readonly Lazy<FrozenDictionary<string, ReportText>> catalogs = new(Load);
    private readonly FrozenDictionary<string, string> messages;
    private readonly NumberFormatInfo numbers;

    public string Locale { get; }
    /// <summary>The message keys, for the vocabulary tests.</summary>
    public IEnumerable<string> Keys => messages.Keys;

    private ReportText(string locale, FrozenDictionary<string, string> messages)
    {
        Locale = locale; this.messages = messages;
        // A host without culture data (invariant globalization) keeps the 1,234 grouping.
        try { numbers = CultureInfo.GetCultureInfo(locale).NumberFormat; }
        catch (CultureNotFoundException) { numbers = CultureInfo.InvariantCulture.NumberFormat; }
    }

    private static FrozenDictionary<string, ReportText> Load()
    {
        var assembly = typeof(ReportText).Assembly;
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(name =>
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            return new ReportText(name[Prefix.Length..].TrimEnd('/', '\\'),
                JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!.ToFrozenDictionary(StringComparer.Ordinal));
        }).ToFrozenDictionary(t => t.Locale, StringComparer.OrdinalIgnoreCase);
    }

    public static IEnumerable<string> Locales => catalogs.Value.Keys;

    /// <summary>The catalog for a language tag, then for its parents (<c>pt-BR</c>, <c>pt</c>), then English.</summary>
    public static ReportText For(string? locale)
    {
        for (var tag = locale ?? ""; tag.Length > 0; tag = tag.LastIndexOf('-') is > 0 and var end ? tag[..end] : "")
            if (catalogs.Value.TryGetValue(tag, out var match)) return match;
        return catalogs.Value[SourceLocale];
    }

    public string this[string key] => messages[key];
    /// <summary>The name of an identifier, such as an object kind; the identifier itself when it has none.</summary>
    public string Name(string group, string id) => messages.GetValueOrDefault($"{group}/{id}", id);
    public string N(long value) => value.ToString("N0", numbers);

    /// <summary>Fills a message's {parameters} once, as the client's interpolate does. Integers are grouped.</summary>
    public string Format(string key, params (string Name, object Value)[] values) => Parameter().Replace(messages[key], match =>
    {
        foreach (var (name, value) in values)
            if (name == match.Groups[1].Value) return value is int or long ? N(Convert.ToInt64(value, CultureInfo.InvariantCulture)) : value.ToString()!;
        throw new InvalidOperationException($"Missing report parameter: {key}/{match.Groups[1].Value}");
    });

    public string List(IEnumerable<string> items) => string.Join(messages["listSeparator"], items);
    /// <summary>"name count" pairs, which need no plural forms. Empty: "none".</summary>
    public string Counts(IEnumerable<(string Name, int Count)> counts) =>
        counts.Select(c => Format("countPair", ("name", c.Name), ("count", c.Count))).ToArray() is { Length: > 0 } items ? List(items) : messages["none"];

    [GeneratedRegex(@"\{([a-zA-Z][a-zA-Z0-9]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Parameter();
}
