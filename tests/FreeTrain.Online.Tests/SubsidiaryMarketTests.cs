using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-09 subsidiary market domain: every P8-02 `subsidiaryParameters` and
// `subsidiaryMarket` case through production code. Repricing runs in the P7
// callback (CityConstruction.AdvanceOneMinute) on a world with no economy state,
// so the market appears with its first listing; trades are SubsidiaryTrading.Trade
// and removal is P7 CityConstruction.Remove.
public class SubsidiaryMarketTests
{
    const long Day = GameTime.Day;
    const string SubsidiariesGenre = "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}";
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument d, string group) => d.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();

    static readonly int[] MonthDays = [31,28,31,30,31,30,31,31,30,31,30,31];
    static long At(string s)
    {
        var year=int.Parse(s[1..s.IndexOf('-')]);var month=int.Parse(s.Substring(s.IndexOf('-')+1,2));var day=int.Parse(s.Substring(s.IndexOf('-')+4,2));
        var hour=int.Parse(s.Substring(s.IndexOf(' ')+1,2));var minute=int.Parse(s.Substring(s.IndexOf(':')+1,2));
        return (year-1)*GameTime.Year+(MonthDays.Take(month-1).Sum()+day-1)*Day+hour*GameTime.Hour+minute;
    }
    static string Text(long minute)
    {
        var t=new GameTime(minute);
        return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}";
    }
    // Scripted subtractive-stream samples (as EconomySchedulerTests): the first 21
    // samples equal the first 21 table slots while the slots 21 ahead are zero.
    static int Raw(JsonElement draw)
    {
        var bound=draw.GetProperty("bound");var value=draw.GetProperty("value").GetDouble();
        return bound.ValueKind==JsonValueKind.Number ? (int)((value+0.5)/bound.GetInt32()*int.MaxValue) : (int)Math.Ceiling(value*int.MaxValue);
    }
    static RandomStreamsState Script(RandomStreamsState r, string stream, IEnumerable<int> raws)
    {
        var values=new int[55];var i=0;
        foreach(var v in raws.Take(21)) values[i++]=v;
        if(values.All(v=>v==0)) values[54]=1; // a valid non-zero table; slot 54 is never read by the first 21 samples
        return r with {Streams=r.Streams.Select(s=>s.Id==stream ? s with {State=new(0,values.ToImmutableArray())} : s).ToImmutableArray()};
    }
    static int Consumed(RandomStreamsState r, string stream) => r.Streams.Single(s=>s.Id==stream).State.Index;

    // The bundled railway/city profile with one 1x1 definition of the case's kind
    // repriced to the fixture's structure price (content is not under test here).
    static (RailwayProfile Rail, CityStructureDefinition Definition, int Height) Priced(string kind, long price)
    {
        var rail=RailwayProfiles.Bundled;var city=rail.City!;
        var k=kind switch {"commercial"=>CityStructureKind.Fixed,"variable"=>CityStructureKind.Variable,"half"=>CityStructureKind.Half,_=>throw new ArgumentException(kind)};
        var d=city.Structures.First(d=>d.Kind==k && d.SizeX==1 && d.SizeY==1 && (k!=CityStructureKind.Fixed || d.MinimumHeight==1));
        var height=d.MinimumHeight;
        Assert.Equal(0,price%height);
        var priced=d with {UnitPrice=k==CityStructureKind.Variable ? price/height : price};
        var profile=new CityProfile(city.Packs,city.Bindings,city.Structures.Select(s=>s.Reference==d.Reference ? priced : s),city.Roads,city.Ground,city.RoadExtensions);
        return (new RailwayProfile(rail.Terrain,rail.Bindings,rail.FleetProfile,rail.Stations,profile),priced,height);
    }

    // A completed company (id 1) exactly as its constructor leaves it: the first
    // price update from zero and the repricing callback at the fixture's first due.
    // Half owners are always entity-owned (HVStructure.isOwned) and start
    // subsidiary-unowned; no economy state exists yet.
    static CityCandidate Company(JsonElement input, long firstDue, RandomStreamsState random)
    {
        var (rail,d,height)=Priced(input.GetProperty("kind").GetString()!,input.GetProperty("structurePrice").GetInt64());
        var half=d.Kind==CityStructureKind.Half;
        var land=input.GetProperty("landValues")[0].GetInt64();
        var callback=new ScheduledAction(0,0,firstDue,CityHandlers.Subsidiary(1),0);
        var structure=new CityStructure(1,0,d.Reference,new(20,20,2),height,half || input.GetProperty("initiallyOwned").GetBoolean(),
            CityValuation.Reprice(new(0,0),input.GetProperty("structurePrice").GetInt64(),land) with {Callback=callback},
            half ? [new CityHalf(d.Reference,(HalfSide)d.HalfVariants[0].Side,d.HalfVariants[0].Direction,d.HalfVariants[0].Color)] : [],[]);
        var terrain=new TerrainWorld(TerrainProfiles.Bundled,"Subsidiary market",new(80,32,64),0,Enumerable.Repeat(new TerrainCell(2),80*32),new(1,[]),[]);
        var basis=MixedWorld.FromTerrain(rail,terrain);
        var graph=new CityGraph(rail.City!,CityGraph.Empty(rail.City!,terrain.Space).State with {Structures=[structure],
            Producers=d.Population==null ? [] : [new CityProducer(1,d.Reference,height)]});
        var world=new MixedWorld(rail,basis.Terrain,new(2,[graph.SpatialOwner(1)]),basis.Voxels,basis.Slopes,basis.Revision,basis.SpeedLimits,
            basis.Fleet,basis.Stations,graph);
        return new(new(world),new(At(input.GetProperty("createdAt").GetString()!),1,[callback]),random);
    }

    [Fact]
    public void Every_parameter_case_gives_the_market_profit_cost_and_sales()
    {
        using var doc=Fixtures();var count=0;
        foreach(var row in Cases(doc,"subsidiaryParameters"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");
            var (t,l)=(i.GetProperty("structurePrice").GetInt64(),i.GetProperty("landPrice").GetInt64());
            Assert.Equal((e.GetProperty("profit").GetInt64(),e.GetProperty("cost").GetInt64(),e.GetProperty("sales").GetInt64()),
                (CityValuation.Profit(t,l),CityValuation.OperationCost(t,l),CityValuation.Sales(t,l)));
            count++;
        }
        Assert.Equal(14,count);
    }

    public static TheoryData<string> MarketCases => new() {"market-unowned-listing","market-buy-sell","market-initially-owned",
        "market-half-owner","market-remove-owned","market-remove-listed"};

    [Theory]
    [MemberData(nameof(MarketCases))]
    public void Market_trace_reproduces_in_production(string id)
    {
        using var doc=Fixtures();
        var row=Cases(doc,"subsidiaryMarket").Single(c=>c.GetProperty("id").GetString()==id);
        var input=row.GetProperty("input");var expected=row.GetProperty("expected");
        var draws=expected.GetProperty("random").EnumerateArray().ToArray();
        var events=expected.GetProperty("events").EnumerateArray().ToArray();
        var lands=input.GetProperty("landValues").EnumerateArray().Select(l=>l.GetInt64()).ToArray();
        var structurePrice=input.GetProperty("structurePrice").GetInt64();
        // The constructor's time-length draw fixes the first due (P7 completion);
        // every later draw is consumed by the production repricing callback.
        Assert.Equal("time-length",draws[0].GetProperty("stream").GetString());
        Assert.Equal(At(events[0].GetProperty("nextDue").GetString()!)-At(events[0].GetProperty("at").GetString()!),
            (long)(draws[0].GetProperty("value").GetDouble()*20160+20160));
        var random=Script(Script(new RandomStreams(7).Capture(),"time-length",draws.Skip(1).Where(d=>d.GetProperty("stream").GetString()=="time-length").Select(Raw)),
            "subsidiaries",draws.Where(d=>d.GetProperty("stream").GetString()=="subsidiaries").Select(Raw));
        var c=Company(input,At(events[0].GetProperty("nextDue").GetString()!),random);
        var landIndex=1;var removed=false;
        long sourcePrice=0;
        foreach(var e in events)
        {
            var at=At(e.GetProperty("at").GetString()!);var kind=e.GetProperty("kind").GetString()!;
            var outcome=e.TryGetProperty("outcome",out var o) ? o.GetString() : null;
            var journal=c.Construction.Accounts.Transactions.Length;
            switch(kind)
            {
                case "create": sourcePrice=c.Construction.World.City!.Structure(1).Subsidiary!.MarketPrice; break;
                case "reprice":
                    Assert.Equal(at,c.Clock.Pending.Single(a=>a.HandlerId==CityHandlers.Subsidiary(1)).DueMinute);
                    c=CityConstruction.AdvanceOneMinute(new(c.Construction,c.Clock with {AbsoluteMinute=at-1},c.Random),(_,_)=>lands[landIndex++]);
                    sourcePrice=checked(sourcePrice+structurePrice+lands[landIndex-1]+10*CityValuation.Profit(structurePrice,lands[landIndex-1]));
                    Assert.Equal(journal,c.Construction.Accounts.Transactions.Length);
                    break;
                case "remove":
                    c=CityConstruction.Remove(new(c.Construction,c.Clock with {AbsoluteMinute=at},c.Random),1);removed=true;
                    Assert.Empty(c.Construction.World.Economy?.State.Subsidiaries.Listed ?? []);
                    Assert.DoesNotContain(c.Clock.Pending,a=>a.HandlerId==CityHandlers.Subsidiary(1));
                    break;
                default:
                {
                    var trade=kind=="buy" ? SubsidiaryTrade.Buy : SubsidiaryTrade.Sell;
                    var time=new GameTime(at);
                    if(removed)
                    {
                        // Source onOwnerRemoved leaves _isOwned set and the oracle still
                        // sells the orphan, but MarketWindow drops it from SELL first, so
                        // no reachable handle exists. The port has no company: rejected.
                        Assert.Equal("ok",outcome);
                        Assert.Null(SubsidiaryTrading.Company(c.Construction.World,1));
                        Assert.Throws<ArgumentException>(()=>SubsidiaryTrading.Trade(c.Construction,1,trade,time));
                        continue;
                    }
                    var company=SubsidiaryTrading.Company(c.Construction.World,1)!;
                    if(outcome=="rejected")
                    {
                        Assert.False(SubsidiaryTrading.CanTrade(c.Construction.World,company,trade));
                        var before=c.Construction;
                        Assert.Throws<ArgumentException>(()=>SubsidiaryTrading.Trade(c.Construction,1,trade,time));
                        Assert.Same(before,c.Construction);
                    }
                    else
                    {
                        Assert.True(SubsidiaryTrading.CanTrade(c.Construction.World,company,trade));
                        c=new(SubsidiaryTrading.Trade(c.Construction,1,trade,new(at)),c.Clock with {AbsoluteMinute=at},c.Random);
                    }
                    break;
                }
            }
            var w=c.Construction.World;
            Assert.Equal(e.GetProperty("sourcePrice").GetInt64(),sourcePrice);
            if(removed)
            {
                Assert.Null(SubsidiaryTrading.Company(w,1));
                Assert.Equal(JsonValueKind.Null,e.GetProperty("nextDue").ValueKind);
                continue;
            }
            var s=w.City!.Structure(1);var view=SubsidiaryTrading.View(w,s);
            Assert.Equal(e.GetProperty("adaptedPrice").GetInt64(),view.MarketPrice);
            Assert.Equal(e.GetProperty("owned").GetBoolean(),view.Owned);
            Assert.Equal(e.GetProperty("listed").GetBoolean(),view.Listed);
            // ECON-D008: development protection follows ownership except for halves.
            Assert.Equal(e.GetProperty("cityOwned").GetBoolean(),s.Owned);
            Assert.Equal(s.Owned,w.Spatial.Entities.Single(x=>x.Id==1).Owned);
            // The ULV entity value is the market price except for variable owners (P7).
            Assert.Equal(w.City.Profile.Structure(s.Definition).Kind==CityStructureKind.Variable ? structurePrice : view.MarketPrice,
                w.Spatial.Entities.Single(x=>x.Id==1).Value);
            Assert.Equal(e.GetProperty("nextDue").GetString()!,Text(c.Clock.Pending.Single(a=>a.HandlerId==CityHandlers.Subsidiary(1)).DueMinute));
            Assert.Equal((CityValuation.Profit(structurePrice,s.Subsidiary!.TotalLandValue),CityValuation.OperationCost(structurePrice,s.Subsidiary.TotalLandValue),
                CityValuation.Sales(structurePrice,s.Subsidiary.TotalLandValue)),(view.Profit,view.Cost,view.Sales));
            if(view.Listed) Assert.Equal(At(e.GetProperty("at").GetString()!),view.ListedMinute);
            // The two market lists are exactly the owned and the listed company.
            Assert.Equal(view.Owned,SubsidiaryTrading.Market(w,SubsidiaryTrade.Sell).Any(v=>v.StructureId==1));
            Assert.Equal(view.Listed,SubsidiaryTrading.Market(w,SubsidiaryTrade.Buy).Any(v=>v.StructureId==1));
        }
        // Every scripted draw was consumed in order, and nothing else was drawn.
        Assert.Equal(draws.Count(d=>d.GetProperty("stream").GetString()=="subsidiaries"),Consumed(c.Random,"subsidiaries"));
        Assert.Equal(draws.Count(d=>d.GetProperty("stream").GetString()=="time-length")-1,Consumed(c.Random,"time-length"));
        // Receipts: exactly the market's Subsidiaries spend/earn calls at the adapted price.
        var market=c.Construction.Accounts.Transactions.Where(t=>t.Operation is EconomyOperations.SubsidiaryBuy or EconomyOperations.SubsidiarySell)
            .Select(t=>(Text(t.AbsoluteMinute),t.Revenue>0 ? "earn" : "spend",t.Genre.SourceId(),Math.Max(t.Revenue,t.Expenditure))).ToArray();
        // A removed company cannot be sold (see above): its source-only receipt is excluded.
        var removal=events.FirstOrDefault(e=>e.GetProperty("kind").GetString()=="remove");
        var expectedReceipts=expected.GetProperty("receipts").EnumerateArray()
            .Where(r=>removal.ValueKind==JsonValueKind.Undefined || At(r.GetProperty("at").GetString()!)<At(removal.GetProperty("at").GetString()!))
            .Select(r=>(r.GetProperty("at").GetString()!,r.GetProperty("kind").GetString()!,r.GetProperty("genre").GetString()!,r.GetProperty("adaptedAmount").GetInt64())).ToArray();
        Assert.Equal(expectedReceipts,market);
        Assert.All(market,r=>Assert.Equal(SubsidiariesGenre,r.Item3));
    }

    [Fact]
    public void Buying_spends_with_bankruptcy_rescues_and_rejection_preserves_world_and_accounts()
    {
        using var doc=Fixtures();
        var input=Cases(doc,"subsidiaryMarket").Single(c=>c.GetProperty("id").GetString()=="market-buy-sell").GetProperty("input");
        var c=Company(input,At("Y1-04-15 08:00"),new RandomStreams(7).Capture());
        // List it directly (the trace above covers the draw) and drain the cash.
        var listed=c.Construction.ReplaceEconomy(c.Construction.World.Revision,new(EconomyState.Empty with {Subsidiaries=new([new(1,At("Y1-04-01 08:00"))],[])}),
            [AccountCall.Spend(c.Construction.Accounts.Cash,AccountGenre.Others)],new(At("Y1-04-01 09:00")),"drain");
        Assert.Equal(0,listed.Accounts.Cash);
        var price=listed.World.City!.Structure(1).Subsidiary!.MarketPrice;
        var bought=SubsidiaryTrading.Trade(listed,1,SubsidiaryTrade.Buy,new(At("Y1-04-02 09:00")));
        var receipt=bought.Accounts.Transactions[^1];
        Assert.Equal((EconomyOperations.SubsidiaryBuy,AccountGenre.Subsidiaries,price),(receipt.Operation,receipt.Genre,receipt.Expenditure));
        Assert.True(receipt.TopUps>0);
        Assert.Equal(bought.World.Revision,receipt.WorldRevision);
        Assert.True(bought.World.City!.Structure(1).Owned);
        Assert.Empty(bought.World.Economy!.State.Subsidiaries.Listed);
        // Buying again (owned, unlisted) and selling an unowned company are rejected whole.
        Assert.Throws<ArgumentException>(()=>SubsidiaryTrading.Trade(bought,1,SubsidiaryTrade.Buy,new(At("Y1-04-03 09:00"))));
        Assert.Throws<ArgumentException>(()=>SubsidiaryTrading.Trade(listed,1,SubsidiaryTrade.Sell,new(At("Y1-04-03 09:00"))));
        Assert.Throws<ArgumentException>(()=>SubsidiaryTrading.Trade(listed,99,SubsidiaryTrade.Buy,new(At("Y1-04-03 09:00"))));
    }

    // ---- Session authority (tradeSubsidiary) ----
    static SessionHost Host(MixedSessionState state) => new(state,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<byte[]> Save(SessionHost h) { var task = h.CaptureSave(); h.Pump(0); return await task; }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task = h.Enqueue(p ?? new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static EconomyQuery Query(SnapshotMessage s, string id) => new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,"subsidiary",id);
    // EconomyStateTests.CityWorld: 1 owned fixed, 2 unowned fixed, 3 unowned
    // variable, 4 half (entity-owned, subsidiary-unowned), 5 owned fixed.
    static MixedSessionState Session(EconomyState? economy)
    {
        var world=EconomyStateTests.CityWorld();
        var construction=new MixedConstructionState(world);
        if(economy!=null) construction=construction.ReplaceEconomy(world.Revision,new(economy),[],new(GameTime.StartMinute),"economy");
        var t=world.Terrain;
        var provenance=TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
        return new(construction,provenance,clock:new(GameTime.StartMinute,0,[]),revision:construction.World.Revision);
    }

    [Fact]
    public async Task Selling_in_a_world_without_economy_state_materializes_the_market_and_round_trips()
    {
        using var host=Host(Session(null));
        var op=new ParticipantContext("operator",ParticipantRole.Operator);var observer=new ParticipantContext("viewer",ParticipantRole.Observer);
        host.RegisterParticipant(op);host.RegisterParticipant(observer);
        var s=host.Snapshot();Assert.Null(s.Mixed!.Economy);var original=await Save(host);
        // Inspection: the market window's columns; no booking, mutation or draw.
        var world=Read(original).World;
        foreach(var id in new[]{1L,2,3,4})
        {
            var q=host.PreviewEconomy(Query(s,id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var v=SubsidiaryTrading.View(world,world.City!.Structure(id));
            Assert.Equal((v.MarketPrice,v.Listed,v.Owned,v.Profit,v.Sales,v.Cost),(q.Amount,q.Subsidiary!.Listed,q.Subsidiary.Owned,q.Subsidiary.Profit,q.Subsidiary.Sales,q.Subsidiary.Cost));
            Assert.Null(q.Reason);
        }
        Assert.True(host.PreviewEconomy(Query(s,"1")).Subsidiary!.Owned);
        Assert.False(host.PreviewEconomy(Query(s,"4")).Subsidiary!.Owned);
        Assert.Equal(original,await Save(host));
        // Observers are read-only; unlisted/unowned trades are unavailable; bad shapes are invalid.
        var q1=Query(s,"1");var q2=Query(s,"2");var price=123_456_789L;
        Assert.Equal("notAuthorized",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q1,"sell",price),observer)).Code);
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q2,"buy",price),op)).Code);
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q2,"sell",price),op)).Code);
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(Query(s,"4"),"sell",price),op)).Code);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q1,"lease",price),op)).Code);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q1 with {Subject="stadium"},"sell",price),op)).Code);
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q1,"sell",price-1),op)).Code);
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(Query(s,"9"),"sell",price),op)).Code);
        Assert.Equal(original,await Save(host));
        // An Operator sells the owned company: one Subsidiaries earn at the price.
        var cash=s.Cash;
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeSubsidiaryCommand(q1,"sell",price),op));
        var a=host.Snapshot();
        Assert.Equal(cash+price,a.Cash);
        var receipt=a.Mixed!.Accounts.Transactions[^1];
        Assert.Equal((EconomyOperations.SubsidiarySell,AccountGenre.Subsidiaries.SourceId(),price,0L),(receipt.Operation,receipt.Genre,receipt.Revenue,receipt.Expenditure));
        Assert.Equal(a.Mixed.GeometryRevision,receipt.WorldRevision);
        Assert.NotNull(a.Mixed.Economy);
        // The consumed quote cannot sell again; the fresh quote shows it unowned.
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(q1,"sell",price),op)).Code);
        var fresh=Query(a,"1");Assert.False(host.PreviewEconomy(fresh).Subsidiary!.Owned);
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(host,new TradeSubsidiaryCommand(fresh,"sell",price),op)).Code);
        // Development protection follows (ECON-D008); the economy and ownership reopen exactly.
        var saved=await Save(host);var reopened=Read(saved);
        Assert.Equal(saved,SaveCodec.Write(reopened));
        Assert.False(reopened.World.City!.Structure(1).Owned);
        Assert.False(reopened.World.Spatial.Entities.Single(e=>e.Id==1).Owned);
        Assert.Empty(reopened.World.Economy!.State.Subsidiaries.Listed);
    }

    [Fact]
    public async Task Buying_revalidates_listing_and_price_at_FIFO_and_half_owners_trade_separately()
    {
        var t0=GameTime.StartMinute;
        using var host=Host(Session(EconomyState.Empty with {Subsidiaries=new([new(2,t0-Day),new(4,t0)],[])}));
        var s=host.Snapshot();var price=123_456_789L;
        var q2=Query(s,"2");var q4=Query(s,"4");
        Assert.True(host.PreviewEconomy(q2).Subsidiary!.Listed);host.PreviewEconomy(q4);
        // Two queued buys of the same reviewed company: the second finds it owned.
        var first=host.Enqueue(new("owner"),new("buy-1",1,new TradeSubsidiaryCommand(q2,"buy",price)));
        var second=host.Enqueue(new("owner"),new("buy-2",1,new TradeSubsidiaryCommand(q2,"buy",price)));host.Pump(0);
        Assert.IsType<AcceptedMessage>(await first);Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await second).Code);
        var a=host.Snapshot();
        Assert.Equal(s.Cash-price,a.Cash);
        var receipt=a.Mixed!.Accounts.Transactions[^1];
        Assert.Equal((EconomyOperations.SubsidiaryBuy,AccountGenre.Subsidiaries.SourceId(),price),(receipt.Operation,receipt.Genre,receipt.Expenditure));
        Assert.Equal(new[]{4L},a.Mixed.Economy!.Subsidiaries.Listed.Select(l=>l.StructureId).ToArray());
        // The half's quote was reviewed before the first buy; the world changed but
        // its own listing did not, so it still buys and records OwnedHalves.
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeSubsidiaryCommand(q4,"buy",price)));
        var b=Read(await Save(host));
        Assert.Empty(b.World.Economy!.State.Subsidiaries.Listed);
        Assert.Equal(new[]{4L},b.World.Economy.State.Subsidiaries.OwnedHalves.ToArray());
        Assert.True(b.World.City!.Structure(2).Owned);Assert.True(b.World.City.Structure(4).Owned);
        // Selling the half keeps its protection.
        var q4b=Query(host.Snapshot(),"4");Assert.True(host.PreviewEconomy(q4b).Subsidiary!.Owned);
        Assert.IsType<AcceptedMessage>(await Send(host,new TradeSubsidiaryCommand(q4b,"sell",price)));
        var c=Read(await Save(host));
        Assert.Empty(c.World.Economy!.State.Subsidiaries.OwnedHalves);
        Assert.True(c.World.Spatial.Entities.Single(e=>e.Id==4).Owned);
    }
}
