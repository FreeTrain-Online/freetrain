using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-16 stock market and holdings windows (StockMarketForm, StocksWindow): the
// deterministic worlds the Chromium journey uses. The rules and authority are P8-14
// and P8-15 with ECON-D038/D039; the panels read the published market and the
// existing `company` quote. A bundled railway world runs from its 08:00 start (the
// market opens on its first minute) and trades only through production commands:
//   Monday Y1-04-03 10:00  buy 30 units of the news company and 10 of 1801 (or 1802);
//   Monday 13:05           after the 13:00 update, sell 10 units of the news company.
// "Open" is Monday 16:58, paused: two Steps reach the 17:00 close (next opening
// Tuesday 09:00). "Night" continues the same world to 00:59 before the first 01:00
// major update whose fired events name a company; that company is the one held, so
// one Step fires news that names a held company. Every value the journey checks is
// written by StockTrading here (FREETRAIN_STOCK_OUTPUT rewrites the files).
public class StockMarketWindowTests
{
    const long Day = GameTime.Day, Hour = GameTime.Hour;
    // The start (Y1-04-01 08:00) is a Saturday; Monday 00:00 follows two days later.
    const long Monday = GameTime.StartMinute + 2 * Day - 8 * Hour;
    static TerrainWorld Terrain() => new(TerrainProfiles.Bundled,"Stocks",new(16,16,8),0,Enumerable.Repeat(new TerrainCell(2),16*16),new(1,[]),[]);
    static MixedSessionState Fresh()
    {
        var world=MixedWorld.FromTerrain(RailwayProfiles.Bundled,Terrain());var t=world.Terrain;
        var provenance=TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
        return new(new MixedConstructionState(world),provenance);
    }
    static void Run(MixedSessionState s, long until) { while (s.Clock.Time.AbsoluteMinute<until) s.AdvanceOneMinute(); }
    static SessionHost Host(MixedSessionState s) => new(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload)
    { var task=h.Enqueue(new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static async Task<byte[]> Save(SessionHost h) { var task=h.CaptureSave(); h.Pump(0); return await task; }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static async Task Trade(SessionHost h, string id, string action, int units)
    {
        var s=h.Snapshot();var q=new EconomyQuery(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,SessionHost.EconomyCompany,id);
        var price=h.PreviewEconomy(q).Amount;
        Assert.IsType<AcceptedMessage>(await Send(h,new TradeStockCommand(q,action,units,price)));
    }
    static StockMarketState Stocks(MixedSessionState s) => s.World.Economy!.State.Stocks!;

    // The first 01:00 after Monday whose fired events name a company (draws never
    // depend on holdings or prices, so a probe run finds the same day).
    static (long Minute, string Company) NewsDay()
    {
        var probe=Fresh();Run(probe,Monday+Day);
        for (var day=Monday+Day; day<Monday+60*Day; day+=Day)
        {
            // The step that reaches 01:00 runs the major update due then.
            Run(probe,day+Hour-1);var before=Stocks(probe).News.LastOrDefault()?.Sequence ?? 0;
            probe.AdvanceOneMinute();
            var fresh=Stocks(probe).News.Where(n=>n.Sequence>before).ToArray();
            Assert.All(fresh,n=>Assert.Equal(day+Hour,n.Minute));
            var named=fresh.SelectMany(n=>n.Lines.SelectMany(l=>l.Names)).FirstOrDefault(n=>n.Kind==StockNewsNameKind.Company);
            if (named!=null) return (day+Hour,named.Id!);
        }
        throw new InvalidOperationException("No company news within 60 days.");
    }

    internal static async Task<(byte[] Open, byte[] Night, JsonObject Expected)> Build()
    {
        var (newsMinute,held)=NewsDay();var other=held=="1801" ? "1802" : "1801";
        var s=Fresh();Run(s,Monday+10*Hour);
        byte[] open;
        using (var h=Host(s))
        {
            await Trade(h,held,"buy",30);await Trade(h,other,"buy",10);
            open=await Save(h);
        }
        s=Read(open);Run(s,Monday+13*Hour+5);
        using (var h=Host(s)) { await Trade(h,held,"sell",10);open=await Save(h); }
        s=Read(open);Run(s,Monday+16*Hour+58);open=SaveCodec.Write(s);
        var opened=Read(open);
        var night=Read(open);Run(night,newsMinute-1);
        var stepped=night.Freeze();var last=Stocks(stepped).News[^1].Sequence;stepped.AdvanceOneMinute();
        var expected=new JsonObject
        {
            ["held"]=held, ["other"]=other, ["cash"]=opened.Construction.Accounts.Cash.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["openMinute"]=opened.Clock.Time.AbsoluteMinute, ["closeMinute"]=Monday+17*Hour,
            ["nextOpening"]=StockMarketSchedule.NextOpening(new(Monday+17*Hour)), ["newsMinute"]=newsMinute,
            ["companies"]=new JsonObject([..new[]{held,other}.Select(id=>
            {
                var c=Stocks(opened).Companies.Single(x=>x.Id==id);
                return new KeyValuePair<string,JsonNode?>(id,new JsonObject
                {
                    ["price"]=c.Price, ["perShare"]=c.Price/StockTrading.Unit, ["change"]=c.Today.End-c.Daily[1].End,
                    ["inMarket"]=c.InMarket, ["owned"]=c.Owned, ["book"]=c.MoneySpent.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["averagePerShare"]=StockTrading.AverageCost(c)/StockTrading.Unit, ["benefitPerShare"]=StockTrading.BenefitPerUnit(c)/StockTrading.Unit,
                    ["assessed"]=StockTrading.Assessed(c).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["gain"]=(StockTrading.Assessed(c)-c.MoneySpent).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["buyMax"]=StockTrading.BuyableUnits(c,opened.Construction.Accounts.Cash),
                    ["commission5"]=StockTrading.Commission(c.Price,5).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["buyTotal5"]=StockTrading.BuyTotal(c.Price,5).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["sellTotal5"]=StockTrading.SellTotal(c.Price,5).ToString(System.Globalization.CultureInfo.InvariantCulture),
                });
            })]),
            ["news"]=new JsonArray([..Stocks(opened).News.Select(n=>(JsonNode?)JsonSerializer.SerializeToNode(EconomyWire.News(n),WireJson.CreateOptions()))]),
            ["nightNews"]=new JsonArray([..Stocks(stepped).News.Where(n=>n.Sequence>last).Select(n=>(JsonNode?)JsonSerializer.SerializeToNode(EconomyWire.News(n),WireJson.CreateOptions()))]),
            ["nightNewsCount"]=Stocks(night).News.Length,
        };
        return (open,SaveCodec.Write(night),expected);
    }

    [Fact]
    public async Task The_open_fixture_trades_until_the_close_and_the_night_fixture_fires_news_on_a_held_company()
    {
        var (open,night,expected)=await Build();
        var s=Read(open);var t=s.Clock.Time;
        Assert.Equal((1,16,58),(t.DayOfWeek,t.HourOfDay,t.Minute));
        Assert.Equal(StockMarketStatus.Open,StockMarketSchedule.Status(t));
        var held=expected["held"]!.GetValue<string>();var other=expected["other"]!.GetValue<string>();
        var k=Stocks(s);
        Assert.Equal((20,10),(k.Companies.Single(c=>c.Id==held).Owned,k.Companies.Single(c=>c.Id==other).Owned));
        Assert.NotEmpty(k.News);
        // Others bookings: two purchases and one sale, in order.
        Assert.Equal([EconomyOperations.StockBuy,EconomyOperations.StockBuy,EconomyOperations.StockSell],
            s.Construction.Accounts.Transactions.Select(x=>x.Operation).Where(o=>o.StartsWith("stock",StringComparison.Ordinal)));
        // Two Steps reach the close; a quote there says the market is closed.
        using (var h=Host(s.Freeze()))
        {
            Assert.IsType<AcceptedMessage>(await Send(h,new StepCommand()));Assert.IsType<AcceptedMessage>(await Send(h,new StepCommand()));
            var c=h.Snapshot();Assert.Equal(expected["closeMinute"]!.GetValue<long>(),c.Tick);
            var q=new EconomyQuery(c.WorldEpoch,c.Revision,c.Tick,c.ContentVersion,SessionHost.EconomyCompany,held);
            Assert.Equal("operationUnavailable",h.PreviewEconomy(q).Reason);
            Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(h,new TradeStockCommand(q,"buy",1,h.PreviewEconomy(q).Amount))).Code);
        }
        // Night: one Step fires news naming the held company; the market is closed.
        var n=Read(night);var minute=expected["newsMinute"]!.GetValue<long>();
        Assert.Equal(minute-1,n.Clock.Time.AbsoluteMinute);
        Assert.NotEqual(StockMarketStatus.Open,StockMarketSchedule.Status(n.Clock.Time));
        var before=Stocks(n).News[^1].Sequence;
        n.AdvanceOneMinute();
        var fresh=Stocks(n).News.Where(x=>x.Sequence>before).ToArray();
        Assert.Contains(fresh,x=>x.Lines.Any(l=>l.Names.Any(m=>m.Kind==StockNewsNameKind.Company&&m.Id==held)));
        Assert.True(Stocks(n).Companies.Single(c=>c.Id==held).Owned>0);
    }

    // The committed browser fixtures are exactly these worlds and values.
    [Fact]
    public async Task Committed_browser_fixtures_are_the_deterministic_stock_worlds()
    {
        var (open,night,expected)=await Build();
        var text=expected.ToJsonString(new JsonSerializerOptions{WriteIndented=true})+"\n";
        if (Environment.GetEnvironmentVariable("FREETRAIN_STOCK_OUTPUT") is {} path)
        {
            File.WriteAllBytes(path,open);
            File.WriteAllBytes(path+".night.json",night);
            File.WriteAllText(path+".expected.json",text);
        }
        var fixture=Path.Combine(AppContext.BaseDirectory,"Economy/stock-market-v14.json");
        Assert.Equal(File.ReadAllBytes(fixture),open);
        Assert.Equal(File.ReadAllBytes(fixture+".night.json"),night);
        Assert.Equal(File.ReadAllText(fixture+".expected.json"),text);
        foreach (var bytes in new[]{open,night}) Assert.Equal(bytes,SaveCodec.Write(Read(bytes)));
    }
}
