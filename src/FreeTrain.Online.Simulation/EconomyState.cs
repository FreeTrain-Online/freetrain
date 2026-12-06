// Canonical detached economy state from ExAV 883cf7d/trunk:
// core/world/subsidiaries/{SubsidiaryMarket,SubsidiaryCompany}.cs;
// plugins/jp.co.tripod.chiname.financial.bank/{BankModule,FloatingAssets,DebtEx,FixedDeposit}.cs;
// plugins/jp.co.tripod.chiname.financial.stockmarket/{Economy,Trend,BusinessType,Company,StockData,StockPrice,EventManager}.cs;
// plugins/org.kohsuke.freetrain.soccerStadium/src/{StadiumStructure,Game,OpponentTeam,PopulationImpl,Const}.cs.
// Original authors, LGPL-2.1-or-later.
// P8-03 owns representation and validation only. Scheduling, bookings and draws
// are P8-04, codecs and transport P8-05, the trading/game rules P8-09 onward.
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;

namespace FreeTrain.Online.Simulation;

// One typed durable callback per state-changing source registration (ECON-D030).
// Bank/stock status timers only notify windows, so they have no handler here.
public static class EconomyHandlers
{
    public const string StockMajor = "economy/stocks/major";
    public const string StockMinor = "economy/stocks/minor";
    public static string LoanDue(long id) => Id($"economy/bank/loan/{id}/due");
    public static string LoanWarning(long id) => Id($"economy/bank/loan/{id}/warning");
    public static string DepositDue(long id) => Id($"economy/bank/deposit/{id}/due");
    public static string StadiumDecay(long owner) => Id($"economy/stadium/{owner}/decay");
    public static string StadiumNewYear(long owner) => Id($"economy/stadium/{owner}/new-year");
    public static string GamePlay(long owner, long game) => Id($"economy/stadium/{owner}/game/{game}/play");
    public static string GameTimeout(long owner, long game) => Id($"economy/stadium/{owner}/game/{game}/timeout");
    public static string GameReturnStart(long owner, long game) => Id($"economy/stadium/{owner}/game/{game}/return-start");
    public static string GameReturnEnd(long owner, long game) => Id($"economy/stadium/{owner}/game/{game}/return-end");
    private static string Id(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    public const string Prefix = "economy/";
    public static bool IsEconomy(string handler) => handler.StartsWith(Prefix, StringComparison.Ordinal);
    // Inverse of the builders above for canonical ids only; any other spelling
    // is Unknown, so a forged or stale id never reaches a family consumer.
    public static EconomyHandlerKey Parse(string handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (handler == StockMajor) return new(EconomyHandlerKind.StockMajor);
        if (handler == StockMinor) return new(EconomyHandlerKind.StockMinor);
        var parts = handler.Split('/');
        long N(int i) => long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : -1;
        EconomyHandlerKey key = parts switch
        {
            ["economy", "bank", "loan", _, "due"] => new(EconomyHandlerKind.LoanDue, N(3)),
            ["economy", "bank", "loan", _, "warning"] => new(EconomyHandlerKind.LoanWarning, N(3)),
            ["economy", "bank", "deposit", _, "due"] => new(EconomyHandlerKind.DepositDue, N(3)),
            ["economy", "stadium", _, "decay"] => new(EconomyHandlerKind.StadiumDecay, N(2)),
            ["economy", "stadium", _, "new-year"] => new(EconomyHandlerKind.StadiumNewYear, N(2)),
            ["economy", "stadium", _, "game", _, "play"] => new(EconomyHandlerKind.GamePlay, N(2), N(4)),
            ["economy", "stadium", _, "game", _, "timeout"] => new(EconomyHandlerKind.GameTimeout, N(2), N(4)),
            ["economy", "stadium", _, "game", _, "return-start"] => new(EconomyHandlerKind.GameReturnStart, N(2), N(4)),
            ["economy", "stadium", _, "game", _, "return-end"] => new(EconomyHandlerKind.GameReturnEnd, N(2), N(4)),
            _ => new(EconomyHandlerKind.Unknown),
        };
        return key.Kind != EconomyHandlerKind.Unknown && key.Id >= 0 && key.Game >= 0 && key.Handler == handler ? key : new(EconomyHandlerKind.Unknown);
    }
}
public enum EconomyHandlerKind { Unknown, StockMajor, StockMinor, LoanDue, LoanWarning, DepositDue,
    StadiumDecay, StadiumNewYear, GamePlay, GameTimeout, GameReturnStart, GameReturnEnd }
public sealed record EconomyHandlerKey(EconomyHandlerKind Kind, long Id = 0, long Game = 0)
{
    public string? Handler => Kind switch
    {
        EconomyHandlerKind.StockMajor => EconomyHandlers.StockMajor,
        EconomyHandlerKind.StockMinor => EconomyHandlers.StockMinor,
        EconomyHandlerKind.LoanDue => EconomyHandlers.LoanDue(Id),
        EconomyHandlerKind.LoanWarning => EconomyHandlers.LoanWarning(Id),
        EconomyHandlerKind.DepositDue => EconomyHandlers.DepositDue(Id),
        EconomyHandlerKind.StadiumDecay => EconomyHandlers.StadiumDecay(Id),
        EconomyHandlerKind.StadiumNewYear => EconomyHandlers.StadiumNewYear(Id),
        EconomyHandlerKind.GamePlay => EconomyHandlers.GamePlay(Id, Game),
        EconomyHandlerKind.GameTimeout => EconomyHandlers.GameTimeout(Id, Game),
        EconomyHandlerKind.GameReturnStart => EconomyHandlers.GameReturnStart(Id, Game),
        EconomyHandlerKind.GameReturnEnd => EconomyHandlers.GameReturnEnd(Id, Game),
        _ => null,
    };
}

// ---- Subsidiary market (SubsidiaryMarket BUY/SELL, SubsidiaryCompany) ----
// The company shares its P7 city structure's identity, price inputs and repricing
// callback (CitySubsidiary). SELL is not stored: it is exactly the owned set, which
// is CityStructure.Owned for fixed and variable owners and OwnedHalves for half
// owners, which are always protected (ECON-D008). BUY lists unowned companies;
// the listing minute orders the newest-first display (ECON-D009).
public sealed record SubsidiaryListing(long StructureId, long ListedMinute);
public sealed record SubsidiaryMarketState(ImmutableArray<SubsidiaryListing> Listed, ImmutableArray<long> OwnedHalves)
{
    public static SubsidiaryMarketState Empty { get; } = new([], []);
}

// ---- Bank (BankModule, FloatingAsset, DebtEx, FixedDeposit) ----
// Both counter constructors use the four-argument FloatingAsset form, so the unit
// period equals the term, no unit-period timer exists and _lastUnitTime always
// equals the start; the term is Due - Start (renewal keeps it). Ids follow creation
// order and replace the source's hash-ordered Set.
// Closed is retained in the Economy format 1 wire shape only. P8-03 kept it so that
// either answer to ECON-Q002 fitted without a format change; the owner settled it as
// ECON-D036 (P8-11): Cancel removes the instrument with its due callback, so a
// retained instrument is never closed and the graph rejects the flag.
public sealed record BankLoan(long Id, long Principal, double Rate, long StartMinute, long DueMinute,
    long FixedInterest, bool Closed, ScheduledAction? DueCallback, ScheduledAction? WarningCallback)
{
    public long Term => DueMinute - StartMinute;
}
public sealed record BankDeposit(long Id, long Principal, double Rate, double MinimumRate, long StartMinute, long DueMinute,
    bool RenewAtDue, bool Closed, ScheduledAction? DueCallback)
{
    public long Term => DueMinute - StartMinute;
}
// TotalDebt/TotalDeposit are the source's running totals, not sums: they move by
// principal/partial repayment between recalculations (ECON-D011, ECON-D035), so
// they are state and may legitimately differ from any sum of the lists. Partial
// repayments pay the fixed interest share too, so TotalDebt may still go negative.
public sealed record BankState(ImmutableArray<BankLoan> Loans, ImmutableArray<BankDeposit> Deposits,
    long TotalDebt, long TotalDeposit, long NextAssetId)
{
    public static BankState Empty { get; } = new([], [], 0, 0, 1);
}

// ---- Stock market (Economy, Trend, BusinessType, Company, StockData, StockPrice, EventManager) ----
// Trend.attenuation is a constant 0.3 (never assigned) and acceleration is written
// before each read in progress(), so neither is state.
public sealed record StockMarketTrend(int Current, int Turning, int Target, double Velocity, int Steps)
{
    public const double Attenuation = 0.3;
    public const int Range = 100_000;
    // checkOverflow clamps every assigned target to +/-0.8*RANGE.
    public const int SafeRange = 80_000;
}
// StockPrice: low/high/start/end in per-share units.
public sealed record StockMarketCandle(int Start, int High, int Low, int End)
{
    public static StockMarketCandle Zero { get; } = new(0, 0, 0, 0);
}
// Content (name, accounting/market parameters, weights) stays with the bundled data
// (P8-13); only event-mutable fields are state. _mkt_supplied/_totalScore are
// recomputed before every use.
public sealed record StockMarketBusiness(string Id, long MarketScale, StockMarketTrend Trend);
// Company plus its StockData. Real sales, benefit, investment, fixed expense and
// both scores are recomputed by each monthly accounting and shown only in debug
// columns (ECON-D021), so they are not state. Today is sp_today; Daily/Monthly
// are the StockPriceLogger rings, newest first, whose slot 0 excludes today's
// candle until the 01:00 roll (the source getter's merge-on-read is idempotent).
// ExAV marks _properPriceU [NonSerialized], but StockCompanyModule.onNewWorld also
// runs on every load and ends with Economy.runEconomy(), which recomputes it and
// re-aims each company trend (setGap) from the loaded price: a reload re-accounts.
// (P8-03 recorded a price collapse until month start instead; P8-14 corrected the
// observation.) The port keeps the proper price durable and does not re-account at
// load, so save/restart continues exactly (plan rule, not a correction).
public sealed record StockMarketCompany(string Id, long Capital, long Sales, int Brand, int Marketing, int Quality,
    int Rationality, int Development, StockMarketTrend Trend, int Total, int InMarket, int Owned, long MoneySpent,
    double Dividend, int Price, int ProperPrice, StockMarketCandle Today,
    ImmutableArray<StockMarketCandle> Daily, ImmutableArray<StockMarketCandle> Monthly)
{
    // StockData.LOGSIZE + 1.
    public const int LogLength = 31;
}
// Declaration order everywhere (ECON-D020). NextEventDays is EventManager.nextX_Day;
// slot 0 is seeded but never fires. Economy.phase1/phase2 have no reachable caller
// (ECON-D022) and are not state.
// News is the P8-16 market news log (ECON-D039), oldest first.
public sealed record StockMarketState(StockMarketTrend BusinessTrend, ImmutableArray<long> NextEventDays,
    ImmutableArray<StockMarketBusiness> Businesses, ImmutableArray<StockMarketCompany> Companies,
    ScheduledAction? MajorCallback, ScheduledAction? MinorCallback, ImmutableArray<StockNews> News)
{
    public const int EventFrequencies = 8;
    public const long UpdateInterval = 6 * 60;
    // Major updates from 01:00 and minor from 04:00, every six hours.
    public const long MajorPhase = 60, MinorPhase = 4 * 60;
}

// ---- Market news (ECON-D039, owner-approved design, P8-16) ----
// ExAV composes each fired event's message (SingleAction.execute: the description
// with %target% replaced by Target.getTargetNames()) and writes it only to Debug
// output (EventManager.update). ECON-T008 allows invented player-visible news with
// the owner's approval of the design; the owner approved this one on 5 December
// 2026: the newest 16 fired events are saved with the world, each with the game
// minute and one line per executed action that has a description. A line keeps
// the description key (the P8-13 overlay key without "/description") and its
// target names as tokens, so every browser renders its own locale: a name refers
// to the economy, a business type or a company; And and Others are the source's
// と and など connectors (ArrayedTarget.getTargetNames).
public enum StockNewsNameKind { Economy, Business, Company, And, Others }
public sealed record StockNewsName(StockNewsNameKind Kind, string? Id);
public sealed record StockNewsLine(string Key, ImmutableArray<StockNewsName> Names)
{
    public const int MaximumNames = 64, MaximumKey = 256;
}
public sealed record StockNews(long Sequence, long Minute, string Event, ImmutableArray<StockNewsLine> Lines)
{
    public const int Retained = 16, MaximumLines = 64;
}

// ---- Soccer stadium (StadiumStructure, Game, OpponentTeam, PopulationImpl) ----
public sealed record StadiumOpponent(int Strength, int Popularity);
public static class StadiumOpponents
{
    // OpponentTeam.OPPONENTS in source order; names are presentation (P8-18).
    public static ImmutableArray<StadiumOpponent> All { get; } =
    [
        new(0, 10), new(10, 20), new(10, 40), new(20, 60), new(20, 30), new(30, 50), new(30, 50), new(40, 40), new(40, 70),
        new(40, 60), new(50, 70), new(50, 50), new(50, 60), new(60, 90), new(60, 70), new(70, 70), new(90, 100), new(100, 80),
    ];
}
// Goals from the stadium's side: the source formats "s1-s2" for a win or draw and
// "s2-s1" for a loss (s1 >= s2), so Home-Away reproduces its string.
public sealed record StadiumScore(int Home, int Away);
public sealed record StadiumResult(StadiumScore Score, int Audience, int ReturningAudience);
// One Game object. A game stays alive while it is a fixture, in the record list
// or referenced by a pending callback.
public sealed record StadiumGame(long Id, int Opponent, long DateMinute, StadiumResult? Result,
    ScheduledAction? PlayCallback = null, ScheduledAction? TimeoutCallback = null,
    ScheduledAction? ReturnStartCallback = null, ScheduledAction? ReturnEndCallback = null);
// Base/Entering are PopulationImpl populs/enters, the P7 StadiumPopulation
// outgoing/entering values (baseP is unused).
public sealed record StadiumState(long OwnerId, string? StadiumName, string? TeamName, int Capacity,
    int Strength, int Popularity, int Matches, int Wins, int Draws, int Base, int Entering,
    ImmutableArray<StadiumGame> Games, ImmutableArray<long> Past, long NextGameId,
    ScheduledAction? DecayCallback, ScheduledAction? NewYearCallback)
{
    // ECON-D034 (owner-directed correction, 3 December 2026; was ECON-Q003): ExAV's
    // StadiumStructure.playGame does Debug.Assert(futureGames[0]==onegame) and then
    // futureGames.RemoveAt(0), removing the FIRST fixture rather than the game being
    // played. Games played in December reschedule +91 days and others +28, so a
    // December-built stadium's list leaves date order. Release builds skip the
    // assertion, so the property dialog then shows played games as upcoming and
    // hides pending ones; each game's own callback still fires at its date. The
    // port removes the played game itself: fixtures are exactly the unplayed games,
    // in scheduling order (ascending id), and are derived rather than stored.
    public IEnumerable<StadiumGame> Future => Games.Where(g => g.Result is null);

    public const int MaximumLevel = 100;
    public const int MaximumGames = 64;
    public const int MaximumName = 256;
    public const int MinimumAttendanceCapacity = 10_000;
    public const int BaseAudience = 10;
    public const long DecayInterval = 30 * GameTime.Day;
    public const long RecordEffective = 28 * GameTime.Day;
    public const long ReturnStartDelay = 60, ReturnEndDelay = 3 * 60;
}

public sealed record EconomyState(SubsidiaryMarketState Subsidiaries, BankState Bank, StockMarketState? Stocks,
    ImmutableArray<StadiumState> Stadiums)
{
    public static EconomyState Empty { get; } = new(SubsidiaryMarketState.Empty, BankState.Empty, null, []);
}

// Validated immutable economy. World references are checked by ValidateWorld when
// a MixedWorld carries the graph; a rejected candidate leaves its predecessor intact.
public sealed class EconomyGraph
{
    public EconomyState State { get; }
    public ImmutableArray<ScheduledAction> Callbacks { get; }
    private readonly FrozenSet<long> listed, ownedHalves;

