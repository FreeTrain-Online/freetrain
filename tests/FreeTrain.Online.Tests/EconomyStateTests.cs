using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-03: canonical detached economy state, the fifth account genre and the
// ledger extension. P8-05 codecs and the live boundary: EconomyPersistenceTests.
public class EconomyStateTests
{
    const long Day = GameTime.Day;
    const long T0 = GameTime.StartMinute; // Year 1, April 1, 08:00.
    static readonly long Half = long.MaxValue / 2 + 1;
    static CityProfile Profile => RailwayProfiles.Bundled.City!;
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    static MixedSessionState Mixed() => SaveCodec.ReadWorld(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Saves/mixed-v16.json")),
        TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static ScheduledAction A(long order, long due, string handler, long interval = 0) => new(order,order,due,handler,interval);

    [Fact]
    public void Five_closed_genres_keep_exact_source_ids_in_registration_order()
    {
        using var doc=Fixtures();
        var expected=doc.RootElement.GetProperty("groups").GetProperty("genres").GetProperty("cases")[0].GetProperty("expected").GetProperty("genres")
            .EnumerateArray().Select(g=>(g.GetProperty("index").GetInt32(),g.GetProperty("id").GetString()!)).ToArray();
        Assert.Equal(expected,Enum.GetValues<AccountGenre>().Select(g=>((int)g,g.SourceId())).ToArray());
        Assert.Equal(AccountGenre.SoccerTeam,AccountGenres.FromSourceId("{2669F15B-66F2-4c77-8A48-1A20783EB9F5}"));
        foreach(var genre in Enum.GetValues<AccountGenre>()) Assert.Equal(genre,AccountGenres.FromSourceId(genre.SourceId()));
        // Exact strings: a case-folded GUID is a different, unknown identity.
        Assert.Throws<ArgumentException>(()=>AccountGenres.FromSourceId("{2669F15B-66F2-4C77-8A48-1A20783EB9F5}"));
        Assert.Throws<ArgumentException>(()=>AccountGenres.FromSourceId("{2669f15b-66f2-4c77-8a48-1a20783eb9f5}"));
        Assert.Throws<ArgumentException>(()=>AccountGenres.FromSourceId(""));
        Assert.Throws<ArgumentException>(()=>((AccountGenre)5).SourceId());
        Assert.Equal(5,AccountHistory.Zero.Genres.Length);
        Assert.Throws<ArgumentException>(()=>new AccountHistory(AccountHistory.Zero.Genres.RemoveAt(4)).Validate());
    }

    [Fact]
    public void Team_genre_books_separately_and_round_trips_through_a_compacted_Save14_baseline()
    {
        var s=Mixed(); var w=s.World;
        var successor=w.Replace(w.Revision,w.Terrain,w.Spatial.Capture(),w.Voxels,w.Slopes,w.SpeedLimits);
        // One atomic command in source call order: the completion spend, then a
        // game day's fixed cost before its gate; zero calls push them into the baseline.
        AccountCall[] team=[AccountCall.Spend(330_000_000,AccountGenre.SoccerTeam),AccountCall.Spend(40_000_000,AccountGenre.SoccerTeam),
            AccountCall.Revenue(54_604_000,AccountGenre.SoccerTeam)];
        var accounts=s.Construction.Accounts.Post(team,successor.Revision,s.Clock.Time,"stadium");
        Assert.Equal(new[]{(AccountGenre.SoccerTeam,330_000_000L,0L),(AccountGenre.SoccerTeam,40_000_000L,0L),(AccountGenre.SoccerTeam,0L,54_604_000L)},
            accounts.Transactions.TakeLast(3).Select(t=>(t.Genre,t.Expenditure,t.Revenue)));
        Assert.All(accounts.Transactions.TakeLast(3),t=>Assert.Equal((successor.Revision,"stadium"),(t.WorldRevision,t.Operation)));
        var history=accounts.HistoryAt(s.Clock.Time)[AccountGenre.SoccerTeam];
        Assert.Equal(54_604_000,history.Sales.Day);Assert.Equal(370_000_000,history.Expenditures.Day);
        Assert.True(s.Construction.Accounts.HistoryAt(s.Clock.Time)[AccountGenre.SoccerTeam].Sales.IsZero);
        Assert.Same(s.Construction.Accounts,s.Construction.Accounts.Post([],successor.Revision,s.Clock.Time,"stadium"));
        Assert.Throws<ArgumentException>(()=>s.Construction.Accounts.Post([AccountCall.Spend(-1,AccountGenre.Others)],successor.Revision,s.Clock.Time,"stadium"));
        accounts=s.Construction.Accounts.Post(team.Concat(Enumerable.Repeat(AccountCall.Spend(0,AccountGenre.Others),
            ConstructionAccounts.JournalWindow)),successor.Revision,s.Clock.Time,"stadium");
        var state=new MixedSessionState(new(successor,accounts),s.Provenance,s.ConstructionMode,s.Clock.Capture(),s.Paused,s.Random.Capture(),s.Revision+1);
        var compacted=state.Construction.Accounts;
        Assert.Equal(370_000_000,compacted.Baseline!.History[AccountGenre.SoccerTeam].Expenditures.Day);
        Assert.Equal(54_604_000,compacted.Baseline.History[AccountGenre.SoccerTeam].Sales.Day);
        var bytes=SaveCodec.Write(state);
        var baseline=JsonNode.Parse(bytes)!["mixed"]!["accounts"]!["baseline"]!["history"]!.AsArray();
        Assert.Equal(Enum.GetValues<AccountGenre>().Select(g=>g.SourceId()),baseline.Select(h=>h!["genre"]!.GetValue<string>()));
        Assert.Equal(SaveCodec.Version,JsonNode.Parse(bytes)!["saveVersion"]!.GetValue<int>());
        var reopened=SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!.Construction.Accounts;
        Assert.True(compacted.Baseline.Same(reopened.Baseline!));Assert.Equal(bytes,SaveCodec.Write(SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!));
        Assert.True(accounts.HistoryAt(s.Clock.Time).Same(reopened.HistoryAt(s.Clock.Time)));
        Assert.True(accounts.HistoryAt(new(s.Clock.Time.AbsoluteMinute+400*Day)).Same(reopened.HistoryAt(new(s.Clock.Time.AbsoluteMinute+400*Day))));
        // A four-genre baseline (the Save11 shape) and an unknown genre are refused.
        var node=JsonNode.Parse(bytes)!;node["mixed"]!["accounts"]!["baseline"]!["history"]!.AsArray().RemoveAt(4);
        Assert.ThrowsAny<Exception>(()=>SaveCodec.ReadWorld(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()),TerrainProfiles.Resolve,RailwayProfiles.Resolve));
        node=JsonNode.Parse(bytes)!;node["mixed"]!["accounts"]!["transactions"]![0]!["genre"]="{2669F15B-66F2-4C77-8A48-1A20783EB9F5}";
        Assert.ThrowsAny<Exception>(()=>SaveCodec.ReadWorld(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()),TerrainProfiles.Resolve,RailwayProfiles.Resolve));
        node=JsonNode.Parse(bytes)!;node["saveVersion"]=11;
        Assert.Equal("incompatibleSave",Assert.Throws<InvalidDataException>(()=>SaveCodec.ReadWorld(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()),TerrainProfiles.Resolve,RailwayProfiles.Resolve)).Message);
    }

    // ECON-D033 follow-up: genre history folds lazily, so the overflow is
    // refused where the booking is made; accepted states never throw on read.
    [Fact]
    public void History_total_overflow_is_refused_at_booking_and_reports_never_throw()
    {
        var a=new ConstructionAccounts().Book(ConstructionBooking.Spend(Half,AccountGenre.SoccerTeam),1,new(T0),"a");
        Assert.Throws<MoneyLimitException>(()=>a.Book(ConstructionBooking.Spend(Half,AccountGenre.SoccerTeam),2,new(T0),"b"));
        // A later day moves today's total into the month; the year total still overflows.
        Assert.Throws<MoneyLimitException>(()=>a.Book(ConstructionBooking.Spend(Half,AccountGenre.SoccerTeam),2,new(T0+Day),"b"));
        Assert.Throws<MoneyLimitException>(()=>a.Book(ConstructionBooking.Spend(Half,AccountGenre.SoccerTeam),2,new(T0+300*Day),"b"));
        // Each genre has its own totals; after the April 1 fiscal reset the year is clear.
        var other=a.Book(ConstructionBooking.Spend(Half,AccountGenre.Others),2,new(T0+Day),"b");
        var april=T0/Day*Day+Day;
        while(new GameTime(april).Month!=4 || new GameTime(april).DayOfMonth!=1) april+=Day;
        var nextYear=other.Book(ConstructionBooking.Spend(Half,AccountGenre.SoccerTeam),3,new(april),"c");
        Assert.Equal(Half,nextYear.HistoryAt(new(april))[AccountGenre.SoccerTeam].Expenditures.LastYear);
        Assert.Equal(Half,nextYear.HistoryAt(new(april))[AccountGenre.SoccerTeam].Expenditures.YearTotal);
        // Sales: cash stays representable through spend/earn pairs, history does not.
        var sales=new ConstructionAccounts().Book(ConstructionBooking.Spend(Half,AccountGenre.Others),1,new(T0),"s")
            .Earn(Half,2,new(T0),"s",AccountGenre.Others).Book(ConstructionBooking.Spend(Half,AccountGenre.RoadService),3,new(T0),"s");
        Assert.Throws<MoneyLimitException>(()=>sales.Earn(Half,4,new(T0),"s",AccountGenre.Others));
        Assert.Throws<MoneyLimitException>(()=>sales.EarnAndBook(1,ConstructionBooking.Spend(Half,AccountGenre.Others),4,new(T0),"s"));
        for(var day=0L;day<900;day+=17) _=nextYear.HistoryAt(new(april+day*Day));
        // A forged journal that only overflows when folded is rejected on restore.
        var e1=a.Transactions[0]; var increment=a.Settings.BankruptcyIncrement;
        var remainder=(Int128)e1.CashAfter-Half; var rescues=remainder<0 ? (-remainder+increment-1)/increment : 0;
        var forged=a.Capture() with {Transactions=[e1,e1 with {Sequence=2,WorldRevision=2,Operation="b",TopUps=(long)rescues,CashAfter=(long)(remainder+rescues*increment)}]};
        Assert.Throws<MoneyLimitException>(()=>ConstructionAccounts.Restore(forged));
    }

    // ---- Detached economy fixtures ----
    static CityStructure Structure(CityStructureDefinition d, long id, int x, bool owned) =>
        new(id,0,d.Reference,new(x,20,2),d.MinimumHeight,owned,new(123_456_789,20),[],[]);
    // 1 owned fixed (SELL), 2 unowned fixed, 3 unowned variable, 4 half. P8-17: the
    // stadium's host 5 is a real completed stadium installed with its economy
    // (StadiumTestHosts), no longer a placeholder fixed structure.
    internal static MixedWorld CityWorld()
    {
        var fixedDef=Profile.Structures.First(d=>d.Kind==CityStructureKind.Fixed && d.SizeX==1 && d.SizeY==1 && d.MinimumHeight==1 && !d.ComputerCannotBuild && d.Population!=null);
        var variable=Profile.Structures.First(d=>d.Kind==CityStructureKind.Variable && d.SizeX==1 && d.SizeY==1);
        var half=Profile.Structures.First(d=>d.Kind==CityStructureKind.Half);
        CityStructure[] structures=[Structure(fixedDef,1,20,true),Structure(fixedDef,2,22,false),Structure(variable,3,24,false),
            Structure(half,4,26,true) with {Halves=[new(half.Reference,HalfSide.Back,0)]}];
        var empty=CityGraph.Empty(Profile,new(80,32,64)).State;
        var state=empty with {Structures=structures.ToImmutableArray(),Producers=structures.Where(s=>Profile.Structure(s.Definition).Population!=null)
            .Select(s=>new CityProducer(s.Id,s.Definition,s.Height)).ToImmutableArray()};
        return CityStateTests.World(state);
    }
    static StockMarketTrend Trend => new(10,20,30,1.5,90);
    static ImmutableArray<StockMarketCandle> Log => Enumerable.Repeat(StockMarketCandle.Zero,StockMarketCompany.LogLength).ToImmutableArray();
    static StockMarketCompany Company => new("1001",1_000_000_000,500_000_000,5,5,5,5,5,Trend,10_000,7_000,100,1_234_567,10,12_345,12_000,
        new(12_000,12_500,11_900,12_345),Log,Log);
    // P8-14: a market lists exactly its world's stock content, in load order.
    static StockMarketProfile Content => RailwayProfiles.Bundled.StockMarket!;
    static StockMarketState Stocks => new(Trend,[0,10,20,30,40,50,60,70],[..Content.Businesses.Select(b=>new StockMarketBusiness(b.Id,10_000_000,Trend))],
        [..Content.Companies.Select(d=>Company with {Id=d.Id})],
        A(30,T0+5*60,EconomyHandlers.StockMajor,360),A(31,T0+2*60,EconomyHandlers.StockMinor,360),[]);
    static BankState Bank => new(
        [new(1,1_000_000,0.045+1/200.0,T0,T0+365*Day,0,false,A(10,T0+365*Day,EconomyHandlers.LoanDue(1)),A(11,T0+335*Day,EconomyHandlers.LoanWarning(1))),
         // Partially repaid (fixed interest share) after its warning ran.
         new(3,2_000_000,0.045+3/200.0,T0,T0+3*365*Day,1_234,false,A(12,T0+3*365*Day,EconomyHandlers.LoanDue(3)),null)],
        [new(2,500_000,1/400.0,1/400.0,T0,T0+365*Day,true,false,A(13,T0+365*Day,EconomyHandlers.DepositDue(2)))],
        3_049_999,500_000,4);
    static readonly long G = T0+2*Day+6*60; // 14:00 two days later.
    static StadiumState Stadium => new(5,null,"FreeTrain FC",40_000,30,31,1,1,0,10,10,
        [new(1,4,G,new(new(4,3),27_302,27_302/3),TimeoutCallback:A(40,G+28*Day,EconomyHandlers.GameTimeout(5,1)),
             ReturnEndCallback:A(41,G+180,EconomyHandlers.GameReturnEnd(5,1))),
         new(2,11,G+7*Day,null,PlayCallback:A(42,G+7*Day,EconomyHandlers.GamePlay(5,2))),
         new(3,16,G+14*Day,null,PlayCallback:A(43,G+14*Day,EconomyHandlers.GamePlay(5,3))),
         new(4,2,G+21*Day,null,PlayCallback:A(44,G+21*Day,EconomyHandlers.GamePlay(5,4))),
         new(5,9,G+28*Day,null,PlayCallback:A(45,G+28*Day,EconomyHandlers.GamePlay(5,5)))],
        [1],6,A(46,T0+30*Day,EconomyHandlers.StadiumDecay(5),30*Day),A(47,T0+370*Day,EconomyHandlers.StadiumNewYear(5)));
    static EconomyState Economy => new(new([new(2,T0-Day),new(3,T0-Day),new(4,T0)],[]),Bank,Stocks,[Stadium]);

    [Fact]
    public void Every_family_has_a_detached_capture_bound_to_P7_owners_by_stable_id()
    {
        var w=CityWorld();var before=new MixedConstructionState(w);
        var graph=new EconomyGraph(Economy);
        var after=StadiumTestHosts.ReplaceEconomy(before,graph,[],new(T0),"economy");
        Assert.Null(before.World.Economy);Assert.Same(graph,after.World.Economy);Assert.Same(graph.State,new EconomyGraph(graph.State).State);
        Assert.Equal(w.Revision+1,after.World.Revision);Assert.Equal(CityStructureKind.Stadium,Profile.Structure(after.World.City!.Structure(5).Definition).Kind);
        Assert.Equal(before.Accounts.Capture(),after.Accounts.Capture());
        w=after.World;
        Assert.Equal(new[]{
            "economy/bank/deposit/2/due","economy/bank/loan/1/due","economy/bank/loan/1/warning","economy/bank/loan/3/due",
            "economy/stadium/5/decay","economy/stadium/5/game/1/return-end","economy/stadium/5/game/1/timeout",
            "economy/stadium/5/game/2/play","economy/stadium/5/game/3/play","economy/stadium/5/game/4/play","economy/stadium/5/game/5/play",
            "economy/stadium/5/new-year","economy/stocks/major","economy/stocks/minor"},graph.Callbacks.Select(a=>a.HandlerId).Order(StringComparer.Ordinal));
        // Ownership toggles and quantities are re-validated against the carrying world.
        var owned=w.City!.State with {Structures=w.City.State.Structures.Select(s=>s.Id==2 ? s with {Revision=1,Owned=true} : s).ToImmutableArray()};
        var cityGraph=new CityGraph(Profile,owned);
        Assert.Throws<ArgumentException>(()=>after.World.Replace(after.World.Revision,w.Terrain,
            new(w.Spatial.NextEntityId,w.Spatial.Entities.Select(e=>e.Id==2 ? cityGraph.SpatialOwner(2) : e).ToImmutableArray()),w.Voxels,w.Slopes,city:cityGraph));
        // The same toggle is admitted together with the delisting successor.
        var delisted=new EconomyGraph(Economy with {Subsidiaries=new([new(3,T0-Day),new(4,T0)],[])});
        var next=after.World.Replace(after.World.Revision,w.Terrain,new(w.Spatial.NextEntityId,
            w.Spatial.Entities.Select(e=>e.Id==2 ? cityGraph.SpatialOwner(2) : e).ToImmutableArray()),w.Voxels,w.Slopes,city:cityGraph,economy:delisted);
        Assert.Same(delisted,next.Economy);
        // A successor that does not mention the economy carries it forward unchanged.
        var carried=next.Replace(next.Revision,next.Terrain,next.Spatial.Capture(),next.Voxels,next.Slopes,next.SpeedLimits);
        Assert.Same(delisted,carried.Economy);
        // Half owners record subsidiary ownership separately and stay protected.
        var halfOwned=new EconomyGraph(Economy with {Subsidiaries=new([new(2,T0)],[4])});
        Assert.True(StadiumTestHosts.ReplaceEconomy(before,halfOwned,[],new(T0),"economy").World.Spatial.Entities.Single(e=>e.Id==4).Owned);
    }

    public static TheoryData<string> WorldRejections => new() {"owned fixed listed","non-half owned","unknown","stadium host unknown",
        "stadium host listed","stadium host unowned","stadium host fixed","overflowing booking","stock company missing","stock company order","stock business unknown"};
    [Theory]
    [MemberData(nameof(WorldRejections))]
    public void World_reference_or_booking_rejection_preserves_the_prior_world_and_accounts(string change)
    {
        var w=CityWorld();var accounts=new ConstructionAccounts();
        var before=new MixedConstructionState(w,accounts);var saved=accounts.Capture();
        var e=Economy with {Stadiums=[]};AccountCall[] calls=[];
        switch(change)
        {
            case "owned fixed listed": e=e with {Subsidiaries=new([new(1,T0)],[])};break;
            case "non-half owned": e=e with {Subsidiaries=new([],[3])};break;
            case "unknown": e=e with {Subsidiaries=new([new(99,T0)],[])};break;
            case "stadium host unknown": e=e with {Stadiums=[Rehost(Stadium,99)]};break;
            case "stadium host listed": e=e with {Stadiums=[Rehost(Stadium,2)]};break;
            case "stadium host unowned": e=e with {Subsidiaries=SubsidiaryMarketState.Empty,Stadiums=[Rehost(Stadium,3)]};break;
            // P8-17: an owned completed fixed company is not a stadium host either.
            case "stadium host fixed": e=e with {Subsidiaries=SubsidiaryMarketState.Empty,Stadiums=[Rehost(Stadium,1)]};break;
            // P8-14: the market must list exactly the world's stock content in load order.
            case "stock company missing": e=e with {Stocks=e.Stocks! with {Companies=e.Stocks.Companies.RemoveAt(5)}};break;
            case "stock company order": e=e with {Stocks=e.Stocks! with {Companies=e.Stocks.Companies.Reverse().ToImmutableArray()}};break;
            case "stock business unknown": e=e with {Stocks=e.Stocks! with {Businesses=e.Stocks.Businesses.SetItem(2,e.Stocks.Businesses[2] with {Id="X"})}};break;
            case "overflowing booking": calls=[AccountCall.Spend(Half,AccountGenre.SoccerTeam),AccountCall.Revenue(1,AccountGenre.Others),
                AccountCall.Spend(Half,AccountGenre.SoccerTeam)];break;
        }
        var graph=new EconomyGraph(e);
        Assert.ThrowsAny<Exception>(()=>before.ReplaceEconomy(w.Revision,graph,calls,new(T0),"economy"));
        Assert.Null(before.World.Economy);Assert.Same(w,before.World);Assert.Same(accounts,before.Accounts);
        Assert.Equal(saved,before.Accounts.Capture());Assert.Equal(w.Revision,before.World.Revision);
        if(change=="overflowing booking") Assert.Throws<MoneyLimitException>(()=>before.ReplaceEconomy(w.Revision,graph,calls,new(T0),"economy"));
        else Assert.Throws<ArgumentException>(()=>before.ReplaceEconomy(w.Revision,graph,calls,new(T0),"economy"));
    }
    // Moves a stadium and every callback it owns to another host id.
    static StadiumState Rehost(StadiumState s, long owner) => s with {OwnerId=owner,
        Games=s.Games.Select(g=>g with {PlayCallback=Rename(g.PlayCallback,owner),TimeoutCallback=Rename(g.TimeoutCallback,owner),
            ReturnStartCallback=Rename(g.ReturnStartCallback,owner),ReturnEndCallback=Rename(g.ReturnEndCallback,owner)}).ToImmutableArray(),
        DecayCallback=Rename(s.DecayCallback,owner),NewYearCallback=Rename(s.NewYearCallback,owner)};
    static ScheduledAction? Rename(ScheduledAction? a, long owner) =>
        a is null ? null : a with {HandlerId=a.HandlerId.Replace("economy/stadium/5/","economy/stadium/"+owner+"/",StringComparison.Ordinal)};

    public static TheoryData<string> IntrinsicRejections => new() {
        "listing order","listing duplicate","listing minute","owned halves order","listed and owned half",
        "asset id reused","asset id unallocated","loan order","principal","rate","term","fixed interest","missing due","due minute",
        "due handler","due interval","one-shot registration","closed loan","closed deposit","warning minute","minimum rate",
        "event slots","event day","trend steps","trend target","trend velocity","company counts","money without shares","dividend",
        "log length","candle","company id","business duplicate","missing major","major phase","minor interval",
        "level","record","population","name","opponent","stale fixture","past unplayed","past order",
        "scheduled without play","play minute","played with play","timeout membership","timeout minute","return start without end",
        "returning audience","unreferenced game","score","audience","game id","game order","missing decay","decay interval",
        "new-year interval","stadium order","duplicate order","too many games"};
    [Theory]
    [MemberData(nameof(IntrinsicRejections))]
    public void Strict_validation_rejects_each_malformed_family_member(string change)
    {
        var e=Economy;var b=e.Bank;var k=e.Stocks!;var c=k.Companies[0];var s=Stadium;var g=s.Games;
        StockMarketState Co(StockMarketCompany x) => k with {Companies=k.Companies.SetItem(0,x)};
        StadiumState Gm(int i, StadiumGame x) => s with {Games=g.SetItem(i,x)};
        e=change switch {
            "listing order" => e with {Subsidiaries=new([new(3,T0),new(2,T0)],[])},
            "listing duplicate" => e with {Subsidiaries=new([new(2,T0),new(2,T0+1)],[])},
            "listing minute" => e with {Subsidiaries=new([new(2,-1)],[])},
            "owned halves order" => e with {Subsidiaries=new([],[7,4])},
            "listed and owned half" => e with {Subsidiaries=new([new(4,T0)],[4])},
            "asset id reused" => e with {Bank=b with {Deposits=[b.Deposits[0] with {Id=1}]}},
            "asset id unallocated" => e with {Bank=b with {NextAssetId=3}},
            "loan order" => e with {Bank=b with {Loans=b.Loans.Reverse().ToImmutableArray()}},
            "principal" => e with {Bank=b with {Loans=b.Loans.SetItem(0,b.Loans[0] with {Principal=0})}},
            "rate" => e with {Bank=b with {Loans=b.Loans.SetItem(0,b.Loans[0] with {Rate=double.NaN})}},
            "term" => e with {Bank=b with {Deposits=[b.Deposits[0] with {StartMinute=b.Deposits[0].DueMinute}]}},
            "fixed interest" => e with {Bank=b with {Loans=b.Loans.SetItem(1,b.Loans[1] with {FixedInterest=-1})}},
            "missing due" => e with {Bank=b with {Deposits=[b.Deposits[0] with {DueCallback=null}]}},
            "due minute" => e with {Bank=b with {Loans=b.Loans.SetItem(0,b.Loans[0] with {DueCallback=b.Loans[0].DueCallback! with {DueMinute=T0+366*Day}})}},
            "due handler" => e with {Bank=b with {Loans=b.Loans.SetItem(0,b.Loans[0] with {DueCallback=b.Loans[0].DueCallback! with {HandlerId=EconomyHandlers.DepositDue(1)}})}},
            "due interval" => e with {Bank=b with {Deposits=[b.Deposits[0] with {DueCallback=b.Deposits[0].DueCallback! with {Interval=365*Day}}]}},
            "one-shot registration" => e with {Bank=b with {Deposits=[b.Deposits[0] with {DueCallback=b.Deposits[0].DueCallback! with {Order=99}}]}},
            "closed loan" => e with {Bank=b with {Loans=b.Loans.SetItem(0,b.Loans[0] with {Closed=true})}},
            "closed deposit" => e with {Bank=b with {Deposits=[b.Deposits[0] with {Closed=true}]}},
            "warning minute" => e with {Bank=b with {Loans=b.Loans.SetItem(0,b.Loans[0] with {WarningCallback=b.Loans[0].WarningCallback! with {DueMinute=T0+336*Day}})}},
            "minimum rate" => e with {Bank=b with {Deposits=[b.Deposits[0] with {MinimumRate=-0.01}]}},
            "event slots" => e with {Stocks=k with {NextEventDays=k.NextEventDays.RemoveAt(7)}},
            "event day" => e with {Stocks=k with {NextEventDays=k.NextEventDays.SetItem(3,-1)}},
            "trend steps" => e with {Stocks=k with {BusinessTrend=Trend with {Steps=0}}},
            "trend target" => e with {Stocks=Co(c with {Trend=Trend with {Target=80_001}})},
            "trend velocity" => e with {Stocks=k with {Businesses=k.Businesses.SetItem(0,k.Businesses[0] with {Trend=Trend with {Velocity=double.PositiveInfinity}})}},
            "company counts" => e with {Stocks=Co(c with {InMarket=9_901})},
            "money without shares" => e with {Stocks=Co(c with {Owned=0})},
            "dividend" => e with {Stocks=Co(c with {Dividend=double.NaN})},
            "log length" => e with {Stocks=Co(c with {Daily=c.Daily.RemoveAt(0)})},
            "candle" => e with {Stocks=Co(c with {Monthly=c.Monthly.SetItem(2,new(5,10,6,7))})},
            "company id" => e with {Stocks=Co(c with {Id=""})},
            "business duplicate" => e with {Stocks=k with {Businesses=k.Businesses.SetItem(1,k.Businesses[0])}},
            "missing major" => e with {Stocks=k with {MajorCallback=null}},
            "major phase" => e with {Stocks=k with {MajorCallback=k.MajorCallback! with {DueMinute=T0+4*60}}},
            "minor interval" => e with {Stocks=k with {MinorCallback=k.MinorCallback! with {Interval=180}}},
            "level" => e with {Stadiums=[s with {Strength=101}]},
            "record" => e with {Stadiums=[s with {Wins=1,Draws=1}]},
            "population" => e with {Stadiums=[s with {Entering=-1}]},
            "name" => e with {Stadiums=[s with {StadiumName="A\nB"}]},
            "opponent" => e with {Stadiums=[Gm(1,g[1] with {Opponent=18})]},
            // ECON-D034: a played game is never kept as a fixture, so once it
            // leaves the record list with no pending callback it must be gone.
            "stale fixture" => e with {Stadiums=[Gm(1,g[1] with {Result=new(new(1,2),25_142,10),PlayCallback=null})]},
            "past unplayed" => e with {Stadiums=[s with {Past=[1,2]}]},
            "past order" => e with {Stadiums=[s with {Games=g.SetItem(0,g[0] with {DateMinute=G+60*Day,
                TimeoutCallback=g[0].TimeoutCallback! with {DueMinute=G+88*Day},ReturnEndCallback=g[0].ReturnEndCallback! with {DueMinute=G+60*Day+180}})
                .Add(new(6,1,G-7*Day,new(new(0,0),20_000,10),TimeoutCallback:A(50,G+21*Day,EconomyHandlers.GameTimeout(5,6)))),Past=[1,6],NextGameId=7}]},
            "scheduled without play" => e with {Stadiums=[Gm(1,g[1] with {PlayCallback=null})]},
            "play minute" => e with {Stadiums=[Gm(1,g[1] with {PlayCallback=g[1].PlayCallback! with {DueMinute=G+8*Day}})]},
            "played with play" => e with {Stadiums=[Gm(0,g[0] with {PlayCallback=A(60,G,EconomyHandlers.GamePlay(5,1))})]},
            "timeout membership" => e with {Stadiums=[s with {Past=[]}]},
            "timeout minute" => e with {Stadiums=[Gm(0,g[0] with {TimeoutCallback=g[0].TimeoutCallback! with {DueMinute=G+27*Day}})]},
            "return start without end" => e with {Stadiums=[Gm(0,g[0] with {ReturnStartCallback=A(61,G+60,EconomyHandlers.GameReturnStart(5,1)),ReturnEndCallback=null})]},
            "returning audience" => e with {Stadiums=[Gm(0,g[0] with {Result=g[0].Result! with {ReturningAudience=10}})]},
            "unreferenced game" => e with {Stadiums=[s with {Games=g.Add(new(6,1,G-7*Day,new(new(1,1),20_000,10))),NextGameId=7}]},
            "score" => e with {Stadiums=[Gm(0,g[0] with {Result=g[0].Result! with {Score=new(6,0)}})]},
            "audience" => e with {Stadiums=[Gm(0,g[0] with {Result=new(new(4,3),40_001,40_001/3)})]},
            "game id" => e with {Stadiums=[s with {NextGameId=5}]},
            "game order" => e with {Stadiums=[s with {Games=g.Reverse().ToImmutableArray()}]},
            "missing decay" => e with {Stadiums=[s with {DecayCallback=null}]},
            "decay interval" => e with {Stadiums=[s with {DecayCallback=s.DecayCallback! with {Interval=28*Day}}]},
            "new-year interval" => e with {Stadiums=[s with {NewYearCallback=s.NewYearCallback! with {Interval=365*Day}}]},
            "stadium order" => e with {Stadiums=[Rehost(s,7),s]},
            "duplicate order" => e with {Stadiums=[s with {DecayCallback=s.DecayCallback! with {Registration=10,Order=10}}]},
            "too many games" => e with {Stadiums=[s with {Games=g.AddRange(Enumerable.Range(6,60).Select(i=>new StadiumGame(i,0,G+i*Day,null,
                PlayCallback:A(100+i,G+i*Day,EconomyHandlers.GamePlay(5,i))))),NextGameId=66}]},
            _ => throw new ArgumentException(change)};
        Assert.Throws<ArgumentException>(()=>new EconomyGraph(e));
    }

    [Fact]
    public void Settled_bank_questions_reject_closed_instruments_and_stadium_fixtures_follow_ECON_D034()
    {
        // ECON-D034 (was ECON-Q003): fixtures are exactly the unplayed games in
        // scheduling (id) order. Playing game 3 before game 2, as a December-built
        // stadium does after the +91-day gap, removes game 3 itself, not the first fixture.
        var s=Stadium;var g=s.Games;
        Assert.Equal([2L,3,4,5],s.Future.Select(f=>f.Id));
        var played=g[2] with {Result=new(new(1,2),25_142,10),PlayCallback=null,TimeoutCallback=A(70,g[2].DateMinute+28*Day,EconomyHandlers.GameTimeout(5,3)),
            ReturnEndCallback=A(71,g[2].DateMinute+180,EconomyHandlers.GameReturnEnd(5,3))};
        var after=s with {Games=g.SetItem(2,played with {Result=played.Result! with {ReturningAudience=25_142/3}}),Past=[1,3]};
        Assert.Equal([2L,4,5],new EconomyGraph(Economy with {Stadiums=[after]}).State.Stadiums[0].Future.Select(f=>f.Id));
        // Scheduling order, not date order: a later id may fall due earlier.
        var gap=s with {Games=g.SetItem(4,g[4] with {DateMinute=G+3*Day,PlayCallback=g[4].PlayCallback! with {DueMinute=G+3*Day}})};
        Assert.Equal([2L,3,4,5],new EconomyGraph(Economy with {Stadiums=[gap]}).State.Stadiums[0].Future.Select(f=>f.Id));
        // ECON-D036 (was ECON-Q002): a closed instrument leaves with its due callback.
        var b=Bank;
        Assert.Throws<ArgumentException>(()=>new EconomyGraph(Economy with {Bank=b with {Deposits=[b.Deposits[0] with {Closed=true}]}}));
        // ECON-D035 (was ECON-Q001) ends the double subtraction on a closing repayment,
        // but partial repayments still decrement the running total (ECON-D011), which
        // can go negative, so it stays unconstrained state.
        Assert.NotNull(new EconomyGraph(Economy with {Bank=b with {TotalDebt=-619_462}}));
        Assert.NotNull(new EconomyGraph(EconomyState.Empty));
        using var doc=Fixtures();
        Assert.Equal(doc.RootElement.GetProperty("stadiumOpponents").EnumerateArray()
                .Select(o=>(o.GetProperty("strength").GetInt32(),o.GetProperty("popularity").GetInt32())),
            StadiumOpponents.All.Select(o=>(o.Strength,o.Popularity)));
    }

    // The P8-03 live-session/codec refusal was lifted by P8-05; queue membership,
    // codecs and authority are covered by EconomyPersistenceTests.
    [Fact]
    public void Subsidiary_and_stadium_references_need_their_owners_on_a_railway_world()
    {
        var s=Mixed();
        Assert.Throws<ArgumentException>(()=>s.Construction.ReplaceEconomy(s.World.Revision,new EconomyGraph(EconomyState.Empty with {Subsidiaries=new([new(9,T0)],[])}),
            [],s.Clock.Time,"economy"));
        Assert.Throws<ArgumentException>(()=>s.Construction.ReplaceEconomy(s.World.Revision,new EconomyGraph(EconomyState.Empty with {Stadiums=[Stadium]}),
            [],s.Clock.Time,"economy"));
    }

    [Fact]
    public void Owner_teardown_follows_removal_unless_a_stale_economy_is_named()
    {
        // P8-04 owns teardown: a removal that omits the economy delists in the
        // same successor; naming an economy that still references the owner is
        // rejected whole (EconomySchedulerTests cover callback cancellation).
        var w=CityWorld();
        var with=StadiumTestHosts.ReplaceEconomy(new MixedConstructionState(w),new(Economy),[],new(T0),"economy").World;
        var city=new CityGraph(Profile,with.City!.State with {Structures=with.City.State.Structures.Where(s=>s.Id!=2).ToImmutableArray(),
            Producers=with.City.State.Producers.Where(p=>p.OwnerId!=2).ToImmutableArray()});
        var spatial=new SpatialState(with.Spatial.NextEntityId,with.Spatial.Entities.Where(e=>e.Id!=2).ToImmutableArray());
        var torn=with.Replace(with.Revision,with.Terrain,spatial,with.Voxels,with.Slopes,city:city).Economy!;
        Assert.Equal([3L,4],torn.State.Subsidiaries.Listed.Select(l=>l.StructureId));
        Assert.Equal(with.Economy!.State.Stadiums.AsEnumerable(),torn.State.Stadiums.AsEnumerable(),ReferenceEqualityComparer.Instance);Assert.Equal(with.Economy.Callbacks.AsEnumerable(),torn.Callbacks.AsEnumerable());
        Assert.Throws<ArgumentException>(()=>with.Replace(with.Revision,with.Terrain,spatial,with.Voxels,with.Slopes,city:city,economy:with.Economy));
        var delisted=new EconomyGraph(Economy with {Subsidiaries=new([new(3,T0-Day),new(4,T0)],[])});
        Assert.Same(delisted,with.Replace(with.Revision,with.Terrain,spatial,with.Voxels,with.Slopes,city:city,economy:delisted).Economy);
    }
}
