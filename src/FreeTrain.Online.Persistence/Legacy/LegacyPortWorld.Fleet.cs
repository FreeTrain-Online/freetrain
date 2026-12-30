using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

public static partial class LegacyPortWorldBuilder
{
    private sealed partial class Builder
    {
        private const string TrainType = "freetrain.world.rail.Train";

        // ExAV Train, TrainCar, TrainGroup and the train controllers become the port's FleetGraph. The
        // simple and delegation controllers are ExAV singletons and the port's two built-ins; a TAT
        // controller is the port's timetable controller (its bundled provider). Cars inside the world
        // occupy their traffic voxels' car slot, as TrafficVoxel._car does at runtime.
        private FleetGraph? Fleet(RailwayPart railway)
        {
            var fleetProfile = profile.FleetProfile;
            if (w.Trains.Count == 0 && w.TrainControllers.Count == 0 && w.TrainGroups.Count <= 1)
            {
                if (fleetProfile is null) return null;
            }
            if (fleetProfile is null) throw new ArgumentException("the profile binds no fleet");
            var simple = Allocate();
            var delegation = Allocate();
            var controllers = new List<FleetController> { new(simple, 0, "Simple", FleetControllerKind.Simple), new(delegation, 0, "Delegation", FleetControllerKind.Delegation) };
            var controllerIds = new Dictionary<int, long>();
            foreach (var c in w.TrainControllers)
            {
                if (c.Kind != LegacyControllerKind.Tat) throw new ArgumentException($"controller {c.SourceId} ({c.Kind}) has no port binding");
                var provider = fleetProfile.Providers.FirstOrDefault(p => p.Kind == FleetControllerKind.Timetable)
                    ?? throw new ArgumentException("the profile binds no timetable controller");
                var id = Allocate(c.SourceId);
                controllerIds[c.SourceId] = id;
                controllers.Add(new(id, 0, ControllerName(c.Name), FleetControllerKind.Timetable, provider.Binding,
                    [.. c.Stations.Select(Harbor)], [.. c.Junctions.Select(Junction)]));
            }
            long? Controller(LegacyControllerRef? r, long fallback) => r is null ? fallback : r.Kind switch
            {
                LegacyControllerKind.Simple => simple,
                LegacyControllerKind.Delegation => delegation,
                LegacyControllerKind.Tat when r.ControllerId is { } c && controllerIds.TryGetValue(c, out var id) => id,
                _ => throw new ArgumentException($"controller reference {r.Kind} has no port controller"),
            };
            var groupIds = w.TrainGroups.ToDictionary(g => g.SourceId, g => Allocate(g.SourceId));
            var trains = new List<FleetTrain>();
            foreach (var t in w.Trains)
            {
                var stock = definitions.Train(Resolve(t.Contribution!)) ?? throw new ArgumentException($"train {t.Contribution} has no port binding");
                var formation = stock.Create(t.Cars.Count);
                var id = Allocate(t.SourceId);
                var cars = ImmutableArray.CreateBuilder<FleetCar>(t.Cars.Count);
                for (var i = 0; i < t.Cars.Count; i++)
                {
                    var c = t.Cars[i];
                    var original = t.IsReversed ? t.Cars.Count - i - 1 : i;
                    var carId = Allocate(c.SourceId);
                    var definition = formation.Cars[original].Reference;
                    var state = CarState(c.State);
                    if (state is FleetCarState.Inside inside)
                    {
                        if (!railway.Voxels.TryGetValue(inside.Location, out var v) || v.Traffic?.Rail is null)
                            throw new ArgumentException($"car {c.SourceId} at {inside.Location} is not on a rail");
                        railway.Voxels[inside.Location] = v with { Traffic = v.Traffic with { Car = new(definition, id, carId) } };
                    }
                    cars.Add(new(carId, 0, original, definition, state));
                }
                var operational = t.StateName switch
                {
                    "Unplaced" => TrainOperationalState.Unplaced,
                    "Moving" => TrainOperationalState.Moving,
                    "StoppingAtStation" => TrainOperationalState.StoppingAtStation,
                    "StoppingAtSignal" => TrainOperationalState.StoppingAtSignal,
                    "EmergencyStopping" => TrainOperationalState.EmergencyStopping,
                    // FreeTrain Ex's signal test build of 2008: held at a pass-monitor signal. The signal is plain track here,
                    // so the train's next clock call moves it on.
                    "5" => TrainOperationalState.StoppingAtSignal,
                    _ => throw new ArgumentException($"train {t.SourceId} state {t.StateName} has no port state"),
                };
                var group = t.GroupId is { } g && groupIds.TryGetValue(g, out var gid) ? gid : groupIds[w.RootTrainGroupId];
                var origin = t.PassengerSourceState is { } ps ? CarState(ps) as FleetCarState.Placed : null;
                // Train's constructor default is the simple controller (CASCADE-F02).
                trains.Add(new(id, 0, TrainName(t), stock.Binding, group, Controller(t.Controller, simple), cars.MoveToImmutable(), t.IsReversed, operational,
                    Math.Clamp(t.Passenger, 0, formation.PackedCapacity), origin, t.Forwarding, Math.Max(0, t.MoveCount), Math.Max(0, t.StopCallCount), t.BoughtAt?.Minutes));
                if (operational != TrainOperationalState.Unplaced)
                {
                    // Train.clockHandler: the train's next one-shot, "train/{id}" in the port.
                    if (OneShot(t.SourceId, TrainType, "clockHandler", MixedSessionState.TrainHandler(id)) is null)
                        Register(MixedSessionState.TrainHandler(id), now + 1, 0, t.SourceId, "a placed train had no clock callback queued");
                }
                else if (oneShots[t.SourceId].Any(e => e.Handler.DeclaringType == TrainType))
                    foreach (var e in oneShots[t.SourceId]) consumed.Add(e.SourceId); // an unplaced train's stale callback (ExAV ignores it)
            }
            var groups = new List<FleetGroup>();
            foreach (var g in w.TrainGroups)
            {
                var id = groupIds[g.SourceId];
                long? parent = g.ParentId is { } p && groupIds.TryGetValue(p, out var pid) ? pid : null;
                if (g.SourceId != w.RootTrainGroupId && parent is null) parent = groupIds[w.RootTrainGroupId];
                // TrainGroup's constructor default is the delegation controller (CASCADE-F02); a null field stays null.
                long? controller = g.Controller is null ? null : Controller(g.Controller, delegation);
                groups.Add(new(id, 0, GroupName(g.Name), g.SourceId == w.RootTrainGroupId ? null : parent, controller, []));
            }
            groups = [.. groups.Select(g => g with { Members = [.. groups.Where(c => c.ParentId == g.Id).Select(c => c.Id).Concat(trains.Where(t => t.GroupId == g.Id).Select(t => t.Id))] })];
            return new(fleetProfile, groupIds[w.RootTrainGroupId], trains, groups, controllers);
        }

