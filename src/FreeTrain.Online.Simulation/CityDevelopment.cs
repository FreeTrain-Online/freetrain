// ExAV 883cf7d/trunk/core/world/development/{ULV,ULVFactory,DevelopmentAlgorithm,
// Plan,LandPlan,CommercialStructurePlan,VarHeightBuildingPlan}.cs and the
// SubsidiaryEntity/LandVoxel/ConstructionSite valuation members they read.
// Original authors, LGPL-2.1-or-later.
//
// P7-25 domain only: unused land value (ULV) and its durable cache, candidate
// pools, source index searches, the V2 price window, selection, plan drafting
// and the replacement predicate. CityDevelopmentSearch (P7-26) schedules the
// SearchPlan phases; P7-27 removes replaced owners and builds the selected plan.
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace FreeTrain.Online.Simulation;

public sealed record CityUlv(long LandValue, long EntityValue);

// CITY-D009: source index faults, empty candidate pools and legacy CLR
// out-of-range floating casts are explicit invalid states. Callers reject the
// whole detached candidate; nothing is clamped or substituted.
public sealed class CityDevelopmentInvalidStateException(string reason)
    : InvalidOperationException("Invalid city development state: " + reason)
{
    public string Reason { get; } = reason;
}

// Source ULV.create over one surface cell at a time, in source X-outer/Y-inner
// order. The world-backed reader and the literal fixtures share this engine.
public sealed class CityUlvTraversal
{
    private readonly int level;
    private readonly HashSet<long> entities = [];
    private long land, entity;
    public bool Rejected { get; private set; }
    public CityUlvTraversal(int level, int waterLevel)
    {
        this.level = level;
        Rejected = level < waterLevel; // underwater surfaces never sample a cell
    }
    // Land is read only after the cell passes its ground and ownership checks.
    public bool Visit(int groundLevel, long? entityId, bool owned, long entityValue, Func<long> landValue)
    {
        if (Rejected) return false;
        if (groundLevel != level || entityId != null && owned) { Rejected = true; return false; }
        if (entityId is {} id && entities.Add(id))
        {
            if (entityValue < 0) throw new CityDevelopmentInvalidStateException("negativeEntityValue");
            entity = checked(entity + entityValue);
        }
        var value = landValue();
        if (value < 0) throw new CityDevelopmentInvalidStateException("negativeLandValue");
        land = checked(land + value);
        return true;
    }
    public CityUlv? Result => Rejected ? null : new(land, entity);
}

public enum CityBuilderKind { Fixed, Land, Variable }
public sealed record CityBuilder(DefinitionReference Reference, CityBuilderKind Kind, long PricePerArea, long Price);