    public EconomyGraph(EconomyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Subsidiaries is null || state.Bank is null || state.Stadiums.IsDefault)
            throw new ArgumentException("Incomplete economy state.");
        State = state;
        var callbacks = ImmutableArray.CreateBuilder<(ScheduledAction Action, string Handler, long Interval)>();
        listed = ValidateSubsidiaries(state.Subsidiaries);
        ownedHalves = state.Subsidiaries.OwnedHalves.ToFrozenSet();
        ValidateBank(state.Bank, callbacks);
        if (state.Stocks is {} stocks) ValidateStocks(stocks, callbacks);
        if (state.Stadiums.Length > SpatialIndex.MaximumOccupiedCells || state.Stadiums.Any(s => s is null) ||
            state.Stadiums.Select(s => s.OwnerId).Distinct().Count() != state.Stadiums.Length ||
            state.Stadiums.Zip(state.Stadiums.Skip(1)).Any(p => p.First.OwnerId >= p.Second.OwnerId))
            throw new ArgumentException("Invalid stadium set.");
        foreach (var stadium in state.Stadiums) ValidateStadium(stadium, callbacks);
        if (callbacks.Count > Clock.MaximumPending) throw new ArgumentException("Too many economy callbacks.");
        foreach (var (action, handler, interval) in callbacks)
            if (action.HandlerId != handler || action.Interval != interval || action.Registration < 0 || action.Order < action.Registration ||
                interval == 0 && action.Registration != action.Order || action.DueMinute <= 0 || action.DueMinute > GameTime.MaximumMinute)
                throw new ArgumentException("Invalid economy callback binding.");
        Callbacks = callbacks.Select(c => c.Action).ToImmutableArray();
        if (Callbacks.Select(a => a.Registration).Distinct().Count() != Callbacks.Length ||
            Callbacks.Select(a => a.Order).Distinct().Count() != Callbacks.Length)
            throw new ArgumentException("Duplicate economy callback handles.");
    }

