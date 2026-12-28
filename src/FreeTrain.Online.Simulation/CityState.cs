// Canonical detached contracts from ExAV 883cf7d: LandPropertyVoxel, LandVoxel,
// PThreeDimStructure, VarHeightBuilding, HVStructure, ULV and SearchPlan.
// Original authors, LGPL-2.1-or-later. Detached lifecycle: CityConstruction.
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace FreeTrain.Online.Simulation;

public enum HalfSide { Back, Fore }
public static class CityHandlers
{
    public const string Heat = "city/heat";
    public const string Development = "city/development";
    public static string Subsidiary(long id) => "city/subsidiary/"+id.ToString(CultureInfo.InvariantCulture);
    public static string Construction(long id,Location offset) => string.Create(CultureInfo.InvariantCulture,
        $"city/construction/{id}/{offset.X}/{offset.Y}/{offset.Z}");
    public static bool IsConstruction(string handler) => handler.StartsWith("city/construction/",StringComparison.Ordinal);
    // Inverse of Subsidiary for canonical ids only.
    internal static bool TryParseSubsidiary(string handler,out long id)
    {
        id=0;
        return handler.StartsWith("city/subsidiary/",StringComparison.Ordinal) &&
            long.TryParse(handler.AsSpan("city/subsidiary/".Length),NumberStyles.None,CultureInfo.InvariantCulture,out id) &&
            Subsidiary(id)==handler;
    }
    // Inverse of Construction for canonical ids only; any other spelling is not a site cell.
    internal static bool TryParseConstruction(string handler,out long id,out Location offset)
    {
        id=0; offset=default;
        if(!IsConstruction(handler)) return false;
        var parts=handler.AsSpan("city/construction/".Length);
        Span<Range> ranges=stackalloc Range[5];
        if(parts.Split(ranges,'/')!=4 ||
            !long.TryParse(parts[ranges[0]],NumberStyles.None,CultureInfo.InvariantCulture,out id) ||
            !int.TryParse(parts[ranges[1]],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var x) ||
            !int.TryParse(parts[ranges[2]],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var y) ||
            !int.TryParse(parts[ranges[3]],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var z)) return false;
        offset=new(x,y,z);
        return Construction(id,offset)==handler;
    }
}
public sealed record CityHalf(DefinitionReference Definition, HalfSide Side, int Direction, int Color = 0);
public sealed record CityProperty(long Id, long Revision, Location Location);
public sealed record CityFenceHost(long Id, long Revision, Location Location);
public sealed record CityGround(long Id, long Revision, DefinitionReference Definition, Location Location,
    bool Owned, int Variant = 0);
// The subsidiary shares the structure's stable identity. P8 owns market lists,
// accounting/history and events; P7 retains the actual cumulative valuation inputs.
public sealed record CitySubsidiary(long MarketPrice, long TotalLandValue, ScheduledAction? Callback = null);
public sealed record CityConstructionVoxel(Location Offset, ConstructionCell Cell, ScheduledAction? Callback);
public enum CityConstructionCaller { LegacyPlayer, CatalogPlayer, Automated }
public sealed record CityStructure(long Id, long Revision, DefinitionReference Definition, Location Location,
    int Height, bool Owned, CitySubsidiary? Subsidiary,
    ImmutableArray<CityHalf> Halves, ImmutableArray<CityConstructionVoxel> Construction,
    CityConstructionCaller Caller = CityConstructionCaller.LegacyPlayer);
// Retain the initial half's population binding even after that half is removed.
// Listener edges remain exclusively in StationGraph; no station population copy.
public sealed record CityProducer(long OwnerId, DefinitionReference InitialDefinition, int InitialHeight);
// Voxel.setFence decorates one actual voxel, including Traffic/structures/terrain.
// A vacant site uses a real DummyVoxel spatial owner, not a parallel fence grid.
public sealed record CityFence(long HostOwnerId, Location Location, int Side, DefinitionReference Definition);
public enum CitySearchPhase { Start, SelectStruct1, SelectStruct2, FitPlace, Build, End }
public sealed record CitySelectedPlan(DefinitionReference Definition, Location Site, int SizeX, int SizeY,
    int Height, long Value, long FinalPrice);
public sealed record CitySearchPlan(long StationId, CitySearchPhase Phase, double Strength, int Budget,
    ImmutableArray<int> Work, Location? Scanning, CitySelectedPlan? Selected);
