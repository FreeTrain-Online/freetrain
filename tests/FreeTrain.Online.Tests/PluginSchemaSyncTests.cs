using System.Text.RegularExpressions;
using FreeTrain.Online.Content.Loader;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>
/// Keeps content/schemas/plugin.rnc and content/schemas/plugin-set.rnc strictly synchronized with
/// PluginXmlParser's authoritative allowlists and sets (zero schema drift).
/// </summary>
public sealed class PluginSchemaSyncTests
{
    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    private static HashSet<string> ExtractRncEnum(string rncText, string ruleName)
    {
        var startMatch = Regex.Match(rncText, $@"(?m)^{Regex.Escape(ruleName)}\s*=\s*");
        Assert.True(startMatch.Success, $"Missing RNC rule '{ruleName}'");
        var rest = rncText[(startMatch.Index + startMatch.Length)..];
        var blockLines = new List<string>();
        foreach (var rawLine in rest.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) break;
            if (line.StartsWith('#')) continue;
            if (blockLines.Count > 0 && Regex.IsMatch(line, @"^[a-zA-Z_][a-zA-Z0-9_-]*\s*=")) break;
            blockLines.Add(line);
        }
        var block = string.Join('\n', blockLines);
        return Regex.Matches(block, @"""([^""]+)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> ExtractConcreteContributionTypes(string rncText)
    {
        var types = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(rncText, @"attribute\s+type\s*\{\s*""([^""]+)""\s*\}"))
            types.Add(m.Groups[1].Value);
        types.UnionWith(ExtractRncEnum(rncText, "reservedCoreType"));
        types.UnionWith(ExtractRncEnum(rncText, "optionalExtensionType"));
        return types;
    }

    [Fact]
    public void Plugin_rnc_matches_loader_category_reserved_localization_and_class_selector_sets()
    {
        var rncPath = Path.Combine(RepoRoot(), "content/schemas/plugin.rnc");
        Assert.True(File.Exists(rncPath), "content/schemas/plugin.rnc must exist");
        var rnc = File.ReadAllText(rncPath);

        var schemaCategoryTypes = ExtractRncEnum(rnc, "categoryRequiredType");
        Assert.Equal(PluginXmlParser.CategoryRequiredTypes.Order(), schemaCategoryTypes.Order());

        var schemaReservedTypes = ExtractRncEnum(rnc, "reservedCoreType");
        Assert.Equal(PluginXmlParser.ReservedCoreTypes.Order(), schemaReservedTypes.Order());

        var schemaLocalizationFields = ExtractRncEnum(rnc, "localizationField");
        Assert.Equal(PluginXmlParser.LocalizationFields.Order(), schemaLocalizationFields.Order());

        var schemaAllContributionTypes = ExtractConcreteContributionTypes(rnc);
        Assert.Equal(PluginXmlParser.KnownContributionTypes.Order(), schemaAllContributionTypes.Order());

        var schemaClassSelectors = ExtractRncEnum(rnc, "knownClassSelector");
        Assert.Equal(PluginXmlParser.KnownClassSelectors.Order(), schemaClassSelectors.Order());
    }

    [Fact]
    public void Plugin_set_rnc_exists_and_declares_required_elements()
    {
        var rncPath = Path.Combine(RepoRoot(), "content/schemas/plugin-set.rnc");
        Assert.True(File.Exists(rncPath), "content/schemas/plugin-set.rnc must exist");
        var rnc = File.ReadAllText(rncPath);

        foreach (var token in new[] { "element plugin-set", "attribute schemaVersion", "element plugins", "element exclude", "element credits", "element notice" })
            Assert.Contains(token, rnc);

        // Bundled plugin-set.xml parses cleanly against the loader matching this schema
        var set = PluginXmlParser.ParsePluginSet(Path.Combine(RepoRoot(), "plugins"));
        Assert.Equal("fto-bundled", set.Id);
        Assert.Equal("2", set.Version);
        Assert.NotEmpty(set.NoticePaths);
        Assert.True(set.Credits.Locales.ContainsKey(set.Credits.DefaultLocale));
    }
}
