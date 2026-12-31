using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Content.Loader;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>
/// Multi-pack gameplay content (P12-02/P12-04 design): GenericStructure expansion at preparation,
/// per-pack outputs, server composition, and W1 subset loads. Uses a synthetic optional set; the
/// bundled-only server must stay unchanged.
/// </summary>
public sealed class MultiPackContentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ft-multipack-" + Guid.NewGuid().ToString("N"));
    public MultiPackContentTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch { } }

    private const string Fixed = "{GS-FIXED}";
    private const string Variable = "{GS-VARIABLE}";
    private const string Shop = "{PLAIN-SHOP}";

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string GenericPlugin(string extra = "") => $$"""
        <?xml version="1.0" encoding="utf-8"?>
        <plug-in>
          <title>Generic test</title>
          <author>Test Author</author>
          <contribution type="picture" id="{GS-PICTURE}">
            <picture src="sheet.png" />
          </contribution>
          <contribution type="GenericStructure" id="{{Fixed}}">
            <name>Generic Office</name>
            <design>Type A</design>
            <price>5000000</price>
            <size>2,1</size>
            <height>2</height>
            <population>
              <class name="freetrain.contributions.population.OfficePopulation" />
              <base>40</base>
            </population>
            <spriteType name="hueTransform"><map from="*,0,0" to="255,0,0" /></spriteType>
            <spriteType name="hueTransform"><map from="*,0,0" to="0,0,255" /></spriteType>
            <sprite origin="0,0" offset="32"><picture ref="{GS-PICTURE}" /></sprite>
            <sprite origin="0,0" offset="32" opposite="true"><direction front="south" /><picture ref="{GS-PICTURE}" /></sprite>
            <category byid="1101" />
          </contribution>
          <contribution type="GenericStructure" id="{{Variable}}">
            <group>Generic Tower</group>
            <price>1000000</price>
            <size>1,1</size>
            <minHeight>3</minHeight>
            <maxHeight>6</maxHeight>
            <pictures>
              <top origin="0,0" offset="16"><picture ref="{GS-PICTURE}" /></top>
              <middle origin="0,0" overlay="true"><picture ref="{GS-PICTURE}" /></middle>
              <bottom origin="0,0" offset="16"><picture ref="{GS-PICTURE}" /></bottom>
            </pictures>
            <category byid="1101" />
          </contribution>
          <contribution type="commercial" id="{{Shop}}">
            <group>Plain</group>
            <name>Plain Shop</name>
            <price>1000</price>
            <size>1,1</size>
            <height>1</height>
            <sprite origin="0,0" offset="16"><picture ref="{GS-PICTURE}" /></sprite>
            <category byid="1101" />
          </contribution>
          {{extra}}
        </plug-in>
        """;

    private string CreateSet(string name, string pluginXml)
    {
        var dir = Path.Combine(root, name);
        var plugin = Path.Combine(dir, "plugins", "com.example.generic");
        Directory.CreateDirectory(plugin);
        File.WriteAllText(Path.Combine(dir, "NOTICE.txt"), "Example notice\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "plugin-set.xml"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <plugin-set schemaVersion="1" id="{name}" version="1.0.0">
              <plugins root="plugins" discovery="immediate-children" />
              <credits defaultLocale="en">
                <locale lang="en"><title>Test set</title><text>Synthetic test content.</text></locale>
                <locale lang="ja"><title>テスト</title><text>テスト</text></locale>
              </credits>
              <notice path="NOTICE.txt" />
            </plugin-set>
            """, new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(plugin, "sheet.png"), PluginLoaderTests.CreateRgb8Png(128, 128));
        File.WriteAllText(Path.Combine(plugin, "plugin.xml"), pluginXml, new UTF8Encoding(false));
        return dir;
    }

    private PreparedPackSummary Prepare(string name = "test-generic", string? pluginXml = null)
    {
        var core = Path.Combine(RepoRoot(), "content/core");
        var cache = Path.Combine(root, "cache");
        return PluginPackCompiler.PrepareSet(CreateSet(name, pluginXml ?? GenericPlugin()), cache, core,
            referencePacks: [PreparedContentCatalog.BundledPack]);
    }

    private static JsonDocument Read(PreparedPackSummary pack, string file) =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(pack.CacheDirectory, file)));

    [Fact]
    public void Generic_structure_expands_into_ordinary_children_with_a_selector_parent()
    {
        var pack = Prepare();
        using var catalog = Read(pack, "catalog.json");
        var rows = catalog.RootElement.GetProperty("contributions").EnumerateArray()
            .ToDictionary(r => r.GetProperty("id").GetString()!);
        var recipes = catalog.RootElement.GetProperty("renderRecipes").EnumerateArray()
            .ToDictionary(r => r.GetProperty("id").GetString()!);

        // Parent: a selector record with a metadata recipe.
        var parent = rows[Fixed];
        Assert.Equal("GenericStructure", parent.GetProperty("type").GetString());
        Assert.Equal("Type A", parent.GetProperty("design").GetString());
        Assert.Equal("fixed", parent.GetProperty("structureKind").GetString());
        Assert.Equal(2, parent.GetProperty("colors").GetInt32());
        Assert.Equal(2, parent.GetProperty("sprites").GetInt32());
        // Sprite 1 names SOUTH (ExAV's misspelled comparison is corrected); every other facing defaults to sprite 0.
        Assert.Equal(new[] { 0, 0, 0, 0, 1, 0, 0, 0 }, parent.GetProperty("directions").EnumerateArray().Select(d => d.GetInt32()));
        Assert.Equal("metadata", recipes[Fixed].GetProperty("handler").GetString());

        // Children: {parent}-{color}:{sprite}, color-major, commercial with the parent's fields.
        var children = rows.Values.Where(r => r.TryGetProperty("generatedFrom", out var g) && g.GetString() == Fixed).ToArray();
        Assert.Equal(new[] { "{GS-FIXED}-0:0", "{GS-FIXED}-0:1", "{GS-FIXED}-1:0", "{GS-FIXED}-1:1" },
            children.Select(c => c.GetProperty("id").GetString()));
        foreach (var child in children)
        {
            var id = child.GetProperty("id").GetString()!;
            Assert.Equal("commercial", child.GetProperty("type").GetString());
            Assert.Equal("Generic Office", child.GetProperty("name").GetString());
            Assert.Equal(5000000, child.GetProperty("price").GetInt64());
            Assert.Equal(2, child.GetProperty("height").GetInt32());
            Assert.Equal("OfficePopulation", child.GetProperty("population").GetProperty("kind").GetString());
            var opposite = id.EndsWith(":1", StringComparison.Ordinal);
            Assert.Equal(opposite ? new[] { 1, 2 } : new[] { 2, 1 }, child.GetProperty("size").EnumerateArray().Select(v => v.GetInt32()));
            Assert.Equal("fixed-3d", recipes[id].GetProperty("handler").GetString());
            Assert.Equal("ready", recipes[id].GetProperty("status").GetString());
            // The color is the child's sprite effect.
            var effect = recipes[id].GetProperty("frames").EnumerateArray().First(f => f.GetProperty("status").GetString() == "ready").GetProperty("effect");
            Assert.Equal("hue", effect.GetProperty("kind").GetString());
            Assert.Equal(child.GetProperty("color").GetInt32() == 0 ? 255 : 0, effect.GetProperty("targets")[0][0].GetInt32());
        }

        // A variable-height generic child: minHeight from the parent, middle at size.x*8, overlay honored.
        var tower = rows["{GS-VARIABLE}-0:0"];
        Assert.Equal("varHeightBuilding", tower.GetProperty("type").GetString());
        Assert.Equal("Generic Tower", tower.GetProperty("name").GetString());
        Assert.Equal(3, tower.GetProperty("minHeight").GetInt32());
        Assert.Equal(6, tower.GetProperty("maxHeight").GetInt32());
        var towerRecipe = recipes["{GS-VARIABLE}-0:0"];
        Assert.True(towerRecipe.GetProperty("fields").GetProperty("overlay").GetBoolean());
        var middle = towerRecipe.GetProperty("frames").EnumerateArray().Single(f => f.GetProperty("key").GetString()!.StartsWith("middle/", StringComparison.Ordinal));
        // Without an offset the 2D loader's height is its Z: size.x*8 = 8 here (the direct constructor uses 16).
        Assert.Equal(8 + 16, middle.GetProperty("rectangle")[3].GetInt32());
        Assert.Equal(1, rows.Values.Count(r => r.TryGetProperty("generatedFrom", out var g) && g.GetString() == Variable));
    }

    [Fact]
    public void Generic_structure_design_is_localizable_and_reaches_the_browse_document()
    {
        static string Localized(string source) => GenericPlugin($$"""
            <localizations schemaVersion="1" sourceLocale="en">
              <locale lang="ja">
                <text contribution="{{Fixed}}" field="design" source="{{source}}">タイプA</text>
              </locale>
            </localizations>
            """);
        var pack = Prepare("test-design", Localized("Type A"));
        using var browse = Read(pack, "browse.json");
        var row = browse.RootElement.GetProperty("contributions").EnumerateArray().Single(r => r.GetProperty("id").GetString() == Fixed);
        Assert.Equal("Type A", row.GetProperty("design").GetString());
        var entry = browse.RootElement.GetProperty("localizations").GetProperty("com.example.generic")
            .GetProperty("locales").GetProperty("ja").GetProperty(Fixed + "/design");
        Assert.Equal("Type A", entry.GetProperty("source").GetString());
        Assert.Equal("タイプA", entry.GetProperty("text").GetString());

        var error = Assert.Throws<PluginLoadException>(() => Prepare("test-stale-design", Localized("Type B")));
        Assert.Contains("Stale localization for 'design'", error.Message);
    }

    [Fact]
    public void Mixed_fixed_and_variable_sprite_nodes_are_a_preparation_error()
    {
        var xml = GenericPlugin().Replace("""<sprite origin="0,0" offset="32"><picture ref="{GS-PICTURE}" /></sprite>""",
            """<pictures><top origin="0,0"><picture ref="{GS-PICTURE}" /></top><middle origin="0,0"><picture ref="{GS-PICTURE}" /></middle></pictures>""",
            StringComparison.Ordinal);
        var error = Assert.Throws<PluginLoadException>(() => Prepare("test-mixed", xml));
        Assert.Contains("not available together", error.Message);
    }

    [Fact]
    public void Optional_outputs_keep_browser_payloads_small_and_shard_recipes_per_plugin()
    {
        var pack = Prepare();
        using var profiles = Read(pack, "profiles.json");
        var p = profiles.RootElement;
        Assert.Equal(1, p.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("test-generic", Assert.Single(p.GetProperty("requiredPacks").EnumerateArray()).GetProperty("id").GetString());
        // Children are expanded from selector rows by the reader, not listed.
        var structures = p.GetProperty("cityProfile").GetProperty("structures").EnumerateArray().ToArray();
        Assert.Equal(Shop, Assert.Single(structures).GetProperty("reference").GetProperty("contributionId").GetString());
        var selectors = p.GetProperty("genericStructures").EnumerateArray().ToArray();
        Assert.Equal(new[] { Fixed, Variable }, selectors.Select(s => s.GetProperty("reference").GetProperty("contributionId").GetString()));
        Assert.Equal(new[] { false, true }, selectors[0].GetProperty("opposite").EnumerateArray().Select(v => v.GetBoolean()));

        using var browse = Read(pack, "browse.json");
        var b = browse.RootElement;
        Assert.DoesNotContain(b.GetProperty("contributions").EnumerateArray(), r => r.TryGetProperty("generatedFrom", out _));
        var shard = Assert.Single(b.GetProperty("shards").EnumerateArray());
        Assert.Equal("com.example.generic", shard.GetProperty("pluginId").GetString());
        var shardUrl = shard.GetProperty("url").GetString()!;
        Assert.EndsWith(PluginPackCompiler.ShardName("com.example.generic"), shardUrl);
        using var shardDocument = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(pack.CacheDirectory, PluginPackCompiler.ShardName("com.example.generic"))));
        Assert.Equal(1 + 2 + 4 + 1 + 1, shardDocument.RootElement.GetProperty("renderRecipes").GetArrayLength());

        using var preparedPack = Read(pack, "prepared-pack.json");
        Assert.EndsWith("/browse.json", preparedPack.RootElement.GetProperty("browseUrl").GetString());
    }

    [Fact]
    public void Composed_profile_binds_children_owns_system_definitions_in_the_bundled_pack_and_is_identity_free_when_empty()
    {
        Assert.Same(RailwayProfiles.Bundled, ContentProfiles.Compose(PreparedContentCatalog.Bundled, []));
        Assert.Same(RailwayProfiles.Bundled, OptionalPluginRegistry.Empty.Profile);

        var registry = OptionalPluginRegistry.Load([Prepare().CacheDirectory]);
        var profile = registry.Profile;
        Assert.Equal(new[] { PreparedContentCatalog.BundledPackId, "test-generic" }.Order(StringComparer.Ordinal),
            profile.Terrain.Packs.Select(p => p.Id));
        // Packs sort by ID; the system pack is still the bundled one.
        Assert.Equal(PreparedContentCatalog.BundledPackId, profile.TrafficOwner.PackId);
        Assert.Equal(PreparedContentCatalog.BundledPackId, profile.City!.PropertyDefinition.PackId);
        var child = profile.City.Structure(new("test-generic", "{GS-FIXED}-1:1", "{GS-FIXED}-1:1"));
        Assert.Equal((CityStructureKind.Fixed, 1, 2, 2, 5000000L), (child.Kind, child.SizeX, child.SizeY, child.MaximumHeight, child.UnitPrice));
        var tower = profile.City.Structure(new("test-generic", "{GS-VARIABLE}-0:0", "{GS-VARIABLE}-0:0"));
        Assert.Equal((CityStructureKind.Variable, 3, 6), (tower.Kind, tower.MinimumHeight, tower.MaximumHeight));
        Assert.Throws<ArgumentException>(() => profile.City.Structure(new("test-generic", Fixed, Fixed)));
        Assert.Equal(RailwayProfiles.Bundled.City!.Structures.Length + 4 + 1 + 1, profile.City.Structures.Length);
        // Every bundled binding is still present, in order, ahead of the optional ones.
        Assert.Equal(RailwayProfiles.Bundled.Bindings, profile.Bindings.Take(RailwayProfiles.Bundled.Bindings.Length));
        Assert.Empty(ContentProfiles.LastDiagnostics);

        // The browser's composed bundle names the same packs.
        var composed = JsonDocument.Parse(registry.ComposedProfilesBytes!).RootElement;
        Assert.Equal(profile.Terrain.Packs.Select(p => p.Id), composed.GetProperty("cityProfile").GetProperty("requiredPacks")
            .EnumerateArray().Select(p => p.GetProperty("id").GetString()));
        var selectors = composed.GetProperty("genericStructures").EnumerateArray().ToArray();
        Assert.Equal(65, selectors.Length);
        var bundledSelector = Assert.Single(selectors, row =>
            row.GetProperty("reference").GetProperty("packId").GetString() == PreparedContentCatalog.BundledPackId &&
            row.GetProperty("reference").GetProperty("contributionId").GetString() == "{12CA8CE9-7D92-44CA-BB96-47C4A60A8316}");
        Assert.Equal(2, bundledSelector.GetProperty("sprites").GetInt32());
        Assert.Equal(registry.ComposedProfilesBytes, registry.ReadFile(registry.Content.Profiles!.Url));
    }

    [Fact]
    public void A_bundled_only_save_loads_under_the_composed_profile_and_a_generic_child_persists()
    {
        var profile = OptionalPluginRegistry.Load([Prepare().CacheDirectory]).Profile;
        // Explicit resolvers: the process-wide active profile stays bundled for other tests.
        TerrainProfile? Terrain(string r, string c, IEnumerable<TerrainPack> p) => profile.Terrain.Covers(r, c, p) ? profile.Terrain : null;
        RailwayProfile? Railway(string r, string c, IEnumerable<TerrainPack> p) =>
            r == RailwayProfile.Ruleset && c == RailwayProfile.ContentVersion && profile.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? profile : null;

        static MixedSessionState Empty(RailwayProfile rail)
        {
            var t = new TerrainWorld(rail.Terrain, "Composed", new(40, 32, 16), 0, Enumerable.Repeat(new TerrainCell(2), 40 * 32), new(1, []), []);
            var world = new MixedWorld(rail, t, new(1, []), [], [], city: CityGraph.Empty(rail.City!, t.Space));
            return new(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(40, 32, 16), 0)),
                clock: new(1980, 0, []), random: new RandomStreams(7).Capture());
        }
        // W1: a world saved by a bundled-only server is widened on load.
        var bundledSave = SaveCodec.Write(Empty(RailwayProfiles.Bundled));
        var widened = SaveCodec.ReadWorld(bundledSave, Terrain, Railway).Mixed!;
        Assert.Same(profile, widened.World.Profile);
        Assert.Contains("\"test-generic\"", Encoding.UTF8.GetString(SaveCodec.Write(widened)));
        // A composed save does not load on a bundled-only server (it needs a pack that is absent).
        Assert.Throws<InvalidDataException>(() => SaveCodec.ReadWorld(SaveCodec.Write(widened), TerrainProfiles.Resolve, RailwayProfiles.Resolve));

        // A GenericStructure child is an ordinary fixed structure: build it, save, reopen, finish.
        var child = new DefinitionReference("test-generic", "{GS-FIXED}-0:1", "{GS-FIXED}-0:1");
        var s = widened;
        s = FixedCityConstruction.Commit(s, FixedCityConstruction.Preview(new(s.Construction, s.Clock.Capture(), s.Random.Capture()), new(14, 12, 2), child));
        var site = Assert.Single(s.World.City!.State.Structures);
        Assert.Equal(child, site.Definition);
        var bytes = SaveCodec.Write(s);
        var reopened = SaveCodec.ReadWorld(bytes, Terrain, Railway).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
        for (var i = 0; i < 15000 && reopened.World.City!.State.Structures.Any(o => !o.Construction.IsEmpty); i++) reopened.AdvanceOneMinute();
        Assert.All(reopened.World.City!.State.Structures, o => Assert.Empty(o.Construction));
        Assert.Equal(SaveCodec.Write(reopened), SaveCodec.Write(SaveCodec.ReadWorld(SaveCodec.Write(reopened), Terrain, Railway).Mixed!));
    }

    // The AdditionalPluginSet replaces original plugins with GenericStructure conversions under the same
    // pack ID, and need not change its version.
    private const string AdditionalPack = "exav-additional-v2-nonfree";
    private const string RetiredOffice = "{D50BA778-25F4-465B-8A73-4\\6C15F-building0002}";
    private const string RetiredTower = "{0290147F-5B99-463B-978A-E4900510D64E}";
    private const string RetiredSecondTower = "{131FA597-1242-44A8-9AFE-5BF09AC94C6B}";

    private static string RetiredPlugin(bool converted)
    {
        static string Tower(int x) => $"""
            <pictures>
              <top origin="{x},0" offset="16"><picture ref="{"{GS-PICTURE}"}" /></top>
              <middle origin="{x},0" offset="16"><picture ref="{"{GS-PICTURE}"}" /></middle>
              <bottom origin="{x},0" offset="16"><picture ref="{"{GS-PICTURE}"}" /></bottom>
            </pictures>
            """;
        static string Building(string type, string id, string fields, string population, string art) => $"""
            <contribution type="{type}" id="{id}">
              <group>Offices</group><name>Office</name><price>32000000</price>{fields}
              <population><class name="freetrain.contributions.population.{population}" /><base>600</base></population>
              {art}
              <category byid="1101" />
            </contribution>
            """;
        const string office = "<size>2,1</size><height>3</height>";
        const string tower = "<size>1,1</size><minHeight>3</minHeight><maxHeight>10</maxHeight>";
        const string sprite = """<sprite origin="0,0" offset="32"><picture ref="{GS-PICTURE}" /></sprite>""";
        return GenericPlugin(converted
            // Like the real pair, the conversion corrects the office's population.
            ? Building("GenericStructure", RetiredOffice + "-gs", office, "OfficePopulation", sprite) +
              Building("GenericStructure", RetiredTower + "-gs", tower, "OfficePopulation", Tower(0) + Tower(32))
            : Building("commercial", RetiredOffice, office, "ResidentialPopulation", sprite) +
              Building("varHeightBuilding", RetiredTower, tower, "OfficePopulation", Tower(0)) +
              Building("varHeightBuilding", RetiredSecondTower, tower, "OfficePopulation", Tower(32)));
    }

    private static MixedSessionState Load(byte[] save, RailwayProfile profile) => SaveCodec.ReadWorld(save,
        (r, c, p) => profile.Terrain.Covers(r, c, p) ? profile.Terrain : null,
        (r, c, p) => r == RailwayProfile.Ruleset && c == RailwayProfile.ContentVersion &&
            profile.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? profile : null).Mixed!;

    // A completed office and tower by a station, and an unfinished tower, saved while the set had the originals.
    private byte[] SaveWithRetiredBuildings()
    {
        var originals = OptionalPluginRegistry.Load([Prepare(AdditionalPack, RetiredPlugin(converted: false)).CacheDirectory]).Profile;
        var s = Load(SaveCodec.Write(CityPersistenceTests.Fixture(callbacks: false)), originals);
        MixedSessionState Build(MixedSessionState at, string id, Location site, int height) => FixedCityConstruction.Commit(at,
            FixedCityConstruction.Preview(new(at.Construction, at.Clock.Capture(), at.Random.Capture()), site, new(AdditionalPack, id, id), selectedHeight: height));
        s = Build(s, RetiredOffice, new(15, 15, 2), 3);
        s = Build(s, RetiredSecondTower, new(12, 16, 2), 5);
        for (var i = 0; i < 20000 && s.World.City!.State.Structures.Any(b => b.Definition.PackId == AdditionalPack && !b.Construction.IsEmpty); i++)
            s.AdvanceOneMinute();
        s = Build(s, RetiredTower, new(18, 14, 2), 4);
        return SaveCodec.Write(s);
    }

    private static void AssertConverted(MixedSessionState old, MixedSessionState loaded)
    {
        var expected = new Dictionary<string, string>
        {
            [RetiredOffice] = RetiredOffice + "-gs-0:0",
            [RetiredTower] = RetiredTower + "-gs-0:0",
            [RetiredSecondTower] = RetiredTower + "-gs-0:1",
        };
        var city = loaded.World.City!;
        var retired = old.World.City!.State.Structures.Where(b => b.Definition.PackId == AdditionalPack).ToArray();
        Assert.Equal(3, retired.Length);
        foreach (var before in retired)
        {
            var child = expected[before.Definition.ContributionId];
            var after = city.Structure(before.Id);
            Assert.Equal(new(AdditionalPack, child, child), after.Definition);
            Assert.Equal((before.Location, before.Height, before.Owned, before.Construction.Length),
                (after.Location, after.Height, after.Owned, after.Construction.Length));
            Assert.Equal(after.Definition, loaded.World.Spatial.Entities.Single(e => e.Id == before.Id).Definition);
        }
        // The listener follows the installed building's population and keeps its stations and land value.
        var office = retired.Single(b => b.Definition.ContributionId == RetiredOffice).Id;
        var was = old.World.Stations!.Listeners.Single(l => l.ProviderId == office);
        var now = loaded.World.Stations!.Listeners.Single(l => l.ProviderId == office);
        Assert.NotEmpty(now.Stations);
        Assert.Equal(was.Stations.ToArray(), now.Stations.ToArray());
        Assert.Equal(("ResidentialPopulation", "OfficePopulation", was.Provider!.LandValue),
            (was.Provider.Population.Kind, now.Provider!.Population.Kind, now.Provider.LandValue));
        // Saving again writes only installed IDs, and the unfinished tower keeps building.
        var saved = SaveCodec.Write(loaded);
        Assert.Equal(saved, SaveCodec.Write(Load(saved, loaded.World.Profile)));
        Assert.DoesNotContain(city.State.Structures, b => expected.ContainsKey(b.Definition.ContributionId));
        for (var i = 0; i < 20000 && loaded.World.City!.State.Structures.Any(b => b.Definition.PackId == AdditionalPack && !b.Construction.IsEmpty); i++)
            loaded.AdvanceOneMinute();
        Assert.All(loaded.World.City!.State.Structures.Where(b => b.Definition.PackId == AdditionalPack), b => Assert.Empty(b.Construction));
    }

    [Fact]
    public void A_save_with_retired_originals_loads_when_the_pack_version_is_unchanged()
    {
        var bytes = SaveWithRetiredBuildings();
        var old = Load(bytes, OptionalPluginRegistry.Load([Prepare(AdditionalPack, RetiredPlugin(converted: false)).CacheDirectory]).Profile);
        var converted = OptionalPluginRegistry.Load([Prepare(AdditionalPack, RetiredPlugin(converted: true)).CacheDirectory]).Profile;
        AssertConverted(old, Load(bytes, converted));
    }

    [Fact]
    public void A_save_with_retired_originals_rebinds_to_a_revised_pack()
    {
        var current = SaveWithRetiredBuildings();
        var old = Load(current, OptionalPluginRegistry.Load([Prepare(AdditionalPack, RetiredPlugin(converted: false)).CacheDirectory]).Profile);
        var bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(current).Replace("\"version\":\"1.0.0\"", "\"version\":\"0.9.0\""));
        var converted = OptionalPluginRegistry.Load([Prepare(AdditionalPack, RetiredPlugin(converted: true)).CacheDirectory]);
        // The server's lookup (NetworkEndpoints.KnownContribution).
        bool Known(string pack, string id) => PreparedContentCatalog.Bundled.FindDefinition(pack, id) != null ||
            PreparedContentCatalog.Bundled.FindRenderRecipe(pack, id) != null || converted.Rules.Any(r => r.FindDefinition(pack, id) != null);
        Assert.False(Known(AdditionalPack, RetiredOffice));

        var analysis = SaveRebind.Analyse(bytes, "old.json", converted.Profile.Terrain.Packs, Known);
        Assert.Equal(SaveRebindStatus.Revised, analysis.Packs.Single(p => p.Id == AdditionalPack).Status);
        Assert.Empty(analysis.Missing);
        Assert.Empty(analysis.Removed);
        Assert.Equal(current, analysis.Rebound); // only the pack version is rewritten; the load binds the new IDs
        AssertConverted(old, Load(analysis.Rebound!, converted.Profile));

        // Without the converted building the original is still reported and blocks the load.
        var blocked = SaveRebind.Analyse(bytes, "old.json", converted.Profile.Terrain.Packs, (pack, id) => id != RetiredTower + "-gs-0:1" && Known(pack, id));
        Assert.Equal([RetiredSecondTower], blocked.Missing.Select(m => m.ContributionId).Distinct());
        Assert.False(blocked.Importable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_checkpoint_that_needs_a_missing_pack_stops_startup_and_is_never_discarded(bool customHost)
    {
        // This process has only the bundled pack active: the server started without the optional pack.
        var saves = Path.Combine(root, "saves");
        Directory.CreateDirectory(saves);
        var file = Path.Combine(saves, "checkpoint.json");
        var checkpoint = SaveWithRetiredBuildings();
        File.WriteAllBytes(file, checkpoint);
        using var storage = new SaveStorage(saves);
        NetworkSession Start() => new(new(), storage, startupWorld: TestWorlds.SmallStartup(),
            hostFactory: customHost ? (epoch, _) => SessionComposition.CreateGeneratedHost(TestWorlds.SmallStartup(), epoch) : null);

        var error = Record.Exception(() => { Start(); });
        Assert.True(File.Exists(file), "The checkpoint was deleted.");
        Assert.Contains(AdditionalPack, Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(checkpoint, File.ReadAllBytes(file));

        // A file that is damaged as well is not a good game: it is still discarded.
        File.WriteAllBytes(file, checkpoint[..^1]);
        Assert.Equal("invalidSave", Start().StartupSaveError);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void City_profile_admits_a_composed_binding_count_beyond_the_old_cap()
    {
        var pack = new TerrainPack("p", "1");
        var bindings = Enumerable.Range(0, 30000).Select(i =>
            new CityContentBinding(new("p", $"road-{i}", $"road-{i}"), "road", "x", "road", false, false)).ToArray();
        var roads = bindings.Select(b => new CityRoadDefinition(b.Reference, "street", "shoulder", 2));
        var profile = new CityProfile([pack], bindings, [], roads, []);
        Assert.Equal(30000, profile.Bindings.Length);
        Assert.Equal(bindings[29999], profile.Binding(bindings[29999].Reference));
        Assert.Throws<ArgumentException>(() => new CityProfile([pack], Enumerable.Range(0, CityProfile.MaximumBindings + 1).Select(i =>
            new CityContentBinding(new("p", $"r{i}", $"r{i}"), "road", "x", "road", false, false)), [], [], []));
    }

    [Fact]
    public void Optional_pole_and_signal_place_without_hardcoded_bundled_guids_and_persist()
    {
        const string poleId = "{OPT-POLE-1}";
        const string signalId = "{OPT-SIGNAL-1}";
        var extra = $$"""
          <contribution type="electricPole" id="{{poleId}}">
            <name>Custom Pole</name>
            <sprite><picture ref="{GS-PICTURE}" /></sprite>
            <category byid="80" />
          </contribution>
          <contribution type="railSignal" id="{{signalId}}">
            <name>Custom Signal</name>
            <side>left</side>
            <picture ref="{GS-PICTURE}" />
            <category byid="80" />
          </contribution>
        """;
        var pack = Prepare("test-pole-signal", GenericPlugin(extra));
        var profile = OptionalPluginRegistry.Load([pack.CacheDirectory]).Profile;
        TerrainProfile? Terrain(string r, string c, IEnumerable<TerrainPack> p) => profile.Terrain.Covers(r, c, p) ? profile.Terrain : null;
        RailwayProfile? Railway(string r, string c, IEnumerable<TerrainPack> p) =>
            r == RailwayProfile.Ruleset && c == RailwayProfile.ContentVersion && profile.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? profile : null;

        var t = new TerrainWorld(profile.Terrain, "Poles", new(40, 32, 16), 0, Enumerable.Repeat(new TerrainCell(2), 40 * 32), new(1, []), []);
        var world = new MixedWorld(profile, t, new(1, []), [], [], city: CityGraph.Empty(profile.City!, t.Space));
        var s = new MixedSessionState(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(40, 32, 16), 0)),
            clock: new(1980, 0, []), random: new RandomStreams(9).Capture());

        // Lay normal rail, then place an optional pole and an optional signal.
        var rail = NormalRailwayConstruction.PreviewBuild(s.World, new(12, 10, 2), new(16, 10, 2));
        Assert.True(rail.Legal, rail.Reason);
        s = s.Successor(s.Revision, NormalRailwayConstruction.Apply(s.Construction, rail, s.Clock.Time), false);

        var polePlan = PoleRailwayConstruction.Preview(s.World, new(13, 10, 2), poleId);
        Assert.True(polePlan.Legal, polePlan.Reason);
        s = s.Successor(s.Revision, PoleRailwayConstruction.Apply(s.Construction, polePlan, s.Clock.Time), false);
        Assert.Equal(poleId, s.World.At(new(13, 10, 2))!.Traffic!.Accessory!.Definition.ContributionId);

        var signalPlan = SignalRailwayConstruction.Preview(s.World, new(15, 10, 2), signalId, 2);
        Assert.True(signalPlan.Legal, signalPlan.Reason);
        s = s.Successor(s.Revision, SignalRailwayConstruction.Apply(s.Construction, signalPlan, s.Clock.Time), false);
        Assert.Equal(signalId, s.World.At(new(15, 10, 2))!.Traffic!.Rail!.Definition.ContributionId);

        // Network command shape check admits arbitrary optional pole and signal IDs.
        var poleCmd = new CommandMessage("req-1", 1, new EditRailwayCommand(new(1, 0, ProtocolIdentity.MixedContent, new(13, 10, 2), new(13, 10, 2), "lay", "source", "pole", PoleType: poleId)));
        var signalCmd = new CommandMessage("req-2", 1, new EditRailwayCommand(new(1, 0, ProtocolIdentity.MixedContent, new(15, 10, 2), new(15, 10, 2), "lay", "source", "signal", SignalType: signalId, SignalDirection: 2)));
        Assert.True(NetworkEndpoints.Valid(poleCmd));
        Assert.True(NetworkEndpoints.Valid(signalCmd));

        // Round-trip save and reopen under the composed profile.
        var bytes = SaveCodec.Write(s);
        var reopened = SaveCodec.ReadWorld(bytes, Terrain, Railway).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
    }

    [Fact]
    public void Widened_world_enables_active_composed_fleet_without_pack_collision()
    {
        var profile = OptionalPluginRegistry.Load([Prepare("test-fleet-enable").CacheDirectory]).Profile;
        TerrainProfile? Terrain(string r, string c, IEnumerable<TerrainPack> p) => profile.Terrain.Covers(r, c, p) ? profile.Terrain : null;
        RailwayProfile? Railway(string r, string c, IEnumerable<TerrainPack> p) =>
            r == RailwayProfile.Ruleset && c == RailwayProfile.ContentVersion && profile.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? profile : null;

        var baseline = SaveCodec.ReadWorld(SaveCodec.Write(CapacityRailwayScene.Build("small").Session), Terrain, Railway).Mixed!;
        var withFleet = baseline.World.EnableFleet(baseline.World.Profile.FleetProfile!);
        Assert.NotNull(withFleet.Fleet);
        Assert.Equal(profile.Terrain.Packs.OrderBy(p => p.Id, StringComparer.Ordinal),
            withFleet.Fleet!.Profile.Packs.OrderBy(p => p.Id, StringComparer.Ordinal));
    }

    [Fact]
    public void Optional_random_land_resolves_cross_pack_selection_owners()
    {
        const string staticLand = "{OPT-LAND-STATIC}";
        const string randomLand = "{OPT-LAND-MIXED}";
        // Reference a bundled static farmland contribution alongside an optional static land contribution.
        var bundledLand = RailwayProfiles.Bundled.City!.Ground.First(g => g.Handler == "land-0d").Reference.ContributionId;
        var extra = $$"""
          <contribution type="land" id="{{staticLand}}">
            <group>Custom Land</group>
            <name>Custom Static</name>
            <class name="freetrain.contributions.land.StaticLandBuilder" />
            <price>100</price>
            <sprite origin="0,0" offset="16"><picture ref="{GS-PICTURE}" /></sprite>
            <category byid="80" />
          </contribution>
          <contribution type="land" id="{{randomLand}}">
            <group>Custom Mixed</group>
            <name>Cross-Pack Random</name>
            <class name="freetrain.contributions.land.RandomLandBuilder" />
            <price>150</price>
            <lands>{{bundledLand}} {{staticLand}}</lands>
            <category byid="80" />
          </contribution>
        """;
        var pack = Prepare("test-random-land", GenericPlugin(extra));
        var profile = OptionalPluginRegistry.Load([pack.CacheDirectory]).Profile;
        var mixed = profile.City!.Ground.Single(g => g.Reference.ContributionId == randomLand);
        Assert.Equal(2, mixed.Selections.Length);
        Assert.Contains(mixed.Selections, r => r.ContributionId == bundledLand && r.PackId == PreparedContentCatalog.BundledPackId);
        Assert.Contains(mixed.Selections, r => r.ContributionId == staticLand && r.PackId == "test-random-land");
    }
}