// A non-null ULV is observably stale in the source: its sampled values ARE state.
// Null results retry; dictionary indexes and sorted candidate pools are rebuildable.
public sealed record CityLandCache(Location Corner, int SizeX, int SizeY, long LandValue, long EntityValue);
public sealed record CityDevelopmentSettings(double StrengthDiffusion = 0.2, double PopulationPower = 1,
    int PopulationBase = 10, double PopulationScale = 0.1, double LandPriceScale = 1,
    double ReplacementFactor = 2.5, double MaximumPricePower = 0.2,
    float Alpha = 0.240f, float Diffusion = 0.99f, int UpdateFrequencyHours = 10,
    double LandValuePower = (double)0.3f, float BareConductivity = 0.80f, bool GrowthEnabled = true,
    bool CityRoads = false, bool BalancedGrowth = false)
{
    // CityRoads and BalancedGrowth (not ExAV, see CityRoads and CityChoice) are
    // off by default, so ExAV behaviour and saves from before them are unchanged.
    // A city that first becomes active in a live world, and the city of an
    // imported ExAV world, start with both on.
    public static CityDevelopmentSettings NewCity { get; } = new(CityRoads: true, BalancedGrowth: true);
    public void Validate()
    {
        if(new[]{StrengthDiffusion,PopulationPower,PopulationScale,LandPriceScale,ReplacementFactor,MaximumPricePower,
                LandValuePower,(double)Alpha,Diffusion,BareConductivity}.Any(v=>!double.IsFinite(v)) ||
            UpdateFrequencyHours<1 || MaximumPricePower==0 || !double.IsFinite(1/MaximumPricePower))
            throw new ArgumentException("Invalid city settings state.");
        // Representation only. CitySettings.Admit/Context perform P7-28's full
        // admission against the world; no finite value gets blanket runtime
        // approval from this check, nor an invented balance cap.
    }
}
public sealed record CityHeatState(int HorizontalSize, int VerticalSize, ImmutableArray<float> Q,
    ImmutableArray<float> Back, ImmutableArray<float> Rho)
{
    // Exact immutable buffer identities only; weak keys cannot retain old heat
    // states. Conductivity has a stricter contract than the two heat buffers.
    private static readonly ConditionalWeakTable<float[], object> FiniteBuffers = new();
    private static readonly ConditionalWeakTable<float[], object> ConductivityBuffers = new();
    private static void ValidateBuffer(ImmutableArray<float> buffer, bool conductivity)
    {
        var cache = conductivity ? ConductivityBuffers : FiniteBuffers;
        cache.GetValue(ImmutableCollectionsMarshal.AsArray(buffer)!, conductivity
            ? static values => Check(values, true) : static values => Check(values, false));

        static object Check(float[] values, bool conductivity)
        {
            foreach (var value in values)
                if (!float.IsFinite(value) || conductivity && value < 0)
                    throw new ArgumentException("Invalid city heat buffers.");
            return new object();
        }
    }
    // H-major, V-minor includes both border rows/columns. Never recreate retained
    // borders or the back buffer from current terrain during capture/restore.
    public int Index(int h,int v)
    {
        if(h<0 || h>HorizontalSize+1 || v<0 || v>VerticalSize+1) throw new ArgumentOutOfRangeException(nameof(h));
        return checked(h*(VerticalSize+2)+v);
    }
    public void Validate(WorldSpace space)
    {
        var n=checked((space.HorizontalSize+2)*(space.VerticalSize+2));
        if(HorizontalSize!=space.HorizontalSize || VerticalSize!=space.VerticalSize ||
            Q.IsDefault || Back.IsDefault || Rho.IsDefault || Q.Length!=n || Back.Length!=n || Rho.Length!=n)
            throw new ArgumentException("Invalid city heat buffers.");
        ValidateBuffer(Q, false); ValidateBuffer(Back, false); ValidateBuffer(Rho, true);
    }
    public static CityHeatState Empty(WorldSpace space, float bare = 0.80f)
    {
        var n=checked((space.HorizontalSize+2)*(space.VerticalSize+2));
        var rho=new float[n];
        for(var h=1;h<=space.HorizontalSize;h++) for(var v=1;v<=space.VerticalSize;v++) rho[h*(space.VerticalSize+2)+v]=bare;
        var result=new CityHeatState(space.HorizontalSize,space.VerticalSize,new float[n].ToImmutableArray(),new float[n].ToImmutableArray(),rho.ToImmutableArray());
        result.Validate(space); return result;
    }
}
public sealed record CityState(ImmutableArray<CityProperty> Properties, ImmutableArray<CityStructure> Structures,
    ImmutableArray<CityGround> Ground, ImmutableArray<CityProducer> Producers, ImmutableArray<CityFence> Fences,
    CityHeatState Heat, CityDevelopmentSettings Settings, ImmutableArray<CitySearchPlan> Plans,
    ImmutableArray<CityLandCache> LandCache, ImmutableArray<CityFenceHost> FenceHosts,
    ScheduledAction? HeatCallback = null, ScheduledAction? DevelopmentCallback = null);

