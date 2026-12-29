// ExAV 2.1.1.12 plugin jp.co.tripod.chiname.lib by C477@2両目: the placement and
// removal DummyCars and RoadAccessory share (ControllerImpl, *Contribution.canBeBuilt
// and create); LGPL-2.1-or-later.
using System.Collections.Immutable;
namespace FreeTrain.Online.Simulation;

/// <summary>Places or removes one kind of road decoration in the shared Traffic accessory slot.</summary>
internal static class RoadSlotConstruction
{
    public static RailwayConstructionPlan Reject(MixedWorld world, Location p, bool removal, string reason) =>
        new(new(world, p, p, removal, null, []), reason);

    public static RailwayConstructionPlan Preview(MixedWorld world, Location p, RailwayHandler handler, string? type, bool removal,
        string noRoad, string notFound, Func<RailwayBinding, string?> check, Func<RailwayBinding, RoadComponent, AccessoryComponent> create)
    {
        RailwayConstructionPlan Refuse(string reason) => Reject(world, p, removal, reason);
        if (!world.Terrain.Space.ContainsVoxel(p)) return Refuse("outside");
        var before = world.At(p);
        var traffic = before?.Traffic;
        RailwayBinding? binding = null;
        if (!removal)
        {
            // ExAV binds by contribution ID only; the first of two packs' equal IDs wins.
            binding = world.Profile.Bindings.FirstOrDefault(b => b.Handler == handler && b.Reference.ContributionId == type);
            if (binding == null) return Refuse("unavailableRoadBinding");
            if (check(binding) is {} invalid) return Refuse(invalid);
        }
        // canBeBuilt: a TrafficVoxel with a road. The source remover
        // (ControllerImpl) reports 撤去できません otherwise.
        if (traffic?.Road is not {} road) return Refuse(removal ? notFound : noRoad);
        var existing = traffic.Accessory is {} a ? world.Profile.Resolve(a.Definition).Handler : (RailwayHandler?)null;
        if (removal)
        {
            if (existing != handler) return Refuse(notFound);
        }
        // Adaptation (owner-approved 16 and 29 Dec 2026): the source constructors
        // assign TrafficVoxel.accessory unchecked, replacing a pole or level
        // crossing (whose onRemoved never runs). Placement is refused while
        // another kind of accessory holds the shared slot; the same kind is
        // still replaced, as in the source.
        else if (existing is {} other && other != handler) return Refuse("accessoryOccupied");
        NormalRailwayPlan topology = new(world, p, p, removal, null, [new(p, Heading.North, Heading.South, traffic.Rail, traffic.Rail, false)]);
        // Free, as in the source: neither create spends anything.
        var after = traffic with { Accessory = removal ? null : create(binding!, road) };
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
            return new(topology, candidate, ConstructionBooking.None, [], [], [], losses, handler);
        }
        catch (InvalidOperationException e) when (TrafficLifecycle.Refuses(e)) { return Refuse(e.Message); }
        catch (OverflowException) { return Refuse("constructionOverflow"); }
    }

    public static MixedConstructionState Apply(MixedConstructionState state, RailwayConstructionPlan plan, GameTime time,
        RailwayHandler handler, string invalidPlan, string build, string removal)
    {
        if (!ReferenceEquals(state.World, plan.Source)) throw new InvalidOperationException("staleRevision");
        if (!plan.Legal) throw new InvalidOperationException(plan.Reason);
        if (plan.PreparedHandler != handler || plan.Candidate == null) throw new InvalidOperationException(invalidPlan);
        var w = plan.Candidate;
        return state.Replace(state.World.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, plan.Booking, time,
            plan.Topology.Removal ? removal : build);
    }
}
