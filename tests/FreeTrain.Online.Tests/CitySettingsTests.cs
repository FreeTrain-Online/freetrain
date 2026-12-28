using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using B = FreeTrain.Online.Tests.CityDevelopmentBuildTests;

namespace FreeTrain.Online.Tests;

// P7-28: DevelopConfigure admission, Apply and its consumers, through the
// production timer, host role/conflict fences and exact save/reopen.
public class CitySettingsTests
{
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial/city-fixtures.json")));
    static CitySettingsCandidate Defaults => CitySettingsCandidate.From(new());
    // A world without a city: its first one starts with city roads on (not ExAV).
    static CitySettingsCandidate Fresh => CitySettingsCandidate.From(CityDevelopmentSettings.NewCity);
    static readonly Location Site = new(23, 14, 2);
    static double Number(JsonElement e) => e.ValueKind == JsonValueKind.String
        ? double.Parse(e.GetString()!, CultureInfo.InvariantCulture) : e.GetDouble();
    static string? Reason(CitySettingsCandidate c) => CitySettings.Admit(c).Issues.FirstOrDefault()?.Reason;
    // Scene minus its city: the first land-value consumer has not run yet.
    static MixedSessionState Inactive()
    {
        var s = B.Scene(1979); var w = s.World;
        var world = new MixedWorld(w.Profile, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, w.Revision, w.SpeedLimits, w.Fleet, w.Stations);
        return new(new(world, s.Construction.Accounts), s.Provenance, clock: s.Clock.Capture(), random: s.Random.Capture(), revision: s.Revision);
    }

    [Fact]
    public void Twenty_reviewed_settings_fixtures_bind_admission_captured_interval_deposit_factor_and_Next_bounds()
    {
        using var doc = Fixtures();
        var group = doc.RootElement.GetProperty("groups").GetProperty("settings");
        Assert.Equal("P7-28", group.GetProperty("runtimeOwner").GetString());
        var cases = group.GetProperty("cases").EnumerateArray().ToArray();
        Assert.Equal(20, cases.Length);
        foreach (var c in cases)
        {
            var input = c.GetProperty("input"); var expected = c.GetProperty("expected");
            var value = Number(input.GetProperty("value"));
            var accept = expected.GetProperty("portAccept").GetBoolean();
            var reason = expected.GetProperty("reason").ValueKind == JsonValueKind.Null ? null : expected.GetProperty("reason").GetString();
            var id = c.GetProperty("id").GetString();
            switch (input.GetProperty("kind").GetString())
            {
                case "cadence":
                {
                    var candidate = Defaults with { UpdateFrequencyHours = value };
                    Assert.True(reason == Reason(candidate), id);
                    Assert.Equal(600L, 60L * input.GetProperty("registeredHours").GetInt32());
                    if (!accept) { Assert.Throws<CitySettingsRejectedException>(() => CitySettings.Apply(Inactive(), Fresh, candidate)); break; }
                    // Applying activates the city at the default cadence; the captured
                    // interval is unchanged by the new value, which scales deposits.
                    // (Identical values are a no-op, so the case also changes one price field.)
                    var after = CitySettings.Apply(Inactive(), Fresh, candidate with { LandPriceScale = 2 });
                    var city = after.World.City!.State;
                    Assert.Equal(expected.GetProperty("capturedIntervalMinutes").GetInt64(), city.HeatCallback!.Interval);
                    Assert.Equal(city.HeatCallback, Assert.Single(after.Clock.Capture().Pending, a => a.HandlerId == CityHandlers.Heat));
                    var index = city.Heat.Index(3, 3);
                    var deposited = CityHeat.Deposit(city.Heat, city.Settings, 3, 3, 1f).Q[index] - city.Heat.Q[index];
                    Assert.Equal(expected.GetProperty("depositFactor").GetDouble(), deposited);
                    break;
                }
                case "maxPricePower": Assert.True(reason == Reason(Defaults with { MaximumPricePower = value }), id); break;
                case "amp": Assert.True(reason == CitySettings.NextBound(value), id); break;
                case "float": Assert.True(reason == Reason(Defaults with { Alpha = value }), id); break;
                case "powerAtZero":
                    Assert.True(reason == Reason(Defaults with { PopulationPower = value }), id);
                    Assert.True(reason == Reason(Defaults with { LandValuePower = value }), id);
                    break;
                case "finite": Assert.True(reason == Reason(Defaults with { LandPriceScale = value }), id); break;
                default: Assert.Fail(id); break;
            }
            Assert.Equal(accept, reason == null);
        }
    }

