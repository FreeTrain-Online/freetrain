using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-05: Save13/protocol15 economy codecs, the live session boundary, bounded
// publication and the economic authority (preview quotes, investStadium).
public class EconomyPersistenceTests
{
    const long Day = GameTime.Day;
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static TerrainProvenance Provenance(TerrainWorld t) => TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,
        new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
    static Clock Live(ClockState s) => Clock.Restore(s,null,h=>EconomyHandlers.IsEconomy(h) ? ()=>{} : null);
    static StockMarketTrend Trend => new(10,20,30,1.5,90);
    static ImmutableArray<StockMarketCandle> Log => Enumerable.Repeat(StockMarketCandle.Zero,StockMarketCompany.LogLength).ToImmutableArray();
    static StockMarketCompany Company => new("1001",1_000_000_000,500_000_000,5,5,5,5,5,Trend,10_000,7_000,100,1_234_567,10,12_345,12_000,
        new(12_000,12_500,11_900,12_345),Log.SetItem(0,new(11_000,12_100,10_900,12_000)),Log);

    // Friday 06:30: the first fixture is that Friday's 14:00 or 19:00 (the
    // source's Friday/Sunday quirk), stock slots fall at 07:00 and 10:00.
    internal static long Built
    {
        get
        {
            var m = GameTime.StartMinute / Day * Day + 6 * 60 + 30;
            while (new GameTime(m).DayOfWeek != 5 || m < GameTime.StartMinute) m += Day;
            return m;
        }
    }
    // Every family through its production registration kernel: a stadium on
    // protected host 5, a loan whose warning is 20 minutes away, a renewing
    // deposit, a stock market and two listed companies.
    internal static MixedSessionState Fixture(bool stockConsumer = true, long loanWarning = 20)
    {
        var world = EconomyStateTests.CityWorld();
        var clock = Live(new(Built,1,[]));
        var random = new RandomStreams(73);
        var (stadium,completed) = StadiumSeason.Open(5,40_000,330_000_000,clock,random["stadium"]);
        var (bank,borrowed) = BankTimers.OpenLoan(BankState.Empty,1_000_000,BankTimers.WarningLead+loanWarning,clock);
        (bank,var deposited) = BankTimers.OpenDeposit(bank,500_000,365*Day,clock);
        var (major,minor) = StockMarketSchedule.Register(clock);
        var stocks = new StockMarketState(Trend,[0,10,20,30,40,50,60,70],[new("10",10_000_000,Trend)],[Company],major,minor);
        var economy = new EconomyState(new([new(2,Built),new(3,Built)],[]),bank,stocks,[stadium]);
        var construction = new MixedConstructionState(world).ReplaceEconomy(world.Revision,new(economy),
            [..completed,..borrowed,..deposited],clock.Time,EconomyOperations.StadiumCompletion);
        return new(construction,Provenance(world.Terrain),clock:clock.Capture(),random:random.Capture(),revision:construction.World.Revision,
            economyCallback:stockConsumer ? Stocks : null);
    }
    // Controlled P8-14 stand-in: requeues the six-hourly update and draws once
    // on stock-economy, so stream continuation is visible across a reopen.
    static MixedConstructionState? Stocks(MixedConstructionState s, Clock clock, RandomStreams random, string handler)
    {
        if (handler is not (EconomyHandlers.StockMajor or EconomyHandlers.StockMinor)) return null;
        var e = s.World.Economy!.State; var k = e.Stocks!;
        var c = k.Companies[0] with { Price = k.Companies[0].Price + random["stock-economy"].Next(10) };
        k = handler == EconomyHandlers.StockMajor ? k with { MajorCallback = EconomyScheduler.Requeued(k.MajorCallback!,clock) }
            : k with { MinorCallback = EconomyScheduler.Requeued(k.MinorCallback!,clock) };
        return s.ReplaceEconomy(s.World.Revision,new(e with { Stocks = k with { Companies = [c] } }),[],clock.Time,EconomyOperations.StockUpdate);
    }
    static MixedSessionState Read(byte[] bytes, bool stockConsumer = true) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve,
        economyCallback:stockConsumer ? Stocks : null).Mixed!;
    static SessionHost Host(MixedSessionState state) => new(state,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<byte[]> Save(SessionHost h) { var task = h.CaptureSave(); h.Pump(0); return await task; }
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task = h.Enqueue(p ?? new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static EconomyQuery Query(SnapshotMessage s, string subject, string id) => new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,subject,id);
    static long FirstGame(MixedSessionState s) => s.World.Economy!.State.Stadiums[0].Games.Min(g => g.DateMinute);

    [Fact]
    public void Every_family_round_trips_exactly_through_Save13_and_continues_identically_after_reopen()
    {
        var before = Fixture(); var bytes = SaveCodec.Write(before);
        var node = JsonNode.Parse(bytes)!;
        Assert.Equal(13,node["saveVersion"]!.GetValue<int>());Assert.Equal(13,SaveCodec.Version);Assert.Equal(15,ProtocolIdentity.Version);
        var economy = node["mixed"]!["economy"]!;
        Assert.Equal(1,economy["format"]!.GetValue<int>());
        Assert.Equal(new[]{"2","3"},economy["subsidiaries"]!["listed"]!.AsArray().Select(l => l!["structureId"]!.GetValue<string>()));
        Assert.Equal(2,economy["bank"]!["loans"]![0]!.AsObject().Count(p => p.Key.EndsWith("Callback",StringComparison.Ordinal)));
        Assert.Equal(31,economy["stocks"]!["companies"]![0]!["daily"]!.AsArray().Count);
        Assert.Equal(4,economy["stadiums"]![0]!["games"]!.AsArray().Count);
        Assert.Null(economy["stadiums"]![0]!["stadiumName"]);Assert.True(economy["stadiums"]![0]!.AsObject().ContainsKey("stadiumName"));
        // Every economy callback is in the one saved queue, exactly once.
        var queue = node["mixed"]!["queue"]!["pending"]!.AsArray().Select(a => a!["handlerId"]!.GetValue<string>()).ToArray();
        Assert.Equal(before.World.Economy!.Callbacks.Select(c => c.HandlerId).Order(StringComparer.Ordinal),
            queue.Where(EconomyHandlers.IsEconomy).Order(StringComparer.Ordinal));
        var after = Read(bytes);
        Assert.Equal(bytes,SaveCodec.Write(after));
        Assert.Equal(before.World.Economy.State.Stadiums[0].Games.AsEnumerable(),after.World.Economy!.State.Stadiums[0].Games.AsEnumerable());
        Assert.Equal(before.World.Economy.State.Bank.Loans[0].Rate,after.World.Economy.State.Bank.Loans[0].Rate);
        // Uninterrupted and reopened twins stay byte-identical through stock
        // updates, the loan warning, the first game and both audience phases.
        var until = FirstGame(before) + 4 * 60;
        var reopened = (MixedSessionState?)null;
        while (before.Clock.Time.AbsoluteMinute < until)
        {
            before.AdvanceOneMinute();
            if (reopened == null && before.Clock.Time.AbsoluteMinute == FirstGame(before) - 1) reopened = Read(SaveCodec.Write(before));
            else reopened?.AdvanceOneMinute();
        }
        Assert.Equal(SaveCodec.Write(before),SaveCodec.Write(reopened!));
        var stadium = before.World.Economy!.State.Stadiums[0];
        Assert.Equal(1,stadium.Matches);Assert.Equal(StadiumState.BaseAudience,stadium.Base);
        Assert.True(before.Random.Capture().Streams.Single(s => s.Id=="stock-economy").State.Index > 0);
        Assert.Contains(before.Construction.Accounts.Transactions,t => t.Operation==EconomyOperations.StadiumGame && t.Genre==AccountGenre.SoccerTeam);
    }

    [Fact]
    public void Live_session_accepts_economy_only_with_exact_queue_membership_on_railway_and_city_worlds()
    {
        // The P8-03/04 refusal is lifted: a railway-only world (no city) and a
        // city world both carry economy state when every callback is queued.
        var railway = SaveCodec.ReadWorld(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Saves/mixed-v13.json")),
            TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        var original = SaveCodec.Write(railway);
        var clock = Live(railway.Clock.Capture());
        var (bank,receipts) = BankTimers.OpenDeposit(BankState.Empty,500_000,365*Day,clock);
        var candidate = railway.Construction.ReplaceEconomy(railway.World.Revision,new(EconomyState.Empty with { Bank = bank }),receipts,clock.Time,EconomyOperations.BankDeposit);
        // Without its registration the successor and the session reject whole.
        Assert.Throws<ArgumentException>(() => railway.Successor(railway.Revision,candidate,railway.ConstructionMode));
        Assert.Throws<ArgumentException>(() => new MixedSessionState(candidate,railway.Provenance,railway.ConstructionMode,railway.Clock.Capture(),
            railway.Paused,railway.Random.Capture(),railway.Revision+1));
        Assert.Equal(original,SaveCodec.Write(railway));
        var next = railway.Successor(railway.Revision,candidate,railway.ConstructionMode,clock:clock.Capture());
        Assert.NotNull(next.World.Economy);
        var bytes = SaveCodec.Write(next); Assert.Equal(bytes,SaveCodec.Write(Read(bytes)));
        Assert.NotNull(JsonNode.Parse(bytes)!["mixed"]!["queue"]);
        // An unknown economy handler in the queue is refused, as is a missing one.
        var forged = next.Clock.Capture();
        forged = forged with { Pending = forged.Pending.Add(new(forged.NextOrder,forged.NextOrder,forged.AbsoluteMinute+10,EconomyHandlers.DepositDue(99),0)),
            NextOrder = forged.NextOrder+1 };
        Assert.ThrowsAny<Exception>(() => new MixedSessionState(next.Construction,next.Provenance,next.ConstructionMode,forged,next.Paused,next.Random.Capture(),next.Revision));
        // City worlds use the shared detached check (CityCandidate).
        var city = Fixture();
        var missing = city.Clock.Capture();
        missing = missing with { Pending = missing.Pending.Where(a => a.HandlerId != EconomyHandlers.StockMinor).ToImmutableArray() };
        Assert.Throws<ArgumentException>(() => new MixedSessionState(city.Construction,city.Provenance,city.ConstructionMode,missing,city.Paused,city.Random.Capture(),city.Revision));
    }

    [Fact]
    public async Task Unsupported_later_consumers_reject_the_whole_minute_and_halt_without_publishing()
    {
        // Without the P8-14 stock consumer, the 07:00 major update fails the minute.
        var s = Fixture(stockConsumer:false);
        while (s.Clock.Time.AbsoluteMinute < s.World.Economy!.State.Stocks!.MajorCallback!.DueMinute - 1) s.AdvanceOneMinute();
        var saved = SaveCodec.Write(s); var revision = s.Revision;
        Assert.Throws<EconomyConsumerUnavailableException>(() => s.AdvanceOneMinute());
        Assert.Equal(saved,SaveCodec.Write(s));Assert.Equal(revision,s.Revision);
        using var host = Host(s);
        var step = Assert.IsType<RejectedMessage>(await Send(host,new StepCommand()));
        Assert.Equal("operationUnavailable",step.Code);Assert.Equal(HaltReasons.EconomyConsumerUnavailable,step.Arguments["reason"]);
        Assert.Equal(saved,await Save(host));
        Assert.IsType<AcceptedMessage>(await Send(host,new RunCommand()));
        host.Pump(1);
        Assert.Equal(HaltReasons.EconomyConsumerUnavailable,host.HaltReason);
        Assert.Equal(HaltReasons.EconomyConsumerUnavailable,host.Snapshot().HaltReason);
        // Run and the halt each revise the session (pause flag); the world,
        // clock, random bank and accounts are exactly those of the last minute.
        var halted = JsonNode.Parse(await Save(host))!; var original = JsonNode.Parse(saved)!;
        foreach (var section in new[]{"mixed","clock","random","spatial","packedTerrain","paused"})
            Assert.True(JsonNode.DeepEquals(original[section],halted[section]),section);
        Assert.Equal(original["revision"]!.GetValue<string>(),(long.Parse(halted["revision"]!.GetValue<string>(),System.Globalization.CultureInfo.InvariantCulture)-2).ToString(System.Globalization.CultureInfo.InvariantCulture));
        // The same save under a host with the trusted consumer continues.
        var resumed = Read(saved); resumed.AdvanceOneMinute();
        Assert.True(resumed.Clock.Time.AbsoluteMinute > s.Clock.Time.AbsoluteMinute);
    }

    [Fact]
    public void Loan_warning_notice_is_published_for_its_successful_minute_only_and_never_saved()
    {
        var s = Fixture(loanWarning:3);
        var id = s.World.Economy!.State.Bank.Loans[0].Id;
        s.AdvanceOneMinute(); s.AdvanceOneMinute(); Assert.Empty(s.EconomyNotices);
        s.AdvanceOneMinute();
        Assert.Equal(new[]{new EconomyNotice(EconomyNoticeKind.LoanWarning,id)},s.EconomyNotices);
        Assert.Null(s.World.Economy!.State.Bank.Loans[0].WarningCallback);
        var bytes = SaveCodec.Write(s);
        Assert.DoesNotContain("notice",System.Text.Encoding.UTF8.GetString(bytes),StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Read(bytes).EconomyNotices);Assert.Empty(s.Freeze().EconomyNotices);
        s.AdvanceOneMinute(); Assert.Empty(s.EconomyNotices);
    }

    [Fact]
    public void Live_snapshots_and_deltas_publish_coherent_bounded_economy_changes()
    {
        var before = Fixture();
        while (before.Clock.Time.AbsoluteMinute < FirstGame(before) - 1) before.AdvanceOneMinute();
        var live = MixedWire.LiveSnapshot(before,1);
        Assert.Equal(JsonSerializer.Serialize(EconomyWire.Read(before.World.Economy)),JsonSerializer.Serialize(live.LiveMixed!.Economy));
        Assert.Contains(live.LiveMixed.Queue!.Pending,a => a.HandlerId==EconomyHandlers.StockMajor);
        var after = before.Freeze(); after.AdvanceOneMinute();
        MixedWire.ValidateTransition(before,after);
        var delta = StateDifference.Between(live,MixedWire.LiveSnapshot(after,1));
        var changes = delta.MixedPatch!.Economy!.Changes!;
        Assert.Null(delta.MixedPatch.Economy.Replace);
        Assert.Null(changes.Bank);Assert.Null(changes.Subsidiaries);
        // A 19:00 night game shares its minute with the major stock update.
        Assert.Equal(FirstGame(before) % StockMarketState.UpdateInterval == StockMarketState.MajorPhase,changes.Stocks != null);
        Assert.Equal(new[]{"5"},changes.Stadiums!.Upsert!.Select(s => s.OwnerId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.NotNull(delta.MixedPatch.Queue);
        // An unchanged minute publishes no economy patch.
        var quiet = after.Freeze(); quiet.AdvanceOneMinute();
        Assert.Null(StateDifference.Between(MixedWire.LiveSnapshot(after,1),MixedWire.LiveSnapshot(quiet,1)).MixedPatch!.Economy);
        if (Environment.GetEnvironmentVariable("FREETRAIN_ECONOMY_OUTPUT") is {} path)
        {
            File.WriteAllBytes(path,SaveCodec.Write(before));
            File.WriteAllText(path+".before.json",JsonSerializer.Serialize<WireMessage>(live,WireJson.CreateOptions()));
            File.WriteAllText(path+".snapshot.json",JsonSerializer.Serialize<WireMessage>(MixedWire.LiveSnapshot(after,1),WireJson.CreateOptions()));
            File.WriteAllText(path+".delta.json",JsonSerializer.Serialize<WireMessage>(delta,WireJson.CreateOptions()));
        }
        // The committed web fixtures are exactly these deterministic publications.
        var fixture = Path.Combine(AppContext.BaseDirectory,"Economy/economy-v13.json");
        Assert.Equal(File.ReadAllBytes(fixture),SaveCodec.Write(before));
        Assert.Equal(File.ReadAllText(fixture+".delta.json"),JsonSerializer.Serialize<WireMessage>(delta,WireJson.CreateOptions()));
    }

    [Fact]
    public void Wire_bounds_reject_inadmissible_economies_without_truncation()
    {
        var s = Fixture(); var e = s.World.Economy!.State;
        // Encoding an inadmissible but domain-valid economy rejects instead of truncating.
        var wide = new EconomyGraph(e with { Stocks = e.Stocks! with { Businesses = Enumerable.Range(0,EconomyWire.MaximumBusinesses+1)
            .Select(i => new StockMarketBusiness("b"+i,1,Trend)).ToImmutableArray() } });
        Assert.Equal("saveTooLarge",Assert.Throws<InvalidDataException>(() => EconomyWire.Read(wide)).Message);
        var read = EconomyWire.Read(s.World.Economy)!;
        Assert.Throws<ArgumentException>(() => EconomyWire.ValidateLimits(read with { Format = 2 }));
        Assert.Throws<ArgumentException>(() => EconomyWire.ValidateLimits(read with { Stadiums = Enumerable.Repeat(read.Stadiums[0],EconomyWire.MaximumStadiums+1).ToArray() }));
        Assert.Throws<ArgumentException>(() => EconomyWire.ValidateLimits(read with { Stocks = read.Stocks! with { NextEventDays = [1,2,3] } }));
        Assert.Throws<ArgumentException>(() => EconomyWire.ValidateLimits(read with { Stocks = read.Stocks! with {
            Companies = [read.Stocks.Companies[0] with { Daily = read.Stocks.Companies[0].Daily[..30] }] } }));
        // Oversized arrays are refused from the save envelope, before deserialization.
        var node = JsonNode.Parse(SaveCodec.Write(s))!;
        var stadiums = node["mixed"]!["economy"]!["stadiums"]!.AsArray();
        for (var i = 0; i < EconomyWire.MaximumStadiums; i++) stadiums.Add(stadiums[0]!.DeepClone());
        Assert.Equal("invalidSave",Assert.Throws<InvalidDataException>(() => Read(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()))).Message);
    }

    public static TheoryData<string> Forgeries => new() { "unknown field", "missing field", "economy without queue", "format", "save12",
        "handler", "closed warning", "listed owned", "stadium host", "queue mismatch", "rate", "duplicate" };
    [Theory]
    [MemberData(nameof(Forgeries))]
    public async Task Malformed_or_forged_economy_input_rejects_and_preserves_the_current_world(string kind)
    {
        using var host = Host(Fixture());
        var original = await Save(host);
        var node = JsonNode.Parse(original)!; var economy = node["mixed"]!["economy"]!;
        switch (kind)
        {
            case "unknown field": economy["bank"]!["extra"] = 1; break;
            case "missing field": economy["bank"]!.AsObject().Remove("totalDebt"); break;
            case "economy without queue": node["mixed"]!.AsObject().Remove("queue"); break;
            case "format": economy["format"] = 2; break;
            case "save12": node["saveVersion"] = 12; break;
            case "handler": economy["bank"]!["loans"]![0]!["dueCallback"]!["handlerId"] = "economy/bank/loan/9/due"; break;
            case "closed warning": economy["bank"]!["loans"]![0]!["closed"] = true; break;
            case "listed owned": economy["subsidiaries"]!["listed"]![0]!["structureId"] = "1"; break;
            case "stadium host": economy["stadiums"]![0]!["ownerId"] = "3"; break;
            case "queue mismatch": node["clock"]!["pending"]!.AsArray().RemoveAt(0); break;
            case "rate": economy["bank"]!["loans"]![0]!["rate"] = -0.5; break;
            case "duplicate": break;
        }
        var bytes = System.Text.Encoding.UTF8.GetBytes(node.ToJsonString());
        if (kind == "duplicate") bytes = System.Text.Encoding.UTF8.GetBytes(node.ToJsonString().Replace("\"format\":1","\"format\":1,\"format\":1",StringComparison.Ordinal));
        var error = Assert.Throws<InvalidDataException>(() => host.PrepareSave(bytes));
        if (kind == "save12") Assert.Equal("incompatibleSave",error.Message);
        Assert.Equal(original,await Save(host));Assert.Equal(1,host.WorldEpoch);
    }

    [Fact]
    public async Task Economy_quotes_are_read_only_and_investment_enforces_roles_quotes_receipts_and_FIFO()
    {
        using var host = Host(Fixture());
        var before = host.Snapshot(); var original = await Save(host);
        var observer = new ParticipantContext("viewer",ParticipantRole.Observer); var op = new ParticipantContext("operator",ParticipantRole.Operator);
        host.RegisterParticipant(observer); host.RegisterParticipant(op);
        var e = Fixture().World.Economy!.State;
        // Inspection of every family; no booking, mutation or draw.
        var subsidiary = host.PreviewEconomy(Query(before,"subsidiary","2"));
        Assert.Equal(123_456_789,subsidiary.Amount);Assert.True(subsidiary.Subsidiary!.Listed);Assert.False(subsidiary.Subsidiary.Owned);
        Assert.False(host.PreviewEconomy(Query(before,"subsidiary","1")).Subsidiary!.Listed);
        var loan = host.PreviewEconomy(Query(before,"loan",e.Bank.Loans[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(BankTimers.AmountDue(e.Bank.Loans[0]),loan.Amount);Assert.Null(loan.Reason);
        var deposit = host.PreviewEconomy(Query(before,"deposit",e.Bank.Deposits[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(500_000+BankTimers.InterestDue(500_000,0.0025,365*Day),deposit.Amount);
        Assert.Equal(12_345,host.PreviewEconomy(Query(before,"company","1001")).Amount);
        var quote = Query(before,"stadium","5");
        var stadium = host.PreviewEconomy(quote);
        Assert.Equal(StadiumSeason.UpkeepCost,stadium.Amount);Assert.Equal(StadiumSeason.InitialLevel,stadium.Stadium!.Strength);
        Assert.Equal(original,await Save(host));
        // Unknown, non-canonical or absent subjects.
        Assert.Throws<ArgumentException>(() => host.PreviewEconomy(Query(before,"bond","1")));
        Assert.Throws<ArgumentException>(() => host.PreviewEconomy(Query(before,"stadium","05")));
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.PreviewEconomy(Query(before,"stadium","4"))).Message);
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.PreviewEconomy(quote with { ExpectedMinute = before.Tick+1 })).Message);
        Assert.Throws<ArgumentException>(() => host.PreviewEconomy(quote with { ExpectedContentVersion = "unknown" }));
        // Observers stay read-only; the cost is the quote; actions are closed.
        Assert.Equal("notAuthorized",Assert.IsType<RejectedMessage>(await Send(host,new InvestStadiumCommand(quote,"reinforce",StadiumSeason.UpkeepCost),observer)).Code);
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new InvestStadiumCommand(quote,"reinforce",StadiumSeason.UpkeepCost-1),op)).Code);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Send(host,new InvestStadiumCommand(quote,"bribe",StadiumSeason.UpkeepCost),op)).Code);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Send(host,new InvestStadiumCommand(quote with { Subject = "loan" },"reinforce",StadiumSeason.UpkeepCost),op)).Code);
        Assert.Equal(original,await Save(host));
        // A clock tick alone keeps the quote: its amount and outcome did not change.
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var cash = host.Snapshot().Cash;
        var first = host.Enqueue(op,new("invest",1,new InvestStadiumCommand(quote,"reinforce",StadiumSeason.UpkeepCost)));
        var second = host.Enqueue(op,new("again",1,new InvestStadiumCommand(quote,"reinforce",StadiumSeason.UpkeepCost))); host.Pump(0);
        Assert.IsType<AcceptedMessage>(await first);Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await second).Code);
        var a = host.Snapshot(); var b = host.Snapshot();
        Assert.Equal(JsonSerializer.Serialize(a,WireJson.CreateOptions()),JsonSerializer.Serialize(b,WireJson.CreateOptions()));
        Assert.Equal(cash-StadiumSeason.UpkeepCost,a.Cash);
        Assert.Equal(StadiumSeason.InitialLevel+10,a.Mixed!.Economy!.Stadiums[0].Strength);
        var receipt = a.Mixed.Accounts.Transactions[^1];
        Assert.Equal((EconomyOperations.StadiumReinforce,AccountGenre.SoccerTeam.SourceId(),StadiumSeason.UpkeepCost),(receipt.Operation,receipt.Genre,receipt.Expenditure));
        Assert.Equal(a.Mixed.GeometryRevision,receipt.WorldRevision);
        // Publicize on a fresh quote: an Owner spends too.
        var fresh = Query(a,"stadium","5"); host.PreviewEconomy(fresh);
        Assert.IsType<AcceptedMessage>(await Send(host,new InvestStadiumCommand(fresh,"publicize",StadiumSeason.UpkeepCost)));
        Assert.Equal(StadiumSeason.InitialLevel+10,host.Snapshot().Mixed!.Economy!.Stadiums[0].Popularity);
        // The delta between the two peers' bases carries the stadium row and the journal.
        var delta = StateDifference.Between(MixedWire.LiveSnapshot(Read(original),1),host.LiveSnapshot());
        Assert.NotNull(delta.MixedPatch!.Economy!.Changes!.Stadiums);
        var saved = await Save(host); Assert.Equal(saved,SaveCodec.Write(Read(saved)));
        var load = host.LoadSave(saved,1,new("owner")); host.Pump(0); await load;
        Assert.Equal("staleEpoch",Assert.IsType<RejectedMessage>(await Send(host,new InvestStadiumCommand(fresh,"reinforce",StadiumSeason.UpkeepCost),op)).Code);
    }

    [Fact]
    public async Task Worlds_without_economy_offer_no_economic_authority()
    {
        var railway = SaveCodec.ReadWorld(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Saves/mixed-v13.json")),
            TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        using var host = Host(railway);
        var s = host.Snapshot(); var query = Query(s,"stadium","5");
        Assert.Equal("operationUnavailable",Assert.Throws<InvalidOperationException>(() => host.PreviewEconomy(query)).Message);
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(host,new InvestStadiumCommand(query,"reinforce",StadiumSeason.UpkeepCost))).Code);
        Assert.Null(s.Mixed!.Economy);
        Assert.Null(JsonNode.Parse(await Save(host))!["mixed"]!["economy"]);
    }
}
