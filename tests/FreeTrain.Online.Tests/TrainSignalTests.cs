using System.Collections.Immutable;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// STRETCH-TRAIN-SIGNALS: signals that hold a train. The layouts are literal track; signals, trains and
// edits go through the game's own operations.
public partial class FleetMovementTests
{
    const string BlockSystem = "{3FCB1229-C7F2-4CF4-A1E6-AC27636CAFA0}", PassMonitor = "{39356D8C-87AB-479B-AD30-4F46892D6DFE}",
        MonitoringPoint = "{6295C4D1-899D-4CB4-BCF6-BE9DFCA840BC}";
    // The layouts below count from here, well inside the slanted edges of a map of 64 by 128.
    static Location At(int x, int y) => new(x + 20, y + 54, 2);
    static MixedWorld Ground() => Empty(width: 64, height: 128);
    static readonly TrainOperationalState Held = TrainOperationalState.StoppingAtSignal;

    static MixedWorld Track(MixedWorld w, IEnumerable<(Location At, int Pattern)> track)
    {
        var id = w.Spatial.NextEntityId; var entities = w.Spatial.Entities.ToBuilder(); var voxels = w.Voxels.ToBuilder();
        foreach (var (p, pattern) in track)
        {
            var binding = w.Profile.Bindings.Single(b => b.Handler == (pattern < 12 ? RailwayHandler.Normal : RailwayHandler.Junction) && b.Variant == pattern);
            entities.Add(new(id, 0, w.Profile.TrafficOwner, p, new([new(new(0, 0, 0), true)]), true, false, 0));
            voxels.Add(new(p, id++, RailwayVoxelKind.Traffic, new(new(binding.Reference, pattern))));
        }
        return new(w.Profile, w.Terrain, new(id, entities.ToImmutable()), voxels, w.Slopes, w.Revision, fleet: w.Fleet);
    }

    static MixedWorld Signal(MixedWorld w, Location p, int direction, string type)
    {
        var plan = SignalRailwayConstruction.Preview(w, p, type, direction);
        Assert.True(plan.Legal, plan.Reason);
        return SignalRailwayConstruction.Apply(new(w), plan, new(100)).World;
    }

    // A single-track line from west to east with dead ends. Each loop has an eastbound track, straight
    // on from the west, and a westbound one two voxels to the south, straight on from the east.
    //   ====J-----------E\            E: signal for eastbound trains, W: for westbound ones
    //        \W-----------J====       J: junction
    const int LoopTrack = 6, Between = 5;
    static Location East(int loop) => At(8 + loop * (LoopTrack + 4 + Between) + LoopTrack, 10 + 2 * loop);
    static Location West(int loop) => At(8 + loop * (LoopTrack + 4 + Between) + 3, 12 + 2 * loop);
    static MixedWorld Loops(int loops, string? type = BlockSystem)
    {
        var track = new List<(Location, int)>(); var x = 3; var y = 10;
        void Straight(int from, int to, int row) { for (var i = from; i <= to; i++) track.Add((At(i, row), 4)); }
        for (var n = 0; n < loops; n++)
        {
            var west = 8 + n * (LoopTrack + 4 + Between); var east = west + LoopTrack + 3;
            Straight(x, west - 1, y);
            track.Add((At(west, y), 23)); Straight(west + 1, west + LoopTrack, y);
            track.Add((At(west + LoopTrack + 1, y), 6)); track.Add((At(west + LoopTrack + 2, y + 1), 7));
            track.Add((At(east, y + 2), 15)); Straight(west + 3, east - 1, y + 2);
            track.Add((At(west + 2, y + 2), 5)); track.Add((At(west + 1, y + 1), 7));
            x = east + 1; y += 2;
        }
        Straight(x, x + Between - 1, y);
        var w = Track(Ground(), track);
        for (var n = 0; n < loops && type != null; n++) w = Signal(Signal(w, East(n), 2, type), West(n), 6, type);
        return w;
    }

    // A train standing at a signal, its first car on the signal's voxel.
    static MixedSessionState Stand(MixedSessionState s, int index, Location signal, int direction)
    {
        var train = s.Fleet!.Trains[index]; var back = new Heading(direction).Opposite; var tail = signal;
        for (var n = 1; n < train.Cars.Length; n++) tail = tail.Move(back);
        // The game places a train by its last car, facing east or south; a reversed one turns in place.
        foreach (var (at, reverse) in new[] { (tail, false), (signal, true) })
        {
            FleetDeploymentPlan plan;
            try { plan = FleetDeployment.PreviewPlacement(s, train.Id, at, reverse); }
            catch (InvalidOperationException) { continue; }
            var next = FleetDeployment.Commit(s, plan);
            if (next.Fleet!.Train(train.Id).Head.State is FleetCarState.Inside head && head == new FleetCarState.Inside(signal, new(direction))) return next;
        }
        throw new InvalidOperationException("The train does not fit.");
    }
    static FleetTrain Train(MixedSessionState s, int index) => s.Fleet!.Trains[index];
    static Location Head(MixedSessionState s, int index) => ((FleetCarState.Inside)Train(s, index).Head.State).Location;

