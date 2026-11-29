// ExAV 883cf7d RoadPattern, AbstractRoadContributionImpl, AbstractLineController
// and TrafficVoxel. Original authors, LGPL-2.1-or-later.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public static class RoadPattern
{
    public static int Attach(int mask, Heading direction) => mask | Bit(direction);
    public static int DetachAxis(int mask, Heading direction) => mask & ~(Bit(direction) | Bit(direction.Opposite));

    private static int Bit(Heading direction) => direction.IsCardinal
        ? 1 << (direction.Index / 2)
        : throw new ArgumentException("Roads require a cardinal direction.");
}

public sealed record RoadRouteCell(Location Position, RoadComponent? Before, RoadComponent? After, bool ProtectedByTrain,
    long Cost, bool CreatesCrossing);
public sealed record RoadLoss(string Kind, Location Position, long OwnerId);

public sealed class RoadConstructionPlan
{
    public bool Legal => Reason == null;
    public string? Reason { get; }
    public ImmutableArray<RoadRouteCell> Cells { get; }
    public ImmutableArray<RoadLoss> Losses { get; }
    public long Cost { get; }
    internal MixedConstructionState Source { get; }
    internal MixedConstructionState? Candidate { get; }

    internal RoadConstructionPlan(MixedConstructionState source, string reason)
    {
        Source = source;
        Reason = reason;
        Cells = [];
        Losses = [];
    }

    internal RoadConstructionPlan(MixedConstructionState source, MixedConstructionState candidate,
        ImmutableArray<RoadRouteCell> cells, ImmutableArray<RoadLoss> losses, long cost)
    {
        Source = source;
        Candidate = candidate;
        Cells = cells;
        Losses = losses;
        Cost = cost;
    }
}

public static class RoadConstruction
{
    // ExAV quotes silently reclaimable value here, independently of canBeBuilt,
    // which rejects all non-Traffic occupants before build can spend or reclaim.
    public static long BuildCellCost(int z, int ground, int water, long reclaimableValue = 0)
    {
        if (ground <= z && z <= water && ground < water) return 0;
        var height = (long)z - ground;
        return checked(300_000 * (height < 0 ? -2 * height : height + 1) + reclaimableValue);
    }

