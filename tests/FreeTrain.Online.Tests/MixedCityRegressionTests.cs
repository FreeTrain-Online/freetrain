using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;
using M = FreeTrain.Online.Tests.MixedCityScenarioTests;

namespace FreeTrain.Online.Tests;

// P7-30: cross-tool, multiplayer and rollback regression on the P7-29
// commands-built mixed city. Every scene is a real minute of that seeded
// trace: 14,639 (one minute before the development build), 14,640 (the
// automated site) and the run to its completion at 16,532.
public class MixedCityRegressionTests(ITestOutputHelper output)
{
    static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    static readonly ParticipantContext Owner = new("owner"),
        First = new("operator-1", ParticipantRole.Operator, "operator-1-connection"),
        Second = new("operator-2", ParticipantRole.Operator, "operator-2-connection"),
        Viewer = new("viewer", ParticipantRole.Observer, "viewer-connection");
    static PositionRead P(int x, int y, int z = 2) => new(x, y, z);
    static DefinitionRead Read(DefinitionReference d) => new(d.PackId, d.ContributionId, d.RecipeId);
    static Location At => M.DevelopedAt;
    static CitySettingsValuesRead Wire(CitySettingsCandidate c) => new(c.LandPriceScale, c.MaximumPricePower, c.StrengthDiffusion,
        c.ReplacementFactor, c.PopulationScale, c.PopulationPower, c.Alpha, c.UpdateFrequencyHours, c.LandValuePower, c.Diffusion, c.BareConductivity,
        CityRoads: c.CityRoads ? true : null, BalancedGrowth: c.BalancedGrowth ? true : null);
    static CitySettingsCandidate Settings(byte[] bytes) => CitySettingsCandidate.From(M.Open(bytes).World.City!.State.Settings);
    static string Json(object value) => JsonSerializer.Serialize(value, WireJson.CreateOptions());
    static string Rejected(WireMessage m) => Assert.IsType<RejectedMessage>(m).Code;

    static async Task<(byte[] Before, byte[] Site, byte[] Completed)> Scenes()
    {
        var trace = await M.Traced.Value;
        var s = M.Open(trace.Milestones.Single(m => m.Name == "rotation").Save);
        while (s.Clock.Time.AbsoluteMinute < M.SiteMinute - 1) s.AdvanceOneMinute();
        return (SaveCodec.Write(s), trace.Milestones.Single(m => m.Name == "site").Save,
            trace.Milestones.Single(m => m.Name == "completed").Save);
    }

    // Every footprint tool, quoted at 14,639 against the place the computer is
    // about to build. Each value is the command that would commit the quote.
    static Dictionary<string, CommandPayload> FootprintQuotes(SessionHost h)
    {
        var s = h.Snapshot(); var (e, g, m, c) = (s.WorldEpoch, s.Mixed!.GeometryRevision, s.Tick, s.ContentVersion);
        var corner = new CornerTerrainQuery(e, g, P(At.X, At.Y), "raise", ExpectedMinute: m);
        var road = new RailwayQuery(e, g, c, P(36, At.Y), P(41, At.Y), "lay", "source", Infrastructure: "road",
            ExpectedMinute: m, RoadDefinition: Read(RailwayProfiles.Bundled.City!.Roads[0].Reference));
        var land = new LandQuery(e, g, m, c, "buy", P(At.X, At.Y), P(At.X + 1, At.Y));
        var building = new FixedCityQuery(e, g, m, c, "place", P(At.X, At.Y), Read(M.Developed), 0, 0);
        var stationDefinition = RailwayProfiles.Bundled.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference;
        var station = new StationBuildingQuery(e, g, m, c, "place", P(At.X, At.Y), Read(stationDefinition), 0, 0);
        var quotes = new Dictionary<string, CommandPayload>
        {
            ["terrain"] = new EditCornerCommand(corner),
            ["road"] = new EditRailwayCommand(road),
            ["land"] = new TradeLandCommand(land, h.PreviewLand(land).Amount),
            ["building"] = new EditFixedCityCommand(building, h.PreviewFixedCity(building).Cost),
            ["station"] = new EditStationBuildingCommand(station, h.PreviewStationBuilding(station).Cost),
        };
        Assert.True(h.PreviewCorner(corner).Legal); Assert.True(h.PreviewRailway(road).Legal);
        Assert.True(h.PreviewLand(land).Legal); Assert.True(h.PreviewFixedCity(building).Legal);
        Assert.True(h.PreviewStationBuilding(station).Legal);
        return quotes;
    }
    static (bool Legal, string? Reason) Fresh(SessionHost h, string tool, CommandPayload old)
    {
        var s = h.Snapshot(); var (e, g, m) = (s.WorldEpoch, s.Mixed!.GeometryRevision, s.Tick);
        return old switch
        {
            EditCornerCommand x => h.PreviewCorner(x.Query with { ExpectedWorldEpoch = e, ExpectedGeometryRevision = g, ExpectedMinute = m }) is var p ? (p.Legal, p.Reason) : default,
            EditRailwayCommand x => h.PreviewRailway(x.Query with { ExpectedWorldEpoch = e, ExpectedGeometryRevision = g, ExpectedMinute = m }) is var p ? (p.Legal, p.Reason) : default,
            TradeLandCommand x => h.PreviewLand(x.Query with { ExpectedWorldEpoch = e, ExpectedGeometryRevision = g, ExpectedMinute = m }) is var p ? (p.Legal, p.Reason) : default,
            EditFixedCityCommand x => h.PreviewFixedCity(x.Query with { ExpectedWorldEpoch = e, ExpectedGeometryRevision = g, ExpectedMinute = m }) is var p ? (p.Legal, p.Reason) : default,
            EditStationBuildingCommand x => h.PreviewStationBuilding(x.Query with { ExpectedWorldEpoch = e, ExpectedGeometryRevision = g, ExpectedMinute = m }) is var p ? (p.Legal, p.Reason) : default,
            _ => throw new ArgumentException(tool),
        };
    }

