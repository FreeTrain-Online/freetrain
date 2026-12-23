using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Scenarios;

// The developer worlds: the DevRailNetwork railway with a city of the capacity
// scenes' density (CapacityCityScene budgets), developed through the same
// production operations and construction lifecycle. Unlike the capacity scenes,
// which build every catalog definition once, the city takes a weighted mix of
// building kinds that the computer may build, so a large optional catalog
// (AdditionalPluginSet: more than 16,000 sloped roads, piers and other
// player-only parts) cannot crowd out the buildings.
public static class DevCityScene
{
    // Picks per round of the mix, by population kind; any other kind, and
    // unpopulated buildings (warehouses, parks, factories), take one. A kind
    // with fewer than Variety families takes proportionally fewer, so its few
    // buildings do not repeat across the map.
    static readonly Dictionary<string, int> Weights = new(StringComparer.Ordinal)
    {
        ["ResidentialPopulation"] = 7, ["OfficePopulation"] = 3, ["ShopperPopulation"] = 2,
    };

    // A family whose footprint covers at least this many cells is a landmark,
    // built at most once per LandmarkBudget structures.
    const int Variety = 8, LandmarkArea = 12, LandmarkBudget = 1000, Waves = 3;
    // City wire owners kept free after the countryside.
    const int CountrysideMargin = 512;
    // Floors complete in turn, each a step or two behind the one below, a step
    // taking up to two hours of the 09-17 working day: a four-floor site placed
    // Wednesday completes by the accepted minute (Friday 23:00), however wide.
    const int MaximumFloors = 4;

    // Small and medium take the capacity cities' budgets. Large has 4,000
    // structures, half medium's density, within the city wire's 8,192 owners.
    public static CityBudget For(string mode) => mode == "large" ? new(0, 8, 4000, 1024, 32, false) : CapacityCityScene.For(mode);

    public static CityScene Build(string mode, int seed = CapacityCityScene.Seed, int? costHours = null, CityBuildHooks? hooks = null,
        CancellationToken cancel = default)
    {
        var network = DevRailNetwork.Build(mode, seed, cancel);
        var budget = For(mode);
        var landmarks = Math.Max(1, budget.Structures / LandmarkBudget);
        // Monday-Wednesday waves, so taller buildings have two more working days to complete.
        var scene = CapacityCityScene.Develop(mode, budget, network.Session, network.StationCells, (city, s) => Mix(city, s, landmarks), seed,
            Waves, costHours, hooks, cancel, [], [], s => Validate(s, network), s => Countryside(s, seed, budget, cancel));
        // Develop validates an accepted city; check one returned under construction here.
        if (!scene.Accepted) Validate(scene.Session, network);
        return scene;
    }

    // All structures placed at BuildMinute and returned still under construction.
    public static CityScene BuildUnfinished(string mode, int seed = CapacityCityScene.Seed, CityBuildHooks? hooks = null, CancellationToken cancel = default)
        => Build(mode, seed, costHours: 0, hooks: hooks, cancel: cancel);

    // Kinds in smooth weighted round robin; within a kind, its families (one
    // name, any size, colour or direction) in a seeded order, each landmark at
    // most `landmarks` times; within a family, its variants in catalog order.
    // The sequence ends when every kind has run out of families.
    public static CityStructurePlan Mix(CityProfile city, int seed, int landmarks = 1)
    {
        var buildable = city.Structures.Where(d => d.Kind != CityStructureKind.Stadium && !d.ComputerCannotBuild &&
            d.MinimumHeight <= MaximumFloors && !city.Binding(d.Reference).PlayerCannotBuild).ToArray();
        var random = new Random(seed);
        var kinds = buildable.GroupBy(d => d.Population?.Kind ?? "")
            .Select(g => g.GroupBy(d => d.Name, StringComparer.Ordinal).Select(f => f.ToArray()).OrderBy(_ => random.Next()).ToArray())
            .Select(families => (Weight: Weights.GetValueOrDefault(families[0][0].Population?.Kind ?? "", 1) * Math.Min(families.Length, Variety),
                Families: families))
            .ToArray();
        IEnumerable<CityStructureDefinition> Sequence()
        {
            var weight = kinds.Select(k => k.Weight).ToArray();
            var credit = new int[kinds.Length]; var next = new int[kinds.Length];
            var variant = kinds.Select(k => new int[k.Families.Length]).ToArray();
            var built = kinds.Select(k => new int[k.Families.Length]).ToArray();
            bool Open(int k, int f) => built[k][f] < landmarks || kinds[k].Families[f].Max(d => d.Area) < LandmarkArea;
            while (weight.Sum() is var total and > 0)
            {
                int pick = -1;
                for (int k = 0; k < kinds.Length; k++)
                    if (weight[k] > 0) { credit[k] += weight[k]; if (pick < 0 || credit[k] > credit[pick]) pick = k; }
                credit[pick] -= total;
                var families = kinds[pick].Families;
                int f = -1;
                for (int tried = 0; tried < families.Length && f < 0; tried++, next[pick]++)
                    if (Open(pick, next[pick] % families.Length)) f = next[pick] % families.Length;
                if (f < 0) { weight[pick] = 0; credit[pick] = 0; continue; }
                built[pick][f]++;
                var members = families[f];
                yield return members[variant[pick][f]++ % members.Length];
            }
        }
        // One sequence continues across the waves.
        var sequence = Sequence().GetEnumerator();
        IEnumerable<CityStructureDefinition> Continue() { while (sequence.MoveNext()) yield return sequence.Current; }
        // An open site holds one construction cell per cell of its volume, and the
        // city wire carries at most MaximumRailwayVoxels of them (the unfinished
        // scene has every site open at once).
        // The city grows round the stations.
        return new(buildable, (_, _) => Continue(), EachOnce: false, MaximumVolume: ProtocolIdentity.MaximumRailwayVoxels, AroundStations: true);
    }

