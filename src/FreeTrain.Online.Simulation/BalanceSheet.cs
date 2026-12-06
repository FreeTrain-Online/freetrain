// P8-21 computed balance sheet: a port adaptation of ExAV 883cf7d/trunk
// core/world/accounting/BalanceSheetForm.cs, whose core/res/balanceSheet.html shows
// literal sample values (資産評価 123, 資金 500,000,000, 負債 111) and binds nothing.
// Original authors, LGPL-2.1-or-later.
//
// Every line is a named ExAV quantity (ECON-D007 as amended by ECON-D041/D042):
//   cash          AccountManager.liquidAssets
//   deposits      BankModule.totalDeposit (ECON-D041; ECON-D011-corrected running total)
//   securities    StockCompanyModule.calcTotalAssessedAmount = sum of StockData.assessedAmount
//                 (currentPriceU x numOwn) over the retained stocks
//   subsidiaries  SubsidiaryCompany.price over the owned companies (the 自社 list's 評価額)
//   land          World.landValue at each owned LandPropertyVoxel, what selling it earns
//   trains        Train.sell's reimbursement type.price(length) / (useYears + 2) (ECON-D042)
//   loans         BankModule.totalDebt (ECON-D041; the sales report's Debts, ECON-D005)
// Rail, stations, the stadium and other structures without a sale value are not lines.
// The core Debt list is always empty (ECON-D005), so loans are the only liability.
// Lines and totals are Int128, so a report never throws (ECON-D033): each line is a
// sum of Int64 values, which no reachable world can carry past Int128.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public sealed record BalanceSheetLine(Int128 Amount, int Count);
public sealed record BalanceSheetResult(Int128 Cash, BalanceSheetLine Deposits, BalanceSheetLine Securities,
    BalanceSheetLine Subsidiaries, BalanceSheetLine Land, BalanceSheetLine Trains, BalanceSheetLine Loans)
{
    public Int128 Assets => Cash + Deposits.Amount + Securities.Amount + Subsidiaries.Amount + Land.Amount + Trains.Amount;
    public Int128 Liabilities => Loans.Amount;
    public Int128 Net => Assets - Liabilities;
}

public static class BalanceSheet
{
    public static BalanceSheetResult Compute(MixedConstructionState construction, GameTime now)
    {
        var world = construction.World;
        var economy = world.Economy?.State ?? EconomyState.Empty;
        var bank = economy.Bank;
        // ECON-D041 (owner decision, P8-21): ECON-D007 valued deposits and loans at each
        // instrument's amountToday. The owner chose ExAV's own aggregates instead,
        // BankModule.totalDeposit/totalDebt (amountDue sums at each recalculation, moved by
        // principal and repayments in between), so the sheet agrees with the sales report
        // and the bank counter. A running total may differ from any sum of the lists and is
        // shown as it is, even negative. Counts are the instruments held.
        var deposits = new BalanceSheetLine(bank.TotalDeposit, bank.Deposits.Length);
        var loans = new BalanceSheetLine(bank.TotalDebt, bank.Loans.Length);
        var held = economy.Stocks?.Companies.Where(c => c.Owned > 0).ToImmutableArray() ?? [];
        var securities = Line(held.Select(StockTrading.Assessed));
        var subsidiaries = Line(SubsidiaryTrading.Market(world, SubsidiaryTrade.Sell).Select(v => v.MarketPrice));
        var land = world.City is { } city ? Line(city.State.Properties.Select(p => (long)CityHeat.Value(world, p.Location))) : new(0, 0);
        // ECON-D042 (owner decision, P8-21): ECON-D007 excluded trains as having no source
        // valuation, but ExAV Train.sell reimburses type.price(length) / (useYears + 2). The
        // owner added the line: what selling each train now would earn (0 without a
        // purchase time, where the source books nothing).
        var trains = world.Fleet is { } fleet
            ? Line(fleet.Trains.Select(t => fleet.Profile.Resolve(t.Definition).ResaleValue(t.Cars.Length, t.PurchaseMinute, now.AbsoluteMinute)))
            : new(0, 0);
        return new(construction.Accounts.Cash, deposits, securities, subsidiaries, land, trains, loans);
    }

    private static BalanceSheetLine Line(IEnumerable<long> values)
    {
        Int128 sum = 0; var count = 0;
        foreach (var v in values) { sum += v; count++; }
        return new(sum, count);
    }
}
