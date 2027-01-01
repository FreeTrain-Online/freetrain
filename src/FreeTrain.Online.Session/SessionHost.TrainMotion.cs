using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

/// <summary>
/// Records continuous per-car train voxel steps between consecutive committed minutes.
/// Shared by live sessions (<see cref="SessionHost"/>) and boot-time demo backdrop recording.
/// </summary>
public sealed class TrainMotionRecorder
{
    private readonly int maxSteps;
    private readonly int maxCars;
    private readonly Queue<TrainMotionStepRead> steps = new();
    private long sequence;
    private int carCount;

    public TrainMotionRecorder(int maxSteps = SessionHost.MaximumMotionSteps, int maxCars = SessionHost.MaximumMotionCars)
    {
        this.maxSteps = maxSteps;
        this.maxCars = maxCars;
    }

    public long Sequence => sequence;

    public void Reset()
    {
        sequence = 0;
        carCount = 0;
        steps.Clear();
    }

    public TrainMotionRead Read() => new(sequence, false, steps.ToArray());
    public TrainMotionStepRead[] SnapshotSteps() => steps.ToArray();

    // Called only AFTER a detached minute commits. Cannot change simulation or save bytes.
    public void Record(MixedWorld before, MixedSessionState after)
    {
        if (before.Fleet == null || after.Fleet == null || ReferenceEquals(before.Fleet, after.Fleet)) return;
        foreach (var train in after.Fleet.Trains)
        {
            var prior = before.Fleet.Trains.FirstOrDefault(t => t.Id == train.Id);
            if (prior == null) continue;
            if (prior.IsReversed == train.IsReversed && prior.Cars.Select(c => (c.Id, c.State)).SequenceEqual(train.Cars.Select(c => (c.Id, c.State)))) continue;
            var cars = new List<long>(train.Cars.Length);
            var path = new List<int>(train.Cars.Length * 6);
            var slopes = new List<int>(train.Cars.Length * 2);
            // A train that reverses also makes its first move in the same minute. That move starts
            // where the train stood, with the formation in its new order.
            var reversing = prior.IsReversed != train.IsReversed;
            var continuous = train.MoveCount == prior.MoveCount + 1 &&
                (reversing ? prior.Cars.Reverse() : prior.Cars).Select(c => c.Id).SequenceEqual(train.Cars.Select(c => c.Id)) &&
                !(reversing && prior.Cars.Any(c => c.State is not FleetCarState.Inside));
            for (var i = 0; continuous && i < train.Cars.Length; i++)
            {
                // A car past the edge of the map has no travel to show, whatever its countdown does.
                var old = reversing ? train.Cars.Length - 1 - i : i;
                if (IsPastEdge(before, prior.Cars[old].State) && IsPastEdge(after.World, train.Cars[i].State)) continue;
                var to = MotionPose(after.World, train, i) ?? ExitPose(after.World, train.Cars[i].State);
                var origin = MotionPose(before, prior, old) ?? (to == null ? null : EntryPose(before, prior.Cars[old].State, to));
                if (reversing && origin != null) origin = Reversed(origin);
                if (origin == null || to == null ||
                    Math.Abs(origin.Position.X - to.Position.X) > 1 || Math.Abs(origin.Position.Y - to.Position.Y) > 1 ||
                    origin.Position == to.Position) { continuous = false; break; }
                // Record the committed controller-selected junction route.
                // The committed destination heading records the exit
                // actually taken, for the head and every follower alike.
                var (dx, dy) = new Heading(to.Heading).Offset;
                var turn = (to.Heading - origin.Heading + 8) % 8;
                var dz = origin.Slope is { } slope
                    ? SlopeRailwayConstruction.ZDiff(28 + slope.Climb * 2 + slope.Level, new(origin.Heading)) : 0;
                if (to.Position.X - origin.Position.X != dx || to.Position.Y - origin.Position.Y != dy ||
                    to.Position.Z - origin.Position.Z != dz || turn is not (0 or 1 or 7))
                { continuous = false; break; }
                cars.Add(train.Cars[i].Id);
                path.AddRange([origin.Position.X, origin.Position.Y, origin.Position.Z, origin.Heading, to.Heading, to.Outgoing]);
                slopes.AddRange([PackedSlope(origin.Slope), PackedSlope(to.Slope)]);
            }
            // The whole train is past the edge: nothing moves, and its last car may still be playing its exit.
            if (continuous && cars.Count == 0) continue;
            if (!continuous) { cars.Clear(); path.Clear(); slopes.Clear(); }
            // An empty Cars array is an explicit discontinuity marker. Retain
            // it in sequence even if another move follows in this publication.
            var pending = after.Clock.Capture().Pending.FirstOrDefault(a => a.HandlerId == MixedSessionState.TrainHandler(train.Id));
            var duration = (int)Math.Clamp((pending?.DueMinute ?? after.Clock.Time.AbsoluteMinute + 1) - after.Clock.Time.AbsoluteMinute, 1, 4);
            var step = new TrainMotionStepRead(++sequence, after.Clock.Time.AbsoluteMinute, train.Id, duration, train.IsReversed, cars.ToArray(), path.ToArray(),
                slopes.Exists(s => s >= 0) ? slopes.ToArray() : null);
            steps.Enqueue(step); carCount += cars.Count;
            while (steps.Count > maxSteps || carCount > maxCars)
                carCount -= steps.Dequeue().Cars.Length;
        }
    }

