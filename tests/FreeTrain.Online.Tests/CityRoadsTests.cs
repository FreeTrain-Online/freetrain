using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;
using B = FreeTrain.Online.Tests.CityDevelopmentBuildTests;

namespace FreeTrain.Online.Tests;

// Not ExAV: the owner-requested "Let the city build roads" rule. Collisions
// cost one attempt, buildings go beside streets, and the city lays streets.
public class CityRoadsTests
{
    static readonly CityDevelopmentSettings On = new(CityRoads: true);
    static readonly Location Site = new(19, 10, 2);
    static CityRoadDefinition Style(bool ballast) => B.Profile.Roads.First(r => r.Style == "railballast" == ballast);

    static MixedSessionState Road(MixedSessionState s, Location from, Location to)
    {
        var plan = RoadConstruction.Preview(s.Construction, from, to, Style(false).Reference, false, s.Clock.Time);
        Assert.True(plan.Legal, plan.Reason);
        return s.Successor(s.Revision, RoadConstruction.Apply(s.Construction, plan), s.ConstructionMode);
    }
    static Location? Place(MixedWorld w, CitySelectedPlan plan) => CityRoads.Beside(w, plan) ?? CityRoads.Unserved(w, plan);
    static CitySelectedPlan House(Location at) => B.Selected(B.Fixed(1, 1), at);
    static CitySelectedPlan At(CitySelectedPlan plan, int x, int y) => plan with { Site = new(x, y, 2) };

    [Fact]
    public void A_building_moves_to_the_nearest_free_place_beside_a_street_and_keeps_its_own_without_one()
    {
        var s = B.Scene(1979);
        Assert.Equal(Site, Place(s.World, House(Site)));
        s = Road(s, new(10, 14, 2), new(28, 14, 2));
        // Four cells away: straight down to the row above the street.
        Assert.Equal(new Location(19, 13, 2), Place(s.World, House(Site)));
        // A larger footprint moves less, because its far edge reaches the street.
        var wide = B.Selected(B.Fixed(2, 2), Site);
        Assert.Equal(new Location(19, 12, 2), Place(s.World, wide));
        Assert.True(CityRoads.FacesStreet(s.World, wide with { Site = new(19, 12, 2) }));
        // Already beside the street: it stays. Out of reach: it stays.
        Assert.Equal(new Location(20, 15, 2), Place(s.World, At(House(Site), 20, 15)));
        Assert.Equal(new Location(19, 6, 2), Place(s.World, At(House(Site), 19, 6)));
    }

    [Fact]
    public void Occupied_frontage_and_the_open_block_ahead_of_a_street_end_are_not_used()
    {
        var s = Road(B.Scene(1979), new(10, 14, 2), new(19, 14, 2));
        // (20..25, 14) stays clear for the street, and so do its turns above and
        // below (19, 14); (18, 13) is the nearest frontage left.
        Assert.Equal(new Location(18, 13, 2), Place(s.World, At(House(Site), 20, 14)));
        // Column 12 stays clear for a side street.
        Assert.Equal(new Location(11, 13, 2), Place(s.World, At(House(Site), 12, 13)));

        // Track along both sides takes all the frontage of a short street.
        s = Road(B.Scene(1979), new(10, 14, 2), new(14, 14, 2));
        foreach (var y in new[] { 13, 15 })
        {
            var track = NormalRailwayConstruction.PreviewBuild(s.World, new(8, y, 2), new(16, y, 2));
            Assert.True(track.Legal, track.Reason);
            s = s.Successor(s.Revision, NormalRailwayConstruction.Apply(s.Construction, track, s.Clock.Time), s.ConstructionMode);
        }
        Assert.Null(Place(s.World, At(House(Site), 18, 14)));
        Assert.Equal(new Location(18, 10, 2), Place(s.World, At(House(Site), 18, 10)));
    }