    [Fact]
    public void Context_rejects_reachable_overflows_but_keeps_finite_values_outside_the_source_suggestions()
    {
        var s = B.Scene(1979); var id = B.Id(s); // q=11 everywhere: land value 20
        s = B.Arm(s, 1980, new CitySearchPlan(id, CitySearchPhase.Start, 1e300, 3, [0, 0, 0, 0], null, null));
        string[] Context(CitySettingsCandidate c, MixedSessionState? state = null) =>
            [..CitySettings.Validate((state ?? s).World, c).Select(i => i.Reason)];
        Assert.Empty(Context(Defaults));
        // Source suggestions are hints: these are outside them but safe here.
        foreach (var safe in new[] { Defaults with { StrengthDiffusion = 0.5 }, Defaults with { Diffusion = 1.5 }, Defaults with { Alpha = -1 },
                     Defaults with { LandPriceScale = 1e6 }, Defaults with { ReplacementFactor = 100 }, Defaults with { PopulationPower = 0 },
                     Defaults with { LandValuePower = 0 }, Defaults with { MaximumPricePower = 7 }, Defaults with { BareConductivity = 0 } })
            Assert.Empty(Context(safe));
        Assert.Equal(["land-value-range"], Context(Defaults with { LandValuePower = 1000 }));
        Assert.Equal(["heat-diffusion-range"], Context(Defaults with { Diffusion = 3e38 }));
        Assert.Equal(["price-window-range"], Context(Defaults with { LandPriceScale = 1e100 }));
        Assert.Equal(["replacement-threshold-range"], Context(Defaults with { ReplacementFactor = 1e300 }));
        Assert.Equal(["negative-Next-bound"], Context(Defaults with { PopulationScale = -1 }));
        Assert.Equal(["invalid-Int32-Next-bound"], Context(Defaults with { PopulationScale = 1e10 }));
        Assert.Equal(["strength-range"], Context(Defaults with { StrengthDiffusion = -1e300 }));
        // A negative conductivity is safe on this flat field, but any road-like
        // cell (rho above the bare value) with a rising neighbour takes a square
        // root of a negative product in the next diffusion pass.
        var city = s.World.City!.State;
        var hill = B.Scene(1979); var heat = hill.World.City!.State.Heat;
        hill = B.City(hill, hill.World.City.State with { Heat = heat with { Q = heat.Q.SetItem(heat.Index(5, 5), 500f) } });
        Assert.Empty(Context(Defaults with { Alpha = -1 }, hill));
        Assert.Equal(["heat-diffusion-range"], Context(Defaults with { Alpha = -1, BareConductivity = 0.1 }, hill));
        // Static issues stop before context evaluation and name every field.
        var issues = CitySettings.Validate(s.World, Defaults with { UpdateFrequencyHours = 0, MaximumPricePower = 0, Alpha = double.NaN });
        Assert.Equal(["nonfinite", "nonpositive-or-noninteger-cadence", "invalid-reciprocal-power"], issues.Select(i => i.Reason));
        Assert.Equal(["alpha", "updateFrequencyHours", "maximumPricePower"], issues.SelectMany(i => i.Fields));
        Assert.Equal(city, s.World.City!.State);
    }

    [Fact]
    public void Applied_settings_drive_the_next_production_step_refresh_providers_and_survive_reopen_exactly()
    {
        var s = B.Scene(1979); var id = B.Id(s);
        var pools = CityBuilderPools.For(B.Profile);
        var plan = new CitySearchPlan(id, CitySearchPhase.SelectStruct1, 24, 3, [0, 0, 0, 0], Site, null);
        var baseline = B.Arm(s, 1980, plan);
        var changed = CitySettings.Apply(baseline, Defaults, Defaults with { LandPriceScale = 10 });
        Assert.Equal(baseline.Revision + 1, changed.Revision);
        Assert.Equal(JsonSerializer.Serialize(baseline.Clock.Capture()), JsonSerializer.Serialize(changed.Clock.Capture())); // no timer restart or reschedule
        Assert.Equal(baseline.World.City!.State with { Settings = changed.World.City!.State.Settings }, changed.World.City.State);
        var reopened = B.Exact(changed);
        baseline.AdvanceOneMinute(); changed.AdvanceOneMinute(); reopened.AdvanceOneMinute();
        // SelectStruct1 reads the price window from the live settings: land 20
        // gives 200000..350000 by default and 2000000..2400000 at scale 10.
        Assert.Equal((200_000L, 350_000L), CityDevelopment.PriceWindow(20, new()));
        Assert.Equal((2_000_000L, 2_400_000L), CityDevelopment.PriceWindow(20, changed.World.City!.State.Settings));
        Assert.Equal(CityDevelopment.Work(pools, (2_000_000L, 2_400_000L)).ToArray(), B.PlanOf(changed, id).Work.ToArray());
        Assert.Equal(CityDevelopment.Work(pools, (200_000L, 350_000L)).ToArray(), B.PlanOf(baseline, id).Work.ToArray());
        Assert.NotEqual(B.PlanOf(baseline, id).Work.ToArray(), B.PlanOf(changed, id).Work.ToArray());
        B.Exact(changed, reopened);

        // A completed producer's listener carries the live land value: a new
        // power refreshes it, and its spatial revision, in the same successor.
        var built = B.Arm(B.Scene(1979), 1980, B.Fitting(id, B.Selected(B.Fixed(1, 1), Site)));
        built.AdvanceOneMinute();
        var siteId = built.World.City!.State.Structures.Single().Id;
        built = B.Complete(built, siteId);
        var listener = Assert.Single(built.World.Stations!.Listeners);
        Assert.Equal(20, listener.Provider!.LandValue);
        var revision = built.World.Spatial.Entities.Single(e => e.Id == listener.ProviderId).Revision;
        var powered = CitySettings.Apply(built, Defaults, Defaults with { LandValuePower = 1 });
        Assert.Equal(110, (int)Math.Pow(11, 1) * 10);
        Assert.Equal(110, Assert.Single(powered.World.Stations!.Listeners).Provider!.LandValue);
        Assert.Equal(110, CityHeat.Value(powered.World, Site));
        Assert.Equal(revision + 1, powered.World.Spatial.Entities.Single(e => e.Id == listener.ProviderId).Revision);
        B.Exact(powered);
        // Identical values are a no-op; a stale expected value is a conflict.
        Assert.Same(powered, CitySettings.Apply(powered, Defaults with { LandValuePower = 1 }, Defaults with { LandValuePower = 1 }));
        Assert.Equal("staleRevision", Assert.Throws<InvalidOperationException>(() =>
            CitySettings.Apply(powered, Defaults, Defaults with { LandValuePower = 0.5 })).Message);
    }

