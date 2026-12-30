// ExAV 883cf7d/trunk/core/world/development/DevelopmentAlgorithm.cs
// (DevelopmentAlgorithm.doClock/onStationRemoved and SearchPlan), World.cs
// (the hourly devalgo registration and isOutsideWorld(Cube)), Cube.cs
// (isOnGround, getEntities) and rail/Station.cs (Score*).
// Original authors, LGPL-2.1-or-later.
//
// P7-26: the hourly timer, midnight create/update, SearchPlan.Process phases,
// pickPlace and FitPlace's fit and replacement checks with their no-result
// branches. P7-27: an accepted fit removes the replaced entities, builds the
// plan and reduces strength in the same call (CityConstruction.Develop).
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public enum CityFit { Misplaced, Rejected, Accepted }

public static class CityDevelopmentSearch
{
    // World.cs: clock.registerRepeated(devalgo.handleClock, TimeLength.fromHours(1)).
    public const long Interval = 60;
    public const int PickAttempts = 4; // pickPlace(4)
    // Not in ExAV, which has no limit: a save holds at most 65,536 objects (every
    // building, field cell, road and track cell). Development stops here, in every
    // world, so that a grown city can still be saved and the player can build on.
    public const int MaximumObjects = 56_000;
    // `private Location scaning;` starts as the default struct (0,0,0), not
    // UNPLACED. Start reuses it when the hour gate skips pickPlace.
    public static readonly Location InitialScanning = default;

    // CITY-D024: the source world starts at 08:00 and registers the timer at
    // creation, so it always fires on whole hours. The port's timer starts with
    // the city field and is first due at the next whole hour.
    public static long FirstDue(long absoluteMinute) => checked((absoluteMinute / Interval + 1) * Interval);
    public static bool NeedsTimer(MixedWorld world) => world.City is {State.DevelopmentCallback: null};
    // The live session minute calls this before the clock advances; `order` is
    // the registration the clock assigns. Detached city minutes never activate.
    public static (MixedWorld World, ScheduledAction Timer) Activate(MixedWorld world, long absoluteMinute, long order)
    {
        var city = world.City is {State.DevelopmentCallback: null} c ? c : throw new ArgumentException("Development timer already active.");
        var timer = new ScheduledAction(order, order, FirstDue(absoluteMinute), CityHandlers.Development, Interval);
        return (world.Replace(world.Revision, world.Terrain, world.Spatial.Capture(), world.Voxels, world.Slopes, world.SpeedLimits,
            city: new(city.Profile, city.State with { DevelopmentCallback = timer })), timer);
    }

    public static MixedConstructionState Tick(MixedConstructionState before, Clock clock, RandomStreams random)
    {
        var world = before.World;
        var graph = world.City ?? throw new CityConsumerUnavailableException("development");
        var timer = graph.State.DevelopmentCallback ?? throw new ArgumentException("Missing development timer.");
        if (timer.DueMinute != clock.Time.AbsoluteMinute) throw new ArgumentException("Development timer is not due.");
        var hour = clock.Time.HourOfDay;
        if (hour != 0) return Hour(before, clock, random, hour);
        return Publish(before, world, Midnight(world, graph.State), [], clock);
    }

