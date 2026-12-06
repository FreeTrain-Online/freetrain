using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-22: every P4-P7 production booking and the P5 resale, driven through
// SessionHost commands, books under the genre of its pinned ExAV call site and
// reads back in every sales-report period. The expected genre per operation comes
// from doc/parity/registered-contributions.json, whose call sites
// scripts/reconcile-registered-contributions.py --source-root re-derives from the
// archive; the production genre is never the oracle. The city family is the
// browser's bookings world (FREETRAIN_REGISTERED_BOOKINGS_OUTPUT rewrites it).
public class RegisteredBookingTests
{
    static readonly RailwayProfile Rail = RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static DefinitionRead Read(DefinitionReference d) => new(d.PackId, d.ContributionId, d.RecipeId);
    static PositionRead P(int x, int y, int z = 2) => new(x, y, z);
    static PositionRead P(Location l) => new(l.X, l.Y, l.Z);

    static JsonObject Record() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Economy/registered-contributions.json")))!.AsObject();
    static readonly Lazy<(Regex Pattern, string Id, AccountGenre Genre)[]> Rows = new(() =>
        Record()["bookings"]!["rows"]!.AsArray().SelectMany(r => r!["operations"]!.AsArray().Select(o =>
            (new Regex("^" + Regex.Escape(o!.GetValue<string>()).Replace(@"\*", "[0-9]+") + "$"), r["id"]!.GetValue<string>(),
             Enum.Parse<AccountGenre>(r["genre"]!.GetValue<string>())))).ToArray());
    static readonly Lazy<HashSet<string>> Free = new(() =>
        Record()["bookings"]!["noBooking"]!.AsArray().SelectMany(r => r!["operations"]!.AsArray().Select(o => o!.GetValue<string>())).ToHashSet());
    static (string Id, AccountGenre Genre)? Row(string operation) =>
        Rows.Value.Where(r => r.Pattern.IsMatch(operation)).Select(r => ((string, AccountGenre)?)(r.Id, r.Genre)).SingleOrDefault();

