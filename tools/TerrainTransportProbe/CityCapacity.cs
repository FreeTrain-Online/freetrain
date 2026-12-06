using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;

// P7-32: legal mixed-city capacity. Every item is built through the production
// preview/commit operations on P4's reciprocally checked rings: stations,
// platforms, purchased/deployed stock, roads, land/fence/farm/forest and
// catalog structures, which complete through the production construction
// lifecycle into real providers. Development runs under the accepted P7-29
// setting. Budgets come from EXAV-CITY-S/M/L; any shortfall is reported with
// its exact cause, never silently dropped.
static class CityCapacity
{
    public sealed record Budget(int Rings, int Length, int Structures, int RoadCells, int Parcels, bool Companion);
    public static Budget For(string mode) => mode switch
    {
        "small" => new(4, 4, 200, 128, 4, true),
        "medium" => new(16, 8, 2000, 512, 16, true),
        "large" => new(64, 8, 10000, 1024, 32, false),
        "extent" => new(64, 8, 10000, 1024, 32, false),
        _ => throw new ArgumentException("Unknown city capacity scene.")
    };
    // Monday 09:00; construction works weekdays 09-17. The accepted fixture is
    // Friday 23:00, one hour before the Saturday station-score rotation.
    public const long BuildMinute = 1440 + 540, AcceptedMinute = 5 * 1440 + 1380;
    public const int Seed = 3, Hours = 24, CompanionDays = 7;
    public const double LandPriceScale = 2.5;
    static readonly StockTrain Stock = RollingStockCatalog.Bundled.Trains.Single(t => t.Binding.ContributionId == "{3983B298-ADB1-4905-94E5-03B7AAE5A221}");

    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static CityCandidate Candidate(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());

    public static void Catalog()
    {
        var c = RailwayProfiles.Bundled.City!;
        foreach (var d in c.Structures)
        {
            var b = c.Bindings.Single(x => x.Reference == d.Reference);
            Console.WriteLine($"S {d.Kind} {d.SizeX}x{d.SizeY} h{d.MinimumHeight}-{d.MaximumHeight} price {d.UnitPrice} pop {d.Population != null} ccb {d.ComputerCannotBuild} pcb {b.PlayerCannotBuild} {d.Reference.ContributionId} {d.Name}");
        }
        foreach (var g in c.Ground) Console.WriteLine($"G {g.Handler} {g.GridX}x{g.GridY} price {g.Price} pop {g.Population != null} ccb {g.ComputerCannotBuild} {g.Reference.ContributionId}");
        Console.WriteLine($"stock {Stock.Create(4).NormalCapacity}/{Stock.Create(4).PackedCapacity}");
    }

