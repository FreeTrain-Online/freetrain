// ExAV 2.1.1.12, 883cf7d/trunk/core/world/accounting/{AccountManager,AccountGenre,TransactionHistory}.cs.
// Original copyright Kohsuke Kawaguchi et al., LGPL-2.1-or-later.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

// Original contribution identities; names and money formatting belong to presentation.
// A closed bundled set in registration (report) order: the four system genres, then
// the soccer stadium plug-in's サッカーチーム (Const.GENRE). No optional pack declares a
// genre; another one needs its own contract decision (ECON-D002).
public enum AccountGenre { RailService, RoadService, Subsidiaries, Others, SoccerTeam }
public static class AccountGenres
{
    public static string SourceId(this AccountGenre genre) => genre switch {
        AccountGenre.RailService => "{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}",
        AccountGenre.RoadService => "{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}",
        AccountGenre.Subsidiaries => "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}",
        AccountGenre.Others => "{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}",
        // Exact manifest spelling, lower-case "4c77" included.
        AccountGenre.SoccerTeam => "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}",
        _ => throw new ArgumentException("Unknown account genre.") };
    // Ordinal: identities are exact strings, never case-folded GUIDs.
    public static AccountGenre FromSourceId(string id)
    {
        foreach (var genre in Enum.GetValues<AccountGenre>()) if (genre.SourceId() == id) return genre;
        throw new ArgumentException("Unknown account genre.");
    }
}

// ECON-D033 (owner-directed, 3 December 2026): ExAV keeps cash in an unchecked
// Int64 (CheckForOverflowUnderflow=false), so earning past Int64.MaxValue wraps cash
// negative and AccountManager.transact then adds the bankruptcy increment about 10^9
// times. The port refuses instead: a booking that would take cash, rescue totals or
// genre history outside Int64 throws this, leaving the accounts unchanged. Commands
// report `moneyLimit`; a scheduled minute rolls back and halts with `moneyLimit`.
// It derives from OverflowException so every existing overflow guard still rejects.
public sealed class MoneyLimitException() : OverflowException("Money amount exceeds the largest representable value.");
internal static class Money
{
    public static long Add(long a, long b)
    {
        try { return checked(a + b); }
        catch (OverflowException) { throw new MoneyLimitException(); }
    }
}

// Hard (owner request, 26 December 2026; not ExAV, which always rescues): the game ends
// when funds run out instead of adding BankruptcyIncrement. See ConstructionAccounts.IsGameOver.
public sealed record EconomicSettings(long BankruptcyIncrement = 10_000_000_000, bool Hard = false)
{
    // P8-08 (ECON-D006): ConfigDialog's three 破産 radios. The Owner command admits
    // exactly these; any other value is refused without changing the setting.
    public static ImmutableArray<long> OfferedIncrements { get; } = [10_000_000_000, 100_000_000_000, 1_000_000_000_000];
    public static bool IsOffered(long increment) => OfferedIncrements.Contains(increment);
}
// One retained journal entry that needed rescues, with the increment it was rescued
// by (the setting at its booking, which a later Owner change does not rewrite).
public sealed record AccountRescue(AccountTransaction Entry, long Increment);
public sealed record AccountCharge(AccountGenre Genre, long Amount);
// One source AccountManager/AccountGenre spend or earn call. P8 operations mix
// both in source order under any genre (a stadium game day spends its fixed cost,
// then earns the gate; a new loan earns its principal), so one atomic command
// posts an ordered list under one revision, each call with its own rescues.
public sealed record AccountCall(AccountGenre Genre, long Amount, bool Earn = false)
{
    public static AccountCall Spend(long amount, AccountGenre genre) => new(genre, amount);
    public static AccountCall Revenue(long amount, AccountGenre genre) => new(genre, amount, true);
}

// An ordered sequence of source spend calls, including zero charges and repeated
// garage subtotals. Empty means no spend call. It is a quote, never a cash mutation.
public sealed class ConstructionBooking
{
    public ImmutableArray<AccountCharge> Charges { get; }
    public long Total { get; }
    public ConstructionBooking(IEnumerable<AccountCharge> charges)
    {
        Charges = charges.ToImmutableArray();
        long total = 0;
        foreach (var charge in Charges)
        {
            if (charge is null || !Enum.IsDefined(charge.Genre) || charge.Amount < 0)
                throw new ArgumentException("Invalid construction charge.");
            total = checked(total + charge.Amount);
        }
        Total = total;
    }
    public static ConstructionBooking None { get; } = new([]);
    public static ConstructionBooking Spend(long amount, AccountGenre genre = AccountGenre.RailService) => new([new(genre,amount)]);
}

