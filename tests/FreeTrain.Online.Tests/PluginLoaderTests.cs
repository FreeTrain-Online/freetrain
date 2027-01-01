using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Content.Loader;
using FreeTrain.Online.Server;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>
/// Comprehensive tests for the unified C# plugin loader, parity checker,
/// content-keyed cache, strict authoring rejections, and dev-mode hot reload.
/// </summary>
public sealed class PluginLoaderTests : IDisposable
{
    private readonly string tempRoot = Path.Combine(Path.GetTempPath(), "ft-plugin-loader-tests-" + Guid.NewGuid().ToString("N"));

    public PluginLoaderTests() => Directory.CreateDirectory(tempRoot);

    public void Dispose()
    {
        try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    private string CreateMinimalValidSet(string name, string? pluginXmlOverride = null, string? setXmlOverride = null, string pluginId = "com.example.valid", bool includeRgbaPng = false)
    {
        var dir = Path.Combine(tempRoot, name);
        var pdir = Path.Combine(dir, "plugins", pluginId);
        Directory.CreateDirectory(pdir);

        File.WriteAllText(Path.Combine(dir, "NOTICE.txt"), "Example notice\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "plugin-set.xml"), setXmlOverride ?? $"""
            <?xml version="1.0" encoding="utf-8"?>
            <plugin-set schemaVersion="1" id="{name}" version="1.0.0">
              <plugins root="plugins" discovery="immediate-children" />
              <credits defaultLocale="en">
                <locale lang="en">
                  <title>Test set</title>
                  <text>Synthetic test content.</text>
                </locale>
              </credits>
              <notice path="NOTICE.txt" />
            </plugin-set>
            """, new UTF8Encoding(false));

        File.WriteAllBytes(Path.Combine(pdir, "sheet.png"), includeRgbaPng ? CreateRgbaPng(32, 32) : CreateRgb8Png(32, 32));
        File.WriteAllText(Path.Combine(pdir, "plugin.xml"), pluginXmlOverride ?? """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Test Plugin</title>
              <author>Test Author</author>
              <homepage>https://example.invalid</homepage>
              <contribution type="picture" id="{11111111-1111-1111-1111-111111111111}">
                <picture src="sheet.png" />
              </contribution>
              <contribution type="commercial" id="{22222222-2222-2222-2222-222222222222}">
                <group>Test Group</group>
                <name>Test Shop</name>
                <price>1000</price>
                <size>1,1</size>
                <height>1</height>
                <sprite origin="0,0" offset="0">
                  <picture ref="{11111111-1111-1111-1111-111111111111}" />
                </sprite>
                <category byid="10" />
              </contribution>
              <localizations schemaVersion="1" sourceLocale="en">
                <locale lang="ja">
                  <text field="title" source="Test Plugin">テストプラグイン</text>
                  <text contribution="{22222222-2222-2222-2222-222222222222}" field="name" source="Test Shop">テスト店</text>
                </locale>
              </localizations>
            </plug-in>
            """, new UTF8Encoding(false));
        return dir;
    }

    internal static byte[] CreateRgb8Png(int width, int height)
    {
        var raw = new byte[height * (1 + width * 3)];
        for (var y = 0; y < height; y++)
        {
            var row = y * (1 + width * 3);
            raw[row] = 0;
            for (var x = 0; x < width; x++)
            {
                var p = row + 1 + x * 3;
                raw[p] = x == 0 && y == 0 ? (byte)255 : (byte)40;
                raw[p + 1] = x == 0 && y == 0 ? (byte)0 : (byte)120;
                raw[p + 2] = x == 0 && y == 0 ? (byte)255 : (byte)200;
            }
        }
        return EncodePng(width, height, colorType: 2, raw);
    }

    private static byte[] CreateRgbaPng(int width, int height)
    {
        var raw = new byte[height * (1 + width * 4)];
        return EncodePng(width, height, colorType: 6, raw);
    }

    private static byte[] EncodePng(int width, int height, byte colorType, byte[] raw)
    {
        using var ms = new MemoryStream();
        ms.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        static void WriteChunk(Stream s, string type, byte[] data)
        {
            Span<byte> len = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
            s.Write(len);
            var typeBytes = Encoding.ASCII.GetBytes(type);
            s.Write(typeBytes);
            s.Write(data);
            uint crc = 0xFFFFFFFFu;
            foreach (var b in typeBytes.Concat(data))
            {
                crc ^= b;
                for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            Span<byte> crcBuf = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crcBuf, crc ^ 0xFFFFFFFFu);
            s.Write(crcBuf);
        }
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; ihdr[9] = colorType;
        WriteChunk(ms, "IHDR", ihdr);
        using var zms = new MemoryStream();
        using (var zlib = new ZLibStream(zms, CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(raw);
        WriteChunk(ms, "IDAT", zms.ToArray());
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    [Fact]
    public void Bundled_plugins_pass_check_without_errors_or_warnings()
    {
        var pluginsDir = Path.Combine(RepoRoot(), "plugins");
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var res = PluginPackCompiler.CheckSets([pluginsDir], coreDir);
        Assert.True(res.Ok, string.Join('\n', res.Errors.Select(e => e.Message)));
        Assert.Equal(49, res.PluginCount);
        Assert.Equal(534, res.ContributionCount);
        Assert.Empty(res.Warnings);
    }

    [Fact]
    public void Bgm_preparation_uses_the_declared_recording_and_validates_its_loop_metadata()
    {
        var setDir = CreateMinimalValidSet("test-music", """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Music</title>
              <author>Test Author</author>
              <contribution type="bgm" id="song">
                <name>Song</name>
                <href metadata="loops.json">recordings/selected.opus</href>
              </contribution>
              <contribution type="bgm" id="legacy">
                <name>Legacy MIDI</name>
                <href>legacy.mid</href>
              </contribution>
            </plug-in>
            """);
        var pluginDir = Path.Combine(setDir, "plugins/com.example.valid");
        var audio = File.ReadAllBytes(Path.Combine(RepoRoot(), "plugins/org.kohsuke.freetrain.music/map.opus"));
        Directory.CreateDirectory(Path.Combine(pluginDir, "recordings"));
        File.WriteAllBytes(Path.Combine(pluginDir, "recordings/selected.opus"), audio);
        File.WriteAllBytes(Path.Combine(pluginDir, "legacy.opus"), audio);
        File.WriteAllBytes(Path.Combine(pluginDir, "legacy.mid"), [0]);
        var metadataPath = Path.Combine(pluginDir, "loops.json");
        var digest = Convert.ToHexStringLower(SHA256.HashData(audio));
        var metadata = $$"""
            {"sampleRate":48000,"tracks":[{"id":"song","recording":"recordings/selected.opus",
              "periodFrames":1152000,"marginFrames":4800,"bytes":{{audio.Length}},"sha256":"{{digest}}",
              "bank":"test.sf2","renderer":"Test synthesizer","rendererVersion":"1.0",
              "rendererSettings":{"core":"Test emulator"}
            }]}
            """;
        File.WriteAllText(metadataPath, metadata);
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var result = PluginPackCompiler.PrepareSet(setDir, Path.Combine(tempRoot, "cache"), coreDir);
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(result.CatalogPath));
        var song = Assert.Single(catalog.RootElement.GetProperty("musicTracks").EnumerateArray());
        Assert.Equal("song", song.GetProperty("id").GetString());
        Assert.EndsWith("/recordings/selected.opus", song.GetProperty("url").GetString());
        Assert.Equal(digest, song.GetProperty("sha256").GetString());
        Assert.Equal(1152000, song.GetProperty("periodFrames").GetInt32());
        Assert.Equal(4800, song.GetProperty("marginFrames").GetInt32());
        Assert.Equal("test.sf2", song.GetProperty("bank").GetString());
        Assert.Equal("Test synthesizer", song.GetProperty("renderer").GetString());
        Assert.Equal("1.0", song.GetProperty("rendererVersion").GetString());
        Assert.False(song.TryGetProperty("core", out _));
        Assert.False(song.TryGetProperty("rendererSettings", out _));
        Assert.Equal(audio, File.ReadAllBytes(Path.Combine(result.CacheDirectory, "media/com.example.valid/bgm/recordings/selected.opus")));

        File.WriteAllText(metadataPath, metadata.Replace("\"marginFrames\":4800", "\"marginFrames\":0"));
        var issue = Assert.Single(PluginPackCompiler.CheckSets([setDir], coreDir).Errors);
        Assert.Equal("song", issue.ContributionId);
        Assert.Contains("Invalid BGM loop frames", issue.Message);
    }

    [Fact]
    public void Valid_third_party_set_prepares_caches_and_changes_content_key_on_edit()
    {
        var setDir = CreateMinimalValidSet("test-valid-set");
        var cacheDir = Path.Combine(tempRoot, "cache");
        var coreDir = Path.Combine(RepoRoot(), "content/core");

        var first = PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir);
        Assert.True(File.Exists(first.CatalogPath));
        Assert.True(File.Exists(first.PreparedPackJsonPath));

        // Second prepare is an exact cache hit with the same content key
        var second = PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir);
        Assert.Equal(first.ContentKey, second.ContentKey);
        Assert.Equal(first.CatalogHash, second.CatalogHash);

        // Editing a manifest produces a brand-new content key
        var xmlPath = Path.Combine(setDir, "plugins/com.example.valid/plugin.xml");
        File.WriteAllText(xmlPath, File.ReadAllText(xmlPath).Replace("<price>1000</price>", "<price>2000</price>"), new UTF8Encoding(false));
        var third = PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir);
        Assert.NotEqual(first.ContentKey, third.ContentKey);
    }

    [Theory]
    [InlineData("plugin.xml", 1)]
    [InlineData("plugin.XML", 0)]
    [InlineData("PLUGIN.XML", 0)]
    [InlineData("copy of plugin.xml", 0)]
    [InlineData("nested/plugin.xml", 0)]
    public void Only_an_exactly_named_manifest_in_the_plugin_directory_is_read(string name, int expectedPlugins)
    {
        var setDir = CreateMinimalValidSet("manifest-name");
        var pluginDir = Path.Combine(setDir, "plugins", "com.example.valid");
        var parked = Path.Combine(tempRoot, "parked.xml");
        File.Move(Path.Combine(pluginDir, "plugin.xml"), parked);
        var target = Path.Combine(pluginDir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(parked, target);

        var result = PluginPackCompiler.CheckSets([setDir], Path.Combine(RepoRoot(), "content/core"));

        Assert.True(result.Ok, string.Join("\n", result.Errors));
        Assert.Equal(expectedPlugins, result.PluginCount);
    }

    [Theory]
    [InlineData("profiles.json")][InlineData("catalog.json")][InlineData("NOTICE.txt")]
    public void A_damaged_cache_entry_is_compiled_again(string name)
    {
        var setDir = CreateMinimalValidSet("damaged-set");
        var cacheDir = Path.Combine(tempRoot, "damaged-cache");
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var first = PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir);
        var path = Directory.GetFiles(first.CacheDirectory, name, SearchOption.AllDirectories).First();
        var original = File.ReadAllBytes(path);
        var damaged = (byte[])original.Clone(); damaged[^1] ^= 1; // Same length.
        File.WriteAllBytes(path, damaged);

        var second = PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir);
        Assert.Equal(first.CacheDirectory, second.CacheDirectory);
        Assert.Equal(first.PreparedPackHash, second.PreparedPackHash);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(first.CacheDirectory)!, "*.tmp-*"));
    }

    [Fact]
    public void Compiling_an_edited_set_deletes_versions_unused_for_a_day_but_keeps_recent_ones()
    {
        var set = CreateMinimalValidSet("pruned-set");
        var cache = Path.Combine(tempRoot, "prune-cache");
        var core = Path.Combine(RepoRoot(), "content", "core");
        var manifest = Path.Combine(set, "plugins", "com.example.valid", "plugin.xml");
        string Compile(int edit)
        {
            File.WriteAllText(manifest, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(manifest), @"<price>\d+</price>", $"<price>{1000 + edit}</price>"));
            return PluginPackCompiler.PrepareSet(set, cache, core).CacheDirectory;
        }
        void Unused(string directory, int days) => Directory.SetLastWriteTimeUtc(directory, DateTime.UtcNow.AddDays(-days));
        var versions = Enumerable.Range(0, 4).Select(Compile).ToArray();
        Assert.All(versions, v => Assert.True(Directory.Exists(v))); // All used today.
        var interrupted = Directory.CreateDirectory(versions[0] + ".tmp-0123abcd").FullName;
        var foreign = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(versions[0])!, "notes")).FullName;
        foreach (var (directory, days) in new[] { (versions[0], 5), (versions[1], 4), (versions[2], 3), (versions[3], 2), (interrupted, 5), (foreign, 9) }) Unused(directory, days);
        Assert.Equal(versions[1], Compile(1)); // A start from the cache marks that version as used.
        var current = Compile(4);
        Assert.Equal(new[] { current, versions[1], foreign }.Order(), Directory.GetDirectories(Path.GetDirectoryName(current)!).Order());
    }

    [Fact]
    public void Optional_half_tile_uses_bundled_palette_from_reference_pack()
    {
        const string structureId = "{22222222-2222-2222-2222-222222222222}";
        var setDir = CreateMinimalValidSet("test-bundled-palette", pluginXmlOverride: $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Half-tile palette test</title>
              <author>Test Author</author>
              <contribution type="HalfVoxelStructure" id="{{structureId}}">
                <group>Test Group</group>
                <name>Flower Bed</name>
                <height>1</height>
                <price>100</price>
                <sprite>
                  <picture src="sheet.png" />
                  <map from="0,0,*" to="{COLORLIB-PASTEL}" />
                  <pattern direction="west" side="fore" origin="0,0" />
                </sprite>
                <category byid="5040" />
              </contribution>
            </plug-in>
            """);
        var cacheDir = Path.Combine(tempRoot, "cache");
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var summary = PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir,
            referencePacks: [PreparedContentCatalog.BundledPack]);

        using var catalog = JsonDocument.Parse(File.ReadAllBytes(summary.CatalogPath));
        var recipe = Assert.Single(catalog.RootElement.GetProperty("renderRecipes").EnumerateArray());
        var frames = recipe.GetProperty("frames");
        Assert.Equal(8, frames.GetArrayLength());
        for (var index = 0; index < frames.GetArrayLength(); index++)
            Assert.Equal(index, frames[index].GetProperty("selector").GetProperty("color").GetInt32());
        var effect = frames[0].GetProperty("effect");
        Assert.Equal("hue", effect.GetProperty("kind").GetString());
        var targets = effect.GetProperty("targets");
        Assert.Equal(JsonValueKind.Null, targets[0].ValueKind);
        Assert.Equal(JsonValueKind.Null, targets[1].ValueKind);
        Assert.Equal(new[] { 230, 175, 198 }, targets[2].EnumerateArray().Select(value => value.GetInt32()).ToArray());

        var ex = Assert.Throws<InvalidDataException>(() => PluginPackCompiler.PrepareSet(setDir, cacheDir, coreDir));
        Assert.Contains("unknown ColorLibrary '{COLORLIB-PASTEL}'", ex.Message);
    }