    // One development call is one world successor. Same-hour builds of earlier
    // plans are visible to later plans through private intermediate worlds;
    // the published successor folds them into one revision and one booking.
    private static MixedConstructionState Publish(MixedConstructionState before, MixedWorld draft, CityState state,
        IReadOnlyList<AccountCharge> charges, Clock clock)
    {
        var world = before.World;
        var timer = world.City!.State.DevelopmentCallback!;
        // The repeated wrapper re-registers after this handler with the next order.
        var next = timer with { Order = clock.NextOrder, DueMinute = checked(timer.DueMinute + timer.Interval) };
        var city = new CityGraph(world.City.Profile, state with { DevelopmentCallback = next });
        if (ReferenceEquals(draft, world))
            return new(world.Replace(world.Revision, world.Terrain, world.Spatial.Capture(), world.Voxels, world.Slopes,
                world.SpeedLimits, city: city), before.Accounts);
        // Each existing station whose catchment several builds touched
        // publishes one successor revision; new owners keep revision 0.
        var stations = draft.Stations;
        if (stations != null && world.Stations != null)
        {
            var original = world.Stations.Buildings.ToDictionary(b => b.Id, b => b.Revision);
            stations = new(stations.Profile, stations.Buildings.Select(b => original.TryGetValue(b.Id, out var r) && b.Revision > r
                ? b with { Revision = checked(r + 1) } : b), stations.Platforms, stations.Passages, stations.NextStationName,
                stations.NextPlatformName, stations.Listeners, stations.ListenerMemberships);
        }
        var revisions = stations?.Identities.ToDictionary(i => i.Id, i => i.Revision) ?? [];
        // The same holds for a traffic cell that several roads of this hour
        // touched: the corner of a new street, or a street two stations extend.
        foreach (var voxel in draft.Voxels)
        {
            if (voxel.Traffic == null || draft.Spatial.At(voxel.Position).Entity is not { Revision: > 0 } entity) continue;
            var original = world.Spatial.At(voxel.Position).Entity;
            if (original?.Id != entity.Id) revisions[entity.Id] = 0;
            else if (entity.Revision > original.Revision) revisions[entity.Id] = checked(original.Revision + 1);
        }
        var entities = draft.Spatial.Entities.Select(e => revisions.TryGetValue(e.Id, out var r) ? e with { Revision = r } : e);
        return before.Replace(world.Revision, draft.Terrain, new(draft.Spatial.NextEntityId, [..entities]), draft.Voxels, draft.Slopes,
            new ConstructionBooking(charges), clock.Time, "cityDevelopment", draft.SpeedLimits, stations: stations, city: city);
    }

    // doClock at hour 0: every station with ScoreTrains > 0 updates its plan or
    // creates one. Stations without train calls keep their plan unchanged.
    // CITY-D007: station-ID order replaces the source Hashtable/list order.
    public static CityState Midnight(MixedWorld world, CityState state)
    {
        var plans = state.Plans.ToDictionary(p => p.StationId);
        foreach (var station in (world.Stations?.Buildings ?? []).OrderBy(b => b.Id))
        {
            if (!(station.Trains.LastWeekPerDay > 0)) continue;
            var growth = CityDevelopment.Growth(station, state.Settings);
            plans[station.Id] = plans.TryGetValue(station.Id, out var plan)
                ? plan with { Strength = growth.Strength, Budget = growth.Budget }
                : new(station.Id, CitySearchPhase.Start, growth.Strength, growth.Budget, [0, 0, 0, 0], InitialScanning, null);
        }
        return state with { Plans = [..plans.Values.OrderBy(p => p.StationId)] };
    }

    // doClock at hours 1..23: Process every plan once, in station-ID order.
    // An accepted fit builds before the next plan runs, as in the source.
    // Not in ExAV, which always develops: the owner-requested "Enable city
    // growth" switch. While it is off, the hourly call processes no plan: no
    // phase or budget change, no development draw, no build or rebuild. The
    // timer, midnight strength/budget refresh and land value keep running, so
    // turning it back on resumes every plan where it stopped, against the
    // current world (a saved Build re-runs FitPlace). Sites already under
    // construction still complete; placement by players is unaffected.
    private static MixedConstructionState Hour(MixedConstructionState before, Clock clock, RandomStreams random, int hour)
    {
        var draft = before.World; var state = draft.City!.State;
        var charges = new List<AccountCharge>();
        if (!state.Plans.IsEmpty && state.Settings.GrowthEnabled)
        {
            var pools = CityBuilderPools.For(draft.City.Profile);
            Func<int, int> next = random[CityDevelopment.RandomStream].Next;
            var plans = state.Plans.ToBuilder();
            foreach (var i in Enumerable.Range(0, plans.Count).OrderBy(i => plans[i].StationId))
            {
                if (draft.ObjectCount >= MaximumObjects) break;
                var (plan, after, accepted, roads) = Step(draft, state, plans[i], hour, pools, next);
                plans[i] = plan; state = after;
                // Later plans of this hour see the new road and its conductivity.
                if (roads != null) { draft = roads; state = roads.City!.State; }
                if (!accepted) continue;
                (plan, draft, var spent) = Build(new(draft, before.Accounts), state with { Plans = plans.ToImmutable() }, plan, clock, random);
                plans[i] = plan; state = draft.City!.State; charges.AddRange(spent);
            }
            state = state with { Plans = plans.ToImmutable() };
        }
        return Publish(before, draft, state, charges, clock);
    }

