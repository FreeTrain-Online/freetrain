using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>Planted trees, which ExAV keeps on MountainVoxel (ForestBuilder.create, MountainVoxel.setTrees).</summary>
public sealed class LegacyForestTests
{
    private const string Stable = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    private const string Shinrin = "tmp/ftex_shinrin/ftex_shinrin.ftgd";
    private const string Beech = "{DF43FB52-E197-451D-B4A3-1114BBFF69D9}";
    private const string Farmland = "{1AA12290-AC57-4388-AC62-323B813D0CAC}", MountainGround = "{FBD0CD06-016A-4037-AB15-02040218CBAA}-G";
    private static readonly byte[] TwoTrees = [3, 4, 1, 20, 9, 5];

    private static readonly Lazy<LegacyContributionCatalog> catalog = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(PreparedContentCatalog.BundledPack.CatalogPath));
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId, document.RootElement).ToArray());
    });
    private static readonly Lazy<LegacyPortDefinitions> definitions = new(() => LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));

    private static byte[] Bytes(string path) => File.ReadAllBytes(Path.Combine(LegacyPortWorldTests.Root(), path));

    /// <summary>The stable save with trees on its first terrain voxels.</summary>
    private static LegacyWorldModel Model(params LegacyTrees[] trees)
    {
        var m = LegacyWorldMapper.Map(LegacyImport.Read(Bytes(Stable), "a.ftgd"));
        typeof(LegacyWorldModel).GetProperty(nameof(m.Mountains))!.SetValue(m,
            m.Mountains.Select((v, i) => i < trees.Length ? v with { Trees = trees[i] } : v).ToArray());
        return m;
    }

    private static (LegacyImportPlan Plan, LegacyImportReport Report) Import(LegacyWorldModel model, bool substitute = false)
    {
        var resolution = LegacyContributionResolver.Resolve(model, catalog.Value);
        var plan = LegacyImportCascade.Apply(model, resolution, definitions.Value,
            substitute ? new LegacySubstitutes(new(Objects: true), catalog.Value, RailwayProfiles.Bundled) : null);
        Assert.True(plan.Valid, string.Join("; ", plan.Violations));
        var report = LegacyImportReport.Create(new("a.ftgd", 1, new string('0', 64), 0, false), model, resolution, plan, catalog.Value);
        return (plan, report);
    }

    private static TerrainWorld Terrain(LegacyImportPlan plan) => LegacyPortWorldBuilder.Admit(
        LegacyPortWorldBuilder.Build(plan, catalog.Value, RailwayProfiles.Bundled, new string('0', 64)).Save, RailwayProfiles.Bundled).World.Terrain;

    private static TerrainOccupant Occupant(TerrainWorld terrain, LegacyLocation l) =>
        terrain.OccupantAt(new Location(l.X, l.Y, l.Z)) ?? throw new InvalidOperationException($"nothing at {l}");

    [Fact]
    public void EveryBundledForestIsKnownByItsPictures()
    {
        var forests = RailwayProfiles.Bundled.Terrain.Definitions.Where(d => d.TreeSpriteCount > 0).ToArray();
        Assert.NotEmpty(forests);
        Assert.All(forests, f => Assert.Same(f, definitions.Value.Forest(f.TreePicture!, f.GroundPicture)));
    }

    [Fact]
    public void TreesKeepTheirPlacesSlopeAndVariant()
    {
        var model = Model(new LegacyTrees(Beech + "-g", Farmland, TwoTrees), new LegacyTrees(Beech + "-m", MountainGround, TwoTrees), new LegacyTrees(Beech, null, TwoTrees));
        var (plan, report) = Import(model);
        Assert.DoesNotContain(plan.Removals, r => r.Kind == LegacyObjectKind.Forest);
        Assert.Contains(report.Kept, k => k is { Key: "forests", Count: 3 });
        var terrain = Terrain(plan);
        string[] expected = [Beech + "-g", Beech + "-m", Beech];
        for (var i = 0; i < expected.Length; i++)
        {
            var source = model.Mountains[i];
            var occupant = Occupant(terrain, source.Location);
            Assert.Equal(expected[i], occupant.Forest!.Definition.ContributionId);
            Assert.Equal([new TerrainTree(3, 4, 1), new TerrainTree(20, 9, 5)], occupant.Forest.Trees.ToArray());
            Assert.Equal(new(source.NorthEast, source.SouthEast, source.SouthWest, source.NorthWest), occupant.Corners);
        }
        Assert.Equal(6, terrain.RealizedTreeCount);
        Assert.Contains("voxels with trees", report.ToText());
    }

    [Fact]
    public void TreesOfAMissingPluginAreReportedAndLeaveTheTerrain()
    {
        var model = Model(new LegacyTrees("{TREES-UNKNOWN}", Farmland, TwoTrees), new LegacyTrees(null, null, TwoTrees));
        var (plan, report) = Import(model);
        Assert.Contains(report.Removed, k => k is { Key: "Forest", Count: 2 });
        Assert.Contains(report.Plugins, p => p.UnknownId == "{TREES-UNKNOWN}" && p.Entries.Single().Instances == 1);
        Assert.True(report.Partial);
        Assert.DoesNotContain(report.Kept, k => k.Key == "forests");
        Assert.Equal(report.Totals.Ids, report.Totals.IdsImported + report.Totals.IdsOmitted + report.Totals.IdsIncompatible + report.Totals.IdsSubstituted);
        var source = model.Mountains[0];
        var occupant = Occupant(Terrain(plan), source.Location);
        Assert.Null(occupant.Forest);
        Assert.Equal(source.NorthEast, occupant.Corners.NE);
    }

    [Fact]
    public void AnotherForestReplacesOneThatIsMissingWhenAsked()
    {
        // Seven trees are more than a sparse forest permits.
        var dense = Enumerable.Repeat(TwoTrees, 4).SelectMany(t => t).Take(21).ToArray();
        var (plan, report) = Import(Model(new LegacyTrees("{TREES-UNKNOWN}", null, TwoTrees), new LegacyTrees("{TREES-UNKNOWN}", null, dense)), substitute: true);
        Assert.Contains(report.Substituted!, k => k is { Key: "Forest", Count: 2 });
        var target = Assert.Single(plan.Substitutions.Where(s => s.Kind == LegacyObjectKind.Forest).Select(s => s.TargetId).Distinct());
        Assert.True(2 * definitions.Value.Forest(target)!.TreeDensity >= 7);
        Assert.Equal(9, Terrain(plan).RealizedTreeCount);
    }

    [Theory]
    [InlineData(new byte[] { 3, 4 }, "triples")]
    [InlineData(new byte[] { 31, 4, 1 }, "outside its voxel")]
    [InlineData(new byte[] { 3, 4, 200 }, "tree picture 200")]
    [InlineData(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, "7 trees")]
    public void TreesTheForestCannotHoldDoNotStopTheImport(byte[] patterns, string detail)
    {
        var (plan, report) = Import(Model(new LegacyTrees(Beech, null, patterns)));
        Assert.Contains(detail, plan.Removals.Single(r => r.Kind == LegacyObjectKind.Forest).Detail);
        Assert.Contains(report.Plugins, p => p.Entries.Any(e => e.Outcome == LegacyReportOutcome.Incompatible));
        Assert.Equal(0, Terrain(plan).RealizedTreeCount);
    }

    /// <summary>A real forest map: every tree the file holds is in the plan or reported as removed.</summary>
    [LegacySampleFact(Shinrin)]
    public void ForestMapKeepsItsTrees()
    {
        var analysis = LegacyImportAnalysis.Run(Bytes(Shinrin), "ftex_shinrin.ftgd", catalog.Value, definitions.Value);
        var planted = analysis.Model.Mountains.Where(m => m.Trees is not null).ToArray();
        Assert.Equal((27478, 253468), (planted.Length, planted.Sum(m => m.Trees!.Patterns.Count / 3)));
        // Without AdditionalPluginSet its garden trees are missing, and named.
        var kept = analysis.Plan.World.Mountains.Where(m => m.Trees is not null).ToArray();
        Assert.Equal(planted.Length, kept.Length + analysis.Report.Removed.Single(k => k.Key == "Forest").Count);
        Assert.Contains(analysis.Report.Plugins, p => p.Directory == "jp.co.tripod.chiname.land.gardentrees");
        Assert.Equal(kept.Sum(m => m.Trees!.Patterns.Count / 3), Terrain(analysis.Plan).RealizedTreeCount);
    }
}
