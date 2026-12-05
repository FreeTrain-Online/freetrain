using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-15 stock trading domain: every P8-02 trade case through production code
// (source clamps and the ECON-D019 checked Int64 results), EXAV-SCN-029 through
// the authoritative trade and the session command, refusals that book and change
// nothing, and the command authority: quote revalidation against the current
// price, peers and exact reopen. P8-16 (ECON-D038, owner-directed correction of
// ECON-D018): trades are admitted only while the market is open, so night and
// weekend trades are refused and a review held across the close is stale.
public class StockTradingTests
{
    const long Day = GameTime.Day;
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static StockMarketProfile Bundled => Rail.StockMarket!;
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument d, string group) => d.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();

    static readonly StockDraws Zero = new(_=>0,_=>0,_=>0);
    // A bundled company carrying a fixture's StockData fields; today's candle opens
    // at the per-share price, as a new day does.
    static StockMarketCompany Company(int priceU, int total, int inMarket, int owned = 0, long spent = 0, StockMarketCompany? from = null)
    {
        var c=from ?? StockEconomy.Open(Bundled,new(GameTime.StartMinute),Zero).Companies[0];
        var share=priceU/StockTrading.Unit;
        return c with {Price=priceU,Total=total,InMarket=inMarket,Owned=owned,MoneySpent=spent,Today=new(share,share,share,share)};
    }

    // ---- P8-02 trade fixtures through production ----
    [Fact]
    public void Every_trade_fixture_reproduces_the_adapted_result_in_production()
    {
        using var doc=Fixtures();var count=0;var operations=0;
        foreach (var row in Cases(doc,"stockTrades"))
        {
            var state=row.GetProperty("input").GetProperty("state");
            var c=Company(state.GetProperty("priceU").GetInt32(),state.GetProperty("numTotal").GetInt32(),state.GetProperty("numInMarket").GetInt32(),
                state.GetProperty("numOwn").GetInt32(),state.GetProperty("moneySpend").GetInt64());
            var expected=row.GetProperty("expected").GetProperty("adapted").EnumerateArray().ToArray();
            var ops=row.GetProperty("input").GetProperty("operations").EnumerateArray().ToArray();
            Assert.Equal(ops.Length,expected.Length);
            foreach (var (op,e) in ops.Zip(expected))
            {
                var buy=op.GetProperty("kind").GetString()=="buy";var amount=op.GetProperty("amount").GetInt32();
                var outcome=e.GetProperty("outcome").GetString();
                if (outcome=="rejected-overflow")
                    Assert.Equal(StockRefusal.Overflow,Assert.Throws<StockRefusedException>(()=>buy ? StockTrading.Buy(c,amount) : StockTrading.Sell(c,amount)).Reason);
                else
                {
                    var r=buy ? StockTrading.Buy(c,amount) : StockTrading.Sell(c,amount);
                    if (outcome=="rejected") Assert.Null(r);
                    else
                    {
                        Assert.NotNull(r);
                        Assert.Equal(e.GetProperty("amount").GetInt32(),r.Amount);
                        Assert.Equal(outcome,r.Ownership switch {StockOwnership.New=>"new",StockOwnership.Lost=>"lost",_=>"update"});
                        Assert.Equal(e.GetProperty("commission").GetInt64(),r.Commission);
                        var booking=e.GetProperty("booking").EnumerateArray().ToArray();
                        Assert.Equal((buy ? "spend" : "earn",booking[1].GetInt64()),(booking[0].GetString(),r.Total));
                        Assert.Equal(buy ? StockTrading.BuyTotal(c.Price,r.Amount) : StockTrading.SellTotal(c.Price,r.Amount),r.Total);
                        c=r.Company;
                    }
                }
                Assert.Equal((e.GetProperty("priceU").GetInt32(),e.GetProperty("numOwn").GetInt32(),e.GetProperty("numInMarket").GetInt32(),e.GetProperty("moneySpend").GetInt64()),
                    (c.Price,c.Owned,c.InMarket,c.MoneySpent));
                Assert.Equal((e.GetProperty("averageU").GetInt64(),e.GetProperty("perShare").GetInt32()),(StockTrading.AverageCost(c),c.Price/StockTrading.Unit));
                // Each traded price merges per share into today's candle.
                Assert.Equal(c.Price/StockTrading.Unit,c.Today.End);
                operations++;
            }
            // Normal-range cases are the source result unchanged (ECON-D019).
            if (row.GetProperty("classification").GetString()=="source-result")
                Assert.Equal(row.GetProperty("expected").GetProperty("source").GetRawText(),row.GetProperty("expected").GetProperty("adapted").GetRawText());
            count++;
        }
        Assert.Equal((5,16),(count,operations));
    }

    [Fact]
    public void Holdings_values_follow_the_source_getters()
    {
        var c=StockTrading.Buy(Company(10_000,1000,100),10)!.Company;
        // averageBoughtPriceU includes the commission; benefitPerUnit subtracts one unit's commission.
        Assert.Equal((10_100L,101_000L,-101L),(StockTrading.AverageCost(c),StockTrading.Assessed(c),StockTrading.BenefitPerUnit(c)));
        var sold=StockTrading.Sell(c,4)!.Company;
        Assert.Equal((10_100L,10_060L*6,10_060L-10_100-100),(StockTrading.AverageCost(sold),StockTrading.Assessed(sold),StockTrading.BenefitPerUnit(sold)));
        Assert.Equal((0L,0L,0L),(StockTrading.AverageCost(Company(10_000,1000,100)),StockTrading.Assessed(Company(10_000,1000,100)),StockTrading.BenefitPerUnit(Company(10_000,1000,100))));
        // calcBuyableStocks: 99% of the cash in whole units, capped by the float; nothing at price 0.
        Assert.Equal(99,StockTrading.BuyableUnits(Company(10_000,1000,100),1_000_000));
        Assert.Equal(100,StockTrading.BuyableUnits(Company(10_000,1000,100),2_000_000));
        Assert.Equal(0,StockTrading.BuyableUnits(Company(0,1000,100),2_000_000));
        Assert.Equal(98,StockTrading.BuyableUnits(Company(10_000,1000,100),999_999));
        Assert.Equal(1_000_000,StockTrading.BuyableUnits(Company(10_000,8_000_000,1_000_000),long.MaxValue));
    }

    // ---- EXAV-SCN-029 and refusals through the authoritative trade ----
    static TerrainWorld Terrain() => new(TerrainProfiles.Bundled,"Trades",new(16,16,8),0,Enumerable.Repeat(new TerrainCell(2),16*16),new(1,[]),[]);
    // A world whose market opened at the 08:00 start (a Saturday), with the first
    // company carrying the given trade state and the given cash.
    static (MixedConstructionState Construction, ClockState Clock, RandomStreamsState Random) Market(long cash, StockMarketCompany? first = null, bool neutral = false,
        long minute = GameTime.StartMinute)
    {
        var world=MixedWorld.FromTerrain(Rail,Terrain());
        var random=new RandomStreams(RandomStreams.ReferenceSeed);
        var clock=Clock.Restore(new(minute,0,[]),null,h=>EconomyHandlers.IsEconomy(h) ? ()=>{} : null);
        var stocks=StockEconomy.Create(Bundled,clock,neutral ? Zero : StockDraws.From(random));
        if (first!=null) stocks=stocks with {Companies=stocks.Companies.SetItem(0,first with {Id=stocks.Companies[0].Id})};
        var construction=new MixedConstructionState(world,new ConstructionAccounts(cash))
            .ReplaceEconomy(world.Revision,new(EconomyState.Empty with {Stocks=stocks}),[],clock.Time,EconomyOperations.StockOpen);
        return (construction,clock.Capture(),random.Capture());
    }
    static string Key(StockMarketCompany c) => JsonSerializer.Serialize(c);
    static StockMarketCompany First(MixedConstructionState s) => s.World.Economy!.State.Stocks!.Companies[0];
    static readonly GameTime Saturday = new(GameTime.StartMinute);
    // Monday 10:00, inside business hours (ECON-D038).
    static readonly GameTime Monday = new(GameTime.StartMinute+2*Day+2*GameTime.Hour);

    [Fact]
    public void Scenario_029_buys_ten_units_sells_four_and_books_others_with_the_impact()
    {
        var (start,_,_)=Market(1_000_000,Company(10_000,1000,100));
        Assert.Equal(StockMarketStatus.Open,StockMarketSchedule.Status(Monday));
        var id=First(start).Id;
        var bought=StockTrading.Trade(start,id,StockTrade.Buy,10,Monday);
        Assert.Equal((10_100,10,90,101_000L),(First(bought).Price,First(bought).Owned,First(bought).InMarket,First(bought).MoneySpent));
        var sold=StockTrading.Trade(bought,id,StockTrade.Sell,4,Monday);
        var c=First(sold);
        // Cash 938,996, six units, price 10,060 (EXAV-SCN-029).
        Assert.Equal((938_996L,6,94,10_060,60_600L),(sold.Accounts.Cash,c.Owned,c.InMarket,c.Price,c.MoneySpent));
        Assert.Equal(new StockMarketCandle(100,101,100,100),c.Today);
        var entries=sold.Accounts.Transactions.TakeLast(2).ToArray();
        Assert.Equal([(EconomyOperations.StockBuy,AccountGenre.Others,101_000L,0L),(EconomyOperations.StockSell,AccountGenre.Others,0L,39_996L)],
            entries.Select(t=>(t.Operation,t.Genre,t.Expenditure,t.Revenue)));
        Assert.All(entries,t=>Assert.Equal(0L,t.TopUps));
        // Only the traded company changed; nothing else in the market moved.
        Assert.Equal(start.World.Economy!.State.Stocks!.Companies.Skip(1).Select(Key),sold.World.Economy!.State.Stocks!.Companies.Skip(1).Select(Key));
        Assert.Equal(start.World.Revision+2,sold.World.Revision);
    }

    // ECON-F002: at the 15,000,000,000 starting cash the MAX purchase of 61 bundled
    // companies has an Int32 product and 62 wrap once the commission is added; the
    // authoritative trade books the checked Int64 spend (ECON-D019).
    [Fact]
    public void Every_bundled_company_MAX_purchase_at_starting_cash_books_the_adapted_spend()
    {
        using var doc=Fixtures();
        var cases=Cases(doc,"stockCompanies").ToDictionary(c=>c.GetProperty("input").GetProperty("company").GetString()!);
        var (start,_,_)=Market(ConstructionAccounts.DefaultInitialCash,neutral:true);
        int products=0,spends=0;
        foreach (var c in start.World.Economy!.State.Stocks!.Companies)
        {
            var e=cases[c.Id].GetProperty("expected");
            Assert.Equal(cases[c.Id].GetProperty("input").GetProperty("cash").GetInt64(),start.Accounts.Cash);
            var max=StockTrading.BuyableUnits(c,start.Accounts.Cash);
            Assert.Equal((e.GetProperty("priceU").GetInt32(),e.GetProperty("maxBuy").GetInt32()),(c.Price,max));
            Assert.Equal(e.GetProperty("product").GetInt64(),(long)c.Price*max);
            Assert.Equal(e.GetProperty("adaptedSpend").GetInt64(),StockTrading.BuyTotal(c.Price,max));
            if (e.GetProperty("productExceedsInt32").GetBoolean()) products++;
            if (e.GetProperty("spendExceedsInt32").GetBoolean()) spends++;
            var bought=StockTrading.Trade(start,c.Id,StockTrade.Buy,max,Monday);
            Assert.Equal((EconomyOperations.StockBuy,e.GetProperty("adaptedSpend").GetInt64(),0L),
                (bought.Accounts.Transactions[^1].Operation,bought.Accounts.Transactions[^1].Expenditure,bought.Accounts.Transactions[^1].TopUps));
            Assert.Equal(max==c.InMarket ? StockRefusal.Quantity : StockRefusal.Funds,
                Assert.Throws<StockRefusedException>(()=>StockTrading.Trade(start,c.Id,StockTrade.Buy,max+1,Monday)).Reason);
        }
        Assert.Equal((71,61,62),(cases.Count,products,spends));
    }

    [Fact]
    public void Trades_refuse_quantity_cash_and_overflow_and_admit_the_boundaries()
    {
        var (start,_,_)=Market(1_000_000,Company(10_000,1000,100));var id=First(start).Id;
        StockRefusal Refused(Func<MixedConstructionState> run) => Assert.Throws<StockRefusedException>(run).Reason;
        // The MAX at 1,000,000 is 99 units; 100 float but the cash allows 99.
        Assert.Equal(StockRefusal.Funds,Refused(()=>StockTrading.Trade(start,id,StockTrade.Buy,100,Monday)));
        Assert.Equal(StockRefusal.Quantity,Refused(()=>StockTrading.Trade(start,id,StockTrade.Buy,101,Monday)));
        Assert.Equal(StockRefusal.Quantity,Refused(()=>StockTrading.Trade(start,id,StockTrade.Sell,1,Monday)));
        Assert.Throws<ArgumentException>(()=>StockTrading.Trade(start,id,StockTrade.Buy,0,Monday));
        Assert.Throws<ArgumentException>(()=>StockTrading.Trade(start,"no-such",StockTrade.Buy,1,Monday));
        var max=StockTrading.Trade(start,id,StockTrade.Buy,99,Monday);
        // 99 * 10,000 + 9,900 = 999,900: the MAX never needs a rescue.
        Assert.Equal((100L,0L),(max.Accounts.Cash,max.Accounts.Transactions[^1].TopUps));
        Assert.Equal(StockRefusal.Quantity,Refused(()=>StockTrading.Trade(max,id,StockTrade.Sell,100,Monday)));
        var all=StockTrading.Trade(max,id,StockTrade.Sell,99,Monday);
        Assert.Equal((0,100,0L),(First(all).Owned,First(all).InMarket,First(all).MoneySpent));
        // ECON-D019: a spend above the Int32 product boundary books exactly.
        var (wide,_,_)=Market(10_000_000_000,Company(1_000_000,8_000_000,7_000_000));var w=First(wide).Id;
        var big=StockTrading.Trade(wide,w,StockTrade.Buy,2147,Monday);
        Assert.Equal((2_168_470_000L,1_000_268),(big.Accounts.Transactions[^1].Expenditure,First(big).Price));
        // A stored price that would leave Int32 refuses the trade and keeps the world.
        var (high,_,_)=Market(100_000_000_000,Company(2_000_000_000,10,10));
        Assert.Equal(StockRefusal.Overflow,Refused(()=>StockTrading.Trade(high,First(high).Id,StockTrade.Buy,1,Monday)));
        Assert.Empty(high.Accounts.Transactions);
    }

    // ECON-D038 (owner-directed correction of ECON-D018): ExAV trades at any game
    // time; the port admits a trade only while the market is open, weekdays
    // 09:00-17:00, and refuses it otherwise without booking or changing anything.
    [Fact]
    public void Trades_are_admitted_only_while_the_market_is_open()
    {
        var (start,_,_)=Market(1_000_000,Company(10_000,1000,100));var id=First(start).Id;
        long monday=GameTime.StartMinute+2*Day-8*GameTime.Hour;   // Monday 00:00
        foreach (var (minute,status) in new[]{(GameTime.StartMinute+2*GameTime.Hour,StockMarketStatus.Holiday),(monday+8*GameTime.Hour+59,StockMarketStatus.Closed),
            (monday+17*GameTime.Hour,StockMarketStatus.Closed),(monday+21*GameTime.Hour+59,StockMarketStatus.Closed),(monday+6*Day+10*GameTime.Hour,StockMarketStatus.Holiday)})
        {
            var at=new GameTime(minute);Assert.Equal(status,StockMarketSchedule.Status(at));
            Assert.Equal(StockRefusal.Closed,Assert.Throws<StockRefusedException>(()=>StockTrading.Trade(start,id,StockTrade.Buy,1,at)).Reason);
            Assert.Equal(StockRefusal.Closed,Assert.Throws<StockRefusedException>(()=>StockTrading.Trade(start,id,StockTrade.Sell,1,at)).Reason);
        }
        foreach (var minute in new[]{monday+9*GameTime.Hour,monday+16*GameTime.Hour+59,monday+4*Day+16*GameTime.Hour+59})
        {
            var at=new GameTime(minute);Assert.Equal(StockMarketStatus.Open,StockMarketSchedule.Status(at));
            Assert.Equal(1,First(StockTrading.Trade(start,id,StockTrade.Buy,1,at)).Owned);
        }
        Assert.Empty(start.Accounts.Transactions);
        // The next opening: now when open, else the next weekday 09:00.
        Assert.Equal(monday+9*GameTime.Hour,StockMarketSchedule.NextOpening(Saturday));
        Assert.Equal(monday+9*GameTime.Hour,StockMarketSchedule.NextOpening(new(monday+8*GameTime.Hour+59)));
        Assert.Equal(monday+10*GameTime.Hour,StockMarketSchedule.NextOpening(new(monday+10*GameTime.Hour)));
        Assert.Equal(monday+Day+9*GameTime.Hour,StockMarketSchedule.NextOpening(new(monday+17*GameTime.Hour)));
        Assert.Equal(monday+7*Day+9*GameTime.Hour,StockMarketSchedule.NextOpening(new(monday+4*Day+17*GameTime.Hour)));
    }

    // ---- Session authority ----
    static SessionHost Host(MixedSessionState state) => new(state,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<byte[]> Save(SessionHost h) { var task=h.CaptureSave(); h.Pump(0); return await task; }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task=h.Enqueue(p ?? new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static EconomyQuery Query(SnapshotMessage s, string id) => new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,SessionHost.EconomyCompany,id);
    static string Code(WireMessage m) => Assert.IsType<RejectedMessage>(m).Code;
    static TerrainProvenance Provenance(TerrainWorld t) => TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,
        new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
    static StockCompanyRead Listed(SnapshotMessage s, string id) => s.Mixed!.Economy!.Stocks!.Companies.Single(c=>c.Id==id);

    [Fact]
    public async Task Scenario_029_through_trade_commands_in_business_hours_reopens_exactly()
    {
        // On the opening Saturday the quote says why it cannot execute and the trade is refused.
        var (weekend,weekendClock,weekendRandom)=Market(1_000_000,Company(10_000,1000,100));
        using (var closed=Host(new(weekend,Provenance(weekend.World.Terrain),clock:weekendClock,random:weekendRandom,revision:weekend.World.Revision)))
        {
            var w=closed.Snapshot();var wid=w.Mixed!.Economy!.Stocks!.Companies[0].Id;var before=await Save(closed);
            Assert.Equal(StockMarketStatus.Holiday,StockMarketSchedule.Status(new(w.Tick)));
            var refused=closed.PreviewEconomy(Query(w,wid));
            Assert.Equal(("operationUnavailable",10_000L),(refused.Reason,refused.Amount));
            Assert.Equal("operationUnavailable",Code(await Send(closed,new TradeStockCommand(Query(w,wid),"buy",10,10_000))));
            Assert.Equal(before,await Save(closed));
        }
        var (construction,clock,random)=Market(1_000_000,Company(10_000,1000,100),minute:Monday.AbsoluteMinute);
        using var host=Host(new(construction,Provenance(construction.World.Terrain),clock:clock,random:random,revision:construction.World.Revision));
        var s=host.Snapshot();var id=s.Mixed!.Economy!.Stocks!.Companies[0].Id;
        Assert.Equal(StockMarketStatus.Open,StockMarketSchedule.Status(new(s.Tick)));
        var quote=host.PreviewEconomy(Query(s,id));
        Assert.Equal((null,10_000L,10),(quote.Reason,quote.Amount,quote.Company!.Total/100));
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeStockCommand(Query(s,id),"buy",10,10_000)));
        var a=host.Snapshot();var q=Query(a,id);
        Assert.Equal(10_100L,host.PreviewEconomy(q).Amount);
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeStockCommand(q,"sell",4,10_100)));
        var b=host.Snapshot();var c=Listed(b,id);
        Assert.Equal((938_996L,6,94,10_060,60_600L),(b.Cash,c.Owned,c.InMarket,c.Price,c.MoneySpent));
        var receipts=b.Mixed!.Accounts.Transactions.TakeLast(2).ToArray();
        Assert.Equal([(EconomyOperations.StockBuy,AccountGenre.Others.SourceId(),101_000L,0L),(EconomyOperations.StockSell,AccountGenre.Others.SourceId(),0L,39_996L)],
            receipts.Select(t=>(t.Operation,t.Genre,t.Expenditure,t.Revenue)));
        // No stochastic update ran between the trades: the clock did not move.
        Assert.Equal(s.Tick,b.Tick);
        var saved=await Save(host);var reopened=Read(saved);
        Assert.Equal(saved,SaveCodec.Write(reopened));
        var held=reopened.World.Economy!.State.Stocks!.Companies[0];
        Assert.Equal((6,94,10_060,60_600L,10_100L),(held.Owned,held.InMarket,held.Price,held.MoneySpent,StockTrading.AverageCost(held)));
    }

    [Fact]
    public async Task Trade_commands_revalidate_the_price_quantity_role_and_hours()
    {
        // A bundled world run to Monday 12:59, the minute before the 13:00 major update.
        var world=MixedWorld.FromTerrain(Rail,Terrain());
        var session=new MixedSessionState(new MixedConstructionState(world),Provenance(world.Terrain));
        var noon=GameTime.StartMinute+2*Day+4*GameTime.Hour+59;
        while (session.Clock.Time.AbsoluteMinute<noon) session.AdvanceOneMinute();
        Assert.Equal((1,12,59),(session.Clock.Time.DayOfWeek,session.Clock.Time.HourOfDay,session.Clock.Time.Minute));
        Assert.Equal(StockMarketStatus.Open,StockMarketSchedule.Status(session.Clock.Time));
        using var host=Host(session);
        var op=new ParticipantContext("operator",ParticipantRole.Operator);var observer=new ParticipantContext("viewer",ParticipantRole.Observer);
        host.RegisterParticipant(op);host.RegisterParticipant(observer);
        var s=host.Snapshot();var listed=s.Mixed!.Economy!.Stocks!.Companies;
        var target=listed[3];var id=target.Id;var q=Query(s,id);
        var quote=host.PreviewEconomy(q);Assert.Equal((null,(long)target.Price),(quote.Reason,quote.Amount));var price=quote.Amount;
        var original=await Save(host);
        // Observers are read-only; bad shapes are invalid; refusals book and change nothing.
        Assert.Equal("notAuthorized",Code(await Send(host,new TradeStockCommand(q,"buy",1,price),observer)));
        Assert.Equal("invalidInput",Code(await Send(host,new TradeStockCommand(q,"short",1,price),op)));
        Assert.Equal("invalidInput",Code(await Send(host,new TradeStockCommand(q,"buy",0,price),op)));
        Assert.Equal("invalidInput",Code(await Send(host,new TradeStockCommand(q with {Subject=SessionHost.EconomyStadium},"buy",1,price),op)));
        Assert.Equal("staleRevision",Code(await Send(host,new TradeStockCommand(q with {Id="no-such"},"buy",1,price),op)));
        Assert.Equal("staleRevision",Code(await Send(host,new TradeStockCommand(q,"buy",1,price+1),op)));
        Assert.Equal("operationUnavailable",Code(await Send(host,new TradeStockCommand(q,"sell",1,price),op)));
        Assert.Equal("operationUnavailable",Code(await Send(host,new TradeStockCommand(q,"buy",target.InMarket+1,price),op)));
        Assert.Equal(original,await Save(host));
        // Two traders review the same quote; the first buy moves the price, so the second is stale.
        var units=target.InMarket/10;Assert.True((long)price*units/target.Total>0);
        var first=host.Enqueue(op,new("buy-1",1,new TradeStockCommand(q,"buy",units,price)));
        var second=host.Enqueue(new("owner"),new("buy-2",1,new TradeStockCommand(q,"buy",1,price)));host.Pump(0);
        Assert.IsType<AcceptedMessage>(await first);Assert.Equal("staleRevision",Code(await second));
        var a=host.Snapshot();var bought=Listed(a,id);
        var cost=StockTrading.BuyTotal(target.Price,units);
        Assert.Equal((s.Cash-cost,units,target.InMarket-units,cost),(a.Cash,bought.Owned,bought.InMarket,bought.MoneySpent));
        Assert.Equal(checked((int)(target.Price+(long)target.Price*units/target.Total)),bought.Price);
        Assert.Equal((EconomyOperations.StockBuy,AccountGenre.Others.SourceId(),cost),
            (a.Mixed!.Accounts.Transactions[^1].Operation,a.Mixed.Accounts.Transactions[^1].Genre,a.Mixed.Accounts.Transactions[^1].Expenditure));
        // A fresh quote is admitted; the 13:00 update then reprices and stales it.
        var r=Query(a,id);var fresh=host.PreviewEconomy(r).Amount;Assert.Equal(bought.Price,fresh);
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var b=host.Snapshot();Assert.Equal(13,new GameTime(b.Tick).HourOfDay);
        Assert.NotEqual(fresh,Listed(b,id).Price);
        Assert.Equal("staleRevision",Code(await Send(host,new TradeStockCommand(r,"sell",1,fresh),op)));
        // Selling every held unit at the new price leaves no book cost.
        var t=Query(b,id);var now=host.PreviewEconomy(t).Amount;
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeStockCommand(t,"sell",units,now),op));
        var c=host.Snapshot();var sold=Listed(c,id);
        Assert.Equal((0,target.InMarket,0L),(sold.Owned,sold.InMarket,sold.MoneySpent));
        Assert.Equal(StockTrading.SellTotal((int)now,units),c.Mixed!.Accounts.Transactions[^1].Revenue);
        Assert.Equal(b.Cash+StockTrading.SellTotal((int)now,units),c.Cash);
        // Every other company is untouched by the trades.
        Assert.Equal(b.Mixed!.Economy!.Stocks!.Companies.Where(x=>x.Id!=id).Select(x=>JsonSerializer.Serialize(x)),
            c.Mixed.Economy!.Stocks!.Companies.Where(x=>x.Id!=id).Select(x=>JsonSerializer.Serialize(x)));
        // ECON-D038: a review held across the 17:00 close is stale, a quote at 17:00
        // says the market is closed, and a trade on it is refused without effect.
        while (new GameTime(host.Snapshot().Tick).HourOfDay<16 || new GameTime(host.Snapshot().Tick).Minute<59)
            Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var late=host.Snapshot();var held=Query(late,id);var lastPrice=host.PreviewEconomy(held).Amount;
        Assert.Null(host.PreviewEconomy(held).Reason);
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var closed=host.Snapshot();Assert.Equal((17,0),(new GameTime(closed.Tick).HourOfDay,new GameTime(closed.Tick).Minute));
        Assert.Equal(StockMarketStatus.Closed,StockMarketSchedule.Status(new(closed.Tick)));
        Assert.Equal(lastPrice,(long)Listed(closed,id).Price);
        Assert.Equal("staleRevision",Code(await Send(host,new TradeStockCommand(held,"buy",1,lastPrice),op)));
        var after=Query(closed,id);var refused=host.PreviewEconomy(after);
        Assert.Equal(("operationUnavailable",lastPrice),(refused.Reason,refused.Amount));
        var shut=await Save(host);
        Assert.Equal("operationUnavailable",Code(await Send(host,new TradeStockCommand(after,"buy",1,lastPrice),op)));
        Assert.Equal(shut,await Save(host));
        var saved=await Save(host);
        Assert.Equal(saved,SaveCodec.Write(Read(saved)));
    }
}