// DevelopmentAlgorithm's static pools: commercial plus land builders in one
// pool, variable-height buildings in the other. `computerCannotBuild` is the
// element's presence (CityContentBinding). Source ArrayList.Sort is unstable;
// CITY-D007 orders equal prices by contribution identity.
public sealed class CityBuilderPools
{
    private static readonly ConditionalWeakTable<CityProfile, CityBuilderPools> Cache = new();
    public ImmutableArray<CityBuilder> Structures { get; }
    public ImmutableArray<CityBuilder> Variable { get; }
    private CityBuilderPools(IEnumerable<CityStructureDefinition> structureDefinitions, IEnumerable<CityGroundDefinition> groundDefinitions)
    {
        var structureList = structureDefinitions.ToArray();
        var structures = structureList.Where(d => !d.ComputerCannotBuild && d.Kind == CityStructureKind.Fixed)
            .Select(d => new CityBuilder(d.Reference, CityBuilderKind.Fixed, d.PricePerArea, d.UnitPrice))
            .Concat(groundDefinitions.Where(d => !d.ComputerCannotBuild)
                .Select(d => new CityBuilder(d.Reference, CityBuilderKind.Land, d.Price, d.Price)));
        var variable = structureList.Where(d => !d.ComputerCannotBuild && d.Kind == CityStructureKind.Variable)
            .Select(d => new CityBuilder(d.Reference, CityBuilderKind.Variable, d.PricePerArea, d.UnitPrice));
        Structures = Sort(structures); Variable = Sort(variable);
        // A composed profile pools tens of thousands of builders; index them once.
        StructurePrices = [.. Structures.Select(b => b.PricePerArea)];
        VariablePrices = [.. Variable.Select(b => b.PricePerArea)];
        builders = Structures.Concat(Variable).GroupBy(b => b.Reference).Where(g => g.Count() == 1)
            .ToFrozenDictionary(g => g.Key, g => g.Single());
        designs = CityChoice.Designs(Structures.Concat(Variable), groundDefinitions).ToFrozenDictionary();
    }
    internal long[] StructurePrices { get; }
    internal long[] VariablePrices { get; }
    private readonly FrozenDictionary<DefinitionReference, CityBuilder> builders;
    private readonly FrozenDictionary<DefinitionReference, int> designs;
    // Not ExAV: the number of the design a builder is a variant of, or -1 for a
    // definition the city never builds (CityChoice).
    public int Design(DefinitionReference reference) => designs.GetValueOrDefault(reference, -1);
    private static ImmutableArray<CityBuilder> Sort(IEnumerable<CityBuilder> pool) => [..pool.OrderBy(b => b.PricePerArea)
        .ThenBy(b => b.Reference.PackId, StringComparer.Ordinal).ThenBy(b => b.Reference.ContributionId, StringComparer.Ordinal)];
    public static CityBuilderPools For(CityProfile profile) => Cache.GetValue(profile, static p => new(p.Structures, p.Ground));
    // Uncached pools over loose definitions (authoring reports across one or more packs).
    public static CityBuilderPools From(IEnumerable<CityStructureDefinition> structures, IEnumerable<CityGroundDefinition> ground) =>
        new(structures, ground);
    public CityBuilder Builder(DefinitionReference reference) =>
        builders.GetValueOrDefault(reference) ?? throw new CityDevelopmentInvalidStateException("unavailableCandidate");
}

public enum CitySelectionOutcome { End, Retry, Selected }
public sealed record CitySelection(CitySelectionOutcome Outcome, CityBuilder? Builder = null);
public sealed record CityGrowth(double Strength, int Budget);
public sealed record CityPlanDraft(CitySelectedPlan Plan, CityUlv? Ulv, CityState State);
public enum CityReplacementKind { Subsidiary, Land, Other }

public static class CityDevelopment
{
    public const int LandAverageSize = 4, LandFlexSize = 2; // source const F_LandAveSize/F_LandFlexSize
    // Bounded like every other saved city row array (CityWire limits).
    public const int MaximumCachedSurfaces = NormalRailwayConstruction.MaximumRailwayVoxels;
    // CITY-D008: the source static Random becomes the named saved world stream.
    public const string RandomStream = "development";

    // ---- ULV and ULVFactory --------------------------------------------------
    // A surface cell outside the world has source ground level 0. Above level 0
    // that is the source null. At level 0 the source would sample an
    // OutOfWorldVoxel and heat outside retained storage (padding or a fault);
    // the port returns the same uncached null. No selection reads ULV, and
    // FitPlace's isOutsideWorld rejects that plan before any removal.
    public static CityUlv? Ulv(MixedWorld world, Location corner, int sizeX, int sizeY)
    {
        if (sizeX < 1 || sizeY < 1) throw new CityDevelopmentInvalidStateException("ulvExtent");
        var terrain = world.Terrain;
        var traversal = new CityUlvTraversal(corner.Z, terrain.WaterLevel);
        if (traversal.Rejected) return null;
        var end = new Cube(corner, sizeX, sizeY, 0).End;
        for (var x = corner.X; x < end.X; x++)
            for (var y = corner.Y; y < end.Y; y++)
            {
                var p = new Location(x, y, corner.Z);
                if (!terrain.Space.ContainsHorizontal(p)) return null;
                var storage = terrain.Space.ToStorage(p);
                var ground = terrain.Cell(storage.H, storage.V).Ground;
                var e = ground == corner.Z ? world.Spatial.At(p).Entity : null;
                if (!traversal.Visit(ground, e?.Id, e?.Owned == true, e?.Value ?? 0, () => CityHeat.Value(world, p)))
                    return null;
            }
        return traversal.Result;
    }

