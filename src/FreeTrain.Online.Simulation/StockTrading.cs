// ExAV 883cf7d/trunk/plugins/jp.co.tripod.chiname.financial.stockmarket/
// {StockData,StockCompanyModule,StockMarketForm}.cs. Original authors, LGPL-2.1-or-later.
// P8-15 stock trading domain: StockData.buy/sell with the 1% commission, price
// impact, market units, average book cost and Others bookings, plus the form's
// MAX (calcBuyableStocks) and the holdings values. The market itself (trends,
// updates, events, accounts) is StockEconomy (P8-14); panels are P8-16.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public enum StockTrade { Buy, Sell }
// StockCompanyModule.onTrading: NEW_OWNERSHIP, UPDATE_OWNERSHIP, LOST_OWNERSHIP.
public enum StockOwnership { New, Update, Lost }

// Why an authoritative trade was refused. Nothing was booked or changed.
// Closed: outside business hours or on a holiday (ECON-D038).
// Quantity: more units than the market floats (buy) or than are held (sell).
// Funds: more units than the MAX button would offer with the current cash.
// Overflow: ECON-D019, a stored Int32 field (price, average) would leave its range.
public enum StockRefusal { Closed, Quantity, Funds, Overflow }
public sealed class StockRefusedException(StockRefusal reason) : InvalidOperationException("Stock trade refused: " + reason)
{
    public StockRefusal Reason { get; } = reason;
}

// One StockData.buy/sell: the company afterwards, the units actually traded
// (after the source clamp), the commission and the booked total (spent on a buy,
// earned on a sale).
public sealed record StockTradeResult(StockMarketCompany Company, int Amount, long Commission, long Total, StockOwnership Ownership);

public static class StockTrading
{
    // StockCompanyModule.numUNIT: one trading unit (百株) is 100 shares. Amounts,
    // owned and in-market counts are units; Price is the unit price.
    public const int Unit = StockEconomy.Unit;

    // StockCompanyModule.calcCommition: 1% of the trade, truncated.
    // ECON-D019 (owner-directed correction, ECON-POLICY-001): ExAV evaluates this in
    // Int32 ((int)((long)price)*number/100: the cast binds to price only) and
    // overflows on large trades; compute in checked Int64.
    public static long Commission(int priceU, long amount) => checked(priceU * amount) / 100;

    // StockMarketForm.totalExpense / totalIncom: amount*price +/- commission.
    // ECON-D019: ExAV evaluates this in Int32 (e.g. amount*currentPriceU) and
    // overflows on large trades; compute in checked Int64.
    public static long BuyTotal(int priceU, long amount) => checked(checked(priceU * amount) + Commission(priceU, amount));
    public static long SellTotal(int priceU, long amount) => checked(checked(priceU * amount) - Commission(priceU, amount));

    // StockCompanyModule.calcBuyableStocks, the buy editor's MAX: 99% of the cash
    // in whole units at the current price, capped by the units in the market.
    // ExAV computes capital*99 in Int64, which cannot wrap for in-range cash
    // here; Int128 keeps the bound exact up to the ECON-D033 money limit.
    public static int BuyableUnits(StockMarketCompany company, long cash)
    {
        ArgumentNullException.ThrowIfNull(company);
        if (company.Price == 0) return 0;
        var n = (Int128)cash * 99 / company.Price / 100;
        return n > company.InMarket ? company.InMarket : (int)n;
    }

    // StockData.averageBoughtPriceU: book cost per held unit, commission included,
    // truncated. ExAV narrows it to Int32 unchecked; it is reported unnarrowed here
    // and a sale that would store it out of range is refused (ECON-D019).
    public static long AverageCost(StockMarketCompany company) =>
        company.Owned == 0 ? 0 : company.MoneySpent / company.Owned;
    // StockData.assessedAmount: current unit price times units held (Int64 in source).
    public static long Assessed(StockMarketCompany company) => (long)company.Price * company.Owned;
    // StockData.benefitPerUnit: price less average cost less one unit's commission.
    public static long BenefitPerUnit(StockMarketCompany company) =>
        company.Owned == 0 ? 0 : (long)company.Price - AverageCost(company) - Commission(company.Price, 1);

    // StockData.buy: clamp to the units in the market, refuse a non-positive amount
    // (null), spend amount*price + commission under Others, add the spend to the
    // book cost and raise the price by price*amount/total.
    public static StockTradeResult? Buy(StockMarketCompany company, int amount)
    {
        ArgumentNullException.ThrowIfNull(company);
        if (amount > company.InMarket) amount = company.InMarket;
        if (amount <= 0) return null;
        var price = company.Price;
        var commission = Commission(price, amount);
        var total = BuyTotal(price, amount);
        // ECON-D019: ExAV evaluates this in Int32 (_currentPriceU*amount/numTotal)
        // and overflows on large trades; compute in checked Int64. The stored
        // Int32 price narrows with a check that refuses the trade atomically.
        var raised = Narrow(checked(price + checked((long)price * amount) / company.Total));
        var traded = company with
        {
            Owned = checked(company.Owned + amount), InMarket = company.InMarket - amount,
            MoneySpent = checked(company.MoneySpent + total),
        };
        return new(StockEconomy.Priced(traded, raised), amount, commission, total,
            company.Owned == 0 ? StockOwnership.New : StockOwnership.Update);
    }

