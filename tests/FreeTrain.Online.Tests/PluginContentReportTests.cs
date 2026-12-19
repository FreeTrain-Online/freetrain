using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Content.Loader;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// `freetrain-plugins report` and the gallery's development columns: the report must
// rank exactly as the server's automatic development pools do (CityBuilderPools).
public sealed class PluginContentReportTests : IDisposable
{
    private readonly string tempRoot = Path.Combine(Path.GetTempPath(), "ft-content-report-" + Guid.NewGuid().ToString("N"));

    public PluginContentReportTests() => Directory.CreateDirectory(tempRoot);

    public void Dispose()
    {
        try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    private static ContentReport Bundled(string? locale = null) =>
        PluginContentReport.Build([PreparedContentCatalog.BundledPack.CatalogPath], locale);

    [Fact]
    public void Bundled_ranks_match_the_server_development_pools()
    {
        var report = Bundled();
        var pools = CityBuilderPools.For(RailwayProfiles.Bundled.City!);

        foreach (var (pool, builders) in new[] { (PluginContentReport.StructuresPool, pools.Structures), (PluginContentReport.VariablePool, pools.Variable) })
        {
            var ranked = report.Entries.Where(e => e.Pool == pool).OrderBy(e => e.Rank).ToArray();
            Assert.Equal(builders.Select(b => (b.Reference.PackId, b.Reference.ContributionId, b.PricePerArea)),
                ranked.Select(e => (e.PackId, e.ContributionId, e.PricePerTile)));
            Assert.Equal(Enumerable.Range(1, ranked.Length), ranked.Select(e => e.Rank!.Value));
        }

        // Excluded rows say why; nothing ranked carries an exclusion.
        Assert.All(report.Entries.Where(e => e.Pool == null), e => Assert.False(string.IsNullOrEmpty(e.Exclusion)));
        Assert.All(report.Entries.Where(e => e.Pool != null), e => Assert.Null(e.Exclusion));
        Assert.Contains(report.Entries, e => e.Kind == "half-voxel" && e.Pool == null);
        Assert.Contains(report.Entries, e => e.Kind == "stadium" && e.Name == "Soccer stadium");
    }

    [Fact]
    public void Bundled_report_fixes_the_legacy_xsl_gaps()
    {
        var report = Bundled();
        // Land builders were missing from priceList.xsl; they are development candidates.
        Assert.Equal(29, report.Entries.Count(e => e.Kind == "land" && e.Pool == PluginContentReport.StructuresPool));
        // Variable-height price is per floor; price per tile divides it by the footprint.
        var mitsui = report.Entries.First(e => e.ContributionId == "{200CC5B5-6F63-4A49-99FF-537DC8EE3DC2}");
        Assert.Equal("variable", mitsui.Kind);
        Assert.Equal(mitsui.Price / (mitsui.SizeX * mitsui.SizeY), mitsui.PricePerTile);
        // Combination populations (no top-level <base>) are expanded and totalled.
        Assert.Equal("CombinationPopulation", mitsui.PopulationKind);
        Assert.Equal("Office 1,200 + Shopper 300 per floor", mitsui.Population);
        Assert.Equal(1500, mitsui.Residents);
        Assert.Equal(1500 * mitsui.MaximumHeight, mitsui.ResidentsAtMaximumHeight);
        Assert.Equal(mitsui, report.PopulationOrder.First());
    }

    [Fact]
    public void Land_value_window_is_the_exact_range_whose_price_window_holds_the_price()
    {
        var settings = new CityDevelopmentSettings();
        bool Holds(int land, long price)
        {
            var (min, max) = CityDevelopment.PriceWindow(land, settings);
            return min <= price && price <= max;
        }
        foreach (var e in Bundled().Entries.Where(e => e.Pool != null).DistinctBy(e => e.PricePerTile))
        {
            Assert.NotNull(e.LandValueMinimum);
            int lo = e.LandValueMinimum!.Value, hi = e.LandValueMaximum!.Value;
            Assert.True(Holds(lo, e.PricePerTile) && Holds(hi, e.PricePerTile), $"{e.PricePerTile}: {lo}-{hi}");
            Assert.False(lo > 0 && Holds(lo - 1, e.PricePerTile), $"{e.PricePerTile} below {lo}");
            Assert.False(Holds(hi + 1, e.PricePerTile), $"{e.PricePerTile} above {hi}");
        }
    }

    [Fact]
    public void Names_follow_the_requested_locale()
    {
        var en = Bundled().Entries.First(e => e.ContributionId == "{4F97D7DD-749E-4B65-BF13-5733B10D8570}");
        var ja = Bundled("ja").Entries.First(e => e.ContributionId == en.ContributionId);
        Assert.Equal("Greenhouse", en.Name);
        Assert.Equal("ビニールハウス", ja.Name);
        Assert.Equal("Greenhouse", ja.SourceName);
    }

    [Fact]
    public void Renders_every_format()
    {
        var report = Bundled();
        var csv = PluginContentReport.Render(report, ContentReportKind.Development, ContentReportFormat.Csv);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("pack,plugin,id,", lines[0]);
        Assert.Equal(report.Entries.Length + 1, lines.Length);
        Assert.Contains(",structures,1,", lines[1]);

        var popCsv = PluginContentReport.Render(report, ContentReportKind.Population, ContentReportFormat.Csv);
        Assert.Equal(report.PopulationOrder.Count() + 1, popCsv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);

        using var json = JsonDocument.Parse(PluginContentReport.Render(report, ContentReportKind.All, ContentReportFormat.Json));
        Assert.Equal(report.Entries.Length, json.RootElement.GetProperty("development").GetArrayLength());
        Assert.Equal(report.PopulationOrder.Count(), json.RootElement.GetProperty("population").GetArrayLength());
        using var populationJson = JsonDocument.Parse(PluginContentReport.Render(report, ContentReportKind.Population, ContentReportFormat.Json));
        Assert.False(populationJson.RootElement.TryGetProperty("development", out _));

        var md = PluginContentReport.Render(report, ContentReportKind.All, ContentReportFormat.Markdown);
        Assert.Contains("## Automatic development order", md);
        Assert.Contains("## Building population", md);

        var html = PluginContentReport.Render(report, ContentReportKind.Development, ContentReportFormat.Html);
        Assert.StartsWith("<!doctype html>", html);
        Assert.Contains("<table class=\"report\">", html);
        Assert.DoesNotContain("Building population", html);
    }

    [Fact]
    public void Several_sets_are_ranked_together_and_ids_are_escaped()
    {
        var setDir = WriteShopSet();
        var (report, _) = PluginContentReport.BuildFromSets([Path.Combine(RepoRoot(), "plugins"), setDir],
            Path.Combine(RepoRoot(), "content", "core"));

        Assert.Equal(["exav-stable-bundled", "report-set"], report.Packs.Select(p => p.Id));
        var shop = Assert.Single(report.Entries, e => e.PackId == "report-set");
        // 300 per tile undercuts every bundled builder, so it leads the combined pool.
        Assert.Equal(("Shop, \"corner\"", 300L, PluginContentReport.StructuresPool, 1), (shop.Name, shop.PricePerTile, shop.Pool, shop.Rank!.Value));
        Assert.Equal(2, report.Entries.Single(e => e.ContributionId == "{4F97D7DD-749E-4B65-BF13-5733B10D8570}").Rank);

        var csv = PluginContentReport.Render(report, ContentReportKind.Development, ContentReportFormat.Csv);
        Assert.Contains(",\"Shop, \"\"corner\"\"\",", csv);
    }

    private string WriteShopSet()
    {
        var setDir = Path.Combine(tempRoot, "report-set");
        var pdir = Path.Combine(setDir, "plugins", "com.example.shop");
        Directory.CreateDirectory(pdir);
        File.WriteAllText(Path.Combine(setDir, "NOTICE.txt"), "Test notice\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(setDir, "plugin-set.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <plugin-set schemaVersion="1" id="report-set" version="1.0.0">
              <plugins root="plugins" discovery="immediate-children" />
              <credits defaultLocale="en">
                <locale lang="en">
                  <button>Credits</button>
                  <title>Report Test</title>
                  <text>Synthetic shop.</text>
                </locale>
              </credits>
              <notice path="NOTICE.txt" />
            </plugin-set>
            """, new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(pdir, "sheet.png"), PluginAuthoringToolsTests.EncodeRgb8Png(32, 32, Enumerable.Repeat((byte)128, 32 * 32 * 3).ToArray()));
        File.WriteAllText(Path.Combine(pdir, "plugin.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Report Shop</title>
              <author>Test Author</author>
              <contribution type="picture" id="{A1111111-2222-3333-4444-555555555555}">
                <picture src="sheet.png" />
              </contribution>
              <contribution type="commercial" id="{A6666666-7777-8888-9999-000000000000}">
                <group>Shops</group>
                <name>Shop, "corner"</name>
                <price>1200</price>
                <size>2,2</size>
                <height>1</height>
                <sprite origin="0,0" offset="0">
                  <picture ref="{A1111111-2222-3333-4444-555555555555}" />
                </sprite>
                <category byid="10" />
              </contribution>
            </plug-in>
            """, new UTF8Encoding(false));
        return setDir;
    }
}
