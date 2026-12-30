using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    /// <summary>The most monitoring points one signal can watch by command. It keeps the command within the 16 KiB network limit.</summary>
    public const int MaximumSignalPoints = 64;

    // Sets the monitoring points of one pass-monitor signal. The expected set takes the place of a
    // geometry revision, so running trains cannot make the edit stale, but another player's links can.
    private string? LinkSignal(LinkSignalCommand command)
    {
        static Location L(PositionRead p) => new(p.X, p.Y, p.Z);
        try
        {
            if (mixedState is not {} state) return "operationUnavailable";
            var world = state.World; var signal = L(command.Signal);
            bool Is(Location p, RailwayHandler handler) =>
                world.At(p)?.Traffic?.Rail is {} rail && world.Profile.Resolve(rail.Definition).Handler == handler;
            var points = command.Points.Select(L).ToArray();
            if (points.Length > MaximumSignalPoints || points.Distinct().Count() != points.Length) return "invalidInput";
            if (!Is(signal, RailwayHandler.PassMonitorSignal)) return "signalNotFound";
            if (!world.Signals.Points(signal).ToHashSet().SetEquals(command.Expected.Select(L))) return "staleRevision";
            if (!points.All(p => Is(p, RailwayHandler.MonitoringPoint))) return "monitoringPointNotFound";
            var signals = world.Signals.Link(signal, points);
            if (signals.Links.Length > TrainSignals.MaximumLinks) return "signalLinkLimit";
            if (signals.Links.AsSpan().SequenceEqual(world.Signals.Links.AsSpan())) return null;
            var next = world.Replace(world.Revision, world.Terrain, world.Spatial.Capture(), world.Voxels, world.Slopes, world.SpeedLimits, signals: signals);
            var after = state.Successor(state.Revision, new(next, state.Construction.Accounts), state.ConstructionMode);
            MixedWire.ValidateTransition(state, after);
            mixedState = after;
            return null;
        }
        catch (Exception e) when (e is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException)
        { return Rejections.Code(e, "invalidInput"); }
    }

    /// <summary>Why a single-track signal holds the train standing at it, for the signal card.</summary>
    public SignalStatusRead SignalStatus(SignalStatusQuery query)
    {
        lock (gate)
        {
            if (query.Signal is not {} p || query.ExpectedWorldEpoch < 0) throw new ArgumentException("invalidInput");
            if (query.ExpectedWorldEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
            var state = mixedState ?? throw new InvalidOperationException("operationUnavailable");
            var world = state.World; var signal = new Location(p.X, p.Y, p.Z);
            if (TrainSignalRules.Places(world, signal) is not {} cars) throw new InvalidOperationException("signalNotFound");
            var train = world.At(signal)!.Traffic!.Car is {} car ? world.Fleet!.Train(car.TrainId) : null;
            if (train?.Head.State is not FleetCarState.Inside head || head.Location != signal || !TrainSignalRules.IsFacing(world, head, RailwayHandler.SingleTrackSignal))
                return new(query, cars, null, [], 0, true);
            var answer = TrainSignalRules.Ask(world, train, state.Clock.Time);
            return new(query, cars, train.Id, answer.MayGo ? [] : [.. answer.Blockers], answer.Route.Voxels.Length, answer.Route.Complete);
        }
    }
}
