using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using Xunit;

// P8-13: the prepared stock market data against P8-01's data records and P8-02's
// independent stock fixtures (doc/parity), through the production catalog reader.
public class PreparedStockMarketTests
{
    static PreparedStockMarket Market => PreparedContentCatalog.Bundled.StockMarket;
    static JsonDocument Parity(string name) => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial", name)));

    static JsonNode Catalog()
    {
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        return JsonNode.Parse(stream)!;
    }

    static PreparedContentCatalog Read(JsonNode node)
    {
        var bytes = Encoding.UTF8.GetBytes(node.ToJsonString());
        return PreparedContentCatalog.Read(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public void Manifest_settings_files_and_counts_follow_the_pinned_loader()
    {
        var m = Market;
        Assert.Equal((9, 17, false), (m.Settings.OpenHour, m.Settings.CloseHour, m.Settings.Debug));
        Assert.Equal("1,2,4,8,10,20,30", m.Settings.EventSpansText);
        Assert.Equal([0, 30, 20, 10, 8, 4, 2, 1], m.Settings.EventSpans.ToArray());
        Assert.Equal(["typelist.xml", "companies.xml", "events.xml"], m.DataFiles.Select(f => f.File));
        Assert.All(m.DataFiles, f => Assert.StartsWith("core/stockmarket/", f.Path, StringComparison.Ordinal));
        Assert.All(m.DataFiles, f => Assert.Equal("utf-8", f.Encoding));
        Assert.Equal((39, 71, 9), (m.BusinessTypes.Length, m.Companies.Length, m.Events.Length));
        Assert.Equal((39, 0, 0), (m.DataFiles[0].BusinessTypes, m.DataFiles[0].Companies, m.DataFiles[0].Events));
        Assert.Equal((0, 71, 0), (m.DataFiles[1].BusinessTypes, m.DataFiles[1].Companies, m.DataFiles[1].Events));
        Assert.Equal((0, 0, 9), (m.DataFiles[2].BusinessTypes, m.DataFiles[2].Companies, m.DataFiles[2].Events));
        Assert.Equal("水産・林業", m.FindBusinessType("010")!.Name);
        Assert.Equal(" ＮＮＴ", m.FindCompany("9432")!.Name);           // attribute-normalized tab, kept exactly
        Assert.Null(m.FindCompany("9998"));                              // sample.xml stays inert (ECON-D021)
        Assert.Null(m.FindBusinessType("999"));
        Assert.DoesNotContain("jp.co.tripod.chiname.financial.stockmarket", PreparedContentCatalog.Bundled.PluginOrder);
        Assert.DoesNotContain("jp.co.tripod.chiname.financial.bank", PreparedContentCatalog.Bundled.PluginOrder);
    }

    [Fact]
    public void Records_match_the_P8_01_data_review_in_load_order()
    {
        using var review = Parity("economy-review.json");
        var records = review.RootElement.GetProperty("dataRecords").EnumerateArray()
            .Where(r => r.GetProperty("disposition").GetString() == "bundled-data-loaded-in-manifest-order").ToArray();
        var hashes = review.RootElement.GetProperty("sourceReviews").EnumerateArray()
            .ToDictionary(r => r.GetProperty("path").GetString()!, r => r.GetProperty("sha256").GetString()!);
        foreach (var file in Market.DataFiles)
            Assert.Equal(64, file.SourceSha256.Length);
        var types = records.Where(r => r.GetProperty("kind").GetString() == "business").ToArray();
        Assert.Equal(types.Select(r => (r.GetProperty("id").GetString(), r.GetProperty("name").GetString(),
                r.GetProperty("cycle").GetInt32(), r.GetProperty("amplitude").GetInt32())),
            Market.BusinessTypes.Select(t => ((string?)t.Id, (string?)t.Name, t.Cycle, t.Amplitude)));
        var companies = records.Where(r => r.GetProperty("kind").GetString() == "company").ToArray();
        Assert.Equal(companies.Select(r => (r.GetProperty("id").GetString(), r.GetProperty("name").GetString(),
                r.GetProperty("type").GetString(), r.GetProperty("total").GetInt32(), r.GetProperty("share").GetInt32())),
            Market.Companies.Select(c => ((string?)c.Id, (string?)c.Name, (string?)c.Type, c.StockTotal, c.StockShare)));
        Assert.Equal(records.Where(r => r.GetProperty("kind").GetString() == "define").Select(r => r.GetProperty("id").GetString()),
            Market.Events.Select(e => (string?)e.Id));
    }

    [Fact]
    public void Business_supply_and_scores_reproduce_every_P8_02_company_fixture()
    {
        using var fixtures = Parity("economy-fixtures.json");
        var cases = fixtures.RootElement.GetProperty("groups").GetProperty("stockCompanies").GetProperty("cases").EnumerateArray().ToArray();
        Assert.Equal(71, cases.Length);
        Assert.Equal(Market.Companies.Select(c => c.Id), cases.Select(c => c.GetProperty("input").GetProperty("company").GetString()));
        foreach (var row in cases)
        {
            var company = Market.FindCompany(row.GetProperty("input").GetProperty("company").GetString()!)!;
            var type = Market.FindBusinessType(company.Type)!;
            var peers = Market.Companies.Where(c => c.Type == type.Id).ToArray();
            var expected = row.GetProperty("expected");
            Assert.Equal(expected.GetProperty("type").GetString(), company.Type);
            Assert.Equal(expected.GetProperty("supplied").GetInt64(), peers.Sum(c => c.Sales));
            Assert.Equal(expected.GetProperty("totalScore").GetInt64(), peers.Sum(c => (long)(c.Sales * Score(c, type))));
            Assert.Equal(expected.GetProperty("score").GetDouble(), Score(company, type));
            Assert.Equal(expected.GetProperty("undersupplied").GetBoolean(), type.MarketScale > peers.Sum(c => c.Sales));
        }
        var creation = fixtures.RootElement.GetProperty("groups").GetProperty("stockCreation").GetProperty("cases").EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == "creation-bundled");
        Assert.Equal(Market.BusinessTypes.Select(t => t.Id),
            creation.GetProperty("expected").GetProperty("types").EnumerateArray().Select(t => t.GetProperty("id").GetString()));
    }

    // Company.calcScore over the prepared weights (ECON-D024 keeps the weightTotal 0 -> 1 rule).
    static double Score(PreparedStockCompany c, PreparedBusinessType t)
    {
        long s = (long)t.WeightBrand * c.Brand * c.Brand + (long)t.WeightMarketing * c.Marketing * c.Marketing +
                 (long)t.WeightQuality * c.Quality * c.Quality;
        var total = t.WeightBrand + t.WeightMarketing + t.WeightQuality;
        return (double)s / (total == 0 ? 1 : total) / 100;
    }

    [Fact]
    public void Event_trees_keep_tables_targets_effects_and_messages_in_declaration_order()
    {
        Assert.Equal([1, 1, 4, 3, 3, 6, 6, 5, 5], Market.Events.Select(e => e.Frequency));
        Assert.All(Market.Events, e => Assert.Null(e.FollowEvents));
        var boom = Assert.IsType<PreparedSingleAction>(Assert.Single(Market.Events[0].Actions));
        Assert.Equal(new PreparedSingleTarget(StockTargetKind.Economy, null), Assert.Single(boom.Targets));
        Assert.Equal(new PreparedSingleEffect(StockEffectField.Trend, true, 2.0, 0.5, 180), Assert.Single(boom.Effects));
        Assert.Equal("好景気の波", boom.Description);
        var good = Market.Events.Single(e => e.Id == "s004").Actions.Cast<PreparedSingleAction>().ToArray();
        Assert.Equal(["%target%好調", null, null], good.Select(a => a.Description));
        Assert.All(good, a => Assert.Equal(StockTargetKind.Business, Assert.IsType<PreparedRandomTarget>(Assert.Single(a.Targets)).ForEach));
        Assert.Equal([2.0, 1.8, 1.5], good.Select(a => ((PreparedSingleEffect)a.Effects[0]).Value));
        var reform = Assert.IsType<PreparedSingleAction>(Assert.Single(Market.Events.Single(e => e.Id == "s008").Actions));
        Assert.Equal(StockTargetKind.Company, ((PreparedRandomTarget)reform.Targets[0]).ForEach);
        var table = Assert.IsType<PreparedRandomEffect>(reform.Effects[1]);
        Assert.Equal([StockEffectField.Sales, StockEffectField.Brand, StockEffectField.Marketing, StockEffectField.Quality, StockEffectField.Rationality],
            table.Branches.Select(b => ((PreparedSingleEffect)Assert.Single(b.Items)).Field));
        Assert.All(table.Branches, b => Assert.Equal(1, b.Weight));
        Assert.Equal(new PreparedSingleEffect(StockEffectField.Brand, false, -2.0, 1.0, null),
            ((PreparedRandomEffect)((PreparedSingleAction)Market.Events[8].Actions[0]).Effects[1]).Branches[1].Items[0]);
    }

    [Theory]
    [InlineData("unknown-company-type")][InlineData("duplicate-company")][InlineData("zero-step-cycle")]
    [InlineData("zero-step-effect")][InlineData("frequency-8")][InlineData("unknown-rid")][InlineData("empty-table")]
    [InlineData("zero-weight")][InlineData("field-on-economy")][InlineData("random-in-target-array")]
    [InlineData("count-drift")][InlineData("enabled")][InlineData("negative-span")][InlineData("unknown-kind")]
    public void Malformed_stock_data_never_publishes_a_catalog(string mutation)
    {
        var node = Catalog();
        var stock = node["stockMarket"]!;
        var action = stock["events"]![0]!["actions"]![0]!;
        var reform = stock["events"]![7]!["actions"]![0]!["effects"]![1]!;
        switch (mutation)
        {
            case "unknown-company-type": stock["companies"]![0]!["type"] = "999"; break;
            case "duplicate-company": stock["companies"]![1]!["id"] = stock["companies"]![0]!["id"]!.GetValue<string>(); break;
            case "zero-step-cycle": stock["businessTypes"]![0]!["cycle"] = 1; break;
            case "zero-step-effect": action["effects"]![0]!["days"] = 0; break;
            case "frequency-8": stock["events"]![0]!["frequency"] = 8; break;
            case "unknown-rid": action["targets"]![0] = new JsonObject { ["kind"] = "company", ["rid"] = "0000" }; break;
            case "empty-table": reform["branches"] = new JsonArray(); break;
            case "zero-weight": reform["branches"]![0]!["weight"] = 0; break;
            case "field-on-economy": action["effects"]![0] = reform["branches"]![0]!["effects"]![0]!.DeepClone(); break;
            case "random-in-target-array": action["targets"] = new JsonArray(new JsonObject { ["kind"] = "economy" },
                new JsonObject { ["kind"] = "randomTarget", ["forEach"] = "business" }); break;
            case "count-drift": stock["counts"]!["companies"] = 70; break;
            case "enabled": stock["status"] = "implemented"; break;
            case "negative-span": stock["settings"]!["eventSpans"]!["slots"]![1] = -1; break;
            case "unknown-kind": action["kind"] = "event"; break;
        }
        Assert.ThrowsAny<Exception>(() => Read(node));
        Assert.Equal(71, Market.Companies.Length);
    }

    [Fact]
    public void Trend_step_guard_matches_Int32_calcStepCount()
    {
        Assert.False(PreparedStockMarket.TrendStepsValid(0));
        Assert.True(PreparedStockMarket.TrendStepsValid(1));                 // 36 / 10 = 3
        Assert.True(PreparedStockMarket.TrendStepsValid(-1));                // the source squares the sign away
        Assert.True(PreparedStockMarket.TrendStepsValid(7723));              // 46,338² fits Int32
        Assert.False(PreparedStockMarket.TrendStepsValid(7724));             // 46,344² overflows
        Assert.False(PreparedStockMarket.TrendStepsValid(int.MaxValue));     // no Int64 wrap either
        Assert.False(PreparedStockMarket.TrendStepsValid(int.MinValue));
    }
}