    [Fact]
    public async Task Shared_growth_fences_every_footprint_quote_while_unrelated_quotes_and_settings_drafts_survive()
    {
        var (before, site, _) = await Scenes();
        using var h = M.Host(before);
        h.RegisterParticipant(First);
        var quotes = FootprintQuotes(h);
        // A disjoint parcel beside the coming site, and the settings draft the
        // Owner opened at 14,639.
        var s = h.Snapshot();
        var besideQuery = new LandQuery(s.WorldEpoch, s.Mixed!.GeometryRevision, s.Tick, s.ContentVersion, "buy", P(37, 17), P(38, 18));
        var beside = new TradeLandCommand(besideQuery, h.PreviewLand(besideQuery).Amount);
        Assert.True(beside.ExpectedAmount > 0);
        var draft = new ConfigureCitySettingsCommand(Wire(Settings(before)), Wire(Settings(before) with { ReplacementFactor = 3 }));
        Assert.Equal(before, await M.Save(h)); // quotes are read-only

        // A peer Operator steps; the hourly development step starts the site.
        Assert.IsType<AcceptedMessage>(await M.Send(h, new StepCommand(), First));
        var grown = await M.Save(h);
        Assert.Equal(site, grown);
        foreach (var (tool, command) in quotes)
        {
            Assert.Equal("staleRevision", Rejected(await M.Send(h, command)));
            Assert.Equal(grown, await M.Save(h));
        }
        // Renewed quotes see the site and reject with each tool's own predicate.
        var fresh = quotes.ToDictionary(q => q.Key, q => Fresh(h, q.Key, q.Value));
        Assert.Equal(new Dictionary<string, (bool, string?)>
        {
            ["terrain"] = (false, "occupied"), ["road"] = (false, "obstacle"), ["land"] = (false, "noEligibleCells"),
            ["building"] = (false, "invalidPlacement"), ["station"] = (false, "obstacle"),
        }, fresh);
        Assert.Equal(grown, await M.Save(h));

        // The settings draft compares values only: unrelated growth keeps it valid.
        var queue = h.Snapshot().Mixed!.Queue; var plans = M.Open(grown).World.City!.State.Plans;
        var random = JsonSerializer.Serialize(M.Open(grown).Random.Capture());
        Assert.IsType<AcceptedMessage>(await M.Send(h, draft));
        var applied = M.Open(await M.Save(h));
        Assert.Equal(3, applied.World.City!.State.Settings.ReplacementFactor);
        Assert.Equal(Json(queue!), Json(h.Snapshot().Mixed!.Queue!));
        Assert.Equal(JsonSerializer.Serialize(plans), JsonSerializer.Serialize(applied.World.City.State.Plans));
        Assert.Equal(random, JsonSerializer.Serialize(applied.Random.Capture()));
        // The same draft is now based on replaced values.
        var settled = await M.Save(h);
        Assert.Equal("staleRevision", Rejected(await M.Send(h, draft with { Settings = Wire(Settings(before) with { Alpha = 0.25 }) })));
        Assert.Equal(settled, await M.Save(h));
        // The parcel quote covers cells the growth did not touch: it stays
        // valid across the minute and the site, and buys exactly once.
        Assert.IsType<AcceptedMessage>(await M.Send(h, beside));
        var once = await M.Save(h);
        Assert.Equal("staleRevision", Rejected(await M.Send(h, beside)));
        Assert.Equal(once, await M.Save(h));
        var bought = M.Open(once);
        Assert.Equal(4, bought.World.City!.State.Properties.Length - applied.World.City.State.Properties.Length);
        Assert.Equal(applied.Construction.Accounts.Cash - beside.ExpectedAmount, bought.Construction.Accounts.Cash);
        // The site's own callbacks and order are untouched by the unrelated edits.
        Assert.Equal(JsonSerializer.Serialize(M.Open(site).World.City!.State.Structures.Single(x => x.Caller == CityConstructionCaller.Automated).Construction),
            JsonSerializer.Serialize(bought.World.City.State.Structures.Single(x => x.Caller == CityConstructionCaller.Automated).Construction));
    }

