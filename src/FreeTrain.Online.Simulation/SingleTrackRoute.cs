// STRETCH-TRAIN-SIGNALS: the track a train will use from where it stands to the next
// single-track signal that faces it. It repeats FleetMovement's steps without moving anything.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

/// <param name="Voxels">The track after the train's first car, in driving order and without repeats.</param>
/// <param name="Ends">The single-track signals where the route ends. Timed diagram rules can give several.</param>
/// <param name="Complete">False when the search stopped at <see cref="MaximumVoxels"/> without finding every end.</param>
public sealed record SingleTrackRoute(ImmutableArray<Location> Voxels, ImmutableArray<Location> Ends, bool Complete)
{
    public const int MaximumVoxels = 1024;

    // One car of the imagined train and the cars behind it.
    private sealed record Car(FleetCarState.Inside State, Car? Behind);

    public static SingleTrackRoute Find(MixedWorld world, FleetTrain train, GameTime? time)
    {
        var fleet = world.Fleet!;
        var controller = fleet.EffectiveController(train.Id);
        var voxels = ImmutableArray.CreateBuilder<Location>(); var known = new HashSet<Location>();
        var ends = ImmutableArray.CreateBuilder<Location>();
        // Turned tells apart a train that has just turned round, since it leaves without being stopped again.
        var seen = new HashSet<(Location, int, bool Turned)>();
        var work = new Stack<(Car Head, bool Turned)>();
        var complete = true;
        Car? consist = null;
        foreach (var car in train.Cars.Reverse())
            consist = car.State is FleetCarState.Inside inside ? new(inside, consist) : consist;
        if (consist == null) return new([], [], true);
        // The signal lets the train go straight on from its own voxel.
        work.Push((consist, true));
        while (work.TryPop(out var item))
        {
            var (head, turned) = item;
            if (!seen.Add((head.State.Location, head.State.Heading.Index, turned))) continue;
            var (goesOn, turns) = turned ? (true, false) : Stop(world, train, controller, head.State);
            if (turns && Turn(head) is {} back) work.Push((back, true));
            if (!goesOn) continue;
            var any = false;
            foreach (var next in Next(head.State))
            {
                any = true;
                if (next is not {} state) continue; // left the map
                if (known.Add(state.Location))
                {
                    if (voxels.Count == MaximumVoxels) { complete = false; work.Clear(); break; }
                    voxels.Add(state.Location);
                }
                // Only a signal the train will obey ends the route. One that faces the other way does not: the
                // train would set out without having reserved a place to stop.
                if (TrainSignalRules.IsFacing(world, state, RailwayHandler.SingleTrackSignal))
                {
                    if (!ends.Contains(state.Location)) ends.Add(state.Location);
                }
                else work.Push((new(state, head), false));
            }
            // The end of the track turns a train round once. If it cannot leave either way, it stays.
            if (!any && Turn(head) is {} returned) work.Push((returned, true));
        }
        return new(voxels.ToImmutable(), ends.ToImmutable(), complete);

        // Every direction the diagram can take from here: the end of the track gives none, the map edge gives null.
        IEnumerable<FleetCarState.Inside?> Next(FleetCarState.Inside state)
        {
            var rail = world.At(state.Location)!.Traffic!.Rail!;
            foreach (var go in Headings(state, rail))
            {
                var location = state.Location.Move(go);
                if (world.Profile.Resolve(rail.Definition).Handler == RailwayHandler.Slope)
                    location = location with { Z = checked(location.Z + SlopeRailwayConstruction.ZDiff(rail.Pattern, state.Heading)) };
                if (world.Terrain.IsTrainBorder(location)) yield return null;
                else if (world.At(location)?.Traffic?.Rail is {} destination && RailwayTopology.HasPort(destination.Pattern, go.Opposite))
                    yield return new(location, go);
            }
        }

        IEnumerable<Heading> Headings(FleetCarState.Inside state, RailComponent rail)
        {
            var handler = world.Profile.Resolve(rail.Definition).Handler;
            if (handler == RailwayHandler.Junction && controller.Kind == FleetControllerKind.Timetable && !controller.Junctions.IsDefault &&
                controller.Junctions.SingleOrDefault(j => j.Location == state.Location) is { Rules.IsDefaultOrEmpty: false } setting)
                // Timed rules can change while the train is under way, so every branch they name counts.
                return setting.Rules.Select(r => r.Action == FleetRuleAction.Curve ? FleetJunctionRoute.Curve : FleetJunctionRoute.Straight)
                    .Append(setting.DefaultRoute).Distinct().Select(route => FleetRailGuidance.Guide(handler, rail.Pattern, state.Heading, route)).Distinct();
            return [FleetRailGuidance.GuideHead(world, fleet, train, state.Location, rail, state.Heading, time)];
        }

        // As FleetReversal.Reverse: each car keeps its place and faces the other way, and the last becomes the first.
        Car? Turn(Car head)
        {
            var rail = world.At(head.State.Location)!.Traffic!.Rail!;
            var heading = FleetRailGuidance.GuideHead(world, fleet, train, head.State.Location, rail, head.State.Heading, time).Opposite;
            Car? result = null; Car? car = head;
            for (var n = 0; n < train.Cars.Length; n++)
            {
                if (car == null) return null; // the last car is outside the map, and so is the turned train's first
                result = new(new(car.State.Location, heading), result);
                heading = car.State.Heading.Opposite;
                car = car.Behind;
            }
            return result;
        }
    }

    // Whether a train arriving here can go on, turn round, or either, by its diagram.
    private static (bool GoesOn, bool Turns) Stop(MixedWorld world, FleetTrain train, FleetController controller, FleetCarState.Inside head)
    {
        if (controller.Kind != FleetControllerKind.Timetable || controller.Harbors.IsDefaultOrEmpty) return (true, false);
        var voxel = world.At(head.Location)!;
        Location key;
        if (world.Stations?.Yard(voxel.OwnerId) is {} yard)
        {
            if (StationYardStop.Host(world, train, yard.Platform, yard.Yard, head) is not {} station) return (true, false);
            key = station.Location;
        }
        else if (TrainSignalRules.IsFacing(world, head, RailwayHandler.Signal)) key = head.Location;
        else return (true, false);
        if (controller.Harbors.SingleOrDefault(h => h.Location == key) is not {} setting) return (true, false);
        if (setting.Kind != FleetHarborKind.Advanced) return (!setting.Reverse, setting.Reverse);
        var actions = (setting.Rules.IsDefault ? [] : setting.Rules).Select(r => r.Action).ToArray();
        var turns = actions.Any(a => a is FleetRuleAction.Reverse or FleetRuleAction.ReverseForwarding or FleetRuleAction.Reverse2 or FleetRuleAction.RForwarding2);
        return (!turns || actions.Any(a => a is FleetRuleAction.Pass or FleetRuleAction.Go or FleetRuleAction.Forwarding), turns);
    }
}
