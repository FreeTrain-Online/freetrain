using System.Text.Json.Serialization;
namespace FreeTrain.Online.Contracts;

// P8-05 economy continuation: data only; no delegates, derived indexes or
// presentation. Every field of the P8-03 EconomyState is explicit; required
// nullable fields are written as null. Doubles use the round-trip form.
public sealed record SubsidiaryListingRead(long StructureId, long ListedMinute);
public sealed record SubsidiaryMarketRead(SubsidiaryListingRead[] Listed, long[] OwnedHalves);
public sealed record BankLoanRead(long Id, long Principal, double Rate, long StartMinute, long DueMinute, long FixedInterest,
    bool Closed, MixedActionRead DueCallback, MixedActionRead? WarningCallback);
public sealed record BankDepositRead(long Id, long Principal, double Rate, double MinimumRate, long StartMinute, long DueMinute,
    bool RenewAtDue, bool Closed, MixedActionRead DueCallback);
public sealed record BankRead(BankLoanRead[] Loans, BankDepositRead[] Deposits, long TotalDebt, long TotalDeposit, long NextAssetId);
public sealed record StockTrendRead(int Current, int Turning, int Target, double Velocity, int Steps);
public sealed record StockCandleRead(int Start, int High, int Low, int End);
public sealed record StockBusinessRead(string Id, long MarketScale, StockTrendRead Trend);
public sealed record StockCompanyRead(string Id, long Capital, long Sales, int Brand, int Marketing, int Quality, int Rationality,
    int Development, StockTrendRead Trend, int Total, int InMarket, int Owned, long MoneySpent, double Dividend, int Price,
    int ProperPrice, StockCandleRead Today, StockCandleRead[] Daily, StockCandleRead[] Monthly);
// P8-16 market news (ECON-D039): kind is economy, business, company, and or others;
// id names the business type or company and is null otherwise.
public sealed record StockNewsNameRead(string Kind, string? Id);
public sealed record StockNewsLineRead(string Key, StockNewsNameRead[] Names);
public sealed record StockNewsRead(long Sequence, long Minute, string Event, StockNewsLineRead[] Lines);
public sealed record StockMarketRead(StockTrendRead BusinessTrend, long[] NextEventDays, StockBusinessRead[] Businesses,
    StockCompanyRead[] Companies, MixedActionRead MajorCallback, MixedActionRead MinorCallback, StockNewsRead[] News);
public sealed record StadiumScoreRead(int Home, int Away);
public sealed record StadiumResultRead(StadiumScoreRead Score, int Audience, int ReturningAudience);
public sealed record StadiumGameRead(long Id, int Opponent, long DateMinute, StadiumResultRead? Result, MixedActionRead? PlayCallback,
    MixedActionRead? TimeoutCallback, MixedActionRead? ReturnStartCallback, MixedActionRead? ReturnEndCallback);
public sealed record StadiumRead(long OwnerId, string? StadiumName, string? TeamName, int Capacity, int Strength, int Popularity,
    int Matches, int Wins, int Draws, int Base, int Entering, StadiumGameRead[] Games, long[] Past, long NextGameId,
    MixedActionRead DecayCallback, MixedActionRead NewYearCallback);
public sealed record EconomyRead(int Format, SubsidiaryMarketRead Subsidiaries, BankRead Bank, StockMarketRead? Stocks, StadiumRead[] Stadiums);

// Live publication: unchanged members are omitted. Stadium rows are keyed by
// owner id and stocks name their changed members (LiveStockChanges); subsidiaries
// and bank are replaced whole when they change.
public sealed record LiveEconomyChanges(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SubsidiaryMarketRead? Subsidiaries = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankRead? Bank = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<StockMarketRead, LiveStockChanges>? Stocks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StadiumRead>? Stadiums = null);