    // Runs a line, saving and reopening it at uneven intervals, and returns the voxels each train moved per day.
    static int[][] RunLine(ref MixedSessionState s, int days, out int emergencies, out int held)
    {
        var moved = new int[days][]; emergencies = held = 0;
        for (var day = 0; day < days; day++)
        {
            var start = s.Fleet!.Trains.Select(t => t.MoveCount).ToArray();
            for (var minute = 0; minute < 1440; minute++)
            {
                s.AdvanceOneMinute();
                emergencies += s.Fleet!.Trains.Count(t => t.State == Blocked);
                held += s.Fleet.Trains.Count(t => t.State == Held);
                if (minute % 311 != 0) continue;
                var bytes = SaveCodec.Write(s); var reopened = Restore(bytes);
                Assert.Equal(bytes, SaveCodec.Write(reopened));
                for (var n = 0; n < 7; n++) { s.AdvanceOneMinute(); reopened.AdvanceOneMinute(); minute++; }
                Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(reopened));
                s = reopened;
            }
            moved[day] = s.Fleet!.Trains.Select((t, n) => t.MoveCount - start[n]).ToArray();
        }
        AssertOccupancy(s);
        return moved;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Two_trains_share_one_loop_for_days(int cars)
    {
        var s = Purchase(Loops(1), cars, 2);
        s = Stand(Stand(s, 0, East(0), 2), 1, West(0), 6);
        var moved = RunLine(ref s, 3, out var emergencies, out var held);
        Assert.Equal(0, emergencies);
        Assert.True(held > 100);
        // Both keep going, day after day.
        Assert.All(moved, day => Assert.All(day, n => Assert.True(n > 100, $"{n} voxels")));
    }

    [Fact]
    public void Four_trains_share_three_loops_for_days()
    {
        var s = Purchase(Loops(3), 2, 4);
        s = Stand(Stand(Stand(Stand(s, 0, East(0), 2), 1, West(0), 6), 2, East(1), 2), 3, West(2), 6);
        var moved = RunLine(ref s, 3, out var emergencies, out _);
        Assert.Equal(0, emergencies);
        Assert.All(moved, day => Assert.All(day, n => Assert.True(n > 100, $"{n} voxels")));
    }

    [Fact]
    public void Without_signals_the_same_line_ends_in_a_meeting()
    {
        var s = Purchase(Loops(2, null), 2, 2);
        s = Stand(Stand(s, 0, East(0), 2), 1, West(1), 6);
        RunLine(ref s, 1, out var emergencies, out _);
        Assert.True(emergencies > 0);
    }

    [Fact]
    public void Trains_that_fill_every_place_wait_and_change_once()
    {
        var s = Purchase(Loops(2), 2, 4);
        s = Stand(Stand(Stand(Stand(s, 0, East(0), 2), 1, West(0), 6), 2, East(1), 2), 3, West(1), 6);
        for (var n = 0; n < 10; n++) s.AdvanceOneMinute();
        // Each waits for a place that another waiting train holds. None of them moves, or changes while it waits.
        var trains = s.Fleet!.Trains; Assert.All(trains, t => Assert.Equal((Held, 0, 0), (t.State, t.MoveCount, t.StopCallCount)));
        Assert.Empty(s.World.Signals.Reservations);
        for (var n = 0; n < 2880; n++) s.AdvanceOneMinute();
        Assert.Equal(trains.AsEnumerable(), s.Fleet!.Trains.AsEnumerable());
        // One free place gets all the others going again.
        s = FleetDeployment.Commit(s, FleetDeployment.PreviewWithdrawal(s, Train(s, 3).Id));
        for (var n = 0; n < 2880; n++) { s.AdvanceOneMinute(); Assert.DoesNotContain(s.Fleet!.Trains, t => t.State == Blocked); }
        Assert.All(s.Fleet!.Trains.Take(3), t => Assert.True(t.MoveCount > 100));
    }

