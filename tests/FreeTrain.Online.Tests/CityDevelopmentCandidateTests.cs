using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P7-25: ULV, candidate eligibility and replacement rules. Literal P7-02
// fixtures run through the same production kernels as the world-backed
// readers; world witnesses use real terrain, heat, owners and bundled content.
public class CityDevelopmentCandidateTests
{
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile Profile => Rail.City!;
    static readonly Location P = new(14, 12, 2);

    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spatial/city-fixtures.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument doc, string group) =>
        doc.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();
    static long[] Longs(JsonElement a) => [..a.EnumerateArray().Select(v => v.GetInt64())];

    static TerrainWorld Terrain(int water = 1, int ground = 2, Func<Location, bool>? raised = null)
    {
        var t = new TerrainWorld(TerrainProfiles.Bundled, "ULV", new(40, 32, 16), water,
            Enumerable.Repeat(new TerrainCell(ground), 40 * 32), new(1, []), []);
        if (raised == null) return t;
        var cells = t.Cells.ToBuilder();
        for (var h = 0; h < 40; h++) for (var v = 0; v < 32; v++)
            if (raised(t.Space.ToLocation(new(h, v, ground)))) cells[v * 40 + h] = new TerrainCell(ground + 1, TerrainSurface.Cut);
        return new(t.Profile, t.Name, new(40, 32, 16), water, cells.ToImmutable(), new(1, []), []);
    }
    // Uniform heat: q=1 gives land value 10, q=11 gives 20, q=100 gives 30.
    static CityState Empty(TerrainWorld terrain, float q = 1)
    {
        var state = CityGraph.Empty(Profile, terrain.Space).State;
        return state with { Heat = state.Heat with { Q = [..state.Heat.Q.Select(_ => q)] } };
    }
    static MixedWorld World(TerrainWorld terrain, CityState state, IEnumerable<SpatialEntity>? extra = null, IEnumerable<RailwayVoxel>? voxels = null)
    {
        var graph = new CityGraph(Profile, state);
        var entities = graph.Identities.Select(i => graph.SpatialOwner(i.Id)).Concat(extra ?? []).ToArray();
        return CityStateTests.World(state, MixedWorld.FromTerrain(Rail, terrain), entities, voxels);
    }
    static CityStructureDefinition Fixed(int x, int y) => Profile.Structures.First(d => d.Kind == CityStructureKind.Fixed &&
        d.SizeX == x && d.SizeY == y && d.MinimumHeight == 1 && !d.ComputerCannotBuild);
    static CityStructure Completed(long id, CityStructureDefinition d, Location at, long market, bool owned = false, int? height = null) =>
        new(id, 0, d.Reference, at, height ?? d.MinimumHeight, owned, new(market, 0), [], []);
    static CityStructure Site(long id, CityStructureDefinition d, Location at) =>
        new(id, 0, d.Reference, at, d.MinimumHeight, false, null, [], [..d.Footprint(d.MinimumHeight).Members.Select(m =>
            new CityConstructionVoxel(m.Offset, new(), new(id, id, GameTime.StartMinute + 40, CityHandlers.Construction(id, m.Offset), 0)))]);
    static CityState With(CityState state, CityStructure[] structures, CityGround[]? ground = null, CityProperty[]? properties = null)
    {
        ground ??= [];
        var producers = structures.Where(s => s.Construction.IsEmpty && Profile.Structure(s.Definition).Population != null)
            .Select(s => new CityProducer(s.Id, s.Definition, s.Height))
            .Concat(ground.Where(g => Profile.GroundDefinition(g.Definition).Population != null).Select(g => new CityProducer(g.Id, g.Definition, 1)));
        return state with { Structures = [..structures], Ground = [..ground], Properties = [..properties ?? []], Producers = [..producers] };
    }
    static CityGroundDefinition StaticLand => Profile.Ground.First(d => d.Handler == "land-0d" && !d.ComputerCannotBuild);

    static Func<int, int> Script(IEnumerable<int> values, List<(int Bound, int Value)> draws)
    {
        var queue = new Queue<int>(values);
        return bound => { var v = queue.Dequeue(); Assert.InRange(v, 0, bound - 1); draws.Add((bound, v)); return v; };
    }

    // ---- Literal fixtures ------------------------------------------------------

    static CityUlv? Traverse(JsonElement input)
    {
        var t = new CityUlvTraversal(input.GetProperty("z").GetInt32(), input.GetProperty("water").GetInt32());
        foreach (var cell in input.GetProperty("cells").EnumerateArray())
        {
            long? id = cell.GetProperty("entity").GetString() is {} name ? name[0] : null;
            if (!t.Visit(cell.GetProperty("ground").GetInt32(), id, cell.GetProperty("owned").GetBoolean(),
                    cell.GetProperty("value").GetInt64(), () => cell.GetProperty("land").GetInt64())) break;
        }
        return t.Result;
    }
    static void Equal(JsonElement expected, CityUlv? actual)
    {
        if (expected.ValueKind == JsonValueKind.Null) { Assert.Null(actual); return; }
        Assert.Equal(new CityUlv(expected.GetProperty("landValue").GetInt64(), expected.GetProperty("entityValue").GetInt64()), actual);
    }

    [Fact]
    public void Five_ULV_and_two_cache_vectors_share_the_production_traversal_and_durable_cache()
    {
        using var doc = Fixtures(); var count = 0;
        foreach (var row in Cases(doc, "ulv")) { Equal(row.GetProperty("expected").GetProperty("result"), Traverse(row.GetProperty("input"))); count++; }
        Assert.Equal(5, count);
        var empty = Empty(Terrain());
        foreach (var row in Cases(doc, "ulvCache"))
        {
            var state = empty; var trace = row.GetProperty("expected").GetProperty("trace").EnumerateArray().ToArray(); var i = 0;
            foreach (var input in row.GetProperty("input").GetProperty("states").EnumerateArray())
            {
                (var ulv, state) = CityDevelopment.CachedUlv(state, P, 2, 2, () => Traverse(input));
                Equal(trace[i++], ulv);
                // Only non-null samples are stored; nulls retry.
                Assert.Equal(ulv == null ? 0 : 1, state.LandCache.Length);
            }
            count++;
        }
        Assert.Equal(7, count);
    }

    [Fact]
    public void Eight_index_vectors_use_source_halving_searches_counts_and_draws_without_corrections()
    {
        using var doc = Fixtures(); var count = 0;
        foreach (var row in Cases(doc, "candidateIndexes"))
        {
            var input = row.GetProperty("input"); var expected = row.GetProperty("expected");
            var structures = Longs(input.GetProperty("fixed")); var variable = Longs(input.GetProperty("variable"));
            var window = input.GetProperty("window"); var (min, max) = (window[0].GetInt64(), window[1].GetInt64());
            var work = expected.GetProperty("work").EnumerateArray().ToArray();
            int? Index(Func<int> search)
            {
                try { return search(); }
                catch (CityDevelopmentInvalidStateException e) { Assert.Equal("emptyCandidatePool", e.Reason); return null; }
            }
            int?[] actual = [Index(() => CityDevelopment.FindFirstIndexOf(structures, min)), Index(() => CityDevelopment.FindLastIndexOf(structures, max)),
                Index(() => CityDevelopment.FindFirstIndexOf(variable, min)), Index(() => CityDevelopment.FindLastIndexOf(variable, max))];
            Assert.Equal(work.Select(w => w.ValueKind == JsonValueKind.String ? (int?)null : w.GetInt32()), actual);
            var draws = new List<(int, int)>();
            var outcome = expected.GetProperty("outcome").GetString()!;
            if (outcome == "invalid-state")
            {
                Assert.Equal("emptyCandidatePool", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
                    CityDevelopment.Work(structures, variable, (min, max))).Reason);
            }
            else
            {
                var w = CityDevelopment.Work(structures, variable, (min, max));
                Assert.Equal(actual.Select(a => a!.Value), w);
                var draw = input.GetProperty("draw");
                var (kind, pool, index) = CityDevelopment.SelectIndex(w, Script(draw.ValueKind == JsonValueKind.Null ? [] : [draw.GetInt32()], draws));
                Assert.Equal(outcome, kind == CitySelectionOutcome.End ? "End" : (pool ? "variable:" : "fixed:") + index);
            }
            Assert.Equal(expected.GetProperty("selectionDraws").EnumerateArray().Select(d =>
            {
                Assert.Equal(CityDevelopment.RandomStream, d.GetProperty("stream").GetString());
                return (d.GetProperty("bound").GetInt32(), d.GetProperty("value").GetInt32());
            }), draws);
            count++;
        }
        Assert.Equal(8, count);
        Assert.Contains(CityDevelopment.RandomStream, RandomStreams.Ids);
    }

    [Fact]
    public void Eight_replacement_vectors_keep_strict_subsidiary_and_inclusive_land_thresholds()
    {
        using var doc = Fixtures(); var count = 0;
        foreach (var row in Cases(doc, "replacement"))
        {
            var i = row.GetProperty("input"); var e = row.GetProperty("expected");
            var threshold = CityDevelopment.ReplacementThreshold(i.GetProperty("land").GetInt64(), new());
            Assert.Equal(e.GetProperty("threshold").GetInt64(), threshold);
            var kind = i.GetProperty("kind").GetString() switch
            {
                "subsidiary" => CityReplacementKind.Subsidiary, "land" => CityReplacementKind.Land, _ => CityReplacementKind.Other,
            };
            Assert.Equal(e.GetProperty("replaceable").GetBoolean(), CityDevelopment.Replaceable(kind, i.GetProperty("owned").GetBoolean(),
                i.GetProperty("construction").GetBoolean(), i.GetProperty("structure").GetInt64(), i.GetProperty("totalLand").GetInt64(),
                i.GetProperty("value").GetInt64(), threshold));
            count++;
        }
        Assert.Equal(8, count);
    }

    [Fact]
    public void Three_growth_vectors_bind_strength_budget_V2_window_and_search_amplitude()
    {
        using var doc = Fixtures(); var count = 0;
        foreach (var row in Cases(doc, "growth"))
        {
            var i = row.GetProperty("input"); var e = row.GetProperty("expected");
            var settings = new CityDevelopmentSettings(LandPriceScale: i.GetProperty("scale").GetDouble(),
                PopulationPower: i.GetProperty("ampPower").GetDouble(), PopulationScale: i.GetProperty("ampScale").GetDouble());
            var growth = CityDevelopment.Growth(i.GetProperty("imported").GetDouble(), i.GetProperty("exported").GetDouble(),
                i.GetProperty("trains").GetDouble(), settings);
            Assert.Equal(e.GetProperty("strength").GetDouble(), growth.Strength);
            Assert.Equal(e.GetProperty("budget").GetInt32(), growth.Budget);
            var land = i.GetProperty("land").GetInt32();
            var window = CityDevelopment.PriceWindow(land, settings);
            Assert.Equal(Longs(e.GetProperty("priceWindow")), new[] { window.Minimum, window.Maximum });
            Assert.Equal(e.GetProperty("amp").GetInt32(), CityDevelopment.SearchAmplitude(land, settings));
            count++;
        }
        Assert.Equal(3, count);
    }

    [Fact]
    public void Six_plan_vectors_and_land_size_draws_bind_value_final_price_and_variable_height()
    {
        using var doc = Fixtures(); var count = 0;
        foreach (var row in Cases(doc, "plans"))
        {
            var i = row.GetProperty("input"); var e = row.GetProperty("expected");
            var kind = i.GetProperty("kind").GetString() switch { "land" => CityBuilderKind.Land, "fixed" => CityBuilderKind.Fixed, _ => CityBuilderKind.Variable };
            var size = i.GetProperty("size");
            var entities = i.GetProperty("entities").EnumerateArray().Select(x => ((long)x.GetProperty("id").GetString()![0], x.GetProperty("value").GetInt64()));
            var v = CityDevelopment.Values(kind, i.GetProperty("price").GetInt64(), size[0].GetInt32(), size[1].GetInt32(),
                i.GetProperty("minHeight").GetInt32(), i.GetProperty("maxHeight").GetInt32(), entities);
            Assert.Equal(e.GetProperty("height").GetInt32(), v.Height);
            Assert.Equal(e.GetProperty("planValue").GetInt64(), v.Value);
            Assert.Equal(e.GetProperty("finalPrice").GetInt64(), v.FinalPrice);
            Assert.Equal(e.GetProperty("uniqueReplacementValue").GetInt64(), v.UniqueCost);
            Assert.Equal(e.GetProperty("cube").EnumerateArray().Select(n => n.GetInt32()),
                new[] { size[0].GetInt32(), size[1].GetInt32(), kind == CityBuilderKind.Land ? 1 : v.Height });
            count++;
        }
        Assert.Equal(6, count);
        var landSize = Cases(doc, "randomFlows").Single(c => c.GetProperty("id").GetString() == "random-land-size");
        var draws = new List<(int, int)>();
        var next = Script(landSize.GetProperty("input").GetProperty("values").EnumerateArray().Select(v => v.GetInt32()), draws);
        int[] result = [CityDevelopment.Rand(next, CityDevelopment.LandAverageSize, CityDevelopment.LandFlexSize),
            CityDevelopment.Rand(next, CityDevelopment.LandAverageSize, CityDevelopment.LandFlexSize)];
        Assert.Equal(landSize.GetProperty("expected").GetProperty("result").EnumerateArray().Select(v => v.GetInt32()), result);
        Assert.Equal(landSize.GetProperty("expected").GetProperty("random").EnumerateArray()
            .Select(d => (d.GetProperty("bound").GetInt32(), d.GetProperty("value").GetInt32())), draws);
    }

    // Hand-traced source halving: n=2,p=2 -> n=1 -> p=3 (or 1), then only
    // FindLast's trailing equality step reaches index 4. FindFirst stops at 1,
    // not the bisect lower bound 0, so the leftmost equal builder is excluded.
    [Fact]
    public void Source_halving_quirks_keep_trailing_equal_step_and_skip_a_leftmost_duplicate()
    {
        long[] prices = [100, 100, 100, 100, 200];
        Assert.Equal(4, CityDevelopment.FindLastIndexOf(prices, 200));
        Assert.Equal(3, CityDevelopment.FindLastIndexOf(prices, 199));
        Assert.Equal(1, CityDevelopment.FindFirstIndexOf(prices, 100));
        Assert.Equal(4, CityDevelopment.FindFirstIndexOf(prices, 101));
        var work = CityDevelopment.Work(prices, prices, (100, 200));
        Assert.Equal(new[] { 1, 4, 1, 4 }, work);
        var draws = new List<(int, int)>();
        Assert.Equal((CitySelectionOutcome.Selected, true, 3), CityDevelopment.SelectIndex(work, Script([5], draws)));
        Assert.Equal(new (int, int)[] { (6, 5) }, draws);
    }

    // ---- Bundled candidate pools ------------------------------------------------

    [Fact]
    public void Bundled_pools_hold_eligible_commercial_land_and_variable_builders_sorted_with_identity_ties()
    {
        var pools = CityBuilderPools.For(Profile);
        Assert.Same(pools, CityBuilderPools.For(Profile));
        Assert.Equal(87, pools.Structures.Length); Assert.Equal(55, pools.Variable.Length);
        Assert.Equal(58, pools.Structures.Count(b => b.Kind == CityBuilderKind.Fixed));
        var land = pools.Structures.Where(b => b.Kind == CityBuilderKind.Land).Select(b => Profile.GroundDefinition(b.Reference)).ToArray();
        Assert.Equal(new Dictionary<string, int> { ["land-0d"] = 20, ["random-land"] = 5, ["rice"] = 2, ["vinyl"] = 2 },
            land.GroupBy(d => d.Handler).ToDictionary(g => g.Key, g => g.Count()));
        // computerCannotBuild presence excludes eight commercial and every
        // forest/fence/creek/bulldozer builder. Half-voxel, stadium and generic
        // contributions are not CommercialStructure/LandBuilder/VarHeight sources.
        Assert.Equal(8, Profile.Structures.Count(d => d.Kind == CityStructureKind.Fixed && d.ComputerCannotBuild));
        Assert.All(pools.Structures.Concat(pools.Variable), b => Assert.False(Profile.Bindings.Single(x => x.Reference == b.Reference).ComputerCannotBuild));
        Assert.DoesNotContain(pools.Structures.Concat(pools.Variable), b => Profile.Bindings.Single(x => x.Reference == b.Reference).SourceType
            is not ("commercial" or "land" or "varHeightBuilding"));
        Assert.All(pools.Variable, b => Assert.Equal(CityStructureKind.Variable, Profile.Structure(b.Reference).Kind));
        Assert.All(land, d => Assert.Equal(d.Price, pools.Structures.Single(b => b.Reference == d.Reference).PricePerArea));
        foreach (var pool in new[] { pools.Structures, pools.Variable })
            for (var i = 1; i < pool.Length; i++)
            {
                Assert.True(pool[i - 1].PricePerArea <= pool[i].PricePerArea);
                if (pool[i - 1].PricePerArea == pool[i].PricePerArea)
                    Assert.True(string.CompareOrdinal(pool[i - 1].Reference.ContributionId, pool[i].Reference.ContributionId) < 0);
            }
        // Two greenhouses, four large farmhouse facings, then 25 land builders.
        long[] low = [200000, 200000, ..Enumerable.Repeat(250000L, 4), ..Enumerable.Repeat(300000L, 25)];
        Assert.Equal(low, pools.Structures.Take(low.Length).Select(b => b.PricePerArea));
        Assert.Equal(2500000, pools.Variable[0].PricePerArea);
    }

    // Independently traced from the source searches over the bundled sorted
    // price lists. A window is empty when the difference between its upper
    // and lower indexes is zero or negative.
    [Theory]
    [InlineData(0, 0L, 150000L, 0, 0, 0, 0)]
    [InlineData(20, 200000L, 350000L, 0, 30, 0, 0)]
    [InlineData(30, 300000L, 450000L, 6, 30, 0, 0)]
    [InlineData(50, 500000L, 650000L, 31, 38, 0, 0)]
    [InlineData(150, 1500000L, 1800000L, 44, 54, 0, 0)]
    [InlineData(1000, 10000000L, 12000000L, 81, 86, 33, 47)]
    [InlineData(4000, 40000000L, 48000000L, 87, 86, 55, 54)]
    [InlineData(8000, 80000000L, 96000000L, 87, 86, 55, 54)]
    public void Bundled_price_windows_reach_source_work_indexes(int land, long min, long max, int w0, int w1, int w2, int w3)
    {
        var window = CityDevelopment.PriceWindow(land, new());
        Assert.Equal((min, max), window);
        var pools = CityBuilderPools.For(Profile);
        var work = CityDevelopment.Work(pools, window);
        Assert.Equal(new[] { w0, w1, w2, w3 }, work);
        // Every selectable index lies inside the window; no empty-pack fallback exists.
        var n1 = w1 - w0; var n2 = w3 - w2;
        for (var r = 0; r < Math.Max(0, n1 + n2); r++)
        {
            var (outcome, variable, index) = CityDevelopment.SelectIndex(work, _ => r);
            Assert.Equal(CitySelectionOutcome.Selected, outcome);
            var b = (variable ? pools.Variable : pools.Structures)[index];
            Assert.InRange(b.PricePerArea, min, max);
        }
    }

    // ---- EXAV-SCN-022 and ULV world witnesses -----------------------------------

    [Fact]
    public void SCN022_real_2x2_owner_sums_four_cells_once_and_owned_or_water_surfaces_reject()
    {
        var d = Fixed(2, 2); var terrain = Terrain(water: 1);
        var state = With(Empty(terrain), [Completed(1, d, P, 50)]);
        var world = World(terrain, state);
        Assert.Equal(new CityUlv(40, 50), CityDevelopment.Ulv(world, P, 2, 2));
        Assert.Null(CityDevelopment.Ulv(World(terrain, With(Empty(terrain), [Completed(1, d, P, 50, owned: true)])), P, 2, 2));
        var underwater = Terrain(water: 3);
        Assert.Null(CityDevelopment.Ulv(World(underwater, With(Empty(underwater), [Completed(1, d, P, 50)])), P, 2, 2));
        var uneven = Terrain(raised: p => p == P with { X = P.X + 1, Y = P.Y + 1 });
        Assert.Null(CityDevelopment.Ulv(World(uneven, Empty(uneven)), P, 2, 2));
        Assert.Equal(new CityUlv(30, 0), CityDevelopment.Ulv(World(uneven, Empty(uneven)), P, 1, 3));
    }

    [Fact]
    public void Multi_entity_surfaces_sum_live_land_per_cell_count_sites_and_reject_owned_property_or_Traffic()
    {
        var terrain = Terrain(); var d = Fixed(2, 2); var g = StaticLand; var one = Fixed(1, 1);
        var structures = new[] { Completed(1, d, P, 50), Site(4, one, P with { X = P.X + 3 }) };
        var ground = new CityGround[] { new(2, 0, g.Reference, P with { X = P.X + 2 }, false), new(3, 0, g.Reference, new(P.X + 2, P.Y + 1, 2), false) };
        // Land 10 per cell for eight cells; 2x2 value once, two separate ground
        // owners, and an unowned construction site worth zero.
        var world = World(terrain, With(Empty(terrain), structures, ground));
        Assert.Equal(new CityUlv(80, checked(50 + 2 * g.Price)), CityDevelopment.Ulv(world, P, 4, 2));
        Assert.Equal(new CityUlv(160, checked(50 + 2 * g.Price)), CityDevelopment.Ulv(World(terrain, With(Empty(terrain, 11), structures, ground)), P, 4, 2));
        // A purchased parcel and Traffic are owned and protect the whole surface.
        var parcel = World(terrain, With(Empty(terrain), structures, ground, [new(5, 0, new(P.X + 3, P.Y + 1, 2))]));
        Assert.Null(CityDevelopment.Ulv(parcel, P, 4, 2));
        Assert.Equal(new CityUlv(60, checked(50 + 2 * g.Price)), CityDevelopment.Ulv(parcel, P, 3, 2));
        var r = new Location(P.X + 3, P.Y + 1, 2);
        var road = new RailwayVoxel(r, 6, RailwayVoxelKind.Traffic, new(Road: new(Profile.Roads[0].Reference, CityRoadDefinition.Edges(5))));
        var traffic = new SpatialEntity(6, 0, Rail.TrafficOwner, r, Footprint.Box(new(new(0, 0, 0), 1, 1, 1), true), true, false, 0);
        Assert.Null(CityDevelopment.Ulv(World(terrain, With(Empty(terrain), structures, ground), [traffic], [road]), P, 4, 2));
    }

    [Fact]
    public void Out_of_world_surfaces_return_uncached_null_including_the_level_zero_adaptation()
    {
        foreach (var (water, level) in new[] { (1, 2), (0, 0) })
        {
            var terrain = Terrain(water: water, ground: level);
            var edge = Enumerable.Range(0, 200).Select(x => new Location(x, 12, level)).Last(p => terrain.Space.ContainsHorizontal(p));
            Assert.False(terrain.Space.ContainsHorizontal(edge with { X = edge.X + 1 }));
            var state = Empty(terrain); var world = World(terrain, state);
            Assert.Equal(new CityUlv(10, 0), CityDevelopment.Ulv(world, edge, 1, 1));
            Assert.Null(CityDevelopment.Ulv(world, edge, 2, 1));
            var (ulv, after) = CityDevelopment.CachedUlv(world, state, edge, 2, 1);
            Assert.Null(ulv); Assert.Same(state, after);
            Assert.Null(CityDevelopment.Ulv(world, new Location(-500, -500, level), 1, 1));
        }
    }

    [Fact]
    public void Non_null_ULV_samples_stay_stale_through_repricing_and_save_reopen_while_nulls_retry()
    {
        var s = LandTradingTests.Empty(1); var d = Fixed(2, 2);
        var city = s.World.City!.State;
        city = With(city with { Heat = city.Heat with { Q = [..city.Heat.Q.Select(_ => 1f)] } }, [Completed(1, d, P, 50)]);
        s = LandTradingTests.With(s, city);
        var (ulv, cached) = CityDevelopment.CachedUlv(s.World, s.World.City!.State, P, 2, 2);
        Assert.Equal(new CityUlv(40, 50), ulv);
        // Live owners and heat change; the durable snapshot does not.
        var changed = With(cached with { Heat = cached.Heat with { Q = [..cached.Heat.Q.Select(_ => 11f)] } }, [Completed(1, d, P, 90) with { Revision = 1 }]);
        s = LandTradingTests.With(s, changed);
        Assert.Equal(new CityUlv(80, 90), CityDevelopment.Ulv(s.World, P, 2, 2));
        Assert.Equal(new CityUlv(40, 50), CityDevelopment.CachedUlv(s.World, s.World.City!.State, P, 2, 2).Ulv);
        var bytes = SaveCodec.Write(s);
        var reopened = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
        var (again, unchanged) = CityDevelopment.CachedUlv(reopened.World, reopened.World.City!.State, P, 2, 2);
        Assert.Equal(new CityUlv(40, 50), again); Assert.Same(reopened.World.City.State, unchanged);
        // A different extent is a different cube key and samples live values.
        Assert.Equal(new CityUlv(40, 90), CityDevelopment.CachedUlv(reopened.World, reopened.World.City.State, P, 2, 1).Ulv);
        var full = reopened.World.City.State with { LandCache = [..Enumerable.Repeat(new CityLandCache(new(0, 0, 2), 1, 1, 0, 0), CityDevelopment.MaximumCachedSurfaces)] };
        // A full cache still answers, but keeps no more; an error here would stop the clock for good.
        var (measured, kept) = CityDevelopment.CachedUlv(full, P, 3, 3, () => new(1, 1));
        Assert.Equal(new CityUlv(1, 1), measured); Assert.Same(full, kept);
        Assert.Same(full, CityDevelopment.CachedUlv(full, P, 3, 3, () => null).State);
    }

    // ---- Replacement world witnesses ---------------------------------------------

    [Fact]
    public void World_replacement_protects_owned_and_sites_uses_live_centre_land_and_inclusive_ground_value()
    {
        var terrain = Terrain(); var g = StaticLand;
        var one = Profile.Structures.Single(d => d.Reference.ContributionId == "{487900B6-EBCA-4c98-9E28-194050E9706D}-0:0");
        Assert.Equal((1, 1, 1, 2_000_000L), (one.SizeX, one.SizeY, one.MinimumHeight, one.UnitPrice));
        var structures = new[] { Completed(1, one, P, 7, owned: false), Completed(2, one, P with { X = P.X + 1 }, 7, owned: true),
            Site(3, one, P with { X = P.X + 2 }) };
        var ground = new CityGround[] { new(4, 0, g.Reference, P with { X = P.X + 3 }, false) };
        var state = With(Empty(terrain), structures, ground, [new(5, 0, P with { X = P.X + 4 })]);
        var world = World(terrain, state);
        SpatialEntity E(long id) => world.Spatial.Entities.Single(e => e.Id == id);
        var price = one.UnitPrice; // structure price, not the stored market value 7
        // Strict structure-price threshold: 800000*2.5 = price is not below it.
        Assert.False(CityDevelopment.Replaceable(world, E(1), 800_000));
        Assert.True(CityDevelopment.Replaceable(world, E(1), 800_001));
        Assert.False(CityDevelopment.Replaceable(world, E(2), long.MaxValue / 4));
        Assert.False(CityDevelopment.Replaceable(world, E(3), long.MaxValue / 4));
        Assert.False(CityDevelopment.Replaceable(world, E(5), long.MaxValue / 4));
        // Ground: entityValue > threshold rejects; equality is replaceable.
        Assert.True(CityDevelopment.Replaceable(world, E(4), g.Price * 2 / 5));
        Assert.False(CityDevelopment.Replaceable(world, E(4), g.Price * 2 / 5 - 1));
        // The alternate condition reads the LIVE centre land price (stored 0).
        var hot = World(terrain, state with { Heat = state.Heat with { Q = [..state.Heat.Q.Select(_ => 1e18f)] } });
        Assert.True(CityHeat.TotalLandValue(hot, structures[0]) > price);
        Assert.Equal(0, hot.City!.State.Structures[0].Subsidiary!.TotalLandValue);
        Assert.True(CityDevelopment.Replaceable(hot, hot.Spatial.Entities.Single(e => e.Id == 1), 0));
        Assert.False(CityDevelopment.Replaceable(hot, hot.Spatial.Entities.Single(e => e.Id == 2), 0));
        // Traffic is owned in the source; the threshold is computed first.
        var r = P with { X = P.X + 6 };
        var traffic = new SpatialEntity(6, 0, Rail.TrafficOwner, r, Footprint.Box(new(new(0, 0, 0), 1, 1, 1), true), true, false, 0);
        var withRoad = World(terrain, state, [traffic], [new RailwayVoxel(r, 6, RailwayVoxelKind.Traffic, new(Road: new(Profile.Roads[0].Reference, CityRoadDefinition.Edges(5))))]);
        Assert.False(CityDevelopment.Replaceable(withRoad, traffic, 0));
        var huge = withRoad.City!.State with { Settings = withRoad.City.State.Settings with { ReplacementFactor = 1e300 } };
        var invalid = World(terrain, huge, [traffic], withRoad.Voxels);
        Assert.Equal("replacementThreshold", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
            CityDevelopment.Replaceable(invalid, traffic, 10)).Reason);
    }

    [Fact]
    public void Stationary_railway_sites_are_protected_ConstructionSites_and_completed_owners_are_owned()
    {
        var s = StationaryConstructionTests.Empty();
        var binding = s.World.Profile.Bindings.First(b => b.Handler == RailwayHandler.Stationary);
        s = StationaryConstruction.Commit(s, StationaryConstruction.Preview(s.World, GarageConstructionTests.Start, binding.Reference.ContributionId));
        var w = s.World;
        w = w.Replace(w.Revision, w.Terrain, w.Spatial.Capture(), w.Voxels, w.Slopes, city: CityGraph.Empty(Profile, w.Terrain.Space));
        var site = w.Spatial.Entities.Single(e => w.At(e.Anchor)?.Construction != null);
        Assert.False(site.Owned);
        Assert.False(CityDevelopment.Replaceable(w, site, long.MaxValue / 4));
        Assert.All(w.Spatial.Entities.Where(e => e.Owned), e => Assert.False(CityDevelopment.Replaceable(w, e, long.MaxValue / 4)));
    }

    // ---- EXAV-SCN-023 production witness ------------------------------------------

    [Fact]
    public void SCN023_real_station_scores_land20_window_bundled_work_selection_and_owned_station_protection()
    {
        var s = CityHeat.Enable(StationYardStopTests.Scene());
        var g = s.World.Stations!;
        var station = g.Buildings[0] with
        {
            Imports = g.Buildings[0].Imports with { LastWeekPerDay = 100 },
            Exports = g.Buildings[0].Exports with { LastWeekPerDay = 200 },
            Trains = g.Buildings[0].Trains with { LastWeekPerDay = 7.9 },
        };
        var city = s.World.City!.State;
        s = LandTradingTests.With(s, city with { Heat = city.Heat with { Q = [..city.Heat.Q.Select(_ => 11f)] } });
        Assert.Equal(new CityGrowth(24, 7), CityDevelopment.Growth(station, s.World.City!.State.Settings));
        var scanning = s.World.Spatial.Entities.Single(e => e.Id == station.Id).Anchor;
        var land = CityHeat.Value(s.World, scanning);
        Assert.Equal(20, land);
        var window = CityDevelopment.PriceWindow(land, s.World.City.State.Settings);
        Assert.Equal((200000L, 350000L), window);
        var pools = CityBuilderPools.For(Profile);
        var work = CityDevelopment.Work(pools, window);
        Assert.Equal(new[] { 0, 30, 0, 0 }, work);
        // The one selection draw uses the saved development stream, bound 30.
        var random = s.Random.Capture();
        var expected = RandomStreams.Restore(random)[CityDevelopment.RandomStream].Next(30);
        var restored = RandomStreams.Restore(random);
        var selection = CityDevelopment.Select(pools, work, restored);
        Assert.Equal(pools.Structures[expected], selection.Builder);
        Assert.InRange(selection.Builder!.PricePerArea, 200000, 300000);
        static string Key(RandomStreamState x) => x.Id + ":" + x.State.Index + ":" + string.Join(',', x.State.Values);
        var before = random.Streams.ToDictionary(x => x.Id, Key); var after = restored.Capture().Streams.ToDictionary(x => x.Id, Key);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.All(before.Keys, id => Assert.Equal(id != CityDevelopment.RandomStream, before[id] == after[id]));
        // The station is an owned entity: never replaceable.
        Assert.False(CityDevelopment.Replaceable(s.World, s.World.Spatial.Entities.Single(e => e.Id == station.Id), land));
    }

    // ---- Plan drafting on real worlds -----------------------------------------------

    [Fact]
    public void Plans_draw_land_sizes_cache_their_surface_and_grow_variable_height_to_unique_cost()
    {
        var terrain = Terrain(); var pools = CityBuilderPools.For(Profile);
        var one = Fixed(1, 1);
        // Unowned completed owner worth 60M occupies the variable 1x1 site.
        var state = With(Empty(terrain), [Completed(1, one, P, 60_000_000)]);
        var world = World(terrain, state);
        var landBuilder = pools.Structures.First(b => b.Kind == CityBuilderKind.Land && Profile.GroundDefinition(b.Reference).Handler == "land-0d");
        var draws = new List<(int, int)>();
        var site = P with { X = P.X + 2 };
        var land = CityDevelopment.Plan(world, state, landBuilder, site, Script([0, 1, 1, 0], draws));
        Assert.Equal(new (int, int)[] { (2, 0), (2, 1), (2, 1), (2, 0) }, draws);
        Assert.Equal(new CitySelectedPlan(landBuilder.Reference, site, 3, 5, 1, landBuilder.Price * 4, landBuilder.Price * 15), land.Plan);
        Assert.Equal(new CityUlv(150, 0), land.Ulv);
        Assert.Equal(new CityLandCache(site, 3, 5, 150, 0), Assert.Single(land.State.LandCache));

        var variable = pools.Variable.Single(b => b.Reference.ContributionId == "{C7536844-7CD0-49e0-8982-2819F5792B32}-0:0");
        var d = Profile.Structure(variable.Reference);
        Assert.Equal((2, 5, 25_000_000L), (d.MinimumHeight, d.MaximumHeight, d.UnitPrice));
        var grown = CityDevelopment.Plan(world, land.State, variable, P, Script([], draws));
        Assert.Equal(new CitySelectedPlan(variable.Reference, P, 1, 1, 3, 75_000_000, 75_000_000), grown.Plan);
        Assert.Equal(new CityUlv(10, 60_000_000), grown.Ulv); Assert.Equal(2, grown.State.LandCache.Length);
        var capped = World(terrain, With(Empty(terrain), [Completed(1, one, P, 1_000_000_000)]));
        Assert.Equal(5, CityDevelopment.Plan(capped, state, variable, P, Script([], draws)).Plan.Height);
        Assert.Equal(2, CityDevelopment.Plan(World(terrain, Empty(terrain)), state, variable, P, Script([], draws)).Plan.Height);

        var fixedBuilder = pools.Structures.First(b => b.Kind == CityBuilderKind.Fixed);
        var f = CityDevelopment.Plan(world, grown.State, fixedBuilder, site, Script([], draws));
        var fd = Profile.Structure(fixedBuilder.Reference);
        Assert.Equal(new CitySelectedPlan(fixedBuilder.Reference, site, fd.SizeX, fd.SizeY, fd.MinimumHeight, fd.UnitPrice, fd.UnitPrice), f.Plan);
        Assert.Equal(4, draws.Count); // structure plans draw nothing
        // Each drafted plan is an admissible saved selection.
        foreach (var plan in new[] { land.Plan, grown.Plan, f.Plan })
            _ = new CityGraph(Profile, f.State with { Plans = [new(1, CitySearchPhase.FitPlace, 24, 7, [0, 26, 0, 0], plan.Site, plan)] });
        // Re-drafting at a cached extent reuses the stale sample.
        Assert.Equal(new CityUlv(150, 0), CityDevelopment.Plan(capped, f.State, landBuilder, site, Script([0, 1, 1, 0], draws)).Ulv);
    }

    [Fact]
    public void Invalid_states_reject_without_fallback_pools_casts_or_indexes()
    {
        Assert.Equal("emptyCandidatePool", Assert.Throws<CityDevelopmentInvalidStateException>(() => CityDevelopment.FindFirstIndexOf([], 0)).Reason);
        Assert.Equal("emptyCandidatePool", Assert.Throws<CityDevelopmentInvalidStateException>(() => CityDevelopment.FindLastIndexOf([], 0)).Reason);
        var pools = CityBuilderPools.For(Profile);
        Assert.Equal("candidateIndex", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
            CityDevelopment.Select(pools, [400, 500, 0, 0], new RandomStreams())).Reason);
        Assert.Equal("work", Assert.Throws<CityDevelopmentInvalidStateException>(() => CityDevelopment.SelectIndex([0, 1], _ => 0)).Reason);
        Assert.Equal("priceWindow", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
            CityDevelopment.PriceWindow(int.MaxValue, new())).Reason);
        Assert.Equal("priceWindow", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
            CityDevelopment.PriceWindow(1, new(LandPriceScale: 1e300))).Reason);
        Assert.Equal("budget", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
            CityDevelopment.Growth(0, 0, 3e9, new())).Reason);
        Assert.Equal(new CityGrowth(0, 2), CityDevelopment.Growth(0, 0, 2.99, new()));
        Assert.Equal("candidateKind", Assert.Throws<CityDevelopmentInvalidStateException>(() =>
        {
            var t = Terrain(); var b = pools.Variable[0] with { Kind = CityBuilderKind.Fixed };
            CityDevelopment.Plan(World(t, Empty(t)), Empty(t), b, P, _ => 0);
        }).Reason);
        Assert.Throws<CityDevelopmentInvalidStateException>(() => CityDevelopment.Ulv(World(Terrain(), Empty(Terrain())), P, 0, 1));
    }
}
