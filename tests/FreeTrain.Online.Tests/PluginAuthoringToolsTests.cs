using System.IO.Compression;
using System.Text;
using FreeTrain.Online.Content.Loader;
using Xunit;

namespace FreeTrain.Online.Tests;

public sealed class PluginAuthoringToolsTests : IDisposable
{
    private readonly string tempRoot = Path.Combine(Path.GetTempPath(), "ft-authoring-tools-" + Guid.NewGuid().ToString("N"));

    public PluginAuthoringToolsTests() => Directory.CreateDirectory(tempRoot);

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

    private static DecodedImage MakeImage(int width, int height, params (byte R, byte G, byte B)[] pixels)
    {
        Assert.Equal(width * height, pixels.Length);
        var rgb = new byte[pixels.Length * 3];
        for (var i = 0; i < pixels.Length; i++)
        {
            rgb[i * 3] = pixels[i].R;
            rgb[i * 3 + 1] = pixels[i].G;
            rgb[i * 3 + 2] = pixels[i].B;
        }
        return new DecodedImage(width, height, rgb, 2);
    }

    internal static byte[] EncodeRgb8Png(int width, int height, byte[] rgb)
    {
        var raw = new byte[height * (1 + width * 3)];
        for (var y = 0; y < height; y++)
        {
            var row = y * (1 + width * 3);
            raw[row] = 0;
            Buffer.BlockCopy(rgb, y * width * 3, raw, row + 1, width * 3);
        }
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
            var crc = PluginImageCodec.Crc32(typeBytes.Concat(data).ToArray());
            Span<byte> crcBuf = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crcBuf, crc);
            s.Write(crcBuf);
        }
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; ihdr[9] = 2;
        WriteChunk(ms, "IHDR", ihdr);
        using var zms = new MemoryStream();
        using (var zlib = new ZLibStream(zms, CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(raw);
        WriteChunk(ms, "IDAT", zms.ToArray());
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static (byte R, byte G, byte B, byte A) PixelAt(byte[] rgba, int width, int x, int y)
    {
        var i = (y * width + x) * 4;
        return (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
    }

    [Fact]
    public void ColorDiff_emits_deterministic_mappings_and_roundtrips_through_preview()
    {
        var key = ((byte)255, (byte)0, (byte)255);
        var baseImg = MakeImage(2, 2,
            key, (200, 0, 0),
            (100, 0, 0), (40, 40, 40));
        var variantImg = MakeImage(2, 2,
            key, (0, 120, 220),
            (0, 60, 110), (40, 40, 40));

        var diff = PluginAuthoringTools.DiffColors(baseImg, variantImg);
        Assert.False(diff.HasConflicts);
        Assert.Empty(diff.Warnings);
        Assert.Equal(2, diff.Mappings.Length);
        Assert.Equal(new ColorMapEntry(200, 0, 0, 0, 120, 220), diff.Mappings[0]);
        Assert.Equal(new ColorMapEntry(100, 0, 0, 0, 60, 110), diff.Mappings[1]);

        var wrappedXml = diff.FormatXml(wrapInSpriteType: true);
        Assert.Contains("<spriteType name=\"colorMapped\">", wrappedXml);
        Assert.Contains("<map from=\"200,0,0\" to=\"0,120,220\" />", wrappedXml);
        Assert.Contains("<map from=\"100,0,0\" to=\"0,60,110\" />", wrappedXml);

        var mapsOnly = diff.FormatXml(wrapInSpriteType: false);
        Assert.DoesNotContain("<spriteType", mapsOnly);

        // Round-trip: apply generated XML to baseImg and verify it matches variantImg.
        var effect = PluginAuthoringTools.ParseSpriteTypeXml(wrappedXml);
        var renderedPng = PluginAuthoringTools.RenderPreviewPng(baseImg, new PreviewOptions(Effect: effect));
        var (w, h, rgba) = PluginImageCodec.DecodePngRgba(renderedPng);
        Assert.Equal(2, w);
        Assert.Equal(2, h);
        Assert.Equal((0, 0, 0, 0), PixelAt(rgba, w, 0, 0));
        Assert.Equal((0, 120, 220, 255), PixelAt(rgba, w, 1, 0));
        Assert.Equal((0, 60, 110, 255), PixelAt(rgba, w, 0, 1));
        Assert.Equal((40, 40, 40, 255), PixelAt(rgba, w, 1, 1));
    }

    [Fact]
    public void ColorDiff_reports_inconsistent_mappings_and_dimension_mismatch()
    {
        var key = ((byte)255, (byte)0, (byte)255);
        var baseImg = MakeImage(2, 2,
            key, (200, 0, 0),
            (200, 0, 0), (40, 40, 40));
        var variantImg = MakeImage(2, 2,
            key, (0, 200, 0),
            (0, 0, 200), (40, 40, 40));

        var diff = PluginAuthoringTools.DiffColors(baseImg, variantImg);
        Assert.True(diff.HasConflicts);
        var conflict = Assert.Single(diff.Conflicts);
        Assert.Equal(new RgbColor(200, 0, 0), conflict.Source);
        Assert.Equal(new RgbColor(0, 200, 0), conflict.FirstTarget);
        Assert.Equal(new RgbColor(0, 0, 200), conflict.ConflictingTarget);
        Assert.Equal(0, conflict.X);
        Assert.Equal(1, conflict.Y);

        var small = MakeImage(1, 1, key);
        Assert.Throws<InvalidDataException>(() => PluginAuthoringTools.DiffColors(baseImg, small));
    }

    [Fact]
    public void ColorDiff_warns_on_key_mismatch_night_transparency_trap_and_light_markers()
    {
        var baseImg = MakeImage(2, 2,
            (255, 0, 255), (200, 0, 0),
            (8, 0, 0), (10, 20, 30));
        var variantImg = MakeImage(2, 2,
            (0, 255, 0), (253, 1, 254),
            (0, 8, 0), (10, 20, 30));

        var diff = PluginAuthoringTools.DiffColors(baseImg, variantImg);
        Assert.False(diff.HasConflicts);
        Assert.Contains(diff.Warnings, w => w.Contains("Top-left transparency keys differ"));
        Assert.Contains(diff.Warnings, w => w.Contains("light marker"));

        // Verify night quarter-color trap against matching #FF00FF key.
        var sameKeyBase = MakeImage(2, 1, (255, 0, 255), (100, 100, 100));
        var sameKeyVar = MakeImage(2, 1, (255, 0, 255), (253, 1, 254));
        var trapDiff = PluginAuthoringTools.DiffColors(sameKeyBase, sameKeyVar);
        Assert.Contains(trapDiff.Warnings, w => w.Contains("automatic night conversion"));
    }

    [Fact]
    public void Preview_applies_night_lights_season_background_zoom_and_hue_transform()
    {
        var img = MakeImage(2, 2,
            (255, 0, 255), (8, 0, 0),
            (200, 0, 0), (253, 1, 254));

        // Night + winter ground background + 2x nearest-neighbor zoom.
        var png = PluginAuthoringTools.RenderPreviewPng(img, new PreviewOptions(
            Night: true,
            Season: "winter",
            Zoom: 2,
            Background: PreviewBackground.Season));
        var (w, h, rgba) = PluginImageCodec.DecodePngRgba(png);
        Assert.Equal(4, w);
        Assert.Equal(4, h);
        // (0,0) top-left key -> winter night ground (90,89,99) across 2x2 block.
        Assert.Equal((90, 89, 99, 255), PixelAt(rgba, w, 0, 0));
        Assert.Equal((90, 89, 99, 255), PixelAt(rgba, w, 1, 1));
        // (1,0) red light marker (8,0,0) -> (255,8,8).
        Assert.Equal((255, 8, 8, 255), PixelAt(rgba, w, 2, 0));
        Assert.Equal((255, 8, 8, 255), PixelAt(rgba, w, 3, 1));
        // (0,1) normal red (200,0,0) -> quartered (50,0,0).
        Assert.Equal((50, 0, 0, 255), PixelAt(rgba, w, 0, 2));
        // (1,1) (253,1,254) quarters to (63,0,63) == NightColor(255,0,255) -> transparent -> winter night ground!
        Assert.Equal((90, 89, 99, 255), PixelAt(rgba, w, 2, 2));

        // HueTransform + transparent background.
        var hueEffect = PluginAuthoringTools.ParseSpriteTypeXml("""
            <spriteType name="hueTransform">
              <map from="*,0,0" to="0,128,255" />
            </spriteType>
            """);
        var huePng = PluginAuthoringTools.RenderPreviewPng(img, new PreviewOptions(
            Night: false,
            Zoom: 1,
            Background: PreviewBackground.Transparent,
            Effect: hueEffect));
        var (hw, hh, hrgba) = PluginImageCodec.DecodePngRgba(huePng);
        Assert.Equal((0, 0, 0, 0), PixelAt(hrgba, hw, 0, 0));
        // (200,0,0) mapped via hue target (0,128,255): r=0, g=(128*200)>>8=100, b=(255*200+255)>>8=200.
        Assert.Equal((0, 100, 200, 255), PixelAt(hrgba, hw, 0, 1));
    }

    [Fact]
    public void ParseSpriteTypeXml_accepts_colorVariation_wrapper_and_rejects_doctype()
    {
        var nested = PluginAuthoringTools.ParseSpriteTypeXml("""
            <colorVariation>
              <spriteType name="colorMapped">
                <map from="10,20,30" to="40,50,60" />
              </spriteType>
            </colorVariation>
            """);
        Assert.Equal("color-map", nested.Kind);
        Assert.Single(nested.Maps!);

        Assert.Equal("simple", PluginAuthoringTools.ParseSpriteTypeXml("<colorVariation />").Kind);
        Assert.Throws<InvalidDataException>(() => PluginAuthoringTools.ParseSpriteTypeXml("<!DOCTYPE x><spriteType name=\"default\"/>"));
        Assert.Throws<InvalidDataException>(() => PluginAuthoringTools.ParseSpriteTypeXml("<spriteType name=\"unknown\"/>"));
    }

    [Fact]
    public void ExportGallery_writes_plugin_contact_sheet_png_and_index_html()
    {
        var setDir = Path.Combine(tempRoot, "gallery-set");
        var pdir = Path.Combine(setDir, "plugins", "com.example.art");
        Directory.CreateDirectory(pdir);

        File.WriteAllText(Path.Combine(setDir, "NOTICE.txt"), "Test notice\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(setDir, "plugin-set.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <plugin-set schemaVersion="1" id="gallery-set" version="1.0.0">
              <plugins root="plugins" discovery="immediate-children" />
              <credits defaultLocale="en">
                <locale lang="en">
                  <button>Credits</button>
                  <title>Gallery Test</title>
                  <text>Synthetic art.</text>
                </locale>
              </credits>
              <notice path="NOTICE.txt" />
            </plugin-set>
            """, new UTF8Encoding(false));

        var rgb = new byte[32 * 32 * 3];
        for (var i = 0; i < 32 * 32; i++)
        {
            rgb[i * 3] = i == 0 ? (byte)255 : (byte)80;
            rgb[i * 3 + 1] = i == 0 ? (byte)0 : (byte)160;
            rgb[i * 3 + 2] = i == 0 ? (byte)255 : (byte)220;
        }
        File.WriteAllBytes(Path.Combine(pdir, "sheet.png"), EncodeRgb8Png(32, 32, rgb));
        File.WriteAllText(Path.Combine(pdir, "plugin.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Gallery Art</title>
              <author>Test Author</author>
              <contribution type="picture" id="{11111111-2222-3333-4444-555555555555}">
                <picture src="sheet.png" />
              </contribution>
              <contribution type="commercial" id="{66666666-7777-8888-9999-000000000000}">
                <group>Shops</group>
                <name>Corner Store</name>
                <price>500</price>
                <size>1,1</size>
                <height>1</height>
                <sprite origin="0,0" offset="0">
                  <picture ref="{11111111-2222-3333-4444-555555555555}" />
                </sprite>
                <category byid="10" />
              </contribution>
            </plug-in>
            """, new UTF8Encoding(false));

        var outDir = Path.Combine(tempRoot, "gallery-out");
        var coreDir = Path.Combine(RepoRoot(), "content", "core");
        var exported = PluginAuthoringTools.ExportGallery(
            setDir,
            outDir,
            coreDir,
            new GalleryOptions(Season: "winter", Night: true, Zoom: 2, Background: PreviewBackground.Season));

        Assert.Equal("gallery-set", exported.SetId);
        Assert.True(File.Exists(exported.IndexHtmlPath));
        var sheet = Assert.Single(exported.Sheets);
        Assert.Equal("com.example.art", sheet.PluginId);
        Assert.Equal(1, sheet.RecipeCount);
        Assert.Equal(1, sheet.FrameCount);
        Assert.Equal(0, sheet.InvalidCropCount);
        var pngPath = Assert.Single(sheet.SheetPaths);
        Assert.True(File.Exists(pngPath));

        var (sw, sh, srgba) = PluginImageCodec.DecodePngRgba(File.ReadAllBytes(pngPath));
        Assert.True(sw >= 64 && sh >= 32);
        // Corner padding pixel uses winter night ground swatch (90,89,99).
        Assert.Equal((90, 89, 99, 255), PixelAt(srgba, sw, 0, 0));

        var html = File.ReadAllText(exported.IndexHtmlPath);
        Assert.Contains("com.example.art", html);
        Assert.Contains("winter/night", html);
        // Development columns: 500 for a 1x1 commercial is its price per tile, ranked
        // first in this set's structures pool.
        Assert.Contains("<th>Price/tile</th>", html);
        Assert.Contains("<td>Corner Store</td><td>fixed</td><td>1&#215;1</td>", html);
        Assert.Contains("<td>structures #1</td>", html);
        Assert.DoesNotContain("columns unavailable", html);
    }
}
