// ExAV 883cf7d/trunk/plugins/jp.co.tripod.chiname.financial.bank/
// {BankModule,BankConfig,BankCouterForm,FloatingAssets,DebtEx,FixedDeposit}.cs and plugin.xml.
// Original authors, LGPL-2.1-or-later.
// P8-11 bank domain: the counter's borrow, repay, deposit and cancel transactions
// with their gates, limit and source arithmetic. Due, warning and renewal timers
// are BankTimers (P8-04); codecs, transport and authority are P8-05.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public enum BankStatus { Open, Closed, Holiday }

// Why the counter refused a transaction. Nothing was booked, changed or drawn.
public enum BankRefusal { Closed, Unavailable, Limit, Funds, Repayment, Unchanged, Instrument }
public sealed class BankRefusedException(BankRefusal reason) : InvalidOperationException("Bank refused: " + reason)
{
    public BankRefusal Reason { get; } = reason;
}

// One committed counter transaction: the successor and its clock (new due and
// warning one-shots registered, closed instruments' callbacks cancelled).
public sealed record BankOutcome(MixedConstructionState Construction, ClockState Clock);

// The counter's per-instrument values (BankbookListHelper/BankCounterForm).
public sealed record BankInstrumentQuote(long Id, long AmountToday, long AmountDue);

public static class BankCounter
{
    // ECON-D015: BankConfig as the bundled manifest's <settings> leaves it
    // (<businessHour open="9" close="17"/>, deposit cancelable, debt repayable).
    // Content-bound constants, not world settings.
    public const int OpenHour = 9, CloseHour = 17;
    public const bool CanBorrow = true, CanRepay = true, CanDeposit = true, CanCancel = true;
    // The counter's three term radio buttons (rb_loan1/3/5, rb_deposit1/3/5).
    public static ImmutableArray<int> TermYears { get; } = [1, 3, 5];
    // ECON-D012 (owner-directed correction, ECON-POLICY-001): ExAV's
    // getDebtLimit is 5,000,000 - totalDebt, kept from the original FreeTrain
    // after ExAV scaled starting cash x1000 (15,000,000 -> 15,000,000,000). The
    // port scales the limit by the same x1000.
    public const long DebtLimitBase = 5_000_000_000;

    // BankConfig.isHoliday is Time.isWeekend (national holidays are ignored).
    public static bool IsHoliday(GameTime at) => at.IsWeekend;
    // BankModule.status: HOLIDAY, else OPEN when open <= hour < close.
    public static BankStatus Status(GameTime at) => IsHoliday(at) ? BankStatus.Holiday :
        at.HourOfDay >= OpenHour && at.HourOfDay < CloseHour ? BankStatus.Open : BankStatus.Closed;
    // ECON-D014 (owner-directed correction, ECON-POLICY-001): ExAV opens the
    // counter window when BankConfig.spanToOpen <= 0, which also holds during
    // 17:00-17:59 (it adds a day only when hour > closeHour) although status says
    // CLOSE. The port gates every transaction on status OPEN at FIFO execution and
    // shows the next opening: now when open, else the next weekday 09:00.
    public static long NextOpening(GameTime at)
    {
        if (Status(at) == BankStatus.Open) return at.AbsoluteMinute;
        var next = at.AbsoluteMinute - at.AbsoluteMinute % GameTime.Day + OpenHour * GameTime.Hour +
            (at.HourOfDay >= OpenHour ? GameTime.Day : 0);
        while (new GameTime(next).IsWeekend) next = checked(next + GameTime.Day);
        return next;
    }

    public static long DebtLimit(BankState bank) => checked(DebtLimitBase - bank.TotalDebt);

    // Counter form fills and clamps (btn_loan_max, btn_loan_set, btn_deposit95..25,
    // btn_deposit_set, btn_repay_set). The source clamps at its click, with the
    // messages 限度額一杯まで借り入れます, 全資金を預金します and
    // 返済額以上の額は支払われません. The port clamps while the request is reviewed; the
    // authoritative transaction then refuses an amount its fresh inputs exceed.
    public static (long Amount, bool Clamped) Clamp(long requested, long maximum) =>
        requested > maximum ? (maximum, true) : (requested, false);
    public static long DepositFill(long cash, int percent) => checked(cash * percent) / 100;