// One record per source spend/earn call. Rescue funding is separate from genre sales:
// source transact() adds cash without calling history.earn(). WorldRevision groups
// one atomic operation; sequence preserves same-minute ordering.
public sealed record AccountTransaction(long Sequence, long WorldRevision, long AbsoluteMinute,
    string Operation, AccountGenre Genre, long Expenditure, long TopUps, long CashAfter, long Revenue = 0);

// Source TransactionHistory.Recorder: today, this month before today, this year
// before this month, the previous closed periods and the 31-day/12-month windows.
// Fixed-size totals; the source keeps no per-call history.
public sealed record AccountRecorder(long Day, long Month, long Year, long Yesterday, long LastMonth, long LastYear,
    ImmutableArray<long> DayAgo, ImmutableArray<long> MonthAgo)
{
    public const int DayAgoLength = 32, MonthAgoLength = 13;
    public static AccountRecorder Zero { get; } = new(0,0,0,0,0,0,ImmutableArray.Create(new long[DayAgoLength]),ImmutableArray.Create(new long[MonthAgoLength]));
    public long MonthTotal => Money.Add(Day, Month);
    public long YearTotal => Money.Add(MonthTotal, Year);
    public bool IsZero => Day == 0 && Month == 0 && Year == 0 && Yesterday == 0 && LastMonth == 0 && LastYear == 0 &&
        DayAgo.All(v => v == 0) && MonthAgo.All(v => v == 0);
    public bool Same(AccountRecorder other) => Day == other.Day && Month == other.Month && Year == other.Year &&
        Yesterday == other.Yesterday && LastMonth == other.LastMonth && LastYear == other.LastYear &&
        DayAgo.SequenceEqual(other.DayAgo) && MonthAgo.SequenceEqual(other.MonthAgo);
    public void Validate()
    {
        if (DayAgo.IsDefault || MonthAgo.IsDefault || DayAgo.Length != DayAgoLength || MonthAgo.Length != MonthAgoLength ||
            new[] { Day, Month, Year, Yesterday, LastMonth, LastYear }.Concat(DayAgo).Concat(MonthAgo).Any(v => v < 0))
            throw new ArgumentException("Invalid account history.");
        _ = YearTotal;
    }
    internal AccountRecorder Add(long amount) => amount == 0 ? this : this with { Day = Money.Add(Day, amount) };
    // Source onClock at 0:00 of `day`, whose calendar date selects month and
    // April fiscal-year rollover.
    internal AccountRecorder Roll(GameTime day)
    {
        if (IsZero) return this;
        var month = Money.Add(Month, Day);
        var next = this with { Day = 0, Month = month, Yesterday = Day, DayAgo = Shift(DayAgo, Day) };
        if (day.DayOfMonth != 1) return next;
        next = next with { Year = Money.Add(next.Year, month), LastMonth = month, MonthAgo = Shift(MonthAgo, month), Month = 0 };
        return day.Month == 4 ? next with { LastYear = next.Year, Year = 0 } : next;
    }
    private static ImmutableArray<long> Shift(ImmutableArray<long> values, long first)
    {
        var shifted = new long[values.Length]; shifted[0] = first;
        values.AsSpan(0, values.Length - 1).CopyTo(shifted.AsSpan(1));
        return ImmutableArray.Create(shifted);
    }
}
public sealed record AccountGenreHistory(AccountRecorder Sales, AccountRecorder Expenditures);

