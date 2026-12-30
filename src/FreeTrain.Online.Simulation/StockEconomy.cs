// Stock market economy from ExAV 883cf7d/trunk:
// plugins/jp.co.tripod.chiname.financial.stockmarket/{Economy,Trend,BusinessType,Company,StockData,
// StockPrice,EventManager,EconomicalEvent,StockMarketConfig,StockCompanyModule}.cs.
// Original authors, LGPL-2.1-or-later.
// P8-14 owns trends, business types and companies, the 01:00 major and 04:00 minor
// six-hourly updates, new-day candles, month-start company accounting and the event
// manager. Trading is P8-15; panels and news are P8-16.
using System.Collections.Frozen;
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

// ---- Content (the P8-13 bundled stock market, mapped by FreeTrain.Online.Content) ----
public sealed record StockBusinessDefinition(string Id, double AccountFixed, long MarketScale, int Cycle, int Amplitude,
    int ExDependency, int Progressivity, int WeightBrand, int WeightMarketing, int WeightQuality)
{
    // BusinessType: weightTotal = brand + marketing + quality, 1 when zero (Int32).
    public int WeightTotal { get { var total = checked(WeightBrand + WeightMarketing + WeightQuality); return total == 0 ? 1 : total; } }
}
// Company and StockData constructor inputs; the declared share is clamped to the total.
public sealed record StockCompanyDefinition(string Id, string Type, long Capital, long Sales, int Brand, int Marketing,
    int Quality, int Rationality, int Development, int Total, int Share);

public enum StockTargetType { Economy, Business, Company }
public enum StockField { Trend, MarketScale, Capital, Sales, Brand, Marketing, Quality, Rationality, Development, StockTotal, StockShare }
public sealed record StockBranch<T>(int Weight, ImmutableArray<T> Items);
public abstract record StockTarget;
// SingleTarget. Rid is null for the economy.
public sealed record StockFixedTarget(StockTargetType Type, string? Rid) : StockTarget;
// RandomTarget: a ForEachTable (ForEach) or a weighted BranchedTable.
public sealed record StockRandomTarget(StockTargetType? ForEach, ImmutableArray<StockBranch<StockTarget>> Branches) : StockTarget;
public abstract record StockEffect;
// SingleEffect. Days is only read for trend effects.
public sealed record StockFieldEffect(StockField Field, bool ByRatio, double Value, double Dispersion, int Days) : StockEffect;
public sealed record StockRandomEffect(ImmutableArray<StockBranch<StockEffect>> Branches) : StockEffect;
public abstract record StockAction;
// SingleAction: its targets and effects. News is the key of its description
// (the names.json key without "/description"), null without one; ExAV writes
// the composed message to Debug output only, the port records it as market news
// (ECON-D039).
public sealed record StockTargetedAction(ImmutableArray<StockTarget> Targets, ImmutableArray<StockEffect> Effects, string? News = null) : StockAction;
public sealed record StockRandomAction(ImmutableArray<StockBranch<StockAction>> Branches) : StockAction;
// EconomicalEvent. FollowEvents is null without a <follow_events> element.
public sealed record StockEventDefinition(string Id, int Frequency, ImmutableArray<StockAction> Actions,
    ImmutableArray<StockAction>? FollowEvents);

// The world's stock market content, bound by its required packs (P8-13). Every
// index and enumeration uses declaration order (ECON-D020).
public sealed class StockMarketProfile
{
    public const int Slots = StockMarketState.EventFrequencies;
    public ImmutableArray<int> EventSpans { get; }
    public ImmutableArray<StockBusinessDefinition> Businesses { get; }
    public ImmutableArray<StockCompanyDefinition> Companies { get; }
    public ImmutableArray<StockEventDefinition> Events { get; }
    // EventManager.array[frequency], in load order.
    public ImmutableArray<ImmutableArray<StockEventDefinition>> EventsByFrequency { get; }
    private readonly FrozenDictionary<string, int> businessIndex, companyIndex;

    public StockMarketProfile(IEnumerable<int> eventSpans, IEnumerable<StockBusinessDefinition> businesses,
        IEnumerable<StockCompanyDefinition> companies, IEnumerable<StockEventDefinition> events)
    {
        EventSpans = [.. eventSpans]; Businesses = [.. businesses]; Companies = [.. companies]; Events = [.. events];
        if (EventSpans.Length != Slots || EventSpans.Any(s => s < 0 || s == int.MaxValue) ||
            Businesses.IsEmpty || Businesses.Length > 256 || Companies.Length > 1024 || Events.Length > 4096 ||
            Businesses.Any(b => b is null) || Companies.Any(c => c is null) || Events.Any(e => e is null))
            throw new ArgumentException("Invalid stock market profile.");
        businessIndex = Index(Businesses.Select(b => b.Id), "business");
        companyIndex = Index(Companies.Select(c => c.Id), "company");
        foreach (var b in Businesses)
            // BusinessType's trend: Trend.randomGenerate(amp*RANGE/2, amp*RANGE/2, cycle/2).
            if (b.Amplitude < 0 || (long)b.Amplitude * StockMarketTrend.Range > int.MaxValue || !StockEconomy.TrendStepsValid(b.Cycle / 2) ||
                !double.IsFinite(b.AccountFixed) || b.MarketScale < 0 || b.WeightTotal < 0)
                throw new ArgumentException("Invalid stock business type.");
        foreach (var c in Companies)
            if (!businessIndex.ContainsKey(c.Type) || c.Total < 1 || c.Share < 0 || c.Sales < 0 || (long)c.Total * 100 > int.MaxValue)
                throw new ArgumentException("Invalid listed company.");
        Index(Events.Select(e => e.Id), "event");
        foreach (var e in Events)
        {
            if (e.Frequency is < 0 or >= Slots || e.Actions.IsDefault || e.FollowEvents is { IsDefault: true })
                throw new ArgumentException("Invalid stock event.");
            foreach (var a in e.Actions.Concat(e.FollowEvents ?? [])) Validate(a);
        }
        EventsByFrequency = [.. Enumerable.Range(0, Slots).Select(f => Events.Where(e => e.Frequency == f).ToImmutableArray())];
    }
    public int BusinessIndex(string id) => businessIndex.TryGetValue(id, out var i) ? i : throw new ArgumentException("Unknown business type.");
    public bool HasEvent(string id) => Events.Any(e => e.Id == id);
    public int CompanyIndex(string id) => companyIndex.TryGetValue(id, out var i) ? i : throw new ArgumentException("Unknown listed company.");