    private static FrozenSet<long> ValidateSubsidiaries(SubsidiaryMarketState market)
    {
        if (market.Listed.IsDefault || market.OwnedHalves.IsDefault || market.Listed.Any(l => l is null) ||
            market.Listed.Length > SpatialIndex.MaximumOccupiedCells || market.OwnedHalves.Length > SpatialIndex.MaximumOccupiedCells)
            throw new ArgumentException("Incomplete subsidiary market.");
        // Canonical order: listing minute, then structure id.
        for (var i = 0; i < market.Listed.Length; i++)
        {
            var l = market.Listed[i];
            if (l.StructureId < 1 || l.ListedMinute < 0 || l.ListedMinute > GameTime.MaximumMinute ||
                i > 0 && (market.Listed[i - 1].ListedMinute, market.Listed[i - 1].StructureId).CompareTo((l.ListedMinute, l.StructureId)) >= 0)
                throw new ArgumentException("Invalid subsidiary listing.");
        }
        var ids = market.Listed.Select(l => l.StructureId).ToFrozenSet();
        if (ids.Count != market.Listed.Length || market.OwnedHalves.Any(id => id < 1 || ids.Contains(id)) ||
            market.OwnedHalves.Zip(market.OwnedHalves.Skip(1)).Any(p => p.First >= p.Second))
            throw new ArgumentException("Invalid subsidiary market membership.");
        return ids;
    }