// Read-only inspection and quote. Subject is subsidiary (city structure id),
// loan or deposit (bank asset id), company (stock company id) or stadium (host
// owner id). Numeric ids use the canonical decimal form.
public sealed record EconomyQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Subject, string Id);
// P8-09 adds the market window's 収支/売上/経費 (profit, sales, cost) columns.
public sealed record SubsidiaryQuoteRead(long StructureId, bool Listed, bool Owned, long? ListedMinute, long MarketPrice,
    long Profit, long Sales, long Cost);
// P8-11 bank counter (subject bank, id 1): BankModule.status with the next
// opening (ECON-D014), the ECON-D012 debt limit, the running totals, the three
// offered terms' binary64 rates and every instrument's amountToday/amountDue.
public sealed record BankTermRead(int Years, double LoanRate, double DepositRate);
public sealed record BankInstrumentRead(long Id, long AmountToday, long AmountDue);
public sealed record BankCounterRead(string Status, long NextOpening, long DebtLimit, long TotalDebt, long TotalDeposit,
    BankTermRead[] Terms, BankInstrumentRead[] Loans, BankInstrumentRead[] Deposits);
// Amount is the subject's quote: the market price, the maturity amount, the
// per-unit share price, the stadium upkeep cost or the bank's debt limit.
public sealed record EconomyPreviewRead(EconomyQuery Query, string? Reason, long Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SubsidiaryQuoteRead? Subsidiary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankLoanRead? Loan = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankDepositRead? Deposit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockCompanyRead? Company = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StadiumRead? Stadium = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankCounterRead? Bank = null);
// StadiumStructure.reinforce / doPR: spend the upkeep cost under the SoccerTeam
// genre. Action is reinforce or publicize; the expected cost is the quote.
public sealed record InvestStadiumCommand(EconomyQuery Query, string Action, long ExpectedCost) : CommandPayload;
// P8-19 StadiumPropertyDialog.onOK: both names at once, free. The draft is fenced on
// the names it was edited from (null = unnamed), not on the owner's revision, which
// every game phase advances; a peer's rename since then is staleRevision.
public sealed record RenameStadiumCommand(long OwnerId, string? ExpectedStadiumName, string? ExpectedTeamName,
    string StadiumName, string TeamName) : CommandPayload;
// P8-09 SubsidiaryCompany.buy / sell (MarketWindow 購入/売却): spend or earn the
// current market price under the Subsidiaries genre. Action is buy or sell; the
// expected price is the reviewed quote, revalidated with listing and ownership.
public sealed record TradeSubsidiaryCommand(EconomyQuery Query, string Action, long ExpectedPrice) : CommandPayload;

// P8-15 StockMarketForm 購入/売却 (StockCompanyModule.buy/sell) under a company
// quote: Action is buy or sell, Amount the units (百株, 100 shares each) the
// reviewing client offered, ExpectedPrice the quoted unit price. FIFO revalidates
// the price, the units in the market (buy) or held (sell) and the MAX the current
// cash allows (buy), refusing rather than re-clamping; there is no trading-hour
// gate (ECON-D018). Spend or earn amount*price +/- the 1% commission under Others.
public sealed record TradeStockCommand(EconomyQuery Query, string Action, int Amount, long ExpectedPrice) : CommandPayload;

// P8-11 bank counter transactions (BankCounterForm), each under a bank quote
// (subject bank, id 1) and the status-OPEN gate at execution (ECON-D014). Years is
// 1, 3 or 5. Amounts are already clamped by the reviewing client; an amount the
// fresh limit, cash or repayable total exceeds is refused, never re-clamped.
// Borrow earns, deposit spends and repay spends under Others. Repay spreads the
// amount over the loans in the given order. Cancel is now (expectedAmount is the
// payout) or atMaturity (expectedAmount 0; renewal stops, nothing is booked).
public sealed record BorrowBankCommand(EconomyQuery Query, int Years, long Amount) : CommandPayload;
public sealed record DepositBankCommand(EconomyQuery Query, int Years, long Amount) : CommandPayload;
public sealed record RepayBankCommand(EconomyQuery Query, long[] Loans, long Amount) : CommandPayload;
public sealed record CancelDepositCommand(EconomyQuery Query, long[] Deposits, string Mode, long ExpectedAmount) : CommandPayload;

