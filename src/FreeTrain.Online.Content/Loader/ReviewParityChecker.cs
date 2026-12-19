using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace FreeTrain.Online.Content.Loader;

public sealed record ParityDiff(string PluginId, string? ContributionId, string Field, string Expected, string Actual);

public sealed record ParityCheckResult(int PluginsChecked, int ContributionsChecked, ImmutableArray<ParityDiff> Diffs)
{
    public bool Ok => Diffs.IsEmpty;
}

/// <summary>
/// Audit-only parity checker comparing live parsed plugins/*/plugin.xml manifests
/// against content/bundled-v2/review.json (ExAV 2.1.1.12 pinned reference).
/// review.json is never a build input; this verifies that bundled ExAV plugins remain faithful.
/// </summary>
public static class ReviewParityChecker
{
    // ExAV plugins retired into core (gameplay/UI baked into core; stock market XML moved to content/core/stockmarket/).
    private static readonly HashSet<string> RetiredIntoCore = new(StringComparer.Ordinal)
    {
        "jp.co.tripod.chiname.financial.bank",
        "jp.co.tripod.chiname.financial.stockmarket",
    };

    public static ParityCheckResult CompareAgainstReview(string bundledPluginsDir, string reviewJsonPath, string? coreDir = null)
    {
        var core = PluginPackCompiler.LocateCoreDirectory(coreDir);
        var categories = CategoryTree.Load(Path.Combine(core, "CategoryTree.xml"));
        var set = PluginXmlParser.ParsePluginSet(bundledPluginsDir);
        var issues = new List<PluginLoadIssue>();
        var diffs = new List<ParityDiff>();

        using var doc = JsonDocument.Parse(File.ReadAllBytes(reviewJsonPath));
        var root = doc.RootElement;

        var reviewPlugins = root.GetProperty("plugins").EnumerateArray()
            .Where(p => p.GetProperty("scope").GetString() == "in-scope")
            .Select(p => p.GetProperty("id").GetString()!)
            .Where(id => !RetiredIntoCore.Contains(id))
            .ToHashSet(StringComparer.Ordinal);

        var parsedByPlugin = new Dictionary<string, ParsedPluginManifest>(StringComparer.Ordinal);
        foreach (var pid in reviewPlugins.OrderBy(x => x, StringComparer.Ordinal))
        {
            var dir = Path.Combine(set.RootDirectory, pid);
            if (!Directory.Exists(dir))
            {
                diffs.Add(new(pid, null, "plugin", "present", "missing"));
                continue;
            }
            parsedByPlugin[pid] = PluginXmlParser.ParsePluginManifest(pid, dir, $"plugins/{pid}/plugin.xml", true, categories, issues);
        }
        if (issues.Count > 0)
            throw new PluginLoadException(issues);

        var contribById = parsedByPlugin.Values
            .SelectMany(p => p.Contributions.Cast<TypedContribution>().Concat(p.Factories))
            .ToDictionary(c => c.Id, StringComparer.Ordinal);

        var checkedContribs = 0;
        foreach (var row in root.GetProperty("recipes").EnumerateArray())
        {
            var pid = row.GetProperty("pluginId").GetString()!;
            if (!reviewPlugins.Contains(pid)) continue;
            var cid = row.GetProperty("contributionId").GetString()!;
            var expectedType = row.GetProperty("contributionType").GetString()!;
            checkedContribs++;

            if (!contribById.TryGetValue(cid, out var actual))
            {
                diffs.Add(new(pid, cid, "contribution", expectedType, "missing"));
                continue;
            }
            if (actual.Type != expectedType)
                diffs.Add(new(pid, cid, "type", expectedType, actual.Type));

            var decl = row.GetProperty("declaration");
            string? ChildText(string tag)
            {
                foreach (var ch in decl.GetProperty("children").EnumerateArray())
                    if (ch.GetProperty("tag").GetString() == tag)
                        return ch.GetProperty("text").GetString()?.Trim();
                return null;
            }

            void CheckNum(string field, long actualVal)
            {
                if (ChildText(field) is { } exp && long.TryParse(exp, CultureInfo.InvariantCulture, out var ev) && ev != actualVal)
                    diffs.Add(new(pid, cid, field, exp, actualVal.ToString(CultureInfo.InvariantCulture)));
            }

            switch (actual)
            {
                case CommercialContributionRecord c:
                    CheckNum("price", c.Price); CheckNum("height", c.Height);
                    if (ChildText("size") is { } cs && cs != $"{c.SizeX},{c.SizeY}") diffs.Add(new(pid, cid, "size", cs, $"{c.SizeX},{c.SizeY}"));
                    break;
                case VarHeightBuildingContributionRecord v:
                    CheckNum("price", v.Price); CheckNum("minHeight", v.MinHeight); CheckNum("maxHeight", v.MaxHeight);
                    if (ChildText("size") is { } vs && vs != $"{v.SizeX},{v.SizeY}") diffs.Add(new(pid, cid, "size", vs, $"{v.SizeX},{v.SizeY}"));
                    break;
                case HalfVoxelContributionRecord h:
                    CheckNum("price", h.Price); CheckNum("height", h.Height);
                    break;
                case StationContributionRecord st:
                    CheckNum("price", st.Price); CheckNum("height", st.Height);
                    break;
                case RailStationaryContributionRecord rs:
                    CheckNum("price", rs.Price); CheckNum("height", rs.Height);
                    break;
                case TrainCarContributionRecord tc when tc.BaseCarRef == null && tc.Implementation != "freetrain.world.rail.cttrain.ColorTestTrainCar":
                    CheckNum("capacity", tc.Capacity); CheckNum("seatedcapacity", tc.SeatedCapacity);
                    break;
                case TrainContributionRecord tr:
                    CheckNum("price", tr.Price); CheckNum("fare", tr.Fare); CheckNum("amenity", tr.Amenity);
                    break;
            }
        }

        return new ParityCheckResult(parsedByPlugin.Count, checkedContribs, diffs.ToImmutableArray());
    }
}
