using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P7-26: scheduled development search and station-score consumers. Literal
// P7-02 vectors and scripted SCN-023 phases run through the production
// SearchPlan port on real worlds. Live traces use the saved development stream
// and compare every hour with an independent source-rule oracle.
public class CityDevelopmentSearchTests
{
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile Profile => Rail.City!;
    static readonly Location S = new(21, 16, 2);
    static StationDefinition Station => Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1);
    const long Saturday = 6 * 1440; // DayOfWeek 6 starts at minute 8640.

    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial/city-fixtures.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument doc, string group) =>
        doc.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();

    // Uniform heat: q=11 gives land value 20 everywhere, q=0 gives 0.
    static MixedSessionState Scene(long minute, float q = 11, int seed = 7, Location[]? stations = null)
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Development", new(40, 32, 16), 0);
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, request.Name, new(40, 32, 16), 0,
            Enumerable.Repeat(new TerrainCell(2), 40 * 32), new(1, []), []);
        var city = CityGraph.Empty(Profile, terrain.Space);
        city = new(Profile, city.State with { Heat = city.State.Heat with { Q = [..city.State.Heat.Q.Select(_ => q)] } });
        var s = new MixedSessionState(new(new MixedWorld(Rail, terrain, new(1, []), [], [], city: city)), TerrainProvenance.From(request),
            clock: new(minute, 0, []), random: new RandomStreams(seed).Capture());
        foreach (var at in stations ?? [S]) s = Build(s, at);
        return s;
    }
    static MixedSessionState Build(MixedSessionState s, Location at)
    {
        var plan = StationBuildingConstruction.Preview(s.World, at, Station.Reference);
        Assert.True(plan.Legal, plan.Reason);
        return StationBuildingConstruction.Commit(s, plan);
    }
    static MixedSessionState Reopen(MixedSessionState s, MixedWorld w, ClockState? clock = null) =>
        new(new(w, s.Construction.Accounts), s.Provenance, clock: clock ?? s.Clock.Capture(), random: s.Random.Capture(), revision: s.Revision);
    static MixedSessionState Logs(MixedSessionState s, long id, StationTransportLog imports, StationTransportLog exports, StationTransportLog trains)
    {
        var w = s.World; var g = w.Stations!;
        var stations = new StationGraph(g.Profile, g.Buildings.Select(b => b.Id == id ? b with { Imports = imports, Exports = exports, Trains = trains } : b),
            g.Platforms, g.Passages, g.NextStationName, g.NextPlatformName, g.Listeners, g.ListenerMemberships);
        return Reopen(s, new MixedWorld(w.Profile, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.Revision, w.SpeedLimits, w.Fleet, stations, w.City, w.Economy));
    }
    static MixedSessionState Scn023(MixedSessionState s, long id) =>
        Logs(s, id, new(LastWeekPerDay: 100), new(LastWeekPerDay: 200), new(LastWeekPerDay: 7.9));
    static MixedSessionState Scn023(long minute) { var s = Scene(minute); return Scn023(s, Id(s)); }
    static MixedSessionState City(MixedSessionState s, CityState state, ClockState? clock = null)
    {
        var w = s.World;
        return Reopen(s, new MixedWorld(w.Profile, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.Revision, w.SpeedLimits, w.Fleet,
            w.Stations, new(w.City!.Profile, state), w.Economy), clock);
    }
    static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static void To(MixedSessionState s, long minute) { while (s.Clock.Time.AbsoluteMinute < minute) s.AdvanceOneMinute(); }
    static CitySearchPlan PlanOf(MixedSessionState s, long id) => s.World.City!.State.Plans.Single(p => p.StationId == id);
    static long Id(MixedSessionState s, int index = 0) => s.World.Stations!.Buildings.OrderBy(b => b.Id).ElementAt(index).Id;
    static string Key(RandomStreamState x) => x.Id + ":" + x.State.Index + ":" + string.Join(',', x.State.Values);
    // The stock market's own streams (P8-14) advance with its opening and updates.
    static string Others(RandomStreamsState r) =>
        string.Join("|", r.Streams.Where(x => x.Id is not (CityDevelopment.RandomStream or "land-selection" or "construction") && !x.Id.StartsWith("stock-", StringComparison.Ordinal)).Select(Key));
    static string Stream(RandomStreamsState r, bool development) =>
        string.Join("|", r.Streams.Where(x => (x.Id == CityDevelopment.RandomStream) == development).Select(Key));
    // Scripted draws: Next(0) consumes a sample and returns 0, like GameRandom.
    static Func<int, int> Script(IEnumerable<int> values, List<(int Bound, int Value)> draws)
    {
        var queue = new Queue<int>(values);
        return bound => { var v = queue.Dequeue(); Assert.True(bound == 0 ? v == 0 : v >= 0 && v < bound); draws.Add((bound, v)); return v; };
    }
    static void Work(CitySearchPlan plan, params int[] expected) => Assert.Equal(expected, plan.Work.ToArray());

    // ---- Literal P7-02 vectors ------------------------------------------------

    [Fact]
    public void Four_pickPlace_vectors_bind_X_then_Y_draws_retries_and_the_UNPLACED_result()
    {
        using var doc = Fixtures(); var count = 0;
        foreach (var c in Cases(doc, "randomFlows").Where(c => c.GetProperty("input").GetProperty("kind").GetString() == "pickPlace"))
        {
            var input = c.GetProperty("input"); var expected = c.GetProperty("expected"); count++;
            var draws = new List<(int, int)>(); var tried = new List<int[]>();
            var legal = new Queue<bool>(input.GetProperty("legal").EnumerateArray().Select(v => v.GetBoolean()));
            var b = input.GetProperty("base");
            var result = CityDevelopmentSearch.PickPlace(new(b[0].GetInt32(), b[1].GetInt32(), 2), input.GetProperty("amp").GetInt32(),
                Script(input.GetProperty("values").EnumerateArray().Select(v => v.GetInt32()), draws),
                (x, y) => { tried.Add([x, y]); return legal.Dequeue() ? new Location(x, y, 2) : null; });
            Assert.Equal(expected.GetProperty("random").EnumerateArray().Select(d =>
            {
                Assert.Equal(CityDevelopment.RandomStream, d.GetProperty("stream").GetString());
                return (d.GetProperty("bound").GetInt32(), d.GetProperty("value").GetInt32());
            }), draws);
            Assert.Equal(expected.GetProperty("result").EnumerateArray().Select(p => new[] { p[0].GetInt32(), p[1].GetInt32() }), tried);
            Assert.Empty(legal);
            var last = input.GetProperty("legal").EnumerateArray().Last().GetBoolean();
            Assert.Equal(last ? new Location(tried[^1][0], tried[^1][1], 2) : null, result);
            Assert.True(draws.Count <= 4 * CityDevelopmentSearch.PickAttempts); // bounded work
        }
        Assert.Equal(4, count);
    }

    [Fact]
    public void FitPlace_penalty_keeps_in_range_truncation_and_the_stable_runtime_integer_indefinite_value()
    {
        // CITY-D023. 73^5 fits Int32; 74^5 and every bundled V2 plan value do not.
        Assert.Equal(2073071593, CityDevelopmentSearch.LegacyInt32(73.0 * 73 * 73 * 73 * 73));
        Assert.Equal(int.MinValue, CityDevelopmentSearch.LegacyInt32(74.0 * 74 * 74 * 74 * 74));
        Assert.Equal(int.MinValue, CityDevelopmentSearch.LegacyInt32(Math.Pow(800000, 1.0 / 0.2)));
        Assert.Equal(int.MaxValue, CityDevelopmentSearch.LegacyInt32(2147483647.9));
        Assert.Equal(int.MinValue, CityDevelopmentSearch.LegacyInt32(-2147483648.9));
        Assert.Equal(-3, CityDevelopmentSearch.LegacyInt32(-3.7));
        foreach (var v in new[] { 2147483648.0, -2147483649.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Assert.Equal(int.MinValue, CityDevelopmentSearch.LegacyInt32(v));
        Assert.Equal(1.0 / 0.2, 5.0); // the default reciprocal power is exactly five
    }

    // ---- EXAV-SCN-023 scripted phases on a real station world -------------------

    [Fact]
    public void SCN023_midnight_creates_24_7_and_scripted_hours_walk_every_phase_with_named_draws()
    {
        var s = Scn023(GameTime.StartMinute);
        var id = Id(s); var w = s.World; var pools = CityBuilderPools.For(Profile);
        var state = CityDevelopmentSearch.Midnight(w, w.City!.State);
        var plan = Assert.Single(state.Plans);
        Assert.Equal((id, CitySearchPhase.Start, 24.0, 7), (plan.StationId, plan.Phase, plan.Strength, plan.Budget));
        Work(plan, 0, 0, 0, 0); Assert.Equal(new Location(0, 0, 0), plan.Scanning); Assert.Null(plan.Selected);
        var draws = new List<(int Bound, int Value)>();

        // Hour 1: 1 < budget 6. amp = 10 + trunc(20*0.1) = 12; X=21+3-1, Y=16+0-2.
        (plan, state) = CityDevelopmentSearch.Process(w, state, plan, 1, pools, Script([3, 1, 0, 2], draws));
        var site = new Location(23, 14, 2);
        Assert.Equal((CitySearchPhase.SelectStruct1, 6, site, 24.0), (plan.Phase, plan.Budget, plan.Scanning!.Value, plan.Strength));
        // Hour 2: land 20 gives the V2 window 200000..350000, work [0,30,0,0].
        Assert.Equal((200000L, 350000L), CityDevelopment.PriceWindow(CityHeat.Value(w, site), state.Settings));
        (plan, state) = CityDevelopmentSearch.Process(w, state, plan, 2, pools, Script([], draws));
        Work(plan, 0, 30, 0, 0); Assert.Equal((CitySearchPhase.SelectStruct2, 5), (plan.Phase, plan.Budget));
        // Hour 3: Next(30)=0 is a greenhouse land builder; its plan draws 4+0-1 by 4+1-0.
        var greenhouse = pools.Structures[0];
        Assert.Equal((CityBuilderKind.Land, "vinyl", 200000L), (greenhouse.Kind, Profile.GroundDefinition(greenhouse.Reference).Handler, greenhouse.Price));
        (plan, state) = CityDevelopmentSearch.Process(w, state, plan, 3, pools, Script([0, 0, 1, 1, 0], draws));
        Assert.Equal(new CitySelectedPlan(greenhouse.Reference, site, 3, 5, 1, 800000, 3000000), plan.Selected);
        Assert.Equal((CitySearchPhase.FitPlace, 4), (plan.Phase, plan.Budget));
        Assert.Equal(new CityLandCache(site, 3, 5, 300, 0), Assert.Single(state.LandCache));
        var drafted = state;
        // Hour 4: empty level ground fits. Process reports the accepted fit as
        // Build; the hourly caller then removes, builds and reduces strength
        // in the same call (P7-27, CityDevelopmentBuildTests).
        (plan, state) = CityDevelopmentSearch.Process(w, state, plan, 4, pools, Script([], draws));
        Assert.Equal((CitySearchPhase.Build, 3, 24.0), (plan.Phase, plan.Budget, plan.Strength));
        Assert.Same(drafted, state);
        // A plan saved in Build by P7-26 repeats FitPlace at each step without
        // drawing; hour 8 has no budget and changes nothing.
        for (var hour = 5; hour <= 7; hour++)
            (plan, state) = CityDevelopmentSearch.Process(w, state, plan, hour, pools, Script([], draws));
        Assert.Equal((CitySearchPhase.Build, 0), (plan.Phase, plan.Budget));
        var spent = plan;
        Assert.Same(spent, CityDevelopmentSearch.Process(w, state, plan, 8, pools, Script([], draws)).Plan);
        Assert.Equal(new (int, int)[] { (12, 3), (12, 1), (12, 0), (12, 2), (30, 0), (2, 0), (2, 1), (2, 1), (2, 0) }, draws);
        // The saved continuation is admissible at every phase.
        _ = new CityGraph(Profile, state with { Plans = [plan] });

        // Midnight updates the existing plan's strength and budget only.
        var updated = Assert.Single(CityDevelopmentSearch.Midnight(w, state with { Plans = [plan] }).Plans);
        Assert.Equal(plan with { Strength = 24, Budget = 7 }, updated);
    }

    [Fact]
    public void Rejected_fit_adds_the_integer_indefinite_penalty_and_misplaced_cubes_restart_without_one()
    {
        var s = Scn023(GameTime.StartMinute);
        var site = new Location(23, 14, 2); var pools = CityBuilderPools.For(Profile);
        var plan = new CitySearchPlan(Id(s), CitySearchPhase.FitPlace, 24, 3, [0, 30, 0, 0], site,
            new(pools.Structures[0].Reference, site, 3, 5, 1, 800000, 3000000));
        // An owned parcel inside the cube is not replaceable.
        var city = s.World.City!.State;
        var owned = LandTradingTests.With(s, city with { Properties = [new(s.World.Spatial.NextEntityId, 0, new(24, 16, 2))] });
        var (rejected, after) = CityDevelopmentSearch.Process(owned.World, owned.World.City!.State, plan, 9, pools, Script([], []));
        Assert.Equal((CitySearchPhase.Start, 2, 24.0 + int.MinValue), (rejected.Phase, rejected.Budget, rejected.Strength));
        Assert.Equal(plan.Selected, rejected.Selected); // the source keeps its stale plan
        Assert.Same(owned.World.City.State, after);
        // A negative strength stops Start without drawing until midnight resets it.
        var draws = new List<(int, int)>();
        var idle = CityDevelopmentSearch.Process(owned.World, after, rejected, 10, pools, Script([], draws)).Plan;
        Assert.Equal((CitySearchPhase.Start, 1, 24.0 + int.MinValue), (idle.Phase, idle.Budget, idle.Strength)); Assert.Empty(draws);
        _ = new CityGraph(Profile, after with { Plans = [rejected] });

        // isOutsideWorld tests the exclusive far corners: a cube whose last
        // column is inside but whose far end is outside restarts at Start.
        var space = s.World.Terrain.Space;
        var edge = Enumerable.Range(0, 60).Select(x => new Location(x, 14, 2))
            .First(p => space.ContainsHorizontal(p) && space.ContainsHorizontal(p with { X = p.X + 2 }) && !space.ContainsHorizontal(p with { X = p.X + 3 }));
        var far = new CitySelectedPlan(pools.Structures[0].Reference, edge, 3, 3, 1, 800000, 1800000);
        Assert.All(new Cube(edge, 3, 3, 1).Locations(), l => Assert.True(space.ContainsVoxel(l)));
        Assert.True(CityDevelopmentSearch.OutsideWorld(space, new(edge, 3, 3, 1)));
        var misplaced = CityDevelopmentSearch.Process(s.World, s.World.City.State, plan with { Scanning = edge, Selected = far }, 9, pools, Script([], [])).Plan;
        Assert.Equal((CitySearchPhase.Start, 24.0), (misplaced.Phase, misplaced.Strength));
        // A raised column inside the cube is not on the ground.
        var raised = s.World.Terrain.Space.ToStorage(new(24, 15, 2));
        var cells = s.World.Terrain.Cells.SetItem(raised.V * 40 + raised.H, new TerrainCell(3, TerrainSurface.Cut));
        var t = s.World.Terrain;
        var hill = LandTradingTests.With(s, s.World.City.State, new TerrainWorld(t.Profile, t.Name, new(40, 32, 16), 0, cells, t.Spatial.Capture(), []));
        Assert.Equal(CityFit.Misplaced, CityDevelopmentSearch.Fit(hill.World, plan.Selected!, 20));
        Assert.Equal(CityFit.Accepted, CityDevelopmentSearch.Fit(s.World, plan.Selected!, 20));
    }

    [Fact]
    public void Tall_variable_plans_pass_the_z_blind_corner_test_and_cells_above_the_world_add_no_entities()
    {
        // CITY-D022: ground 13 of 16 levels; a five-floor plan reaches z 18.
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Tall", new(40, 32, 16), 0);
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, request.Name, new(40, 32, 16), 0,
            Enumerable.Repeat(new TerrainCell(13), 40 * 32), new(1, []), []);
        var world = new MixedWorld(Rail, terrain, new(1, []), [], [], city: CityGraph.Empty(Profile, terrain.Space));
        var variable = Profile.Structures.First(d => d.Kind == CityStructureKind.Variable && !d.ComputerCannotBuild && d.MinimumHeight <= 5 && d.MaximumHeight >= 5);
        var site = new Location(20, 14, 13);
        var plan = new CitySelectedPlan(variable.Reference, site, variable.SizeX, variable.SizeY, 5, variable.Price(5), variable.Price(5));
        var cube = new Cube(site, plan.SizeX, plan.SizeY, plan.Height);
        Assert.Contains(cube.Locations(), l => !terrain.Space.ContainsVoxel(l));
        Assert.False(CityDevelopmentSearch.OutsideWorld(terrain.Space, cube));
        Assert.Empty(world.Spatial.Intersecting(cube));
        Assert.Equal(CityFit.Accepted, CityDevelopmentSearch.Fit(world, plan, 0));
        // The saved plan may extend above the world; its site may not.
        var station = Build(new MixedSessionState(new(world), TerrainProvenance.From(request), clock: new(GameTime.StartMinute, 0, [])),
            new(10, 14, 13));
        var state = station.World.City!.State with { Plans = [new(Id(station), CitySearchPhase.Build, 1, 0, [0, 0, 0, 0], site, plan)] };
        _ = City(station, state);
        Assert.Throws<ArgumentException>(() => City(station, state with { Plans = [state.Plans[0] with { Scanning = site with { Z = 16 }, Selected = plan with { Site = site with { Z = 16 } } }] }));
    }

    [Fact]
    public void Start_gates_reuse_stale_scanning_grow_strength_without_a_place_and_End_needs_no_draw()
    {
        var s = Scn023(GameTime.StartMinute);
        var w = s.World; var pools = CityBuilderPools.For(Profile);
        var state = CityDevelopmentSearch.Midnight(w, w.City!.State); var fresh = state.Plans[0];
        var draws = new List<(int, int)>();
        // Hour 6 is not below the decremented budget 6: no pick. The initial
        // (0,0,0) is outside this world, so strength grows by (1-0.2)/7.
        var grown = CityDevelopmentSearch.Process(w, state, fresh, 6, pools, Script([], draws)).Plan;
        Assert.Equal((CitySearchPhase.Start, 6, 24 + 24 * (1 - 0.2) / 7), (grown.Phase, grown.Budget, grown.Strength));
        Assert.False(w.Terrain.Space.ContainsHorizontal(new(0, 0, 0)));
        // A stale inside scan from an earlier cycle advances without drawing.
        var stale = CityDevelopmentSearch.Process(w, state, fresh with { Scanning = new(23, 14, 2) }, 6, pools, Script([], draws)).Plan;
        Assert.Equal((CitySearchPhase.SelectStruct1, new Location(23, 14, 2)), (stale.Phase, stale.Scanning!.Value));
        Assert.Empty(draws);
        // Zero amplitude: four attempts land on the owned station; UNPLACED.
        // Candidates: inside, at the ground level, above water, empty or replaceable.
        Assert.Equal(new Location(23, 14, 2), CityDevelopmentSearch.Candidate(w, 23, 14));
        Assert.Null(CityDevelopmentSearch.Candidate(w, S.X, S.Y));
        Assert.Null(CityDevelopmentSearch.Candidate(w, 0, 0));
        var wet = w.Terrain;
        wet = new TerrainWorld(wet.Profile, wet.Name, new(40, 32, 16), 3, wet.Cells, wet.Spatial.Capture(), []);
        Assert.Null(CityDevelopmentSearch.Candidate(LandTradingTests.With(s, w.City.State, wet).World, 23, 14));
        var narrow = state with { Settings = state.Settings with { PopulationBase = 0, PopulationScale = 0 } };
        var none = CityDevelopmentSearch.Process(w, narrow, fresh, 1, pools, Script(Enumerable.Repeat(0, 16), draws)).Plan;
        Assert.Equal(Enumerable.Repeat((0, 0), 16), draws);
        Assert.Equal((CitySearchPhase.Start, (Location?)null, 24 + 24 * (1 - 0.2) / 7), (none.Phase, none.Scanning, none.Strength));
        _ = new CityGraph(Profile, narrow with { Plans = [none] });
        // Land value 0: window 0..150000 selects nothing; End then Start, no draw.
        var cold = City(s, w.City.State with { Heat = w.City.State.Heat with { Q = [..w.City.State.Heat.Q.Select(_ => 0f)] } }).World;
        draws.Clear();
        var plan = fresh with { Phase = CitySearchPhase.SelectStruct1, Scanning = new(23, 14, 2) };
        plan = CityDevelopmentSearch.Process(cold, state, plan, 2, pools, Script([], draws)).Plan; Work(plan, 0, 0, 0, 0);
        plan = CityDevelopmentSearch.Process(cold, state, plan, 3, pools, Script([], draws)).Plan;
        Assert.Equal(CitySearchPhase.End, plan.Phase);
        plan = CityDevelopmentSearch.Process(cold, state, plan, 4, pools, Script([], draws)).Plan;
        Assert.Equal((CitySearchPhase.Start, 4), (plan.Phase, plan.Budget)); Assert.Empty(draws);
        // Non-positive strength never picks, even with budget left.
        var weak = CityDevelopmentSearch.Process(w, state, fresh with { Strength = 0 }, 1, pools, Script([], draws)).Plan;
        Assert.Equal((CitySearchPhase.Start, 6, 0.0), (weak.Phase, weak.Budget, weak.Strength)); Assert.Empty(draws);
    }

    // ---- Live production traces ---------------------------------------------------

    // Independent source-rule model of one station's SearchPlan in a flat,
    // land-20 world whose only obstacles are owned cells. P7-27: an accepted
    // fit builds unowned land (worth far more than 2.5 x 20, so it blocks
    // later picks and fits), zeroes strength and ends.
    sealed class Oracle(Location station, WorldSpace space, CityBuilderPools pools, Func<int, int, bool> owned, Func<int, int> next,
        Func<int, int> land)
    {
        public double Strength; public int Budget; public CitySearchPhase Phase = CitySearchPhase.Start;
        public Location? Scanning = new Location(0, 0, 0); public CitySelectedPlan? Selected;
        public List<CitySearchPhase> Seen { get; } = [];
        public Dictionary<(int, int), DefinitionReference> Built { get; } = [];
        public Dictionary<Location, DefinitionReference> Structures { get; } = [];
        readonly HashSet<(int, int)> structureCells = [];
        bool Inside(int x, int y) => space.ContainsHorizontal(new(x, y, 0));
        bool Blocked(int x, int y) => owned(x, y) || Built.ContainsKey((x, y)) || structureCells.Contains((x, y));
        public void Midnight(double strength, int budget) { Strength = strength; Budget = budget; }
        public void Hour(int hour)
        {
            if (Budget <= 0) return;
            Budget--; Seen.Add(Phase);
            switch (Phase)
            {
                case CitySearchPhase.Start:
                    if (Strength <= 0) break;
                    if (hour < Budget)
                    {
                        Scanning = null;
                        for (var n = 0; n < 4 && Scanning == null; n++)
                        {
                            var a = next(12); var b = next(12); var x = station.X + a - b;
                            a = next(12); b = next(12); var y = station.Y + a - b;
                            if (Inside(x, y) && !Blocked(x, y)) Scanning = new Location(x, y, 2);
                        }
                    }
                    if (Scanning is {} p && Inside(p.X, p.Y)) Phase = CitySearchPhase.SelectStruct1;
                    else Strength += Strength * (1 - 0.2) / 7;
                    break;
                case CitySearchPhase.SelectStruct1: Phase = CitySearchPhase.SelectStruct2; break;
                case CitySearchPhase.SelectStruct2:
                    var builder = pools.Structures[next(30)];
                    if (builder.Kind == CityBuilderKind.Land)
                    {
                        int Size() { var a = next(2); var b = next(2); return 4 + a - b; }
                        var sx = Size(); var sy = Size();
                        Selected = new(builder.Reference, Scanning!.Value, sx, sy, 1, builder.Price * 4, builder.Price * sx * sy);
                    }
                    else
                    {
                        Assert.Equal(CityBuilderKind.Fixed, builder.Kind);
                        var d = Profile.Structure(builder.Reference);
                        Selected = new(builder.Reference, Scanning!.Value, d.SizeX, d.SizeY, d.MinimumHeight, d.UnitPrice, d.UnitPrice);
                    }
                    Phase = CitySearchPhase.FitPlace;
                    break;
                case CitySearchPhase.FitPlace:
                    var c = Selected!; var x2 = c.Site.X + c.SizeX; var y2 = c.Site.Y + c.SizeY;
                    if (!Inside(c.Site.X, c.Site.Y) || !Inside(x2, c.Site.Y) || !Inside(c.Site.X, y2) || !Inside(x2, y2))
                    { Phase = CitySearchPhase.Start; break; }
                    var blocked = false;
                    for (var x = c.Site.X; x < x2; x++) for (var y = c.Site.Y; y < y2; y++) blocked |= Blocked(x, y);
                    if (blocked) { Strength += int.MinValue; Phase = CitySearchPhase.Start; break; } // value^5 >> Int32
                    if (Profile.HasStructure(c.Definition))
                    {
                        Structures.Add(c.Site, c.Definition);
                        for (var x = c.Site.X; x < x2; x++) for (var y = c.Site.Y; y < y2; y++)
                            structureCells.Add((x, y));
                    }
                    else
                    {
                        // LandPlan.build: x outer, y inner; random land draws one selection per cell.
                        var d = Profile.GroundDefinition(c.Definition);
                        for (var x = c.Site.X; x < x2; x++) for (var y = c.Site.Y; y < y2; y++)
                            Built[(x, y)] = d.Handler == "random-land" ? d.Selections[land(d.Selections.Length)] : d.Reference;
                    }
                    Strength -= Math.Min(Math.Pow(c.FinalPrice, 5), Strength);
                    Phase = CitySearchPhase.End;
                    break;
                case CitySearchPhase.End: Phase = CitySearchPhase.Start; break;
            }
        }
    }

    // Owned parcels on every `period`th column make fits fail often, so search
    // continues across days; the station itself is owned too.
    static MixedSessionState Striped(MixedSessionState s, int period = 4)
    {
        var space = s.World.Terrain.Space; var id = s.World.Spatial.NextEntityId; var properties = new List<CityProperty>();
        for (var x = 0; x < 60; x++) for (var y = 0; y < 60; y++)
            if (x % period == 0 && space.ContainsVoxel(new(x, y, 2)) && new Location(x, y, 2) != S) properties.Add(new(id++, 0, new(x, y, 2)));
        return LandTradingTests.With(s, s.World.City!.State with { Properties = [..properties] });
    }

    [Theory]
    [InlineData(7, 4)]
    [InlineData(11, 4)]
    [InlineData(42, 4)]
    [InlineData(7, 8)]
    [InlineData(11, 8)]
    [InlineData(5, 8)]
    [InlineData(13, 8)]
    public void Saturday_logs_feed_midnight_plans_and_three_days_of_hours_match_the_oracle_with_exact_reopen(int seed, int period)
    {
        var s = Striped(Scene(Saturday - 60, seed: seed), period); var id = Id(s);
        // Six earlier days of 32 train calls, 243 imports and 1024 exports
        // (fifth roots 2, 3 and 4) plus today's counts.
        StationTransportLog Log(int today) => new(Today: today, ThisWeek: 6 * Math.Pow(today, 1.0 / 5.0));
        s = Logs(s, id, Log(243), Log(1024), Log(32));
        double Rotated(int today) => Math.Pow((6 * Math.Pow(today, 1.0 / 5.0) + Math.Pow(today, 1.0 / 5.0)) / 7.0, 5.0);
        var others = Others(s.Random.Capture());
        Assert.Null(s.World.City!.State.DevelopmentCallback);
        s.AdvanceOneMinute(); // activation: first due at the next whole hour
        var timer = s.World.City!.State.DevelopmentCallback!;
        Assert.Equal((Saturday, CityDevelopmentSearch.Interval, CityHandlers.Development), (timer.DueMinute, timer.Interval, timer.HandlerId));
        Assert.Contains(timer, s.Clock.Capture().Pending);

        var probe = RandomStreams.Restore(s.Random.Capture());
        var owned = s.World.City.State.Properties.Select(p => (p.Location.X, p.Location.Y)).Append((S.X, S.Y)).ToHashSet();
        var oracle = new Oracle(S, s.World.Terrain.Space, CityBuilderPools.For(Profile), (x, y) => owned.Contains((x, y)),
            b => probe[CityDevelopment.RandomStream].Next(b), b => probe["land-selection"].Next(b));
        To(s, Saturday);
        // The station day timer (registered at the previous midnight) rotates
        // the logs before development reads them in the same minute.
        var station = s.World.Stations!.Building(id);
        Assert.Equal((Rotated(32), Rotated(243), Rotated(1024)), (station.Trains.LastWeekPerDay, station.Imports.LastWeekPerDay, station.Exports.LastWeekPerDay));
        var strength = (Rotated(243) + Rotated(1024) * 0.1) * 0.2; var budget = (int)Rotated(32);
        Assert.InRange(budget, 31, 32);
        oracle.Midnight(strength, budget);
        var reopened = Open(SaveCodec.Write(s));
        for (var hour = 1; hour <= 72; hour++)
        {
            var minute = Saturday + hour * 60L;
            To(s, minute); To(reopened, minute);
            if (minute % 1440 == 0) oracle.Midnight(strength, budget); else oracle.Hour((int)(minute / 60 % 24));
            var plan = PlanOf(s, id);
            Assert.Equal((oracle.Phase, oracle.Strength, oracle.Budget, oracle.Scanning, oracle.Selected),
                (plan.Phase, plan.Strength, plan.Budget, plan.Scanning, plan.Selected));
            Assert.Equal(Stream(probe.Capture(), true), Stream(s.Random.Capture(), true));
            Assert.Equal(Key(probe.Capture().Streams.Single(x => x.Id == "land-selection")),
                Key(s.Random.Capture().Streams.Single(x => x.Id == "land-selection")));
            Assert.Equal(oracle.Built.OrderBy(b => b.Key), s.World.City!.State.Ground.Select(g => KeyValuePair.Create((g.Location.X, g.Location.Y), g.Definition))
                .OrderBy(b => b.Key));
            Assert.Equal(oracle.Structures.OrderBy(b => (b.Key.X, b.Key.Y)), s.World.City.State.Structures
                .Select(g => KeyValuePair.Create(g.Location, g.Definition)).OrderBy(b => (b.Key.X, b.Key.Y)));
            Assert.All(s.World.City.State.Ground, g => Assert.False(g.Owned));
            var bytes = SaveCodec.Write(s);
            Assert.Equal(bytes, SaveCodec.Write(reopened));
            if (hour <= 24) reopened = Open(bytes); // exact continuation from every phase of day one
            var t = s.World.City!.State.DevelopmentCallback!;
            Assert.Equal((timer.Registration, minute + 60), (t.Registration, t.DueMinute));
            Assert.Contains(t, s.Clock.Capture().Pending);
        }
        Assert.Equal(others, Others(s.Random.Capture())); // no other stream draws
        Assert.Contains(CitySearchPhase.FitPlace, oracle.Seen);
        Assert.Contains(CitySearchPhase.SelectStruct2, oracle.Seen);
        if (period == 8) Assert.True(oracle.Built.Count + oracle.Structures.Count > 0);
        Assert.Empty(s.Construction.Accounts.Transactions.Where(t => t.Operation == "cityDevelopment"));
    }

    [Fact]
    public void Stations_are_processed_in_identity_order_and_stations_without_train_calls_keep_their_plans()
    {
        var b = new Location(14, 20, 2);
        var s = Scene(1380, stations: [S, b]); var first = Id(s); var second = Id(s, 1);
        s = Scn023(Scn023(s, first), second);
        var probe = RandomStreams.Restore(s.Random.Capture())[CityDevelopment.RandomStream];
        To(s, 1440);
        Assert.Equal(new[] { first, second }, s.World.City!.State.Plans.Select(p => p.StationId));
        To(s, 1500);
        Location Pick(Location at)
        {
            for (var n = 0; n < 4; n++)
            {
                var x = at.X + probe.Next(12) - probe.Next(12); var y = at.Y + probe.Next(12) - probe.Next(12);
                if (s.World.Terrain.Space.ContainsHorizontal(new(x, y, 0)) && new Location(x, y, 2) != S && new Location(x, y, 2) != b) return new(x, y, 2);
            }
            throw new InvalidOperationException("Choose another seed.");
        }
        var expected = Pick(S); var expectedSecond = Pick(b);
        Assert.Equal(expected, PlanOf(s, first).Scanning); Assert.Equal(expectedSecond, PlanOf(s, second).Scanning);
        // The second station loses its train calls before the next midnight.
        s = Logs(s, second, new(LastWeekPerDay: 100), new(LastWeekPerDay: 200), new());
        To(s, 2879);
        var kept = PlanOf(s, second);
        To(s, 2880);
        Assert.Equal(kept.Budget, PlanOf(s, second).Budget); Assert.Equal(kept.Strength, PlanOf(s, second).Strength);
        Assert.Equal((24.0, 7), (PlanOf(s, first).Strength, PlanOf(s, first).Budget));
        // A station that never had train calls gets no plan.
        var third = Scn023(1380);
        third = Logs(third, Id(third), new(LastWeekPerDay: 100), new(), new());
        To(third, 1440);
        Assert.Empty(third.World.City!.State.Plans);
    }

    [Fact]
    public void Station_removal_drops_its_plan_in_the_same_successor_and_a_rebuilt_station_starts_over()
    {
        var s = Scn023(1380); var id = Id(s);
        To(s, 1440 + 180); // midnight plan, then pick, window and selection
        var plan = PlanOf(s, id);
        Assert.Equal(CitySearchPhase.FitPlace, plan.Phase);
        var cache = s.World.City!.State.LandCache;
        var station = s.World.Stations!.Building(id);
        var removal = StationBuildingConstruction.Preview(s.World, station.Location, null, true, id, station.Revision);
        Assert.True(removal.Legal, removal.Reason);
        Assert.Single(removal.Source.City!.State.Plans); Assert.Empty(removal.Candidate!.City!.State.Plans);
        s = StationBuildingConstruction.Commit(s, removal);
        Assert.Empty(s.World.City!.State.Plans);
        Assert.Equal(cache, s.World.City.State.LandCache); // stale samples are not entity references
        var bytes = SaveCodec.Write(s); Assert.Equal(bytes, SaveCodec.Write(Open(bytes)));
        var development = Stream(s.Random.Capture(), true);
        To(s, 2880 - 1);
        Assert.Equal(development, Stream(s.Random.Capture(), true));
        // Rebuilt at the same place: a new identity and, after its next
        // midnight with train calls, a fresh plan from Start.
        s = Build(s, S); var rebuilt = Id(s);
        Assert.NotEqual(id, rebuilt);
        s = Scn023(s, rebuilt);
        To(s, 2880);
        var fresh = PlanOf(s, rebuilt);
        Assert.Equal((CitySearchPhase.Start, 24.0, 7, (Location?)new Location(0, 0, 0), (CitySelectedPlan?)null),
            (fresh.Phase, fresh.Strength, fresh.Budget, fresh.Scanning, fresh.Selected));
        Assert.Throws<ArgumentException>(() => City(s, s.World.City!.State with { Plans = [fresh with { StationId = id }] }));
    }

    [Fact]
    public void Restore_never_schedules_development_and_the_next_minute_aligns_it_to_the_whole_hour()
    {
        foreach (var (minute, due, fires) in new[] { (1979L, 1980L, true), (1980L, 2040L, false), (1999L, 2040L, false) })
        {
            var s = Scene(minute, stations: []); var bytes = SaveCodec.Write(s); var reopened = Open(bytes);
            Assert.DoesNotContain(reopened.Clock.Capture().Pending, a => a.HandlerId == CityHandlers.Development);
            Assert.Equal(bytes, SaveCodec.Write(reopened));
            var detached = CityConstruction.AdvanceOneMinute(new(s.Construction, s.Clock.Capture(), s.Random.Capture()));
            reopened.AdvanceOneMinute();
            var timer = reopened.World.City!.State.DevelopmentCallback!;
            Assert.Equal((fires ? due + 60 : due, CityDevelopmentSearch.Interval), (timer.DueMinute, timer.Interval));
            Assert.Equal(fires, timer.Order != timer.Registration);
            Assert.Contains(timer, reopened.Clock.Capture().Pending);
            // Like heat, only the live minute activates; the detached city
            // minute dispatches existing timers and otherwise matches.
            Assert.Null(detached.Construction.World.City!.State.DevelopmentCallback);
            Assert.Empty(detached.Clock.Pending);
            Assert.Equal(JsonSerializer.Serialize(reopened.World.City.State with { DevelopmentCallback = null }),
                JsonSerializer.Serialize(detached.Construction.World.City!.State));
            // Once activated, the detached minute dispatches the timer like the live one.
            var (activated, initial) = CityDevelopmentSearch.Activate(s.World, minute, 0);
            var candidate = CityConstruction.AdvanceOneMinute(new(new(activated, s.Construction.Accounts), new(minute, 1, [initial]), s.Random.Capture()));
            Assert.Equal(timer with { Registration = 0, Order = fires ? 1 : 0 }, candidate.Construction.World.City!.State.DevelopmentCallback);
            // A world without a city field gets no timer.
            var plain = new MixedSessionState(new(MixedWorld.FromTerrain(Rail, s.World.Terrain)), s.Provenance, clock: new(minute, 0, []));
            plain.AdvanceOneMinute();
            Assert.Null(plain.World.City);
            Assert.Empty(plain.Clock.Capture().Owned());
        }
    }

    [Fact]
    public async Task A_failed_minute_discards_development_draws_plans_cache_and_timer_with_everything_else()
    {
        var s = Scn023(1380); var id = Id(s);
        To(s, 1440 + 59);
        Assert.Equal(CitySearchPhase.Start, PlanOf(s, id).Phase);
        // A heat consumer registered after development fails later in the same minute.
        var clock = s.Clock.Capture(); var city = s.World.City!.State;
        var heat = new ScheduledAction(clock.NextOrder, clock.NextOrder, 1500, CityHandlers.Heat, 600);
        Assert.True(heat.Order > city.DevelopmentCallback!.Order);
        var failing = City(s, city with { HeatCallback = heat, Settings = city.Settings with { Alpha = float.MaxValue },
                Heat = city.Heat with { Q = city.Heat.Q.SetItem(city.Heat.Index(2, 2), float.MaxValue) } },
            clock with { NextOrder = clock.NextOrder + 1, Pending = clock.Pending.Add(heat).OrderBy(a => a.DueMinute).ThenBy(a => a.Order).ToImmutableArray() });
        var bytes = SaveCodec.Write(failing);
        Assert.Throws<ArgumentException>(() => failing.AdvanceOneMinute());
        Assert.Equal(bytes, SaveCodec.Write(failing));
        // An invalid development state (negative Next bound) rejects alike.
        var invalid = City(s, city with { Settings = city.Settings with { PopulationBase = -100 } });
        bytes = SaveCodec.Write(invalid);
        Assert.ThrowsAny<ArgumentException>(() => invalid.AdvanceOneMinute());
        Assert.Equal(bytes, SaveCodec.Write(invalid));
        // So does a non-finite strength: hour 1 is not below the remaining
        // budget, there is no place, and the growth overflows.
        var overflow = City(s, city with { Plans = [city.Plans[0] with { Budget = 1, Scanning = null, Strength = double.MaxValue }] });
        bytes = SaveCodec.Write(overflow);
        Assert.Equal("strength", Assert.Throws<CityDevelopmentInvalidStateException>(() => overflow.AdvanceOneMinute()).Reason);
        Assert.Equal(bytes, SaveCodec.Write(overflow));
        // The host halts on that invalid state and rejects Step without a revision.
        using (var host = new SessionHost(overflow, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve))
        {
            var revision = host.Snapshot().Revision;
            var step = host.Enqueue(new("owner"), new(Guid.NewGuid().ToString(), host.WorldEpoch, new StepCommand())); host.Pump(0);
            var rejected = Assert.IsType<RejectedMessage>(await step);
            Assert.Equal(("operationUnavailable", HaltReasons.MinuteRejected), (rejected.Code, rejected.Arguments!["reason"]));
            Assert.Equal(revision, host.Snapshot().Revision);
        }
        // The healthy session continues and draws on the development stream.
        var before = Stream(s.Random.Capture(), true);
        s.AdvanceOneMinute();
        Assert.NotEqual(before, Stream(s.Random.Capture(), true));
        Assert.Equal(CitySearchPhase.SelectStruct1, PlanOf(s, id).Phase);
    }
}
