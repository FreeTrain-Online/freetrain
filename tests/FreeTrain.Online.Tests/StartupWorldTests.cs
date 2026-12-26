using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Xunit;

public class StartupWorldTests
{
    [Fact]
    public async Task Fresh_server_has_medium_generated_hills_forests_and_no_demo_rails()
    {
        var session = new NetworkSession(new(), startupWorld: new() { Seed = 42 });
        var snapshot = session.Bootstrap().Snapshot;
        Assert.Equal(TerrainProfile.Ruleset, snapshot.Ruleset);
        Assert.Equal(400, snapshot.Map.Width); Assert.Equal(600, snapshot.Map.Height);
        Assert.Empty(snapshot.Tracks); Assert.Empty(snapshot.Trains); Assert.True(snapshot.Paused);
        var capture = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow);
        var terrain = SaveCodec.ReadWorld(await capture, TerrainProfiles.Resolve).Terrain!;
        Assert.True(terrain.World.Cells.Select(c => c.Ground).Distinct().Count() > 2);
        Assert.True(terrain.World.RealizedTreeCount > 0);
        var request = JsonSerializer.Deserialize<WorldCreationRequest>(terrain.Provenance.RequestJson) as GeneratedWorldRequest;
        Assert.NotNull(request); Assert.Equal(42, request.Options.Seed);
        Assert.Equal(ReliefKind.Hills, request.Options.Relief.Kind);
    }

    [Theory]
    [InlineData(StartupWater.Dry)]
    [InlineData(StartupWater.Lake)]
    [InlineData(StartupWater.River)]
    [InlineData(StartupWater.Coast)]
    public void Fixed_seed_reproduces_every_water_variant_and_actual_terrain_round_trips(StartupWater water)
    {
        var options = new StartupWorldOptions { Width = 80, Height = 80, Seed = 123, Water = water };
        var a = options.Create(); var saved = SaveCodec.Write(a);
        Assert.Equal(saved, SaveCodec.Write(options.Create()));
        Assert.Equal(saved, SaveCodec.Write(SaveCodec.ReadWorld(saved, TerrainProfiles.Resolve).Terrain!));
        WaterTerrain.Validate(options.Request(123), a.World);
        var wetCells = CoastTerrain.SeaMask(a.World).Count(c => c);
        if (water == StartupWater.Dry) Assert.Equal(0, wetCells);
        else Assert.True(wetCells > 0);
    }

    [Fact]
    public void Random_water_choice_is_seeded_and_includes_dry_lake_river_and_coast()
    {
        var options = new StartupWorldOptions();
        var requests = Enumerable.Range(0, 64).Select(options.Request).ToArray();
        Assert.Contains(requests, r => r.Options.Coast.Kind == CoastKind.Sides);
        Assert.Contains(requests, r => r.Options.Lakes.Count > 0);
        Assert.Contains(requests, r => r.Options.Rivers.Direction != RiverDirection.None);
        Assert.Contains(requests, r => r.Options.Coast.Kind == CoastKind.Inland && r.Options.Lakes.Count == 0 && r.Options.Rivers.Count == 0);
    }

    [Fact]
    public void Random_seed_without_a_valid_map_is_replaced_but_a_configured_one_is_not()
    {
        const int impossible = 1699564210, usable = 123;
        static StartupWorldOptions Small(int? seed = null) => new() { Width = 64, Height = 64, Seed = seed };
        Assert.Equal("coast-land-connectivity", Assert.Throws<GeographyException>(() => Small(impossible).Create()).Constraint);

        var seeds = new Queue<int>([impossible, usable]);
        var world = Small().CreateRandom(seeds.Dequeue);
        Assert.Empty(seeds);
        Assert.Equal(SaveCodec.Write(Small(usable).Create()), SaveCodec.Write(world));

        int tried = 0;
        Assert.Throws<GeographyException>(() => Small().CreateRandom(() => { tried++; return impossible; }));
        Assert.Equal(StartupWorldOptions.MaximumRandomSeeds, tried);
    }

    [Fact]
    public async Task Checkpoint_restores_exact_generated_world_without_using_new_world_settings()
    {
        var directory = Path.Combine(Path.GetTempPath(), "freetrain-startup-" + Guid.NewGuid());
        try
        {
            using var storage = new SaveStorage(directory);
            var session = new NetworkSession(new(), storage, startupWorld: new() { Width = 64, Height = 64, Seed = 765 });
            var capture = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow); var saved = await capture;
            session.PrepareShutdown(); await session.FinalCheckpoint();
            // Invalid generation parameters prove that restoration never invokes generation.
            var restarted = new NetworkSession(new(), storage, startupWorld: new() { Width = -1 });
            Assert.Null(restarted.StartupSaveError); Assert.Equal(2, restarted.Bootstrap().WorldEpoch);
            var restored = restarted.CaptureSave(); restarted.Tick(DateTimeOffset.UtcNow);
            Assert.Equal(saved, await restored);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Startup_lakes_are_smaller_and_move_across_the_map_with_the_seed()
    {
        var centers = new List<(double H, double V)>();
        for (int seed = 0; seed < 6; seed++)
        {
            var options = new StartupWorldOptions { Width = 128, Height = 128, Seed = seed, Water = StartupWater.Lake, TreesPercent = 0 };
            Assert.Equal(3, options.Request(seed).Options.Lakes.AreaPercent);
            var world = options.Create().World;
            var wet = CoastTerrain.SeaMask(world);
            var cells = Enumerable.Range(0, wet.Length).Where(i => wet[i]).ToArray();
            Assert.InRange(cells.Length, 1, wet.Length * 4 / 100);
            centers.Add((cells.Average(i => i % 128), cells.Average(i => i / 128)));
        }
        Assert.True(centers.Max(p => p.H) - centers.Min(p => p.H) > 15);
        Assert.True(centers.Max(p => p.V) - centers.Min(p => p.V) > 15);
    }

    [Fact]
    public void Startup_forests_use_sparse_coverage_and_one_seeded_tree_type()
    {
        var options = new StartupWorldOptions();
        var palettes = new HashSet<string>();
        var natural = WorldCreationCapabilities.ForestChoices().Where(c => c.Variant == "natural")
            .Select(c => c.Binding).ToHashSet();
        for (int seed = 0; seed < 64; seed++)
        {
            var forests = options.Request(seed).Options.Forests;
            Assert.Equal(15, forests.CoveragePercent); Assert.Equal(35, forests.Clustering);
            Assert.Single(forests.Palette);
            Assert.All(forests.Palette, binding => Assert.Contains(binding, natural));
            Assert.Equal(forests.Palette.ToArray(), options.Request(seed).Options.Forests.Palette.ToArray());
            palettes.Add(string.Join(";", forests.Palette.Select(b => b.ContributionId)));
        }
        Assert.True(palettes.Count > 3);
        Assert.Empty(new StartupWorldOptions { TreesPercent = 0 }.Request(42).Options.Forests.Palette);
    }

    [Fact]
    public void Invalid_startup_parameters_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new StartupWorldOptions { Width = -1 }.Request(0));
        Assert.Throws<ArgumentException>(() => new StartupWorldOptions { Hills = 101 }.Request(0));
        Assert.Throws<ArgumentException>(() => new StartupWorldOptions { TreesPercent = -1 }.Request(0));
        Assert.Throws<ArgumentException>(() => new StartupWorldOptions { Water = (StartupWater)99 }.Request(0));
    }
}
