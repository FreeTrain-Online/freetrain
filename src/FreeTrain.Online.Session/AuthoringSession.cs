using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;
public sealed partial class SessionHost
{
    private string? SetAuthoringMode(ParticipantContext participant,SetAuthoringModeCommand command)
    {
        if(participant.Role!=ParticipantRole.Owner)return "notAuthorized";
        var state=mixedState?.CaptureTerrain() ?? terrainState;if(state==null)return "operationUnavailable";
        if(command.ExpectedGeometryRevision!=TerrainGeometryRevision)return "staleRevision";
        if(command.Enabled==state.ConstructionMode)return null;
        try
        {
            // Increment geometry even without a shape change: entry/exit fences all
            // participants' captured tool previews and in-flight confirmations.
            var candidate=(mixedState is {} mixed ? MixedTerrain.Draft(mixed.World) : new CornerTerrainDraft(state.World)).Finish();
            PublishTerrain(candidate,command.Enabled);return null;
        }
        catch(Exception ex) when(ex is ArgumentException or OverflowException or InvalidDataException){return Rejections.Code(ex,"invalidPlacement");}
    }
    private (AuthoringTerrainPlan Plan,RandomStreamsState Random) PlanAuthoring(CornerTerrainQuery query)
    {
        var state=mixedState?.CaptureTerrain() ?? terrainState??throw new InvalidOperationException("operationUnavailable");
        if(query.ExpectedWorldEpoch!=WorldEpoch)throw new InvalidOperationException("staleEpoch");
        if(query.ExpectedMinute is {} minute) ValidateQuoteAge(minute);
        ValidateQuoteRevision(query.ExpectedGeometryRevision,TerrainGeometryRevision);
        if(!state.ConstructionMode||state.Revision==long.MaxValue)throw new InvalidOperationException("operationUnavailable");
        if(query.Position==null||query.Rectangle?.End==null||query.Rectangle.Soft||query.OffsetX!=null||query.OffsetY!=null||query.Stroke?.Length>0)
            throw new ArgumentException("invalidInput");
        var random=RandomStreams.Restore(state.Random.Capture());
        var p=query.Position;var e=query.Rectangle.End;var f=query.Forest;
        var plan=AuthoringTerrain.Plan(state.World,new(p.X,p.Y,p.Z),new(e.X,e.Y,e.Z),query.Action,
            f==null?null:new(f.PackId,f.ContributionId,f.RecipeId),random,mixedState?.World.Spatial.NextEntityId,mixedState?.World.Spatial);
        return(plan,random.Capture());
    }
    private CornerTerrainPreviewRead PreviewAuthoring(CornerTerrainQuery query)
    {
        var (plan,_)=PlanAuthoring(query);var legal=plan.Sites.Any(p=>p.Legal);
        return new(WorldEpoch,TerrainGeometryRevision,query.Position,query.Action,legal,legal?null:plan.Sites[0].Reason,0,
            plan.Sites.SelectMany(p=>p.Changes).Select(c=>new CornerTerrainChangeRead(new(c.Position.X,c.Position.Y,c.Position.Z),c.BeforeGround,c.AfterGround,
                c.Before.NE,c.Before.SE,c.Before.SW,c.Before.NW,c.After.NE,c.After.SE,c.After.SW,c.After.NW,c.Remove,c.LosesForest,c.LosesOwnership)).ToArray(),
            plan.Sites.Where(p=>!p.Legal).Select(p=>new CornerTerrainSkipRead(new(p.Position.X,p.Position.Y,p.Position.Z),p.Reason!)).ToArray(),
            plan.Decorations.Select(d=>new AuthoringDecorationRead(new(d.Position.X,d.Position.Y,d.Position.Z),d.Forest is {} f?
                new(new(f.Definition.PackId,f.Definition.ContributionId,f.Definition.RecipeId),f.Trees.Select(t=>new TerrainTreeRead(t.X,t.Y,t.Sprite)).ToArray()):null,d.CreekConnections)).ToArray());
    }
    private string? CommitAuthoring(CornerTerrainQuery query)
    {
        try
        {
            using var review = ReviewQuote(query, () => PreviewCorner(query));
            var (plan,random)=PlanAuthoring(query);if(!plan.Sites.Any(p=>p.Legal))return "invalidPlacement";
            var candidate=plan.Draft.Finish();
            var city=mixedState?.World.City;
            var reclaimed=city==null?null:plan.Sites.SelectMany(s=>s.Changes)
                .Where(c=>c.EntityId.HasValue && city.IsSpatialOwner(c.EntityId.Value) &&
                    candidate.Spatial.At(c.Position).Entity?.Id!=c.EntityId)
                .Select(c=>c.EntityId!.Value).ToHashSet();
            PublishTerrain(candidate,random:random,reclaimedCity:reclaimed);ConsumeQuote(query); return null;
        }
        catch(InvalidOperationException ex) when(ex.Message is "staleEpoch" or "staleRevision" or "operationUnavailable"){return ex.Message;}
        catch(Exception ex) when(ex is ArgumentException or OverflowException or InvalidDataException){return Rejections.Code(ex,"invalidPlacement");}
    }
}