    private readonly record struct MotionSlope(int Climb, int Level);
    private sealed record MotionCarPose(Location Position, int Heading, int Outgoing, MotionSlope? Slope);
    // Not true of a train that left by ExAV's wider rule (TerrainWorld.IsSourceTrainBorder): it is over visible track.
    private static bool IsPastEdge(MixedWorld world, FleetCarState state) =>
        state is FleetCarState.Outside away && world.Terrain.IsTrainBorder(away.Location);
    // A car that leaves the map ends one voxel past the edge, straight on.
    private static MotionCarPose? ExitPose(MixedWorld world, FleetCarState state) =>
        state is FleetCarState.Outside away && IsPastEdge(world, away) ? new(away.Location, away.Heading.Index, away.Heading.Index, null) : null;
    // A train can come back on another track than it left by (FleetReversal.ReturnReference), so its cars
    // enter from the voxel before their first one. Null when that voxel is on the map: the train then
    // appears in the middle of a track.
    private static MotionCarPose? EntryPose(MixedWorld world, FleetCarState state, MotionCarPose to)
    {
        var heading = new Heading(to.Heading);
        var location = to.Position.Move(heading.Opposite);
        return IsPastEdge(world, state) && world.Terrain.IsTrainBorder(location) ? new(location, to.Heading, to.Heading, null) : null;
    }
    // The same car at the same place, facing back the way it came. This uses the exit that clients
    // were shown, so a train that stands on a junction does not move when it reverses.
    private static MotionCarPose Reversed(MotionCarPose pose) => pose with {
        Heading = new Heading(pose.Outgoing).Opposite.Index, Outgoing = new Heading(pose.Heading).Opposite.Index };
    private static int PackedSlope(MotionSlope? slope) => slope is { } s ? s.Climb * 2 + s.Level : -1;
    private static MotionCarPose? MotionPose(MixedWorld world, FleetTrain train, int index)
    {
        if (train.Cars[index].State is not FleetCarState.Inside pose || world.At(pose.Location)?.Traffic?.Rail is not { } rail) return null;
        var handler = world.Profile.Resolve(rail.Definition).Handler;
        var predecessor = index == 0 ? (Location?)null : (train.Cars[index - 1].State as FleetCarState.Placed)?.Location;
        // The leading car follows nobody, so on a junction this is only the straight
        // exit. The controller picks the real one when the train leaves, and the next
        // step's departure records it. The client then corrects this one.
        var outgoing = FleetRailGuidance.Guide(handler, rail.Pattern, pose.Heading, predecessor: predecessor, location: pose.Location);
        var slope = handler == RailwayHandler.Slope ? SlopeRailwayConstruction.Pattern(rail.Pattern) : default;
        return new(pose.Location, pose.Heading.Index, outgoing.Index,
            handler == RailwayHandler.Slope ? new MotionSlope(slope.Climb.Index, slope.Level) : null);
    }
}

public sealed partial class SessionHost
{
    public const int MaximumMotionSteps = 128;
    public const int MaximumMotionCars = 8192;
    private readonly TrainMotionRecorder motionRecorder = new(MaximumMotionSteps, MaximumMotionCars);
    private long motionEpoch = -1;
    private long motionSequence => motionRecorder.Sequence;
    private void EnsureMotionEpoch()
    {
        if (motionEpoch == WorldEpoch) return;
        motionEpoch = WorldEpoch;
        motionRecorder.Reset();
    }
    private TrainMotionRead ReadTrainMotion()
    {
        EnsureMotionEpoch();
        return motionRecorder.Read();
    }
    private void RecordTrainMotion(MixedWorld before, MixedSessionState after)
    {
        EnsureMotionEpoch();
        motionRecorder.Record(before, after);
    }
}