    [Fact]
    public void The_hourly_search_moves_the_plan_and_the_scanned_cell_together_and_builds_there()
    {
        var s = Road(B.Scene(1979), new(10, 14, 2), new(28, 14, 2)); var id = B.Id(s);
        var pools = CityBuilderPools.For(B.Profile);
        var work = CityDevelopment.Work(pools, CityDevelopment.PriceWindow(CityHeat.Value(s.World, Site), On));
        var selecting = new CitySearchPlan(id, CitySearchPhase.SelectStruct2, 24, 5, work, Site, null);
        s = B.Arm(s, 1980, On, selecting);
        var reopened = B.Exact(s);
        s.AdvanceOneMinute(); reopened.AdvanceOneMinute();
        var plan = B.PlanOf(s, id);
        Assert.Equal((CitySearchPhase.FitPlace, plan.Scanning), (plan.Phase, (Location?)plan.Selected!.Site));
        Assert.NotEqual(Site, plan.Selected.Site);
        Assert.True(CityRoads.FacesStreet(s.World, plan.Selected));
        reopened = B.Exact(s, reopened);
        B.To(s, 2040); B.To(reopened, 2040);
        B.Exact(s, reopened);
        Assert.Contains(s.World.Spatial.Entities, e => e.Anchor == plan.Selected.Site);

        // Off, the same draw keeps the scanned cell.
        var off = B.Arm(Road(B.Scene(1979), new(10, 14, 2), new(28, 14, 2)), 1980, selecting);
        off.AdvanceOneMinute();
        Assert.Equal(Site, B.PlanOf(off, id).Selected!.Site);
    }

    [Fact]
    public void An_obstacle_costs_one_attempt_with_city_roads_and_the_rest_of_the_day_without()
    {
        MixedSessionState Blocked(CityDevelopmentSettings settings)
        {
            var s = Road(B.Scene(1979), new(10, 14, 2), new(28, 14, 2));
            s = B.Arm(s, 1980, settings, B.Fitting(B.Id(s), House(new(19, 14, 2))));
            s.AdvanceOneMinute(); return s;
        }
        var on = Blocked(On); var kept = B.PlanOf(on, B.Id(on));
        Assert.Equal((CitySearchPhase.Start, 24.0, 2), (kept.Phase, kept.Strength, kept.Budget));
        var off = Blocked(new()); // CITY-D023
        Assert.Equal(24.0 + int.MinValue, B.PlanOf(off, B.Id(off)).Strength);
    }

    [Fact]
    public void New_cities_start_with_the_rule_and_a_save_without_it_reads_as_off()
    {
        Assert.False(new CityDevelopmentSettings().CityRoads);
        var plain = new MixedSessionState(new(MixedWorld.FromTerrain(RailwayProfiles.Bundled, B.Scene(1979).World.Terrain)), B.Scene(1979).Provenance);
        var active = CityHeat.Enable(plain);
        Assert.True(active.World.City!.State.Settings.CityRoads);
        Assert.Contains("\"cityRoads\":true", System.Text.Encoding.UTF8.GetString(SaveCodec.Write(active)));
        Assert.True(B.Exact(active).World.City!.State.Settings.CityRoads);
        var off = CitySettings.Apply(active, CitySettingsCandidate.From(CityDevelopmentSettings.NewCity), CitySettingsCandidate.From(new()));
        Assert.DoesNotContain("cityRoads", System.Text.Encoding.UTF8.GetString(SaveCodec.Write(off)));
        Assert.False(B.Exact(off).World.City!.State.Settings.CityRoads);
    }

    // STRETCH-DIAGONAL-ROADS: every voxel of a diagonal road is a corner.
    [Fact]
    public void Buildings_go_beside_a_diagonal_road_and_the_city_does_not_branch_off_its_middle()
    {
        var s = B.Scene(1979);
        var plan = RoadConstruction.Preview(s.Construction, new(12, 6, 2), new(20, 14, 2), Style(false).Reference, false, s.Clock.Time, diagonal: true);
        Assert.True(plan.Legal, plan.Reason);
        s = s.Successor(s.Revision, RoadConstruction.Apply(s.Construction, plan), s.ConstructionMode);
        var roads = Roads(s.World);
        Assert.Equal(17, roads.Count);
        // Beside its middle on both sides, where a building stays put.
        Assert.All(new[] { new Location(15, 10, 2), new(18, 10, 2) }, p => Assert.Equal(p, CityRoads.Beside(s.World, At(House(Site), p.X, p.Y))));
        // Its ends still go on.
        Assert.NotEqual(new Location(20, 15, 2), CityRoads.Beside(s.World, At(House(Site), 20, 15)));
        // Streets the city adds start at its ends, not at a corner in between.
        foreach (var target in new[] { new Location(10, 14, 2), new(24, 8, 2) })
            foreach (var leg in CityRoads.Routes(s.World, B.Id(s), At(House(Site), target.X, target.Y)).SelectMany(r => r))
                Assert.DoesNotContain(leg.From, roads.Where(p => p.X is > 13 and < 19));
    }

