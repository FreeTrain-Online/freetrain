// Signals that hold a train (STRETCH-TRAIN-SIGNALS). The pass-monitor signal and its
// monitoring point follow nanashi's PassMonitorSignal plugin 0.1.0.0 (ExAV 2.0.2.1 and
// 2.0.2.2), LGPL-2.1-or-later. The single-track signal is original to this project.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

/// <summary>One pass-monitor signal watching one monitoring point. Both sides can have many links.</summary>
public sealed record SignalLink(Location Signal, Location Point);

/// <summary>The track a train may use until it reaches the next single-track signal, in driving order.</summary>
public sealed record RouteReservation(long TrainId, ImmutableArray<Location> Voxels)
{
    public bool Equals(RouteReservation? other) =>
        other != null && TrainId == other.TrainId && Voxels.AsSpan().SequenceEqual(other.Voxels.AsSpan());
    public override int GetHashCode() => HashCode.Combine(TrainId, Voxels.Length);
}

/// <summary>What the signals of a world remember. Links are sorted, and reservations never overlap.</summary>
public sealed record TrainSignals(ImmutableArray<SignalLink> Links, ImmutableArray<RouteReservation> Reservations)
{
    public const int MaximumLinks = 4096;
    public static TrainSignals Empty { get; } = new([], []);
    public bool IsEmpty => Links.IsEmpty && Reservations.IsEmpty;

    public RouteReservation? Reservation(long trainId)
    {
        foreach (var r in Reservations) if (r.TrainId == trainId) return r;
        return null;
    }

    public IEnumerable<Location> Points(Location signal) => Links.Where(l => l.Signal == signal).Select(l => l.Point);

    public TrainSignals Reserve(long trainId, ImmutableArray<Location> voxels)
    {
        var next = new RouteReservation(trainId, voxels);
        if (Reservation(trainId) is {} current)
            return current.Equals(next) ? this : this with { Reservations = Reservations.Replace(current, next) };
        return this with { Reservations = Reservations.Add(next).Sort((a, b) => a.TrainId.CompareTo(b.TrainId)) };
    }

    public TrainSignals Release(long trainId) =>
        Reservation(trainId) is {} current ? this with { Reservations = Reservations.Remove(current) } : this;

    /// <summary>A reservation ends when the train's first car is no longer on the reserved track.</summary>
    public TrainSignals Follow(FleetTrain train) =>
        Reservation(train.Id) is {} r && !(train.Head.State is FleetCarState.Inside head && r.Voxels.Contains(head.Location)) ? Release(train.Id) : this;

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
        var reservations = Reservations.Where(r => fleet != null && fleet.TryGetTrain(r.TrainId, out var train) && train!.State != TrainOperationalState.Unplaced)
            .Select(r => r.Voxels.All(rails.ContainsKey) ? r : r with { Voxels = r.Voxels.RemoveAll(p => !rails.ContainsKey(p)) })
            .Where(r => !r.Voxels.IsEmpty).ToImmutableArray();
        return links.Length == Links.Length && reservations.AsSpan().SequenceEqual(Reservations.AsSpan()) ? this : new(links, reservations);
    }

    internal void Validate(MixedWorld world)
    {
        if (Links.IsDefault || Reservations.IsDefault || Links.Length > MaximumLinks || Reservations.Length > StockAdmission.MaximumFleetTrains)
            throw new ArgumentException("Invalid train signal state.");
        bool Is(Location p, RailwayHandler handler) =>
            world.At(p)?.Traffic?.Rail is {} rail && world.Profile.Resolve(rail.Definition).Handler == handler;
        if (Links.Any(l => l is null || !Is(l.Signal, RailwayHandler.PassMonitorSignal) || !Is(l.Point, RailwayHandler.MonitoringPoint)) ||
            !Sorted(Links).AsSpan().SequenceEqual(Links.AsSpan()))
            throw new ArgumentException("Invalid signal link.");
        var reserved = new HashSet<Location>();
        for (var i = 0; i < Reservations.Length; i++)
        {
            var r = Reservations[i];
            if (r is null || r.Voxels.IsDefaultOrEmpty || r.Voxels.Length > SingleTrackRoute.MaximumVoxels ||
                i > 0 && Reservations[i - 1].TrainId >= r.TrainId || world.Fleet == null ||
                !world.Fleet.TryGetTrain(r.TrainId, out var train) || train!.State == TrainOperationalState.Unplaced ||
                r.Voxels.Any(p => world.At(p)?.Traffic?.Rail == null || !reserved.Add(p)))
                throw new ArgumentException("Invalid route reservation.");
        }
    }
}

