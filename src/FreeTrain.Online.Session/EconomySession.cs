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
        EconomyCompany = "company", EconomyStadium = "stadium";

    private MixedSessionState EconomyState(EconomyQuery query)
    {
        if (query.ExpectedWorldEpoch < 1 || query.ExpectedRevision < 0 || query.ExpectedMinute < 0 || query.Subject == null || query.Id == null)
            throw new ArgumentException("invalidInput");
        if (query.ExpectedWorldEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
        var state = mixedState ?? throw new InvalidOperationException("operationUnavailable");
        if (state.World.Economy == null) throw new InvalidOperationException("operationUnavailable");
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
        var economy = state.World.Economy!.State;
        // A subject that is absent now (removed, repaid, matured) needs a fresh review.
        InvalidOperationException Gone() => new("staleRevision");
        switch (query.Subject)
        {
            case EconomySubsidiary:
            {
                var id = EconomyId(query.Id);
                var city = state.World.City ?? throw Gone();
                var s = city.State.Structures.SingleOrDefault(c => c.Id == id) is { Construction.IsEmpty: true, Subsidiary: {} } c ? c : throw Gone();
                var market = economy.Subsidiaries;
                var listing = market.Listed.SingleOrDefault(l => l.StructureId == id);
                var owned = city.Profile.Structure(s.Definition).Kind == CityStructureKind.Half ? market.OwnedHalves.Contains(id) : s.Owned;
                return new(query, null, s.Subsidiary!.MarketPrice,
                    Subsidiary: new(id, listing != null, owned, listing?.ListedMinute, s.Subsidiary.MarketPrice));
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
                return new(query, null, company.Price, Company: EconomyWire.Company(company));
            }
            case EconomyStadium:
            {
                var id = EconomyId(query.Id);
                var stadium = economy.Stadiums.SingleOrDefault(s => s.OwnerId == id) ?? throw Gone();
                return new(query, null, StadiumSeason.UpkeepCost, Stadium: EconomyWire.Stadium(stadium));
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
}
