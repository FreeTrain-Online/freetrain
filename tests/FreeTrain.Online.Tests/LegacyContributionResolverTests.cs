using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P10-05: contribution resolution and the identity index. See doc/parity/parity-legacy-import-resolution.md.
public sealed class LegacyContributionResolverTests(ITestOutputHelper output)
{
    private const string Stable = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    private const string StableSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt";
    private const string Buildings = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd";
    private const string BuildingsSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgt";
    // The owner's first real stadium (17 December): the buildings world grown further, with a bundled SoccerStadium.
    private const string Stadium = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd";
    private const string StadiumSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt";
    // Third-party cities, untracked (doc/parity/legacy-import-samples.json); skipped when absent.
    private const string Exav04 = "tmp/000-001-sample-save/データ０１.ftgd";
    private const string Exav062 = "tmp/チョココロネB400x600x16.ftgd";
    // RESOLVE-F05: the 0.4 sample's rail-side structure no P10-05 suite names; aliased to its bundled replacement.
    private const string AyasePierId = "{556E9EC4-5751-43DA-8F08-A1484E233811}";
    private const string UnknownId = "{00000000-0000-0000-0000-000000000000}";
    private static readonly string[] P10Suites = ["bundled", "v2", "v1", "extra"];
    private const string HypotheticalV2 = "hypothetical-v2";
    private const string BambooId = "{25656A24-5E4F-46B5-C477-ECC58BDF8F6F}";
    private const string BambooPictureId = "{CBDD7411-6361-4E04-C477-8B1BA1FF3A9A}-take";
    private const string OsakaCastle = "{12CA8CE9-7D92-44CA-BB96-47C4A60A8316}";
    private const string OsakaCastleSecondCommercial = "{6432EFFB-3B00-4E00-B4AD-F3DBBB3DD2B6}";

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static JsonElement Record() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepositoryRoot(), "doc/parity/legacy-import-resolution.json"))).RootElement;

    private static JsonElement BundledJson()
    {
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        return JsonDocument.Parse(stream).RootElement.Clone();
    }

    private static IEnumerable<LegacyCatalogEntry> BundledEntries() =>
        LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId, BundledJson());

    private static LegacyContributionCatalog BaseOnly() => LegacyContributionCatalog.Create(BundledEntries());

    // A catalog as if the whole V2 suite were an installed pack: identity only (the index has no
    // types or recipes beyond GenericStructure counts), for the record's withV2 measurement.
    private static LegacyContributionCatalog WithV2()
    {
        var index = LegacyIdentityIndex.Shipped;
        var entries = new Dictionary<string, LegacyCatalogEntry>(StringComparer.Ordinal);
        foreach (var (id, _) in index.ExplicitIds("v2")) entries.TryAdd(id, new(id, "indexed", HypotheticalV2));
        foreach (var (parent, _, colors, sprites) in index.Generators("v2"))
            entries[parent] = new(parent, LegacyGeneratedRecipe.GenericStructureType, HypotheticalV2, new(colors, sprites));
        return LegacyContributionCatalog.Create(BundledEntries().Concat(entries.Values));
    }

    private static LegacyWorldModel Model(string path) =>
        LegacyWorldMapper.Map(LegacyImport.Read(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path)), Path.GetFileName(path)));

    private IEnumerable<(string Path, LegacyWorldModel Model)> Samples()
    {
        foreach (var path in new[] { Stable, Buildings, Stadium, Exav04, Exav062 })
        {
            var full = Path.Combine(RepositoryRoot(), path);
            if (File.Exists(full)) yield return (path, Model(path));
            else output.WriteLine($"skipped: sample absent: {full}");
        }
    }

    private static JsonElement SampleRecord(string path)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path))));
        return Record().GetProperty("samples").EnumerateArray().Single(s => s.GetProperty("sampleSha256").GetString() == sha);
    }

    // Distinct IDs by tier, as the record counts them.
    private static Dictionary<string, int> DistinctTiers(LegacyResolution resolution)
    {
        var tiers = resolution.Outcomes.Select(o => o.Resolution).Concat(resolution.Populations.Select(p => p.Resolution))
            .GroupBy(r => r.Id, StringComparer.Ordinal).Select(g => g.Select(r => r.Tier).Distinct().Single());
        var counts = new Dictionary<string, int> { ["exact"] = 0, ["generated"] = 0, ["defaultBell"] = 0, ["omitted"] = 0 };
        foreach (var tier in tiers) counts[JsonNamingPolicy.CamelCase.ConvertName(tier.ToString())]++;
        return counts;
    }

    private static Dictionary<string, int> Counts(JsonElement e) => e.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32());

    // ------------------------------------------------------------------ record and index

    [Fact]
    public void RecordMatchesTheShippedIndex()
    {
        var record = Record();
        Assert.Equal("P10-05", record.GetProperty("slice").GetString());
        using var stream = typeof(LegacyIdentityIndex).Assembly.GetManifestResourceStream(LegacyIdentityIndex.ResourceName)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var indexRecord = record.GetProperty("index");
        Assert.Equal(indexRecord.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray())));
        var index = LegacyIdentityIndex.Shipped;
        Assert.Equal(indexRecord.GetProperty("plugins").GetInt32(), index.Plugins.Count);
        Assert.Equal(indexRecord.GetProperty("ids").GetInt32(), index.ExplicitIdCount);
        Assert.Equal(indexRecord.GetProperty("generators").GetInt32(), index.GeneratorCount);
        var suites = record.GetProperty("suites").EnumerateArray().ToArray();
        Assert.Equal(suites.Select(s => (s.GetProperty("id").GetString(), s.GetProperty("english").GetString(), s.GetProperty("japanese").GetString())),
            index.Suites.Select(s => ((string?)s.Id, (string?)s.English, (string?)s.Japanese)));
        foreach (var suite in suites)
        {
            var id = suite.GetProperty("id").GetString()!;
            Assert.Equal(suite.GetProperty("plugins").GetInt32(), index.Plugins.Count(p => p.Suite.Id == id));
            Assert.Equal(suite.GetProperty("explicitIds").GetInt32(), index.ExplicitIds(id).Select(e => e.Id).Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(suite.GetProperty("generatedIds").GetInt32(), index.Generators(id).Sum(g => g.Colors * g.Sprites));
        }
        // The record's tiers are the resolver's, in order.
        Assert.Equal(Enum.GetNames<LegacyResolutionTier>().Select(JsonNamingPolicy.CamelCase.ConvertName),
            record.GetProperty("tiers").EnumerateArray().Select(t => t.GetProperty("id").GetString()!));
        Assert.Equal(LegacyContributionResolver.DefaultBellId, record.GetProperty("tiers")[2].GetProperty("target").GetString());
    }

    [Fact]
    public void ActiveBundledPluginsMatchTheHistoricalIndex()
    {
        // The historical index also identifies plugins retired from the current pack.
        var activePlugins = PreparedContentCatalog.Bundled.PluginOrder.ToHashSet(StringComparer.Ordinal);
        // Color schemes have no ExAV counterpart, so no legacy save can name one.
        var catalog = BundledEntries().Where(e => e.Type != "colorScheme").Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var indexed = LegacyIdentityIndex.Shipped.ExplicitIds("bundled")
            .Where(e => activePlugins.Contains(e.Plugin.Directory))
            .Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var installed = BaseOnly();
        foreach (var id in indexed.ToArray())
        {
            if (StructureContributionAliases.GeneratedChild(id) is not { } child) continue;
            var resolved = LegacyContributionResolver.Resolve(id, false, installed);
            Assert.Equal(child, resolved.TargetId);
            if (!installed.TryGet(id, out _)) indexed.Remove(id);
            indexed.Add(child);
        }
        // Restored from the 2005 plugin set; the ExAV base never included it.
        indexed.UnionWith([BambooPictureId, BambooId, BambooId + "-m", BambooId + "-g"]);
        // STRETCH-TRAIN-SIGNALS: nanashi's signals, from ExAV 2.0.2.1 and 2.0.2.2 only.
        indexed.UnionWith(["{39356D8C-87AB-479B-AD30-4F46892D6DFE}", "{6295C4D1-899D-4CB4-BCF6-BE9DFCA840BC}", "{3FCB1229-C7F2-4CF4-A1E6-AC27636CAFA0}"]);
        // The diagonal roads are original forks of the two-lane and one-lane roads; no ExAV save names them.
        indexed.UnionWith(["{7685544B-1E5D-4434-8967-5FB5E6EFEE17}", "{FCD3E3F4-E7D2-4B91-9A80-D2E57BF8E98B}"]);
        Assert.Equal(indexed.Order(StringComparer.Ordinal), catalog.Order(StringComparer.Ordinal));
        Assert.True(BaseOnly().TryGet(LegacyContributionResolver.DefaultBellId, out var bell));
        Assert.Equal("trainDepartureBell", bell.Type);
    }

    [Theory]
    [InlineData(BambooId)]
    [InlineData(BambooId + "-m")]
    [InlineData(BambooId + "-g")]
    public void BambooForestsFromThe2005PluginSetBindTheRestoredSpecies(string id)
    {
        var resolved = LegacyContributionResolver.Resolve(id, bell: false, BaseOnly());
        Assert.Equal(new(id, LegacyResolutionTier.Exact, id, "land", PreparedContentCatalog.BundledPackId), resolved);
        var definition = TerrainProfiles.Bundled.Resolve(new(PreparedContentCatalog.BundledPackId, id, id));
        Assert.Equal((6, 10, 100L), (definition.TreeSpriteCount, definition.TreeDensity, definition.Price));
    }

    [Theory]
    [InlineData(OsakaCastle, 0)]
    [InlineData(OsakaCastleSecondCommercial, 1)]
    [InlineData(OsakaCastle + "-gs-0:0", 0)]
    [InlineData(OsakaCastle + "-gs-0:1", 1)]
    public void OsakaCastleAliasesBindTheMatchingPlaceableSprite(string sourceId, int sprite)
    {
        var catalog = BaseOnly();
        var definitions = LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled);
        var childId = OsakaCastle + "-0:" + sprite;
        var aliased = LegacyContributionResolver.Resolve(sourceId, bell: false, catalog);
        Assert.Equal(LegacyResolutionTier.Generated, aliased.Tier);
        Assert.Equal(sourceId, aliased.Id);
        Assert.Equal(childId, aliased.TargetId);
        Assert.Equal(sprite, aliased.Sprite);
        var structure = Assert.IsType<CityStructureDefinition>(definitions.Structure(aliased));
        Assert.Equal((childId, 2, 2, 4, 500000000L), (structure.Reference.ContributionId,
            structure.SizeX, structure.SizeY, structure.MaximumHeight, structure.UnitPrice));
        Assert.True(structure.ComputerCannotBuild);
        Assert.Equal(structure, definitions.Structure(LegacyContributionResolver.Resolve(childId, bell: false, catalog)));

        var empty = LegacyContributionCatalog.Create([]);
        Assert.Equal(LegacyResolutionTier.Omitted, LegacyContributionResolver.Resolve(sourceId, bell: false, empty).Tier);
    }

    [Theory]
    [InlineData("{39A2426B-3B43-4B0F-9BFD-F6850EE9476A}", "{39A2426B-3B43-4B0F-9BFD-F6850EE9476A}-gs", 1, 1, 0, 0)] // one variant
    [InlineData("{23BCFE49-F037-47DF-8D24-9D89749762B7}-3", "{23BCFE49-F037-47DF-8D24-9D89749762B7}-2gs", 1, 1, 0, 0)] // renumbered selector
    [InlineData("{D0D3AF45-5948-4258-939F-BBA961F597C8}", "{E28FF253-365D-49A8-9905-86701E25A1C8}-gs", 1, 4, 0, 1)] // another facing
    [InlineData("{943DFED0-5663-47D6-B99A-F40E1CD7A5C9}", "{9350804F-6BF4-41B1-8DBE-2DF5F209D433}-gs", 1, 4, 0, 1)] // variable height
    [InlineData("{351E5A00-B2E8-4920-BA2B-F943A0597B90}", "{351E5A00-B2E8-4920-BA2B-F943A0597B90}-gs", 1, 1, 0, 0)] // variable height, not merged with its neighbours
    [InlineData("{6C9498F6-839C-464F-B824-26DFA4154ED7}", "{6C9498F6-839C-464F-B824-26DFA4154ED7}-gs", 1, 1, 0, 0)] // variable height, one variant
    [InlineData("{C44CF4C8-F4EE-4375-B04A-10C06BDD3E44}", "{0290147F-5B99-463B-978A-E4900510D64E}-gs", 1, 4, 0, 3)] // last of four
    [InlineData("{95D1C7A1-0818-44BB-9469-3167E9E1213B}", "{2DECFAE6-7B81-4B07-9C1C-1E419DF7FAB8}-gs", 1, 2, 0, 1)] // third selector of a mixed plugin
    [InlineData("{138ED158-FCC1-4FC0-8060-C768FF6F32FB}", "{D4ED7A69-2849-49BC-8A72-05B334E2D7B3}-gs", 1, 4, 0, 2)] // third of four
    [InlineData("{D50BA778-25F4-465B-8A73-4\\6C15F-building0002}", "{D50BA778-25F4-465B-8A73-4\\6C15F-building0002}-gs", 1, 1, 0, 0)] // literal backslash in the ID
    [InlineData("{7EDDCD3E-C592-4692-CDR2-9603E8E6CF18}-B", "{7EDDCD3E-C592-4692-CDR1-9603E8E6CF18}-Ags", 4, 2, 1, 1)] // color and facing
    [InlineData("{rk-miato-n002}-0:0", "{rk-minato-n001}-gs", 1, 2, 0, 1)] // the original was a GenericStructure too
    [InlineData("{rk-miato-n009}", "{rk-minato-n010}-gs", 1, 2, 0, 0)] // and a commercial building in earlier sets
    [InlineData("{TYPHOON-SUPERL-YOKADO-7567171D3CEF}", "{TYPHOON-SUPERL-YOKADO-7567171D3CEF}-gs", 1, 1, 0, 0)] // supermarket, once kept as the original
    [InlineData("{TYPHOON-Military-Rader1-7567171D3CEF}", "{TYPHOON-Military-Rader1-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{TYPHOON-Military-Rader2-7567171D3CEF}", "{TYPHOON-Military-Rader2-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{TYPHOON-Military-Rader3-7567171D3CEF}", "{TYPHOON-Military-Rader3-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{TYPHOON-Military-F-15DJ2-7567171D3CEF}", "{TYPHOON-Military-F-15DJ2-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{TYPHOON-Military-Rader1B-7567171D3CEF}-0:0", "{TYPHOON-Military-Rader1-7567171D3CEF}-gs", 1, 1, 0, 0)] // the companion plugin of the same radars and fighter
    [InlineData("{TYPHOON-Military-Rader2B-7567171D3CEF}-0:0", "{TYPHOON-Military-Rader2-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{TYPHOON-Military-Rader3C-7567171D3CEF}-0:0", "{TYPHOON-Military-Rader3-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{TYPHOON-Military-F-15DJ2B-7567171D3CEF}-0:0", "{TYPHOON-Military-F-15DJ2-7567171D3CEF}-gs", 1, 1, 0, 0)]
    [InlineData("{D5810FA5-8DF4-4235-8D5A-C5BEA7828962}-1-0:0", "{D5810FA5-8DF4-4235-8D5A-C5BEA7828962}-0", 1, 2, 0, 1)] // two selectors joined
    public void AdditionalPluginSetOriginalsBindTheirConvertedSprite(string sourceId, string parent, int colors, int sprites, int color, int sprite)
    {
        const string pack = "exav-additional-v2-nonfree";
        var converted = LegacyContributionCatalog.Create([new(parent, LegacyGeneratedRecipe.GenericStructureType, pack, new(colors, sprites))]);
        Assert.Equal(new(sourceId, LegacyResolutionTier.Generated, $"{parent}-{color}:{sprite}", LegacyGeneratedRecipe.GenericStructureType, pack, color, sprite),
            LegacyContributionResolver.Resolve(sourceId, bell: false, converted));

        // A set that still loads the original keeps it.
        var original = LegacyContributionCatalog.Create([new(sourceId, "commercial", pack)]);
        Assert.Equal(new(sourceId, LegacyResolutionTier.Exact, sourceId, "commercial", pack), LegacyContributionResolver.Resolve(sourceId, bell: false, original));
        Assert.Equal(LegacyResolutionTier.Omitted, LegacyContributionResolver.Resolve(sourceId, bell: false, BaseOnly()).Tier);
    }

    [Theory]
    [InlineData("{8FC8DE03-C9FD-4154-B097-0165ADC2C849}", "{98619BD4-46C3-4B91-85FE-11147914F2A5}-A")]
    [InlineData(AyasePierId, "{98619BD4-46C3-4B91-85FE-11147914F2A5}-B")]
    [InlineData("{8A245079-053D-4A9E-AC8B-43292512BBD3}", "{98619BD4-46C3-4B91-85FF-11147914F2A5}-A")]
    [InlineData("{CBCF4E66-6BA3-4A06-95A0-161E6C95F7EB}", "{98619BD4-46C3-4B91-85FF-11147914F2A5}-B")]
    public void AyasePiersBindTheBundledPierThatReplacedThem(string sourceId, string targetId)
    {
        var resolved = LegacyContributionResolver.Resolve(sourceId, bell: false, BaseOnly());
        Assert.Equal(new(sourceId, LegacyResolutionTier.Exact, targetId, "railStationary", PreparedContentCatalog.BundledPackId), resolved);
        var binding = LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled).Rail(resolved, RailwayHandler.Stationary);
        Assert.Equal(targetId, binding!.Reference.ContributionId);
        Assert.Equal((1, 1, 1), (binding.Stationary!.SizeX, binding.Stationary.SizeY, binding.Stationary.Height));
        Assert.Equal(LegacyResolutionTier.Omitted, LegacyContributionResolver.Resolve(sourceId, bell: false, LegacyContributionCatalog.Create([])).Tier);
    }

    [Fact]
    public void IndexNamesPluginsAndUnknownIds()
    {
        var index = LegacyIdentityIndex.Shipped;
        var bell = Assert.Single(index.Find(LegacyContributionResolver.DefaultBellId));
        Assert.Equal(("bundled", "system", LegacyIdentityForm.Explicit), (bell.Plugin.Suite.Id, bell.Plugin.Directory, bell.Form));
        Assert.Equal("システム (system)", index.Name(LegacyContributionResolver.DefaultBellId));

        // V1 is a strict subset of V2 (RESOLVE-F04): both name it, newest first.
        var car = index.Find("{CyberExpress1703d-E233-Keiyo}-h");
        Assert.Equal(["v2", "v1"], car.Select(m => m.Plugin.Suite.Id));
        Assert.All(car, m => Assert.Equal(("1703d.E233_keiyo", "いっちー"), (m.Plugin.Directory, m.Plugin.Author)));

        // A PluginsExtra-only ID is named from the historical ledger.
        Assert.Equal(["extra"], index.Find("{817B808C-0B1D-49FF-9756-0AF6EAA07BA9}").Select(m => m.Plugin.Suite.Id));

        // Generated forms (the 0.4 sample's): every suite whose parent recipe holds the child.
        var generated = index.Find("{HEUER-0002-BUTURYU-STRUCTURE-0002}-0:1");
        Assert.Equal(["v2", "v1", "extra"], generated.Select(m => m.Plugin.Suite.Id));
        Assert.All(generated, m => Assert.Equal((LegacyIdentityForm.Generated, "{HEUER-0002-BUTURYU-STRUCTURE-0002}", 0, 1), (m.Form, m.ParentId, m.Color, m.Sprite)));
        Assert.Empty(index.Find("{HEUER-0002-BUTURYU-STRUCTURE-0002}-0:9"));
        Assert.Empty(index.Find("{HEUER-0002-BUTURYU-STRUCTURE-0002}-0:01"));

        // RESOLVE-F05/F07: the 0.4 sample's pier is named by the historical suites, ExAV's own bundled copy first.
        var pier = index.Find(AyasePierId);
        Assert.Equal(["exav-releases", "freetrain-se", "freetrain-se"], pier.Select(m => m.Plugin.Suite.Id));
        Assert.Equal("もっと橋脚 (org.kohsuke.freetrain.stationary.ayase)", index.Name(AyasePierId));
        // RESOLVE-F07: a historical suite names only IDs no P10-05 suite names, so it adds no "Also in" line there.
        foreach (var suite in index.Suites.Where(s => !P10Suites.Contains(s.Id)))
            Assert.All(index.ExplicitIds(suite.Id), e => Assert.DoesNotContain(index.Find(e.Id), m => P10Suites.Contains(m.Plugin.Suite.Id)));

        // An ID in no suite.
        Assert.Empty(index.Find(UnknownId));
        Assert.Equal("unknown plugin " + UnknownId, index.Name(UnknownId));
        Assert.Equal("不明なプラグイン " + UnknownId, index.Name(UnknownId, "ja"));
    }

    [Theory]
    [InlineData("{P}-0:0", true, "{P}", 0, 0)]
    [InlineData("{P}-12:345", true, "{P}", 12, 345)]
    [InlineData("{596DBDBE-FC80-413A-C477-94D33698BC6D}-00-0:0", true, "{596DBDBE-FC80-413A-C477-94D33698BC6D}-00", 0, 0)]
    [InlineData("{P}-01:0", false, "", 0, 0)]
    [InlineData("{P}-0:1234567890", false, "", 0, 0)]
    [InlineData("{9010800E-7017-4cdc-96AE-DF03C2622EF0}-2,0", false, "", 0, 0)]
    [InlineData("{09CBFF10-DEB3-4E73-C477-5AA0A516EB6D}-f2", false, "", 0, 0)]
    [InlineData("-0:0", false, "", 0, 0)]
    public void GeneratedIdForm(string id, bool generated, string parent, int color, int sprite)
    {
        // RESOLVE-F01: -2,0 and -fN are explicit manifest IDs, not generated forms.
        Assert.Equal(generated, LegacyGeneratedId.TryParse(id, out var p, out var c, out var s));
        Assert.Equal((parent, color, sprite), (p, c, s));
    }

    // ------------------------------------------------------------------ tiers

    [Fact]
    public void TiersFollowTheRules()
    {
        var pack = new LegacyCatalogEntry[]
        {
            new("{P}", LegacyGeneratedRecipe.GenericStructureType, "pack", new(2, 3)),
            new("{P}-1:1", "commercial", "pack"),
            new("{C}", "commercial", "pack"),
        };
        var catalog = LegacyContributionCatalog.Create(BundledEntries().Concat(pack));
        var r = LegacyContributionResolver.Resolve("{P}-1:2", bell: false, catalog);
        Assert.Equal(new LegacyResolvedId("{P}-1:2", LegacyResolutionTier.Generated, "{P}", "GenericStructure", "pack", 1, 2), r);
        Assert.True(r.Kept);
        // An exact child wins over its generated form.
        Assert.Equal(LegacyResolutionTier.Exact, LegacyContributionResolver.Resolve("{P}-1:1", false, catalog).Tier);
        // Outside the recipe, a non-GenericStructure parent or no parent: omitted.
        foreach (var id in new[] { "{P}-2:0", "{P}-0:3", "{P}-01:0", "{C}-0:0", "{Q}-0:0", UnknownId })
        {
            var omitted = LegacyContributionResolver.Resolve(id, false, catalog);
            Assert.Equal(new LegacyResolvedId(id, LegacyResolutionTier.Omitted, null, null, null), omitted);
            Assert.False(omitted.Kept);
        }
        // Bells (D1): a known bell is exact, an unknown one becomes the bundled default bell.
        Assert.Equal(LegacyResolutionTier.Exact, LegacyContributionResolver.Resolve("{87B1BA1B-C18F-4E39-AD50-245255F34388}", true, catalog).Tier);
        Assert.Equal(new LegacyResolvedId("{BELL}", LegacyResolutionTier.DefaultBell, LegacyContributionResolver.DefaultBellId, "trainDepartureBell",
            PreparedContentCatalog.BundledPackId), LegacyContributionResolver.Resolve("{BELL}", true, catalog));
        Assert.Equal(LegacyResolutionTier.Omitted, LegacyContributionResolver.Resolve("{BELL}", false, catalog).Tier);
        var noDefault = LegacyContributionCatalog.Create(BundledEntries().Where(e => e.Id != LegacyContributionResolver.DefaultBellId));
        Assert.Equal(LegacyResolutionTier.Omitted, LegacyContributionResolver.Resolve("{BELL}", true, noDefault).Tier);
    }

    [Fact]
    public void CatalogReadsRecipesAndRejectsCollisions()
    {
        static JsonElement Declaration(params string[] tags) => JsonSerializer.SerializeToElement(new
        {
            tag = "contribution", attributes = new { }, text = "",
            children = tags.Select(t => new { tag = t, attributes = new { }, text = "", children = Array.Empty<object>() }),
        });
        Assert.Equal(new LegacyGeneratedRecipe(1, 3), LegacyGeneratedRecipe.FromDeclaration(Declaration("name", "picture", "sprite", "pictures")));
        Assert.Equal(new LegacyGeneratedRecipe(2, 1), LegacyGeneratedRecipe.FromDeclaration(Declaration("spriteType", "colorVariation", "sprites", "height")));
        var error = Assert.Throws<InvalidDataException>(() => LegacyContributionCatalog.Create(
            BundledEntries().Append(new(LegacyContributionResolver.DefaultBellId, "trainDepartureBell", "pack"))));
        Assert.Contains("fto-bundled and pack", error.Message);
    }

    // ------------------------------------------------------------------ samples

    [Fact]
    public void BaseOnlyResolutionMatchesTheRecord()
    {
        var catalog = BaseOnly();
        foreach (var (path, model) in Samples())
        {
            var record = SampleRecord(path);
            var resolution = LegacyContributionResolver.Resolve(model, catalog);
            // One outcome per reference, in model order; one per listener population.
            Assert.Equal(model.Contributions, resolution.Outcomes.Select(o => o.Reference));
            Assert.Equal(model.Listeners.Where(l => l.Population is not null).Select(l => l.SourceId), resolution.Populations.Select(p => p.ListenerId));
            Assert.Equal(record.GetProperty("populationIds").GetInt32(), resolution.Populations.Select(p => p.Resolution.Id).Distinct().Count());
            Assert.Equal(record.GetProperty("ids").GetInt32(), resolution.Ids.Count);
            Assert.Equal(Counts(record.GetProperty("baseOnly")), DistinctTiers(resolution));
            Assert.Equal(record.GetProperty("unknownIds").EnumerateArray().Select(e => e.GetString()), resolution.Ids.Where(i => i.Identity.Count == 0).Select(i => i.Id));
            // Each distinct ID is named by its first suite as the record counts it.
            var first = resolution.Ids.GroupBy(i => i.Identity.FirstOrDefault()?.Plugin.Suite.Id ?? "unknown").ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(Counts(record.GetProperty("firstSuite")), first);
            Assert.All(resolution.Ids, i => Assert.Equal(i.References, i.Kept + i.Substituted + i.Omitted));
            output.WriteLine($"{path}: {resolution.Outcomes.Count} references, {resolution.Count(LegacyResolutionTier.Exact)} exact, " +
                $"{resolution.Count(LegacyResolutionTier.Omitted)} omitted; {resolution.Populations.Count} populations; " +
                string.Join(", ", resolution.Outcomes.GroupBy(o => o.Reference.Family).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => $"{g.Key} {g.Count(o => o.Resolution.Kept)}/{g.Count()}")));
        }
    }

    [Fact]
    public void WithV2ResolutionMatchesTheRecord()
    {
        var catalog = WithV2();
        foreach (var (path, model) in Samples())
        {
            var record = SampleRecord(path);
            var resolution = LegacyContributionResolver.Resolve(model, catalog);
            Assert.Equal(Counts(record.GetProperty("withV2")), DistinctTiers(resolution));
            // Every generated-form ID resolves to its V2 parent with the recorded indexes.
            foreach (var row in record.GetProperty("generatedForm").EnumerateArray())
            {
                var outcome = resolution.Outcomes.First(o => o.Reference.Id == row.GetProperty("id").GetString()).Resolution;
                Assert.Equal((LegacyResolutionTier.Generated, row.GetProperty("parent").GetString(), row.GetProperty("color").GetInt32(), row.GetProperty("sprite").GetInt32()),
                    (outcome.Tier, outcome.TargetId, outcome.Color!.Value, outcome.Sprite!.Value));
            }
            output.WriteLine($"{path}: {resolution.Count(LegacyResolutionTier.Generated)} generated references");
        }
    }

    [Fact]
    public void BuildingsSampleResolvesInDetail()
    {
        var model = Model(Buildings);
        var baseOnly = LegacyContributionResolver.Resolve(model, BaseOnly());
        // Base-only: the 5 commercial structures (two slots each) and 2 construction sites are omitted,
        // and the 4 listener populations follow their structures.
        Assert.Equal(new Dictionary<string, int> { ["commercial-structures"] = 10, ["construction-sites"] = 2 },
            baseOnly.Outcomes.Where(o => !o.Resolution.Kept).GroupBy(o => o.Reference.Family).ToDictionary(g => g.Key, g => g.Count()));
        Assert.Equal(4, baseOnly.Populations.Count);
        Assert.All(baseOnly.Populations, p => Assert.Equal(LegacyResolutionTier.Omitted, p.Resolution.Tier));
        Assert.Equal(0, baseOnly.Count(LegacyResolutionTier.DefaultBell));
        var omittedIds = baseOnly.Ids.Where(i => i.Omitted > 0).ToArray();
        Assert.Equal(7, omittedIds.Length);
        Assert.All(omittedIds, i => Assert.Equal("v2", i.Identity[0].Plugin.Suite.Id));
        Assert.All(omittedIds, i => Assert.Equal(LegacyIdentityForm.Generated, i.Identity[0].Form));

        var withV2 = LegacyContributionResolver.Resolve(model, WithV2());
        Assert.All(withV2.Outcomes, o => Assert.True(o.Resolution.Kept));
        Assert.All(withV2.Populations, p => Assert.Equal(LegacyResolutionTier.Generated, p.Resolution.Tier));
    }

    [Fact]
    public void SoapTwinsAndRepeatsResolveEqually()
    {
        static string[] Shape(LegacyResolution r) =>
            r.Outcomes.Select(o => $"{o.Reference.Family}/{o.Reference.Slot}/{o.Reference.Id}/{o.Resolution.Tier}/{o.Resolution.TargetId}")
                .Concat(r.Populations.Select(p => $"population/{p.Resolution.Id}/{p.Resolution.Tier}")).Order(StringComparer.Ordinal).ToArray();
        var catalog = WithV2();
        foreach (var (binary, soap) in new[] { (Stable, StableSoap), (Buildings, BuildingsSoap), (Stadium, StadiumSoap) })
        {
            var a = LegacyContributionResolver.Resolve(Model(binary), catalog);
            Assert.Equal(Shape(a), Shape(LegacyContributionResolver.Resolve(Model(soap), catalog)));
            // Determinism: the same input and catalog give the same outcomes, in the same order.
            var again = LegacyContributionResolver.Resolve(Model(binary), catalog);
            Assert.Equal(a.Outcomes, again.Outcomes);
            Assert.Equal(a.Populations, again.Populations);
            Assert.Equal(a.Ids.Select(i => (i.Id, i.References, i.Kept, i.Omitted)), again.Ids.Select(i => (i.Id, i.References, i.Kept, i.Omitted)));
        }
    }
}
