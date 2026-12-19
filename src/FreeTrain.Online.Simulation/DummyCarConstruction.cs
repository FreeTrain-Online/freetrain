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
        var cells = ImmutableArray.CreateBuilder<NormalRailwayCell>();
        NormalRailwayPlan Topology() => new(world, p, p, removal, null, cells.ToImmutable());
        RailwayConstructionPlan Reject(string reason) => new(Topology(), reason);
        if (removal ? type != null || color != null : type is not {Length: > 0 and <= 512} || color is null)
            return Reject("invalidInput");
        if (!world.Terrain.Space.ContainsVoxel(p)) return Reject("outside");
        var before = world.At(p);
        var traffic = before?.Traffic;
        RailwayBinding? binding = null;
        if (!removal)
        {
            binding = world.Profile.Bindings.SingleOrDefault(b => b.Handler == RailwayHandler.DummyCar && b.Reference.ContributionId == type);
            if (binding == null) return Reject("unavailableRoadBinding");
            if (color < 0 || color >= binding.Colors) return Reject("invalidInput");
        }
        // DummyCarContribution.canBeBuilt: a TrafficVoxel with a road. Its
        // remover (ControllerImpl) reports 撤去できません otherwise.
        if (traffic?.Road is not {} road) return Reject(removal ? "carNotFound" : "carTarget");
        var existing = traffic.Accessory is {} a ? world.Profile.Resolve(a.Definition).Handler : (RailwayHandler?)null;
        if (removal)
        {
            // Adaptation (owner-approved 16 Dec 2026): ExAV 撤去 clears ANY
            // accessory on a road voxel, removing electric poles and briefly a
            // crossing that onModified recreates. The car remover removes cars only.
            if (existing != RailwayHandler.DummyCar) return Reject("carNotFound");
        }
        // Adaptation (owner-approved 16 Dec 2026): ExAV DummyCar's constructor
        // assigns TrafficVoxel.accessory unchecked, replacing a pole or level
        // crossing (whose onRemoved never runs). Placement is refused while
        // another kind of accessory holds the shared slot; a car still replaces
        // a car, as in the source.
        else if (existing is {} other && other != RailwayHandler.DummyCar) return Reject("accessoryOccupied");
        cells.Add(new(p, Heading.North, Heading.South, traffic.Rail, traffic.Rail, false));
        // Free, as in the source: DummyCar.create spends nothing.
        var after = traffic with { Accessory = removal ? null : new(binding!.Reference, Axis(road.Edges), color!.Value) };
        try
        {
            after = TrafficLifecycle.Refresh(world.Profile, after);
            var entities = world.Spatial.Entities.ToDictionary(e => e.Id);
            var voxels = world.Voxels.ToDictionary(v => v.Position);
            voxels[p] = before! with { Traffic = after };
            entities[before!.OwnerId] = entities[before.OwnerId] with { Revision = checked(entities[before.OwnerId].Revision + 1) };
            var candidate = world.Replace(world.Revision, world.Terrain,
                new(world.Spatial.NextEntityId, entities.Values.OrderBy(e => e.Id).ToImmutableArray()), voxels.Values, world.Slopes);
            var losses = traffic.Accessory is {} old ? new[] { new RailwayComponentLoss(p, old) } : [];
            return new(Topology(), candidate, ConstructionBooking.None, [], [], [], losses, RailwayHandler.DummyCar);
        }
        catch (InvalidOperationException e) when (e.Message is "unavailableCrossingBinding" or "roadCarCrossing") { return Reject(e.Message); }
        catch (OverflowException) { return Reject("constructionOverflow"); }
    }

    public static MixedConstructionState Apply(MixedConstructionState state, RailwayConstructionPlan plan, GameTime time)
    {
        if (!ReferenceEquals(state.World, plan.Source)) throw new InvalidOperationException("staleRevision");
        if (!plan.Legal) throw new InvalidOperationException(plan.Reason);
        if (plan.PreparedHandler != RailwayHandler.DummyCar || plan.Candidate == null) throw new InvalidOperationException("invalidDummyCarPlan");
        var w = plan.Candidate;
        return state.Replace(state.World.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, plan.Booking, time,
            plan.Topology.Removal ? "dummyCarRemoval" : "dummyCarBuild");
    }
}
