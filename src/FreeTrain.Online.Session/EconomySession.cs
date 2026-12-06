using System.Globalization;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// P8-05 economic authority (ECON-D031). Inspection and quotes are read-only for
// every authenticated role. Transactions join the command FIFO, where Observers
// are refused before dispatch; Owner and Operator spend as for construction.
// Each command revalidates its quote at execution and books one receipt.
public sealed partial class SessionHost
{
    public const string EconomySubsidiary = "subsidiary", EconomyLoan = "loan", EconomyDeposit = "deposit",
        EconomyCompany = "company", EconomyStadium = "stadium", EconomyBank = "bank";

    private MixedSessionState EconomyState(EconomyQuery query)
    {
        if (query.ExpectedWorldEpoch < 1 || query.ExpectedRevision < 0 || query.ExpectedMinute < 0 || query.Subject == null || query.Id == null)
            throw new ArgumentException("invalidInput");
        if (query.ExpectedWorldEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
        var state = mixedState ?? throw new InvalidOperationException("operationUnavailable");
        // P8-09: every city world has the subsidiary market; P8-11: every mixed
        // world has the bank. Without economy state they are the empty economy.
        // Stocks and stadiums need their state.
        if (state.World.Economy == null && !(query.Subject == EconomySubsidiary && state.World.City != null) &&
            query.Subject is not (EconomyBank or EconomyLoan or EconomyDeposit))
            throw new InvalidOperationException("operationUnavailable");
        if (query.ExpectedContentVersion != ProtocolIdentity.MixedContent) throw new ArgumentException("invalidInput");
        ValidateQuoteRevision(query.ExpectedRevision, state.Revision);
        ValidateQuoteMinute(query.ExpectedMinute);
        return state;
    }
    // Canonical positive decimal, as the Int64 wire converter writes it.
    private static long EconomyId(string id) =>
        long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0 &&
        value.ToString(CultureInfo.InvariantCulture) == id ? value : throw new ArgumentException("invalidInput");

    private static EconomyPreviewRead InspectEconomy(MixedSessionState state, EconomyQuery query)
    {
        var economy = state.World.Economy?.State ?? Simulation.EconomyState.Empty;
        // A subject that is absent now (removed, repaid, matured) needs a fresh review.
        InvalidOperationException Gone() => new("staleRevision");
        switch (query.Subject)
        {
            case EconomySubsidiary:
            {
                var id = EconomyId(query.Id);
                var company = SubsidiaryTrading.Company(state.World, id) ?? throw Gone();
                var v = SubsidiaryTrading.View(state.World, company);
                return new(query, null, v.MarketPrice,
                    Subsidiary: new(id, v.Listed, v.Owned, v.ListedMinute, v.MarketPrice, v.Profit, v.Sales, v.Cost));
            }
            case EconomyLoan:
            {
                var id = EconomyId(query.Id);
                var loan = economy.Bank.Loans.SingleOrDefault(l => l.Id == id) ?? throw Gone();
                return new(query, loan.Closed ? "operationUnavailable" : null, BankTimers.AmountDue(loan), Loan: EconomyWire.Loan(loan));
            }
            case EconomyDeposit:
            {
                var id = EconomyId(query.Id);
                var deposit = economy.Bank.Deposits.SingleOrDefault(d => d.Id == id) ?? throw Gone();
                return new(query, deposit.Closed ? "operationUnavailable" : null, BankTimers.AmountDue(deposit), Deposit: EconomyWire.Deposit(deposit));
            }
            case EconomyCompany:
            {
                if (query.Id.Length is < 1 or > EconomyWire.MaximumStockId || query.Id.Any(char.IsControl)) throw new ArgumentException("invalidInput");
                var company = economy.Stocks?.Companies.SingleOrDefault(c => c.Id == query.Id) ?? throw Gone();
                // ECON-D038 (P8-16): a quote outside business hours says why it cannot
                // execute, so a review held across the close is stale.
                var open = StockMarketSchedule.Status(state.Clock.Time) == StockMarketStatus.Open;
                return new(query, open ? null : "operationUnavailable", company.Price, Company: EconomyWire.Company(company));
            }
            case EconomyStadium:
            {
                var id = EconomyId(query.Id);
                var stadium = economy.Stadiums.SingleOrDefault(s => s.OwnerId == id) ?? throw Gone();
                return new(query, null, StadiumSeason.UpkeepCost, Stadium: EconomyWire.Stadium(stadium));
            }
            case EconomyBank:
            {
                // The single bank (BankModule's otherObjects entry) is id 1.
                if (query.Id != BankId) throw new ArgumentException("invalidInput");
                var counter = BankCounterRead(economy.Bank, state.Clock.Time);
                return new(query, counter.Status == "open" ? null : "operationUnavailable", counter.DebtLimit, Bank: counter);
            }
            default: throw new ArgumentException("invalidInput");
        }
    }
    public EconomyPreviewRead PreviewEconomy(EconomyQuery query)
    {
        lock (gate)
        {
            return BuildQuote<EconomyQuery, EconomyPreviewRead>(query, () => InspectEconomy(EconomyState(query), query), query.ExpectedMinute);
        }
    }

    // P8-09 MarketWindow 購入/売却 (ECON-D008, D031). The quote's price is the
    // amount; FIFO revalidates it with the listing and ownership. A company
    // repriced, delisted, bought, sold or removed since review is staleRevision;
    // buying an unlisted or owned company, or selling an unowned one, on a
    // current quote is operationUnavailable (the source window never offers it).
    private string? TradeSubsidiary(TradeSubsidiaryCommand command)
    {
        try
        {
            if (command.Query.Subject != EconomySubsidiary) return "invalidInput";
            var trade = command.Action switch { "buy" => SubsidiaryTrade.Buy, "sell" => SubsidiaryTrade.Sell, _ => (SubsidiaryTrade?)null };
            if (trade == null) return "invalidInput";
            using var review = ReviewQuote(command.Query, () => PreviewEconomy(command.Query));
            var before = EconomyState(command.Query);
            var quote = InspectEconomy(before, command.Query);
            if (quote.Amount != command.ExpectedPrice) return "staleRevision";
            var company = SubsidiaryTrading.Company(before.World, quote.Subsidiary!.StructureId)!;
            if (!SubsidiaryTrading.CanTrade(before.World, company, trade.Value)) return "operationUnavailable";
            var next = SubsidiaryTrading.Trade(before.Construction, company.Id, trade.Value, before.Clock.Time);
            var after = before.Successor(before.Revision, next, before.ConstructionMode);
            MixedWire.ValidateTransition(before, after);
            mixedState = after;
            ConsumeQuote(command.Query); return null;
        }
        catch (InvalidOperationException ex) when (ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return ex.Message; }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(ex, "invalidInput"); }
    }