    // ---- Laying roads ----------------------------------------------------------------

    static HashSet<Location> Roads(MixedWorld w) => [..w.Voxels.Where(v => v.Traffic?.Road != null).Select(v => v.Position)];
    static HashSet<Location> Line(int x0, int y0, int x1, int y1) =>
        [..from x in Enumerable.Range(x0, x1 - x0 + 1) from y in Enumerable.Range(y0, y1 - y0 + 1) select new Location(x, y, 2)];
    static MixedSessionState Track(MixedSessionState s, Location from, Location to)
    {
        var track = NormalRailwayConstruction.PreviewBuild(s.World, from, to);
        Assert.True(track.Legal, track.Reason);
        return s.Successor(s.Revision, NormalRailwayConstruction.Apply(s.Construction, track, s.Clock.Time), s.ConstructionMode);
    }
    static CitySearchPlan Selecting(MixedSessionState s, long id, Location scanned, int budget = 23)
    {
        var work = CityDevelopment.Work(CityBuilderPools.For(B.Profile), CityDevelopment.PriceWindow(CityHeat.Value(s.World, scanned), On));
        return new(id, CitySearchPhase.SelectStruct2, 24, budget, work, scanned, null);
    }

    [Fact]
    public void A_station_without_a_street_gets_an_avenue_and_a_main_street_across_its_end()
    {
        Location station = new(18, 16, 2);
        Assert.Equal(CityStationStreets.T, CityRoads.Shape(station));
        var s = B.Scene(1979, [station]);
        var laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        var expected = Line(18, 12, 18, 15); expected.UnionWith(Line(12, 12, 24, 12));
        Assert.Equal(expected, Roads(laid));
        Assert.Single(laid.Voxels.Where(v => v.Traffic?.Road != null).Select(v => v.Traffic!.Road!.Definition).Distinct());
        Assert.NotNull(CityRoads.Beside(laid, House(Site)));
        // Track above the station: the street goes to another side.
        s = Track(s, new(11, 15, 2), new(25, 15, 2));
        laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        Assert.DoesNotContain(Roads(laid), p => p.Y <= 15);
        // A player's street within reach of the station takes its place.
        s = Road(B.Scene(1979), new(10, 20, 2), new(28, 20, 2));
        Assert.All(CityRoads.Routes(s.World, B.Id(s), House(Site)), r => Assert.Equal(20, Assert.Single(r).From.Y));
    }

    [Fact]
    public void A_street_behind_the_track_does_not_serve_a_station_unless_a_level_crossing_leads_there()
    {
        // The station at (21, 16), three tracks below it and a street behind them.
        var s = Road(B.Scene(1979), new(10, 21, 2), new(28, 21, 2));
        foreach (var y in new[] { 17, 18, 19 }) s = Track(s, new(10, y, 2), new(30, y, 2));
        var before = Roads(s.World);
        Assert.All(CityRoads.Routes(s.World, B.Id(s), House(Site)), r => Assert.True(r.Length > 1));
        var laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        var added = Roads(laid).Except(before).ToArray();
        Assert.NotEmpty(added);
        Assert.All(added, p => Assert.True(p.Y < 17));
        Assert.NotNull(CityRoads.Beside(laid, House(Site)));
        // Served now: no second set of station streets.
        Assert.All(CityRoads.Routes(laid, B.Id(s), At(House(Site), 19, 2)), r => Assert.Single(r));

        // The player's level crossing connects both sides.
        s = Road(s, new(24, 16, 2), new(24, 21, 2));
        Assert.All(CityRoads.Routes(s.World, B.Id(s), House(Site)), r => Assert.Single(r));
    }

