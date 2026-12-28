// ExAV 883cf7d/trunk/core/world/development/DevelopConfigure.cs (Apply,
// Save settings, Load settings), DevelopmentAlgorithm.cs and LandValue.cs.
// Original authors, LGPL-2.1-or-later. CITY-D010/D011 and CITY-D025.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

// The eleven DevelopConfigure text boxes, as parsed numbers. Every field is a
// double so that a fractional or out-of-range cadence reaches admission and is
// rejected with a reason, instead of failing earlier in a typed conversion.
// F_PopAmpBase (10) is not a field: the dialog has no box for it.
// GrowthEnabled is not an ExAV setting: the owner-requested "Enable city
// growth" switch (see CityDevelopmentSearch.Hour). ExAV always develops.
// CityRoads and BalancedGrowth are not either: "Let the city build roads" (see
// CityRoads) and "Balance which buildings appear" (see CityChoice).
public sealed record CitySettingsCandidate(double LandPriceScale, double MaximumPricePower, double StrengthDiffusion,
    double ReplacementFactor, double PopulationScale, double PopulationPower, double Alpha, double UpdateFrequencyHours,
    double LandValuePower, double Diffusion, double BareConductivity, bool GrowthEnabled = true, bool CityRoads = false, bool BalancedGrowth = false)
{
    public static CitySettingsCandidate From(CityDevelopmentSettings s) => new(s.LandPriceScale, s.MaximumPricePower,
        s.StrengthDiffusion, s.ReplacementFactor, s.PopulationScale, s.PopulationPower, s.Alpha, s.UpdateFrequencyHours,
        s.LandValuePower, s.Diffusion, s.BareConductivity, s.GrowthEnabled, s.CityRoads, s.BalancedGrowth);
}
public sealed record CitySettingsIssue(ImmutableArray<string> Fields, string Reason);
public sealed class CitySettingsRejectedException(ImmutableArray<CitySettingsIssue> issues)
    : InvalidOperationException("Invalid city settings: " + string.Join(", ", issues.Select(i => i.Reason)))
{
    public ImmutableArray<CitySettingsIssue> Issues { get; } = issues;
}

public static class CitySettings
{
    // Source dialog order (constructor and Apply): building price, development, land value.
    public static readonly ImmutableArray<string> Fields = ["landPriceScale", "maximumPricePower", "strengthDiffusion",
        "replacementFactor", "populationScale", "populationPower", "alpha", "updateFrequencyHours", "landValuePower",
        "diffusion", "bareConductivity"];

    // ---- State-independent domains ------------------------------------------------
    // Each rule is an arithmetic hazard of an actual consumer, not a balancing
    // range: the source labels' suggested ranges are hints and stay unenforced.
    public static (CityDevelopmentSettings? Settings, ImmutableArray<CitySettingsIssue> Issues) Admit(CitySettingsCandidate c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var issues = ImmutableArray.CreateBuilder<CitySettingsIssue>();
        void Issue(string reason, params string[] fields) => issues.Add(new([..fields], reason));
        var values = new (string Field, double Value)[] { ("landPriceScale", c.LandPriceScale), ("maximumPricePower", c.MaximumPricePower),
            ("strengthDiffusion", c.StrengthDiffusion), ("replacementFactor", c.ReplacementFactor), ("populationScale", c.PopulationScale),
            ("populationPower", c.PopulationPower), ("alpha", c.Alpha), ("updateFrequencyHours", c.UpdateFrequencyHours),
            ("landValuePower", c.LandValuePower), ("diffusion", c.Diffusion), ("bareConductivity", c.BareConductivity) };
        foreach (var (field, value) in values)
            if (!double.IsFinite(value)) Issue("nonfinite", field);
        // float.Parse: the three LandValue Single statics.
        foreach (var (field, value) in new[] { ("alpha", c.Alpha), ("diffusion", c.Diffusion), ("bareConductivity", c.BareConductivity) })
            if (double.IsFinite(value) && !float.IsFinite((float)value)) Issue("outside-float32", field);
        // int.Parse UPDATE_FREQUENCY: deposit multiplier and the interval a new
        // city's diffusion timer captures. Zero would register a zero-length
        // repeated callback at source world creation (settings-2).
        if (double.IsFinite(c.UpdateFrequencyHours))
        {
            if (c.UpdateFrequencyHours < 1 || Math.Floor(c.UpdateFrequencyHours) != c.UpdateFrequencyHours)
                Issue("nonpositive-or-noninteger-cadence", "updateFrequencyHours");
            else if (c.UpdateFrequencyHours > int.MaxValue) Issue("outside-Int32", "updateFrequencyHours");
        }
        // Math.Pow(x, 1.0/F_MaxPricePower) in FitPlace's penalty and Build.
        if (double.IsFinite(c.MaximumPricePower) && !(c.MaximumPricePower > 0 && double.IsFinite(1.0 / c.MaximumPricePower)))
            Issue("invalid-reciprocal-power", "maximumPricePower");
        // Math.Pow(0, negative) is +Infinity, and zero is always reachable: q is 0
        // on untouched cells, so land value and station land price can be 0.
        if (c.PopulationPower < 0) Issue("nonfinite-power-at-zero", "populationPower");
        if (c.LandValuePower < 0) Issue("nonfinite-power-at-zero", "landValuePower");
        if (issues.Count > 0) return (null, issues.ToImmutable());
        var settings = new CityDevelopmentSettings(c.StrengthDiffusion, c.PopulationPower, 10, c.PopulationScale,
            c.LandPriceScale, c.ReplacementFactor, c.MaximumPricePower, (float)c.Alpha, (float)c.Diffusion,
            (int)c.UpdateFrequencyHours, c.LandValuePower, (float)c.BareConductivity, c.GrowthEnabled, c.CityRoads, c.BalancedGrowth);
        settings.Validate();
        return (settings, []);
    }