    [Theory]
    [InlineData("", new[] { 0, 1 })]
    [InlineData("side=\"either\"", new[] { 0, 1 })]
    [InlineData("side=\"fore\"", new[] { 0 })]
    [InlineData("side=\"back\"", new[] { 1 })]
    [InlineData("side=\"front\"", null)]
    [InlineData("side=\"\"", null)]
    public void Half_voxel_pattern_side_is_strict_and_defaults_to_either(string side, int[]? expected)
    {
        var setDir = CreateMinimalValidSet("test-half-voxel-side", pluginXmlOverride: $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Half-voxel side test</title>
              <author>Test Author</author>
              <contribution type="HalfVoxelStructure" id="{44444444-4444-4444-4444-444444444444}">
                <group>Test Group</group>
                <name>Shed</name>
                <height>1</height>
                <price>100</price>
                <sprite>
                  <picture src="sheet.png" />
                  <pattern direction="west" {{side}} origin="0,0" />
                </sprite>
                <category byid="5040" />
              </contribution>
            </plug-in>
            """);
        PreparedPackSummary Prepare() => PluginPackCompiler.PrepareSet(setDir, Path.Combine(tempRoot, "cache"),
            Path.Combine(RepoRoot(), "content/core"));
        if (expected == null)
        {
            var ex = Assert.Throws<InvalidDataException>(() => Prepare());
            Assert.Contains("half-voxel side must be 'fore', 'back' or 'either'", ex.Message);
            return;
        }
        var summary = Prepare();

        using var catalog = JsonDocument.Parse(File.ReadAllBytes(summary.CatalogPath));
        var recipe = Assert.Single(catalog.RootElement.GetProperty("renderRecipes").EnumerateArray());
        Assert.Equal(expected, recipe.GetProperty("frames").EnumerateArray()
            .Select(f => f.GetProperty("selector").GetProperty("side").GetInt32()));
    }

    [Fact]
    public async Task Optional_color_schemes_follow_the_bundled_ones_in_the_composed_profile()
    {
        var setDir = CreateMinimalValidSet("test-color-schemes", pluginXmlOverride: """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Dusk schemes</title>
              <author>Test Author</author>
              <contribution type="colorScheme" id="{33333333-3333-3333-3333-333333333333}">
                <name>Dusk</name>
                <menuBar color="200, 190, 180" />
                <windowBackground src="sheet.png" />
                <primaryButton color="90,40,10" />
                <alternativeButton color="240,235,230" />
                <inactiveButton color="195,185,175" />
                <titleBar color="60,20,0" />
              </contribution>
              <localizations schemaVersion="1" sourceLocale="en">
                <locale lang="ja">
                  <text contribution="{33333333-3333-3333-3333-333333333333}" field="name" source="Dusk">夕暮れ</text>
                </locale>
              </localizations>
            </plug-in>
            """);
        var registry = await PluginStartup.Load([setDir], cacheDirectory: Path.Combine(tempRoot, "cache"),
            coreDirectory: Path.Combine(RepoRoot(), "content/core"));
        using var profiles = JsonDocument.Parse(registry.ReadFile(registry.Content.Profiles!.Url)!);
        var schemes = profiles.RootElement.GetProperty("colorSchemes").EnumerateArray().ToArray();
        Assert.Equal(["evergreen", "classic-blue", "slate", "plum", "polka-dot", "nineties", "{33333333-3333-3333-3333-333333333333}"],
            schemes.Select(s => s.GetProperty("id").GetString()));
        // An omitted titleBar takes the primary button color; an authored one is kept.
        Assert.Equal("#184f45", schemes[0].GetProperty("colors").GetProperty("titleBar").GetString());
        Assert.Equal("夕暮れ", schemes[6].GetProperty("translations").GetProperty("ja").GetProperty("name").GetString());
        Assert.Empty(schemes[0].GetProperty("tiles").EnumerateObject());
        // A tile is served byte for byte, and its average color stands in until it loads.
        var tile = Assert.Single(schemes[6].GetProperty("tiles").EnumerateObject());
        Assert.Equal("windowBackground", tile.Name);
        Assert.Equal(File.ReadAllBytes(Directory.GetFiles(setDir, "sheet.png", SearchOption.AllDirectories).Single()), registry.ReadFile(tile.Value.GetString()!));
        Assert.All(schemes[4..6], s => Assert.Equal("menuBar", Assert.Single(s.GetProperty("tiles").EnumerateObject()).Name));
        var colors = schemes[6].GetProperty("colors");
        Assert.Equal("#c8beb4", colors.GetProperty("menuBar").GetString());
        Assert.Equal("#5a280a", colors.GetProperty("primaryButton").GetString());
        Assert.Equal("#3c1400", colors.GetProperty("titleBar").GetString());
    }

    [Theory]
    [InlineData("6", "1", null)]
    [InlineData("6", "6", "<waterLevel>")]
    [InlineData("65", "1", "<height>")]
    public async Task Fixed_terrain_maps_keep_their_image_and_metadata_for_world_creation(string height, string water, string? error)
    {
        var setDir = CreateMinimalValidSet("test-fixed-map", pluginXmlOverride: $"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Fixed map test</title>
              <author>Test Author</author>
              <contribution type="terrainOnlyNewGame" id="fixture-map">
                <name>Prepared terrain</name>
                <author>Map Author</author>
                <description>  Source map  </description>
                <image href="sheet.png" />
                <size>3,2</size>
                <height>{height}</height>
                <waterLevel>{water}</waterLevel>
              </contribution>
            </plug-in>
            """);
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        if (error != null)
        {
            var issue = Assert.Single(PluginPackCompiler.CheckSets([setDir], coreDir).Errors);
            Assert.Equal("fixture-map", issue.ContributionId);
            Assert.Contains(error, issue.Message);
            return;
        }

        var registry = await PluginStartup.Load([setDir], cacheDirectory: Path.Combine(tempRoot, "cache"), coreDirectory: coreDir);
        var map = Assert.Single(FixedHeightmaps.Read(registry));
        Assert.Equal(("fixture-map", "Prepared terrain", "Map Author", "Source map"), (map.Binding.ContributionId, map.Name, map.Author, map.Description));
        Assert.Equal((3, 2, 6, 1), (map.Dimensions.H, map.Dimensions.V, map.Dimensions.Z, map.WaterLevel));
        Assert.Equal(File.ReadAllBytes(Path.Combine(setDir, "plugins/com.example.valid/sheet.png")), registry.ReadFile(map.ImageUrl));
    }

