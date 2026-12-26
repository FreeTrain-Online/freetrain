using System.Text;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// Hard bankruptcy (owner request, 26 December 2026; not ExAV): an Owner-only world rule
// that ends the game when funds run out, instead of adding the bankruptcy increment.
public partial class BankruptcyTests
{
    static bool? Hard(SessionHost h) => h.LiveSnapshot().LiveMixed!.HardBankruptcy;
    static string Rejected(WireMessage m) => Assert.IsType<RejectedMessage>(m).Code;
    static readonly GameTime LedgerTime = new(GameTime.StartMinute);

    [Theory]
    [InlineData(100, 99, 1, 51)]  // Funds cover the spend: nothing is different.
    [InlineData(100, 100, 0, 0)]  // Exactly zero is the end...
    [InlineData(100, 101, 0, 0)]  // ...and so is a spend beyond the funds.
    public void Funds_that_reach_zero_stay_there_through_the_rest_of_the_operation(long funds, long spend, long left, long afterRevenue)
    {
        var accounts = new ConstructionAccounts(funds, new(Hard: true)).Post(
            [AccountCall.Spend(spend, AccountGenre.Others), AccountCall.Revenue(50, AccountGenre.RailService)], 1, LedgerTime, "hard");
        Assert.Equal([left, afterRevenue], accounts.Transactions.Select(t => t.CashAfter));
        Assert.Equal((afterRevenue, 0L, left == 0), (accounts.Cash, accounts.TopUps, accounts.IsGameOver));
        Assert.Empty(accounts.RecentRescues(16));
        // Both calls are booked in full, so the account summary stays exact.
        Assert.Equal((spend, 50L), (accounts.Transactions[0].Expenditure, accounts.Transactions[1].Revenue));

        var state = accounts.Capture(); var restored = ConstructionAccounts.Restore(state);
        Assert.Equal((accounts.Cash, accounts.IsGameOver), (restored.Cash, restored.IsGameOver));
        // Only the rule explains lost funds; without it the journal is inconsistent.
        if (left == 0) Assert.Throws<ArgumentException>(() => ConstructionAccounts.Restore(state with { Settings = new() }));
        // Funds cannot vanish while the company can still pay.
        if (left != 0) Assert.Throws<ArgumentException>(() => ConstructionAccounts.Restore(state with
            { Transactions = state.Transactions.SetItem(0, state.Transactions[0] with { CashAfter = 0 }) }));
    }