    [Fact]
    public async Task Roles_receipts_same_target_races_and_rebuilt_ids_apply_city_commands_once()
    {
        var (_, site, _) = await Scenes();
        using var h = M.Host(site);
        var network = new NetworkSession(new(), hostFactory: (_, _) => h);
        var owner = network.Connect(Now, Owner)!; var one = network.Connect(Now, First)!;
        var two = network.Connect(Now, Second)!; var viewer = network.Connect(Now, Viewer)!;
        async Task<WireMessage> Submit(NetworkSession.Peer peer, string id, CommandPayload payload, long? epoch = null)
        { var t = network.Submit(peer, new(id, epoch ?? h.WorldEpoch, payload), Now); network.Tick(Now); return await t; }
        var before = h.Snapshot(); var automated = before.Mixed!.City!.Structures.Single(x => x.Caller == "automated");
        var cancel = new CancelCityConstructionCommand(new(before.WorldEpoch, before.Revision, before.Tick, before.ContentVersion,
            automated.Id, automated.Revision));
        Assert.True(h.PreviewCity(cancel.Query).CanCancel);
        var place = new FixedCityQuery(before.WorldEpoch, before.Mixed.GeometryRevision, before.Tick, before.ContentVersion, "place",
            P(At.X, At.Y), Read(M.Developed), 0, 0);
        var settings = new ConfigureCitySettingsCommand(Wire(Settings(site)), Wire(Settings(site) with { Alpha = 0.25 }));

        // Observers cannot write by any path; Operators cannot change settings.
        foreach (var (id, payload) in new (string, CommandPayload)[] { ("viewer-cancel", cancel), ("viewer-step", new StepCommand()),
                     ("viewer-place", new EditFixedCityCommand(place, 2_000_000)), ("viewer-settings", settings) })
            Assert.Equal("notAuthorized", Rejected(await Submit(viewer, id, payload)));
        Assert.Equal("notAuthorized", Rejected(await Submit(one, "operator-settings", settings)));
        Assert.Equal(site, await M.Save(h));

        // Two Operators cancel the same site in one boundary: FIFO applies the
        // first; the second names a replaced revision and changes nothing.
        var first = network.Submit(one, new("cancel-1", h.WorldEpoch, cancel), Now);
        var second = network.Submit(two, new("cancel-2", h.WorldEpoch, cancel), Now);
        network.Tick(Now);
        Assert.IsType<AcceptedMessage>(await first);
        Assert.Equal("staleRevision", Rejected(await second));
        var cancelled = await M.Save(h); var after = h.Snapshot();
        var delta = StateDifference.Between(before, after);
        Assert.Contains(automated.Id, delta.Removed.EntityIds!);
        Assert.DoesNotContain(after.Mixed!.City!.Structures, x => x.Id == automated.Id);
        Assert.DoesNotContain(after.Mixed.Queue!.Pending, t => t.HandlerId.StartsWith($"city/construction/{automated.Id}/", StringComparison.Ordinal));
        Assert.Equal(before.Cash, after.Cash);
        Assert.Equal(Json(h.Snapshot()), Json(h.Snapshot()));
        var plans = M.Open(cancelled).World.City!.State.Plans;
        Assert.Equal(JsonSerializer.Serialize(M.Open(site).World.City!.State.Plans), JsonSerializer.Serialize(plans));

        // A lost acknowledgement: reconnect and retry the identical receipt.
        network.Disconnect(one, Now); one = network.Connect(Now, First)!;
        Assert.Equal(await first, await Submit(one, "cancel-1", cancel));
        Assert.Equal("requestConflict", Rejected(await Submit(one, "cancel-1", new StepCommand())));
        Assert.Equal(cancelled, await M.Save(h));

        // Rebuild on the same cells: a new identity, charged once. The old ID
        // under a new request is rejected; it never reaches the new site.
        var fresh = h.Snapshot();
        var rebuild = place with { ExpectedGeometryRevision = fresh.Mixed!.GeometryRevision };
        var quote = h.PreviewFixedCity(rebuild); Assert.True(quote.Legal, quote.Reason);
        Assert.IsType<AcceptedMessage>(await Submit(two, "rebuild", new EditFixedCityCommand(rebuild, quote.Cost)));
        var rebuilt = h.Snapshot().Mixed!.City!.Structures.Single(x => x.Location == P(At.X, At.Y));
        Assert.NotEqual(automated.Id, rebuilt.Id); Assert.Equal("catalogplayer", rebuilt.Caller);
        Assert.Equal(fresh.Cash - quote.Cost, h.Snapshot().Cash);
        var replayed = await M.Save(h);
        Assert.Equal("staleRevision", Rejected(await Submit(one, "cancel-old-id", cancel)));
        Assert.Equal("staleRevision", Rejected(await Submit(two, "rebuild-again", new EditFixedCityCommand(rebuild, quote.Cost))));
        Assert.Equal(replayed, await M.Save(h));

        // World replacement fences every earlier receipt and query.
        var load = h.LoadSave(site); h.Pump(0, Now); await load;
        var epoch = h.WorldEpoch; Assert.Equal(before.WorldEpoch + 1, epoch);
        Assert.Equal("staleEpoch", Rejected(await Submit(one, "cancel-1", cancel, before.WorldEpoch)));
        // The old query names the replaced epoch even under the current envelope.
        Assert.Equal("staleEpoch", Rejected(await Submit(one, "cancel-after-load", cancel)));
        Assert.Equal(site, await M.Save(h));
        // Sixty minutes from the replaced world equal an untouched reopen.
        using var copy = M.Host(site);
        for (var i = 0; i < 60; i++)
        {
            Assert.IsType<AcceptedMessage>(await Submit(owner, $"step-{i}", new StepCommand()));
            Assert.IsType<AcceptedMessage>(await M.Send(copy, new StepCommand()));
        }
        Assert.Equal(await M.Save(copy), await M.Save(h));
    }

