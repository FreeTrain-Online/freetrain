using System.Collections.Immutable;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

// P8-05 codec for the P8-03 EconomyState. Every durable field is explicit and
// reconstruction runs the strict EconomyGraph validation; world references are
// checked when the MixedWorld is built. Count bounds below are wire admission
// bounds: an encoder that would exceed one rejects (saveTooLarge) rather than
// truncate, and the mixed byte limit still applies to the whole component.
public static class EconomyWire
{
    public const int Format = 1;
    // City owners are bounded by the world's objects (P7-05), so listings and owned halves are too.
    public const int MaximumListings = ProtocolIdentity.MaximumWorldObjects;
    public const int MaximumBankAssets = ProtocolIdentity.MaximumBankAssets;
    // Bundled content declares 39 business types and 71 companies (P8-01).
    public const int MaximumBusinesses = 256, MaximumCompanies = 1024;
    // A stadium encodes to at most about 40 KB (64 games with four callbacks);
    // 256 keep the family well inside the 64 MiB mixed component.
    public const int MaximumStadiums = 256;
    public const int MaximumStockId = 64;

    private static MixedActionRead? T(ScheduledAction? t) => t == null ? null : new(t.Registration,t.Order,t.DueMinute,t.HandlerId,t.Interval);
    private static MixedActionRead R(ScheduledAction? t) => T(t) ?? throw new ArgumentException("Missing economy callback.");
    private static ScheduledAction? T(MixedActionRead? t) => t == null ? null : new(t.Registration,t.Order,t.DueMinute,t.HandlerId,t.Interval);
    private static StockTrendRead M(StockMarketTrend t) => new(t.Current,t.Turning,t.Target,t.Velocity,t.Steps);
    private static StockMarketTrend M(StockTrendRead t) => new(t.Current,t.Turning,t.Target,t.Velocity,t.Steps);
    private static StockCandleRead M(StockMarketCandle c) => new(c.Start,c.High,c.Low,c.End);
    private static StockMarketCandle M(StockCandleRead c) => new(c.Start,c.High,c.Low,c.End);
    private static BankLoanRead M(BankLoan l) => new(l.Id,l.Principal,l.Rate,l.StartMinute,l.DueMinute,l.FixedInterest,l.Closed,R(l.DueCallback),T(l.WarningCallback));
    private static BankLoan M(BankLoanRead l) => new(l.Id,l.Principal,l.Rate,l.StartMinute,l.DueMinute,l.FixedInterest,l.Closed,T(l.DueCallback),T(l.WarningCallback));
    private static BankDepositRead M(BankDeposit d) => new(d.Id,d.Principal,d.Rate,d.MinimumRate,d.StartMinute,d.DueMinute,d.RenewAtDue,d.Closed,R(d.DueCallback));
    private static BankDeposit M(BankDepositRead d) => new(d.Id,d.Principal,d.Rate,d.MinimumRate,d.StartMinute,d.DueMinute,d.RenewAtDue,d.Closed,T(d.DueCallback));
    public static BankLoanRead Loan(BankLoan loan) => M(loan);
    public static BankDepositRead Deposit(BankDeposit deposit) => M(deposit);
    public static StockCompanyRead Company(StockMarketCompany c) => new(c.Id,c.Capital,c.Sales,c.Brand,c.Marketing,c.Quality,c.Rationality,c.Development,
        M(c.Trend),c.Total,c.InMarket,c.Owned,c.MoneySpent,c.Dividend,c.Price,c.ProperPrice,M(c.Today),c.Daily.Select(M).ToArray(),c.Monthly.Select(M).ToArray());
    private static StockMarketCompany M(StockCompanyRead c) => new(c.Id,c.Capital,c.Sales,c.Brand,c.Marketing,c.Quality,c.Rationality,c.Development,
        M(c.Trend),c.Total,c.InMarket,c.Owned,c.MoneySpent,c.Dividend,c.Price,c.ProperPrice,M(c.Today),c.Daily.Select(M).ToImmutableArray(),c.Monthly.Select(M).ToImmutableArray());
    // P8-16 market news (ECON-D039).
    private static string M(StockNewsNameKind k) => k switch
    {
        StockNewsNameKind.Economy => "economy", StockNewsNameKind.Business => "business", StockNewsNameKind.Company => "company",
        StockNewsNameKind.And => "and", StockNewsNameKind.Others => "others", _ => throw new ArgumentException("Invalid stock news name."),
    };
    private static StockNewsNameKind NameKind(string k) => k switch
    {
        "economy" => StockNewsNameKind.Economy, "business" => StockNewsNameKind.Business, "company" => StockNewsNameKind.Company,
        "and" => StockNewsNameKind.And, "others" => StockNewsNameKind.Others, _ => throw new ArgumentException("Invalid stock news name."),
    };
    public static StockNewsRead News(StockNews n) => new(n.Sequence,n.Minute,n.Event,
        n.Lines.Select(l => new StockNewsLineRead(l.Key,l.Names.Select(x => new StockNewsNameRead(M(x.Kind),x.Id)).ToArray())).ToArray());
    private static StockNews M(StockNewsRead n) => new(n.Sequence,n.Minute,n.Event,
        [..n.Lines.Select(l => new StockNewsLine(l.Key,[..l.Names.Select(x => new StockNewsName(NameKind(x.Kind),x.Id))]))]);
    private static StockMarketRead M(StockMarketState s) => new(M(s.BusinessTrend),s.NextEventDays.ToArray(),
        s.Businesses.Select(b=>new StockBusinessRead(b.Id,b.MarketScale,M(b.Trend))).ToArray(),s.Companies.Select(Company).ToArray(),R(s.MajorCallback),R(s.MinorCallback),
        s.News.Select(News).ToArray());
    private static StockMarketState M(StockMarketRead s) => new(M(s.BusinessTrend),[..s.NextEventDays],
        s.Businesses.Select(b=>new StockMarketBusiness(b.Id,b.MarketScale,M(b.Trend))).ToImmutableArray(),s.Companies.Select(M).ToImmutableArray(),T(s.MajorCallback),T(s.MinorCallback),
        [..s.News.Select(M)]);
    private static StadiumGameRead M(StadiumGame g) => new(g.Id,g.Opponent,g.DateMinute,
        g.Result is not {} r ? null : new(new(r.Score.Home,r.Score.Away),r.Audience,r.ReturningAudience),
        T(g.PlayCallback),T(g.TimeoutCallback),T(g.ReturnStartCallback),T(g.ReturnEndCallback));
    private static StadiumGame M(StadiumGameRead g) => new(g.Id,g.Opponent,g.DateMinute,
        g.Result is not {} r ? null : new(new(r.Score.Home,r.Score.Away),r.Audience,r.ReturningAudience),
        T(g.PlayCallback),T(g.TimeoutCallback),T(g.ReturnStartCallback),T(g.ReturnEndCallback));
    public static StadiumRead Stadium(StadiumState s) => new(s.OwnerId,s.StadiumName,s.TeamName,s.Capacity,s.Strength,s.Popularity,s.Matches,s.Wins,s.Draws,
        s.Base,s.Entering,s.Games.Select(M).ToArray(),s.Past.ToArray(),s.NextGameId,R(s.DecayCallback),R(s.NewYearCallback));
    private static StadiumState M(StadiumRead s) => new(s.OwnerId,s.StadiumName,s.TeamName,s.Capacity,s.Strength,s.Popularity,s.Matches,s.Wins,s.Draws,
        s.Base,s.Entering,s.Games.Select(M).ToImmutableArray(),[..s.Past],s.NextGameId,T(s.DecayCallback),T(s.NewYearCallback));

