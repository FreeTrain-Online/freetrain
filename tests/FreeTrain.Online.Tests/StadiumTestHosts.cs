using System.Collections.Immutable;
using FreeTrain.Online.Content;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Tests;

// P8-17: a stadium's host is its own completed city stadium structure with its
// special listener. Detached economy tests that predate the stadium tool open
// stadiums directly (StadiumSeason.Open); this installs the matching completed
// StadiumStructure (owned, no subsidiary, producer, city-stadium listener) for
// every stadium whose host does not exist yet, in the same successor as the
// economy. Construction itself is covered by StadiumConstructionTests.
internal static class StadiumTestHosts
{
    static CityProfile Profile => RailwayProfiles.Bundled.City!;
    internal static CityStructureDefinition Definition => Profile.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
    // Flat 10x6 lots on the diagonal of the 80x32 city test terrain (ground
    // level 2), clear of its 1x1 structures at y=20.
    internal static Location Lot(int index) => new(40 + 12 * index, 40 + 12 * index, 2);

    internal static MixedConstructionState ReplaceEconomy(MixedConstructionState before, EconomyGraph economy,
        IEnumerable<AccountCall> calls, GameTime time, string operation, Func<int, Location>? lot = null)
    {
        var world = before.World;
        var city = world.City ?? throw new ArgumentException("Stadium hosts need a city world.");
        var missing = economy.State.Stadiums.Where(s => world.Spatial.Entities.All(e => e.Id != s.OwnerId)).ToArray();
        if (missing.Length == 0) return before.ReplaceEconomy(world.Revision, economy, calls, time, operation);
        lot ??= Lot;
        var state = city.State;
        var index = state.Structures.Count(s => Profile.Structure(s.Definition).Kind == CityStructureKind.Stadium);
        foreach (var s in missing)
        {
            var host = new CityStructure(s.OwnerId, 0, Definition.Reference, lot(index++), Definition.MinimumHeight, true, null, [], [],
                CityConstructionCaller.LegacyPlayer);
            state = state with { Structures = state.Structures.Add(host), Producers = state.Producers.Add(new(host.Id, host.Definition, host.Height)) };
        }
        var graph = new CityGraph(Profile, state);
        var next = Math.Max(world.Spatial.NextEntityId, missing.Max(s => s.OwnerId) + 1);
        var entities = world.Spatial.Entities.Concat(missing.Select(s => graph.SpatialOwner(s.OwnerId))).OrderBy(e => e.Id).ToImmutableArray();
        var stations = world.Stations ?? new StationGraph(world.Profile.Stations!, [], []);
        foreach (var s in missing)
            stations = StationCatchment.Attach(stations, s.OwnerId, CityGraph.StadiumProvider(s.Base, s.Entering),
                new SpatialIndex(world.Terrain.Space, next, entities));
        var revisions = stations.Identities.ToDictionary(i => i.Id, i => i.Revision);
        entities = entities.Select(e => revisions.TryGetValue(e.Id, out var r) && r != e.Revision ? e with { Revision = r } : e).ToImmutableArray();
        var replaced = before.Replace(world.Revision, world.Terrain, new(next, entities), world.Voxels, world.Slopes,
            ConstructionBooking.None, time, operation, world.SpeedLimits, stations: stations, city: graph, economy: economy);
        return new(replaced.World, before.Accounts.Post(calls, replaced.World.Revision, time, operation));
    }
}
