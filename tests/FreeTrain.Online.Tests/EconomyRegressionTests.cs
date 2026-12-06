using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P8-24: cross-tool, multiplayer and rollback regression for the economy, on the
// P8-05 economy world (a stadium on its host, a loan, a renewing deposit, the
// stock market and two listed companies) with short bank terms so that every one
// of the eleven economy callback kinds fires within a few game weeks.
public class EconomyRegressionTests(ITestOutputHelper output)
{
    const long Day = GameTime.Day;
    static RailwayProfile Rail => RailwayProfiles.Bundled;

    // The economy fixture's production kernel with explicit bank terms. The loan's
    // warning runs `warning` minutes in and the loan falls due 30 days later; the
    // deposit matures after `deposit` days.
    internal static MixedSessionState World(long warning = 20, long deposit = 45, EconomyScheduledCallback? economyCallback = null)
    {
        var world = EconomyStateTests.CityWorld();
        var built = EconomyPersistenceTests.Built;
        var clock = Clock.Restore(new(built, 1, []), null, h => EconomyHandlers.IsEconomy(h) ? () => { } : null);
        var random = new RandomStreams(73);
        var (stadium, completed) = StadiumSeason.Open(5, 40_000, 330_000_000, clock, random["stadium"]);
        var (bank, borrowed) = BankTimers.OpenLoan(BankState.Empty, 1_000_000, BankTimers.WarningLead + warning, clock);
        (bank, var deposited) = BankTimers.OpenDeposit(bank, 500_000, deposit * Day, clock);
        var stocks = StockEconomy.Create(world.Profile.StockMarket!, clock, StockDraws.From(random));
        var first = stocks.Companies[0];
        stocks = stocks with { Companies = stocks.Companies.SetItem(0, first with { Owned = 100, InMarket = Math.Min(first.InMarket, first.Total - 100), MoneySpent = 1_234_567 }) };
        var economy = new EconomyState(new([new(2, built), new(3, built)], []), bank, stocks, [stadium]);
        var construction = StadiumTestHosts.ReplaceEconomy(new MixedConstructionState(world), new(economy),
            [.. completed, .. borrowed, .. deposited], clock.Time, EconomyOperations.StadiumCompletion);
        var t = world.Terrain;
        var provenance = TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name,
            new(t.Space.HorizontalSize, t.Space.VerticalSize, t.Space.Levels), t.WaterLevel));
        return new(construction, provenance, clock: clock.Capture(), random: random.Capture(), revision: construction.World.Revision,
            economyCallback: economyCallback);
    }

    static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    static readonly ParticipantContext Owner = new("owner"),
        First = new("operator-1", ParticipantRole.Operator, "operator-1-connection"),
        Second = new("operator-2", ParticipantRole.Operator, "operator-2-connection"),
        Viewer = new("viewer", ParticipantRole.Observer, "viewer-connection");
    static SessionHost Host(MixedSessionState s) => new(s, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    static MixedSessionState Open(byte[] b) => SaveCodec.ReadWorld(b, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static async Task<byte[]> Save(SessionHost h) { var t = h.CaptureSave(); h.Pump(0); return await t; }
    static async Task<WireMessage> Send(SessionHost h, CommandPayload p, ParticipantContext? who = null)
    { var t = h.Enqueue(who ?? Owner, new(Guid.NewGuid().ToString(), h.WorldEpoch, p)); h.Pump(0); return await t; }
    static string Rejected(WireMessage m) => Assert.IsType<RejectedMessage>(m).Code;
    static EconomyQuery Quote(SnapshotMessage s, string subject, string id) => new(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, subject, id);

    // Friday 10:30: the bank and the stock market are open; the 19:00 game is ahead.
    static MixedSessionState Trading()
    {
        var s = World();
        var target = EconomyPersistenceTests.Built + 4 * 60;
        while (s.Clock.Time.AbsoluteMinute < target) s.AdvanceOneMinute();
        return s;
    }

    // ---- Scenes: the clean world's first occurrence of every callback kind -------------

    // For each economy callback kind: the minute at which it first runs, the save at
    // the last minute before it, and a save up to an hour earlier.
    static readonly EconomyHandlerKind[] Kinds = Enum.GetValues<EconomyHandlerKind>().Where(k => k != EconomyHandlerKind.Unknown).ToArray();
    sealed record Scene(long Minute, byte[] Last, long EarlyMinute, byte[] Early);
    static readonly Lazy<Dictionary<EconomyHandlerKind, Scene>> Scenes = new(() =>
    {
        var s = World(); var found = new Dictionary<EconomyHandlerKind, Scene>(); var early = new Dictionary<EconomyHandlerKind, (long, byte[])>();
        for (var i = 0; i < 600_000 && found.Count < Kinds.Length; i++)
        {
            var now = s.Clock.Time.AbsoluteMinute;
            foreach (var group in s.Clock.Capture().Pending.Where(a => EconomyHandlers.IsEconomy(a.HandlerId))
                .GroupBy(a => EconomyHandlers.Parse(a.HandlerId).Kind))
            {
                if (found.ContainsKey(group.Key)) continue;
                var due = group.Min(a => a.DueMinute);
                if (due - now <= 60 && !early.ContainsKey(group.Key)) early[group.Key] = (now, SaveCodec.Write(s));
                if (due - now == 1) found[group.Key] = new(due, SaveCodec.Write(s), early[group.Key].Item1, early[group.Key].Item2);
            }
            s.AdvanceOneMinute();
        }
        return found;
    });

    [Fact]
    public void The_clean_world_runs_every_economy_callback_kind_within_its_second_year()
    {
        var scenes = Scenes.Value;
        Assert.Equal(Kinds.Order(), scenes.Keys.Order());
        foreach (var (kind, scene) in scenes.OrderBy(x => x.Value.Minute))
            output.WriteLine($"{kind} first runs at {new GameTime(scene.Minute)}");
        // The 19:00 game shares its minute with the major stock update.
        Assert.Equal(StockMarketState.MajorPhase, scenes[EconomyHandlerKind.GamePlay].Minute % StockMarketState.UpdateInterval);
    }

    // ---- Injected late failures --------------------------------------------------------

    // The real handler runs (its bookings, state change and draws), then fails.
    static EconomyScheduledCallback Fail(EconomyHandlerKind kind, long? minute, Action<MixedConstructionState, MixedConstructionState> ran) =>
        (state, clock, random, handler) =>
        {
            if (EconomyHandlers.Parse(handler).Kind != kind || minute is { } m && clock.Time.AbsoluteMinute != m) return null;
            ran(state, EconomyScheduler.Dispatch(state, clock, random, handler, null));
            throw new OverflowException("Injected after " + handler);
        };
    static MixedSessionState Read(byte[] bytes, EconomyScheduledCallback? fault = null) =>
        SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve, economyCallback: fault).Mixed!;
    static string WithoutRevision(byte[] save) { var n = JsonNode.Parse(save)!.AsObject(); n.Remove("revision"); return n.ToJsonString(); }

    public static IEnumerable<object[]> Faults() => Enum.GetValues<EconomyHandlerKind>().Where(k => k != EconomyHandlerKind.Unknown)
        .Select(k => new object[] { k.ToString() });

    [Theory, MemberData(nameof(Faults))]
    public async Task A_failure_after_each_economy_callback_rolls_back_the_whole_minute_at_the_first_affected_minute(string name)
    {
        var kind = Enum.Parse<EconomyHandlerKind>(name); var scene = Scenes.Value[kind];
        // The 19:00 minute holds the first game and the major stock update, whose
        // registration order puts the update first: fail the second callback, so
        // that the first one's bookings and draws are discarded with it.
        var changed = false;
        var fault = Fail(kind, scene.Minute, (before, after) => changed = !ReferenceEquals(before.World.Economy, after.World.Economy));
        await Rollback(kind.ToString(), scene, fault, () => changed, HaltReasons.MinuteRejected);
    }

    async Task Rollback(string label, Scene scene, EconomyScheduledCallback fault, Func<bool> ran, string reason)
    {
        var clean = Read(scene.Early); var faulty = Read(scene.Early, fault);
        // The injected dispatcher is transparent until the affected minute.
        while (clean.Clock.Time.AbsoluteMinute < scene.Minute - 1)
        {
            Assert.Equal(SaveCodec.Write(clean), SaveCodec.Write(faulty));
            clean.AdvanceOneMinute(); faulty.AdvanceOneMinute();
        }
        var saved = SaveCodec.Write(faulty); var world = faulty.World; Assert.Equal(saved, SaveCodec.Write(clean));
        Assert.Equal(WithoutRevision(scene.Last), WithoutRevision(saved));
        Assert.False(ran());
        var error = Assert.Throws<OverflowException>(faulty.AdvanceOneMinute);
        output.WriteLine($"{label} failed minute {scene.Minute} ({new GameTime(scene.Minute)}): {error.Message}");
        Assert.True(ran());
        clean.AdvanceOneMinute();
        Assert.NotEqual(saved, SaveCodec.Write(clean));   // the clean minute really does work
        // The complete pre-minute state remains and the failure is repeatable.
        Assert.Same(world, faulty.World); Assert.Equal(saved, SaveCodec.Write(faulty));
        Assert.Equal(scene.Minute - 1, faulty.Clock.Time.AbsoluteMinute);
        Assert.Throws<OverflowException>(faulty.AdvanceOneMinute); Assert.Equal(saved, SaveCodec.Write(faulty));
        // Without the fault the same saved minute continues exactly like the clean run.
        var resumed = Read(saved); resumed.AdvanceOneMinute(); Assert.Equal(SaveCodec.Write(clean), SaveCodec.Write(resumed));
        await Hosted(saved, fault, reason);
    }

    // Through the host the failed minute rejects Step, halts Run without advancing,
    // and leaves quotes, commands and saves usable.
    static async Task Hosted(byte[] saved, EconomyScheduledCallback? fault, string reason)
    {
        using var h = Host(Read(saved, fault));
        var snapshot = h.Snapshot();
        var step = Assert.IsType<RejectedMessage>(await Send(h, new StepCommand()));
        Assert.Equal(("operationUnavailable", reason), (step.Code, step.Arguments!["reason"]));
        Assert.Equal(saved, await Save(h)); Assert.Equal(snapshot.Revision, h.Snapshot().Revision);
        Assert.IsType<AcceptedMessage>(await Send(h, new RunCommand()));
        h.Pump(1);
        var halted = h.Snapshot();
        Assert.True(halted.Paused); Assert.Equal(snapshot.Tick, halted.Tick); Assert.Equal(reason, halted.HaltReason);
        Assert.Equal(WithoutRevision(saved), WithoutRevision(await Save(h)));
        // The failing minute does not block the owner's commands at its minute.
        var q = Quote(halted, "stadium", "5"); h.PreviewEconomy(q);
        Assert.IsType<AcceptedMessage>(await Send(h, new InvestStadiumCommand(q, "reinforce", StadiumSeason.UpkeepCost)));
        Assert.Equal(snapshot.Tick, h.Snapshot().Tick);
        Assert.Equal(EconomyOperations.StadiumReinforce, h.Snapshot().Mixed!.Accounts.Transactions[^1].Operation);
    }

    [Fact]
    public async Task A_failure_in_the_second_callback_of_the_game_minute_discards_the_first_ones_bookings_and_draws()
    {
        // 19:00: the game (its fixed cost and gate, one draw stream), then the major
        // stock update, which fails: the game's effects go with it.
        var scene = Scenes.Value[EconomyHandlerKind.GamePlay]; var changed = false;
        var order = new List<string>();
        var clean = Read(scene.Last, (_, _, _, h) => { order.Add(h); return null; }); clean.AdvanceOneMinute();
        Assert.Equal(["economy/stadium/5/game/1/play", EconomyHandlers.StockMajor], order);
        Assert.Equal(2, clean.Construction.Accounts.Transactions.Count(t => t.Operation == EconomyOperations.StadiumGame)); // cost and gate
        var was = Read(scene.Last).Random.Capture().Streams.ToDictionary(x => x.Id, x => x.State.Index);
        Assert.Contains(clean.Random.Capture().Streams, x => x.Id == "stadium" && x.State.Index != was[x.Id]);
        var fault = Fail(EconomyHandlerKind.StockMajor, scene.Minute, (_, _) => changed = true);
        await Rollback("stock update after the game", scene, fault, () => changed, HaltReasons.MinuteRejected);
    }

    // ---- A game gate that leaves Int64 -------------------------------------------------

    [Fact]
    public async Task A_game_gate_that_would_leave_Int64_halts_with_moneyLimit_and_rolls_back_the_minute()
    {
        var scene = Scenes.Value[EconomyHandlerKind.GamePlay];
        // Opening cash chosen so that, after the game's fixed cost, the gate exceeds Int64 by one.
        var probe = Read(scene.Last); var at = probe.Freeze(); var last = probe.Construction.Accounts.Transactions[^1].Sequence;
        probe.AdvanceOneMinute();
        var game = probe.Construction.Accounts.Transactions.Where(t => t.Sequence > last && t.Operation == EconomyOperations.StadiumGame).ToArray();
        Assert.Equal([40_000_000L, 0L], game.Select(t => t.Expenditure)); Assert.True(game[1].Revenue > 0);
        var accounts = new ConstructionAccounts(checked(long.MaxValue - game[1].Revenue + 1 + game[0].Expenditure), at.Construction.Accounts.Settings);
        var rich = new MixedSessionState(new(at.World, accounts), at.Provenance, at.ConstructionMode, at.Clock.Capture(), at.Paused,
            at.Random.Capture(), at.Revision);
        var saved = SaveCodec.Write(rich); var world = rich.World;
        Assert.Throws<MoneyLimitException>(rich.AdvanceOneMinute);
        Assert.Same(world, rich.World); Assert.Equal(saved, SaveCodec.Write(rich));
        Assert.Throws<MoneyLimitException>(rich.AdvanceOneMinute);
        await Hosted(saved, null, HaltReasons.MoneyLimit);
    }

    // ---- Roles, concurrent commands and stale quotes -----------------------------------

    sealed class Room : IDisposable
    {
        public SessionHost Host { get; }
        public NetworkSession Network { get; }
        public NetworkSession.Peer Owner, One, Two, Viewer;
        public Room(MixedSessionState state)
        {
            Host = EconomyRegressionTests.Host(state);
            Network = new(new(), hostFactory: (_, _) => Host);
            Owner = Network.Connect(Now, EconomyRegressionTests.Owner)!; One = Network.Connect(Now, First)!;
            Two = Network.Connect(Now, Second)!; Viewer = Network.Connect(Now, EconomyRegressionTests.Viewer)!;
        }
        public async Task<WireMessage> Submit(NetworkSession.Peer peer, string id, CommandPayload payload, long? epoch = null)
        { var t = Network.Submit(peer, new(id, epoch ?? Host.WorldEpoch, payload), Now); Network.Tick(Now); return await t; }
        public SnapshotMessage Snapshot => Host.Snapshot();
        public EconomyQuery Quoted(string subject, string id) { var q = Quote(Host.Snapshot(), subject, id); Host.PreviewEconomy(q); return q; }
        public void Dispose() => Host.Dispose();
    }
    static string Json(object value) => JsonSerializer.Serialize(value, WireJson.CreateOptions());

    [Fact]
    public async Task Observers_cannot_write_in_any_economy_family_and_Operators_cannot_change_the_shared_bankruptcy_rule()
    {
        using var r = new Room(Trading()); var s = r.Snapshot; var economy = s.Mixed!.Economy!;
        var bank = r.Quoted("bank", "1"); var company = r.Quoted(SessionHost.EconomyCompany, economy.Stocks!.Companies[3].Id);
        var subsidiary = r.Quoted("subsidiary", "2"); var stadium = r.Quoted("stadium", "5");
        var rename = economy.Stadiums.Single();
        var writes = new (string, CommandPayload)[]
        {
            ("borrow", new BorrowBankCommand(bank, 1, 1_000_000)), ("deposit", new DepositBankCommand(bank, 1, 1_000_000)),
            ("repay", new RepayBankCommand(bank, [economy.Bank.Loans[0].Id], 1_000)),
            ("cancel", new CancelDepositCommand(bank, [economy.Bank.Deposits[0].Id], "atMaturity", 0)),
            ("stock", new TradeStockCommand(company, "buy", 1, r.Host.PreviewEconomy(company).Amount)),
            ("subsidiary", new TradeSubsidiaryCommand(subsidiary, "buy", r.Host.PreviewEconomy(subsidiary).Amount)),
            ("invest", new InvestStadiumCommand(stadium, "reinforce", StadiumSeason.UpkeepCost)),
            ("rename", new RenameStadiumCommand(rename.OwnerId, rename.StadiumName, rename.TeamName, "Riverside Park", "Riverside FC")),
            ("bankruptcy", new ConfigureBankruptcyCommand(10_000_000_000, 100_000_000_000)),
        };
        var before = await Save(r.Host);
        // Observers are refused at the network and at the host; nothing is booked.
        foreach (var (name, payload) in writes)
        {
            Assert.Equal("notAuthorized", Rejected(await r.Submit(r.Viewer, "viewer-" + name, payload)));
            Assert.Equal("notAuthorized", Rejected(await Send(r.Host, payload, r.Viewer.Participant)));
        }
        // Operators may trade but the bankruptcy increment is the Owner's alone.
        Assert.Equal("notAuthorized", Rejected(await r.Submit(r.One, "operator-bankruptcy", writes[^1].Item2)));
        Assert.Equal("notAuthorized", Rejected(await Send(r.Host, writes[^1].Item2, r.One.Participant)));
        Assert.Equal(before, await Save(r.Host));
        foreach (var (name, payload) in writes[..^1].Where(w => w.Item1 is "invest" or "rename"))
            Assert.IsType<AcceptedMessage>(await r.Submit(r.Two, "operator-" + name, payload));
        // The Owner's increment applies; the same expected value is then stale.
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Owner, "owner-bankruptcy", writes[^1].Item2));
        Assert.Equal(100_000_000_000, r.Host.LiveSnapshot().LiveMixed!.BankruptcyIncrement);
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.Owner, "owner-bankruptcy-again", writes[^1].Item2)));
    }

    [Fact]
    public async Task Concurrent_trades_in_every_family_apply_once_in_FIFO_order_and_unrelated_quotes_survive_each_other()
    {
        using var r = new Room(Trading()); var s = r.Snapshot; var economy = s.Mixed!.Economy!;
        var target = economy.Stocks!.Companies[3]; var units = target.InMarket / 10;
        var bank = r.Quoted("bank", "1"); var company = r.Quoted(SessionHost.EconomyCompany, target.Id);
        var subsidiary = r.Quoted("subsidiary", "2"); var stadium = r.Quoted("stadium", "5");
        var price = r.Host.PreviewEconomy(company).Amount; var subscription = r.Host.PreviewEconomy(subsidiary).Amount;
        var before = r.Snapshot; var live = r.Host.LiveSnapshot(); var journal = before.Mixed!.Accounts.Transactions.Length;
        // One boundary, eight commands from three roles, every quote read before any of them ran.
        (NetworkSession.Peer Peer, string Id, CommandPayload Payload, bool Accepted)[] queue =
        [
            (r.One, "borrow", new BorrowBankCommand(bank, 1, 1_000_000), true),
            (r.Two, "deposit", new DepositBankCommand(bank, 1, 1_000_000), false),                    // the bank's limit moved
            (r.Owner, "buy", new TradeStockCommand(company, "buy", units, price), true),
            (r.One, "buy-again", new TradeStockCommand(company, "buy", units, price), false),         // the price moved
            (r.Two, "company", new TradeSubsidiaryCommand(subsidiary, "buy", subscription), true),
            (r.Owner, "company-again", new TradeSubsidiaryCommand(subsidiary, "buy", subscription), false), // already owned
            (r.One, "reinforce", new InvestStadiumCommand(stadium, "reinforce", StadiumSeason.UpkeepCost), true),
            (r.Two, "publicize", new InvestStadiumCommand(stadium, "publicize", StadiumSeason.UpkeepCost), false), // the consumed review
        ];
        var results = queue.Select(c => Network_Submit(r, c.Peer, c.Id, c.Payload)).ToArray();
        r.Network.Tick(Now);
        foreach (var (command, task) in queue.Zip(results))
        {
            var result = await task;
            if (command.Accepted) Assert.IsType<AcceptedMessage>(result);
            else Assert.Equal("staleRevision", Rejected(result));
        }
        var after = r.Snapshot;
        // Exactly the four accepted effects, once each, in FIFO order.
        Assert.Equal([EconomyOperations.BankBorrow, EconomyOperations.StockBuy, EconomyOperations.SubsidiaryBuy, EconomyOperations.StadiumReinforce],
            after.Mixed!.Accounts.Transactions.Skip(journal).Select(t => t.Operation));
        Assert.Equal(before.Cash + 1_000_000 - StockTrading.BuyTotal(target.Price, units) - subscription - StadiumSeason.UpkeepCost, after.Cash);
        var delta = StateDifference.Between(live, r.Host.LiveSnapshot()).MixedPatch!.Economy!;
        Assert.Null(delta.Replace);
        Assert.NotNull(delta.Changes!.Bank); Assert.NotNull(delta.Changes.Stocks); Assert.NotNull(delta.Changes.Subsidiaries);
        Assert.Equal([5L], delta.Changes.Stadiums!.Upsert!.Select(x => x.OwnerId));
        Assert.DoesNotContain(after.Mixed.Economy!.Subsidiaries.Listed, l => l.StructureId == 2);
        Assert.Equal(units, after.Mixed.Economy.Stocks!.Companies[3].Owned);
        Assert.Equal(1_000_000 + economy.Bank.TotalDebt, after.Mixed.Economy.Bank.TotalDebt);
        // Two snapshots of one revision serialize identically for every peer.
        Assert.Equal(Json(r.Snapshot), Json(r.Snapshot));
        // The review of a family nobody traded survives; the stale ones renew and book once.
        var renewed = r.Quoted("bank", "1");
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Two, "deposit-renewed", new DepositBankCommand(renewed, 1, 1_000_000)));
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.Two, "deposit-renewed-again", new DepositBankCommand(renewed, 1, 1_000_000))));
        Assert.Equal(EconomyOperations.BankDeposit, r.Snapshot.Mixed!.Accounts.Transactions[^1].Operation);
        Assert.Equal(journal + 5, r.Snapshot.Mixed.Accounts.Transactions.Length);
    }
    static Task<WireMessage> Network_Submit(Room r, NetworkSession.Peer peer, string id, CommandPayload payload) =>
        r.Network.Submit(peer, new(id, r.Host.WorldEpoch, payload), Now);

    // Each Step is its own request: a repeated id would replay the first receipt.
    static async Task Step(Room r, int minutes, string tag)
    {
        for (var i = 0; i < minutes; i++)
            Assert.IsType<AcceptedMessage>(await r.Submit(r.Owner, $"{tag}-{r.Snapshot.Tick}", new StepCommand()));
    }

    [Fact]
    public async Task Quotes_survive_clock_only_changes_and_go_stale_with_the_price_update_and_the_close()
    {
        using var r = new Room(Trading()); var economy = r.Snapshot.Mixed!.Economy!; var target = economy.Stocks!.Companies[3];
        EconomyQuery[] quotes() => [r.Quoted("bank", "1"), r.Quoted(SessionHost.EconomyCompany, target.Id), r.Quoted("subsidiary", "3"), r.Quoted("stadium", "5")];
        var held = quotes();
        long Price(EconomyQuery q) => r.Host.PreviewEconomy(q).Amount;
        var (price, subscription) = (Price(held[1]), Price(held[2]));
        // A quiet minute moves only the clock: all four families still book on their reviews.
        await Step(r, 1, "quiet");
        Assert.IsType<AcceptedMessage>(await r.Submit(r.One, "borrow", new BorrowBankCommand(held[0], 1, 1_000_000)));
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Two, "buy", new TradeStockCommand(held[1], "buy", 1, price)));
        Assert.IsType<AcceptedMessage>(await r.Submit(r.One, "company", new TradeSubsidiaryCommand(held[2], "buy", subscription)));
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Two, "reinforce", new InvestStadiumCommand(held[3], "reinforce", StadiumSeason.UpkeepCost)));
        // Held across the 13:00 update the share price moves and the review is stale; the bank's is not.
        held = quotes(); price = Price(held[1]); var counter = r.Host.PreviewEconomy(held[0]).Bank!;
        while (new GameTime(r.Snapshot.Tick).HourOfDay < 13) await Step(r, 1, "to-13");
        Assert.NotEqual(price, r.Snapshot.Mixed!.Economy!.Stocks!.Companies[3].Price);
        var before = await Save(r.Host);
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.Two, "sell", new TradeStockCommand(held[1], "buy", 1, price))));
        Assert.Equal(before, await Save(r.Host));
        Assert.IsType<AcceptedMessage>(await r.Submit(r.One, "deposit", new DepositBankCommand(held[0], 1, 1_000_000)));
        // Held across the 17:00 close both reviews are stale; renewed ones say why they cannot book.
        held = quotes(); var closing = r.Host.PreviewEconomy(held[1]).Amount;
        while (new GameTime(r.Snapshot.Tick).HourOfDay < 17) await Step(r, 1, "to-17");
        before = await Save(r.Host);
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.One, "late-buy", new TradeStockCommand(held[1], "buy", 1, closing))));
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.One, "late-borrow", new BorrowBankCommand(held[0], 1, 1_000))));
        var after = quotes();
        Assert.Equal("operationUnavailable", r.Host.PreviewEconomy(after[0]).Reason);
        Assert.Equal("operationUnavailable", r.Host.PreviewEconomy(after[1]).Reason);
        Assert.Equal("operationUnavailable", Rejected(await r.Submit(r.Two, "closed-buy", new TradeStockCommand(after[1], "buy", 1, r.Host.PreviewEconomy(after[1]).Amount))));
        Assert.Equal(before, await Save(r.Host));
        // The stadium and the subsidiary market have no hours: they still trade.
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Two, "late-publicize", new InvestStadiumCommand(after[3], "publicize", StadiumSeason.UpkeepCost)));
    }

    [Fact]
    public async Task A_lost_receipt_is_replayed_by_identity_never_executed_twice_even_after_the_market_has_closed()
    {
        using var r = new Room(Trading()); var economy = r.Snapshot.Mixed!.Economy!; var target = economy.Stocks!.Companies[3]; var units = target.InMarket / 10;
        var company = r.Quoted(SessionHost.EconomyCompany, target.Id); var bank = r.Quoted("bank", "1");
        var buy = new TradeStockCommand(company, "buy", units, r.Host.PreviewEconomy(company).Amount);
        var borrow = new BorrowBankCommand(bank, 1, 1_000_000);
        var accepted = await r.Submit(r.Owner, "buy-1", buy); var lent = await r.Submit(r.One, "borrow-1", borrow);
        Assert.IsType<AcceptedMessage>(accepted); Assert.IsType<AcceptedMessage>(lent);
        var booked = await Save(r.Host); var journal = r.Snapshot.Mixed!.Accounts.Transactions.Length;
        // The acknowledgements never arrived: both peers reconnect and retry the identical receipts.
        r.Network.Disconnect(r.Owner, Now); r.Network.Disconnect(r.One, Now);
        r.Owner = r.Network.Connect(Now, Owner)!; r.One = r.Network.Connect(Now, First)!;
        Assert.Equal(accepted, await r.Submit(r.Owner, "buy-1", buy)); Assert.Equal(lent, await r.Submit(r.One, "borrow-1", borrow));
        Assert.Equal("requestConflict", Rejected(await r.Submit(r.Owner, "buy-1", buy with { Amount = units + 1 })));
        Assert.Equal("requestConflict", Rejected(await r.Submit(r.One, "borrow-1", new StepCommand())));
        Assert.Equal(booked, await Save(r.Host));
        // The outcome stays ambiguous for the client until a retry: after the 13:00 update and the
        // 17:00 close, the original acceptance is still what it receives, and nothing else is booked.
        while (new GameTime(r.Snapshot.Tick).HourOfDay < 17) await Step(r, 1, "wait");
        var late = await Save(r.Host);
        Assert.Equal(accepted, await r.Submit(r.Owner, "buy-1", buy)); Assert.Equal(lent, await r.Submit(r.One, "borrow-1", borrow));
        Assert.Equal(late, await Save(r.Host));
        Assert.Equal(journal, r.Snapshot.Mixed!.Accounts.Transactions.Length);
        Assert.Single(r.Snapshot.Mixed.Economy!.Bank.Loans, l => l.Id >= economy.Bank.NextAssetId);
        // A new request for the same review is a different command: stale, refused, unbooked.
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.Owner, "buy-2", buy)));
        Assert.Equal("staleRevision", Rejected(await r.Submit(r.One, "borrow-2", borrow)));
        Assert.Equal(late, await Save(r.Host));
    }

    [Fact]
    public async Task Cold_rejoin_equals_the_live_economy_and_world_replacement_fences_every_quote_and_receipt()
    {
        using var r = new Room(Trading()); var epoch = r.Host.WorldEpoch; var baseline = await Save(r.Host);
        var economy = r.Snapshot.Mixed!.Economy!; var target = economy.Stocks!.Companies[3];
        var bank = r.Quoted("bank", "1"); var company = r.Quoted(SessionHost.EconomyCompany, target.Id); var stadium = r.Quoted("stadium", "5");
        var borrow = new BorrowBankCommand(bank, 3, 2_000_000);
        Assert.IsType<AcceptedMessage>(await r.Submit(r.One, "borrow", borrow));
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Two, "buy", new TradeStockCommand(company, "buy", target.InMarket / 10, r.Host.PreviewEconomy(company).Amount)));
        Assert.IsType<AcceptedMessage>(await r.Submit(r.Owner, "reinforce", new InvestStadiumCommand(stadium, "reinforce", StadiumSeason.UpkeepCost)));
        await Step(r, 5, "advance");
        // A rejoining Observer is served the committed economy exactly: a cold host from the saved bytes agrees.
        r.Network.Disconnect(r.Viewer, Now); r.Viewer = r.Network.Connect(Now, Viewer)!;
        var traded = await Save(r.Host);
        using (var cold = Host(Read(traded)))
        {
            Assert.Equal(Json(r.Snapshot.Mixed!.Economy!), Json(cold.Snapshot().Mixed!.Economy!));
            Assert.Equal(Json(r.Snapshot.Mixed.Queue!), Json(cold.Snapshot().Mixed!.Queue!));
            Assert.Equal(Json(r.Snapshot.Mixed.Accounts), Json(cold.Snapshot().Mixed!.Accounts));
            Assert.Equal((r.Snapshot.Tick, r.Snapshot.Cash), (cold.Snapshot().Tick, cold.Snapshot().Cash));
            Assert.Equal(traded, await Save(cold));
        }
        Assert.Equal("notAuthorized", Rejected(await r.Submit(r.Viewer, "viewer-borrow", borrow)));
        // The Owner replaces the world with the earlier save: a new epoch fences the old receipt and every old review.
        var load = r.Host.LoadSave(baseline); r.Host.Pump(0, Now); await load;
        Assert.Equal(epoch + 1, r.Host.WorldEpoch);
        Assert.Equal("staleEpoch", Rejected(await r.Submit(r.One, "borrow", borrow, epoch)));
        Assert.Equal("staleEpoch", Rejected(await r.Submit(r.One, "borrow-new-id", borrow)));
        Assert.Equal("staleEpoch", Rejected(await r.Submit(r.Two, "buy-new-id", new TradeStockCommand(company, "buy", 1, 1))));
        Assert.Equal("staleEpoch", Rejected(await r.Submit(r.Owner, "reinforce-new-id", new InvestStadiumCommand(stadium, "reinforce", StadiumSeason.UpkeepCost))));
        Assert.Equal(baseline, await Save(r.Host));
        // Sixty minutes later the replaced world equals an untouched reopen of the same save.
        using var copy = Host(Read(baseline));
        for (var i = 0; i < 60; i++)
        {
            Assert.IsType<AcceptedMessage>(await r.Submit(r.Owner, $"after-{i}", new StepCommand()));
            Assert.IsType<AcceptedMessage>(await Send(copy, new StepCommand()));
        }
        Assert.Equal(await Save(copy), await Save(r.Host));
    }

    [Fact]
    public async Task Trades_that_would_leave_Int64_are_refused_with_moneyLimit_and_change_nothing()
    {
        var s = Trading(); var target = s.World.Economy!.State.Stocks!.Companies[0];
        var rich = new MixedSessionState(new(s.World, new ConstructionAccounts(long.MaxValue - 1)), s.Provenance, s.ConstructionMode,
            s.Clock.Capture(), s.Paused, s.Random.Capture(), s.Revision);
        using var h = Host(rich); var snapshot = h.Snapshot(); var before = await Save(h);
        var bank = Quote(snapshot, "bank", "1"); var company = Quote(snapshot, SessionHost.EconomyCompany, target.Id);
        h.PreviewEconomy(bank); var price = h.PreviewEconomy(company).Amount;
        var deposit = snapshot.Mixed!.Economy!.Bank.Deposits[0];
        CommandPayload[] earning =
        [
            new BorrowBankCommand(bank, 1, 1_000_000), new CancelDepositCommand(bank, [deposit.Id], "now", h.PreviewEconomy(Quote(snapshot, "deposit", deposit.Id.ToString())).Amount),
            new TradeStockCommand(company, "sell", 1, price),
        ];
        foreach (var command in earning)
        {
            Assert.Equal("moneyLimit", Rejected(await Send(h, command)));
            Assert.Equal(before, await Save(h)); Assert.Equal(long.MaxValue - 1, h.Snapshot().Cash);
        }
        // Spending is still fine on the same world.
        Assert.IsType<AcceptedMessage>(await Send(h, new InvestStadiumCommand(Quote(h.Snapshot(), "stadium", "5"), "reinforce", StadiumSeason.UpkeepCost)));
    }
}
