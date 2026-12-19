using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;

// P7-32: legal mixed-city capacity fixtures. CapacityCityScene (in
// FreeTrain.Online.Scenarios) builds every item through the production
// preview/commit operations and construction lifecycle; this probe writes the
// railway and city fixtures and measures the accepted world. Budgets come from
// EXAV-CITY-S/M/L; any shortfall is reported with its exact cause, never
// silently dropped.
static class CityCapacity
{
    public const long BuildMinute = CapacityCityScene.BuildMinute, AcceptedMinute = CapacityCityScene.AcceptedMinute;
    public const int Seed = CapacityCityScene.Seed, Hours = 24, CompanionDays = 7;
    public const double LandPriceScale = CapacityCityScene.LandPriceScale;
    static StockTrain Stock => CapacityCityScene.Stock;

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
        var budget = CapacityCityScene.For(mode);
        var total = Stopwatch.StartNew();
        Directory.CreateDirectory(directory);
        RailwayCapacity.Run(CapacityCityScene.RailwayMode(mode), Path.Combine(directory, "railway"));
        var railBytes = File.ReadAllBytes(Path.Combine(directory, "railway/world.json"));

        // Per-minute construction cost and the canonical save hashes at every
        // wave minute (after the day's construction, then after placement): the
        // construction-performance guard.
        var buildTicks = new List<object>(); var checkpoints = new List<string>();
        var tick = new Stopwatch(); long minute = 0; int construction = 0, due = 0, sitesBefore = 0;
        static int Sites(MixedSessionState s) => s.World.City!.State.Structures.Count(x => !x.Construction.IsEmpty);
        var hooks = new CityBuildHooks
        {
            Log = line => Console.WriteLine($"{line}; {total.Elapsed.TotalSeconds:F1}s"),
            Checkpoint = (name, s) => checkpoints.Add($"{name} {s.Clock.Time.AbsoluteMinute} {Hash(SaveCodec.Write(s))}"),
            BeforeMinute = s =>
            {
                var pending = s.Clock.Capture().Pending; minute = s.Clock.Time.AbsoluteMinute + 1;
                construction = pending.Count(a => a.DueMinute == minute && CityHandlers.IsConstruction(a.HandlerId));
                due = pending.Count(a => a.DueMinute == minute);
                sitesBefore = Sites(s);
                tick.Restart();
            },
            AfterMinute = s =>
            {
                var ms = tick.Elapsed.TotalMilliseconds; int sitesAfter = Sites(s);
                buildTicks.Add(new { minute, ms, construction, completed = sitesBefore - sitesAfter, sites = sitesAfter,
                    entities = s.World.Spatial.Entities.Length, due });
            }
        };
        var city = CapacityCityScene.Build(mode, costHours: costHours, hooks: hooks);
        if (costHours != null)
        {
            Cost(mode, directory, city.Structures, city.PlacementMs, buildTicks, total.Elapsed.TotalSeconds);
            return;
        }

        var bytes = SaveCodec.Write(city.Session); File.WriteAllBytes(Path.Combine(directory, "world.json"), bytes);
        checkpoints.Add($"accepted {city.Session.Clock.Time.AbsoluteMinute} {Hash(bytes)}");
        // P8-26: the economy capacity probe starts from this accepted fixture only.
        if (acceptOnly) { Console.WriteLine($"{mode}: accepted fixture {Hash(bytes)} written; {total.Elapsed.TotalSeconds:F1}s"); return; }
        var rejected = city.Rejected.Select(r => r switch
        {
            { Family: "road" } => (object)new { family = r.Family, from = r.From, to = r.To, reason = r.Reason },
            { Definition: {} definition } => new { family = r.Family, definition, reason = r.Reason },
            _ => new { family = r.Family, reason = r.Reason, placed = r.Placed, budget = r.Budget }
        }).ToArray();
        var build = new
        {
            structures = city.Structures, instantiatedDefinitions = city.InstantiatedDefinitions, placeableDefinitions = city.PlaceableDefinitions,
            roadCells = city.RoadCells, roads = city.Roads, parcels = city.Parcels, farms = city.Farms, forests = city.Forests, rejected,
            waves = city.Waves.Select(w => new { minute = w.Minute, placed = w.Placed }).ToArray(),
            placementMs = city.PlacementMs, stationMs = city.StationMs, roadPreviewMs = city.RoadPreviewMs, buildTicks, checkpoints,
            buildSeconds = total.Elapsed.TotalSeconds
        };
        Measure(mode, directory, budget, bytes, railBytes, build);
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

    static void Measure(string mode, string directory, CityBudget budget, byte[] bytes, byte[] railBytes, object build)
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
                CapacityCityScene.Validate(s, budget);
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

    static void Cost(string mode, string directory, int structures, IReadOnlyList<double> placementMs, List<object> buildTicks, double seconds)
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