public sealed class CityGraph
{
    public CityProfile Profile { get; }
    public CityState State { get; }
    // Id -> position in State.Structures. A progress successor keeps the order
    // and ids, so it shares this map and swaps only the array element.
    private readonly FrozenDictionary<long, int> structureIndex;
    private CityStructure? StructureOrNull(long id) => structureIndex.TryGetValue(id,out var i) ? State.Structures[i] : null;
    private readonly FrozenDictionary<long, CityGround> ground;
    private readonly FrozenDictionary<long, CityProperty> properties;
    // Owner id -> producer. Ids are validated distinct before it is built.
    private readonly FrozenDictionary<long, CityProducer> producers;
    private readonly FrozenDictionary<long,CityFenceHost> fenceHosts;
    private readonly FrozenDictionary<long,FrozenSet<CityFence>> fencesByOwner;
    public ImmutableArray<(long Id,long Revision)> Identities { get; }
    public CityGraph(CityProfile profile, CityState state)
    {
        ArgumentNullException.ThrowIfNull(profile); ArgumentNullException.ThrowIfNull(state);
        Profile=profile; State=state;
        if(state.Properties.IsDefault || state.Structures.IsDefault || state.Ground.IsDefault || state.Producers.IsDefault ||
            state.Fences.IsDefault || state.Plans.IsDefault || state.LandCache.IsDefault || state.FenceHosts.IsDefault || state.Heat==null || state.Settings==null ||
            state.Properties.Any(p=>p==null) || state.Structures.Any(s=>s==null) || state.Ground.Any(g=>g==null) || state.FenceHosts.Any(f=>f==null))
            throw new ArgumentException("Incomplete city graph.");
        state.Settings.Validate();
        Callbacks=CollectCallbacks(state);
        Identities=state.Properties.Select(p=>(p.Id,p.Revision)).Concat(state.Structures.Select(s=>(s.Id,s.Revision)))
            .Concat(state.Ground.Select(g=>(g.Id,g.Revision))).Concat(state.FenceHosts.Select(f=>(f.Id,f.Revision))).ToImmutableArray();
        if(Identities.Length>SpatialIndex.MaximumOccupiedCells || Identities.Any(i=>i.Id<1||i.Revision<0) ||
            Identities.Select(i=>i.Id).Distinct().Count()!=Identities.Length)
            throw new ArgumentException("Invalid city identity graph.");
        structureIndex=state.Structures.Select((s,i)=>(s.Id,i)).ToFrozenDictionary(p=>p.Id,p=>p.i);
        structureOwners=new SpatialEntity?[state.Structures.Length]; ground=state.Ground.ToFrozenDictionary(g=>g.Id);
        properties=state.Properties.ToFrozenDictionary(p=>p.Id);
        fenceHosts=state.FenceHosts.ToFrozenDictionary(f=>f.Id);
        foreach(var s in state.Structures) ValidateStructure(s);
        foreach(var g in state.Ground)
        {
            var d=profile.GroundDefinition(g.Definition);
            if(d.Handler is not ("land-0d" or "rice" or "vinyl") || g.Variant<0 ||
                d.Handler=="land-0d" && g.Variant!=0 || d.Handler=="rice" && g.Variant>8 || d.Handler=="vinyl" && g.Variant>2)
                throw new ArgumentException("Invalid realized city ground.");
        }
        if(state.Producers.Any(p=>p==null || !IsProducer(p)) || state.Producers.Select(p=>p.OwnerId).Distinct().Count()!=state.Producers.Length)
            throw new ArgumentException("Invalid city producer reference/lifecycle.");
        producers=state.Producers.ToFrozenDictionary(p=>p.OwnerId);
        // Every population-bearing completed owner has exactly one producer.
        foreach(var s in state.Structures)
            if(s.Construction.IsEmpty && HasPopulation(s) != producers.ContainsKey(s.Id))
                throw new ArgumentException("Missing/unexpected completed city producer.");
        foreach(var g in state.Ground)
            if((profile.GroundDefinition(g.Definition).Population!=null) != producers.ContainsKey(g.Id))
                throw new ArgumentException("Missing/unexpected ground producer.");
        if(state.Fences.Any(f=>f==null || f.HostOwnerId<1 || f.Side is <0 or >3 ||
                profile.GroundDefinition(f.Definition).Handler!="fence" ||
                profile.Bindings.Single(b=>b.Reference==f.Definition).Implementation.EndsWith("FenceRemover",StringComparison.Ordinal)) ||
            state.Fences.Select(f=>(f.Location,f.Side)).Distinct().Count()!=state.Fences.Length)
            throw new ArgumentException("Invalid fence decoration.");
        fencesByOwner=state.Fences.GroupBy(f=>f.HostOwnerId).ToFrozenDictionary(g=>g.Key,g=>g.ToFrozenSet());
        foreach(var p in state.Plans)
        {
            if(p==null || p.StationId<1 || !Enum.IsDefined(p.Phase) || !double.IsFinite(p.Strength) || p.Budget<0 ||
                p.Work.IsDefault || p.Work.Length!=4 || p.Work.Any(i=>i<0) ||
                p.Phase is CitySearchPhase.SelectStruct1 or CitySearchPhase.SelectStruct2 or CitySearchPhase.FitPlace or CitySearchPhase.Build && p.Scanning==null ||
                p.Phase is CitySearchPhase.FitPlace or CitySearchPhase.Build && (p.Selected==null || p.Selected.Site!=p.Scanning))
                throw new ArgumentException("Invalid city search continuation.");
            if(p.Selected is {} plan)
            {
                if(plan.SizeX<1 || plan.SizeY<1 || plan.Height<1 || plan.Value<0 || plan.FinalPrice<0)
                    throw new ArgumentException("Invalid city selected plan.");
                if(profile.Structures.Any(d=>d.Reference==plan.Definition))
                {
                    var d=profile.Structure(plan.Definition); d.Price(plan.Height);
                    if(d.ComputerCannotBuild || d.Kind==CityStructureKind.Half || plan.SizeX!=d.SizeX || plan.SizeY!=d.SizeY ||
                        plan.Value!=d.Price(plan.Height) || plan.FinalPrice!=plan.Value)
                        throw new ArgumentException("Invalid selected structure definition.");
                }
                else
                {
                    var d=profile.GroundDefinition(plan.Definition);
                    // LandPlan sizes are Rand(4,2) per axis: 3..5.
                    const int low=CityDevelopment.LandAverageSize-CityDevelopment.LandFlexSize+1,high=CityDevelopment.LandAverageSize+CityDevelopment.LandFlexSize-1;
                    if(d.ComputerCannotBuild || plan.Height!=1 || plan.SizeX is <low or >high || plan.SizeY is <low or >high || plan.Value!=checked(d.Price*4) ||
                        plan.FinalPrice!=checked(d.Price*plan.SizeX*plan.SizeY))
                        throw new ArgumentException("Invalid selected ground definition.");
                }
            }
        }
        if(state.Plans.Select(p=>p.StationId).Distinct().Count()!=state.Plans.Length ||
            state.LandCache.Any(c=>c==null || c.SizeX<1 || c.SizeY<1 || c.LandValue<0 || c.EntityValue<0) ||
            state.LandCache.Select(c=>(c.Corner,c.SizeX,c.SizeY)).Distinct().Count()!=state.LandCache.Length)
            throw new ArgumentException("Invalid city search/cache graph.");
        foreach(var a in Callbacks) ValidateCallback(a);
        if(state.HeatCallback is {} heat && (heat.HandlerId!=CityHandlers.Heat || heat.Interval<=0) ||
            state.DevelopmentCallback is {} development && (development.HandlerId!=CityHandlers.Development || development.Interval<=0))
            throw new ArgumentException("Invalid city repeated timer binding.");
        if(Callbacks.Length>Clock.MaximumPending || Callbacks.Select(a=>a.HandlerId).Distinct().Count()!=Callbacks.Length ||
            Callbacks.Select(a=>a.Registration).Distinct().Count()!=Callbacks.Length || Callbacks.Select(a=>a.Order).Distinct().Count()!=Callbacks.Length)
            throw new ArgumentException("Duplicate city callback handles.");
    }
    private bool HasPopulation(CityStructure s) => Profile.Structure(s.Definition).Population!=null;
    private bool IsProducer(CityProducer p)
    {
        if(StructureOrNull(p.OwnerId) is {} s)
        {
            var d=Profile.Structure(p.InitialDefinition);
            return s.Construction.IsEmpty && d.Population!=null && p.InitialHeight>=d.MinimumHeight && p.InitialHeight<=d.MaximumHeight &&
                p.InitialDefinition==s.Definition && p.InitialHeight==s.Height;
        }
        return ground.TryGetValue(p.OwnerId,out var g) && p.InitialDefinition==g.Definition && p.InitialHeight==1 &&
            Profile.GroundDefinition(p.InitialDefinition).Population!=null;
    }
    private void ValidateStructure(CityStructure s)
    {
        var d=Profile.Structure(s.Definition); d.Price(s.Height);
        if(!Enum.IsDefined(s.Caller) || s.Halves.IsDefault || s.Construction.IsDefault || (d.Kind==CityStructureKind.Half) != !s.Halves.IsEmpty ||
            s.Halves.Length>2 || s.Subsidiary is {} sub && (sub.MarketPrice<0 || sub.TotalLandValue<0))
            throw new ArgumentException("Invalid city structure payload.");
        if(!s.Halves.IsEmpty)
        {
            if(!s.Owned || s.Halves.Any(h=>h==null || !Enum.IsDefined(h.Side) || h.Direction is <0 or >7 || h.Direction%2!=0 || h.Color<0 ||
                    Profile.Structure(h.Definition).Kind!=CityStructureKind.Half ||
                    !Profile.Structure(h.Definition).HalfVariants.Contains(new(h.Direction,(int)h.Side,h.Color))) ||
                s.Halves.Select(h=>h.Side).Distinct().Count()!=s.Halves.Length || s.Halves.Select(h=>h.Direction%4).Distinct().Count()!=1 ||
                !s.Construction.IsEmpty)
                throw new ArgumentException("Invalid half sharing axis/side.");
        }
        if(!s.Construction.IsEmpty)
        {
            var offsets=d.Footprint(s.Height).Members.Select(m=>m.Offset).ToHashSet();
            if(s.Owned || s.Subsidiary!=null || s.Construction.Length!=offsets.Count ||
                s.Construction.Any(c=>c==null || c.Cell==null || c.Cell.State is <0 or >4 || c.Cell.Ground is <0 or >6 ||
                    c.Cell.NeedsDoor && c.Offset.X==0 && c.Offset.Y==d.SizeY-1 ||
                    !offsets.Remove(c.Offset) || (c.Cell.State<4)!=(c.Callback!=null) || c.Callback is {} a && a.Interval!=0) ||
                offsets.Count!=0 || s.Construction.All(c=>c.Cell.State==4))
                throw new ArgumentException("Invalid city construction cells/ownership.");
        }
        // P8-17: a StadiumStructure is a PThreeDimStructure, not a Commercial
        // company: always owned, no subsidiary. Only its own legacy
        // FixedSizeStructController builds it (ECON-D026).
        else if(d.Kind==CityStructureKind.Stadium ? s.Subsidiary!=null || !s.Owned : s.Subsidiary==null)
            throw new ArgumentException("Completed city structure requires subsidiary inputs.");
        if(d.Kind==CityStructureKind.Stadium && s.Caller!=CityConstructionCaller.LegacyPlayer)
            throw new ArgumentException("Stadium requires its own placement caller.");
        if(s.Construction.Any(c=>c.Callback is {} a && a.HandlerId!=CityHandlers.Construction(s.Id,c.Offset)) ||
            s.Subsidiary?.Callback is {} subCallback && (subCallback.HandlerId!=CityHandlers.Subsidiary(s.Id) || subCallback.Interval!=0))
            throw new ArgumentException("Invalid city owner callback binding.");
    }
    public bool IsSpatialOwner(long id) => structureIndex.ContainsKey(id)||ground.ContainsKey(id)||properties.ContainsKey(id)||fenceHosts.ContainsKey(id);
    // Indexed lookups keep LINQ Single's failure for a missing element.
    private CityProducer Producer(long ownerId) => producers.TryGetValue(ownerId,out var p) ? p : throw NoMatch();
    private static InvalidOperationException NoMatch() => new("Sequence contains no matching element");
    internal bool ContainsFence(CityFence fence) => fencesByOwner.GetValueOrDefault(fence.HostOwnerId)?.Contains(fence) == true;
    internal bool IsFenceHost(long id) => fenceHosts.ContainsKey(id);
    // DevelopmentAlgorithm.onStationRemoved: the removed station's plan goes
    // in the same successor. A rebuilt station gets a new identity and plan.
    internal CityGraph WithoutSearchPlan(long stationId) => State.Plans.Any(p=>p.StationId==stationId)
        ? new(Profile,State with {Plans=State.Plans.Where(p=>p.StationId!=stationId).ToImmutableArray()}) : this;
    internal CityGraph ReclaimFenceHosts(IEnumerable<long> ids)
    {
        var reclaimed = ids.Where(IsFenceHost).ToHashSet();
        return reclaimed.Count == 0 ? this : new(Profile, CityConstruction.Without(State, reclaimed));
    }
    public CityStructure Structure(long id) => StructureOrNull(id) ?? throw new ArgumentException("Unknown city structure.");
    internal CityStructure? TryStructure(long id) => StructureOrNull(id);
    public Population ProducerPopulation(long ownerId)
    {
        var p=Producer(ownerId);
        return structureIndex.ContainsKey(ownerId) ? Profile.Structure(p.InitialDefinition).PopulationAt(p.InitialHeight)! :
            Profile.GroundDefinition(p.InitialDefinition).Population!;
    }
    public long StructurePrice(CityStructure s) => s.Halves.IsEmpty ? Profile.Structure(s.Definition).Price(s.Height) :
        s.Halves.Aggregate(0L,(sum,h)=>checked(sum+Profile.Structure(h.Definition).UnitPrice));
    // Pure in the immutable graph: a structure's owner is derived once and
    // shared by the repeated world/successor checks (every train move validates
    // the city). Indexed like State.Structures; a racing write stores an equal
    // value. A progress successor inherits every slot but the changed site's.
    private readonly SpatialEntity?[] structureOwners;
    public SpatialEntity SpatialOwner(long id)
    {
        if(!structureIndex.TryGetValue(id,out var index)) return DeriveSpatialOwner(id);
        return structureOwners[index] ??= DeriveSpatialOwner(id);
    }
    private SpatialEntity DeriveSpatialOwner(long id)
    {
        if(StructureOrNull(id) is {} s)
        {
            var d=Profile.Structure(s.Definition);
            // PThreeDimStructure.entityValue is the declared price for a stadium.
            var value=s.Construction.IsEmpty ? d.Kind is CityStructureKind.Variable or CityStructureKind.Stadium ? StructurePrice(s) : s.Subsidiary!.MarketPrice : 0;
            return new(id,s.Revision,s.Definition,s.Location,d.Footprint(s.Height),s.Owned,false,value);
        }
        if(ground.TryGetValue(id,out var g)) return new(id,g.Revision,g.Definition,g.Location,CityFootprints.Box(1,1,1,true),
            g.Owned,true,Profile.GroundDefinition(g.Definition).Price);
        if(fenceHosts.TryGetValue(id,out var f)) return new(id,f.Revision,Profile.FenceHostDefinition,f.Location,
            CityFootprints.Box(1,1,1,true),true,true,0);
        var p=properties.TryGetValue(id,out var property) ? property : throw NoMatch();
        return new(id,p.Revision,Profile.PropertyDefinition,p.Location,CityFootprints.Box(1,1,1,false),true,true,0);
    }
    // Computed once per immutable graph (it was recomputed on every access).
    public ImmutableArray<ScheduledAction> Callbacks { get; }
    private static ImmutableArray<ScheduledAction> CollectCallbacks(CityState state) => state.Structures.SelectMany(s=>s.Construction.Where(c=>c.Callback!=null).Select(c=>c.Callback!))
        .Concat(state.Structures.Where(s=>s.Subsidiary?.Callback!=null).Select(s=>s.Subsidiary!.Callback!))
        .Concat(new[]{state.HeatCallback,state.DevelopmentCallback}.OfType<ScheduledAction>()).ToImmutableArray();
    private static void ValidateCallback(ScheduledAction a)
    {
        if(a.Registration<0 || a.Order<a.Registration || a.DueMinute<0 || a.DueMinute>GameTime.MaximumMinute || a.Interval<0 ||
            a.Interval>GameTime.MaximumMinute || string.IsNullOrWhiteSpace(a.HandlerId)) throw new ArgumentException("Invalid city callback.");
    }
    internal void ValidateWorld(MixedWorld world)
    {
        if(world.Profile.City!=Profile) throw new ArgumentException("City profile mismatch.");
        State.Heat.Validate(world.Terrain.Space);
        var entities=world.Spatial.Entities.ToDictionary(e=>e.Id);
        var reserved=(world.Stations?.Identities.Select(i=>i.Id) ?? []).Concat(world.Fleet?.Identities.Select(i=>i.Id) ?? [])
            .Concat(world.Terrain.Spatial.Entities.Select(e=>e.Id)).ToHashSet();
        foreach(var (id,_) in Identities)
            if(id>=world.Spatial.NextEntityId || reserved.Contains(id) || !entities.TryGetValue(id,out var e) || !MatchesOwner(world,e))
                throw new ArgumentException("Invalid city spatial owner.");
        foreach(var f in State.Fences)
            if(world.Spatial.At(f.Location).Entity?.Id!=f.HostOwnerId) throw new ArgumentException("Dangling fence voxel host.");
        foreach(var p in State.Plans)
        {
            // Start may hold the source's initial default (0,0,0) or a stale
            // pick; later phases passed the inside-world gate.
            if(world.Stations==null || !world.Stations.Buildings.Any(b=>b.Id==p.StationId) ||
                p.Phase!=CitySearchPhase.Start && p.Scanning==null ||
                p.Scanning is {} scan && !world.Terrain.Space.ContainsVoxel(scan) &&
                    (p.Phase!=CitySearchPhase.Start || scan!=CityDevelopmentSearch.InitialScanning))
                throw new ArgumentException("Dangling city search station/site.");
            // A selected cube may leave the world: FitPlace rejects it by its
            // corner test, and a tall plan passes that test (CITY-D022).
            if(p.Selected is {} plan && !world.Terrain.Space.ContainsVoxel(plan.Site))
                throw new ArgumentException("Selected city plan outside world.");
        }
        foreach(var c in State.LandCache)
            if(new Cube(c.Corner,c.SizeX,c.SizeY,1).Locations().Any(l=>!world.Terrain.Space.ContainsVoxel(l)))
                throw new ArgumentException("City cache outside world.");
        foreach(var listener in world.Stations?.Listeners ?? [])
        {
            if(!IsSpatialOwner(listener.ProviderId))
            {
                if(listener.Provider?.Input != null && listener.Provider.Input != "controlled")
                    throw new ArgumentException("City provider requires an actual city owner.");
                continue;
            }
            var producer=producers.GetValueOrDefault(listener.ProviderId);
            if(producer==null || listener.Provider is not {} provider)
                throw new ArgumentException("City listener requires completed producer.");
            if(StructureOrNull(producer.OwnerId) is {} host && Profile.Structure(host.Definition).Kind==CityStructureKind.Stadium)
            {
                // The special listener carries the stadium's PopulationImpl
                // populs/enters (StadiumState Base/Entering) and nothing else.
                var stadium=world.Economy?.State.Stadiums.FirstOrDefault(x=>x.OwnerId==host.Id)
                    ?? throw new ArgumentException("Stadium listener requires its stadium state.");
                if(provider.Input!=StadiumInput || !provider.Special || provider.LandValue!=0 || provider.XYSize!=1 || provider.ZSize!=1 ||
                    !SamePopulation(provider.Population,StadiumProvider(stadium.Base,stadium.Entering).Population))
                    throw new ArgumentException("Stadium listener content/lifecycle mismatch.");
                continue;
            }
            var expected=Provider(producer.OwnerId,provider.LandValue);
            if(provider.Input!=expected.Input || provider.Special || provider.XYSize!=expected.XYSize || provider.ZSize!=expected.ZSize ||
                !SamePopulation(provider.Population,expected.Population))
                throw new ArgumentException("City listener content/lifecycle mismatch.");
        }
        ValidateStadiums(world);
    }
    // P8-17: a completed stadium exists only with its stadium state and its
    // special listener (StadiumStructure's constructor creates both).
    private void ValidateStadiums(MixedWorld world)
    {
        foreach(var s in State.Structures)
            if(s.Construction.IsEmpty && Profile.Structure(s.Definition).Kind==CityStructureKind.Stadium &&
                (world.Economy?.State.Stadiums.Any(x=>x.OwnerId==s.Id)!=true || world.Stations?.Listeners.Any(l=>l.ProviderId==s.Id)!=true))
                throw new ArgumentException("Stadium requires its stadium state and special listener.");
    }
    internal CityGraph WithSpatialRevisions(IEnumerable<SpatialEntity> entities)
    {
        var revisions=entities.Where(e=>IsSpatialOwner(e.Id)).ToDictionary(e=>e.Id,e=>e.Revision);
        return new(Profile,State with {
            Structures=State.Structures.Select(s=>s with {Revision=revisions[s.Id]}).ToImmutableArray(),
            Ground=State.Ground.Select(s=>s with {Revision=revisions[s.Id]}).ToImmutableArray(),
            Properties=State.Properties.Select(s=>s with {Revision=revisions[s.Id]}).ToImmutableArray(),
            FenceHosts=State.FenceHosts.Select(s=>s with {Revision=revisions[s.Id]}).ToImmutableArray()});
    }
    // SpecialStationListenerImpl: reach 20 and an uncapped share, with no land
    // value or size factor (both are ignored for a special provider).
    public const string StadiumInput="city-stadium";
    public static StationProvider StadiumProvider(int outgoing,int entering) =>
        new(new("StadiumPopulation",Base:outgoing,Entering:entering),0,1,1,true,StadiumInput);
    public bool IsStadium(long ownerId) => StructureOrNull(ownerId) is {} s && Profile.Structure(s.Definition).Kind==CityStructureKind.Stadium;
    public StationProvider Provider(long ownerId,int actualLandValue)
    {
        if(IsStadium(ownerId)) return StadiumProvider(StadiumState.BaseAudience,StadiumState.BaseAudience);
        var producer=Producer(ownerId);
        var structure=StructureOrNull(ownerId);
        var definition=structure==null ? null : Profile.Structure(producer.InitialDefinition);
        var kind=definition==null ? "city-ground" : "city-"+definition.Kind.ToString().ToLowerInvariant();
        return new(ProducerPopulation(ownerId),actualLandValue,definition==null ? 1 : definition.Area,
            structure==null || definition?.Kind==CityStructureKind.Half ? 1 : producer.InitialHeight,false,kind);
    }
    private static bool SamePopulation(Population a,Population b) => a.Kind==b.Kind && a.Base==b.Base && a.Factor==b.Factor && a.Entering==b.Entering &&
        (a.Children.IsDefault ? [] : a.Children).Length==(b.Children.IsDefault ? [] : b.Children).Length &&
        (a.Children.IsDefault ? [] : a.Children).Zip(b.Children.IsDefault ? [] : b.Children).All(p=>SamePopulation(p.First,p.Second)) &&
        (a.Tables.IsDefault ? [] : a.Tables).Length==(b.Tables.IsDefault ? [] : b.Tables).Length &&
        (a.Tables.IsDefault ? [] : a.Tables).Zip(b.Tables.IsDefault ? [] : b.Tables).All(p=>p.First.SequenceEqual(p.Second));
    internal void ValidateSuccessor(CityGraph previous,long allocator)
    {
        if(Profile!=previous.Profile) throw new ArgumentException("City profile changed.");
        var old=previous.Identities.ToDictionary(i=>i.Id,i=>i.Revision);
        foreach(var (id,revision) in Identities)
            ValidateSuccessorIdentity(previous,id,revision,old.TryGetValue(id,out var rev) ? rev : null,allocator);
    }
    private void ValidateSuccessorIdentity(CityGraph previous,long id,long revision,long? before,long allocator)
    {
        if(before is not {} rev)
        { if(id<allocator || revision!=0) throw new ArgumentException("Reused city identity."); }
        else if(revision!=rev && revision!=checked(rev+1)) throw new ArgumentException("Invalid city revision.");
        else if(previous.structureIndex.ContainsKey(id)!=structureIndex.ContainsKey(id) || previous.ground.ContainsKey(id)!=ground.ContainsKey(id) ||
            previous.properties.ContainsKey(id)!=properties.ContainsKey(id) || previous.fenceHosts.ContainsKey(id)!=fenceHosts.ContainsKey(id) ||
            previous.SpatialOwner(id) is var a && SpatialOwner(id) is var b && (a.Definition!=b.Definition || a.Anchor!=b.Anchor) ||
            StructureOrNull(id) is {} s && (s.Height!=previous.StructureOrNull(id)!.Height || s.Caller!=previous.StructureOrNull(id)!.Caller))
            throw new ArgumentException("City owner kind cannot change.");
        else if(revision==rev && !SamePayload(previous,id)) throw new ArgumentException("Changed city payload requires revision.");
        if(before!=null && previous.producers.GetValueOrDefault(id) is {} p &&
            producers.GetValueOrDefault(id)!=p)
            throw new ArgumentException("Initial city population snapshot cannot change.");
    }
    // The world's entity for a city identity is exactly its derived owner, and
    // no railway payload sits in its footprint.
    private bool MatchesOwner(MixedWorld world,SpatialEntity e)
    {
        var expected=SpatialOwner(e.Id);
        return e with {Footprint=expected.Footprint}==expected &&
            (ReferenceEquals(e.Footprint,expected.Footprint) || e.Footprint.Members.ToHashSet().SetEquals(expected.Footprint.Members)) &&
            !e.Footprint.At(e.Anchor).Any(c=>world.At(c.Position)!=null);
    }

