using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-18: season schedule, games and attendance on a real stadium. Each seeded
// trace of economy-stadium-traces.json (re-derived by the independent
// scripts/economy-stadium-traces.py) is replayed through the live mixed session:
// the stadium is placed with the soccer stadium tool's command path and completes
// by natural construction, then every stadium callback minute is compared with the
// model (state digest, pending stadium callbacks, receipts, fixtures, listener
// population and station demand) across at least two seasons. Save/reopen at the
// awkward points continues exactly.
public class StadiumSeasonTests
{
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static CityStructureDefinition Stadium => City.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
    // As in StadiumConstructionTests: the lot's anchor is 19 from the station.
    static readonly Location Lot = new(26, 26, 2);
    static readonly Location Near = new(12, 12, 2);
    static readonly int[] MonthDays = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

    static JsonDocument Traces() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial/economy-stadium-traces.json")));
    static long At(string s)
    {
        var p = s.Split(' ', '-', ':');
        var month = int.Parse(p[1], CultureInfo.InvariantCulture);
        return (int.Parse(p[0][1..], CultureInfo.InvariantCulture) - 1) * 365L * GameTime.Day +
            (MonthDays.Take(month - 1).Sum() + int.Parse(p[2], CultureInfo.InvariantCulture) - 1) * GameTime.Day +
            int.Parse(p[3], CultureInfo.InvariantCulture) * 60L + int.Parse(p[4], CultureInfo.InvariantCulture);
    }
    static string Text(long minute) { var t = new GameTime(minute); return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}"; }
    static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // ---- Live session harness -------------------------------------------------
    static CityCandidate Capture(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());
    static MixedSessionState Placed(int seed, long minute)
    {
        var t = new TerrainWorld(TerrainProfiles.Bundled, "Stadium", new(64, 24, 16), 0, Enumerable.Repeat(new TerrainCell(2), 64 * 24), new(1, []), []);
        var world = new MixedWorld(Rail, t, new(1, []), [], [], city: CityGraph.Empty(City, t.Space));
        var s = new MixedSessionState(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(64, 24, 16), 0)),
            clock: new(minute, 0, []), random: new RandomStreams(seed).Capture());
        s = StationBuildingConstruction.Commit(s, StationBuildingConstruction.Preview(s.World, Near, StationStateTests.Definition.Reference));
        return FixedCityConstruction.Commit(s, FixedCityConstruction.Preview(Capture(s), Lot, Stadium.Reference, CityConstructionCaller.LegacyPlayer));
    }
    static MixedSessionState Completed(int seed, long placed)
    {
        var s = Placed(seed, placed);
        for (var i = 0; i < 20000 && s.World.Economy?.State.Stadiums.IsEmpty != false; i++) s.AdvanceOneMinute();
        return s;
    }
    // Idle minutes change nothing but the session minute counter (no trains, so no
    // passenger effects); skipping them restores the session one minute before the
    // next due callback. Jumped_minutes_change_nothing_but_the_session_counter
    // proves this against a minute-by-minute live run.
    static MixedSessionState Jump(MixedSessionState s, long minute) =>
        new(s.Construction, s.Provenance, s.ConstructionMode, s.Clock.Capture() with { AbsoluteMinute = minute }, s.Paused, s.Random.Capture(), s.Revision, defaultBell: s.DefaultBell);
    static MixedSessionState JumpWithWeather(MixedSessionState s, long minute)
    {
        var weather = s.Weather;
        var seed = s.Random.Seed;
        var current = s.Clock.Time.AbsoluteMinute;
        var interval = WeatherModel.EvaluationInterval;
        // Advance weather at every 6-hour boundary in [current, minute) matching AdvanceOneMinute()
        // (which checks weather at `Clock.Time.AbsoluteMinute` before calling `Clock.Advance()`).
        var check = current % interval == 0 ? current : current + (interval - current % interval);
        for (; check < minute; check += interval)
            weather = WeatherModel.Advance(weather, new GameTime(check), seed);
        return new(s.Construction, s.Provenance, s.ConstructionMode, s.Clock.Capture() with { AbsoluteMinute = minute }, s.Paused, s.Random.Capture(), s.Revision, defaultBell: s.DefaultBell, weather: weather);
    }
    static MixedSessionState WithRevision(MixedSessionState s, long revision) =>
        new(s.Construction, s.Provenance, s.ConstructionMode, s.Clock.Capture(), s.Paused, s.Random.Capture(), revision, defaultBell: s.DefaultBell, weather: s.Weather);
    static byte[] Save(MixedSessionState s) => SaveCodec.Write(s);
    static MixedSessionState Reopen(MixedSessionState s)
    {
        var bytes = Save(s);
        var reopened = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes, Save(reopened));
        return reopened;
    }
    static long NextDue(MixedSessionState s) => s.Clock.Capture().Pending.Min(a => a.DueMinute);
    // The session's own InvestStadiumCandidate, minus the quote review (P8-05 covers it).
    static MixedSessionState Invest(MixedSessionState s, string action)
    {
        var economy = s.World.Economy!.State;
        var (stadium, receipts) = action == "reinforce" ? StadiumSeason.Reinforce(economy.Stadiums.Single()) : StadiumSeason.Publicize(economy.Stadiums.Single());
        var next = s.Construction.ReplaceEconomy(s.World.Revision, new EconomyGraph(economy with { Stadiums = [stadium] }), receipts, s.Clock.Time,
            action == "reinforce" ? EconomyOperations.StadiumReinforce : EconomyOperations.StadiumPublicity);
        return s.Successor(s.Revision, next, s.ConstructionMode);
    }

    // ---- The record's canonical state -----------------------------------------
    static int Kind(EconomyHandlerKind kind) => kind switch
    {
        EconomyHandlerKind.StadiumDecay => 0, EconomyHandlerKind.StadiumNewYear => 1, EconomyHandlerKind.GamePlay => 2,
        EconomyHandlerKind.GameTimeout => 3, EconomyHandlerKind.GameReturnStart => 4, EconomyHandlerKind.GameReturnEnd => 5,
        _ => throw new ArgumentException("Not a stadium callback."),
    };
    static StadiumState Season(MixedSessionState s) => s.World.Economy!.State.Stadiums.Single();
    static IEnumerable<long> Vector(MixedSessionState s)
    {
        var x = Season(s);
        foreach (var v in new long[] { x.Strength, x.Popularity, x.Matches, x.Wins, x.Draws, x.Base, x.Entering, x.NextGameId }) yield return v;
        Assert.Equal(x.Games.Select(g => g.Id).Order(), x.Games.Select(g => g.Id));
        foreach (var g in x.Games)
        {
            var r = g.Result;
            foreach (var v in new long[] { g.Id, g.Opponent, g.DateMinute }) yield return v;
            foreach (var v in r == null ? [-1, -1, -1, -1] : new long[] { r.Score.Home, r.Score.Away, r.Audience, r.ReturningAudience }) yield return v;
        }
        yield return x.Past.Length;
        foreach (var p in x.Past) yield return p;
        var prefix = $"economy/stadium/{x.OwnerId}/";
        foreach (var a in s.Clock.Capture().Pending.Where(a => a.HandlerId.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(a => a.DueMinute).ThenBy(a => a.Order))
        {
            var key = EconomyHandlers.Parse(a.HandlerId);
            yield return a.DueMinute; yield return Kind(key.Kind); yield return key.Game;
        }
    }
    static string Digest(MixedSessionState s) => Sha(string.Join(",", Vector(s).Select(v => v.ToString(CultureInfo.InvariantCulture))));
    static string Stream(MixedSessionState s)
    {
        var r = s.Random.Capture().Streams.Single(x => x.Id == "stadium").State;
        return Sha(string.Join(",", r.Values.Prepend(r.Index).Select(v => v.ToString(CultureInfo.InvariantCulture))));
    }
    static StationListener Listener(MixedSessionState s) => s.World.Stations!.Listeners.Single(l => l.ProviderId == Season(s).OwnerId);
    static long StationId(MixedSessionState s) => s.World.Stations!.Buildings.Single(b => b.Location == Near).Id;
    static CityStructure Host(MixedSessionState s) => s.World.City!.State.Structures.Single(o => o.Id == Season(s).OwnerId);
    static (string, long, long)[] SoccerTeam(MixedSessionState s, int skip) =>
        [.. s.Construction.Accounts.Transactions.Skip(skip).Where(t => t.Genre == AccountGenre.SoccerTeam).Select(t => (t.Operation, t.Expenditure, t.Revenue))];
    static (string, long, long) Receipt(JsonElement r, string operation) =>
        r.GetProperty("kind").GetString() == "spend" ? (operation, r.GetProperty("amount").GetInt64(), 0L) : (operation, 0L, r.GetProperty("amount").GetInt64());
    static string Operation(string e) => e switch
    {
        "game" => EconomyOperations.StadiumGame, "reinforce" => EconomyOperations.StadiumReinforce,
        "publicize" => EconomyOperations.StadiumPublicity, _ => "none",
    };
    static long[] Ids(JsonElement e) => [.. e.EnumerateArray().Select(v => v.GetInt64())];
    static (int, int) Population(JsonElement e) => (e[0].GetInt32(), e[1].GetInt32());

    static IEnumerable<(long At, string Action)> Investments(JsonElement trace, long built, long until)
    {
        if (!trace.TryGetProperty("investments", out var rule)) yield break;
        int day = rule.GetProperty("day").GetInt32(), hour = rule.GetProperty("hour").GetInt32();
        var actions = rule.GetProperty("actions").EnumerateArray().Select(a => a.GetString()!).ToArray();
        var t = new GameTime(built);
        for (int y = t.YearNumber, m = t.Month; ; (y, m) = m == 12 ? (y + 1, 1) : (y, m + 1))
        {
            var at = At($"Y{y}-{m:00}-{day:00} {hour:00}:00");
            if (at > until) yield break;
            if (at > built) foreach (var a in actions) yield return (at, a);
        }
    }

    // Replays one record trace through the live session from its completion. At
    // each `reopenAt` minute (after that minute's callbacks) the session is saved
    // and reopened, and the reopened world continues.
    static MixedSessionState Replay(JsonElement trace, IReadOnlyCollection<long> reopenAt)
    {
        var built = At(trace.GetProperty("builtAt").GetString()!);var until = At(trace.GetProperty("until").GetString()!);
        var s = Completed(trace.GetProperty("seed").GetInt32(), At(trace.GetProperty("placedAt").GetString()!));
        // The completion minute is the production construction result the record names.
        Assert.Equal(Text(built), Text(s.Clock.Time.AbsoluteMinute));
        var b = trace.GetProperty("built");
        Assert.Equal(b.GetProperty("digest").GetString(), Digest(s));
        Assert.Equal(8, s.Random.Capture().Streams.Single(x => x.Id == "stadium").State.Index);  // a fresh stream, eight draws
        Assert.Equal(b.GetProperty("fixtures").EnumerateArray().Select(f => (f.GetProperty("game").GetInt64(), f.GetProperty("at").GetString()!, f.GetProperty("opponent").GetInt32())),
            Season(s).Games.Select(g => (g.Id, Text(g.DateMinute), g.Opponent)));
        Assert.Equal([(EconomyOperations.StadiumCompletion, 330_000_000L, 0L)], SoccerTeam(s, 0));
        var station = StationId(s);
        var plan = new Queue<(long At, string Action)>(Investments(trace, built, until));
        var rows = trace.GetProperty("minutes").EnumerateArray().ToArray();
        var reopen = new SortedSet<long>(reopenAt);
        var row = 0;
        while (true)
        {
            var due = NextDue(s);var invest = plan.Count > 0 ? plan.Peek().At : long.MaxValue;
            var next = Math.Min(Math.Min(due, invest), reopen.Count > 0 ? reopen.Min : long.MaxValue);
            if (next > until) break;
            var before = Digest(s);var journal = s.Construction.Accounts.Transactions.Length;var revision = Host(s).Revision;
            if (due == next) { if (due - 1 > s.Clock.Time.AbsoluteMinute) s = Jump(s, due - 1); s.AdvanceOneMinute(); }
            else s = Jump(s, next);
            var now = s.Clock.Time.AbsoluteMinute;
            while (plan.Count > 0 && plan.Peek().At == now) s = Invest(s, plan.Dequeue().Action);
            if (row < rows.Length && rows[row].GetProperty("at").GetString() == Text(now))
            {
                var r = rows[row++];var events = r.GetProperty("events").EnumerateArray().ToArray();
                Assert.True(r.GetProperty("digest").GetString() == Digest(s), $"Stadium state differs at {Text(now)}");
                Assert.Equal(events.SelectMany(e => e.TryGetProperty("receipts", out var x) ? x.EnumerateArray().Select(c => Receipt(c, Operation(e.GetProperty("event").GetString()!))) : []),
                    SoccerTeam(s, journal));
                foreach (var e in events.Where(e => e.GetProperty("event").GetString() == "game"))
                {
                    var g = Season(s).Games.Single(x => x.Id == e.GetProperty("game").GetInt64());
                    Assert.Equal((Text(now), e.GetProperty("opponent").GetInt32(), e.GetProperty("audience").GetInt32(), e.GetProperty("score")[0].GetInt32(), e.GetProperty("score")[1].GetInt32()),
                        (Text(g.DateMinute), g.Opponent, g.Result!.Audience, g.Result.Score.Home, g.Result.Score.Away));
                }
                // ECON-D034: the port's fixtures are the unplayed games in scheduling order.
                if (events.LastOrDefault(e => e.TryGetProperty("fixtures", out _)) is { ValueKind: JsonValueKind.Object } last)
                    Assert.Equal(Ids(last.GetProperty("fixtures")), Season(s).Future.Select(g => g.Id));
                // The special listener carries Base/Entering in the same successor, its
                // owner revision moving once per changing callback; demand is Base.
                var population = (10, 10);
                var changes = 0;
                foreach (var e in events)
                    if (e.TryGetProperty("population", out var p)) { changes += Population(p) != population ? 1 : 0; population = Population(p); }
                var season = Season(s);var listener = Listener(s).Provider!.Population;
                Assert.Equal((season.Base, season.Entering), (listener.Base, listener.Entering));
                Assert.Equal(season.Base, StationCatchment.Demand(s.World.Stations!, station, s.Clock.Time));
                if (changes > 0) Assert.Equal(revision + changes, Host(s).Revision);
            }
            else
            {
                // A minute without a stadium callback or investment leaves the stadium alone.
                Assert.Equal(before, Digest(s));
                Assert.Empty(SoccerTeam(s, journal));
            }
            if (reopen.Count > 0 && reopen.Min == now) { reopen.Remove(now); s = Reopen(s); }
        }
        Assert.Equal(rows.Length, row);
        Assert.Empty(reopen);
        var f = trace.GetProperty("final");
        var end = Season(s);
        Assert.Equal(f.GetProperty("digest").GetString(), Digest(s));
        Assert.Equal((f.GetProperty("strength").GetInt32(), f.GetProperty("popularity").GetInt32(), f.GetProperty("nextGame").GetInt64()),
            (end.Strength, end.Popularity, end.NextGameId));
        Assert.Equal(Ids(f.GetProperty("record")), new long[] { end.Matches, end.Wins, end.Draws });
        Assert.Equal(Ids(f.GetProperty("fixtures")), end.Future.Select(g => g.Id));
        Assert.Equal(Ids(f.GetProperty("past")), end.Past);
        Assert.Equal(f.GetProperty("stream").GetString(), Stream(s));
        return s;
    }

    public static TheoryData<int> TraceIndexes() => [0, 1, 2];

    [Theory]
    [MemberData(nameof(TraceIndexes))]
    public void Seeded_multi_season_traces_match_the_independent_model_on_a_real_stadium(int index)
    {
        using var doc = Traces();var root = doc.RootElement;
        Assert.Equal("P8-18", root.GetProperty("slice").GetString());
        Assert.Equal(root.GetProperty("generatorCheck").GetProperty("seed0First").GetInt32(), new GameRandom(0).Next());
        Assert.Equal(root.GetProperty("generatorCheck").GetProperty("stadiumSeed0").GetInt32(), RandomStreams.DeriveSeed(0, "stadium"));
        var trace = root.GetProperty("traces")[index];
        var s = Replay(trace, []);
        // Every SoccerTeam booking is a completion, game day or investment, in model order.
        var events = trace.GetProperty("minutes").EnumerateArray().SelectMany(r => r.GetProperty("events").EnumerateArray()).ToArray();
        Assert.Equal(1 + events.Sum(e => e.TryGetProperty("receipts", out var x) ? x.GetArrayLength() : 0),
            s.Construction.Accounts.Transactions.Count(t => t.Genre == AccountGenre.SoccerTeam));
    }

    // Reopen points: inside a game day (after the game, before both audience
    // phases), between the phases, in the December gap, the minute before a
    // new-year reset, a shared-minute game day and right after an investment.
    // The reopened world must follow the model and end byte-identical to a world
    // that never stopped.
    [Theory]
    [MemberData(nameof(TraceIndexes))]
    public void Save_and_reopen_at_awkward_points_continues_each_trace_exactly(int index)
    {
        using var doc = Traces();
        var trace = doc.RootElement.GetProperty("traces")[index];
        var rows = trace.GetProperty("minutes").EnumerateArray().Select(r => (At: At(r.GetProperty("at").GetString()!),
            Events: r.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("event").GetString()!).ToArray())).ToArray();
        var game = rows.First(r => r.Events.Contains("game")).At;
        var phases = rows.First(r => r.Events.Contains("returnStart")).At;
        var gap = rows.Where(r => r.Events.Contains("game") && new GameTime(r.At).Month == 12).Select(r => r.At).First();
        var reset = rows.First(r => r.Events.Contains("newYear")).At;
        List<long> points = [game + 30, phases + 60, gap + 20 * GameTime.Day, reset - 1];
        if (rows.FirstOrDefault(r => r.Events.Count(e => e == "game") > 1) is { Events: not null } shared) points.Add(shared.At);
        if (rows.FirstOrDefault(r => r.Events.Contains("reinforce")) is { Events: not null } invested) points.Add(invested.At);
        var split = Replay(trace, points.Distinct().Order().ToArray());
        var straight = Replay(trace, []);
        Assert.Equal(Save(straight), Save(split));
    }

    // The jump harness against the real minute-by-minute live session, from
    // completion through the first two game days and their audience phases.
    [Fact]
    public void Jumped_minutes_change_nothing_but_the_session_counter()
    {
        using var doc = Traces();
        var trace = doc.RootElement.GetProperty("traces")[0];
        var live = Completed(trace.GetProperty("seed").GetInt32(), At(trace.GetProperty("placedAt").GetString()!));
        var jumped = Reopen(live);
        var until = Season(live).Games.OrderBy(g => g.DateMinute).ElementAt(1).DateMinute + 4 * 60;
        while (live.Clock.Time.AbsoluteMinute < until) live.AdvanceOneMinute();
        while (NextDue(jumped) <= until) { if (NextDue(jumped) - 1 > jumped.Clock.Time.AbsoluteMinute) jumped = JumpWithWeather(jumped, NextDue(jumped) - 1); jumped.AdvanceOneMinute(); }
        jumped = JumpWithWeather(jumped, until);
        Assert.Equal(2, Season(live).Matches);
        Assert.True(live.Revision > jumped.Revision);
        Assert.Equal(Save(live), Save(WithRevision(jumped, live.Revision)));
    }

    // P8-02 `season-built-december` keeps the source fixture list beside the
    // corrected one (ECON-D034); the record carries both, re-derived from its
    // literal draws, and they part once a January game's follow-up plays.
    [Fact]
    public void The_P8_02_December_trace_keeps_the_source_fixture_list_beside_the_corrected_one()
    {
        using var doc = Traces();
        var rows = doc.RootElement.GetProperty("p802December").EnumerateArray().ToArray();
        Assert.All(rows.Take(4), r => Assert.Equal(Ids(r.GetProperty("fixtures")), Ids(r.GetProperty("sourceFixtures"))));
        var feb3 = rows.Single(r => r.GetProperty("at").GetString() == "Y2-02-03 14:00");
        // The source drops the Mar 24 fixture (game 5) and keeps the played game 7.
        Assert.Equal([5L, 6, 8, 9], Ids(feb3.GetProperty("fixtures")));
        Assert.Equal([6L, 7, 8, 9], Ids(feb3.GetProperty("sourceFixtures")));
        // The seeded December-built trace diverges the same way on the real stadium.
        var december = doc.RootElement.GetProperty("traces").EnumerateArray().Single(t => new GameTime(At(t.GetProperty("builtAt").GetString()!)).Month == 12);
        Assert.Contains(december.GetProperty("minutes").EnumerateArray().SelectMany(r => r.GetProperty("events").EnumerateArray()),
            e => e.GetProperty("event").GetString() == "game" && !Ids(e.GetProperty("fixtures")).SequenceEqual(Ids(e.GetProperty("sourceFixtures"))));
    }
}
