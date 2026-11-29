// ExAV 883cf7d CreekBuilder, CreekVoxel and LandBuilderContribution (LGPL-2.1-or-later).
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public static class CreekConstruction
{
    public static LandTradePlan Preview(CityCandidate before, Location anchor, Location end, DefinitionReference definition)
    {
        var world = before.Construction.World;
        var graph = world.City!;
        var terrain = world.Terrain;
        var creek = graph.Profile.GroundDefinition(definition);
        if (creek.Handler != "creek" || creek.GridX != 1 || creek.GridY != 1 ||
            graph.Profile.Bindings.Single(b => b.Reference == definition).PlayerCannotBuild ||
            terrain.Profile.Resolve(definition).Kind != TerrainOccupantKind.Creek ||
            anchor.Z != end.Z || terrain.At(anchor).Relation != GroundRelation.Ground || !terrain.Space.ContainsVoxel(end))
            throw new ArgumentException("Invalid creek selection.");

        // The native builder passes the clicked endpoints to the Location overload,
        // which normalizes both axes before calling the endpoint-seeded builder.
        var start = new Location(Math.Min(anchor.X, end.X), Math.Min(anchor.Y, end.Y), anchor.Z);
        var finish = new Location(Math.Max(anchor.X, end.X), Math.Max(anchor.Y, end.Y), anchor.Z);
        var route = AuthoringTerrain.CreekRoute(start, finish);
        var draft = MixedTerrain.Draft(world);
        var cells = ImmutableArray.CreateBuilder<LandCell>(route.Length);
        var reclaimed = ImmutableArray.CreateBuilder<LandReclamation>();
        var removed = new HashSet<long>();
        foreach (var (position, bits) in route)
        {
            var owner = draft.At(position).Entity;
            var status = AuthoringTerrain.CreekSkip(terrain, position, owner) switch
            {
                "outside" => "outside",
                "groundLevel" => "uneven",
                "occupied" => "protected",
                _ => "placeable"
            };
            if (status != "placeable")
            {
                cells.Add(new(position, status, 0, owner?.Id));
                continue;
            }

            var previous = draft.OccupantAt(position);
            if (owner != null && removed.Add(owner.Id))
            {
                if (previous?.Kind != TerrainOccupantKind.Creek && !graph.IsSpatialOwner(owner.Id))
                    throw new ArgumentException("Unavailable creek reclamation handler.");
                reclaimed.Add(new(owner, 0));
            }
            var connections = AuthoringTerrain.CreekConnections(previous, bits);
            draft.SetDecoration(position, null, connections, owned: true);
            cells.Add(new(position, status, 0, owner?.Id, definition, connections));
        }

        var amount = checked(creek.Price * (finish.X - start.X + 1) * (finish.Y - start.Y + 1));
        var candidateTerrain = cells.Any(c => c.Status == "placeable") ? draft.Finish() : terrain;
        var construction = CityConstruction.Replace(before.Construction, CityConstruction.Without(graph.State, removed),
            Math.Max(world.Spatial.NextEntityId, candidateTerrain.Spatial.NextEntityId),
            ConstructionBooking.Spend(amount, AccountGenre.Subsidiaries),
            new(before.Clock.AbsoluteMinute), "creekConstruction", terrain: candidateTerrain, reclaimed: removed);
        return new(before, new(construction, before.Clock, before.Random), cells.MoveToImmutable(), reclaimed.ToImmutable(), amount);
    }
}