    // C2 progress successor (city construction performance step 4). A construction
    // progress tick changes ONE site's cells, its revision and at most one cell
    // callback; footprint, value, ownership, producers and listeners are fixed.
    // Returns null whenever that shape does not hold; the caller then takes the
    // complete constructor/Replace path, which keeps every failure as before.
    internal CityGraph? WithProgress(CityStructure site,CityStructure updated)
    {
        if(!structureIndex.TryGetValue(site.Id,out var index) || !ReferenceEquals(State.Structures[index],site) ||
            updated.Id!=site.Id || site.Construction.IsEmpty || updated.Construction.IsEmpty ||
            updated.Construction.Length!=site.Construction.Length ||
            updated with {Revision=site.Revision,Construction=site.Construction}!=site)
            return null;
        var changed=-1;
        for(var k=0;k<site.Construction.Length;k++)
        {
            if(ReferenceEquals(site.Construction[k],updated.Construction[k])) continue;
            if(changed>=0 || site.Construction[k].Offset!=updated.Construction[k].Offset) return null;
            changed=k;
        }
        if(changed<0 || site.Construction[changed].Callback is not {} old) return null;
        var position=-1;
        for(var i=0;i<Callbacks.Length;i++) if(ReferenceEquals(Callbacks[i],old)) { position=i; break; }
        if(position<0) return null;
        var callback=updated.Construction[changed].Callback;
        if(callback!=null && callback.HandlerId!=old.HandlerId) return null;
        // The checks the complete constructor applies to what changed.
        if(updated.Revision<0) throw new ArgumentException("Invalid city identity graph.");
        ValidateStructure(updated);
        if(callback!=null)
        {
            ValidateCallback(callback);
            for(var i=0;i<Callbacks.Length;i++)
                if(i!=position && (Callbacks[i].Registration==callback.Registration || Callbacks[i].Order==callback.Order))
                    throw new ArgumentException("Duplicate city callback handles.");
        }
        return new(this,index,updated,callback==null ? Callbacks.RemoveAt(position) : Callbacks.SetItem(position,callback));
    }
    private CityGraph(CityGraph previous,int index,CityStructure updated,ImmutableArray<ScheduledAction> callbacks)
    {
        Profile=previous.Profile;
        State=previous.State with {Structures=previous.State.Structures.SetItem(index,updated)};
        Identities=previous.Identities.SetItem(previous.State.Properties.Length+index,(updated.Id,updated.Revision));
        Callbacks=callbacks;
        structureIndex=previous.structureIndex; ground=previous.ground; properties=previous.properties;
        fenceHosts=previous.fenceHosts; fencesByOwner=previous.fencesByOwner; producers=previous.producers;
        structureOwners=(SpatialEntity?[])previous.structureOwners.Clone();
        structureOwners[index]=null;
    }
    // The world/successor checks of one changed identity (see WithProgress).
    internal void ValidateProgress(CityGraph previous,MixedWorld world,SpatialEntity entity)
    {
        var id=entity.Id;
        var before=previous.Identities[previous.State.Properties.Length+previous.structureIndex[id]];
        ValidateSuccessorIdentity(previous,id,StructureOrNull(id)!.Revision,before.Revision,0);
        if(!MatchesOwner(world,entity)) throw new ArgumentException("Invalid city spatial owner.");
    }
    private bool SamePayload(CityGraph before,long id)
    {
        var a=before.StructureOrNull(id);var b=StructureOrNull(id);
        return (a==null ? b==null : b!=null && a with {Halves=b.Halves,Construction=b.Construction}==b &&
                a.Halves.SequenceEqual(b.Halves) && a.Construction.SequenceEqual(b.Construction)) &&
            before.properties.GetValueOrDefault(id)==properties.GetValueOrDefault(id) &&
            before.ground.GetValueOrDefault(id)==ground.GetValueOrDefault(id) &&
            before.fenceHosts.GetValueOrDefault(id)==fenceHosts.GetValueOrDefault(id) &&
            before.producers.GetValueOrDefault(id)==producers.GetValueOrDefault(id) &&
            SameFences(before,id);
    }
    internal bool SameFences(CityGraph? before,long id)
    {
        if(ReferenceEquals(this,before) || before?.State.Fences==State.Fences) return true;
        var previous=before?.fencesByOwner.GetValueOrDefault(id);
        var current=fencesByOwner.GetValueOrDefault(id);
        if(ReferenceEquals(previous,current)) return true; // includes two empty memberships
        return previous!=null && current!=null && previous.Count==current.Count && previous.SetEquals(current);
    }
    public static CityGraph Empty(CityProfile profile,WorldSpace space) => new(profile,new([],[],[],[],[],CityHeatState.Empty(space),new(),[],[],[]));
}

