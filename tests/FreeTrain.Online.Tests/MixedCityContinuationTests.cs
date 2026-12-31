using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;
using M = FreeTrain.Online.Tests.MixedCityScenarioTests;

namespace FreeTrain.Online.Tests;

// P7-31: integrated save/reopen, disk checkpoint and recovery continuation on
// the P7-29 commands-built mixed city. Every cut is a real minute of the seeded
// trace; nothing is reconstructed or seeded by hand.
public class MixedCityContinuationTests(ITestOutputHelper output)
{
    const long Start = 480;
    // One minute into February: the trace's holiday, vacation, weekend and
    // weekly rotations, then the first month boundary.
    const long End = 31 * GameTime.Day + 1;

    // ---- Boundary classes ------------------------------------------------------

    static string Kind(string handler) => handler switch
    {
        _ when handler.StartsWith("train/", StringComparison.Ordinal) => "train",
        _ when handler.StartsWith("station/", StringComparison.Ordinal) => "station",
        CityHandlers.Heat => "heat",
        CityHandlers.Development => "development",
        _ when CityHandlers.IsConstruction(handler) => "construction",
        _ => handler,
    };

    // Classes of the minute that `before` executes to reach `after`.
    static long Drawn(MixedSessionState s, string stream) => s.Random.Capture().Streams.Single(x => x.Id == stream).State.Index;
    static IEnumerable<string> Classes(MixedSessionState before, MixedSessionState after)
    {
        var minute = after.Clock.Time.AbsoluteMinute;
        var due = before.Clock.Capture().Pending.Where(p => p.DueMinute == minute).Select(p => p.HandlerId).ToArray();
        var b = before.World.City!.State; var a = after.World.City!.State;
        if (due.Contains(CityHandlers.Heat)) yield return "diffusion";
        if (due.Contains(CityHandlers.Development))
        {
            foreach (var plan in b.Plans.Where(p => p.Budget > 0)) yield return "search-" + plan.Phase;
            if (a.Plans.Length > b.Plans.Length) yield return "plans-created";
        }
        if (due.Any(CityHandlers.IsConstruction)) yield return "construction-callback";
        // A completed site becomes a new owned identity at the same place.
        foreach (var x in a.Structures.Where(x => x.Construction.IsEmpty && !b.Structures.Any(y => y.Id == x.Id)))
            yield return x.Caller == CityConstructionCaller.Automated ? "development-completion" : "catalog-completion";
        if (a.Structures.Any(x => x.Caller == CityConstructionCaller.Automated && !b.Structures.Any(y => y.Id == x.Id)))
            yield return "development-site";
        if (a.Producers.Length > b.Producers.Length) yield return "provider-attach";
        // P8-09 rebase: repricing assigns the current valuation (ECON-D010) and an
        // unowned company draws `subsidiaries` between repricing and reschedule.
        if (due.Any(h => h.StartsWith("city/subsidiary/", StringComparison.Ordinal))) yield return "subsidiary-reprice";
        if (Drawn(after, "subsidiaries") != Drawn(before, "subsidiaries")) yield return "subsidiary-draw"; // ring index: one draw moves it
        if (!(after.World.Economy?.State.Subsidiaries.Listed ?? []).SequenceEqual(before.World.Economy?.State.Subsidiaries.Listed ?? []))
            yield return "subsidiary-listing";
        if (after.PassengerEffects.Any(e => e is StationPassengerEffect.LandValue)) yield return "passenger-land-value";
        if (after.PassengerEffects.Any(e => e is StationPassengerEffect.Transport)) yield return "passenger-transport";
        if (after.Construction.Accounts.Transactions.Length > before.Construction.Accounts.Transactions.Length &&
            after.Construction.Accounts.Transactions.Skip(before.Construction.Accounts.Transactions.Length).Any(t => t.Operation == "stationUnload"))
            yield return "unload-revenue";
        if (due.Any(h => h.StartsWith("station/", StringComparison.Ordinal) && h.EndsWith("/hour", StringComparison.Ordinal))) yield return "station-hour";
        if (due.Any(h => h.StartsWith("station/", StringComparison.Ordinal) && h.EndsWith("/day", StringComparison.Ordinal))) yield return "station-day";
        var t0 = before.Clock.Time; var t1 = after.Clock.Time;
        if (minute % GameTime.Hour == 0) yield return "hour";
        if (minute % GameTime.Day == 0) yield return t1.DayOfWeek == 6 ? "week" : "midnight";
        if (t1.Month != t0.Month) yield return "month";
        if (t1.IsHoliday != t0.IsHoliday) yield return "holiday";
        if (t1.IsVacation != t0.IsVacation) yield return "vacation";
        if (t1.IsWeekend != t0.IsWeekend) yield return "weekend";
        // Equal-time FIFO: train, station and city callbacks due together.
        var kinds = due.Select(Kind).Distinct().ToArray();
        if (kinds.Contains("development") && kinds.Contains("station") && kinds.Contains("train")) yield return "equal-time-development";
        if (kinds.Contains("heat") && kinds.Contains("station") && kinds.Contains("train")) yield return "equal-time-heat";
        if (kinds.Contains("construction") && kinds.Contains("train")) yield return "equal-time-construction";
    }

