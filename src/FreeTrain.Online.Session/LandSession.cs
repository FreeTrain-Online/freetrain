using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    private MixedSessionState LandState(LandQuery q)
    {
        if(q.Anchor==null || q.End==null || q.ExpectedWorldEpoch<1 || q.ExpectedGeometryRevision<0 || q.ExpectedMinute<0 ||
            q.Action is not ("buy" or "sell" or "inspect" or "cover" or "removeCover" or "bulldoze" or "fence") ||
            (q.Action is "cover" or "fence" ? q.Definition==null : q.Definition!=null) ||
            (q.Action=="fence" ? q.FenceSide is <0 or >3 : q.FenceSide!=null)) throw new ArgumentException("invalidInput");
        var state=RailwayState(q.ExpectedWorldEpoch,q.ExpectedGeometryRevision,q.ExpectedContentVersion);
        ValidateQuoteMinute(q.ExpectedMinute);
        return CityHeat.Enable(state); // private candidate only; inspection never activates shared state
    }
    private static LandTradePlan PlanLand(MixedSessionState state,LandQuery q)
    {
        var before = new CityCandidate(state.Construction, state.Clock.Capture(), state.Random.Capture());
        var anchor = new Location(q.Anchor.X, q.Anchor.Y, q.Anchor.Z);
        var end = new Location(q.End.X, q.End.Y, q.End.Z);
        if (q.Action == "fence" && q.Definition is {} fence)
            return FenceConstruction.Preview(before, anchor, end, new(fence.PackId, fence.ContributionId, fence.RecipeId), q.FenceSide);
        if (q.Action == "cover" && q.Definition is {} d)
        {
            var definition = new DefinitionReference(d.PackId, d.ContributionId, d.RecipeId);
            return state.World.City!.Profile.GroundDefinition(definition).Handler switch
            {
                "forest" => ForestConstruction.Preview(before, anchor, end, definition),
                "creek" => CreekConstruction.Preview(before, anchor, end, definition),
                _ => StaticGroundConstruction.Preview(before, anchor, end, q.Action, definition)
            };
        }
        return q.Action is "removeCover" or "bulldoze" ? StaticGroundConstruction.Preview(before, anchor, end, q.Action, null) :
            LandTrading.Preview(before, anchor, end, q.Action);
    }
    // Land value inspection heatmap (retired plugin org.kohsuke.freetrain.tools.lvinspect;
    // beyond ExAV, whose LandValueInspector left its MapOverlay commented out). Like inspect,
    // an unactivated heat field reads through a private CityHeat.Enable candidate: ExAV's
    // LandValue always exists and starts at q=0.
    public LandValueMapRead LandValueMap(LandValueMapQuery q)
    {
        lock(gate)
        {
            if(q.ExpectedWorldEpoch<1) throw new ArgumentException("invalidInput");
            if(q.ExpectedWorldEpoch!=WorldEpoch) throw new InvalidOperationException("staleEpoch");
            var state=mixedState ?? throw new InvalidOperationException("operationUnavailable");
            var heat=CityHeat.Enable(state).World.City!.State;
            var width=heat.Heat.HorizontalSize;var height=heat.Heat.VerticalSize;
            var values=new int[checked(width*height)];
            for(var v=0;v<height;v++) for(var h=0;h<width;h++) values[v*width+h]=CityHeat.Value(heat.Heat,heat.Settings,h,v);
            return new(q,state.Revision,state.Clock.Time.AbsoluteMinute,width,height,values);
        }
    }
    public LandPreviewRead PreviewLand(LandQuery q)
    {
        lock(gate)
        {
            return BuildQuote<LandQuery,LandPreviewRead>(q,()=>
            {
                var state=LandState(q);
                try
                {
                    var plan=PlanLand(state,q);
                    var legal = CanApplyLand(q, plan);
                    if (q.Action != "inspect" && legal) MixedWire.ValidateTransition(state, LandTrading.Commit(state, plan));
                    PositionRead Position(Location p)=>new(p.X,p.Y,p.Z);
                    DefinitionRead? Definition(DefinitionReference? d)=>d==null?null:new(d.PackId,d.ContributionId,d.RecipeId);
                    return new(q,legal,legal?null:"noEligibleCells",plan.Amount,
                        plan.Cells.Select(c=>new LandCellRead(Position(c.Position),c.Status,c.Value,c.OwnerId,Definition(c.Definition),c.CreekConnections,
                            c.FenceEdges.IsDefault ? null : c.FenceEdges.Select(e=>new LandFenceEdgeRead(e.Side,Definition(e.Previous))).ToArray())).ToArray(),
                        plan.Reclaimed.Select(r=>new LandReclamationRead(r.Owner.Id,Position(r.Owner.Anchor),r.Owner.Value,r.RemovalCost)).ToArray(),
                        plan.Cells.Select(c=>c.Position).Concat(plan.Reclaimed.SelectMany(r=>r.Owner.Footprint.At(r.Owner.Anchor).Select(c=>c.Position)))
                            .Distinct().Select(Position).ToArray());
                }
                catch(Exception ex) when(ex is ArgumentException or OverflowException or InvalidDataException)
                {return new(q,false,Rejections.Code(ex,"invalidPlacement"),0,[],[],[]);}
            },q.ExpectedMinute);
        }
    }
    private string? CommitLand(TradeLandCommand command)
    {
        try
        {
            if(command.Query.Action=="inspect") return "invalidInput";
            using var review=ReviewQuote(command.Query,()=>PreviewLand(command.Query));
            var state=LandState(command.Query);var plan=PlanLand(state,command.Query);
            if(!CanApplyLand(command.Query, plan)) return "invalidPlacement";
            if(plan.Amount!=command.ExpectedAmount) return "staleRevision";
            var after=LandTrading.Commit(state,plan);MixedWire.ValidateTransition(state,after);
            mixedState=after;terrainState=null;ConsumeQuote(command.Query);return null;
        }
        catch(InvalidOperationException ex) when(ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") {return ex.Message;}
        catch(Exception ex) when(ex is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) {return Rejections.Code(ex,"invalidPlacement");}
    }
    private static bool CanApplyLand(LandQuery query, LandTradePlan plan) =>
        query.Action is "inspect" or "cover" || query.Action == "fence" && query.FenceSide == null ||
        plan.Cells.Any(c => c.Status is "buyable" or "sellable" or "placeable" or "removable");
}