    // costHours: the construction cost harness. Places the whole budget in
    // one wave at BuildMinute, runs that many construction hours, writes
    // cost.json (placement ms against structure count, construction-callback
    // ms against spatial entity count) and stops before acceptance.
    public static void Run(string mode, string directory, int? costHours = null, bool acceptOnly = false)
    {
        var budget = For(mode);
        var total = Stopwatch.StartNew();
        Directory.CreateDirectory(directory);
        RailwayCapacity.Run(mode == "extent" ? "empty" : mode, Path.Combine(directory, "railway"));
        var railBytes = File.ReadAllBytes(Path.Combine(directory, "railway/world.json"));
        var baseline = Open(railBytes);
        var world = baseline.World.EnableFleet(RollingStockCatalog.Bundled.FleetProfile);
        var s = new MixedSessionState(new(world, baseline.Construction.Accounts), baseline.Provenance,
            clock: new(BuildMinute, 0, []), random: new RandomStreams(Seed).Capture(), revision: world.Revision);
        var space = s.World.Terrain.Space;
        int columns = mode == "extent" ? 8 : space.HorizontalSize / 16;
        var rejected = new List<object>();
        var timings = new Dictionary<string, List<double>>();
        void Time(string key, double ms) { if (!timings.TryGetValue(key, out var l)) timings[key] = l = []; l.Add(ms); }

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
                s = StationBuildingConstruction.Commit(s, plan); Time("station", watch.Elapsed.TotalMilliseconds);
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

        // ---- City activation and the accepted development setting -----------------
        s = CityHeat.Enable(s);
        var defaults = CitySettingsCandidate.From(new());
        s = CitySettings.Apply(s, defaults, defaults with { LandPriceScale = LandPriceScale });
        var city = s.World.City!.Profile;

        // Keep a free development parcel band around every station (EXAV-CITY-GROW).
        var reserved = new HashSet<(int, int)>();
        foreach (var c in stationCells) for (int dx = -3; dx <= 3; dx++) for (int dy = -3; dy <= 3; dy++) reserved.Add((c.X + dx, c.Y + dy));
        // Storage-order scan of horizontal cells at the flat ground level.
        var cells = new List<Location>();
        for (int v = 0; v < space.VerticalSize; v++) for (int h = 0; h < space.HorizontalSize; h++) cells.Add(space.ToLocation(new(h, v, 2)));
        bool Vacant(Location p) => space.ContainsHorizontal(p) && !reserved.Contains((p.X, p.Y)) &&
            s.World.Spatial.At(p).Status == VoxelStatus.Vacant && s.World.Terrain.At(p).Relation == GroundRelation.Ground;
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
                    Time("roadPreview", watch.Elapsed.TotalMilliseconds);
                    if (plan.Legal) { s = s.Successor(s.Revision, RoadConstruction.Apply(s.Construction, plan), s.ConstructionMode); roadCells += plan.Cells.Length; roads++; }
                    else rejected.Add(new { family = "road", from, to, reason = plan.Reason });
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

        // ---- Catalog structures in daily construction waves -----------------------
        // Every placeable definition once (Monday, with the tall/large ones), then
        // a 1x1 fill split over Monday-Thursday 09:00 (medium: Monday-Wednesday)
        // so each wave works through its own working day. Sites complete through
        // the production lifecycle.
        // The building catalog's definitions; the P8-17 stadium has its own tool.
        var placeable = city.Structures.Where(d => d.Kind != CityStructureKind.Stadium &&
            !city.Bindings.Single(b => b.Reference == d.Reference).PlayerCannotBuild).ToArray();
        var small = placeable.Where(d => d.SizeX == 1 && d.SizeY == 1).ToArray();
        var structures = 0; var instantiated = new HashSet<DefinitionReference>();
        var placementMs = new List<double>(); var waves = new List<object>();
        int cursor = 0, fill = 0;
        var fillTotal = Math.Max(0, budget.Structures - placeable.Length);
        var buildTicks = new List<object>();
        // Canonical save hashes at every wave minute (after the day's
        // construction, then after placement): the construction-performance guard.
        var checkpoints = new List<string>();
        void Checkpoint(string name) => checkpoints.Add($"{name} {s.Clock.Time.AbsoluteMinute} {Hash(SaveCodec.Write(s))}");
        void Advance(long until)
        {
            while (s.Clock.Time.AbsoluteMinute < until)
            {
                var pending = s.Clock.Capture().Pending; long minute = s.Clock.Time.AbsoluteMinute + 1;
                int construction = pending.Count(a => a.DueMinute == minute && CityHandlers.IsConstruction(a.HandlerId));
                int sitesBefore = s.World.City!.State.Structures.Count(x => !x.Construction.IsEmpty);
                var watch = Stopwatch.StartNew(); s.AdvanceOneMinute(); var ms = watch.Elapsed.TotalMilliseconds;
                int sitesAfter = s.World.City!.State.Structures.Count(x => !x.Construction.IsEmpty);
                buildTicks.Add(new { minute, ms, construction, completed = sitesBefore - sitesAfter, sites = sitesAfter,
                    entities = s.World.Spatial.Entities.Length, due = pending.Count(a => a.DueMinute == minute) });
                if (minute % 60 == 0) Console.WriteLine($"  {minute}: sites {sitesAfter}, {total.Elapsed.TotalSeconds:F1}s");
            }
        }
        // Medium places its fill Monday-Wednesday so the last wave has three
        // working days. Source construction has no deadline (ExAV
        // ConstructionSite), and a Thursday wave left sites open at the
        // accepted minute (owner decision, 1 December 2026).
        int waveCount = costHours != null ? 1 : mode == "medium" ? 3 : 4;
        for (int wave = 0; wave < waveCount; wave++)
        {
            Advance(BuildMinute + wave * 1440L);
            Checkpoint($"wave{wave}-start");
            var target = Math.Min(budget.Structures, placeable.Length + (int)((long)fillTotal * (wave + 1) / waveCount));
            var order = wave == 0 ? placeable.Concat(Enumerable.Range(0, int.MaxValue).Select(i => small[i % small.Length]))
                : Enumerable.Range(0, int.MaxValue).Select(i => small[(structures + i) % small.Length]);
            int first = structures;
            foreach (var d in order)
            {
                if (structures >= target) break;
                int found = -1;
                for (int i = cursor; i < cells.Count; i++)
                    if (Block(cells[i], d.SizeX, d.SizeY)) { found = i; break; }
                if (found < 0)
                {
                    if (instantiated.Count < placeable.Length && !instantiated.Contains(d.Reference)) { rejected.Add(new { family = "structure", definition = d.Reference, reason = "noVacantFootprint" }); continue; }
                    break;
                }
                var at = cells[found];
                if (d.SizeX == 1 && d.SizeY == 1 && instantiated.Count >= placeable.Length) cursor = found;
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
                structures++; instantiated.Add(d.Reference);
                if (structures % 250 == 0) Console.WriteLine($"  placed {structures}: last {placementMs[^1]:F1}ms, {total.Elapsed.TotalSeconds:F1}s");
            }
            waves.Add(new { minute = s.Clock.Time.AbsoluteMinute, placed = structures - first });
            Checkpoint($"wave{wave}-placed");
            Console.WriteLine($"{mode}: wave {wave} placed {structures - first} (total {structures}); {total.Elapsed.TotalSeconds:F1}s");
            MixedWire.ValidateAdmission(s);
        }
        Console.WriteLine($"{mode}: {structures} structures, {roadCells} road cells, {parcels}/{farms}/{forests} land; {total.Elapsed.TotalSeconds:F1}s");
        if (structures < budget.Structures) rejected.Add(new { family = "structure", reason = "noVacantFootprint", placed = structures, budget = budget.Structures });

        if (costHours is {} hours)
        {
            Advance(BuildMinute + hours * 60L);
            Cost(mode, directory, structures, placementMs, buildTicks, total.Elapsed.TotalSeconds);
            return;
        }

        // ---- Production construction lifecycle to the accepted minute -------------
        Advance(AcceptedMinute);
        var openSites = s.World.City!.State.Structures.Count(x => !x.Construction.IsEmpty);
        Console.WriteLine($"{mode}: accepted at {s.Clock.Time.AbsoluteMinute}, open sites {openSites}, producers {s.World.City.State.Producers.Length}, listeners {s.World.Stations!.Listeners.Length}, {total.Elapsed.TotalSeconds:F1}s");
        if (openSites != 0) throw new Exception($"{openSites} catalog sites did not complete by the accepted minute.");
        Validate(s, budget);
        var bytes = SaveCodec.Write(s); File.WriteAllBytes(Path.Combine(directory, "world.json"), bytes);
        checkpoints.Add($"accepted {s.Clock.Time.AbsoluteMinute} {Hash(bytes)}");
        // P8-26: the economy capacity probe starts from this accepted fixture only.
        if (acceptOnly) { Console.WriteLine($"{mode}: accepted fixture {Hash(bytes)} written; {total.Elapsed.TotalSeconds:F1}s"); return; }
        var build = new
        {
            structures, instantiatedDefinitions = instantiated.Count, placeableDefinitions = placeable.Length,
            roadCells, roads, parcels, farms, forests, rejected, waves, placementMs, stationMs = timings["station"],
            roadPreviewMs = timings.GetValueOrDefault("roadPreview") ?? [], buildTicks, checkpoints,
            buildSeconds = total.Elapsed.TotalSeconds
        };
        Measure(mode, directory, budget, bytes, railBytes, build);
    }