    private static void ValidateBank(BankState bank, ImmutableArray<(ScheduledAction, string, long)>.Builder callbacks)
    {
        if (bank.Loans.IsDefault || bank.Deposits.IsDefault || bank.Loans.Any(l => l is null) || bank.Deposits.Any(d => d is null) ||
            bank.NextAssetId < 1 || bank.Loans.Length + (long)bank.Deposits.Length > Clock.MaximumPending)
            throw new ArgumentException("Incomplete bank state.");
        var ids = bank.Loans.Select(l => l.Id).Concat(bank.Deposits.Select(d => d.Id)).ToArray();
        if (ids.Distinct().Count() != ids.Length || ids.Any(id => id < 1 || id >= bank.NextAssetId) ||
            bank.Loans.Zip(bank.Loans.Skip(1)).Any(p => p.First.Id >= p.Second.Id) ||
            bank.Deposits.Zip(bank.Deposits.Skip(1)).Any(p => p.First.Id >= p.Second.Id))
            throw new ArgumentException("Invalid bank asset identities.");
        foreach (var l in bank.Loans)
        {
            ValidateAsset(l.Principal, l.Rate, l.StartMinute, l.DueMinute);
            // Every retained loan is open with its due one-shot (ECON-D036); the
            // warning is pending until it runs (ECON-D016).
            if (l.Closed || l.FixedInterest < 0 || l.DueCallback is not {} due || due.DueMinute != l.DueMinute ||
                l.WarningCallback is {} warning && warning.DueMinute != l.DueMinute - 30 * GameTime.Day)
                throw new ArgumentException("Invalid bank loan.");
            callbacks.Add((due, EconomyHandlers.LoanDue(l.Id), 0));
            if (l.WarningCallback is {} w) callbacks.Add((w, EconomyHandlers.LoanWarning(l.Id), 0));
        }
        foreach (var d in bank.Deposits)
        {
            ValidateAsset(d.Principal, d.Rate, d.StartMinute, d.DueMinute);
            if (d.Closed || !double.IsFinite(d.MinimumRate) || d.MinimumRate < 0 || d.DueCallback is not {} due || due.DueMinute != d.DueMinute)
                throw new ArgumentException("Invalid bank deposit.");
            callbacks.Add((due, EconomyHandlers.DepositDue(d.Id), 0));
        }
    }
    private static void ValidateAsset(long principal, double rate, long start, long due)
    {
        if (principal < 1 || !double.IsFinite(rate) || rate < 0 || start < 0 || due <= start || due > GameTime.MaximumMinute)
            throw new ArgumentException("Invalid bank asset terms.");
    }

