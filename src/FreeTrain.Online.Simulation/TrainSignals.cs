// Signals that hold a train (STRETCH-TRAIN-SIGNALS). The pass-monitor signal and its
// monitoring point follow nanashi's PassMonitorSignal plugin 0.1.0.0 (ExAV 2.0.2.1 and
// 2.0.2.2), LGPL-2.1-or-later. The block signal goes on from nanashi's BlockSystem plugin 0.1.0.0 of
// the same releases: a train waits until no car stands in the block, and trains that wait for the same
// track go in the order they came (BlockArea.waitingTrains). There the player marked each block by hand.
// Finding the block from the train's route, reserving it and exchanging places are this project's own.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

/// <summary>One pass-monitor signal watching one monitoring point. Both sides can have many links.</summary>
public sealed record SignalLink(Location Signal, Location Point);

/// <summary>The track a train may use until it reaches the next block signal, in driving order.</summary>
public sealed record RouteReservation(long TrainId, ImmutableArray<Location> Voxels)
{
    public bool Equals(RouteReservation? other) =>
        other != null && TrainId == other.TrainId && Voxels.AsSpan().SequenceEqual(other.Voxels.AsSpan());
    public override int GetHashCode() => HashCode.Combine(TrainId, Voxels.Length);
}

/// <summary>What the signals of a world remember. Links are sorted, and reservations never overlap.</summary>
/// <param name="Waiting">The trains held at block signals, in the order they came.</param>
public sealed record TrainSignals(ImmutableArray<SignalLink> Links, ImmutableArray<RouteReservation> Reservations, ImmutableArray<long> Waiting)
{
    public const int MaximumLinks = 4096;
    public static TrainSignals Empty { get; } = new([], [], []);
    public bool IsEmpty => Links.IsEmpty && Reservations.IsEmpty && Waiting.IsEmpty;

    public RouteReservation? Reservation(long trainId)
    {
        foreach (var r in Reservations) if (r.TrainId == trainId) return r;
        return null;
    }

    public IEnumerable<Location> Points(Location signal) => Links.Where(l => l.Signal == signal).Select(l => l.Point);

    /// <summary>The train goes: it leaves the queue and has this track for itself.</summary>
    public TrainSignals Reserve(long trainId, ImmutableArray<Location> voxels)
    {
        if (Waiting.Contains(trainId)) return Leave(trainId).Reserve(trainId, voxels);
        var next = new RouteReservation(trainId, voxels);
        if (Reservation(trainId) is {} current)
            return current.Equals(next) ? this : this with { Reservations = Reservations.Replace(current, next) };
        return this with { Reservations = Reservations.Add(next).Sort((a, b) => a.TrainId.CompareTo(b.TrainId)) };
    }

    public TrainSignals Release(long trainId) =>
        Reservation(trainId) is {} current ? this with { Reservations = Reservations.Remove(current) } : this;

    /// <summary>The train is held. It keeps its place in the queue, or joins the end.</summary>
    public TrainSignals Wait(long trainId)
    {
        var next = Release(trainId);
        return next.Waiting.Contains(trainId) ? next : next with { Waiting = next.Waiting.Add(trainId) };
    }

    private TrainSignals Leave(long trainId) => Waiting.Contains(trainId) ? this with { Waiting = Waiting.Remove(trainId) } : this;
    public TrainSignals Forget(long trainId) => Release(trainId).Leave(trainId);

    /// <summary>Called when no block signal answered the train. It is not in the queue then, and its reservation
    /// ends when its first car is no longer on the reserved track.</summary>
    public TrainSignals Follow(FleetTrain train) =>
        Reservation(train.Id) is {} r && !(train.Head.State is FleetCarState.Inside head && r.Voxels.Contains(head.Location)) ? Forget(train.Id) : Leave(train.Id);

    /// <summary>Replaces the complete set of points one signal watches.</summary>
    public TrainSignals Link(Location signal, IEnumerable<Location> points) =>
        this with { Links = Sorted(Links.Where(l => l.Signal != signal).Concat(points.Select(p => new SignalLink(signal, p)))) };

