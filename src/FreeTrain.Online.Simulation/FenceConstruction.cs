// ExAV 883cf7d FenceBuilder, FenceRemover, BorderLineSelectorController
// and LandBuilderContribution. Original authors, LGPL-2.1-or-later.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public static class FenceConstruction
{
    public static LandTradePlan Preview(CityCandidate before, Location anchor, Location end,
        DefinitionReference definition, int? side)
    {
        var world = before.Construction.World;
        var graph = world.City!;
        var ground = graph.Profile.GroundDefinition(definition);
        var binding = graph.Profile.Bindings.Single(b => b.Reference == definition);
        if (ground.Handler != "fence" || binding.PlayerCannotBuild || ground.GridX != 1 || ground.GridY != 1 ||
            end.Z != anchor.Z || side is < 0 or > 3 ||
            !(side == null ? world.Terrain.At(anchor).Relation == GroundRelation.Ground :
                NormalRailwayConstruction.IsUsableStart(world, anchor)))
            throw new ArgumentException("Invalid fence selection.");

        if (side is {} lineSide)
        {
            var dx = Math.Abs((long)end.X - anchor.X);
            var dy = Math.Abs((long)end.Y - anchor.Y);
            end = dx >= dy ? end with { Y = anchor.Y } : end with { X = anchor.X };
            if (lineSide % 2 == 0 ? end.Y != anchor.Y : end.X != anchor.X)
                throw new ArgumentException("Fence side must run along the selected line.");
        }

        var minX = Math.Min(anchor.X, end.X);
        var maxX = Math.Max(anchor.X, end.X);
        var minY = Math.Min(anchor.Y, end.Y);
        var maxY = Math.Max(anchor.Y, end.Y);
        var width = (long)maxX - minX + 1;
        var height = (long)maxY - minY + 1;
        if (width > LandTrading.MaximumCells || height > LandTrading.MaximumCells || width * height > LandTrading.MaximumCells)
            throw new ArgumentException("Fence selection capacity exceeded.");

        // Preserve ExAV's first-touch allocation order. Report each affected
        // voxel once, with both sides on a corner and four on a singleton.
        var selection = new Dictionary<Location, List<int>>();
        void Select(int x, int y, int s)
        {
            var p = new Location(x, y, anchor.Z);
            if (!selection.TryGetValue(p, out var edges)) selection.Add(p, edges = []);
            edges.Add(s);
        }
        for (long x = minX; x <= maxX; x++)
        {
            if (side == null)
            {
                Select((int)x, minY, 0);
                Select((int)x, maxY, 2);
            }
            else for (long y = minY; y <= maxY; y++) Select((int)x, (int)y, side.Value);
        }
        if (side == null)
        {
            for (long y = minY; y <= maxY; y++)
            {
                Select(minX, (int)y, 3);
                Select(maxX, (int)y, 1);
            }
        }

        var removing = binding.Implementation.EndsWith(".FenceRemover", StringComparison.Ordinal);
        var fences = graph.State.Fences.ToDictionary(f => (f.Location, f.Side));
        var hosts = graph.State.FenceHosts.ToBuilder();
        var cells = ImmutableArray.CreateBuilder<LandCell>(selection.Count);
        var changed = new HashSet<long>();
        var nextId = world.Spatial.NextEntityId;
        foreach (var (position, sides) in selection)
        {
            var occupancy = world.Spatial.At(position);
            if (occupancy.Status == VoxelStatus.Outside)
            {
                cells.Add(new(position, "outside", 0, null));
                continue;
            }
            var ownerId = occupancy.Entity?.Id;
            var edges = sides.Select(s => new LandFenceEdge(s, fences.GetValueOrDefault((position, s))?.Definition)).ToImmutableArray();
            var status = removing ? edges.Any(e => e.Previous != null) ? "removable" : "notCover" : "placeable";
            cells.Add(new(position, status, 0, ownerId, FenceEdges: edges));
            if (!removing && ownerId == null)
            {
                ownerId = nextId;
                hosts.Add(new(nextId, 0, position));
                nextId = checked(nextId + 1);
            }
            foreach (var edge in edges)
            {
                if (removing ? edge.Previous == null : edge.Previous == definition) continue;
                var id = ownerId!.Value;
                if (occupancy.Entity != null) changed.Add(id);
                if (removing) fences.Remove((position, edge.Side));
                else fences[(position, edge.Side)] = new(id, position, edge.Side, definition);
            }
        }

        var booking = side == null
            ? ConstructionBooking.Spend(checked(ground.Price * width * height), AccountGenre.Subsidiaries)
            : ConstructionBooking.None;
        if (side != null && removing && changed.Count == 0)
            return new(before, before, cells.MoveToImmutable(), [], 0);

        var city = new CityGraph(graph.Profile, graph.State with { Fences = fences.Values.ToImmutableArray(), FenceHosts = hosts.ToImmutable() });
        var entities = world.Spatial.Entities.Select(e => changed.Contains(e.Id) ? e with { Revision = checked(e.Revision + 1) } : e)
            .Concat(hosts.Where(h => h.Id >= world.Spatial.NextEntityId).Select(h => city.SpatialOwner(h.Id))).ToImmutableArray();
        city = city.WithSpatialRevisions(entities);

        var terrain = world.Terrain;
        if (terrain.Spatial.Entities.Any(e => changed.Contains(e.Id)))
            terrain = terrain.Replace(terrain.Revision, terrain.Cells, terrain.WaterLevel,
                new(terrain.Spatial.NextEntityId, terrain.Spatial.Entities.Select(e =>
                    changed.Contains(e.Id) ? e with { Revision = checked(e.Revision + 1) } : e).ToImmutableArray()), terrain.Occupants);
        var stations = world.Stations;
        if (stations != null && stations.Identities.Any(s => changed.Contains(s.Id)))
            stations = new(stations.Profile,
                stations.Buildings.Select(b => changed.Contains(b.Id) ? b with { Revision = checked(b.Revision + 1) } : b),
                stations.Platforms.Select(p => changed.Contains(p.Id) ? p with { Revision = checked(p.Revision + 1) } : p),
                stations.Passages, stations.NextStationName, stations.NextPlatformName, stations.Listeners, stations.ListenerMemberships);

        var after = before.Construction.Replace(world.Revision, terrain, new(nextId, entities), world.Voxels, world.Slopes,
            booking, new(before.Clock.AbsoluteMinute), removing ? "fenceRemoval" : "fenceConstruction",
            world.SpeedLimits, stations: stations, city: city);
        return new(before, new(after, before.Clock, before.Random), cells.MoveToImmutable(), [], booking.Total);
    }
}