    private static void ValidateStocks(StockMarketState stocks, ImmutableArray<(ScheduledAction, string, long)>.Builder callbacks)
    {
        if (stocks.BusinessTrend is null || stocks.NextEventDays.IsDefault || stocks.Businesses.IsDefault || stocks.Companies.IsDefault ||
            stocks.NextEventDays.Length != StockMarketState.EventFrequencies || stocks.NextEventDays.Any(d => d < 0) ||
            stocks.Businesses.Length > SpatialIndex.MaximumOccupiedCells || stocks.Companies.Length > SpatialIndex.MaximumOccupiedCells ||
            stocks.Businesses.Any(b => b is null) || stocks.Companies.Any(c => c is null))
            throw new ArgumentException("Incomplete stock market.");
        ValidateTrend(stocks.BusinessTrend);
        if (stocks.Businesses.Select(b => b.Id).Concat(stocks.Companies.Select(c => c.Id)).Any(id => string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(char.IsControl)) ||
            stocks.Businesses.Select(b => b.Id).Distinct(StringComparer.Ordinal).Count() != stocks.Businesses.Length ||
            stocks.Companies.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != stocks.Companies.Length)
            throw new ArgumentException("Invalid stock market identities.");
        foreach (var b in stocks.Businesses) ValidateTrend(b.Trend);
        foreach (var c in stocks.Companies)
        {
            ValidateTrend(c.Trend);
            // Bundled events never change stock counts, so buy/sell keep owned +
            // in-market within the total; content that does needs a new decision.
            if (c.Total < 1 || c.InMarket < 0 || c.Owned < 0 || (long)c.InMarket + c.Owned > c.Total || c.MoneySpent < 0 ||
                c.Owned == 0 && c.MoneySpent != 0 || !double.IsFinite(c.Dividend) || c.Dividend < 0 ||
                c.Today is null || c.Daily.IsDefault || c.Monthly.IsDefault ||
                c.Daily.Length != StockMarketCompany.LogLength || c.Monthly.Length != StockMarketCompany.LogLength)
                throw new ArgumentException("Invalid listed company.");
            foreach (var candle in c.Daily.Append(c.Today).Concat(c.Monthly))
                if (candle is null || candle.Low > candle.High || candle.Start < candle.Low || candle.Start > candle.High ||
                    candle.End < candle.Low || candle.End > candle.High)
                    throw new ArgumentException("Invalid stock price candle.");
        }
        if (stocks.MajorCallback is not {} major || stocks.MinorCallback is not {} minor ||
            major.DueMinute % StockMarketState.UpdateInterval != StockMarketState.MajorPhase ||
            minor.DueMinute % StockMarketState.UpdateInterval != StockMarketState.MinorPhase)
            throw new ArgumentException("Invalid stock market timers.");
        callbacks.Add((major, EconomyHandlers.StockMajor, StockMarketState.UpdateInterval));
        callbacks.Add((minor, EconomyHandlers.StockMinor, StockMarketState.UpdateInterval));
        ValidateNews(stocks.News);
    }
    // ECON-D039: at most the newest 16, in sequence order; content references are
    // checked against the world's stock content (ValidateWorld).
    private static void ValidateNews(ImmutableArray<StockNews> news)
    {
        if (news.IsDefault || news.Length > StockNews.Retained) throw new ArgumentException("Invalid stock market news.");
        long sequence = 0, minute = 0;
        foreach (var n in news)
        {
            if (n is null || n.Sequence <= sequence || n.Minute < minute || n.Minute > GameTime.MaximumMinute || !StockText(n.Event) ||
                n.Lines.IsDefault || n.Lines.IsEmpty || n.Lines.Length > StockNews.MaximumLines)
                throw new ArgumentException("Invalid stock market news.");
            foreach (var line in n.Lines)
            {
                if (line is null || string.IsNullOrEmpty(line.Key) || line.Key.Length > StockNewsLine.MaximumKey || line.Key.Any(char.IsControl) ||
                    line.Names.IsDefault || line.Names.Length > StockNewsLine.MaximumNames)
                    throw new ArgumentException("Invalid stock market news.");
                foreach (var name in line.Names)
                    if (name is null || !Enum.IsDefined(name.Kind) ||
                        (name.Kind is StockNewsNameKind.Business or StockNewsNameKind.Company ? !StockText(name.Id) : name.Id != null))
                        throw new ArgumentException("Invalid stock market news.");
            }
            sequence = n.Sequence; minute = n.Minute;
        }
    }
    private static bool StockText(string? id) => !string.IsNullOrEmpty(id) && id.Length <= 64 && !id.Any(char.IsControl);
    private static void ValidateTrend(StockMarketTrend? t)
    {
        if (t is null || t.Steps < 1 || !double.IsFinite(t.Velocity) || Math.Abs(t.Target) > StockMarketTrend.SafeRange)
            throw new ArgumentException("Invalid stock trend.");
    }