    // Every class every cut must cover; equal-time-heat needs the heat timer on an
    // hour, which the trace's ten-hour cadence from 08:00 always gives.
    static readonly string[] Required =
    [
        "diffusion", "search-Start", "search-SelectStruct1", "search-SelectStruct2", "search-FitPlace", "search-End",
        "plans-created", "construction-callback", "catalog-completion", "development-site", "development-completion",
        "provider-attach", "passenger-land-value", "passenger-transport", "unload-revenue", "station-hour", "station-day",
        "hour", "midnight", "week", "month", "holiday", "vacation", "weekend",
        "equal-time-development", "equal-time-heat", "equal-time-construction",
        // P8-09 rebase: the half owner's first repricing (minute 23,803) draws
        // `subsidiaries` and lists it; the owned catalog companies draw nothing.
        "subsidiary-reprice", "subsidiary-draw", "subsidiary-listing",
    ];

    // ---- Comparison ------------------------------------------------------------

    static string Hash(IEnumerable<float> values)
    {
        var bytes = values.SelectMany(BitConverter.GetBytes).ToArray();
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
    static string J(object value) => JsonSerializer.Serialize(value);

    // The named parts P7-31 must preserve, compared before the whole canonical
    // save so a failure names what diverged.
    internal static Dictionary<string, string> Parts(MixedSessionState s)
    {
        var city = s.World.City!.State; var g = s.World.Stations!;
        return new()
        {
            ["accounts"] = J(new { s.Construction.Accounts.Cash, s.Construction.Accounts.Transactions }),
            ["ownership"] = J(s.World.Spatial.Entities.Select(e => new { e.Id, e.Revision, e.Owned })),
            ["providers"] = J(g.Listeners.Select(l => new { l.ProviderId, l.Stations })),
            ["memberships"] = J(g.ListenerMemberships),
            ["producers"] = J(city.Producers),
            ["q"] = Hash(city.Heat.Q), ["back"] = Hash(city.Heat.Back), ["rho"] = Hash(city.Heat.Rho),
            ["settings"] = J(city.Settings),
            ["plans"] = J(city.Plans),
            ["landCache"] = J(city.LandCache),
            ["random"] = J(s.Random.Capture()),
            ["allocator"] = s.World.Spatial.NextEntityId.ToString(),
            ["queue"] = J(s.Clock.Capture()),
        };
    }
    internal static void Same(MixedSessionState expected, MixedSessionState actual, string where)
    {
        var e = Parts(expected); var a = Parts(actual);
        foreach (var key in e.Keys) Assert.True(e[key] == a[key], $"{key} diverged {where}");
        Assert.True(SaveCodec.Write(expected).AsSpan().SequenceEqual(SaveCodec.Write(actual)), $"canonical bytes diverged {where}");
    }

    // Exactly one registration for every durable owner, matching its record;
    // reciprocal listener edges in both directions.
    internal static void Invariants(MixedSessionState s)
    {
        var pending = s.Clock.Capture().Pending;
        Assert.Equal(pending.Length, pending.Select(p => p.HandlerId).Distinct().Count());
        Assert.Equal(pending.Length, pending.Select(p => p.Order).Distinct().Count());
        foreach (var train in s.Fleet!.Trains)
            Assert.Single(pending, p => p.HandlerId == MixedSessionState.TrainHandler(train.Id));
        foreach (var b in s.World.Stations!.Buildings)
        {
            Assert.Contains(b.HourTimer!, pending); Assert.Contains(b.DayTimer!, pending);
        }
        var city = s.World.City!.State;
        if (city.HeatCallback is {} heat) Assert.Contains(heat, pending);
        if (city.DevelopmentCallback is {} development) Assert.Contains(development, pending);
        var construction = city.Structures.SelectMany(x => x.Construction).Where(v => v.Callback != null).Select(v => v.Callback!).ToArray();
        Assert.Equal(construction.OrderBy(c => c.Order), pending.Where(p => CityHandlers.IsConstruction(p.HandlerId)).OrderBy(c => c.Order));
        Assert.Equal(pending.Count(p => p.HandlerId.StartsWith("city/", StringComparison.Ordinal)),
            construction.Length + (city.HeatCallback == null ? 0 : 1) + (city.DevelopmentCallback == null ? 0 : 1) +
            city.Structures.Count(x => x.Subsidiary?.Callback != null));
        var g = s.World.Stations;
        foreach (var l in g.Listeners) foreach (var station in l.Stations)
            Assert.Contains(l.ProviderId, g.ListenerMemberships.Single(m => m.StationId == station).Providers);
        foreach (var m in g.ListenerMemberships) foreach (var provider in m.Providers)
            Assert.Contains(m.StationId, g.Listeners.Single(l => l.ProviderId == provider).Stations);
        foreach (var p in city.Producers) Assert.Contains(g.Listeners, l => l.ProviderId == p.OwnerId);
        Assert.Equal(s.Construction.Accounts.Transactions[^1].CashAfter, s.Construction.Accounts.Cash);
    }

    // A checkpoint written by one storage lifetime and read by another.
    internal static async Task<byte[]> Checkpoint(string directory, byte[] bytes, string slot = "checkpoint")
    {
        using (var storage = new SaveStorage(directory)) await storage.Write(slot, bytes);
        using (var storage = new SaveStorage(directory)) return storage.Read(slot);
    }

    // ---- Uninterrupted versus reopened at every boundary class -------------------

    [Fact]
    public async Task Every_city_boundary_class_reopens_from_disk_and_continues_exactly_through_february()
    {
        var watch = Stopwatch.StartNew();
        var trace = await M.Traced.Value;
        var directory = Path.Combine(Path.GetTempPath(), "city-continuation-" + Guid.NewGuid());
        var first = new Dictionary<string, long>(); var counts = new Dictionary<string, int>();
        // Cuts at and after a class's first minute; the cut before it branches
        // from the retained previous minute.
        var scheduled = new SortedDictionary<long, List<string>>();
        void Schedule(long minute, string c) => (scheduled.TryGetValue(minute, out var l) ? l : scheduled[minute] = []).Add(c);
        // The twin is reopened from disk at every cut and, through the automated
        // construction, at every minute. It runs past the last first occurrence
        // before the long tail; the month cuts then branch from the main run.
        var twinEnd = M.CompletedMinute + GameTime.Day;
        long branches = 0, branchMinutes = 0, windowReopens = 0;

        async Task Branch(MixedSessionState at, string classes)
        {
            var live = at.Freeze(); var now = live.Clock.Time.AbsoluteMinute; var bytes = SaveCodec.Write(live);
            var read = await Checkpoint(directory, bytes);
            Assert.Equal(bytes, read);
            var resumed = M.Open(read); Assert.Equal(bytes, SaveCodec.Write(resumed));
            // Past the next hour, so development and station timers fire again.
            var until = (now + 3) / GameTime.Hour * GameTime.Hour + GameTime.Hour + 1;
            while (live.Clock.Time.AbsoluteMinute < until)
            {
                live.AdvanceOneMinute(); resumed.AdvanceOneMinute(); branchMinutes++;
                var m = live.Clock.Time.AbsoluteMinute;
                if (m <= now + 3 || m == until) Same(live, resumed, $"cut {now} ({classes}) minute {m}");
            }
            Invariants(resumed); branches++;
        }

        try
        {
            var s = M.Open(trace.Constructed); var twin = M.Open(trace.Constructed);
            while (s.Clock.Time.AbsoluteMinute < End)
            {
                var now = s.Clock.Time.AbsoluteMinute;
                var window = now >= M.SiteMinute - 1 && now <= M.CompletedMinute + 1;
                scheduled.Remove(now, out var classes);
                if (now <= twinEnd && classes != null)
                {
                    // The chain reopened at every earlier cut equals the uninterrupted run.
                    Same(s, twin, $"twin at {now}");
                    twin = M.Open(await Checkpoint(directory, SaveCodec.Write(twin)));
                }
                else if (window)
                {
                    // Every construction minute: canonical bytes, reopened in memory.
                    var bytes = SaveCodec.Write(twin);
                    Assert.True(bytes.AsSpan().SequenceEqual(SaveCodec.Write(s)), $"twin at {now}");
                    twin = M.Open(bytes); windowReopens++;
                }
                if (classes != null) await Branch(s, string.Join(",", classes));
                var before = s.Freeze();
                s.AdvanceOneMinute();
                if (now < twinEnd) twin.AdvanceOneMinute();
                var minute = s.Clock.Time.AbsoluteMinute;
                foreach (var c in Classes(before, s).Distinct())
                {
                    counts[c] = counts.GetValueOrDefault(c) + 1;
                    if (!first.TryAdd(c, minute)) continue;
                    await Branch(before, "before " + c);
                    Schedule(minute, c); Schedule(minute + 1, c);
                }
                if (minute == twinEnd) { Same(s, twin, $"twin end {twinEnd}"); Invariants(twin); }
            }
            Invariants(s);
            Assert.Equal((2, 1), (s.Clock.Time.Month, s.Clock.Time.DayOfMonth));
            var market = s.World.Economy?.State.Subsidiaries;
            output.WriteLine($"P8-09 market at February: economy {(s.World.Economy == null ? "absent" : "present")}, listed [{string.Join(",", market?.Listed.Select(l => $"{l.StructureId}@{l.ListedMinute}") ?? [])}], " +
                $"prices [{string.Join(",", s.World.City!.State.Structures.Where(x => x.Subsidiary != null).Select(x => $"{x.Id}:{(x.Owned ? "owned" : "unowned")}:{x.Subsidiary!.MarketPrice}"))}]");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        foreach (var (c, m) in first.OrderBy(x => x.Value)) output.WriteLine($"{c} first {m} count {counts[c]}");
        output.WriteLine($"{branches} branches, {branchMinutes} branch minutes, {windowReopens} window reopens, {watch.ElapsedMilliseconds} ms");
        Assert.Empty(Required.Except(first.Keys));
        // The pinned P7-29 milestones are among the classes.
        Assert.Equal(M.SiteMinute, first["development-site"]);
        Assert.Equal(M.CompletedMinute, first["development-completion"]);
        Assert.Equal(first["subsidiary-reprice"], first["subsidiary-listing"]);
    }

    // ---- Edits with cancelled and replaced timers ------------------------------

    static PositionRead P(int x, int y, int z = 2) => new(x, y, z);
    static DefinitionRead Read(DefinitionReference d) => new(d.PackId, d.ContributionId, d.RecipeId);
    static readonly DefinitionReference StationDefinition =
        RailwayProfiles.Bundled.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference;
    static MixedSessionState Peek(SessionHost h) { var t = h.CaptureSave(); h.Pump(0); return M.Open(t.GetAwaiter().GetResult()); }
    static IEnumerable<ScheduledAction> Timers(MixedSessionState s, string prefix) =>
        s.Clock.Capture().Pending.Where(p => p.HandlerId.StartsWith(prefix, StringComparison.Ordinal));

    [Fact]
    public async Task Edits_with_cancelled_and_replaced_timers_continue_exactly_across_disk_checkpoints()
    {
        var trace = await M.Traced.Value;
        var directory = Path.Combine(Path.GetTempPath(), "city-edits-" + Guid.NewGuid());
        var completed = trace.Milestones.Single(m => m.Name == "completed").Save;
        using var live = M.Host(completed);
        var at = M.DevelopedAt; var east = M.Open(completed).World.Stations!.Buildings.Select(b => b.Id).Order().Last();
        var stationAt = M.Open(completed).World.Stations!.Building(east).Location;
        async Task<MixedSessionState> Now(SessionHost h) => M.Open(await M.Save(h));
        // The live host and a host reopened from a disk checkpoint receive the
        // same command; the edited state is checkpointed again and both run on.
        async Task<(MixedSessionState Before, MixedSessionState After)> Edit(string what, Func<SessionHost, CommandPayload> command, int minutes = 61)
        {
            using var resumed = M.Host(await Checkpoint(directory, await M.Save(live)));
            var before = await Now(live);
            var a = await M.Send(live, command(live)); var b = await M.Send(resumed, command(resumed));
            Assert.True(a is AcceptedMessage, $"{what}: {a}"); Assert.True(b is AcceptedMessage, $"{what} reopened: {b}");
            var after = await Now(live);
            Same(after, await Now(resumed), what);
            Invariants(after);
            using var again = M.Host(await Checkpoint(directory, await M.Save(resumed)));
            for (var i = 0; i < minutes; i++) { await M.Ok(live, new StepCommand(), what); await M.Ok(again, new StepCommand(), what); }
            var continued = await Now(live);
            Same(continued, await Now(again), $"{what} continued {minutes}");
            Invariants(continued);
            output.WriteLine($"{what} at {before.Clock.Time.AbsoluteMinute}");
            return (before, after);
        }
        CityStructure? At(MixedSessionState s) => s.World.City!.State.Structures.SingleOrDefault(x => x.Location == at);
        FixedCityQuery Fixed(SessionHost h, string action, CityStructure? owner = null)
        {
            var snap = h.Snapshot();
            return new(snap.WorldEpoch, snap.Mixed!.GeometryRevision, snap.Tick, snap.ContentVersion, action, P(at.X, at.Y),
                owner == null ? Read(M.Developed) : null, owner?.Id ?? 0, owner?.Revision ?? 0);
        }
        CommandPayload FixedCommand(SessionHost h, FixedCityQuery q) { var p = h.PreviewFixedCity(q); Assert.True(p.Legal, p.Reason); return new EditFixedCityCommand(q, p.Cost); }
        CommandPayload Cancel(SessionHost h, long id)
        {
            var snap = h.Snapshot(); var x = snap.Mixed!.City!.Structures.Single(x => x.Id == id);
            return new CancelCityConstructionCommand(new(snap.WorldEpoch, snap.Revision, snap.Tick, snap.ContentVersion, x.Id, x.Revision));
        }
        try
        {
            // Provider removal: the developed producer, both listener directions and its demand go together.
            var developed = At(M.Open(completed))!;
            var (_, demolished) = await Edit("demolish producer", h => FixedCommand(h, Fixed(h, "remove", At(Peek(h))!)));
            Assert.Null(At(demolished));
            Assert.DoesNotContain(demolished.World.City!.State.Producers, p => p.OwnerId == developed.Id);
            Assert.DoesNotContain(demolished.World.Stations!.Listeners, l => l.ProviderId == developed.Id);
            Assert.DoesNotContain(demolished.World.Stations.ListenerMemberships, m => m.Providers.Contains(developed.Id));

            // A catalog rebuild registers one callback per construction voxel.
            var (_, rebuilding) = await Edit("rebuild producer", h => FixedCommand(h, Fixed(h, "place")), minutes: 30);
            var site = At(rebuilding)!; Assert.NotEqual(developed.Id, site.Id);
            Assert.Equal(site.Construction.Length, Timers(rebuilding, $"city/construction/{site.Id}/").Count());

            // Cancelling it removes those timers; another rebuild replaces them with new identities and orders.
            var (_, cancelled) = await Edit("cancel rebuild", h => Cancel(h, At(Peek(h))!.Id));
            Assert.Null(At(cancelled)); Assert.Empty(Timers(cancelled, $"city/construction/{site.Id}/"));
            var (_, replaced) = await Edit("replace rebuild", h => FixedCommand(h, Fixed(h, "place")), minutes: 0);
            var replacement = At(replaced)!; Assert.NotEqual(site.Id, replacement.Id);
            var orders = Timers(replaced, $"city/construction/{replacement.Id}/").Select(t => t.Order).ToArray();
            Assert.Equal(replacement.Construction.Length, orders.Length);
            Assert.True(orders.Min() > Timers(rebuilding, "city/construction/").Max(t => t.Order));

            // Provider attach: checkpoint one minute before completion; the completing minute is the edit.
            using (var probe = M.Host(await M.Save(live)))
            {
                var steps = 0;
                while (At(await Now(probe))!.Construction.Length > 0) { await M.Ok(probe, new StepCommand(), "probe"); steps++; }
                for (var i = 1; i < steps; i++) await M.Ok(live, new StepCommand(), "to completion");
            }
            var (_, attached) = await Edit("completion attaches provider", _ => new StepCommand());
            var provider = At(attached)!; Assert.Empty(provider.Construction);
            Assert.Contains(attached.World.City!.State.Producers, p => p.OwnerId == provider.Id);
            Assert.Contains(east, attached.World.Stations!.Listeners.Single(l => l.ProviderId == provider.Id).Stations);

            // Station removal cancels both station timers and both listener directions; a rebuild replaces them.
            StationBuildingQuery Station(SessionHost h, string action)
            {
                var snap = h.Snapshot(); var b = snap.Mixed!.StationGraph!.Buildings.SingleOrDefault(b => b.Location == P(stationAt.X, stationAt.Y));
                return new(snap.WorldEpoch, snap.Mixed.GeometryRevision, snap.Tick, snap.ContentVersion, action, P(stationAt.X, stationAt.Y),
                    action == "place" ? Read(StationDefinition) : null, b?.Id ?? 0, action == "place" ? 0 : b!.Revision);
            }
            CommandPayload StationCommand(SessionHost h, string action)
            { var q = Station(h, action); var p = h.PreviewStationBuilding(q); Assert.True(p.Legal, p.Reason); return new EditStationBuildingCommand(q, p.Cost); }
            var hosted = attached.World.Stations.Platforms.Where(p => p.HostId == east).Select(p => p.Id).ToArray();
            Assert.Equal(2, hosted.Length);
            var (_, removed) = await Edit("remove station", h => StationCommand(h, "remove"));
            Assert.Empty(Timers(removed, $"station/{east}/"));
            Assert.DoesNotContain(removed.World.Stations!.Listeners, l => l.Stations.Contains(east));
            Assert.DoesNotContain(removed.World.Stations.ListenerMemberships, m => m.StationId == east);
            Assert.All(hosted, id => Assert.Null(removed.World.Stations.Platforms.Single(p => p.Id == id).HostId));
            var (_, rebuilt) = await Edit("rebuild station", h => StationCommand(h, "place"));
            var station = rebuilt.World.Stations!.Buildings.Single(b => b.Location == stationAt);
            Assert.NotEqual(east, station.Id);
            Assert.Equal(2, Timers(rebuilt, $"station/{station.Id}/").Count());
            foreach (var id in hosted)
                await Edit($"rehost platform {id}", h =>
                {
                    var snap = h.Snapshot(); var current = snap.Mixed!.StationGraph!.Platforms.Single(p => p.Id == id);
                    var q = new PlatformPropertiesQuery(snap.WorldEpoch, snap.Mixed.GeometryRevision, snap.ContentVersion, current.Id, current.Revision);
                    var c = h.PlatformProperties(q).Candidates.Single(c => c.IsStation && c.Id == station.Id);
                    return new EditPlatformPropertiesCommand(q, current.Name, current.Bell, c.Id, c.Revision, c.StationRevision);
                }, minutes: 0);

            // Land and road edits.
            LandQuery Land(SessionHost h, string action)
            {
                var snap = h.Snapshot();
                return new(snap.WorldEpoch, snap.Mixed!.GeometryRevision, snap.Tick, snap.ContentVersion, action, P(12, 26), P(14, 28));
            }
            CommandPayload LandCommand(SessionHost h, string action)
            { var q = Land(h, action); var p = h.PreviewLand(q); Assert.True(p.Legal, p.Reason); return new TradeLandCommand(q, p.Amount); }
            var (beforeBuy, bought) = await Edit("buy land", h => LandCommand(h, "buy"));
            Assert.Equal(9, bought.World.City!.State.Properties.Length - beforeBuy.World.City!.State.Properties.Length);
            var (_, sold) = await Edit("sell land", h => LandCommand(h, "sell"));
            Assert.Equal(beforeBuy.World.City.State.Properties.Length, sold.World.City!.State.Properties.Length);
            var (beforeRoad, road) = await Edit("lay road", h =>
            {
                var snap = h.Snapshot();
                var q = new RailwayQuery(snap.WorldEpoch, snap.Mixed!.GeometryRevision, snap.ContentVersion, P(14, 32), P(26, 32), "lay", "source",
                    Infrastructure: "road", ExpectedMinute: snap.Tick, RoadDefinition: Read(RailwayProfiles.Bundled.City!.Roads[0].Reference));
                var p = h.PreviewRailway(q); Assert.True(p.Legal, p.Reason); return new EditRailwayCommand(q);
            });
            Assert.True(road.World.Voxels.Count(v => v.Traffic?.Road != null) > beforeRoad.World.Voxels.Count(v => v.Traffic?.Road != null));

            // A cadence change keeps the registered diffusion timer.
            var (beforeSettings, settled) = await Edit("diffusion cadence", h =>
            {
                var current = CitySettingsCandidate.From(Peek(h).World.City!.State.Settings);
                return new ConfigureCitySettingsCommand(Wire(current), Wire(current with { UpdateFrequencyHours = 5 }));
            }, minutes: 601);
            Assert.Equal(beforeSettings.World.City!.State.HeatCallback, settled.World.City!.State.HeatCallback);
            Assert.Equal(5, settled.World.City.State.Settings.UpdateFrequencyHours);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    static CitySettingsValuesRead Wire(CitySettingsCandidate c) => new(c.LandPriceScale, c.MaximumPricePower, c.StrengthDiffusion,
        c.ReplacementFactor, c.PopulationScale, c.PopulationPower, c.Alpha, c.UpdateFrequencyHours, c.LandValuePower, c.Diffusion, c.BareConductivity,
        CityRoads: c.CityRoads ? true : null, BalancedGrowth: c.BalancedGrowth ? true : null);

    // ---- Server backup, shutdown, restart and recovery ---------------------------

    // The P7-29 city one minute before the development build, the build minute
    // and an independent uninterrupted oracle an hour later.
    static async Task<(byte[] Before, byte[] Site, byte[] Hour)> Scenes()
    {
        var trace = await M.Traced.Value;
        var s = M.Open(trace.Milestones.Single(m => m.Name == "rotation").Save);
        while (s.Clock.Time.AbsoluteMinute < M.SiteMinute - 1) s.AdvanceOneMinute();
        var before = SaveCodec.Write(s); s.AdvanceOneMinute();
        var site = SaveCodec.Write(s);
        Assert.Equal(trace.Milestones.Single(m => m.Name == "site").Save, site);
        for (var i = 0; i < 60; i++) s.AdvanceOneMinute();
        return (before, site, SaveCodec.Write(s));
    }
    // Browser inputs: the minute before the build, the build minute and the
    // uninterrupted hour after it, each a real minute of the seeded trace.
    [Fact]
    public async Task City_continuation_browser_fixtures_are_uninterrupted_trace_successors()
    {
        var (before, site, hour) = await Scenes();
        var s = M.Open(site); for (var i = 0; i < 60; i++) s.AdvanceOneMinute();
        Assert.Equal(hour, SaveCodec.Write(s));
        Assert.Equal(M.SiteMinute + 60, s.Clock.Time.AbsoluteMinute);
        if (Environment.GetEnvironmentVariable("FREETRAIN_CITY_CONTINUATION_OUTPUT") is {} path)
        {
            System.IO.File.WriteAllBytes(path, before);
            System.IO.File.WriteAllBytes(path + ".site.json", site);
            System.IO.File.WriteAllBytes(path + ".expected.json", hour);
        }
    }
    static async Task Steps(NetworkTests.Harness server, long epoch, int count)
    {
        using var socket = await server.Connect();
        Assert.IsType<JoinMessage>(await NetworkTests.Read(socket));
        var acknowledgementTimeout = TimeSpan.FromSeconds(15);
        for (var i = 0; i < count; i++)
        {
            var id = "p7-31-" + Guid.NewGuid().ToString("N");
            await NetworkTests.Send(socket, new CommandMessage(id, epoch, new StepCommand()));
            using var acknowledgement = new CancellationTokenSource(acknowledgementTimeout);
            try
            {
                var response = await NetworkTests.Until(socket,
                    m => m is AcceptedMessage a && a.RequestId == id || m is RejectedMessage,
                    acknowledgement.Token);
                Assert.IsType<AcceptedMessage>(response);
            }
            catch (OperationCanceledException ex) when (acknowledgement.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"City step {i + 1}/{count} (request {id}, world epoch {epoch}) was not acknowledged within {acknowledgementTimeout.TotalSeconds} seconds.", ex);
            }
        }
        socket.Abort();
    }
    static async Task<byte[]> Download(NetworkTests.Harness server) => await server.Http.GetByteArrayAsync("/api/saves/download");
    static async Task<System.Net.Http.HttpResponseMessage> Post(NetworkTests.Harness server, string path, long epoch, byte[]? body = null) =>
        await server.Http.PostAsync($"{path}?expectedWorldEpoch={epoch}", body == null ? null : new System.Net.Http.ByteArrayContent(body));

    [Fact]
    public async Task Backup_shutdown_torn_write_restart_and_independent_restore_continue_the_city_exactly()
    {
        var (before, site, hour) = await Scenes();
        var directory = Path.Combine(Path.GetTempPath(), "city-server-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        string File(string name) => Path.Combine(directory, name);
        try
        {
            System.IO.File.WriteAllBytes(File("checkpoint.json"), before);
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                Assert.Equal(before, await Download(server));
                // The Owner's backup in a named slot.
                Assert.True((await Post(server, "/api/saves/slot1/save", epoch)).IsSuccessStatusCode);
                Assert.Equal(before, System.IO.File.ReadAllBytes(File("slot1.json")));
                // The development build minute, stepped over the socket.
                await Steps(server, epoch, 1);
                Assert.Equal(site, await Download(server));
            }
            // Graceful shutdown writes the final checkpoint.
            Assert.Equal(site, System.IO.File.ReadAllBytes(File("checkpoint.json")));
            // A crash during a later checkpoint write leaves only its temporary
            // file: the rename never happened, so the last complete checkpoint wins.
            var torn = File(".save-" + Guid.NewGuid().ToString("N") + ".tmp");
            System.IO.File.WriteAllBytes(torn, site.AsSpan(0, site.Length / 2).ToArray());
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                Assert.Contains("\"startupError\":null", await server.Http.GetStringAsync("/api/saves/status"));
                Assert.Equal(site, await Download(server));
                await Steps(server, epoch, 60);
                Assert.Equal(hour, await Download(server));
                // Independent restore: the backup reopens and replays the build minute.
                Assert.True((await Post(server, "/api/saves/slot1/load", epoch)).IsSuccessStatusCode);
                Assert.Equal(before, await Download(server));
                await Steps(server, epoch + 1, 1);
                Assert.Equal(site, await Download(server));
                Assert.True((await Post(server, "/api/saves/checkpoint/save", epoch + 1)).IsSuccessStatusCode);
            }
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                Assert.Equal(site, await Download(server));
                await Steps(server, epoch, 60);
                Assert.Equal(hour, await Download(server));
            }
            Assert.Equal(before, System.IO.File.ReadAllBytes(File("slot1.json")));
        }
        finally { Directory.Delete(directory, true); }
    }

    static byte[] Edit(byte[] bytes, Action<JsonNode> edit)
    { var node = JsonNode.Parse(bytes)!; edit(node); return Encoding.UTF8.GetBytes(node.ToJsonString()); }
    static byte[] Invalid(string kind, byte[] good) => kind switch
    {
        "corrupt" => good.AsSpan(0, good.Length / 2).ToArray(),
        "pack" => Edit(good, n => n["requiredPacks"]![0]!["version"] = "999"),
        "definition" => Edit(good, n => n["mixed"]!["city"]!["structures"]![0]!["definition"]!["recipeId"] = "missing:p7-31"),
        "producer" => Edit(good, n => n["mixed"]!["city"]!["producers"]![0]!["ownerId"] = "999999"),
        "listener" => Edit(good, n => n["mixed"]!["stationGraph"]!["listeners"]![0]!["providerId"] = "999999"),
        "heat" => Edit(good, n => n["mixed"]!["city"]!["heat"]!["horizontalSize"] = 63),
        "timer" => Edit(good, n => n["mixed"]!["city"]!["heatCallback"]!["dueMinute"] = (long.Parse(n["mixed"]!["city"]!["heatCallback"]!["dueMinute"]!.ToString()) + 1).ToString()),
        _ => throw new ArgumentException(kind),
    };
    const long Oversized = SaveCodec.MaximumBytes + 1;

    [Theory]
    [InlineData("corrupt", "invalidSave")]
    [InlineData("pack", "incompatibleSave")]
    [InlineData("definition", "invalidSave")]
    [InlineData("producer", "invalidSave")]
    [InlineData("listener", "invalidSave")]
    [InlineData("heat", "invalidSave")]
    [InlineData("timer", "invalidSave")]
    [InlineData("oversized", "saveTooLarge")]
    public async Task Rejected_city_checkpoints_uploads_and_slots_preserve_the_world_and_named_files(string kind, string code)
    {
        var (before, site, _) = await Scenes();
        var directory = Path.Combine(Path.GetTempPath(), "city-recovery-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        string File(string name) => Path.Combine(directory, name);
        void Bad(string name)
        {
            if (kind != "oversized") { System.IO.File.WriteAllBytes(File(name), Invalid(kind, site)); return; }
            using var f = new FileStream(File(name), FileMode.Create); f.SetLength(Oversized);
        }
        byte[] Fingerprint(string name) => kind == "oversized" ? BitConverter.GetBytes(new FileInfo(File(name)).Length) : System.IO.File.ReadAllBytes(File(name));
        try
        {
            Bad("checkpoint.json"); Bad("slot3.json");
            System.IO.File.WriteAllBytes(File("slot1.json"), before);
            var slot3 = Fingerprint("slot3.json");
            var checkpoint = Fingerprint("checkpoint.json");
            if (kind == "pack") TestWorlds.StartupKeepsThenRemoveCheckpoint(directory, " 999 (loaded: ");
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                // The rejected checkpoint is reported and discarded; named slots stay. With no operator connected, the
                // new world may already have been checkpointed in its place, so it must be gone or different.
                Assert.True(!System.IO.File.Exists(File("checkpoint.json")) || !Fingerprint("checkpoint.json").AsSpan().SequenceEqual(checkpoint));
                Assert.Contains(kind == "pack" ? "\"startupError\":null" : $"\"startupError\":\"{code}\"", await server.Http.GetStringAsync("/api/saves/status"));
                Assert.Equal(before, System.IO.File.ReadAllBytes(File("slot1.json")));
                // Restore the backup, then continue it to the build minute.
                Assert.True((await Post(server, "/api/saves/slot1/load", epoch)).IsSuccessStatusCode);
                epoch++;
                await Steps(server, epoch, 1);
                Assert.Equal(site, await Download(server));
                // A rejected upload and a rejected slot change neither the world nor the file.
                if (kind != "oversized")
                {
                    var upload = await Post(server, "/api/saves/upload", epoch, Invalid(kind, site));
                    Assert.False(upload.IsSuccessStatusCode);
                    Assert.Contains(code, await upload.Content.ReadAsStringAsync());
                    Assert.Equal(site, await Download(server));
                }
                var load = await Post(server, "/api/saves/slot3/load", epoch);
                Assert.False(load.IsSuccessStatusCode);
                Assert.Contains(code, await load.Content.ReadAsStringAsync());
                Assert.Equal(site, await Download(server));
                Assert.Equal(slot3, Fingerprint("slot3.json"));
                Assert.True((await Post(server, "/api/saves/checkpoint/save", epoch)).IsSuccessStatusCode);
            }
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                await server.Bootstrap();
                Assert.Equal(site, await Download(server));
                Assert.Equal(slot3, Fingerprint("slot3.json"));
                Assert.Equal(before, System.IO.File.ReadAllBytes(File("slot1.json")));
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
