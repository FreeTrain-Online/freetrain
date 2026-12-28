using System.Text;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;
using B = FreeTrain.Online.Tests.CityDevelopmentBuildTests;

namespace FreeTrain.Online.Tests;

// Not ExAV: the owner-requested "Balance which buildings appear" rule.
public class CityChoiceTests
{
    static readonly CityDevelopmentSettings On = new(BalancedGrowth: true);
    static readonly CityBuilderPools Pools = CityBuilderPools.For(B.Profile);
    static readonly HashSet<int> None = [];
    static readonly Location Site = new(19, 10, 2);
    static System.Collections.Immutable.ImmutableArray<int> Window(int landValue) => CityChoice.Work(Pools, CityDevelopment.PriceWindow(landValue, On));
    static Func<int, int> Script(List<int> bounds, params int[] values)
    {
        var i = 0;
        return bound => { bounds.Add(bound); Assert.InRange(values[i], 0, bound - 1); return values[i++]; };
    }
    static CityState Fields(IEnumerable<Location> cells, bool owned = false)
    {
        var farm = B.Profile.Ground.First(g => g.Handler == "land-0d").Reference;
        return CityGraph.Empty(B.Profile, B.Scene(1979).World.Terrain.Space).State with
        { Ground = [..cells.Select((p, i) => new CityGround(i + 1, 0, farm, p, owned))] };
    }

    [Theory]
    [InlineData("{B99FA2F7}-3:1", "{B99FA2F7}")]
    [InlineData("{168C94A9}-12,4", "{168C94A9}")]
    [InlineData("{7775E0B1-AF3E-46A4-A0E6-06AF87989A7E}", "{7775E0B1-AF3E-46A4-A0E6-06AF87989A7E}")]
    [InlineData("house-2", "house-2")]
    [InlineData("house-a:1", "house-a:1")]
    [InlineData("house-1:", "house-1:")]
    public void Colours_rotations_and_tiles_share_a_design(string id, string design) => Assert.Equal(design, CityChoice.Design(id));

    [Fact]
    public void Bundled_variants_fold_into_their_designs()
    {
        // All 20 farmland tiles and the 5 random mixes of them.
        var farmland = B.Profile.Ground.Where(g => g.Handler is "land-0d" or "random-land" && !g.ComputerCannotBuild).ToArray();
        Assert.True(farmland.Length > 20);
        Assert.Single(farmland.Select(g => Pools.Design(g.Reference)).Distinct());
        // Every GenericStructure is one design, and two structures of one name stay two.
        var structures = B.Profile.Structures.Where(d => !d.ComputerCannotBuild && d.Kind is CityStructureKind.Fixed or CityStructureKind.Variable).ToArray();
        Assert.All(structures.GroupBy(d => CityChoice.Design(d.Reference.ContributionId)),
            g => Assert.Single(g.Select(d => Pools.Design(d.Reference)).Distinct()));
        Assert.True(structures.Where(d => d.Name == "Farmhouse").Select(d => Pools.Design(d.Reference)).Distinct().Count() > 1);
        Assert.Equal(-1, Pools.Design(new("none", "none", "none")));
    }

    [Fact]
    public void The_whole_price_window_is_found_where_the_source_search_misses_an_end()
    {
        var missed = 0;
        for (var value = 0; value <= 3000; value += 10)
        {
            var window = CityDevelopment.PriceWindow(value, On); var work = CityChoice.Work(Pools, window);
            int Count(IEnumerable<CityBuilder> pool) => pool.Count(b => b.PricePerArea >= window.Minimum && b.PricePerArea <= window.Maximum);
            Assert.Equal((Count(Pools.Structures), Count(Pools.Variable)), (work[1] - work[0], work[3] - work[2]));
            Assert.All(Pools.Structures[work[0]..work[1]].Concat(Pools.Variable[work[2]..work[3]]),
                b => Assert.InRange(b.PricePerArea, window.Minimum, window.Maximum));
            var source = CityDevelopment.Work(Pools, window);
            if (source[1] - source[0] + source[3] - source[2] < work[1] - work[0] + work[3] - work[2]) missed++;
        }
        Assert.True(missed > 0);
    }

    [Fact]
    public void A_design_is_drawn_first_and_then_one_of_its_variants()
    {
        // Land value 400: three designs in ten entries, one of them with eight variants.
        var work = Window(400);
        var designs = Pools.Structures[work[0]..work[1]].Concat(Pools.Variable[work[2]..work[3]]).GroupBy(b => Pools.Design(b.Reference)).ToArray();
        Assert.Contains(designs, g => g.Count() == 8);
        for (var i = 0; i < designs.Length; i++)
        {
            var bounds = new List<int>();
            var last = designs[i].Count() - 1;
            Assert.Equal(designs[i].Last(), CityChoice.Select(Pools, work, true, None, Script(bounds, i, last)));
            Assert.Equal([designs.Length, designs[i].Count()], bounds);
        }
        // A design that stands nearby waits, unless there is no other.
        var others = designs.Skip(1).Select(g => g.Key).ToHashSet();
        Assert.Equal(designs[0].Key, Pools.Design(CityChoice.Select(Pools, work, true, others, _ => 0)!.Reference));
        Assert.NotNull(CityChoice.Select(Pools, work, true, designs.Select(g => g.Key).ToHashSet(), _ => 0));
    }