    private static void ValidateStadium(StadiumState s, ImmutableArray<(ScheduledAction, string, long)>.Builder callbacks)
    {
        if (s.OwnerId < 1 || !Name(s.StadiumName) || !Name(s.TeamName) || s.Capacity < 1 ||
            s.Strength is < 0 or > StadiumState.MaximumLevel || s.Popularity is < 0 or > StadiumState.MaximumLevel ||
            s.Matches < 0 || s.Wins < 0 || s.Draws < 0 || (long)s.Wins + s.Draws > s.Matches || s.Base < 0 || s.Entering < 0 ||
            s.Games.IsDefault || s.Past.IsDefault || s.Games.Length > StadiumState.MaximumGames ||
            s.Games.Any(g => g is null) || s.NextGameId < 1)
            throw new ArgumentException("Invalid stadium.");
        if (s.Games.Zip(s.Games.Skip(1)).Any(p => p.First.Id >= p.Second.Id) || s.Games.Any(g => g.Id < 1 || g.Id >= s.NextGameId))
            throw new ArgumentException("Invalid stadium game identities.");
        var games = s.Games.ToFrozenDictionary(g => g.Id);
        if (s.Past.Distinct().Count() != s.Past.Length ||
            s.Past.Any(id => !games.ContainsKey(id)) || s.Past.Any(id => games[id].Result is null) ||
            // Play order. A December game (+91 days) and the next week's January
            // game (+84) can share a minute, so equal dates are legal (P8-04).
            s.Past.Zip(s.Past.Skip(1)).Any(p => games[p.First].DateMinute > games[p.Second].DateMinute))
            throw new ArgumentException("Invalid stadium fixture lists.");
        var past = s.Past.ToFrozenSet();
        var capacity = Math.Max(StadiumState.MinimumAttendanceCapacity, s.Capacity);
        foreach (var g in s.Games)
        {
            if (g.Opponent < 0 || g.Opponent >= StadiumOpponents.All.Length || g.DateMinute < 0 || g.DateMinute > GameTime.MaximumMinute)
                throw new ArgumentException("Invalid stadium game.");
            if (g.Result is not {} r)
            {
                if (g.PlayCallback is not {} play || play.DueMinute != g.DateMinute ||
                    g.TimeoutCallback != null || g.ReturnStartCallback != null || g.ReturnEndCallback != null)
                    throw new ArgumentException("Invalid scheduled stadium game.");
                callbacks.Add((play, EconomyHandlers.GamePlay(s.OwnerId, g.Id), 0));
                continue;
            }
            // Played at DateMinute: timeout +28 days while recorded, audience
            // return +1 h and +3 h, each phase setting returningAudience.
            if (r.Score is null || r.Score.Home is < 0 or > 5 || r.Score.Away is < 0 or > 5 || r.Audience < 0 || r.Audience > capacity ||
                g.PlayCallback != null || past.Contains(g.Id) != (g.TimeoutCallback != null) ||
                g.TimeoutCallback is {} timeout && timeout.DueMinute != g.DateMinute + StadiumState.RecordEffective ||
                g.ReturnStartCallback is {} start && (start.DueMinute != g.DateMinute + StadiumState.ReturnStartDelay || g.ReturnEndCallback is null) ||
                g.ReturnEndCallback is {} end && end.DueMinute != g.DateMinute + StadiumState.ReturnEndDelay ||
                r.ReturningAudience != (g.ReturnStartCallback is null && g.ReturnEndCallback is not null ? r.Audience / 3 : StadiumState.BaseAudience) ||
                !past.Contains(g.Id) && g.ReturnEndCallback is null)
                throw new ArgumentException("Invalid played stadium game.");
            if (g.TimeoutCallback is {} t) callbacks.Add((t, EconomyHandlers.GameTimeout(s.OwnerId, g.Id), 0));
            if (g.ReturnStartCallback is {} rs) callbacks.Add((rs, EconomyHandlers.GameReturnStart(s.OwnerId, g.Id), 0));
            if (g.ReturnEndCallback is {} re) callbacks.Add((re, EconomyHandlers.GameReturnEnd(s.OwnerId, g.Id), 0));
        }
        if (s.DecayCallback is not {} decay || s.NewYearCallback is not {} newYear)
            throw new ArgumentException("Missing stadium timers.");
        callbacks.Add((decay, EconomyHandlers.StadiumDecay(s.OwnerId), StadiumState.DecayInterval));
        callbacks.Add((newYear, EconomyHandlers.StadiumNewYear(s.OwnerId), 0));
    }
    private static bool Name(string? name) => name is null || name.Length <= StadiumState.MaximumName && !name.Any(char.IsControl);