    // ---- Injected late failures ------------------------------------------------

    static MixedSessionState With(MixedSessionState s, TrainCallback? train = null, StationCallback? station = null,
        CityScheduledCallback? city = null, Func<MixedWorld, CityStructure, long>? land = null) =>
        new(s.Construction, s.Provenance, s.ConstructionMode, s.Clock.Capture(), s.Paused, s.Random.Capture(), s.Revision,
            train, station, city, land, s.EconomyDispatcher, s.DefaultBell, s.Weather);
    static byte[] Edit(byte[] bytes, Action<JsonNode> edit)
    { var node = JsonNode.Parse(bytes)!; edit(node); return Encoding.UTF8.GetBytes(node.ToJsonString()); }
    static string WithoutRevision(byte[] save) { var n = JsonNode.Parse(save)!.AsObject(); n.Remove("revision"); return n.ToJsonString(); }
    static bool Automated(MixedWorld w, bool site) =>
        w.City!.State.Structures.Any(x => x.Caller == CityConstructionCaller.Automated && x.Construction.IsEmpty != site);

    // At the minute before the first unload revenue, replace the journal with an
    // opening balance chosen so that, after that minute's earlier charges, the
    // revenue exceeds Int64 by one unit.
    static MixedSessionState Overfunded(MixedSessionState s)
    {
        var probe = s.Freeze();
        for (var i = 0; i < 1500; i++)
        {
            var at = probe.Freeze(); var last = probe.Construction.Accounts.Transactions[^1].Sequence; long spent = 0;
            probe.AdvanceOneMinute();
            foreach (var t in probe.Construction.Accounts.Transactions.Where(t => t.Sequence > last))
            {
                if (t.Revenue > 0)
                {
                    var accounts = new ConstructionAccounts(checked(long.MaxValue - t.Revenue + 1 + spent), at.Construction.Accounts.Settings);
                    return new(new(at.World, accounts), at.Provenance, at.ConstructionMode, at.Clock.Capture(), at.Paused, at.Random.Capture(), at.Revision,
                        at.TrainDispatcher, at.StationDispatcher, at.CityDispatcher, at.CityLandValue, at.EconomyDispatcher, at.DefaultBell, at.Weather);
                }
                spent = checked(spent + t.Expenditure);
            }
        }
        throw new InvalidOperationException("No unload revenue.");
    }
    sealed record Fault(bool Site, bool Transparent, Func<MixedSessionState, MixedSessionState> Inject, Type Error,
        Func<MixedSessionState, MixedSessionState, bool> Expected);
    static Fault For(string kind) => kind switch
    {
        // A real call deposits land value and books unload revenue; a later
        // effect of the same callback is invalid.
        "city-effect" => new(false, true, s => With(s, train: (state, id) =>
            {
                var r = FleetMovement.Tick(state, id);
                if (!r.PassengerEffects.Any(e => e is StationPassengerEffect.LandValue { Amount: > 0 })) return r;
                var land = r.PassengerEffects.OfType<StationPassengerEffect.LandValue>().First();
                return r with { PassengerEffects = r.PassengerEffects.Add(land with { Amount = float.NaN }) };
            }), typeof(ArgumentException),
            (_, after) => after.PassengerEffects.Any(e => e is StationPassengerEffect.LandValue { Amount: > 0 })),
        // Cash exactly one unit short: the first real unload revenue overflows.
        "booking" => new(false, false, s => Overfunded(s), typeof(MoneyLimitException),
            (before, after) => after.Construction.Accounts.Transactions.Any(t => t.Revenue > 0 && t.Sequence > before.Construction.Accounts.Transactions[^1].Sequence)),
        // The development handler draws, fits and builds; a later failure in
        // the same callback discards the site and every draw.
        "development" => new(false, true, s => With(s, city: (state, clock, random, handler) =>
            {
                if (handler != CityHandlers.Development) return null!; // production dispatch
                var r = CityDevelopmentSearch.Tick(state, clock, random);
                return Automated(r.World, true) ? throw new OverflowException("Injected after the development build.") : r;
            }), typeof(OverflowException), (before, after) => !Automated(before.World, true) && Automated(after.World, true)),
        // The completed owner's listener is attached before its valuation fails.
        "completion" => new(true, true, s => With(s, land: (w, owner) => owner.Caller == CityConstructionCaller.Automated
            ? throw new OverflowException("Injected completion valuation.") : CityHeat.TotalLandValue(w, owner)),
            typeof(OverflowException), (before, after) => !Automated(before.World, false) && Automated(after.World, false)),
        // No identity is left for the completed owner.
        "allocator" => new(true, false, s => M.Open(Edit(SaveCodec.Write(s), n =>
            {
                n["mixed"]!["nextEntityId"] = long.MaxValue.ToString(); n["spatial"]!["nextEntityId"] = long.MaxValue.ToString();
            })), typeof(OverflowException), (before, after) => !Automated(before.World, false) && Automated(after.World, false)),
        // No scheduler order is left for the next registration.
        "queue" => new(false, false, s => new(s.Construction, s.Provenance, s.ConstructionMode, s.Clock.Capture() with { NextOrder = long.MaxValue },
                s.Paused, s.Random.Capture(), s.Revision, s.TrainDispatcher, s.StationDispatcher, s.CityDispatcher, s.CityLandValue, s.EconomyDispatcher, s.DefaultBell, s.Weather), typeof(OverflowException),
            (before, after) => after.Clock.NextOrder > before.Clock.NextOrder),
        // A station timer computes its statistics and then fails.
        "station" => new(false, true, s => With(s, station: (state, handler) =>
            {
                StationStatistics.Tick(state, handler); throw new OverflowException("Injected after station statistics.");
            }), typeof(OverflowException), (before, _) => StationLifecycle.Timers(before.World.Stations)
                .Any(t => t.DueMinute == before.Clock.Time.AbsoluteMinute + 1)),
        _ => throw new ArgumentException(kind),
    };
    public static IEnumerable<object[]> Faults() =>
        new[] { "city-effect", "booking", "development", "completion", "allocator", "queue", "station" }.Select(k => new object[] { k });

