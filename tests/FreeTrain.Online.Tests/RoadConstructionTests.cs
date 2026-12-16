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
    public void A_real_platform_center_blocks_the_road_but_a_straight_yard_keeps_its_rail_and_crossing()
    {
        var seed = LandTradingTests.Empty();
        var p = Start with { X = 15 };
        var end = p.Move(Heading.East);
        var platform = WidePlatformConstruction.Preview(seed.World, p, Heading.South, 2, false);
        Assert.True(platform.Legal, platform.Reason);
        var wide = WidePlatformConstruction.Commit(seed, platform);
        Assert.Equal("obstacle", Build(wide.Construction, Start.Move(Heading.West), end).Reason);

        var thin = ThinPlatformConstruction.Preview(seed.World, p, Heading.South, 2, true);
        Assert.True(thin.Legal, thin.Reason);
        var yard = ThinPlatformConstruction.Commit(seed, thin).Construction;
        var build = Build(yard, Start, end);
        Assert.True(build.Cells.Single(c => c.Position == p).CreatesCrossing);
        var crossing = RoadConstruction.Apply(yard, build);
        var before = yard.World.At(p)!;
        Assert.Equal(before.OwnerId, crossing.World.At(p)!.OwnerId);
        Assert.Equal(before.Traffic!.Platform, crossing.World.At(p)!.Traffic!.Platform);
        var railRemoval = NormalRailwayConstruction.PreviewRemoval(crossing.World, p, p.Move(Heading.South));
        Assert.Equal("platformDependency", railRemoval.Reason);
        var removeRoad = RoadConstruction.Apply(crossing, Remove(crossing, Start, end));
        Assert.Equal(before, removeRoad.World.At(p));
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
        var roadStart = Start with { Z = 4 };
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
        var girderFrom = new Location(p.X, p.Y - 1, 4);
        var girderTo = girderFrom with { Y = p.Y + 1 };
        var rail = GirderRailwayConstruction.Apply(lower, GirderRailwayConstruction.Preview(lower.World, girderFrom, girderTo), Now);
        Assert.Equal(ConductivityVector(fixtures, "rho-7"), Rho(rail, p));
        var upperFrom = Start with { Z = 4 };
        var upperTo = to with { Z = 4 };
        var upper = RoadConstruction.Apply(rail, Build(rail, upperFrom, upperTo, Profile.City!.Roads[1].Reference));
        Assert.Equal(ConductivityVector(fixtures, "rho-8"), Rho(upper, p));
        var roadDetached = RoadConstruction.Apply(upper, Remove(upper, upperFrom, upperTo));
        Assert.Null(roadDetached.World.At(p with { Z = 4 })!.Traffic!.Road);
        Assert.Equal(ConductivityVector(fixtures, "rho-7"), CityHeat.Conductivity(roadDetached.World, p));
        Assert.Equal(ConductivityVector(fixtures, "rho-8"), Rho(roadDetached, p)); // retained Traffic did not notify
        var railRemoved = GirderRailwayConstruction.Apply(roadDetached,
            GirderRailwayConstruction.Preview(roadDetached.World, girderFrom, girderTo, removal: true), Now);
        Assert.Equal(ConductivityVector(fixtures, "rho-4"), Rho(railRemoved, p));
        var bare = RoadConstruction.Apply(railRemoved, Remove(railRemoved, Start, to));
        Assert.Equal(ConductivityVector(fixtures, "rho-1"), Rho(bare, p));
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
        Assert.Equal([2, 2, 1], styles.Select(d => d.Lanes));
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
        Assert.Equal(3, reopened.Construction.Accounts.Transactions.Length);
        Assert.All(reopened.Construction.Accounts.Transactions, t => Assert.Equal(900_000, t.Expenditure));
        Assert.Equal(styles.Select(s => s.Reference), reopened.World.Voxels.Select(v => v.Traffic!.Road!.Definition).Distinct());
        using var continuation = new SessionHost(reopened, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var removal = Query(continuation, Start with { X = 16 }, Start, null);
        var quote = continuation.PreviewRailway(removal);
        Assert.Equal([16, 15, 14], quote.Cells.Select(c => c.Position.X));
        Assert.IsType<AcceptedMessage>(await Send(continuation, removal));
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(continuation, removal)).Code);
        Assert.Equal(6, continuation.Snapshot().Mixed!.Voxels.Length);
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
    public async Task Road_extension_factories_bind_original_cars_only_and_admit_no_traffic_accessory_or_road_command()
    {
        var city = Profile.City!;
        var catalog = PreparedContentCatalog.Bundled;
        Assert.Equal(["roadAccessory", "DummyCar"], city.RoadExtensions.Select(e => e.SourceType));
        Assert.Equal(["{782BAFD9-2698-4C0E-C477-FFEA0F7D1B8A}", "{0A73F9C6-BDCC-43DF-C477-E28B76058E8C}"],
            city.RoadExtensions.Select(e => e.FactoryId));
        Assert.Equal(["{3773CA2C-11B5-4DCC-C477-2296E9EBEBA7}", "{BFC035E9-8B0E-41D6-C477-72F99D820290}"],
            city.RoadExtensions.Select(e => e.Menu.ContributionId));
        Assert.All(city.RoadExtensions, e => Assert.Equal("menu", city.Bindings.Single(b => b.Reference == e.Menu).SourceType));
        Assert.Empty(city.RoadExtensions[0].Definitions);
        Assert.DoesNotContain(catalog.Definitions, d => d.Type == "roadAccessory");
        // STRETCH-ROAD-CARS: the port-original set supplies every DummyCar.
        Assert.Equal(28, city.RoadExtensions[1].Definitions.Length);
        Assert.All(catalog.Definitions.Where(d => d.Type == "DummyCar"), d => Assert.Equal("freetrain.online.road.cars", d.PluginId));

        // A declared instance or changed registration fails closed instead of becoming an inert control.
        var instance = new PreparedDefinition("{test-road-accessory}", "jp.co.tripod.chiname.lib", "roadAccessory",
            catalog.Factories.Single(f => f.Id == city.RoadExtensions[0].FactoryId).Declaration);
        var declared = CityProfiles.RoadExtensions(catalog.PackId, catalog.Factories, catalog.Definitions.Add(instance));
        Assert.Equal("{test-road-accessory}", Assert.Single(declared[0].Definitions).ContributionId);
        Assert.Throws<ArgumentException>(() => new CityProfile(city.Packs, city.Bindings, city.Structures, city.Roads, city.Ground, declared));
        Assert.Throws<ArgumentException>(() => CityProfiles.RoadExtensions(catalog.PackId,
            catalog.Factories.Where(f => f.Id != city.RoadExtensions[1].FactoryId), catalog.Definitions));
        Assert.Throws<ArgumentException>(() => new CityProfile(city.Packs, city.Bindings, city.Structures, city.Roads, city.Ground,
            [city.RoadExtensions[0], city.RoadExtensions[0]]));
        Assert.Throws<ArgumentException>(() => new CityProfile(city.Packs, city.Bindings, city.Structures, city.Roads, city.Ground,
            [city.RoadExtensions[0] with { Menu = Style.Reference }]));

        // The shared Traffic accessory slot admits poles, crossings and bound cars, never a menu or factory.
        var state = LandTradingTests.Empty();
        foreach (var e in city.RoadExtensions)
            foreach (var definition in new[] { e.Menu, Ref(e.FactoryId) })
            {
                var voxel = new RailwayVoxel(Start, 1, RailwayVoxelKind.Traffic,
                    new(Road: new(Style.Reference, CityRoadDefinition.Edges(5)), Accessory: new(definition)));
                Assert.ThrowsAny<ArgumentException>(() => new MixedWorld(Profile, state.World.Terrain,
                    new(2, [TrafficOwner(Start, 1)]), [voxel], [], city: state.World.City));
            }

        using var host = new SessionHost(LandTradingTests.Empty(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var bytes = await Save(host);
        foreach (var e in city.RoadExtensions)
        {
            var forged = Query(host, Start, Start with { X = 16 }, e.Menu);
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
