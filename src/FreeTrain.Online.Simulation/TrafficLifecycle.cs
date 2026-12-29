// ExAV 883cf7d TrafficVoxel.onModified/shouldHaveCrossing; LGPL-2.1-or-later.
namespace FreeTrain.Online.Simulation;

public static class TrafficLifecycle
{
    public static bool HasCrossing(TrafficComponents traffic)
    {
        if (traffic.Rail is not {} rail || traffic.Road is not {} road) return false;
        var ports=RailwayTopology.Ports(rail.Pattern);
        return ports.Length==2 && ports[0]%2==0 && (ports[0]+4)%8==ports[1] &&
            (road.Edges & (1<<((ports[0]+2)%8)))!=0 && (road.Edges & (1<<((ports[0]+6)%8)))!=0;
    }

    /// <summary>A decoration of the road itself (DummyCar or RoadAccessory): it lives and goes with its road.</summary>
    public static bool IsRoadDecoration(RailwayHandler handler) => handler is RailwayHandler.DummyCar or RailwayHandler.RoadAccessory;
    /// <summary>Whether <paramref name="e"/> is a <see cref="Refresh"/> refusal, whose message is the plan's reason.</summary>
    public static bool Refuses(InvalidOperationException e) => e.Message is "unavailableCrossingBinding" or "roadCarCrossing" or "roadAccessoryCrossing";

    // Run after rail/road/accessory setters, including null pole removal. A pole
    // suppresses a crossing; removing it can immediately recreate the crossing.
    public static TrafficComponents Refresh(RailwayProfile profile, TrafficComponents traffic)
    {
        // Adaptation (STRETCH-ROAD-CARS, owner-approved 16 Dec 2026): ExAV
        // AbstractRoadContributionImpl.remove detaches the road but keeps a
        // DummyCar accessory, leaving a roadless car the car remover cannot
        // reach (DummyCarContribution.canBeBuilt needs a road). Removing a
        // voxel's road removes its dummy car too, reported as an accessory loss.
        // A RoadAccessory follows the same rule (owner-approved 29 Dec 2026).
        if (traffic.Road == null && traffic.Accessory is {} decoration && IsRoadDecoration(profile.Resolve(decoration.Definition).Handler))
            traffic = traffic with { Accessory = null };
        // Adaptation (STRETCH-ROAD-CARS, owner decision 16 Dec 2026): ExAV's
        // onModified only creates an RRCrossing into an empty slot, so straight
        // track laid across a DummyCar's road kept the car and drew no crossing.
        // Track or road that would make a crossing under a car or road accessory is refused.
        if (HasCrossing(traffic) && traffic.Accessory is {} parked && profile.Resolve(parked.Definition).Handler is var held && IsRoadDecoration(held))
            throw new InvalidOperationException(held == RailwayHandler.DummyCar ? "roadCarCrossing" : "roadAccessoryCrossing");
        if (!HasCrossing(traffic))
            return traffic.Accessory is {} a && profile.Resolve(a.Definition).Handler == RailwayHandler.Crossing
                ? traffic with { Accessory = null } : traffic;
        if (traffic.Accessory != null) return traffic;
        var matches = profile.Bindings.Where(b => b.Handler == RailwayHandler.Crossing).Take(2).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("unavailableCrossingBinding");
        return traffic with { Accessory = new(matches[0].Reference) };
    }
}
