using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P7-29: a legal mixed city built only through SessionHost commands, then run
// on the production minute. An independent source-rule model predicts station
// scores, every hourly search step, its development draws, the halving
// searches, selection, fit and build. Milestones reopen exactly.
public class MixedCityScenarioTests(ITestOutputHelper output)
{
    internal const int Seed = 3;
    const long Start = 480, Horizon = 17280;
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static DefinitionRead Read(DefinitionReference d) => new(d.PackId, d.ContributionId, d.RecipeId);
    static PositionRead P(int x, int y, int z = 2) => new(x, y, z);
    internal static readonly DefinitionReference FixedHouse =
        City.Structures.Single(d => d.Reference.ContributionId == "{27D6D0C0-2B1A-4494-9257-14C208168075}-0:0").Reference;
    static readonly DefinitionReference Apartment =
        City.Structures.Single(d => d.Reference.ContributionId == "{C7536844-7CD0-49e0-8982-2819F5792B32}-0:0").Reference;
    static readonly DefinitionReference Half = City.Structures.First(d => d.Kind == CityStructureKind.Half).Reference;
    static readonly DefinitionReference Hedge = City.Ground.First(d => d.Handler == "fence" && d.Reference.ContributionId.EndsWith('4')).Reference;
    static readonly DefinitionReference Farm = City.Ground.First(d => d.Handler == "land-0d" && !d.ComputerCannotBuild).Reference;
    static readonly DefinitionReference Station = Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference;
    static readonly StockTrain Stock = RollingStockCatalog.Bundled.Trains
        .First(t => t.PermittedLengths.Contains(3) && t.Create(3).PackedCapacity > t.Create(3).NormalCapacity);
    // Protected owned parcel (fenced on its north edge) and owned farmland.
    static readonly Cube Parcel = new(new(16, 24, 2), 3, 3, 1), FarmCube = new(new(24, 26, 2), 3, 3, 1);
    internal static readonly Location FixedAt = new(22, 18, 2);
    static readonly Location ApartmentAt = new(42, 18, 2), HalfAt = new(38, 24, 2), Corner = new(36, 30, 2);
    // Owner setting used throughout the scenario's development trace.
    internal const double LandPriceScale = 2.5;