    [Fact]
    public async Task The_rule_is_Owner_only_saved_and_leaves_the_world_alone()
    {
        using var host = Host(EconomyPersistenceTests.Fixture());
        var original = await Save(host); var before = host.LiveSnapshot();
        Assert.Null(Hard(host)); Assert.DoesNotContain("hardBankruptcy", Encoding.UTF8.GetString(original));
        foreach (var who in new[] { Operator, Observer })
            Assert.Equal("notAuthorized", Rejected(await Send(host, new ConfigureBankruptcyCommand(E10, E10, true), who)));
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureBankruptcyCommand(E10, E10, false)));
        Assert.Equal(before.Revision, host.LiveSnapshot().Revision);

        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureBankruptcyCommand(E10, E10, true)));
        var after = host.LiveSnapshot(); var patch = StateDifference.Between(before, after).MixedPatch!;
        Assert.Equal((true, true), (after.LiveMixed!.HardBankruptcy, patch.HardBankruptcy));
        Assert.Equal((before.Revision + 1, before.LiveMixed!.GeometryRevision, before.Cash), (after.Revision, after.LiveMixed.GeometryRevision, after.Cash));
        // The amount alone keeps the rule.
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureBankruptcyCommand(E10, E11)));
        Assert.True(Hard(host)); Assert.Equal(E11, Increment(host));
        var saved = await Save(host); var reopened = Read(saved);
        Assert.Equal(new EconomicSettings(E11, true), reopened.Construction.Accounts.Settings);
        Assert.Equal(saved, SaveCodec.Write(reopened));
        // The admission counts the new member.
        var soft = reopened.WithEconomicSettings(reopened.Revision, new(E11));
        Assert.Equal(",\"hardBankruptcy\":true".Length, MixedWire.AdmissionBytes(reopened).Mixed - MixedWire.AdmissionBytes(soft).Mixed);

        // Off again: the member goes away in the patch, the read and the save.
        var on = host.LiveSnapshot();
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureBankruptcyCommand(E11, E10, false)));
        Assert.Null(Hard(host)); Assert.Null(StateDifference.Between(on, host.LiveSnapshot()).MixedPatch!.HardBankruptcy);
        Assert.DoesNotContain("hardBankruptcy", Encoding.UTF8.GetString(await Save(host)));
    }

    [Fact]
    public async Task A_payment_beyond_the_funds_ends_the_game_until_the_world_is_replaced()
    {
        using var host = Host(Stadium(new ConstructionAccounts(5_000_000)));
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureBankruptcyCommand(E10, E10, true)));
        var alive = await Save(host);
        Assert.IsType<AcceptedMessage>(await Send(host, new RunCommand())); Assert.False(host.LiveSnapshot().Paused);
        // The next command of the same batch already finds the game over.
        var s = host.Snapshot(); var quote = new EconomyQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, "stadium", "5");
        var fatal = host.Enqueue(Operator, new("fatal", s.WorldEpoch, new InvestStadiumCommand(quote, "reinforce", StadiumSeason.UpkeepCost)));
        var next = host.Enqueue(Owner, new("next", s.WorldEpoch, new ConfigureBankruptcyCommand(E10, E10, false)));
        host.Pump(5);
        Assert.IsType<AcceptedMessage>(await fatal); Assert.Equal("gameOver", Rejected(await next));

        var over = host.LiveSnapshot();
        Assert.True(host.IsGameOver); Assert.True(over.Paused); Assert.Null(over.HaltReason);
        Assert.Equal((0L, s.Tick), (over.Cash, over.Tick)); Assert.Empty(over.LiveMixed!.Rescues);
        foreach (CommandPayload payload in new CommandPayload[] { new RunCommand(), new StepCommand(), new SetPlaybackRateCommand(2) })
            Assert.Equal("gameOver", Rejected(await Send(host, payload)));
        host.Pump(5); Assert.Equal(over.Revision, host.LiveSnapshot().Revision);

        // It can be saved by hand and is still over when reopened, but it is no checkpoint.
        var dead = await Save(host); Assert.True(Read(dead).Construction.Accounts.IsGameOver);
        var checkpoint = host.CaptureCheckpoint(); host.Pump(); Assert.Null(await checkpoint);
        var load = host.LoadSave(dead); host.Pump(); await load;
        Assert.Equal("gameOver", Rejected(await Send(host, new RunCommand())));
        load = host.LoadSave(alive); host.Pump(); await load;
        Assert.False(host.IsGameOver); Assert.Equal(5_000_000, host.LiveSnapshot().Cash);
        Assert.IsType<AcceptedMessage>(await Send(host, new RunCommand()));
        checkpoint = host.CaptureCheckpoint(); host.Pump(); Assert.NotNull(await checkpoint);
    }

    [Fact]
    public async Task A_scheduled_payment_stops_the_running_clock_in_its_own_minute()
    {
        using var host = Host(Stadium(new ConstructionAccounts(1)));
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureBankruptcyCommand(E10, E10, true)));
        Assert.IsType<AcceptedMessage>(await Send(host, new RunCommand()));
        for (var i = 0; i < 400 && !host.IsGameOver; i++) host.Pump(SessionHost.MaximumTicksPerPump);
        var over = host.LiveSnapshot(); var last = host.Snapshot().Mixed!.Accounts.Transactions[^1];
        Assert.True(host.IsGameOver); Assert.True(over.Paused);
        Assert.Equal((0L, 0L, over.Tick), (over.Cash, last.TopUps, last.AbsoluteMinute));
        Assert.Equal(0, host.Pump(10).AdvancedTicks); Assert.Equal(over.Tick, host.LiveSnapshot().Tick);
    }

    [Fact]
    public async Task The_rule_cannot_be_chosen_without_funds()
    {
        using var host = Host(Stadium(new ConstructionAccounts(0)));
        Assert.Equal("operationUnavailable", Rejected(await Send(host, new ConfigureBankruptcyCommand(E10, E10, true))));
        Assert.Null(Hard(host)); Assert.False(host.IsGameOver);
    }

    [Fact]
    public async Task The_checkpoint_from_before_the_bankruptcy_is_kept()
    {
        var directory = Path.Combine(Path.GetTempPath(), "freetrain-game-over-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            using var storage = new SaveStorage(directory);
            var hard = Stadium(new ConstructionAccounts(5_000_000, new(Hard: true)));
            var alive = SaveCodec.Write(hard);
            var over = SaveCodec.Write(Stadium(new ConstructionAccounts(5_000_000, new(Hard: true)), c => c.ReplaceEconomy(c.World.Revision,
                c.World.Economy!, [AccountCall.Spend(5_000_001, AccountGenre.Others)], EconomyPersistenceTests.Fixture().Clock.Time, "seed.over")));
            await storage.Write("checkpoint", alive);
            var session = new NetworkSession(new(), storage); Assert.Null(session.StartupSaveError);
            var load = session.LoadSave(over, session.WorldEpoch);
            while (!load.IsCompleted) { session.Tick(DateTimeOffset.UtcNow); await Task.Delay(5); }
            await load;
            var checkpoint = session.AutomaticCheckpoint(); session.Tick(DateTimeOffset.UtcNow); await checkpoint;
            Assert.Equal(alive, storage.Read("checkpoint"));
            session.PrepareShutdown(); await session.FinalCheckpoint();
            Assert.Equal(alive, storage.Read("checkpoint"));
        }
        finally { Directory.Delete(directory, true); }
    }
}