    // Not ExAV: the owner-requested "Enable city growth" switch.
    [Fact]
    public async Task Growth_switch_pauses_hourly_development_resumes_where_it_stopped_and_is_written_only_when_off()
    {
        var s = B.Scene(1979); var id = B.Id(s);
        var off = Defaults with { GrowthEnabled = false };
        Assert.Null(Reason(off));
        var paused = CitySettings.Apply(B.Arm(s, 1980, B.Fitting(id, B.Selected(B.Fixed(1, 1), Site))), Defaults, off);
        Assert.False(paused.World.City!.State.Settings.GrowthEnabled);
        var plan = B.PlanOf(paused, id);
        var reopened = B.Exact(paused);
        paused.AdvanceOneMinute(); reopened.AdvanceOneMinute();
        // The due hourly call processes nothing: no build, phase or budget change.
        Assert.Empty(paused.World.City!.State.Structures);
        var frozen = B.PlanOf(paused, id);
        Assert.Equal((plan.Phase, plan.Strength, plan.Budget, plan.Selected), (frozen.Phase, frozen.Strength, frozen.Budget, frozen.Selected));
        B.Exact(paused, reopened);
        // Turning it back on resumes the same plan at the next hourly call.
        var resumed = CitySettings.Apply(paused, off, Defaults);
        B.To(resumed, 1980 + CityDevelopmentSearch.Interval + 1);
        Assert.Single(resumed.World.City!.State.Structures);

        // Wire: absent means enabled, so only false is written and older saves read as enabled.
        var options = WireJson.CreateOptions();
        using var host = new SessionHost(Inactive(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureCitySettingsCommand(Wire(Fresh), Wire(Fresh with { LandPriceScale = 2 }))));
        var enabled = host.Snapshot().Mixed!.City!.Settings;
        Assert.Null(enabled.GrowthEnabled);
        Assert.DoesNotContain("growthEnabled", JsonSerializer.Serialize(enabled, options));
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureCitySettingsCommand(
            Wire(Fresh with { LandPriceScale = 2 }), Wire(Fresh with { LandPriceScale = 2 }) with { GrowthEnabled = false })));
        var disabled = host.Snapshot().Mixed!.City!.Settings;
        Assert.False(disabled.GrowthEnabled);
        Assert.Contains("\"growthEnabled\":false", JsonSerializer.Serialize(disabled, options));
        // A stale expected switch is a conflict like any other value.
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(host, new ConfigureCitySettingsCommand(
            Wire(Fresh with { LandPriceScale = 2 }), Wire(Fresh)))).Code);
        var bytes = await Save(host);
        using var again = new SessionHost(SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!,
            "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        Assert.Equal(bytes, await Save(again));
        Assert.False(again.Snapshot().Mixed!.City!.Settings.GrowthEnabled);
    }

    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? who = null)
    {
        var task = h.Enqueue(who ?? new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, payload));
        h.Pump(0); return await task;
    }
    static async Task<byte[]> Save(SessionHost h) { var save = h.CaptureSave(); h.Pump(0); return await save; }
    static CitySettingsValuesRead Wire(CitySettingsCandidate c) => new(c.LandPriceScale, c.MaximumPricePower, c.StrengthDiffusion,
        c.ReplacementFactor, c.PopulationScale, c.PopulationPower, c.Alpha, c.UpdateFrequencyHours, c.LandValuePower, c.Diffusion, c.BareConductivity,
        CityRoads: c.CityRoads ? true : null, BalancedGrowth: c.BalancedGrowth ? true : null);
    static CitySettingsCandidate Read(CitySettingsRead r) => new(r.LandPriceScale, r.MaximumPricePower, r.StrengthDiffusion,
        r.ReplacementFactor, r.PopulationScale, r.PopulationPower, r.Alpha, r.UpdateFrequencyHours, r.LandValuePower, r.Diffusion, r.BareConductivity,
        CityRoads: r.CityRoads ?? false, BalancedGrowth: r.BalancedGrowth ?? false);

    [Fact]
    public async Task Only_the_owner_applies_and_role_conflict_and_refused_values_leave_the_saved_world_unchanged()
    {
        using var host = new SessionHost(Inactive(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var before = await Save(host); var revision = host.Snapshot().Revision;
        Assert.Null(host.Snapshot().Mixed!.City);
        var change = Fresh with { LandPriceScale = 10, UpdateFrequencyHours = 4 };
        var command = new ConfigureCitySettingsCommand(Wire(Fresh), Wire(change));
        // Registered (current) Operator and Observer: both may read, neither applies.
        var operatorContext = new ParticipantContext("operator", ParticipantRole.Operator, "operator-connection");
        var observerContext = new ParticipantContext("viewer", ParticipantRole.Observer, "viewer-connection");
        host.RegisterParticipant(operatorContext); host.RegisterParticipant(observerContext);
        foreach (var who in new[] { operatorContext, observerContext })
            Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await Send(host, command, who)).Code);
        // The Operator is current: its ordinary commands are still accepted.
        Assert.IsType<AcceptedMessage>(await Send(host, new PauseCommand(), operatorContext));
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(host, command with { Expected = Wire(Fresh with { Alpha = 0.25 }) })).Code);
        var cadence = Assert.IsType<RejectedMessage>(await Send(host, command with { Settings = Wire(Fresh with { UpdateFrequencyHours = 1.5 }) }));
        Assert.Equal(("invalidInput", "nonpositive-or-noninteger-cadence", "updateFrequencyHours"),
            (cadence.Code, cadence.Arguments!["reason"], cadence.Arguments["fields"]));
        // Context: every land value is 0 here, and 0^0 * -100 gives amplitude 10 - 100.
        var context = Assert.IsType<RejectedMessage>(await Send(host, command with { Settings = Wire(Fresh with { PopulationPower = 0, PopulationScale = -100 }) }));
        Assert.Equal(("invalidInput", "negative-Next-bound", "populationPower,populationScale"), (context.Code, context.Arguments!["reason"], context.Arguments["fields"]));
        // The same power is harmless on this unheated world, which has no cell to overflow.
        Assert.Empty(CitySettings.Validate(Inactive().World, Fresh with { LandValuePower = 1000 }));
        Assert.Equal(before, await Save(host)); Assert.Equal(revision, host.Snapshot().Revision);
        Assert.Null(host.Snapshot().Mixed!.City);

        // The owner's first Apply activates land value at the default 600-minute cadence.
        Assert.IsType<AcceptedMessage>(await Send(host, command));
        var city = host.Snapshot().Mixed!.City!;
        Assert.Equal(change, Read(city.Settings));
        Assert.Equal(10, city.Settings.PopulationBase);
        Assert.Equal(600L, city.HeatCallback!.Interval);
        var applied = host.Snapshot().Revision; Assert.True(applied > revision);
        // Identical values: accepted without a new revision. The old base: conflict.
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureCitySettingsCommand(Wire(change), Wire(change))));
        // Snapshots write Single fields as float text; that text compares as the same float32.
        Assert.Equal("0.24", JsonSerializer.Serialize(city.Settings.Alpha));
        Assert.IsType<AcceptedMessage>(await Send(host, new ConfigureCitySettingsCommand(
            Wire(change with { Alpha = 0.24, Diffusion = 0.99, BareConductivity = 0.8 }), Wire(change))));
        Assert.Equal(applied, host.Snapshot().Revision);
        Assert.Equal("staleRevision", Assert.IsType<RejectedMessage>(await Send(host, command)).Code);

        var bytes = await Save(host);
        using var reopened = new SessionHost(SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!,
            "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        Assert.Equal(bytes, await Save(reopened));
        Assert.Equal(change, Read(reopened.Snapshot().Mixed!.City!.Settings));
        Assert.Equal(city.HeatCallback, reopened.Snapshot().Mixed!.City!.HeatCallback);
    }
}