    // FitPlace after an accepted fit: remove every entity of the cube, build,
    // `strength -= Math.Min(Math.Pow(finalPrice, 1/F_MaxPricePower), strength)`
    // and advance twice, from FitPlace through Build to End.
    private static (CitySearchPlan Plan, MixedWorld World, ImmutableArray<AccountCharge> Charges) Build(MixedConstructionState before,
        CityState state, CitySearchPlan plan, Clock clock, RandomStreams random)
    {
        var world = before.World;
        var selected = plan.Selected!;
        // CITY-D022 adaptation: the z-blind corner test admits a plan taller
        // than the world. The source removes the replaced entities and then
        // faults registering site voxels above the world. The port restarts
        // the search instead, before removing anything, like a misplaced cube.
        if (checked(selected.Site.Z + selected.Height) > world.Terrain.Space.Levels)
            return (plan with { Phase = CitySearchPhase.Start }, Draft(world, state), []);
        var (after, charges) = CityConstruction.Develop(new(Draft(world, state), before.Accounts), state, selected, clock, random);
        var price = Math.Pow(selected.FinalPrice, 1.0 / state.Settings.MaximumPricePower);
        plan = plan with { Strength = Strength(plan.Strength - Math.Min(price, plan.Strength)), Phase = CitySearchPhase.End };
        return (plan, after.World, charges);
    }
    // A private intermediate world carrying this hour's plans and cache.
    private static MixedWorld Draft(MixedWorld world, CityState state) => ReferenceEquals(world.City!.State, state) ? world :
        world.Replace(world.Revision, world.Terrain, world.Spatial.Capture(), world.Voxels, world.Slopes, world.SpeedLimits,
            city: new(world.City.Profile, state));

