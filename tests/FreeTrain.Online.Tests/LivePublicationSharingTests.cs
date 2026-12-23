using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using Xunit;

namespace FreeTrain.Online.Tests;

// Live publications share the wire rows of unchanged domain rows, and the
// differences compare rows structurally instead of by their JSON.
public class LivePublicationSharingTests
{
    private static readonly JsonSerializerOptions Json = WireJson.CreateOptions();
    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, Json);
    private static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, Json), Json)!;

    private static async Task<(SnapshotMessage Before, SnapshotMessage After)> TrainMove()
    {
        var host = new SessionHost(BackendPerformanceFixture.Open("small"), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var run = host.Enqueue(new("owner"), new("run", host.WorldEpoch, new RunCommand()));
        host.Pump();
        Assert.IsType<AcceptedMessage>(await run);
        for (var minute = 0; minute < 240; minute++)
        {
            var before = host.LiveSnapshot();
            host.Pump(1);
            var after = host.LiveSnapshot();
            if (!before.LiveMixed!.Voxels.SequenceEqual(after.LiveMixed!.Voxels, ReferenceEqualityComparer.Instance)) return (before, after);
        }
        throw new InvalidOperationException("No train moved.");
    }

    [Fact]
    public async Task Train_moves_share_unchanged_rows_and_differ_exactly_as_fresh_copies()
    {
        var (before, after) = await TrainMove();
        var voxels = before.LiveMixed!.Voxels.Zip(after.LiveMixed!.Voxels).ToArray();
        Assert.Contains(voxels, p => ReferenceEquals(p.First, p.Second));
        // A row is rebuilt only when its domain row changed.
        Assert.All(voxels.Where(p => !ReferenceEquals(p.First, p.Second)), p => Assert.NotEqual(Encode(p.First), Encode(p.Second)));
        var trains = before.LiveMixed.Fleet!.Trains.Zip(after.LiveMixed.Fleet!.Trains).ToArray();
        Assert.Contains(trains, p => !ReferenceEquals(p.First, p.Second));
        Assert.Contains(before.Entities!.Zip(after.Entities!), p => ReferenceEquals(p.First, p.Second));

        var delta = StateDifference.Between(before, after);
        // The fleet moves carry the cars, so no voxel or complete entity row is sent.
        Assert.NotEmpty(delta.MixedPatch!.Fleet!.Changes!.Moves!);
        Assert.Null(delta.MixedPatch.Fleet.Changes.Trains);
        Assert.Null(delta.MixedPatch.Voxels);
        Assert.NotEmpty(delta.EntityRevisions!.Ids);
        // Copies share nothing, so every row goes through structural comparison.
        Assert.Equal(Encode<WireMessage>(StateDifference.Between(Copy(before), Copy(after))), Encode<WireMessage>(delta));
        Assert.Equal(Encode<WireMessage>(StateDifference.Between(Copy(before), Copy(before))), Encode<WireMessage>(StateDifference.Between(before, before)));
    }

    [Fact]
    public void Public_reads_own_their_rows()
    {
        var state = BackendPerformanceFixture.Open("small");
        var live = MixedWire.LiveSnapshot(state, 1).LiveMixed!;
        var read = MixedWire.Read(state.Construction);
        Assert.NotSame(live.Voxels[0], read.Voxels[0]);
        Assert.NotSame(live.Fleet!.Trains[0], read.Fleet!.Trains[0]);
        var railway = MixedWire.RailwayEntities(state.World)[0];
        Assert.NotSame(MixedWire.LiveSnapshot(state, 1).Entities!.Single(e => e.Id == railway.Id), railway);
        var car = live.Fleet.Trains[0].Cars[0];
        read.Fleet.Trains[0].Cars[0] = car with { Id = car.Id + 1 };
        Assert.Same(car, MixedWire.LiveSnapshot(state, 1).LiveMixed!.Fleet!.Trains[0].Cars[0]);
    }

    [Fact]
    public void Structural_equality_compares_arrays_by_value_and_floats_by_bits()
    {
        SpeedLimitsRead Limits(int z) => new([new(1, 2, z)], [], []);
        Assert.NotEqual(Limits(3), Limits(3)); // record equality compares arrays by reference
        Assert.True(WireEquality.Equal(Limits(3), Limits(3)));
        Assert.False(WireEquality.Equal(Limits(3), Limits(4)));
        Assert.False(WireEquality.Equal(Limits(3), new SpeedLimitsRead([new(1, 2, 3)], [new(0, 0, 0)], [])));
        Assert.False(WireEquality.Equal(Limits(3), null));

        // 0 and -0 are equal numbers but distinct JSON values.
        var zero = new StockTrendRead(1, 2, 3, 0.0, 4);
        var negative = zero with { Velocity = -0.0 };
        Assert.Equal(zero, negative);
        Assert.NotEqual(Encode(zero), Encode(negative));
        Assert.False(WireEquality.Equal(zero, negative));

        var pose = new FleetPoseRead("outside", new(1, 2, 3), 2, null);
        Assert.True(WireEquality.Equal(pose, pose with { Location = new(1, 2, 3) }));
        Assert.False(WireEquality.Equal(pose, pose with { Countdown = 0 }));
    }

    [Fact]
    public async Task Structural_equality_agrees_with_the_wire_encoding_of_published_rows()
    {
        var (before, after) = await TrainMove();
        void Check<T>(IEnumerable<T> rows) where T : class
        {
            var list = rows.ToArray();
            Assert.NotEmpty(list);
            for (var i = 0; i < list.Length; i++)
            {
                Assert.True(WireEquality.Equal(list[i], Copy(list[i])));
                var other = list[(i + 1) % list.Length];
                Assert.Equal(Encode(list[i]) == Encode(other), WireEquality.Equal(list[i], other));
            }
        }
        Check(before.LiveMixed!.Voxels.Concat(after.LiveMixed!.Voxels));
        Check(before.Entities!.Concat(after.Entities!));
        Check(before.LiveMixed.Fleet!.Trains.Concat(after.LiveMixed.Fleet!.Trains));
        Check(before.LiveMixed.StationGraph!.Buildings.Concat(after.LiveMixed.StationGraph!.Buildings));
        Check(before.LiveMixed.StationGraph.Platforms.Concat(after.LiveMixed.StationGraph.Platforms));
    }
}
