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
public sealed record StockMarketRead(StockTrendRead BusinessTrend, long[] NextEventDays, StockBusinessRead[] Businesses,
    StockCompanyRead[] Companies, MixedActionRead MajorCallback, MixedActionRead MinorCallback);
public sealed record StadiumScoreRead(int Home, int Away);
public sealed record StadiumResultRead(StadiumScoreRead Score, int Audience, int ReturningAudience);
public sealed record StadiumGameRead(long Id, int Opponent, long DateMinute, StadiumResultRead? Result, MixedActionRead? PlayCallback,
    MixedActionRead? TimeoutCallback, MixedActionRead? ReturnStartCallback, MixedActionRead? ReturnEndCallback);
public sealed record StadiumRead(long OwnerId, string? StadiumName, string? TeamName, int Capacity, int Strength, int Popularity,
    int Matches, int Wins, int Draws, int Base, int Entering, StadiumGameRead[] Games, long[] Past, long NextGameId,
    MixedActionRead DecayCallback, MixedActionRead NewYearCallback);
public sealed record EconomyRead(int Format, SubsidiaryMarketRead Subsidiaries, BankRead Bank, StockMarketRead? Stocks, StadiumRead[] Stadiums);

// Live publication: unchanged members are omitted. Stadium rows are keyed by
// owner id; the other families are replaced whole when they change.
public sealed record LiveEconomyChanges(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SubsidiaryMarketRead? Subsidiaries = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankRead? Bank = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<StockMarketRead>? Stocks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StadiumRead>? Stadiums = null);

// Read-only inspection and quote. Subject is subsidiary (city structure id),
// loan or deposit (bank asset id), company (stock company id) or stadium (host
// owner id). Numeric ids use the canonical decimal form.
public sealed record EconomyQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Subject, string Id);
public sealed record SubsidiaryQuoteRead(long StructureId, bool Listed, bool Owned, long? ListedMinute, long MarketPrice);
// Amount is the subject's quote: the market price, the maturity amount, the
// per-unit share price or the stadium upkeep cost.
public sealed record EconomyPreviewRead(EconomyQuery Query, string? Reason, long Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SubsidiaryQuoteRead? Subsidiary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankLoanRead? Loan = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankDepositRead? Deposit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockCompanyRead? Company = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StadiumRead? Stadium = null);
// StadiumStructure.reinforce / doPR: spend the upkeep cost under the SoccerTeam
// genre. Action is reinforce or publicize; the expected cost is the quote.
public sealed record InvestStadiumCommand(EconomyQuery Query, string Action, long ExpectedCost) : CommandPayload;