    [Fact]
    public void Two_trains_that_ask_in_the_same_minute_do_not_both_go()
    {
        var s = Purchase(Loops(2), 2, 2);
        s = Stand(Stand(s, 0, East(0), 2), 1, West(1), 6);
        while (s.World.Signals.Reservations.IsEmpty) s.AdvanceOneMinute();
        s.AdvanceOneMinute(); s.AdvanceOneMinute();
        var reservation = Assert.Single(s.World.Signals.Reservations);
        Assert.Equal(Train(s, 0).Id, reservation.TrainId);
        // To the place in the next loop, and no further.
        Assert.Equal(East(1), reservation.Voxels[^1]);
        Assert.DoesNotContain(East(0), reservation.Voxels);
        Assert.Equal((Held, 0), (Train(s, 1).State, Train(s, 1).StopCallCount));
        Assert.Equal([Train(s, 0).Id], TrainSignalRules.Ask(s.World, Train(s, 1), s.Clock.Time).Blockers.AsEnumerable());
        // The other one follows as soon as the first has left the shared track.
        while (Train(s, 1).State == Held) { Assert.False(Head(s, 0) == East(1) && Train(s, 0).State == Held); s.AdvanceOneMinute(); }
        Assert.DoesNotContain(s.World.Signals.Reservations.Single(r => r.TrainId == Train(s, 1).Id).Voxels,
            p => s.World.At(p)!.Traffic!.Car is {} car && car.TrainId != Train(s, 1).Id);
    }

