// Not in ExAV, which draws from one flat list of builders: the owner-requested
// "Balance which buildings appear" rule (CityDevelopmentSettings.BalancedGrowth).
// A design with 72 colours and rotations no longer has 72 chances, the price window
// is wide enough to leave no gaps, fields leave room for buildings, and buildings
// that the land has outgrown make way for new ones.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public static class CityChoice
{
    // Fields and other city land may cover this share of the area around a
    // selected place, counting a whole new average field.
    public const int LandRange = 8, MaximumLandPercent = 10;
    // Fields are not laid on dearer land than this, per cell: the most at which
    // the window below still offers farmland (300,000). Rice fields cost five
    // times as much as farmland and would otherwise turn up in the town centre.
    public const long MaximumFieldLandPrice = 750_000;
    // A design that stands this close is chosen only when there is no other.
    public const int RepeatRange = 6;
    // A place draws buildings that cost between its land price divided by this
    // and its land price times this, per cell.
    public const double PriceRange = 2.5;
    // A building stays until it costs less per cell than the land price divided
    // by this. The step below PriceRange keeps a building that has just gone up
    // from being replaced as soon as its land gains a little value.
    public const double KeepingRange = 3;

    // ---- Designs -------------------------------------------------------------------
    // Colours, rotations and tiles of one design share a contribution ID up to its
    // last part: GenericStructure children end in "-colour:sprite", and the tiles
    // of a land set in "-x,y". A random land belongs with the tiles it mixes.
    public static string Design(string contributionId)
    {
        var dash = contributionId.LastIndexOf('-');
        if (dash <= 0) return contributionId;
        var part = contributionId.AsSpan(dash + 1);
        var separator = part.IndexOfAny(':', ',');
        return separator > 0 && separator < part.Length - 1 && part[..separator].IndexOfAnyExceptInRange('0', '9') < 0 &&
            part[(separator + 1)..].IndexOfAnyExceptInRange('0', '9') < 0 ? contributionId[..dash] : contributionId;
    }
    internal static Dictionary<DefinitionReference, int> Designs(IEnumerable<CityBuilder> builders, IEnumerable<CityGroundDefinition> ground)
    {
        var numbers = new Dictionary<(string, string), int>();
        var designs = new Dictionary<DefinitionReference, int>();
        foreach (var b in builders)
        {
            var key = (b.Reference.PackId, Design(b.Reference.ContributionId));
            if (!numbers.TryGetValue(key, out var number)) numbers.Add(key, number = numbers.Count);
            designs[b.Reference] = number;
        }
        foreach (var mix in ground)
        {
            if (!designs.TryGetValue(mix.Reference, out var own) || mix.Selections.IsDefaultOrEmpty) continue;
            foreach (var tile in mix.Selections)
                if (designs.TryGetValue(tile, out var other) && other != own)
                    foreach (var r in designs.Where(d => d.Value == other).Select(d => d.Key).ToArray()) designs[r] = own;
        }
        return designs;
    }

    // ---- Price window ----------------------------------------------------------------
    // ExAV offers only what costs 100% to 120% of the land price. The V2 prices
    // leave gaps wider than that, such as the one between farmhouses (500,000 a
    // cell) and houses (1,000,000), where nothing could be built.
    public static (long Minimum, long Maximum) PriceWindow(int landValue, CityDevelopmentSettings settings)
    {
        var land = landValue * settings.LandPriceScale;
        return (checked(CityDevelopment.ToInt64(land / PriceRange, "priceWindow") * 10000),
            checked(CityDevelopment.ToInt64(Math.Max(land + 15, land * PriceRange), "priceWindow") * 10000));
    }

    // ---- Replacement -----------------------------------------------------------------
    // What a building must cost per cell to stay on land of this price. A larger
    // replacement factor than the default raises it. ExAV compares the V2 price of
    // a whole building with an unscaled land price, so in practice it replaces nothing.
    public static long KeepingPrice(long landPrice, CityDevelopmentSettings settings) =>
        checked(CityDevelopment.ToInt64(landPrice * settings.LandPriceScale / KeepingRange * (settings.ReplacementFactor / DefaultFactor),
            "replacementThreshold") * 10000);
    private const double DefaultFactor = 2.5; // CityDevelopmentSettings.ReplacementFactor
    // The price per cell of what stands there, all floors included. A building
    // under way, and everything the player owns, stays (CityDevelopment.Replaceable).
    public static long PricePerCell(CityGraph graph, CityStructure structure)
    {
        var d = graph.Profile.Structure(structure.Definition);
        return graph.StructurePrice(structure) / ((long)d.SizeX * d.SizeY);
    }
    // A new building must also cost more per cell than each one it replaces. It
    // may have moved here from cheaper land (CityRoads.Beside).
    public static bool Improves(MixedWorld world, SpatialEntity replaced, CitySelectedPlan plan)
    {
        var graph = world.City!;
        var old = graph.State.Structures.FirstOrDefault(s => s.Id == replaced.Id) is {} s ? PricePerCell(graph, s) : replaced.Value;
        return plan.FinalPrice / ((long)plan.SizeX * plan.SizeY) > old;
    }

    // The indexes of every builder in the window, as first and one past the last.
    // The source searches can miss either end (CityDevelopment.FindFirstIndexOf).
    public static ImmutableArray<int> Work(CityBuilderPools pools, (long Minimum, long Maximum) window) =>
        [Below(pools.StructurePrices, window.Minimum), Below(pools.StructurePrices, checked(window.Maximum + 1)),
         Below(pools.VariablePrices, window.Minimum), Below(pools.VariablePrices, checked(window.Maximum + 1))];
    private static int Below(long[] prices, long price)
    {
        int low = 0, high = prices.Length;
        while (low < high)
        {
            var middle = (low + high) >> 1;
            if (prices[middle] < price) low = middle + 1; else high = middle;
        }
        return low;
    }

    // ---- Selection -------------------------------------------------------------------
    // One draw for the design and one for its variant. A saved search may carry the
    // source's index range, which is a little smaller but valid.
    public static CityBuilder? Select(CityBuilderPools pools, ImmutableArray<int> work, bool land, IReadOnlySet<int> nearby, Func<int, int> next)
    {
        var candidates = Slice(pools.Structures, work[0], work[1]).Where(b => land || b.Kind != CityBuilderKind.Land)
            .Concat(Slice(pools.Variable, work[2], work[3]))
            .GroupBy(b => pools.Design(b.Reference)).ToArray();
        if (candidates.Length == 0) return null;
        var fresh = candidates.Where(g => !nearby.Contains(g.Key)).ToArray();
        if (fresh.Length > 0) candidates = fresh;
        var variants = candidates[next(candidates.Length)].ToArray();
        return variants[next(variants.Length)];
    }
    private static IEnumerable<CityBuilder> Slice(ImmutableArray<CityBuilder> pool, int first, int end)
    {
        for (var i = first; i < Math.Min(end, pool.Length); i++) yield return pool[i];
    }
    public static CityBuilder? Select(MixedWorld world, CityState state, CityBuilderPools pools, CitySearchPlan plan, Func<int, int> next)
    {
        var at = plan.Scanning!.Value;
        var fields = CityHeat.Value(world, at) * state.Settings.LandPriceScale * 10000 <= MaximumFieldLandPrice && AllowsLand(state, at);
        return Select(pools, plan.Work, fields, Nearby(state, pools, at), next);
    }

    private static bool Within(Location a, Location b, int range) => Math.Abs(a.X - b.X) <= range && Math.Abs(a.Y - b.Y) <= range;
    // The player's own land counts too: it covers the same ground.
    public static bool AllowsLand(CityState state, Location at)
    {
        const int side = 2 * LandRange + 1, field = CityDevelopment.LandAverageSize * CityDevelopment.LandAverageSize;
        return 100 * (state.Ground.Count(g => Within(g.Location, at, LandRange)) + field) <= MaximumLandPercent * side * side;
    }
    private static HashSet<int> Nearby(CityState state, CityBuilderPools pools, Location at) =>
        [..state.Structures.Where(s => Within(s.Location, at, RepeatRange)).Select(s => pools.Design(s.Definition))];
}
