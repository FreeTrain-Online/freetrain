using System.Diagnostics;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Scenarios;

public sealed record CityBudget(int Rings, int Length, int Structures, int RoadCells, int Parcels, bool Companion);

// A budget item the scene could not place. Road rejections name the run,
// structure rejections the definition, and the final shortfall its counts.
public sealed record CityRejection(string Family, string? Reason, Location? From = null, Location? To = null,
    DefinitionReference? Definition = null, int? Placed = null, int? Budget = null);

public sealed record CityWave(long Minute, int Placed);

// The catalog structures a scene builds. Order gives a wave's sequence from the
// wave index and the count of structures placed, read as the wave proceeds.
// EachOnce: every placeable definition once before the fill, each missing one
// reported as a rejection; otherwise a larger footprint that no longer fits, or
// would take the open construction sites past MaximumVolume cells, is skipped.
// AroundStations: sites are searched nearest a station first, not in storage order.
public sealed record CityStructurePlan(IReadOnlyList<CityStructureDefinition> Placeable,
    Func<int, Func<int>, IEnumerable<CityStructureDefinition>> Order, bool EachOnce, int MaximumVolume = int.MaxValue,
    bool AroundStations = false);

// Optional observation of a build. None of these hooks changes the world.
public sealed class CityBuildHooks
{
    // Progress lines, written as the build reaches them.
    public Action<string>? Log { get; init; }
    // Called at each wave minute, after that day's construction and again after placement.
    public Action<string, MixedSessionState>? Checkpoint { get; init; }
    // Called around every simulated minute; only AdvanceOneMinute runs between them.
    public Action<MixedSessionState>? BeforeMinute { get; init; }
    public Action<MixedSessionState>? AfterMinute { get; init; }
}

// Accepted is false only when a construction-cost run stopped before acceptance.
public sealed record CityScene(string Mode, CityBudget Budget, MixedSessionState Session, bool Accepted,
    int Structures, int InstantiatedDefinitions, int PlaceableDefinitions, int RoadCells, int Roads, int Parcels, int Farms, int Forests,
    IReadOnlyList<CityRejection> Rejected, IReadOnlyList<CityWave> Waves,
    IReadOnlyList<double> PlacementMs, IReadOnlyList<double> StationMs, IReadOnlyList<double> RoadPreviewMs);

// P7-32: legal mixed-city capacity. Every item is built through the production
// preview/commit operations on P4's reciprocally checked rings: stations,
// platforms, purchased/deployed stock, roads, land/fence/farm/forest and
// catalog structures, which complete through the production construction
// lifecycle into real providers. Development runs under the accepted P7-29
// setting. Budgets come from EXAV-CITY-S/M/L; any shortfall is reported with
// its exact cause, never silently dropped.
// Moved from tools/TerrainTransportProbe/CityCapacity.cs, which keeps the
// fixture files and measurements (doc/parity/parity-city-capacity.md).
public static class CapacityCityScene
{
    public static readonly IReadOnlyList<string> Modes = ["small", "medium", "large", "extent"];
    public static CityBudget For(string mode) => mode switch
    {
        "small" => new(4, 4, 200, 128, 4, true),
        "medium" => new(16, 8, 2000, 512, 16, true),
        "large" => new(64, 8, 10000, 1024, 32, false),
        "extent" => new(64, 8, 10000, 1024, 32, false),
        _ => throw new ArgumentException("Unknown city capacity scene.")
    };
    // The railway scene each city is built on.
    public static string RailwayMode(string mode) => mode == "extent" ? "empty" : mode;
    // Monday 09:00; construction works weekdays 09-17. The accepted fixture is
    // Friday 23:00, one hour before the Saturday station-score rotation.
    public const long BuildMinute = 1440 + 540, AcceptedMinute = 5 * 1440 + 1380;
    public const int Seed = 3;
    public const double LandPriceScale = 2.5;
    public static readonly StockTrain Stock = RollingStockCatalog.Bundled.Trains.Single(t => t.Binding.ContributionId == "{3983B298-ADB1-4905-94E5-03B7AAE5A221}");