    [Fact]
    public void A_route_comes_back_from_the_end_of_the_track_to_the_next_signal()
    {
        var s = Stand(Purchase(Loops(1), 2), 0, East(0), 2);
        var route = BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time);
        Assert.True(route.Complete);
        Assert.Equal([West(0)], route.Ends.AsEnumerable());
        // The end of the line and both of the loop's junctions on the way, each voxel once.
        Assert.Contains(At(8 + LoopTrack + 3 + Between, 12), route.Voxels);
        Assert.Equal(route.Voxels.Length, route.Voxels.Distinct().Count());
        // Not the track it stands on, nor the single track to the west.
        Assert.DoesNotContain(route.Voxels, p => p.X <= At(8, 0).X || p.Y == East(0).Y && p.X <= East(0).X);
    }

    [Fact]
    public void A_route_ends_at_the_edge_of_the_map()
    {
        var ground = Ground();
        var row = Enumerable.Range(0, 128).Select(x => At(20, 10) with { X = x }).Where(ground.Terrain.Space.ContainsVoxel).ToArray();
        var s = Stand(Purchase(Signal(Track(ground, row.Select(p => (p, 4))), At(20, 10), 2, BlockSystem), 1), 0, At(20, 10), 2);
        var route = BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time);
        Assert.Equal((true, true, row[^1]), (route.Complete, route.Ends.IsEmpty, route.Voxels[^1]));
        while (Train(s, 0).Head.State is FleetCarState.Inside) s.AdvanceOneMinute();
        s.AdvanceOneMinute(); s.AdvanceOneMinute(); s.AdvanceOneMinute();
        Assert.Empty(s.World.Signals.Reservations);
    }

    [Fact]
    public void A_circle_without_a_second_signal_is_one_route()
    {
        // One lap and no end: the signal itself is met again.
        var w = Loops(1, null); w = Signal(w, East(0), 2, BlockSystem);
        var s = Stand(Purchase(w, 1), 0, East(0), 2);
        var route = BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time);
        Assert.Equal([East(0)], route.Ends.AsEnumerable());
        // A signal that faces the other way ends nothing.
        w = Signal(w, East(0) with { X = East(0).X - 2 }, 6, BlockSystem);
        s = Stand(Purchase(w, 1), 0, East(0), 2);
        Assert.Equal([East(0)], BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time).Ends.AsEnumerable());
    }

    [Fact]
    public void A_very_long_route_is_reported_and_stays_bounded()
    {
        // Twenty rows of track, one after the other with a U-turn between them.
        var track = new List<(Location, int)>(); void Add(int x, int y, int pattern) => track.Add((new(x + 70, y + 98, 2), pattern));
        for (var row = 0; row < 20; row++)
        {
            for (var x = 1; x < 57; x++) Add(x, 3 * row, 4);
            if (row == 19) break;
            // East, south-east, south, south-west and west, or the same the other way round.
            var (end, side, turn) = row % 2 == 0 ? (57, 1, new[] { 6, 9, 11, 2 }) : (0, -1, new[] { 3, 0, 8, 5 });
            Add(end, 3 * row, turn[0]); Add(end + side, 3 * row + 1, turn[1]); Add(end + side, 3 * row + 2, turn[2]); Add(end, 3 * row + 3, turn[3]);
        }
        var signal = new Location(75, 98, 2);
        var s = Stand(Purchase(Signal(Track(Empty(width: 128, height: 256), track), signal, 2, BlockSystem), 1), 0, signal, 2);
        var route = BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time);
        Assert.Equal((BlockRoute.MaximumVoxels, false), (route.Voxels.Length, route.Complete));
        s.AdvanceOneMinute(); s.AdvanceOneMinute(); s.AdvanceOneMinute();
        Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(Restore(SaveCodec.Write(s))));
    }

    static MixedSessionState Diagram(MixedSessionState s, int index, ImmutableArray<FleetHarborSetting> harbors = default, ImmutableArray<FleetJunctionSetting> junctions = default)
    {
        var w = s.World; var f = w.Fleet!; var id = w.Spatial.NextEntityId; var provider = f.Profile.Providers.Single(p => p.Kind == FleetControllerKind.Timetable);
        var graph = new FleetGraph(f.Profile, f.RootGroupId, f.Trains.Select((t, n) => n == index ? t with { ControllerId = id, Revision = t.Revision + 1 } : t), f.Groups,
            f.Controllers.Add(new(id, 0, "Diagram", provider.Kind, provider.Binding, harbors, junctions)));
        w = w.Replace(w.Revision, w.Terrain, new(id + 1, w.Spatial.Entities), w.Voxels, w.Slopes, w.SpeedLimits, graph);
        return s.Successor(s.Revision, new(w, s.Construction.Accounts), false);
    }

    [Fact]
    public void Timed_rules_at_a_junction_reserve_both_branches()
    {
        var s = Stand(Purchase(Loops(1), 2), 0, West(0), 6);
        var junction = At(8, 10); var west = At(3, 10);
        var straight = BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time);
        Assert.Equal([East(0)], straight.Ends.AsEnumerable()); Assert.Contains(west, straight.Voxels);
        // Always over the branch: it comes back to its own signal's track, against the signal, and turns at the far end.
        var curve = Diagram(s, 0, junctions: [new(junction, FleetJunctionRoute.Curve)]);
        Assert.DoesNotContain(At(9, 10), BlockRoute.Find(curve.World, Train(curve, 0), s.Clock.Time).Voxels);
        var timed = Diagram(s, 0, junctions: [new(junction, FleetJunctionRoute.Straight, [new(-1, -1, -1, 3, -1, FleetRuleAction.Curve)])]);
        var both = BlockRoute.Find(timed.World, Train(timed, 0), s.Clock.Time);
        Assert.Contains(At(9, 10), both.Voxels); Assert.Contains(At(9, 11), both.Voxels);
    }

    [Theory]
    [InlineData(FleetHarborKind.Pass, false, false)]
    [InlineData(FleetHarborKind.Fixed, true, true)]
    [InlineData(FleetHarborKind.Advanced, false, true)]
    public void A_stop_that_turns_the_train_turns_its_route(FleetHarborKind kind, bool reverse, bool turns)
    {
        // An ordinary signal two voxels into the eastern single track.
        var stop = At(8 + LoopTrack + 5, 12); var end = At(8 + LoopTrack + 3 + Between, 12);
        var w = Signal(Loops(1), stop, 2, SignalRailwayConstruction.ThreeAspect);
        var s = Stand(Purchase(w, 2), 0, East(0), 2);
        ImmutableArray<FleetTimetableRule> rules = kind == FleetHarborKind.Advanced ? [new(-1, -1, -1, 3, -1, FleetRuleAction.Reverse), new(-1, -1, -1, 4, -1, FleetRuleAction.Go)] : default;
        s = Diagram(s, 0, [new(stop, kind, kind == FleetHarborKind.Fixed ? 10 : 0, reverse, rules)]);
        var route = BlockRoute.Find(s.World, Train(s, 0), s.Clock.Time);
        Assert.Equal([West(0)], route.Ends.AsEnumerable());
        // Timed rules that can do either count both ways; a certain turn never reaches the end.
        Assert.Equal(kind != FleetHarborKind.Fixed, route.Voxels.Contains(end));
        Assert.True(turns || route.Voxels.Contains(end));
        for (var n = 0; n < 2880; n++) { s.AdvanceOneMinute(); Assert.NotEqual(Blocked, Train(s, 0).State); }
        Assert.True(Train(s, 0).MoveCount > 100);
    }

    // A one-way circle: the northern row runs east, the southern one, three voxels away, runs west.
    static List<(Location, int)> Circle(int width)
    {
        var track = new List<(Location, int)>();
        for (var x = 1; x < width; x++) { track.Add((At(x, 10), 4)); track.Add((At(x, 13), 4)); }
        foreach (var (x, y, a, b) in new[] { (width, 10, 6, 3), (width + 1, 11, 7, 4), (width + 1, 12, 0, 5), (width, 13, 1, 6), (0, 13, 2, 7), (-1, 12, 3, 0), (-1, 11, 4, 1), (0, 10, 5, 2) })
            track.Add((At(x, y), PatternOf(a, b)));
        return track;
    }
    static int PatternOf(params int[] ports) => Enumerable.Range(0, 28).Single(i => RailwayTopology.Ports(i).ToHashSet().SetEquals(ports));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_row_of_signals_keeps_following_trains_apart(bool signals)
    {
        var w = Track(Ground(), Circle(30));
        if (signals) foreach (var x in new[] { 6, 16, 26 }) w = Signal(Signal(w, At(x, 10), 2, BlockSystem), At(x, 13), 6, BlockSystem);
        // One slow train in front of two fast ones.
        var speeds = RollingStockCatalog.Bundled.Trains.Select(t => t.MinutesPerVoxel).Distinct().Order().ToArray();
        var s = Session(w, new(100, 0, []));
        foreach (var speed in new[] { speeds[^1], speeds[0], speeds[0] })
            s = FleetTrading.Commit(s, FleetTrading.QuotePurchase(s, RollingStockCatalog.Bundled.Trains.First(t => t.MinutesPerVoxel == speed).Binding, 3, 1));
        s = Stand(Stand(Stand(s, 0, At(26, 10), 2), 1, At(16, 10), 2), 2, At(6, 10), 2);
        var moved = RunLine(ref s, 1, out var emergencies, out _);
        Assert.Equal(signals, emergencies == 0);
        Assert.All(moved[0], n => Assert.True(n > 100, $"{n} voxels"));
    }

    // A busy circle and a branch north of it share the track from x = 10 to 20. The last train runs the branch.
    static MixedSessionState SharedTrack(int busy)
    {
        var track = Circle(26); track.RemoveAll(t => t.Item1 == At(10, 10) || t.Item1 == At(20, 10));
        track.Add((At(10, 10), PatternOf(2, 6, 7))); track.Add((At(20, 10), PatternOf(6, 2, 1)));
        for (var x = 11; x < 20; x++) track.Add((At(x, 7), 4));
        foreach (var (x, y, a, b) in new[] { (21, 9, 5, 0), (21, 8, 4, 7), (20, 7, 3, 6), (10, 7, 2, 5), (9, 8, 1, 4), (9, 9, 0, 3) }) track.Add((At(x, y), PatternOf(a, b)));
        var w = Signal(Signal(Track(Ground(), track), At(8, 10), 2, BlockSystem), At(23, 10), 2, BlockSystem);
        foreach (var x in new[] { 24, 20, 16, 12, 8, 4 }) w = Signal(w, At(x, 13), 6, BlockSystem);
        w = Signal(Signal(w, At(18, 7), 6, BlockSystem), At(12, 7), 6, BlockSystem);
        var s = Purchase(w, 1, busy + 1);
        s = Stand(s, 0, At(8, 10), 2);
        for (var n = 1; n < busy; n++) s = Stand(s, n, At(4 * n, 13), 6);
        return Diagram(Stand(s, busy, At(12, 7), 6), busy, junctions: [new(At(20, 10), FleetJunctionRoute.Curve)]);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Trains_go_in_the_order_they_came_to_shared_track(int busy)
    {
        // Before the queue, the train on the branch stood still for days when five others kept the track busy.
        var s = SharedTrack(busy); var waited = new int[busy + 1]; var longest = 0;
        for (var minute = 0; minute < 1440; minute++)
        {
            s.AdvanceOneMinute();
            for (var n = 0; n <= busy; n++)
            {
                Assert.NotEqual(Blocked, Train(s, n).State);
                waited[n] = Train(s, n).State == Held ? waited[n] + 1 : 0; longest = Math.Max(longest, waited[n]);
            }
            Assert.Equal(s.Fleet!.Trains.Where(t => t.State == Held).Select(t => t.Id).Order(), s.World.Signals.Waiting.Order());
            if (minute % 97 != 0) continue;
            // The queue is saved.
            var bytes = SaveCodec.Write(s); var reopened = Restore(bytes); Assert.Equal(bytes, SaveCodec.Write(reopened));
            Assert.Equal(s.World.Signals.Waiting.AsEnumerable(), reopened.World.Signals.Waiting); s = reopened;
        }
        Assert.True(longest < 120, $"{longest} minutes");
        Assert.All(s.Fleet!.Trains, t => Assert.True(t.MoveCount > 100, $"{t.MoveCount} voxels"));
    }

    [Fact]
    public void A_train_that_leaves_the_map_leaves_the_queue()
    {
        var s = SharedTrack(5);
        while (s.World.Signals.Waiting.Length < 3) s.AdvanceOneMinute();
        var queue = s.World.Signals.Waiting; var gone = queue[1];
        s = FleetDeployment.Commit(s, FleetDeployment.PreviewWithdrawal(s, gone));
        Assert.Equal(queue.Remove(gone).AsEnumerable(), s.World.Signals.Waiting);
        Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(Restore(SaveCodec.Write(s))));
    }

    static MixedSessionState Underway(MixedWorld? world = null)
    {
        var s = Purchase(world ?? Loops(2), 2, 2);
        s = Stand(Stand(s, 0, East(0), 2), 1, West(1), 6);
        while (Head(s, 0) == East(0)) s.AdvanceOneMinute();
        Assert.Single(s.World.Signals.Reservations);
        return s;
    }

    [Fact]
    public void Withdrawing_a_train_frees_its_route()
    {
        var s = Underway();
        s = FleetDeployment.Commit(s, FleetDeployment.PreviewWithdrawal(s, Train(s, 0).Id));
        Assert.Empty(s.World.Signals.Reservations);
        for (var n = 0; n < 60; n++) s.AdvanceOneMinute();
        Assert.True(Train(s, 1).MoveCount > 0);
    }

    [Fact]
    public void Removing_track_and_signals_leaves_the_rest_of_the_reservation()
    {
        var s = Underway(); var before = s.World.Signals.Reservations[0];
        var target = before.Voxels.Last(p => s.World.At(p)!.Traffic!.Car == null && p.Y == East(1).Y);
        var from = target with { X = target.X - 4 }; Assert.Contains(from, before.Voxels);
        var removal = NormalRailwayConstruction.PreviewRemoval(s.World, from, target);
        Assert.True(removal.Legal, removal.Reason);
        s = s.Successor(s.Revision, NormalRailwayConstruction.Apply(s.Construction, removal, s.Clock.Time), false);
        var left = before.Voxels.Where(p => s.World.At(p)?.Traffic?.Rail != null).ToArray();
        Assert.InRange(left.Length, 1, before.Voxels.Length - 3);
        Assert.Equal(left, Assert.Single(s.World.Signals.Reservations).Voxels.AsEnumerable());
        Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(Restore(SaveCodec.Write(s))));
        // Taking away the signal where the route ends keeps the plain track under it.
        s = Underway();
        var signal = SignalRailwayConstruction.Preview(s.World, East(1), BlockSystem, 2, true);
        Assert.True(signal.Legal, signal.Reason);
        s = s.Successor(s.Revision, SignalRailwayConstruction.Apply(s.Construction, signal, s.Clock.Time), false);
        Assert.Contains(East(1), Assert.Single(s.World.Signals.Reservations).Voxels);
        for (var n = 0; n < 1440; n++) s.AdvanceOneMinute();
        Assert.All(s.World.Signals.Reservations, r => Assert.True(r.Voxels.All(p => s.World.At(p) != null)));
    }

    [Theory]
    [InlineData("train")]
    [InlineData("track")]
    [InlineData("twice")]
    [InlineData("empty")]
    [InlineData("point")]
    [InlineData("order")]
    [InlineData("queueTrain")]
    [InlineData("queueTwice")]
    [InlineData("queueEmpty")]
    public void A_broken_save_is_refused(string broken)
    {
        var w = Signal(Signal(Loops(2), At(4, 10), 6, PassMonitor), At(5, 10), 2, MonitoringPoint);
        w = Signal(w, At(6, 10), 2, MonitoringPoint);
        w = w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.SpeedLimits, signals: w.Signals.Link(At(4, 10), [At(5, 10), At(6, 10)]));
        var s = Underway(w);
        var bytes = SaveCodec.Write(s); Assert.Equal(bytes, SaveCodec.Write(Restore(bytes)));
        var json = JsonNode.Parse(bytes)!; JsonObject? home = null;
        void Search(JsonNode? node)
        {
            if (node is JsonObject o) { if (o.ContainsKey("routeReservations")) home = o; foreach (var (_, child) in o) Search(child); }
            else if (node is JsonArray a) foreach (var child in a) Search(child);
        }
        Search(json);
        // Both trains asked, and the second one waits.
        var queue = home!["signalQueue"]!.AsArray();
        var reservation = home!["routeReservations"]![0]!; var voxels = reservation["voxels"]!.AsArray(); var links = home["signalLinks"]!.AsArray();
        switch (broken)
        {
            case "train": reservation["trainId"] = "999999"; break;
            case "track": voxels[0] = JsonNode.Parse("""{"x":30,"y":30,"z":2}"""); break;
            case "twice": voxels.Add(voxels[0]!.DeepClone()); break;
            case "empty": voxels.Clear(); break;
            case "queueTrain": queue[0] = "999999"; break;
            case "queueTwice": queue.Add(queue[0]!.DeepClone()); break;
            case "queueEmpty": queue.Clear(); break;
            case "point": links[0]!["point"] = links[0]!["signal"]!.DeepClone(); break;
            case "order": var first = links[0]!.DeepClone(); links.RemoveAt(0); links.Add(first); break;
        }
        Assert.ThrowsAny<InvalidDataException>(() => Restore(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString())));
    }

    // A line with a pass-monitor signal at x 20 and two monitoring points, and a siding of its own for a second train.
    static readonly Location Monitor = At(20, 10), PointA = At(16, 10), PointB = At(20, 20);
    static MixedSessionState MonitorLine(int cars, params Location[] linked)
    {
        var w = Track(Ground(), Enumerable.Range(3, 40).SelectMany(x => new[] { (At(x, 10), 4), (At(x, 20), 4) }));
        w = Signal(Signal(Signal(w, Monitor, 2, PassMonitor), PointA, 2, MonitoringPoint), PointB, 6, MonitoringPoint);
        w = w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.SpeedLimits, signals: w.Signals.Link(Monitor, linked));
        return Stand(Purchase(w, cars, 2), 0, Monitor, 2);
    }

    [Fact]
    public void A_pass_monitor_signal_waits_until_a_linked_point_is_occupied()
    {
        // Without links it stops nobody.
        var s = MonitorLine(1); AdvanceTo(s, 110); Assert.NotEqual(Monitor, Head(s, 0));
        // One empty point holds the train, which changes once.
        s = MonitorLine(1, PointA, PointB); AdvanceTo(s, 110); var train = Train(s, 0);
        Assert.Equal((Held, 0, Monitor), (train.State, train.StopCallCount, Head(s, 0)));
        AdvanceTo(s, 400); Assert.Equal(train, Train(s, 0));
        Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(Restore(SaveCodec.Write(s))));
        // A car on either point lets it go. The point's direction does not matter.
        s = Stand(s, 1, At(17, 20), 2);
        while (Head(s, 1) != PointB) { Assert.Equal(Held, Train(s, 0).State); s.AdvanceOneMinute(); }
        s.AdvanceOneMinute(); s.AdvanceOneMinute(); Assert.NotEqual(Monitor, Head(s, 0));
    }

    [Fact]
    public void A_pass_monitor_signal_counts_its_own_train_and_remembers_nothing()
    {
        // The tail of a five-car train stands on the point behind the signal.
        var s = MonitorLine(5, PointA); AdvanceTo(s, 110); Assert.NotEqual(Monitor, Head(s, 0));
        s = MonitorLine(4, PointA); AdvanceTo(s, 110); Assert.Equal(Held, Train(s, 0).State);
        // A train that went over the point before the first one came does not count.
        s = MonitorLine(1, PointB);
        s = FleetDeployment.Commit(s, FleetDeployment.PreviewWithdrawal(s, Train(s, 0).Id));
        s = Stand(s, 1, At(19, 20), 2); AdvanceTo(s, s.Clock.Time.AbsoluteMinute + 12); Assert.True(Head(s, 1).X > PointB.X);
        s = Stand(s, 0, Monitor, 2); AdvanceTo(s, s.Clock.Time.AbsoluteMinute + 10); Assert.Equal(Held, Train(s, 0).State);
        // A train that comes from behind the signal passes.
        s = MonitorLine(1, PointB);
        s = FleetDeployment.Commit(s, FleetDeployment.PreviewWithdrawal(s, Train(s, 0).Id));
        s = Stand(s, 0, At(22, 10), 6); AdvanceTo(s, s.Clock.Time.AbsoluteMinute + 12); Assert.True(Head(s, 0).X < Monitor.X);
    }

    [Fact]
    public void Links_go_with_their_signal_or_point()
    {
        var s = MonitorLine(1, PointA, PointB);
        s = FleetDeployment.Commit(s, FleetDeployment.PreviewWithdrawal(s, Train(s, 0).Id));
        MixedWorld Remove(MixedWorld w, Location p, string type, int direction)
        {
            var plan = SignalRailwayConstruction.Preview(w, p, type, direction, true); Assert.True(plan.Legal, plan.Reason);
            return SignalRailwayConstruction.Apply(new(w), plan, new(100)).World;
        }
        Assert.Equal([new SignalLink(Monitor, PointB)], Remove(s.World, PointA, MonitoringPoint, 2).Signals.Links.AsEnumerable());
        Assert.Empty(Remove(s.World, Monitor, PassMonitor, 2).Signals.Links);
    }

    [Fact]
    public async Task Linking_is_a_checked_command_and_reaches_the_live_state()
    {
        static PositionRead P(Location p) => new(p.X, p.Y, p.Z);
        var s = MonitorLine(1); AdvanceTo(s, 101);
        using var h = new SessionHost(s, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        Assert.Null(h.Snapshot().Mixed!.SignalLinks); var geometry = h.Snapshot().Mixed!.GeometryRevision;
        async Task<string?> Link(PositionRead signal, PositionRead[] expected, PositionRead[] points, ParticipantContext? who = null) =>
            await FleetSend(h, new LinkSignalCommand(signal, expected, points), who) switch { RejectedMessage r => r.Code, AcceptedMessage => null, var m => m.GetType().Name };
        Assert.Null(await Link(P(Monitor), [], [P(PointB), P(PointA)]));
        Assert.Equal([new(P(Monitor), P(PointA)), new(P(Monitor), P(PointB))], h.Snapshot().Mixed!.SignalLinks!);
        Assert.Equal(geometry + 1, h.Snapshot().Mixed!.GeometryRevision);
        Assert.Equal("staleRevision", await Link(P(Monitor), [], [P(PointA)]));
        Assert.Equal("signalNotFound", await Link(P(PointA), [], [P(PointA)]));
        Assert.Equal("monitoringPointNotFound", await Link(P(Monitor), [P(PointA), P(PointB)], [P(Monitor)]));
        Assert.Equal("invalidInput", await Link(P(Monitor), [P(PointA), P(PointB)], [P(PointA), P(PointA)]));
        var viewer = new ParticipantContext("viewer", ParticipantRole.Observer); h.RegisterParticipant(viewer);
        Assert.Equal("notAuthorized", await Link(P(Monitor), [P(PointA), P(PointB)], [], viewer));
        Assert.Equal(2, h.Snapshot().Mixed!.SignalLinks!.Length);
        Assert.Null(await Link(P(Monitor), [P(PointA), P(PointB)], []));
        Assert.Null(h.Snapshot().Mixed!.SignalLinks);
    }

    [Fact]
    public void The_signal_card_names_the_train_in_the_way_and_the_room_behind_the_signal()
    {
        static PositionRead P(Location p) => new(p.X, p.Y, p.Z);
        var s = Underway(); s.AdvanceOneMinute(); s.AdvanceOneMinute(); s.AdvanceOneMinute();
        var (first, second) = (Train(s, 0).Id, Train(s, 1).Id);
        using var h = new SessionHost(s, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        SignalStatusRead Status(Location p) => h.SignalStatus(new(h.WorldEpoch, P(p)));
        var waiting = Status(West(1));
        Assert.Equal((second, true), (waiting.TrainId!.Value, waiting.Complete)); Assert.Equal([first], waiting.WaitingFor); Assert.True(waiting.RouteLength > 10);
        // The straight part of the loop track, its curve and the diagonal, up to the junction.
        Assert.Equal(LoopTrack, Status(East(0)).Cars); Assert.Equal(LoopTrack, waiting.Cars);
        Assert.Null(Status(East(0)).TrainId);
        Assert.Equal("signalNotFound", Assert.Throws<InvalidOperationException>(() => Status(At(4, 10))).Message);
        Assert.Equal("staleEpoch", Assert.Throws<InvalidOperationException>(() => h.SignalStatus(new(h.WorldEpoch + 1, P(East(0))))).Message);
    }

    // Two trains on a line with loops, one waiting for the other, and a third behind a pass-monitor signal
    // whose linked point is empty. Its second car stands on a point that nothing watches.
    [Fact]
    public void Signal_browser_input_has_a_train_waiting_at_both_kinds_of_signal()
    {
        Location monitor = At(14, 20), under = At(13, 20), ahead = At(20, 20);
        var w = Track(Loops(2), Enumerable.Range(8, 23).Select(x => (At(x, 20), 4)));
        w = Signal(Signal(Signal(w, monitor, 2, PassMonitor), under, 2, MonitoringPoint), ahead, 2, MonitoringPoint);
        w = w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.SpeedLimits, signals: w.Signals.Link(monitor, [ahead]));
        var s = Stand(Stand(Stand(Purchase(w, 2, 3), 0, East(0), 2), 1, West(1), 6), 2, monitor, 2);
        while (Head(s, 0) == East(0)) s.AdvanceOneMinute();
        for (var n = 0; n < 3; n++) s.AdvanceOneMinute();
        Assert.Equal([Held, Held], new[] { Train(s, 1).State, Train(s, 2).State });
        Assert.Equal(Train(s, 0).Id, Assert.Single(s.World.Signals.Reservations).TrainId);
        if (Environment.GetEnvironmentVariable("FREETRAIN_TRAIN_SIGNALS_OUTPUT") is { } path) File.WriteAllBytes(path, SaveCodec.Write(s));
    }

    [Theory]
    [InlineData(BlockSystem, RailwayHandler.BlockSystemSignal)]
    [InlineData(PassMonitor, RailwayHandler.PassMonitorSignal)]
    [InlineData(MonitoringPoint, RailwayHandler.MonitoringPoint)]
    public void New_signals_are_placed_and_removed_like_the_old_ones(string type, RailwayHandler handler)
    {
        foreach (var direction in new[] { 0, 2, 4, 6 })
        {
            var w = Signal(Empty(), SharedSignal, direction, type);
            var rail = w.At(SharedSignal)!.Traffic!.Rail!;
            Assert.Equal((handler, direction, direction % 4 == 0 ? 10 : 4), (w.Profile.Resolve(rail.Definition).Handler, rail.Direction, rail.Pattern));
            var plan = SignalRailwayConstruction.Preview(w, SharedSignal, type, direction, true); Assert.True(plan.Legal, plan.Reason);
            Assert.Equal(RailwayHandler.Normal, w.Profile.Resolve(SignalRailwayConstruction.Apply(new(w), plan, new(100)).World.At(SharedSignal)!.Traffic!.Rail!.Definition).Handler);
        }
    }
}