    // Production legality: admission, hosted platforms, exact car occupancy, one
    // callback per train, every structure complete or a known site, every
    // population owner a producer, every producer listener attached exactly once.
    static void Validate(MixedSessionState s, Budget budget)
    {
        MixedWire.ValidateAdmission(s);
        var w = s.World; var city = w.City!.State; var pending = s.Clock.Capture().Pending;
        if (w.Stations!.Buildings.Length != budget.Rings * 2 || w.Stations.Platforms.Length != budget.Rings * 2 ||
            w.Stations.Platforms.Any(p => p.HostId == null)) throw new Exception("Station/platform legality differs.");
        var fleet = s.Fleet!;
        if (fleet.Trains.Length != budget.Rings * 2 || fleet.Trains.Any(t => t.Cars.Length != budget.Length || t.State == TrainOperationalState.Unplaced))
            throw new Exception("Fleet differs.");
        if (w.Voxels.Count(v => v.Traffic?.Car != null) != budget.Rings * 2 * budget.Length) throw new Exception("Lost car occupancy.");
        foreach (var t in fleet.Trains)
            if (pending.Count(p => p.HandlerId == MixedSessionState.TrainHandler(t.Id)) != 1) throw new Exception("Train timer differs.");
        var handlers = pending.Select(p => p.HandlerId).ToHashSet(StringComparer.Ordinal);
        foreach (var x in city.Structures)
        {
            foreach (var c in x.Construction) if (c.Callback is {} a && !pending.Contains(a)) throw new Exception("Lost construction callback.");
            if (x.Subsidiary?.Callback is {} r && !handlers.Contains(r.HandlerId)) throw new Exception("Lost repricing callback.");
        }
        var listeners = w.Stations.Listeners.Select(l => l.ProviderId).ToArray();
        if (listeners.Distinct().Count() != listeners.Length) throw new Exception("Duplicate listener.");
        var producers = city.Producers.Select(p => p.OwnerId).ToHashSet();
        if (listeners.Any(id => !producers.Contains(id))) throw new Exception("Listener without a city producer.");
        if (city.HeatCallback is not {} heat || !pending.Contains(heat)) throw new Exception("Heat timer differs.");
    }