// P8-08 (ECON-D006): the shared bankruptcy increment, Owner only. Expected is the
// increment the Owner reviewed; a different current value is staleRevision.
public sealed record ConfigureBankruptcyCommand(long ExpectedIncrement, long Increment,
    // Absent keeps the current rule. True ends the game when funds run out (not ExAV).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? HardBankruptcy = null) : CommandPayload;
// One recent journal entry that needed rescues: the receipt behind the per-client
// bankruptcy notification. Increment is the value it was rescued by.
public sealed record AccountRescueRead(long Sequence, long AbsoluteMinute, string Operation, string Genre,
    long TopUps, long Increment, long CashAfter);

// P8-06 sales report (AccountSummaryWindow): a read-only observation of the
// ledger's per-genre TransactionHistory at the current minute. Latest admits a
// newer observation than the expected revision/minute, as station information does.
public sealed record AccountReportQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Latest = false);
// Source TransactionSummary selectors, tab order: day, yesterday, month (day plus
// the completed days), last month, year (month plus the completed months), last year.
public sealed record AccountPeriodsRead(long Today, long Yesterday, long ThisMonth, long LastMonth, long ThisYear, long LastYear);
public sealed record AccountGenreReportRead(string Genre, AccountPeriodsRead Sales, AccountPeriodsRead Expenditures);
// Every genre in registration order; the display list is a client preference
// (ECON-D004). Debts is the bank's outstanding-loan total (ECON-D005). The
// journal cursor names the newest booking included, so peers can tell a
// booking from a rollover.
public sealed record AccountReportRead(AccountReportQuery Query, long Cash, long Debts, AccountGenreReportRead[] Genres,
    long JournalCursor, long ObservedRevision, long ObservedMinute);

// P8-07 daily and monthly histories (HistoryViewDays/HistoryViewMonths): each
// genre's visible TransactionHistory.dayAgo[0..30] and monthAgo[0..11] windows
// at the current minute. Index 0 is one day (month) ago. The recorder's hidden
// 32nd/13th slots are never displayed by the source and stay server-side.
public sealed record AccountWindowsRead(long[] DaysAgo, long[] MonthsAgo);
public sealed record AccountGenreWindowsRead(string Genre, AccountWindowsRead Sales, AccountWindowsRead Expenditures);
public sealed record AccountHistoryReportRead(AccountReportQuery Query, AccountGenreWindowsRead[] Genres,
    long JournalCursor, long ObservedRevision, long ObservedMinute);

// P8-10 subsidiary market window (MarketWindow): both source lists as observed at
// the current minute, each row the P8-09 inspection with its 評価額/収支/売上/経費
// columns. Sell (自社) is every owned company in structure order; Buy (他社) is the
// listed companies, newest listing first (ECON-D009). Fenced like the sales report.
public sealed record SubsidiaryMarketReportRead(AccountReportQuery Query, SubsidiaryQuoteRead[] Sell, SubsidiaryQuoteRead[] Buy,
    long ObservedRevision, long ObservedMinute);

// P8-21 computed balance sheet (BalanceSheetForm, a port adaptation of its literal
// sample page): every line a named ExAV quantity under ECON-D007 as amended by
// ECON-D041 (bank totals) and ECON-D042 (trains). Amounts are Int128 so the report
// never throws; count is the number of items the line values (instruments, held
// companies, owned subsidiaries, land parcels, trains). Fenced like the sales report.
public sealed record BalanceSheetLineRead(Int128 Amount, int Count);
public sealed record BalanceSheetRead(AccountReportQuery Query, long Cash, BalanceSheetLineRead Deposits,
    BalanceSheetLineRead Securities, BalanceSheetLineRead Subsidiaries, BalanceSheetLineRead Land, BalanceSheetLineRead Trains,
    Int128 Assets, BalanceSheetLineRead Loans, Int128 Liabilities, Int128 Net, long JournalCursor,
    long ObservedRevision, long ObservedMinute);