    // SearchPlan.Process. Only SelectStruct2 (Next(n), land sizes) and Start's
    // pickPlace draw from the saved development stream. An accepted fit
    // returns Build; the hourly caller then performs the same-call build.
    public static (CitySearchPlan Plan, CityState State) Process(MixedWorld world, CityState state, CitySearchPlan plan, int hour,
        CityBuilderPools pools, Func<int, int> next)
    {
        var (result, after, _, _) = Step(world, state, plan, hour, pools, next);
        return (result, after);
    }
    private static (CitySearchPlan Plan, CityState State, bool Accepted, MixedWorld? Roads) Step(MixedWorld world, CityState state, CitySearchPlan plan,
        int hour, CityBuilderPools pools, Func<int, int> next)
    {
        if (plan.Budget <= 0) return (plan, state, false, null);
        plan = plan with { Budget = plan.Budget - 1 };
        var settings = state.Settings;
        switch (plan.Phase)
        {
            case CitySearchPhase.Start:
                if (plan.Strength <= 0) break;
                if (hour < plan.Budget)
                {
                    var station = world.Stations?.Buildings.SingleOrDefault(b => b.Id == plan.StationId)
                        ?? throw new ArgumentException("Dangling city search station.");
                    plan = plan with { Scanning = PickPlace(world, station.Location, settings, next) };
                }
                plan = plan.Scanning is {} scanning && world.Terrain.Space.ContainsHorizontal(scanning)
                    ? plan with { Phase = CitySearchPhase.SelectStruct1 }
                    : plan with { Strength = Strength(plan.Strength + plan.Strength * (1 - settings.StrengthDiffusion) / 7) };
                break;
            case CitySearchPhase.SelectStruct1:
                var land = CityHeat.Value(world, plan.Scanning!.Value);
                plan = plan with { Work = settings.BalancedGrowth ? CityChoice.Work(pools, CityChoice.PriceWindow(land, settings))
                    : CityDevelopment.Work(pools, CityDevelopment.PriceWindow(land, settings)), Phase = CitySearchPhase.SelectStruct2 };
                break;
            case CitySearchPhase.SelectStruct2:
                CitySelection selection;
                if (settings.BalancedGrowth)
                {
                    // Not ExAV: when nothing suits this place, try another one
                    // without the source's extra hour in End.
                    if (CityChoice.Select(world, state, pools, plan, next) is not {} choice)
                    {
                        plan = plan with { Phase = CitySearchPhase.Start };
                        break;
                    }
                    selection = new(CitySelectionOutcome.Selected, choice);
                }
                else selection = CityDevelopment.Select(pools, plan.Work, next);
                if (selection.Outcome == CitySelectionOutcome.End) return (plan with { Phase = CitySearchPhase.End }, state, false, null);
                if (selection.Outcome == CitySelectionOutcome.Retry) break;
                var draft = CityDevelopment.Plan(world, state, selection.Builder!, plan.Scanning!.Value, next);
                if (settings.CityRoads)
                {
                    // Not ExAV: the building moves beside a nearby street. The
                    // site and the scanned cell stay the same place, as saves
                    // require, so FitPlace reads the land value of the new site.
                    // Without a street in reach the city lays one block of road
                    // towards it instead, or later in the day waits for that.
                    var beside = CityRoads.Beside(world, draft.Plan);
                    if (beside == null && hour <= CityRoads.LayingHours &&
                        CityRoads.Lay(Draft(world, state), plan.StationId, draft.Plan) is {} laid)
                        return (plan with { Phase = CitySearchPhase.Start }, state, false, laid);
                    if (beside == null && hour > CityRoads.LayingHours && CityRoads.CanLay(world, plan.StationId, draft.Plan) ||
                        (beside ?? CityRoads.Unserved(world, draft.Plan)) is not {} site)
                    {
                        plan = plan with { Phase = CitySearchPhase.Start };
                        break;
                    }
                    if (site != draft.Plan.Site)
                    {
                        // A variable height covers the value of what it replaces
                        // there; that draft makes no random draw.
                        draft = selection.Builder!.Kind == CityBuilderKind.Variable
                            ? CityDevelopment.Plan(world, state, selection.Builder, site, next)
                            : draft with { Plan = draft.Plan with { Site = site } };
                        plan = plan with { Scanning = site };
                    }
                }
                state = draft.State;
                plan = plan with { Selected = draft.Plan, Phase = CitySearchPhase.FitPlace };
                break;
            // P7-26 saved accepted fits in Build. The source never processes
            // Build, because FitPlace builds in the same call; a saved Build
            // plan resumes by repeating FitPlace against the current world.
            case CitySearchPhase.Build:
            case CitySearchPhase.FitPlace:
                var selected = plan.Selected!;
                switch (Fit(world, selected, CityHeat.Value(world, plan.Scanning!.Value)))
                {
                    case CityFit.Misplaced:
                        plan = plan with { Phase = CitySearchPhase.Start };
                        break;
                    // Not ExAV: with city roads or balanced growth on, an obstacle costs
                    // only this attempt. CITY-D023's penalty stops the station until midnight.
                    case CityFit.Rejected when settings.CityRoads || settings.BalancedGrowth:
                        plan = plan with { Phase = CitySearchPhase.Start };
                        break;
                    case CityFit.Rejected:
                        var penalty = LegacyInt32(Math.Pow(selected.Value, 1.0 / settings.MaximumPricePower));
                        plan = plan with { Strength = Strength(plan.Strength + penalty), Phase = CitySearchPhase.Start };
                        break;
                    default:
                        return (plan with { Phase = CitySearchPhase.Build }, state, true, null);
                }
                break;
            case CitySearchPhase.End:
                plan = plan with { Phase = CitySearchPhase.Start };
                break;
        }
        return (plan, state, false, null);
    }