    [Theory, MemberData(nameof(Faults))]
    public async Task Late_failures_roll_back_the_whole_city_minute_at_the_first_affected_minute(string kind)
    {
        var (before, site, _) = await Scenes();
        var fault = For(kind); var start = fault.Site ? site : before;
        var transparent = fault.Transparent;
        var clean = M.Open(start);
        // A second site starts before the first one completes. Inject completion
        // and allocator faults after that earlier construction has been admitted.
        if (fault.Site)
            while (clean.Clock.Time.AbsoluteMinute < M.CompletedMinute - 1) clean.AdvanceOneMinute();
        var faulty = fault.Inject(M.Open(SaveCodec.Write(clean)));
        while (clean.Clock.Time.AbsoluteMinute < faulty.Clock.Time.AbsoluteMinute) clean.AdvanceOneMinute();
        for (var i = 0; i < 1500; i++)
        {
            var previous = clean.Freeze(); var saved = SaveCodec.Write(faulty); var world = faulty.World;
            // Injection is transparent until the affected minute.
            if (transparent) Assert.Equal(SaveCodec.Write(clean), saved);
            Exception? error = null;
            try { faulty.AdvanceOneMinute(); } catch (Exception e) { error = e; }
            clean.AdvanceOneMinute();
            Assert.Equal(fault.Expected(previous, clean), error != null);
            if (error == null) continue;
            output.WriteLine($"{kind} failed minute {clean.Clock.Time.AbsoluteMinute}: {error.GetType().Name} {error.Message}");
            // The complete pre-minute state remains: world, accounts, random,
            // queue, revision and the previous minute's transient effects.
            Assert.IsType(fault.Error, error);
            Assert.Same(world, faulty.World); Assert.Equal(saved, SaveCodec.Write(faulty));
            Assert.Equal(previous.Clock.Time.AbsoluteMinute, faulty.Clock.Time.AbsoluteMinute);
            // Failure is repeatable, never half-applied.
            Assert.Throws(fault.Error, faulty.AdvanceOneMinute); Assert.Equal(saved, SaveCodec.Write(faulty));
            // Without the fault, the same saved minute continues as the clean run.
            if (transparent) { var resumed = M.Open(saved); resumed.AdvanceOneMinute(); Assert.Equal(SaveCodec.Write(clean), SaveCodec.Write(resumed)); }
            await Hosted(kind, fault, saved);
            return;
        }
        Assert.Fail($"{kind} never reached its affected minute");
    }

