// ExAV 883cf7d LandBuilderContribution, StaticLandBuilder, Bulldozer (retired plugin
// org.kohsuke.freetrain.land.bulldoze), LandVoxel and World.isReusable. Original authors, LGPL-2.1-or-later.
using System.Collections.Immutable;
namespace FreeTrain.Online.Simulation;

public static class StaticGroundConstruction
{
    private const long BulldozeUnitCost = 5_000_000;
    // Source min takes precedence for singleton rows/columns. Variant = X*3+Y.
    private static int RiceIndex(int min,int value,int max)=>value==min?0:value==max?2:1;
    private static int Variant(CityGroundDefinition d,bool vinylX,Location anchor,Location end,Location p) => d.Handler switch
    {
        "rice" => RiceIndex(Math.Min(anchor.X,end.X),p.X,Math.Max(anchor.X,end.X))*3+
            RiceIndex(Math.Min(anchor.Y,end.Y),p.Y,Math.Max(anchor.Y,end.Y)),
        "vinyl" when vinylX => p.X==Math.Min(anchor.X,end.X)?2:p.X==Math.Max(anchor.X,end.X)?0:1,
        "vinyl" => p.Y==Math.Max(anchor.Y,end.Y)?2:p.Y==Math.Min(anchor.Y,end.Y)?0:1,
        _ => 0
    };
    private static bool VinylX(CityProfile profile,DefinitionReference definition) =>
        profile.Bindings.Single(b=>b.Reference==definition).Implementation.EndsWith(".XVinylHouseBuilder",StringComparison.Ordinal);