    public static ImmutableArray<SignalLink> Sorted(IEnumerable<SignalLink> links) => links.Distinct()
        .OrderBy(l => l.Signal.X).ThenBy(l => l.Signal.Y).ThenBy(l => l.Signal.Z)
        .ThenBy(l => l.Point.X).ThenBy(l => l.Point.Y).ThenBy(l => l.Point.Z).ToImmutableArray();

    /// <summary>Drops what an edit took away: links without both ends, removed track, and trains off the map.</summary>
    internal TrainSignals Clean(RailwayProfile profile, IEnumerable<RailwayVoxel> voxels, FleetGraph? fleet)
    {
        if (IsEmpty) return this;
        var named = Links.SelectMany(l => new[] { l.Signal, l.Point }).Concat(Reservations.SelectMany(r => r.Voxels)).ToHashSet();
        var rails = new Dictionary<Location, RailwayHandler>(named.Count);
        foreach (var v in voxels)
            if (v.Traffic?.Rail is {} rail && named.Contains(v.Position)) rails[v.Position] = profile.Resolve(rail.Definition).Handler;
        bool Is(Location p, RailwayHandler handler) => rails.TryGetValue(p, out var found) && found == handler;
        var links = Links.RemoveAll(l => !Is(l.Signal, RailwayHandler.PassMonitorSignal) || !Is(l.Point, RailwayHandler.MonitoringPoint));
        bool Placed(long id) => fleet != null && fleet.TryGetTrain(id, out var train) && train!.State != TrainOperationalState.Unplaced;
        var waiting = Waiting.RemoveAll(id => !Placed(id));
        var reservations = Reservations.Where(r => Placed(r.TrainId))
            .Select(r => r.Voxels.All(rails.ContainsKey) ? r : r with { Voxels = r.Voxels.RemoveAll(p => !rails.ContainsKey(p)) })
            .Where(r => !r.Voxels.IsEmpty).ToImmutableArray();
        return links.Length == Links.Length && waiting.Length == Waiting.Length && reservations.AsSpan().SequenceEqual(Reservations.AsSpan())
            ? this : new(links, reservations, waiting);
    }

    internal void Validate(MixedWorld world)
    {
        if (Links.IsDefault || Reservations.IsDefault || Waiting.IsDefault || Links.Length > MaximumLinks ||
            Reservations.Length > StockAdmission.MaximumFleetTrains || Waiting.Length > StockAdmission.MaximumFleetTrains)
            throw new ArgumentException("Invalid train signal state.");
        bool Is(Location p, RailwayHandler handler) =>
            world.At(p)?.Traffic?.Rail is {} rail && world.Profile.Resolve(rail.Definition).Handler == handler;
        if (Links.Any(l => l is null || !Is(l.Signal, RailwayHandler.PassMonitorSignal) || !Is(l.Point, RailwayHandler.MonitoringPoint)) ||
            !Sorted(Links).AsSpan().SequenceEqual(Links.AsSpan()))
            throw new ArgumentException("Invalid signal link.");
        bool Placed(long id) => world.Fleet != null && world.Fleet.TryGetTrain(id, out var train) && train!.State != TrainOperationalState.Unplaced;
        if (Waiting.Distinct().Count() != Waiting.Length || !Waiting.All(Placed)) throw new ArgumentException("Invalid signal queue.");
        var reserved = new HashSet<Location>();
        for (var i = 0; i < Reservations.Length; i++)
        {
            var r = Reservations[i];
            if (r is null || r.Voxels.IsDefaultOrEmpty || r.Voxels.Length > BlockRoute.MaximumVoxels ||
                i > 0 && Reservations[i - 1].TrainId >= r.TrainId || !Placed(r.TrainId) ||
                r.Voxels.Any(p => world.At(p)?.Traffic?.Rail == null || !reserved.Add(p)))
                throw new ArgumentException("Invalid route reservation.");
        }
    }
}

