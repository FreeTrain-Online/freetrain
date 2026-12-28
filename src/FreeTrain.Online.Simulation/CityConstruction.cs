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
    // A completed stadium is a PThreeDimStructure: StadiumStructure.remove calls
    // base.remove(), which spends the same 500000*sizeX*sizeY (30,000,000 for
    // 10x6) under Subsidiaries (P8-17 finding ECON-F006).
    public static ConstructionBooking RemovalBooking(CityStructureDefinition definition,bool site) => site ? ConstructionBooking.None :
        // Preserve source Int32 arithmetic; reject overflow rather than publish a
        // wrapped negative charge. A whole half owner has the source flat fee.
        definition.Kind==CityStructureKind.Half ? ConstructionBooking.Spend(300_000,AccountGenre.Subsidiaries) :
        ConstructionBooking.Spend(checked(500_000*definition.SizeX*definition.SizeY),AccountGenre.Subsidiaries);

    internal static MixedConstructionState Replace(MixedConstructionState before,CityState state,long nextId,
        ConstructionBooking booking,GameTime time,string operation, TerrainWorld? terrain = null,
        StationGraph? stations = null, IReadOnlySet<long>? reclaimed = null, long? attach = null, IEnumerable<long>? attachMany = null,
        EconomyGraph? economy = null)
    {
        var world=before.World;
        var graph=new CityGraph(world.City!.Profile,state);
        stations ??= world.Stations;
        if(reclaimed is {Count:>0} && stations!=null) stations=StationBuildingLifecycle.Reclaimed(stations,reclaimed);
        var terrainIds=terrain==null?new HashSet<long>():world.Terrain.Spatial.Entities.Select(e=>e.Id).ToHashSet();
        var entities=world.Spatial.Entities.Where(e=>!world.City.IsSpatialOwner(e.Id) && !terrainIds.Contains(e.Id) && !(reclaimed?.Contains(e.Id) ?? false))
            .Concat(terrain?.Spatial.Entities ?? [])
            .Concat(graph.Identities.Select(i=>world.Unchanged(graph.SpatialOwner(i.Id)))).OrderBy(e=>e.Id).ToImmutableArray();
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
        entities=entities.Select(e=>revisions.TryGetValue(e.Id,out var revision) && revision!=e.Revision ? e with {Revision=revision} : e).ToImmutableArray();
        return before.Replace(world.Revision,terrain ?? world.Terrain,new(nextId,entities),world.Voxels,world.Slopes,
            booking,time,operation,stations:stations,city:graph,economy:economy);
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
        var added=pending.ToImmutable()[retained.Length..];
        var dropped=EconomyTeardown.Registrations(world,after.World);
        if(dropped.Count!=0) retained=retained.Where(a=>!dropped.Contains(a.Registration)).ToImmutableArray();
        return new(after,before.Clock with {NextOrder=order,Pending=Merge(retained,added)},random.Capture());
    }
    // Same result as OrderBy(DueMinute).ThenBy(Order) over retained+added: the
    // captured queue is already in (DueMinute, Order) order, so only the new
    // site's actions are sorted and merged in. Any other input is sorted whole.
    private static ImmutableArray<ScheduledAction> Merge(ImmutableArray<ScheduledAction> retained,ImmutableArray<ScheduledAction> added)
    {
        static int Compare(ScheduledAction a,ScheduledAction b)
        {
            var c=a.DueMinute.CompareTo(b.DueMinute);
            return c!=0 ? c : a.Order.CompareTo(b.Order);
        }
        for(var i=1;i<retained.Length;i++)
            if(Compare(retained[i-1],retained[i])>=0)
                return retained.AddRange(added).OrderBy(a=>a.DueMinute).ThenBy(a=>a.Order).ToImmutableArray();
        var sorted=added.OrderBy(a=>a.DueMinute).ThenBy(a=>a.Order).ToArray();
        var result=ImmutableArray.CreateBuilder<ScheduledAction>(retained.Length+sorted.Length);
        int r=0,n=0;
        while(r<retained.Length && n<sorted.Length)
            result.Add(Compare(retained[r],sorted[n])<=0 ? retained[r++] : sorted[n++]);
        while(r<retained.Length) result.Add(retained[r++]);
        while(n<sorted.Length) result.Add(sorted[n++]);
        return result.MoveToImmutable();
    }
    // P7-27: DevelopmentAlgorithm FitPlace's same-call work after an accepted
    // fit: `foreach(Entity e in plan.cube.getEntities()) e.remove();` and then
    // `plan.build()`. It runs inside the development callback on the minute's
    // live clock and random bank. The caller books the returned removal spends
    // with the minute's single development successor.
    internal static (MixedConstructionState State, ImmutableArray<AccountCharge> Charges) Develop(MixedConstructionState before,
        CityState state, CitySelectedPlan plan, Clock clock, RandomStreams random)
    {
        var world=before.World;
        var profile=world.City!.Profile;
        // getEntities collects into an unordered Set (CLR object-hash order).
        // The port removes in the cube's X/Y/Z discovery order, the order the
        // reclaiming selector already uses for nested demolition (CITY-D007).
        var removed=new List<long>();
        foreach(var p in new Cube(plan.Site,plan.SizeX,plan.SizeY,plan.Height).Locations())
            if(world.Spatial.At(p).Entity is {} e && !removed.Contains(e.Id)) removed.Add(e.Id);
        var charges=ImmutableArray.CreateBuilder<AccountCharge>();
        foreach(var id in removed)
        {
            // FitPlace admitted only replaceable entities: unowned completed
            // city owners and unowned land. PThreeDimStructure/VarHeightBuilding
            // .remove() spends the source demolition fee; LandVoxel.remove()
            // spends nothing. Any other entity has no reviewed removal handler.
            if(state.Structures.SingleOrDefault(s=>s.Id==id) is {} s)
            {
                if(s.Owned || !s.Construction.IsEmpty || !s.Halves.IsEmpty)
                    throw new CityDevelopmentInvalidStateException("protectedReplacement");
                // Not ExAV: with balanced growth the city pays for its own rebuilding,
                // like its roads. ExAV charges the player, but hardly ever rebuilds.
                if(!state.Settings.BalancedGrowth) charges.AddRange(RemovalBooking(profile.Structure(s.Definition),false).Charges);
                if(s.Subsidiary?.Callback is {} callback) clock.Unregister(callback.Registration);
            }
            else if(!state.Ground.Any(g=>g.Id==id && !g.Owned))
                throw new CityDevelopmentInvalidStateException("replacementHandler");
        }
        var reclaimed=removed.ToHashSet();
        state=Without(state,reclaimed);
        var nextId=world.Spatial.NextEntityId;
        ImmutableArray<long> attach=[];
        if(profile.Structures.Any(d=>d.Reference==plan.Definition))
        {
            // CommercialStructurePlan/VarHeightBuildingPlan.build(): a site with
            // no completion owner yet; completion creates the unowned owner.
            var d=profile.Structure(plan.Definition);
            if(d.Kind==CityStructureKind.Half || d.ComputerCannotBuild) throw new CityDevelopmentInvalidStateException("candidateKind");
            var id=nextId;nextId=checked(id+1);
            var cells=ImmutableArray.CreateBuilder<CityConstructionVoxel>();
            // ConstructionSite: h outer, then x, then y. Each VoxelImpl draws its
            // door (except the southwest column) and then registers its delay.
            for(var z=0;z<plan.Height;z++) for(var x=0;x<d.SizeX;x++) for(var y=0;y<d.SizeY;y++)
            {
                var offset=new Location(x,y,z);
                var cell=ConstructionLifecycle.Initial(x==0 && y==d.SizeY-1,random["construction"].Next);
                cells.Add(new(offset,cell,Schedule(clock,CityHandlers.Construction(id,offset),ConstructionLifecycle.Delay(random["construction"].Next))));
            }
            var site=new CityStructure(id,0,d.Reference,plan.Site,plan.Height,false,null,[],cells.ToImmutable(),CityConstructionCaller.Automated);
            state=state with {Structures=state.Structures.Add(site)};
        }
        else
        {
            var (added,next)=StaticGroundConstruction.Develop(profile,plan,nextId,random,
                new(world.Terrain.Space,nextId,world.Spatial.Entities.Where(e=>!reclaimed.Contains(e.Id))));
            nextId=next;
            var producers=added.Where(g=>profile.GroundDefinition(g.Definition).Population!=null).ToImmutableArray();
            state=state with {Ground=state.Ground.AddRange(added),
                Producers=state.Producers.AddRange(producers.Select(g=>new CityProducer(g.Id,g.Definition,1)))};
            attach=[..producers.Select(g=>g.Id)];
        }
        var after=Replace(before,state,nextId,ConstructionBooking.None,clock.Time,"cityDevelopment",
            reclaimed:reclaimed,attachMany:attach.IsEmpty?null:attach);
        foreach(var registration in EconomyTeardown.Registrations(world,after.World)) clock.Unregister(registration);
        return (after,charges.ToImmutable());
    }
    // P8-17: FixedSizeStructController's CompletionHandler creates the
    // StadiumStructure. Its constructor (PThreeDimStructure) occupies the
    // voxels, attaches SpecialStationListenerImpl (reach 20, uncapped share),
    // registers the 30-day decay, spends the declared price under the team
    // genre, registers the new-year one-shot and schedules four fixtures, each
    // drawing on the `stadium` stream (StadiumSeason.Open). Everything is one
    // successor; the listener precedes the economy registrations as in source.
    private static MixedConstructionState CompleteStadium(MixedConstructionState before,CityStructure site,CityStructure updated,
        Clock clock,RandomStreams random)
    {
        var world=before.World;var graph=world.City!;
        var d=graph.Profile.Structure(site.Definition);
        var id=world.Spatial.NextEntityId;var nextId=checked(id+1);
        updated=updated with {Id=id,Revision=0,Owned=true,Subsidiary=null,Construction=[]};
        var state=graph.State with {
            Producers=graph.State.Producers.Add(new(id,d.Reference,site.Height)),
            Structures=graph.State.Structures.Replace(site,updated),
            Fences=graph.State.Fences.Where(f=>f.HostOwnerId!=site.Id).ToImmutableArray()};
        var (stadium,receipts)=StadiumSeason.Open(id,d.Capacity,d.Price(site.Height),clock,random["stadium"]);
        if(receipts.Any(r=>r.Earn)) throw new InvalidOperationException("Stadium completion only spends.");
        var economy=world.Economy?.State ?? EconomyState.Empty;
        economy=economy with {Stadiums=economy.Stadiums.Add(stadium).OrderBy(x=>x.OwnerId).ToImmutableArray()};
        return Replace(before,state,nextId,new(receipts.Select(r=>new AccountCharge(r.Genre,r.Amount))),clock.Time,
            EconomyOperations.StadiumCompletion,attach:id,economy:new EconomyGraph(economy));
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
        registrations.UnionWith(EconomyTeardown.Registrations(world,after.World));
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
        // Construction cells (pending or started by development this minute,
        // P7-27) resolve on demand; the rest of the queue is bound up front.
        var bindings=before.Clock.Pending.Where(a=>!CityHandlers.IsConstruction(a.HandlerId)).ToDictionary(a=>a.HandlerId,a=>(Action)(()=>
        {
            working=Dispatch(working,clock,random,a.HandlerId,totalLandValue,other);
        }),StringComparer.Ordinal);
        // New handlers (subsidiary completion) need bindings before scheduling:
        // the potential completion identities [next, next + open sites), which
        // must not run in their construction minute. Tick rejects actual
        // allocator exhaustion atomically.
        var next=working.World.Spatial.NextEntityId;
        var count=working.World.City!.State.Structures.Count(s=>!s.Construction.IsEmpty);
        Action newSubsidiary=()=>throw new InvalidOperationException("New subsidiary cannot run in its construction minute.");
        clock=Clock.Restore(before.Clock,bindings,handler=>CityHandlers.IsConstruction(handler) || EconomyHandlers.IsEconomy(handler) ? ()=>
            working=Dispatch(working,clock,random,handler,totalLandValue,other) :
            CityHandlers.TryParseSubsidiary(handler,out var id) && id>=next && id-next<count ? newSubsidiary : null);
        clock.Advance();
        return new(working,clock.Capture(),random.Capture());
    }
    internal static MixedConstructionState Dispatch(MixedConstructionState before, Clock clock, RandomStreams random,
        string handler, Func<MixedWorld, CityStructure, long> totalLandValue, CityScheduledCallback? other)
    {
        // Economy handlers run with their own consumers, even in a city world.
        if (EconomyHandlers.IsEconomy(handler)) return EconomyScheduler.Dispatch(before, clock, random, handler);
        var world = before.World;
        var graph = world.City!;
        // Handler ids are unique across the graph and a site's cell handler is
        // city/construction/{site}/{x}/{y}/{z}. Resolve the site by id and the
        // cell by offset; anything else (unknown, stale or completed cell)
        // keeps the non-construction path and its exception.
        if (CityHandlers.TryParseConstruction(handler, out var siteId, out var offset) &&
            graph.TryStructure(siteId) is { } site && Cell(site, offset) is { } index &&
            site.Construction[index].Callback?.HandlerId == handler)
            return Tick(before, site, index, clock, random, totalLandValue);
        if (other?.Invoke(before, clock, random, handler) is { } candidate) return candidate;
        if (handler == CityHandlers.Heat) return CityHeat.Tick(before, clock);
        if (handler == CityHandlers.Development) return CityDevelopmentSearch.Tick(before, clock, random);

        var owner = graph.State.Structures.SingleOrDefault(s => s.Subsidiary?.Callback?.HandlerId == handler);
        if (owner?.Subsidiary is not { } subsidiary) throw new CityConsumerUnavailableException(handler);
        var repriced = CityValuation.Reprice(subsidiary, graph.StructurePrice(owner), totalLandValue(world, owner));
        // P8-04: with economy state, SubsidiaryCompany.clockHandler's market
        // selection runs between the price update and the reschedule (ECON-D009).
        // Without it (every P7 world) nothing is drawn and P7 traces are unchanged.
        var economy = SubsidiaryMarketSchedule.Reprice(world, owner, random, clock.Time);
        var callback = Schedule(clock, handler, CityValuation.RepricingDelay(random));
        var updated = owner with { Revision = checked(owner.Revision + 1), Subsidiary = repriced with { Callback = callback } };
        var state = graph.State with { Structures = graph.State.Structures.Replace(owner, updated) };
        return Replace(before, state, world.Spatial.NextEntityId, ConstructionBooking.None, clock.Time, "citySubsidiaryReprice", economy: economy);
    }

    private static int? Cell(CityStructure site,Location offset)
    {
        for(var i=0;i<site.Construction.Length;i++) if(site.Construction[i].Offset==offset) return i;
        return null;
    }
    private static MixedConstructionState Tick(MixedConstructionState before,CityStructure site,int index,
        Clock clock,RandomStreams random,Func<MixedWorld,CityStructure,long> totalLandValue)
    {
        var graph=before.World.City!;
        var voxel=site.Construction[index];
        var handler=voxel.Callback!.HandlerId;
        var p=voxel.Offset;
        // One pass: the cells directly below/above and the source's per-floor
        // minimum state of those two floors. Offsets are unique per site.
        CityConstructionVoxel? below=null,above=null;
        int belowFloor=int.MaxValue,aboveFloor=int.MaxValue;
        foreach(var c in site.Construction)
        {
            if(c.Offset.Z==p.Z-1)
            {
                belowFloor=Math.Min(belowFloor,c.Cell.State);
                if(c.Offset.X==p.X && c.Offset.Y==p.Y) below=c;
            }
            else if(c.Offset.Z==p.Z+1)
            {
                aboveFloor=Math.Min(aboveFloor,c.Cell.State);
                if(c.Offset.X==p.X && c.Offset.Y==p.Y) above=c;
            }
        }
        var allowed=ConstructionLifecycle.CanProceed(clock.Time.IsWeekend,clock.Time.HourOfDay,voxel.Cell.State,
            below?.Cell.State,below==null?0:belowFloor,above?.Cell.State,above==null?0:aboveFloor);
        var cell=allowed ? ConstructionLifecycle.Progress(voxel.Cell,random["construction"].Next) : voxel.Cell;
        var action=cell.State<4 ? Schedule(clock,handler,ConstructionLifecycle.Delay(random["construction"].Next)) : null;
        var updated=site with {Revision=checked(site.Revision+1),Construction=site.Construction.SetItem(index,new(p,cell,action))};
        var complete=updated.Construction.All(c=>c.Cell.State==4);
        // Progress only: swap the one site instead of rebuilding the world. Any
        // other shape returns null and takes the complete path below.
        if(!complete && graph.WithProgress(site,updated) is {} progressed &&
            before.World.ReplaceCityProgress(before.World.Revision,progressed,site.Id) is {} progressedWorld)
            return new(progressedWorld,before.Accounts.Book(ConstructionBooking.None,progressedWorld.Revision,clock.Time,"cityConstructionProgress"));
        var state=graph.State;
        var nextId=before.World.Spatial.NextEntityId;
        StationGraph? stations=null;
        if(complete && graph.Profile.Structure(site.Definition).Kind==CityStructureKind.Stadium)
            return CompleteStadium(before,site,updated,clock,random);
        if(complete)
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
