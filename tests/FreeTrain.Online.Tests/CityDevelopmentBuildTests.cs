using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P7-27: FitPlace's same-call removal, Plan.build() and strength reduction on
// real worlds through the production hourly timer, construction callbacks,
// completion and station catchment, with phase-by-phase save/reopen.
public class CityDevelopmentBuildTests
{
    internal static RailwayProfile Rail => RailwayProfiles.Bundled;
    internal static CityProfile Profile => Rail.City!;
    static readonly Location S = new(21, 16, 2);
    static StationDefinition Station => Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1);
    internal static CityStructureDefinition Fixed(int x, int y) => Profile.Structures.First(d => d.Kind == CityStructureKind.Fixed &&
        d.SizeX == x && d.SizeY == y && d.MinimumHeight == 1 && !d.ComputerCannotBuild && d.Population != null);
    static CityStructureDefinition Tower => Profile.Structures.First(d => d.Kind == CityStructureKind.Variable && d.SizeX == 1 &&
        d.SizeY == 1 && d.MinimumHeight == 2 && d.MaximumHeight >= 3 && !d.ComputerCannotBuild && d.Population != null);
    static CityGroundDefinition Greenhouse => Profile.GroundDefinition(CityBuilderPools.For(Profile).Structures
        .First(b => b.Kind == CityBuilderKind.Land && Profile.GroundDefinition(b.Reference).Handler == "vinyl").Reference);
    static CityGroundDefinition RandomLand => Profile.Ground.First(g => g.Handler == "random-land" && !g.ComputerCannotBuild);

    // Flat ground at level 2; q=11 gives land value 20 everywhere.
    internal static MixedSessionState Scene(long minute, Location[]? stations = null, int levels = 16, int ground = 2)
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Development", new(40, 32, levels), 0);
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, request.Name, new(40, 32, levels), 0,
            Enumerable.Repeat(new TerrainCell(ground), 40 * 32), new(1, []), []);
        var city = CityGraph.Empty(Profile, terrain.Space);
        city = new(Profile, city.State with { Heat = city.State.Heat with { Q = [..city.State.Heat.Q.Select(_ => 11f)] } });
        var s = new MixedSessionState(new(new MixedWorld(Rail, terrain, new(1, []), [], [], city: city)), TerrainProvenance.From(request),
            clock: new(minute, 0, []), random: new RandomStreams(7).Capture());
        foreach (var at in stations ?? [S with { Z = ground }])
        {
            var plan = StationBuildingConstruction.Preview(s.World, at, Station.Reference);
            Assert.True(plan.Legal, plan.Reason);
            s = StationBuildingConstruction.Commit(s, plan);
        }
        return s;
    }
    internal static long Id(MixedSessionState s, int index = 0) => s.World.Stations!.Buildings.OrderBy(b => b.Id).ElementAt(index).Id;
    internal static MixedSessionState Reopen(MixedSessionState s, MixedWorld w, ClockState? clock = null, RandomStreamsState? random = null) =>
        new(new(w, s.Construction.Accounts), s.Provenance, clock: clock ?? s.Clock.Capture(), random: random ?? s.Random.Capture(), revision: s.Revision);
    internal static MixedSessionState City(MixedSessionState s, CityState state, ClockState? clock = null)
    {
        var w = s.World;
        return Reopen(s, new MixedWorld(w.Profile, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.Revision, w.SpeedLimits, w.Fleet,
            w.Stations, new(w.City!.Profile, state), w.Economy), clock);
    }
    // Arms the hourly timer for `due` with the given plans, like a timer that
    // fired at the previous whole hour.
    internal static MixedSessionState Arm(MixedSessionState s, long due, params CitySearchPlan[] plans) => Arm(s, due, null, plans);
    internal static MixedSessionState Arm(MixedSessionState s, long due, CityDevelopmentSettings? settings, params CitySearchPlan[] plans)
    {
        var clock = s.Clock.Capture(); var city = s.World.City!.State;
        var timer = new ScheduledAction(clock.NextOrder, clock.NextOrder, due, CityHandlers.Development, CityDevelopmentSearch.Interval);
        var pending = clock.Pending.Where(a => a.HandlerId != CityHandlers.Development).Append(timer)
            .OrderBy(a => a.DueMinute).ThenBy(a => a.Order).ToImmutableArray();
        return City(s, city with { Plans = [..plans], DevelopmentCallback = timer, Settings = settings ?? city.Settings },
            clock with { NextOrder = clock.NextOrder + 1, Pending = pending });
    }
    // GameRandom index 0 returns values[i] for the first 21 draws.
    static MixedSessionState Script(MixedSessionState s, string stream, params (int Bound, int Value)[] draws)
    {
        var values = new int[55]; var i = 0;
        foreach (var (bound, value) in draws) values[i++] = (int)((value + 0.5) / bound * int.MaxValue);
        Assert.True(i < 21);
        var random = s.Random.Capture();
        return Reopen(s, s.World, random: random with { Streams = [..random.Streams.Select(r => r.Id == stream ? r with { State = new(0, [..values]) } : r)] });
    }
    static int Index(MixedSessionState s, string stream) => s.Random.Capture().Streams.Single(r => r.Id == stream).State.Index;
    static string Stream(MixedSessionState s, string stream) => JsonSerializer.Serialize(s.Random.Capture().Streams.Single(r => r.Id == stream));
    internal static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    internal static MixedSessionState Exact(MixedSessionState s, MixedSessionState? other = null)
    {
        var bytes = SaveCodec.Write(s);
        if (other != null) Assert.Equal(bytes, SaveCodec.Write(other));
        var reopened = Open(bytes); Assert.Equal(bytes, SaveCodec.Write(reopened));
        return reopened;
    }
    internal static void To(MixedSessionState s, long minute) { while (s.Clock.Time.AbsoluteMinute < minute) s.AdvanceOneMinute(); }
    internal static CitySearchPlan PlanOf(MixedSessionState s, long id) => s.World.City!.State.Plans.Single(p => p.StationId == id);
    internal static CitySearchPlan Fitting(long station, CitySelectedPlan plan, double strength = 24, int budget = 3,
        CitySearchPhase phase = CitySearchPhase.FitPlace) => new(station, phase, strength, budget, [0, 0, 0, 0], plan.Site, plan);
    internal static CitySelectedPlan Selected(CityStructureDefinition d, Location at, int? height = null) =>
        new(d.Reference, at, d.SizeX, d.SizeY, height ?? d.MinimumHeight, d.Price(height ?? d.MinimumHeight), d.Price(height ?? d.MinimumHeight));
    static CitySelectedPlan Selected(CityGroundDefinition d, Location at, int sx, int sy) =>
        new(d.Reference, at, sx, sy, 1, d.Price * 4, d.Price * sx * sy);
    static ImmutableArray<ScheduledAction> Sites(MixedSessionState s) =>
        [..s.Clock.Capture().Pending.Where(a => CityHandlers.IsConstruction(a.HandlerId))];
    internal static MixedSessionState Complete(MixedSessionState s, long siteId, Action<MixedSessionState>? each = null)
    {
        for (var i = 0; i < 20000 && s.World.City!.State.Structures.Any(x => x.Id == siteId); i++) { s.AdvanceOneMinute(); each?.Invoke(s); }
        Assert.DoesNotContain(s.World.City!.State.Structures, x => x.Id == siteId);
        return s;
    }

    [Fact]
    public void A_save_from_before_a_plugin_price_change_loads_with_the_installed_prices()
    {
        // A finished tower, a field, a finished house and two pending searches.
        var s = Scene(1979, [S, new(8, 16, 2)]); var (tower, field, house) = (Tower, Greenhouse, Fixed(1, 1));
        s = Arm(s, 1980, Fitting(Id(s), Selected(tower, new(24, 12, 2), 3)), Fitting(Id(s, 1), Selected(field, new(10, 8, 2), 3, 4)));
        s.AdvanceOneMinute();
        s = Complete(s, Assert.Single(s.World.City!.State.Structures).Id);
        var due = CityDevelopmentSearch.FirstDue(s.Clock.Time.AbsoluteMinute); if (due / 60 % 24 == 0) due += 60;
        To(s, due - 1);
        s = Arm(s, due, Fitting(Id(s), Selected(house, new(27, 16, 2))));
        s.AdvanceOneMinute();
        s = Complete(s, s.World.City!.State.Structures.Single(x => !x.Construction.IsEmpty).Id);
        s = City(s, s.World.City!.State with { Plans = [Fitting(Id(s), Selected(tower, new(24, 12, 2), 2)), Fitting(Id(s, 1), Selected(field, new(10, 8, 2), 5, 3))] });
        var state = s.World.City!.State;
        var built = state.Structures.Single(x => x.Definition == tower.Reference).Id; var shop = state.Structures.Single(x => x.Definition == house.Reference).Id;
        Assert.Equal(12, state.Ground.Length);
        var current = SaveCodec.Write(s); Exact(s);

        // The same world saved when every price was ten times as high.
        byte[] Edited(Action<JsonObject, JsonArray> change)
        {
            var root = JsonNode.Parse(current)!.AsObject(); JsonObject? Find(JsonNode? n, string key) => n switch
            {
                JsonObject o when o.ContainsKey(key) => o,
                JsonObject o => o.Select(p => Find(p.Value, key)).FirstOrDefault(f => f != null),
                JsonArray a => a.Select(i => Find(i, key)).FirstOrDefault(f => f != null),
                _ => null
            };
            change(Find(root, "plans")!, Find(root, "nextEntityId")!["entities"]!.AsArray());
            return JsonSerializer.SerializeToUtf8Bytes(root);
        }
        static long Number(JsonNode node) => long.Parse(node.ToString(), System.Globalization.CultureInfo.InvariantCulture); // money is saved as text
        static void Scale(JsonNode node, params string[] keys)
        {
            foreach (var k in keys)
                node[k] = node[k]!.GetValueKind() == JsonValueKind.String ? JsonValue.Create($"{Number(node[k]!) * 10}") : JsonValue.Create(Number(node[k]!) * 10);
        }
        var old = Edited((city, entities) =>
        {
            foreach (var plan in city["plans"]!.AsArray()) Scale(plan!["selected"]!, "value", "finalPrice");
            foreach (var e in entities.Where(e => Number(e!["id"]!) is var id && (id == built || state.Ground.Any(g => g.Id == id)))) Scale(e!, "value");
        });
        Assert.Equal(current, SaveCodec.Write(Open(Edited((_, _) => { }))));
        Assert.NotEqual(current, old);
        Assert.Equal(current, SaveCodec.Write(Open(old)));

        // Prices that no plugin could have had are still refused, and so is a wrong market price.
        Assert.ThrowsAny<Exception>(() => Open(Edited((city, _) => Scale(city["plans"]![0]!["selected"]!, "value"))));
        Assert.ThrowsAny<Exception>(() => Open(Edited((city, _) => Scale(city["plans"]![1]!["selected"]!, "finalPrice"))));
        Assert.ThrowsAny<Exception>(() => Open(Edited((_, entities) => Scale(entities.Single(e => Number(e!["id"]!) == shop)!, "value"))));
    }

    [Fact]
    public void A_site_completes_in_the_minute_the_hourly_step_builds_another_one()
    {
        // The new site takes the next entity id, so the completed building's
        // identity and repricing timer come after it.
        var s = Scene(1979); var id = Id(s); var d = Fixed(1, 1);
        s = Arm(s, 1980, Fitting(id, Selected(d, new(23, 14, 2))));
        s = Script(s, "construction", (80, 0), (2, 1), (80, 0), (80, 0), (80, 20));
        To(s, 2159);
        var first = Assert.Single(s.World.City!.State.Structures);
        Assert.Equal(2160, Assert.Single(first.Construction).Callback!.DueMinute);
        Assert.Equal(2160, s.World.City.State.DevelopmentCallback!.DueMinute);
        s = City(s, s.World.City.State with { Plans = [Fitting(id, Selected(d, new(25, 12, 2)))] });
        var next = s.World.Spatial.NextEntityId;
        s.AdvanceOneMinute();
        var structures = s.World.City!.State.Structures;
        Assert.False(structures.Single(x => x.Id == next).Construction.IsEmpty);
        var done = structures.Single(x => x.Id == next + 1);
        Assert.Equal((new Location(23, 14, 2), true), (done.Location, done.Construction.IsEmpty));
        Assert.Equal(CityHandlers.Subsidiary(next + 1), done.Subsidiary!.Callback!.HandlerId);
        Exact(s);
    }

    // ---- EXAV-SCN-024 -------------------------------------------------------------

    [Fact]
    public void SCN024_an_accepted_fit_builds_one_voxel_that_completes_at_0940_1020_1100_1140_with_exact_reopen()
    {
        var s = Scene(1979); var id = Id(s); var site = new Location(23, 14, 2); var d = Fixed(1, 1);
        s = Arm(s, 1980, Fitting(id, Selected(d, site)));
        // Delay 40+Next(80)=40 each time and Next(2)=1 skips the decorative
        // ground branch. The southwest column draws no door.
        s = Script(s, "construction", (80, 0), (2, 1), (80, 0), (80, 0), (80, 0));
        var development = Stream(s, "development"); var transactions = s.Construction.Accounts.Transactions;
        var nextId = s.World.Spatial.NextEntityId;
        s.AdvanceOneMinute(); // weekday 09:00: FitPlace, removal (none) and build in one call
        var plan = PlanOf(s, id);
        // strength -= min(finalPrice^5, strength); FitPlace advances through Build to End.
        Assert.Equal((CitySearchPhase.End, 0.0, 2), (plan.Phase, plan.Strength, plan.Budget));
        var built = Assert.Single(s.World.City!.State.Structures);
        Assert.Equal((nextId, d.Reference, site, 1, false, CityConstructionCaller.Automated, (CitySubsidiary?)null),
            (built.Id, built.Definition, built.Location, built.Height, built.Owned, built.Caller, built.Subsidiary));
        var voxel = Assert.Single(built.Construction);
        Assert.Equal((0, 0, false, 2020L), (voxel.Cell.State, voxel.Cell.Ground, voxel.Cell.NeedsDoor, voxel.Callback!.DueMinute));
        Assert.Equal(voxel.Callback, Assert.Single(Sites(s)));
        Assert.Equal(0, s.World.Spatial.Entities.Single(e => e.Id == built.Id).Value);
        Assert.Equal(transactions, s.Construction.Accounts.Transactions); // automated plans are uncharged (CITY-D020)
        Assert.Equal(development, Stream(s, "development")); // FitPlace and build draw no development value
        Assert.Equal(1, Index(s, "construction"));
        Assert.Empty(s.World.City.State.Producers);

        var reopened = Exact(s);
        foreach (var (minute, state, draws) in new[] { (2020L, 1, 3), (2060L, 2, 4), (2100L, 3, 5), (2140L, 4, 5) })
        {
            To(s, minute - 1); To(reopened, minute - 1);
            reopened = Exact(s, reopened); // save in each phase
            To(s, minute); To(reopened, minute);
            reopened = Exact(s, reopened);
            Assert.Equal(draws, Index(s, "construction"));
            if (state == 4) break;
            var cell = Assert.Single(s.World.City!.State.Structures.Single(x => x.Id == built.Id).Construction);
            Assert.Equal((state, 0, minute + 40), (cell.Cell.State, cell.Cell.Ground, cell.Callback!.DueMinute));
        }
        // onFinished removes the site before creating the structure; the
        // populated owner attaches its provider at the constructor.
        var owner = Assert.Single(s.World.City!.State.Structures);
        Assert.Empty(owner.Construction); Assert.Empty(Sites(s));
        Assert.Equal((nextId + 1, false, CityConstructionCaller.Automated), (owner.Id, owner.Owned, owner.Caller));
        Assert.NotNull(owner.Subsidiary!.Callback);
        Assert.Equal(owner.Id, Assert.Single(s.World.City.State.Producers).OwnerId);
        var listener = Assert.Single(s.World.Stations!.Listeners);
        Assert.Equal((owner.Id, "city-fixed"), (listener.ProviderId, listener.Provider!.Input));
        Assert.Equal(new[] { id }, listener.Stations.ToArray());
        // The hourly steps at 10:00 and 11:00 restart and then idle at strength 0.
        Assert.Equal((CitySearchPhase.Start, 0), (PlanOf(s, id).Phase, PlanOf(s, id).Budget));
        Assert.Equal(development, Stream(s, "development"));
        Assert.Equal(transactions, s.Construction.Accounts.Transactions);
    }

    // ---- Removal, build and producer replacement ---------------------------------

    [Fact]
    public void Development_replaces_land_then_fixed_then_variable_owners_with_source_bookings_providers_and_vertical_order()
    {
        var s = Scene(1979); var id = Id(s); var land = new Location(24, 12, 2); var vinyl = Greenhouse;
        var transactions = s.Construction.Accounts.Transactions;

        // 1. LandPlan.build creates unowned land at once; no site, no spend.
        s = Arm(s, 1980, Fitting(id, Selected(vinyl, land, 3, 3)));
        var first = s.World.Spatial.NextEntityId;
        s.AdvanceOneMinute();
        var ground = s.World.City!.State.Ground;
        Assert.Equal(9, ground.Length);
        Assert.Equal(Enumerable.Range(0, 9).Select(i => first + i), ground.Select(g => g.Id));
        Assert.Equal(new Cube(land, 3, 3, 1).Locations(), ground.Select(g => g.Location));
        Assert.All(ground, g => Assert.Equal((vinyl.Reference, false), (g.Definition, g.Owned)));
        Assert.Equal(9, s.World.City.State.Producers.Length);
        Assert.Equal(ground.Select(g => g.Id), s.World.Stations!.Listeners.Select(l => l.ProviderId));
        Assert.Empty(Sites(s)); Assert.Equal(transactions, s.Construction.Accounts.Transactions);
        Assert.Equal(CitySearchPhase.End, PlanOf(s, id).Phase);
        s = Exact(s);

        // 2. A 2x2 fixed plan over four land cells. Land is replaceable when
        //    its value is within 2.5x the scanning land value; raise the factor.
        var block = Fixed(2, 2);
        var generous = s.World.City!.State.Settings with { ReplacementFactor = 1e6 };
        s = Arm(s, 2040, generous, Fitting(id, Selected(block, land)));
        var probe = RandomStreams.Restore(s.Random.Capture());
        var site = s.World.Spatial.NextEntityId;
        To(s, 2040);
        var replaced = ground.Where(g => g.Location.X < 26 && g.Location.Y < 14).Select(g => g.Id).ToHashSet();
        Assert.Equal(4, replaced.Count);
        Assert.Equal(ground.Where(g => !replaced.Contains(g.Id)), s.World.City!.State.Ground);
        Assert.Equal(5, s.World.Stations!.Listeners.Length);
        Assert.DoesNotContain(s.World.Stations.Listeners, l => replaced.Contains(l.ProviderId));
        Assert.DoesNotContain(s.World.City.State.Producers, p => replaced.Contains(p.OwnerId));
        Assert.DoesNotContain(s.Construction.Accounts.Transactions, x => x.Operation == "cityDevelopment"); // LandVoxel.remove spends nothing
        var blockSite = s.World.City.State.Structures.Single(x => x.Id == site);
        // ConstructionSite: h, x, y order; door draw except the southwest column, then delay.
        var expected = new List<(Location, bool, long)>();
        for (var x = 0; x < 2; x++) for (var y = 0; y < 2; y++)
        {
            var door = !(x == 0 && y == 1) && probe["construction"].Next(4) == 0;
            expected.Add((new(x, y, 0), door, 2040 + 40 + probe["construction"].Next(80)));
        }
        Assert.Equal(expected, blockSite.Construction.Select(c => (c.Offset, c.Cell.NeedsDoor, c.Callback!.DueMinute)));
        Assert.Equal(Stream(probe, "construction"), Stream(s, "construction"));
        Assert.Equal(blockSite.Construction.Select(c => c.Callback!).OrderBy(a => a.DueMinute).ThenBy(a => a.Order), Sites(s));
        s = Exact(s);
        s = Complete(s, site);
        var completed = s.World.City!.State.Structures.Single(x => x.Definition == block.Reference);
        Assert.Equal((false, CityConstructionCaller.Automated), (completed.Owned, completed.Caller));
        Assert.Contains(s.World.Stations!.Listeners, l => l.ProviderId == completed.Id && l.Stations.Contains(id));
        var reprice = completed.Subsidiary!.Callback!;
        Assert.Contains(reprice, s.Clock.Capture().Pending);
        s = Exact(s);

        // 3. A variable plan on the completed block's corner replaces the whole
        //    owner: source demolition fee, subsidiary timer and provider go.
        var tower = Tower; var corner = land with { Y = land.Y + 1 };
        var draft = CityDevelopment.Plan(s.World, s.World.City!.State, CityBuilderPools.For(Profile).Builder(tower.Reference), corner,
            _ => throw new InvalidOperationException("Variable plans draw nothing."));
        var hour = NextHour(s);
        s = Arm(s, hour, generous, Fitting(id, draft.Plan));
        var tall = s.World.Spatial.NextEntityId; var before = s.Construction.Accounts.Transactions.Length;
        To(s, hour);
        Assert.DoesNotContain(s.World.City!.State.Structures, x => x.Id == completed.Id);
        Assert.DoesNotContain(s.Clock.Capture().Pending, a => a.Registration == reprice.Registration);
        Assert.DoesNotContain(s.World.Stations!.Listeners, l => l.ProviderId == completed.Id);
        var fee = Assert.Single(s.Construction.Accounts.Transactions.Skip(before));
        Assert.Equal(("cityDevelopment", AccountGenre.Subsidiaries, 500_000L * 2 * 2, hour),
            (fee.Operation, fee.Genre, fee.Expenditure, fee.AbsoluteMinute));
        var towerSite = s.World.City.State.Structures.Single(x => x.Id == tall);
        Assert.Equal((tower.Reference, corner, draft.Plan.Height), (towerSite.Definition, towerSite.Location, towerSite.Height));
        Assert.Equal(draft.Plan.Height, towerSite.Construction.Length);
        s = Exact(s);
        // Upper floors never outrun the floor below, and lower walls wait for
        // the bones above (ConstructionSite.canProceed).
        var seen = new HashSet<(int, int)>();
        var reopened = Exact(s);
        s = Complete(s, tall, x =>
        {
            if (x.World.City!.State.Structures.SingleOrDefault(y => y.Id == tall) is not { } t) return;
            var lower = t.Construction.Single(c => c.Offset.Z == 0).Cell.State; var upper = t.Construction.Single(c => c.Offset.Z == 1).Cell.State;
            Assert.True(upper <= lower && (upper < 1 || lower >= 2) && (upper < 2 || lower >= 3) && (lower < 3 || upper >= 1) && (lower < 4 || upper >= 3),
                $"lower {lower} upper {upper}");
            if (seen.Add((lower, upper))) { To(reopened, x.Clock.Time.AbsoluteMinute); reopened = Exact(x, reopened); }
        });
        Assert.True(seen.Count >= 6);
        var owner = s.World.City!.State.Structures.Single(x => x.Definition == tower.Reference);
        Assert.Equal((false, draft.Plan.Height), (owner.Owned, owner.Height));
        var provider = s.World.Stations!.Listeners.Single(l => l.ProviderId == owner.Id).Provider!;
        Assert.Equal(("city-variable", draft.Plan.Height), (provider.Input, provider.ZSize));
        Assert.Equal(new CityProducer(owner.Id, tower.Reference, draft.Plan.Height), s.World.City.State.Producers.Single(p => p.OwnerId == owner.Id));
        Exact(s);
    }

    [Fact]
    public void Owned_owners_and_sites_are_protected_and_a_cancelled_automated_site_never_completes()
    {
        var s = Scene(1979); var id = Id(s); var site = new Location(23, 14, 2); var d = Fixed(1, 1);
        s = Arm(s, 1980, Fitting(id, Selected(d, site)));
        s.AdvanceOneMinute();
        var built = Assert.Single(s.World.City!.State.Structures);
        // A construction site is never replaceable, even under a huge factor.
        var generous = s.World.City.State.Settings with { ReplacementFactor = 1e9 };
        var land = Selected(Greenhouse, site with { X = site.X - 1 }, 3, 3);
        s = Arm(s, 2040, generous, Fitting(id, land));
        To(s, 2040);
        Assert.Equal((CitySearchPhase.Start, 24.0 + int.MinValue), (PlanOf(s, id).Phase, PlanOf(s, id).Strength));
        Assert.Equal(built.Id, Assert.Single(s.World.City!.State.Structures).Id);
        Assert.Empty(s.World.City.State.Ground);
        // An owned (player) owner is protected too.
        var player = FixedCityConstruction.Preview(new(s.Construction, s.Clock.Capture(), s.Random.Capture()), new(28, 20, 2), d.Reference);
        s = FixedCityConstruction.Commit(s, player);
        var playerSite = s.World.City!.State.Structures.Single(x => x.Location == new Location(28, 20, 2));
        s = Complete(s, playerSite.Id);
        var ownedBuilding = s.World.City!.State.Structures.Single(x => x.Location == new Location(28, 20, 2));
        Assert.True(ownedBuilding.Owned);
        var hour = NextHour(s);
        s = Arm(s, hour, generous, Fitting(id, Selected(Greenhouse, new(27, 19, 2), 3, 3)));
        To(s, hour);
        Assert.Equal((CitySearchPhase.Start, 24.0 + int.MinValue), (PlanOf(s, id).Phase, PlanOf(s, id).Strength));
        Assert.Contains(s.World.City!.State.Structures, x => x.Id == ownedBuilding.Id);
        Assert.DoesNotContain(s.Construction.Accounts.Transactions, x => x.Operation == "cityDevelopment");

        // Cancelling the automated site removes its callbacks without a fee;
        // ConstructionSite.remove clears the completion handler.
        var t = Scene(1979); var tid = Id(t);
        t = Arm(t, 1980, Fitting(tid, Selected(d, site)));
        t.AdvanceOneMinute();
        var automated = Assert.Single(t.World.City!.State.Structures);
        var spent = t.Construction.Accounts.Transactions;
        var cancel = FixedCityConstruction.PreviewRemoval(new(t.Construction, t.Clock.Capture(), t.Random.Capture()), site, automated.Id, automated.Revision);
        t = FixedCityConstruction.Commit(t, cancel);
        Assert.Empty(t.World.City!.State.Structures); Assert.Empty(Sites(t));
        Assert.Equal(spent, t.Construction.Accounts.Transactions); // a site's removal has no fee
        To(t, 1980 + 1440);
        Assert.Empty(t.World.City!.State.Structures); Assert.Empty(t.World.City.State.Producers); Assert.Empty(t.World.Stations!.Listeners);
    }

    [Fact]
    public void Two_plans_building_in_one_hour_publish_one_successor_where_the_later_plan_sees_the_earlier_build()
    {
        var a = new Location(21, 16, 2); var b = new Location(15, 16, 2);
        var s = Scene(1979, stations: [a, b]); var first = Id(s); var second = Id(s, 1);
        var vinyl = Greenhouse;
        // Both land patches are within reach of both stations. The second
        // plan overlaps the first patch, so it sees the new land and rejects.
        s = Arm(s, 1980, Fitting(first, Selected(vinyl, new(17, 12, 2), 3, 3)), Fitting(second, Selected(vinyl, new(17, 18, 2), 3, 3)));
        var stations = s.World.Stations!.Buildings.ToDictionary(x => x.Id, x => x.Revision);
        var revision = s.World.Revision; var next = s.World.Spatial.NextEntityId;
        // The development callback alone publishes exactly one successor.
        var direct = CityDevelopmentSearch.Tick(s.Construction, Clock.Restore(s.Clock.Capture() with { AbsoluteMinute = 1980,
            Pending = [] }), RandomStreams.Restore(s.Random.Capture()));
        Assert.Equal(revision + 1, direct.World.Revision);
        s.AdvanceOneMinute();
        Assert.Equal(JsonSerializer.Serialize(direct.World.City!.State.Ground), JsonSerializer.Serialize(s.World.City!.State.Ground));
        Assert.Equal(18, s.World.City!.State.Ground.Length);
        Assert.Equal(Enumerable.Range(0, 18).Select(i => next + i), s.World.City.State.Ground.Select(g => g.Id));
        Assert.Equal(new Location(17, 12, 2), s.World.City.State.Ground[0].Location); // station-ID order
        Assert.All(direct.World.Stations!.Buildings, x => Assert.Equal(stations[x.Id] + 1, x.Revision));
        Assert.All(s.World.Stations!.Listeners, l => Assert.Equal(new[] { first, second }, l.Stations.OrderBy(x => x).ToArray()));
        Assert.All(s.World.City.State.Plans, p => Assert.Equal((CitySearchPhase.End, 0.0), (p.Phase, p.Strength)));
        Exact(s);

        // An overlapping later plan sees the earlier plan's new land at once.
        var t = Scene(1979, stations: [a, b]);
        t = Arm(t, 1980, Fitting(first, Selected(vinyl, new(17, 12, 2), 3, 3)), Fitting(second, Selected(vinyl, new(18, 13, 2), 3, 3)));
        t.AdvanceOneMinute();
        Assert.Equal(9, t.World.City!.State.Ground.Length);
        Assert.Equal((CitySearchPhase.Start, 24.0 + int.MinValue), (PlanOf(t, second).Phase, PlanOf(t, second).Strength));
        Exact(t);
    }

    [Fact]
    public void Random_land_draws_its_selections_from_the_land_selection_stream_in_x_then_y_order()
    {
        var s = Scene(1979); var id = Id(s); var d = RandomLand; var at = new Location(23, 12, 2);
        s = Arm(s, 1980, Fitting(id, Selected(d, at, 4, 3)));
        var probe = RandomStreams.Restore(s.Random.Capture());
        s.AdvanceOneMinute();
        Assert.Equal(CitySearchPhase.End, PlanOf(s, id).Phase);
        var expected = new Cube(at, 4, 3, 1).Locations().Select(p => (p, d.Selections[probe["land-selection"].Next(d.Selections.Length)])).ToArray();
        Assert.Equal(expected, s.World.City!.State.Ground.Select(g => (g.Location, g.Definition)));
        Assert.Equal(Stream(probe, "land-selection"), Stream(s, "land-selection"));
        Assert.Equal(Stream(probe, "construction"), Stream(s, "construction"));
        Exact(s);
    }

    // ---- CITY-D022, rollback and P7-26 continuations -----------------------------

    [Fact]
    public void A_plan_taller_than_the_world_restarts_before_removing_anything()
    {
        // Ground 13 of 16 levels: a four-floor tower would reach level 17.
        var s = Scene(1979, stations: [new(10, 14, 13)], ground: 13); var id = Id(s);
        var tower = Profile.Structures.First(d => d.Kind == CityStructureKind.Variable && d.SizeX == 1 && d.SizeY == 1 &&
            d.MinimumHeight <= 4 && d.MaximumHeight >= 4 && !d.ComputerCannotBuild);
        var site = new Location(20, 14, 13);
        // Unowned land in the cube would be replaceable.
        var land = Greenhouse; var groundId = s.World.Spatial.NextEntityId;
        s = LandTradingTests.With(s, s.World.City!.State with { Ground = [new(groundId, 0, land.Reference, site, false)],
            Producers = [new(groundId, land.Reference, 1)] });
        var plan = Selected(tower, site, 4);
        Assert.Equal(CityFit.Accepted, CityDevelopmentSearch.Fit(s.World, plan, 1_000_000));
        s = Arm(s, 1980, s.World.City!.State.Settings with { ReplacementFactor = 1e6 }, Fitting(id, plan));
        var world = JsonSerializer.Serialize(s.World.City!.State.Ground); var spent = s.Construction.Accounts.Transactions;
        var random = new[] { "construction", "development", "land-selection" }.Select(x => Stream(s, x)).ToArray();
        s.AdvanceOneMinute();
        Assert.Equal((CitySearchPhase.Start, 24.0, 2), (PlanOf(s, id).Phase, PlanOf(s, id).Strength, PlanOf(s, id).Budget));
        Assert.Equal(world, JsonSerializer.Serialize(s.World.City!.State.Ground));
        Assert.Empty(s.World.City.State.Structures); Assert.Empty(Sites(s)); Assert.Equal(spent, s.Construction.Accounts.Transactions);
        Assert.Equal(random, new[] { "construction", "development", "land-selection" }.Select(x => Stream(s, x)));
        Exact(s);
    }

    [Fact]
    public void A_later_failure_in_the_build_minute_discards_removal_site_draws_and_fees()
    {
        var s = Scene(1979); var id = Id(s); var site = new Location(23, 14, 2);
        s = Arm(s, 1980, Fitting(id, Selected(Fixed(1, 1), site)));
        s = Script(s, "construction", (80, 0), (2, 1), (80, 0)); // first callback at 09:40, before the next station hour
        // A heat consumer registered after development fails in the same minute.
        var clock = s.Clock.Capture(); var city = s.World.City!.State;
        var heat = new ScheduledAction(clock.NextOrder, clock.NextOrder, 1980, CityHandlers.Heat, 600);
        var failing = City(s, city with { HeatCallback = heat, Settings = city.Settings with { Alpha = float.MaxValue },
                Heat = city.Heat with { Q = city.Heat.Q.SetItem(city.Heat.Index(2, 2), float.MaxValue) } },
            clock with { NextOrder = clock.NextOrder + 1, Pending = clock.Pending.Add(heat).OrderBy(a => a.DueMinute).ThenBy(a => a.Order).ToImmutableArray() });
        var bytes = SaveCodec.Write(failing);
        Assert.Throws<ArgumentException>(() => failing.AdvanceOneMinute());
        Assert.Equal(bytes, SaveCodec.Write(failing));
        Assert.Empty(failing.World.City!.State.Structures);
        // The healthy session builds, and the detached city minute dispatches
        // the new site's callbacks exactly like the live minutes.
        s.AdvanceOneMinute();
        var detached = new CityCandidate(s.Construction, s.Clock.Capture(), s.Random.Capture());
        var due = Assert.Single(Sites(s)).DueMinute;
        while (detached.Clock.AbsoluteMinute < due) detached = CityConstruction.AdvanceOneMinute(detached);
        To(s, due);
        Assert.NotEqual(new ConstructionCell(), Assert.Single(s.World.City!.State.Structures).Construction[0].Cell with { NeedsDoor = false });
        Assert.Equal(JsonSerializer.Serialize(s.World.City.State), JsonSerializer.Serialize(detached.Construction.World.City!.State));
        Assert.Equal(s.Clock.Capture().Pending.ToArray(), detached.Clock.Pending.ToArray());
    }

    [Fact]
    public void A_clock_resolver_binds_handlers_created_during_the_minute_without_overriding_explicit_bindings()
    {
        var calls = new List<string>();
        Clock clock = null!;
        clock = new Clock(100, new Dictionary<string, Action> { ["a"] = () => { calls.Add("a"); clock.Schedule("site/1", 2); } },
            id => id.StartsWith("site/", StringComparison.Ordinal) ? () => calls.Add(id) : id == "a" ? () => calls.Add("shadow") : null);
        clock.Schedule("a", 1);
        Assert.Throws<ArgumentException>(() => clock.Schedule("other", 1));
        clock.Advance(); clock.Advance(); clock.Advance();
        Assert.Equal(new[] { "a", "site/1" }, calls);
        var state = clock.Capture();
        Assert.Throws<ArgumentException>(() => Clock.Restore(state with { Pending = [new(state.NextOrder, state.NextOrder, 200, "site/2", 0)],
            NextOrder = state.NextOrder + 1 }));
        Assert.NotNull(Clock.Restore(state with { Pending = [new(state.NextOrder, state.NextOrder, 200, "site/2", 0)], NextOrder = state.NextOrder + 1 },
            null, id => id == "site/2" ? () => { } : null));
    }

    [Fact]
    public void A_P7_26_plan_saved_in_Build_repeats_FitPlace_and_builds_at_its_next_step()
    {
        var s = Scene(1979); var id = Id(s); var site = new Location(23, 14, 2);
        s = Arm(s, 1980, Fitting(id, Selected(Fixed(1, 1), site), phase: CitySearchPhase.Build));
        s = Exact(s);
        s.AdvanceOneMinute();
        Assert.Equal((CitySearchPhase.End, 0.0, 2), (PlanOf(s, id).Phase, PlanOf(s, id).Strength, PlanOf(s, id).Budget));
        Assert.Single(s.World.City!.State.Structures);
        // Without budget, a saved Build plan waits for the next midnight.
        var t = Scene(1979); var tid = Id(t);
        t = Arm(t, 1980, Fitting(tid, Selected(Fixed(1, 1), site), budget: 0, phase: CitySearchPhase.Build));
        t.AdvanceOneMinute();
        Assert.Equal(CitySearchPhase.Build, PlanOf(t, tid).Phase);
        Assert.Empty(t.World.City!.State.Structures);
    }

    static long NextHour(MixedSessionState s)
    {
        var hour = (s.Clock.Time.AbsoluteMinute / 60 + 1) * 60;
        return hour % 1440 == 0 ? hour + 60 : hour; // midnight updates instead of processing
    }
    static string Stream(RandomStreams r, string stream) => JsonSerializer.Serialize(r.Capture().Streams.Single(x => x.Id == stream));
}
