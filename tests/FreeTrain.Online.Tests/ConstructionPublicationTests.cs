using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// Publications that add, remove and change geometry, from the game's own commands. The
// browser validates the same ones from their changed rows in web/tests/live-validation.test.ts.
public class ConstructionPublicationTests
{
    private static readonly JsonSerializerOptions Json = WireJson.CreateOptions();
    private static readonly RailwayProfile Rail = RailwayProfiles.Bundled;
    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, Json);
    private static DefinitionRead Read(DefinitionReference d) => new(d.PackId, d.ContributionId, d.RecipeId);
    private static PositionRead P(int x, int y, int z = 2) => new(x, y, z);

    private static SessionHost Host()
    {
        var terrain = new TerrainWorld(Rail.Terrain, "Construction", new(40, 32, 8), 0, Enumerable.Repeat(new TerrainCell(2), 40 * 32), new(1, []), []);
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, terrain.Name, new(40, 32, 8), 0);
        return new(new TerrainSessionState(terrain, TerrainProvenance.From(request)), "owner", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);
    }

    private static async Task<(SnapshotMessage Before, List<DeltaMessage> Deltas, SnapshotMessage After)> Record()
    {
        using var h = Host();
        async Task Send(CommandPayload payload)
        {
            var task = h.Enqueue(new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, payload)); h.Pump(0);
            var result = await task; Assert.True(result is AcceptedMessage, payload + ": " + result);
        }
        (long e, long g, long m, string c) Q() { var s = h.Snapshot(); return (s.WorldEpoch, s.Mixed?.GeometryRevision ?? s.Terrain!.GeometryRevision, s.Tick, s.ContentVersion); }
        async Task Line(string infrastructure, PositionRead from, PositionRead to, string action = "lay", string stationary = "")
        {
            var q = Q(); var query = new RailwayQuery(q.e, q.g, q.c, from, to, action, "source", infrastructure, StationaryType: stationary, ExpectedMinute: q.m,
                RoadDefinition: infrastructure == "road" && action == "lay" ? Read(Rail.City!.Roads[0].Reference) : null);
            var p = h.PreviewRailway(query); Assert.True(p.Legal, infrastructure + " " + action + " " + p.Reason); await Send(new EditRailwayCommand(query));
        }
        async Task Slope(PositionRead at, string action)
        {
            var q = Q(); var query = new SlopeQuery(q.e, q.g, q.c, at, 2, action, q.m);
            var p = h.PreviewSlope(query); Assert.True(p.Legal, action + " " + p.Reason); await Send(new EditSlopeCommand(query));
        }
        async Task Land(string action, PositionRead from, PositionRead to, DefinitionReference? d = null, int? side = null)
        {
            var q = Q(); var query = new LandQuery(q.e, q.g, q.m, q.c, action, from, to, d == null ? null : Read(d), side);
            var p = h.PreviewLand(query); Assert.True(p.Legal, action + " " + p.Reason); await Send(new TradeLandCommand(query, p.Amount));
        }
        async Task Station(string action, PositionRead at, long id = 0, long revision = 0)
        {
            var q = Q(); var definition = Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference;
            var query = new StationBuildingQuery(q.e, q.g, q.m, q.c, action, at, action == "place" ? Read(definition) : null, id, revision);
            var p = h.PreviewStationBuilding(query); Assert.True(p.Legal, action + " " + p.Reason); await Send(new EditStationBuildingCommand(query, p.Cost));
        }
        async Task Platform(string action, PositionRead at, long id = 0, long revision = 0)
        {
            var q = Q(); var query = new ThinPlatformQuery(q.e, q.g, q.m, q.c, action, at, 2, 3, false, id, revision);
            var p = h.PreviewThinPlatform(query); Assert.True(p.Legal, action + " " + p.Reason); await Send(new EditThinPlatformCommand(query, p.Cost));
        }
        async Task House(string action, PositionRead at, DefinitionReference? d = null, int height = 0, long id = 0, long revision = 0)
        {
            var q = Q(); var query = new FixedCityQuery(q.e, q.g, q.m, q.c, action, at, d == null ? null : Read(d), id, revision, height);
            var p = h.PreviewFixedCity(query); Assert.True(p.Legal, action + " " + p.Reason); await Send(new EditFixedCityCommand(query, p.Cost));
        }
        async Task Raise(PositionRead at)
        {
            var q = Q(); var query = new CornerTerrainQuery(q.e, q.g, at, "raise", ExpectedMinute: q.m);
            var p = h.PreviewCorner(query); Assert.True(p.Legal, p.Reason); await Send(new EditCornerCommand(query));
        }

        var fixedHouse = Rail.City!.Structures.First(d => d.Kind == CityStructureKind.Fixed && d.SizeX * d.SizeY <= 4 && !d.ComputerCannotBuild).Reference;
        var farm = Rail.City.Ground.First(d => d.Handler == "land-0d" && !d.ComputerCannotBuild).Reference;
        var hedge = Rail.City.Ground.First(d => d.Handler == "fence" && d.Reference.ContributionId.EndsWith('4')).Reference;

        var site = Rail.Bindings.First(b => b.Stationary is { Height: 2 }).Reference.ContributionId;

        // The world that the browser already holds: a fleet, a city, a station and a line.
        await Line("normal", P(10, 16), P(22, 16));
        await Station("place", P(14, 15));
        await House("place", P(24, 20), fixedHouse);
        var stock = RollingStockCatalog.Bundled.Trains[0].Binding; var s = h.Snapshot();
        var trade = new FleetTradeQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, "buy", new(stock.PackId, stock.Version, stock.ContributionId), 3, 1, 0);
        await Send(new TradeFleetCommand(trade, h.PreviewFleetTrade(trade).Price));

        var before = h.LiveSnapshot(); var last = before; var deltas = new List<DeltaMessage>();
        async Task Publish(params Func<Task>[] work)
        {
            foreach (var step in work) await step();
            var next = h.LiveSnapshot(); deltas.Add(StateDifference.Between(last, next)); last = next;
        }
        T Row<T>(Func<LiveMixedRead, IEnumerable<T>> rows, Func<T, bool> match) => rows(h.LiveSnapshot().LiveMixed!).Single(match);
        await Publish(() => Raise(P(15, 10)));
        await Publish(() => Line("tunnel", P(14, 10), P(16, 10)));
        await Publish(() => Line("road", P(18, 13), P(18, 19)));
        await Publish(() => Slope(P(10, 20), "lay"));
        await Publish(() => Platform("place", P(14, 16)));
        await Publish(() => Station("place", P(20, 15)), () => Line("bridge", P(24, 14, 4), P(28, 14, 4)));
        await Publish(() => Land("buy", P(22, 24), P(24, 25)));
        await Publish(() => Land("fence", P(22, 24), P(24, 24), hedge, 0));
        await Publish(() => House("place", P(28, 20), fixedHouse), () => Land("cover", P(26, 25), P(27, 26), farm));
        await Publish(() => Line("stationary", P(10, 24), P(10, 24), stationary: site));
        await Publish(() => Line("stationary", P(10, 24), P(10, 24), "remove", site));
        await Publish(() => { var o = Row(m => m.City!.Structures, x => x.Location.X == 28); return House("remove", o.Location, id: o.Id, revision: o.Revision); });
        await Publish(() => Land("sell", P(22, 24), P(22, 25)));
        await Publish(() => { var o = Row(m => m.StationGraph!.Buildings, x => x.Location.X == 20); return Station("remove", o.Location, o.Id, o.Revision); });
        await Publish(() => { var o = Row(m => m.StationGraph!.Platforms, _ => true); return Platform("remove", o.Location, o.Id, o.Revision); });
        await Publish(() => Slope(P(10, 20), "remove"));
        await Publish(() => Line("tunnel", P(14, 10), P(16, 10), "remove"));
        await Publish(() => Line("road", P(18, 13), P(18, 14), "remove"), () => Line("normal", P(20, 16), P(22, 16), "remove"));
        await Publish(() => Line("bridge", P(26, 14, 4), P(28, 14, 4), "remove"));
        return (before, deltas, last);
    }

    [Fact]
    public async Task Construction_publications_match_the_committed_browser_fixture()
    {
        var (before, deltas, after) = await Record();
        Assert.Contains(deltas, d => d.Terrain!.Occupants.Length > 0);
        Assert.Contains(deltas, d => d.Removed.EntityIds!.Length > 0);
        Assert.All(deltas, d => Assert.NotNull(d.MixedPatch));
        // One message per line: the world, its publications, and the world they lead to.
        var text = string.Join('\n', new WireMessage[] { before }.Concat(deltas).Append(after).Select(Encode)) + "\n";
        if (Environment.GetEnvironmentVariable("FREETRAIN_CONSTRUCTION_OUTPUT") is {} path) File.WriteAllText(path, text);
        Assert.Equal(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Construction", "construction.jsonl")), text);
    }
}