    public static RoadConstructionPlan Preview(MixedConstructionState source, Location from, Location to,
        DefinitionReference? definition, bool removal, GameTime time)
    {
        RoadConstructionPlan Reject(string reason) => new(source, reason);
        var world = source.World;
        var profile = world.City?.Profile;
        var style = definition == null ? null : profile?.Road(definition);
        if (profile == null || (!removal && (style == null || profile.Bindings.Single(b => b.Reference == definition).PlayerCannotBuild)))
            return Reject("unavailableRoadBinding");
        if (from.Z != to.Z) return Reject("noncoplanar");

        // AbstractLineController.align4To, including its X tie-break. Apply
        // this to coordinate entry as well as map picks.
        var dx = (long)to.X - from.X;
        var dy = (long)to.Y - from.Y;
        to = Math.Abs(dx) >= Math.Abs(dy) ? to with { Y = from.Y } : to with { X = from.X };
        if (from == to) return Reject("samePoint");
        var length = Math.Max(Math.Abs(dx), Math.Abs(dy)) + 1;
        if (length > NormalRailwayConstruction.MaximumRailwayVoxels) return Reject("routeWorkLimit");
        var stepX = to.X.CompareTo(from.X);
        var stepY = to.Y.CompareTo(from.Y);
        var direction = Heading.FromOffset(stepX, stepY);

        try
        {
            var cells = ImmutableArray.CreateBuilder<RoadRouteCell>((int)length);
            var changes = new List<(Location Position, RailwayVoxel? Before, TrafficComponents After)>();
            var notifications = new List<Location>();
            long cost = 0;
            for (int i = 0; i < length; i++)
            {
                var p = new Location(from.X + i * stepX, from.Y + i * stepY, from.Z);
                if (!world.Terrain.Space.ContainsVoxel(p)) return Reject("outside");
                var voxel = world.At(p);
                var traffic = voxel?.Traffic;
                var road = traffic?.Road;
                if (road != null && profile.Road(road.Definition) == null) return Reject("unavailableRoadBinding");
                var mask = road == null ? 0 : CityRoadDefinition.SourceMask(road.Edges);
                var protectedByTrain = false;
                long cellCost = 0;
                if (removal)
                {
                    if (road != null)
                    {
                        protectedByTrain = traffic!.Car is {} car &&
                            (world.Fleet != null || !world.Profile.Resolve(car.Definition).IsRoadCar);
                        if (!protectedByTrain)
                        {
                            mask = RoadPattern.DetachAxis(mask, direction);
                            cellCost = 100_000 * (Math.Abs((long)to.Z - world.Terrain.WaterLevel) + 1);
                        }
                    }
                }
                else
                {
                    if (traffic == null && world.Spatial.At(p).Entity != null) return Reject("obstacle");
                    if (traffic?.Car != null) return Reject("carOccupied");
                    if (i != 0) mask = RoadPattern.Attach(mask, direction.Opposite);
                    if (p != to) mask = RoadPattern.Attach(mask, direction);
                    if (road == null)
                    {
                        var column = world.Terrain.Space.ToStorage(p);
                        var ground = world.Terrain.Cell(column.H, column.V).Ground;
                        cellCost = BuildCellCost(p.Z, ground, world.Terrain.WaterLevel);
                    }
                }

                var nextRoad = mask == 0 ? null : new RoadComponent(road?.Definition ?? style!.Reference, CityRoadDefinition.Edges(mask));
                var createsCrossing = false;
                if (!protectedByTrain && (!removal || road != null))
                {
                    // The RoadImpl constructor fires even for an unchanged mask.
                    if (nextRoad != null) notifications.Add(p);
                    var after = TrafficLifecycle.Refresh(world.Profile, (traffic ?? new()) with { Road = nextRoad });
                    createsCrossing = traffic?.Accessory == null && after.Accessory != null;
                    if (after != traffic) changes.Add((p, voxel, after));
                }
                cells.Add(new(p, road, nextRoad, protectedByTrain, cellCost, createsCrossing));
                cost = checked(cost + cellCost);
            }

            var entities = world.Spatial.Entities.ToDictionary(e => e.Id);
            var voxels = world.Voxels.ToDictionary(v => v.Position);
            var losses = ImmutableArray.CreateBuilder<RoadLoss>();
            var fenceOwners = world.City!.State.Fences.Select(f => f.HostOwnerId).ToHashSet();
            var nextId = world.Spatial.NextEntityId;
            foreach (var (p, before, after) in changes)
            {
                if (before == null)
                {
                    var id = nextId;
                    nextId = checked(nextId + 1);
                    entities.Add(id, new(id, 0, world.Profile.TrafficOwner, p, new([new(new(0, 0, 0), true)]), true, false, 0));
                    voxels.Add(p, new(p, id, RailwayVoxelKind.Traffic, after));
                    continue;
                }

                var owner = entities[before.OwnerId];
                if (before.Traffic!.Accessory != null && after.Accessory == null)
                    losses.Add(new("accessory", p, owner.Id));
                if (after.Rail == null && after.Road == null && after.Accessory == null)
                {
                    // The native Traffic setter deletes the parent and its
                    // non-train car when the last structural component goes.
                    if (after.Car != null) losses.Add(new("roadCar", p, owner.Id));
                    if (fenceOwners.Contains(owner.Id)) losses.Add(new("fence", p, owner.Id));
                    entities.Remove(owner.Id);
                    voxels.Remove(p);
                    continue;
                }
                entities[owner.Id] = owner with { Revision = checked(owner.Revision + 1) };
                voxels[p] = before with { Traffic = after };
            }
            if (voxels.Count > NormalRailwayConstruction.MaximumRailwayVoxels) return Reject("railwayCapacityLimit");

            var genre = !removal && style!.Style == "railballast" ? AccountGenre.RailService : AccountGenre.RoadService;
            var candidate = source.Replace(world.Revision, world.Terrain, new(nextId, entities.Values.ToImmutableArray()),
                voxels.Values, world.Slopes, ConstructionBooking.Spend(cost, genre), time,
                removal ? "roadRemoval" : "roadBuild", roadNotifications: notifications);
            return new(source, candidate, cells.MoveToImmutable(), losses.ToImmutable(), cost);
        }
        catch (InvalidOperationException e) when (e.Message == "unavailableCrossingBinding") { return Reject(e.Message); }
        catch (OverflowException) { return Reject("constructionOverflow"); }
    }

    public static MixedConstructionState Apply(MixedConstructionState source, RoadConstructionPlan plan)
    {
        if (!ReferenceEquals(source, plan.Source)) throw new InvalidOperationException("staleRevision");
        return plan.Candidate ?? throw new InvalidOperationException(plan.Reason);
    }
}