    private static MixedSessionState InvestStadiumCandidate(MixedSessionState state, long owner, string action)
    {
        var economy = state.World.Economy!.State;
        var index = economy.Stadiums.Select((s, i) => (s, i)).Single(p => p.s.OwnerId == owner).i;
        var (stadium, receipts) = action == "reinforce" ? StadiumSeason.Reinforce(economy.Stadiums[index]) : StadiumSeason.Publicize(economy.Stadiums[index]);
        var next = state.Construction.ReplaceEconomy(state.World.Revision,
            new EconomyGraph(economy with { Stadiums = economy.Stadiums.SetItem(index, stadium) }), receipts, state.Clock.Time,
            action == "reinforce" ? EconomyOperations.StadiumReinforce : EconomyOperations.StadiumPublicity);
        return state.Successor(state.Revision, next, state.ConstructionMode);
    }
    private string? InvestStadium(InvestStadiumCommand command)
    {
        try
        {
            if (command.Query.Subject != EconomyStadium || command.Action is not ("reinforce" or "publicize")) return "invalidInput";
            using var review = ReviewQuote(command.Query, () => PreviewEconomy(command.Query));
            var before = EconomyState(command.Query);
            var quote = InspectEconomy(before, command.Query);
            // The quote is the cost; a changed cost needs a fresh review.
            if (quote.Amount != command.ExpectedCost) return "staleRevision";
            var after = InvestStadiumCandidate(before, EconomyId(command.Query.Id), command.Action);
            MixedWire.ValidateTransition(before, after);
            mixedState = after;
            ConsumeQuote(command.Query); return null;
        }
        catch (InvalidOperationException ex) when (ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return ex.Message; }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(ex, "invalidInput"); }
    }

    // P8-19 StadiumPropertyDialog.onOK (ECON-D029, D031). Free and drawless: no quote.
    // The command carries the names its draft was edited from, so a draft survives game
    // phases (which advance the owner's revision) and is stale only after a peer's
    // rename. A gone stadium is staleRevision; unchanged names change nothing.
    private string? RenameStadium(RenameStadiumCommand command)
    {
        try
        {
            var before = mixedState;
            if (before == null) return "operationUnavailable";
            var economy = before.World.Economy?.State;
            var index = economy == null ? -1 : economy.Stadiums.Select((s, i) => (s, i)).FirstOrDefault(p => p.s.OwnerId == command.OwnerId, (null!, -1)).Item2;
            if (index < 0) return "staleRevision";
            var current = economy!.Stadiums[index];
            var renamed = StadiumSeason.Rename(current, command.StadiumName, command.TeamName);
            if (current.StadiumName != command.ExpectedStadiumName || current.TeamName != command.ExpectedTeamName) return "staleRevision";
            if (renamed == current) return null;
            var next = before.Construction.ReplaceEconomy(before.World.Revision,
                new EconomyGraph(economy with { Stadiums = economy.Stadiums.SetItem(index, renamed) }), [], before.Clock.Time,
                EconomyOperations.StadiumRename);
            var after = before.Successor(before.Revision, next, before.ConstructionMode);
            MixedWire.ValidateTransition(before, after);
            mixedState = after;
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(ex, "invalidInput"); }
    }
}
