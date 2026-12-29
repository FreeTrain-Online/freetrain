// Retired into core from ExAV 2.1.1.12 plugin jp.co.tripod.chiname.lib ("Pedestrian Crossings" / 横断歩道)
// by C477@2両目 (plugins/jp.co.tripod.chiname.lib/src/RoadAccessory: RoadAccessoryContribution,
// RoadAccessory, ControllerImpl) and Traffic; LGPL-2.1-or-later.
namespace FreeTrain.Online.Simulation;

public static class RoadAccessoryConstruction
{
    // RoadAccessoryContribution.create: sprite 1 (N–S) for a road with a north
    // edge, else 0 (E–W): the reverse of DummyCar's numbering. A dead end uses
    // its own axis, the same adaptation as DummyCarConstruction.Axis.
    public static int Axis(int edges) => 1 - DummyCarConstruction.Axis(edges);

    public static RailwayConstructionPlan Preview(MixedWorld world, Location p, string? type, bool removal = false)
    {
        if (removal ? type != null : type is not {Length: > 0 and <= 512})
            return RoadSlotConstruction.Reject(world, p, removal, "invalidInput");
        // Adaptation (owner-approved 29 Dec 2026, as for cars): ExAV 撤去 clears
        // ANY accessory on a road voxel; this remover removes road accessories only.
        return RoadSlotConstruction.Preview(world, p, RailwayHandler.RoadAccessory, type, removal,
            "roadAccessoryTarget", "roadAccessoryNotFound", _ => null, (b, road) => new(b.Reference, Axis(road.Edges)));
    }

    public static MixedConstructionState Apply(MixedConstructionState state, RailwayConstructionPlan plan, GameTime time) =>
        RoadSlotConstruction.Apply(state, plan, time, RailwayHandler.RoadAccessory, "invalidRoadAccessoryPlan", "roadAccessoryBuild", "roadAccessoryRemoval");
}
