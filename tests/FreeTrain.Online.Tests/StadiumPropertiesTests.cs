using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-19: the stadium property dialog's authority (StadiumPropertyDialog.onOK,
// reinforce, doPR) on a real stadium built by the soccer stadium tool's command
// path and completed by natural construction, then run to its first game day.
public class StadiumPropertiesTests
{
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static CityStructureDefinition Stadium => City.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
    // As in StadiumConstructionTests: the lot's anchor is 19 from the station.
    static readonly Location Lot = new(26, 26, 2);
    static readonly Location Near = new(12, 12, 2);
    static CityCandidate Capture(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());
    static MixedSessionState Completed()
    {
        var t = new TerrainWorld(TerrainProfiles.Bundled, "Stadium", new(64, 24, 16), 0, Enumerable.Repeat(new TerrainCell(2), 64 * 24), new(1, []), []);
        var world = new MixedWorld(Rail, t, new(1, []), [], [], city: CityGraph.Empty(City, t.Space));
        var s = new MixedSessionState(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(64, 24, 16), 0)),
            clock: new(1980, 0, []), random: new RandomStreams(7).Capture());
        s = StationBuildingConstruction.Commit(s, StationBuildingConstruction.Preview(s.World, Near, StationStateTests.Definition.Reference));
        s = FixedCityConstruction.Commit(s, FixedCityConstruction.Preview(Capture(s), Lot, Stadium.Reference, CityConstructionCaller.LegacyPlayer));
        for (var i = 0; i < 20000 && s.World.Economy?.State.Stadiums.IsEmpty != false; i++) s.AdvanceOneMinute();
        Assert.Single(s.World.Economy!.State.Stadiums);
        return s;
    }
    static StadiumState Season(MixedSessionState s) => s.World.Economy!.State.Stadiums.Single();
    static long NextGame(MixedSessionState s) => Season(s).Future.Min(g => g.DateMinute);
    // Live minutes, one at a time, until `played` games have results and the clock
    // stands one minute before the next game (one Step plays it).
    static MixedSessionState BeforeGame(MixedSessionState s, int played)
    {
        for (var i = 0; i < 400_000 && (Season(s).Games.Count(g => g.Result != null) < played || s.Clock.Time.AbsoluteMinute < NextGame(s) - 1); i++)
            s.AdvanceOneMinute();
        Assert.Equal(played, Season(s).Games.Count(g => g.Result != null));
        Assert.Equal(NextGame(s) - 1, s.Clock.Time.AbsoluteMinute);
        return s;
    }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static SessionHost Host(MixedSessionState state) => new(state, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    static async Task<byte[]> Save(SessionHost h) { var task = h.CaptureSave(); h.Pump(0); return await task; }
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task = h.Enqueue(p ?? new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, payload)); h.Pump(0); return await task; }
    static string Json(StadiumState s) => JsonSerializer.Serialize(EconomyWire.Stadium(s), WireJson.CreateOptions());
    static string Code(WireMessage m) => Assert.IsType<RejectedMessage>(m).Code;
    static int Draws(MixedSessionState s) => s.Random.Capture().Streams.Single(x => x.Id == "stadium").State.Index;
    static StadiumRead Published(SessionHost h) => h.Snapshot().Mixed!.Economy!.Stadiums.Single();
    static long OwnerRevision(SessionHost h, long id) => h.Snapshot().Mixed!.City!.Structures.Single(c => c.Id == id).Revision;

    [Fact]
    public void Names_are_trimmed_bounded_and_an_empty_name_is_unnamed()
    {
        Assert.Equal("Riverside Park", StadiumSeason.StadiumName("  Riverside Park　"));
        Assert.Equal("緑ヶ丘スタジアム", StadiumSeason.StadiumName("緑ヶ丘スタジアム"));
        Assert.Null(StadiumSeason.StadiumName(""));
        Assert.Null(StadiumSeason.StadiumName(" \t "));
        Assert.Equal(new string('x', StadiumState.MaximumName), StadiumSeason.StadiumName(new string('x', StadiumState.MaximumName)));
        Assert.Equal(new string('x', StadiumState.MaximumName), StadiumSeason.StadiumName(" " + new string('x', StadiumState.MaximumName) + " "));
        Assert.Throws<ArgumentException>(() => StadiumSeason.StadiumName(new string('x', StadiumState.MaximumName + 1)));
        Assert.Throws<ArgumentException>(() => StadiumSeason.StadiumName("Riverside\u0007Park"));
        Assert.Throws<ArgumentException>(() => StadiumSeason.StadiumName("Riverside\nPark"));
        var s = Season(Completed());
        var renamed = StadiumSeason.Rename(s, " Park ", "");
        Assert.Equal(("Park", (string?)null), (renamed.StadiumName, renamed.TeamName));
        // Nothing else of the stadium changes (no cost, no draw, no level).
        Assert.Equal(s, renamed with { StadiumName = s.StadiumName, TeamName = s.TeamName });
    }

    [Fact]
    public void Reinforce_and_PR_charge_10000000_each_even_at_the_100_cap()
    {
        var s = Season(Completed());
        for (var i = 0; i < 7; i++) { s = StadiumSeason.Reinforce(s).State; s = StadiumSeason.Publicize(s).State; }
        Assert.Equal((100, 100), (s.Strength, s.Popularity));
        // "we will charge anyway even if we are the strongest."
        var (strong, receipts) = StadiumSeason.Reinforce(s);
        Assert.Equal(100, strong.Strength);
        var (popular, pr) = StadiumSeason.Publicize(s);
        Assert.Equal(100, popular.Popularity);
        foreach (var r in new[] { receipts, pr })
            Assert.Equal((10_000_000L, AccountGenre.SoccerTeam, false), (r.Single().Amount, r.Single().Genre, r.Single().Earn));
    }

    [Fact]
    public async Task Rename_is_free_drawless_and_fenced_on_the_confirmed_names_so_a_draft_survives_game_callbacks()
    {
        var start = BeforeGame(Completed(), 0);
        using var host = Host(start);
        var observer = new ParticipantContext("viewer", ParticipantRole.Observer); var op = new ParticipantContext("operator", ParticipantRole.Operator);
        host.RegisterParticipant(observer); host.RegisterParticipant(op);
        var id = Season(start).OwnerId; var original = await Save(host);
        RenameStadiumCommand Rename(string stadium, string team, string? expectedStadium = null, string? expectedTeam = null) =>
            new(id, expectedStadium, expectedTeam, stadium, team);

        // ECON-D031: Observers are refused before dispatch; nothing changes.
        Assert.Equal("notAuthorized", Code(await Send(host, Rename("Riverside Park", "Riverside FC"), observer)));
        Assert.Equal(original, await Save(host));

        // A draft edited from the unnamed stadium, held across the game, its
        // audience phases (+1 h, +3 h) and the owner revisions they advance.
        var revision = OwnerRevision(host, id); var played = Published(host).Past.Length;
        for (var i = 0; i < 181; i++) Assert.IsType<AcceptedMessage>(await Send(host, new StepCommand()));
        Assert.Equal(played + 1, Published(host).Past.Length);
        Assert.Equal(revision + 3, OwnerRevision(host, id));
        var at = Read(await Save(host)); var cash = at.Construction.Accounts.Cash;
        var journal = at.Construction.Accounts.Transactions.Length; var draws = Draws(at);
        Assert.IsType<AcceptedMessage>(await Send(host, Rename("  Riverside Park ", "Riverside FC"), op));
        var after = Read(await Save(host));
        Assert.Equal(("Riverside Park", "Riverside FC"), (Season(after).StadiumName, Season(after).TeamName));
        // Free and drawless: no journal entry, no cash, no draw; only the names moved.
        Assert.Equal((cash, journal, draws), (after.Construction.Accounts.Cash, after.Construction.Accounts.Transactions.Length, Draws(after)));
        Assert.Equal(Json(Season(at)), Json(Season(after) with { StadiumName = null, TeamName = null }));
        Assert.Equal(at.World.Revision + 1, after.World.Revision);
        // The owner entity is untouched: a removal review held across the rename stays valid.
        Assert.Equal(revision + 3, OwnerRevision(host, id));

        // A second browser's draft from the old names is stale after the peer's rename.
        Assert.Equal("staleRevision", Code(await Send(host, Rename("Hilltop Arena", "Hilltop United"))));
        // Unchanged names on the current basis are accepted and change nothing.
        var named = await Save(host);
        Assert.IsType<AcceptedMessage>(await Send(host, Rename("Riverside Park", "Riverside FC", "Riverside Park", "Riverside FC")));
        Assert.Equal(named, await Save(host));
        // Names over the limit or with control characters are refused, never cut.
        Assert.Equal("invalidInput", Code(await Send(host, Rename(new string('x', 257), "FC", "Riverside Park", "Riverside FC"))));
        Assert.Equal("invalidInput", Code(await Send(host, Rename("Park", "F\u0000C", "Riverside Park", "Riverside FC"))));
        Assert.Equal(named, await Save(host));
        // Japanese names; an emptied team name is unnamed again.
        Assert.IsType<AcceptedMessage>(await Send(host, Rename("緑ヶ丘スタジアム", " ", "Riverside Park", "Riverside FC")));
        Assert.Equal(("緑ヶ丘スタジアム", (string?)null), (Published(host).StadiumName, Published(host).TeamName));
        // An unknown stadium is a stale review.
        Assert.Equal("staleRevision", Code(await Send(host, new RenameStadiumCommand(id + 1000, null, null, "X", "Y"))));

        // Peers receive the stadium row; the save reopens exactly and continues.
        var delta = StateDifference.Between(MixedWire.LiveSnapshot(Read(original), 1), host.LiveSnapshot());
        Assert.Contains(delta.MixedPatch!.Economy!.Changes!.Stadiums!.Upsert!, r => r.StadiumName == "緑ヶ丘スタジアム");
        var saved = await Save(host); var reopened = Read(saved);
        Assert.Equal(saved, SaveCodec.Write(reopened));
        Assert.Equal("緑ヶ丘スタジアム", Season(reopened).StadiumName);
        var live = Read(saved);
        for (var i = 0; i < 60; i++) { live.AdvanceOneMinute(); reopened.AdvanceOneMinute(); }
        Assert.Equal(SaveCodec.Write(live), SaveCodec.Write(reopened));
    }

    [Fact]
    public async Task A_rename_held_across_the_stadium_removal_is_stale()
    {
        var s = Completed(); var id = Season(s).OwnerId;
        var owner = s.World.City!.State.Structures.Single(o => o.Id == id);
        var removed = FixedCityConstruction.Commit(s, FixedCityConstruction.PreviewRemoval(Capture(s), Lot, id, owner.Revision));
        using var host = Host(removed);
        Assert.Equal("staleRevision", Code(await Send(host, new RenameStadiumCommand(id, null, null, "Park", "FC"))));
    }

    // Browser inputs (stadium-properties.spec.ts): the P8-17 stadium run through two
    // games (both results within the 28-day record, four fixtures ahead) and stopped
    // one minute before the third, unnamed; and the snapshot after that minute,
    // when the third game is played. Written with FREETRAIN_STADIUM_PROPERTIES_OUTPUT;
    // the committed files must equal fresh production output.
    [Fact]
    public void Browser_fixture_is_a_real_stadium_one_minute_before_its_third_game()
    {
        var s = BeforeGame(Completed(), 2);
        var season = Season(s);
        Assert.Equal((2, 4), (season.Past.Length, season.Future.Count()));
        Assert.Null(season.StadiumName); Assert.Null(season.TeamName);
        var bytes = SaveCodec.Write(s);
        var next = Read(bytes); next.AdvanceOneMinute();
        Assert.Equal(3, Season(next).Past.Length);
        var options = WireJson.CreateOptions();
        var files = new Dictionary<string, byte[]> {
            [""] = bytes,
            [".snapshot.json"] = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize<WireMessage>(MixedWire.Snapshot(next, 1), options)) };
        if (Environment.GetEnvironmentVariable("FREETRAIN_STADIUM_PROPERTIES_OUTPUT") is { } path)
            foreach (var (suffix, b) in files) File.WriteAllBytes(path + suffix, b);
        foreach (var (suffix, b) in files)
            Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Stadium/stadium-properties-v14.json" + suffix)), b);
    }
}