    [Fact]
    public void Other_stations_get_a_U_or_an_E_with_its_back_along_the_station()
    {
        // The back is the row in front of the station; the side streets leave it.
        var s = B.Scene(1979); // station at (21, 16)
        Assert.Equal(CityStationStreets.U, CityRoads.Shape(new(21, 16, 2)));
        var laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        var expected = Line(18, 15, 24, 15);
        foreach (var x in new[] { 18, 24 }) expected.UnionWith(Line(x, 9, x, 14));
        Assert.Equal(expected, Roads(laid));
        Assert.NotNull(CityRoads.Beside(laid, House(Site)));

        s = B.Scene(1979, [new(16, 16, 2)]);
        Assert.Equal(CityStationStreets.E, CityRoads.Shape(new(16, 16, 2)));
        laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        expected = Line(10, 15, 22, 15);
        foreach (var x in new[] { 10, 16, 22 }) expected.UnionWith(Line(x, 9, x, 14));
        Assert.Equal(expected, Roads(laid));
        Assert.Single(laid.Voxels.Where(v => v.Traffic?.Road != null).Select(v => v.Traffic!.Road!.Definition).Distinct());
        // The corners turn, the middle street joins, and the side streets end open.
        int Edges(int x, int y) => laid.At(new(x, y, 2))!.Traffic!.Road!.Edges;
        Assert.Equal([2, 3, 2], new[] { 10, 16, 22 }.Select(x => int.PopCount(Edges(x, 15))));
        Assert.All(new[] { 10, 16, 22 }, x => Assert.Equal(1, int.PopCount(Edges(x, 9))));
    }

    [Fact]
    public void A_station_without_room_for_its_own_layout_gets_another_one()
    {
        // Two vacant rows on either side of the U station: no side street of a U
        // or an E fits in any direction, but a short avenue does.
        var s = B.Scene(1979);
        foreach (var y in new[] { 13, 19 }) s = Track(s, new(12, y, 2), new(28, y, 2));
        var laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        var expected = Line(21, 14, 21, 15); expected.UnionWith(Line(15, 14, 27, 14));
        Assert.Equal(expected, Roads(laid));
    }

    [Fact]
    public void The_back_of_a_U_runs_on_to_a_street_ahead_and_its_corners_stay_clear()
    {
        // U station at (21, 16): the back ends at columns 18 and 24.
        var s = Road(B.Scene(1979), new(12, 9, 2), new(12, 20, 2));
        var laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        Assert.Superset(Line(12, 15, 24, 15), Roads(laid));
        Assert.Equal(3, int.PopCount(laid.At(new(12, 15, 2))!.Traffic!.Road!.Edges));

        // Without one, no building closes the row beyond a corner.
        s = B.Scene(1979);
        laid = CityRoads.Lay(s.World, B.Id(s), House(Site))!;
        Assert.DoesNotContain(new(17, 15, 2), Roads(laid));
        Assert.NotEqual(15, CityRoads.Beside(laid, At(House(Site), 17, 15))!.Value.Y);
        Assert.Null(CityRoads.Unserved(laid, At(House(Site), 14, 15)));
    }

    [Fact]
    public void A_street_is_extended_one_block_towards_the_building_and_keeps_its_distance_from_parallel_ones()
    {
        var s = Road(B.Scene(1979), new(10, 14, 2), new(28, 14, 2)); var id = B.Id(s);
        var target = At(House(Site), 19, 4);
        var laid = CityRoads.Lay(s.World, id, target)!;
        Assert.Equal(Line(19, 8, 19, 13), Roads(laid).Except(Roads(s.World)).ToHashSet());
        Assert.NotNull(CityRoads.Beside(laid, target));
        // (16, 4) is nearest to column 16, which is too close to column 19.
        var routes = CityRoads.Routes(laid, id, At(House(Site), 16, 4));
        Assert.NotEmpty(routes);
        Assert.All(routes.Select(r => r[0]).Where(l => l.From.X == l.To.X && l.From.X != 19), l => Assert.True(Math.Abs(l.From.X - 19) >= CityRoads.Block));
    }

    [Fact]
    public void An_extension_crosses_track_at_a_right_angle_and_does_not_end_on_it()
    {
        var s = Road(B.Scene(1979), new(10, 14, 2), new(28, 14, 2));
        s = Track(s, new(8, 17, 2), new(30, 17, 2));
        var laid = CityRoads.Lay(s.World, B.Id(s), At(House(Site), 16, 26))!;
        Assert.Equal(Line(16, 15, 16, 20), Roads(laid).Except(Roads(s.World)).ToHashSet());
        Assert.True(TrafficLifecycle.HasCrossing(laid.At(new(16, 17, 2))!.Traffic!));
        // Track one block away: the road goes one cell farther, not ending on it.
        s = Track(Road(B.Scene(1979), new(10, 14, 2), new(28, 14, 2)), new(8, 20, 2), new(30, 20, 2));
        laid = CityRoads.Lay(s.World, B.Id(s), At(House(Site), 16, 26))!;
        Assert.Equal(Line(16, 15, 16, 21), Roads(laid).Except(Roads(s.World)).ToHashSet());
    }

