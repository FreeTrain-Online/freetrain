using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public class RoadConstructionTests
{
    private static readonly Location Start = new(14, 12, 2);
    private static RailwayProfile Profile => RailwayProfiles.Bundled;
    private static CityRoadDefinition Style => Profile.City!.Roads[0];
    private static GameTime Now => new(1980);
    private static DefinitionReference Ref(string id) => new(Profile.Terrain.Packs[0].Id, id, id);
    private static JsonDocument Fixtures() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial/city-fixtures.json")));
    private static JsonElement.ArrayEnumerator Cases(JsonDocument fixtures, string group) =>
        fixtures.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();
    private static int Mask(RoadComponent? r) => r == null ? 0 : CityRoadDefinition.SourceMask(r.Edges);
    private static RailComponent Rail(int a, int b)
    {
        var pattern = NormalRailPatterns.Find(a, b);
        return new(Profile.Bindings.Single(r => r.Handler == RailwayHandler.Normal && r.Variant == pattern).Reference, pattern);
    }
    private static SpatialEntity TrafficOwner(Location p, long id) =>
        new(id, 0, Profile.TrafficOwner, p, Footprint.Box(new(new(0, 0, 0), 1, 1, 1), true), true, false, 0);
    private static RoadConstructionPlan Build(MixedConstructionState s, Location from, Location to, DefinitionReference? d = null) =>
        RoadConstruction.Preview(s, from, to, d ?? Style.Reference, false, Now);
    private static RoadConstructionPlan Remove(MixedConstructionState s, Location from, Location to) =>
        RoadConstruction.Preview(s, from, to, null, true, Now);

    [Fact]
    public void All_independent_masks_use_cardinal_attach_and_two_sided_detach()
    {
        using var fixtures = Fixtures();
        foreach (var row in Cases(fixtures, "roads"))
        {
            var input = row.GetProperty("input");
            var expected = row.GetProperty("expected");
            var direction = new Heading(input.GetProperty("heading").GetInt32());
            var attached = RoadPattern.Attach(input.GetProperty("mask").GetInt32(), direction);
            Assert.Equal(expected.GetProperty("attach").GetInt32(), attached);
            Assert.Equal(expected.GetProperty("detach").GetInt32(), RoadPattern.DetachAxis(attached, direction));
        }
        Assert.Throws<ArgumentException>(() => RoadPattern.Attach(1, Heading.NorthEast));
    }

    [Fact]
    public void Independent_route_vectors_match_ordered_masks_costs_and_local_car_skips()
    {
        using var fixtures = Fixtures();
        foreach (var row in Cases(fixtures, "roadRoutes"))
        {
            var input = row.GetProperty("input");
            var expected = row.GetProperty("expected");
            var sourceCells = input.GetProperty("cells").EnumerateArray().ToArray();
            var start = Start with { Z = input.GetProperty("z").GetInt32() };
            var end = start with { X = start.X + sourceCells.Length - 1 };
            var water = input.GetProperty("water").GetInt32();
            var s = LandTradingTests.Empty(water);
            var cells = s.World.Terrain.Cells.Select(c => c with { Surface = TerrainSurface.Cut }).ToArray();
            var owners = new List<SpatialEntity>();
            var voxels = new List<RailwayVoxel>();
            var properties = ImmutableArray.CreateBuilder<CityProperty>();
            var train = Ref("test:train-car");
            var dummy = Ref("test:road-car");
            var profile = new RailwayProfile(Profile.Terrain,
                Profile.Bindings.Add(new(train, RailwayHandler.Car)).Add(new(dummy, RailwayHandler.Car, IsRoadCar: true)), city: Profile.City);
            for (var i = 0; i < sourceCells.Length; i++)
            {
                var cell = sourceCells[i];
                var p = start with { X = start.X + i };
                var hv = s.World.Terrain.Space.ToStorage(p);
                cells[hv.V * s.World.Terrain.Space.HorizontalSize + hv.H] = new(cell.GetProperty("ground").GetInt32(), TerrainSurface.Cut);
                var mask = cell.GetProperty("mask").GetInt32();
                var car = cell.GetProperty("car").GetString();
                var kind = cell.GetProperty("kind").GetString();
                if (kind == "structure") properties.Add(new(i+1, 0, p));
                if (kind != "traffic") continue;
                owners.Add(TrafficOwner(p, i+1));
                // A rail in each seeded Traffic also verifies that removal
                // retains the owner and any independent, non-train car.
                voxels.Add(new(p, i+1, RailwayVoxelKind.Traffic, new(Rail(0, 4),
                    mask == 0 ? null : new(Style.Reference, CityRoadDefinition.Edges(mask)),
                    Car: car == null ? null : new(car == "train" ? train : dummy, 100+i, 200+i))));
            }
            var old = s.World.Terrain;
            var terrain = new TerrainWorld(old.Profile, old.Name, new(old.Space.HorizontalSize, old.Space.VerticalSize, old.Space.Levels),
                water, cells, old.Spatial.Capture(), old.Occupants);
            var city = new CityGraph(Profile.City!, s.World.City!.State with { Properties = properties.ToImmutable() });
            owners.AddRange(properties.Select(p => city.SpatialOwner(p.Id)));
            var world = new MixedWorld(profile, terrain, new(sourceCells.Length+1, owners.ToImmutableArray()), voxels, [], city: city);
            var before = new MixedConstructionState(world);
            var build = Build(before, start, end);
            Assert.Equal(expected.GetProperty("legal").GetBoolean(), build.Legal);
            if (build.Legal)
            {
                Assert.Equal(expected.GetProperty("masks").EnumerateArray().Select(v => v.GetInt32()), build.Cells.Select(c => Mask(c.After)));
                Assert.Equal(expected.GetProperty("constructionCost").GetInt64(), build.Cost);
                Assert.Equal(build.Cost, build.Cells.Sum(c => c.Cost));
                Assert.Equal(Enumerable.Range(start.X, sourceCells.Length), build.Cells.Select(c => c.Position.X));
            }
            var remove = Remove(before, start, end);
            Assert.Equal(expected.GetProperty("removalCost").GetInt64(), remove.Cost);
            if (!remove.Legal) continue;
            var after = RoadConstruction.Apply(before, remove);
            foreach (var voxel in voxels)
            {
                var result = after.World.At(voxel.Position)!;
                Assert.Equal(voxel.OwnerId, result.OwnerId);
                Assert.Equal(voxel.Traffic!.Rail, result.Traffic!.Rail);
                Assert.Equal(voxel.Traffic.Car, result.Traffic.Car);
                var protectedByTrain = voxel.Traffic.Car?.Definition == train;
                Assert.Equal(protectedByTrain, remove.Cells.Single(c => c.Position == voxel.Position).ProtectedByTrain);
                Assert.Equal(protectedByTrain ? Mask(voxel.Traffic.Road) : Mask(voxel.Traffic.Road) & 5, Mask(result.Traffic.Road));
            }
        }
    }

    [Fact]
    public void Snapped_routes_merge_adjacent_cells_keep_styles_and_remove_only_the_selected_axis()
    {
        var before = LandTradingTests.Empty().Construction;
        var horizontal = Build(before, Start with { X = 12 }, Start with { X = 16, Y = 16 });
        Assert.Equal([2, 10, 10, 10, 8], horizontal.Cells.Select(c => Mask(c.After)));
        Assert.All(horizontal.Cells, c => Assert.Equal(Start.Y, c.Position.Y));
        var first = RoadConstruction.Apply(before, horizontal);
        var vertical = Build(first, Start with { Y = 14 }, Start with { Y = 10 }, Profile.City!.Roads[1].Reference);
        Assert.Equal([1, 5, 15, 5, 4], vertical.Cells.Select(c => Mask(c.After)));
        Assert.Equal(1_200_000, vertical.Cost);
        Assert.Equal(Style.Reference, vertical.Cells[2].After!.Definition);
        var joined = RoadConstruction.Apply(first, vertical);
        Assert.Equal(first.World.At(Start)!.OwnerId, joined.World.At(Start)!.OwnerId);
        var removal = Remove(joined, Start, Start with { Y = 13 });
        Assert.Equal(15, Mask(removal.Cells[0].Before));
        Assert.Equal([10, 0], removal.Cells.Select(c => Mask(c.After)));
        var result = RoadConstruction.Apply(joined, removal);
        Assert.Equal(5, Mask(result.World.At(Start with { Y = 11 })!.Traffic!.Road)); // off-route stub is preserved by source
        Assert.Equal(1, Mask(result.World.At(Start with { Y = 14 })!.Traffic!.Road));
        Assert.Null(result.World.At(Start with { Y = 13 }));
        Assert.Equal("noncoplanar", Build(joined, Start, Start with { X = 16, Z = 3 }).Reason);
        Assert.Equal("routeWorkLimit", Build(joined, Start, Start with { X = int.MaxValue }).Reason);
        Assert.Equal("outside", Build(joined, Start, Start with { X = 100 }).Reason);
        Assert.Throws<InvalidOperationException>(() => RoadConstruction.Apply(result, removal));
    }

    [Fact]
    public void Road_nodes_snap_each_leg_turn_ninety_degrees_and_merge_crossings_and_loops()
    {
        var before = LandTradingTests.Empty().Construction;
        var a = Start with { X = 12 };
        Location Build2(int x, int y) => Start with { X = x, Y = y };
        RoadConstructionPlan Nodes(Location to, params Location[] via) =>
            RoadConstruction.Preview(before, a, to, Style.Reference, false, Now, via);

        // The node snaps east of the start and the end snaps south of the node.
        var corner = Nodes(Build2(17, 15), Build2(16, 13));
        Assert.True(corner.Legal, corner.Reason);
        Assert.Equal([Build2(12, 12), Build2(13, 12), Build2(14, 12), Build2(15, 12), Build2(16, 12), Build2(16, 13), Build2(16, 14), Build2(16, 15)],
            corner.Cells.Select(c => c.Position));
        Assert.Equal([2, 10, 10, 10, 12, 5, 5, 1], corner.Cells.Select(c => Mask(c.After)));
        var built = RoadConstruction.Apply(before, corner);
        Assert.Equal(12, Mask(built.World.At(Build2(16, 12))!.Traffic!.Road));

        // A straight node changes nothing; a crossing is charged once and becomes a junction.
        Assert.Equal(Build(before, a, Build2(16, 12)).Cells.Select(c => Mask(c.After)),
            Nodes(Build2(16, 12), Build2(14, 12)).Cells.Select(c => Mask(c.After)));
        var crossing = Nodes(Build2(14, 10), Build2(16, 12), Build2(16, 14), Build2(14, 14));
        Assert.True(crossing.Legal, crossing.Reason);
        Assert.Equal(crossing.Cells.Length, crossing.Cells.Select(c => c.Position).Distinct().Count());
        Assert.Equal(15, Mask(crossing.Cells.Single(c => c.Position == Build2(14, 12)).After));
        Assert.Equal(crossing.Cells.Sum(c => c.Cost), crossing.Cost);

        // Returning to the start closes the loop with a corner at the start.
        var loop = Nodes(a, Build2(16, 12), Build2(16, 15), Build2(12, 15));
        Assert.True(loop.Legal, loop.Reason);
        Assert.Equal(14, loop.Cells.Length);
        Assert.All(loop.Cells, c => Assert.Equal(2, int.PopCount(Mask(c.After))));
        Assert.Equal(6, Mask(loop.Cells[0].After));

        // An X tie that would reverse the eastward leg snaps south instead (a
        // pointer moved straight down the screen); only a point exactly behind is refused.
        var tie = Nodes(Build2(14, 14), Build2(16, 12));
        Assert.True(tie.Legal, tie.Reason);
        Assert.Equal(Build2(16, 14), tie.Cells[^1].Position);
        Assert.Equal(7, tie.Cells.Length);
        var westerly = Nodes(Build2(13, 15), Build2(16, 12));
        Assert.Equal(Build2(16, 15), westerly.Cells[^1].Position);
        Assert.Equal("roadReversal", Nodes(Build2(13, 12), Build2(16, 12)).Reason);
        Assert.Equal("samePoint", Nodes(Build2(16, 12), Build2(12, 12)).Reason);
        Assert.Equal("noncoplanar", Nodes(Build2(16, 14), Build2(16, 12) with { Z = 3 }).Reason);
        Assert.Equal("invalidInput", Nodes(Build2(16, 12), Enumerable.Range(0, 9).Select(i => Build2(13 + i % 2, 12)).ToArray()).Reason);
        Assert.Equal("invalidInput", RoadConstruction.Preview(built, a, Build2(16, 15), null, true, Now, [Build2(16, 12)]).Reason);
    }

    [Theory]
    [InlineData(2, 2, 0, 123, 300123)]
    [InlineData(4, 2, 0, 123, 900123)]
    [InlineData(1, 3, 0, 123, 1200123)]
    [InlineData(1, 0, 2, 123, 0)]
    [InlineData(2, 0, 2, 123, 0)]
    public void Reclaimable_value_is_part_of_source_cost_helper(int z, int ground, int water, long value, long expected) =>
        Assert.Equal(expected, RoadConstruction.BuildCellCost(z, ground, water, value));

    [Fact]
    public void Silently_reclaimable_fence_host_blocks_the_whole_road_route()
    {
        var state = LandTradingTests.Empty();
        var d = Profile.City!.Ground.First(d => d.Handler == "fence" &&
            Profile.City.Bindings.Single(b => b.Reference == d.Reference).Implementation.EndsWith(".FenceBuilder", StringComparison.Ordinal));
        var middle = Start with { X = 15 };
        var fence = FenceConstruction.Preview(new(state.Construction, state.Clock.Capture(), state.Random.Capture()), middle, middle, d.Reference, 0);
        state = LandTrading.Commit(state, fence);
        Assert.True(state.World.Spatial.At(middle).Entity!.SilentlyReclaimable);
        var bytes = SaveCodec.Write(state);
        var blocked = Build(state.Construction, Start, Start with { X = 16 });
        Assert.Equal("obstacle", blocked.Reason);
        Assert.Throws<InvalidOperationException>(() => RoadConstruction.Apply(state.Construction, blocked));
        Assert.Equal(bytes, SaveCodec.Write(state));
    }

    [Fact]
    public void Crossing_uses_the_shared_slot_and_removal_preserves_rail()
    {
        var state = LandTradingTests.Empty();
        var p = Start with { X = 15 };
        var rail = Rail(0, 4);
        var voxel = new RailwayVoxel(p, 1, RailwayVoxelKind.Traffic, new(Rail: rail));
        var world = new MixedWorld(Profile, state.World.Terrain, new(2, [TrafficOwner(p, 1)]), [voxel], [], city: state.World.City);
        var before = new MixedConstructionState(world);
        var end = Start with { X = 16 };
        var build = Build(before, Start, end);
        Assert.True(build.Cells[1].CreatesCrossing);
        var joined = RoadConstruction.Apply(before, build);
        var crossing = joined.World.At(p)!;
        Assert.Equal(voxel.OwnerId, crossing.OwnerId);
        Assert.Equal(RailwayHandler.Crossing, Profile.Resolve(crossing.Traffic!.Accessory!.Definition).Handler);
        var remove = Remove(joined, Start, end);
        Assert.Equal("accessory", Assert.Single(remove.Losses).Kind);
        var result = RoadConstruction.Apply(joined, remove);
        Assert.Equal(voxel, Assert.Single(result.World.Voxels));
        Assert.Equal([AccountGenre.RoadService, AccountGenre.RoadService], result.Accounts.Transactions.Select(t => t.Genre));
    }

    [Fact]
    public void Real_curved_and_junction_rail_share_the_road_but_only_the_straight_axis_has_a_crossing()
    {
        var p = Start with { X = 15 };
        var end = p with { X = 17 };
        var empty = LandTradingTests.Empty().Construction;
        var road = RoadConstruction.Apply(empty, Build(empty, Start, end));
        var owner = road.World.At(p)!.OwnerId;
        var north = p.Move(Heading.North).Move(Heading.North);
        var south = p.Move(Heading.South).Move(Heading.South);
        var branch = p.Move(Heading.SouthEast).Move(Heading.SouthEast);
        var curve = BuildRail(road, north, branch, [p]);
        Assert.Equal([0, 3], RailwayTopology.Ports(curve.World.At(p)!.Traffic!.Rail!.Pattern).Order());
        Assert.Null(curve.World.At(p)!.Traffic!.Accessory);

        var crossed = BuildRail(road, north, south);
        Assert.Equal(owner, crossed.World.At(p)!.OwnerId);
        Assert.Equal(RailwayHandler.Crossing, Profile.Resolve(crossed.World.At(p)!.Traffic!.Accessory!.Definition).Handler);
        Assert.Equal("occupied", MixedTerrain.Draft(crossed.World).Preview(p, "raise").Reason);
        var poleType = PoleRailwayConstruction.Double1;
        var pole = PoleRailwayConstruction.Apply(crossed, PoleRailwayConstruction.Preview(crossed.World, p, poleType), Now);
        Assert.Equal(RailwayHandler.Pole, Profile.Resolve(pole.World.At(p)!.Traffic!.Accessory!.Definition).Handler);
        var unpinned = PoleRailwayConstruction.Apply(pole, PoleRailwayConstruction.Preview(pole.World, p, poleType, true), Now);
        Assert.Equal(crossed.World.At(p)!.Traffic, unpinned.World.At(p)!.Traffic);
        var junction = BuildRail(unpinned, p, branch);
        Assert.Equal([0, 3, 4], RailwayTopology.Ports(junction.World.At(p)!.Traffic!.Rail!.Pattern).Order());
        Assert.Equal(road.World.At(p)!.Traffic!.Road, junction.World.At(p)!.Traffic!.Road);
        Assert.Null(junction.World.At(p)!.Traffic!.Accessory);
        var restored = NormalRailwayConstruction.Apply(junction, NormalRailwayConstruction.PreviewRemoval(junction.World, p, branch), Now);
        Assert.Equal(crossed.World.At(p), restored.World.At(p));
    }

    [Fact]
    public void Platform_centers_and_yards_refuse_roads_and_a_road_voxel_refuses_a_platform()
    {
        var seed = LandTradingTests.Empty();
        var p = Start with { X = 15 };
        var end = p.Move(Heading.East);
        var platform = WidePlatformConstruction.Preview(seed.World, p, Heading.South, 2, false);
        Assert.True(platform.Legal, platform.Reason);
        var wide = WidePlatformConstruction.Commit(seed, platform);
        var center = StationGraph.CenterLocation(platform.Platform!, 0);
        Assert.Equal("obstacle", Build(wide.Construction, center.Move(Heading.North), center).Reason);
        Assert.Equal("platformOccupied", Build(wide.Construction, Start, end).Reason);

        // ExAV lays the road over a thin platform and draws a level crossing on
        // it; a platform voxel now refuses roads and keeps its rail untouched.
        var thin = ThinPlatformConstruction.Preview(seed.World, p, Heading.South, 2, true);
        Assert.True(thin.Legal, thin.Reason);
        var yard = ThinPlatformConstruction.Commit(seed, thin).Construction;
        var refused = Build(yard, Start, end);
        Assert.Equal("platformOccupied", refused.Reason);
        Assert.Throws<InvalidOperationException>(() => RoadConstruction.Apply(yard, refused));
        // Removal over a platform voxel that holds no road stays a no-op.
        Assert.True(Remove(yard, Start, end).Legal);

        // The reverse order: a road crossing blocks a platform on its voxel.
        var empty = LandTradingTests.Empty();
        var road = RoadConstruction.Apply(empty.Construction, Build(empty.Construction, Start, end));
        var rail = BuildRail(road, p.Move(Heading.North), p.Move(Heading.South));
        Assert.NotNull(rail.World.At(p)!.Traffic!.Accessory);
        var covered = ThinPlatformConstruction.Preview(rail.World, p, Heading.South, 1, false);
        Assert.False(covered.Legal);
        Assert.Equal("incompatiblePlatformRail", covered.Reason);
    }

    [Fact]
    public void Elevated_roads_elect_piers_like_normal_rail_and_removal_takes_them_down()
    {
        var empty = LandTradingTests.Empty();
        var start = Start with { Z = 5 };
        var finish = start with { X = 16 };
        var plan = Build(empty.Construction, start, finish);
        Assert.True(plan.Legal, plan.Reason);
        // Ground is 2, so each of the three cells gets piers at z=2..4.
        Assert.Equal(9, plan.ElectedPiers.Length);
        var built = RoadConstruction.Apply(empty.Construction, plan);
        foreach (var cell in plan.Cells)
        {
            var road = built.World.At(cell.Position)!;
            for (var z = 2; z < 5; z++)
            {
                var pier = built.World.At(cell.Position with { Z = z })!;
                Assert.Equal(RailwayVoxelKind.Pier, pier.Kind);
                Assert.Equal(road.OwnerId, pier.SupportedOwnerId);
            }
        }
        // Piers cost nothing of their own; the existing height multiplier prices the route.
        Assert.Equal(plan.Cells.Sum(c => c.Cost), plan.Cost);

        var removal = Remove(built, start, finish);
        Assert.Equal(9, removal.Losses.Count(l => l.Kind == "pier"));
        var gone = RoadConstruction.Apply(built, removal);
        Assert.Empty(gone.World.Voxels);
        Assert.Equal(empty.World.Spatial.Entities.Length, gone.World.Spatial.Entities.Length);

        // Roads on the ground need none.
        Assert.Empty(Build(empty.Construction, Start, finish with { Z = Start.Z }).ElectedPiers);
    }

    [Fact]
    public void A_road_over_an_obstructed_column_needs_a_structure_directly_beneath_it()
    {
        var empty = LandTradingTests.Empty();
        var lower = RoadConstruction.Apply(empty.Construction, Build(empty.Construction, Start, Start with { X = 16 }));
        var floating = Build(lower, Start with { Z = 4 }, Start with { Z = 4, X = 16 });
        Assert.Equal("unsupportedRoad", floating.Reason);
        Assert.Throws<InvalidOperationException>(() => RoadConstruction.Apply(lower, floating));

        var overpass = Build(lower, Start with { Z = 3 }, Start with { Z = 3, X = 16 });
        Assert.True(overpass.Legal, overpass.Reason);
        Assert.Empty(overpass.ElectedPiers);
    }

    [Fact]
    public void Rail_removal_leaves_a_shared_road_standing_on_its_piers_until_the_road_goes()
    {
        var empty = LandTradingTests.Empty();
        var north = new Location(15, 11, 5);
        var south = north with { Y = 13 };
        var rail = GirderRailwayConstruction.Apply(empty.Construction, GirderRailwayConstruction.Preview(empty.World, north, south), Now);
        var piers = rail.World.Voxels.Where(v => v.Kind == RailwayVoxelKind.Pier).Select(v => v.Position).ToArray();
        Assert.NotEmpty(piers);
        var middle = north with { Y = 12 };
        var both = RoadConstruction.Apply(rail, Build(rail, middle with { X = 14 }, middle with { X = 16 }));
        // The shared middle voxel keeps the girder's piers; only the road's two end cells add columns (3 piers each).
        Assert.Equal(piers.Length + 6, both.World.Voxels.Count(v => v.Kind == RailwayVoxelKind.Pier));

        var railGone = GirderRailwayConstruction.Apply(both, GirderRailwayConstruction.Preview(both.World, north, south, removal: true), Now);
        Assert.Null(railGone.World.At(middle)!.Traffic!.Rail);
        Assert.NotNull(railGone.World.At(middle)!.Traffic!.Road);
        Assert.All(piers.Where(q => q.X == middle.X && q.Y == middle.Y),
            q => Assert.Equal(RailwayVoxelKind.Pier, railGone.World.At(q)!.Kind));
        var roadGone = RoadConstruction.Apply(railGone, Remove(railGone, middle with { X = 14 }, middle with { X = 16 }));
        Assert.DoesNotContain(roadGone.World.Voxels, v => v.Kind == RailwayVoxelKind.Pier && v.Position.X == middle.X && v.Position.Y == middle.Y);
    }

    [Theory]
    [InlineData("street", "pavement", 3, "rho-4")]
    [InlineData("street", "shoulder", 0, "rho-5")]
    [InlineData("footpath", "pavement", 3, "rho-6")]
    public void Built_roads_notify_and_removal_reveals_terrain_using_independent_conductivity(
        string major, string sidewalk, int water, string vector)
    {
        using var fixtures = Fixtures();
        var expected = ConductivityVector(fixtures, vector);
        var source = WithRoadStyle(LandTradingTests.Empty(water).Construction, major, sidewalk);
        var p = Start with { X = 15 };
        var terrain = MixedTerrain.Draft(source.World);
        var raise = terrain.Preview(p, "raise");
        Assert.True(raise.Legal, raise.Reason);
        terrain.Apply(raise);
        source = MixedTerrain.Replace(source, terrain.Finish(), Now);
        Assert.Equal(ConductivityVector(fixtures, water == 0 ? "rho-2" : "rho-3"), Rho(source, p));
        var roadStart = Start with { Z = 3 }; // rests on the raised terrain; z=4 would float (ROAD-PIERS)
        var to = roadStart with { X = 16 };
        var built = RoadConstruction.Apply(source, Build(source, roadStart, to));
        Assert.Equal(expected, Rho(built, p));

        // Water alone does not notify. A road edit in a flooded column uses the
        // whole column when notification later occurs, including its terrain.
        var dry = WaterLevel(built, 0);
        Assert.Same(built.World.City!.State.Heat, dry.World.City!.State.Heat);
        var gone = RoadConstruction.Apply(built, Remove(built, roadStart, to));
        Assert.Equal(ConductivityVector(fixtures, water == 0 ? "rho-2" : "rho-3"), Rho(gone, p));
        Assert.Equal(ConductivityVector(fixtures, "rho-2"),
            Rho(RoadConstruction.Apply(dry, Remove(dry, roadStart, to)), p));
    }

    [Fact]
    public void Bundled_crossing_conductivity_feeds_the_scheduled_diffusion_after_save_reopen()
    {
        var seed = LandTradingTests.Empty();
        var p = Start with { X = 15 };
        var road = RoadConstruction.Apply(seed.Construction, Build(seed.Construction, Start, p.Move(Heading.East)));
        var crossing = BuildRail(road, p.Move(Heading.North), p.Move(Heading.South));
        var callback = crossing.World.City!.State.HeatCallback!;
        var state = new MixedSessionState(crossing, seed.Provenance,
            clock: seed.Clock.Capture() with { AbsoluteMinute = callback.DueMinute - 1 },
            random: seed.Random.Capture(), revision: crossing.World.Revision);
        var bytes = SaveCodec.Write(state);
        var reopened = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
        state.AdvanceOneMinute();
        reopened.AdvanceOneMinute();
        Assert.Equal(SaveCodec.Write(state), SaveCodec.Write(reopened));
        var heat = state.World.City!.State.Heat;
        var hv = state.World.Terrain.Space.ToStorage(p);
        // P7-06 source kernel on a uniform 100 field with no gradient.
        Assert.Equal(99.9f, heat.Q[heat.Index(hv.H, hv.V)]);
        Assert.Equal(99f, heat.Q[heat.Index(hv.H, hv.V + 2)]);
    }

    [Fact]
    public void Real_stack_edits_use_the_highest_Traffic_even_when_its_road_is_null()
    {
        using var fixtures = Fixtures();
        var empty = WithRoadStyle(LandTradingTests.Empty(3).Construction, "street", "pavement");
        var p = Start with { X = 15 };
        var to = p.Move(Heading.East);
        var lower = RoadConstruction.Apply(empty, Build(empty, Start, to));
        Assert.Equal(ConductivityVector(fixtures, "rho-4"), Rho(lower, p));
        var girderFrom = new Location(p.X, p.Y - 1, 3);
        var girderTo = girderFrom with { Y = p.Y + 1 };
        var rail = GirderRailwayConstruction.Apply(lower, GirderRailwayConstruction.Preview(lower.World, girderFrom, girderTo), Now);
        Assert.Equal(ConductivityVector(fixtures, "rho-7"), Rho(rail, p));
        var upperFrom = Start with { Z = 3 };
        var upperTo = to with { Z = 3 };
        var upper = RoadConstruction.Apply(rail, Build(rail, upperFrom, upperTo, Profile.City!.Roads[1].Reference));
        Assert.Equal(ConductivityVector(fixtures, "rho-8"), Rho(upper, p));
        var roadDetached = RoadConstruction.Apply(upper, Remove(upper, upperFrom, upperTo));
        Assert.Null(roadDetached.World.At(p with { Z = 3 })!.Traffic!.Road);
        Assert.Equal(ConductivityVector(fixtures, "rho-7"), CityHeat.Conductivity(roadDetached.World, p));
        Assert.Equal(ConductivityVector(fixtures, "rho-8"), Rho(roadDetached, p)); // retained Traffic did not notify
        var railRemoved = GirderRailwayConstruction.Apply(roadDetached,
            GirderRailwayConstruction.Preview(roadDetached.World, girderFrom, girderTo, removal: true), Now);
        Assert.Equal(ConductivityVector(fixtures, "rho-4"), Rho(railRemoved, p));
        var bare = RoadConstruction.Apply(railRemoved, Remove(railRemoved, Start, to));
        Assert.Equal(ConductivityVector(fixtures, "rho-1"), Rho(bare, p));
    }

    // STRETCH-DIAGONAL-ROADS: a diagonal road is a staircase of ordinary corners.
    private static RoadConstructionPlan Diagonal(MixedConstructionState s, Location from, Location to, params Location[] via) =>
        RoadConstruction.Preview(s, from, to, Style.Reference, false, Now, via, diagonal: true);
    private static RoadConstructionPlan RemoveDiagonal(MixedConstructionState s, Location from, Location to) =>
        RoadConstruction.Preview(s, from, to, null, true, Now, diagonal: true);
    private static Dictionary<Location, int> Masks(MixedConstructionState s) =>
        s.World.Voxels.Where(v => v.Traffic?.Road != null).ToDictionary(v => v.Position, v => Mask(v.Traffic!.Road));
    private static Location At(int x, int y) => new(x, y, 2);

    // The web client reads the same table (road-route.test.ts).
    [Fact]
    public void Diagonal_legs_follow_the_table_shared_with_the_client()
    {
        var space = new WorldDimensions(256, 256, 4);
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, "Legs", space, 0, Enumerable.Repeat(new TerrainCell(2), 256 * 256), new(1, []), []);
        var world = new MixedConstructionState(new MixedWorld(Profile, terrain, new(1, []), [], [], city: CityGraph.Empty(Profile.City!, terrain.Space)));
        var origin = terrain.Space.ToLocation(new(128, 128, 2));
        using var table = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Construction/road-legs.json")));
        foreach (var row in table.RootElement.EnumerateArray())
        {
            Location[] Points(string name) => [.. row.GetProperty(name).EnumerateArray()
                .Select(p => origin with { X = origin.X + p[0].GetInt32(), Y = origin.Y + p[1].GetInt32() })];
            var points = Points("points");
            var nodes = Points("nodes");
            var plan = Diagonal(world, origin, points[^1], points[..^1]);
            if (row.TryGetProperty("reason", out var reason)) { Assert.Equal(reason.GetString(), plan.Reason); continue; }
            Assert.True(plan.Legal, $"{row}: {plan.Reason}");
            var expected = new Dictionary<Location, int>();
            var p = origin;
            foreach (var step in row.GetProperty("steps").GetString()!)
            {
                var heading = new Heading("NESW".IndexOf(step) * 2);
                expected[p] = RoadPattern.Attach(expected.GetValueOrDefault(p), heading);
                p = p.Move(heading);
                expected[p] = RoadPattern.Attach(expected.GetValueOrDefault(p), heading.Opposite);
            }
            Assert.Equal(nodes[^1], p);
            Assert.Equal(expected, plan.Cells.ToDictionary(c => c.Position, c => Mask(c.After)));
            // The client sends the nodes it has already snapped.
            var again = Diagonal(world, origin, nodes[^1], nodes[..^1]);
            Assert.Equal(plan.Cells.Select(c => (c.Position, Mask(c.After))), again.Cells.Select(c => (c.Position, Mask(c.After))));
        }
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(-4, 4)]
    [InlineData(4, -4)]
    [InlineData(-4, -4)]
    public void A_diagonal_costs_its_voxels_and_is_removed_from_either_end(int dx, int dy)
    {
        var empty = LandTradingTests.Empty().Construction;
        var (from, to) = (At(16, 14), At(16 + dx, 14 + dy));
        var plan = Diagonal(empty, from, to);
        Assert.True(plan.Legal, plan.Reason);
        Assert.Equal(9, plan.Cells.Length);
        Assert.Equal(9 * RoadConstruction.BuildCellCost(2, 2, 0), plan.Cost);
        Assert.All(plan.Cells[1..^1], c => Assert.Contains(Mask(c.After), new[] { 3, 6, 9, 12 }));
        var built = RoadConstruction.Apply(empty, plan);
        // From its far end the leg would begin the other staircase.
        foreach (var removal in new[] { RemoveDiagonal(built, from, to), RemoveDiagonal(built, to, from) })
        {
            Assert.True(removal.Legal, removal.Reason);
            Assert.Equal(9 * 300_000, removal.Cost);
            Assert.Empty(RoadConstruction.Apply(built, removal).World.Voxels);
        }
        // Without the option the same points make a straight road.
        Assert.All(Build(empty, from, to).Cells, c => Assert.Equal(from.Y, c.Position.Y));
    }

    [Fact]
    public void Removing_a_diagonal_keeps_the_streets_it_crosses_and_meets()
    {
        var empty = LandTradingTests.Empty().Construction;
        var streets = RoadConstruction.Apply(empty, Build(empty, At(10, 10), At(24, 10)));
        streets = RoadConstruction.Apply(streets, Build(streets, At(10, 14), At(24, 14)));
        streets = RoadConstruction.Apply(streets, Build(streets, At(10, 18), At(24, 18)));
        var diagonal = Diagonal(streets, At(12, 10), At(20, 18));
        Assert.True(diagonal.Legal, diagonal.Reason);
        var built = RoadConstruction.Apply(streets, diagonal);
        Assert.NotEqual(Masks(streets), Masks(built));
        // The first leg along X lies in the street, so its connection was there before.
        var removed = Masks(RoadConstruction.Apply(built, RemoveDiagonal(built, At(20, 18), At(12, 10))));
        foreach (var (p, mask) in Masks(streets))
        {
            var shared = diagonal.Cells.Where(c => c.Position == p).ToArray();
            if (shared.Length == 0) Assert.Equal(mask, removed[p]);
            else Assert.True(removed.TryGetValue(p, out var rest) && (rest & ~mask) == 0, $"{p}: {rest}");
        }
        Assert.Equal(Masks(streets).Keys.ToHashSet(), removed.Keys.ToHashSet());
    }

    [Fact]
    public void A_diagonal_is_refused_over_track_at_the_map_edge_and_straight_back()
    {
        var empty = LandTradingTests.Empty().Construction;
        var rail = BuildRail(empty, At(10, 14), At(24, 14));
        Assert.Equal("roadDiagonalTrack", Diagonal(rail, At(14, 12), At(18, 16)).Reason);
        Assert.Equal("roadDiagonalTrack", Diagonal(rail, At(14, 12), At(16, 14)).Reason);
        // A straight section of the same route crosses with gates.
        var crossing = Diagonal(rail, At(20, 20), At(16, 12), At(16, 16));
        Assert.True(crossing.Legal, crossing.Reason);
        Assert.Equal(At(16, 14), Assert.Single(crossing.Cells, c => c.CreatesCrossing).Position);
        // On another level the track is no reason to refuse. There the usual piers carry the road.
        Assert.NotEqual("roadDiagonalTrack", Diagonal(rail, At(14, 12) with { Z = 5 }, At(18, 16) with { Z = 5 }).Reason);
        var raised = Diagonal(empty, At(14, 12) with { Z = 5 }, At(18, 16) with { Z = 5 });
        Assert.True(raised.Legal, raised.Reason);
        Assert.NotEmpty(raised.ElectedPiers);
        // Ballast lies under track and needs no gates.
        var ballast = WithRoadStyle(empty, "railballast", "none");
        var laid = Diagonal(BuildRail(ballast, At(10, 14), At(24, 14)), At(14, 12), At(18, 16));
        Assert.True(laid.Legal, laid.Reason);
        Assert.DoesNotContain(laid.Cells, c => c.CreatesCrossing);

        var space = empty.World.Terrain.Space;
        var corner = Enumerable.Range(0, 40).Select(x => At(x, 16)).First(space.ContainsHorizontal);
        Assert.Equal("outside", Diagonal(empty, corner, corner with { X = corner.X - 3, Y = corner.Y + 3 }).Reason);
        Assert.Equal("roadReversal", Diagonal(empty, At(16, 14), At(15, 13), At(18, 16)).Reason);
        Assert.Equal("invalidInput", RoadConstruction.Preview(empty, At(16, 14), At(20, 18), null, true, Now, [At(18, 16)], diagonal: true).Reason);
    }

    private static MixedConstructionState BuildRail(MixedConstructionState state, Location from, Location to,
        IReadOnlyList<Location>? via = null)
    {
        var quote = NormalRailwayConstruction.PreviewBuild(state.World, from, to, via: via);
        Assert.True(quote.Legal, quote.Reason);
        return NormalRailwayConstruction.Apply(state, quote, Now);
    }

    private static float ConductivityVector(JsonDocument fixtures, string id) =>
        Cases(fixtures, "conductivity").Single(row => row.GetProperty("id").GetString() == id)
            .GetProperty("expected").GetProperty("rho").GetSingle();

    private static float Rho(MixedConstructionState state, Location p)
    {
        var heat = state.World.City!.State.Heat;
        var hv = state.World.Terrain.Space.ToStorage(p);
        return heat.Rho[heat.Index(hv.H, hv.V)];
    }

    private static MixedConstructionState WithRoadStyle(MixedConstructionState state, string major, string sidewalk)
    {
        var world = state.World;
        var city = Profile.City!;
        var roads = city.Roads.SetItem(0, Style with { Style = major, Sidewalk = sidewalk });
        var custom = new CityProfile(city.Packs, city.Bindings, city.Structures, roads, city.Ground);
        var rail = new RailwayProfile(Profile.Terrain, Profile.Bindings, Profile.FleetProfile, Profile.Stations, custom);
        return new(new MixedWorld(rail, world.Terrain, world.Spatial.Capture(), [], [], world.Revision,
            city: new(custom, world.City!.State)), state.Accounts);
    }

    private static MixedConstructionState WaterLevel(MixedConstructionState state, int water)
    {
        var t = state.World.Terrain;
        return MixedTerrain.Replace(state, t.Replace(t.Revision, t.Cells, water, t.Spatial.Capture(), t.Occupants), Now);
    }

    [Fact]
    public async Task Every_registered_style_round_trips_and_stale_or_rejected_quotes_preserve_save_bytes()
    {
        var seed = LandTradingTests.Empty();
        using var host = new SessionHost(new TerrainSessionState(seed.World.Terrain, seed.Provenance),
            "owner", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);
        var initial = await Save(host);
        var observer = new ParticipantContext("viewer", ParticipantRole.Observer);
        host.RegisterParticipant(observer);
        var stale = Query(host, Start, Start with { X = 16 }, Profile.City!.Roads[1].Reference);
        Assert.True(host.PreviewRailway(stale).Legal);
        Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await Send(host, stale, observer)).Code);
        Assert.Equal(initial, await Save(host));
        var styles = Profile.City.Roads;
        Assert.Equal([2, 2, 1, 1, 2], styles.Select(d => d.Lanes));
        for (var i = 0; i < styles.Length; i++)
        {
            var start = Start with { Y = Start.Y + 2*i };
            var q = Query(host, start, start with { X = 16 }, styles[i].Reference);
            var preview = host.PreviewRailway(q);
            Assert.True(preview.Legal, preview.Reason);
            Assert.Equal([2, 10, 8], preview.Cells.Select(c => c.AfterRoad!.Mask));
            Assert.IsType<AcceptedMessage>(await Send(host, q));
        }
        var bytes = await Save(host);
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(host, stale)).Code);
        var forged = Query(host, Start, Start with { X = 16 }, Ref("test:unknown-road"));
        Assert.Equal("unavailableRoadBinding", host.PreviewRailway(forged).Reason);
        Assert.Equal("invalidPlacement", Assert.IsType<RejectedMessage>(await Send(host, forged)).Code);
        Assert.Equal(bytes, await Save(host));
        var reopened = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
        Assert.Equal(styles.Length, reopened.Construction.Accounts.Transactions.Length);
        Assert.All(reopened.Construction.Accounts.Transactions, t => Assert.Equal(900_000, t.Expenditure));
        Assert.Equal(styles.Select(s => s.Reference), reopened.World.Voxels.Select(v => v.Traffic!.Road!.Definition).Distinct());
        using var continuation = new SessionHost(reopened, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var removal = Query(continuation, Start with { X = 16 }, Start, null);
        var quote = continuation.PreviewRailway(removal);
        Assert.Equal([16, 15, 14], quote.Cells.Select(c => c.Position.X));
        Assert.IsType<AcceptedMessage>(await Send(continuation, removal));
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(continuation, removal)).Code);
        Assert.Equal(3*(styles.Length-1), continuation.Snapshot().Mixed!.Voxels.Length);
    }

    [Fact]
    public async Task Quote_rebases_after_an_unrelated_build_and_rejects_a_changed_mask_on_the_same_owner()
    {
        using var host = new SessionHost(LandTradingTests.Empty(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var end = Start with { X = 16 };
        Assert.IsType<AcceptedMessage>(await Send(host, Query(host, Start, end, Style.Reference)));
        var removal = Query(host, Start, end, null);
        Assert.True(host.PreviewRailway(removal).Legal);
        Assert.IsType<AcceptedMessage>(await Send(host, Query(host, Start with { Y = 14 }, end with { Y = 14 }, Style.Reference)));
        Assert.IsType<AcceptedMessage>(await Send(host, removal));
        Assert.IsType<AcceptedMessage>(await Send(host, Query(host, Start, end, Style.Reference)));

        var oldRemoval = Query(host, Start, end, null);
        var before = host.PreviewRailway(oldRemoval);
        var middle = before.Cells[1].Position;
        var ownerId = host.Snapshot().Mixed!.Voxels.Single(v => v.Position == middle).OwnerId;
        var branch = Query(host, new(15, 11, 2), new(15, 13, 2), Profile.City!.Roads[1].Reference);
        Assert.IsType<AcceptedMessage>(await Send(host, branch));
        Assert.Equal(ownerId, host.Snapshot().Mixed!.Voxels.Single(v => v.Position == middle).OwnerId);
        var changed = host.PreviewRailway(Query(host, Start, end, null));
        Assert.Equal(before.Cost, changed.Cost);
        Assert.Equal(5, changed.Cells[1].AfterRoad!.Mask);
        var built = await Save(host);
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(host, oldRemoval)).Code);
        Assert.Equal(built, await Save(host));
    }

    [Fact]
    public async Task The_bundled_road_extensions_are_the_original_cars_and_an_unbound_declaration_fails_closed()
    {
        var city = Profile.City!;
        var catalog = PreparedContentCatalog.Bundled;
        Assert.Equal(["roadAccessory", "DummyCar"], city.RoadExtensions.Select(e => e.SourceType));
        Assert.Empty(city.RoadExtensions[0].Definitions);
        Assert.DoesNotContain(catalog.Definitions, d => d.Type == "roadAccessory");
        // STRETCH-ROAD-CARS: the port-original set supplies every DummyCar.
        Assert.Equal(28, city.RoadExtensions[1].Definitions.Length);
        Assert.All(catalog.Definitions.Where(d => d.Type == "DummyCar"), d => Assert.Equal("online.freetrain.road.cars", d.PluginId));

        // A declared instance without its state binding, or an invalid extension registration, fails closed instead of becoming an inert control.
        var instance = new PreparedDefinition("{test-road-accessory}", "test.road.accessory", "roadAccessory",
            catalog.Definitions[0].Declaration);
        var declared = CityProfiles.RoadExtensions(catalog.PackId, catalog.Definitions.Add(instance));
        Assert.Equal("{test-road-accessory}", Assert.Single(declared[0].Definitions).ContributionId);
        Assert.Throws<ArgumentException>(() => new RailwayProfile(Profile.Terrain, Profile.Bindings, Profile.FleetProfile, Profile.Stations,
            new CityProfile(city.Packs, city.Bindings, city.Structures, city.Roads, city.Ground, declared)));
        Assert.Throws<ArgumentException>(() => new CityProfile(city.Packs, city.Bindings, city.Structures, city.Roads, city.Ground,
            [city.RoadExtensions[0], city.RoadExtensions[0]]));
        Assert.Throws<ArgumentException>(() => new CityProfile(city.Packs, city.Bindings, city.Structures, city.Roads, city.Ground,
            [new CityRoadExtension("unknown", [])]));

        // The shared Traffic accessory slot admits poles, crossings and bound cars, never an unbound/retired ID.
        var state = LandTradingTests.Empty();
        foreach (var retiredId in new[] { "{782BAFD9-2698-4C0E-C477-FFEA0F7D1B8A}", "{3773CA2C-11B5-4DCC-C477-2296E9EBEBA7}",
            "{0A73F9C6-BDCC-43DF-C477-E28B76058E8C}", "{BFC035E9-8B0E-41D6-C477-72F99D820290}" })
        {
            var voxel = new RailwayVoxel(Start, 1, RailwayVoxelKind.Traffic,
                new(Road: new(Style.Reference, CityRoadDefinition.Edges(5)), Accessory: new(Ref(retiredId))));
            Assert.ThrowsAny<ArgumentException>(() => new MixedWorld(Profile, state.World.Terrain,
                new(2, [TrafficOwner(Start, 1)]), [voxel], [], city: state.World.City));
        }

        using var host = new SessionHost(LandTradingTests.Empty(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var bytes = await Save(host);
        foreach (var retiredId in new[] { "{3773CA2C-11B5-4DCC-C477-2296E9EBEBA7}", "{BFC035E9-8B0E-41D6-C477-72F99D820290}" })
        {
            var forged = Query(host, Start, Start with { X = 16 }, Ref(retiredId));
            Assert.Equal("unavailableRoadBinding", host.PreviewRailway(forged).Reason);
            Assert.Equal("invalidPlacement", Assert.IsType<RejectedMessage>(await Send(host, forged)).Code);
        }
        Assert.Equal(bytes, await Save(host));
    }

    private static RailwayQuery Query(SessionHost host, Location from, Location to, DefinitionReference? d)
    {
        var s = host.Snapshot();
        return new(s.WorldEpoch, s.Mixed?.GeometryRevision ?? s.Terrain!.GeometryRevision, s.ContentVersion,
            new(from.X, from.Y, from.Z), new(to.X, to.Y, to.Z), d == null ? "remove" : "lay", "source",
            Infrastructure: "road", ExpectedMinute: s.Tick, RoadDefinition: d == null ? null : new(d.PackId, d.ContributionId, d.RecipeId));
    }
    private static async Task<WireMessage> Send(SessionHost host, RailwayQuery q, ParticipantContext? participant = null)
    {
        var result = host.Enqueue(participant ?? new("owner"), new(Guid.NewGuid().ToString(), host.WorldEpoch, new EditRailwayCommand(q)));
        host.Pump(0);
        return await result;
    }
    private static async Task<byte[]> Save(SessionHost host)
    {
        var result = host.CaptureSave();
        host.Pump(0);
        return await result;
    }
}