    static object Census(MixedSessionState s)
    {
        var w = s.World; var city = w.City!.State; var profile = w.City.Profile;
        var kinds = city.Structures.GroupBy(x => profile.Structure(x.Definition).Kind.ToString()).ToDictionary(g => g.Key, g => g.Count());
        var graph = w.Stations!;
        return new
        {
            minute = s.Clock.Time.AbsoluteMinute, structures = city.Structures.Length, kinds,
            sites = city.Structures.Count(x => !x.Construction.IsEmpty),
            automated = city.Structures.Count(x => x.Caller == CityConstructionCaller.Automated),
            constructionVoxels = city.Structures.Sum(x => x.Construction.Length),
            ground = city.Ground.Length, properties = city.Properties.Length, fences = city.Fences.Length,
            producers = city.Producers.Length, listeners = graph.Listeners.Length, plans = city.Plans.Length,
            entities = w.Spatial.Entities.Length, railwayVoxels = w.Voxels.Length,
            roadCells = w.Voxels.Count(v => v.Traffic?.Road != null), crossings = w.Voxels.Count(v => v.Traffic?.Road != null && v.Traffic.Rail != null),
            pending = s.Clock.Capture().Pending.Length, transactions = s.Construction.Accounts.Transactions.Length,
            lastSequence = s.Construction.Accounts.LastSequence, cash = s.Construction.Accounts.Cash,
            imports = graph.Buildings.Sum(b => (long)b.Imports.Today), exports = graph.Buildings.Sum(b => (long)b.Exports.Today),
            trainCalls = graph.Buildings.Sum(b => (long)b.Trains.Today)
        };
    }