    // P7-27 LandPlan.build(): contrib.create(loc, loc+(sx-1,sy-1,0), false).
    // FitPlace has already removed every entity of the plan cube and checked
    // its level ground, so each cell passes LandVoxel.canBeBuilt. Unowned
    // land spends nothing (rice/vinyl per-cell and area spends are owned-only).
    // Every computer-buildable bundled builder has a 1x1 grid, where the
    // source grid snap is the identity; another grid is an invalid state.
    internal static (ImmutableArray<CityGround> Added, long NextId) Develop(CityProfile profile,CitySelectedPlan plan,
        long nextId,RandomStreams random,SpatialIndex spatial)
    {
        var d=profile.GroundDefinition(plan.Definition);
        if(d.ComputerCannotBuild || d.Handler is not ("land-0d" or "random-land" or "rice" or "vinyl"))
            throw new CityDevelopmentInvalidStateException("landBuilder");
        if(d.GridX!=1 || d.GridY!=1) throw new CityDevelopmentInvalidStateException("landGrid");
        var anchor=plan.Site;var end=new Location(checked(anchor.X+plan.SizeX-1),checked(anchor.Y+plan.SizeY-1),anchor.Z);
        var vinylX=VinylX(profile,d.Reference);
        var added=ImmutableArray.CreateBuilder<CityGround>();
        for(var x=anchor.X;x<=end.X;x++)
        for(var y=anchor.Y;y<=end.Y;y++)
        {
            var p=new Location(x,y,anchor.Z);
            if(spatial.At(p).Status!=VoxelStatus.Vacant) throw new CityDevelopmentInvalidStateException("landCell");
            var selected=d.Handler=="random-land"?d.Selections[random["land-selection"].Next(d.Selections.Length)]:d.Reference;
            added.Add(new(nextId,0,selected,p,false,Variant(d,vinylX,anchor,end,p)));nextId=checked(nextId+1);
        }
        return (added.ToImmutable(),nextId);
    }
    public static LandTradePlan Preview(CityCandidate before,Location anchor,Location end,string action,DefinitionReference? definition)
    {
        var world=before.Construction.World;var graph=world.City!;
        var bulldoze=action=="bulldoze";
        var remove=action=="removeCover" || bulldoze;
        if(action is not ("cover" or "removeCover" or "bulldoze") || end.Z!=anchor.Z ||
            world.Terrain.At(anchor).Relation!=GroundRelation.Ground || remove && definition!=null || !remove && definition==null)
            throw new ArgumentException("Invalid ground selection.");
        var d=remove?null:graph.Profile.GroundDefinition(definition!);
        var binding=d==null?null:graph.Profile.Bindings.Single(b=>b.Reference==definition);
        if(d!=null && (d.Handler is not ("land-0d" or "random-land" or "rice" or "vinyl") || binding!.PlayerCannotBuild || d.GridX!=1 || d.GridY!=1))
            throw new ArgumentException("Unavailable ground definition.");
        var vinylX=d!=null && VinylX(graph.Profile,d.Reference);
        var sx=Math.Abs((long)end.X-anchor.X)+1;var sy=Math.Abs((long)end.Y-anchor.Y)+1;
        if(sx>LandTrading.MaximumCells || sy>LandTrading.MaximumCells || sx*sy>LandTrading.MaximumCells)
            throw new ArgumentException("Ground selection capacity exceeded.");
        var random=d?.Handler=="random-land"?RandomStreams.Restore(before.Random):null;
        var cells=ImmutableArray.CreateBuilder<LandCell>();var reclaimed=ImmutableArray.CreateBuilder<LandReclamation>();
        var demolitionCharges=new List<AccountCharge>();
        var edits=new Dictionary<Location,(SpatialEntity Entity,TerrainOccupant Occupant)?>();
        var terrain=world.Terrain;var trees=terrain.RealizedTreeCount;
        var removed=new HashSet<long>();var added=new List<CityGround>();var next=world.Spatial.NextEntityId;
        for(long x=Math.Min(anchor.X,end.X);x<=Math.Max(anchor.X,end.X);x++)
        for(long y=Math.Min(anchor.Y,end.Y);y<=Math.Max(anchor.Y,end.Y);y++)
        {
            var p=new Location((int)x,(int)y,anchor.Z);var relation=world.Terrain.At(p).Relation;
            var owner=world.Spatial.At(p).Entity;
            var existing=graph.State.Ground.SingleOrDefault(g=>g.Id==owner?.Id);
            var occupant=terrain.OccupantAt(p);
            var mountain=occupant?.Kind==TerrainOccupantKind.Mountain;
            var cityLand=existing!=null || (bulldoze && owner!=null &&
                (graph.State.Properties.Any(o=>o.Id==owner.Id) || graph.State.FenceHosts.Any(o=>o.Id==owner.Id)));
            var supportedRemoval=occupant?.Forest!=null || occupant?.Kind==TerrainOccupantKind.Creek || cityLand ||
                (bulldoze && mountain && occupant!.Corners.Flat);
            var status=relation==GroundRelation.Outside?"outside":relation!=GroundRelation.Ground?"uneven":
                remove ? supportedRemoval?"removable":bulldoze && owner!=null?"protected":"notCover":
                owner==null || owner.SilentlyReclaimable?"placeable":"protected";
            DefinitionReference? selected=null;
            var demolitionCost=0L;
            if(status is "placeable" or "removable")
            {
                if(bulldoze && (!mountain || occupant!.Corners.Flat))
                {
                    demolitionCost=BulldozeUnitCost;
                    demolitionCharges.Add(new(AccountGenre.Subsidiaries,demolitionCost));
                }
                if(remove && mountain)
                {
                    trees-=occupant!.Forest?.Trees.Length??0;
                    if(occupant.Corners.Flat){edits[p]=null;removed.Add(owner!.Id);}
                    else edits[p]=(owner! with {Revision=checked(owner.Revision+1),Value=0,Owned=false},occupant with {Forest=null});
                }
                else if(owner!=null && removed.Add(owner.Id))
                {
                    if(!graph.IsSpatialOwner(owner.Id) && occupant?.Kind!=TerrainOccupantKind.Creek)
                        throw new ArgumentException("Unavailable ground reclamation handler.");
                    reclaimed.Add(new(owner,0)); // Silent reuse/removal does not purchase the entity or land.
                    if(occupant?.Kind==TerrainOccupantKind.Creek)edits[p]=null;
                }
                if(!remove)
                {
                    selected=random==null?definition!:d!.Selections[random["land-selection"].Next(d.Selections.Length)];
                    added.Add(new(next,0,selected,p,true,Variant(d!,vinylX,anchor,end,p)));next=checked(next+1);
                }
            }
            cells.Add(new(p,status,demolitionCost,owner?.Id,selected));
        }
        // LandBuilderContribution books the full selected area, including skipped
        // cells. Review shows this exact source charge, even for an all-blocked rectangle.
        var areaAmount=remove?0:checked(checked(d!.Price*sx)*sy);
        // Rice and vinyl-house builders spend per successful cell before the inherited
        // LandBuilderContribution wrapper spends the full rectangle area.
        var booking=bulldoze?new ConstructionBooking(demolitionCharges):remove?ConstructionBooking.None:d!.Handler is "rice" or "vinyl"?
            new ConstructionBooking(added.Select(_=>new AccountCharge(AccountGenre.Subsidiaries,d.Price)).Append(new(AccountGenre.Subsidiaries,areaAmount))):
            ConstructionBooking.Spend(areaAmount,AccountGenre.Subsidiaries);
        var amount=booking.Total;
        var state=CityConstruction.Without(graph.State,removed);
        state=state with {Ground=state.Ground.AddRange(added),Producers=state.Producers.AddRange(added.Where(g=>graph.Profile.GroundDefinition(g.Definition).Population!=null).Select(g=>new CityProducer(g.Id,g.Definition,1)))};
        if(edits.Count>0)
            terrain=new(terrain,new Dictionary<int,TerrainCell>(),edits,next,trees);
        var construction=CityConstruction.Replace(before.Construction,state,next,booking,
            new(before.Clock.AbsoluteMinute),bulldoze?"landBulldoze":remove?"staticGroundRemoval":"staticGroundConstruction",terrain:terrain,reclaimed:removed,
            attachMany:added.Where(g=>graph.Profile.GroundDefinition(g.Definition).Population!=null).Select(g=>g.Id));
        return new(before,new(construction,before.Clock,random?.Capture()??before.Random),cells.ToImmutable(),reclaimed.ToImmutable(),amount);
    }
}
