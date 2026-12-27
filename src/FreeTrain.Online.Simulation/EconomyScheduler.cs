// Economy scheduler, booking and random contracts from ExAV 883cf7d/trunk:
// core/world/{Clock,TimeLength}.cs; core/world/subsidiaries/SubsidiaryCompany.cs;
// plugins/jp.co.tripod.chiname.financial.bank/{BankModule,FloatingAssets,DebtEx,FixedDeposit}.cs;
// plugins/jp.co.tripod.chiname.financial.stockmarket/{Economy,StockMarketConfig,StockCompanyModule}.cs;
// plugins/org.kohsuke.freetrain.soccerStadium/src/{StadiumStructure,Game,OpponentTeam,PopulationImpl,Const}.cs.
// Original authors, LGPL-2.1-or-later.
// P8-04 owns callback registration with source timing, the detached minute,
// draw order, receipts and owner teardown. Commands, gates and limits stay with
// P8-09 onward; codecs, transport and authority with P8-05.
using System.Collections.Immutable;
using System.Globalization;

namespace FreeTrain.Online.Simulation;

// ---- RandomEx (stockmarket/Economy.cs) ----
public static class RandomEx
{
    // Next2D(h) = Next(h+1) - Next(h+1), left sample first. Next2D(0) still
    // consumes two samples. The increment overflows like the source's int
    // halfRange++ would make Next throw; both reject rather than draw.
    public static int Next2D(this GameRandom random, int halfRange)
    {
        ArgumentNullException.ThrowIfNull(random);
        var bound = checked(halfRange + 1);
        var left = random.Next(bound);
        return left - random.Next(bound);
    }
    public static double NextDouble2D(this GameRandom random, double halfWidth, int split) =>
        random.Next2D(split) * halfWidth / split;
    // RandomEx.Next2DExt is not ported (ECON-D022): it has no caller in the pinned
    // tree and never terminates for halfRange 0. A future caller needs its own decision.
}

// Named operations for every economy journal entry. One callback or command is
// one operation under one world revision; its calls keep source order (ECON-D001).
public static class EconomyOperations
{
    public const string SubsidiaryBuy = "subsidiaryBuy", SubsidiarySell = "subsidiarySell";
    public const string BankBorrow = "bankBorrow", BankRepay = "bankRepay", BankLoanDue = "bankLoanDue", BankLoanWarning = "bankLoanWarning";
    public const string BankDeposit = "bankDeposit", BankDepositCancel = "bankDepositCancel", BankDepositDue = "bankDepositDue";
    public const string StockBuy = "stockBuy", StockSell = "stockSell", StockUpdate = "stockUpdate", StockOpen = "stockOpen";
    public const string StadiumCompletion = "stadiumCompletion", StadiumReinforce = "stadiumReinforce", StadiumPublicity = "stadiumPublicity";
    public const string StadiumGame = "stadiumGame", StadiumDecay = "stadiumDecay", StadiumNewYear = "stadiumNewYear";
    public const string StadiumRecordTimeout = "stadiumRecordTimeout", StadiumAudienceReturn = "stadiumAudienceReturn";
    public const string StadiumRename = "stadiumRename";
}

