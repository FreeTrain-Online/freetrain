using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-20: stadium passenger integration. A real stadium (soccer stadium tool's
// command path, natural completion) serves a real station through its special
// listener, and a real train (bought, deployed, production Simple yards) carries
// the post-match crowd to a second station. economy-stadium-service.json is the
// independent prediction (scripts/economy-stadium-service.py): every whole hour
// and every train call from deployment to the Saturday rotation after game 2, with
// station demand, waiting, boarding, unloading, fares, transport logs and the
// development plans that read them. Only the completion minute and the train's
// stops (minute and cell) are production-derived; the test asserts both.
public class StadiumServiceTests
{
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static CityStructureDefinition Stadium => City.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
    static StationDefinition Station => Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1);
    // The P6-21 three-car formation: packed 594, normal 396, fare 400, amenity 100.
    static StockTrain Stock => RollingStockCatalog.Bundled.Trains.First(t => t.PermittedLengths.Contains(3) && t.Create(3).PackedCapacity > t.Create(3).NormalCapacity);
    // 64x64x8 flat ground at level 2. One straight track (14..56, y 30) ends inside
    // the world at both ends, so the train reverses there rather than going Outside.
    // Station A (23,28) hosts the platform at (25..28,30); B (48,28) hosts (49..52,30).
    // The stadium's anchor (10,35) is 14 from A (special reach 20) and 38 from B.
    static readonly Location Lot = new(10, 35, 2), A = new(23, 28, 2), B = new(48, 28, 2);
    static readonly Location PlatformA = new(25, 30, 2), PlatformB = new(49, 30, 2);
    static readonly int[] MonthDays = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

    static JsonDocument Record() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial/economy-stadium-service.json")));
    static long At(string s)
    {
        var p = s.Split(' ', '-', ':');
        var month = int.Parse(p[1], CultureInfo.InvariantCulture);
        return (int.Parse(p[0][1..], CultureInfo.InvariantCulture) - 1) * 365L * GameTime.Day +
            (MonthDays.Take(month - 1).Sum() + int.Parse(p[2], CultureInfo.InvariantCulture) - 1) * GameTime.Day +
            int.Parse(p[3], CultureInfo.InvariantCulture) * 60L + int.Parse(p[4], CultureInfo.InvariantCulture);
    }
    static string Text(long minute) { var t = new GameTime(minute); return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}"; }

    // ---- The world ----------------------------------------------------------------
    static CityCandidate Capture(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());
    static MixedSessionState Placed()
    {
        var t = new TerrainWorld(TerrainProfiles.Bundled, "Stadium service", new(64, 64, 8), 0, Enumerable.Repeat(new TerrainCell(2), 64 * 64), new(1, []), []);
        var world = new MixedWorld(Rail, t, new(1, []), [], [], city: CityGraph.Empty(City, t.Space)).EnableFleet(RollingStockCatalog.Bundled.FleetProfile);
        var s = new MixedSessionState(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(64, 64, 8), 0)),
            clock: new(GameTime.StartMinute, 0, []), random: new RandomStreams(7).Capture(), revision: world.Revision);
        var rails = NormalRailwayConstruction.PreviewBuild(s.World, new(14, 30, 2), new(56, 30, 2));
        Assert.True(rails.Legal, rails.Reason);
        s = s.Successor(s.Revision, NormalRailwayConstruction.Apply(s.Construction, rails, s.Clock.Time), false);
        foreach (var p in new[] { A, B }) s = StationBuildingConstructionTests.Build(s, Station, p);
        foreach (var p in new[] { PlatformA, PlatformB }) s = ThinPlatformConstruction.Commit(s, ThinPlatformConstruction.Preview(s.World, p, Heading.East, 4, true));
        return FixedCityConstruction.Commit(s, FixedCityConstruction.Preview(Capture(s), Lot, Stadium.Reference, CityConstructionCaller.LegacyPlayer));
    }
    static MixedSessionState Completed()
    {
        var s = Placed();
        for (var i = 0; i < 20000 && s.World.Economy?.State.Stadiums.IsEmpty != false; i++) s.AdvanceOneMinute();
        Assert.Single(s.World.Economy!.State.Stadiums);
        return s;
    }
    // The owner buys the formation and deploys it eastbound on A's platform.
    static MixedSessionState Deployed(long at)
    {
        var s = Completed();
        while (s.Clock.Time.AbsoluteMinute < at) s.AdvanceOneMinute();
        s = FleetTrading.Commit(s, FleetTrading.QuotePurchase(s, Stock.Binding, 3, 1));
        return FleetDeployment.Commit(s, FleetDeployment.PreviewPlacement(s, s.Fleet!.Trains[0].Id, PlatformA, false));
    }
    static MixedSessionState Reopen(MixedSessionState s)
    {
        var bytes = SaveCodec.Write(s);
        var reopened = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
        return reopened;
    }

    // ---- Observations ---------------------------------------------------------------
    static StationBuilding Building(MixedSessionState s, Location p) => s.World.Stations!.Buildings.Single(b => b.Location == p);
    static Location Head(MixedSessionState s) => ((FleetCarState.Inside)s.Fleet!.Trains.Single().Head.State).Location;
    // A call increments the station's train count; at midnight the count has just
    // been rotated, so a call shows as today > 0 or a yesterday that grew.
    static bool Called(StationBuilding before, StationBuilding after, long minute) => minute % GameTime.Day == 0
        ? after.Trains.Today > 0 || after.Trains.Yesterday != before.Trains.Today
        : after.Trains.Today != before.Trains.Today;

    // The record's production inputs: the train's stops (station, arrival minute and
    // cell, departure minute), paired from the stations' call counts. Calls come in
    // arrival/departure pairs at one station. FREETRAIN_STADIUM_SERVICE_STOPS writes
    // them for tmp/p8-20-build-service.py.
    [Fact]
    public void Production_stops_are_the_record_inputs()
    {
        using var doc = Record(); var inputs = doc.RootElement.GetProperty("inputs");
        var deploy = At(inputs.GetProperty("deployedAt").GetString()!); var until = At(inputs.GetProperty("until").GetString()!);
        var s = Deployed(deploy);
        var stops = new List<(string Station, string Arrive, int[] Cell, string Depart)>(); (string Station, long At, Location Cell)? open = null;
        while (s.Clock.Time.AbsoluteMinute < until)
        {
            var before = new[] { Building(s, A), Building(s, B) };
            s.AdvanceOneMinute();
            var m = s.Clock.Time.AbsoluteMinute;
            foreach (var (key, p, i) in new[] { ("A", A, 0), ("B", B, 1) })
            {
                if (!Called(before[i], Building(s, p), m)) continue;
                if (open is not { } o) { open = (key, m, Head(s)); continue; }
                Assert.Equal(o.Station, key);
                stops.Add((key, Text(o.At), [o.Cell.X, o.Cell.Y, o.Cell.Z], Text(m)));
                open = null;
            }
        }
        if (Environment.GetEnvironmentVariable("FREETRAIN_STADIUM_SERVICE_STOPS") is { } path)
            File.WriteAllText(path, JsonSerializer.Serialize(new {
                completedAt = Text(Completed().Clock.Time.AbsoluteMinute), deployedAt = Text(deploy), until = Text(until),
                stops = stops.Select(x => new { station = x.Station, arrive = x.Arrive, cell = x.Cell, depart = x.Depart }),
                stock = new { fare = Stock.Fare, amenity = Stock.Amenity, packed = Stock.Create(3).PackedCapacity, normal = Stock.Create(3).NormalCapacity } }));
        Assert.Equal(inputs.GetProperty("stops").EnumerateArray().Select(x => (x.GetProperty("station").GetString()!, x.GetProperty("arrive").GetString()!,
            string.Join(",", x.GetProperty("cell").EnumerateArray().Select(c => c.GetInt32())), x.GetProperty("depart").GetString()!)),
            stops.Select(x => (x.Station, x.Arrive, string.Join(",", x.Cell), x.Depart)));
    }

    // ---- The replay ---------------------------------------------------------------------
    static long[] Vector(MixedSessionState s, Location p)
    {
        var b = Building(s, p); var g = s.World.Stations!;
        return [b.Imports.Today, b.Exports.Today, b.Trains.Today, b.Passengers.Gone, b.Passengers.AccumulatedLoaded, b.Passengers.AccumulatedUnloaded,
            StationCatchment.Demand(g, b.Id, s.Clock.Time), StationCatchment.Waiting(g, b.Id, s.Clock.Time)];
    }
    static long[] Train(MixedSessionState s)
    {
        var t = s.Fleet!.Trains.Single();
        return t.BoardingOrigin is FleetCarState.Inside o ? [t.Passengers, o.Location.X, o.Location.Y, o.Location.Z] : [t.Passengers];
    }
    static string Observed(MixedSessionState s) => $"{string.Join(",", Vector(s, A))} | {string.Join(",", Vector(s, B))} | {string.Join(",", Train(s))}";
    static long[] Longs(JsonElement e) => [.. e.EnumerateArray().Select(v => v.GetInt64())];
    static Location Cell(JsonElement e) => new(e[0].GetInt32(), e[1].GetInt32(), e[2].GetInt32());
    static StadiumState Season(MixedSessionState s) => s.World.Economy!.State.Stadiums.Single();
    static AccountTransaction[] Booked(MixedSessionState s, long after) => [.. s.Construction.Accounts.Transactions.Where(t => t.Sequence > after)];
    static (string, long) Receipt(JsonElement r) => (r.GetProperty("kind").GetString()!, r.GetProperty("amount").GetInt64());
    static (string, long) Receipt(AccountTransaction t) => t.Revenue > 0 ? ("earn", t.Revenue) : ("spend", t.Expenditure);

    // The record's layout, stock and seed are this world's; its completion minute is
    // the production construction result.
    static void Inputs(JsonElement inputs)
    {
        Assert.Equal(7, inputs.GetProperty("seed").GetInt32());
        Assert.Equal(GameTime.StartMinute, At(inputs.GetProperty("placedAt").GetString()!));
        Assert.Equal(Lot, Cell(inputs.GetProperty("stadium").GetProperty("anchor")));
        Assert.Equal((A, B), (Cell(inputs.GetProperty("stations").GetProperty("A")), Cell(inputs.GetProperty("stations").GetProperty("B"))));
        Assert.Equal((PlatformA, PlatformB), (Cell(inputs.GetProperty("platforms").GetProperty("A")), Cell(inputs.GetProperty("platforms").GetProperty("B"))));
        Assert.Equal((new Location(14, 30, 2), new Location(56, 30, 2)), (Cell(inputs.GetProperty("track")[0]), Cell(inputs.GetProperty("track")[1])));
        var stock = inputs.GetProperty("stock");
        Assert.Equal((Stock.Fare, Stock.Amenity, Stock.Create(3).PackedCapacity, Stock.Create(3).NormalCapacity),
            (stock.GetProperty("fare").GetInt32(), stock.GetProperty("amenity").GetInt32(), stock.GetProperty("packed").GetInt32(), stock.GetProperty("normal").GetInt32()));
        Assert.Equal(new CityDevelopmentSettings().StrengthDiffusion, inputs.GetProperty("strengthDiffusion").GetDouble());
    }

    // Replays the record from completion: every minute after the deployment is
    // compared with its row, or, without a row, must change nothing the model
    // tracks. At each `reopenAt` minute the session is saved and reopened.
    static MixedSessionState Replay(JsonElement root, IReadOnlyCollection<long> reopenAt)
    {
        var inputs = root.GetProperty("inputs"); Inputs(inputs);
        var deploy = At(inputs.GetProperty("deployedAt").GetString()!); var until = At(inputs.GetProperty("until").GetString()!);
        var s = Completed();
        Assert.Equal(inputs.GetProperty("completedAt").GetString(), Text(s.Clock.Time.AbsoluteMinute));
        s = Deployed(deploy);
        var stadium = Season(s).OwnerId; var a = Building(s, A).Id; var b = Building(s, B).Id;
        Assert.True(a < b);
        var start = root.GetProperty("start");
        Assert.Equal($"{string.Join(",", Longs(start.GetProperty("A")))} | {string.Join(",", Longs(start.GetProperty("B")))} | {string.Join(",", Longs(start.GetProperty("train")))}", Observed(s));
        Assert.Equal(start.GetProperty("base").GetInt32(), Season(s).Base);
        var rows = root.GetProperty("rows").EnumerateArray().ToDictionary(r => At(r.GetProperty("at").GetString()!));
        var arrivals = inputs.GetProperty("stops").EnumerateArray().ToDictionary(x => At(x.GetProperty("arrive").GetString()!), x => Cell(x.GetProperty("cell")));
        var reopen = new SortedSet<long>(reopenAt); var seen = 0;
        while (s.Clock.Time.AbsoluteMinute < until)
        {
            var before = Observed(s); var sequence = s.Construction.Accounts.LastSequence;
            s.AdvanceOneMinute();
            var m = s.Clock.Time.AbsoluteMinute; var booked = Booked(s, sequence);
            var fares = booked.Where(t => t.Operation == "stationUnload").Select(t => t.Revenue).ToArray();
            var team = booked.Where(t => t.Genre == AccountGenre.SoccerTeam).Select(Receipt).ToArray();
            // Nothing but the stadium supplies these stations, and development builds
            // nothing within the horizon (anything else would be outside the model).
            Assert.Single(s.World.City!.State.Structures);
            Assert.Equal([a], s.World.Stations!.Listeners.Single(l => l.ProviderId == stadium).Stations.AsEnumerable());
            Assert.Equal([stadium], s.World.Stations.ListenerMemberships.Single(x => x.StationId == a).Providers.AsEnumerable());
            Assert.Empty(s.World.Stations.ListenerMemberships.SingleOrDefault(x => x.StationId == b)?.Providers ?? []);
            if (rows.TryGetValue(m, out var row))
            {
                seen++;
                var at = Text(m);
                Assert.True(Longs(row.GetProperty("A")).SequenceEqual(Vector(s, A)), $"Station A differs at {at}: {string.Join(",", Vector(s, A))}");
                Assert.True(Longs(row.GetProperty("B")).SequenceEqual(Vector(s, B)), $"Station B differs at {at}: {string.Join(",", Vector(s, B))}");
                Assert.True(Longs(row.GetProperty("train")).SequenceEqual(Train(s)), $"Train differs at {at}: {string.Join(",", Train(s))}");
                Assert.Equal(row.TryGetProperty("fares", out var f) ? Longs(f) : [], fares);
                Assert.Equal(row.TryGetProperty("team", out var r) ? r.EnumerateArray().Select(Receipt).ToArray() : [], team);
                if (row.TryGetProperty("base", out var population)) Assert.Equal(population.GetInt32(), Season(s).Base);
                if (arrivals.TryGetValue(m, out var cell)) Assert.Equal(cell, Head(s));
                if (row.TryGetProperty("logs", out var logs))
                    foreach (var (key, p) in new[] { ("A", A), ("B", B) })
                    {
                        var x = Building(s, p);
                        var expected = logs.GetProperty(key).EnumerateArray().Select(l => (l[0].GetInt32(), l[1].GetDouble(), l[2].GetDouble())).ToArray();
                        Assert.Equal(expected, new[] { x.Imports, x.Exports, x.Trains }.Select(l => (l.Yesterday, l.ThisWeek, l.LastWeekPerDay)).ToArray());
                    }
                if (row.TryGetProperty("plans", out var plans))
                    Assert.Equal(plans.EnumerateArray().Select(p => (p[0].GetString() == "A" ? a : b, p[1].GetDouble(), p[2].GetInt32())).ToArray(),
                        s.World.City.State.Plans.Select(p => (p.StationId, p.Strength, p.Budget)).ToArray());
            }
            else
            {
                Assert.True(before == Observed(s), $"Unpredicted change at {Text(m)}: {Observed(s)}");
                Assert.Empty(fares); Assert.Empty(team);
            }
            if (reopen.Count > 0 && reopen.Min == m) { reopen.Remove(m); s = Reopen(s); }
        }
        Assert.Equal(rows.Count, seen);
        Assert.Empty(reopen);
        var final = root.GetProperty("final");
        Assert.Equal(final.GetProperty("base").GetInt32(), Season(s).Base);
        Assert.Equal(final.GetProperty("fares").GetProperty("total").GetInt64(),
            s.Construction.Accounts.Transactions.Where(t => t.Operation == "stationUnload" && t.AbsoluteMinute > deploy).Sum(t => t.Revenue));
        return s;
    }

    [Fact]
    public void Stadium_service_matches_the_independent_prediction_at_every_minute()
    {
        using var doc = Record(); var root = doc.RootElement;
        Assert.Equal("P8-20", root.GetProperty("slice").GetString());
        var s = Replay(root, []);
        // Both games' crowds: the special listener supplies Base uncapped at A, the
        // packed formation boards 594 and the fare books at the destination.
        foreach (var g in root.GetProperty("games").EnumerateArray())
        {
            var played = Season(s).Games.SingleOrDefault(x => x.Id == g.GetProperty("game").GetInt64());
            Assert.True(played == null || played.Result!.Audience == g.GetProperty("audience").GetInt32());
            Assert.Contains(g.GetProperty("departures").EnumerateArray(), d => d.GetProperty("boarded").GetInt32() == Stock.Create(3).PackedCapacity);
        }
    }

    // Reopen points: between the game and its +1 h phase, with the crowd waiting
    // before the first packed departure, with packed passengers aboard, the Saturday
    // rotation and the minute before the second game's pre-rise departure.
    [Fact]
    public void Save_and_reopen_inside_the_service_continues_exactly()
    {
        using var doc = Record(); var root = doc.RootElement;
        var games = root.GetProperty("games").EnumerateArray().ToArray();
        var first = games[0].GetProperty("departures")[0]; var fare = games[0].GetProperty("crowdFares")[0];
        long[] points = [At(games[0].GetProperty("at").GetString()!) + 30, At(first.GetProperty("at").GetString()!) - 1,
            At(fare.GetProperty("at").GetString()!) - 1, At("Y1-04-15 00:00"), At(games[1].GetProperty("departures")[0].GetProperty("at").GetString()!) - 1];
        var split = Replay(root, points);
        var straight = Replay(root, []);
        Assert.Equal(SaveCodec.Write(straight), SaveCodec.Write(split));
    }

    // Browser inputs (stadium-service.spec.ts), both from the uninterrupted production
    // run: the world one minute before game 1's +1 h phase, and the world one minute
    // before game 2's pre-rise departure. The spec steps them against the record.
    // FREETRAIN_STADIUM_SERVICE_OUTPUT writes them; the committed files must equal
    // fresh production output.
    [Fact]
    public void Browser_fixtures_are_the_production_run_before_both_crowds()
    {
        using var doc = Record(); var root = doc.RootElement; Inputs(root.GetProperty("inputs"));
        var games = root.GetProperty("games").EnumerateArray().ToArray();
        (string Suffix, long At)[] marks = [("", At(games[0].GetProperty("riseAt").GetString()!) - 1),
            (".game2.json", At(games[1].GetProperty("departures")[0].GetProperty("at").GetString()!) - 1)];
        var s = Deployed(At(root.GetProperty("inputs").GetProperty("deployedAt").GetString()!));
        var files = new Dictionary<string, byte[]>();
        foreach (var (suffix, at) in marks)
        {
            while (s.Clock.Time.AbsoluteMinute < at) s.AdvanceOneMinute();
            Assert.True(s.Paused);
            files[suffix] = SaveCodec.Write(s);
        }
        if (Environment.GetEnvironmentVariable("FREETRAIN_STADIUM_SERVICE_OUTPUT") is { } path)
            foreach (var (suffix, bytes) in files) File.WriteAllBytes(path + suffix, bytes);
        foreach (var (suffix, bytes) in files)
            Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Stadium/stadium-service-v14.json" + suffix)), bytes);
    }
}
