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
public sealed record RoadLoss(string Kind, Location Position, long OwnerId, long? SupportedOwnerId = null);

public sealed class RoadConstructionPlan
{
    public bool Legal => Reason == null;
    public string? Reason { get; }
    public ImmutableArray<RoadRouteCell> Cells { get; }
    public ImmutableArray<RoadLoss> Losses { get; }
    public ImmutableArray<RailwayPierPlacement> ElectedPiers { get; }
    public long Cost { get; }
    internal MixedConstructionState Source { get; }
    internal MixedConstructionState? Candidate { get; }

    internal RoadConstructionPlan(MixedConstructionState source, string reason)
    {
        Source = source;
        Reason = reason;
        Cells = [];
        Losses = [];
        ElectedPiers = [];
    }

    internal RoadConstructionPlan(MixedConstructionState source, MixedConstructionState candidate,
        ImmutableArray<RoadRouteCell> cells, ImmutableArray<RoadLoss> losses, ImmutableArray<RailwayPierPlacement> piers, long cost)
    {
        Source = source;
        Candidate = candidate;
        Cells = cells;
        Losses = losses;
        ElectedPiers = piers;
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

    // Owner extension (mirrors the normal-track Shift-click route): up to
    // MaximumVia intermediate nodes. ExAV builds one straight drag at a time.
    public const int MaximumVia = 8;

    // STRETCH-DIAGONAL-ROADS (owner-approved 30 Dec 2026): not ExAV. The steps
    // from the previous node of a leg snapped to the nearest of eight directions,
    // or null for a straight leg. A diagonal road is a staircase of ordinary
    // corners, begun along X unless that reverses the last step. The client
    // applies the same rule (web/src/lib/road-route.ts); tests/fixtures/road-legs.json
    // holds both to it.
    private static (Heading First, Heading Second, long Count)? Diagonal(long dx, long dy, Heading? last)
    {
        var (ax, ay) = (Math.Abs(dx), Math.Abs(dy));
        // Straight within about 22.6 degrees of an axis.
        if (12 * Math.Min(ax, ay) < 5 * Math.Max(ax, ay) || ax + ay == 0) return null;
        var x = Heading.FromOffset(Math.Sign(dx), 0);
        var y = Heading.FromOffset(0, Math.Sign(dy));
        var count = (ax + ay + 1) / 2;
        return last == x.Opposite ? (y, x, count) : (x, y, count);
    }

    // `charged` is false for a road the city lays itself (CityRoads): it is a
    // development change that spends nothing.
    public static RoadConstructionPlan Preview(MixedConstructionState source, Location from, Location to,
        DefinitionReference? definition, bool removal, GameTime time, IReadOnlyList<Location>? via = null, bool charged = true,
        bool diagonal = false)
    {
        RoadConstructionPlan Reject(string reason) => new(source, reason);
        var world = source.World;
        var profile = world.City?.Profile;
        var style = definition == null ? null : profile?.Road(definition);
        if (profile == null || (!removal && (style == null || profile.Bindings.Single(b => b.Reference == definition).PlayerCannotBuild)))
            return Reject("unavailableRoadBinding");
        via ??= [];
        if (via.Count > MaximumVia || removal && via.Count > 0) return Reject("invalidInput");
        if (via.Any(p => p.Z != from.Z) || from.Z != to.Z) return Reject("noncoplanar");

        // Each leg is snapped by AbstractLineController.align4To, including its
        // X tie-break, from the previous snapped node. Apply this to coordinate
        // entry as well as map picks. A leg may continue straight or turn 90
        // degrees. Where align4To would reverse onto the previous leg, the leg
        // snaps to the other axis instead: in the isometric view a pointer moved
        // straight down or across the screen is an exact X/Y tie. A node exactly
        // behind on the previous line is refused.
        var route = new List<Location>();
        var attach = new Dictionary<Location, int>();
        Heading? direction = null;
        var previous = from;
        // Voxels of diagonal legs, and the last leg when it was diagonal.
        var stairs = new HashSet<Location>();
        (int X, int Y)? lastDiagonal = null;
        foreach (var node in via.Append(to))
        {
            var dx = (long)node.X - previous.X;
            var dy = (long)node.Y - previous.Y;
            if (diagonal && Diagonal(dx, dy, direction) is {} stair)
            {
                var toward = (X: Math.Sign(dx), Y: Math.Sign(dy));
                if (lastDiagonal == (-toward.X, -toward.Y)) return Reject("roadReversal");
                if (route.Count + 2 * stair.Count + 1 > NormalRailway.MaximumRouteCells) return Reject("routeWorkLimit");
                // Two staircases join two points. Removal follows the one with
                // more road, whichever way it was built.
                if (removal && Roads(stair.Second, stair.First) > Roads(stair.First, stair.Second))
                    stair = (stair.Second, stair.First, stair.Count);
                foreach (var (p, mask) in Staircase(previous, stair.First, stair.Second, stair.Count))
                {
                    if (!attach.TryGetValue(p, out var known)) route.Add(p);
                    attach[p] = known | mask;
                    stairs.Add(p);
                    previous = p;
                }
                direction = stair.Second;
                lastDiagonal = toward;
                continue;

                int Roads(Heading first, Heading second) =>
                    Staircase(previous, first, second, stair.Count).Count(c => world.At(c.Position)?.Traffic?.Road != null);
            }
            lastDiagonal = null;
            var alongX = Math.Abs(dx) >= Math.Abs(dy);
            if (direction is {} last && (alongX ? last.Offset.X * dx : last.Offset.Y * dy) < 0)
            {
                if ((alongX ? dy : dx) == 0) return Reject("roadReversal");
                alongX = !alongX;
            }
            var next = alongX ? node with { Y = previous.Y } : node with { X = previous.X };
            if (next == previous) return Reject("samePoint");
            var length = Math.Abs(alongX ? dx : dy) + 1;
            if (route.Count + length > NormalRailway.MaximumRouteCells) return Reject("routeWorkLimit");
            var leg = Heading.FromOffset(next.X.CompareTo(previous.X), next.Y.CompareTo(previous.Y));
            direction = leg;
            for (int i = 0; i < length; i++)
            {
                var p = new Location(previous.X + i * leg.Offset.X, previous.Y + i * leg.Offset.Y, from.Z);
                if (!attach.TryGetValue(p, out var mask)) route.Add(p);
                if (i != 0) mask = RoadPattern.Attach(mask, leg.Opposite);
                if (i != length - 1) mask = RoadPattern.Attach(mask, leg);
                attach[p] = mask;
            }
            previous = next;
        }

        try
        {
            var cells = ImmutableArray.CreateBuilder<RoadRouteCell>(route.Count);
            var changes = new List<(Location Position, RailwayVoxel? Before, TrafficComponents After)>();
            var notifications = new List<Location>();
            var supports = new Dictionary<Location, ImmutableArray<RailwayPierPlacement>>();
            long cost = 0;
            foreach (var p in route)
            {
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
                            // A diagonal takes only the connections along itself,
                            // so a street it crosses or meets stays whole.
                            mask = stairs.Contains(p) ? mask & ~attach[p] : RoadPattern.DetachAxis(mask, direction!.Value);
                            cellCost = 100_000 * (Math.Abs((long)to.Z - world.Terrain.WaterLevel) + 1);
                        }
                    }
                }
                else
                {
                    if (traffic == null && world.Spatial.At(p).Entity != null) return Reject("obstacle");
                    // Adaptation (ROAD-PLATFORM, owner-approved 22 Dec 2026): ExAV
                    // AbstractRoadContributionImpl.canBeBuilt accepts any TrafficVoxel
                    // without a car and leaves "TODO: check v.railRoad", so a road could
                    // be laid across a thin platform or wide-platform yard (and drew a
                    // level crossing on it). Platform voxels now refuse roads.
                    if (traffic?.Platform != null) return Reject("platformOccupied");
                    if (traffic?.Car != null) return Reject("carOccupied");
                    // A corner never gets a level crossing (HasCrossing), so trains
                    // would cross the road without gates. Ballast needs none.
                    if (traffic?.Rail != null && stairs.Contains(p) && style!.Style != "railballast") return Reject("roadDiagonalTrack");
                    mask |= attach[p];
                    var column = world.Terrain.Space.ToStorage(p);
                    var ground = world.Terrain.Cell(column.H, column.V).Ground;
                    if (road == null) cellCost = BuildCellCost(p.Z, ground, world.Terrain.WaterLevel);
                    // Adaptation (ROAD-PIERS, owner-approved 22 Dec 2026): ExAV roads
                    // never elect bridge piers (only SingleRailRoad/BridgeRail call
                    // electBridgeSupport), so a road dragged at the anchor's height
                    // across a valley floated unsupported. A new road structure above
                    // ground now elects the same default piers as normal rail. If
                    // something occupies the column below, the road is legal only when
                    // the voxel directly beneath it is occupied (an overpass or a
                    // structure carrying it); otherwise it would float.
                    if (p.Z > ground && traffic?.Rail == null && road == null)
                    {
                        var piers = world.Profile.Bindings.Where(b => b.Handler == RailwayHandler.Pier && b.Variant == 0).Take(2).ToArray();
                        if (piers.Length != 1) return Reject("unavailablePierBinding");
                        var placements = RailwaySupports.Elect(world, p, piers[0], piers[0]);
                        if (placements.IsEmpty)
                        {
                            if (world.Spatial.At(p with { Z = p.Z - 1 }).Status != VoxelStatus.Occupied) return Reject("unsupportedRoad");
                        }
                        else supports[p] = placements;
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
            var elected = ImmutableArray.CreateBuilder<RailwayPierPlacement>();
            var fenceOwners = world.City!.State.Fences.Select(f => f.HostOwnerId).ToHashSet();
            var nextId = world.Spatial.NextEntityId;
            foreach (var (p, before, after) in changes)
            {
                long ownerId;
                if (before == null)
                {
                    ownerId = nextId;
                    nextId = checked(nextId + 1);
                    entities.Add(ownerId, new(ownerId, 0, world.Profile.TrafficOwner, p, new([new(new(0, 0, 0), true)]), true, false, 0));
                    voxels.Add(p, new(p, ownerId, RailwayVoxelKind.Traffic, after));
                }
                else
                {
                    var owner = entities[before.OwnerId];
                    ownerId = owner.Id;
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
                        // ExAV TrafficVoxel.remove tears the whole column down; only
                        // piers this voxel supports go here, so a pier carrying a
                        // different rail or road in the same column survives.
                        foreach (var pier in RailwaySupports.Teardown(world, p).Where(v => v.SupportedOwnerId == owner.Id))
                        {
                            entities.Remove(pier.OwnerId);
                            voxels.Remove(pier.Position);
                            losses.Add(new("pier", pier.Position, pier.OwnerId, pier.SupportedOwnerId));
                        }
                        continue;
                    }
                    entities[owner.Id] = owner with { Revision = checked(owner.Revision + 1) };
                    voxels[p] = before with { Traffic = after };
                }
                if (!supports.TryGetValue(p, out var placements)) continue;
                foreach (var placement in placements)
                {
                    var id = nextId;
                    nextId = checked(nextId + 1);
                    elected.Add(placement);
                    entities.Add(id, new(id, 0, placement.Definition, placement.Position, new([new(new(0, 0, 0), true)]), true, false, 0));
                    voxels.Add(placement.Position, new(placement.Position, id, RailwayVoxelKind.Pier,
                        Definition: placement.Definition, Sprite: placement.Sprite, SupportedOwnerId: ownerId));
                }
            }
            if (voxels.Count > MixedWorld.MaximumObjects) return Reject("railwayCapacityLimit");

            var genre = !removal && style!.Style == "railballast" ? AccountGenre.RailService : AccountGenre.RoadService;
            var candidate = source.Replace(world.Revision, world.Terrain, new(nextId, entities.Values.OrderBy(e => e.Id).ToImmutableArray()),
                voxels.Values, world.Slopes, charged ? ConstructionBooking.Spend(cost, genre) : ConstructionBooking.None, time,
                !charged ? "cityDevelopment" : removal ? "roadRemoval" : "roadBuild", roadNotifications: notifications);
            return new(source, candidate, cells.MoveToImmutable(), losses.ToImmutable(), elected.ToImmutable(), cost);
        }
        catch (InvalidOperationException e) when (TrafficLifecycle.Refuses(e)) { return Reject(e.Message); }
        catch (OverflowException) { return Reject("constructionOverflow"); }
    }

    private static IEnumerable<(Location Position, int Mask)> Staircase(Location from, Heading first, Heading second, long count)
    {
        var p = from;
        for (long i = 0; i <= 2 * count; i++)
        {
            var (into, onward) = i % 2 == 0 ? (second, first) : (first, second);
            var mask = i == 0 ? 0 : RoadPattern.Attach(0, into.Opposite);
            if (i != 2 * count) mask = RoadPattern.Attach(mask, onward);
            yield return (p, mask);
            p = p with { X = p.X + onward.Offset.X, Y = p.Y + onward.Offset.Y };
        }
    }

    public static MixedConstructionState Apply(MixedConstructionState source, RoadConstructionPlan plan)
    {
        if (!ReferenceEquals(source, plan.Source)) throw new InvalidOperationException("staleRevision");
        return plan.Candidate ?? throw new InvalidOperationException(plan.Reason);
    }
}