/// <summary>What a block signal would answer the train standing at it, and why.</summary>
/// <param name="Blockers">The trains in the way, in the order the route meets them, or the one train that goes first on
/// free track. When <paramref name="Swaps"/> is set, the one train whose place this one takes.</param>
public sealed record BlockAnswer(BlockRoute Route, ImmutableArray<long> Blockers, bool Swaps)
{
    public bool MayGo => Blockers.IsEmpty || Swaps;
}

public static class TrainSignalRules
{
    // Called for a train whose first car faces the signal. The result replaces the train's reservation.
    internal static FleetStopResult BlockSystem(MixedWorld world, FleetTrain train, GameTime? time)
    {
        var answer = Ask(world, train, time);
        return answer.MayGo
            ? new(train, FleetStopDecision.Proceed) { Signals = answer.Route.Voxels.IsEmpty ? world.Signals.Forget(train.Id) : world.Signals.Reserve(train.Id, answer.Route.Voxels) }
            : new(train, FleetStopDecision.Wait(1)) { Signals = world.Signals.Wait(train.Id), HeldAtSignal = true };
    }

    public static BlockAnswer Ask(MixedWorld world, FleetTrain train, GameTime? time)
    {
        var route = BlockRoute.Find(world, train, time);
        var blockers = Blockers(world, train.Id, route);
        var swaps = blockers.Length == 1 && MaySwap(world, train, route, blockers[0], time);
        if (!blockers.IsEmpty && !swaps) return new(route, blockers, false);
        return GoesBefore(world, train.Id, route, time) is {} first ? new(route, [first], false) : new(route, blockers, swaps);
    }

    // nanashi's queue, where each block had its own. Here a train on free track lets another one go first when
    // both need some of the same track, and the other
    // - came to its signal earlier and could go now. It asks within a minute, so nobody waits for a train
    //   that cannot use the turn. Or
    // - has been promised its turn, whenever it came: a train is on its way to the other's place (MaySwap).
    // Without this, a busy line can keep a train on a branch waiting for days.
    private static long? GoesBefore(MixedWorld world, long trainId, BlockRoute route, GameTime? time)
    {
        var waiting = world.Signals.Waiting;
        if (waiting.IsEmpty || waiting.Length == 1 && waiting[0] == trainId || Promise(world, trainId) != null) return null;
        var mine = route.Voxels.ToHashSet(); var earlier = true;
        foreach (var id in waiting)
        {
            if (id == trainId) { earlier = false; continue; }
            // An entry can be out of date for a minute, after its signal was removed.
            if (Held(world, id) == null) continue;
            var promise = Promise(world, id);
            if (!earlier && promise == null) continue;
            var theirs = BlockRoute.Find(world, world.Fleet!.Train(id), time);
            if (theirs.Voxels.Any(mine.Contains) && Blockers(world, id, theirs).All(b => b == promise)) return id;
        }
        return null;
    }

    private static FleetCarState.Inside? Held(MixedWorld world, long trainId) =>
        world.Fleet!.TryGetTrain(trainId, out var train) && train!.State == TrainOperationalState.StoppingAtSignal &&
        train.Head.State is FleetCarState.Inside head && IsFacing(world, head, RailwayHandler.BlockSystemSignal) ? head : null;

    // The train that was let go towards the place where this one is held.
    private static long? Promise(MixedWorld world, long trainId)
    {
        if (Held(world, trainId) is not {} head) return null;
        foreach (var r in world.Signals.Reservations) if (r.TrainId != trainId && r.Voxels.Contains(head.Location)) return r.TrainId;
        return null;
    }