    // ---- pickPlace -------------------------------------------------------------
    // amp = base + trunc(pow(station land value, power) * scale), read from the
    // station's base voxel. Each attempt draws X then Y as Rand(centre, amp).
    public static Location? PickPlace(MixedWorld world, Location station, CityDevelopmentSettings settings, Func<int, int> next) =>
        PickPlace(station, CityDevelopment.SearchAmplitude(CityHeat.Value(world, station), settings), next, (x, y) => Candidate(world, x, y));
    public static Location? PickPlace(Location station, int amplitude, Func<int, int> next, Func<int, int, Location?> candidate)
    {
        for (var count = PickAttempts; count-- > 0;)
        {
            var x = CityDevelopment.Rand(next, station.X, amplitude);
            var y = CityDevelopment.Rand(next, station.Y, amplitude);
            if (candidate(x, y) is {} found) return found;
        }
        return null; // Location.UNPLACED
    }
    // z is the ground level. The cell must be inside the world (isOutsideWorld
    // ignores z), not under water, and empty or holding a replaceable entity
    // judged at its own land value.
    public static Location? Candidate(MixedWorld world, int x, int y)
    {
        var space = world.Terrain.Space;
        var column = new Location(x, y, 0);
        if (!space.ContainsHorizontal(column)) return null;
        var storage = space.ToStorage(column);
        var p = column with { Z = world.Terrain.Cell(storage.H, storage.V).Ground };
        if (p.Z < world.Terrain.WaterLevel) return null;
        if (world.Spatial.At(p).Entity is {} entity && !CityDevelopment.Replaceable(world, entity, CityHeat.Value(world, p))) return null;
        return p;
    }

    // ---- FitPlace ----------------------------------------------------------------
    // isOutsideWorld(cube) then cube.isOnGround, then IsReplaceable for every
    // entity in the cube at the scanning location's land value. Cells above the
    // world have no entity (CITY-D022) and pass.
    public static CityFit Fit(MixedWorld world, CitySelectedPlan plan, long landPrice)
    {
        var cube = new Cube(plan.Site, plan.SizeX, plan.SizeY, plan.Height);
        if (OutsideWorld(world.Terrain.Space, cube) || !OnGround(world, cube)) return CityFit.Misplaced;
        foreach (var entity in world.Spatial.Intersecting(cube))
            if (!CityDevelopment.Replaceable(world, entity, landPrice) ||
                world.City!.State.Settings.BalancedGrowth && !CityChoice.Improves(world, entity, plan)) return CityFit.Rejected;
        return CityFit.Accepted;
    }
    // World.isOutsideWorld(Cube): the eight corners, including the exclusive far
    // ends. isOutsideWorld(Location) ignores z, so four columns decide.
    public static bool OutsideWorld(WorldSpace space, Cube cube)
    {
        foreach (var x in new[] { cube.Corner.X, cube.End.X })
            foreach (var y in new[] { cube.Corner.Y, cube.End.Y })
                if (!space.ContainsHorizontal(new(x, y, cube.Corner.Z))) return true;
        return false;
    }
    // Cube.isOnGround: every column's ground level equals z1 and no
    // MountainVoxel sits at z1. Called only for cubes inside the world.
    public static bool OnGround(MixedWorld world, Cube cube)
    {
        var space = world.Terrain.Space;
        for (var x = cube.Corner.X; x < cube.End.X; x++)
            for (var y = cube.Corner.Y; y < cube.End.Y; y++)
            {
                var p = new Location(x, y, cube.Corner.Z);
                var storage = space.ToStorage(p);
                if (world.Terrain.Cell(storage.H, storage.V).Ground != p.Z) return false;
                if (world.Terrain.OccupantAt(p)?.Kind == TerrainOccupantKind.Mountain) return false;
            }
        return true;
    }

    // CITY-D023: FitPlace adds (int)Math.Pow(plan.value, 1/F_MaxPricePower).
    // In range, the cast truncates toward zero. Bundled V2 values are far above
    // the Int32 range there; the stable .NET Framework x86/x64 runtime returns
    // the integer-indefinite value Int32.MinValue for those and for NaN.
    public static int LegacyInt32(double value) =>
        double.IsFinite(value) && value > -2147483649.0 && value < 2147483648.0 ? (int)value : int.MinValue;

    private static double Strength(double value) =>
        double.IsFinite(value) ? value : throw new CityDevelopmentInvalidStateException("strength");
}
