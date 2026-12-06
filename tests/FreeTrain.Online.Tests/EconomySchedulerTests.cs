using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-04: economy scheduler, booking and random contracts on the detached minute,
// checked against the P8-02 timing, draw and receipt fixtures.
public class EconomySchedulerTests
{
    const long Day = GameTime.Day, Hour = GameTime.Hour;
    const long T0 = GameTime.StartMinute;
    const string Team = "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}";
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument d, string group) => d.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();
    static JsonElement Case(JsonDocument d, string group, string id) => Cases(d,group).Single(c => c.GetProperty("id").GetString()==id);

    static readonly int[] MonthDays = [31,28,31,30,31,30,31,31,30,31,30,31];
    // "Y2-01-05 10:00" on the fixed 365-day calendar.
    static long At(string s)
    {
        var year=int.Parse(s[1..s.IndexOf('-')]);var month=int.Parse(s.Substring(s.IndexOf('-')+1,2));var day=int.Parse(s.Substring(s.IndexOf('-')+4,2));
        var hour=int.Parse(s.Substring(s.IndexOf(' ')+1,2));var minute=int.Parse(s.Substring(s.IndexOf(':')+1,2));
        return (year-1)*GameTime.Year+(MonthDays.Take(month-1).Sum()+day-1)*Day+hour*Hour+minute;
    }
    static string Text(long minute)
    {
        var t=new GameTime(minute);
        return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}";
    }

    // Scripted draws: the first 21 samples of a subtractive stream equal its
    // first 21 table slots while the slots 21 ahead are zero.
    static int Raw(JsonElement draw)
    {
        var bound=draw.GetProperty("bound");var value=draw.GetProperty("value").GetDouble();
        return bound.ValueKind==JsonValueKind.Number ? (int)((value+0.5)/bound.GetInt32()*int.MaxValue) : (int)Math.Ceiling(value*int.MaxValue); // NextDouble never falls below the fixture value
    }
    static RandomStreamsState Script(RandomStreamsState r, string stream, IEnumerable<int> raws)
    {
        var values=new int[55];var i=0;
        foreach(var v in raws.Take(21)) values[i++]=v;
        if(i==0) values[54]=1; // any non-zero table; no draw is expected
        return r with {Streams=r.Streams.Select(s=>s.Id==stream ? s with {State=new(0,values.ToImmutableArray())} : s).ToImmutableArray()};
    }
    static RandomStreamsState Script(RandomStreamsState r, string stream, IEnumerable<JsonElement> draws) => Script(r,stream,draws.Select(Raw));
    static int Consumed(RandomStreamsState r, string stream) => r.Streams.Single(s=>s.Id==stream).State.Index;
    static Clock Live(ClockState s) => Clock.Restore(s,null,h=>EconomyHandlers.IsEconomy(h) || h.StartsWith("city/",StringComparison.Ordinal) ? ()=>{} : null);
    static EconomyCandidate At(EconomyCandidate c, long minute) => new(c.Construction,c.Clock with {AbsoluteMinute=minute},c.Random);
    static long NextDue(EconomyCandidate c) => c.Clock.Pending.Min(a=>a.DueMinute);
    static (string Kind,string Genre,long Amount) Receipt(JsonElement r) =>
        (r.GetProperty("kind").GetString()!,r.GetProperty("genre").GetString()!,r.GetProperty("amount").GetInt64());
    static (string,string,long) Receipt(AccountTransaction t) =>
        (t.Revenue>0 ? "earn" : "spend",t.Genre.SourceId(),Math.Max(t.Revenue,t.Expenditure));

    static MixedConstructionState CityState() => new(EconomyStateTests.CityWorld());
    static EconomyCandidate WithEconomy(MixedConstructionState c, EconomyState economy, ClockState clock, RandomStreamsState random,
        IEnumerable<AccountCall>? calls = null, string operation = "economy") =>
        new(StadiumTestHosts.ReplaceEconomy(c,new EconomyGraph(economy),calls ?? [],new(clock.AbsoluteMinute),operation),clock,random);
    // Opens a stadium on host 5 (or another) exactly as its constructor would; the
    // completed stadium structure and its listener come with it (StadiumTestHosts).
    static EconomyCandidate OpenStadium(long builtAt, IEnumerable<int> draws, MixedConstructionState? state = null, long host = 5, EconomyState? economy = null)
    {
        state ??= CityState();
        var clock=Live(new(builtAt,0,[]));
        var random=RandomStreams.Restore(Script(new RandomStreams(7).Capture(),"stadium",draws));
        var (stadium,receipts)=StadiumSeason.Open(host,40_000,330_000_000,clock,random["stadium"]);
        var e=economy ?? EconomyState.Empty;
        return WithEconomy(state,e with {Stadiums=e.Stadiums.Add(stadium).OrderBy(s=>s.OwnerId).ToImmutableArray()},clock.Capture(),random.Capture(),
            receipts,EconomyOperations.StadiumCompletion);
    }

    [Fact]
    public void RandomEx_draws_two_samples_left_first_and_omits_the_nonterminating_Next2DExt()
    {
        var a=new RandomStreams(11)["stock-economy"];var b=GameRandom.Restore(a.Capture());
        for(var h=0;h<40;h++)
        {
            var expected=b.Next(h+1)-b.Next(h+1);
            Assert.Equal(expected,a.Next2D(h));
            Assert.InRange(expected,-h,h);
        }
        Assert.Equal(b.Capture().Index,a.Capture().Index);Assert.Equal(b.Capture().Values.AsEnumerable(),a.Capture().Values.AsEnumerable());
        // Next2D(0) consumes two samples and returns 0.
        var before=a.Capture().Index;Assert.Equal(0,a.Next2D(0));Assert.Equal((before+2)%55,a.Capture().Index);
        var c=GameRandom.Restore(a.Capture());
        Assert.Equal(c.Next2D(100)*7.5/100,a.NextDouble2D(7.5,100));
        Assert.Throws<OverflowException>(()=>a.Next2D(int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(()=>a.Next2D(-2));
        // ECON-D022: no caller, nontermination at 0; not ported.
        Assert.Null(typeof(RandomEx).GetMethod("Next2DExt"));
    }

    [Fact]
    public void Handler_ids_parse_only_in_canonical_form()
    {
        string[] ids=[EconomyHandlers.StockMajor,EconomyHandlers.StockMinor,EconomyHandlers.LoanDue(3),EconomyHandlers.LoanWarning(3),
            EconomyHandlers.DepositDue(4),EconomyHandlers.StadiumDecay(5),EconomyHandlers.StadiumNewYear(5),EconomyHandlers.GamePlay(5,6),
            EconomyHandlers.GameTimeout(5,6),EconomyHandlers.GameReturnStart(5,6),EconomyHandlers.GameReturnEnd(5,6)];
        foreach(var id in ids){var k=EconomyHandlers.Parse(id);Assert.NotEqual(EconomyHandlerKind.Unknown,k.Kind);Assert.Equal(id,k.Handler);Assert.True(EconomyHandlers.IsEconomy(id));}
        foreach(var id in new[]{"economy/bank/loan/03/due","economy/bank/loan/+3/due","economy/bank/loan/-3/due","economy/stadium/5/game/6",
            "economy/stadium/5/decay/","economy/stocks/major/","Economy/stocks/major","economy/bank/loan/99999999999999999999/due",""})
            Assert.Equal(EconomyHandlerKind.Unknown,EconomyHandlers.Parse(id).Kind);
        Assert.False(EconomyHandlers.IsEconomy(CityHandlers.Heat));
    }

    // ---- Receipts and bankruptcy loops ----
    [Fact]
    public void Ledger_fixtures_book_one_entry_per_source_call_with_its_own_rescues()
    {
        using var doc=Fixtures();var n=0;
        foreach(var row in Cases(doc,"ledger"))
        {
            var input=row.GetProperty("input");var expected=row.GetProperty("expected");
            var accounts=new ConstructionAccounts(input.GetProperty("initialCash").GetInt64(),new(input.GetProperty("increment").GetInt64()));
            var calls=input.GetProperty("calls").EnumerateArray().Select(c=>c.GetProperty("kind").GetString()=="spend"
                ? AccountCall.Spend(c.GetProperty("amount").GetInt64(),AccountGenres.FromSourceId(c.GetProperty("genre").GetString()!))
                : AccountCall.Revenue(c.GetProperty("amount").GetInt64(),AccountGenres.FromSourceId(c.GetProperty("genre").GetString()!))).ToArray();
            var after=accounts.Post(calls,1,new(T0),"ledger");
            var steps=expected.GetProperty("steps").EnumerateArray().Select(s=>(s.GetProperty("cash").GetInt64(),s.GetProperty("rescues").GetInt64())).ToArray();
            Assert.Equal(steps,after.Transactions.Select(t=>(t.CashAfter,t.TopUps)).ToArray());
            Assert.Equal(expected.GetProperty("topUps").GetInt64(),after.TopUps*input.GetProperty("increment").GetInt64());
            var history=after.HistoryAt(new(T0));
            foreach(var total in expected.GetProperty("totals").EnumerateObject())
            {
                var h=history[AccountGenres.FromSourceId(total.Name)];
                Assert.Equal((total.Value.GetProperty("sales").GetInt64(),total.Value.GetProperty("expenditures").GetInt64()),(h.Sales.Day,h.Expenditures.Day));
            }
            // ECON-D006: one notification per rescuing booking (presentation at P8-08).
            Assert.Equal(expected.GetProperty("portNotifications").EnumerateArray().Select(p=>(p.GetProperty("call").GetInt32(),p.GetProperty("rescues").GetInt64())),
                after.Transactions.Select((t,i)=>(i,t.TopUps)).Where(p=>p.TopUps>0));
            n++;
        }
        Assert.Equal(7,n);
        // Named source receipts keep genre and call order.
        Assert.Equal([AccountCall.Spend(40_000_000,AccountGenre.SoccerTeam),AccountCall.Revenue(54_604_000,AccountGenre.SoccerTeam)],EconomyReceipts.StadiumGame(40_000,27_302).AsEnumerable());
        Assert.Equal([AccountCall.Revenue(5,AccountGenre.Others)],EconomyReceipts.LoanOpened(5).AsEnumerable());
        Assert.Equal([AccountCall.Spend(5,AccountGenre.Subsidiaries)],EconomyReceipts.SubsidiaryBought(5).AsEnumerable());
        Assert.Throws<OverflowException>(()=>EconomyReceipts.StadiumGame(int.MaxValue,0));
    }

    // ---- Stadium timing, draws and receipts ----
    [Fact]
    public void All_92_stadium_schedules_reproduce_fixture_times_draws_and_the_completion_receipt()
    {
        using var doc=Fixtures();var n=0;
        foreach(var row in Cases(doc,"stadiumSchedule"))
        {
            var expected=row.GetProperty("expected");var draws=expected.GetProperty("random").EnumerateArray().ToArray();
            Assert.All(draws,d=>Assert.Equal("stadium",d.GetProperty("stream").GetString()!));
            var builtAt=At(row.GetProperty("input").GetProperty("builtAt").GetString()!);
            var clock=Live(new(builtAt,0,[]));
            var random=RandomStreams.Restore(Script(new RandomStreams(7).Capture(),"stadium",draws));
            var (s,receipts)=StadiumSeason.Open(9,40_000,330_000_000,clock,random["stadium"]);
            Assert.Equal(draws.Length,random.Capture().Streams.Single(x=>x.Id=="stadium").State.Index);
            Assert.Equal([Receipt(expected.GetProperty("booking"))],receipts.Select(r=>(r.Earn?"earn":"spend",r.Genre.SourceId(),r.Amount)));
            Assert.Equal(expected.GetProperty("decayAt").GetString()!,Text(s.DecayCallback!.DueMinute));
            Assert.Equal(StadiumState.DecayInterval,s.DecayCallback.Interval);
            Assert.Equal(expected.GetProperty("newYearAt").GetString()!,Text(s.NewYearCallback!.DueMinute));
            var games=expected.GetProperty("games").EnumerateArray().ToArray();
            Assert.Equal(games.Select(g=>(g.GetProperty("at").GetString()!,g.GetProperty("dow").GetInt32(),g.GetProperty("night").GetBoolean(),g.GetProperty("opponent").GetInt32())),
                s.Games.Select(g=>(Text(g.DateMinute),new GameTime(g.DateMinute).DayOfWeek,new GameTime(g.DateMinute).HourOfDay==19,g.Opponent)));
            // Source registration order: decay, new year, then each fixture.
            Assert.Equal(new[]{s.DecayCallback.Registration,s.NewYearCallback.Registration}.Concat(s.Games.Select(g=>g.PlayCallback!.Registration)),
                Enumerable.Range(0,6).Select(i=>(long)i));
            Assert.NotNull(new EconomyGraph(EconomyState.Empty with {Stadiums=[s]}));
            n++;
        }
        Assert.Equal(92,n);
    }

    [Fact]
    public void All_23_game_days_reproduce_attendance_scores_receipts_follow_ups_and_population_phases()
    {
        using var doc=Fixtures();var n=0;
        foreach(var row in Cases(doc,"stadiumGames"))
        {
            var input=row.GetProperty("input");var expected=row.GetProperty("expected");var st=input.GetProperty("stadium");
            var draws=expected.GetProperty("random").EnumerateArray().ToArray();
            var at=At(input.GetProperty("at").GetString()!);int I(string k)=>st.GetProperty(k).GetInt32();
            var handler=EconomyHandlers.GamePlay(5,1);
            var game=new StadiumGame(1,input.GetProperty("opponent").GetInt32(),at,null,PlayCallback:new(0,0,at,handler,0));
            var s=new StadiumState(5,null,null,I("capacity"),I("strength"),I("popularity"),I("matches"),I("wins"),I("draws"),10,10,[game],[],2,null,null);
            var clock=Live(new(at,1,[])); // the executing entry has left the queue
            var random=RandomStreams.Restore(Script(new RandomStreams(7).Capture(),"stadium",draws));
            var (after,receipts)=StadiumSeason.PlayGame(s,1,handler,clock,random["stadium"]);
            Assert.Equal(draws.Length,random.Capture().Streams.Single(x=>x.Id=="stadium").State.Index);
            var played=after.Games.Single(g=>g.Id==1);var r=played.Result!;
            Assert.Equal(expected.GetProperty("audience").GetInt32(),r.Audience);
            Assert.Equal(expected.GetProperty("entering").GetInt32(),after.Entering);
            Assert.Equal(expected.GetProperty("score").GetString()!,$"{r.Score.Home}-{r.Score.Away}");
            var result=r.Score.Home==r.Score.Away?"draw":r.Score.Home>r.Score.Away?"win":"loss";
            Assert.Equal(expected.GetProperty("result").GetString()!,result);
            Assert.Equal(expected.GetProperty("popularity").GetInt32(),after.Popularity);
            var record=expected.GetProperty("record");
            Assert.Equal((record.GetProperty("matches").GetInt32(),record.GetProperty("wins").GetInt32(),record.GetProperty("draws").GetInt32()),(after.Matches,after.Wins,after.Draws));
            Assert.Equal(expected.GetProperty("receipts").EnumerateArray().Select(Receipt),receipts.Select(x=>(x.Earn?"earn":"spend",x.Genre.SourceId(),x.Amount)));
            var follow=after.Games.Single(g=>g.Id==2);var next=expected.GetProperty("nextGame");
            Assert.Equal((next.GetProperty("at").GetString()!,next.GetProperty("opponent").GetInt32()),(Text(follow.DateMinute),follow.Opponent));
            Assert.Equal(expected.GetProperty("timeoutAt").GetString()!,Text(played.TimeoutCallback!.DueMinute));
            Assert.Equal([1L],after.Past.AsEnumerable());Assert.Equal([2L],after.Future.Select(g=>g.Id));
            // Source registration order inside onGameDate: follow-up, timeout, +1 h, +3 h.
            Assert.Equal([1L,2,3,4],new[]{follow.PlayCallback!,played.TimeoutCallback,played.ReturnStartCallback!,played.ReturnEndCallback!}.Select(a=>a.Registration));
            var phases=expected.GetProperty("population").EnumerateArray().ToArray();
            Assert.Equal((phases[0].GetProperty("at").GetString()!,phases[0].GetProperty("enters").GetInt32()),(Text(at),after.Entering));
            var startAt=played.ReturnStartCallback!.DueMinute;var endAt=played.ReturnEndCallback!.DueMinute;
            var a1=StadiumSeason.ReturnStart(after,1,played.ReturnStartCallback.HandlerId);
            Assert.Equal((phases[1].GetProperty("at").GetString()!,phases[1].GetProperty("populs").GetInt32(),phases[1].GetProperty("enters").GetInt32()),(Text(startAt),a1.Base,a1.Entering));
            var a2=StadiumSeason.ReturnEnd(a1,1,played.ReturnEndCallback.HandlerId);
            Assert.Equal((phases[2].GetProperty("at").GetString()!,phases[2].GetProperty("populs").GetInt32(),phases[2].GetProperty("enters").GetInt32()),(Text(endAt),a2.Base,a2.Entering));
            n++;
        }
        Assert.Equal(23,n);
    }

    [Fact]
    public void Stadium_upkeep_keeps_source_clamps_charges_and_resets_without_draws()
    {
        using var doc=Fixtures();
        var s=new StadiumState(5,null,null,40_000,30,30,0,0,0,10,10,[],[],1,null,null);
        foreach(var row in Cases(doc,"stadiumUpkeep"))
        {
            var input=row.GetProperty("input");var expected=row.GetProperty("expected");var kind=input.GetProperty("kind").GetString()!;
            int I(string k)=>input.GetProperty("state").GetProperty(k).GetInt32();
            switch(kind)
            {
                case "decay":
                {
                    var decay=new ScheduledAction(0,0,T0+30*Day,EconomyHandlers.StadiumDecay(5),30*Day);
                    var clock=Live(new(T0+30*Day,1,[]));
                    var after=StadiumSeason.Decay(s with {Strength=I("strength"),Popularity=I("popularity"),DecayCallback=decay},decay.HandlerId,clock);
                    Assert.Equal((expected.GetProperty("strength").GetInt32(),expected.GetProperty("popularity").GetInt32()),(after.Strength,after.Popularity));
                    Assert.Equal(decay with {DueMinute=T0+60*Day,Order=1},after.DecayCallback);
                    break;
                }
                case "reinforce" or "pr":
                {
                    var before=s with {Strength=I("strength"),Popularity=I("popularity")};
                    var (after,receipts)=kind=="pr" ? StadiumSeason.Publicize(before) : StadiumSeason.Reinforce(before);
                    Assert.Equal((expected.GetProperty("strength").GetInt32(),expected.GetProperty("popularity").GetInt32()),(after.Strength,after.Popularity));
                    Assert.Equal(expected.GetProperty("receipts").EnumerateArray().Select(Receipt),receipts.Select(x=>(x.Earn?"earn":"spend",x.Genre.SourceId(),x.Amount)));
                    break;
                }
                case "newYear":
                {
                    var at=At(input.GetProperty("at").GetString()!);var handler=EconomyHandlers.StadiumNewYear(5);
                    var clock=Live(new(at,1,[]));
                    var after=StadiumSeason.NewYear(s with {Matches=I("matches"),Wins=I("wins"),Draws=I("draws"),NewYearCallback=new(0,0,at,handler,0)},handler,clock);
                    Assert.Equal((0,0,0),(after.Matches,after.Wins,after.Draws));
                    Assert.Equal(expected.GetProperty("nextAt").GetString()!,Text(after.NewYearCallback!.DueMinute));
                    var label=expected.GetProperty("label");
                    Assert.Equal((label.GetProperty("wins").GetInt32(),label.GetProperty("losses").GetInt32(),label.GetProperty("draws").GetInt32()),
                        (I("wins"),I("matches")-I("wins")-I("draws"),I("draws")));
                    break;
                }
                case "remove": break; // Teardown_cancels_every_stadium_callback_in_the_removing_successor
                default: throw new InvalidOperationException(kind);
            }
        }
    }

    // Runs the detached minute only at due minutes (idle minutes dispatch nothing),
    // re-scripting the stadium stream with the next fixture draws before each.
    static (EconomyCandidate, List<(long At,string Event,EconomyCandidate Before,EconomyCandidate After)>) RunStadium(EconomyCandidate c, int[] draws, ref int pos, long until)
    {
        var events=new List<(long,string,EconomyCandidate,EconomyCandidate)>();
        while(NextDue(c)<=until)
        {
            var due=NextDue(c);
            var before=At(c,due-1);
            before=new(before.Construction,before.Clock,Script(before.Random,"stadium",draws.Skip(pos).Take(21)));
            var after=EconomyScheduler.AdvanceOneMinute(before);
            pos+=Consumed(after.Random,"stadium");
            foreach(var a in before.Clock.Pending.Where(a=>a.DueMinute==due).OrderBy(a=>a.Order))
                switch(EconomyHandlers.Parse(a.HandlerId).Kind)
                {
                    case EconomyHandlerKind.GamePlay: events.Add((due,"game",before,after));break;
                    case EconomyHandlerKind.StadiumDecay: events.Add((due,"decay",before,after));break;
                    case EconomyHandlerKind.StadiumNewYear: events.Add((due,"newYear",before,after));break;
                }
            c=after;
        }
        return (c,events);
    }

    [Theory]
    [InlineData("season-autumn-to-spring")]
    [InlineData("season-built-december")]
    public void Integrated_season_traces_run_through_the_detached_scheduler(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"stadiumSeason",id);
        var input=row.GetProperty("input");var expected=row.GetProperty("expected");
        var draws=expected.GetProperty("random").EnumerateArray().ToArray();
        Assert.All(draws,d=>Assert.Equal("stadium",d.GetProperty("stream").GetString()!));
        var builtAt=At(input.GetProperty("builtAt").GetString()!);
        var c=OpenStadium(builtAt,draws.Take(8).Select(Raw));var pos=8;
        var built=c.Construction.Accounts.Transactions.Single();
        var events=expected.GetProperty("events").EnumerateArray().ToArray();
        Assert.Equal(("built",Text(builtAt)),(events[0].GetProperty("event").GetString()!,events[0].GetProperty("at").GetString()!));
        Assert.Equal([Receipt(events[0].GetProperty("receipts")[0])],new[]{Receipt(built)});
        var (end,actual)=RunStadium(c,draws.Select(Raw).ToArray(),ref pos,At(input.GetProperty("until").GetString()!));
        // P8-18 (ECON-D034): the P8-02 December trace keeps the source futureGames
        // list beside the corrected one in economy-stadium-traces.json; production's
        // fixtures after each game are the corrected list.
        using var traces=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-stadium-traces.json")));
        var lists=id=="season-built-december" ? new Queue<JsonElement>(traces.RootElement.GetProperty("p802December").EnumerateArray()) : null;
        Assert.Equal(draws.Length,pos);
        Assert.Equal(events.Skip(1).Select(e=>(e.GetProperty("at").GetString()!,e.GetProperty("event").GetString()!)),actual.Select(a=>(Text(a.At),a.Event)));
        foreach(var (e,(at,kind,before,after)) in events.Skip(1).Zip(actual))
        {
            var s=after.Construction.World.Economy!.State.Stadiums.Single();
            var old=before.Construction.World.Economy!.State.Stadiums.Single();
            if(kind=="decay") Assert.Equal((e.GetProperty("strength").GetInt32(),e.GetProperty("popularity").GetInt32()),(s.Strength,s.Popularity));
            if(kind=="newYear") Assert.Equal((0,0,0),(s.Matches,s.Wins,s.Draws));
            if(kind!="game"){Assert.Equal(before.Construction.Accounts.Transactions.Length,after.Construction.Accounts.Transactions.Length);continue;}
            var played=s.Games.Single(g=>g.DateMinute==at && g.Result!=null && old.Games.Single(o=>o.Id==g.Id).Result==null);
            var r=played.Result!;var follow=s.Games.Single(g=>g.Id==s.NextGameId-1);
            if(lists!=null)
            {
                var list=lists.Dequeue();
                Assert.Equal((list.GetProperty("at").GetString()!,list.GetProperty("game").GetInt64()),(Text(at),played.Id));
                Assert.Equal(list.GetProperty("fixtures").EnumerateArray().Select(v=>v.GetInt64()),s.Future.Select(g=>g.Id));
            }
            Assert.Equal((e.GetProperty("opponent").GetInt32(),e.GetProperty("audience").GetInt32(),e.GetProperty("score").GetString()!,e.GetProperty("popularity").GetInt32(),e.GetProperty("next").GetString()!),
                (played.Opponent,r.Audience,$"{r.Score.Home}-{r.Score.Away}",s.Popularity,Text(follow.DateMinute)));
            var record=e.GetProperty("record");
            Assert.Equal((record.GetProperty("matches").GetInt32(),record.GetProperty("wins").GetInt32(),record.GetProperty("draws").GetInt32()),(s.Matches,s.Wins,s.Draws));
            var journal=after.Construction.Accounts.Transactions.Skip(before.Construction.Accounts.Transactions.Length).ToArray();
            Assert.All(journal,t=>Assert.Equal((EconomyOperations.StadiumGame,at),(t.Operation,t.AbsoluteMinute)));
            Assert.Equal(e.GetProperty("receipts").EnumerateArray().Select(Receipt),journal.Select(Receipt));
        }
        if(lists!=null) Assert.Empty(lists);
        // Timeouts and audience phases ran too and drew nothing; every game
        // left is a fixture, a recent record or awaiting its own callback.
        var final=end.Construction.World.Economy!.State.Stadiums.Single();
        Assert.All(final.Games,g=>Assert.True(g.Result==null || final.Past.Contains(g.Id)));
        Assert.Equal(final.Past.Select(p=>final.Games.Single(g=>g.Id==p).DateMinute).Order(),final.Past.Select(p=>final.Games.Single(g=>g.Id==p).DateMinute));
    }

    [Fact]
    public void A_December_game_and_the_next_week_January_game_can_share_a_minute()
    {
        // Built Y1-12-20: day games Dec 23/30 and Jan 6/13. Dec 30 + 91 days and
        // Jan 6 + 3 x 28 days both fall on Mar 31 14:00; the source plays both
        // in FIFO order and records both (P8-04 relaxed the Past ordering to
        // non-decreasing dates). A constant 0.3 sample draws a 1-1 draw every game.
        var day=(int)(0.75*int.MaxValue);var opponent=(int)(0.3*int.MaxValue);
        var c=OpenStadium(At("Y1-12-20 10:00"),[day,opponent,day,opponent,day,opponent,day,opponent]);
        Assert.Equal(["Y1-12-23 14:00","Y1-12-30 14:00","Y2-01-06 14:00","Y2-01-13 14:00"],
            c.Construction.World.Economy!.State.Stadiums.Single().Games.Select(g=>Text(g.DateMinute)));
        var pos=0;var (end,events)=RunStadium(c,Enumerable.Repeat(opponent,400).ToArray(),ref pos,At("Y2-03-31 15:00"));
        var same=events.Where(e=>e.Event=="game" && Text(e.At)=="Y2-03-31 14:00").ToArray();
        Assert.Equal(2,same.Length);Assert.Same(same[0].After,same[1].After);
        var s=end.Construction.World.Economy!.State.Stadiums.Single();
        var both=s.Past.Select(id=>s.Games.Single(g=>g.Id==id)).Where(g=>Text(g.DateMinute)=="Y2-03-31 14:00").ToArray();
        Assert.Equal(2,both.Length);Assert.True(both[0].Id<both[1].Id);
        Assert.All(both,g=>Assert.Equal(new StadiumScore(1,1),g.Result!.Score));
        // Attendance, two scores and the follow-up opponent; a draw skips Next(100).
        Assert.Equal(4*events.Count(e=>e.Event=="game"),pos);
    }

    [Fact]
    public void Equal_time_callbacks_run_in_registration_order_and_a_failure_rolls_back_the_whole_minute()
    {
        // Two stadiums built at the same minute: identical fixture times. The
        // shared `stadium` stream gives the first-registered stadium the first draws.
        using var doc=Fixtures();
        var schedule=Case(doc,"stadiumSchedule","build-01-1").GetProperty("expected").GetProperty("random").EnumerateArray().Select(Raw).ToArray();
        var built=At("Y1-10-20 10:00");
        EconomyCandidate Two(long first,long second)
        {
            var a=OpenStadium(built,schedule,host:first);
            var clock=Live(a.Clock);var random=RandomStreams.Restore(Script(a.Random,"stadium",schedule));
            var (s,receipts)=StadiumSeason.Open(second,40_000,330_000_000,clock,random["stadium"]);
            var e=a.Construction.World.Economy!.State;
            return new(StadiumTestHosts.ReplaceEconomy(a.Construction,new(e with {Stadiums=e.Stadiums.Add(s).OrderBy(x=>x.OwnerId).ToImmutableArray()}),
                receipts,clock.Time,EconomyOperations.StadiumCompletion),clock.Capture(),random.Capture());
        }
        int Audience(EconomyCandidate c,long owner) => c.Construction.World.Economy!.State.Stadiums.Single(s=>s.OwnerId==owner).Games.Single(g=>g.Id==1).Result!.Audience;
        // Attendance draws 0 and 39999 (bound 11,625 on a first match).
        int[] game=[(int)(0.5/11_625*int.MaxValue),(int)(0.1*int.MaxValue),(int)(0.1*int.MaxValue),(int)(5.5/18*int.MaxValue),
            (int)(11_624.5/11_625*int.MaxValue),(int)(0.1*int.MaxValue),(int)(0.1*int.MaxValue),(int)(5.5/18*int.MaxValue)];
        // P8-17: hosts are real stadiums, allocated when each completes, so a
        // later-registered stadium always has the higher id.
        foreach(var (first,second) in new[]{(5L,9L)})
        {
            var c=Two(first,second);var due=NextDue(c);
            Assert.Equal(2,c.Clock.Pending.Count(a=>a.DueMinute==due));
            var before=At(c,due-1);before=new(before.Construction,before.Clock,Script(before.Random,"stadium",game));
            var after=EconomyScheduler.AdvanceOneMinute(before);
            Assert.True(Audience(after,first)<Audience(after,second));
            Assert.Equal(8,Consumed(after.Random,"stadium"));
            // One world revision per callback, in FIFO order.
            var journal=after.Construction.Accounts.Transactions.TakeLast(4).ToArray();
            Assert.Equal([journal[0].WorldRevision,journal[0].WorldRevision,journal[0].WorldRevision+1,journal[0].WorldRevision+1],journal.Select(t=>t.WorldRevision));
            Assert.Equal(2*40_000L*1000-2000L*(Audience(after,first)+Audience(after,second)),
                before.Construction.Accounts.Cash-after.Construction.Accounts.Cash);
        }
        // A later callback of the same minute that fails (a loan due whose amount
        // leaves Int64, ECON-D013) discards both games and draws. Before P8-11 this
        // used a closed loan's surviving due (ECON-Q002), now unrepresentable (ECON-D036).
        {
            var c=Two(5,9);var due=NextDue(c);var s=c.Construction.World.Economy!.State;
            var clock=Live(c.Clock);
            var reg=clock.ScheduleAt(EconomyHandlers.LoanDue(1),due);
            var loan=new BankLoan(1,long.MaxValue-10,BankTimers.LoanRate(60*Day),due-60*Day,due,100,false,new(reg,reg,due,EconomyHandlers.LoanDue(1),0),null);
            c=new(c.Construction.ReplaceEconomy(c.Construction.World.Revision,new(s with {Bank=s.Bank with {Loans=[loan],NextAssetId=2}}),[],clock.Time,"economy"),clock.Capture(),c.Random);
            var before=At(c,due-1);before=new(before.Construction,before.Clock,Script(before.Random,"stadium",game));
            var saved=(before.Construction,before.Clock,before.Random);
            Assert.Throws<OverflowException>(()=>EconomyScheduler.AdvanceOneMinute(before));
            Assert.Equal(saved,(before.Construction,before.Clock,before.Random));
            Assert.All(before.Construction.World.Economy!.State.Stadiums,x=>Assert.All(x.Games,g=>Assert.Null(g.Result)));
        }
    }

    // ---- Bank timers ----
    static EconomyCandidate RunBank(JsonElement input, List<(string At,string Event,EconomyCandidate Before,EconomyCandidate After)> events)
    {
        var state=CityState();var c=WithEconomy(state,EconomyState.Empty,new(T0,0,[]),new RandomStreams(7).Capture());
        var ops=input.GetProperty("operations").EnumerateArray().Select(o=>(At(o.GetProperty("at").GetString()!),o)).ToArray();
        var until=At(input.GetProperty("until").GetString()!);
        foreach(var (at,op) in ops.Append((long.MaxValue,default)))
        {
            while(c.Clock.Pending.Length>0 && NextDue(c)<=Math.Min(at,until))
            {
                var due=NextDue(c);var before=At(c,due-1);var after=EconomyScheduler.AdvanceOneMinute(before);
                foreach(var a in before.Clock.Pending.Where(a=>a.DueMinute==due).OrderBy(a=>a.Order))
                    events.Add((Text(due),EconomyHandlers.Parse(a.HandlerId).Kind.ToString(),before,after));
                c=after;
            }
            if(at==long.MaxValue) break;
            var b=At(c,at);var clock=Live(b.Clock);var bank=c.Construction.World.Economy!.State.Bank;
            var kind=op.GetProperty("op").GetString()!;
            (BankState State,ImmutableArray<AccountCall> Receipts) r=kind switch {
                "borrow" => BankTimers.OpenLoan(bank,op.GetProperty("amount").GetInt64(),op.GetProperty("years").GetInt64()*GameTime.Year,clock),
                "deposit" => BankTimers.OpenDeposit(bank,op.GetProperty("amount").GetInt64(),op.GetProperty("years").GetInt64()*GameTime.Year,clock),
                // FixedDeposit.CancelAtDue only clears auto_continue (the P8-11 command).
                "cancelAtDue" => (bank with {Deposits=bank.Deposits.Select((d,i)=>op.GetProperty("deposits").EnumerateArray().Any(x=>x.GetInt32()==i) ? d with {RenewAtDue=false} : d).ToImmutableArray()},[]),
                _ => throw new InvalidOperationException(kind)};
            var e=c.Construction.World.Economy!.State;
            var next=new EconomyCandidate(b.Construction.ReplaceEconomy(b.Construction.World.Revision,new(e with {Bank=r.State}),r.Receipts,clock.Time,"bank"),clock.Capture(),b.Random);
            events.Add((Text(at),kind!,b,next));c=next;
        }
        return c;
    }

    [Theory]
    [InlineData("bank-loan-full-cycle")]
    [InlineData("bank-deposit-renewal")]
    [InlineData("bank-deposit-cancel-at-due")]
    public void Bank_timer_traces_reproduce_fixture_dates_receipts_totals_and_the_corrected_warning(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"bankTraces",id);
        var events=new List<(string At,string Event,EconomyCandidate Before,EconomyCandidate After)>();
        RunBank(row.GetProperty("input"),events);
        var adapted=row.GetProperty("expected").GetProperty("adapted").EnumerateArray().ToArray();
        string Name(string e) => e switch {"LoanWarning"=>"loanWarning","LoanDue"=>"loanDue","DepositDue"=>"deposit*",_=>e};
        Assert.Equal(adapted.Select(e=>(e.GetProperty("at").GetString()!,e.GetProperty("event").GetString()!.StartsWith("deposit",StringComparison.Ordinal) &&
                e.GetProperty("event").GetString()!="deposit" ? "deposit*" : e.GetProperty("event").GetString()!)),
            events.Select(e=>(e.At,Name(e.Event))));
        foreach(var (e,(_,kind,before,after)) in adapted.Zip(events))
        {
            var bank=after.Construction.World.Economy!.State.Bank;
            var journal=after.Construction.Accounts.Transactions.Skip(before.Construction.Accounts.Transactions.Length).ToArray();
            Assert.Equal(e.GetProperty("bookings").EnumerateArray().Select(b=>(b[0].GetString()!,b[1].GetInt64())),journal.Select(t=>(t.Expenditure>0?"spend":"earn",Math.Max(t.Expenditure,t.Revenue))));
            Assert.All(journal,t=>Assert.Equal(AccountGenre.Others,t.Genre));
            Assert.Equal((e.GetProperty("cash").GetInt64(),e.GetProperty("totalDebt").GetInt64(),e.GetProperty("totalDeposit").GetInt64()),
                (after.Construction.Accounts.Cash,bank.TotalDebt,bank.TotalDeposit));
            // ECON-D005: the summary/counter liabilities read the bank total.
            Assert.Equal(e.GetProperty("summaryLiabilities").GetInt64(),bank.TotalDebt);
            if(e.TryGetProperty("warned",out var warned))
                Assert.Equal(warned.GetBoolean(),EconomyScheduler.Notices(before.Construction.World.Economy,after.Construction.World.Economy)
                    .Contains(new(EconomyNoticeKind.LoanWarning,1)));
            if(e.TryGetProperty("corpus",out var corpus))
            {
                var d=bank.Deposits.Single();
                Assert.Equal((corpus.GetInt64(),e.GetProperty("due").GetString()!),(d.Principal,Text(d.DueMinute)));
                Assert.Equal(d.DueMinute,d.DueCallback!.DueMinute);
            }
            if(kind is "LoanDue" or "DepositDue" && !e.TryGetProperty("corpus",out _)) Assert.Empty(bank.Loans.Cast<object>().Concat(bank.Deposits));
        }
    }

    // ---- Stock schedule ----
    [Theory]
    [InlineData("schedule-creation")]
    [InlineData("schedule-month-start")]
    public void Stock_updates_follow_source_slots_roles_and_derived_market_status(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"stockSchedule",id);var input=row.GetProperty("input");
        var created=At(input.GetProperty("createdAt").GetString()!);var until=At(input.GetProperty("until").GetString()!);
        var from=input.GetProperty("reportFrom").ValueKind==JsonValueKind.Null ? created : At(input.GetProperty("reportFrom").GetString()!);
        Assert.Equal((300L,120L),StockMarketSchedule.FirstDelays(new(created)));
        var clock=Live(new(created,0,[]));var random=new RandomStreams(7);
        var stocks=StockEconomy.Create(RailwayProfiles.Bundled.StockMarket!,clock,StockDraws.From(random));
        Assert.Equal((0L,1L),(stocks.MajorCallback!.Registration,stocks.MinorCallback!.Registration));
        var c=WithEconomy(CityState(),EconomyState.Empty with {Stocks=stocks},clock.Capture(),random.Capture());
        // P8-14: the production rules run each update; the recording hook declines.
        var log2=new List<(long At,bool Major)>();var opened=c.Construction.World.Economy!.State.Stocks!;
        EconomyScheduledCallback consumer=(state,clk,random,handler)=>
        {
            var major=handler==EconomyHandlers.StockMajor;if(!major && handler!=EconomyHandlers.StockMinor) return null;
            log2.Add((clk.Time.AbsoluteMinute,major));return null;
        };
        while(NextDue(c)<=until) c=EconomyScheduler.AdvanceOneMinute(At(c,NextDue(c)-1),consumer);
        var after=c.Construction.World.Economy!.State.Stocks!;
        Assert.NotEqual(opened.Companies.Select(x=>x.Trend),after.Companies.Select(x=>x.Trend));
        Assert.True(after.MajorCallback!.DueMinute>until && after.MinorCallback!.DueMinute>until);
        var expected=row.GetProperty("expected").GetProperty("updates").EnumerateArray().Select(u=>(u.GetProperty("at").GetString()!,u.GetProperty("kind").GetString()!,
            u.GetProperty("newDay").GetBoolean(),u.GetProperty("events").GetBoolean(),u.GetProperty("monthlyAccounts").GetBoolean(),u.GetProperty("progress").GetBoolean(),
            u.GetProperty("uiRefresh").GetBoolean(),u.GetProperty("marketStatus").GetString()!)).ToArray();
        Assert.Equal(expected,log2.Where(l=>l.At>=from).Select(l=>
        {
            var t=new GameTime(l.At);var roles=StockMarketSchedule.Roles(t,l.Major);
            return (Text(l.At),l.Major?"major":"minor",roles.NewDay,roles.Events,roles.MonthlyAccounts,roles.Progress,roles.UiRefresh,
                StockMarketSchedule.Status(t).ToString().ToLowerInvariant());
        }).ToArray());
    }

    // ---- Subsidiary market selection and teardown ----
    static EconomyCandidate MarketWorld(long due, bool listedEconomy = true)
    {
        var state=CityState();var w=state.World;var city=w.City!;
        var callback=new ScheduledAction(0,0,due,CityHandlers.Subsidiary(2),0);
        var structures=city.State.Structures.Select(s=>s.Id==2 ? s with {Subsidiary=s.Subsidiary! with {Callback=callback}} : s).ToImmutableArray();
        var graph=new CityGraph(city.Profile,city.State with {Structures=structures});
        var world=new MixedWorld(w.Profile,w.Terrain,w.Spatial.Capture(),w.Voxels,w.Slopes,w.Revision,w.SpeedLimits,w.Fleet,w.Stations,graph);
        var clock=new ClockState(T0,1,[callback]);
        var construction=new MixedConstructionState(world);
        return listedEconomy ? WithEconomy(construction,EconomyState.Empty,clock,new RandomStreams(7).Capture())
            : new(construction.ReplaceEconomy(world.Revision,new(EconomyState.Empty),[],new(T0),"economy"),clock,new RandomStreams(7).Capture());
    }

    [Fact]
    public void Market_selection_draws_between_repricing_and_reschedule_and_lists_one_in_ten()
    {
        using var doc=Fixtures();var row=Case(doc,"subsidiaryMarket","market-unowned-listing");
        var expected=row.GetProperty("expected");var draws=expected.GetProperty("random").EnumerateArray().ToArray();
        var events=expected.GetProperty("events").EnumerateArray().ToArray();
        // The constructor's time-length draw fixed the first due; repricings follow.
        var c=MarketWorld(At(events[0].GetProperty("nextDue").GetString()!));
        var random=Script(Script(c.Random,"time-length",draws.Skip(1).Where(d=>d.GetProperty("stream").GetString()=="time-length")),
            "subsidiaries",draws.Where(d=>d.GetProperty("stream").GetString()=="subsidiaries"));
        c=new(c.Construction,c.Clock,random);
        foreach(var e in events.Skip(1))
        {
            Assert.Equal(e.GetProperty("at").GetString()!,Text(NextDue(c)));
            c=EconomyScheduler.AdvanceOneMinute(At(c,NextDue(c)-1),totalLandValue:(_,_)=>2_000_000);
            var listed=c.Construction.World.Economy!.State.Subsidiaries.Listed;
            Assert.Equal(e.GetProperty("listed").GetBoolean(),listed.Any(l=>l.StructureId==2));
            Assert.Equal(e.GetProperty("nextDue").GetString()!,Text(NextDue(c)));
            Assert.Equal(e.GetProperty("cityOwned").GetBoolean(),c.Construction.World.City!.State.Structures.Single(x=>x.Id==2).Owned);
            if(listed.Any()) Assert.Equal(At(e.GetProperty("at").GetString()!),listed.Single().ListedMinute);
        }
        Assert.Equal((3,4),(Consumed(c.Random,"subsidiaries"),Consumed(c.Random,"time-length")));
        // An owned company draws only its reschedule. P8-09: a world without
        // economy state is the empty market, so the same unowned company draws
        // `subsidiaries` exactly as it does with economy state (P7 traces rebased).
        var owned=MarketWorld(T0+Day);
        var w=owned.Construction.World;var city=w.City!;
        var ownedCity=new CityGraph(city.Profile,city.State with {Structures=city.State.Structures.Select(s=>s.Id==2 ? s with {Owned=true} : s).ToImmutableArray()});
        var ownedWorld=new MixedWorld(w.Profile,w.Terrain,new(w.Spatial.NextEntityId,w.Spatial.Entities.Select(e=>e.Id==2 ? ownedCity.SpatialOwner(2) : e).ToImmutableArray()),
            w.Voxels,w.Slopes,w.Revision,w.SpeedLimits,w.Fleet,w.Stations,ownedCity,w.Economy);
        var after=EconomyScheduler.AdvanceOneMinute(At(new(new(ownedWorld),owned.Clock,owned.Random),T0+Day-1),totalLandValue:(_,_)=>1);
        Assert.Equal((0,1),(Consumed(after.Random,"subsidiaries")-Consumed(owned.Random,"subsidiaries"),Consumed(after.Random,"time-length")-Consumed(owned.Random,"time-length")));
        var plain=new CityCandidate(new(EconomyStateTests.CityWorld() is var pw ? new MixedWorld(pw.Profile,pw.Terrain,pw.Spatial.Capture(),pw.Voxels,pw.Slopes,pw.Revision,pw.SpeedLimits,pw.Fleet,pw.Stations,
            owned.Construction.World.City) : null!),owned.Clock with {AbsoluteMinute=T0+Day-1},owned.Random);
        var p7=CityConstruction.AdvanceOneMinute(plain,(_,_)=>1);
        Assert.Equal(Consumed(owned.Random,"subsidiaries")+1,Consumed(p7.Random,"subsidiaries"));
        Assert.Equal(Consumed(owned.Random,"time-length")+1,Consumed(p7.Random,"time-length"));
        var withEconomy=EconomyScheduler.AdvanceOneMinute(At(MarketWorld(T0+Day),T0+Day-1),totalLandValue:(_,_)=>1);
        Assert.Equal(withEconomy.Random.Streams.Select(x=>(x.Id,x.State.Index,x.State.Values.ToArray())),p7.Random.Streams.Select(x=>(x.Id,x.State.Index,x.State.Values.ToArray())));
        Assert.Equal(withEconomy.Construction.World.Economy?.State.Subsidiaries.Listed.IsEmpty ?? true,p7.Construction.World.Economy?.State.Subsidiaries.Listed.IsEmpty ?? true);
    }

    [Fact]
    public void Teardown_cancels_every_stadium_callback_and_listing_in_the_removing_successor()
    {
        using var doc=Fixtures();
        var adapted=Case(doc,"stadiumUpkeep","upkeep-remove").GetProperty("expected").GetProperty("adapted");
        // A stadium mid-season (played games with record timeouts and audience
        // phases pending, fixtures, decay and new year) on protected host 5.
        var schedule=Case(doc,"stadiumSeason","season-autumn-to-spring").GetProperty("expected").GetProperty("random").EnumerateArray().ToArray();
        var c=OpenStadium(At("Y1-10-20 10:00"),schedule.Take(8).Select(Raw));var pos=8;
        (c,_)=RunStadium(c,schedule.Select(Raw).ToArray(),ref pos,At("Y1-10-28 20:00"));
        var s=c.Construction.World.Economy!.State.Stadiums.Single();
        Assert.Contains(s.Games,g=>g.TimeoutCallback!=null);Assert.Contains(s.Games,g=>g.ReturnEndCallback!=null);Assert.Contains(s.Games,g=>g.PlayCallback!=null);
        // List company 2 as well, then remove both owners through P7 removal.
        var e=c.Construction.World.Economy.State;
        c=new(c.Construction.ReplaceEconomy(c.Construction.World.Revision,new(e with {Subsidiaries=new([new(2,T0)],[])}),[],new(c.Clock.AbsoluteMinute),"economy"),c.Clock,c.Random);
        var economyRegistrations=c.Construction.World.Economy!.Callbacks.Select(a=>a.Registration).ToHashSet();
        var city=new CityCandidate(c.Construction,c.Clock,c.Random);
        var removed=CityConstruction.Remove(city,5);
        var after=removed.Construction.World.Economy!;
        Assert.Empty(after.State.Stadiums);Assert.Empty(after.Callbacks);
        Assert.Equal(adapted.GetProperty("remaining").GetArrayLength(),removed.Clock.Pending.Count(a=>economyRegistrations.Contains(a.Registration)));
        Assert.Equal([2L],after.State.Subsidiaries.Listed.Select(l=>l.StructureId));
        Assert.Equal(removed.Construction.World.Revision,c.Construction.World.Revision+1);
        // No booking beyond the P7 removal booking (adapted booking null).
        Assert.DoesNotContain(removed.Construction.Accounts.Transactions.Skip(c.Construction.Accounts.Transactions.Length),t=>t.Genre==AccountGenre.SoccerTeam);
        var delisted=CityConstruction.Remove(removed,2);
        Assert.Empty(delisted.Construction.World.Economy!.State.Subsidiaries.Listed);
        // The successor continues: no stadium handler remains to run.
        var next=new EconomyCandidate(delisted.Construction,delisted.Clock,delisted.Random);
        Assert.DoesNotContain(next.Clock.Pending,a=>EconomyHandlers.IsEconomy(a.HandlerId));
        // A queue that keeps a torn-down stadium callback is refused.
        Assert.Throws<ArgumentException>(()=>new EconomyCandidate(removed.Construction,c.Clock,c.Random));
    }

    [Fact]
    public void Detached_queue_requires_every_economy_callback_and_no_unknown_handler()
    {
        var c=OpenStadium(At("Y1-10-20 10:00"),Enumerable.Repeat((int)(0.75*int.MaxValue),8));
        Assert.Throws<ArgumentException>(()=>new EconomyCandidate(c.Construction,c.Clock with {Pending=c.Clock.Pending.RemoveAt(0)},c.Random));
        var stray=new ScheduledAction(c.Clock.NextOrder,c.Clock.NextOrder,c.Clock.AbsoluteMinute+5,EconomyHandlers.LoanDue(9),0);
        Assert.Throws<ArgumentException>(()=>new EconomyCandidate(c.Construction,c.Clock with {NextOrder=c.Clock.NextOrder+1,Pending=c.Clock.Pending.Add(stray)},c.Random));
        Assert.Throws<ArgumentException>(()=>new EconomyCandidate(new(EconomyStateTests.CityWorld()),new(T0,0,[]),c.Random));
        // City candidates of an economy world share the same membership rule.
        Assert.NotNull(new CityCandidate(c.Construction,c.Clock,c.Random));
        Assert.Throws<ArgumentException>(()=>new CityCandidate(c.Construction,c.Clock with {Pending=c.Clock.Pending.RemoveAt(0)},c.Random));
    }
}
