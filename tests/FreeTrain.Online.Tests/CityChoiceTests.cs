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
    static System.Collections.Immutable.ImmutableArray<int> Window(int landValue) => CityChoice.Work(Pools, CityChoice.PriceWindow(landValue, On));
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
            var window = CityChoice.PriceWindow(value, On); var work = CityChoice.Work(Pools, window);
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
        // Land value 400 offers many designs, one of them with eight variants.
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
        Assert.Null(CityChoice.Select(Pools, Window(0), true, None, never));
        // At 300,000 a cell there are fields only.
        var fields = CityChoice.Work(Pools, (300_000, 300_000));
        Assert.Null(CityChoice.Select(Pools, fields, false, None, never));
        Assert.Equal(CityBuilderKind.Land, CityChoice.Select(Pools, fields, true, None, _ => 0)!.Kind);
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
        Assert.Equal(CityChoice.Work(Pools, CityChoice.PriceWindow(20, On)).ToArray(), Plan(On, out _).Work.ToArray());
        Assert.Equal(CityDevelopment.Work(Pools, CityDevelopment.PriceWindow(20, On)).ToArray(), Plan(new(), out _).Work.ToArray());

        // Nothing is cheap enough for this place: the search moves on at once.
        var s = B.Scene(1979); var id = B.Id(s);
        s = B.Arm(s, 1980, On, new CitySearchPlan(id, CitySearchPhase.SelectStruct2, 24, 6, Window(0), Site, null));
        s.AdvanceOneMinute();
        Assert.Equal(CitySearchPhase.Start, B.PlanOf(s, id).Phase);
    }

    [Fact]
    public void The_price_window_leaves_no_gap_between_farmhouses_and_towers()
    {
        for (var value = 10; value <= 1300; value += 10)
        {
            var work = Window(value);
            Assert.True(work[1] > work[0] || work[3] > work[2], $"nothing at land value {value}");
        }
        // The source window has nothing at 60 to 80, where farmhouses meet houses now.
        Assert.Null(CityChoice.Select(Pools, CityChoice.Work(Pools, CityDevelopment.PriceWindow(60, On)), true, None, _ => 0));
        var names = Pools.Structures[Window(60)[0]..Window(60)[1]].Where(b => b.Kind == CityBuilderKind.Fixed).Select(b => B.Profile.Structure(b.Reference).Name).ToHashSet();
        Assert.Superset(new HashSet<string> { "Farmhouse", "Detached house" }, names);
        // Fields stay out of town, although rice fields cost as much as a small house.
        Assert.Contains(Pools.Structures[Window(100)[0]..Window(100)[1]], b => b.Kind == CityBuilderKind.Land);
        bool Fields(int value)
        {
            var world = Priced(B.Scene(1979), value, On).World; var random = new Random(5);
            var plan = new CitySearchPlan(1, CitySearchPhase.SelectStruct2, 24, 5, Window(value), Site, null);
            return Enumerable.Range(0, 200).Any(_ => CityChoice.Select(world, world.City!.State, Pools, plan, random.Next)!.Kind == CityBuilderKind.Land);
        }
        Assert.Equal((true, true, false, false), (Fields(20), Fields(70), Fields(80), Fields(100)));
        // It follows the land price scale, and never overflows silently.
        Assert.Equal(CityChoice.PriceWindow(200, On), CityChoice.PriceWindow(100, On with { LandPriceScale = 2 }));
        Assert.Throws<CityDevelopmentInvalidStateException>(() => CityChoice.PriceWindow(10, On with { LandPriceScale = 1e300 }));
        Assert.Throws<OverflowException>(() => CityChoice.PriceWindow(10, On with { LandPriceScale = 1e16 }));
    }

    static MixedSessionState Priced(MixedSessionState s, int landValue, CityDevelopmentSettings settings)
    {
        var state = s.World.City!.State; var q = (float)Math.Pow(landValue / 10.0 + 0.01, 1 / settings.LandValuePower);
        s = B.City(s, state with { Settings = settings, Heat = state.Heat with { Q = [..state.Heat.Q.Select(_ => q)] } });
        Assert.Equal(landValue, CityHeat.Value(s.World, Site));
        return s;
    }
    static MixedSessionState Built(CityStructureDefinition d, out long owner)
    {
        var s = B.Scene(1979);
        s = B.Arm(s, 1980, B.Fitting(B.Id(s), B.Selected(d, Site)));
        s.AdvanceOneMinute();
        s = B.Complete(s, Assert.Single(s.World.City!.State.Structures).Id);
        owner = Assert.Single(s.World.City!.State.Structures).Id;
        return s;
    }

    [Fact]
    public void Land_that_outgrew_a_building_gets_a_better_one_at_the_citys_expense()
    {
        var farmhouse = B.Profile.Structures.First(d => d.Name == "Farmhouse" && d.SizeX == 2 && d.SizeY == 2); // 250,000 a cell
        var house = B.Profile.Structures.First(d => d.Name == "Detached house"); // 1,000,000
        var s = Built(farmhouse, out var owner);
        SpatialEntity Old(MixedSessionState at) => at.World.Spatial.Entities.Single(e => e.Id == owner);
        CityFit Fit(MixedSessionState at, CityStructureDefinition d) => CityDevelopmentSearch.Fit(at.World, B.Selected(d, Site), CityHeat.Value(at.World, Site));

        // It stays while it costs at least a third of the land price; ExAV would never replace it.
        Assert.Equal(CityFit.Rejected, Fit(Priced(s, 70, On), house));
        Assert.Equal(CityFit.Accepted, Fit(Priced(s, 80, On), house));
        Assert.Equal(CityFit.Rejected, Fit(Priced(s, 80, new()), house));
        // Never by something that is no better, wherever that was selected.
        Assert.Equal(CityFit.Rejected, Fit(Priced(s, 80, On), farmhouse));
        // The replacement factor moves the limit, as its hint says.
        Assert.Equal(CityFit.Rejected, Fit(Priced(s, 80, On with { ReplacementFactor = 1.25 }), house));
        Assert.Equal(CityFit.Accepted, Fit(Priced(s, 40, On with { ReplacementFactor = 5 }), house));
        // What the player owns is safe at any land value.
        var downtown = Priced(s, 300, On).World; var entity = downtown.Spatial.Entities.Single(e => e.Id == owner);
        Assert.True(CityDevelopment.Replaceable(downtown, entity, 300));
        Assert.False(CityDevelopment.Replaceable(downtown, entity with { Owned = true }, 300));

        // The rebuild itself: the farmhouse goes, a site comes, and the player pays nothing.
        var rich = Priced(s, 80, On); var due = CityDevelopmentSearch.FirstDue(rich.Clock.Time.AbsoluteMinute);
        if (due / 60 % 24 == 0) due += 60;
        B.To(rich, due - 1);
        rich = B.Arm(rich, due, On, B.Fitting(B.Id(rich), B.Selected(house, Site)));
        var paid = rich.Construction.Accounts.Transactions;
        Assert.False(Old(rich).Owned);
        rich.AdvanceOneMinute();
        var built = Assert.Single(rich.World.City!.State.Structures);
        Assert.Equal((house.Reference, false), (built.Definition, built.Construction.IsEmpty));
        Assert.DoesNotContain(rich.World.City.State.Producers, p => p.OwnerId == owner);
        Assert.DoesNotContain(rich.World.Stations!.Listeners, l => l.ProviderId == owner);
        Assert.Equal(paid, rich.Construction.Accounts.Transactions);
        B.Complete(B.Exact(rich), built.Id);
    }

    [Fact]
    public void An_obstacle_costs_a_balanced_search_only_this_attempt()
    {
        var d = B.Fixed(1, 1); var s = Built(d, out _); var id = B.Id(s);
        double Strength(CityDevelopmentSettings settings)
        {
            var due = CityDevelopmentSearch.FirstDue(s.Clock.Time.AbsoluteMinute); if (due / 60 % 24 == 0) due += 60;
            var at = B.Reopen(s, s.World); B.To(at, due - 1);
            at = B.Arm(at, due, settings, B.Fitting(id, B.Selected(d, Site)));
            at.AdvanceOneMinute();
            Assert.Equal(CitySearchPhase.Start, B.PlanOf(at, id).Phase);
            return B.PlanOf(at, id).Strength;
        }
        Assert.Equal(24, Strength(On));
        Assert.True(Strength(new()) < 0);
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
