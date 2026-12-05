using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// P8-11 bank counter authority (ECON-D014, D031). Each transaction re-reviews its
// bank quote (debt limit and open status), then the domain revalidates status,
// term, limit, cash, selection and payout at FIFO execution. Refusals book,
// change and draw nothing: a closed counter or an amount the fresh inputs exceed
// is operationUnavailable; an instrument that no longer exists, or a changed
// cancellation payout, is staleRevision.
public sealed partial class SessionHost
{
    private const string BankId = "1";

    private static BankCounterRead BankCounterRead(BankState bank, GameTime now) => new(
        BankCounter.Status(now) switch { BankStatus.Open => "open", BankStatus.Closed => "closed", _ => "holiday" },
        BankCounter.NextOpening(now), BankCounter.DebtLimit(bank), bank.TotalDebt, bank.TotalDeposit,
        [..BankCounter.TermYears.Select(y => new BankTermRead(y, BankTimers.LoanRate(y * GameTime.Year), BankTimers.DepositRate(y * GameTime.Year)))],
        [..BankCounter.Loans(bank, now).Select(Instrument)], [..BankCounter.Deposits(bank, now).Select(Instrument)]);
    private static BankInstrumentRead Instrument(BankInstrumentQuote q) => new(q.Id, q.AmountToday, q.AmountDue);

    private string? BankTransaction(EconomyQuery query, Func<MixedSessionState, BankOutcome> run)
    {
        try
        {
            if (query.Subject != EconomyBank || query.Id != BankId) return "invalidInput";
            using var review = ReviewQuote(query, () => PreviewEconomy(query));
            var before = EconomyState(query);
            var outcome = run(before);
            var after = before.Successor(before.Revision, outcome.Construction, before.ConstructionMode, clock: outcome.Clock);
            MixedWire.ValidateTransition(before, after);
            mixedState = after;
            ConsumeQuote(query); return null;
        }
        catch (BankRefusedException ex) { return ex.Reason == BankRefusal.Instrument ? "staleRevision" : "operationUnavailable"; }
        catch (InvalidOperationException ex) when (ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return ex.Message; }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(ex, "invalidInput"); }
    }

    private string? BorrowBank(BorrowBankCommand command) =>
        BankTransaction(command.Query, s => BankCounter.Borrow(s.Construction, s.Clock.Capture(), command.Amount, command.Years));
    private string? DepositBank(DepositBankCommand command) =>
        BankTransaction(command.Query, s => BankCounter.Deposit(s.Construction, s.Clock.Capture(), command.Amount, command.Years));
    private string? RepayBank(RepayBankCommand command) =>
        BankTransaction(command.Query, s => BankCounter.Repay(s.Construction, s.Clock.Capture(), command.Loans, command.Amount));
    private string? CancelDeposit(CancelDepositCommand command) =>
        BankTransaction(command.Query, s =>
        {
            var atMaturity = command.Mode switch { "now" => false, "atMaturity" => true, _ => throw new ArgumentException("invalidInput") };
            var bank = (s.World.Economy?.State ?? Simulation.EconomyState.Empty).Bank;
            // The reviewed payout: amountToday (amountDue once due) now, nothing at maturity.
            var payout = atMaturity ? 0 : BankCounter.CancellationAmount(bank, command.Deposits, s.Clock.Time);
            if (command.ExpectedAmount != payout) throw new InvalidOperationException("staleRevision");
            return BankCounter.Cancel(s.Construction, s.Clock.Capture(), command.Deposits, atMaturity);
        });
}
