using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// P8-15 stock trading authority (ECON-D018, D019, D031). A trade re-reviews its
// company quote, whose amount is the unit price and whose reason is the market
// status; an intervening update or trade that moved the price, or the market
// closing, is staleRevision. The domain then revalidates the hours (ECON-D038,
// P8-16), the units in the market or held and the cash MAX. Refusals book, change
// and draw nothing: a closed market, too many units, too little cash or a stored
// price out of range is operationUnavailable.
public sealed partial class SessionHost
{
    private string? TradeStock(TradeStockCommand command)
    {
        try
        {
            if (command.Query.Subject != EconomyCompany || command.Amount < 1) return "invalidInput";
            var trade = command.Action switch { "buy" => StockTrade.Buy, "sell" => StockTrade.Sell, _ => (StockTrade?)null };
            if (trade == null) return "invalidInput";
            using var review = ReviewQuote(command.Query, () => PreviewEconomy(command.Query));
            var before = EconomyState(command.Query);
            var quote = InspectEconomy(before, command.Query);
            if (quote.Amount != command.ExpectedPrice) return "staleRevision";
            var next = StockTrading.Trade(before.Construction, quote.Company!.Id, trade.Value, command.Amount, before.Clock.Time);
            var after = before.Successor(before.Revision, next, before.ConstructionMode);
            MixedWire.ValidateTransition(before, after);
            mixedState = after;
            ConsumeQuote(command.Query); return null;
        }
        catch (StockRefusedException) { return "operationUnavailable"; }
        catch (InvalidOperationException ex) when (ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return ex.Message; }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(ex, "invalidInput"); }
    }
}