    private static ImmutableArray<long> Blockers(MixedWorld world, long trainId, BlockRoute route)
    {
        var owners = new Dictionary<Location, long>();
        foreach (var r in world.Signals.Reservations)
            if (r.TrainId != trainId) foreach (var p in r.Voxels) owners[p] = r.TrainId;
        var blockers = ImmutableArray.CreateBuilder<long>();
        foreach (var p in route.Voxels)
        {
            if (world.At(p)?.Traffic?.Car is {} car && car.TrainId != trainId && !blockers.Contains(car.TrainId)) blockers.Add(car.TrainId);
            if (owners.TryGetValue(p, out var owner) && !blockers.Contains(owner)) blockers.Add(owner);
        }
        return blockers.ToImmutable();
    }

    // Two trains that wait for each other's place may both go: the other one stands held at the
    // signal where this route ends, its own route is free but for this train, it is its turn, and the two
    // routes never meet. This train must also fit between here and the other's last car. It then clears
    // the place the other one needs, even if it has to wait behind it.
    private static bool MaySwap(MixedWorld world, FleetTrain train, BlockRoute route, long otherId, GameTime? time)
    {
        var other = world.Fleet!.Train(otherId);
        if (Held(world, otherId) is not {} head || world.Signals.Reservation(otherId) != null || !route.Ends.Contains(head.Location)) return false;
        var standing = other.Cars.Select(c => c.State).OfType<FleetCarState.Inside>().Select(i => i.Location).ToHashSet();
        if (route.Voxels.TakeWhile(p => !standing.Contains(p)).Count() < train.Cars.Length) return false;
        var back = BlockRoute.Find(world, other, time);
        return !back.Voxels.Any(route.Voxels.ToHashSet().Contains) && Blockers(world, otherId, back) is var blockers &&
            blockers.All(id => id == train.Id) && GoesBefore(world, otherId, back, time) == null;
    }

    // nanashi's rule: wait unless any car, this train's own included, stands on any linked point.
    // A signal without links stops nobody. The point's direction only turns its picture, and
    // nothing remembers a train that passed earlier, in both builds of the original.
    internal static FleetStopResult PassMonitor(MixedWorld world, FleetTrain train, Location signal)
    {
        var watched = false;
        foreach (var link in world.Signals.Links)
        {
            if (link.Signal != signal) continue;
            if (world.At(link.Point)?.Traffic?.Car != null) return new(train, FleetStopDecision.Proceed);
            watched = true;
        }
        return watched ? new(train, FleetStopDecision.Wait(1)) { HeldAtSignal = true } : new(train, FleetStopDecision.Proceed);
    }

    /// <summary>How many cars of a train stopped at a block signal stand clear of the track behind
    /// it: up to the nearest junction, end of the track or signal facing the same way. Null without a signal.</summary>
    public static int? Places(MixedWorld world, Location signal)
    {
        RailwayHandler Handler(RailComponent rail) => world.Profile.Resolve(rail.Definition).Handler;
        if (world.At(signal)?.Traffic?.Rail is not {} rail || Handler(rail) != RailwayHandler.BlockSystemSignal) return null;
        var at = signal; var go = new Heading(rail.Direction).Opposite; var count = 1;
        while (count < BlockRoute.MaximumVoxels)
        {
            var next = at.Move(go);
            if (Handler(rail) == RailwayHandler.Slope) next = next with { Z = next.Z + SlopeRailwayConstruction.ZDiff(rail.Pattern, go) };
            if (next == signal || world.At(next)?.Traffic?.Rail is not {} behind || !RailwayTopology.HasPort(behind.Pattern, go.Opposite)) break;
            var handler = Handler(behind);
            if (handler == RailwayHandler.Junction) break;
            var came = go.Opposite.Index; go = new(RailwayTopology.Ports(behind.Pattern).First(port => port != came));
            if (handler == RailwayHandler.BlockSystemSignal && behind.Direction == go.Opposite.Index) break;
            at = next; rail = behind; count++;
        }
        return count;
    }

    public static bool IsFacing(MixedWorld world, FleetCarState.Inside state, RailwayHandler handler) =>
        world.At(state.Location)?.Traffic?.Rail is {} rail && world.Profile.Resolve(rail.Definition).Handler == handler &&
        SignalRailwayConstruction.DelegatesStopTime(rail.Direction, state.Heading);
}
