using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-21 computed balance sheet (BalanceSheetForm adaptation; ECON-D007 amended by
// ECON-D041 bank totals and ECON-D042 trains). The mixed economy the Chromium journey
// uses is built only through production commands from a city world on its 08:00 start:
//   companies 1 (fixed, owned), 2 (fixed, listed) and 3 (half, listed), heat set once
//   (no heat timer), so land values and the last repricing hold for the fixture;
//   Monday Y1-04-03 10:00, with the stock market and bank open:
//     buy subsidiary 3 (the half: ownedHalves), buy a 2x2 land parcel,
//     buy 30 units of 1801 and 10 of 1802, buy two 3-car trains,
//     deposit 1,000,000,000 for 3 years and borrow 500,000,000 for 1 year.
// "Open" is Monday 12:59, paused: one Step reaches the 13:00 stock update, which
// reprices the holdings. doc/parity/economy-balance-sheet.json holds both sheets as
// scripts/economy-balance-sheet.py predicts them from these saves alone
// (FREETRAIN_BALANCE_SHEET_OUTPUT rewrites the saves).
public class BalanceSheetTests
{
    const long T0 = GameTime.StartMinute; // Saturday Y1-04-01 08:00.
    const long Day = GameTime.Day, Hour = GameTime.Hour;
    const long Monday = T0 + 2 * Day - 8 * Hour;
    static CityProfile Profile => RailwayProfiles.Bundled.City!;
    static SessionHost Host(MixedSessionState s) => new(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload)
    { var task=h.Enqueue(new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static async Task<byte[]> Save(SessionHost h) { var task=h.CaptureSave(); h.Pump(0); return await task; }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static void Run(MixedSessionState s, long until) { while (s.Clock.Time.AbsoluteMinute<until) s.AdvanceOneMinute(); }
    static AccountReportQuery Query(SnapshotMessage s, bool latest = false) => new(s.WorldEpoch,s.Revision,s.Tick,latest);
    static EconomyQuery Quote(SnapshotMessage s, string subject, string id) => new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,subject,id);
    static PositionRead P(int x, int y) => new(x,y,2);
    static StockTrain Train => RollingStockCatalog.Bundled.Trains.Single(t=>t.Binding.ContributionId=="{F3604C61-D0D5-4c9c-ADD6-405610FA6250}");
    internal static readonly (PositionRead From, PositionRead To) Parcel = (P(30,30),P(31,31));
    internal static readonly (string Id, int Units)[] Holdings = [("1801",30),("1802",10)];

    internal static MixedSessionState Fresh()
    {
        var fixedDef=Profile.Structures.First(d=>d.Kind==CityStructureKind.Fixed && d.SizeX==1 && d.SizeY==1 && d.MinimumHeight==1 && !d.ComputerCannotBuild && d.Population!=null);
        var half=Profile.Structures.First(d=>d.Kind==CityStructureKind.Half);
        var specs=new (long Id, CityStructureDefinition D, Location At, bool Owned, long Land)[] {
            (1,fixedDef,new(14,10,2),true,40_000_000),
            (2,fixedDef,new(56,60,2),false,25_000_000),
            (3,half,new(24,30,2),true,15_000_000)};
        var pending=new List<ScheduledAction>();
        var structures=specs.Select((c,i)=>
        {
            var callback=new ScheduledAction(i,i,T0+14*Day,CityHandlers.Subsidiary(c.Id),0);
            pending.Add(callback);
            var s=new CityStructure(c.Id,0,c.D.Reference,c.At,c.D.MinimumHeight,c.Owned,new(0,0),
                c.D.Kind==CityStructureKind.Half ? [new CityHalf(half.Reference,HalfSide.Back,0)] : [],[]);
            var price=s.Halves.IsEmpty ? c.D.Price(s.Height) : s.Halves.Sum(h=>Profile.Structure(h.Definition).UnitPrice);
            return s with {Subsidiary=CityValuation.Reprice(new(0,0),price,c.Land) with {Callback=callback}};
        }).ToArray();
        var empty=CityGraph.Empty(Profile,new(80,32,64)).State;
        // A fixed, uneven heat field: land values differ from cell to cell.
        var heat=empty.Heat with {Q=[..empty.Heat.Q.Select((_,i)=>20_000f+(i*7_919%400_000))]};
        var state=empty with {Heat=heat,Structures=structures.ToImmutableArray(),
            Producers=structures.Where(s=>Profile.Structure(s.Definition).Population!=null).Select(s=>new CityProducer(s.Id,s.Definition,s.Height)).ToImmutableArray()};
        var world=CityStateTests.World(state);
        var construction=new MixedConstructionState(world).ReplaceEconomy(world.Revision,
            new(EconomyState.Empty with {Subsidiaries=new([new(2,T0-Day),new(3,T0)],[])}),[],new(T0),"economy");
        var t=world.Terrain;
        var provenance=TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
        return new(construction,provenance,clock:new(T0,pending.Count,pending.ToImmutableArray()),
            random:new RandomStreams(21).Capture(),revision:construction.World.Revision);
    }

    // The open fixture (Monday 12:59) and the world one Step later (13:00).
    internal static async Task<(byte[] Open, byte[] Stepped)> Build()
    {
        var s=Fresh();Run(s,Monday+10*Hour);
        byte[] traded;
        using (var h=Host(s))
        {
            var a=h.Snapshot();
            var sub=Quote(a,"subsidiary","3");
            Assert.IsType<AcceptedMessage>(await Send(h,new TradeSubsidiaryCommand(sub,"buy",h.PreviewEconomy(sub).Amount)));
            a=h.Snapshot();
            var land=new LandQuery(a.WorldEpoch,a.Mixed!.GeometryRevision,a.Tick,a.ContentVersion,"buy",Parcel.From,Parcel.To);
            var landQuote=h.PreviewLand(land);Assert.True(landQuote.Legal,landQuote.Reason);
            Assert.IsType<AcceptedMessage>(await Send(h,new TradeLandCommand(land,landQuote.Amount)));
            foreach (var (id,units) in Holdings)
            {
                a=h.Snapshot();var q=Quote(a,SessionHost.EconomyCompany,id);
                Assert.IsType<AcceptedMessage>(await Send(h,new TradeStockCommand(q,"buy",units,h.PreviewEconomy(q).Amount)));
            }
            a=h.Snapshot();var b=Train.Binding;
            var fleet=new FleetTradeQuery(a.WorldEpoch,a.Revision,a.Tick,a.ContentVersion,"buy",new(b.PackId,b.Version,b.ContributionId),3,2,0);
            Assert.IsType<AcceptedMessage>(await Send(h,new TradeFleetCommand(fleet,h.PreviewFleetTrade(fleet).Price)));
            Assert.IsType<AcceptedMessage>(await Send(h,new DepositBankCommand(Quote(h.Snapshot(),"bank","1"),3,1_000_000_000)));
            Assert.IsType<AcceptedMessage>(await Send(h,new BorrowBankCommand(Quote(h.Snapshot(),"bank","1"),1,500_000_000)));
            traded=await Save(h);
        }
        s=Read(traded);Run(s,Monday+13*Hour-1);
        var open=SaveCodec.Write(s);
        var stepped=Read(open);stepped.AdvanceOneMinute();
        return (open,SaveCodec.Write(stepped));
    }

    static JsonObject Record() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Economy/economy-balance-sheet.json")))!.AsObject();
    static string Hex(byte[] bytes) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    static string S(Int128 v) => v.ToString(CultureInfo.InvariantCulture);
    static JsonObject Sheet(BalanceSheetRead r) => new()
    {
        ["minute"]=r.ObservedMinute,["cash"]=r.Cash.ToString(CultureInfo.InvariantCulture),
        ["deposits"]=Line(r.Deposits),["securities"]=Line(r.Securities),["subsidiaries"]=Line(r.Subsidiaries),
        ["land"]=Line(r.Land),["trains"]=Line(r.Trains),["assets"]=S(r.Assets),
        ["loans"]=Line(r.Loans),["liabilities"]=S(r.Liabilities),["net"]=S(r.Net),
    };
    static JsonObject Line(BalanceSheetLineRead l) => new() {["amount"]=S(l.Amount),["count"]=l.Count};

    [Fact]
    public async Task Production_sheets_equal_the_independent_prediction_for_both_committed_saves()
    {
        var (open,stepped)=await Build();
        if (Environment.GetEnvironmentVariable("FREETRAIN_BALANCE_SHEET_OUTPUT") is {} path)
        {
            File.WriteAllBytes(path,open);File.WriteAllBytes(path+".stepped.json",stepped);
            using var fresh=Host(Read(open));
            var report=fresh.BalanceSheetReport(Query(fresh.Snapshot()));
            // web/tests/fixtures -> prototype/protocol/fixtures
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!,"../../../prototype/protocol/fixtures/balance-sheet.json"),
                JsonSerializer.Serialize(report,WireJson.CreateOptions()));
        }
        var record=Record();
        var fixture=Path.Combine(AppContext.BaseDirectory,"Economy/balance-sheet-v15.json");
        Assert.Equal(File.ReadAllBytes(fixture),open);
        Assert.Equal(File.ReadAllBytes(fixture+".stepped.json"),stepped);
        Assert.Equal(record["saves"]!["open"]!.GetValue<string>(),Hex(open));
        Assert.Equal(record["saves"]!["stepped"]!.GetValue<string>(),Hex(stepped));
        // The open save steps to the stepped save exactly, through the live session.
        using var h=Host(Read(open));
        var s=h.Snapshot();
        var before=h.BalanceSheetReport(Query(s));
        Assert.Equal(record["sheets"]!["open"]!.ToJsonString(),Sheet(before).ToJsonString());
        Assert.IsType<AcceptedMessage>(await Send(h,new StepCommand()));
        Assert.Equal(stepped,await Save(h));
        var after=h.BalanceSheetReport(Query(h.Snapshot()));
        Assert.Equal(record["sheets"]!["stepped"]!.ToJsonString(),Sheet(after).ToJsonString());
        // The 13:00 update reprices the holdings; nothing else on the sheet moves.
        Assert.NotEqual(before.Securities,after.Securities);
        Assert.Equal((before.Cash,before.Deposits,before.Subsidiaries,before.Land,before.Trains,before.Loans),
            (after.Cash,after.Deposits,after.Subsidiaries,after.Land,after.Trains,after.Loans));
        // The shared contract fixture is the open report.
        Assert.Equal(JsonSerializer.Serialize(JsonSerializer.Deserialize<BalanceSheetRead>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures/balance-sheet.json")),WireJson.CreateOptions()),WireJson.CreateOptions()),
            JsonSerializer.Serialize(before,WireJson.CreateOptions()));
        // Both saves reopen exactly.
        Assert.Equal(open,SaveCodec.Write(Read(open)));Assert.Equal(stepped,SaveCodec.Write(Read(stepped)));
    }

    [Fact]
    public async Task Every_line_is_its_named_source_quantity_and_the_totals_add_up()
    {
        var (open,_)=await Build();
        var state=Read(open);var w=state.World;var e=w.Economy!.State;var now=state.Clock.Time;
        using var h=Host(state.Freeze());
        var r=h.BalanceSheetReport(Query(h.Snapshot()));
        Assert.Equal(state.Construction.Accounts.Cash,r.Cash);
        // ECON-D041: the bank's running totals, as the sales report and counter show them.
        Assert.Equal((e.Bank.TotalDeposit,1),((long)r.Deposits.Amount,r.Deposits.Count));
        Assert.Equal((e.Bank.TotalDebt,1),((long)r.Loans.Amount,r.Loans.Count));
        Assert.Equal(e.Bank.TotalDebt,h.AccountReport(Query(h.Snapshot())).Debts);
        // calcTotalAssessedAmount over the retained stocks.
        var held=e.Stocks!.Companies.Where(c=>c.Owned>0).ToArray();
        Assert.Equal(Holdings.Select(x=>(x.Id,x.Units)),held.Select(c=>(c.Id,c.Owned)));
        Assert.Equal(held.Sum(StockTrading.Assessed),(long)r.Securities.Amount);Assert.Equal(2,r.Securities.Count);
        // The 自社 list: the owned fixed company 1 and the bought half 3, at market price.
        var owned=h.SubsidiaryMarketReport(Query(h.Snapshot())).Sell;
        Assert.Equal([1L,3],owned.Select(c=>c.StructureId));
        Assert.Equal(owned.Sum(c=>c.MarketPrice),(long)r.Subsidiaries.Amount);Assert.Equal(2,r.Subsidiaries.Count);
        // Four parcels at what selling each earns now (a whole-parcel sale preview).
        var props=w.City!.State.Properties;Assert.Equal(4,props.Length);
        Assert.Equal(props.Sum(p=>(long)CityHeat.Value(w,p.Location)),(long)r.Land.Amount);Assert.Equal(4,r.Land.Count);
        var s=h.Snapshot();
        var sale=h.PreviewLand(new LandQuery(s.WorldEpoch,s.Mixed!.GeometryRevision,s.Tick,s.ContentVersion,"sell",Parcel.From,Parcel.To));
        Assert.Equal((long)r.Land.Amount,sale.Amount);
        Assert.True(props.Select(p=>CityHeat.Value(w,p.Location)).Distinct().Count()>1);
        // Two trains, each quoted for sale at what Train.sell would reimburse.
        Assert.Equal(2,r.Trains.Count);
        long resale=0;
        foreach (var t in w.Fleet!.Trains)
        {
            var q=new FleetTradeQuery(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,"sell",null,0,0,t.Id);
            resale+=h.PreviewFleetTrade(q).Price;
        }
        Assert.Equal(resale,(long)r.Trains.Amount);Assert.Equal(Train.PricePerCar*3/2*2,resale);
        Assert.Equal(r.Cash+r.Deposits.Amount+r.Securities.Amount+r.Subsidiaries.Amount+r.Land.Amount+r.Trains.Amount,r.Assets);
        Assert.Equal(r.Loans.Amount,r.Liabilities);Assert.Equal(r.Assets-r.Liabilities,r.Net);
        Assert.Equal(state.Construction.Accounts.LastSequence,r.JournalCursor);
        // Train resale ages with time alone: a year after purchase it is price/3.
        var later=BalanceSheet.Compute(state.Construction,new(w.Fleet.Trains[0].PurchaseMinute!.Value+GameTime.Year));
        Assert.Equal(Train.PricePerCar*3/3*2,(long)later.Trains.Amount);
        Assert.Equal(r.Securities.Amount,later.Securities.Amount);
    }

    [Fact]
    public async Task The_report_is_read_only_for_every_role_and_fenced_like_the_sales_report()
    {
        var (open,_)=await Build();
        using var h=Host(Read(open));
        var observer=new ParticipantContext("viewer",ParticipantRole.Observer);h.RegisterParticipant(observer);
        var s=h.Snapshot();var saved=await Save(h);
        var r=h.BalanceSheetReport(Query(s));
        Assert.Equal((s.Revision,s.Tick),(r.ObservedRevision,r.ObservedMinute));
        Assert.Equal(saved,await Save(h));
        Assert.IsType<AcceptedMessage>(await Send(h,new StepCommand()));
        var a=h.Snapshot();
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(()=>h.BalanceSheetReport(Query(s))).Message);
        var latest=h.BalanceSheetReport(Query(s,true));
        Assert.Equal((a.Revision,a.Tick),(latest.ObservedRevision,latest.ObservedMinute));
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(()=>h.BalanceSheetReport(Query(a) with {ExpectedMinute=a.Tick+1,Latest=true})).Message);
        Assert.Equal("staleEpoch",Assert.Throws<InvalidOperationException>(()=>h.BalanceSheetReport(Query(a) with {ExpectedWorldEpoch=a.WorldEpoch+1})).Message);
        Assert.Throws<ArgumentException>(()=>h.BalanceSheetReport(Query(a) with {ExpectedRevision=-1}));
    }

    [Fact]
    public void Worlds_without_economy_city_or_fleet_report_cash_only_and_wide_totals_never_throw()
    {
        using var railway=Host(AccountReportTests.Railway());
        var r=railway.BalanceSheetReport(Query(railway.Snapshot()));
        Assert.All(new[]{r.Deposits,r.Securities,r.Subsidiaries,r.Land,r.Trains,r.Loans},l=>Assert.Equal(new BalanceSheetLineRead(0,0),l));
        Assert.Equal((Int128)r.Cash,r.Assets);Assert.Equal(r.Assets,r.Net);
        // Int64 cash plus an Int64 deposit total exceeds Int64; the sheet stays exact.
        var big=new BalanceSheetResult(long.MaxValue,new(long.MaxValue,1),new(0,0),new(0,0),new(0,0),new(0,0),new(long.MinValue,1));
        Assert.Equal((Int128)long.MaxValue*2,big.Assets);
        Assert.Equal((Int128)long.MaxValue*2-long.MinValue,big.Net);
        var json=JsonSerializer.Serialize(new BalanceSheetLineRead(big.Assets,1),WireJson.CreateOptions());
        Assert.Equal("{\"amount\":\"18446744073709551614\",\"count\":1}",json);
        Assert.Equal(big.Assets,JsonSerializer.Deserialize<BalanceSheetLineRead>(json,WireJson.CreateOptions())!.Amount);
        Assert.Throws<JsonException>(()=>JsonSerializer.Deserialize<BalanceSheetLineRead>("{\"amount\":\"01\",\"count\":1}",WireJson.CreateOptions()));
        Assert.Throws<JsonException>(()=>JsonSerializer.Deserialize<BalanceSheetLineRead>("{\"amount\":1,\"count\":1}",WireJson.CreateOptions()));
    }
}