    [Fact]
    public void The_city_lays_at_most_one_road_a_day_free_of_charge_and_continues_exactly()
    {
        var s = B.Scene(1499); var id = B.Id(s); // day 1, 00:59
        s = B.Arm(s, 1500, On, Selecting(s, id, Site));
        var money = s.Construction.Accounts.Transactions; var reopened = B.Exact(s);
        var laid = 0;
        for (var hour = 1; hour < 24; hour++)
        {
            var before = Roads(s.World);
            B.To(s, 1440 + 60 * hour); B.To(reopened, 1440 + 60 * hour);
            reopened = B.Exact(s, reopened);
            if (!before.SetEquals(Roads(s.World))) { laid++; Assert.True(hour <= CityRoads.LayingHours); }
        }
        Assert.Equal((1, 19), (laid, Roads(s.World).Count));
        Assert.Equal(money, s.Construction.Accounts.Transactions);

        // Off, the same day lays nothing.
        var off = B.Scene(1499);
        off = B.Arm(off, 1500, new CityDevelopmentSettings(), Selecting(off, id, Site));
        B.To(off, 2879);
        Assert.Empty(Roads(off.World));
    }

    [Fact]
    public void Two_stations_may_extend_the_same_street_in_one_hour()
    {
        Location other = new(12, 16, 2);
        var s = Road(B.Scene(1499, [new(21, 16, 2), other]), new(10, 14, 2), new(28, 14, 2));
        var before = s.World;
        var (a, b) = (B.Id(s), B.Id(s, 1));
        // Each station's building asks for its own branch off the one row.
        s = B.Arm(s, 1500, On, Selecting(s, a, new(26, 25, 2)), Selecting(s, b, new(13, 3, 2)));
        s.AdvanceOneMinute();
        var added = Roads(s.World).Except(Roads(before)).ToHashSet();
        Assert.True(added.Select(p => p.X).Distinct().Count() == 2, string.Join(' ', added));
        foreach (var p in Roads(before))
        {
            var (old, now) = (before.Spatial.At(p).Entity!, s.World.Spatial.At(p).Entity!);
            Assert.Equal(old.Id, now.Id); Assert.InRange(now.Revision, old.Revision, old.Revision + 1);
        }
        Assert.All(added, p => Assert.Equal(0, s.World.Spatial.At(p).Entity!.Revision));
        B.Exact(s);
    }

    [Fact]
    public void The_city_leaves_most_of_the_shared_voxel_limit_to_the_player_and_still_builds_houses()
    {
        var space = new WorldDimensions(256, 256, 16);
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Cap", space, 0);
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, request.Name, space, 0, Enumerable.Repeat(new TerrainCell(2), 256 * 256), new(1, []), []);
        var world = new MixedWorld(B.Rail, terrain, new(1, []), [], [], city: CityGraph.Empty(B.Profile, terrain.Space));
        var center = terrain.Space.ToLocation(new(128, 200, 2));
        var s = new MixedSessionState(new(world), TerrainProvenance.From(request));
        s = StationBuildingConstruction.Commit(s, StationBuildingConstruction.Preview(s.World, center,
            B.Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference));
        // Every row above the station is a street, up to one cell short of the limit.
        var left = CityRoads.MaximumRoads - 1;
        for (var y = center.Y - 2; left > 0; y--)
        {
            var row = Enumerable.Range(0, 700).Select(x => new Location(x, y, 2)).Where(p => terrain.Space.ContainsHorizontal(p)).Take(left).ToArray();
            Assert.True(row.Length > 1);
            s = Road(s, row[0], row[^1]); left -= row.Length;
        }
        var target = House(center with { Y = center.Y + 12 });
        Assert.Equal(CityRoads.MaximumRoads - 1, Roads(s.World).Count);
        Assert.True(CityRoads.CanLay(s.World, B.Id(s), target));
        var laid = CityRoads.Lay(s.World, B.Id(s), target)!;
        Assert.False(CityRoads.CanLay(laid, B.Id(s), target));
        Assert.Null(CityRoads.Lay(laid, B.Id(s), target));
        Assert.True(CityRoads.MaximumVoxels + 2 * CityRoads.Block < MixedWorld.MaximumObjects);
        // With no road to wait for, the building keeps its own place.
        var far = target with { Site = target.Site with { Y = target.Site.Y + 12 } };
        Assert.Equal(far.Site, Place(laid, far));
    }
}
