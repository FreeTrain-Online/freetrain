using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-14 stock economy: every P8-02 trend, creation, company, accounting, effect,
// table, event and candle case through production code with its literal draws;
// the independent seeded year traces (economy-stock-traces.json) through the
// production scheduler; activation, continuation and whole-minute rollback in the
// live mixed session.
public class StockEconomyTests
{
    const long Day = GameTime.Day;
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static StockMarketProfile Bundled => Rail.StockMarket!;
    static GameTime Start => new(GameTime.StartMinute);
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    static JsonDocument Traces() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-stock-traces.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument d, string group) => d.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();
    static JsonElement Case(JsonDocument d, string group, string id) => Cases(d,group).Single(c=>c.GetProperty("id").GetString()==id);

    // Literal draws per stream, recorded as {stream, bound, value} in consumption order.
    sealed class Script
    {
        readonly Dictionary<string,Queue<int>> values = new(StringComparer.Ordinal);
        public readonly List<(string Stream,int Bound,int Value)> Trace = [];
        public Script(string stream, IEnumerable<int> draws) => values[stream] = new(draws);
        public Script(JsonElement byStream) { foreach (var p in byStream.EnumerateObject()) values[p.Name] = new(p.Value.EnumerateArray().Select(v=>v.GetInt32())); }
        Func<int,int> Stream(string id) => bound =>
        {
            var v = values.TryGetValue(id,out var q) && q.Count > 0 ? q.Dequeue() : throw new InvalidOperationException("No draw left on " + id);
            Trace.Add((id,bound,v)); return v;
        };
        public StockDraws Draws => new(Stream(StockDraws.EconomyStream),Stream(StockDraws.EffectsStream),Stream(StockDraws.TablesStream));
        public bool Finished => values.Values.All(q => q.Count == 0);
    }
    static readonly StockDraws Zero = new(_=>0,_=>0,_=>0);
    static List<(string,int,int)> Random(JsonElement expected) => [.. expected.GetProperty("random").EnumerateArray()
        .Select(r=>(r.GetProperty("stream").GetString()!,r.GetProperty("bound").GetInt32(),r.GetProperty("value").GetInt32()))];
    static StockMarketTrend Trend(JsonElement t) => new(t.GetProperty("current").GetInt32(),t.GetProperty("turning").GetInt32(),
        t.GetProperty("target").GetInt32(),t.GetProperty("velocity").GetDouble(),t.GetProperty("steps").GetInt32());
    static StockMarketCandle Candle(JsonElement c) => new(c.GetProperty("start").GetInt32(),c.GetProperty("high").GetInt32(),c.GetProperty("low").GetInt32(),c.GetProperty("end").GetInt32());

    // Canonical integer vector of the trace record: doubles as IEEE-754 bit patterns.
    static IEnumerable<long> Vector(StockMarketState s)
    {
        static IEnumerable<long> T(StockMarketTrend t) => [t.Current,t.Turning,t.Target,BitConverter.DoubleToInt64Bits(t.Velocity),t.Steps];
        foreach (var v in T(s.BusinessTrend).Concat(s.NextEventDays)) yield return v;
        foreach (var b in s.Businesses) foreach (var v in T(b.Trend).Prepend(b.MarketScale)) yield return v;
        foreach (var c in s.Companies)
        {
            long[] head = [c.Capital,c.Sales,c.Brand,c.Marketing,c.Quality,c.Rationality,c.Development];
            long[] tail = [c.Total,c.InMarket,c.Owned,c.MoneySpent,BitConverter.DoubleToInt64Bits(c.Dividend),c.Price,c.ProperPrice];
            foreach (var v in head.Concat(T(c.Trend)).Concat(tail)) yield return v;
            foreach (var k in c.Daily.Prepend(c.Today).Concat(c.Monthly)) { yield return k.Start; yield return k.High; yield return k.Low; yield return k.End; }
        }
    }
    static string Line(StockMarketState s) => string.Join(",",Vector(s).Select(v=>v.ToString(CultureInfo.InvariantCulture)));
    static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static string Digest(StockMarketState s) => Sha(Line(s));

    // ---- P8-02 trends ----
    [Fact]
    public void Every_trend_fixture_runs_through_the_production_trend()
    {
        using var doc=Fixtures();var count=0;
        foreach (var row in Cases(doc,"stockTrends"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");count++;
            switch (i.GetProperty("kind").GetString())
            {
                case "create":
                {
                    var script=new Script(StockDraws.EconomyStream,i.GetProperty("draws").EnumerateArray().Select(v=>v.GetInt32()));
                    var h=i.GetProperty("halfRange").GetInt32();
                    Assert.Equal(Trend(e.GetProperty("trend")),StockEconomy.NewTrend(script.Draws,h,h,i.GetProperty("days").GetInt32()));
                    Assert.Equal(Random(e),script.Trace);Assert.True(script.Finished);
                    break;
                }
                case "apply":
                    Assert.Equal(e.GetProperty("result").GetInt64(),StockEconomy.ApplyLevel(i.GetProperty("value").GetInt64(),i.GetProperty("level").GetInt32(),
                        i.GetProperty("intense").ValueKind==JsonValueKind.Null ? null : i.GetProperty("intense").GetDouble()));
                    break;
                case "gap":
                    Assert.Equal(Trend(e.GetProperty("trend")),StockEconomy.SetGap(Trend(i.GetProperty("state")),i.GetProperty("gap").GetInt32(),i.GetProperty("days").GetInt32()));
                    break;
                default:
                {
                    var t=Trend(i.GetProperty("state"));
                    foreach (var expected in e.GetProperty("trace").EnumerateArray()) { t=StockEconomy.Progress(t);Assert.Equal(Trend(expected),t); }
                    Assert.Equal(i.GetProperty("steps").GetInt32(),e.GetProperty("trace").GetArrayLength());
                    break;
                }
            }
        }
        Assert.Equal(14,count);
    }

    // ---- P8-02 creation (ECON-D020) ----
    static StockMarketProfile Synthetic(IEnumerable<StockBusinessDefinition> types, IEnumerable<StockCompanyDefinition>? companies = null,
        IEnumerable<StockEventDefinition>? events = null) => new([0,30,20,10,8,4,2,1],types,companies ?? [],events ?? []);
    static StockBusinessDefinition Type(string id, int amp, int cycle) => new(id,0.3,5_000_000_000_000,cycle,amp,5,3,5,4,3);

    [Theory]
    [InlineData("creation-bundled")]
    [InlineData("creation-synthetic")]
    public void Creation_draws_the_economy_trend_eight_event_dates_then_each_business_trend(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"stockCreation",id);var i=row.GetProperty("input");var e=row.GetProperty("expected");
        var profile=i.GetProperty("types").ValueKind==JsonValueKind.String ? Bundled
            : Synthetic(i.GetProperty("types").EnumerateArray().Select(t=>Type(t.GetProperty("id").GetString()!,t.GetProperty("amp").GetInt32(),t.GetProperty("cycle").GetInt32())));
        var script=new Script(StockDraws.EconomyStream,i.GetProperty("draws").EnumerateArray().Select(v=>v.GetInt32()));
        var market=StockEconomy.Open(profile,Start,script.Draws);
        Assert.Equal(Random(e),script.Trace);Assert.True(script.Finished);   // companies draw nothing
        Assert.Equal(Trend(e.GetProperty("businessTrend")),market.BusinessTrend);
        Assert.Equal(e.GetProperty("eventNext").EnumerateArray().Select(v=>v.GetInt64()),market.NextEventDays);
        Assert.Equal(e.GetProperty("types").EnumerateArray().Select(t=>(t.GetProperty("id").GetString(),Trend(t))),
            market.Businesses.Select(b=>((string?)b.Id,b.Trend)));
        Assert.Null(market.MajorCallback);
    }

    // ---- P8-02 bundled companies and accounting (ECON-D024) ----
    [Fact]
    public void Every_bundled_company_opens_at_its_trend_neutral_proper_price_and_dividend()
    {
        using var doc=Fixtures();
        var market=StockEconomy.Open(Bundled,Start,Zero);
        var cases=Cases(doc,"stockCompanies").ToDictionary(c=>c.GetProperty("input").GetProperty("company").GetString()!);
        Assert.Equal(71,cases.Count);Assert.Equal(Bundled.Companies.Select(c=>c.Id).Order(),cases.Keys.Order());
        foreach (var c in market.Companies)
        {
            var e=cases[c.Id].GetProperty("expected");var d=Bundled.Companies[Bundled.CompanyIndex(c.Id)];
            Assert.Equal((e.GetProperty("properPriceU").GetInt32(),e.GetProperty("priceU").GetInt32(),e.GetProperty("dividendU").GetDouble()),(c.ProperPrice,c.Price,c.Dividend));
            Assert.Equal(e.GetProperty("numInMarket").GetInt32(),c.InMarket);Assert.Equal(d.Type,e.GetProperty("type").GetString());
            // ECON-D040: ExAV's StockPrice(0) gives today start and low 0 (P8-02 stockLog);
            // today and all 31 daily and monthly slots open at the opening price instead.
            var open=new StockMarketCandle(c.Price/StockEconomy.Unit,c.Price/StockEconomy.Unit,c.Price/StockEconomy.Unit,c.Price/StockEconomy.Unit);
            Assert.Equal(open,c.Today);
            Assert.Equal(31,c.Daily.Length);Assert.Equal(31,c.Monthly.Length);
            Assert.All(c.Daily.Concat(c.Monthly),k=>Assert.Equal(open,k));
            // setGap(price - 10,000, 15) after setParams(0, 5).
            Assert.Equal(StockEconomy.SetGap(new(0,0,0,0,90),c.Price-10_000,StockEconomy.AccountingGapDays),c.Trend);
        }
    }

    [Theory]
    [InlineData("acct-undersupplied")]
    [InlineData("acct-saturated")]
    [InlineData("acct-negative-benefit")]
    [InlineData("acct-trend-levels")]
    [InlineData("acct-zero-score-saturated")]
    [InlineData("acct-zero-score-undersupplied")]
    public void Month_start_accounting_reproduces_the_adapted_fixture(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"stockAccounting",id);var i=row.GetProperty("input");var e=row.GetProperty("expected");
        var t=i.GetProperty("type");int N(JsonElement x,string k)=>x.GetProperty(k).GetInt32();
        var type=new StockBusinessDefinition("T",t.GetProperty("fixed").GetDouble(),t.GetProperty("scale").GetInt64(),N(t,"cycle"),N(t,"amp"),N(t,"depend"),N(t,"progress"),N(t,"wb"),N(t,"wm"),N(t,"wq"));
        var companies=i.GetProperty("companies").EnumerateArray().Select((c,k)=>new StockCompanyDefinition("C"+k,"T",0,c.GetProperty("sales").GetInt64(),
            N(c,"brand"),N(c,"marketing"),N(c,"quality"),N(c,"rationality"),N(c,"development"),N(c,"total"),N(c,"share"))).ToArray();
        var profile=Synthetic([type],companies);
        var levels=i.GetProperty("levels");var prev=i.GetProperty("prevPriceU").GetInt32();
        var opened=StockEconomy.Open(profile,Start,Zero);
        var state=opened with { BusinessTrend=opened.BusinessTrend with {Current=N(levels,"economy")},
            Businesses=[..opened.Businesses.Select(b=>b with {Trend=b.Trend with {Current=N(levels,"type")}})],
            Companies=[..opened.Companies.Select(c=>c with {Price=prev,Trend=c.Trend with {Current=N(levels,"company")}})] };
        var after=StockEconomy.UpdateAccounts(state,profile);
        var adapted=e.GetProperty("adapted").EnumerateArray().ToArray();
        Assert.Equal(companies.Length,adapted.Length);
        for (var k=0;k<adapted.Length;k++)
        {
            var c=after.Companies[k];var x=adapted[k];
            Assert.Equal((x.GetProperty("properPriceU").GetInt32(),x.GetProperty("priceU").GetInt32(),x.GetProperty("dividendU").GetDouble()),(c.ProperPrice,c.Price,c.Dividend));
            Assert.Equal(x.GetProperty("gap").GetInt32(),c.Price-prev);
            Assert.Equal(StockEconomy.SetGap(state.Companies[k].Trend,c.Price-prev,StockEconomy.AccountingGapDays),c.Trend);
        }
    }

    // A FreeTrain Ex world of 2008 reached market scale × sales past Int64, where ExAV's cast yields Int64.MinValue.
    [Fact]
    public void Accounting_past_Int64_scales_like_the_market()
    {
        StockMarketCompany Account(long size)
        {
            var type=new StockBusinessDefinition("T",0.3,size,90,0,0,5,5,4,3);
            var profile=Synthetic([type],[new("C","T",0,size,9,9,9,9,1,1_000_000,500_000)]);
            return Assert.Single(StockEconomy.UpdateAccounts(StockEconomy.Open(profile,Start,Zero),profile).Companies);
        }
        var small=Account(1_000_000_000);var large=Account(10_000_000_000);
        Assert.True(small.Dividend>0);
        Assert.Equal(10,large.Dividend/small.Dividend,6);
    }

    // ---- P8-02 effects, tables and the nine bundled event flows ----
    static StockMarketState Neutral => StockEconomy.Open(Bundled,Start,Zero);
    static StockEventDefinition Event(StockTarget target, params StockEffect[] effects) => new("t",1,[new StockTargetedAction([target],[..effects])],null);
    static StockField Field(string name) => name switch
    {
        "trend" => StockField.Trend, "marketscale" => StockField.MarketScale, "capital" => StockField.Capital, "sales" => StockField.Sales,
        "brand" => StockField.Brand, "marketing" => StockField.Marketing, "quality" => StockField.Quality, "rationality" => StockField.Rationality,
        "development" => StockField.Development, "stocktotal" => StockField.StockTotal, _ => StockField.StockShare,
    };

    [Fact]
    public void Every_effect_fixture_applies_its_drawn_value_through_production()
    {
        using var doc=Fixtures();var count=0;
        foreach (var row in Cases(doc,"stockEffects"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");count++;
            var field=Field(i.GetProperty("field").GetString()!);
            var effect=new StockFieldEffect(field,i.GetProperty("byRatio").GetBoolean(),i.GetProperty("value").GetDouble(),i.GetProperty("dispersion").GetDouble(),i.GetProperty("days").GetInt32());
            var script=new Script(StockDraws.EffectsStream,i.GetProperty("draws").EnumerateArray().Select(v=>v.GetInt32()));
            var s=Neutral;var cur=i.GetProperty("current");
            switch (field)
            {
                case StockField.Trend:
                    s=s with {BusinessTrend=Trend(cur)};
                    Assert.Equal(Trend(e.GetProperty("result")),StockEconomy.Execute(s,Bundled,Event(new StockFixedTarget(StockTargetType.Economy,null),effect),script.Draws).BusinessTrend);
                    break;
                case StockField.MarketScale:
                    s=s with {Businesses=s.Businesses.SetItem(0,s.Businesses[0] with {MarketScale=cur.GetInt64()})};
                    Assert.Equal(e.GetProperty("result").GetInt64(),StockEconomy.Execute(s,Bundled,Event(new StockFixedTarget(StockTargetType.Business,s.Businesses[0].Id),effect),script.Draws).Businesses[0].MarketScale);
                    break;
                default:
                    s=s with {Companies=s.Companies.SetItem(0,field==StockField.Sales ? s.Companies[0] with {Sales=cur.GetInt64()} : s.Companies[0] with {Brand=cur.GetInt32()})};
                    var c=StockEconomy.Execute(s,Bundled,Event(new StockFixedTarget(StockTargetType.Company,s.Companies[0].Id),effect),script.Draws).Companies[0];
                    Assert.Equal(e.GetProperty("result").GetInt64(),field==StockField.Sales ? c.Sales : c.Brand);
                    break;
            }
            Assert.Equal(Random(e),script.Trace);Assert.True(script.Finished);
        }
        Assert.Equal(7,count);
    }

    [Fact]
    public void Every_table_fixture_walks_branches_in_declaration_order_and_for_each_by_index()
    {
        using var doc=Fixtures();var count=0;
        foreach (var row in Cases(doc,"stockTables"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");count++;
            var s=Neutral;var index=e.GetProperty("index").GetInt32();
            var script=new Script(JsonDocument.Parse($"{{\"stock-tables\":[{i.GetProperty("draw").GetInt32()}],\"stock-effects\":[0,0]}}").RootElement);
            if (i.GetProperty("kind").GetString()=="branched")
            {
                // Branch k raises the first company's brand by k + 1.
                var weights=i.GetProperty("weights").EnumerateArray().Select(w=>w.GetInt32()).ToArray();
                var table=new StockRandomEffect([..weights.Select((w,k)=>new StockBranch<StockEffect>(w,[new StockFieldEffect(StockField.Brand,false,k+1,0,0)]))]);
                var after=StockEconomy.Execute(s,Bundled,Event(new StockFixedTarget(StockTargetType.Company,s.Companies[0].Id),table),script.Draws);
                Assert.Equal(s.Companies[0].Brand+index+1,after.Companies[0].Brand);
            }
            else if (i.GetProperty("count").GetInt32()==Bundled.Companies.Length)
            {
                var after=StockEconomy.Execute(s,Bundled,Event(new StockRandomTarget(StockTargetType.Company,[]),new StockFieldEffect(StockField.Brand,false,1,0,0)),script.Draws);
                Assert.Equal([index],after.Companies.Select((c,k)=>(c,k)).Where(p=>p.c.Brand!=s.Companies[p.k].Brand).Select(p=>p.k));
            }
            else
            {
                Assert.Equal(Bundled.Businesses.Length,i.GetProperty("count").GetInt32());
                var after=StockEconomy.Execute(s,Bundled,Event(new StockRandomTarget(StockTargetType.Business,[]),new StockFieldEffect(StockField.MarketScale,false,1,0,0)),script.Draws);
                Assert.Equal([index],after.Businesses.Select((b,k)=>(b,k)).Where(p=>p.b.MarketScale!=s.Businesses[p.k].MarketScale).Select(p=>p.k));
            }
            Assert.Equal(Random(e),script.Trace.Where(t=>t.Stream==StockDraws.TablesStream));Assert.True(script.Finished);
        }
        Assert.Equal(7,count);
    }

    [Fact]
    public void Every_bundled_event_draws_and_applies_its_targets_and_fields_in_source_order()
    {
        using var doc=Fixtures();var count=0;
        foreach (var row in Cases(doc,"stockEventFlows"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");count++;
            var definition=Bundled.Events.Single(x=>x.Id==i.GetProperty("event").GetString());
            var script=new Script(i.GetProperty("draws"));
            var actual=StockEconomy.Execute(Neutral,Bundled,definition,script.Draws);
            Assert.Equal(Random(e),script.Trace);Assert.True(script.Finished);
            // The listed applications, applied one by one, give exactly the same market.
            var expected=Neutral;
            foreach (var a in e.GetProperty("applications").EnumerateArray())
            {
                var target=a.GetProperty("target").GetString() switch
                {
                    "economy" => new StockFixedTarget(StockTargetType.Economy,null),
                    "business" => new StockFixedTarget(StockTargetType.Business,a.GetProperty("rid").GetString()),
                    _ => new StockFixedTarget(StockTargetType.Company,a.GetProperty("rid").GetString()),
                };
                var days=a.GetProperty("days").ValueKind==JsonValueKind.Null ? 0 : a.GetProperty("days").GetInt32();
                expected=StockEconomy.Apply(expected,Bundled,new StockFieldEffect(Field(a.GetProperty("field").GetString()!),a.GetProperty("by").GetString()=="ratio",0,0,days),
                    target,a.GetProperty("v").GetDouble());
            }
            Assert.Equal(Line(expected),Line(actual));
            Assert.NotEqual(Line(Neutral),Line(actual));
        }
        Assert.Equal(9,count);
    }

    // ---- P8-02 event schedule (ECON-D021/D023) and candles (ECON-D025) ----
    [Theory]
    [InlineData("events-bundled-seed")]
    [InlineData("events-bundled-firing")]
    public void Event_dates_seed_from_day_one_and_fire_with_their_rescheduling_draws(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"stockEvents",id);var i=row.GetProperty("input");var e=row.GetProperty("expected");
        Assert.Equal(1,i.GetProperty("dayOfMonth").GetInt32());
        var counts=i.GetProperty("counts").EnumerateArray().Select(v=>v.GetInt32()).ToArray();
        var events=counts.SelectMany((n,f)=>Enumerable.Range(0,n).Select(k=>new StockEventDefinition($"e{f}.{k}",f,[],null))).ToArray();
        var profile=Synthetic([Type("T",1,4)],null,events);
        Assert.Equal(i.GetProperty("spans").EnumerateArray().Select(v=>v.GetInt32()),profile.EventSpans);
        var script=new Script(StockDraws.EconomyStream,i.GetProperty("draws").EnumerateArray().Select(v=>v.GetInt32()));
        var initial=StockEconomy.SeedEvents(profile,Start,script.Draws);
        Assert.Equal(e.GetProperty("initial").EnumerateArray().Select(v=>v.GetInt64()),initial);
        var state=StockEconomy.Open(profile,Start,Zero) with {NextEventDays=initial};
        var fired=new List<(long Day,int Frequency,long Next)>();
        foreach (var day in i.GetProperty("elapsedDays").EnumerateArray().Select(v=>v.GetInt64()))
        {
            // 01:00 of elapsed day d (the 08:00 start is elapsed day 0).
            var at=new GameTime(GameTime.StartMinute+day*Day+17*GameTime.Hour);Assert.Equal(day,at.ElapsedMinutes/Day);
            var next=StockEconomy.FireEvents(state,profile,at,script.Draws);
            for (var f=1;f<8;f++)
                if (next.NextEventDays[f]!=state.NextEventDays[f])
                    fired.Add((day,f,next.NextEventDays[f]));
            state=next;
        }
        Assert.Equal(Random(e),script.Trace);Assert.True(script.Finished);
        Assert.Equal(e.GetProperty("final").EnumerateArray().Select(v=>v.GetInt64()),state.NextEventDays);
        Assert.Equal(e.GetProperty("fired").EnumerateArray().Select(x=>(x.GetProperty("elapsedDay").GetInt64(),x.GetProperty("frequency").GetInt32(),x.GetProperty("next").GetInt64())),
            fired.Select(x=>(x.Day,x.Frequency,x.Next)));
    }

    [Theory]
    [InlineData("log-first-days")]
    [InlineData("log-month-start")]
    public void Candles_roll_daily_at_the_new_day_and_monthly_on_day_one(string id)
    {
        using var doc=Fixtures();var row=Case(doc,"stockLog",id);var i=row.GetProperty("input");var e=row.GetProperty("expected");
        var c=Neutral.Companies[0] with {Today=StockMarketCandle.Zero,Daily=[..Enumerable.Repeat(StockMarketCandle.Zero,31)],Monthly=[..Enumerable.Repeat(StockMarketCandle.Zero,31)]};
        foreach (var op in i.GetProperty("operations").EnumerateArray())
            c=op.GetProperty("kind").GetString()=="price" ? StockEconomy.Priced(c,op.GetProperty("value").GetInt32()) : StockEconomy.NewDay(c,op.GetProperty("value").GetInt32());
        // The source getter merges today into slot 0 on read (idempotent with the roll).
        static StockMarketCandle Shown(StockMarketCandle slot, StockMarketCandle today) =>
            new(slot.Start,Math.Max(slot.High,today.High),Math.Min(slot.Low,today.Low),today.End);
        var rows=i.GetProperty("rows").GetInt32();
        Assert.Equal(Candle(e.GetProperty("today")),c.Today);
        Assert.Equal(e.GetProperty("daily").EnumerateArray().Select(Candle),c.Daily.Take(rows).Select((k,n)=>n==0 ? Shown(k,c.Today) : k));
        Assert.Equal(e.GetProperty("monthly").EnumerateArray().Select(Candle),c.Monthly.Take(rows).Select((k,n)=>n==0 ? Shown(k,c.Today) : k));
        Assert.Equal(e.GetProperty("priceChange").GetInt32(),c.Today.End-c.Daily[1].End);
    }

    // ---- Seeded year traces across April against the independent model ----
    static TerrainWorld Terrain() => new(TerrainProfiles.Bundled,"Stocks",new(16,16,8),0,Enumerable.Repeat(new TerrainCell(2),16*16),new(1,[]),[]);
    static EconomyCandidate Created(int seed)
    {
        var world=MixedWorld.FromTerrain(Rail,Terrain());
        var random=new RandomStreams(seed);
        var clock=Clock.Restore(new(GameTime.StartMinute,0,[]),null,h=>EconomyHandlers.IsEconomy(h) ? ()=>{} : null);
        var stocks=StockEconomy.Create(Bundled,clock,StockDraws.From(random));
        var construction=new MixedConstructionState(world).ReplaceEconomy(world.Revision,new(EconomyState.Empty with {Stocks=stocks}),[],clock.Time,EconomyOperations.StockOpen);
        return new(construction,clock.Capture(),random.Capture());
    }
    static EconomyCandidate Next(EconomyCandidate c) =>
        EconomyScheduler.AdvanceOneMinute(new(c.Construction,c.Clock with {AbsoluteMinute=c.Clock.Pending.Min(a=>a.DueMinute)-1},c.Random));
    static StockMarketState Stocks(EconomyCandidate c) => c.Construction.World.Economy!.State.Stocks!;
    static string Date(long minute) { var t=new GameTime(minute);return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00}"; }
    static string Stream(RandomStreamsState s, string id)
    {
        var r=s.Streams.Single(x=>x.Id==id).State;
        return Sha(string.Join(",",r.Values.Prepend(r.Index).Select(v=>v.ToString(CultureInfo.InvariantCulture))));
    }

    [Fact]
    public void Seeded_year_traces_across_April_match_the_independent_model()
    {
        using var doc=Traces();var root=doc.RootElement;
        Assert.Equal("P8-14",root.GetProperty("slice").GetString());
        Assert.Equal(root.GetProperty("generatorCheck").GetProperty("seed0First").GetInt32(),new GameRandom(0).Next());
        var traces=root.GetProperty("traces").EnumerateArray().ToArray();
        Assert.True(traces.Length>=2);
        foreach (var t in traces)
        {
            var c=Created(t.GetProperty("seed").GetInt32());var s=Stocks(c);
            var creation=t.GetProperty("creation");
            Assert.Equal(creation.GetProperty("digest").GetString(),Digest(s));
            Assert.Equal(Trend(creation.GetProperty("economy")),s.BusinessTrend);
            Assert.Equal(creation.GetProperty("nextEventDays").EnumerateArray().Select(v=>v.GetInt64()),s.NextEventDays);
            Assert.Equal(creation.GetProperty("prices").EnumerateArray().Select(v=>v.GetInt32()),s.Companies.Select(x=>x.Price));
            var until=GameTime.StartMinute+395*Day;
            var days=t.GetProperty("days").EnumerateArray().ToArray();var months=t.GetProperty("months").EnumerateArray().ToArray();
            int dayIndex=-1,monthIndex=0,updates=0;IncrementalHash? hash=null;string? label=null;
            long fired=0;var before=s;
            void Close()
            {
                if (hash==null) return;
                Assert.Equal(days[dayIndex].GetProperty("digest").GetString(),Convert.ToHexStringLower(hash.GetHashAndReset()));
                // P8-16 (ECON-D039): every event the model fires that day is the
                // newest news, at that day's 01:00 major update, numbered in order.
                var events=days[dayIndex].GetProperty("events").EnumerateArray().Select(e=>e[1].GetString()!).ToArray();
                fired+=events.Length;
                Assert.Equal(fired,before.News.IsEmpty ? 0 : before.News[^1].Sequence);
                Assert.True(before.News.Length<=StockNews.Retained);
                var today=before.News.TakeLast(Math.Min(events.Length,StockNews.Retained)).ToArray();
                Assert.Equal(events.TakeLast(today.Length),today.Select(n=>n.Event));
                foreach (var n in today) Assert.Equal((label,1,0),(Date(n.Minute),new GameTime(n.Minute).HourOfDay,new GameTime(n.Minute).Minute));
            }
            while (c.Clock.Pending.Min(a=>a.DueMinute)<=until)
            {
                before=s;c=Next(c);s=Stocks(c);updates++;var now=c.Clock.AbsoluteMinute;
                if (Date(now)!=label)
                {
                    Close();label=Date(now);dayIndex++;hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    Assert.Equal(days[dayIndex].GetProperty("day").GetString(),label);
                }
                hash!.AppendData(Encoding.UTF8.GetBytes(Line(s)+"\n"));
                var time=new GameTime(now);
                if (time.HourOfDay==1 && time.DayOfMonth==1)
                {
                    var m=months[monthIndex++];
                    Assert.Equal(m.GetProperty("prices").EnumerateArray().Select(v=>v.GetInt32()),s.Companies.Select(x=>x.Price));
                    Assert.Equal(m.GetProperty("dividends").EnumerateArray().Select(v=>v.GetDouble()),s.Companies.Select(x=>x.Dividend));
                }
                // Stock updates book nothing.
                Assert.Empty(c.Construction.Accounts.Transactions);
            }
            before=s;Close();
            Assert.Equal(days.Length,dayIndex+1);Assert.Equal(months.Length,monthIndex);
            Assert.Equal(StockNews.Retained,s.News.Length);
            Assert.Equal(Enumerable.Range(0,StockNews.Retained).Select(i=>fired-StockNews.Retained+1+i),s.News.Select(n=>n.Sequence));
            Assert.Contains(months,m=>m.GetProperty("at").GetString()=="Y2-04-01 01:00");
            var final=t.GetProperty("final");
            Assert.Equal(final.GetProperty("updates").GetInt32(),updates);
            Assert.Equal(final.GetProperty("digest").GetString(),Digest(s));
            Assert.Equal(Trend(final.GetProperty("economy")),s.BusinessTrend);
            Assert.Equal(final.GetProperty("nextEventDays").EnumerateArray().Select(v=>v.GetInt64()),s.NextEventDays);
            foreach (var p in final.GetProperty("streams").EnumerateObject()) Assert.Equal(p.Value.GetString(),Stream(c.Random,p.Name));
        }
    }

    // ---- Live session: activation (ECON-D037), continuation and rollback ----
    static TerrainProvenance Provenance(TerrainWorld t) => TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,
        new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
    static MixedSessionState Session(EconomyScheduledCallback? dispatcher = null, ClockState? clock = null)
    {
        var world=MixedWorld.FromTerrain(Rail,Terrain());
        return new(new MixedConstructionState(world),Provenance(world.Terrain),clock:clock,economyCallback:dispatcher);
    }
    static void Run(MixedSessionState s, long until) { while (s.Clock.Time.AbsoluteMinute<until) s.AdvanceOneMinute(); }
    static byte[] Save(MixedSessionState s) => SaveCodec.Write(s);
    static MixedSessionState Reopen(byte[] bytes, EconomyScheduledCallback? dispatcher = null) =>
        SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve,economyCallback:dispatcher).Mixed!;

    [Fact]
    public void A_mixed_world_run_from_its_start_opens_the_market_exactly_as_the_source_and_the_model()
    {
        var session=Session();
        Assert.Null(session.World.Economy);
        var revision=session.World.Revision;
        session.AdvanceOneMinute();   // 08:00 -> 08:01: the market opens at 08:00, before the clock advances.
        var stocks=session.World.Economy!.State.Stocks!;
        Assert.Equal(revision+1,session.World.Revision);
        Assert.Equal((GameTime.StartMinute+300,GameTime.StartMinute+120),(stocks.MajorCallback!.DueMinute,stocks.MinorCallback!.DueMinute));
        Assert.True(stocks.MajorCallback.Registration<stocks.MinorCallback.Registration);
        Assert.Empty(session.Construction.Accounts.Transactions);
        // Reference seed 0: the same creation as the independent model's seed-0 trace.
        using var doc=Traces();
        var seed0=doc.RootElement.GetProperty("traces").EnumerateArray().Single(t=>t.GetProperty("seed").GetInt32()==RandomStreams.ReferenceSeed);
        Assert.Equal(seed0.GetProperty("creation").GetProperty("digest").GetString(),Digest(stocks));
        // Only the stock streams moved.
        var fresh=new RandomStreams(RandomStreams.ReferenceSeed).Capture();
        foreach (var id in RandomStreams.Ids)
            Assert.Equal(id.StartsWith("stock-",StringComparison.Ordinal) && id!="stock-effects" && id!="stock-tables",
                Stream(fresh,id)!=Stream(session.Random.Capture(),id));
        // Its six-hourly updates then follow the model through the first day.
        Run(session,GameTime.StartMinute+Day);
        var traceDay=seed0.GetProperty("days").EnumerateArray().First();
        var model=Created(RandomStreams.ReferenceSeed);var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (model.Clock.Pending.Min(a=>a.DueMinute)<GameTime.StartMinute+16*GameTime.Hour)
        { model=Next(model);hash.AppendData(Encoding.UTF8.GetBytes(Line(Stocks(model))+"\n")); }
        Assert.Equal(traceDay.GetProperty("digest").GetString(),Convert.ToHexStringLower(hash.GetHashAndReset()));
        while (model.Clock.Pending.Min(a=>a.DueMinute)<=GameTime.StartMinute+Day) model=Next(model);
        Assert.Equal(Line(Stocks(model)),Line(session.World.Economy!.State.Stocks!));
    }

    [Fact]
    public void Save_and_reopen_continues_the_stock_economy_exactly()
    {
        var straight=Session();var split=Session();
        var middle=GameTime.StartMinute+40*Day+3*GameTime.Hour+17;   // inside May, mid-day
        var end=GameTime.StartMinute+64*Day+2*GameTime.Hour;          // past June 1 accounts
        Run(straight,end);Run(split,middle);
        var bytes=Save(split);var reopened=Reopen(bytes);
        Assert.Equal(bytes,Save(reopened));
        Assert.Equal(Line(split.World.Economy!.State.Stocks!),Line(reopened.World.Economy!.State.Stocks!));
        Run(reopened,end);
        Assert.Equal(Line(straight.World.Economy!.State.Stocks!),Line(reopened.World.Economy!.State.Stocks!));
        Assert.Equal(Save(straight),Save(reopened));
    }

    [Fact]
    public void A_failing_minute_discards_its_stock_update_and_draws_whole()
    {
        var fail=true;long? failAt=null;
        EconomyScheduledCallback dispatcher=(state,clock,random,handler)=>
        {
            // On the first day's 01:00 the production update runs (drawing on the
            // minute's streams), then the minute fails.
            if (!fail || handler!=EconomyHandlers.StockMajor || clock.Time.HourOfDay!=1) return null;
            EconomyScheduler.Dispatch(state,clock,random,handler);failAt=clock.Time.AbsoluteMinute;
            throw new InvalidOperationException("injected");
        };
        var session=Session(dispatcher);var straight=Session();
        var due=GameTime.StartMinute+17*GameTime.Hour;
        Run(session,due-1);Run(straight,due-1);
        var before=Save(session);var revision=session.Revision;
        Assert.Throws<InvalidOperationException>(session.AdvanceOneMinute);
        Assert.Equal(due,failAt);
        Assert.Equal(before,Save(session));Assert.Equal(revision,session.Revision);Assert.Equal(due-1,session.Clock.Time.AbsoluteMinute);
        fail=false;
        Run(session,due+Day);Run(straight,due+Day);
        Assert.Equal(Line(straight.World.Economy!.State.Stocks!),Line(session.World.Economy!.State.Stocks!));
        Assert.Equal(straight.Random.Capture().Streams.Select(x=>Stream(straight.Random.Capture(),x.Id)),
            session.Random.Capture().Streams.Select(x=>Stream(session.Random.Capture(),x.Id)));
    }

    [Fact]
    public void A_market_activated_later_seeds_from_the_elapsed_day_and_takes_the_next_slot()
    {
        // ECON-D037: 01:30 on day 40 (inside the 01:00 slot hour).
        var at=GameTime.StartMinute+40*Day+17*GameTime.Hour+30;
        Assert.Equal(1,new GameTime(at).HourOfDay);
        Assert.Equal((330L,150L),StockMarketSchedule.FirstDelays(new(at)));
        Assert.Equal((360L,180L),StockMarketSchedule.FirstDelays(new(at-30)));   // 01:00 exactly
        Assert.Equal((300L,120L),StockMarketSchedule.FirstDelays(Start));
        var session=Session(clock:new(at,0,[]));
        session.AdvanceOneMinute();
        var stocks=session.World.Economy!.State.Stocks!;
        Assert.Equal((at+330,at+150),(stocks.MajorCallback!.DueMinute,stocks.MinorCallback!.DueMinute));
        // Elapsed day 40 seeds every date from day 41 (source day-of-month at world start).
        Assert.Equal(Enumerable.Repeat(41L,8),StockEconomy.SeedEvents(Bundled,new(at),Zero));
        Assert.All(stocks.NextEventDays,d=>Assert.InRange(d,41,41+30));
    }

    // ---- Content binding ----
    [Fact]
    public void The_market_must_list_exactly_its_world_content_and_the_profile_rejects_unusable_content()
    {
        var c=Created(5);var w=c.Construction.World;var e=w.Economy!.State;var k=e.Stocks!;
        Assert.Equal(Bundled.Companies.Length,k.Companies.Length);Assert.Equal(39,k.Businesses.Length);Assert.Equal(71,k.Companies.Length);
        foreach (var bad in new[]{ k with {Companies=k.Companies.RemoveAt(3)}, k with {Companies=k.Companies.Reverse().ToImmutableArray()},
            k with {Businesses=k.Businesses.SetItem(0,k.Businesses[0] with {Id="999"})} })
            Assert.Throws<ArgumentException>(()=>c.Construction.ReplaceEconomy(w.Revision,new(e with {Stocks=bad}),[],Start,"economy"));
        var bare=new RailwayProfile(Rail.Terrain,Rail.Bindings,Rail.FleetProfile,Rail.Stations,Rail.City);
        Assert.Null(bare.StockMarket);
        Assert.Throws<ArgumentException>(()=>new MixedConstructionState(MixedWorld.FromTerrain(bare,Terrain())).ReplaceEconomy(0,new(e),[],Start,"economy"));
        // Profile validation: zero trend steps (ECON-D022), unknown references, arrays holding random targets.
        Assert.Throws<ArgumentException>(()=>Synthetic([Type("T",1,1)]));
        Assert.Throws<ArgumentException>(()=>Synthetic([Type("T",1,4)],[new StockCompanyDefinition("C","U",0,1,5,5,5,5,5,100,0)]));
        Assert.Throws<ArgumentException>(()=>Synthetic([Type("T",1,4)],null,[new StockEventDefinition("e",1,
            [new StockTargetedAction([new StockFixedTarget(StockTargetType.Economy,null),new StockRandomTarget(StockTargetType.Company,[])],[])],null)]));
        Assert.Throws<ArgumentException>(()=>Synthetic([Type("T",1,4)],null,[new StockEventDefinition("e",1,
            [new StockTargetedAction([new StockFixedTarget(StockTargetType.Economy,null)],[new StockFieldEffect(StockField.Sales,true,1,0,0)])],null)]));
        Assert.Throws<ArgumentException>(()=>Synthetic([Type("T",1,4)],null,[new StockEventDefinition("e",8,[],null)]));
        // The bundled profile is the P8-13 catalog in load order.
        var prepared=PreparedContentCatalog.Bundled.StockMarket;
        Assert.Equal(prepared.Companies.Select(x=>x.Id),Bundled.Companies.Select(x=>x.Id));
        Assert.Equal(prepared.Events.Select(x=>(x.Id,x.Frequency)),Bundled.Events.Select(x=>(x.Id,x.Frequency)));
        Assert.Equal(prepared.Settings.EventSpans.AsEnumerable(),Bundled.EventSpans.AsEnumerable());
    }

    // ---- P8-16 market news (ECON-D039, owner-approved design) ----
    // SingleAction.execute: the message is the description with %target% replaced
    // by the targets' names after the effects, so a random target names its latest
    // selection (the last effect's draw).
    [Fact]
    public void Every_bundled_event_composes_its_news_from_its_described_actions_and_latest_targets()
    {
        using var doc=Fixtures();var count=0;
        foreach (var row in Cases(doc,"stockEventFlows"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");count++;
            var id=i.GetProperty("event").GetString()!;
            var definition=Bundled.Events.Single(x=>x.Id==id);
            var script=new Script(i.GetProperty("draws"));
            var (state,lines)=StockEconomy.Compose(Neutral,Bundled,definition,script.Draws);
            Assert.Equal(Line(StockEconomy.Execute(Neutral,Bundled,definition,new Script(i.GetProperty("draws")).Draws)),Line(state));
            var applications=e.GetProperty("applications").EnumerateArray().ToArray();
            // Only each event's first action has a description (s004/s005 have three actions).
            var line=Assert.Single(lines);
            Assert.Equal($"event/{id}/actions/0",line.Key);
            StockNewsName expected=id switch
            {
                "s001" or "s002" or "s003" => new(StockNewsNameKind.Economy,null),
                "s004" or "s005" or "s006" or "s007" => new(StockNewsNameKind.Business,applications[0].GetProperty("rid").GetString()),
                // Trend effect, then the random effect: the second draw names the company.
                _ => new(StockNewsNameKind.Company,applications[1].GetProperty("rid").GetString()),
            };
            Assert.Equal(new[]{expected},line.Names.ToArray());
        }
        Assert.Equal(9,count);
    }

    // ArrayedTarget.getTargetNames: one name, "first と second", or "first など";
    // a random branch with several targets is an array too.
    [Fact]
    public void News_names_join_arrays_and_random_branches_as_the_source()
    {
        var types=new[]{Type("T",1,4),Type("U",1,4)};
        var companies=new[]{new StockCompanyDefinition("A","T",1,1,5,5,5,5,5,100,0),new StockCompanyDefinition("B","T",1,1,5,5,5,5,5,100,0),
            new StockCompanyDefinition("C","U",1,1,5,5,5,5,5,100,0)};
        StockFieldEffect Sales() => new(StockField.Sales,true,1,0,0);
        StockFixedTarget Co(string id) => new(StockTargetType.Company,id);
        var events=new[]
        {
            new StockEventDefinition("two",1,[new StockTargetedAction([Co("A"),Co("B")],[Sales()],"event/two/actions/0")],null),
            new StockEventDefinition("three",1,[new StockTargetedAction([Co("A"),Co("B"),Co("C")],[Sales()],"event/three/actions/0")],null),
            new StockEventDefinition("branch",1,[new StockTargetedAction([new StockRandomTarget(null,[new(1,[Co("C")]),new(1,[Co("B"),Co("A")])])],
                [Sales(),Sales()],"event/branch/actions/0")],null),
            new StockEventDefinition("quiet",1,[new StockTargetedAction([Co("A")],[Sales()])],ImmutableArray.Create<StockAction>(new StockTargetedAction([new StockFixedTarget(StockTargetType.Economy,null)],
                [new StockFieldEffect(StockField.Trend,true,1,0,10)],"event/quiet/followEvents/0"))),
        };
        var profile=Synthetic(types,companies,events);
        var open=StockEconomy.Open(profile,Start,Zero);
        StockNewsName[] Names(string id, StockDraws draws) => Assert.Single(StockEconomy.Compose(open,profile,events.Single(e=>e.Id==id),draws).Lines).Names.ToArray();
        StockNewsName C(string id) => new(StockNewsNameKind.Company,id);
        StockNewsName And=new(StockNewsNameKind.And,null),Others=new(StockNewsNameKind.Others,null);
        Assert.Equal(new[]{C("A"),And,C("B")},Names("two",Zero));
        Assert.Equal(new[]{C("A"),Others},Names("three",Zero));
        // The first effect draws branch 0 (C), the second branch 1 (B and A): the latest names.
        var tables=new Queue<int>([0,1]);
        Assert.Equal(new[]{C("B"),And,C("A")},Names("branch",new(_=>0,_=>0,_=>tables.Dequeue())));
        tables=new Queue<int>([1,0]);
        Assert.Equal(new[]{C("C")},Names("branch",new(_=>0,_=>0,_=>tables.Dequeue())));
        // An action without a description writes nothing; a follow event's line follows.
        var quiet=StockEconomy.Compose(open,profile,events[3],Zero).Lines;
        Assert.Equal(new[]{"event/quiet/followEvents/0"},quiet.Select(l=>l.Key).ToArray());
        Assert.Equal(new[]{new StockNewsName(StockNewsNameKind.Economy,null)},quiet[0].Names.ToArray());
    }

    [Fact]
    public void News_keeps_the_newest_sixteen_reopens_exactly_and_the_graph_rejects_bad_entries()
    {
        var c=Created(RandomStreams.ReferenceSeed);
        while (c.Clock.Pending.Min(a=>a.DueMinute)<=GameTime.StartMinute+40*Day) c=Next(c);
        var k=Stocks(c);var w=c.Construction.World;var e=w.Economy!.State;
        Assert.Equal(StockNews.Retained,k.News.Length);
        Assert.True(k.News[0].Sequence>1);
        Assert.All(k.News.Zip(k.News.Skip(1)),p=>Assert.Equal(p.First.Sequence+1,p.Second.Sequence));
        // Profile keys carry through: every line names a described bundled action.
        Assert.All(k.News.SelectMany(n=>n.Lines),l=>Assert.Matches("^event/s00[1-9]/actions/0$",l.Key));
        // The wire codec keeps every entry.
        var wire=EconomyWire.Read(new(e))!;
        Assert.Equal(k.News.Select(n=>JsonSerializer.Serialize(n)),EconomyWire.Restore(wire)!.State.Stocks!.News.Select(n=>JsonSerializer.Serialize(n)));
        var news=k.News;var first=news[0];
        foreach (var bad in new[]
        {
            news.Add(news[^1] with {Sequence=news[^1].Sequence+1}),
            news.SetItem(1,news[1] with {Sequence=first.Sequence}),
            news.SetItem(1,news[1] with {Minute=first.Minute-1}),
            news.SetItem(0,first with {Lines=[]}),
            news.SetItem(0,first with {Event="no-such"}),
            news.SetItem(0,first with {Lines=[first.Lines[0] with {Names=[new(StockNewsNameKind.Company,"no-such")]}]}),
            news.SetItem(0,first with {Lines=[first.Lines[0] with {Names=[new(StockNewsNameKind.Business,"no-such")]}]}),
            news.SetItem(0,first with {Lines=[first.Lines[0] with {Names=[new(StockNewsNameKind.And,"x")]}]}),
            news.SetItem(0,first with {Lines=[first.Lines[0] with {Names=[new(StockNewsNameKind.Company,null)]}]}),
        })
            Assert.Throws<ArgumentException>(()=>c.Construction.ReplaceEconomy(w.Revision,new(e with {Stocks=k with {News=bad}}),[],Start,"economy"));
    }
}