    // Random.Next(maxValue): 0 is legal (P1), a negative or non-Int32 bound is not.
    public static string? NextBound(double amplitude)
    {
        if (!double.IsFinite(amplitude) || Math.Floor(amplitude) != amplitude) return "invalid-Int32-Next-bound";
        if (amplitude < 0) return "negative-Next-bound";
        return amplitude > int.MaxValue ? "invalid-Int32-Next-bound" : null;
    }
    private static double Amplitude(int land, CityDevelopmentSettings s)
    {
        var scaled = Math.Pow(land, s.PopulationPower) * s.PopulationScale;
        return double.IsFinite(scaled) ? s.PopulationBase + Math.Truncate(scaled) : double.NaN;
    }

    // ---- Context: the candidate against the world it would govern now ----------------
    // Every reachable power, cast, product and Next bound is evaluated on the
    // current heat, stations and plans. Later states can still overflow; the
    // checked runtime arithmetic then rejects that minute and halts the clock,
    // and the settings can be changed while halted.
    public static ImmutableArray<CitySettingsIssue> Context(MixedWorld world, CityState state, CityDevelopmentSettings s)
    {
        ArgumentNullException.ThrowIfNull(world); ArgumentNullException.ThrowIfNull(state); ArgumentNullException.ThrowIfNull(s);
        var issues = ImmutableArray.CreateBuilder<CitySettingsIssue>();
        void Issue(string reason, params string[] fields) { if (!issues.Any(i => i.Reason == reason)) issues.Add(new([..fields], reason)); }
        var heat = state.Heat;
        // LandValue.this[] for every world cell: Math.Pow(q, LAND_VAL_POWER), cast, *10.
        int? low = null, high = null;
        try
        {
            for (var h = 0; h < heat.HorizontalSize; h++)
                for (var v = 0; v < heat.VerticalSize; v++)
                {
                    var value = CityHeat.Value(heat, s, h, v);
                    if (low == null || value < low) low = value;
                    if (high == null || value > high) high = value;
                }
        }
        catch (Exception e) when (e is ArgumentException or OverflowException) { Issue("land-value-range", "landValuePower"); low = high = null; }
        // The next diffusion pass with the candidate coefficients.
        try { CityHeat.Diffuse(heat, s); }
        catch (ArgumentException) { Issue("heat-diffusion-range", "alpha", "diffusion", "bareConductivity"); }
        if (low is {} min && high is {} max)
            // Price window, replacement threshold and pickPlace amplitude are monotonic
            // in the land value for a fixed candidate, so both extremes bound every cell.
            foreach (var land in new[] { min, max })
            {
                try { _ = s.BalancedGrowth ? CityChoice.PriceWindow(land, s) : CityDevelopment.PriceWindow(land, s); }
                catch (Exception e) when (e is CityDevelopmentInvalidStateException or OverflowException) { Issue("price-window-range", "landPriceScale"); }
                try { _ = s.BalancedGrowth ? CityChoice.KeepingPrice(land, s) : CityDevelopment.ReplacementThreshold(land, s); }
                catch (Exception e) when (e is CityDevelopmentInvalidStateException or OverflowException) { Issue("replacement-threshold-range", "replacementFactor"); }
                if (NextBound(Amplitude(land, s)) is {} reason) Issue(reason, "populationPower", "populationScale");
            }
        // pickPlace at each current station: Rand(centre, amp) = centre + Next(amp)
        // - Next(amp) is checked Int32 arithmetic on both coordinates.
        if (!issues.Any(i => i.Reason is "land-value-range" or "negative-Next-bound" or "invalid-Int32-Next-bound"))
            foreach (var station in world.Stations?.Buildings ?? [])
            {
                var amplitude = (long)Amplitude(CityHeat.Value(heat, s, world.Terrain.Space.ToStorage(station.Location).H,
                    world.Terrain.Space.ToStorage(station.Location).V), s);
                var reach = Math.Max(0, amplitude - 1);
                if (new[] { station.Location.X, station.Location.Y }.Any(c => c + reach > int.MaxValue || c - reach < int.MinValue))
                    Issue("invalid-Int32-Next-bound", "populationPower", "populationScale");
            }
        // SearchPlan.Update at midnight and Start's daily growth.
        foreach (var station in world.Stations?.Buildings ?? [])
            if (station.Trains.LastWeekPerDay > 0)
                try { CityDevelopment.Growth(station, s); }
                catch (CityDevelopmentInvalidStateException) { Issue("strength-range", "strengthDiffusion"); }
        foreach (var plan in state.Plans)
            if (!double.IsFinite(plan.Strength + plan.Strength * (1 - s.StrengthDiffusion) / 7))
                Issue("strength-range", "strengthDiffusion");
        return issues.ToImmutable();
    }