    private static FrozenDictionary<string, int> Index(IEnumerable<string> ids, string what)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in ids)
            if (string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(char.IsControl) || !result.TryAdd(id, result.Count))
                throw new ArgumentException("Invalid " + what + " identity.");
        return result.ToFrozenDictionary(StringComparer.Ordinal);
    }
    private void Validate(StockAction action)
    {
        switch (action)
        {
            case StockTargetedAction a:
                if (a.Targets.IsDefault || a.Effects.IsDefault || a.News is { Length: 0 or > StockNewsLine.MaximumKey }) throw new ArgumentException("Invalid stock action.");
                // ArrayedTarget casts each element to SingleTarget, so only a lone
                // random target may stand in an action's target list.
                if (a.Targets.Length > 1 && a.Targets.Any(t => t is not StockFixedTarget)) throw new ArgumentException("Invalid stock target array.");
                var types = a.Targets.SelectMany(Types).ToHashSet();
                foreach (var effect in a.Effects) Validate(effect, types);
                break;
            case StockRandomAction r: foreach (var b in Branches(r.Branches)) foreach (var x in b.Items) Validate(x); break;
            default: throw new ArgumentException("Invalid stock action.");
        }
    }
    private void Validate(StockEffect effect, IReadOnlySet<StockTargetType> types)
    {
        switch (effect)
        {
            case StockFieldEffect f:
                if (!Enum.IsDefined(f.Field) || !double.IsFinite(f.Value) || !double.IsFinite(f.Dispersion) ||
                    f.Field == StockField.Trend && !StockEconomy.TrendStepsValid(f.Days) || types.Any(t => !Applies(f.Field, t)))
                    throw new ArgumentException("Invalid stock effect.");
                break;
            case StockRandomEffect r: foreach (var b in Branches(r.Branches)) foreach (var x in b.Items) Validate(x, types); break;
            default: throw new ArgumentException("Invalid stock effect.");
        }
    }
    private IEnumerable<StockTargetType> Types(StockTarget target)
    {
        switch (target)
        {
            case StockFixedTarget { Type: StockTargetType.Economy, Rid: null }: return [StockTargetType.Economy];
            case StockFixedTarget { Type: StockTargetType.Business } f when f.Rid != null && businessIndex.ContainsKey(f.Rid): return [f.Type];
            case StockFixedTarget { Type: StockTargetType.Company } f when f.Rid != null && companyIndex.ContainsKey(f.Rid): return [f.Type];
            case StockRandomTarget { ForEach: StockTargetType.Business or StockTargetType.Company } r when r.Branches.IsDefaultOrEmpty: return [r.ForEach!.Value];
            case StockRandomTarget { ForEach: null } r:
                var branches = Branches(r.Branches);
                if (branches.Any(b => b.Items.Length > 1 && b.Items.Any(t => t is not StockFixedTarget))) throw new ArgumentException("Invalid stock target array.");
                return branches.SelectMany(b => b.Items).SelectMany(Types).ToArray();
            default: throw new ArgumentException("Invalid stock target.");
        }
    }
    private static ImmutableArray<StockBranch<T>> Branches<T>(ImmutableArray<StockBranch<T>> branches)
    {
        if (branches.IsDefaultOrEmpty || branches.Any(b => b is null || b.Weight < 1 || b.Items.IsDefault) || branches.Sum(b => (long)b.Weight) > int.MaxValue)
            throw new ArgumentException("Invalid stock random table.");
        return branches;
    }
    // SingleTarget's getters: the economy only has a trend; marketscale is a business
    // field; the rest are company fields.
    public static bool Applies(StockField field, StockTargetType type) => type switch
    {
        StockTargetType.Economy => field == StockField.Trend,
        StockTargetType.Business => field is StockField.Trend or StockField.MarketScale,
        _ => field != StockField.MarketScale,
    };
}

