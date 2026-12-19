using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-10 subsidiary market window (MarketWindow): the read-only list query that
// feeds the browser panel, and the deterministic world the Chromium journey uses.
// Rules and trades are P8-09 (SubsidiaryMarketTests); this checks only that the
// observation is exactly SubsidiaryTrading.Market under the sales report's fence.
public class SubsidiaryMarketWindowTests
{
    const long T0 = GameTime.StartMinute; // Year 1, April 1, 08:00.
    const long Day = GameTime.Day;
    static CityProfile Profile => RailwayProfiles.Bundled.City!;
    static SessionHost Host(MixedSessionState s) => new(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<byte[]> Save(SessionHost h) { var task = h.CaptureSave(); h.Pump(0); return await task; }
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task = h.Enqueue(p ?? new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static AccountReportQuery Query(SnapshotMessage s, bool latest = false) => new(s.WorldEpoch,s.Revision,s.Tick,latest);
    static EconomyQuery Quote(SnapshotMessage s, long id) =>
        new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,"subsidiary",id.ToString(CultureInfo.InvariantCulture));

    // The browser fixture: five completed companies spread over the map, priced as
    // P7 completion leaves them (first repricing from zero) with distinct land values.
    //   1 owned fixed (SELL)          2 unowned fixed, listed a day ago (BUY)
    //   3 unowned variable, unlisted  4 half (entity-owned), listed now (BUY, newest)
    //   5 owned fixed (SELL)
    // Company 3 is repriced one minute after the start; the seed is the first whose
    // `subsidiaries` draw lists it, so one Step makes a company enter the market.
    // Every other company is repriced 14 days later. No economy section besides the
    // market; funds are the default initial cash.
    internal static MixedSessionState Fixture(int seed)
    {
        var fixedDef=Profile.Structures.First(d=>d.Kind==CityStructureKind.Fixed && d.SizeX==1 && d.SizeY==1 && d.MinimumHeight==1 && !d.ComputerCannotBuild && d.Population!=null);
        var variable=Profile.Structures.First(d=>d.Kind==CityStructureKind.Variable && d.SizeX==1 && d.SizeY==1);
        var half=Profile.Structures.First(d=>d.Kind==CityStructureKind.Half);
        var specs=new (long Id, CityStructureDefinition D, Location At, bool Owned, long Land, long Due)[] {
            (1,fixedDef,new(14,10,2),true,40_000_000,T0+14*Day),
            (2,fixedDef,new(56,60,2),false,25_000_000,T0+14*Day),
            (3,variable,new(30,34,2),false,30_000_000,T0+1),
            (4,half,new(24,30,2),true,15_000_000,T0+14*Day),
            (5,fixedDef,new(44,40,2),true,50_000_000,T0+14*Day)};
        var pending=new List<ScheduledAction>();
        var structures=specs.Select((c,i)=>
        {
            var callback=new ScheduledAction(i,i,c.Due,CityHandlers.Subsidiary(c.Id),0);
            pending.Add(callback);
            var s=new CityStructure(c.Id,0,c.D.Reference,c.At,c.D.MinimumHeight,c.Owned,new(0,0),
                c.D.Kind==CityStructureKind.Half ? [new CityHalf(half.Reference,HalfSide.Back,0)] : [],[]);
            // CityGraph.StructurePrice: the definition's price, or the halves' unit prices.
            var price=s.Halves.IsEmpty ? c.D.Price(s.Height) : s.Halves.Sum(h=>Profile.Structure(h.Definition).UnitPrice);
            return s with {Subsidiary=CityValuation.Reprice(new(0,0),price,c.Land) with {Callback=callback}};
        }).ToArray();
        var state=CityGraph.Empty(Profile,new(80,32,64)).State with {Structures=structures.ToImmutableArray(),
            Producers=structures.Where(s=>Profile.Structure(s.Definition).Population!=null).Select(s=>new CityProducer(s.Id,s.Definition,s.Height)).ToImmutableArray()};
        var world=CityStateTests.World(state);
        var construction=new MixedConstructionState(world).ReplaceEconomy(world.Revision,
            new(EconomyState.Empty with {Subsidiaries=new([new(2,T0-Day),new(4,T0)],[])}),[],new(T0),"economy");
        return new(construction,Provenance(world),clock:new(T0,pending.Count,pending.ToImmutableArray()),
            random:new RandomStreams(seed).Capture(),revision:construction.World.Revision);
    }
    static TerrainProvenance Provenance(MixedWorld world)
    {
        var t=world.Terrain;
        return TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
    }
    static readonly Lazy<int> Seed = new(() =>
    {
        for (var seed = 1; seed < 1_000; seed++)
        {
            var s = Fixture(seed); s.AdvanceOneMinute();
            if (s.World.Economy!.State.Subsidiaries.Listed.Any(l => l.StructureId == 3)) return seed;
        }
        throw new InvalidOperationException("No listing seed.");
    });

    static SubsidiaryQuoteRead Row(SubsidiaryCompanyView v) =>
        new(v.StructureId,v.Listed,v.Owned,v.ListedMinute,v.MarketPrice,v.Profit,v.Sales,v.Cost);
    static string Lists(MixedWorld w) => JsonSerializer.Serialize(new {
        sell=SubsidiaryTrading.Market(w,SubsidiaryTrade.Sell).Select(Row), buy=SubsidiaryTrading.Market(w,SubsidiaryTrade.Buy).Select(Row)},WireJson.CreateOptions());

    [Fact]
    public async Task The_market_report_is_exactly_both_source_lists_for_every_role_and_reads_nothing_else()
    {
        using var host=Host(Fixture(Seed.Value));
        var observer=new ParticipantContext("viewer",ParticipantRole.Observer);host.RegisterParticipant(observer);
        var s=host.Snapshot();var original=await Save(host);
        var r=host.SubsidiaryMarketReport(Query(s));
        // Sell (自社): owned companies in structure order; Buy (他社): newest listing first.
        Assert.Equal(new[]{1L,5},r.Sell.Select(c=>c.StructureId));
        Assert.Equal(new[]{4L,2},r.Buy.Select(c=>c.StructureId));
        Assert.All(r.Sell,c=>Assert.True(c.Owned && !c.Listed));
        Assert.All(r.Buy,c=>Assert.True(!c.Owned && c.Listed));
        // Every row equals the per-company quote the trade reviews.
        foreach (var row in r.Sell.Concat(r.Buy))
            Assert.Equal(row,host.PreviewEconomy(Quote(s,row.StructureId)).Subsidiary);
        Assert.Equal((s.Revision,s.Tick),(r.ObservedRevision,r.ObservedMinute));
        // Read-only: no booking, mutation, draw or quote.
        Assert.Equal(original,await Save(host));
        // The fence: an exact query must be current; latest admits a newer observation.
        await Send(host,new StepCommand());
        var a=host.Snapshot();
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(()=>host.SubsidiaryMarketReport(Query(s))).Message);
        var latest=host.SubsidiaryMarketReport(Query(s,true));
        Assert.Equal((a.Revision,a.Tick),(latest.ObservedRevision,latest.ObservedMinute));
        Assert.Equal(new[]{3L,4,2},latest.Buy.Select(c=>c.StructureId));
        Assert.Equal(T0+1,latest.Buy[0].ListedMinute);
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(()=>host.SubsidiaryMarketReport(Query(a) with {ExpectedMinute=a.Tick+1,Latest=true})).Message);
        Assert.Equal("staleEpoch",Assert.Throws<InvalidOperationException>(()=>host.SubsidiaryMarketReport(Query(a) with {ExpectedWorldEpoch=a.WorldEpoch+1})).Message);
        Assert.Throws<ArgumentException>(()=>host.SubsidiaryMarketReport(Query(a) with {ExpectedRevision=-1}));
        // A trade moves the company between lists in the next observation.
        var q=Quote(a,4);var price=host.PreviewEconomy(q).Amount;
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeSubsidiaryCommand(q,"buy",price)));
        var b=host.SubsidiaryMarketReport(Query(host.Snapshot()));
        Assert.Equal(new[]{1L,4,5},b.Sell.Select(c=>c.StructureId));
        Assert.Equal(new[]{3L,2},b.Buy.Select(c=>c.StructureId));
    }

    [Fact]
    public void A_city_world_without_economy_state_reports_its_owned_companies_and_an_empty_buy_list()
    {
        // EconomyStateTests.CityWorld: the half (4) is entity-owned but not a
        // subsidiary. P8-17: the former placeholder stadium host 5 is gone.
        var world=EconomyStateTests.CityWorld();
        using var host=Host(new(new MixedConstructionState(world),Provenance(world),clock:new(T0,0,[])));
        var r=host.SubsidiaryMarketReport(Query(host.Snapshot()));
        Assert.Equal(new[]{1L},r.Sell.Select(c=>c.StructureId));
        Assert.Empty(r.Buy);
        // A mixed world without a city has the empty market.
        using var railway=Host(AccountReportTests.Railway());
        var empty=railway.SubsidiaryMarketReport(Query(railway.Snapshot()));
        Assert.Empty(empty.Sell);Assert.Empty(empty.Buy);
    }

    // The committed browser fixture is exactly this deterministic world, with its
    // lists before and after the listing step (FREETRAIN_SUBSIDIARY_MARKET_OUTPUT
    // rewrites them). The shared protocol fixture is the initial report.
    [Fact]
    public void Committed_browser_and_contract_fixtures_are_the_deterministic_market_world()
    {
        var before=Fixture(Seed.Value);
        var stepped=before.Freeze();stepped.AdvanceOneMinute();
        Assert.Contains(stepped.World.Economy!.State.Subsidiaries.Listed,l=>l.StructureId==3);
        using var host=Host(before.Freeze());
        var report=host.SubsidiaryMarketReport(Query(host.Snapshot()));
        var reportJson=JsonSerializer.Serialize(report,WireJson.CreateOptions());
        if (Environment.GetEnvironmentVariable("FREETRAIN_SUBSIDIARY_MARKET_OUTPUT") is {} path)
        {
            File.WriteAllBytes(path,SaveCodec.Write(before));
            File.WriteAllText(path+".market.json",Lists(before.World));
            File.WriteAllText(path+".stepped.json",Lists(stepped.World));
            // web/tests/fixtures -> prototype/protocol/fixtures
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!,"../../../prototype/protocol/fixtures/subsidiary-market.json"),reportJson);
        }
        var fixture=Path.Combine(AppContext.BaseDirectory,"Economy/subsidiary-market-v15.json");
        Assert.Equal(File.ReadAllBytes(fixture),SaveCodec.Write(before));
        Assert.Equal(File.ReadAllText(fixture+".market.json"),Lists(before.World));
        Assert.Equal(File.ReadAllText(fixture+".stepped.json"),Lists(stepped.World));
        Assert.Equal(JsonSerializer.Serialize(JsonSerializer.Deserialize<SubsidiaryMarketReportRead>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures/subsidiary-market.json")),WireJson.CreateOptions()),WireJson.CreateOptions()),reportJson);
        // The world reopens exactly.
        var reopened=SaveCodec.ReadWorld(SaveCodec.Write(before),TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(SaveCodec.Write(before),SaveCodec.Write(reopened));
    }
}