    static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static CityCandidate Candidate(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());

    // costHours: the construction cost harness. Places the whole budget in
    // one wave at BuildMinute, runs that many construction hours and returns
    // before acceptance (Accepted is false).
    public static CityScene Build(string mode, int seed = Seed, int? costHours = null, CityBuildHooks? hooks = null, CancellationToken cancel = default)
    {
        var budget = For(mode);
        // The scene has always started from the saved railway fixture. Keep that
        // exact save round trip so the result is the world CityCapacityTests pins.
        var baseline = Open(SaveCodec.Write(CapacityRailwayScene.Build(RailwayMode(mode)).Session));
        // Use the opened world's active profile fleet (widened under W1 when optional packs are active).
        var world = baseline.World.EnableFleet(baseline.World.Profile.FleetProfile!);
        var s = new MixedSessionState(new(world, baseline.Construction.Accounts), baseline.Provenance,
            clock: new(BuildMinute, 0, []), random: new RandomStreams(seed).Capture(), revision: world.Revision);
        var space = s.World.Terrain.Space;
        int columns = mode == "extent" ? 8 : space.HorizontalSize / 16;
        var rejected = new List<CityRejection>();
        var stationMs = new List<double>();

        // ---- Stations, platforms and the EXAV-CITY fleet --------------------------
        var definition = RailwayProfiles.Bundled.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1);
        var stationCells = new List<Location>();
        for (int n = 0; n < budget.Rings; n++)
        {
            var o = space.ToLocation(new(16 * (n % columns), 16 + 32 * (n / columns), 2));
            Location P(int x, int y) => new(o.X + x, o.Y + y, 2);
            foreach (var p in new[] { P(4, 0), P(11, 15) })
            {
                var watch = Stopwatch.StartNew();
                var plan = StationBuildingConstruction.Preview(s.World, p, definition.Reference);
                if (!plan.Legal) throw new Exception("Station: " + plan.Reason);
                s = StationBuildingConstruction.Commit(s, plan); stationMs.Add(watch.Elapsed.TotalMilliseconds);
                stationCells.Add(p);
            }
            foreach (var p in new[] { P(5, 2), P(5, 13) })
            {
                var plan = ThinPlatformConstruction.Preview(s.World, p, Heading.East, 4, n % 2 == 0);
                if (!plan.Legal) throw new Exception("Platform: " + plan.Reason);
                s = ThinPlatformConstruction.Commit(s, plan);
            }
        }
        for (int bought = 0; bought < budget.Rings * 2;)
        {
            int quantity = Math.Min(StockAdmission.MaximumQuantity, budget.Rings * 2 - bought);
            s = FleetTrading.Commit(s, FleetTrading.QuotePurchase(s, Stock.Binding, budget.Length, quantity)); bought += quantity;
        }
        for (int n = 0; n < budget.Rings; n++)
        {
            var o = space.ToLocation(new(16 * (n % columns), 16 + 32 * (n / columns), 2));
            foreach (var (x, y, index) in new[] { (4, 2, 2 * n), (11, 13, 2 * n + 1) })
                s = FleetDeployment.Commit(s, FleetDeployment.PreviewPlacement(s, s.Fleet!.Trains[index].Id, new(o.X + x, o.Y + y, 2), reverse: index % 2 == 1));
        }