    // CITY-D006: a non-null sample is durable and never refreshed; a null
    // result is not stored, so the next request recomputes it.
    public static (CityUlv? Ulv, CityState State) CachedUlv(MixedWorld world, CityState state, Location corner, int sizeX, int sizeY) =>
        CachedUlv(state, corner, sizeX, sizeY, () => Ulv(world, corner, sizeX, sizeY));
    public static (CityUlv? Ulv, CityState State) CachedUlv(CityState state, Location corner, int sizeX, int sizeY, Func<CityUlv?> sample)
    {
        foreach (var c in state.LandCache)
            if (c.Corner == corner && c.SizeX == sizeX && c.SizeY == sizeY) return (new(c.LandValue, c.EntityValue), state);
        var ulv = sample();
        if (ulv == null) return (null, state);
        // ExAV's dictionary is unbounded. A full one keeps what it has, and other
        // surfaces are measured anew each time; failing here would stop the clock for good.
        if (state.LandCache.Length >= MaximumCachedSurfaces) return (ulv, state);
        return (ulv, state with { LandCache = state.LandCache.Add(new(corner, sizeX, sizeY, ulv.LandValue, ulv.EntityValue)) });
    }

    // ---- Station scores (SearchPlan.Update) and SelectStruct1 ---------------
    public static CityGrowth Growth(StationBuilding station, CityDevelopmentSettings settings) =>
        Growth(station.Imports.LastWeekPerDay, station.Exports.LastWeekPerDay, station.Trains.LastWeekPerDay, settings);
    public static CityGrowth Growth(double imported, double exported, double trains, CityDevelopmentSettings settings)
    {
        var strength = imported + exported * 0.1;
        strength *= settings.StrengthDiffusion;
        if (!double.IsFinite(strength)) throw new CityDevelopmentInvalidStateException("strength");
        return new(strength, ToInt32(trains, "budget"));
    }

    // pickPlace amplitude: base + trunc(pow(land, power) * scale).
    public static int SearchAmplitude(int landPrice, CityDevelopmentSettings settings) =>
        checked(settings.PopulationBase + ToInt32(Math.Pow(landPrice, settings.PopulationPower) * settings.PopulationScale, "amplitude"));

    // 2010.05.04 V2 plugin prices: both bounds are multiplied by 10000 after
    // the commented strength cap. Casts follow source operand types.
    public static (long Minimum, long Maximum) PriceWindow(int landValue, CityDevelopmentSettings settings)
    {
        var minimum = ToInt64(landValue * settings.LandPriceScale, "priceWindow");
        var maximum = Math.Max(checked(minimum + 15), ToInt32(minimum * 1.2, "priceWindow"));
        return (checked(minimum * 10000), checked(maximum * 10000));
    }

    public static ImmutableArray<int> Work(CityBuilderPools pools, (long Minimum, long Maximum) window) =>
        Work(pools.StructurePrices, pools.VariablePrices, window);
    // Source evaluation order: both structure searches, then both variable ones.
    public static ImmutableArray<int> Work(IReadOnlyList<long> structures, IReadOnlyList<long> variable, (long Minimum, long Maximum) window) =>
        [FindFirstIndexOf(structures, window.Minimum), FindLastIndexOf(structures, window.Maximum),
         FindFirstIndexOf(variable, window.Minimum), FindLastIndexOf(variable, window.Maximum)];

    // Exact source halving searches: they may return one past the end, and
    // last-first counts later exclude the last match. No bisect correction.
    public static int FindFirstIndexOf(IReadOnlyList<long> pricesPerArea, long price)
    {
        var count = Pool(pricesPerArea);
        int n = count >> 1, p = n;
        do
        {
            n = (n + 1) >> 1;
            p = pricesPerArea[p] >= price ? Math.Max(0, p - n) : Math.Min(count - 1, p + n);
        } while (n > 1);
        if (price > pricesPerArea[p]) p++;
        return p;
    }
    public static int FindLastIndexOf(IReadOnlyList<long> pricesPerArea, long price)
    {
        var count = Pool(pricesPerArea);
        int n = count >> 1, p = n;
        do
        {
            n = (n + 1) >> 1;
            p = pricesPerArea[p] <= price ? Math.Min(count - 1, p + n) : Math.Max(0, p - n);
        } while (n > 1);
        var next = Math.Min(count - 1, p + 1);
        if (price == pricesPerArea[next]) p = next;
        return p;
    }
    private static int Pool(IReadOnlyList<long> prices) =>
        prices.Count == 0 ? throw new CityDevelopmentInvalidStateException("emptyCandidatePool") : prices.Count;

