// ExAV 883cf7d ConstructionSite, MultiSelectorController, Commercial and
// VarHeightBuilding. Original authors, LGPL-2.1-or-later.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

// Trusted domain handoff for existing railway/train/station and later city timers.
// All work runs on detached clock/random instances; only the returned envelope is
// publishable. A missing consumer fails the entire minute, never drops an action.
public delegate MixedConstructionState CityScheduledCallback(MixedConstructionState state,
    Clock clock, RandomStreams random, string handler);

// Missing later-phase consumers are recoverable authority failures. The host
// pauses/rejects the minute while keeping cancellation and load available.
public sealed class CityConsumerUnavailableException(string consumer) : InvalidOperationException("Missing city consumer: "+consumer);

public static class CityConstruction
{
    public static ConstructionBooking StartBooking(CityStructureDefinition definition,int height,CityConstructionCaller caller)
    {
        if(!Enum.IsDefined(caller) || definition.Kind==CityStructureKind.Half) throw new ArgumentException("Invalid timed construction caller/type.");
        var price=definition.Price(height);
        return caller==CityConstructionCaller.CatalogPlayer ? ConstructionBooking.Spend(price,AccountGenre.Subsidiaries) : ConstructionBooking.None;
    }
    public static ConstructionBooking RemovalBooking(CityStructureDefinition definition,bool site) => site ? ConstructionBooking.None :
        // Preserve source Int32 arithmetic; reject overflow rather than publish a
        // wrapped negative charge. A whole half owner has the source flat fee.
        definition.Kind==CityStructureKind.Half ? ConstructionBooking.Spend(300_000,AccountGenre.Subsidiaries) :
        ConstructionBooking.Spend(checked(500_000*definition.SizeX*definition.SizeY),AccountGenre.Subsidiaries);