// Per-genre source TransactionHistory, indexed by AccountGenre. Rollover is
// applied lazily for every midnight between two minutes, so no scheduler entry
// exists. A booking at 0:00 belongs to the new day.
public sealed record AccountHistory(ImmutableArray<AccountGenreHistory> Genres)
{
    // Two April year-ends, thirteen month starts and 32 days clear every total.
    private const long ClearingDays = 800;
    public static AccountHistory Zero { get; } = new(Enumerable.Repeat(new AccountGenreHistory(AccountRecorder.Zero,AccountRecorder.Zero),
        Enum.GetValues<AccountGenre>().Length).ToImmutableArray());
    public AccountGenreHistory this[AccountGenre genre] => Genres[(int)genre];
    public bool IsZero => Genres.All(g => g.Sales.IsZero && g.Expenditures.IsZero);
    public bool Same(AccountHistory other) => Genres.Length == other.Genres.Length &&
        Genres.Zip(other.Genres).All(p => p.First.Sales.Same(p.Second.Sales) && p.First.Expenditures.Same(p.Second.Expenditures));
    public void Validate()
    {
        if (Genres.IsDefault || Genres.Length != Enum.GetValues<AccountGenre>().Length || Genres.Any(g => g is null || g.Sales is null || g.Expenditures is null))
            throw new ArgumentException("Invalid account history.");
        foreach (var g in Genres) { g.Sales.Validate(); g.Expenditures.Validate(); }
    }
    public AccountHistory RollTo(long fromMinute, long toMinute)
    {
        if (toMinute < fromMinute) throw new ArgumentException("Account history cannot move backwards.");
        var first = fromMinute / GameTime.Day + 1; var last = toMinute / GameTime.Day;
        if (last < first || IsZero) return this;
        if (last - first + 1 >= ClearingDays) return Zero;
        var genres = Genres.ToBuilder();
        for (var day = first; day <= last; day++)
        {
            var time = new GameTime(day * GameTime.Day);
            for (var i = 0; i < genres.Count; i++) genres[i] = new(genres[i].Sales.Roll(time), genres[i].Expenditures.Roll(time));
        }
        return new(genres.MoveToImmutable());
    }
    // ECON-D033 follow-up: rollover only ever moves amounts within YearTotal
    // (day into month into year, copies into the closed periods/windows), so
    // refusing a booking whose YearTotal would leave Int64 keeps every later
    // fold, compaction and HistoryAt read representable and non-throwing.
    internal AccountHistory Add(AccountTransaction entry)
    {
        var g = this[entry.Genre];
        var next = new AccountGenreHistory(g.Sales.Add(entry.Revenue), g.Expenditures.Add(entry.Expenditure));
        _ = next.Sales.YearTotal; _ = next.Expenditures.YearTotal;
        return new(Genres.SetItem((int)entry.Genre, next));
    }
}

// Everything folded out of the bounded journal: cumulative rescue count, the
// last folded entry (its cash, sequence and ordering context) and per-genre
// history as of that entry's minute. Absent until the journal first overflows.
public sealed record AccountBaseline(long TopUps, AccountTransaction Last, AccountHistory History)
{
    public bool Same(AccountBaseline other) => TopUps == other.TopUps && Last == other.Last && History.Same(other.History);
}
public sealed record ConstructionAccountState(long InitialCash, EconomicSettings Settings,
    ImmutableArray<AccountTransaction> Transactions, AccountBaseline? Baseline = null);

public sealed class ConstructionAccounts
{
    public const long DefaultInitialCash = 15_000_000_000;
    public long InitialCash { get; }
    public EconomicSettings Settings { get; }
    // Recent source spend/earn calls, newest last. Committed states keep at most
    // JournalWindow entries; older ones fold into Baseline.
    public ImmutableArray<AccountTransaction> Transactions { get; }
    public AccountBaseline? Baseline { get; }
    public long Cash { get; }
    public long TopUps { get; }
    public long NextSequence { get; }
    public long LastSequence => NextSequence - 1;
    // Hard bankruptcy: funds reached zero, and Transact keeps them there. Derived from
    // the saved accounts, so a reopened save is over too.
    public bool IsGameOver => Settings.Hard && Cash == 0;
    // Per-genre history folded through the newest entry, as of that entry's
    // minute. Maintained per booking so the overflow check runs where the
    // booking is made and HistoryAt only rolls forward from it.
    private readonly AccountHistory current;
    public const int JournalWindow = NormalRailwayConstruction.MaximumAccountTransactions;

    public ConstructionAccounts(long initialCash = DefaultInitialCash, EconomicSettings? settings = null)
        : this(initialCash, settings ?? new(), [], null, initialCash, 0, 1, AccountHistory.Zero) { }

