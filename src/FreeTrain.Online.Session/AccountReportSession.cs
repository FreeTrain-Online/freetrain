using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// P8-06 sales report (AccountSummaryWindow) and P8-07 daily/monthly histories
// (HistoryViewDays/HistoryViewMonths). Read-only for every authenticated role:
// no booking, mutation, random draw or quote. Rollover is lazy, so the
// observation is HistoryAt(now); nothing is scheduled or stored by reading it.
public sealed partial class SessionHost
{
    public AccountReportRead AccountReport(AccountReportQuery query)
    {
        lock (gate)
        {
            var (state, now, history) = ObserveAccounts(query);
            var accounts = state.Construction.Accounts;
            static AccountPeriodsRead Periods(AccountRecorder r) =>
                new(r.Day, r.Yesterday, r.MonthTotal, r.LastMonth, r.YearTotal, r.LastYear);
            // ECON-D005 (owner-directed correction): ExAV shows AccountManager.totalDebts,
            // which is always 0 because no bundled code constructs a core Debt and
            // FloatingAsset's addDebt call is commented out. The port shows the bank's
            // outstanding-loan total instead; a world without economy state has no loans.
            var debts = state.World.Economy?.State.Bank.TotalDebt ?? 0;
            return new(query, accounts.Cash, debts,
                Enum.GetValues<AccountGenre>().Select(g => new AccountGenreReportRead(g.SourceId(),
                    Periods(history[g].Sales), Periods(history[g].Expenditures))).ToArray(),
                accounts.LastSequence, state.Revision, now.AbsoluteMinute);
        }
    }

    // Source HistoryViewDays/HistoryViewMonths read dayAgo.sales(i) for i < 31 and
    // monthAgo.sales(i) for i < 12; balance is the client's difference (ECON-D003).
    public AccountHistoryReportRead AccountHistoryReport(AccountReportQuery query)
    {
        lock (gate)
        {
            var (state, now, history) = ObserveAccounts(query);
            static AccountWindowsRead Windows(AccountRecorder r) =>
                new([.. r.DayAgo.Take(AccountRecorder.DayAgoLength - 1)], [.. r.MonthAgo.Take(AccountRecorder.MonthAgoLength - 1)]);
            return new(query,
                Enum.GetValues<AccountGenre>().Select(g => new AccountGenreWindowsRead(g.SourceId(),
                    Windows(history[g].Sales), Windows(history[g].Expenditures))).ToArray(),
                state.Construction.Accounts.LastSequence, state.Revision, now.AbsoluteMinute);
        }
    }

    // P8-10 MarketWindow lists: read-only for every role, under the same fence.
    // Profit, cost and sales are binary64 Math.Log values, so the client reads
    // them here rather than recomputing them. No quote is issued: trades still
    // review one company through /api/economy/preview.
    public SubsidiaryMarketReportRead SubsidiaryMarketReport(AccountReportQuery query)
    {
        lock (gate)
        {
            var (state, now) = ObserveMinute(query);
            static SubsidiaryQuoteRead Row(SubsidiaryCompanyView v) =>
                new(v.StructureId, v.Listed, v.Owned, v.ListedMinute, v.MarketPrice, v.Profit, v.Sales, v.Cost);
            return new(query, [.. SubsidiaryTrading.Market(state.World, SubsidiaryTrade.Sell).Select(Row)],
                [.. SubsidiaryTrading.Market(state.World, SubsidiaryTrade.Buy).Select(Row)], state.Revision, now.AbsoluteMinute);
        }
    }

    // P8-21 computed balance sheet: read-only for every role, under the same fence.
    // Lines are BalanceSheet.Compute at the observed minute (train resale ages with
    // time); nothing is booked, drawn, stored or quoted.
    public BalanceSheetRead BalanceSheetReport(AccountReportQuery query)
    {
        lock (gate)
        {
            var (state, now) = ObserveMinute(query);
            var sheet = BalanceSheet.Compute(state.Construction, now);
            static BalanceSheetLineRead Line(BalanceSheetLine l) => new(l.Amount, l.Count);
            return new(query, state.Construction.Accounts.Cash, Line(sheet.Deposits), Line(sheet.Securities),
                Line(sheet.Subsidiaries), Line(sheet.Land), Line(sheet.Trains), sheet.Assets, Line(sheet.Loans),
                sheet.Liabilities, sheet.Net, state.Construction.Accounts.LastSequence, state.Revision, now.AbsoluteMinute);
        }
    }

    // Fenced like station information: exact unless latest, never ahead of the session.
    private (MixedSessionState State, GameTime Now, AccountHistory History) ObserveAccounts(AccountReportQuery query)
    {
        var (state, now) = ObserveMinute(query);
        return (state, now, state.Construction.Accounts.HistoryAt(now));
    }
    private (MixedSessionState State, GameTime Now) ObserveMinute(AccountReportQuery query)
    {
        if (query.ExpectedWorldEpoch < 1 || query.ExpectedRevision < 0 || query.ExpectedMinute < 0)
            throw new ArgumentException("invalidInput");
        if (query.ExpectedWorldEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
        var state = mixedState ?? throw new InvalidOperationException("operationUnavailable");
        var now = state.Clock.Time;
        if (query.ExpectedRevision > state.Revision || query.ExpectedMinute > now.AbsoluteMinute ||
            !query.Latest && (query.ExpectedRevision != state.Revision || query.ExpectedMinute != now.AbsoluteMinute))
            throw new InvalidOperationException("staleRevision");
        return (state, now);
    }
}
