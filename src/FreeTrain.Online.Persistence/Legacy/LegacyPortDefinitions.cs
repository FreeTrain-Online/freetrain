using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-06: the port definitions a kept legacy object is revalidated against (cascade
// "revalidation"). P10-05 says an ID is installed; this says whether the port binds it in the role
// the legacy holder needs, with the definition's footprint. Built from the trusted RailwayProfile
// the import would load into (the bundled profile in the default build). Lookups are by pack and
// contribution ID; a GenericStructure child is looked up by its own ID, then by its parent.
// See doc/parity/parity-legacy-import-cascade.md.

/// <summary>The port bindings of one railway profile, by role, for P10-06 revalidation.</summary>
public sealed class LegacyPortDefinitions
{
    private readonly Dictionary<(string Pack, string Id), StationDefinition> stations = new();
    private readonly Dictionary<(string Pack, string Id), StationBell> bells = new();
    private readonly Dictionary<(string Pack, string Id), RailwayBinding> rails = new();
    private readonly Dictionary<(string Pack, string Id), CityStructureDefinition> structures = new();
    private readonly Dictionary<(string Pack, string Id), CityGroundDefinition> ground = new();
    private readonly Dictionary<(string Pack, string Id), CityRoadDefinition> roads = new();
    private readonly HashSet<(string Pack, string Id)> fenceRemovers = new();
    private readonly Dictionary<(string Pack, string Id), StockTrain> trains = new();
    private readonly Dictionary<string, TerrainDefinition> forests = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Trees, string? Ground), TerrainDefinition> forestPictures = new();
    private readonly HashSet<string> genres = Enum.GetValues<AccountGenre>().Select(g => g.SourceId()).ToHashSet(StringComparer.Ordinal);

    /// <summary>The packs the profile holds.</summary>
    public IReadOnlyList<string> Packs { get; }

    private LegacyPortDefinitions(IReadOnlyList<string> packs) => Packs = packs;

    public static LegacyPortDefinitions FromProfile(RailwayProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var d = new LegacyPortDefinitions(profile.Terrain.Packs.Select(p => p.Id).ToArray());
        foreach (var b in profile.Bindings) d.rails.TryAdd(Key(b.Reference), b);
        foreach (var forest in profile.Terrain.Definitions.Where(f => f.TreeSpriteCount > 0))
        {
            d.forests.TryAdd(forest.Reference.ContributionId, forest);
            if (forest.TreePicture is { } picture) d.forestPictures.TryAdd((picture, forest.GroundPicture), forest);
        }
        if (profile.Stations is { } s)
        {
            foreach (var station in s.Definitions) d.stations.TryAdd(Key(station.Reference), station);
            foreach (var bell in s.Bells) d.bells.TryAdd(Key(bell.Reference), bell);
        }
        if (profile.City is { } c)
        {
            foreach (var structure in c.Structures) d.structures.TryAdd(Key(structure.Reference), structure);
            foreach (var g in c.Ground) d.ground.TryAdd(Key(g.Reference), g);
            foreach (var r in c.Roads) d.roads.TryAdd(Key(r.Reference), r);
            foreach (var b in c.Bindings.Where(b => b.Implementation.EndsWith("FenceRemover", StringComparison.Ordinal))) d.fenceRemovers.Add(Key(b.Reference));
        }
        if (profile.FleetProfile is { } f)
            foreach (var t in f.Trains) d.trains.TryAdd((t.Binding.PackId, t.Binding.ContributionId), t);
        return d;
    }

    private static (string, string) Key(DefinitionReference r) => (r.PackId, r.ContributionId);

    private static T? Find<T>(Dictionary<(string, string), T> map, LegacyResolvedId r) where T : class =>
        r.PackId is null ? null : map.GetValueOrDefault((r.PackId, r.Id)) ?? (r.TargetId is null ? null : map.GetValueOrDefault((r.PackId, r.TargetId)));

    private static bool Has(HashSet<(string, string)> set, LegacyResolvedId r) =>
        r.PackId is not null && (set.Contains((r.PackId, r.Id)) || r.TargetId is not null && set.Contains((r.PackId, r.TargetId)));

    public StationDefinition? Station(LegacyResolvedId r) => Find(stations, r);
    public bool Bell(LegacyResolvedId r) => BellDefinition(r) is not null;
    /// <summary>The bound departure bell (P10-08 port-world construction).</summary>
    public StationBell? BellDefinition(LegacyResolvedId r) => Find(bells, r);
    public RailwayBinding? Rail(LegacyResolvedId r, RailwayHandler handler) => Find(rails, r) is { } b && b.Handler == handler ? b : null;
    /// <summary>A signal or monitoring point of any type (STRETCH-TRAIN-SIGNALS).</summary>
    public RailwayBinding? Signal(LegacyResolvedId r) => Find(rails, r) is { } b && b.Handler.IsSignal() ? b : null;
    public CityStructureDefinition? Structure(LegacyResolvedId r) => Find(structures, r);
    public CityGroundDefinition? Ground(LegacyResolvedId r) => Find(ground, r);
    /// <summary>The forest that draws these pictures (<see cref="LegacyTrees"/>).</summary>
    public TerrainDefinition? Forest(string trees, string? ground) => forestPictures.GetValueOrDefault((trees, ground));
    public TerrainDefinition? Forest(string contribution) => forests.GetValueOrDefault(contribution);
    /// <summary>A placeable fence: a "fence" ground definition that is not the remover tool (as CityState
    /// validates fence decorations).</summary>
    public bool Fence(LegacyResolvedId r) => Ground(r) is { Handler: "fence" } && !Has(fenceRemovers, r);
    public bool Road(LegacyResolvedId r) => RoadDefinition(r) is not null;
    /// <summary>The bound road style (P10-08 port-world construction).</summary>
    public CityRoadDefinition? RoadDefinition(LegacyResolvedId r) => Find(roads, r);
    public StockTrain? Train(LegacyResolvedId r) => Find(trains, r);
    /// <summary>An accounting genre the port books under (<see cref="AccountGenres"/>).</summary>
    public bool Genre(LegacyResolvedId r) => r.TargetId is { } id && genres.Contains(id);
    /// <summary>The bundled default departure bell, if the port binds it (D1's one stand-in).</summary>
    public bool DefaultBell => Packs.Any(p => bells.ContainsKey((p, LegacyContributionResolver.DefaultBellId)));
}