    static async Task<WireMessage> Send(SessionHost h, CommandPayload p)
    { var t = h.Enqueue(new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, p)); h.Pump(0); return await t; }
    static async Task Ok(SessionHost h, CommandPayload p, string what)
    { var r = await Send(h, p); Assert.True(r is AcceptedMessage, what + ": " + r); }
    static async Task<byte[]> Save(SessionHost h) { var t = h.CaptureSave(); h.Pump(0); return await t; }
    static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static SessionHost Mixed(MixedSessionState s) => new(s, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    static SessionHost Terrain(TerrainWorld t) => new(new TerrainSessionState(t,
        TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(t.Space.HorizontalSize, t.Space.VerticalSize, t.Space.Levels), t.WaterLevel))),
        "owner", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);
    static SessionHost Flat(int h, int v, int z, int ground) => Terrain(new TerrainWorld(TerrainProfiles.Bundled, "Bookings", new(h, v, z), 0,
        Enumerable.Repeat(new TerrainCell(ground, TerrainSurface.Cut), h * v), new(1, []), []));
    static (long e, long g, long m, string c) Q(SessionHost h)
    { var s = h.Snapshot(); return (s.WorldEpoch, s.Mixed?.GeometryRevision ?? s.Terrain!.GeometryRevision, s.Tick, s.ContentVersion); }
    static async Task Railway(SessionHost h, string infrastructure, PositionRead from, PositionRead to, string action = "lay",
        string stationary = "", int signalDirection = 0)
    {
        var q = Q(h);
        var rq = new RailwayQuery(q.e, q.g, q.c, from, to, action, "source", infrastructure, StationaryType: stationary, SignalDirection: signalDirection);
        var p = h.PreviewRailway(rq); Assert.True(p.Legal, infrastructure + " " + action + ": " + p.Reason);
        await Ok(h, new EditRailwayCommand(rq), infrastructure + " " + action);
    }
    static async Task Land(SessionHost h, string action, Location a, Location b, DefinitionReference? d = null)
    {
        var q = Q(h); var lq = new LandQuery(q.e, q.g, q.m, q.c, action, P(a), P(b), d == null ? null : Read(d));
        var p = h.PreviewLand(lq); Assert.True(p.Legal, action + ": " + p.Reason); await Ok(h, new TradeLandCommand(lq, p.Amount), action);
    }
    static async Task Run(SessionHost h, int minutes)
    {
        await Ok(h, new RunCommand(), "run");
        for (var left = minutes; left > 0; left -= Math.Min(left, SessionHost.MaximumTicksPerPump)) h.Pump(Math.Min(left, SessionHost.MaximumTicksPerPump));
        await Ok(h, new PauseCommand(), "pause");
    }
    static async Task<MixedSessionState> End(SessionHost h) => Open(await Save(h));

    // ---- Families: production worlds driven only by commands -----------------------

    // P4 railway tools, each on the world its own session tests use, built and removed.
    static async Task<List<(string, MixedSessionState)>> RailwayTools()
    {
        var families = new List<(string, MixedSessionState)>();
        using (var h = Terrain(GarageConstructionTests.World().Terrain))
        { await Railway(h, "normal", P(14, 10), P(18, 10)); await Railway(h, "normal", P(14, 10), P(18, 10), "remove"); families.Add(("normal", await End(h))); }
        foreach (var kind in new[] { "bridge", "girder" })
        {
            using var h = Flat(40, 32, 8, 0);
            await Railway(h, kind, P(14, 10), P(18, 10, 7)); await Railway(h, kind, P(14, 10), P(18, 10, 2), "remove");
            families.Add((kind, await End(h)));
        }
        using (var h = Terrain(TunnelConstructionTests.World([TunnelConstructionTests.Start, new(18, 10, 2)]).Terrain))
        { await Railway(h, "tunnel", P(14, 10), P(18, 10)); await Railway(h, "tunnel", P(14, 10), P(18, 10), "remove"); families.Add(("tunnel", await End(h))); }
        using (var h = Terrain(GarageConstructionTests.World().Terrain))
        { await Railway(h, "garage", P(14, 10), P(18, 10)); await Railway(h, "garage", P(14, 10), P(18, 10), "remove"); families.Add(("garage", await End(h))); }
        // Signals, poles and speed limits book nothing in the source.
        using (var h = Terrain(GarageConstructionTests.World().Terrain))
        {
            await Railway(h, "normal", P(14, 10), P(16, 10));
            await Railway(h, "signal", P(15, 10), P(15, 10), signalDirection: 2); await Railway(h, "signal", P(15, 10), P(15, 10), "remove");
            await Railway(h, "pole", P(14, 10), P(14, 10)); await Railway(h, "pole", P(14, 10), P(14, 10), "remove");
            await Railway(h, "speed", P(14, 10), P(16, 10)); await Railway(h, "speed", P(14, 10), P(16, 10), "remove");
            families.Add(("signal-pole-speed", await End(h)));
        }
        using (var h = Mixed(StationaryConstructionTests.Empty()))
        {
            var type = Rail.Bindings.First(b => b.Stationary?.Height == 2).Reference.ContributionId;
            await Railway(h, "stationary", P(14, 10), P(14, 10), stationary: type);
            await Run(h, 1600);
            await Railway(h, "stationary", P(14, 10), P(14, 10), "remove", stationary: type);
            families.Add(("stationary", await End(h)));
        }
        // Slope build and removal; demolishing a rebuilt slope entity is free.
        using (var h = Flat(32, 24, 8, 1))
        {
            async Task Slope(string action)
            {
                var q = Q(h); var sq = new SlopeQuery(q.e, q.g, q.c, P(14, 10, 1), 2, action);
                var p = h.PreviewSlope(sq); Assert.True(p.Legal, p.Reason); await Ok(h, new EditSlopeCommand(sq), "slope " + action);
            }
            await Slope("lay"); await Slope("remove"); await Slope("lay");
            var snap = h.Snapshot();
            var e = snap.Entities!.First(x => x.Footprint.Any(m => new PositionRead(x.Anchor.X + m.Offset.X, x.Anchor.Y + m.Offset.Y, x.Anchor.Z + m.Offset.Z) == P(14, 10, 1)));
            var dq = new RemovalQuery(snap.WorldEpoch, snap.Mixed!.GeometryRevision, snap.ContentVersion, P(14, 10, 1), e.Id, e.Revision);
            var dp = h.PreviewRemoval(dq); Assert.True(dp.Legal, dp.Reason); await Ok(h, new RemoveObjectCommand(dq), "slope demolition");
            families.Add(("slope", await End(h)));
        }
        return families;
    }

    // P6 station and slim platform, a day of operating costs, then both removals.
    static async Task<MixedSessionState> Stations()
    {
        using var h = Flat(64, 64, 16, 2);
        await Railway(h, "normal", P(12, 20), P(50, 20));
        var station = Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference;
        var q = Q(h); var sq = new StationBuildingQuery(q.e, q.g, q.m, q.c, "place", P(20, 21), Read(station), 0, 0);
        var sp = h.PreviewStationBuilding(sq); Assert.True(sp.Legal, sp.Reason); await Ok(h, new EditStationBuildingCommand(sq, sp.Cost), "station");
        q = Q(h); var tq = new ThinPlatformQuery(q.e, q.g, q.m, q.c, "place", P(21, 20), 2, 4, true, 0, 0);
        var tp = h.PreviewThinPlatform(tq); Assert.True(tp.Legal, tp.Reason); await Ok(h, new EditThinPlatformCommand(tq, tp.Cost), "platform");
        await Run(h, 1500);
        var platform = (await End(h)).World.Stations!.Platforms.Single();
        q = Q(h); tq = new ThinPlatformQuery(q.e, q.g, q.m, q.c, "remove", P(platform.Location), 2, 4, true, platform.Id, platform.Revision);
        tp = h.PreviewThinPlatform(tq); Assert.True(tp.Legal, tp.Reason); await Ok(h, new EditThinPlatformCommand(tq, tp.Cost), "platform remove");
        var building = (await End(h)).World.Stations!.Buildings.Single();
        q = Q(h); sq = new StationBuildingQuery(q.e, q.g, q.m, q.c, "remove", P(building.Location), null, building.Id, building.Revision);
        sp = h.PreviewStationBuilding(sq); Assert.True(sp.Legal, sp.Reason); await Ok(h, new EditStationBuildingCommand(sq, sp.Cost), "station remove");
        return await End(h);
    }

    // P7 ground: land trade, fences, static cover and its free removal, rice, vinyl
    // houses, forest and bulldozing, creek.
    static async Task<MixedSessionState> Ground()
    {
        using var h = Mixed(LandTradingTests.Empty());
        DefinitionReference G(string handler) => City.Ground.First(d => d.Handler == handler).Reference;
        var fences = City.Ground.Where(d => d.Handler == "fence").ToArray();
        var hedge = fences.Single(d => d.Reference.ContributionId == "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-4").Reference;
        var remover = fences.Single(d => d.Reference.ContributionId == "{1CEA6341-70DA-4C06-C477-D67403CBD03E}").Reference;
        await Land(h, "buy", new(12, 10, 2), new(13, 11, 2)); await Land(h, "sell", new(12, 10, 2), new(13, 11, 2));
        await Land(h, "fence", new(16, 10, 2), new(17, 11, 2), hedge); await Land(h, "fence", new(16, 10, 2), new(17, 11, 2), remover);
        await Land(h, "cover", new(20, 10, 2), new(21, 11, 2), G("land-0d")); await Land(h, "removeCover", new(20, 10, 2), new(21, 11, 2));
        await Land(h, "cover", new(12, 14, 2), new(13, 15, 2), G("rice"));
        await Land(h, "cover", new(16, 14, 2), new(17, 15, 2), G("vinyl"));
        await Land(h, "cover", new(20, 14, 2), new(21, 15, 2), G("forest")); await Land(h, "bulldoze", new(20, 14, 2), new(21, 15, 2));
        await Land(h, "cover", new(12, 18, 2), new(16, 18, 2), G("creek"));
        return await End(h);
    }

    // The P7-29 commands-built mixed city, then a P5 purchase and resale, three
    // days of service and the removal of each completed catalog structure and of a
    // road stub. This is the browser's bookings world.
    static async Task<byte[]> CityWorld()
    {
        using var h = Mixed(Open(await MixedCityScenarioTests.Constructed.Value));
        var stock = RollingStockCatalog.Bundled.Trains.First(t => t.PermittedLengths.Contains(3)).Binding;
        var s = h.Snapshot();
        var fq = new FleetTradeQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, "buy", new(stock.PackId, stock.Version, stock.CatalogHash, stock.ContributionId), 3, 1, 0);
        await Ok(h, new TradeFleetCommand(fq, h.PreviewFleetTrade(fq).Price), "purchase");
        s = h.Snapshot(); var sold = s.Mixed!.Fleet!.Trains[^1].Id;
        fq = new FleetTradeQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, "sell", null, 0, 0, sold);
        await Ok(h, new TradeFleetCommand(fq, h.PreviewFleetTrade(fq).Price), "resale");
        await Run(h, 3 * 1440);
        foreach (var id in (await End(h)).World.City!.State.Structures.Where(x => x.Construction.IsEmpty && x.Caller == CityConstructionCaller.CatalogPlayer).Select(x => x.Id).ToArray())
        {
            var built = (await End(h)).World.City!.State.Structures.Single(x => x.Id == id);
            var q = Q(h); var cq = new FixedCityQuery(q.e, q.g, q.m, q.c, "remove", P(built.Location), null, built.Id, built.Revision);
            var cp = h.PreviewFixedCity(cq); Assert.True(cp.Legal, cp.Reason); await Ok(h, new EditFixedCityCommand(cq, cp.Cost), "structure remove");
        }
        {
            var q = Q(h); var rq = new RailwayQuery(q.e, q.g, q.c, P(30, 8), P(30, 12), "remove", "source", Infrastructure: "road", ExpectedMinute: q.m);
            var rp = h.PreviewRailway(rq); Assert.True(rp.Legal, rp.Reason); await Ok(h, new EditRailwayCommand(rq), "road remove");
        }
        return await Save(h);
    }

    static readonly Lazy<Task<List<(string Name, MixedSessionState State)>>> Families = new(async () =>
    {
        var all = await RailwayTools();
        all.Add(("stations", await Stations()));
        all.Add(("ground", await Ground()));
        all.Add(("city", Open(await CityWorld())));
        return all;
    });

    // Independent report: calendar sums over the journal (365-day years from
    // Y1-01-01, fiscal years from April 1), with each entry's genre taken from its
    // operation's source row.
    static readonly int[] MonthDays = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
    static (int Year, int Month) Date(long minute)
    {
        var day = (int)(minute / GameTime.Day % 365); var year = (int)(minute / GameTime.Year) + 1; var month = 0;
        while (day >= MonthDays[month]) day -= MonthDays[month++];
        return (year, month + 1);
    }
    static int Fiscal((int Year, int Month) d) => d.Month >= 4 ? d.Year : d.Year - 1;
    static long[] Periods(MixedSessionState s, AccountGenre genre, bool sales)
    {
        var now = s.Clock.Time.AbsoluteMinute; var today = now / GameTime.Day; var d = Date(now);
        var last = d.Month > 1 ? (d.Year, d.Month - 1) : (d.Year - 1, 12);
        var result = new long[6];
        foreach (var t in s.Construction.Accounts.Transactions.Where(t => Row(t.Operation)!.Value.Genre == genre))
        {
            var amount = sales ? t.Revenue : t.Expenditure; var at = Date(t.AbsoluteMinute);
            if (t.AbsoluteMinute / GameTime.Day == today) result[0] += amount;
            if (t.AbsoluteMinute / GameTime.Day == today - 1) result[1] += amount;
            if (at == d) result[2] += amount;
            if (at == last) result[3] += amount;
            if (Fiscal(at) == Fiscal(d)) result[4] += amount;
            if (Fiscal(at) == Fiscal(d) - 1) result[5] += amount;
        }
        return result;
    }
    static long[] Read(AccountPeriodsRead p) => [p.Today, p.Yesterday, p.ThisMonth, p.LastMonth, p.ThisYear, p.LastYear];
    static AccountReportRead Report(MixedSessionState s)
    { using var h = Mixed(s); return h.AccountReport(AccountReportTests.Query(h.Snapshot())); }

    [Fact]
    public async Task Every_P4_P7_booking_and_the_P5_resale_book_their_source_genre_and_read_back_in_every_report_period()
    {
        var families = await Families.Value;
        var seen = new HashSet<string>();
        foreach (var (name, s) in families)
        {
            foreach (var t in s.Construction.Accounts.Transactions)
            {
                var row = Row(t.Operation);
                Assert.True(row != null, $"{name}: {t.Operation} has no source booking row");
                Assert.True(row!.Value.Genre == t.Genre, $"{name}: {t.Operation} booked {t.Genre}, source row {row.Value.Id} says {row.Value.Genre}");
                Assert.DoesNotContain(t.Operation, Free.Value);
                seen.Add(row.Value.Id);
            }
            var report = Report(s);
            Assert.Equal(s.Construction.Accounts.Cash, report.Cash);
            foreach (var genre in Enum.GetValues<AccountGenre>())
            {
                var g = report.Genres[(int)genre];
                Assert.Equal(genre.SourceId(), g.Genre);
                Assert.Equal(Periods(s, genre, true), Read(g.Sales));
                Assert.Equal(Periods(s, genre, false), Read(g.Expenditures));
            }
        }
        // Every row of the record is witnessed by a real booking.
        Assert.Equal(Rows.Value.Select(r => r.Id).Distinct().Order(), seen.Order());
        // The P5 resale is railway sales; fares are railway sales too.
        var city = families.Single(f => f.Name == "city").State.Construction.Accounts.Transactions;
        var sale = Assert.Single(city, t => t.Operation == "trainSale");
        Assert.Equal((AccountGenre.RailService, 0L), (sale.Genre, sale.Expenditure)); Assert.True(sale.Revenue > 0);
        Assert.Contains(city, t => t.Operation == "stationUnload" && t.Revenue > 0 && t.Genre == AccountGenre.RailService);
    }

    [Fact]
    public async Task Commands_that_book_nothing_in_the_source_leave_no_journal_entry()
    {
        var f = (await Families.Value).ToDictionary(x => x.Name, x => x.State.Construction.Accounts.Transactions);
        // Signal, pole and speed-limit lays and removals over one booked track.
        Assert.Equal(["normalRailBuild"], f["signal-pole-speed"].Select(t => t.Operation));
        // The slope was laid twice and removed once; demolishing the second is free.
        Assert.Equal(["slopeBuild", "slopeRemoval", "slopeBuild"], f["slope"].Select(t => t.Operation));
        // Platform removal books nothing; the station's removal is Subsidiaries.
        Assert.DoesNotContain(f["stations"], t => t.Operation == "platformRemoval");
        Assert.Equal(("stationRemoval", AccountGenre.Subsidiaries), (f["stations"][^1].Operation, f["stations"][^1].Genre));
        // Clearing static cover is free; bulldozing the forest is not.
        Assert.DoesNotContain(f["ground"], t => t.Operation == "staticGroundRemoval");
        Assert.Contains(f["ground"], t => t.Operation == "landBulldoze");
    }

    [Fact]
    public async Task The_browser_bookings_world_is_fresh_production_output_and_reports_the_recorded_sums()
    {
        var bytes = await CityWorld();
        if (Environment.GetEnvironmentVariable("FREETRAIN_REGISTERED_BOOKINGS_OUTPUT") is {} path) File.WriteAllBytes(path, bytes);
        Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Economy/registered-bookings-v14.json")), bytes);
        var scenario = Record()["bookings"]!["scenario"]!;
        Assert.Equal(scenario["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        var s = Open(bytes); Assert.Equal(scenario["minute"]!.GetValue<long>(), s.Clock.Time.AbsoluteMinute);
        var report = Report(s);
        string[] periods = ["today", "yesterday", "thisMonth", "lastMonth", "thisYear", "lastYear"];
        foreach (var genre in Enum.GetValues<AccountGenre>())
        {
            var expected = scenario["report"]![genre.ToString()]!;
            var g = report.Genres[(int)genre];
            Assert.Equal(periods.Select(p => long.Parse(expected["sales"]![p]!.GetValue<string>())), Read(g.Sales));
            Assert.Equal(periods.Select(p => long.Parse(expected["expenditures"]![p]!.GetValue<string>())), Read(g.Expenditures));
        }
    }

    [Fact]
    public void The_unreachable_railballast_branch_has_no_bundled_road()
    {
        // AbstractRoadContributionImpl books railway only for the railballast style.
        Assert.NotEmpty(City.Roads);
        Assert.DoesNotContain(City.Roads, r => r.Style == "railballast");
    }
}