    // References into the carrying world. Subsidiaries are completed P7 city
    // structures; a listed company is unowned; stadium owners are protected
    // (isOwned, not silently reclaimable) spatial owners outside the market.
    internal void ValidateWorld(MixedWorld world)
    {
        var market = State.Subsidiaries;
        if ((!market.Listed.IsEmpty || !market.OwnedHalves.IsEmpty) && world.City is null)
            throw new ArgumentException("Subsidiary market requires a city.");
        foreach (var l in market.Listed)
        {
            var s = Subsidiary(world, l.StructureId);
            var half = world.City!.Profile.Structure(s.Definition).Kind == CityStructureKind.Half;
            if (half ? ownedHalves.Contains(s.Id) : s.Owned) throw new ArgumentException("Owned subsidiary cannot be listed for sale.");
        }
        foreach (var id in market.OwnedHalves)
            if (world.City!.Profile.Structure(Subsidiary(world, id).Definition).Kind != CityStructureKind.Half)
                throw new ArgumentException("Only half owners record subsidiary ownership separately.");
        // P8-14: a market lists exactly its world's stock content, in declaration order.
        if (State.Stocks is {} stocks && (world.Profile.StockMarket is not {} content ||
            !stocks.Businesses.Select(b => b.Id).SequenceEqual(content.Businesses.Select(b => b.Id), StringComparer.Ordinal) ||
            !stocks.Companies.Select(c => c.Id).SequenceEqual(content.Companies.Select(c => c.Id), StringComparer.Ordinal)))
            throw new ArgumentException("Stock market does not match its content.");
        // ECON-D039: news names its world's events, business types and companies.
        if (State.Stocks is {} stockState && world.Profile.StockMarket is {} stock)
            foreach (var n in stockState.News)
            {
                if (!stock.HasEvent(n.Event)) throw new ArgumentException("Stock news names an unknown event.");
                foreach (var name in n.Lines.SelectMany(l => l.Names))
                    if (name.Kind == StockNewsNameKind.Business) stock.BusinessIndex(name.Id!);
                    else if (name.Kind == StockNewsNameKind.Company) stock.CompanyIndex(name.Id!);
            }
        // P8-17: a stadium's host is its own completed city stadium structure
        // (always owned, never silently reclaimable), with that structure's
        // capacity (CityGraph checks the converse: every completed stadium has one).
        foreach (var stadium in State.Stadiums)
        {
            if (world.City?.TryStructure(stadium.OwnerId) is not { Construction.IsEmpty: true } host ||
                world.City.Profile.Structure(host.Definition) is not { Kind: CityStructureKind.Stadium } definition ||
                definition.Capacity != stadium.Capacity ||
                world.Entity(stadium.OwnerId) is not {} e || !e.Owned || e.SilentlyReclaimable ||
                listed.Contains(stadium.OwnerId) || ownedHalves.Contains(stadium.OwnerId))
                throw new ArgumentException("Invalid stadium owner.");
        }
    }
    private static CityStructure Subsidiary(MixedWorld world, long id) =>
        world.City!.TryStructure(id) is { Construction.IsEmpty: true, Subsidiary: not null } s ? s
            : throw new ArgumentException("Subsidiary market entry is not a completed city company.");

