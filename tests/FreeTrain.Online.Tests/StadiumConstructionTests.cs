using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-17: the soccer stadium producer, construction, listener and removal through
// production code (FixedSizeStructController, ConstructionSite, StadiumStructure,
// PThreeDimStructure.remove, SpecialStationListenerImpl), on real stations.
public class StadiumConstructionTests
{
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static CityStructureDefinition Stadium => City.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
    static CityStructureDefinition House => City.Structures.Single(d => d.Reference.ContributionId == "{27D6D0C0-2B1A-4494-9257-14C208168075}-0:0");
    // 64x24 flat terrain (ground 2). The lot's anchor is 19 (truncated) from a
    // station at (12,12,2): inside the special reach of 20, outside the ordinary 10.
    static readonly Location Lot = new(26, 26, 2);
    static readonly Location Near = new(12, 12, 2);
    static CityCandidate Capture(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());
    static MixedSessionState Empty(params Location[] stations)
    {
        var t = new TerrainWorld(TerrainProfiles.Bundled, "Stadium", new(64, 24, 16), 0, Enumerable.Repeat(new TerrainCell(2), 64 * 24), new(1, []), []);
        var world = new MixedWorld(Rail, t, new(1, []), [], [], city: CityGraph.Empty(City, t.Space));
        var s = new MixedSessionState(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(64, 24, 16), 0)),
            clock: new(1980, 0, []), random: new RandomStreams(7).Capture());
        foreach (var p in stations) s = Station(s, p);
        return s;
    }
    static MixedSessionState Station(MixedSessionState s, Location p) =>
        StationBuildingConstruction.Commit(s, StationBuildingConstruction.Preview(s.World, p, StationStateTests.Definition.Reference));
    static MixedSessionState Place(MixedSessionState s, Location? p = null) =>
        FixedCityConstruction.Commit(s, FixedCityConstruction.Preview(Capture(s), p ?? Lot, Stadium.Reference, CityConstructionCaller.LegacyPlayer));
    static MixedSessionState Finish(MixedSessionState s)
    {
        for (var i = 0; i < 20000 && s.World.City!.State.Structures.Any(o => !o.Construction.IsEmpty); i++) s.AdvanceOneMinute();
        Assert.All(s.World.City!.State.Structures, o => Assert.Empty(o.Construction));
        return s;
    }
    static MixedSessionState Reopen(MixedSessionState s) => SaveCodec.ReadWorld(SaveCodec.Write(s), TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static CityStructure Built(MixedSessionState s) => s.World.City!.State.Structures.Single(o => o.Definition == Stadium.Reference);
    static long StationAt(MixedSessionState s, Location p) => s.World.Stations!.Buildings.Single(b => b.Location == p).Id;
    static int Draws(MixedSessionState s, string stream) => s.Random.Capture().Streams.Single(x => x.Id == stream).State.Index;

    [Fact]
    public void Placement_follows_PThreeDimStructure_legality_and_spends_nothing_until_completion()
    {
        var s = Empty(Near);
        var before = s.Construction.Accounts.Cash;
        // Only the stadium's own FixedSizeStructController places it (ECON-D026).
        Assert.Throws<ArgumentException>(() => FixedCityConstruction.Preview(Capture(s), Lot, Stadium.Reference, CityConstructionCaller.CatalogPlayer));
        Assert.Throws<ArgumentException>(() => FixedCityConstruction.Preview(Capture(s), Lot, Stadium.Reference, CityConstructionCaller.Automated));
        var site = Place(s);
        var structure = Built(site);
        Assert.Equal((false, (CitySubsidiary?)null, CityConstructionCaller.LegacyPlayer, 120), (structure.Owned, structure.Subsidiary, structure.Caller, structure.Construction.Length));
        Assert.Equal(before, site.Construction.Accounts.Cash);
        Assert.DoesNotContain(site.Construction.Accounts.Transactions.Skip(s.Construction.Accounts.Transactions.Length), t => t.Expenditure > 0);
        Assert.Null(site.World.Economy);
        Assert.DoesNotContain(site.World.Stations!.Listeners, l => l.ProviderId == structure.Id);
        // A protected occupant anywhere in the 10x6x2 volume (the station) rejects.
        Assert.Throws<ArgumentException>(() => Place(s, new(8, 8, 2)));
        // Not level: PThreeDimStructure.canBeBuilt needs ground level == z for every cell.
        Assert.Throws<ArgumentException>(() => Place(s, new(26, 26, 3)));
        // A silently reclaimable occupant (an owned land property) is reclaimed in the same successor.
        var withProperty = LandTrading.Commit(s, LandTrading.Preview(Capture(s), new(30, 28, 2), new(30, 28, 2), "buy"));
        Assert.Single(withProperty.World.City!.State.Properties);
        var reclaimed = Place(withProperty);
        Assert.Empty(reclaimed.World.City!.State.Properties);
        Assert.Equal(withProperty.World.Revision + 1, reclaimed.World.Revision);
        Assert.Equal(withProperty.Construction.Accounts.Cash, reclaimed.Construction.Accounts.Cash);
    }

    [Fact]
    public void Natural_completion_opens_the_season_books_the_price_and_attaches_the_special_listener_by_reach_20()
    {
        var s = Place(Empty(Near));
        var drawn = Draws(s, "stadium");
        s = Finish(s);
        var stadium = Built(s);
        var entity = s.World.Spatial.Entities.Single(e => e.Id == stadium.Id);
        Assert.Equal((true, (CitySubsidiary?)null, 0L, 2), (stadium.Owned, stadium.Subsidiary, stadium.Revision, stadium.Height));
        Assert.Equal((true, false, 330_000_000L), (entity.Owned, entity.SilentlyReclaimable, entity.Value));
        // StadiumStructure's constructor: one 330,000,000 SoccerTeam spend at completion.
        var completion = s.Construction.Accounts.Transactions.Single(t => t.Operation == EconomyOperations.StadiumCompletion);
        Assert.Equal((AccountGenre.SoccerTeam, 330_000_000L, 0L), (completion.Genre, completion.Expenditure, completion.Revenue));
        Assert.Single(s.Construction.Accounts.Transactions, t => t.Genre == AccountGenre.SoccerTeam);
        var season = s.World.Economy!.State.Stadiums.Single();
        Assert.Equal((stadium.Id, 40_000, 30, 30, 10, 10, 4), (season.OwnerId, season.Capacity, season.Strength, season.Popularity, season.Base, season.Entering, season.Games.Length));
        Assert.Equal(drawn + 8, Draws(s, "stadium")); // per fixture Next(2) then Next(18)
        Assert.Equal(6, s.Clock.Capture().Pending.Count(a => a.HandlerId.StartsWith($"economy/stadium/{stadium.Id}/", StringComparison.Ordinal)));
        // SpecialStationListenerImpl: attached at 19 from the station, special, uncapped, no land value.
        var listener = s.World.Stations!.Listeners.Single(l => l.ProviderId == stadium.Id);
        Assert.Equal([StationAt(s, Near)], listener.Stations.AsEnumerable());
        Assert.Equal(CityGraph.StadiumProvider(10, 10) with { Population = listener.Provider!.Population }, listener.Provider);
        Assert.Equal(("StadiumPopulation", 10, 10), (listener.Provider.Population.Kind, listener.Provider.Population.Base, listener.Provider.Population.Entering));
        Assert.Equal(10, StationCatchment.Demand(s.World.Stations, StationAt(s, Near), s.Clock.Time));
        // The producer binds the stadium definition; development never sees it.
        Assert.Equal(new CityProducer(stadium.Id, Stadium.Reference, 2), s.World.City!.State.Producers.Single());
        Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(Reopen(s)));
    }

    [Fact]
    public void Listener_creation_order_sphere_cube_and_fifth_station_asymmetry_hold_with_a_real_stadium()
    {
        // Station-first: the listener attaches in station creation order within a
        // truncated anchor distance < 20; the fifth newcomer replaces the farthest
        // without a reverse membership (STATION-D003).
        Location[] order = [new(12, 12, 2), new(14, 14, 2), new(16, 16, 2), new(18, 18, 2), new(20, 20, 2)]; // 19, 16, 14, 11, 8
        var s = Finish(Place(Empty(order)));
        var id = Built(s).Id;var graph = s.World.Stations!;
        var listener = graph.Listeners.Single(l => l.ProviderId == id);
        Assert.Equal(new[] { order[4], order[1], order[2], order[3] }, listener.Stations.Select(x => graph.Building(x).Location));
        Assert.Equal(new[] { 0, 2, 2, 2, 0 }, order.Select(p => StationCatchment.Demand(graph, StationAt(s, p), s.Clock.Time)));
        // Stadium-first: a later station advertises to every footprint voxel in the
        // inclusive cube of 20, so (45,40) joins although the anchor is 23 away;
        // the same station built first is outside the anchor sphere.
        var far = new Location(45, 40, 2);
        var stadiumFirst = Station(Finish(Place(Empty())), far);
        Assert.Equal([StationAt(stadiumFirst, far)], stadiumFirst.World.Stations!.Listeners.Single().Stations.AsEnumerable());
        Assert.Equal(10, StationCatchment.Demand(stadiumFirst.World.Stations, StationAt(stadiumFirst, far), stadiumFirst.Clock.Time));
        var stationFirst = Finish(Place(Empty(far)));
        Assert.Empty(stationFirst.World.Stations!.Listeners.Single().Stations);
        // Ordinary reach stays 10 for a house at the same distance.
        var plain = Empty(Near);
        var house = Finish(FixedCityConstruction.Commit(plain, FixedCityConstruction.Preview(Capture(plain), Lot, House.Reference)));
        Assert.Empty(house.World.Stations!.Listeners.Single().Stations);
    }

    [Fact]
    public void Game_day_phases_drive_the_listener_population_and_continue_exactly_after_reopen()
    {
        var s = Finish(Place(Empty(Near)));
        var id = Built(s).Id;var station = StationAt(s, Near);
        var game = s.World.Economy!.State.Stadiums.Single().Games.Min(g => g.DateMinute);
        while (s.Clock.Time.AbsoluteMinute < game - 1) s.AdvanceOneMinute();
        var reopened = Reopen(s);
        var revision = Built(s).Revision;
        int Base(MixedSessionState x) => x.World.Stations!.Listeners.Single(l => l.ProviderId == id).Provider!.Population.Base;
        int Entering(MixedSessionState x) => x.World.Stations!.Listeners.Single(l => l.ProviderId == id).Provider!.Population.Entering;
        s.AdvanceOneMinute(); reopened.AdvanceOneMinute();
        var audience = s.World.Economy!.State.Stadiums.Single().Games.Single(g => g.DateMinute == game).Result!.Audience;
        // Game day: entering audience/3, outgoing stays 10; the owner revision moves.
        Assert.Equal((10, audience / 3), (Base(s), Entering(s)));
        Assert.Equal(revision + 1, Built(s).Revision);
        Assert.Equal(10, StationCatchment.Demand(s.World.Stations!, station, s.Clock.Time));
        while (s.Clock.Time.AbsoluteMinute < game + 60) { s.AdvanceOneMinute(); reopened.AdvanceOneMinute(); }
        // +1 h: the audience returns (outgoing audience/3), entering back to 10.
        Assert.Equal((audience / 3, 10), (Base(s), Entering(s)));
        Assert.Equal(audience / 3, StationCatchment.Demand(s.World.Stations!, station, s.Clock.Time));
        while (s.Clock.Time.AbsoluteMinute < game + 180) { s.AdvanceOneMinute(); reopened.AdvanceOneMinute(); }
        Assert.Equal((10, 10), (Base(s), Entering(s)));
        Assert.Equal(revision + 3, Built(s).Revision);
        Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(reopened));
        // Game-day receipts book under the team genre.
        Assert.Equal(new[] { (40_000_000L, 0L), (0L, audience * 2_000L) },
            s.Construction.Accounts.Transactions.Where(t => t.Operation == EconomyOperations.StadiumGame).Select(t => (t.Expenditure, t.Revenue)));
    }

    [Fact]
    public void Removal_books_the_PThreeDimStructure_charge_and_cancels_every_stadium_callback_in_one_successor()
    {
        var s = Finish(Place(Empty(Near)));
        var id = Built(s).Id;
        var game = s.World.Economy!.State.Stadiums.Single().Games.Min(g => g.DateMinute);
        // After the first game's return start: future games, decay, new year, the
        // record timeout and the return end are all pending (P8-02 upkeep-remove).
        while (s.Clock.Time.AbsoluteMinute < game + 90) s.AdvanceOneMinute();
        var pending = s.Clock.Capture().Pending.Where(a => a.HandlerId.StartsWith($"economy/stadium/{id}/", StringComparison.Ordinal)).ToArray();
        Assert.Contains(pending, a => a.HandlerId.EndsWith("/timeout", StringComparison.Ordinal));
        Assert.Contains(pending, a => a.HandlerId.EndsWith("/return-end", StringComparison.Ordinal));
        var cash = s.Construction.Accounts.Cash;
        var plan = FixedCityConstruction.PreviewRemoval(Capture(s), Lot, id, Built(s).Revision);
        var after = FixedCityConstruction.Commit(s, plan);
        // StadiumStructure.remove -> PThreeDimStructure.remove: 500000*10*6 under
        // Subsidiaries (ECON-F006); every stadium callback goes with it (ECON-D029).
        var removal = after.Construction.Accounts.Transactions[^1];
        Assert.Equal(("cityConstructionRemoval", AccountGenre.Subsidiaries, 30_000_000L), (removal.Operation, removal.Genre, removal.Expenditure));
        Assert.Equal(cash - 30_000_000, after.Construction.Accounts.Cash);
        Assert.Empty(after.World.Economy!.State.Stadiums);
        Assert.DoesNotContain(after.Clock.Capture().Pending, a => a.HandlerId.StartsWith("economy/stadium/", StringComparison.Ordinal));
        Assert.Empty(after.World.Stations!.Listeners);
        Assert.Empty(after.World.City!.State.Producers);
        Assert.Equal(0, StationCatchment.Demand(after.World.Stations, StationAt(after, Near), after.Clock.Time));
        Assert.DoesNotContain(after.World.Spatial.Entities, e => e.Id == id);
        Assert.Equal(SaveCodec.Write(after), SaveCodec.Write(Reopen(after)));
        // A site is cancelled with its cells and no booking, before any stadium exists.
        var site = Place(Empty(Near));
        var siteId = Built(site).Id;
        var cancelled = FixedCityConstruction.Commit(site, FixedCityConstruction.PreviewRemoval(Capture(site), Lot, siteId, Built(site).Revision));
        Assert.Equal(site.Construction.Accounts.Cash, cancelled.Construction.Accounts.Cash);
        Assert.DoesNotContain(cancelled.Clock.Capture().Pending, a => CityHandlers.IsConstruction(a.HandlerId));
        Assert.Null(cancelled.World.Economy);
    }

    [Fact]
    public void A_completed_stadium_is_protected_from_other_placements_and_its_state_is_inseparable()
    {
        var s = Finish(Place(Empty(Near)));
        var id = Built(s).Id;
        Assert.Throws<ArgumentException>(() => FixedCityConstruction.Preview(Capture(s), new(28, 28, 2), House.Reference, CityConstructionCaller.LegacyPlayer));
        Assert.Throws<ArgumentException>(() => FixedCityConstruction.Preview(Capture(s), new(28, 28, 2), House.Reference));
        // isOwned: land purchase leaves it alone (LandPropertyController).
        var land = LandTrading.Preview(Capture(s), new(28, 28, 2), new(28, 28, 2), "buy");
        Assert.Equal(("owned", 0L), (land.Cells.Single().Status, land.Amount));
        Assert.Empty(land.Reclaimed);
        // A stadium without its state, or with a stale listener population, is invalid.
        var w = s.World;
        Assert.Throws<ArgumentException>(() => w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes,
            economy: new EconomyGraph(w.Economy!.State with { Stadiums = [] })));
        Assert.Throws<ArgumentException>(() => w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes,
            stations: new StationGraph(w.Stations!.Profile, w.Stations.Buildings, w.Stations.Platforms, w.Stations.Passages, w.Stations.NextStationName,
                w.Stations.NextPlatformName, w.Stations.Listeners.Select(l => l with { Provider = CityGraph.StadiumProvider(11, 10) }), w.Stations.ListenerMemberships)));
        // city-stadium is always special and only a stadium may carry it.
        Assert.Throws<ArgumentException>(() => (CityGraph.StadiumProvider(10, 10) with { Special = false }).Validate());
        Assert.Throws<ArgumentException>(() => new StationProvider(new("StadiumPopulation", Base: 10, Entering: 10), 0, Special: true, Input: "city-fixed").Validate());
    }

    [Fact]
    public async Task The_shared_city_command_places_and_removes_a_stadium_with_roles_quotes_and_the_source_bookings()
    {
        static async Task<WireMessage> Send(SessionHost h, CommandPayload p, ParticipantContext? who = null)
        { var t = h.Enqueue(who ?? new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, p)); h.Pump(0); return await t; }
        static FixedCityQuery Query(SessionHost h, string action, long owner = 0, long revision = 0, int height = 0)
        {
            var s = h.Snapshot();
            return new(s.WorldEpoch, s.Mixed!.GeometryRevision, s.Tick, s.ContentVersion, action, new(Lot.X, Lot.Y, Lot.Z),
                action == "place" ? new(Stadium.Reference.PackId, Stadium.Reference.ContributionId, Stadium.Reference.RecipeId) : null, owner, revision, height);
        }
        using (var h = new SessionHost(CityHeat.Enable(Empty(Near)), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve))
        {
            var q = Query(h, "place");
            var p = h.PreviewFixedCity(q);
            Assert.True(p.Legal, p.Reason); Assert.Equal(0, p.Cost); Assert.Equal(120, p.Positions.Length);
            Assert.False(h.PreviewFixedCity(Query(h, "place", height: 2)).Legal);
            var observer = new ParticipantContext("viewer", ParticipantRole.Observer); h.RegisterParticipant(observer);
            Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await Send(h, new EditFixedCityCommand(q, 0), observer)).Code);
            Assert.IsType<AcceptedMessage>(await Send(h, new EditFixedCityCommand(q, 0)));
            var site = h.Snapshot().Mixed!.City!.Structures.Single();
            Assert.Equal((false, 120), (site.Owned, site.Construction.Length));
        }
        using var host = new SessionHost(CityHeat.Enable(Finish(Place(Empty(Near)))), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var stadium = host.Snapshot().Mixed!.City!.Structures.Single();
        Assert.Empty(stadium.Construction);
        var r = Query(host, "remove", stadium.Id, stadium.Revision);
        var removal = host.PreviewFixedCity(r);
        Assert.True(removal.Legal, removal.Reason); Assert.Equal(30_000_000, removal.Cost);
        Assert.IsType<AcceptedMessage>(await Send(host, new EditFixedCityCommand(r, removal.Cost)));
        Assert.Empty(host.Snapshot().Mixed!.City!.Structures);
        Assert.Empty(host.Snapshot().Mixed!.Economy!.Stadiums);
    }

    // Browser inputs (stadium.spec.ts): the station world the EN Owner builds on,
    // the same world with its stadium site one minute before natural completion,
    // and the production snapshot after that minute. Written with
    // FREETRAIN_STADIUM_OUTPUT; the committed files must equal fresh production.
    [Fact]
    public void Browser_fixtures_are_a_station_world_and_its_real_stadium_site_one_minute_before_completion()
    {
        var empty = Empty(Near);
        var s = Place(empty); byte[]? last = null;
        for (var i = 0; i < 20000 && !Built(s).Construction.IsEmpty; i++) { last = SaveCodec.Write(s); s.AdvanceOneMinute(); }
        Assert.Empty(Built(s).Construction); Assert.NotNull(last);
        var reopened = SaveCodec.ReadWorld(last, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        reopened.AdvanceOneMinute(); Assert.Equal(SaveCodec.Write(s), SaveCodec.Write(reopened));
        var options = WireJson.CreateOptions();
        var files = new Dictionary<string, byte[]> {
            [""] = SaveCodec.Write(empty), [".site.json"] = last,
            [".snapshot.json"] = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize<WireMessage>(MixedWire.Snapshot(s, 1), options)) };
        if (Environment.GetEnvironmentVariable("FREETRAIN_STADIUM_OUTPUT") is { } path)
            foreach (var (suffix, bytes) in files) File.WriteAllBytes(path + suffix, bytes);
        foreach (var (suffix, bytes) in files)
            Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Stadium/stadium-v16.json" + suffix)), bytes);
    }
}