        private static FleetCarState CarState(LegacyCarState s) => s.Kind switch
        {
            LegacyCarStateKind.Unplaced => new FleetCarState.Unplaced(),
            LegacyCarStateKind.Inside => new FleetCarState.Inside(L(s.Location!.Value), new(s.Direction!.Value.Index)),
            LegacyCarStateKind.Outside => new FleetCarState.Outside(L(s.Location!.Value), new(s.Direction!.Value.Index), Math.Clamp(s.TimeLeft ?? 0, 0, 100)),
            _ => throw new ArgumentException($"car state {s.Kind}"),
        };

        private static string Valid(string? name, string fallback) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 256 && !name.Any(char.IsControl) ? name : fallback;
        private static string TrainName(LegacyTrain t) => Valid(t.Name, "Train");
        private static string GroupName(string name) => Valid(name, "Group");
        private static string ControllerName(string? name) => Valid(name, "Timetable");

        // TATTrainController: station handlers (pass, fixed duration, once a day, advanced rules) and
        // junction rules keyed by location, as the port's timetable harbors and junctions.
        private static FleetHarborSetting Harbor(LegacyTatStationHandler h) => h.Kind switch
        {
            LegacyTatHandlerKind.Pass => new(L(h.Location), FleetHarborKind.Pass, 0, false),
            LegacyTatHandlerKind.FixedDuration => new(L(h.Location), FleetHarborKind.Fixed, (int)(h.DurationMinutes ?? 0), h.TurnAround ?? false),
            LegacyTatHandlerKind.OnceADay => new(L(h.Location), FleetHarborKind.Daily, h.Minutes ?? 0, h.TurnAround ?? false),
            LegacyTatHandlerKind.Advanced => new(L(h.Location), FleetHarborKind.Advanced, 0, false, [.. (h.Rules ?? []).Select(r => Rule(r, false))]),
            _ => throw new ArgumentException($"TAT handler {h.Kind}"),
        };

        private static FleetJunctionSetting Junction(LegacyTatJunction j) =>
            new(L(j.Location), JunctionRoute(j.DefaultRoute), [.. j.Rules.Select(r => Rule(r, true))]);

        private static FleetJunctionRoute JunctionRoute(int value) => Enum.IsDefined(typeof(FleetJunctionRoute), value) ? (FleetJunctionRoute)value
            : throw new ArgumentException($"junction route {value}");

        // JunctionRoute {Straight, Curve}; StationAction {pass, stop, go, reverse, forwarding, rforwarding, reverse2, rforwarding2}.
        private static FleetTimetableRule Rule(LegacyTatRule r, bool junction) =>
            new(r.Mask.Month, r.Mask.Day, r.Mask.DayOfWeek, r.Mask.Hour, r.Mask.Minutes, (junction, r.Value) switch
            {
                (true, 0) => FleetRuleAction.Straight,
                (true, 1) => FleetRuleAction.Curve,
                (false, >= 0 and <= 5) => (FleetRuleAction)r.Value,
                (false, 6) => FleetRuleAction.Reverse2,
                (false, 7) => FleetRuleAction.RForwarding2,
                _ => throw new ArgumentException($"timetable rule value {r.Value}"),
            });
    }
}