// ---- Draws (ECON-D020) ----
// The three saved streams replace Economy._random, SingleEffect.rand and
// RandomTable.rand. Each takes an exclusive bound, so a controlled sequence can
// stand in for a stream in fixtures.
public sealed class StockDraws(Func<int, int> economy, Func<int, int> effects, Func<int, int> tables)
{
    public const string EconomyStream = "stock-economy", EffectsStream = "stock-effects", TablesStream = "stock-tables";
    public static StockDraws From(RandomStreams random)
    {
        ArgumentNullException.ThrowIfNull(random);
        GameRandom e = random[EconomyStream], f = random[EffectsStream], t = random[TablesStream];
        return new(e.Next, f.Next, t.Next);
    }
    public int Economy(int bound) => Draw(economy, bound);
    public int Effects(int bound) => Draw(effects, bound);
    public int Tables(int bound) => Draw(tables, bound);
    // RandomEx.Next2D: Next(h+1) - Next(h+1), left sample first.
    public int Economy2D(int halfRange) { var bound = checked(halfRange + 1); var left = Economy(bound); return left - Economy(bound); }
    public int Effects2D(int halfRange) { var bound = checked(halfRange + 1); var left = Effects(bound); return left - Effects(bound); }
    private static int Draw(Func<int, int> next, int bound)
    {
        if (bound < 0) throw new ArgumentOutOfRangeException(nameof(bound));
        var value = next(bound);
        // Next(0) consumes a sample and returns 0.
        if (bound == 0 ? value != 0 : value < 0 || value >= bound) throw new InvalidOperationException("Stock draw outside its bound.");
        return value;
    }
}

// ---- Rules (Economy, Trend, BusinessType, Company, StockData, StockPrice, EventManager, EconomicalEvent) ----
public static class StockEconomy
{
    public const int Unit = 100;                  // StockCompanyModule.numUNIT (shares per trading unit)
    public const int UpdateTimesInADay = 6;       // 24/6 + 12/6; eight updates actually run (P8-02).
    private const int Coefficient = 10;           // Trend.COEFF
    public const int CompanyTrendDays = 5, AccountingGapDays = 15;
    // Economy constructor: Trend.randomGenerate(500, 500, 90).
    public const int EconomyHalfRange = 500, EconomyTrendDays = 90;

    // Trend.calcStepCount in Int32: (days*6)^2/10 must neither overflow nor be zero
    // (ECON-D022: zero steps divide by zero; content is rejected at import).
    public static bool TrendStepsValid(int days)
    {
        var first = Math.Abs((long)days * UpdateTimesInADay);
        return first <= 46_340 && first * first / Coefficient > 0;
    }
    private static int Steps(int days)
    {
        if (!TrendStepsValid(days)) throw new ArgumentException("Invalid trend days.");
        var steps = days * UpdateTimesInADay;
        return steps * steps / Coefficient;
    }