    // FloatingAsset/DebtEx.interestToday with the four-argument constructor (unit
    // period = term, _lastUnitTime = start): units and per-unit years are integer
    // quotients, so it is 0 before due. DebtEx adds the fixed (repaid) interest.
    public static long AmountToday(BankLoan loan, GameTime now)
    {
        double units = (now.AbsoluteMinute - loan.StartMinute) / loan.Term;
        double perUnit = loan.Term / GameTime.Year;
        var interest = checked((long)(loan.Principal * loan.Rate * perUnit * units));
        return checked(loan.Principal + checked(interest + loan.FixedInterest));
    }
    // FixedDeposit.interestToday: whole elapsed years at the one-year minimum rate.
    public static long AmountToday(BankDeposit deposit, GameTime now)
    {
        var years = Math.Floor((double)(now.AbsoluteMinute - deposit.StartMinute) / GameTime.Year);
        return checked(deposit.Principal + checked((long)(deposit.Principal * deposit.MinimumRate * years)));
    }
    public static ImmutableArray<BankInstrumentQuote> Loans(BankState bank, GameTime now) =>
        [..bank.Loans.Select(l => new BankInstrumentQuote(l.Id, AmountToday(l, now), BankTimers.AmountDue(l)))];
    public static ImmutableArray<BankInstrumentQuote> Deposits(BankState bank, GameTime now) =>
        [..bank.Deposits.Select(d => new BankInstrumentQuote(d.Id, AmountToday(d, now), BankTimers.AmountDue(d)))];
    // list_repay_SelectedIndexChanged: maxRepay sums the selection's amountToday.
    public static long MaximumRepayment(BankState bank, IReadOnlyList<long> loans, GameTime now) =>
        Selected(bank.Loans, loans, l => l.Id).Aggregate(0L, (t, l) => checked(t + AmountToday(l, now)));
    // What btn_cancel_now pays for the selection: amountDue once due, else amountToday.
    public static long CancellationAmount(BankState bank, IReadOnlyList<long> deposits, GameTime now) =>
        Selected(bank.Deposits, deposits, d => d.Id).Aggregate(0L, (t, d) => checked(t + Payout(d, now)));
    private static long Payout(BankDeposit d, GameTime now) =>
        now.AbsoluteMinute >= d.DueMinute ? BankTimers.AmountDue(d) : AmountToday(d, now);

    // BankModule.borrow after the counter's gates: new DebtEx (due one-shot, earn
    // the principal, warning) and _totalDebt += amount (BankTimers.OpenLoan).
    public static BankOutcome Borrow(MixedConstructionState before, ClockState clock, long amount, int years)
    {
        var (bank, now) = Open(before, clock, CanBorrow);
        if (amount < 1) throw new ArgumentException("Invalid loan amount.");
        if (amount > DebtLimit(bank)) throw new BankRefusedException(BankRefusal.Limit);
        var live = Live(clock);
        var (after, receipts) = BankTimers.OpenLoan(bank, amount, Term(years), live);
        return Commit(before, live.Capture(), after, receipts, now, EconomyOperations.BankBorrow);
    }

    // BankModule.deposit after the gates: new FixedDeposit (due one-shot, minimum
    // rate, spend the principal) and _totalDeposit += amount (BankTimers.OpenDeposit).
    public static BankOutcome Deposit(MixedConstructionState before, ClockState clock, long amount, int years)
    {
        var (bank, now) = Open(before, clock, CanDeposit);
        if (amount < 1) throw new ArgumentException("Invalid deposit amount.");
        if (amount > before.Accounts.Cash) throw new BankRefusedException(BankRefusal.Funds);
        var live = Live(clock);
        var (after, receipts) = BankTimers.OpenDeposit(bank, amount, Term(years), live);
        return Commit(before, live.Capture(), after, receipts, now, EconomyOperations.BankDeposit);
    }

    // btn_repay_set: spread the amount over the selected loans in selection order,
    // repaying each in full while the remainder exceeds it, then the rest.
    public static BankOutcome Repay(MixedConstructionState before, ClockState clock, IReadOnlyList<long> loans, long amount)
    {
        var (bank, now) = Open(before, clock, CanRepay);
        if (amount < 1) throw new ArgumentException("Invalid repayment.");
        var selected = Selected(bank.Loans, loans, l => l.Id);
        if (amount > MaximumRepayment(bank, loans, now)) throw new BankRefusedException(BankRefusal.Repayment);
        var calls = ImmutableArray.CreateBuilder<AccountCall>();
        var working = bank;
        foreach (var id in selected.Select(l => l.Id))
        {
            var loan = working.Loans.Single(l => l.Id == id);
            var today = AmountToday(loan, now);
            if (today < amount) { amount -= today; working = RepayOne(working, loan, today, now, calls); }
            else { working = RepayOne(working, loan, amount, now, calls); break; }
        }
        return Commit(before, clock, working, calls.ToImmutable(), now, EconomyOperations.BankRepay);
    }
    // DebtEx.Repay with BankModule.repay's running-total update.
    private static BankState RepayOne(BankState bank, BankLoan loan, long amount, GameTime now, ImmutableArray<AccountCall>.Builder calls)
    {
        calls.AddRange(EconomyReceipts.LoanRepaid(amount));
        // ECON-D035 (owner-directed correction, 5 December 2026; was ECON-Q001):
        // ExAV's BankModule.repay subtracts the payment from _totalDebt after
        // DebtEx.Repay, even when the payment closed the loan and Cancel has already
        // recalculated the totals. With ECON-D011's remove-then-recalculate that
        // subtracts a closing repayment twice (a sole loan repaid in full leaves
        // totalDebt at minus the payment). A closing repayment therefore takes the
        // totals from the recalculation only; partial repayments keep the decrement.
        if (AmountToday(loan, now) == amount) return Close(bank, loan);
        // Partial: fix the elapsed-time interest share of the payment (binary64 in
        // source order, truncating cast) and reduce the principal by the rest.
        double fraction = loan.Rate * (now.AbsoluteMinute - loan.StartMinute) / GameTime.Year;
        var real = checked((long)(amount / (1.0 + fraction)));
        // ExAV lets a large late partial repayment drive the corpus to zero or below
        // (the fixed share grows with each payment); its due would then spend a
        // negative amount. The port refuses such a payment atomically (P8-11 finding
        // ECON-F003); a full repayment of amountToday is always admitted.
        if (loan.Principal - real < 1) throw new BankRefusedException(BankRefusal.Repayment);
        var repaid = loan with { Principal = loan.Principal - real, FixedInterest = checked(loan.FixedInterest + (amount - real)) };
        return bank with { Loans = bank.Loans.Replace(loan, repaid), TotalDebt = checked(bank.TotalDebt - amount) };
    }