    public static ImmutableArray<CitySettingsIssue> Validate(MixedWorld world, CitySettingsCandidate candidate)
    {
        var (settings, issues) = Admit(candidate);
        if (settings == null) return issues;
        var profile = world.Profile.City ?? throw new CityConsumerUnavailableException("development-settings");
        return Context(world, world.City?.State ?? CityGraph.Empty(profile, world.Terrain.Space).State, settings);
    }

    // ---- Apply ----------------------------------------------------------------------
    // Atomic replacement of all eleven values and the growth switch (CITY-D010): no partial assignment.
    // The diffusion timer keeps the interval it captured (CITY-D011); only later
    // deposits read the new cadence. Rho is not rescanned for a new bare
    // conductivity: as in the source, only later voxel changes write it.
    // CITY-D025: a world whose city is not yet active activates it first, with the
    // source default cadence, exactly as its first land-value consumer would.
    public static MixedSessionState Apply(MixedSessionState before, CitySettingsCandidate expected, CitySettingsCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(before); ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(candidate);
        var world = before.World;
        if (world.Profile.City == null) throw new CityConsumerUnavailableException("development-settings");
        var current = world.City?.State.Settings ?? CityDevelopmentSettings.NewCity;
        // Single fields are compared as float32: the wire may carry their shortest
        // float text (0.24) or the exact widened double (0.23999999463558197).
        if (CitySettingsCandidate.From(current) != expected with { Alpha = (float)expected.Alpha,
                Diffusion = (float)expected.Diffusion, BareConductivity = (float)expected.BareConductivity })
            throw new InvalidOperationException("staleRevision");
        var (settings, issues) = Admit(candidate);
        if (settings == null) throw new CitySettingsRejectedException(issues);
        if (settings == current) return before;
        issues = Validate(world, candidate);
        if (!issues.IsEmpty) throw new CitySettingsRejectedException(issues);
        var active = world.City == null ? CityHeat.Enable(before) : before;
        var w = active.World;
        var graph = new CityGraph(w.City!.Profile, w.City.State with { Settings = settings });
        // Live land values feed provider demand caps; refresh them in this successor.
        var (city, stations, spatial) = CityPopulation.Refresh(w, graph);
        var next = w.Replace(w.Revision, w.Terrain, spatial, w.Voxels, w.Slopes, w.SpeedLimits, stations: stations, city: city);
        return active.Successor(active.Revision, new(next, active.Construction.Accounts), active.ConstructionMode);
    }
}