    // ---- Creation (StockCompanyModule.onNewWorld, Economy.onNewWorld, Economy.runEconomy) ----
    // The market as created at `now`, without its callbacks. Draw order (ECON-D020):
    // the economy trend, eight event dates, then each business type's trend;
    // companies draw nothing. ECON-D037: the event dates are seeded from the
    // elapsed day + 1, which is the source's day-of-month at world creation.
    public static StockMarketState Open(StockMarketProfile profile, GameTime now, StockDraws draws)
    {
        ArgumentNullException.ThrowIfNull(profile); ArgumentNullException.ThrowIfNull(draws);
        var economy = RandomTrend(draws, EconomyHalfRange, EconomyHalfRange, EconomyTrendDays);
        var next = SeedEvents(profile, now, draws).ToArray();
        var market = new Market(profile, economy, next,
            [.. profile.Businesses.Select(b =>
            {
                var half = b.Amplitude * StockMarketTrend.Range / 2;
                return new Business(b, b.MarketScale, RandomTrend(draws, half, half, b.Cycle / 2));
            })], [], []);
        foreach (var d in profile.Companies)
        {
            // new Company(node): StockData(total, share) with its 10,000 initial and
            // proper prices and zero candles, updateStockPrice(), trend.setParams(0, 5).
            // The candles open at the opening price after runEconomy (ECON-D040).
            var c = new Company(d, market.Businesses[profile.BusinessIndex(d.Type)]);
            market.Companies.Add(c);
            market.UpdatePrice(c);
            c.Trend.SetParams(0, CompanyTrendDays);
        }
        market.UpdateAccounts();  // runEconomy
        foreach (var c in market.Companies) c.OpenLog();
        return market.Capture(null, null);
    }
    // Economy.setClockHandlers registers the major update, then the minor one.
    public static StockMarketState Create(StockMarketProfile profile, Clock clock, StockDraws draws)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var opened = Open(profile, clock.Time, draws);
        var (major, minor) = StockMarketSchedule.Register(clock);
        return opened with { MajorCallback = major, MinorCallback = minor };
    }

    // ---- Six-hourly updates (Economy.onMajorUpdate / onMinorUpdate) ----
    // Major at 01:00: new-day candles, events and, on day 1, the monthly company
    // accounts. Every update then progresses the economy, business and company
    // trends and reprices. The UI refresh gate has no state.
    public static StockMarketState Update(StockMarketState state, StockMarketProfile profile, GameTime now, bool major, StockDraws draws)
    {
        ArgumentNullException.ThrowIfNull(state); ArgumentNullException.ThrowIfNull(profile); ArgumentNullException.ThrowIfNull(draws);
        var market = Market.Restore(state, profile);
        var roles = StockMarketSchedule.Roles(now, major);
        if (roles.NewDay)
        {
            foreach (var c in market.Companies) c.NewDay(now.DayOfMonth);
            market.FireEvents(now, draws);
            if (roles.MonthlyAccounts) market.UpdateAccounts();
        }
        market.Progress();
        return market.Capture(state.MajorCallback, state.MinorCallback);
    }
    // The scheduled consumer: one validated successor per callback.
    internal static StockMarketState Dispatch(StockMarketState state, StockMarketProfile profile, string handler, Clock clock, RandomStreams random)
    {
        var major = handler == EconomyHandlers.StockMajor;
        var callback = major ? state.MajorCallback : state.MinorCallback;
        if (callback?.HandlerId != handler || callback.DueMinute != clock.Time.AbsoluteMinute)
            throw new EconomyConsumerUnavailableException(handler);
        var updated = Update(state, profile, clock.Time, major, StockDraws.From(random));
        var requeued = EconomyScheduler.Requeued(callback, clock);
        return major ? updated with { MajorCallback = requeued } : updated with { MinorCallback = requeued };
    }

    // EventManager.onNewWorld: nextX_Day[i] = day + Next(span[i]) for all eight
    // slots (Next(0) still consumes a sample), with day as in Open (ECON-D037).
    // A clock before the 08:00 game start (synthetic worlds only; the source
    // clock never runs before it) seeds from day 1 as a world started at 08:00,
    // so stored dates stay non-negative.
    public static ImmutableArray<long> SeedEvents(StockMarketProfile profile, GameTime now, StockDraws draws)
    {
        ArgumentNullException.ThrowIfNull(profile); ArgumentNullException.ThrowIfNull(draws);
        var seed = checked(Math.Max(0, now.ElapsedMinutes / GameTime.Day) + 1);
        return [.. profile.EventSpans.Select(span => checked(seed + draws.Economy(span)))];
    }
    // EventManager.update alone (the 01:00 major update runs it after the candles).
    public static StockMarketState FireEvents(StockMarketState state, StockMarketProfile profile, GameTime now, StockDraws draws)
    {
        var market = Market.Restore(state, profile);
        market.FireEvents(now, draws);
        return market.Capture(state.MajorCallback, state.MinorCallback);
    }
    // Economy.updateComAccounts alone (the month-start step of the major update).
    public static StockMarketState UpdateAccounts(StockMarketState state, StockMarketProfile profile)
    {
        var market = Market.Restore(state, profile);
        market.UpdateAccounts();
        return market.Capture(state.MajorCallback, state.MinorCallback);
    }

    // ---- Trend and candle primitives (also the P8-15 trade price path) ----
    public static StockMarketTrend NewTrend(StockDraws draws, int currentHalf, int reasonableHalf, int days) =>
        RandomTrend(draws, currentHalf, reasonableHalf, days).Capture();
    public static StockMarketTrend Progress(StockMarketTrend trend) { var t = TrendWork.From(trend); t.Progress(); return t.Capture(); }
    public static StockMarketTrend SetGap(StockMarketTrend trend, int gap, int days) { var t = TrendWork.From(trend); t.SetGap(gap, days); return t.Capture(); }
    public static long ApplyLevel(long value, int level, double? intense = null)
    {
        var t = new TrendWork { Current = level };
        return intense is { } i ? t.Apply(value, i) : t.Apply(value);
    }
    // StockData.currentPriceU's setter: the unit price, merged per share into today.
    public static StockMarketCompany Priced(StockMarketCompany company, int priceU)
    {
        ArgumentNullException.ThrowIfNull(company);
        var today = new Candle(company.Today);
        today.Merge(priceU / Unit);
        return company with { Price = priceU, Today = today.Capture() };
    }
    // StockData.onNewDay.
    public static StockMarketCompany NewDay(StockMarketCompany company, int dayOfMonth)
    {
        ArgumentNullException.ThrowIfNull(company);
        var start = company.Today.End;
        var daily = new Candle(company.Daily[0]); daily.Merge(new Candle(company.Today));
        var monthly = new Candle(company.Monthly[0]); monthly.Merge(new Candle(company.Today));
        var fresh = new StockMarketCandle(start, start, start, start);
        return company with
        {
            Today = fresh,
            Daily = company.Daily.SetItem(0, daily.Capture()).RemoveAt(company.Daily.Length - 1).Insert(0, fresh),
            Monthly = dayOfMonth == 1 ? company.Monthly.SetItem(0, monthly.Capture()).RemoveAt(company.Monthly.Length - 1).Insert(0, fresh)
                : company.Monthly.SetItem(0, monthly.Capture()),
        };
    }

    // ---- Event application (EconomicalEvent) for one effect on one target ----
    public static StockMarketState Apply(StockMarketState state, StockMarketProfile profile, StockFieldEffect effect,
        StockFixedTarget target, double value)
    {
        var market = Market.Restore(state, profile);
        market.ApplyValue(effect, target, value);
        return market.Capture(state.MajorCallback, state.MinorCallback);
    }
    // Executes one event (action list, then follow events) with its draws, as
    // EventManager.update does after choosing it.
    public static StockMarketState Execute(StockMarketState state, StockMarketProfile profile, StockEventDefinition e, StockDraws draws) =>
        Compose(state, profile, e, draws).State;
    // ECON-D039: the same execution with the news lines its message composes.
    public static (StockMarketState State, ImmutableArray<StockNewsLine> Lines) Compose(StockMarketState state, StockMarketProfile profile,
        StockEventDefinition e, StockDraws draws)
    {
        var market = Market.Restore(state, profile);
        var lines = market.Execute(e, draws);
        return (market.Capture(state.MajorCallback, state.MinorCallback), lines);
    }

    // ---- Trend (Trend.cs) ----
    private static TrendWork RandomTrend(StockDraws draws, int currentHalf, int reasonableHalf, int days)
    {
        // Trend.randomGenerate: arguments evaluate left to right, then the
        // constructor draws the velocity from the unclamped distance.
        var current = draws.Economy2D(currentHalf);
        var reasonable = draws.Economy2D(reasonableHalf);
        var t = new TrendWork { Current = current };
        t.SetParams(reasonable, days);
        t.Velocity = draws.Economy2D(Math.Abs(checked(reasonable - current)) / t.Steps);
        return t;
    }

    internal sealed class TrendWork
    {
        public int Current, Turning, Target, Steps;
        public double Velocity;
        public static TrendWork From(StockMarketTrend t) => new() { Current = t.Current, Turning = t.Turning, Target = t.Target, Velocity = t.Velocity, Steps = t.Steps };
        public StockMarketTrend Capture() => new(Current, Turning, Target, Velocity, Steps);
        // reasonableLevel's setter: the target, then the turning level.
        public void SetTarget(int value) { Target = value; SetTurning(); }
        public void SetTurning() => Turning = ToInt(Target * (1 - StockMarketTrend.Attenuation) + Current * StockMarketTrend.Attenuation);
        public void SetParams(int reasonable, int days) { SetTarget(Clamp(reasonable)); Steps = Steps(days); }
        // setGap assigns the target directly: the turning level is not re-aimed.
        public void SetGap(int gap, int days) { Target = 0; Current = Clamp(checked(Current - gap)); Steps = Steps(days); }
        public void Progress()
        {
            var gap = checked(Turning - Current);
            double acceleration = gap / Steps;   // Int32 division before widening.
            var before = Velocity;
            Velocity += acceleration;
            if (before * Velocity <= 0) SetTurning();
            Current = ToInt(Current + Velocity);
        }
        public long Apply(long value) => Level(value, Current);
        public long Apply(long value, double intense) => Level(value, ToInt(intense * Current));
        private static long Level(long value, int level) => ToLong(value * (1.0 + level / (StockMarketTrend.Range * 4.0)));
        private static int Clamp(int v) => Math.Clamp(v, -StockMarketTrend.SafeRange, StockMarketTrend.SafeRange);
    }

    // C# casts of finite doubles truncate. An out-of-range or non-finite value
    // rejects the minute instead of saturating (unreachable with bundled content).
    internal static int ToInt(double v) => checked((int)v);
    internal static long ToLong(double v) => checked((long)v);

    // ---- Working market (mutable within one callback, captured immutably) ----
    internal sealed class Candle
    {
        public int Start, High, Low, End;
        public Candle(int value) { Start = High = Low = End = value; }
        public Candle(StockMarketCandle c) { Start = c.Start; High = c.High; Low = c.Low; End = c.End; }
        public StockMarketCandle Capture() => new(Start, High, Low, End);
        // StockPrice.merge(int)
        public void Merge(int price) { End = price; if (High < price) High = price; if (Low > price) Low = price; }
        // StockPrice.merge(StockPrice)
        public void Merge(Candle other) { End = other.End; if (High < other.High) High = other.High; if (Low > other.Low) Low = other.Low; }
    }

    internal sealed class Business(StockBusinessDefinition definition, long scale, TrendWork trend)
    {
        public StockBusinessDefinition Definition { get; } = definition;
        public long Scale = scale;
        public TrendWork Trend { get; } = trend;
        // _mkt_supplied/_totalScore: recomputed before every use, never state.
        public long Supplied, TotalScore;
    }

    internal sealed class Company
    {
        public StockCompanyDefinition Definition { get; }
        public Business Type { get; }
        public long Capital, Sales, MoneySpent;
        public int Brand, Marketing, Quality, Rationality, Development, Total, InMarket, Owned, Price, Proper;
        public double Dividend, Score;   // Score is _scoreNormal: recomputed before use.
        public TrendWork Trend;
        public Candle Today;
        public List<Candle> Daily, Monthly;
        // Company(node) with StockData(total, share): field initializers give the
        // 10,000 current and proper unit prices and a dividend of 10, zero candles
        // and the default Trend().
        public Company(StockCompanyDefinition d, Business type)
        {
            Definition = d; Type = type; Capital = d.Capital; Sales = d.Sales;
            Brand = d.Brand; Marketing = d.Marketing; Quality = d.Quality; Rationality = d.Rationality; Development = d.Development;
            Total = d.Total; InMarket = d.Total - Math.Min(d.Share, d.Total);
            Price = Proper = 10_000; Dividend = 10;
            Trend = new TrendWork();
            Today = new(0);
            Daily = [.. Enumerable.Range(0, StockMarketCompany.LogLength).Select(_ => new Candle(0))];
            Monthly = [.. Enumerable.Range(0, StockMarketCompany.LogLength).Select(_ => new Candle(0))];
        }
        public Company(StockMarketCompany c, StockCompanyDefinition d, Business type)
        {
            Definition = d; Type = type; Capital = c.Capital; Sales = c.Sales; MoneySpent = c.MoneySpent;
            Brand = c.Brand; Marketing = c.Marketing; Quality = c.Quality; Rationality = c.Rationality; Development = c.Development;
            Total = c.Total; InMarket = c.InMarket; Owned = c.Owned; Price = c.Price; Proper = c.ProperPrice; Dividend = c.Dividend;
            Trend = TrendWork.From(c.Trend); Today = new(c.Today);
            Daily = [.. c.Daily.Select(x => new Candle(x))]; Monthly = [.. c.Monthly.Select(x => new Candle(x))];
        }
        public StockMarketCompany Capture() => new(Definition.Id, Capital, Sales, Brand, Marketing, Quality, Rationality, Development,
            Trend.Capture(), Total, InMarket, Owned, MoneySpent, Dividend, Price, Proper, Today.Capture(),
            [.. Daily.Select(c => c.Capture())], [.. Monthly.Select(c => c.Capture())]);
        // currentPriceU's setter merges the per-share price (Int32 division) into today.
        public void SetPrice(int value) { Price = value; Today.Merge(value / Unit); }
        // ECON-D040 (owner-directed correction, ECON-POLICY-001): ExAV creates today's
        // candle and every log slot as StockPrice(0), so the market's first day and first
        // month open at 0 and reach down to 0 (shown on the monthly chart for 31 months).
        // Here today and all 31 daily and monthly slots open at the opening price once
        // creation is complete (after runEconomy, not at the 10,000 initializer price):
        // the pre-market periods show it flat, and the first day's priceChange is
        // against it. Every later slot already opens at the previous close (NewDay).
        public void OpenLog()
        {
            var open = Price / Unit;
            Today = new(open);
            for (var i = 0; i < Daily.Count; i++) Daily[i] = new(open);
            for (var i = 0; i < Monthly.Count; i++) Monthly[i] = new(open);
        }
        // StockData.onNewDay: today's candle closes into daily[0] and monthly[0], a new
        // one opens at its end, and the rings shift (the monthly one on day 1).
        public void NewDay(int dayOfMonth)
        {
            var start = Today.End;
            Daily[0].Merge(Today); Monthly[0].Merge(Today);
            Today = new(start);
            Daily.RemoveAt(Daily.Count - 1); Daily.Insert(0, new(start));
            if (dayOfMonth == 1) { Monthly.RemoveAt(Monthly.Count - 1); Monthly.Insert(0, new(start)); }
        }
        // Company.calcScore: in [0, 1] for capacities 0..10.
        public double CalcScore()
        {
            var d = Type.Definition;
            long s = 0;
            checked
            {
                s += d.WeightBrand * Brand * Brand;
                s += d.WeightMarketing * Marketing * Marketing;
                s += d.WeightQuality * Quality * Quality;
            }
            return Score = (double)s / d.WeightTotal / 100;
        }
    }

    internal sealed class Market(StockMarketProfile profile, TrendWork economy, long[] nextEventDays, List<Business> businesses, List<Company> companies,
        List<StockNews> news)
    {
        public StockMarketProfile Profile { get; } = profile;
        public List<StockNews> News { get; } = news;
        public TrendWork Economy { get; } = economy;
        public long[] NextEventDays { get; } = nextEventDays;
        public List<Business> Businesses { get; } = businesses;
        public List<Company> Companies { get; } = companies;

        public static Market Restore(StockMarketState s, StockMarketProfile profile)
        {
            if (s.Businesses.Length != profile.Businesses.Length || s.Companies.Length != profile.Companies.Length ||
                !s.Businesses.Select(b => b.Id).SequenceEqual(profile.Businesses.Select(b => b.Id), StringComparer.Ordinal) ||
                !s.Companies.Select(c => c.Id).SequenceEqual(profile.Companies.Select(c => c.Id), StringComparer.Ordinal))
                throw new ArgumentException("Stock market does not match its content.");
            List<Business> businesses = [.. s.Businesses.Select((b, i) => new Business(profile.Businesses[i], b.MarketScale, TrendWork.From(b.Trend)))];
            List<Company> companies = [.. s.Companies.Select((c, i) =>
            {
                var d = profile.Companies[i];
                return new Company(c, d, businesses[profile.BusinessIndex(d.Type)]);
            })];
            return new(profile, TrendWork.From(s.BusinessTrend), [.. s.NextEventDays], businesses, companies, [.. s.News]);
        }
        public StockMarketState Capture(ScheduledAction? major, ScheduledAction? minor) =>
            new(Economy.Capture(), [.. NextEventDays], [.. Businesses.Select(b => new StockMarketBusiness(b.Definition.Id, b.Scale, b.Trend.Capture()))],
                [.. Companies.Select(c => c.Capture())], major, minor, [.. News]);

        // Company.updateStockPrice: the proper price through the company, business and
        // (by its dependency) economy trends. The Int64 to Int32 narrowing wraps as in
        // the source (unreachable with bundled prices).
        public void UpdatePrice(Company c)
        {
            long p = c.Proper;
            p = c.Trend.Apply(p);
            p = c.Type.Trend.Apply(p);
            p = Economy.Apply(p, c.Type.Definition.ExDependency / 10.0);
            c.SetPrice(unchecked((int)p));
        }
        // Economy.progressTrends: economy, every business, then each company with its price.
        public void Progress()
        {
            Economy.Progress();
            foreach (var b in Businesses) b.Trend.Progress();
            foreach (var c in Companies) { c.Trend.Progress(); UpdatePrice(c); }
        }
        // Economy.updateComAccounts: recalcSuppliers, then each company's accounting.
        public void UpdateAccounts()
        {
            foreach (var b in Businesses) { b.Supplied = 0; b.TotalScore = 0; }
            foreach (var c in Companies)
            {
                c.Type.Supplied = checked(c.Type.Supplied + c.Sales);
                c.Type.TotalScore = checked(c.Type.TotalScore + ToLong(c.Sales * c.CalcScore()));
            }
            foreach (var c in Companies) Account(c);
        }
        // Company.calcAccounting.
        private void Account(Company c)
        {
            var type = c.Type; var d = type.Definition;
            var previous = c.Price;
            // ECON-D024 (owner-directed correction, ECON-POLICY-001): ExAV divides by
            // type._totalScore without a zero check and throws; treat a zero total
            // score as zero sales/share.
            var zero = type.TotalScore == 0;
            long real;
            if (type.Scale > type.Supplied) real = ToLong(c.Sales * (c.Score + 3.5) / 4);
            else if (zero) real = 0;
            else
            {
                real = ToLong(c.Sales * (c.Score + 1.5) / 2);
                // After years of play market scale times sales can pass Int64 (a 2008 FreeTrain Ex world does);
                // ExAV's cast then yields Int64.MinValue. Divide first there; other results are ExAV's.
                var weighted = type.Scale * c.Score * real;
                real = weighted < long.MaxValue ? ToLong(weighted) / type.TotalScore : ToLong(weighted / type.TotalScore);
            }
            var fixedExpense = ToLong(c.Sales * d.AccountFixed);
            var benefit = checked((real - fixedExpense) * c.Rationality / 10);
            if (benefit > 0)
            {
                var rate = c.Development / 10.0;
                var invest = ToLong(benefit * rate);
                benefit -= invest;
                c.Dividend = (double)benefit / checked(100 * c.Total);
            }
            else c.Dividend = 0;
            // Future prospects from development and the type's progressivity.
            var scoreFuture = c.Score * c.Development / 10;
            var future = (scoreFuture * d.Progressivity + c.Score * (10 - d.Progressivity)) / 10;
            var share = zero ? 0.0 : future * c.Sales / type.TotalScore;
            var salesFuture = ToLong(type.Scale * share);
            c.Proper = unchecked((int)(salesFuture / checked(100 * c.Total)));
            UpdatePrice(c);
            c.Trend.SetGap(checked(c.Price - previous), AccountingGapDays);
        }

        // EventManager.update at the 01:00 major update: every due frequency with
        // events chooses one (stock-economy), executes it, draws its next date and
        // runs its follow events. Frequency 0 never fires; a frequency without
        // events keeps its date and draws nothing.
        public void FireEvents(GameTime now, StockDraws draws)
        {
            var day = now.ElapsedMinutes / GameTime.Day;
            var spans = Profile.EventSpans;
            for (var i = 1; i < StockMarketProfile.Slots; i++)
            {
                var events = Profile.EventsByFrequency[i];
                if (NextEventDays[i] > day || events.IsEmpty) continue;
                var e = events[draws.Economy(events.Length)];
                var lines = new List<StockNewsLine>();
                ExecuteActions(e.Actions, draws, lines);
                NextEventDays[i] = checked(NextEventDays[i] + spans[i] + draws.Economy2D(spans[i] / 2));
                if (e.FollowEvents is { } follow) ExecuteActions(follow, draws, lines);
                Report(now, e, lines);
            }
        }
        public ImmutableArray<StockNewsLine> Execute(StockEventDefinition e, StockDraws draws)
        {
            var lines = new List<StockNewsLine>();
            ExecuteActions(e.Actions, draws, lines);
            if (e.FollowEvents is { } follow) ExecuteActions(follow, draws, lines);
            return [.. lines];
        }
        // ECON-D039 (owner-approved news design): where EventManager.update writes
        // the fired event's message (and its follow event's) to Debug output, keep
        // it as the newest news entry. An event whose actions have no description
        // has an empty message and records nothing.
        private void Report(GameTime now, StockEventDefinition e, List<StockNewsLine> lines)
        {
            if (lines.Count == 0) return;
            var sequence = News.Count == 0 ? 1 : checked(News[^1].Sequence + 1);
            News.Add(new(sequence, now.AbsoluteMinute, e.Id, [.. lines.Take(StockNews.MaximumLines)]));
            if (News.Count > StockNews.Retained) News.RemoveRange(0, News.Count - StockNews.Retained);
        }
        private void ExecuteActions(ImmutableArray<StockAction> actions, StockDraws draws, List<StockNewsLine> lines)
        {
            foreach (var a in actions) Execute(a, draws, lines);
        }
        private void Execute(StockAction action, StockDraws draws, List<StockNewsLine> lines)
        {
            switch (action)
            {
                // SingleAction.execute: effect.apply(target), then the message is the
                // description with %target% replaced by the target's names.
                case StockTargetedAction a:
                {
                    var latest = new Dictionary<StockRandomTarget, ImmutableArray<StockTarget>>(ReferenceEqualityComparer.Instance);
                    foreach (var e in a.Effects) Apply(e, a.Targets, draws, latest);
                    if (a.News is { } key) lines.Add(new(key, Names(a.Targets, latest)));
                    break;
                }
                // RandomAction: the table chooses a branch, whose actions run in order.
                case StockRandomAction r: ExecuteActions(Select(r.Branches, draws), draws, lines); break;
                default: throw new ArgumentException("Invalid stock action.");
            }
        }
        // Target.getTargetNames after the effects: a single target names its object;
        // an array of 1, 2 or more names its first, "first と second" or "first など"
        // (ArrayedTarget); a random target names its latest selection. ExAV keeps
        // that selection on the shared definition object, so an action whose
        // effects never enumerate a random target would repeat an earlier firing's
        // names; here it names nothing (unreachable: every bundled action has an
        // effect).
        private static ImmutableArray<StockNewsName> Names(ImmutableArray<StockTarget> targets,
            Dictionary<StockRandomTarget, ImmutableArray<StockTarget>> latest) => targets.Length switch
        {
            0 => [],
            1 => Name(targets[0], latest),
            2 => [.. Name(targets[0], latest), new(StockNewsNameKind.And, null), .. Name(targets[1], latest)],
            _ => [.. Name(targets[0], latest), new(StockNewsNameKind.Others, null)],
        };
        private static ImmutableArray<StockNewsName> Name(StockTarget target, Dictionary<StockRandomTarget, ImmutableArray<StockTarget>> latest) => target switch
        {
            StockFixedTarget { Type: StockTargetType.Economy } => [new(StockNewsNameKind.Economy, null)],
            StockFixedTarget { Type: StockTargetType.Business } f => [new(StockNewsNameKind.Business, f.Rid)],
            StockFixedTarget f => [new(StockNewsNameKind.Company, f.Rid)],
            StockRandomTarget r => latest.TryGetValue(r, out var chosen) ? Names(chosen, latest) : [],
            _ => throw new ArgumentException("Invalid stock target."),
        };
        private void Apply(StockEffect effect, ImmutableArray<StockTarget> targets, StockDraws draws,
            Dictionary<StockRandomTarget, ImmutableArray<StockTarget>> latest)
        {
            switch (effect)
            {
                // SingleEffect.apply: the target enumerates (drawing a random target
                // again for every effect), then v = value + NextDouble2D(dispersion, 100).
                case StockFieldEffect f:
                {
                    var resolved = Enumerate(targets, draws, latest);
                    var v = f.Value;
                    v += draws.Effects2D(100) * f.Dispersion / 100;
                    foreach (var t in resolved) ApplyValue(f, t, v);
                    break;
                }
                // RandomEffect: the chosen branch's effects apply in order.
                case StockRandomEffect r: foreach (var e in Select(r.Branches, draws)) Apply(e, targets, draws, latest); break;
                default: throw new ArgumentException("Invalid stock effect.");
            }
        }
        // RandomTarget.getEnumerator records its selection as latestTarget.
        private List<StockFixedTarget> Enumerate(ImmutableArray<StockTarget> targets, StockDraws draws,
            Dictionary<StockRandomTarget, ImmutableArray<StockTarget>> latest)
        {
            var result = new List<StockFixedTarget>();
            foreach (var t in targets)
                switch (t)
                {
                    case StockFixedTarget f: result.Add(f); break;
                    // ForEachTable.select: Next(count) over companies or business types.
                    case StockRandomTarget { ForEach: StockTargetType.Company } r:
                    {
                        StockFixedTarget chosen = new(StockTargetType.Company, Companies[draws.Tables(Companies.Count)].Definition.Id);
                        result.Add(chosen); latest[r] = [chosen]; break;
                    }
                    case StockRandomTarget { ForEach: StockTargetType.Business } r:
                    {
                        StockFixedTarget chosen = new(StockTargetType.Business, Businesses[draws.Tables(Businesses.Count)].Definition.Id);
                        result.Add(chosen); latest[r] = [chosen]; break;
                    }
                    case StockRandomTarget r:
                    {
                        var items = Select(r.Branches, draws);
                        latest[r] = items;
                        result.AddRange(Enumerate(items, draws, latest)); break;
                    }
                    default: throw new ArgumentException("Invalid stock target.");
                }
            return result;
        }
        // BranchedTable.select: Next(weight_total), walking the branches in
        // declaration order instead of the source's hash order (ECON-D020).
        private static ImmutableArray<T> Select<T>(ImmutableArray<StockBranch<T>> branches, StockDraws draws)
        {
            var total = 0;
            foreach (var b in branches) total = checked(total + b.Weight);
            var t = draws.Tables(total);
            foreach (var b in branches)
            {
                if (t < b.Weight) return b.Items;
                t -= b.Weight;
            }
            throw new InvalidOperationException("Stock random table walk overflow.");
        }
        // SingleEffect.apptyVal for one target. Int32 and Int64 fields take
        // (int)(n*v) or (int)(n+v); a trend re-aims its reasonable level.
        public void ApplyValue(StockFieldEffect f, StockFixedTarget target, double v)
        {
            if (f.Field == StockField.Trend)
            {
                var t = target.Type switch
                {
                    StockTargetType.Economy => Economy,
                    StockTargetType.Business => Businesses[Profile.BusinessIndex(target.Rid!)].Trend,
                    _ => Companies[Profile.CompanyIndex(target.Rid!)].Trend,
                };
                var n = checked(t.Target + StockMarketTrend.Range);
                n = f.ByRatio ? ToInt(v * n) : ToInt(v + n);
                t.SetParams(checked(n - StockMarketTrend.Range), f.Days);
                return;
            }
            if (f.Field == StockField.MarketScale)
            {
                var b = Businesses[Profile.BusinessIndex(target.Rid!)];
                b.Scale = Long(b.Scale);
                return;
            }
            var c = Companies[Profile.CompanyIndex(target.Rid!)];
            switch (f.Field)
            {
                case StockField.Capital: c.Capital = Long(c.Capital); break;
                case StockField.Sales: c.Sales = Long(c.Sales); break;
                case StockField.Brand: c.Brand = Int(c.Brand); break;
                case StockField.Marketing: c.Marketing = Int(c.Marketing); break;
                case StockField.Quality: c.Quality = Int(c.Quality); break;
                case StockField.Rationality: c.Rationality = Int(c.Rationality); break;
                case StockField.Development: c.Development = Int(c.Development); break;
                // No bundled event changes share counts; the graph rejects counts that
                // break owned + in-market <= total (economy state record).
                case StockField.StockTotal: c.Total = Int(c.Total); break;
                case StockField.StockShare: c.InMarket = checked(c.Total - Int(c.Total - c.InMarket)); break;
                default: throw new ArgumentException("Invalid stock effect field.");
            }
            int Int(int n) => f.ByRatio ? ToInt(n * v) : ToInt(n + v);
            long Long(long n) => f.ByRatio ? ToLong(n * v) : ToLong(n + v);
        }
    }
}