// Detached continuation envelope: use the existing world-local queue/random bank,
// never independent static RNGs or a second scheduler. CityConstruction dispatches sites.
public sealed class CityCandidate
{
    public MixedConstructionState Construction { get; }
    public ClockState Clock { get; }
    public RandomStreamsState Random { get; }
    public CityCandidate(MixedConstructionState construction,ClockState clock,RandomStreamsState random)
    {
        _=construction.World.City ?? throw new ArgumentException("Missing city graph.");
        DetachedQueue.Validate(construction,clock,random);
        Construction=construction; Clock=clock; Random=random;
    }
}

// Queue membership shared by detached city and economy candidates: railway
// construction, deployed trains, station timers, city and economy callbacks.
internal static class DetachedQueue
{
    internal static void Validate(MixedConstructionState construction,ClockState clock,RandomStreamsState random)
    {
        var callbacks=construction.World.City?.Callbacks ?? [];
        // P8-04: economy callbacks share the queue; each must be registered.
        var economy=construction.World.Economy?.Callbacks ?? [];
        if(callbacks.Where(a=>a.HandlerId.StartsWith("city/construction/",StringComparison.Ordinal))
                .Any(a=>a.DueMinute-clock.AbsoluteMinute>119))
            throw new ArgumentException("City schedule capacity exceeded.");
        if(!callbacks.IsEmpty || !economy.IsEmpty)
        {
            // One hash set instead of a linear Contains per callback. The struct
            // enumerator keeps the default-array failure a NullReferenceException.
            var pending=new HashSet<ScheduledAction>(clock.Pending.Length);
            foreach(var a in clock.Pending) pending.Add(a);
            if(callbacks.Any(a=>!pending.Contains(a))) throw new ArgumentException("Missing city callback registration.");
            if(economy.Any(a=>!pending.Contains(a))) throw new ArgumentException("Missing economy callback registration.");
        }
        var railway=StationaryConstruction.Bindings(construction.World).Keys.ToHashSet(StringComparer.Ordinal);
        if(clock.Pending.Any(a=>railway.Contains(a.HandlerId) && (a.Interval!=0 || a.DueMinute-clock.AbsoluteMinute>119)))
            throw new ArgumentException("Invalid railway construction schedule in city candidate.");
        var trains=(construction.World.Fleet?.Trains ?? []).Where(t=>t.State!=TrainOperationalState.Unplaced).Select(t=>MixedSessionState.TrainHandler(t.Id)).ToArray();
        var trainSet=trains.ToHashSet(StringComparer.Ordinal);
        if(clock.Pending.Any(a=>trainSet.Contains(a.HandlerId) && a.Interval!=0))
            throw new ArgumentException("Invalid city train callback interval.");
        var station=StationLifecycle.Timers(construction.World.Stations);
        var expected=railway.Concat(trains).Concat(station.Select(a=>a.HandlerId)).Concat(callbacks.Select(a=>a.HandlerId)).Concat(economy.Select(a=>a.HandlerId)).ToArray();
        if(expected.Distinct(StringComparer.Ordinal).Count()!=expected.Length || clock.Pending.IsDefault ||
            clock.Pending.Length!=expected.Length || clock.Pending.Select(a=>a.HandlerId).Distinct(StringComparer.Ordinal).Count()!=expected.Length)
            throw new ArgumentException("Invalid detached city queue membership.");
        // Every pending handler must be one of the expected (distinct) ones:
        // a set lookup instead of a no-op closure per handler.
        var bound=new HashSet<string>(expected,StringComparer.Ordinal);
        Action noop=()=>{};
        Simulation.Clock.Restore(clock,null,id=>bound.Contains(id) ? noop : null); RandomStreams.Restore(random);
        StationLifecycle.Validate(construction.World.Stations,clock);
        if(construction.Accounts.Transactions.Any(t=>t.AbsoluteMinute>clock.AbsoluteMinute) ||
            construction.World.Fleet?.Trains.Any(t=>t.PurchaseMinute>clock.AbsoluteMinute)==true)
            throw new ArgumentException("City booking is newer than clock.");
    }
}
