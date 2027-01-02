// Stable ExAV 883cf7d/trunk: structure/land/road contributions and subsidiary inputs.
// Original authors, LGPL-2.1-or-later. No desktop types or mutable catalog state.
using System.Collections.Frozen;
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

// Stadium (P8-17): the soccer stadium plug-in's anonymous StructureContributionImpl,
// a FixedSizeStructureContribution built only by its own special-structure tool.
public enum CityStructureKind { Fixed, Variable, Half, Stadium }
// Immutable origin boxes shared across graphs, so a re-derived city owner keeps
// the same Footprint instance (identity is only ever a shortcut for equality).
// Keys are bounded by the catalog's sizes and heights.
internal static class CityFootprints
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int X,int Y,int Z,bool Transparent),Footprint> Boxes = new();
    public static Footprint Box(int x,int y,int z,bool transparent) => Boxes.GetOrAdd((x,y,z,transparent),
        static k => Footprint.Box(new(new(0,0,0),k.X,k.Y,k.Z),k.Transparent));
}
public sealed record CityContentBinding(DefinitionReference Reference, string SourceType, string Implementation,
    string Handler, bool ComputerCannotBuild, bool PlayerCannotBuild);
public sealed record CityHalfVariant(int Direction, int Side, int Color);
public sealed record CityStructureDefinition(DefinitionReference Reference, CityStructureKind Kind, string Name,
    int SizeX, int SizeY, int MinimumHeight, int MaximumHeight, long UnitPrice, Population? Population,
    bool ComputerCannotBuild, ImmutableArray<CityHalfVariant> HalfVariants = default, int Capacity = 0)
{
    public int Area => checked(SizeX * SizeY);
    public long PricePerArea => Kind==CityStructureKind.Half ? checked(UnitPrice*2) : UnitPrice / Area; // Source integral division before double exposure.
    public long Price(int height)
    {
        if (height < MinimumHeight || height > MaximumHeight) throw new ArgumentException("Invalid city height.");
        return Kind == CityStructureKind.Variable ? checked(UnitPrice * height) : UnitPrice;
    }
    public Footprint Footprint(int height)
    {
        Price(height);
        // HalfDividedVoxel occupies ONE full storage cell regardless of visual height.
        return CityFootprints.Box(SizeX,SizeY,Kind == CityStructureKind.Half ? 1 : height,false);
    }
    public Population? PopulationAt(int height) => Population == null ? null : Kind == CityStructureKind.Variable
        ? new("MultiplierPopulation",Factor:height,Children:[Population]) : Population;
}
public sealed record CityRoadDefinition(DefinitionReference Reference, string Style, string Sidewalk, int Lanes)
{
    // Existing Traffic slots use eight-heading bits; source art uses four bits.
    public static int Edges(int sourceMask)
    {
        if(sourceMask is <1 or >15) throw new ArgumentException("Invalid source road mask.");
        return (sourceMask&1) | (sourceMask&2)<<1 | (sourceMask&4)<<2 | (sourceMask&8)<<3;
    }
    public static int SourceMask(int edges)
    {
        if(edges<1 || (edges&~0x55)!=0) throw new ArgumentException("Invalid cardinal road edges.");
        return (edges&1) | (edges&4)>>1 | (edges&16)>>2 | (edges&64)>>3;
    }
}
// Retired into core from ExAV 2.1.1.12 plugin jp.co.tripod.chiname.lib ("Pedestrian Crossings" / 横断歩道)
// by C477@2両目 (plugins/jp.co.tripod.chiname.lib/src/RoadAccessory and DummyCars), LGPL-2.1-or-later.
// Stable ExAV declares no instances: the cars are the port-original set (STRETCH-ROAD-CARS)
// and the road accessories come from optional packs. Both bind the Traffic accessory slot.
public sealed record CityRoadExtension(string SourceType, ImmutableArray<DefinitionReference> Definitions)
{
    public static RailwayHandler Handler(string sourceType) => sourceType switch
    {
        "DummyCar" => RailwayHandler.DummyCar,
        "roadAccessory" => RailwayHandler.RoadAccessory,
        _ => throw new ArgumentException("Invalid road extension registration.")
    };
}
public sealed record CityGroundDefinition(DefinitionReference Reference, string Handler, long Price,
    int GridX, int GridY, Population? Population, bool ComputerCannotBuild, ImmutableArray<DefinitionReference> Selections = default);

