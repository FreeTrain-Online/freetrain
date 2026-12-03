using System.Collections.Immutable;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    private MixedSessionState WidePlatformState(WidePlatformQuery query)
    {
        if (query.Position == null || query.ExpectedWorldEpoch < 0 || query.ExpectedGeometryRevision < 0 || query.ExpectedMinute < 0 ||
            query.Direction is not (0 or 2 or 4 or 6) || query.Length is < 1 or > WidePlatformConstruction.MaximumLength ||
            query.Action is not ("place" or "remove" or "addLane" or "removeLane") || query.PlatformId < 0 || query.ExpectedPlatformRevision < 0 ||
            query.Action == "place" && (query.PlatformId != 0 || query.ExpectedPlatformRevision != 0) ||
            query.Action != "place" && (query.PlatformId == 0)) throw new ArgumentException("invalidInput");
        var state = RailwayState(query.ExpectedWorldEpoch,query.ExpectedGeometryRevision,query.ExpectedContentVersion);
        ValidateQuoteMinute(query.ExpectedMinute);
        if (query.Action is "addLane" or "removeLane" && state.World.Stations?.Platforms.SingleOrDefault(p=>p.Id == query.PlatformId) is {} platform &&
            (platform.Direction.Index != query.Direction || platform.Length != query.Length)) throw new ArgumentException("invalidInput");
        return state;
    }
    private static PlatformConstructionPlan PlanWidePlatform(MixedSessionState state, WidePlatformQuery query) =>
        query.Action is "addLane" or "removeLane"
        ? WidePlatformConstruction.PreviewLane(state.World,new(query.Position.X,query.Position.Y,query.Position.Z),
            query.PlatformId,query.ExpectedPlatformRevision,query.SecondLane ? 1 : 0,query.Action == "removeLane")
        : WidePlatformConstruction.Preview(state.World,new(query.Position.X,query.Position.Y,query.Position.Z),
            new(query.Direction),query.Length,query.SecondLane,
            query.Action == "remove",query.PlatformId,query.ExpectedPlatformRevision);

    public WidePlatformPreviewRead PreviewWidePlatform(WidePlatformQuery query)
    {
        lock (gate)
        {
            return BuildQuote<WidePlatformQuery, WidePlatformPreviewRead>(query, () =>
            {
                var state = WidePlatformState(query);
                var plan = PlanWidePlatform(state,query);
                var reason = plan.Reason;
                if (reason == null)
                {
                    try { MixedWire.ValidateTransition(state,WidePlatformConstruction.Commit(state,plan)); }
                    catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException)
                    { reason = ex is MoneyLimitException ? Rejections.MoneyLimit : plan.Booking.Charges.Length > NormalRailwayConstruction.MaximumAccountTransactions
                        ? "accountCapacityLimit" : "constructionOverflow"; }
                }
                static PositionRead P(Location p) => new(p.X,p.Y,p.Z);
                return new(query,reason == null,reason,reason == null ? plan.Booking.Total : 0,
                    plan.Positions.Select(P).ToArray());
            }, query.ExpectedMinute);
        }
    }
    private string? CommitWidePlatform(EditWidePlatformCommand command)
    {
        try
        {
            using var review = ReviewQuote(command.Query, () => PreviewWidePlatform(command.Query));
            var before = WidePlatformState(command.Query);
            var plan = PlanWidePlatform(before,command.Query);
            if (!plan.Legal) return plan.Reason == "staleRevision" ? "staleRevision" : "invalidPlacement";
            if (plan.Booking.Total != command.ExpectedCost) return "staleRevision";
            var after = WidePlatformConstruction.Commit(before,plan);
            MixedWire.ValidateTransition(before,after);
            mixedState = after;
            terrainState = null;
            ConsumeQuote(command.Query); return null;
        }
        catch (InvalidOperationException ex) when (ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return ex.Message; }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException)
        { return Rejections.Code(ex,"invalidPlacement"); }
    }
}
