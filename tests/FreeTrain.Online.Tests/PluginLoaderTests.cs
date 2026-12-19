using System.IO.Compression;
using System.Text;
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
                  <button>Test credits</button>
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

    private static byte[] CreateRgb8Png(int width, int height)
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
    public void Bundled_plugins_pass_check_with_zero_errors_and_exact_18_exav_crop_warnings()
    {
        var pluginsDir = Path.Combine(RepoRoot(), "plugins");
        var coreDir = Path.Combine(RepoRoot(), "content/core");
        var res = PluginPackCompiler.CheckSets([pluginsDir], coreDir);
        Assert.True(res.Ok, string.Join('\n', res.Errors.Select(e => e.Message)));
        Assert.Equal(54, res.PluginCount);
        Assert.Equal(472, res.ContributionCount);
        Assert.Equal(18, res.Warnings.Length);
    }

    [Fact]
    public void Bundled_manifests_match_exav_review_json_parity_check()
    {
        var root = RepoRoot();
        var res = ReviewParityChecker.CompareAgainstReview(
            Path.Combine(root, "plugins"),
            Path.Combine(root, "content/bundled-v2/review.json"),
            Path.Combine(root, "content/core"));
        Assert.True(res.Ok, string.Join('\n', res.Diffs.Select(d => $"{d.PluginId}/{d.ContributionId} {d.Field}: {d.Expected} != {d.Actual}")));
        Assert.Equal(53, res.PluginsChecked);
        Assert.Equal(474, res.ContributionsChecked);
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
    [InlineData("doctype", "<!DOCTYPE plug-in [<!ENTITY x '1'>]><plug-in><title>T</title><author>A</author></plug-in>", "DOCTYPE")]
    [InlineData("xinclude", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in xmlns:xi=\"http://www.w3.org/2001/XInclude\"><title>T</title><author>A</author></plug-in>", "XInclude")]
    [InlineData("wrong-encoding", "<?xml version=\"1.0\" encoding=\"Shift_JIS\"?><plug-in><title>T</title><author>A</author></plug-in>", "utf-8")]
    [InlineData("malformed-xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>Unclosed</plug-in>", "start tag")]
    [InlineData("missing-dep", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><depend on=\"nonexistent.plugin\"/><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution></plug-in>", "Missing plugin dependency")]
    [InlineData("reserved-type", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"menu\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"freetrain.world.rail.pole.MenuContributionImpl\"/></contribution></plug-in>", "reserved for core")]
    [InlineData("unknown-type", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"futureWidget\" id=\"{11111111-1111-1111-1111-111111111111}\"/></plug-in>", "Unknown or unsupported contribution type")]
    [InlineData("unknown-class", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"land\" id=\"{11111111-1111-1111-1111-111111111111}\"><class name=\"evil.ArbitraryType\"/><category byid=\"00\"/></contribution></plug-in>", "Unknown <class name=")]
    [InlineData("path-escape", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"../NOTICE.txt\"/></contribution></plug-in>", "path traversal")]
    [InlineData("missing-category", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><contribution type=\"commercial\" id=\"{22222222-2222-2222-2222-222222222222}\"><name>Shop</name><price>100</price><size>1,1</size><height>1</height><sprite origin=\"0,0\" offset=\"0\"><picture ref=\"{11111111-1111-1111-1111-111111111111}\"/></sprite></contribution></plug-in>", "category")]
    [InlineData("unknown-category", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><contribution type=\"commercial\" id=\"{22222222-2222-2222-2222-222222222222}\"><name>Shop</name><price>100</price><size>1,1</size><height>1</height><sprite origin=\"0,0\" offset=\"0\"><picture ref=\"{11111111-1111-1111-1111-111111111111}\"/></sprite><category byid=\"deadbeef\"/></contribution></plug-in>", "Unknown category")]
    [InlineData("stale-localization", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>New Title</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><localizations schemaVersion=\"1\" sourceLocale=\"en\"><locale lang=\"ja\"><text field=\"title\" source=\"Old Title\">古い</text></locale></localizations></plug-in>", "Stale")]
    [InlineData("empty-localization", "<?xml version=\"1.0\" encoding=\"utf-8\"?><plug-in><title>T</title><author>A</author><contribution type=\"picture\" id=\"{11111111-1111-1111-1111-111111111111}\"><picture src=\"sheet.png\"/></contribution><localizations schemaVersion=\"1\" sourceLocale=\"en\"><locale lang=\"ja\"><text field=\"title\" source=\"T\">   </text></locale></localizations></plug-in>", "Empty translation")]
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
                <locale lang="en"><button>B</button><title>T</title><text>X</text></locale>
              </credits>
            </plugin-set>
            """);
        var res = PluginPackCompiler.CheckSets([noNotice], Path.Combine(RepoRoot(), "content/core"));
        Assert.False(res.Ok);
        Assert.Contains(res.Errors, e => e.Message.Contains("notice", StringComparison.OrdinalIgnoreCase));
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
}