    // P8-04 owner teardown (ECON-D029/D030, SubsidiaryCompany.onOwnerRemoved,
    // StadiumStructure.remove): a successor that removes a referenced owner
    // without naming an economy drops its listing, half ownership or stadium,
    // and with them every callback they own, in the same successor. An owner
    // that survives but changes ownership is not torn down: the reference stays
    // and the carrying world rejects it (buy and sell delist explicitly).
    internal EconomyGraph Retaining(SpatialState spatial, CityGraph? city)
    {
        bool Company(long id) => city?.TryStructure(id) is { Construction.IsEmpty: true, Subsidiary: not null };
        var market = State.Subsidiaries;
        var listed = market.Listed.Where(l => Company(l.StructureId)).ToImmutableArray();
        var halves = market.OwnedHalves.Where(Company).ToImmutableArray();
        var hosts = State.Stadiums.IsEmpty ? null : spatial.Entities.Select(e => e.Id).ToHashSet();
        var stadiums = hosts == null ? State.Stadiums : State.Stadiums.Where(s => hosts.Contains(s.OwnerId)).ToImmutableArray();
        if (listed.Length == market.Listed.Length && halves.Length == market.OwnedHalves.Length && stadiums.Length == State.Stadiums.Length)
            return this;
        return new(State with { Subsidiaries = new(listed, halves), Stadiums = stadiums });
    }
}