/// <summary>What a single-track signal would answer the train standing at it, and why.</summary>
/// <param name="Blockers">The trains in the way, in the order the route meets them. Empty when the train may go.</param>
public sealed record SingleTrackAnswer(SingleTrackRoute Route, ImmutableArray<long> Blockers, bool Swaps)
{
    public bool MayGo => Blockers.IsEmpty || Swaps;
}

public static class TrainSignalRules
{
    // Called for a train whose first car faces the signal. The result replaces the train's reservation.
    internal static FleetStopResult SingleTrack(MixedWorld world, FleetTrain train, GameTime? time)
    {
        var answer = Ask(world, train, time);
        return answer.MayGo
            ? new(train, FleetStopDecision.Proceed) { Signals = answer.Route.Voxels.IsEmpty ? world.Signals.Release(train.Id) : world.Signals.Reserve(train.Id, answer.Route.Voxels) }
            : new(train, FleetStopDecision.Wait(1)) { Signals = world.Signals.Release(train.Id), HeldAtSignal = true };
    }

    public static SingleTrackAnswer Ask(MixedWorld world, FleetTrain train, GameTime? time)
    {
        var route = SingleTrackRoute.Find(world, train, time);
        var blockers = Blockers(world, train.Id, route);
        return new(route, blockers, blockers.Length == 1 && MaySwap(world, train, route, blockers[0], time));
    }

    private static ImmutableArray<long> Blockers(MixedWorld world, long trainId, SingleTrackRoute route)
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
    // signal where this route ends, its own route is free but for this train, and the two routes
    // never meet. This train must also fit between here and the other's last car. It then clears
    // the place the other one needs, even if it has to wait behind it.
    private static bool MaySwap(MixedWorld world, FleetTrain train, SingleTrackRoute route, long otherId, GameTime? time)
    {
        var other = world.Fleet!.Train(otherId);
        if (other.State != TrainOperationalState.StoppingAtSignal || world.Signals.Reservation(otherId) != null ||
            other.Head.State is not FleetCarState.Inside head || !route.Ends.Contains(head.Location) || !IsFacing(world, head, RailwayHandler.SingleTrackSignal))
            return false;
        var standing = other.Cars.Select(c => c.State).OfType<FleetCarState.Inside>().Select(i => i.Location).ToHashSet();
        if (route.Voxels.TakeWhile(p => !standing.Contains(p)).Count() < train.Cars.Length) return false;
        var back = SingleTrackRoute.Find(world, other, time);
        return !back.Voxels.Any(route.Voxels.ToHashSet().Contains) && Blockers(world, otherId, back) is var blockers &&
            blockers.All(id => id == train.Id);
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

    /// <summary>How many cars of a train stopped at a single-track signal stand clear of the track behind
    /// it: up to the nearest junction, end of the track or signal facing the same way. Null without a signal.</summary>
    public static int? Places(MixedWorld world, Location signal)
    {
        RailwayHandler Handler(RailComponent rail) => world.Profile.Resolve(rail.Definition).Handler;
        if (world.At(signal)?.Traffic?.Rail is not {} rail || Handler(rail) != RailwayHandler.SingleTrackSignal) return null;
        var at = signal; var go = new Heading(rail.Direction).Opposite; var count = 1;
        while (count < SingleTrackRoute.MaximumVoxels)
        {
            var next = at.Move(go);
            if (Handler(rail) == RailwayHandler.Slope) next = next with { Z = next.Z + SlopeRailwayConstruction.ZDiff(rail.Pattern, go) };
            if (next == signal || world.At(next)?.Traffic?.Rail is not {} behind || !RailwayTopology.HasPort(behind.Pattern, go.Opposite)) break;
            var handler = Handler(behind);
            if (handler == RailwayHandler.Junction) break;
            var came = go.Opposite.Index; go = new(RailwayTopology.Ports(behind.Pattern).First(port => port != came));
            if (handler == RailwayHandler.SingleTrackSignal && behind.Direction == go.Opposite.Index) break;
            at = next; rail = behind; count++;
        }
        return count;
    }

    public static bool IsFacing(MixedWorld world, FleetCarState.Inside state, RailwayHandler handler) =>
        world.At(state.Location)?.Traffic?.Rail is {} rail && world.Profile.Resolve(rail.Definition).Handler == handler &&
        SignalRailwayConstruction.DelegatesStopTime(rail.Direction, state.Heading);
}