    internal static MixedConstructionState Replace(MixedConstructionState before,CityState state,long nextId,
        ConstructionBooking booking,GameTime time,string operation, TerrainWorld? terrain = null,
        StationGraph? stations = null, IReadOnlySet<long>? reclaimed = null, long? attach = null, IEnumerable<long>? attachMany = null)
    {
        var world=before.World;
        var graph=new CityGraph(world.City!.Profile,state);
        stations ??= world.Stations;
        if(reclaimed is {Count:>0} && stations!=null) stations=StationBuildingLifecycle.Reclaimed(stations,reclaimed);
        var terrainIds=terrain==null?new HashSet<long>():world.Terrain.Spatial.Entities.Select(e=>e.Id).ToHashSet();
        var entities=world.Spatial.Entities.Where(e=>!world.City.IsSpatialOwner(e.Id) && !terrainIds.Contains(e.Id) && !(reclaimed?.Contains(e.Id) ?? false))
            .Concat(terrain?.Spatial.Entities ?? [])
            .Concat(graph.Identities.Select(i=>graph.SpatialOwner(i.Id))).OrderBy(e=>e.Id).ToImmutableArray();
        if(attach is {} id) stations=AttachProducer(world,graph,nextId,entities,stations,id);
        foreach(var groundId in attachMany ?? []) stations=AttachProducer(world,graph,nextId,entities,stations,groundId);
        // Several source listener operations remain ordered inside one publication.
        // Publish one successor revision for each existing station they touched.
        if(attachMany!=null && stations!=null && world.Stations!=null)
        {
            var original=world.Stations.Buildings.ToDictionary(b=>b.Id,b=>b.Revision);
            stations=new(stations.Profile,stations.Buildings.Select(b=>original.TryGetValue(b.Id,out var revision) && b.Revision!=revision
                ? b with {Revision=checked(revision+1)}:b),stations.Platforms,stations.Passages,stations.NextStationName,stations.NextPlatformName,stations.Listeners,stations.ListenerMemberships);
        }
        var revisions=stations?.Identities.ToDictionary(i=>i.Id,i=>i.Revision) ?? [];
        entities=entities.Select(e=>revisions.TryGetValue(e.Id,out var revision) ? e with {Revision=revision} : e).ToImmutableArray();
        return before.Replace(world.Revision,terrain ?? world.Terrain,new(nextId,entities),world.Voxels,world.Slopes,
            booking,time,operation,stations:stations,city:graph);
    }
    private static StationGraph AttachProducer(MixedWorld world,CityGraph graph,long nextId,
        ImmutableArray<SpatialEntity> entities,StationGraph? stations,long id) => StationCatchment.Attach(
            stations ?? new(world.Profile.Stations ?? throw new ArgumentException("Station profile required."),[],[]),
            id,graph.Provider(id,CityHeat.Value(world,graph.SpatialOwner(id).Anchor)),new(world.Terrain.Space,nextId,entities));
    private static ScheduledAction Schedule(Clock clock,string handler,long delay)
    {
        var due=checked(clock.Time.AbsoluteMinute+delay);
        var registration=clock.Schedule(handler,delay);
        return new(registration,registration,due,handler,0);
    }
    // Placement/reclamation policies remain with the family/caller (P7-07/10/27).
    // This reusable primitive requires their already cleared, level footprint.
    public static CityCandidate Start(CityCandidate before,Location location,DefinitionReference definition,int height,CityConstructionCaller caller)
    {
        var world=before.Construction.World;
        var d=world.City!.Profile.Structure(definition);
        if(CityOwnership.Placement(world,location,d,height).Length!=0)
            throw new ArgumentException("Construction requires atomic caller reclamation first.");
        return StartCleared(before,location,d,height,caller,[]);
    }
    internal static CityCandidate StartCleared(CityCandidate before,Location location,CityStructureDefinition d,int height,
        CityConstructionCaller caller,IReadOnlyList<long> reclamationOrder)
    {
        var reclaimed=reclamationOrder.ToHashSet();
        var world=before.Construction.World;
        var state=world.City!.State;
        var charges=reclamationOrder.SelectMany(id=>state.Structures.SingleOrDefault(s=>s.Id==id) is {} s
            ? RemovalBooking(world.City.Profile.Structure(s.Definition),!s.Construction.IsEmpty).Charges : []).ToList();
        charges.AddRange(StartBooking(d,height,caller).Charges);
        var booking=new ConstructionBooking(charges);
        var registrations=state.Structures.Where(s=>reclaimed.Contains(s.Id)).SelectMany(s=>s.Construction.Where(c=>c.Callback!=null).Select(c=>c.Callback!.Registration)
            .Concat(s.Subsidiary?.Callback is {} a ? [a.Registration] : Array.Empty<long>())).ToHashSet();
        var retained=before.Clock.Pending.Where(a=>!registrations.Contains(a.Registration)).ToImmutableArray();
        var volume=checked(d.SizeX*d.SizeY*height);
        if(volume>Clock.MaximumPending-retained.Length)
            throw new ArgumentException("City construction queue capacity exceeded.");
        // One operation books at most one journal window.
        if(booking.Charges.Length>NormalRailwayConstruction.MaximumAccountTransactions)
            throw new ArgumentException("City construction account capacity exceeded.");
        var id=world.Spatial.NextEntityId;
        var nextId=checked(id+1);
        var random=RandomStreams.Restore(before.Random);
        var pending=retained.ToBuilder();var order=before.Clock.NextOrder;
        var cells=ImmutableArray.CreateBuilder<CityConstructionVoxel>();
        for(var z=0;z<height;z++) for(var x=0;x<d.SizeX;x++) for(var y=0;y<d.SizeY;y++)
        {
            var offset=new Location(x,y,z);
            var cell=ConstructionLifecycle.Initial(x==0 && y==d.SizeY-1,random["construction"].Next);
            var due=checked(before.Clock.AbsoluteMinute+ConstructionLifecycle.Delay(random["construction"].Next));
            var action=new ScheduledAction(order,order,due,CityHandlers.Construction(id,offset),0);
            order=checked(order+1);pending.Add(action);cells.Add(new(offset,cell,action));
        }
        var site=new CityStructure(id,0,d.Reference,location,height,false,null,[],cells.ToImmutable(),caller);
        state=Without(state,reclaimed) with {Structures=state.Structures.Where(s=>!reclaimed.Contains(s.Id)).Append(site).ToImmutableArray()};
        var terrain=world.Terrain;
        if(terrain.Spatial.Entities.Any(e=>reclaimed.Contains(e.Id)))
            terrain=terrain.Replace(terrain.Revision,terrain.Cells,terrain.WaterLevel,
                new(terrain.Spatial.NextEntityId,terrain.Spatial.Entities.Where(e=>!reclaimed.Contains(e.Id)).ToImmutableArray()),
                terrain.Occupants.Where(o=>!reclaimed.Contains(o.EntityId)));
        var after=Replace(before.Construction,state,nextId,booking,new(before.Clock.AbsoluteMinute),"cityConstructionStart",
            terrain:terrain,reclaimed:reclaimed);
        return new(after,before.Clock with {NextOrder=order,Pending=pending.OrderBy(a=>a.DueMinute).ThenBy(a=>a.Order).ToImmutableArray()},random.Capture());
    }
    public static CityCandidate Remove(CityCandidate before,long ownerId)
    {
        var world=before.Construction.World;var graph=world.City!;var s=graph.Structure(ownerId);
        var booking=RemovalBooking(graph.Profile.Structure(s.Definition),!s.Construction.IsEmpty);
        var registrations=s.Construction.Where(c=>c.Callback!=null).Select(c=>c.Callback!.Registration)
            .Concat(s.Subsidiary?.Callback is {} a ? [a.Registration] : Array.Empty<long>()).ToHashSet();
        var removed=new HashSet<long>{ownerId};
        var state=Without(graph.State,removed);
        var after=Replace(before.Construction,state,world.Spatial.NextEntityId,booking,new(before.Clock.AbsoluteMinute),"cityConstructionRemoval",reclaimed:removed);
        return new(after,before.Clock with {Pending=before.Clock.Pending.Where(a=>!registrations.Contains(a.Registration)).ToImmutableArray()},before.Random);
    }
    internal static CityState Without(CityState state,IReadOnlySet<long> ids) => state with {
        Structures=state.Structures.Where(s=>!ids.Contains(s.Id)).ToImmutableArray(),
        Ground=state.Ground.Where(s=>!ids.Contains(s.Id)).ToImmutableArray(),
        Properties=state.Properties.Where(s=>!ids.Contains(s.Id)).ToImmutableArray(),
        FenceHosts=state.FenceHosts.Where(s=>!ids.Contains(s.Id)).ToImmutableArray(),
        Producers=state.Producers.Where(p=>!ids.Contains(p.OwnerId)).ToImmutableArray(),
        Fences=state.Fences.Where(f=>!ids.Contains(f.HostOwnerId)).ToImmutableArray()};
    // Production land value samples the source family center. Trusted adapters
    // remain available for controlled fixtures; none is restored from save data.
    public static CityCandidate AdvanceOneMinute(CityCandidate before,Func<MixedWorld,CityStructure,long>? totalLandValue = null,
        CityScheduledCallback? other = null)
    {
        totalLandValue ??= CityHeat.TotalLandValue;
        var working=before.Construction;
        // Dispatches existing timers only. Like heat, the development timer is
        // activated by the live session minute (CITY-D024), never here.
        var random=RandomStreams.Restore(before.Random);
        Clock clock=null!;
        var bindings=before.Clock.Pending.ToDictionary(a=>a.HandlerId,a=>(Action)(()=>
        {
            working=Dispatch(working,clock,random,a.HandlerId,totalLandValue,other);
        }),StringComparer.Ordinal);
        // New handlers (subsidiary completion) need bindings before scheduling.
        // Clock bindings are immutable; install potential completion identities too.
        var next=working.World.Spatial.NextEntityId;
        var count=working.World.City!.State.Structures.Count(s=>!s.Construction.IsEmpty);
        for(var i=0;i<count;i++)
        {
            if(i>long.MaxValue-next) break; // Tick rejects actual allocator exhaustion atomically.
            var handler=CityHandlers.Subsidiary(next+i);
            bindings.TryAdd(handler,()=>throw new InvalidOperationException("New subsidiary cannot run in its construction minute."));
        }
        clock=Clock.Restore(before.Clock,bindings);
        clock.Advance();
        return new(working,clock.Capture(),random.Capture());
    }
    internal static MixedConstructionState Dispatch(MixedConstructionState before, Clock clock, RandomStreams random,
        string handler, Func<MixedWorld, CityStructure, long> totalLandValue, CityScheduledCallback? other)
    {
        var world = before.World;
        var graph = world.City!;
        var site = graph.State.Structures.SingleOrDefault(s => s.Construction.Any(c => c.Callback?.HandlerId == handler));
        if (site != null) return Tick(before, site, handler, clock, random, totalLandValue);
        if (other?.Invoke(before, clock, random, handler) is { } candidate) return candidate;
        if (handler == CityHandlers.Heat) return CityHeat.Tick(before, clock);
        if (handler == CityHandlers.Development) return CityDevelopmentSearch.Tick(before, clock, random);

        var owner = graph.State.Structures.SingleOrDefault(s => s.Subsidiary?.Callback?.HandlerId == handler);
        if (owner?.Subsidiary is not { } subsidiary) throw new CityConsumerUnavailableException(handler);
        var repriced = CityValuation.Reprice(subsidiary, graph.StructurePrice(owner), totalLandValue(world, owner));
        var callback = Schedule(clock, handler, CityValuation.RepricingDelay(random));
        var updated = owner with { Revision = checked(owner.Revision + 1), Subsidiary = repriced with { Callback = callback } };
        var state = graph.State with { Structures = graph.State.Structures.Replace(owner, updated) };
        return Replace(before, state, world.Spatial.NextEntityId, ConstructionBooking.None, clock.Time, "citySubsidiaryReprice");
    }