    [Fact]
    public async Task Server_loads_shared_picture_and_notices_with_the_same_filename()
    {
        const string pictureId = "{FBD0CD06-016A-4037-AB15-02040218CBAA}-G";
        var setDir = CreateMinimalValidSet("test-shared-picture", pluginXmlOverride: $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Shared picture test</title>
              <author>Test Author</author>
              <contribution type="HalfVoxelStructure" id="{22222222-2222-2222-2222-222222222222}">
                <group>Test Group</group>
                <name>Flower Bed</name>
                <height>1</height>
                <price>100</price>
                <sprite>
                  <picture ref="{{pictureId}}" />
                  <map from="0,0,*" to="{COLORLIB-PASTEL}" />
                  <pattern direction="west" side="fore" origin="0,0" />
                </sprite>
                <category byid="5040" />
              </contribution>
            </plug-in>
            """);
        Directory.CreateDirectory(Path.Combine(setDir, "extra"));
        File.WriteAllText(Path.Combine(setDir, "extra/NOTICE.txt"), "Second notice");
        var manifest = Path.Combine(setDir, "plugin-set.xml");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("</plugin-set>",
            "  <notice path=\"extra/NOTICE.txt\" />\n</plugin-set>", StringComparison.Ordinal));

        var registry = await PluginStartup.Load([setDir], cacheDirectory: Path.Combine(tempRoot, "cache"),
            coreDirectory: Path.Combine(RepoRoot(), "content/core"));
        var pack = Assert.Single(registry.Content.Packs);
        Assert.Equal(2, pack.Notices.Length);
        Assert.Equal("Example notice\n", Encoding.UTF8.GetString(registry.ReadFile(pack.Notices[0].Url)!));
        Assert.Equal("Second notice", Encoding.UTF8.GetString(registry.ReadFile(pack.Notices[1].Url)!));

        // The browser reads the plugin's recipe shard named by the pack's browse document.
        var browse = Assert.Single(registry.Catalogs);
        var shardUrl = Assert.Single(browse.GetProperty("shards").EnumerateArray()).GetProperty("url").GetString()!;
        using var shardDocument = JsonDocument.Parse(registry.ReadFile(shardUrl)!);
        var catalog = shardDocument.RootElement;
        Assert.Empty(catalog.GetProperty("pictures").EnumerateArray());
        var recipe = Assert.Single(catalog.GetProperty("renderRecipes").EnumerateArray());
        var frame = recipe.GetProperty("frames")[0];
        Assert.Equal(pictureId, frame.GetProperty("pictureId").GetString());
        var surfaces = catalog.GetProperty("surfaceSets");
        var original = surfaces.GetProperty(frame.GetProperty("baseSurfaceSet").GetString()!).GetProperty("spring/day");
        var tinted = surfaces.GetProperty(frame.GetProperty("surfaceSet").GetString()!).GetProperty("spring/day");
        var originalUrl = original.GetProperty("image").GetProperty("url").GetString()!;
        var tintedUrl = tinted.GetProperty("image").GetProperty("url").GetString()!;
        Assert.NotEqual(originalUrl, tintedUrl);
        Assert.Equal("image/png", registry.ContentType(originalUrl));
        Assert.NotNull(registry.ReadFile(tintedUrl));
    }

    [Theory]
    [InlineData("doctype", "<!DOCTYPE plug-in [<!ENTITY x '1'>]><plug-in><title>T</title><author>A</author></plug-in>", "DOCTYPE")]
    [InlineData("xinclude", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in xmlns:xi=\"http://www.w3.org/2001/XInclude\"><title>T</title><author>A</author></plug-in>", "XInclude")]
    [InlineData("wrong-encoding", "<?xml version=\"1.0\" encoding=\"Shift_JIS\"?><plug-in><title>T</title><author>A</author></plug-in>", "utf-8")]
    [InlineData("malformed-xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>Unclosed</plug-in>", "start tag")]
    [InlineData("wrong-root", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plugin><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution></plugin>", "Root element must be <plug-in>")]
    [InlineData("missing-dep", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><depend on=\"nonexistent.plugin\"/><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution></plug-in>", "Missing plugin dependency")]
    [InlineData("reserved-type", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"menu\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.world.rail.pole.MenuContributionImpl\"/></contribution></plug-in>", "reserved for core")]
    [InlineData("unknown-type", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"futureWidget\" id=\"{11111111-1111-1111-1111-111111111111}\"/></plug-in>", "Unknown or unsupported contribution type")]
    [InlineData("unknown-class", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"land\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"evil.ArbitraryType\"/><category byid=\"00\"/></contribution></plug-in>", "Unknown <class name=")]
    [InlineData("path-escape", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"../NOTICE.txt\"/></contribution></plug-in>", "path traversal")]
    [InlineData("missing-category", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><contribution type=\"commercial\" id=\"{22222222-2222-2222-2222-222222222222}\"><name>Shop</name><price>100</price><size>1,1</size><height>1</height><sprite origin=\"0,0\" offset=\"0\"><picture ref=\"{11111111-1111-1111-1111-111111111111}\"/></sprite></contribution></plug-in>", "category")]
    [InlineData("unknown-category", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><contribution type=\"commercial\" id=\"{22222222-2222-2222-2222-222222222222}\"><name>Shop</name><price>100</price><size>1,1</size><height>1</height><sprite origin=\"0,0\" offset=\"0\"><picture ref=\"{11111111-1111-1111-1111-111111111111}\"/></sprite><category byid=\"deadbeef\"/></contribution></plug-in>", "Unknown category")]
    [InlineData("stale-localization", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>New Title</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><localizations schemaVersion=\"1\" sourceLocale=\"en\"><locale lang=\"ja\"><text field=\"title\" source=\"Old Title\">古い</text></locale></localizations></plug-in>", "Stale")]
    [InlineData("empty-localization", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><localizations schemaVersion=\"1\" sourceLocale=\"en\"><locale lang=\"ja\"><text field=\"title\" source=\"T\">   </text></locale></localizations></plug-in>", "Empty translation")]
    [InlineData("scheme-missing-color", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "Missing <menuBar")]
    [InlineData("scheme-bad-color", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar color=\"1,2,256\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "Invalid RGB color")]
    [InlineData("scheme-css-color", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar color=\"url(//x)\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "Invalid RGB color")]
    [InlineData("scheme-misspelled-element", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar color=\"1,2,3\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/><titlebar color=\"1,2,3\"/></contribution></plug-in>", "Unknown color scheme element")]
    [InlineData("scheme-missing-name", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><menuBar color=\"1,2,3\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "Missing <name>")]
    [InlineData("scheme-no-surface", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "requires either color")]
    [InlineData("scheme-color-and-tile", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar color=\"1,2,3\" src=\"sheet.png\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "requires either color")]
    [InlineData("scheme-missing-tile", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar src=\"none.png\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "missing file 'none.png'")]
    [InlineData("scheme-escaping-tile", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar src=\"../sheet.png\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "path traversal")]
    [InlineData("scheme-tile-not-png", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"colorScheme\" id=\"dusk\"><name>Dusk</name><menuBar src=\"plugin.xml\"/><windowBackground color=\"1,2,3\"/><primaryButton color=\"1,2,3\"/><alternativeButton color=\"1,2,3\"/><inactiveButton color=\"1,2,3\"/></contribution></plug-in>", "invalid PNG signature")]
    [InlineData("road-corners-unknown", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"road\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.contributions.road.StandardRoadContribution\"/><style name=\"street\" sidewalk=\"shoulder\" lanes=\"2\" corners=\"cut\"/><name>R</name><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/><category byid=\"81\"/></contribution></plug-in>", "must be \"round\" or \"straight\"")]
    [InlineData("road-corners-a3", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"road\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.contributions.road.A3RoadContribution\"/><style name=\"street\" sidewalk=\"shoulder\" lanes=\"2\" corners=\"straight\"/><name>R</name><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/><category byid=\"81\"/></contribution></plug-in>", "Only StandardRoadContribution")]
    [InlineData("road-diagonal-a3", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"road\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.contributions.road.A3RoadContribution\"/><style name=\"street\" sidewalk=\"shoulder\" lanes=\"2\"/><name>R</name><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/><diagonal><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/></diagonal><category byid=\"81\"/></contribution></plug-in>", "can have a <diagonal> sheet")]
    [InlineData("road-diagonal-and-straight", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"road\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.contributions.road.StandardRoadContribution\"/><style name=\"street\" sidewalk=\"shoulder\" lanes=\"2\" corners=\"straight\"/><name>R</name><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/><diagonal><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/></diagonal><category byid=\"81\"/></contribution></plug-in>", "not both")]
    [InlineData("road-diagonal-junctions", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"road\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.contributions.road.StandardRoadContribution\"/><style name=\"street\" sidewalk=\"shoulder\" lanes=\"2\"/><name>R</name><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/><diagonal junctions=\"round\"><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/></diagonal><category byid=\"81\"/></contribution></plug-in>", "Diagonal junctions must be")]
    [InlineData("road-diagonal-empty", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"road\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.contributions.road.StandardRoadContribution\"/><style name=\"street\" sidewalk=\"shoulder\" lanes=\"2\"/><name>R</name><picture src=\"sheet.png\" size=\"32,16\" offset=\"0\"/><diagonal/><category byid=\"81\"/></contribution></plug-in>", "requires a <picture>")]
    public void Strict_loader_rejects_invalid_manifests(string caseName, string xml, string expectedFragment)
    {
        var setDir = CreateMinimalValidSet("bad-" + caseName, pluginXmlOverride: xml);
        var res = PluginPackCompiler.CheckSets([setDir], Path.Combine(RepoRoot(), "content/core"));
        Assert.False(res.Ok, $"Case {caseName} should have failed validation.");
        Assert.Contains(res.Errors, e => e.Message.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Strict_loader_rejects_non_rgb8_png_in_third_party_set()
    {
        var setDir = CreateMinimalValidSet("bad-rgba-png", includeRgbaPng: true);
        var res = PluginPackCompiler.CheckSets([setDir], Path.Combine(RepoRoot(), "content/core"));
        Assert.False(res.Ok);
        Assert.Contains(res.Errors, e => e.Message.Contains("RGB", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Strict_loader_rejects_cyclic_dependencies_and_duplicate_contribution_ids()
    {
        var dir = CreateMinimalValidSet("bad-cycle", pluginId: "com.example.a", pluginXmlOverride: """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>A</title><author>A</author>
              <depend on="com.example.b"/>
              <contribution type="picture" id="{11111111-1111-1111-1111-111111111111}"><picture src="sheet.png"/></contribution>
            </plug-in>
            """);
        var bDir = Path.Combine(dir, "plugins", "com.example.b");
        Directory.CreateDirectory(bDir);
        File.WriteAllBytes(Path.Combine(bDir, "sheet.png"), CreateRgb8Png(32, 32));
        File.WriteAllText(Path.Combine(bDir, "plugin.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>B</title><author>B</author>
              <depend on="com.example.a"/>
              <contribution type="picture" id="{11111111-1111-1111-1111-111111111111}"><picture src="sheet.png"/></contribution>
            </plug-in>
            """, new UTF8Encoding(false));

        var res = PluginPackCompiler.CheckSets([dir], Path.Combine(RepoRoot(), "content/core"));
        Assert.False(res.Ok);
        Assert.Contains(res.Errors, e => e.Message.Contains("Duplicate contribution", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(res.Errors, e => e.Message.Contains("Cyclic", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Strict_loader_rejects_missing_notice_and_bad_credits_in_plugin_set()
    {
        var noNotice = CreateMinimalValidSet("bad-no-notice", setXmlOverride: """
            <?xml version="1.0" encoding="utf-8"?>
            <plugin-set schemaVersion="1" id="bad-no-notice" version="1.0.0">
              <plugins root="plugins" discovery="immediate-children" />
              <credits defaultLocale="en">
                <locale lang="en"><title>T</title><text>X</text></locale>
              </credits>
            </plugin-set>
            """);
        var res = PluginPackCompiler.CheckSets([noNotice], Path.Combine(RepoRoot(), "content/core"));
        Assert.False(res.Ok);
        Assert.Contains(res.Errors, e => e.Message.Contains("notice", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("cp932", false)]
    [InlineData("Shift_JIS", false)]
    [InlineData("UTF-8", true)]
    public void Strict_loader_accepts_only_utf8_as_the_plugin_set_encoding(string encoding, bool accepted)
    {
        var setDir = CreateMinimalValidSet("set-encoding-" + encoding.ToLowerInvariant().Replace('_', '-'));
        var setXml = Path.Combine(setDir, "plugin-set.xml");
        File.WriteAllText(setXml, File.ReadAllText(setXml).Replace("discovery=\"immediate-children\"", $"discovery=\"immediate-children\" encoding=\"{encoding}\""), new UTF8Encoding(false));

        var res = PluginPackCompiler.CheckSets([setDir], Path.Combine(RepoRoot(), "content/core"));
        Assert.Equal(accepted, res.Ok);
        if (!accepted)
            Assert.Contains($"unsupported encoding '{encoding}'. Convert the plugin manifests to UTF-8", Assert.Single(res.Errors).Message);
    }

    [Fact]
    public void Strict_loader_rejects_notices_that_are_not_utf8()
    {
        var setDir = CreateMinimalValidSet("notice-encoding");
        var notice = Path.Combine(setDir, "NOTICE.txt");
        var coreDir = Path.Combine(RepoRoot(), "content/core");

        File.WriteAllText(notice, "著作権\n", new UTF8Encoding(true));
        Assert.True(PluginPackCompiler.CheckSets([setDir], coreDir).Ok);

        // 著作権 in Shift_JIS.
        File.WriteAllBytes(notice, [0x92, 0x98, 0x8d, 0xec, 0x8c, 0xa0, 0x0a]);
        var res = PluginPackCompiler.CheckSets([setDir], coreDir);
        Assert.False(res.Ok);
        Assert.Contains("notice 'NOTICE.txt' is not valid UTF-8", Assert.Single(res.Errors).Message);
    }

    [Fact]
    public async Task Dev_hot_reload_holder_swaps_atomically_retains_prior_files_and_notifies_subscribers()
    {
        var setDir = CreateMinimalValidSet("hot-reload-set");
        var cacheDir = Path.Combine(tempRoot, "hot-cache");
        var coreDir = Path.Combine(RepoRoot(), "content/core");

        var initial = await PluginStartup.Load([setDir], cacheDirectory: cacheDir, coreDirectory: coreDir);
        var holder = new PluginRegistryHolder(initial);
        var oldCatalogUrl = initial.Content.Packs[0].CatalogUrl;
        Assert.NotNull(holder.ReadFile(oldCatalogUrl));

        var (subId, reader) = holder.Subscribe();
        try
        {
            // Modify price -> rebuild -> swap
            var xmlPath = Path.Combine(setDir, "plugins/com.example.valid/plugin.xml");
            File.WriteAllText(xmlPath, File.ReadAllText(xmlPath).Replace("<price>1000</price>", "<price>3500</price>"), new UTF8Encoding(false));
            var next = await PluginStartup.Load([setDir], cacheDirectory: cacheDir, coreDirectory: coreDir);
            Assert.NotEqual(initial.Content.SetHash, next.Content.SetHash);

            holder.Swap(next);
            var notified = await reader.ReadAsync();
            Assert.Equal(next.Content.SetHash, notified.SetHash);

            // Both new AND prior snapshot URLs remain readable for in-flight browser fetches
            Assert.NotNull(holder.ReadFile(next.Content.Packs[0].CatalogUrl));
            Assert.NotNull(holder.ReadFile(oldCatalogUrl));

            // Invalid live edit fails Load cleanly without altering the active holder snapshot
            File.WriteAllText(xmlPath, "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><broken>", new UTF8Encoding(false));
            await Assert.ThrowsAsync<InvalidDataException>(() => PluginStartup.Load([setDir], cacheDirectory: cacheDir, coreDirectory: coreDir));
            Assert.Equal(next.Content.SetHash, holder.Current.Content.SetHash);
        }
        finally
        {
            holder.Unsubscribe(subId);
        }
    }

    // ExAV's StaticLandBuilder reads its sprite with load2D(spr, 1, 1, 0), which ignores "size": the
    // crop is always 32 wide and offset + 16 high.
    [Theory]
    [InlineData("offset=\"16\" size=\"16,32\"", 32, 16)] // jagaimo.freetrain.land.cemetery: only half of each tile was drawn
    [InlineData("offset=\"16\"", 32, 16)]
    [InlineData("offset=\"0\"", 16, 0)] // must not reach into the next row of the sheet
    [InlineData("offset=\"0\" size=\"32,16\"", 16, 0)]
    public void Static_land_crop_follows_the_offset_and_ignores_the_authored_size(string attributes, int height, int anchorY)
    {
        var setDir = CreateMinimalValidSet("static-land", pluginXmlOverride: $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Static land</title>
              <author>Test Author</author>
              <contribution type="land" id="{AAAA0002-0000-0000-0000-000000000001}">
                <group>Ground</group><name>Ground</name><price>100</price>
                <class name="freetrain.contributions.land.StaticLandBuilder" />
                <sprite origin="32,0" {{attributes}}><picture src="sheet.png" /></sprite>
                <computerCannotBuild /><category byid="00" />
              </contribution>
            </plug-in>
            """);
        File.WriteAllBytes(Path.Combine(setDir, "plugins/com.example.valid/sheet.png"), CreateRgb8Png(64, 48));
        var prepared = PluginPackCompiler.PrepareSet(setDir, Path.Combine(tempRoot, "cache"), Path.Combine(RepoRoot(), "content/core"));

        using var catalog = JsonDocument.Parse(File.ReadAllBytes(prepared.CatalogPath));
        var recipe = Assert.Single(catalog.RootElement.GetProperty("renderRecipes").EnumerateArray());
        Assert.Equal("land-0d", recipe.GetProperty("handler").GetString());
        var frame = Assert.Single(recipe.GetProperty("frames").EnumerateArray());
        Assert.Equal(new[] { 32, 0, 32, height }, frame.GetProperty("rectangle").EnumerateArray().Select(v => v.GetInt32()).ToArray());
        Assert.Equal(new[] { 0, anchorY }, frame.GetProperty("anchor").EnumerateArray().Select(v => v.GetInt32()).ToArray());
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("<triprange>short</triprange>", 0)]
    [InlineData("<triprange> middle </triprange>", 1)]
    [InlineData("<triprange>long</triprange>", 2)]
    [InlineData("<triprange>lnog</triprange>", null)]
    [InlineData("<triprange>Long</triprange>", null)]
    [InlineData("<triprange>2</triprange>", null)]
    [InlineData("<triprange />", null)]
    public void Train_trip_range_is_short_middle_or_long_and_defaults_to_short(string element, int? expected)
    {
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var setDir = CreateMinimalValidSet("trip-range", pluginXmlOverride: $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Train</title>
              <author>Test Author</author>
              <contribution type="trainCar" id="{AAAA0003-0000-0000-0000-000000000001}">
                <class name="freetrain.contributions.train.SymTrainCarImpl" />
                <capacity>100</capacity>
                <sprite origin="0,0"><picture src="sheet.png" /></sprite>
              </contribution>
              <contribution type="train" id="{AAAA0003-0000-0000-0000-000000000002}">
                <company>C</company><type>T</type><name>N</name>
                <price>100</price><speed>fast</speed><fare>100</fare>{{element}}
                <composition><body carRef="{AAAA0003-0000-0000-0000-000000000001}" /></composition>
              </contribution>
            </plug-in>
            """);
        File.WriteAllBytes(Path.Combine(setDir, "plugins/com.example.valid/sheet.png"), CreateRgb8Png(256, 64));

        var check = PluginPackCompiler.CheckSets([setDir], coreDir);
        if (expected == null)
        {
            var error = Assert.Single(check.Errors);
            Assert.Contains("<triprange> must be", error.Message, StringComparison.Ordinal);
            Assert.Equal("{AAAA0003-0000-0000-0000-000000000002}", error.ContributionId);
            return;
        }
        Assert.True(check.Ok, string.Join('\n', check.Errors.Select(e => e.ToString())));

        var prepared = PluginPackCompiler.PrepareSet(setDir, Path.Combine(tempRoot, "cache"), coreDir);
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(prepared.CatalogPath));
        var train = Assert.Single(catalog.RootElement.GetProperty("renderRecipes").EnumerateArray(),
            r => r.GetProperty("handler").GetString() == "train-composition");
        Assert.Equal(expected, train.GetProperty("fields").GetProperty("triprange").GetInt32());
    }

    [Fact]
    public void Loader_accepts_authored_forest_densities_up_to_127_and_rejects_above_127()
    {
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var validXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>High Density Foliage</title>
              <author>Test Author</author>
              <contribution type="land" id="{AAAA0001-0000-0000-0000-000000000001}">
                <group>Weeds</group><name>Density 10</name>
                <class name="freetrain.world.land.forest.ForestBuilder" />
                <picture src="sheet.png" /><size>192,16</size><count>6</count><density>10</density><price>50000</price>
                <computerCannotBuild /><category byid="00" />
              </contribution>
              <contribution type="land" id="{AAAA0001-0000-0000-0000-000000000002}">
                <group>Bush</group><name>Density 18</name>
                <class name="freetrain.world.land.forest.ForestBuilder" />
                <picture src="sheet.png" /><size>192,16</size><count>6</count><density>18</density><price>0</price>
                <computerCannotBuild /><category byid="00" />
              </contribution>
              <contribution type="land" id="{AAAA0001-0000-0000-0000-000000000003}">
                <group>Wetland</group><name>Density 40</name>
                <class name="freetrain.world.land.forest.ForestBuilder" />
                <picture src="sheet.png" /><size>192,16</size><count>6</count><density>40</density><price>50000</price>
                <computerCannotBuild /><category byid="00" />
              </contribution>
              <contribution type="land" id="{AAAA0001-0000-0000-0000-000000000004}">
                <group>Max</group><name>Density 127</name>
                <class name="freetrain.world.land.forest.ForestBuilder" />
                <picture src="sheet.png" /><size>192,16</size><count>6</count><density>127</density><price>50000</price>
                <computerCannotBuild /><category byid="00" />
              </contribution>
            </plug-in>
            """;
        var setDir = CreateMinimalValidSet("high-density-forest", pluginXmlOverride: validXml);
        File.WriteAllBytes(Path.Combine(setDir, "plugins/com.example.valid/sheet.png"), CreateRgb8Png(192, 16));
        var check = PluginPackCompiler.CheckSets([setDir], coreDir);
        Assert.True(check.Ok, string.Join('\n', check.Errors.Select(e => e.ToString())));
        Assert.Empty(check.Warnings);

        var prepared = PluginPackCompiler.PrepareSet(setDir, Path.Combine(tempRoot, "forest-cache"), coreDir);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(prepared.CatalogPath));
        var recipes = doc.RootElement.GetProperty("renderRecipes").EnumerateArray()
            .ToDictionary(r => r.GetProperty("id").GetString()!, r => r.GetProperty("fields").GetProperty("density").GetString()!);
        Assert.Equal("10", recipes["{AAAA0001-0000-0000-0000-000000000001}"]);
        Assert.Equal("18", recipes["{AAAA0001-0000-0000-0000-000000000002}"]);
        Assert.Equal("40", recipes["{AAAA0001-0000-0000-0000-000000000003}"]);
        Assert.Equal("127", recipes["{AAAA0001-0000-0000-0000-000000000004}"]);

        var badXml = validXml.Replace("<density>127</density>", "<density>128</density>");
        var badDir = CreateMinimalValidSet("bad-density-forest", pluginXmlOverride: badXml);
        File.WriteAllBytes(Path.Combine(badDir, "plugins/com.example.valid/sheet.png"), CreateRgb8Png(192, 16));
        var badCheck = PluginPackCompiler.CheckSets([badDir], coreDir);
        Assert.False(badCheck.Ok);
        Assert.Contains(badCheck.Errors, e => e.Message.Contains("density", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Loader_accepts_all_concrete_ExAV_population_classes_and_preserves_authored_values()
    {
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>ExAV Populations</title>
              <author>Test Author</author>
              <contribution type="picture" id="{BBBB0001-0000-0000-0000-000000000000}">
                <picture src="sheet.png" />
              </contribution>
              <contribution type="commercial" id="{BBBB0001-0000-0000-0000-000000000001}">
                <name>Tennis</name><group>Leisure</group><price>1000000</price><size>1,1</size><height>1</height>
                <population><class name="freetrain.contributions.population.LeisureLandPopulation" /><base>10</base></population>
                <sprite origin="0,0" offset="0"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></sprite>
                <category byid="501110" />
              </contribution>
              <contribution type="varHeightBuilding" id="{BBBB0001-0000-0000-0000-000000000002}">
                <name>Inn</name><group>Hotel</group><price>46000000</price><size>1,1</size><minHeight>2</minHeight><maxHeight>5</maxHeight>
                <population><class name="freetrain.contributions.population.BusinessInnPopulation" /><base>100</base></population>
                <pictures>
                  <top origin="0,0" offset="16"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></top>
                  <middle origin="0,0" offset="16"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></middle>
                  <bottom origin="0,0" offset="16"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></bottom>
                </pictures>
                <category byid="00" />
              </contribution>
              <contribution type="commercial" id="{BBBB0001-0000-0000-0000-000000000003}">
                <name>School</name><group>School</group><price>500000000</price><size>1,1</size><height>1</height>
                <population><class name="freetrain.contributions.population.SchoolPopulation" /><base>200</base></population>
                <sprite origin="0,0" offset="0"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></sprite>
                <category byid="00" />
              </contribution>
              <contribution type="commercial" id="{BBBB0001-0000-0000-0000-000000000004}">
                <name>Bar</name><group>Bar</group><price>1000000</price><size>1,1</size><height>1</height>
                <population><class name="freetrain.contributions.population.BarPopulation" /><base>80</base></population>
                <sprite origin="0,0" offset="0"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></sprite>
                <category byid="00" />
              </contribution>
              <contribution type="commercial" id="{BBBB0001-0000-0000-0000-000000000005}">
                <name>Resort</name><group>Resort</group><price>1000000</price><size>1,1</size><height>1</height>
                <population><class name="freetrain.contributions.population.LeisureHotelPopulation" /><base>125</base></population>
                <sprite origin="0,0" offset="0"><picture ref="{BBBB0001-0000-0000-0000-000000000000}" /></sprite>
                <category byid="00" />
              </contribution>
            </plug-in>
            """;
        var setDir = CreateMinimalValidSet("exav-populations", pluginXmlOverride: xml);
        var check = PluginPackCompiler.CheckSets([setDir], coreDir);
        Assert.True(check.Ok, string.Join('\n', check.Errors.Select(e => e.ToString())));

        var prepared = PluginPackCompiler.PrepareSet(setDir, Path.Combine(tempRoot, "pop-cache"), coreDir);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(prepared.CatalogPath));
        var bindings = doc.RootElement.GetProperty("contributions").EnumerateArray()
            .Where(c => c.TryGetProperty("population", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Object)
            .ToDictionary(c => c.GetProperty("id").GetString()!, c => PopulationBindings.ParseTyped(c.GetProperty("population")));
        Assert.Equal(5, bindings.Count);

        var leisureLand = bindings["{BBBB0001-0000-0000-0000-000000000001}"];
        Assert.Equal("LeisureLandPopulation", leisureLand.Kind);
        Assert.Equal(10, leisureLand.Base);
        Assert.Equal(10, leisureLand.Residents);

        var inn = bindings["{BBBB0001-0000-0000-0000-000000000002}"];
        Assert.Equal("BusinessInnPopulation", inn.Kind);
        Assert.Equal(100, inn.Base);
        Assert.Equal(100, inn.Residents);

        var school = bindings["{BBBB0001-0000-0000-0000-000000000003}"];
        Assert.Equal("SchoolPopulation", school.Kind);
        Assert.Equal(200, school.Base);
        Assert.Equal(1, school.Residents);

        var bar = bindings["{BBBB0001-0000-0000-0000-000000000004}"];
        Assert.Equal("BarPopulation", bar.Kind);
        Assert.Equal(80, bar.Base);
        Assert.Equal(80, bar.Residents);

        var resort = bindings["{BBBB0001-0000-0000-0000-000000000005}"];
        Assert.Equal("LeisureHotelPopulation", resort.Kind);
        Assert.Equal(125, resort.Base);
        Assert.Equal(10, resort.Residents);
    }
}
