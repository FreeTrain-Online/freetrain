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