    // Through the host, the failed minute rejects Step with its reason, halts
    // Run without advancing, and leaves commands, saves and receipts usable.
    static async Task Hosted(string kind, Fault fault, byte[] saved)
    {
        // Callback faults are trusted host code; data faults travel in the save.
        var state = fault.Transparent ? fault.Inject(M.Open(saved)) : M.Open(saved);
        using var h = new SessionHost(state, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var snapshot = h.Snapshot();
        // Money leaving Int64 has its own reason (ECON-D033); other faults are generic.
        var reason = kind == "booking" ? HaltReasons.MoneyLimit : HaltReasons.MinuteRejected;
        var step = Assert.IsType<RejectedMessage>(await M.Send(h, new StepCommand()));
        Assert.Equal(("operationUnavailable", reason), (step.Code, step.Arguments!["reason"]));
        Assert.Equal(saved, await M.Save(h)); Assert.Equal(snapshot.Revision, h.Snapshot().Revision);
        Assert.IsType<AcceptedMessage>(await M.Send(h, new RunCommand()));
        h.Pump(1);
        var halted = h.Snapshot();
        Assert.True(halted.Paused); Assert.Equal(snapshot.Tick, halted.Tick); Assert.Equal(reason, halted.HaltReason);
        // Run and the halt each publish a session revision; nothing else changes.
        Assert.Equal(WithoutRevision(saved), WithoutRevision(await M.Save(h)));
        if (kind is "completion" or "allocator")
        {
            // Cancelling the failing site is still available and lets time continue.
            var s = h.Snapshot();
            var site = s.Mixed!.City!.Structures.Single(x => x.Caller == "automated" && x.Location == P(At.X, At.Y));
            Assert.IsType<AcceptedMessage>(await M.Send(h, new CancelCityConstructionCommand(
                new(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, site.Id, site.Revision))));
            Assert.IsType<AcceptedMessage>(await M.Send(h, new StepCommand()));
            Assert.Equal(snapshot.Tick + 1, h.Snapshot().Tick);
        }
    }
}