    // ---- SelectStruct2 --------------------------------------------------------
    // n<=0 ends without a draw. The source's `r-n1<work[3]` upper-bound guard
    // is kept verbatim; its retry branch leaves the phase unchanged.
    public static CitySelection Select(CityBuilderPools pools, ImmutableArray<int> work, RandomStreams random) =>
        Select(pools, work, random[RandomStream].Next);
    public static CitySelection Select(CityBuilderPools pools, ImmutableArray<int> work, Func<int, int> next)
    {
        var (outcome, variable, index) = SelectIndex(work, next);
        return outcome != CitySelectionOutcome.Selected ? new(outcome)
            : new(outcome, At(variable ? pools.Variable : pools.Structures, index));
    }
    public static (CitySelectionOutcome Outcome, bool Variable, int Index) SelectIndex(ImmutableArray<int> work, Func<int, int> next)
    {
        if (work.IsDefault || work.Length != 4) throw new CityDevelopmentInvalidStateException("work");
        var n1 = checked(work[1] - work[0]); var n2 = checked(work[3] - work[2]); var n = checked(n1 + n2);
        if (n <= 0) return (CitySelectionOutcome.End, false, -1);
        int r;
        do r = next(n); while (r == n);
        if (r < n1) return (CitySelectionOutcome.Selected, false, checked(work[0] + r));
        if (r - n1 < work[3]) return (CitySelectionOutcome.Selected, true, checked(work[2] + r - n1));
        return (CitySelectionOutcome.Retry, false, -1);
    }
    private static CityBuilder At(ImmutableArray<CityBuilder> pool, int index) =>
        index >= 0 && index < pool.Length ? pool[index] : throw new CityDevelopmentInvalidStateException("candidateIndex");

    // ---- GetPlan ---------------------------------------------------------------
    // The plan constructor's ULVFactory.create populates the durable cache.
    // finalPrice drives strength reduction; LandPlan.value stays price*4.
    public static CityPlanDraft Plan(MixedWorld world, CityState state, CityBuilder builder, Location scanning, RandomStreams random) =>
        Plan(world, state, builder, scanning, random[RandomStream].Next);
    public static CityPlanDraft Plan(MixedWorld world, CityState state, CityBuilder builder, Location scanning, Func<int, int> next)
    {
        var profile = (world.City ?? throw new CityConsumerUnavailableException("development")).Profile;
        int sizeX, sizeY, minimum = 1, maximum = 1; long price;
        IEnumerable<(long, long)> entities = [];
        if (builder.Kind == CityBuilderKind.Land)
        {
            price = profile.GroundDefinition(builder.Reference).Price;
            sizeX = Rand(next, LandAverageSize, LandFlexSize);
            sizeY = Rand(next, LandAverageSize, LandFlexSize);
        }
        else
        {
            var d = profile.Structure(builder.Reference);
            if (d.Kind != (builder.Kind == CityBuilderKind.Fixed ? CityStructureKind.Fixed : CityStructureKind.Variable))
                throw new CityDevelopmentInvalidStateException("candidateKind");
            (sizeX, sizeY, minimum, maximum, price) = (d.SizeX, d.SizeY, d.MinimumHeight, d.MaximumHeight, d.UnitPrice);
            if (builder.Kind == CityBuilderKind.Variable)
                entities = world.Spatial.Intersecting(new Cube(scanning, sizeX, sizeY, minimum)).Select(e => (e.Id, e.Value));
        }
        var values = Values(builder.Kind, price, sizeX, sizeY, minimum, maximum, entities);
        var (ulv, cached) = CachedUlv(world, state, scanning, sizeX, sizeY);
        return new(new(builder.Reference, scanning, sizeX, sizeY, values.Height, values.Value, values.FinalPrice), ulv, cached);
    }
    // Plan.value, GetPlan's finalPrice and the variable height for one candidate.
    public static (int Height, long Value, long FinalPrice, long UniqueCost) Values(CityBuilderKind kind, long price, int sizeX, int sizeY,
        int minimumHeight, int maximumHeight, IEnumerable<(long Id, long Value)> entities)
    {
        switch (kind)
        {
            case CityBuilderKind.Land: return (1, checked(price * 4), checked(checked(price * sizeX) * sizeY), 0);
            case CityBuilderKind.Fixed: return (minimumHeight, price, price, 0);
            default:
                var (height, total, cost) = VariableHeight(price, minimumHeight, maximumHeight, entities);
                return (height, total, total, cost);
        }
    }
    // Source Rand(ave,amp) = ave + Next(amp) - Next(amp), left draw first.
    public static int Rand(Func<int, int> next, int average, int amplitude)
    {
        var a = next(amplitude); var b = next(amplitude);
        return checked(average + a - b);
    }
    // Grow from minimum height until unitPrice*height covers the unique
    // replacement cost in the minimum-height cube, capped at maximum height.
    public static (int Height, long Price, long UniqueCost) VariableHeight(long unitPrice, int minimumHeight, int maximumHeight,
        IEnumerable<(long Id, long Value)> entities)
    {
        var seen = new HashSet<long>(); long cost = 0;
        foreach (var (id, value) in entities)
            if (seen.Add(id)) cost = checked(cost + value);
        var height = minimumHeight; var price = checked(unitPrice * height);
        while (price < cost && height < maximumHeight) { price = checked(price + unitPrice); height++; }
        return (height, price, cost);
    }