    // btn_cancel_now (immediately: FixedDeposit.Cancel earns amountDue once due,
    // else amountToday) or btn_cancel_maturity (CancelAtDue clears auto_continue;
    // STATUS_UPDATING books and recalculates nothing).
    public static BankOutcome Cancel(MixedConstructionState before, ClockState clock, IReadOnlyList<long> deposits, bool atMaturity)
    {
        var (bank, now) = Open(before, clock, CanCancel);
        var selected = Selected(bank.Deposits, deposits, d => d.Id);
        var calls = ImmutableArray.CreateBuilder<AccountCall>();
        var working = bank;
        foreach (var d in selected)
        {
            if (atMaturity) { working = working with { Deposits = working.Deposits.Replace(d, d with { RenewAtDue = false }) }; continue; }
            calls.AddRange(EconomyReceipts.DepositClosed(Payout(d, now)));
            working = Close(working, d);
        }
        // Marking deposits that are already marked changes nothing; the source
        // repeats the no-op silently, the port refuses an empty transaction.
        if (atMaturity && working.Deposits.SequenceEqual(bank.Deposits)) throw new BankRefusedException(BankRefusal.Unchanged);
        return Commit(before, clock, working, calls.ToImmutable(), now, EconomyOperations.BankDepositCancel);
    }

    // FloatingAsset.Cancel with the bank's CANCELING handler: the instrument leaves
    // its list and the totals are recalculated (ECON-D011 removes first).
    // ECON-D036 (owner-directed correction, 5 December 2026; was ECON-Q002): ExAV's
    // FloatingAsset registers its due one-shot once and Cancel never unregisters it,
    // so a loan repaid in full is charged principal plus interest again at its
    // original due date, an early-cancelled deposit renews silently every term and a
    // deposit set to cancel at maturity and then cancelled pays out twice. The port
    // drops the instrument with its due (and warning, ECON-D016) callback, so a
    // closed instrument is never retained.
    internal static BankState Close(BankState bank, BankLoan loan) => BankTimers.Recalculate(bank with { Loans = bank.Loans.Remove(loan) });
    internal static BankState Close(BankState bank, BankDeposit deposit) => BankTimers.Recalculate(bank with { Deposits = bank.Deposits.Remove(deposit) });

    private static long Term(int years) =>
        TermYears.Contains(years) ? years * GameTime.Year : throw new ArgumentException("The counter offers 1, 3 and 5 year terms.");
    private static (BankState Bank, GameTime Now) Open(MixedConstructionState before, ClockState clock, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(before); ArgumentNullException.ThrowIfNull(clock);
        if (!enabled) throw new BankRefusedException(BankRefusal.Unavailable);
        var now = new GameTime(clock.AbsoluteMinute);
        if (Status(now) != BankStatus.Open) throw new BankRefusedException(BankRefusal.Closed);
        // Every mixed world has the bank (ExAV creates BankModule on each new
        // world); without economy state it is the empty bank.
        return ((before.World.Economy?.State ?? EconomyState.Empty).Bank, now);
    }
    private static ImmutableArray<T> Selected<T>(ImmutableArray<T> items, IReadOnlyList<long> ids, Func<T, long> id)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0 || ids.Count > Clock.MaximumPending || ids.Distinct().Count() != ids.Count)
            throw new ArgumentException("Invalid bank selection.");
        var byId = items.ToDictionary(id);
        return [..ids.Select(i => byId.TryGetValue(i, out var item) ? item : throw new BankRefusedException(BankRefusal.Instrument))];
    }
    // Commands never run inside a minute, so registrations need no handler.
    private static Clock Live(ClockState clock) => Clock.Restore(clock, null, _ => static () => { });
    private static BankOutcome Commit(MixedConstructionState before, ClockState clock, BankState after,
        ImmutableArray<AccountCall> calls, GameTime now, string operation)
    {
        var economy = before.World.Economy?.State ?? EconomyState.Empty;
        var next = before.ReplaceEconomy(before.World.Revision, new EconomyGraph(economy with { Bank = after }), calls, now, operation);
        return new(next, EconomyTeardown.Cancel(clock, before.World, next.World));
    }
}