    // StockData.sell: clamp to the units held, refuse a non-positive amount (null),
    // earn amount*price - commission under Others, lower the price by
    // price*amount/total and reset the book cost to the prior average times the
    // remaining units (so a sale never changes the average).
    public static StockTradeResult? Sell(StockMarketCompany company, int amount)
    {
        ArgumentNullException.ThrowIfNull(company);
        if (amount > company.Owned) amount = company.Owned;
        if (amount <= 0) return null;
        var price = company.Price;
        var commission = Commission(price, amount);
        var total = SellTotal(price, amount);
        var average = Average(company);
        var owned = company.Owned - amount;
        // ECON-D019: ExAV evaluates this in Int32 (_currentPriceU*amount/numTotal
        // and prev*_numOwn) and overflows on large trades; compute in checked Int64.
        var lowered = Narrow(checked(price - checked((long)price * amount) / company.Total));
        var traded = company with
        {
            Owned = owned, InMarket = checked(company.InMarket + amount), MoneySpent = checked((long)average * owned),
        };
        return new(StockEconomy.Priced(traded, lowered), amount, commission, total,
            owned == 0 ? StockOwnership.Lost : StockOwnership.Update);
    }

    // StockMarketForm.btnBuy_Click/btnSell_Click through StockCompanyModule.buy/sell,
    // as one authoritative command on the world's market. The reviewing client
    // offers at most the editor's limits; FIFO execution revalidates them against
    // the current state (ECON-D018: price, quantity and cash; ECON-D038: business
    // hours) and refuses rather than re-clamps. The trade books one Others entry
    // with its own bankruptcy rescues; a refusal books and changes nothing.
    public static MixedConstructionState Trade(MixedConstructionState before, string companyId, StockTrade trade, int amount, GameTime time)
    {
        ArgumentNullException.ThrowIfNull(before); ArgumentNullException.ThrowIfNull(companyId);
        if (amount < 1) throw new ArgumentException("Invalid stock amount.");
        var economy = before.World.Economy?.State ?? throw new ArgumentException("The world has no stock market.");
        var stocks = economy.Stocks ?? throw new ArgumentException("The world has no stock market.");
        var index = -1;
        for (var i = 0; i < stocks.Companies.Length && index < 0; i++) if (stocks.Companies[i].Id == companyId) index = i;
        if (index < 0) throw new ArgumentException("Unknown listed company.");
        var company = stocks.Companies[index];
        // ECON-D038 (owner-directed correction of ECON-D018, 5 December 2026): ExAV's
        // StockMarketForm trades at any game time and shows the market status only
        // as a label; the owner directed that trades be admitted only while the
        // market is open (09:00-17:00 on weekdays), as the bank counter is.
        if (StockMarketSchedule.Status(time) != StockMarketStatus.Open) throw new StockRefusedException(StockRefusal.Closed);
        if (amount > (trade == StockTrade.Buy ? company.InMarket : company.Owned)) throw new StockRefusedException(StockRefusal.Quantity);
        // The MAX (calcBuyableStocks) with the current cash is the most a buy may take.
        if (trade == StockTrade.Buy && amount > BuyableUnits(company, before.Accounts.Cash)) throw new StockRefusedException(StockRefusal.Funds);
        var result = trade == StockTrade.Buy ? Buy(company, amount) : Sell(company, amount);
        var calls = trade == StockTrade.Buy ? EconomyReceipts.StockBought(result!.Total) : EconomyReceipts.StockSold(result!.Total);
        var market = stocks with { Companies = stocks.Companies.SetItem(index, result.Company) };
        return before.ReplaceEconomy(before.World.Revision, new EconomyGraph(economy with { Stocks = market }), calls, time,
            trade == StockTrade.Buy ? EconomyOperations.StockBuy : EconomyOperations.StockSell);
    }

    // ECON-D019: the stored Int32 fields narrow with a check; a value out of range
    // refuses the trade atomically instead of wrapping as ExAV does.
    private static int Narrow(long value) =>
        value is < int.MinValue or > int.MaxValue ? throw new StockRefusedException(StockRefusal.Overflow) : (int)value;
    private static int Average(StockMarketCompany company) =>
        company.Owned == 0 ? 0 : Narrow(company.MoneySpent / company.Owned);
}