    private static SubsidiaryMarketRead M(SubsidiaryMarketState s) => new(s.Listed.Select(l => new SubsidiaryListingRead(l.StructureId,l.ListedMinute)).ToArray(),s.OwnedHalves.ToArray());
    private static BankRead M(BankState b) => new(b.Loans.Select(M).ToArray(),b.Deposits.Select(M).ToArray(),b.TotalDebt,b.TotalDeposit,b.NextAssetId);
    private static readonly SharedRows<SubsidiaryMarketState, SubsidiaryMarketRead> subsidiaries = new(M);
    private static readonly SharedRows<BankState, BankRead> banks = new(M);
    private static readonly SharedRows<StockMarketState, StockMarketRead> stocks = new(M);
    private static readonly SharedRows<StadiumState, StadiumRead> stadiums = new(Stadium);
    public static EconomyRead? Read(EconomyGraph? graph) => Read(graph, share: false);
    internal static EconomyRead? Read(EconomyGraph? graph, bool share)
    {
        if (graph == null) return null;
        var s = graph.State;
        var data = new EconomyRead(Format, subsidiaries.Read(s.Subsidiaries,share), banks.Read(s.Bank,share),
            s.Stocks is {} market ? stocks.Read(market,share) : null, s.Stadiums.Select(v => stadiums.Read(v,share)).ToArray());
        // Encoding never truncates: an inadmissible economy rejects the write.
        try { ValidateLimits(data); }
        catch (ArgumentException) { throw new InvalidDataException("saveTooLarge"); }
        return data;
    }
    public static EconomyGraph? Restore(EconomyRead? data)
    {
        if (data == null) return null;
        ValidateLimits(data);
        return new(new(new([..data.Subsidiaries.Listed.Select(l => new SubsidiaryListing(l.StructureId,l.ListedMinute))],[..data.Subsidiaries.OwnedHalves]),
            new([..data.Bank.Loans.Select(M)],[..data.Bank.Deposits.Select(M)],data.Bank.TotalDebt,data.Bank.TotalDeposit,data.Bank.NextAssetId),
            data.Stocks is {} stocks ? M(stocks) : null, [..data.Stadiums.Select(M)]));
    }
    public static IEnumerable<MixedActionRead> Timers(EconomyRead? e) => e == null ? [] :
        e.Bank.Loans.SelectMany(l => new[]{l.DueCallback,l.WarningCallback})
            .Concat(e.Bank.Deposits.Select(d => d.DueCallback))
            .Concat(e.Stocks is {} s ? [s.MajorCallback,s.MinorCallback] : [])
            .Concat(e.Stadiums.SelectMany(s => s.Games.SelectMany(g => new[]{g.PlayCallback,g.TimeoutCallback,g.ReturnStartCallback,g.ReturnEndCallback})
                .Append(s.DecayCallback).Append(s.NewYearCallback)))
            .OfType<MixedActionRead>();
    public static void ValidateLimits(EconomyRead e)
    {
        if (e.Format != Format || e.Subsidiaries.Listed.Length > MaximumListings || e.Subsidiaries.OwnedHalves.Length > MaximumListings ||
            e.Bank.Loans.Length + (long)e.Bank.Deposits.Length > MaximumBankAssets || e.Stadiums.Length > MaximumStadiums ||
            e.Stadiums.Any(s => s.Games.Length > StadiumState.MaximumGames || s.Past.Length > StadiumState.MaximumGames) ||
            e.Stocks is {} k && (k.Businesses.Length > MaximumBusinesses || k.Companies.Length > MaximumCompanies ||
                k.NextEventDays.Length != StockMarketState.EventFrequencies ||
                k.Companies.Any(c => c.Daily.Length != StockMarketCompany.LogLength || c.Monthly.Length != StockMarketCompany.LogLength) ||
                k.News is null || k.News.Length > StockNews.Retained ||
                k.News.Any(n => n is null || n.Lines is null || n.Lines.Length > StockNews.MaximumLines ||
                    n.Lines.Any(l => l is null || l.Names is null || l.Names.Length > StockNewsLine.MaximumNames))))
            throw new ArgumentException("Economy wire limit/format.");
    }
}