// Source spend/earn calls in call order and genre (P8-01 booking table). Each
// call becomes one journal entry with its own bankruptcy rescues, zero included.
public static class EconomyReceipts
{
    public static ImmutableArray<AccountCall> SubsidiaryBought(long price) => [AccountCall.Spend(price, AccountGenre.Subsidiaries)];
    public static ImmutableArray<AccountCall> SubsidiarySold(long price) => [AccountCall.Revenue(price, AccountGenre.Subsidiaries)];
    public static ImmutableArray<AccountCall> LoanOpened(long principal) => [AccountCall.Revenue(principal, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> LoanRepaid(long amount) => [AccountCall.Spend(amount, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> LoanDue(long amount) => [AccountCall.Spend(amount, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> DepositOpened(long principal) => [AccountCall.Spend(principal, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> DepositClosed(long amount) => [AccountCall.Revenue(amount, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> StockBought(long total) => [AccountCall.Spend(total, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> StockSold(long total) => [AccountCall.Revenue(total, AccountGenre.Others)];
    public static ImmutableArray<AccountCall> StadiumCompleted(long price) => [AccountCall.Spend(price, AccountGenre.SoccerTeam)];
    // Reinforce and PR spend even at level 100 ("we will charge anyway").
    public static ImmutableArray<AccountCall> StadiumUpkeep() => [AccountCall.Spend(StadiumSeason.UpkeepCost, AccountGenre.SoccerTeam)];
    // Game.onGameDate: the fixed cost, then the gate. Both products are source
    // Int32; checked arithmetic rejects the minute rather than wrap (unreachable
    // with the bundled 40,000 capacity).
    public static ImmutableArray<AccountCall> StadiumGame(int capacity, int audience) =>
        [AccountCall.Spend(checked(capacity * 1000), AccountGenre.SoccerTeam), AccountCall.Revenue(checked(audience * 2000), AccountGenre.SoccerTeam)];
}

// Trusted consumer for economy handlers whose rules belong to a later slice, or a
// test double. Returning null declines the handler.
public delegate MixedConstructionState? EconomyScheduledCallback(MixedConstructionState state, Clock clock, RandomStreams random, string handler);

// A handler with no reviewed consumer yet, or an open owner question, fails the
// whole minute. The host keeps the previous publication; nothing is dropped.
public sealed class EconomyConsumerUnavailableException(string consumer) : InvalidOperationException("Missing economy consumer: " + consumer);

// Player notifications derived by comparing two committed economies; never state.
public enum EconomyNoticeKind { LoanWarning }
public sealed record EconomyNotice(EconomyNoticeKind Kind, long Subject);

public sealed class EconomyCandidate
{
    public MixedConstructionState Construction { get; }
    public ClockState Clock { get; }
    public RandomStreamsState Random { get; }
    public EconomyCandidate(MixedConstructionState construction, ClockState clock, RandomStreamsState random)
    {
        ArgumentNullException.ThrowIfNull(construction);
        if (construction.World.Economy == null) throw new ArgumentException("Missing economy graph.");
        DetachedQueue.Validate(construction, clock, random);
        Construction = construction; Clock = clock; Random = random;
    }
}

public static class EconomyScheduler
{
    internal static ScheduledAction Schedule(Clock clock, string handler, long delay)
    {
        var due = checked(clock.Time.AbsoluteMinute + delay);
        var registration = clock.Schedule(handler, delay);
        return new(registration, registration, due, handler, 0);
    }
    internal static ScheduledAction ScheduleRepeated(Clock clock, string handler, long first, long interval)
    {
        var due = checked(clock.Time.AbsoluteMinute + first);
        var registration = clock.ScheduleRepeated(handler, first, interval);
        return new(registration, registration, due, handler, interval);
    }
    // The clock re-queues a repeated entry after its handler returns, so a
    // repeated consumer that registers nothing else reports this successor.
    public static ScheduledAction Requeued(ScheduledAction action, Clock clock)
    {
        ArgumentNullException.ThrowIfNull(action); ArgumentNullException.ThrowIfNull(clock);
        if (action.Interval <= 0) throw new ArgumentException("Only repeated callbacks re-queue.");
        return action with { DueMinute = checked(clock.Time.AbsoluteMinute + action.Interval), Order = clock.NextOrder };
    }

    // One detached minute for a world carrying economy state. City handlers keep
    // their P7 consumers; economy handlers run here. Every callback of the minute
    // commits together or not at all: any exception discards the whole minute,
    // including earlier callbacks and their draws.
    public static EconomyCandidate AdvanceOneMinute(EconomyCandidate before, EconomyScheduledCallback? other = null,
        Func<MixedWorld, CityStructure, long>? totalLandValue = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        totalLandValue ??= CityHeat.TotalLandValue;
        var working = before.Construction;
        var random = RandomStreams.Restore(before.Random);
        Clock clock = null!;
        Action Bind(string handler) => () => working = Route(working, clock, random, handler, other, totalLandValue);
        var bindings = before.Clock.Pending.Where(a => !CityHandlers.IsConstruction(a.HandlerId))
            .ToDictionary(a => a.HandlerId, a => Bind(a.HandlerId), StringComparer.Ordinal);
        // Handlers created during the minute: city construction cells and the
        // potential subsidiary ids of completing sites (as CityConstruction does),
        // plus economy follow-ups (next game, timeout, audience phases).
        var next = working.World.Spatial.NextEntityId;
        var sites = working.World.City?.State.Structures.Count(s => !s.Construction.IsEmpty) ?? 0;
        Action newSubsidiary = () => throw new InvalidOperationException("New subsidiary cannot run in its construction minute.");
        clock = Clock.Restore(before.Clock, bindings, handler =>
            CityHandlers.IsConstruction(handler) || EconomyHandlers.IsEconomy(handler) ? Bind(handler) :
            CityHandlers.TryParseSubsidiary(handler, out var id) && id >= next && id - next < sites ? newSubsidiary : null);
        clock.Advance();
        return new(working, clock.Capture(), random.Capture());
    }
    private static MixedConstructionState Route(MixedConstructionState before, Clock clock, RandomStreams random, string handler,
        EconomyScheduledCallback? other, Func<MixedWorld, CityStructure, long> totalLandValue)
    {
        if (EconomyHandlers.IsEconomy(handler)) return Dispatch(before, clock, random, handler, other);
        if (before.World.City != null) return CityConstruction.Dispatch(before, clock, random, handler, totalLandValue, null);
        throw new EconomyConsumerUnavailableException(handler);
    }

    // Executes one due economy callback on the minute's live clock and random
    // bank, returning one validated successor (one world revision).
    public static MixedConstructionState Dispatch(MixedConstructionState before, Clock clock, RandomStreams random, string handler,
        EconomyScheduledCallback? other = null, WeatherKind weather = WeatherKind.Clear)
    {
        ArgumentNullException.ThrowIfNull(before); ArgumentNullException.ThrowIfNull(clock); ArgumentNullException.ThrowIfNull(random);
        var economy = before.World.Economy ?? throw new EconomyConsumerUnavailableException(handler);
        if (other?.Invoke(before, clock, random, handler) is { } candidate) return candidate;
        var state = economy.State;
        var now = clock.Time;
        (EconomyState State, ImmutableArray<AccountCall> Calls, string Operation) result;
        switch (EconomyHandlers.Parse(handler))
        {
            case { Kind: EconomyHandlerKind.LoanDue } h: result = BankTimers.LoanDue(state, h.Id, handler, now); break;
            case { Kind: EconomyHandlerKind.LoanWarning } h: result = (BankTimers.LoanWarning(state, h.Id, handler), [], EconomyOperations.BankLoanWarning); break;
            case { Kind: EconomyHandlerKind.DepositDue } h: result = BankTimers.DepositDue(state, h.Id, handler, clock); break;
            case { Kind: EconomyHandlerKind.StadiumDecay } h:
                result = (Stadium(state, h.Id, s => StadiumSeason.Decay(s, handler, clock)), [], EconomyOperations.StadiumDecay); break;
            case { Kind: EconomyHandlerKind.StadiumNewYear } h:
                result = (Stadium(state, h.Id, s => StadiumSeason.NewYear(s, handler, clock)), [], EconomyOperations.StadiumNewYear); break;
            case { Kind: EconomyHandlerKind.GamePlay } h:
            {
                ImmutableArray<AccountCall> calls = [];
                var played = Stadium(state, h.Id, s => { var r = StadiumSeason.PlayGame(s, h.Game, handler, clock, random["stadium"], weather); calls = r.Receipts; return r.State; });
                result = (played, calls, EconomyOperations.StadiumGame); break;
            }
            case { Kind: EconomyHandlerKind.GameTimeout } h:
                result = (Stadium(state, h.Id, s => StadiumSeason.Timeout(s, h.Game, handler)), [], EconomyOperations.StadiumRecordTimeout); break;
            case { Kind: EconomyHandlerKind.GameReturnStart } h:
                result = (Stadium(state, h.Id, s => StadiumSeason.ReturnStart(s, h.Game, handler)), [], EconomyOperations.StadiumAudienceReturn); break;
            case { Kind: EconomyHandlerKind.GameReturnEnd } h:
                result = (Stadium(state, h.Id, s => StadiumSeason.ReturnEnd(s, h.Game, handler)), [], EconomyOperations.StadiumAudienceReturn); break;
            // P8-14: the six-hourly stock updates read the world's bundled stock
            // content (P8-13); a world without it cannot run them.
            case { Kind: EconomyHandlerKind.StockMajor or EconomyHandlerKind.StockMinor }:
            {
                var profile = before.World.Profile.StockMarket ?? throw new EconomyConsumerUnavailableException(handler);
                var stocks = state.Stocks ?? throw new EconomyConsumerUnavailableException(handler);
                result = (state with { Stocks = StockEconomy.Dispatch(stocks, profile, handler, clock, random) }, [], EconomyOperations.StockUpdate);
                break;
            }
            default: throw new EconomyConsumerUnavailableException(handler);
        }
        return before.ReplaceEconomy(before.World.Revision, new EconomyGraph(result.State), result.Calls, now, result.Operation);
    }
    private static EconomyState Stadium(EconomyState state, long owner, Func<StadiumState, StadiumState> change)
    {
        for (var i = 0; i < state.Stadiums.Length; i++)
            if (state.Stadiums[i].OwnerId == owner) return state with { Stadiums = state.Stadiums.SetItem(i, change(state.Stadiums[i])) };
        throw new EconomyConsumerUnavailableException("stadium " + owner.ToString(CultureInfo.InvariantCulture));
    }

    // ECON-D016 notification: a loan still open whose warning one-shot ran.
    public static ImmutableArray<EconomyNotice> Notices(EconomyGraph? before, EconomyGraph? after)
    {
        if (before == null || after == null) return [];
        var loans = after.State.Bank.Loans.ToDictionary(l => l.Id);
        return [..before.State.Bank.Loans.Where(l => l.WarningCallback != null && loans.TryGetValue(l.Id, out var a) &&
                !a.Closed && a.WarningCallback == null)
            .Select(l => new EconomyNotice(EconomyNoticeKind.LoanWarning, l.Id))];
    }
}

// ---- Stadium listener population (PopulationImpl, SpecialStationListenerImpl) ----
public static class StadiumListeners
{
    // The source listener reads PopulationImpl.populs/enters live. The port's
    // listener stores them, so an economy successor that changes a stadium's
    // Base/Entering rewrites that provider and advances its owner's revision
    // (published like every other provider change). Null: nothing changed.
    internal static (StationGraph? Stations, SpatialState? Spatial, CityGraph? City) Sync(MixedWorld world, EconomyGraph economy)
    {
        if (economy.State.Stadiums.IsEmpty || world.Stations is not {} stations || world.City is not {} city) return (null, null, null);
        var changed = new HashSet<long>();
        var listeners = stations.Listeners.Select(l =>
        {
            if (l.Provider is not { Input: CityGraph.StadiumInput } provider) return l;
            var s = economy.State.Stadiums.FirstOrDefault(x => x.OwnerId == l.ProviderId);
            if (s == null || provider.Population.Base == s.Base && provider.Population.Entering == s.Entering) return l;
            changed.Add(l.ProviderId);
            return l with { Provider = CityGraph.StadiumProvider(s.Base, s.Entering) };
        }).ToImmutableArray();
        if (changed.Count == 0) return (null, null, null);
        var entities = world.Spatial.Entities.Select(e => changed.Contains(e.Id) ? e with { Revision = checked(e.Revision + 1) } : e).ToImmutableArray();
        var graph = new StationGraph(stations.Profile, stations.Buildings, stations.Platforms, stations.Passages,
            stations.NextStationName, stations.NextPlatformName, listeners, stations.ListenerMemberships);
        return (graph, new(world.Spatial.NextEntityId, entities), city.WithSpatialRevisions(entities));
    }
}

// ---- Owner teardown (ECON-D029/D030) ----
public static class EconomyTeardown
{
    // Registrations of economy callbacks that a successor dropped. Command paths
    // cancel exactly these in the same successor that removes their owner.
    public static IReadOnlySet<long> Registrations(MixedWorld before, MixedWorld after)
    {
        ArgumentNullException.ThrowIfNull(before); ArgumentNullException.ThrowIfNull(after);
        if (before.Economy == null || ReferenceEquals(before.Economy, after.Economy)) return new HashSet<long>();
        var kept = (after.Economy?.Callbacks ?? []).Select(a => a.Registration).ToHashSet();
        return before.Economy.Callbacks.Select(a => a.Registration).Where(r => !kept.Contains(r)).ToHashSet();
    }
    public static ClockState Cancel(ClockState clock, MixedWorld before, MixedWorld after)
    {
        var dropped = Registrations(before, after);
        return dropped.Count == 0 ? clock : clock with { Pending = clock.Pending.Where(a => !dropped.Contains(a.Registration)).ToImmutableArray() };
    }
}

// ---- Bank timers (FloatingAsset, DebtEx, FixedDeposit, BankModule) ----
public static class BankTimers
{
    public const long WarningLead = 30 * GameTime.Day;
    // BankModule.GetDebtInterest / GetDepositInterest: whole years of the term
    // (integer division), binary64 in source operand order (ECON-D013).
    public static double LoanRate(long term) => 0.045 + (double)(term / GameTime.Year) / 200;
    public static double DepositRate(long term) => (double)(term / GameTime.Year) / 400;
    // FloatingAsset.interestDue: years = totalPeriod/YEAR as an integer, then
    // (long)(corpus*rate*years). A conversion outside Int64 rejects (ECON-D013).
    public static long InterestDue(long corpus, double rate, long term)
    {
        double years = term / GameTime.Year;
        return checked((long)(corpus * rate * years));
    }
    // DebtEx adds its fixed (prepaid) interest; FixedDeposit keeps the base.
    public static long AmountDue(BankLoan l) => checked(l.Principal + checked(InterestDue(l.Principal, l.Rate, l.Term) + l.FixedInterest));
    public static long AmountDue(BankDeposit d) => checked(d.Principal + InterestDue(d.Principal, d.Rate, d.Term));

    // BankModule.borrow after its gates (BankCounter.Borrow): the FloatingAsset constructor
    // registers the due one-shot, then DebtEx earns the principal and registers
    // the warning 30 days before due; the running total grows by the principal.
    public static (BankState State, ImmutableArray<AccountCall> Receipts) OpenLoan(BankState bank, long principal, long term, Clock clock)
    {
        ArgumentNullException.ThrowIfNull(bank); ArgumentNullException.ThrowIfNull(clock);
        if (principal < 1 || term <= WarningLead) throw new ArgumentException("Invalid loan terms.");
        var id = bank.NextAssetId; var start = clock.Time.AbsoluteMinute;
        var due = EconomyScheduler.Schedule(clock, EconomyHandlers.LoanDue(id), term);
        var warning = EconomyScheduler.Schedule(clock, EconomyHandlers.LoanWarning(id), term - WarningLead);
        var loan = new BankLoan(id, principal, LoanRate(term), start, due.DueMinute, 0, false, due, warning);
        return (bank with { Loans = bank.Loans.Add(loan), TotalDebt = checked(bank.TotalDebt + principal), NextAssetId = checked(id + 1) },
            EconomyReceipts.LoanOpened(principal));
    }
    // BankModule.deposit after its gates: due one-shot first, then FixedDeposit
    // fixes the one-year minimum rate and spends the principal.
    public static (BankState State, ImmutableArray<AccountCall> Receipts) OpenDeposit(BankState bank, long principal, long term, Clock clock)
    {
        ArgumentNullException.ThrowIfNull(bank); ArgumentNullException.ThrowIfNull(clock);
        if (principal < 1 || term < 1) throw new ArgumentException("Invalid deposit terms.");
        var id = bank.NextAssetId; var start = clock.Time.AbsoluteMinute;
        var due = EconomyScheduler.Schedule(clock, EconomyHandlers.DepositDue(id), term);
        var deposit = new BankDeposit(id, principal, DepositRate(term), DepositRate(GameTime.Year), start, due.DueMinute, true, false, due);
        return (bank with { Deposits = bank.Deposits.Add(deposit), TotalDeposit = checked(bank.TotalDeposit + principal), NextAssetId = checked(id + 1) },
            EconomyReceipts.DepositOpened(principal));
    }

    // ECON-D011 (owner-directed correction, ECON-POLICY-001): ExAV's
    // recalcTotalAssets sums the DEBT list into _totalDeposit too (EXAV-SCN-D02),
    // and onDebtStatusChanged recalculates before removing the closing loan, so the
    // closed loan stays in the total. The port sums deposits for the deposit
    // total and removes the closing instrument before recalculating, for both.
    // amountDue sums at recalculation are otherwise the source arithmetic.
    internal static BankState Recalculate(BankState bank) => bank with {
        TotalDebt = bank.Loans.Aggregate(0L, (t, l) => checked(t + AmountDue(l))),
        TotalDeposit = bank.Deposits.Aggregate(0L, (t, d) => checked(t + AmountDue(d))) };

    // DebtEx.onDue: spend amountDue minus the fixed interest, then Cancel, which
    // delists the loan (and, ECON-D016, its warning) and recalculates. ECON-D036:
    // a loan closed earlier took its due one-shot with it, so only open loans are due.
    internal static (EconomyState, ImmutableArray<AccountCall>, string) LoanDue(EconomyState state, long id, string handler, GameTime now)
    {
        var bank = state.Bank;
        var loan = bank.Loans.SingleOrDefault(l => l.Id == id && l.DueCallback?.HandlerId == handler && l.DueMinute == now.AbsoluteMinute)
            ?? throw new EconomyConsumerUnavailableException(handler);
        var amount = checked(AmountDue(loan) - loan.FixedInterest);
        return (state with { Bank = BankCounter.Close(bank, loan) }, EconomyReceipts.LoanDue(amount), EconomyOperations.BankLoanDue);
    }
    // ECON-D016 (owner-directed correction, ECON-POLICY-001): ExAV's
    // FloatingAsset.canceled starts true and is never set false, so
    // DebtEx.warningBeforeDue never shows its message. The port warns while the
    // loan is outstanding; the notice is derived (EconomyScheduler.Notices).
    internal static EconomyState LoanWarning(EconomyState state, long id, string handler)
    {
        var bank = state.Bank;
        var loan = bank.Loans.SingleOrDefault(l => l.Id == id && !l.Closed && l.WarningCallback?.HandlerId == handler)
            ?? throw new EconomyConsumerUnavailableException(handler);
        return state with { Bank = bank with { Loans = bank.Loans.Replace(loan, loan with { WarningCallback = null }) } };
    }
    // FixedDeposit.onDue: renew by compounding (no booking, no recalculation:
    // STATUS_UPDATING), or Cancel at maturity, earning amountDue.
    internal static (EconomyState, ImmutableArray<AccountCall>, string) DepositDue(EconomyState state, long id, string handler, Clock clock)
    {
        var bank = state.Bank; var now = clock.Time.AbsoluteMinute;
        var deposit = bank.Deposits.SingleOrDefault(d => d.Id == id && d.DueCallback?.HandlerId == handler && d.DueMinute == now)
            ?? throw new EconomyConsumerUnavailableException(handler);
        // ECON-D036: an early-cancelled deposit left with its due one-shot, so it
        // neither renews silently nor pays out a second time.
        if (deposit.RenewAtDue)
        {
            var term = deposit.Term;
            var renewed = deposit with { Principal = AmountDue(deposit), Rate = DepositRate(term), MinimumRate = DepositRate(GameTime.Year),
                StartMinute = now, DueMinute = checked(deposit.DueMinute + term), DueCallback = EconomyScheduler.Schedule(clock, handler, term) };
            return (state with { Bank = bank with { Deposits = bank.Deposits.Replace(deposit, renewed) } }, [], EconomyOperations.BankDepositDue);
        }
        var amount = AmountDue(deposit); // clock >= due: Cancel earns amountDue.
        return (state with { Bank = BankCounter.Close(bank, deposit) }, EconomyReceipts.DepositClosed(amount), EconomyOperations.BankDepositDue);
    }
}

// ---- Stock market timing (Economy.setClockHandlers, StockMarketConfig) ----
public enum StockMarketStatus { Open, Closed, Holiday }
public sealed record StockUpdateRoles(bool NewDay, bool Events, bool MonthlyAccounts, bool Progress, bool UiRefresh);
public static class StockMarketSchedule
{
    // Bundled StockMarketConfig business hours (content, P8-13).
    public const int OpenHour = 9, CloseHour = 17;
    // First delays: the first slot hour (1 + 6k / 4 + 6k) not before the current
    // hour, minus the minutes already past. At world creation (08:00) these are
    // 300 and 120. ECON-D037 (plan adaptation, P8-14): a market activated later
    // can open inside a slot hour at or past :00, where the source delay is not
    // positive (a debug assertion; Clock refuses it). It then takes the next slot,
    // six hours on, so every first update is strictly after activation.
    public static (long Major, long Minor) FirstDelays(GameTime now)
    {
        long hour = now.HourOfDay, minutes = hour * GameTime.Hour + now.Minute;
        long major = 1, minor = 4;
        while (major < hour) major += 6;
        while (minor < hour) minor += 6;
        long a = major * GameTime.Hour - minutes, b = minor * GameTime.Hour - minutes;
        if (a <= 0) a += StockMarketState.UpdateInterval;
        if (b <= 0) b += StockMarketState.UpdateInterval;
        return (a, b);
    }
    // Registration order: major, then minor.
    public static (ScheduledAction Major, ScheduledAction Minor) Register(Clock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var (major, minor) = FirstDelays(clock.Time);
        var a = EconomyScheduler.ScheduleRepeated(clock, EconomyHandlers.StockMajor, major, StockMarketState.UpdateInterval);
        var b = EconomyScheduler.ScheduleRepeated(clock, EconomyHandlers.StockMinor, minor, StockMarketState.UpdateInterval);
        return (a, b);
    }
    // onMajorUpdate: at 01:00 new-day candles and events, accounts on day 1;
    // every update progresses trends. onMinorUpdate refreshes the UI only in
    // isBusinessHour (open < hour < close on non-holidays).
    public static StockUpdateRoles Roles(GameTime at, bool major)
    {
        var newDay = major && at.HourOfDay == 1;
        return new(newDay, newDay, newDay && at.DayOfMonth == 1, true, major || IsBusinessHour(at));
    }
    public static bool IsHoliday(GameTime at) => at.IsWeekend; // weekends only, not national holidays
    public static bool IsBusinessHour(GameTime at) => !IsHoliday(at) && at.HourOfDay > OpenHour && at.HourOfDay < CloseHour;
    // StockCompanyModule.status, derived from the clock (ECON-D030). ECON-D038
    // (owner-directed correction of ECON-D018, 5 December 2026): ExAV only shows it
    // as a label (StocksWindow.tl_status) and admits trades at any time; the port
    // admits trades only while it is Open (StockTrading.Trade).
    public static StockMarketStatus Status(GameTime at) => IsHoliday(at) ? StockMarketStatus.Holiday :
        at.HourOfDay >= OpenHour && at.HourOfDay < CloseHour ? StockMarketStatus.Open : StockMarketStatus.Closed;
    // ECON-D038: the next minute trades are admitted: now when open, else the next
    // weekday 09:00 (as BankCounter.NextOpening for the same hours).
    public static long NextOpening(GameTime at)
    {
        if (Status(at) == StockMarketStatus.Open) return at.AbsoluteMinute;
        var next = at.AbsoluteMinute - at.AbsoluteMinute % GameTime.Day + OpenHour * GameTime.Hour +
            (at.HourOfDay >= OpenHour ? GameTime.Day : 0);
        while (new GameTime(next).IsWeekend) next = checked(next + GameTime.Day);
        return next;
    }
}

// ---- Soccer stadium season (StadiumStructure, Game, PopulationImpl, Const) ----
public static class StadiumSeason
{
    public const int InitialLevel = 30;
    public const long UpkeepCost = 10_000_000;
    public const int ScheduleDays = 28, InitialFixtures = 4;
    public const long NewYearInterval = 365 * GameTime.Day;
    public const long DecemberGap = (ScheduleDays * 3 + 7) * GameTime.Day; // 1 and 2 are off season.

    // StadiumStructure constructor, run when the structure is created on its
    // construction site's completion (P8-17): decay every 30 days, the price,
    // the new-year one-shot, then four weekly fixtures, each drawing day/night
    // (Next(2)) before its opponent (Next(18)) on the `stadium` stream.
    public static (StadiumState State, ImmutableArray<AccountCall> Receipts) Open(long ownerId, int capacity, long price, Clock clock, GameRandom random)
    {
        ArgumentNullException.ThrowIfNull(clock); ArgumentNullException.ThrowIfNull(random);
        if (ownerId < 1 || capacity < 1 || price < 0) throw new ArgumentException("Invalid stadium.");
        var now = clock.Time;
        var decay = EconomyScheduler.ScheduleRepeated(clock, EconomyHandlers.StadiumDecay(ownerId), StadiumState.DecayInterval, StadiumState.DecayInterval);
        var newYear = EconomyScheduler.Schedule(clock, EconomyHandlers.StadiumNewYear(ownerId), ((13 - now.Month) * 30 + 5) * GameTime.Day);
        var weekend = now.AbsoluteMinute;
        if (now.Month < 3) weekend = checked(weekend + (3 - now.Month) * 30 * GameTime.Day);
        var dow = new GameTime(weekend).DayOfWeek;
        if (dow < 5) weekend = checked(weekend + (5 - dow) * GameTime.Day); // Saturday stays.
        // ECON-D027: the source's totalMinutes is elapsed time from the 08:00
        // world start, so this is the time to the next 08:00, then 14:00.
        var b = GameTime.Day - (weekend - GameTime.StartMinute) % GameTime.Day;
        b = checked(b + (weekend - now.AbsoluteMinute) + 6 * GameTime.Hour);
        var games = ImmutableArray.CreateBuilder<StadiumGame>();
        for (var i = 0; i < InitialFixtures; i++)
        {
            var delay = random.Next(2) == 1 ? b : b + 5 * GameTime.Hour; // otherwise a night game
            games.Add(Fixture(ownerId, i + 1, delay, clock, random));
            b += 7 * GameTime.Day;
        }
        var state = new StadiumState(ownerId, null, null, capacity, InitialLevel, InitialLevel, 0, 0, 0,
            StadiumState.BaseAudience, StadiumState.BaseAudience, games.ToImmutable(), [], InitialFixtures + 1, decay, newYear);
        return (state, EconomyReceipts.StadiumCompleted(price));
    }
    // new Game(stadium, time): OpponentTeam.drawRandom, then the game-date one-shot.
    private static StadiumGame Fixture(long owner, long id, long delay, Clock clock, GameRandom random)
    {
        var opponent = random.Next(StadiumOpponents.All.Length);
        var play = EconomyScheduler.Schedule(clock, EconomyHandlers.GamePlay(owner, id), delay);
        return new(id, opponent, play.DueMinute, null, PlayCallback: play);
    }

    // Game.onGameDate with StadiumStructure.playGame (ECON-D028).
    public static (StadiumState State, ImmutableArray<AccountCall> Receipts) PlayGame(StadiumState s, long gameId, string handler, Clock clock, GameRandom random,
        WeatherKind weather = WeatherKind.Clear)
    {
        ArgumentNullException.ThrowIfNull(s); ArgumentNullException.ThrowIfNull(clock); ArgumentNullException.ThrowIfNull(random);
        var game = s.Games.SingleOrDefault(g => g.Id == gameId && g.Result == null && g.PlayCallback?.HandlerId == handler &&
            g.DateMinute == clock.Time.AbsoluteMinute) ?? throw new EconomyConsumerUnavailableException(handler);
        var opponent = StadiumOpponents.All[game.Opponent];
        var capacity = Math.Max(StadiumState.MinimumAttendanceCapacity, s.Capacity);
        int audience;
        // Source Int32 arithmetic with truncating division. Checked: an overflow
        // rejects the minute instead of wrapping (unreachable at 40,000 capacity).
        checked
        {
            if (s.Matches == 0)
                audience = random.Next((capacity - 9000) * 3 / 8) + (capacity - 9000) * 5 / 8 + s.Popularity * 50 + opponent.Popularity * 40;
            else if (s.Matches == s.Draws)
                audience = random.Next((capacity - 7000) / 2) + (capacity - 7000) / 2 + s.Popularity * 50 + opponent.Popularity * 20;
            else
                audience = random.Next(capacity - 7000) * s.Wins / (s.Matches - s.Draws) + (capacity - 7000) / 3 + s.Popularity * 50 + opponent.Popularity * 20;
        }
        audience = WeatherModel.ApplyStadiumAttendanceFactor(Math.Min(capacity, audience), weather);
        var entering = audience / 3;
        var matches = checked(s.Matches + 1);
        // playGame: two scores, larger first; a draw, else a win when
        // Next(100) < (strength - opponent strength)/5 + 50 (truncating).
        // ECON-D034: the played game itself leaves the fixtures (they are derived).
        var s1 = (int)Math.Floor(6.0 * Math.Pow(random.NextDouble(), 1.4));
        var s2 = (int)Math.Floor(6.0 * Math.Pow(random.NextDouble(), 1.4));
        if (s2 > s1) (s1, s2) = (s2, s1);
        StadiumScore score; var popularity = s.Popularity; int wins = s.Wins, draws = s.Draws;
        if (s1 == s2) { score = new(s1, s2); draws = checked(draws + 1); }
        else if (random.Next(100) < (s.Strength - opponent.Strength) / 5 + 50)
        { score = new(s1, s2); popularity = Math.Min(StadiumState.MaximumLevel, popularity + 1); wins = checked(wins + 1); }
        else { score = new(s2, s1); popularity = Math.Max(0, popularity - 1); }
        // Another game four weeks later; one played in December skips the
        // January/February off season.
        var gap = clock.Time.Month == 12 ? DecemberGap : ScheduleDays * GameTime.Day;
        var nextId = s.NextGameId;
        var follow = Fixture(s.OwnerId, nextId, gap, clock, random);
        var receipts = EconomyReceipts.StadiumGame(capacity, audience);
        var timeout = EconomyScheduler.Schedule(clock, EconomyHandlers.GameTimeout(s.OwnerId, gameId), StadiumState.RecordEffective);
        var start = EconomyScheduler.Schedule(clock, EconomyHandlers.GameReturnStart(s.OwnerId, gameId), StadiumState.ReturnStartDelay);
        var end = EconomyScheduler.Schedule(clock, EconomyHandlers.GameReturnEnd(s.OwnerId, gameId), StadiumState.ReturnEndDelay);
        var played = game with { Result = new(score, audience, StadiumState.BaseAudience), PlayCallback = null,
            TimeoutCallback = timeout, ReturnStartCallback = start, ReturnEndCallback = end };
        return (s with { Popularity = popularity, Matches = matches, Wins = wins, Draws = draws, Entering = entering,
            Games = s.Games.Replace(game, played).Add(follow), Past = s.Past.Add(gameId), NextGameId = checked(nextId + 1) }, receipts);
    }
    // Game.onTimeout / timeoutGame: the record leaves the past list; the game
    // object goes once nothing references it.
    public static StadiumState Timeout(StadiumState s, long gameId, string handler)
    {
        var game = s.Games.SingleOrDefault(g => g.Id == gameId && g.TimeoutCallback?.HandlerId == handler) ?? throw new EconomyConsumerUnavailableException(handler);
        var after = game with { TimeoutCallback = null };
        return s with { Past = s.Past.Remove(gameId), Games = after.ReturnEndCallback == null ? s.Games.Remove(game) : s.Games.Replace(game, after) };
    }
    // onStartAudienceReturn: returning audience and base population audience/3, entering 10.
    public static StadiumState ReturnStart(StadiumState s, long gameId, string handler)
    {
        var game = s.Games.SingleOrDefault(g => g.Id == gameId && g.ReturnStartCallback?.HandlerId == handler) ?? throw new EconomyConsumerUnavailableException(handler);
        var returning = game.Result!.Audience / 3;
        return s with { Base = returning, Entering = StadiumState.BaseAudience,
            Games = s.Games.Replace(game, game with { Result = game.Result with { ReturningAudience = returning }, ReturnStartCallback = null }) };
    }
    // onEndAudienceReturn: both back to 10 (entering stays 10).
    public static StadiumState ReturnEnd(StadiumState s, long gameId, string handler)
    {
        var game = s.Games.SingleOrDefault(g => g.Id == gameId && g.ReturnStartCallback == null && g.ReturnEndCallback?.HandlerId == handler)
            ?? throw new EconomyConsumerUnavailableException(handler);
        var after = game with { Result = game.Result! with { ReturningAudience = StadiumState.BaseAudience }, ReturnEndCallback = null };
        return s with { Base = StadiumState.BaseAudience,
            Games = after.TimeoutCallback == null ? s.Games.Remove(game) : s.Games.Replace(game, after) };
    }
    // onClock: both levels fall by 2, floored at 0. No draw, no booking.
    public static StadiumState Decay(StadiumState s, string handler, Clock clock)
    {
        if (s.DecayCallback?.HandlerId != handler) throw new EconomyConsumerUnavailableException(handler);
        return s with { Popularity = Math.Max(0, s.Popularity - 2), Strength = Math.Max(0, s.Strength - 2),
            DecayCallback = EconomyScheduler.Requeued(s.DecayCallback, clock) };
    }
    // onNewYear: the season record resets and the next reset is 365 days later.
    public static StadiumState NewYear(StadiumState s, string handler, Clock clock)
    {
        if (s.NewYearCallback?.HandlerId != handler) throw new EconomyConsumerUnavailableException(handler);
        return s with { Matches = 0, Wins = 0, Draws = 0, NewYearCallback = EconomyScheduler.Schedule(clock, handler, NewYearInterval) };
    }
    // reinforce / doPR: +10 capped at 100, and the cost is spent regardless.
    public static (StadiumState State, ImmutableArray<AccountCall> Receipts) Reinforce(StadiumState s) =>
        (s with { Strength = Math.Min(StadiumState.MaximumLevel, s.Strength + 10) }, EconomyReceipts.StadiumUpkeep());
    public static (StadiumState State, ImmutableArray<AccountCall> Receipts) Publicize(StadiumState s) =>
        (s with { Popularity = Math.Min(StadiumState.MaximumLevel, s.Popularity + 10) }, EconomyReceipts.StadiumUpkeep());

    // StadiumPropertyDialog.onOK assigns both text boxes at once, with no cost,
    // booking or draw. P8-19 (ECON-D029 "existing name limits apply"): each name is
    // trimmed as station and train names are; an empty name is stored as null, the
    // unnamed state the localized contribution name stands in for; more than
    // MaximumName characters or a control character is refused, never cut.
    public static string? StadiumName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var trimmed = name.Trim();
        if (trimmed.Length > StadiumState.MaximumName || trimmed.Any(char.IsControl)) throw new ArgumentException("invalidInput");
        return trimmed.Length == 0 ? null : trimmed;
    }
    public static StadiumState Rename(StadiumState s, string stadiumName, string teamName) =>
        s with { StadiumName = StadiumName(stadiumName), TeamName = StadiumName(teamName) };
}

// ---- Subsidiary market selection (SubsidiaryCompany.clockHandler) ----
public static class SubsidiaryMarketSchedule
{
    public const int MarketRatio = 10;
    // After the price update and before the time-length reschedule: an unowned
    // listed company leaves the buy list; an unowned unlisted one is listed when
    // Next(10) == 0 on the `subsidiaries` stream (ECON-D009). Owned companies
    // draw nothing. P8-09: every city world has the source market (ExAV creates
    // SubsidiaryMarket.BUY/SELL on first use in World.otherObjects), so a world
    // without economy state is the empty economy and gains it with its first
    // listing. P7 continuation traces are rebased by these draws.
    internal static EconomyGraph? Reprice(MixedWorld world, CityStructure owner, RandomStreams random, GameTime now)
    {
        var economy = world.Economy?.State ?? EconomyState.Empty;
        var market = economy.Subsidiaries;
        var half = world.City!.Profile.Structure(owner.Definition).Kind == CityStructureKind.Half;
        if (half ? market.OwnedHalves.Contains(owner.Id) : owner.Owned) return null;
        var listing = market.Listed.FirstOrDefault(l => l.StructureId == owner.Id);
        ImmutableArray<SubsidiaryListing> listed;
        if (listing != null) listed = market.Listed.Remove(listing);
        else if (random["subsidiaries"].Next(MarketRatio) == 0)
            listed = market.Listed.Add(new(owner.Id, now.AbsoluteMinute)).OrderBy(l => l.ListedMinute).ThenBy(l => l.StructureId).ToImmutableArray();
        else return null;
        return new(economy with { Subsidiaries = market with { Listed = listed } });
    }
}