    // Farming hot spots on the lower half of the map, mostly past the trains'
    // border: each a cluster of small fields of one cover (farmland, rice,
    // greenhouses, mixed land or forest) with a cell of path between fields.
    // Every covered cell is a city ground entry; with the structures, properties
    // and fence hosts they stay within the city wire's MaximumRailwayVoxels.
    static MixedSessionState Countryside(MixedSessionState s, int seed, CityBudget budget, CancellationToken cancel)
    {
        var city = s.World.City!; var space = s.World.Terrain.Space;
        var covers = new[] { "land-0d", "land-0d", "rice", "vinyl", "random-land" }
            .Select(h => city.Profile.Ground.Where(d => d.Handler == h && !d.ComputerCannotBuild).Select(d => d.Reference).ToArray())
            .Where(c => c.Length > 0).ToList();
        var forest = city.Profile.Ground.FirstOrDefault(d => d.Handler == "forest")?.Reference;
        int kinds = covers.Count + (forest == null ? 0 : 1);
        if (kinds == 0) return s;
        int size = space.HorizontalSize, spots = Math.Max(3, size * space.VerticalSize / 1024), radius = 5 + size / 32;
        var state = city.State;
        long left = ProtocolIdentity.MaximumRailwayVoxels - budget.Structures - state.Properties.Length - state.Ground.Length -
            state.FenceHosts.Length - CountrysideMargin;
        long share = left / spots;
        var random = new Random(seed);
        bool Vacant(Location p) => space.ContainsHorizontal(p) && s.World.Spatial.At(p).Status == VoxelStatus.Vacant &&
            s.World.Terrain.At(p).Relation == GroundRelation.Ground;
        for (int spot = 0; spot < spots && left > 0; spot++)
        {
            cancel.ThrowIfCancellationRequested();
            var centre = space.ToLocation(new(random.Next(size), space.VerticalSize / 2 + random.Next(space.VerticalSize / 2), 2));
            int kind = spot % kinds;
            long used = 0;
            for (int y = centre.Y - radius; y <= centre.Y + radius; y++)
            for (int x = centre.X - radius; x <= centre.X + radius; x++)
            {
                int w = 2 + random.Next(3), h = 2 + random.Next(3);
                var from = new Location(x, y, 2); var to = new Location(x + w - 1, y + h - 1, 2);
                int dx = 2 * x + w - 1 - 2 * centre.X, dy = 2 * y + h - 1 - 2 * centre.Y;
                if (dx * dx + dy * dy > 4 * radius * radius || used + w * h > share || w * h > left) continue;
                // The field and the path round it are free.
                bool free = true;
                for (int i = -1; i <= w && free; i++) for (int j = -1; j <= h && free; j++) free = Vacant(new(x + i, y + j, 2));
                if (!free) continue;
                var candidate = new CityCandidate(s.Construction, s.Clock.Capture(), s.Random.Capture());
                try
                {
                    var plan = kind < covers.Count
                        ? StaticGroundConstruction.Preview(candidate, from, to, "cover", covers[kind][random.Next(covers[kind].Length)])
                        : ForestConstruction.Preview(candidate, from, to, forest!);
                    s = LandTrading.Commit(s, plan);
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException) { continue; }
                used += w * h; left -= w * h;
            }
        }
        return s;
    }

    public static void Validate(MixedSessionState s, DevNetwork network)
    {
        MixedWire.ValidateAdmission(s);
        var stations = s.World.Stations!;
        if (stations.Buildings.Length != network.StationCells.Count || stations.Platforms.Any(p => p.HostId == null ||
                p.Length < network.TrainLength)) throw new Exception("Station/platform legality differs.");
        CapacityCityScene.ValidateRunning(s, network.Trains, network.TrainLength);
    }
}