    private static MixedConstructionState Tick(MixedConstructionState before,CityStructure site,string handler,
        Clock clock,RandomStreams random,Func<MixedWorld,CityStructure,long> totalLandValue)
    {
        var graph=before.World.City!;
        var voxel=site.Construction.Single(c=>c.Callback?.HandlerId==handler);
        var p=voxel.Offset;
        var below=site.Construction.SingleOrDefault(c=>c.Offset==p with {Z=p.Z-1});
        var above=site.Construction.SingleOrDefault(c=>c.Offset==p with {Z=p.Z+1});
        int Floor(int z)=>site.Construction.Where(c=>c.Offset.Z==z).Min(c=>c.Cell.State);
        var allowed=ConstructionLifecycle.CanProceed(clock.Time.IsWeekend,clock.Time.HourOfDay,voxel.Cell.State,
            below?.Cell.State,below==null?0:Floor(below.Offset.Z),above?.Cell.State,above==null?0:Floor(above.Offset.Z));
        var cell=allowed ? ConstructionLifecycle.Progress(voxel.Cell,random["construction"].Next) : voxel.Cell;
        var action=cell.State<4 ? Schedule(clock,handler,ConstructionLifecycle.Delay(random["construction"].Next)) : null;
        var updated=site with {Revision=checked(site.Revision+1),Construction=site.Construction.Replace(voxel,new(p,cell,action))};
        var state=graph.State;
        var nextId=before.World.Spatial.NextEntityId;
        StationGraph? stations=null;
        if(updated.Construction.All(c=>c.Cell.State==4))
        {
            // Remove site, create a fresh owner, then attach population at source
            // constructor point, before fixed subsidiary initialization.
            var id=nextId;nextId=checked(nextId+1);
            var d=graph.Profile.Structure(site.Definition);
            updated=updated with {Id=id,Revision=0,Owned=site.Caller!=CityConstructionCaller.Automated,Construction=[]};
            var producers=state.Producers;
            CityProducer? producer=d.Population==null ? null : new(id,d.Reference,site.Height);
            if(d.Kind==CityStructureKind.Fixed && producer!=null)
            {
                producers=producers.Add(producer);
                // A provisional valuation is private staging data. The source
                // fixed constructor attaches its listener before creating the
                // subsidiary; any later valuation/timer failure discards both.
                var pendingState=state with {Producers=producers,
                    Structures=state.Structures.Replace(site,updated with {Subsidiary=new(0,0)}),
                    Fences=state.Fences.Where(f=>f.HostOwnerId!=site.Id).ToImmutableArray()};
                var pendingGraph=new CityGraph(graph.Profile,pendingState);
                var entities=before.World.Spatial.Entities.Where(e=>!graph.IsSpatialOwner(e.Id))
                    .Concat(pendingGraph.Identities.Select(i=>pendingGraph.SpatialOwner(i.Id))).ToImmutableArray();
                stations=AttachProducer(before.World,pendingGraph,nextId,entities,before.World.Stations,id);
            }
            var land=totalLandValue(before.World,updated);
            var subsidiary=CityValuation.Reprice(new(0,0),d.Price(site.Height),land);
            var delay=CityValuation.RepricingDelay(random);
            updated=updated with {Subsidiary=subsidiary with {Callback=Schedule(clock,CityHandlers.Subsidiary(id),delay)}};
            if(d.Kind==CityStructureKind.Variable && producer!=null) producers=producers.Add(producer);
            state=state with {Producers=producers,Fences=state.Fences.Where(f=>f.HostOwnerId!=site.Id).ToImmutableArray()};
        }
        state=state with {Structures=state.Structures.Replace(site,updated)};
        return Replace(before,state,nextId,ConstructionBooking.None,clock.Time,
            updated.Construction.IsEmpty?"cityConstructionCompletion":"cityConstructionProgress",
            stations:stations,attach:updated.Construction.IsEmpty && stations==null && graph.Profile.Structure(updated.Definition).Population!=null ? updated.Id : null);
    }
}