    private ConstructionAccounts(long initialCash, EconomicSettings settings, ImmutableArray<AccountTransaction> transactions,
        AccountBaseline? baseline, long cash, long topUps, long nextSequence, AccountHistory current)
    {
        if (settings.BankruptcyIncrement <= 0) throw new ArgumentException("Invalid bankruptcy increment.");
        InitialCash = initialCash; Settings = settings; Transactions = transactions; Baseline = baseline;
        Cash = cash; TopUps = topUps; NextSequence = nextSequence; this.current = current;
    }
    private AccountTransaction? Previous => Transactions.IsEmpty ? Baseline?.Last : Transactions[^1];

    public ConstructionAccountState Capture() => new(InitialCash, Settings, Transactions, Baseline);
    public static ConstructionAccounts Restore(ConstructionAccountState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Settings is null || state.Transactions.IsDefault) throw new ArgumentException("Invalid accounts.");
        var accounts = new ConstructionAccounts(state.InitialCash,state.Settings);
        var cash = accounts.Cash; long topUps = 0, sequence = 1;
        AccountTransaction? previous = null; var history = AccountHistory.Zero;
        if (state.Baseline is {} baseline)
        {
            if (baseline.Last is not {} last || baseline.History is null) throw new ArgumentException("Invalid account baseline.");
            ValidateEntry(last,null);
            baseline.History.Validate();
            if (last.Sequence < 1 || baseline.TopUps < last.TopUps) throw new ArgumentException("Invalid account baseline.");
            cash = last.CashAfter; topUps = baseline.TopUps; sequence = checked(last.Sequence + 1); previous = last;
            history = baseline.History;
        }
        foreach (var entry in state.Transactions)
        {
            ValidateEntry(entry,previous);
            _ = RescueIncrement(cash,entry,state.Settings);
            if (entry.Sequence != sequence) throw new ArgumentException("Inconsistent transaction history.");
            cash = entry.CashAfter; sequence = checked(sequence + 1); topUps = Money.Add(topUps, entry.TopUps);
            history = Fold(history,previous,entry); previous = entry;
        }
        return new(state.InitialCash,state.Settings,state.Transactions,state.Baseline,cash,topUps,sequence,history);
    }
    // P8-08: the increment is a shared Owner setting that affects later bookings only
    // (ECON-D006), so a retained entry may have been rescued under an earlier offer.
    // Its increment is exact from the entry itself: the funds added, cashAfter minus the
    // remainder, divided by its rescue count. It must be the current setting or one of
    // the three offers, and the count must be the source loop's (0 <= cashAfter <
    // increment), so no per-entry increment is stored and Save 13 is unchanged. Returns
    // 0 for an entry without rescues; an inconsistent entry throws. Under hard bankruptcy
    // an entry that ran out of funds, and any after it, has no rescue and leaves zero.
    private static long RescueIncrement(long cashBefore, AccountTransaction entry, EconomicSettings settings)
    {
        long remainder;
        try { remainder = checked(cashBefore - checked(entry.Expenditure - entry.Revenue)); }
        catch (OverflowException) { throw new MoneyLimitException(); }
        if (entry.TopUps == 0)
            return remainder >= 0 && entry.CashAfter == remainder ||
                settings.Hard && entry.CashAfter == 0 && (remainder < 0 || cashBefore == 0) ? 0 : throw new ArgumentException("Inconsistent transaction history.");
        var added = (Int128)entry.CashAfter - remainder;
        if (remainder >= 0 || added % entry.TopUps != 0) throw new ArgumentException("Inconsistent transaction history.");
        var increment = added / entry.TopUps;
        if (increment > long.MaxValue || (long)increment != settings.BankruptcyIncrement && !EconomicSettings.IsOffered((long)increment) ||
            entry.CashAfter < 0 || entry.CashAfter >= increment)
            throw new ArgumentException("Inconsistent transaction history.");
        return (long)increment;
    }

    // P8-08 (ECON-D006): only the settings change. Cash, journal, rescue totals and
    // history are kept; the next booking follows the new values.
    public ConstructionAccounts WithSettings(EconomicSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings == Settings ? this : new(InitialCash,settings,Transactions,Baseline,Cash,TopUps,NextSequence,current);
    }

    // The newest retained entries that needed rescues (at most `limit`, oldest first),
    // each with its own increment. Entries folded into the baseline are not listed.
    public ImmutableArray<AccountRescue> RecentRescues(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        var found = new List<AccountRescue>();
        for (var i = Transactions.Length - 1; i >= 0 && found.Count < limit; i--)
        {
            var entry = Transactions[i];
            if (entry.TopUps == 0) continue;
            var before = i > 0 ? Transactions[i - 1].CashAfter : Baseline?.Last.CashAfter ?? InitialCash;
            found.Add(new(entry, RescueIncrement(before, entry, Settings)));
        }
        found.Reverse();
        return [..found];
    }

    private static void ValidateEntry(AccountTransaction? entry, AccountTransaction? previous)
    {
        if (entry is null) throw new ArgumentException("Missing transaction.");
        ValidateContext(entry.WorldRevision,new(entry.AbsoluteMinute),entry.Operation,previous,allowSameRevision:true);
        if (entry.Expenditure < 0 || entry.Revenue < 0 || entry.Expenditure > 0 && entry.Revenue > 0 || entry.TopUps < 0 ||
            !Enum.IsDefined(entry.Genre)) throw new ArgumentException("Invalid transaction.");
    }

    // Fold everything but the newest JournalWindow entries into the baseline.
    // Cash, sequence and rescue totals are unchanged; history keeps source totals.
    public ConstructionAccounts Compact()
    {
        var excess = Transactions.Length - JournalWindow;
        if (excess <= 0) return this;
        var history = Baseline?.History ?? AccountHistory.Zero; var topUps = Baseline?.TopUps ?? 0; var last = Baseline?.Last;
        foreach (var entry in Transactions.AsSpan(0, excess))
        {
            history = Fold(history,last,entry); topUps = Money.Add(topUps, entry.TopUps); last = entry;
        }
        return new(InitialCash,Settings,Transactions.RemoveRange(0,excess),new(topUps,last!,history),Cash,TopUps,NextSequence,current);
    }
    private static AccountHistory Fold(AccountHistory history, AccountTransaction? previous, AccountTransaction entry)
        => (previous == null ? history : history.RollTo(previous.AbsoluteMinute,entry.AbsoluteMinute)).Add(entry);

    // Source per-genre totals at `now`: the baseline plus every retained entry,
    // rolled over through each midnight up to `now`. Never overflows (see Add).
    public AccountHistory HistoryAt(GameTime now)
    {
        if (Previous is not {} last) return current;
        if (now.AbsoluteMinute < last.AbsoluteMinute) throw new ArgumentException("History is older than its bookings.");
        return current.RollTo(last.AbsoluteMinute,now.AbsoluteMinute);
    }

    private static void ValidateContext(long worldRevision, GameTime time, string operation,
        AccountTransaction? previous, bool allowSameRevision)
    {
        if (worldRevision < 1 || string.IsNullOrWhiteSpace(operation) || operation.Length > 128 || operation.Any(char.IsControl) ||
            previous != null && (worldRevision < previous.WorldRevision || time.AbsoluteMinute < previous.AbsoluteMinute ||
                worldRevision == previous.WorldRevision && (!allowSameRevision || time.AbsoluteMinute != previous.AbsoluteMinute || operation != previous.Operation)))
            throw new ArgumentException("Invalid transaction context.");
    }

    public ConstructionAccounts Book(ConstructionBooking booking, long worldRevision, GameTime time, string operation)
        => Book(booking,worldRevision,time,operation,false);

    // One atomic operation can earn a fare before spending its operating cost.
    // Keep the two source calls ordered, including separate bankruptcy effects.
    public ConstructionAccounts EarnAndBook(long revenue, ConstructionBooking booking, long worldRevision,
        GameTime time, string operation)
        => Earn(revenue,worldRevision,time,operation).Book(booking,worldRevision,time,operation,true);

    private ConstructionAccounts Book(ConstructionBooking booking, long worldRevision, GameTime time, string operation,
        bool allowSameRevision)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ValidateContext(worldRevision,time,operation,Previous,allowSameRevision);
        if (booking.Charges.IsEmpty) return this;
        var entries = Transactions.ToBuilder(); var cash = Cash; var topUps = TopUps; var sequence = NextSequence;
        var history = current; var previous = Previous;
        foreach (var charge in booking.Charges)
        {
            (cash, var rescueCount) = Transact(cash,charge.Amount);
            topUps = Money.Add(topUps, rescueCount);
            var entry = new AccountTransaction(sequence,worldRevision,time.AbsoluteMinute,operation,charge.Genre,charge.Amount,rescueCount,cash);
            entries.Add(entry); history = Fold(history,previous,entry); previous = entry;
            sequence = checked(sequence + 1);
        }
        return new(InitialCash,Settings,entries.ToImmutable(),Baseline,cash,topUps,sequence,history);
    }

    // Ordered spend/earn calls of one atomic operation (ECON-D001): zero amounts
    // are calls, an empty list is no booking. Any failure abandons every call.
    public ConstructionAccounts Post(IEnumerable<AccountCall> calls, long worldRevision, GameTime time, string operation)
    {
        ArgumentNullException.ThrowIfNull(calls);
        ValidateContext(worldRevision,time,operation,Previous,false);
        var result=this; var subsequent=false;
        foreach (var call in calls)
        {
            if (call is null || !Enum.IsDefined(call.Genre) || call.Amount < 0) throw new ArgumentException("Invalid account call.");
            result = call.Earn ? result.Earn(call.Amount,worldRevision,time,operation,call.Genre,subsequent)
                : result.Book(ConstructionBooking.Spend(call.Amount,call.Genre),worldRevision,time,operation,subsequent);
            subsequent = true;
        }
        return result;
    }

    // Rectangle sales retain one source earn call (including zero) per cell.
    // Intermediate successors are private; any later overflow abandons all.
    public ConstructionAccounts EarnMany(IEnumerable<long> amounts, long worldRevision, GameTime time, string operation, AccountGenre genre)
    {
        var result=this;var subsequent=false;
        foreach(var amount in amounts) {result=result.Earn(amount,worldRevision,time,operation,genre,subsequent);subsequent=true;}
        return result;
    }
    public ConstructionAccounts Earn(long amount, long worldRevision, GameTime time, string operation,
        AccountGenre genre = AccountGenre.RailService) => Earn(amount,worldRevision,time,operation,genre,false);

    private ConstructionAccounts Earn(long amount, long worldRevision, GameTime time, string operation,
        AccountGenre genre, bool allowSameRevision)
    {
        if (amount < 0 || !Enum.IsDefined(genre)) throw new ArgumentException("Invalid revenue.");
        ValidateContext(worldRevision,time,operation,Previous,allowSameRevision);
        var (cash, rescues) = Transact(Cash,-amount);
        var entry = new AccountTransaction(NextSequence,worldRevision,time.AbsoluteMinute,operation,genre,0,rescues,cash,amount);
        return new(InitialCash,Settings,Transactions.Add(entry),Baseline,cash,Money.Add(TopUps,rescues),checked(NextSequence+1),
            Fold(current,Previous,entry));
    }

    // Hard bankruptcy adds no funds: a spend beyond the funds leaves zero, and zero is
    // final, so later calls of the same operation or minute cannot revive the company.
    // They are still booked, which keeps journal order and category totals exact.
    private (long Cash, long TopUps) Transact(long cash, long amount) => Settings.Hard
        ? (cash == 0 ? 0 : Math.Max(0, Money.Add(cash, -amount)), 0)
        : Spend(cash, amount, Settings.BankruptcyIncrement);

    // Closed form of the source while(cash < 0) loop. Widening the rescue
    // calculation avoids negating Int64.MinValue and billions of loop iterations;
    // the actual subtraction and final counters must still fit signed Int64.
    // ExAV wraps here instead (unchecked long); see MoneyLimitException (ECON-D033).
    internal static (long Cash, long TopUps) Spend(long cash, long amount, long increment)
    {
        try
        {
            var remainder = checked(cash - amount);
            var count = remainder < 0 ? (-(Int128)remainder + increment - 1) / increment : 0;
            return (checked((long)(remainder + count * increment)),checked((long)count));
        }
        catch (OverflowException) { throw new MoneyLimitException(); }
    }
}