    // ---- IsReplaceable ---------------------------------------------------------
    // comPrice is scaled before any ownership test, as in the source.
    public static long ReplacementThreshold(long landPrice, CityDevelopmentSettings settings) =>
        ToInt64(landPrice * settings.ReplacementFactor, "replacementThreshold");
    public static bool Replaceable(CityReplacementKind kind, bool owned, bool constructionSite, long structurePrice,
        long totalLandPrice, long entityValue, long threshold)
    {
        if (owned || constructionSite) return false;
        return kind switch
        {
            CityReplacementKind.Subsidiary => structurePrice < threshold || structurePrice < totalLandPrice,
            CityReplacementKind.Land => entityValue <= threshold,
            _ => true,
        };
    }
    // SubsidiaryEntity: completed fixed/variable/half owners, with their LIVE
    // centre-sampled land price (not the stored repricing snapshot). LandVoxel:
    // realized city ground and creeks. ConstructionSite: city sites and P4
    // stationary railway sites. Everything else uses the plain branch.
    public static bool Replaceable(MixedWorld world, SpatialEntity entity, long landPrice)
    {
        var graph = world.City ?? throw new CityConsumerUnavailableException("development");
        var threshold = ReplacementThreshold(landPrice, graph.State.Settings);
        var structure = graph.State.Structures.FirstOrDefault(s => s.Id == entity.Id);
        var site = structure != null ? !structure.Construction.IsEmpty : world.At(entity.Anchor) is {Construction: not null} v && v.OwnerId == entity.Id;
        var kind = structure != null ? CityReplacementKind.Subsidiary :
            graph.State.Ground.Any(g => g.Id == entity.Id) || world.Terrain.OccupantAt(entity.Anchor) is {Kind: TerrainOccupantKind.Creek} c && c.EntityId == entity.Id
                ? CityReplacementKind.Land : CityReplacementKind.Other;
        if (entity.Owned || site) return false;
        // Not ExAV: outgrown buildings and fields make way (CityChoice).
        if (graph.State.Settings.BalancedGrowth && kind != CityReplacementKind.Other)
        {
            var keeping = CityChoice.KeepingPrice(landPrice, graph.State.Settings);
            return structure != null ? CityChoice.PricePerCell(graph, structure) < keeping : entity.Value < keeping;
        }
        return kind == CityReplacementKind.Subsidiary
            ? Replaceable(kind, false, false, graph.StructurePrice(structure!), CityHeat.TotalLandValue(world, structure!), entity.Value, threshold)
            : Replaceable(kind, false, false, 0, 0, entity.Value, threshold);
    }

    // C# conversions of in-range doubles truncate toward zero like the CLR;
    // out-of-range and nonfinite casts have no portable source result.
    internal static long ToInt64(double value, string reason) =>
        double.IsFinite(value) && value >= -9223372036854775808.0 && value < 9223372036854775808.0
            ? (long)value : throw new CityDevelopmentInvalidStateException(reason);
    private static int ToInt32(double value, string reason) =>
        double.IsFinite(value) && value > -2147483649.0 && value < 2147483648.0
            ? (int)value : throw new CityDevelopmentInvalidStateException(reason);
}