public sealed class CityProfile
{
    public ImmutableArray<TerrainPack> Packs { get; }
    public ImmutableArray<CityContentBinding> Bindings { get; }
    public ImmutableArray<CityStructureDefinition> Structures { get; }
    public ImmutableArray<CityRoadDefinition> Roads { get; }
    public ImmutableArray<CityGroundDefinition> Ground { get; }
    public ImmutableArray<CityRoadExtension> RoadExtensions { get; }
    public DefinitionReference PropertyDefinition { get; }
    public DefinitionReference FenceHostDefinition { get; }
    private readonly FrozenDictionary<DefinitionReference, CityStructureDefinition> structures;
    private readonly FrozenDictionary<DefinitionReference, CityGroundDefinition> ground;
    private readonly FrozenDictionary<DefinitionReference, CityRoadDefinition> roads;
    private readonly FrozenDictionary<DefinitionReference, CityContentBinding> bindings;
    /// <summary>The binding of <paramref name="reference"/>; a composed profile holds tens of thousands.</summary>
    public CityContentBinding Binding(DefinitionReference reference) => bindings.TryGetValue(reference, out var b)
        ? b : throw new InvalidOperationException("Unavailable city binding.");
    /// <summary>Upper bound on city bindings across every composed pack (AdditionalPluginSet alone binds about 25,300).</summary>
    public const int MaximumBindings = 65536;
    /// <param name="systemPackId">The pack owning the port's <c>system:</c> definitions (the bundled pack);
    /// defaults to the only pack of a single-pack profile.</param>
    public CityProfile(IEnumerable<TerrainPack> packs, IEnumerable<CityContentBinding> bindings,
        IEnumerable<CityStructureDefinition> structures, IEnumerable<CityRoadDefinition> roads,
        IEnumerable<CityGroundDefinition> ground, IEnumerable<CityRoadExtension>? roadExtensions = null, string? systemPackId = null)
    {
        Packs=packs.ToImmutableArray(); Bindings=bindings.ToImmutableArray(); Structures=structures.ToImmutableArray();
        Roads=roads.ToImmutableArray(); Ground=ground.ToImmutableArray();
        RoadExtensions=(roadExtensions ?? []).ToImmutableArray();
        if (Packs.IsEmpty || Packs.Any(p => p == null || string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Version)) ||
            Packs.Select(p=>p.Id).Distinct().Count()!=Packs.Length ||
            Bindings.Length>MaximumBindings || Bindings.Any(b=>b == null || b.Reference == null || string.IsNullOrWhiteSpace(b.SourceType) ||
                string.IsNullOrWhiteSpace(b.Handler)) || Bindings.Select(b=>b.Reference).Distinct().Count()!=Bindings.Length)
            throw new ArgumentException("Invalid city content graph.");
        foreach(var b in Bindings) { b.Reference.Validate(); if(!Packs.Any(p=>p.Id==b.Reference.PackId)) throw new ArgumentException("Missing city pack."); }
        var refs=Bindings.Select(b=>b.Reference).ToHashSet();
        var source=Bindings.ToDictionary(b=>b.Reference);
        if(Structures.Any(d=>d == null || !refs.Contains(d.Reference) || !Enum.IsDefined(d.Kind) ||
                string.IsNullOrWhiteSpace(d.Name) ||
                d.SizeX is <1 or >32 || d.SizeY is <1 or >32 || d.MinimumHeight<1 || d.MaximumHeight<d.MinimumHeight ||
                d.MaximumHeight>256 || d.UnitPrice<0 || d.Kind!=CityStructureKind.Variable && d.MinimumHeight!=d.MaximumHeight ||
                (d.Kind==CityStructureKind.Stadium) != (d.Capacity>0) || d.Capacity<0 ||
                d.Kind==CityStructureKind.Stadium && d.Population?.Kind!="StadiumPopulation" ||
                d.Kind==CityStructureKind.Half && (d.SizeX!=1 || d.SizeY!=1 || d.HalfVariants.IsDefaultOrEmpty ||
                    d.HalfVariants.Any(v=>v==null || v.Direction is <0 or >7 || v.Direction%2!=0 || v.Side is <0 or >1 || v.Color<0))) ||
            Roads.Any(d=>d == null || !refs.Contains(d.Reference) || string.IsNullOrWhiteSpace(d.Style) ||
                string.IsNullOrWhiteSpace(d.Sidewalk) || d.Lanes is <1 or >32) ||
            Ground.Any(d=>d == null || !refs.Contains(d.Reference) || d.Price<0 || d.GridX<1 || d.GridY<1))
            throw new ArgumentException("Invalid city definitions.");
        foreach(var d in Structures) { d.Population?.Validate(); d.Price(d.MaximumHeight); d.Footprint(d.MaximumHeight); }
        foreach(var d in Ground) d.Population?.Validate();
        if(Structures.Any(d=>source[d.Reference].SourceType!=(d.Kind switch {CityStructureKind.Fixed=>"commercial",CityStructureKind.Variable=>"varHeightBuilding",
                    CityStructureKind.Stadium=>"anonymous",_=>"HalfVoxelStructure"}) ||
                source[d.Reference].Handler!=(d.Kind switch {CityStructureKind.Fixed or CityStructureKind.Stadium=>"fixed-3d",CityStructureKind.Variable=>"variable-height",_=>"half-voxel"}) ||
                source[d.Reference].ComputerCannotBuild!=d.ComputerCannotBuild) ||
            Roads.Any(d=>source[d.Reference].SourceType!="road" || source[d.Reference].Handler!="road") ||
            Ground.Any(d=>source[d.Reference].SourceType!="land" || source[d.Reference].Handler!=d.Handler || source[d.Reference].ComputerCannotBuild!=d.ComputerCannotBuild))
            throw new ArgumentException("City definition/source binding mismatch.");
        if(RoadExtensions.Any(e=>e == null || e.SourceType is not ("roadAccessory" or "DummyCar")) ||
            RoadExtensions.Select(e=>e.SourceType).Distinct().Count()!=RoadExtensions.Length)
            throw new ArgumentException("Invalid road extension registration.");
        if(RoadExtensions.Any(e=>e.Definitions.IsDefault || e.Definitions.Any(d=>d==null || !Packs.Any(p=>p.Id==d.PackId)) ||
                e.Definitions.Distinct().Count()!=e.Definitions.Length))
            throw new ArgumentException("Invalid road extension definitions.");
        foreach(var d in Ground)
            if(d.Handler=="random-land" ? d.Selections.IsDefaultOrEmpty || d.Selections.Any(r=>!Ground.Any(g=>g.Reference==r && g.Handler=="land-0d"))
                : !d.Selections.IsDefaultOrEmpty) throw new ArgumentException("Invalid static land selection.");
        var physical=Structures.Select(d=>d.Reference).Concat(Roads.Select(d=>d.Reference)).Concat(Ground.Select(d=>d.Reference)).ToArray();
        if(physical.Distinct().Count()!=physical.Length) throw new ArgumentException("Duplicate city definition.");
        this.structures=Structures.ToFrozenDictionary(d=>d.Reference); this.ground=Ground.ToFrozenDictionary(d=>d.Reference);
        this.roads=Roads.ToFrozenDictionary(d=>d.Reference);
        this.bindings=source.ToFrozenDictionary();
        // Not Packs[0]: packs sort by ID, and an optional pack may sort before the bundled one.
        var system=systemPackId ?? (Packs.Length==1 ? Packs[0].Id : throw new ArgumentException("A multi-pack city profile names its system pack."));
        if(!Packs.Any(p=>p.Id==system)) throw new ArgumentException("Missing city system pack.");
        PropertyDefinition=new(system,"system:land-property","system:land-property");
        FenceHostDefinition=new(system,"system:fence-dummy","geometry:fence-dummy-1");
    }
    // Hot lookups resolve each reference INSTANCE once (records hash three
    // strings per lookup). Weak keys never retain a structure's reference.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DefinitionReference,CityStructureDefinition> structureCache=new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DefinitionReference,CityGroundDefinition> groundCache=new();
    public bool HasStructure(DefinitionReference reference) => structures.ContainsKey(reference);
    public CityStructureDefinition Structure(DefinitionReference reference)
    {
        if(reference!=null && structureCache.TryGetValue(reference,out var cached)) return cached;
        var d=structures.TryGetValue(reference!,out var found) ? found : throw new ArgumentException("Unavailable city structure.");
        structureCache.TryAdd(reference!,d);
        return d;
    }
    public long StructurePrice(CityStructure s) => s.Halves.IsEmpty ? Structure(s.Definition).Price(s.Height) :
        s.Halves.Aggregate(0L,(sum,h)=>checked(sum+Structure(h.Definition).UnitPrice));
    public CityGroundDefinition GroundDefinition(DefinitionReference reference)
    {
        if(reference!=null && groundCache.TryGetValue(reference,out var cached)) return cached;
        var d=ground.TryGetValue(reference!,out var found) ? found : throw new ArgumentException("Unavailable city ground definition.");
        groundCache.TryAdd(reference!,d);
        return d;
    }
    public CityRoadDefinition? Road(DefinitionReference reference) => roads.GetValueOrDefault(reference);
}
