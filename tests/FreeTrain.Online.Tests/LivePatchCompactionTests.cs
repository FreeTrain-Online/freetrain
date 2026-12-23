using System.Text.Json;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using Xunit;

namespace FreeTrain.Online.Tests;

// Protocol 20: what a running train and a stock update put on the wire. The browser
// decodes the same publications in web/tests/live-patch.test.ts.
public class LivePatchCompactionTests
{
    private static readonly JsonSerializerOptions Json = WireJson.CreateOptions();
    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, Json);
    private static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(Encode(value), Json)!;
    private static readonly string directory = Path.Combine(AppContext.BaseDirectory, "TrainMove");

    // Eight minutes of the moving fleet: several committed moves in one publication.
    private static async Task<(SnapshotMessage Before, SnapshotMessage After)> Moves()
    {
        using var host = SessionComposition.CreateSavedHost(File.ReadAllBytes(Path.Combine(directory, "moving-fleet-v16.json")));
        var run = host.Enqueue(new("operator-1"), new("run", host.WorldEpoch, new RunCommand()));
        host.Pump(); Assert.IsType<AcceptedMessage>(await run);
        host.Pump(8); // past the stock market's opening minute
        var before = host.LiveSnapshot();
        host.Pump(8);
        return (before, host.LiveSnapshot());
    }

    [Fact]
    public async Task Train_moves_send_poses_and_revisions_instead_of_rows()
    {
        var (before, after) = await Moves();
        var delta = StateDifference.Between(before, after);
        var fleet = delta.MixedPatch!.Fleet!.Changes!;
        Assert.Null(fleet.Trains);
        var move = Assert.Single(fleet.Moves!);
        var (old, now) = (before.LiveMixed!.Fleet!.Trains.Single(t => t.Id == move.Id), after.LiveMixed!.Fleet!.Trains.Single(t => t.Id == move.Id));
        Assert.Equal(now.Revision, move.Revision);
        Assert.Equal(now.MoveCount, move.MoveCount);
        Assert.Null(move.Forwarding);
        Assert.Equal(now.Cars.Select((c, i) => new[] { (int)(c.Revision - old.Cars[i].Revision), c.State.Location!.X, c.State.Location.Y, c.State.Location.Z, c.State.Heading!.Value }), move.Cars!);
        // Cars change voxels and revise their owners; neither needs a complete row.
        Assert.NotEqual(Encode(before.LiveMixed.Voxels), Encode(after.LiveMixed.Voxels));
        Assert.Null(delta.MixedPatch.Voxels);
        Assert.Empty(delta.Entities!);
        var revised = after.Entities!.Zip(before.Entities!).Where(p => p.First.Revision != p.Second.Revision).Select(p => p.First).ToArray();
        Assert.Equal(revised.Select(e => e.Id), delta.EntityRevisions!.Ids);
        Assert.Equal(revised.Select(e => e.Revision), delta.EntityRevisions.Revisions);
        Assert.NotEmpty(delta.TrainMotion!.Steps);

        if (Environment.GetEnvironmentVariable("FREETRAIN_TRAIN_MOVE_OUTPUT") is {} path)
        {
            File.WriteAllText(path + ".before.json", Encode<WireMessage>(before));
            File.WriteAllText(path + ".delta.json", Encode<WireMessage>(delta));
            File.WriteAllText(path + ".snapshot.json", Encode<WireMessage>(after));
        }
        // The committed web fixtures are exactly these deterministic publications.
        Assert.Equal(File.ReadAllText(Path.Combine(directory, "train-move.before.json")), Encode<WireMessage>(before));
        Assert.Equal(File.ReadAllText(Path.Combine(directory, "train-move.delta.json")), Encode<WireMessage>(delta));
        Assert.Equal(File.ReadAllText(Path.Combine(directory, "train-move.snapshot.json")), Encode<WireMessage>(after));
    }

    [Fact]
    public async Task Changes_a_move_cannot_express_stay_complete_rows()
    {
        var (before, after) = await Moves();
        DeltaMessage Edit(Func<FleetTrainRead, FleetTrainRead> edit)
        {
            var fleet = after.LiveMixed!.Fleet!;
            return StateDifference.Between(before, after with { LiveMixed = after.LiveMixed with { Fleet = fleet with { Trains = fleet.Trains.Select(edit).ToArray() } } });
        }
        FleetPoseRead Outside(FleetPoseRead state) => state with { Kind = "outside", Countdown = 7 };
        foreach (var complete in new Func<FleetTrainRead, FleetTrainRead>[]
        {
            t => t with { Name = t.Name + "!" },
            t => t with { GroupId = t.GroupId + 1 },
            t => t with { IsReversed = !t.IsReversed },
            t => t with { Cars = t.Cars.Reverse().ToArray() },
            t => t with { Cars = t.Cars.Select(c => c with { State = new("unplaced", null, null, null) }).ToArray() },
        })
        {
            var fleet = Edit(complete).MixedPatch!.Fleet!.Changes!;
            Assert.Null(fleet.Moves);
            Assert.NotEmpty(fleet.Trains!.Upsert!);
        }
        var outside = Edit(t => t with { Cars = [t.Cars[0] with { State = Outside(t.Cars[0].State) }, .. t.Cars[1..]] });
        var cars = Assert.Single(outside.MixedPatch!.Fleet!.Changes!.Moves!).Cars!;
        Assert.Equal(6, cars[0].Length);
        Assert.Equal(7, cars[0][5]);

        // A voxel that changed besides its car is a complete row, car included.
        var index = Array.FindIndex(after.LiveMixed!.Voxels, v => v.Traffic?.Car != null);
        var voxels = after.LiveMixed.Voxels.ToArray();
        voxels[index] = voxels[index] with { DrawGroundAbove = !voxels[index].DrawGroundAbove };
        var edited = StateDifference.Between(before, after with { LiveMixed = after.LiveMixed with { Voxels = voxels } });
        Assert.Equal(voxels[index], Assert.Single(edited.MixedPatch!.Voxels!.Upsert!));
        // Without a fleet on both sides nothing else would place the car.
        var bare = StateDifference.Between(before with { LiveMixed = before.LiveMixed! with { Fleet = null } },
            after with { LiveMixed = after.LiveMixed with { Fleet = null } });
        Assert.NotEmpty(bare.MixedPatch!.Voxels!.Upsert!);

        // An entity that changed besides its revision is a complete row too.
        var entity = after.Entities!.Single(e => e.Id == edited.EntityRevisions!.Ids[0]);
        var entities = after.Entities!.Select(e => e.Id == entity.Id ? e with { Owned = !e.Owned } : e).ToArray();
        var owned = StateDifference.Between(before, after with { Entities = entities });
        Assert.Equal(entity.Id, Assert.Single(owned.Entities!).Id);
        Assert.DoesNotContain(entity.Id, owned.EntityRevisions!.Ids);
    }

    [Fact]
    public void Stock_updates_name_changed_members_only()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Economy/economy-v16.json.before.json");
        var before = (SnapshotMessage)JsonSerializer.Deserialize<WireMessage>(File.ReadAllText(path), Json)!;
        var stocks = before.LiveMixed!.Economy!.Stocks!;
        LiveStockChanges? Change(Func<StockMarketRead, StockMarketRead> edit)
        {
            var next = Copy(before);
            next = next with { LiveMixed = next.LiveMixed! with { Economy = next.LiveMixed.Economy! with { Stocks = edit(next.LiveMixed.Economy.Stocks!) } } };
            return StateDifference.Between(before, next).MixedPatch!.Economy?.Changes!.Stocks!.Changes;
        }
        StockMarketRead First(StockMarketRead s, Func<StockCompanyRead, StockCompanyRead> edit) => s with { Companies = [edit(s.Companies[0]), .. s.Companies[1..]] };
        Assert.Null(Change(s => s));
        var id = stocks.Companies[0].Id;
        var price = Change(s => First(s, c => c with { Price = c.Price + 1 }))!;
        Assert.Equal(new LiveStockCompanyRead(id, Price: stocks.Companies[0].Price + 1), Assert.Single(price.Companies!.Upsert!));
        Assert.Equal(new LiveStockChanges(Companies: price.Companies), price);
        var daily = Change(s => First(s, c => c with { Daily = [.. c.Daily[1..], c.Today with { End = c.Today.End + 1 }] }))!;
        var row = Assert.Single(daily.Companies!.Upsert!);
        Assert.Equal(StockMarketCompanyLog, row.Daily!.Length);
        Assert.Null(row.Monthly); Assert.Null(row.Today); Assert.Null(row.Price);
        // 0 and -0 are distinct wire values.
        Assert.Equal(double.NegativeZero, Assert.Single(Change(s => First(s, c => c with { Dividend = double.NegativeZero }))!.Companies!.Upsert!).Dividend);
        // A new company has no predecessor to reuse.
        var added = Assert.Single(Change(s => s with { Companies = [.. s.Companies, s.Companies[0] with { Id = "new" }] })!.Companies!.Upsert!);
        Assert.Equal(stocks.Companies[0].Capital, added.Capital);
        Assert.Equal(StockMarketCompanyLog, added.Monthly!.Length);
    }
    private const int StockMarketCompanyLog = FreeTrain.Online.Simulation.StockMarketCompany.LogLength;

    [Fact]
    public async Task Rescheduling_never_lists_the_queue_order()
    {
        var (before, after) = await Moves();
        var queue = StateDifference.Between(before, after).MixedPatch!.Queue!.Changes!;
        Assert.NotEmpty(queue.Pending!.Upsert!);
        Assert.Null(queue.Pending.Order);
        Assert.Equal(after.LiveMixed!.Queue!.Pending.OrderBy(a => a.DueMinute).ThenBy(a => a.Order), after.LiveMixed.Queue.Pending);
    }
}
