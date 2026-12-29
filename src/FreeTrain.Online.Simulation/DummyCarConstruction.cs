// Retired into core from ExAV 2.1.1.12 plugin jp.co.tripod.chiname.lib ("Pedestrian Crossings" / 横断歩道)
// by C477@2両目 (plugins/jp.co.tripod.chiname.lib/src/DummyCars: DummyCarContribution,
// DummyCar, ControllerImpl) and Traffic; LGPL-2.1-or-later. STRETCH-ROAD-CARS.
using System.Collections.Immutable;
namespace FreeTrain.Online.Simulation;

public static class DummyCarConstruction
{
    // DummyCarContribution.create: sprite 0 for a road with a north edge, else 1.
    // Adaptation: ExAV tests only the north bit, so a dead end whose only edge is
    // south drew the E–W sprite. A road with N/S edges and no E/W edge now takes
    // the N–S sprite and the reverse; junctions keep the source north-bit rule.
    public static int Axis(int edges)
    {
        bool north = (edges & 1) != 0, east = (edges & 4) != 0, south = (edges & 16) != 0, west = (edges & 64) != 0;
        if ((north || south) && !east && !west) return 0;
        if ((east || west) && !north && !south) return 1;
        return north ? 0 : 1;
    }

    public static RailwayConstructionPlan Preview(MixedWorld world, Location p, string? type, int? color, bool removal = false)
    {
        if (removal ? type != null || color != null : type is not {Length: > 0 and <= 512} || color is null)
            return RoadSlotConstruction.Reject(world, p, removal, "invalidInput");
        // Adaptation (owner-approved 16 Dec 2026): ExAV 撤去 clears ANY
        // accessory on a road voxel, removing electric poles and briefly a
        // crossing that onModified recreates. The car remover removes cars only.
        return RoadSlotConstruction.Preview(world, p, RailwayHandler.DummyCar, type, removal, "carTarget", "carNotFound",
            b => color < 0 || color >= b.Colors ? "invalidInput" : null,
            (b, road) => new(b.Reference, Axis(road.Edges), color!.Value));
    }

    public static MixedConstructionState Apply(MixedConstructionState state, RailwayConstructionPlan plan, GameTime time) =>
        RoadSlotConstruction.Apply(state, plan, time, RailwayHandler.DummyCar, "invalidDummyCarPlan", "dummyCarBuild", "dummyCarRemoval");
}
