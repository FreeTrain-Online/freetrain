using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-08 shared bankruptcy settings and notification (ExAV ConfigDialog 破産 tab,
// AccountManager.transact; ECON-D006). The increment is an Owner-only world rule
// admitting exactly the three offers; it reschedules nothing and affects later
// bookings only. Each retained rescue keeps the increment it was rescued by, so
// reopen stays exact after a change, and the live projection publishes the
// rescue receipts that clients present as notifications.
public partial class BankruptcyTests
{
    const long E10 = 10_000_000_000, E11 = 100_000_000_000, E12 = 1_000_000_000_000;
    static readonly ParticipantContext Owner = new("owner"), Operator = new("operator",ParticipantRole.Operator),
        Observer = new("viewer",ParticipantRole.Observer);
    static IEnumerable<JsonElement> Cases(JsonDocument doc, string group) =>
        doc.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();
    static SessionHost Host(MixedSessionState s)
    {
        var host = new SessionHost(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
        host.RegisterParticipant(Operator); host.RegisterParticipant(Observer); return host;
    }
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task = h.Enqueue(p ?? Owner,new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static async Task<byte[]> Save(SessionHost h) { var task = h.CaptureSave(); h.Pump(0); return await task; }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static long Increment(SessionHost h) => h.LiveSnapshot().LiveMixed!.BankruptcyIncrement;

    // The P8-05 economy fixture (a stadium on host 5) with the given accounts, so a
    // reinforce/PR spend of 10,000,000 can be forced into a deficit.
    static MixedSessionState Stadium(ConstructionAccounts accounts, Func<MixedConstructionState, MixedConstructionState>? seed = null)
    {
        var f = EconomyPersistenceTests.Fixture();
        var construction = (seed ?? (c => c))(new(f.World,accounts));
        return new(construction,f.Provenance,clock:f.Clock.Capture(),random:f.Random.Capture(),
            revision:Math.Max(f.Revision,construction.World.Revision));
    }
    static async Task<WireMessage> Invest(SessionHost h, string action = "reinforce")
    {
        var s = h.Snapshot(); var quote = new EconomyQuery(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,"stadium","5");
        h.PreviewEconomy(quote);
        return await Send(h,new InvestStadiumCommand(quote,action,StadiumSeason.UpkeepCost));
    }

    [Fact]
    public async Task P8_02_settings_admit_exactly_the_three_offers_for_the_Owner_only()
    {
        using var doc = AccountReportTests.Fixtures(); var n = 0;
        foreach (var c in Cases(doc,"bankruptcySettings"))
        {
            var expected = c.GetProperty("expected");
            // GlobalOptions defaults: increment 10^10 (the message flag is per client).
            Assert.Equal(expected.GetProperty("defaultIncrement").GetInt64(),new ConstructionAccounts().Settings.BankruptcyIncrement);
            Assert.True(expected.GetProperty("defaultMessageFlag").GetBoolean());
            var stored = c.GetProperty("input").GetProperty("stored");
            if (stored.ValueKind == JsonValueKind.Null) { n++; continue; }
            using var host = Host(AccountReportTests.Railway()); var original = await Save(host);
            var reply = await Send(host,new ConfigureBankruptcyCommand(E10,stored.GetInt64()));
            if (expected.GetProperty("portAdmitted").GetBoolean())
            {
                Assert.IsType<AcceptedMessage>(reply);
                Assert.Equal(expected.GetProperty("portValue").GetInt64(),Increment(host));
            }
            else
            {
                // Refused without changing the setting (or anything else).
                Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(reply).Code);
                Assert.Equal(E10,Increment(host)); Assert.Equal(original,await Save(host));
            }
            n++;
        }
        Assert.Equal(6,n);
        Assert.Equal([E10,E11,E12],EconomicSettings.OfferedIncrements.AsEnumerable());
    }

    [Fact]
    public async Task Change_is_Owner_only_fenced_by_the_reviewed_value_and_reschedules_nothing()
    {
        using var host = Host(EconomyPersistenceTests.Fixture());
        var original = await Save(host); var before = host.LiveSnapshot();
        Assert.Equal("notAuthorized",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E11),Operator)).Code);
        Assert.Equal("notAuthorized",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E11),Observer)).Code);
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(E12,E11))).Code);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,1))).Code);
        Assert.Equal(original,await Save(host)); Assert.Equal(before.Revision,host.Snapshot().Revision);
        // The current value is an accepted no-op: no revision, no publication.
        Assert.IsType<AcceptedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E10)));
        Assert.Equal(original,await Save(host)); Assert.Equal(before.Revision,host.Snapshot().Revision);

        Assert.IsType<AcceptedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E12)));
        var after = host.LiveSnapshot(); var saved = await Save(host);
        Assert.Equal(before.Revision+1,after.Revision); Assert.Equal(E12,after.LiveMixed!.BankruptcyIncrement);
        // Only the setting changed: cash, journal, world, queue and random streams are as before.
        var a = Read(original); var b = Read(saved);
        Assert.Equal((E10,E12),(a.Construction.Accounts.Settings.BankruptcyIncrement,b.Construction.Accounts.Settings.BankruptcyIncrement));
        Assert.Equal(a.Construction.Accounts.Transactions.AsEnumerable(),b.Construction.Accounts.Transactions.AsEnumerable());
        Assert.Equal((a.Construction.Accounts.Cash,a.Construction.Accounts.TopUps),(b.Construction.Accounts.Cash,b.Construction.Accounts.TopUps));
        Assert.Equal(JsonSerializer.Serialize(a.Clock.Capture()),JsonSerializer.Serialize(b.Clock.Capture()));
        Assert.Equal(JsonSerializer.Serialize(a.Random.Capture()),JsonSerializer.Serialize(b.Random.Capture()));
        Assert.Equal(a.World.Revision,b.World.Revision);
        // Peers receive the increment in the patch; no rescue list change.
        var delta = StateDifference.Between(before,after);
        Assert.Equal(E12,delta.MixedPatch!.BankruptcyIncrement); Assert.Null(delta.MixedPatch.Rescues);
        Assert.Null(delta.MixedPatch.Economy); Assert.Null(delta.MixedPatch.Queue);
        // Settings reopen exactly; a stale reviewer of the old value is refused.
        Assert.Equal(saved,SaveCodec.Write(b));
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E11))).Code);
    }

    [Fact]
    public async Task A_forced_deficit_books_exact_top_ups_at_each_increment_through_the_session()
    {
        foreach (var increment in EconomicSettings.OfferedIncrements)
        {
            using var host = Host(Stadium(new ConstructionAccounts(5_000_000)));
            Assert.IsType<AcceptedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,increment)));
            var before = host.LiveSnapshot();
            Assert.IsType<AcceptedMessage>(await Invest(host));
            var after = host.LiveSnapshot(); var entry = host.Snapshot().Mixed!.Accounts.Transactions[^1];
            // Source transact: 5,000,000 - 10,000,000 < 0, so one increment is added.
            Assert.Equal((1L,5_000_000-StadiumSeason.UpkeepCost+increment),(entry.TopUps,entry.CashAfter));
            Assert.Equal(entry.CashAfter,after.Cash);
            var rescue = Assert.Single(after.LiveMixed!.Rescues);
            Assert.Equal(new AccountRescueRead(entry.Sequence,entry.AbsoluteMinute,EconomyOperations.StadiumReinforce,
                AccountGenre.SoccerTeam.SourceId(),1,increment,entry.CashAfter),rescue);
            // Top-ups never count as sales.
            var report = host.AccountReport(AccountReportTests.Query(host.Snapshot()));
            Assert.All(report.Genres,g => Assert.Equal(0,g.Sales.Today));
            Assert.Equal(StadiumSeason.UpkeepCost,report.Genres[(int)AccountGenre.SoccerTeam].Expenditures.Today);
            var delta = StateDifference.Between(before,after);
            Assert.Equal([rescue],delta.MixedPatch!.Rescues!.AsEnumerable());
            // No second rescue: funds now cover the next spend.
            Assert.IsType<AcceptedMessage>(await Invest(host,"publicize"));
            Assert.Equal(0,host.Snapshot().Mixed!.Accounts.Transactions[^1].TopUps);
            Assert.Null(StateDifference.Between(after,host.LiveSnapshot()).MixedPatch!.Rescues);
        }
    }

    [Fact]
    public async Task Earlier_rescues_keep_their_increment_through_changes_and_reopen()
    {
        // History: a 10^11 rescue, then (setting 10^10) a plain spend back down to
        // 5,000,000. The session then changes to 10^12 and is rescued again.
        var seeded = Stadium(new ConstructionAccounts(5_000_000,new(E11)),c =>
        {
            var now = EconomyPersistenceTests.Fixture().Clock.Time; var economy = c.World.Economy!;
            var first = c.ReplaceEconomy(c.World.Revision,economy,[AccountCall.Spend(StadiumSeason.UpkeepCost,AccountGenre.Others)],now,"seed.first");
            first = new(first.World,first.Accounts.WithSettings(new(E10)));
            return first.ReplaceEconomy(first.World.Revision,economy,[AccountCall.Spend(first.Accounts.Cash-5_000_000,AccountGenre.Others)],now,"seed.second");
        });
        Assert.Equal((5_000_000L,1L,E10),(seeded.Construction.Accounts.Cash,seeded.Construction.Accounts.TopUps,seeded.Construction.Accounts.Settings.BankruptcyIncrement));
        using var host = Host(seeded);
        Assert.IsType<AcceptedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E12)));
        Assert.IsType<AcceptedMessage>(await Invest(host));
        Assert.Equal(5_000_000-StadiumSeason.UpkeepCost+E12,host.Snapshot().Cash);
        Assert.IsType<AcceptedMessage>(await Send(host,new ConfigureBankruptcyCommand(E12,E10)));
        var expected = host.LiveSnapshot().LiveMixed!.Rescues.Select(x => (x.Sequence,x.TopUps,x.Increment)).ToArray();
        Assert.Equal([(1L,1L,E11),(3L,1L,E12)],expected);
        // Reopen: exact bytes, cash, totals and per-entry increments under the 10^10 setting.
        var saved = await Save(host); var reopened = Read(saved);
        Assert.Equal(saved,SaveCodec.Write(reopened));
        Assert.Equal((E10,host.Snapshot().Cash,2L),(reopened.Construction.Accounts.Settings.BankruptcyIncrement,reopened.Construction.Accounts.Cash,reopened.Construction.Accounts.TopUps));
        Assert.Equal(expected,MixedWire.LiveSnapshot(reopened,1).LiveMixed!.Rescues.Select(x => (x.Sequence,x.TopUps,x.Increment)));
        // The load path accepts it too, and the restored host keeps booking at 10^10.
        var load = host.LoadSave(saved,1,Owner); host.Pump(0); await load;
        Assert.Equal(E10,Increment(host)); Assert.Equal(saved,await Save(host));
        // A rescue claimed by an unoffered increment (here 5 * 10^11) is refused.
        var state = reopened.Construction.Accounts.Capture(); var last = state.Transactions[^1];
        var forged = state with { Transactions = state.Transactions.SetItem(state.Transactions.Length-1,last with { TopUps = 2, CashAfter = last.CashAfter-E12+2*5*E11 }) };
        Assert.Throws<ArgumentException>(() => ConstructionAccounts.Restore(forged));
    }

    [Fact]
    public async Task A_change_that_would_strand_an_unoffered_rescue_is_refused_atomically()
    {
        // Only constructible state (tests, not the command) has an unoffered current
        // increment. Its retained rescue would not reopen under an offer, so the
        // transition check refuses the change and nothing is published.
        using var host = Host(Stadium(new ConstructionAccounts(5_000_000,new(300_000_000))));
        Assert.IsType<AcceptedMessage>(await Invest(host));
        var original = await Save(host);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(300_000_000,E10))).Code);
        Assert.Equal(original,await Save(host)); Assert.Equal(300_000_000,Increment(host));
    }

    [Fact]
    public void P8_02_ledger_cases_reproduce_after_a_change_and_restore_under_another_setting()
    {
        using var doc = AccountReportTests.Fixtures(); var n = 0;
        foreach (var c in Cases(doc,"ledger"))
        {
            var input = c.GetProperty("input"); var expected = c.GetProperty("expected"); var increment = input.GetProperty("increment").GetInt64();
            // The case's increment arrives as an Owner change from a different value.
            var other = EconomicSettings.OfferedIncrements.First(o => o != increment);
            var accounts = new ConstructionAccounts(input.GetProperty("initialCash").GetInt64(),new(other)).WithSettings(new(increment));
            var calls = input.GetProperty("calls").EnumerateArray().Select(x => new AccountCall(AccountGenres.FromSourceId(x.GetProperty("genre").GetString()!),
                x.GetProperty("amount").GetInt64(),x.GetProperty("kind").GetString() == "earn")).ToArray();
            var after = accounts.Post(calls,1,new(GameTime.StartMinute),"ledger");
            var steps = expected.GetProperty("steps").EnumerateArray().Select(s => (s.GetProperty("cash").GetInt64(),s.GetProperty("rescues").GetInt64())).ToArray();
            Assert.Equal(steps,after.Transactions.Select(t => (t.CashAfter,t.TopUps)));
            Assert.Equal(expected.GetProperty("topUps").GetInt64(),after.RecentRescues(16).Sum(x => x.Entry.TopUps*x.Increment));
            // One notification per rescuing booking (ECON-D006), naming its count. The
            // journal starts empty, so call i is sequence i + 1.
            Assert.Equal(expected.GetProperty("portNotifications").EnumerateArray().Select(p => (p.GetProperty("call").GetInt32() + 1L,p.GetProperty("rescues").GetInt64())),
                after.RecentRescues(16).Select(x => (x.Entry.Sequence,x.Entry.TopUps)));
            // Restore under the other setting still reproduces every step exactly.
            var restored = ConstructionAccounts.Restore(after.Capture() with { Settings = new(other) });
            Assert.Equal((after.Cash,after.TopUps),(restored.Cash,restored.TopUps));
            Assert.All(restored.RecentRescues(16),x => Assert.Equal(increment,x.Increment));
            n++;
        }
        Assert.Equal(7,n);
    }

    [Fact]
    public async Task Terrain_worlds_take_the_setting_as_railway_worlds_and_reference_worlds_have_none()
    {
        var terrain = SaveCodec.ReadWorld(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Saves/terrain-v16.json")),TerrainProfiles.Resolve).Terrain!;
        using (var host = new SessionHost(terrain,"owner",TerrainProfiles.Resolve,railwayResolver:RailwayProfiles.Resolve))
        {
            Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(host,new ConfigureBankruptcyCommand(E11,E12))).Code);
            Assert.Null(host.Snapshot().Mixed);
            Assert.IsType<AcceptedMessage>(await Send(host,new ConfigureBankruptcyCommand(E10,E11)));
            Assert.Equal(ProtocolIdentity.MixedRuleset,host.Snapshot().Ruleset); Assert.Equal(E11,Increment(host));
            Assert.Equal(E11,Read(await Save(host)).Construction.Accounts.Settings.BankruptcyIncrement);
        }
        using var reference = SessionComposition.CreateReferenceHost(); reference.RegisterParticipant(Owner);
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(reference,new ConfigureBankruptcyCommand(E10,E11))).Code);
    }

    [Fact]
    public void Rescue_receipts_are_bounded_newest_and_omit_folded_entries()
    {
        var accounts = new ConstructionAccounts(0,new(E10));
        for (var i = 1; i <= ProtocolIdentity.MaximumRescues + 4; i++)
            accounts = accounts.Post([AccountCall.Spend(accounts.Cash+1,AccountGenre.RailService)],i,new(GameTime.StartMinute+i),"spend");
        var rescues = accounts.RecentRescues(ProtocolIdentity.MaximumRescues);
        Assert.Equal(Enumerable.Range(5,ProtocolIdentity.MaximumRescues).Select(i => (long)i),rescues.Select(r => r.Entry.Sequence));
        Assert.All(rescues,r => Assert.Equal((E10,E10-1),(r.Increment,r.Entry.CashAfter)));
        Assert.Empty(new ConstructionAccounts().RecentRescues(16));
        Assert.Throws<ArgumentOutOfRangeException>(() => accounts.RecentRescues(-1));
    }
}