    [Fact]
    public void Without_a_candidate_nothing_is_drawn_and_a_saved_source_range_is_accepted()
    {
        Func<int, int> never = _ => throw new Xunit.Sdk.XunitException("unexpected draw");
        Assert.Null(CityChoice.Select(Pools, Window(60), true, None, never));
        // Land value 30 offers farmland only.
        Assert.Null(CityChoice.Select(Pools, Window(30), false, None, never));
        Assert.Equal(CityBuilderKind.Land, CityChoice.Select(Pools, Window(30), true, None, _ => 0)!.Kind);
        // The source marks an empty range by a last index before the first one.
        Assert.Null(CityChoice.Select(Pools, CityDevelopment.Work(Pools, CityDevelopment.PriceWindow(60, On)), true, None, never));
        Assert.Null(CityChoice.Select(Pools, [100_000, 100_001, 100_000, 100_001], true, None, never));
    }

    [Fact]
    public void Farmland_covers_only_a_small_share_of_the_area_around_a_place()
    {
        IEnumerable<Location> Cells(int count, int dx = 0) => Enumerable.Range(0, count).Select(i => new Location(Site.X + dx + i % 4, Site.Y + i / 4, 2));
        Assert.True(CityChoice.AllowsLand(Fields([]), Site));
        // 17 x 17 voxels, a tenth of them: 28 with the new field's 16.
        Assert.True(CityChoice.AllowsLand(Fields(Cells(12)), Site));
        Assert.False(CityChoice.AllowsLand(Fields(Cells(13)), Site));
        Assert.False(CityChoice.AllowsLand(Fields(Cells(13), owned: true), Site));
        Assert.True(CityChoice.AllowsLand(Fields(Cells(40, CityChoice.LandRange + 1)), Site));
        // The world search applies it: a full area never gets another field.
        var plan = new CitySearchPlan(1, CitySearchPhase.SelectStruct2, 24, 5, Window(20), Site, null);
        var random = new Random(3); var full = Fields(Cells(16)); var free = Fields([]);
        var world = B.Scene(1979).World;
        CityBuilderKind[] Kinds(CityState state) => [..Enumerable.Range(0, 200).Select(_ => CityChoice.Select(world, state, Pools, plan, random.Next)!.Kind).Distinct().Order()];
        Assert.Equal([CityBuilderKind.Fixed], Kinds(full));
        Assert.Equal([CityBuilderKind.Fixed, CityBuilderKind.Land], Kinds(free));
    }

    [Fact]
    public void The_hourly_search_uses_the_rule_only_when_it_is_on_and_continues_exactly()
    {
        CitySearchPlan Plan(CityDevelopmentSettings settings, out MixedSessionState s)
        {
            s = B.Scene(1979); var id = B.Id(s);
            s = B.Arm(s, 1980, settings, new CitySearchPlan(id, CitySearchPhase.SelectStruct1, 24, 6, [0, 0, 0, 0], Site, null));
            var reopened = B.Exact(s);
            B.To(s, 1980); B.To(reopened, 1980); B.Exact(s, reopened);
            var plan = B.PlanOf(s, id);
            B.To(s, 2040); B.To(reopened, 2040); B.Exact(s, reopened);
            Assert.Equal(CitySearchPhase.FitPlace, B.PlanOf(s, id).Phase);
            return plan;
        }
        var window = CityDevelopment.PriceWindow(20, On);
        Assert.Equal(CityChoice.Work(Pools, window).ToArray(), Plan(On, out _).Work.ToArray());
        Assert.Equal(CityDevelopment.Work(Pools, window).ToArray(), Plan(new(), out _).Work.ToArray());

        // Nothing costs what this place is worth: the search moves on at once.
        var s = B.Scene(1979); var id = B.Id(s);
        s = B.Arm(s, 1980, On, new CitySearchPlan(id, CitySearchPhase.SelectStruct2, 24, 6, Window(60), Site, null));
        s.AdvanceOneMinute();
        Assert.Equal(CitySearchPhase.Start, B.PlanOf(s, id).Phase);
    }

    [Fact]
    public void New_cities_start_with_the_rule_and_a_save_without_it_reads_as_off()
    {
        Assert.False(new CityDevelopmentSettings().BalancedGrowth);
        Assert.True(CityDevelopmentSettings.NewCity.BalancedGrowth);
        var s = B.Scene(1979);
        Assert.DoesNotContain("balancedGrowth", Encoding.UTF8.GetString(SaveCodec.Write(s)));
        Assert.False(B.Exact(s).World.City!.State.Settings.BalancedGrowth);
        var on = CitySettings.Apply(s, CitySettingsCandidate.From(new()), CitySettingsCandidate.From(On));
        Assert.Contains("\"balancedGrowth\":true", Encoding.UTF8.GetString(SaveCodec.Write(on)));
        Assert.True(B.Exact(on).World.City!.State.Settings.BalancedGrowth);
    }
}