    static void Measure(string mode, string directory, Budget budget, byte[] bytes, byte[] railBytes, object build)
    {
        var watch = Stopwatch.StartNew(); var s = Open(bytes); var reopenMs = watch.Elapsed.TotalMilliseconds;
        if (!bytes.SequenceEqual(SaveCodec.Write(s))) throw new Exception("Initial reopen differs.");
        var accepted = Census(s);
        var structures = s.World.City!.State.Structures;
        var profile = s.World.City.Profile;

        // Thirty independent edit branches on the accepted world: catalog
        // structure removal preview, removal commit plus same-site catalog
        // re-placement, and a one-cell road preview beside the city.
        var removalPreviewMs = new List<double>(); var editMs = new List<double>(); var candidateMs = new List<double>();
        var timed = structures.Where(x => x.Halves.IsEmpty && x.Construction.IsEmpty).ToArray();
        for (int i = 0; i < 30; i++)
        {
            var x = timed[i * timed.Length / 30];
            watch.Restart(); var capture = Candidate(s); candidateMs.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart(); var removal = FixedCityConstruction.PreviewRemoval(capture, x.Location, x.Id, x.Revision);
            removalPreviewMs.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            var removed = FixedCityConstruction.Commit(s, removal);
            var rebuilt = FixedCityConstruction.Commit(removed, FixedCityConstruction.Preview(Candidate(removed), x.Location, x.Definition, selectedHeight: x.Height));
            editMs.Add(watch.Elapsed.TotalMilliseconds);
            MixedWire.ValidateAdmission(rebuilt);
        }

        // Twenty-four simulated hours from Friday 23:00 across the Saturday
        // rotation, with a reopened twin compared at every whole hour.
        var ticks = new List<object>(); var days = new List<object>();
        var twin = Open(bytes);
        long end = AcceptedMinute + (budget.Companion ? CompanionDays * 1440 : Hours * 60);
        var dayTicks = new List<double>();
        while (s.Clock.Time.AbsoluteMinute < end)
        {
            long minute = s.Clock.Time.AbsoluteMinute + 1;
            var due = s.Clock.Capture().Pending.Where(p => p.DueMinute == minute).ToArray();
            watch.Restart(); s.AdvanceOneMinute(); var ms = watch.Elapsed.TotalMilliseconds;
            dayTicks.Add(ms);
            if (minute <= AcceptedMinute + Hours * 60)
                ticks.Add(new
                {
                    minute, ms, hour = minute % 60 == 0, midnight = minute % 1440 == 0, due = due.Length,
                    heat = due.Any(p => p.HandlerId == CityHandlers.Heat), development = due.Any(p => p.HandlerId == CityHandlers.Development),
                    construction = due.Count(p => CityHandlers.IsConstruction(p.HandlerId)),
                    repricing = due.Count(p => p.HandlerId.StartsWith("city/subsidiary/", StringComparison.Ordinal)),
                    stations = due.Count(p => p.HandlerId.StartsWith("station/", StringComparison.Ordinal) || p.HandlerId.StartsWith("platform/", StringComparison.Ordinal)),
                    trains = due.Count(p => p.HandlerId.StartsWith("train/", StringComparison.Ordinal)),
                    bells = s.DepartureBells.Length
                });
            twin.AdvanceOneMinute();
            if (minute % 60 == 0)
            {
                Validate(s, budget);
                // Reopen the twin from its own bytes at midnight and noon.
                if (minute % 720 == 0) twin = Open(SaveCodec.Write(twin));
                if (!SaveCodec.Write(s).SequenceEqual(SaveCodec.Write(twin))) throw new Exception("Continuation differs at " + minute);
            }
            if (minute % 1440 == AcceptedMinute % 1440)
            {
                days.Add(new { census = Census(s), tickMs = Stats(dayTicks) });
                Console.WriteLine($"  day {days.Count}: {JsonSerializer.Serialize(Census(s))}");
                dayTicks.Clear();
                if (days.Count == 1) File.WriteAllBytes(Path.Combine(directory, "world.json.day1"), SaveCodec.Write(s));
            }
        }
        var final = SaveCodec.Write(s);
        File.WriteAllBytes(Path.Combine(directory, "world.json.expected"), final);
        var initial = Open(bytes);
        var space = initial.World.Terrain.Space;
        var report = new
        {
            mode, budget, scope = "P7-32 legal mixed-city capacity: actual catalog producers through the production construction lifecycle; P8 economy and P11 performance/soak remain open",
            seed = Seed, landPriceScale = LandPriceScale, buildMinute = BuildMinute, acceptedMinute = AcceptedMinute,
            dimensions = new { h = space.HorizontalSize, v = space.VerticalSize, z = space.Levels },
            rings = budget.Rings, trains = budget.Rings * 2, cars = budget.Rings * 2 * budget.Length, stations = budget.Rings * 2, platforms = budget.Rings * 2,
            providers = initial.World.Stations!.Listeners.Length,
            stock = Stock.Binding, station = RailwayProfiles.Bundled.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference,
            saveSha256 = Hash(bytes), railwaySha256 = Hash(railBytes), expectedSha256 = Hash(final),
            contentSha256 = Hash(File.ReadAllBytes("src/FreeTrain.Online.Content/bundled-v2.json")),
            saveBytes = bytes.Length, packetBytes = StateTransfer.Serialize(MixedWire.Snapshot(initial, 1)).Length,
            reopenMs, accepted, build, candidateMs, removalPreviewMs, editMs, ticks, days,
            callbacks = initial.Clock.Capture().Pending.Length, finalCallbacks = s.Clock.Capture().Pending.Length,
            managedRetainedBytes = GC.GetTotalMemory(true)
        };
        File.WriteAllText(Path.Combine(directory, "measurement.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions(WireJson.CreateOptions()) { WriteIndented = true }) + "\n");
        Console.WriteLine($"City {mode}: exact {(end - AcceptedMinute) / 60}-hour continuation.");
    }

    static void Cost(string mode, string directory, int structures, List<double> placementMs, List<object> buildTicks, double seconds)
    {
        var placement = placementMs.Chunk(250).Select((c, i) => new
        {
            structures = i * 250 + c.Length, p50 = c.Order().ElementAt(c.Length / 2), mean = c.Average(), max = c.Max()
        }).ToArray();
        var ticks = buildTicks.Select(t => JsonSerializer.SerializeToElement(t)).ToArray();
        var hourly = ticks.Where(t => t.GetProperty("construction").GetInt32() > 0)
            .GroupBy(t => (t.GetProperty("minute").GetInt64() - 1) / 60).Select(g => new
            {
                hour = g.Key % 24, callbacks = g.Sum(t => t.GetProperty("construction").GetInt32()),
                ms = g.Sum(t => t.GetProperty("ms").GetDouble()),
                msPerCallback = g.Sum(t => t.GetProperty("ms").GetDouble()) / g.Sum(t => t.GetProperty("construction").GetInt32()),
                entities = g.Max(t => t.GetProperty("entities").GetInt32()), sites = g.Max(t => t.GetProperty("sites").GetInt32())
            }).ToArray();
        int callbacks = hourly.Sum(h => h.callbacks); double ms = hourly.Sum(h => h.ms);
        // Net of the minute's other work: subtract the median quiet (no
        // construction) minute from every construction minute.
        var quiet = ticks.Where(t => t.GetProperty("construction").GetInt32() == 0).Select(t => t.GetProperty("ms").GetDouble()).Order().ToArray();
        double quietMs = quiet.Length == 0 ? 0 : quiet[quiet.Length / 2];
        int constructionMinutes = ticks.Count(t => t.GetProperty("construction").GetInt32() > 0);
        double netMsPerCallback = callbacks == 0 ? 0 : (ms - quietMs * constructionMinutes) / callbacks;
        // Marginal cost: least-squares slope of minute ms against the minute's
        // construction callbacks (the intercept is the minute's other work).
        var xs = ticks.Select(t => (double)t.GetProperty("construction").GetInt32()).ToArray();
        var ys = ticks.Select(t => t.GetProperty("ms").GetDouble()).ToArray();
        double mx = xs.Average(), my = ys.Average();
        double sxx = xs.Sum(x => (x - mx) * (x - mx)), sxy = xs.Zip(ys).Sum(p => (p.First - mx) * (p.Second - my));
        double marginalMsPerCallback = sxx == 0 ? 0 : sxy / sxx, minuteInterceptMs = my - marginalMsPerCallback * mx;
        var report = new { mode, structures, seconds, placement, hourly, callbacks, ms, msPerCallback = callbacks == 0 ? 0 : ms / callbacks, quietMs, netMsPerCallback, marginalMsPerCallback, minuteInterceptMs };
        File.WriteAllText(Path.Combine(directory, "cost.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        foreach (var p in placement) Console.WriteLine($"placement {p.structures}: p50 {p.p50:F2} ms, mean {p.mean:F2} ms, max {p.max:F2} ms");
        foreach (var h in hourly) Console.WriteLine($"construction hour {h.hour}: {h.callbacks} callbacks, {h.msPerCallback:F3} ms/callback, {h.entities} entities, {h.sites} sites");
        Console.WriteLine($"{mode} cost: {structures} structures, {callbacks} callbacks, {report.msPerCallback:F3} ms/callback, quiet minute {quietMs:F2} ms, net {netMsPerCallback:F3} ms/callback, marginal {marginalMsPerCallback:F3} ms/callback + {minuteInterceptMs:F2} ms/minute; {seconds:F1}s");
    }

    static object Stats(List<double> v)
    {
        var a = v.OrderBy(x => x).ToArray();
        double At(double q) => a[Math.Max(0, (int)Math.Ceiling(a.Length * q) - 1)];
        return a.Length == 0 ? new { count = 0, p50 = 0.0, p95 = 0.0, max = 0.0 } : new { count = a.Length, p50 = At(.5), p95 = At(.95), max = a[^1] };
    }
}