        // Medium places its fill Monday-Wednesday so the last wave has three
        // working days. Source construction has no deadline (ExAV
        // ConstructionSite), and a Thursday wave left sites open at the
        // accepted minute (owner decision, 1 December 2026).
        return Develop(mode, budget, s, stationCells, CatalogOnce, seed, mode == "medium" ? 3 : 4, costHours, hooks, cancel,
            rejected, stationMs, v => Validate(v, budget));
    }

    // The building catalog's definitions; the P8-17 stadium has its own tool.
    static CityStructureDefinition[] Placeable(CityProfile city) => city.Structures.Where(d => d.Kind != CityStructureKind.Stadium &&
        !city.Binding(d.Reference).PlayerCannotBuild).ToArray();

    // Every placeable definition once (Monday, with the tall/large ones), then
    // a 1x1 fill split over the remaining waves.
    static CityStructurePlan CatalogOnce(CityProfile city, int seed)
    {
        var placeable = Placeable(city);
        var small = placeable.Where(d => d.SizeX == 1 && d.SizeY == 1).ToArray();
        return new(placeable, (wave, placed) => wave == 0
            ? placeable.Concat(Enumerable.Range(0, int.MaxValue).Select(i => small[i % small.Length]))
            : Enumerable.Range(0, int.MaxValue).Select(i => small[(placed() + i) % small.Length]), EachOnce: true);
    }

    // Development shared by the capacity and developer scenes: the accepted city
    // setting, roads, land (then `countryside`, if any) and the catalog structures
    // of `structurePlan` in daily construction waves, then the construction
    // lifecycle to the accepted minute. `s` holds the stations and the deployed
    // fleet at BuildMinute.
    internal static CityScene Develop(string mode, CityBudget budget, MixedSessionState s, IReadOnlyList<Location> stationCells,
        Func<CityProfile, int, CityStructurePlan> structurePlan, int seed, int waveDays, int? costHours, CityBuildHooks? hooks, CancellationToken cancel,
        List<CityRejection> rejected, List<double> stationMs, Action<MixedSessionState> validate,
        Func<MixedSessionState, MixedSessionState>? countryside = null)
    {
        var log = hooks?.Log;
        var space = s.World.Terrain.Space;
        var roadPreviewMs = new List<double>();

        // ---- City activation and the accepted development setting -----------------
        s = CityHeat.Enable(s);
        // City roads stay off: these scenes are fixed workloads with their own streets.
        s = CitySettings.Apply(s, CitySettingsCandidate.From(s.World.City!.State.Settings),
            CitySettingsCandidate.From(new()) with { LandPriceScale = LandPriceScale });
        var city = s.World.City!.Profile;

        // Keep a free development parcel band around every station (EXAV-CITY-GROW).
        var reserved = new HashSet<(int, int)>();
        foreach (var c in stationCells) for (int dx = -3; dx <= 3; dx++) for (int dy = -3; dy <= 3; dy++) reserved.Add((c.X + dx, c.Y + dy));
        // Storage-order scan of horizontal cells at the flat ground level.
        var cells = new List<Location>();
        for (int v = 0; v < space.VerticalSize; v++) for (int h = 0; h < space.HorizontalSize; h++) cells.Add(space.ToLocation(new(h, v, 2)));
        bool Vacant(Location p) => space.ContainsHorizontal(p) && !reserved.Contains((p.X, p.Y)) &&
            s.World.Spatial.At(p).Status == VoxelStatus.Vacant && s.World.Terrain.At(p).Relation == GroundRelation.Ground;
        // The cells a new site occupies, one construction cell each.
        static int Volume(CityStructureDefinition d) => d.Area * (d.Kind == CityStructureKind.Half ? 1 : d.MinimumHeight);
        // A tall structure near the map's upper edge reaches out of the world.
        bool InWorld(Location p, CityStructureDefinition d)
        {
            foreach (var c in new Cube(p, d.SizeX, d.SizeY, d.Kind == CityStructureKind.Half ? 1 : d.MinimumHeight).Locations())
                if (s.World.Terrain.At(c).Relation is GroundRelation.Outside or GroundRelation.Underground) return false;
            return true;
        }
        bool Block(Location p, int sx, int sy, int pad = 0)
        {
            for (int x = -pad; x < sx + pad; x++) for (int y = -pad; y < sy + pad; y++)
                if (!Vacant(new(p.X + x, p.Y + y, p.Z))) return false;
            return true;
        }

        // ---- Roads: straight vacant runs along X, every eighth Y ------------------
        var road = city.Roads[0].Reference;
        int roadCells = 0, roads = 0;
        var minY = cells.Min(c => c.Y); var maxY = cells.Max(c => c.Y);
        var minX = cells.Min(c => c.X); var maxX = cells.Max(c => c.X);
        for (int y = minY + 4; y <= maxY && roadCells < budget.RoadCells; y += 8)
        {
            int run = 0;
            for (int x = minX; x <= maxX + 1 && roadCells < budget.RoadCells; x++)
            {
                if (x <= maxX && Block(new(x, y, 2), 1, 1, 1)) { run++; if (run < 32) continue; }
                if (run >= 8)
                {
                    int length = Math.Min(run, budget.RoadCells - roadCells);
                    var from = new Location(x - run, y, 2); var to = new Location(x - run + length - 1, y, 2);
                    var watch = Stopwatch.StartNew();
                    var plan = RoadConstruction.Preview(s.Construction, from, to, road, false, s.Clock.Time);
                    roadPreviewMs.Add(watch.Elapsed.TotalMilliseconds);
                    if (plan.Legal) { s = s.Successor(s.Revision, RoadConstruction.Apply(s.Construction, plan), s.ConstructionMode); roadCells += plan.Cells.Length; roads++; }
                    else rejected.Add(new("road", plan.Reason, From: from, To: to));
                }
                run = 0;
            }
        }

        // ---- Land: owned fenced parcels, static farmland and forest ---------------
        var farm = city.Ground.First(d => d.Handler == "land-0d" && !d.ComputerCannotBuild).Reference;
        var forest = city.Ground.First(d => d.Handler == "forest").Reference;
        var fence = city.Ground.First(d => d.Handler == "fence" && d.Reference.ContributionId.EndsWith('4')).Reference;
        int parcels = 0, farms = 0, forests = 0;
        foreach (var p in cells)
        {
            if (parcels >= budget.Parcels && farms >= budget.Parcels && forests >= budget.Parcels) break;
            if (p.X % 2 != 0 || p.Y % 2 != 0 || !Block(p, 3, 3, 1)) continue;
            var end = new Location(p.X + 2, p.Y + 2, 2);
            LandTradePlan plan;
            if (parcels < budget.Parcels)
            {
                plan = LandTrading.Preview(Candidate(s), p, end, "buy");
                s = LandTrading.Commit(s, plan);
                plan = FenceConstruction.Preview(Candidate(s), p, p with { X = p.X + 2 }, fence, 0);
                s = LandTrading.Commit(s, plan); parcels++;
            }
            else if (farms < budget.Parcels) { s = LandTrading.Commit(s, StaticGroundConstruction.Preview(Candidate(s), p, end, "cover", farm)); farms++; }
            else { s = LandTrading.Commit(s, ForestConstruction.Preview(Candidate(s), p, end, forest)); forests++; }
        }
        if (countryside != null) s = countryside(s);

        // ---- Catalog structures in daily construction waves -----------------------
        // Each wave starts at 09:00 on its own working day. Sites complete through
        // the production lifecycle.
        var catalog = structurePlan(city, seed);
        var placeable = catalog.Placeable;
        var sites = !catalog.AroundStations ? cells : cells.OrderBy(c => stationCells.Min(t => Math.Max(Math.Abs(c.X - t.X), Math.Abs(c.Y - t.Y)))).ToList();
        var structures = 0; var instantiated = new HashSet<DefinitionReference>();
        var placementMs = new List<double>(); var waves = new List<CityWave>();
        int cursor = 0, fill = 0;
        var full = new HashSet<(int, int, int)>();
        var fillTotal = catalog.EachOnce ? Math.Max(0, budget.Structures - placeable.Count) : budget.Structures;
        void Advance(long until)
        {
            while (s.Clock.Time.AbsoluteMinute < until)
            {
                cancel.ThrowIfCancellationRequested();
                hooks?.BeforeMinute?.Invoke(s);
                s.AdvanceOneMinute();
                hooks?.AfterMinute?.Invoke(s);
                long minute = s.Clock.Time.AbsoluteMinute;
                if (log != null && minute % 60 == 0) log($"  {minute}: sites {s.World.City!.State.Structures.Count(x => !x.Construction.IsEmpty)}");
            }
        }
        int waveCount = costHours != null ? 1 : waveDays;
        for (int wave = 0; wave < waveCount; wave++)
        {
            Advance(BuildMinute + wave * 1440L);
            hooks?.Checkpoint?.Invoke($"wave{wave}-start", s);
            var target = Math.Min(budget.Structures, (catalog.EachOnce ? placeable.Count : 0) + (int)((long)fillTotal * (wave + 1) / waveCount));
            var order = catalog.Order(wave, () => structures);
            int first = structures, skipped = 0;
            // Sites still open from earlier waves, and those placed in this one.
            long open = s.World.City!.State.Structures.Sum(x => (long)x.Construction.Length);
            foreach (var d in order)
            {
                if (structures >= target) break;
                cancel.ThrowIfCancellationRequested();
                if (!catalog.EachOnce)
                {
                    // A mixed order skips what does not fit; it ends when nothing has for a whole catalog's worth of picks.
                    if (skipped > placeable.Count) break;
                    // Keep one cell for every structure still to place.
                    if (open + Volume(d) > catalog.MaximumVolume - (target - structures - 1)) { skipped++; continue; }
                }
                int found = -1;
                var shape = (d.SizeX, d.SizeY, d.Kind == CityStructureKind.Half ? 1 : d.MinimumHeight);
                if (catalog.EachOnce || !full.Contains(shape))
                    for (int i = cursor; i < sites.Count; i++)
                        if (Block(sites[i], d.SizeX, d.SizeY) && InWorld(sites[i], d)) { found = i; break; }
                if (found < 0)
                {
                    if (catalog.EachOnce && instantiated.Count < placeable.Count && !instantiated.Contains(d.Reference)) { rejected.Add(new("structure", "noVacantFootprint", Definition: d.Reference)); continue; }
                    // Placement only fills cells, so a shape with no room keeps none.
                    if (!catalog.EachOnce && d.Area > 1) { full.Add(shape); skipped++; continue; }
                    break;
                }
                skipped = 0;
                var at = sites[found];
                if (d.SizeX == 1 && d.SizeY == 1 && (!catalog.EachOnce || instantiated.Count >= placeable.Count)) cursor = found;
                var watch = Stopwatch.StartNew();
                FixedCityPlan plan;
                if (d.Kind == CityStructureKind.Half)
                {
                    var variant = d.HalfVariants[fill++ % d.HalfVariants.Length];
                    plan = HalfCityConstruction.Preview(Candidate(s), at, new(d.Reference, variant.Side == 0 ? HalfSide.Back : HalfSide.Fore, variant.Direction, variant.Color));
                }
                else plan = FixedCityConstruction.Preview(Candidate(s), at, d.Reference);
                s = FixedCityConstruction.Commit(s, plan);
                placementMs.Add(watch.Elapsed.TotalMilliseconds);
                structures++; open += Volume(d); instantiated.Add(d.Reference);
                if (structures % 250 == 0) log?.Invoke($"  placed {structures}: last {placementMs[^1]:F1}ms");
            }
            waves.Add(new(s.Clock.Time.AbsoluteMinute, structures - first));
            hooks?.Checkpoint?.Invoke($"wave{wave}-placed", s);
            log?.Invoke($"{mode}: wave {wave} placed {structures - first} (total {structures})");
            MixedWire.ValidateAdmission(s);
        }
        log?.Invoke($"{mode}: {structures} structures, {roadCells} road cells, {parcels}/{farms}/{forests} land");
        if (structures < budget.Structures) rejected.Add(new("structure", "noVacantFootprint", Placed: structures, Budget: budget.Structures));

        CityScene Result(bool accepted) => new(mode, budget, s, accepted, structures, instantiated.Count, placeable.Count,
            roadCells, roads, parcels, farms, forests, rejected, waves, placementMs, stationMs, roadPreviewMs);
        if (costHours is {} hours)
        {
            Advance(BuildMinute + hours * 60L);
            return Result(false);
        }

        // ---- Production construction lifecycle to the accepted minute -------------
        Advance(AcceptedMinute);
        var openSites = s.World.City!.State.Structures.Count(x => !x.Construction.IsEmpty);
        log?.Invoke($"{mode}: accepted at {s.Clock.Time.AbsoluteMinute}, open sites {openSites}, producers {s.World.City.State.Producers.Length}, listeners {s.World.Stations!.Listeners.Length}");
        if (openSites != 0) throw new Exception($"{openSites} catalog sites did not complete by the accepted minute.");
        validate(s);
        return Result(true);
    }

    // Every structure placed in a single wave at BuildMinute (Monday 09:00) and
    // returned at once, with the sites still under construction: the cost
    // harness with no construction hours. Playing on completes them through the
    // same lifecycle (construction works weekdays 09-17).
    public static CityScene BuildUnfinished(string mode, int seed = Seed, CityBuildHooks? hooks = null, CancellationToken cancel = default)
        => Build(mode, seed, costHours: 0, hooks: hooks, cancel: cancel);

    // Production legality: admission, hosted platforms, exact car occupancy, one
    // callback per train, every structure complete or a known site, every
    // population owner a producer, every producer listener attached exactly once.
    public static void Validate(MixedSessionState s, CityBudget budget)
    {
        MixedWire.ValidateAdmission(s);
        var w = s.World;
        if (w.Stations!.Buildings.Length != budget.Rings * 2 || w.Stations.Platforms.Length != budget.Rings * 2 ||
            w.Stations.Platforms.Any(p => p.HostId == null)) throw new Exception("Station/platform legality differs.");
        ValidateRunning(s, budget.Rings * 2, budget.Length);
    }

    // Shared legality: every train placed with its timer, every structure complete
    // or a known site, every listener's provider a city producer, the heat timer.
    internal static void ValidateRunning(MixedSessionState s, int trains, int length)
    {
        var w = s.World; var city = w.City!.State; var pending = s.Clock.Capture().Pending;
        var fleet = s.Fleet!;
        if (fleet.Trains.Length != trains || fleet.Trains.Any(t => t.Cars.Length != length || t.State == TrainOperationalState.Unplaced))
            throw new Exception("Fleet differs.");
        if (w.Voxels.Count(v => v.Traffic?.Car != null) != trains * length) throw new Exception("Lost car occupancy.");
        foreach (var t in fleet.Trains)
            if (pending.Count(p => p.HandlerId == MixedSessionState.TrainHandler(t.Id)) != 1) throw new Exception("Train timer differs.");
        var handlers = pending.Select(p => p.HandlerId).ToHashSet(StringComparer.Ordinal);
        foreach (var x in city.Structures)
        {
            foreach (var c in x.Construction) if (c.Callback is {} a && !pending.Contains(a)) throw new Exception("Lost construction callback.");
            if (x.Subsidiary?.Callback is {} r && !handlers.Contains(r.HandlerId)) throw new Exception("Lost repricing callback.");
        }
        var listeners = w.Stations!.Listeners.Select(l => l.ProviderId).ToArray();
        if (listeners.Distinct().Count() != listeners.Length) throw new Exception("Duplicate listener.");
        var producers = city.Producers.Select(p => p.OwnerId).ToHashSet();
        if (listeners.Any(id => !producers.Contains(id))) throw new Exception("Listener without a city producer.");
        if (city.HeatCallback is not {} heat || !pending.Contains(heat)) throw new Exception("Heat timer differs.");
    }
}