    internal static async Task<WireMessage> Send(SessionHost h, CommandPayload p, ParticipantContext? who = null)
    { var t = h.Enqueue(who ?? new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, p)); h.Pump(0); return await t; }
    internal static async Task<byte[]> Save(SessionHost h) { var t = h.CaptureSave(); h.Pump(0); return await t; }
    internal static async Task Ok(SessionHost h, CommandPayload p, string what)
    { var r = await Send(h, p); Assert.True(r is AcceptedMessage, what + ": " + r); }
    internal static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    internal static SessionHost Host(byte[] bytes) => new(Open(bytes), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    static CitySettingsValuesRead Wire(CitySettingsCandidate c) => new(c.LandPriceScale, c.MaximumPricePower, c.StrengthDiffusion,
        c.ReplacementFactor, c.PopulationScale, c.PopulationPower, c.Alpha, c.UpdateFrequencyHours, c.LandValuePower, c.Diffusion, c.BareConductivity,
        CityRoads: c.CityRoads ? true : null, BalancedGrowth: c.BalancedGrowth ? true : null);
    static (int, int, int) K(Location p) => (p.X, p.Y, p.Z);
    static string Stream(RandomStreamsState r) => JsonSerializer.Serialize(r.Streams.Single(x => x.Id == CityDevelopment.RandomStream));

    // ---- Construction through game commands --------------------------------------

    static MixedSessionState Empty()
    {
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, "Mixed city", new(64, 64, 16), 0,
            Enumerable.Repeat(new TerrainCell(2), 64 * 64), new(1, []), []);
        return new MixedSessionState(new(MixedWorld.FromTerrain(Rail, terrain)),
            TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, terrain.Name, new(64, 64, 16), 0)),
            clock: new(Start, 0, []), random: new RandomStreams(Seed).Capture());
    }

    static async Task<byte[]> Construct()
    {
        using var h = new SessionHost(Empty(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        (long e, long g, long m, string c) Q() { var s = h.Snapshot(); return (s.WorldEpoch, s.Mixed?.GeometryRevision ?? s.Terrain!.GeometryRevision, s.Tick, s.ContentVersion); }
        // Terrain: one raised corner away from the line.
        {
            var q = Q(); var cq = new CornerTerrainQuery(q.e, q.g, P(Corner.X, Corner.Y), "raise", ExpectedMinute: q.m);
            var p = h.PreviewCorner(cq); Assert.True(p.Legal, p.Reason); await Ok(h, new EditCornerCommand(cq), "terrain");
        }
        // Two parallel tracks, each to the edge of the map at both ends, and two stations between them.
        foreach (var (y, west, east) in new[] { (20, 11, 51), (22, 9, 53) })
        {
            var q = Q(); var rq = new RailwayQuery(q.e, q.g, q.c, P(west, y), P(east, y), "lay", "source", ExpectedMinute: q.m);
            var p = h.PreviewRailway(rq); Assert.True(p.Legal, p.Reason); await Ok(h, new EditRailwayCommand(rq), "rail");
        }
        foreach (var x in new[] { 20, 40 })
        {
            var q = Q(); var sq = new StationBuildingQuery(q.e, q.g, q.m, q.c, "place", P(x, 21), Read(Station), 0, 0);
            var p = h.PreviewStationBuilding(sq); Assert.True(p.Legal, p.Reason); await Ok(h, new EditStationBuildingCommand(sq, p.Cost), "station");
        }
        foreach (var y in new[] { 20, 22 }) foreach (var x in new[] { 21, 41 })
        {
            var q = Q(); var tq = new ThinPlatformQuery(q.e, q.g, q.m, q.c, "place", P(x, y), 2, 4, true, 0, 0);
            var p = h.PreviewThinPlatform(tq); Assert.True(p.Legal, p.Reason); await Ok(h, new EditThinPlatformCommand(tq, p.Cost), "platform");
        }
        // A road crossing both tracks.
        {
            var q = Q(); var rq = new RailwayQuery(q.e, q.g, q.c, P(30, 8), P(30, 34), "lay", "source", Infrastructure: "road",
                ExpectedMinute: q.m, RoadDefinition: Read(City.Roads[0].Reference));
            var p = h.PreviewRailway(rq); Assert.True(p.Legal, p.Reason);
            Assert.Equal(2, p.Cells.Count(c => c.CreatesCrossing == true));
            await Ok(h, new EditRailwayCommand(rq), "road");
        }
        async Task Land(string action, Cube c, DefinitionReference? d = null, int? side = null, bool line = false)
        {
            var q = Q(); var end = line ? P(c.End.X - 1, c.Corner.Y) : P(c.End.X - 1, c.End.Y - 1);
            var lq = new LandQuery(q.e, q.g, q.m, q.c, action, P(c.Corner.X, c.Corner.Y), end, d == null ? null : Read(d), side);
            var p = h.PreviewLand(lq); Assert.True(p.Legal, action + " " + p.Reason); await Ok(h, new TradeLandCommand(lq, p.Amount), action);
        }
        await Land("buy", Parcel);
        await Land("fence", Parcel, Hedge, 0, line: true);
        await Land("cover", FarmCube, Farm);
        async Task Structure(DefinitionReference d, Location at, int height = 0, CityHalfSelectionRead? half = null)
        {
            var q = Q(); var fq = new FixedCityQuery(q.e, q.g, q.m, q.c, "place", P(at.X, at.Y), Read(d), 0, 0, height, half);
            var p = h.PreviewFixedCity(fq); Assert.True(p.Legal, p.Reason); await Ok(h, new EditFixedCityCommand(fq, p.Cost), "structure");
        }
        await Structure(FixedHouse, FixedAt);
        await Structure(Apartment, ApartmentAt, 3);
        await Structure(Half, HalfAt, 0, new("back", 0, 0));
        // Two purchased formations: one Simple, one under a new TAT controller.
        {
            var s = h.Snapshot(); var b = Stock.Binding;
            var fq = new FleetTradeQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, "buy", new(b.PackId, b.Version, b.ContributionId), 3, 2, 0);
            await Ok(h, new TradeFleetCommand(fq, h.PreviewFleetTrade(fq).Price), "purchase");
        }
        {
            var b = RollingStockCatalog.Bundled.FleetProfile.Providers.Single(p => p.Kind == FleetControllerKind.Timetable).Binding;
            await Ok(h, new ManageFleetControllerCommand("create", 0, 0, "TAT", new(b.PackId, b.Version, b.ContributionId), null), "controller");
            var s = h.Snapshot(); var tat = s.Mixed!.Fleet!.Controllers.Single(c => c.Kind == "timetable"); var t = s.Mixed.Fleet.Trains[1];
            await Ok(h, new AssignFleetControllerCommand("train", t.Id, t.Revision, tat.Id, tat.Revision), "assign");
        }
        foreach (var (i, x, y, reverse) in new[] { (0, 19, 20, false), (1, 43, 22, true) })
        {
            var s = h.Snapshot();
            var dq = new FleetDeploymentQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, s.Mixed!.Fleet!.Trains[i].Id, "place", P(x, y), reverse);
            var p = h.PreviewFleetDeployment(dq); Assert.True(p.Legal, p.Reason); await Ok(h, new DeployFleetCommand(dq), "deploy");
        }
        var defaults = CitySettingsCandidate.From(new());
        await Ok(h, new ConfigureCitySettingsCommand(Wire(CitySettingsCandidate.From(CityDevelopmentSettings.NewCity)), Wire(defaults with { LandPriceScale = LandPriceScale })), "settings");
        Assert.Equal(Start, h.Snapshot().Tick); // construction spends no simulated time
        return await Save(h);
    }

    internal static readonly Lazy<Task<byte[]>> Constructed = new(Construct);

    [Fact]
    public async Task Commands_build_a_legal_mixed_city_with_every_delivered_family_and_reopen_exactly()
    {
        var bytes = await Constructed.Value;
        var s = Open(bytes); Assert.Equal(bytes, SaveCodec.Write(s));
        var w = s.World; var city = w.City!.State; var stations = w.Stations!;
        Assert.Equal(Start, s.Clock.Time.AbsoluteMinute);
        Assert.NotNull(w.Terrain.OccupantAt(Corner));
        Assert.Equal(2, stations.Buildings.Length); Assert.Equal(4, stations.Platforms.Length);
        Assert.All(stations.Platforms, p => Assert.NotNull(p.HostId));
        Assert.Equal(2, w.Voxels.Count(v => v.Kind == RailwayVoxelKind.Traffic && v.Traffic?.Road != null && v.Traffic.Rail != null && v.Traffic.Accessory != null));
        Assert.Equal(Parcel.Locations().OrderBy(K), city.Properties.Select(p => p.Location).OrderBy(K));
        Assert.Equal(3, city.Fences.Length);
        Assert.Equal(FarmCube.Locations().OrderBy(K), city.Ground.Select(g => g.Location).OrderBy(K));
        Assert.All(city.Ground, g => Assert.True(g.Owned));
        Assert.Equal([FixedHouse, Apartment, Half], city.Structures.Select(x => x.Definition));
        // Catalog buildings are unowned in the source; the half building is owned.
        Assert.All(city.Structures, x => Assert.Equal(CityConstructionCaller.CatalogPlayer, x.Caller));
        Assert.Equal([false, false, true], city.Structures.Select(x => x.Owned));
        Assert.Equal([1, 3, 0], city.Structures.Select(x => x.Construction.Length));
        var fleet = s.Fleet!;
        Assert.Equal(2, fleet.Trains.Length);
        Assert.Equal(LandPriceScale, city.Settings.LandPriceScale);
        Assert.Empty(city.Plans);
        Assert.Equal(s.Construction.Accounts.Transactions[^1].CashAfter, s.Construction.Accounts.Cash);
    }

    // ---- Independent source-rule model ------------------------------------------

    enum Occupancy { Free, Blocked, Unmodelled }
    sealed class OraclePlan
    {
        public CitySearchPhase Phase = CitySearchPhase.Start; public double Strength; public int Budget;
        public int[] Work = [0, 0, 0, 0]; public Location? Scanning = new Location(0, 0, 0); public CitySelectedPlan? Selected;
    }
    // World inputs: live land value, terrain and occupancy. Before any unowned
    // completed entity exists, owned entities, infrastructure and sites are
    // never replaceable and empty cells always are.
    sealed class View(MixedWorld before, MixedWorld after)
    {
        public readonly HashSet<Location> Built = [];
        public bool Inside(int x, int y) => after.Terrain.Space.ContainsHorizontal(new(x, y, 0));
        public int Ground(int x, int y) { var st = after.Terrain.Space.ToStorage(new(x, y, 0)); return after.Terrain.Cell(st.H, st.V).Ground; }
        public bool Mountain(Location p) => after.Terrain.OccupantAt(p)?.Kind == TerrainOccupantKind.Mountain;
        public int Land(Location p) => CityHeat.Value(after, p);
        public Occupancy At(Location p)
        {
            if (Built.Contains(p)) return Occupancy.Blocked;
            if (before.Spatial.At(p).Entity is not {} e) return Occupancy.Free;
            if (e.Owned) return Occupancy.Blocked;
            var structure = before.City!.State.Structures.SingleOrDefault(x => x.Id == e.Id);
            return structure is { Construction.Length: > 0 } ? Occupancy.Blocked : Occupancy.Unmodelled;
        }
    }
    sealed class Oracle(CityDevelopmentSettings settings)
    {
        static readonly CityBuilderPools Pools = CityBuilderPools.For(City);
        public readonly SortedDictionary<long, OraclePlan> Plans = [];
        public readonly List<string> Events = [];
        public void Midnight(long station, double imported, double exported, double trains)
        {
            if (!(trains > 0)) return;
            if (!Plans.TryGetValue(station, out var plan)) Plans[station] = plan = new();
            plan.Strength = (imported + exported * 0.1) * settings.StrengthDiffusion; plan.Budget = (int)trains;
        }
        // Source halving searches, transliterated: no bisect correction.
        static int First(IReadOnlyList<long> a, long price)
        {
            int n = a.Count >> 1, p = n;
            do { n = (n + 1) >> 1; p = a[p] >= price ? Math.Max(0, p - n) : Math.Min(a.Count - 1, p + n); } while (n > 1);
            return price > a[p] ? p + 1 : p;
        }
        static int Last(IReadOnlyList<long> a, long price)
        {
            int n = a.Count >> 1, p = n;
            do { n = (n + 1) >> 1; p = a[p] <= price ? Math.Min(a.Count - 1, p + n) : Math.Max(0, p - n); } while (n > 1);
            return price == a[Math.Min(a.Count - 1, p + 1)] ? Math.Min(a.Count - 1, p + 1) : p;
        }
        static int Legacy(double v) => double.IsFinite(v) && v > -2147483649.0 && v < 2147483648.0 ? (int)v : int.MinValue;
        public void Hour(long minute, int hour, View view, Location station, long id, Func<int, int> next)
        {
            var plan = Plans[id];
            if (plan.Budget <= 0) return;
            plan.Budget--;
            switch (plan.Phase)
            {
                case CitySearchPhase.Start:
                    if (plan.Strength <= 0) break;
                    if (hour < plan.Budget)
                    {
                        var amp = settings.PopulationBase + (int)(Math.Pow(view.Land(station), settings.PopulationPower) * settings.PopulationScale);
                        plan.Scanning = null;
                        for (var n = 0; n < 4 && plan.Scanning == null; n++)
                        {
                            var a = next(amp); var b = next(amp); var x = station.X + a - b;
                            a = next(amp); b = next(amp); var y = station.Y + a - b;
                            if (!view.Inside(x, y)) { Events.Add($"{minute} {id} pick-outside"); continue; }
                            var p = new Location(x, y, view.Ground(x, y));
                            switch (view.At(p))
                            {
                                case Occupancy.Free: plan.Scanning = p; break;
                                case Occupancy.Blocked: Events.Add($"{minute} {id} pick-blocked {p}"); break;
                                default: throw new InvalidOperationException($"Pick outside the model at {minute}: {p}");
                            }
                        }
                    }
                    if (plan.Scanning is {} sc && view.Inside(sc.X, sc.Y)) plan.Phase = CitySearchPhase.SelectStruct1;
                    else plan.Strength += plan.Strength * (1 - settings.StrengthDiffusion) / 7;
                    break;
                case CitySearchPhase.SelectStruct1:
                    var min = (long)(view.Land(plan.Scanning!.Value) * settings.LandPriceScale);
                    var max = Math.Max(min + 15, (int)(min * 1.2));
                    long[] S = [..Pools.Structures.Select(b => b.PricePerArea)], V = [..Pools.Variable.Select(b => b.PricePerArea)];
                    plan.Work = [First(S, min * 10000), Last(S, max * 10000), First(V, min * 10000), Last(V, max * 10000)];
                    plan.Phase = CitySearchPhase.SelectStruct2;
                    break;
                case CitySearchPhase.SelectStruct2:
                    int n1 = plan.Work[1] - plan.Work[0], n2 = plan.Work[3] - plan.Work[2], count = n1 + n2;
                    if (count <= 0) { plan.Phase = CitySearchPhase.End; Events.Add($"{minute} {id} empty-window"); break; }
                    int r; do r = next(count); while (r == count);
                    CityBuilder builder;
                    if (r < n1) builder = Pools.Structures[plan.Work[0] + r];
                    else if (r - n1 < plan.Work[3]) builder = Pools.Variable[plan.Work[2] + r - n1];
                    else { Events.Add($"{minute} {id} retry"); break; }
                    var at = plan.Scanning!.Value;
                    if (builder.Kind == CityBuilderKind.Land)
                    {
                        var price = City.GroundDefinition(builder.Reference).Price;
                        int Size() { var a = next(2); var b = next(2); return 4 + a - b; }
                        var sx = Size(); var sy = Size();
                        plan.Selected = new(builder.Reference, at, sx, sy, 1, price * 4, price * sx * sy);
                    }
                    else if (builder.Kind == CityBuilderKind.Fixed)
                    {
                        var d = City.Structure(builder.Reference);
                        plan.Selected = new(builder.Reference, at, d.SizeX, d.SizeY, d.MinimumHeight, d.UnitPrice, d.UnitPrice);
                    }
                    else throw new InvalidOperationException($"Variable selection outside the model at {minute}");
                    Events.Add($"{minute} {id} selected {builder.Kind} {builder.Reference.ContributionId} at {at}");
                    plan.Phase = CitySearchPhase.FitPlace;
                    break;
                case CitySearchPhase.FitPlace:
                case CitySearchPhase.Build:
                    var c = plan.Selected!; var x2 = c.Site.X + c.SizeX; var y2 = c.Site.Y + c.SizeY;
                    if (!view.Inside(c.Site.X, c.Site.Y) || !view.Inside(x2, c.Site.Y) || !view.Inside(c.Site.X, y2) || !view.Inside(x2, y2))
                    { plan.Phase = CitySearchPhase.Start; Events.Add($"{minute} {id} misplaced"); break; }
                    var cells = new List<Location>();
                    for (var x = c.Site.X; x < x2; x++) for (var y = c.Site.Y; y < y2; y++) cells.Add(new(x, y, c.Site.Z));
                    if (cells.Any(p => view.Ground(p.X, p.Y) != p.Z || view.Mountain(p)))
                    { plan.Phase = CitySearchPhase.Start; Events.Add($"{minute} {id} misplaced"); break; }
                    var volume = cells.SelectMany(p => Enumerable.Range(0, c.Height).Select(z => p with { Z = p.Z + z })).ToArray();
                    var occupied = volume.Select(view.At).ToArray();
                    if (occupied.Contains(Occupancy.Unmodelled)) throw new InvalidOperationException($"Fit outside the model at {minute}");
                    if (occupied.Contains(Occupancy.Blocked))
                    {
                        plan.Strength += Legacy(Math.Pow(c.Value, 1.0 / settings.MaximumPricePower));
                        plan.Phase = CitySearchPhase.Start; Events.Add($"{minute} {id} rejected"); break;
                    }
                    plan.Strength -= Math.Min(Math.Pow(c.FinalPrice, 1.0 / settings.MaximumPricePower), plan.Strength);
                    plan.Phase = CitySearchPhase.End;
                    foreach (var p in volume) view.Built.Add(p);
                    Events.Add($"{minute} {id} accepted {c.Definition.ContributionId} at {c.Site}");
                    break;
                case CitySearchPhase.End: plan.Phase = CitySearchPhase.Start; break;
            }
        }
    }

    // ---- Seeded integrated trace -------------------------------------------------

    internal sealed record Milestone(string Name, long Minute, byte[] Save);
    internal sealed record Trace(byte[] Constructed, List<Milestone> Milestones, List<string> Events, Dictionary<string, long> Facts);
    internal static readonly Lazy<Task<Trace>> Traced = new(Run);

    static async Task<Trace> Run()
    {
        var constructed = await Constructed.Value;
        var s = Open(constructed); var twin = Open(constructed);
        var oracle = new Oracle(s.World.City!.State.Settings);
        var probe = RandomStreams.Restore(s.Random.Capture());
        Func<int, int> next = probe[CityDevelopment.RandomStream].Next;
        var ids = s.World.Stations!.Buildings.Select(b => b.Id).Order().ToArray();
        // Independent weekly logs from each day's counts: fifth roots, raised on Saturday.
        var week = ids.ToDictionary(id => id, _ => new double[3]);
        var milestones = new List<Milestone> { new("constructed", Start, constructed) };
        var facts = new Dictionary<string, long>();
        void Fact(string key, long value) => facts.TryAdd(key, value);
        void Mark(string name)
        {
            var bytes = SaveCodec.Write(s);
            Assert.Equal(bytes, SaveCodec.Write(twin)); // twin reopened at the previous milestone
            twin = Open(bytes); Assert.Equal(bytes, SaveCodec.Write(twin));
            milestones.Add(new(name, s.Clock.Time.AbsoluteMinute, bytes));
        }
        // The half structure, parcel and farmland keep their owners; the
        // fixed and variable sites complete into new owned identities.
        var initial = s.World.City!.State;
        var protectedOwners = initial.Properties.Select(p => p.Id).Concat(initial.Ground.Select(g => g.Id))
            .Append(initial.Structures.Single(x => x.Definition == Half).Id).ToHashSet();
        while (s.Clock.Time.AbsoluteMinute < Horizon)
        {
            var before = s.World; var minute = s.Clock.Time.AbsoluteMinute + 1;
            s.AdvanceOneMinute(); twin.AdvanceOneMinute();
            Assert.Equal(minute, s.Clock.Time.AbsoluteMinute);
            var w = s.World; var city = w.City!.State;
            if (minute % 1440 == 0)
            {
                var saturday = s.Clock.Time.DayOfWeek == 6;
                foreach (var id in ids)
                {
                    var b = before.Stations!.Building(id); var after = w.Stations!.Building(id);
                    var logs = new[] { b.Imports, b.Exports, b.Trains }; var now = new[] { after.Imports, after.Exports, after.Trains };
                    for (var k = 0; k < 3; k++)
                    {
                        var sum = week[id][k] + Math.Pow(logs[k].Today, 1.0 / 5.0);
                        var last = saturday ? Math.Pow(sum / 7.0, 5.0) : logs[k].LastWeekPerDay;
                        week[id][k] = saturday ? 0 : sum;
                        Assert.Equal((0, logs[k].Today, last), (now[k].Today, now[k].Yesterday, now[k].LastWeekPerDay));
                    }
                    oracle.Midnight(id, now[0].LastWeekPerDay, now[1].LastWeekPerDay, now[2].LastWeekPerDay);
                }
                if (saturday && !facts.ContainsKey("rotation")) { Fact("rotation", minute); Mark("rotation"); }
            }
            else if (minute % 60 == 0)
            {
                var view = new View(before, w);
                foreach (var id in oracle.Plans.Keys.ToArray())
                    oracle.Hour(minute, (int)(minute / 60 % 24), view, before.Stations!.Building(id).Location, id, next);
            }
            if (minute % 60 == 0)
            {
                Assert.Equal(oracle.Plans.Keys, city.Plans.Select(p => p.StationId).Order());
                foreach (var plan in city.Plans)
                {
                    var o = oracle.Plans[plan.StationId];
                    Assert.Equal((o.Phase, o.Strength, o.Budget, o.Scanning, o.Selected),
                        (plan.Phase, plan.Strength, plan.Budget, plan.Scanning, plan.Selected));
                    Assert.Equal(o.Work, plan.Work.ToArray());
                }
                Assert.Equal(Stream(probe.Capture()), Stream(s.Random.Capture()));
            }
            foreach (var id in ids)
            {
                var b = w.Stations!.Building(id);
                if (b.Trains.Today > 0) Fact($"call-{id}", minute);
                if (b.Exports.Today > 0) Fact($"export-{id}", minute);
                if (b.Imports.Today > 0) Fact($"import-{id}", minute);
            }
            var owned = city.Structures.Where(x => x.Caller == CityConstructionCaller.CatalogPlayer).ToArray();
            if (owned.Any(x => x.Definition == FixedHouse && x.Construction.IsEmpty) && facts.TryAdd("fixed-complete", minute)) Mark("fixed-complete");
            if (owned.Any(x => x.Definition == Apartment && x.Construction.IsEmpty) && facts.TryAdd("variable-complete", minute)) Mark("variable-complete");
            if (city.Plans.Length > 0) Fact("plans", minute);
            var automated = city.Structures.Where(x => x.Caller == CityConstructionCaller.Automated).ToArray();
            if (automated.Any(x => x.Construction.Length > 0) && facts.TryAdd("site", minute))
            { Fact("site-id", automated.Single().Id); Mark("site"); }
            if (facts.ContainsKey("site") && automated.FirstOrDefault(x => x.Location == DevelopedAt && x.Construction.IsEmpty) is { } completed
                && facts.TryAdd("completed", minute))
            { Fact("completed-id", completed.Id); Mark("completed"); }
            Assert.All(protectedOwners, id => Assert.True(w.Spatial.Entities.Any(e => e.Id == id && e.Owned), $"owned {id} kept at {minute}"));
        }
        Mark("horizon");
        return new(constructed, milestones, oracle.Events, facts);
    }

    // Pinned results of seed 3 with the accepted settings; every hourly plan,
    // draw and weekly score up to them was checked against the model above.
    internal const long SiteMinute = 14640, CompletedMinute = 16532, SecondSiteMinute = 16080;
    internal static readonly DefinitionReference Developed =
        City.Structures.Single(d => d.Reference.ContributionId == "{95F5EF63-1B4D-4EE3-8BF3-4BD5B7AC5311}-0:2").Reference;
    internal static readonly Location DevelopedAt = new(39, 18, 2);

    [Fact]
    public async Task Seeded_service_and_development_match_the_independent_model_and_reopen_exactly_at_every_milestone()
    {
        var trace = await Traced.Value;
        var f = trace.Facts; var events = trace.Events;
        foreach (var e in events) output.WriteLine(e);
        foreach (var kv in f) output.WriteLine($"{kv.Key} {kv.Value}");
        var constructed = Open(trace.Constructed);
        long[] ids = [..constructed.World.Stations!.Buildings.Select(b => b.Id).Order()];
        long west = ids[0], east = ids[1];
        // Service from real city providers: both stations have calls, imports and exports.
        foreach (var id in ids) foreach (var k in new[] { "call", "import", "export" }) Assert.True(f.ContainsKey($"{k}-{id}"), $"{k}-{id}");
        Assert.True(f["fixed-complete"] < f[$"export-{west}"] || f["variable-complete"] < f[$"export-{east}"]);
        Assert.Equal((8640L, 8640L), (f["rotation"], f["plans"]));
        Assert.Equal((SiteMinute, CompletedMinute), (f["site"], f["completed"]));
        // Empty price windows and blocked picks precede both accepted sites.
        Assert.Contains(events, e => e.EndsWith("empty-window", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Contains(" pick-blocked ", StringComparison.Ordinal));
        Assert.Equal($"{SiteMinute} {east} accepted {Developed.ContributionId} at {DevelopedAt}",
            events.First(e => e.Contains(" accepted ", StringComparison.Ordinal)));
        Assert.Contains(events, e => e.StartsWith($"{SecondSiteMinute} {east} accepted ", StringComparison.Ordinal));

        var milestones = trace.Milestones.ToDictionary(m => m.Name);
        // Both catalog buildings completed into real providers with station listeners.
        var grown = Open(milestones["variable-complete"].Save).World;
        foreach (var d in new[] { FixedHouse, Apartment })
        {
            var owner = grown.City!.State.Structures.Single(x => x.Definition == d);
            Assert.Empty(owner.Construction);
            Assert.Contains(grown.City.State.Producers, p => p.OwnerId == owner.Id);
            Assert.NotEmpty(grown.Stations!.Listeners.Single(l => l.ProviderId == owner.Id).Stations);
        }
        var site = Open(milestones["site"].Save); var done = Open(milestones["completed"].Save); var end = Open(milestones["horizon"].Save);
        // The site: one automated, unowned, uncharged owner at the selected place.
        var building = Assert.Single(site.World.City!.State.Structures, x => x.Caller == CityConstructionCaller.Automated);
        Assert.Equal((f["site-id"], Developed, DevelopedAt, false), (building.Id, building.Definition, building.Location, building.Owned));
        Assert.Equal(City.Structure(Developed).Footprint(building.Height).Members.Length, building.Construction.Length);
        Assert.DoesNotContain(site.Construction.Accounts.Transactions, t => t.Operation == "cityDevelopment");
        Assert.Equal(CitySearchPhase.End, site.World.City.State.Plans.Single(p => p.StationId == east).Phase);
        Assert.Equal(0.0, site.World.City.State.Plans.Single(p => p.StationId == east).Strength);
        // Completion attaches the real provider and raises the east station's demand.
        var completed = Assert.Single(done.World.City!.State.Structures, x => x.Caller == CityConstructionCaller.Automated && x.Location == DevelopedAt);
        Assert.Equal((f["completed-id"], Developed, DevelopedAt, true), (completed.Id, completed.Definition, completed.Location, completed.Construction.IsEmpty));
        Assert.Contains(done.World.City.State.Producers, p => p.OwnerId == completed.Id);
        Assert.Contains(east, done.World.Stations!.Listeners.Single(l => l.ProviderId == completed.Id).Stations);
        Assert.True(StationCatchment.Demand(done.World.Stations, east, done.Clock.Time) > StationCatchment.Demand(site.World.Stations!, east, site.Clock.Time));
        // Passenger feedback raised land value at both stations from zero.
        foreach (var id in ids)
        {
            Assert.Equal(0, CityHeat.Value(constructed.World, constructed.World.Stations!.Building(id).Location));
            Assert.True(CityHeat.Value(site.World, site.World.Stations!.Building(id).Location) >= 20);
        }
        // Revenue was earned by both formations; the parcel and farmland stay owned.
        Assert.Contains(end.Construction.Accounts.Transactions, t => t.Operation == "stationUnload" && t.Revenue > 0);
        Assert.Equal(constructed.World.City!.State.Properties.Select(p => p.Location), end.World.City!.State.Properties.Select(p => p.Location));
        Assert.Equal(constructed.World.City.State.Fences.ToArray(), end.World.City.State.Fences.ToArray());
        Assert.Equal(end.Construction.Accounts.Transactions[^1].CashAfter, end.Construction.Accounts.Cash);

        // Browser fixtures: the minute before the build, the site and the completion.
        var resumed = Open(milestones["rotation"].Save);
        while (resumed.Clock.Time.AbsoluteMinute < SiteMinute - 1) resumed.AdvanceOneMinute();
        var baseline = SaveCodec.Write(resumed); resumed.AdvanceOneMinute();
        Assert.Equal(milestones["site"].Save, SaveCodec.Write(resumed));
        if (Environment.GetEnvironmentVariable("FREETRAIN_MIXED_CITY_OUTPUT") is {} path)
        {
            File.WriteAllBytes(path, baseline);
            File.WriteAllBytes(path + ".site.json", milestones["site"].Save);
            File.WriteAllBytes(path + ".completed.json", milestones["completed"].Save);
            File.WriteAllText(path + ".milestones.json", JsonSerializer.Serialize(new
            {
                seed = Seed, landPriceScale = LandPriceScale, siteMinute = SiteMinute, completedMinute = CompletedMinute,
                station = east.ToString(), otherStation = west.ToString(), siteId = building.Id.ToString(), completedId = completed.Id.ToString(),
                definition = Developed.ContributionId, location = new { x = DevelopedAt.X, y = DevelopedAt.Y, z = DevelopedAt.Z },
                demandBefore = StationCatchment.Demand(site.World.Stations!, east, site.Clock.Time),
                demandAfter = StationCatchment.Demand(done.World.Stations, east, done.Clock.Time),
            }));
        }
    }

    // ---- Producer demolition/rebuild and platform host disconnect ------------------

    [Fact]
    public async Task Producer_demolition_rebuild_and_host_disconnect_through_commands_continue_exactly()
    {
        var trace = await Traced.Value;
        var bytes = trace.Milestones.Single(m => m.Name == "completed").Save;
        using var h = Host(bytes);
        var start = Open(bytes); var east = start.World.Stations!.Buildings.Select(b => b.Id).Order().Last();
        var developed = start.World.City!.State.Structures.Single(x => x.Caller == CityConstructionCaller.Automated && x.Location == DevelopedAt);
        int Demand() { var s = Open(Save(h).Result); return StationCatchment.Demand(s.World.Stations!, east, s.Clock.Time); }
        async Task Reopened(string what)
        {
            var saved = await Save(h); using var copy = Host(saved);
            for (var i = 0; i < 30; i++) { await Ok(h, new StepCommand(), what); await Ok(copy, new StepCommand(), what); }
            Assert.Equal(await Save(h), await Save(copy));
        }
        var withProducer = Demand();
        // Demolish the developed producer: its listener and demand go in the same successor.
        {
            var snap = h.Snapshot();
            var q = new FixedCityQuery(snap.WorldEpoch, snap.Mixed!.GeometryRevision, snap.Tick, snap.ContentVersion, "remove",
                P(developed.Location.X, developed.Location.Y), null, developed.Id, developed.Revision);
            var p = h.PreviewFixedCity(q); Assert.True(p.Legal, p.Reason);
            await Ok(h, new EditFixedCityCommand(q, p.Cost), "demolish");
            var after = h.Snapshot().Mixed!;
            Assert.DoesNotContain(after.City!.Structures, x => x.Id == developed.Id);
            Assert.DoesNotContain(after.StationGraph!.Listeners, l => l.ProviderId == developed.Id);
            Assert.True(Demand() < withProducer);
        }
        await Reopened("after demolition");
        // Rebuild it from the catalog: a new site that completes into a new provider.
        {
            var snap = h.Snapshot();
            var q = new FixedCityQuery(snap.WorldEpoch, snap.Mixed!.GeometryRevision, snap.Tick, snap.ContentVersion, "place",
                P(developed.Location.X, developed.Location.Y), Read(developed.Definition), 0, 0);
            var p = h.PreviewFixedCity(q); Assert.True(p.Legal, p.Reason);
            await Ok(h, new EditFixedCityCommand(q, p.Cost), "rebuild");
        }
        await Reopened("rebuilding");
        for (var i = 0; i < 2000 && h.Snapshot().Mixed!.City!.Structures.Any(x => x.Location == P(developed.Location.X, developed.Location.Y) && x.Construction.Length > 0); i++)
            await Ok(h, new StepCommand(), "complete");
        var rebuilt = h.Snapshot().Mixed!.City!.Structures.Single(x => x.Location == P(developed.Location.X, developed.Location.Y));
        Assert.Empty(rebuilt.Construction); Assert.NotEqual(developed.Id, rebuilt.Id);
        Assert.Contains(east, h.Snapshot().Mixed!.StationGraph!.Listeners.Single(l => l.ProviderId == rebuilt.Id).Stations);
        Assert.Contains(h.Snapshot().Mixed!.City!.Producers, p => p.OwnerId == rebuilt.Id);
        await Reopened("rebuilt");
        // Disconnect both east platforms at 01:00: real yards pass through and the
        // station records no calls while the west station keeps serving.
        while (h.Snapshot().Tick % 1440 != 60) await Ok(h, new StepCommand(), "to 01:00");
        var west = start.World.Stations.Buildings.Select(b => b.Id).Order().First();
        var hosted = h.Snapshot().Mixed!.StationGraph!.Platforms.Where(p => p.HostId == east).ToArray();
        Assert.Equal(2, hosted.Length);
        foreach (var platform in hosted)
        {
            var snap = h.Snapshot(); var current = snap.Mixed!.StationGraph!.Platforms.Single(p => p.Id == platform.Id);
            var q = new PlatformPropertiesQuery(snap.WorldEpoch, snap.Mixed.GeometryRevision, snap.ContentVersion, current.Id, current.Revision);
            await Ok(h, new EditPlatformPropertiesCommand(q, current.Name, current.Bell, null, 0, 0), "disconnect");
        }
        Assert.DoesNotContain(h.Snapshot().Mixed!.StationGraph!.Platforms, p => p.HostId == east);
        StationLogRead Calls(long id) => h.Snapshot().Mixed!.StationGraph!.Buildings.Single(b => b.Id == id).Trains;
        var (calls, westCalls) = (Calls(east), Calls(west));
        for (var i = 0; i < 240; i++) await Ok(h, new StepCommand(), "pass through");
        Assert.Equal(calls.Today, Calls(east).Today);
        Assert.True(Calls(west).Today > westCalls.Today);
        await Reopened("disconnected");
        // Reconnect: calls resume.
        foreach (var platform in hosted)
        {
            var snap = h.Snapshot(); var current = snap.Mixed!.StationGraph!.Platforms.Single(p => p.Id == platform.Id);
            var q = new PlatformPropertiesQuery(snap.WorldEpoch, snap.Mixed.GeometryRevision, snap.ContentVersion, current.Id, current.Revision);
            var c = h.PlatformProperties(q).Candidates.Single(c => c.IsStation && c.Id == east);
            await Ok(h, new EditPlatformPropertiesCommand(q, current.Name, current.Bell, c.Id, c.Revision, c.StationRevision), "reconnect");
        }
        var resumed = h.Snapshot().Mixed!.StationGraph!.Buildings.Single(b => b.Id == east).Trains;
        for (var i = 0; i < 600 && h.Snapshot().Mixed!.StationGraph!.Buildings.Single(b => b.Id == east).Trains.Today <= resumed.Today; i++)
            await Ok(h, new StepCommand(), "resume");
        Assert.True(h.Snapshot().Mixed!.StationGraph!.Buildings.Single(b => b.Id == east).Trains.Today > resumed.Today);
        await Reopened("reconnected");
    }
}
