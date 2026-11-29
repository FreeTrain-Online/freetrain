// ExAV 883cf7d/trunk/core/world/development/DevelopmentAlgorithm.cs
// (DevelopmentAlgorithm.doClock/onStationRemoved and SearchPlan), World.cs
// (the hourly devalgo registration and isOutsideWorld(Cube)), Cube.cs
// (isOnGround, getEntities) and rail/Station.cs (Score*).
// Original authors, LGPL-2.1-or-later.
//
// P7-26: the hourly timer, midnight create/update, SearchPlan.Process phases,
// pickPlace and FitPlace's fit and replacement checks with their no-result
// branches. An accepted fit stops in Build with its plan. P7-27 replaces that
// boundary with the source's same-call removal, build and strength reduction.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public enum CityFit { Misplaced, Rejected, Accepted }

public static class CityDevelopmentSearch
{
    // World.cs: clock.registerRepeated(devalgo.handleClock, TimeLength.fromHours(1)).
    public const long Interval = 60;
    public const int PickAttempts = 4; // pickPlace(4)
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
        var state = hour == 0 ? Midnight(world, graph.State) : Hour(world, graph.State, hour, random[CityDevelopment.RandomStream].Next);
        // The repeated wrapper re-registers after this handler with the next order.
        var next = timer with { Order = clock.NextOrder, DueMinute = checked(timer.DueMinute + timer.Interval) };
        var city = new CityGraph(graph.Profile, state with { DevelopmentCallback = next });
        return new(world.Replace(world.Revision, world.Terrain, world.Spatial.Capture(), world.Voxels, world.Slopes,
            world.SpeedLimits, city: city), before.Accounts);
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
    public static CityState Hour(MixedWorld world, CityState state, int hour, Func<int, int> next)
    {
        if (state.Plans.IsEmpty) return state;
        var pools = CityBuilderPools.For(world.City!.Profile);
        var plans = state.Plans.ToBuilder();
        foreach (var i in Enumerable.Range(0, plans.Count).OrderBy(i => plans[i].StationId))
        {
            var (plan, after) = Process(world, state, plans[i], hour, pools, next);
            plans[i] = plan; state = after;
        }
        return state with { Plans = plans.ToImmutable() };
    }

    // SearchPlan.Process. Only SelectStruct2 (Next(n), land sizes) and Start's
    // pickPlace draw from the saved development stream.
    public static (CitySearchPlan Plan, CityState State) Process(MixedWorld world, CityState state, CitySearchPlan plan, int hour,
        CityBuilderPools pools, Func<int, int> next)
    {
        if (plan.Budget <= 0) return (plan, state);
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
                var window = CityDevelopment.PriceWindow(CityHeat.Value(world, plan.Scanning!.Value), settings);
                plan = plan with { Work = CityDevelopment.Work(pools, window), Phase = CitySearchPhase.SelectStruct2 };
                break;
            case CitySearchPhase.SelectStruct2:
                var selection = CityDevelopment.Select(pools, plan.Work, next);
                if (selection.Outcome == CitySelectionOutcome.End) return (plan with { Phase = CitySearchPhase.End }, state);
                if (selection.Outcome == CitySelectionOutcome.Retry) break;
                var draft = CityDevelopment.Plan(world, state, selection.Builder!, plan.Scanning!.Value, next);
                state = draft.State;
                plan = plan with { Selected = draft.Plan, Phase = CitySearchPhase.FitPlace };
                break;
            case CitySearchPhase.FitPlace:
                var selected = plan.Selected!;
                switch (Fit(world, selected, CityHeat.Value(world, plan.Scanning!.Value)))
                {
                    case CityFit.Misplaced:
                        plan = plan with { Phase = CitySearchPhase.Start };
                        break;
                    case CityFit.Rejected:
                        var penalty = LegacyInt32(Math.Pow(selected.Value, 1.0 / settings.MaximumPricePower));
                        plan = plan with { Strength = Strength(plan.Strength + penalty), Phase = CitySearchPhase.Start };
                        break;
                    default:
                        // P7-27 boundary: nothing is removed, built or charged yet.
                        plan = plan with { Phase = CitySearchPhase.Build };
                        break;
                }
                break;
            case CitySearchPhase.Build:
                break; // the source never processes Build; P7-27 resumes it
            case CitySearchPhase.End:
                plan = plan with { Phase = CitySearchPhase.Start };
                break;
        }
        return (plan, state);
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
            if (!CityDevelopment.Replaceable(world, entity, landPrice)) return CityFit.Rejected;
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
