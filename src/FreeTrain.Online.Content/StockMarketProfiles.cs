using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

// P8-14: binds the prepared stock market (P8-13) to the simulation's content
// model, in load order. A one-element target list stays a list; the rules treat
// a lone element exactly as the source's collapsed target.
public static class StockMarketProfiles
{
    public static StockMarketProfile Build(PreparedStockMarket market)
    {
        ArgumentNullException.ThrowIfNull(market);
        return new(market.Settings.EventSpans,
            market.BusinessTypes.Select(b => new StockBusinessDefinition(b.Id, b.AccountFixed, b.MarketScale, b.Cycle, b.Amplitude,
                b.ExDependency, b.Progressivity, b.WeightBrand, b.WeightMarketing, b.WeightQuality)),
            market.Companies.Select(c => new StockCompanyDefinition(c.Id, c.Type, c.Capital, c.Sales, c.Brand, c.Marketing, c.Quality,
                c.Rationality, c.Development, c.StockTotal, c.StockShare)),
            market.Events.Select(e => new StockEventDefinition(e.Id, e.Frequency, Actions(e.Actions, $"event/{e.Id}/actions"),
                e.FollowEvents is { } follow ? Actions(follow, $"event/{e.Id}/followEvents") : null)));
    }

    // P8-16 (ECON-D039): an action with a description carries its news key, the
    // P8-13 overlay key without "/description" (check-stock-market-content.py's
    // `descriptions`): actions/{k}, and actions/{k}/branches/{b}/actions/{j} inside
    // a random action.
    private static ImmutableArray<StockAction> Actions(ImmutableArray<PreparedStockAction> actions, string prefix) =>
        [.. actions.Select((a, k) => Action(a, $"{prefix}/{k}"))];
    private static StockAction Action(PreparedStockAction action, string key) => action switch
    {
        PreparedSingleAction a => new StockTargetedAction([.. a.Targets.Select(Target)], [.. a.Effects.Select(Effect)],
            string.IsNullOrEmpty(a.Description) ? null : key),
        PreparedRandomAction r => new StockRandomAction([.. r.Branches.Select((b, i) =>
            new StockBranch<StockAction>(b.Weight, Actions(b.Items, $"{key}/branches/{i}/actions")))]),
        _ => throw new ArgumentException("Invalid prepared stock action."),
    };
    private static StockTarget Target(PreparedStockTarget target) => target switch
    {
        PreparedSingleTarget s => new StockFixedTarget(Type(s.Kind), s.Kind == StockTargetKind.Economy ? null : s.Rid),
        PreparedRandomTarget { ForEach: { } each } => new StockRandomTarget(Type(each), []),
        PreparedRandomTarget r => new StockRandomTarget(null, Branches(r.Branches, Target)),
        _ => throw new ArgumentException("Invalid prepared stock target."),
    };
    private static StockEffect Effect(PreparedStockEffect effect) => effect switch
    {
        PreparedSingleEffect s => new StockFieldEffect(Field(s.Field), s.ByRatio, s.Value, s.Dispersion, s.Days ?? 0),
        PreparedRandomEffect r => new StockRandomEffect(Branches(r.Branches, Effect)),
        _ => throw new ArgumentException("Invalid prepared stock effect."),
    };
    private static ImmutableArray<StockBranch<TOut>> Branches<TIn, TOut>(ImmutableArray<PreparedBranch<TIn>> branches, Func<TIn, TOut> map) =>
        [.. branches.Select(b => new StockBranch<TOut>(b.Weight, [.. b.Items.Select(map)]))];
    private static StockTargetType Type(StockTargetKind kind) => kind switch
    {
        StockTargetKind.Economy => StockTargetType.Economy,
        StockTargetKind.Business => StockTargetType.Business,
        StockTargetKind.Company => StockTargetType.Company,
        _ => throw new ArgumentException("Invalid prepared stock target kind."),
    };
    private static StockField Field(StockEffectField field) => field switch
    {
        StockEffectField.Trend => StockField.Trend,
        StockEffectField.MarketScale => StockField.MarketScale,
        StockEffectField.Capital => StockField.Capital,
        StockEffectField.Sales => StockField.Sales,
        StockEffectField.Brand => StockField.Brand,
        StockEffectField.Marketing => StockField.Marketing,
        StockEffectField.Quality => StockField.Quality,
        StockEffectField.Rationality => StockField.Rationality,
        StockEffectField.Development => StockField.Development,
        StockEffectField.StockTotal => StockField.StockTotal,
        StockEffectField.StockShare => StockField.StockShare,
        _ => throw new ArgumentException("Invalid prepared stock effect field."),
    };
}
