using System.Collections.Immutable;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// The source keeps fixed-size per-genre totals (TransactionHistory.Recorder) and
// no per-call ledger. The port retains a bounded recent journal and folds older
// entries into a baseline carrying those source totals.
public class AccountJournalTests
{
    const int Window = ConstructionAccounts.JournalWindow;
    static long DayStart(long minute) => minute / GameTime.Day * GameTime.Day;
    static long NextDayWhere(long minute, Func<GameTime, bool> match)
    {
        var day = DayStart(minute) + GameTime.Day;
        while (!match(new(day))) day += GameTime.Day;
        return day;
    }

    [Fact]
    public void Source_recorder_rolls_days_months_and_the_April_fiscal_year_lazily()
    {
        var start = GameTime.StartMinute; // Year 1, April 1, 08:00.
        var a = new ConstructionAccounts().Earn(100, 1, new(start), "fare");
        var r = a.HistoryAt(new(start + 60))[AccountGenre.RailService].Sales;
        Assert.Equal(100, r.Day); Assert.Equal(100, r.MonthTotal); Assert.Equal(100, r.YearTotal);
        Assert.True(a.HistoryAt(new(start))[AccountGenre.RailService].Expenditures.IsZero);

        // A booking at 0:00 belongs to the new day.
        var tomorrow = DayStart(start) + GameTime.Day;
        a = a.Earn(7, 2, new(tomorrow), "fare");
        r = a.HistoryAt(new(tomorrow))[AccountGenre.RailService].Sales;
        Assert.Equal(7, r.Day); Assert.Equal(100, r.Yesterday); Assert.Equal(100, r.DayAgo[0]); Assert.Equal(107, r.MonthTotal);

        // May 1 closes April into last month and the 12-month window.
        var may = NextDayWhere(tomorrow, t => t.DayOfMonth == 1);
        r = a.HistoryAt(new(may))[AccountGenre.RailService].Sales;
        Assert.Equal(0, r.Day); Assert.Equal(0, r.Month); Assert.Equal(0, r.Yesterday);
        Assert.Equal(107, r.LastMonth); Assert.Equal(107, r.MonthAgo[0]); Assert.Equal(107, r.YearTotal);
        Assert.Equal(7, r.DayAgo[28]); Assert.Equal(100, r.DayAgo[29]);

        // The next April 1 closes the fiscal year.
        var april = NextDayWhere(may, t => t.Month == 4 && t.DayOfMonth == 1);
        r = a.HistoryAt(new(april))[AccountGenre.RailService].Sales;
        Assert.Equal(107, r.LastYear); Assert.Equal(0, r.YearTotal); Assert.Equal(107, r.MonthAgo[11]); Assert.Equal(0, r.LastMonth);
        Assert.True(a.HistoryAt(new(april + 800 * GameTime.Day)).IsZero);
    }

    [Fact]
    public void Compaction_preserves_cash_sequence_rescues_and_whole_journal_history()
    {
        var full = new ConstructionAccounts(500, new(1_000)); var committed = full;
        var minute = GameTime.StartMinute; var genres = Enum.GetValues<AccountGenre>();
        for (var i = 1; i <= 10_000; i++)
        {
            minute += i % 7 == 0 ? 1_337 : 3; // Crosses days, months and April year-ends.
            var time = new GameTime(minute); var genre = genres[i % genres.Length]; var n = i;
            Func<ConstructionAccounts, ConstructionAccounts> book = n % 3 == 0
                ? x => x.Earn(n % 50 * 11, n, time, "earn", genre)
                : x => x.Book(new([new(genre, n * 13 % 2_000)]), n, time, "spend");
            full = book(full); committed = book(committed).Compact();
        }
        Assert.Equal(10_000, full.Transactions.Length); Assert.Equal(Window, committed.Transactions.Length);
        Assert.True(full.TopUps > 0);
        Assert.Equal(full.Cash, committed.Cash); Assert.Equal(full.TopUps, committed.TopUps); Assert.Equal(full.NextSequence, committed.NextSequence);
        Assert.Equal(10_000 - Window, committed.Baseline!.Last.Sequence);
        Assert.Equal(full.Transactions.Skip(10_000 - Window), committed.Transactions);
        Assert.True(full.Compact().Baseline!.Same(committed.Baseline));
        var now = new GameTime(minute + 5);
        Assert.True(full.HistoryAt(now).Same(committed.HistoryAt(now)));

        // Capture/restore replays only the window from the baseline.
        var state = committed.Capture(); var restored = ConstructionAccounts.Restore(state);
        Assert.Equal(committed.Cash, restored.Cash); Assert.Equal(committed.TopUps, restored.TopUps);
        Assert.Equal(committed.NextSequence, restored.NextSequence); Assert.True(committed.Baseline.Same(restored.Baseline!));
        var b = state.Baseline!;
        Assert.Throws<ArgumentException>(() => ConstructionAccounts.Restore(state with { Baseline = b with { Last = b.Last with { Sequence = b.Last.Sequence + 1 } } }));
        Assert.Throws<ArgumentException>(() => ConstructionAccounts.Restore(state with { Baseline = b with { TopUps = b.Last.TopUps - 1 } }));
        var history = b.History.Genres.SetItem(0, new(AccountRecorder.Zero with { DayAgo = [1] }, AccountRecorder.Zero));
        Assert.Throws<ArgumentException>(() => ConstructionAccounts.Restore(state with { Baseline = b with { History = new(history) } }));
    }

    [Fact]
    public async Task A_running_train_keeps_booking_after_the_journal_window_fills()
    {
        var ring = FleetMovementTests.BuildRing(); var w = ring.World;
        var filled = w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.SpeedLimits, w.Fleet);
        var accounts = ring.Construction.Accounts;
        accounts = accounts.Book(new(Enumerable.Repeat(new AccountCharge(AccountGenre.RailService, 0), Window - accounts.Transactions.Length)),
            filled.Revision, ring.Clock.Time, "fill");
        var state = new MixedSessionState(new(filled, accounts), ring.Provenance, clock: ring.Clock.Capture(),
            random: ring.Random.Capture(), revision: ring.Revision + 1);
        Assert.Equal(Window, state.Construction.Accounts.Transactions.Length); Assert.Null(state.Construction.Accounts.Baseline);

        using var host = new SessionHost(state, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var run = host.Enqueue(new("owner"), new("run", host.WorldEpoch, new RunCommand())); host.Pump();
        Assert.IsType<AcceptedMessage>(await run);
        var before = host.LiveSnapshot();
        host.Pump(64);
        var after = host.LiveSnapshot();
        Assert.False(after.Paused); Assert.Null(after.HaltReason); Assert.Equal(before.Tick + 64, after.Tick);
        Assert.True(after.Cash < before.Cash);
        Assert.True(after.LiveMixed!.JournalCursor > before.LiveMixed!.JournalCursor);
        Assert.Equal(Window, before.LiveMixed.JournalCursor);

        var capture = host.CaptureSave(); host.Pump(0);
        var reopened = SaveCodec.ReadWorld(await capture, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!.Construction.Accounts;
        Assert.Equal(Window, reopened.Transactions.Length); Assert.NotNull(reopened.Baseline);
        Assert.Equal(after.LiveMixed.JournalCursor, reopened.LastSequence); Assert.Equal(after.Cash, reopened.Cash);
        var spent = reopened.HistoryAt(new(after.Tick))[AccountGenre.RailService].Expenditures.YearTotal -
            accounts.HistoryAt(new(after.Tick))[AccountGenre.RailService].Expenditures.YearTotal;
        Assert.Equal(before.Cash - after.Cash, spent);
    }
}
