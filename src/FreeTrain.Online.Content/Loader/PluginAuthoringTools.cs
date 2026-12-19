using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace FreeTrain.Online.Content.Loader;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public override string ToString() => $"{R},{G},{B}";
}

public sealed record ColorDiffConflict(
    RgbColor Source,
    RgbColor FirstTarget,
    RgbColor ConflictingTarget,
    int X,
    int Y)
{
    public override string ToString() =>
        $"Inconsistent mapping at ({X},{Y}): ({Source}) -> ({ConflictingTarget}), previously ({FirstTarget})";
}

public sealed record ColorDiffResult(
    ImmutableArray<ColorMapEntry> Mappings,
    ImmutableArray<ColorDiffConflict> Conflicts,
    ImmutableArray<string> Warnings)
{
    public bool HasConflicts => !Conflicts.IsEmpty;

    public string FormatXml(bool wrapInSpriteType = true)
    {
        var sb = new StringBuilder();
        if (wrapInSpriteType)
            sb.AppendLine("<spriteType name=\"colorMapped\">");
        var indent = wrapInSpriteType ? "  " : "";
        foreach (var m in Mappings)
            sb.AppendLine($"{indent}<map from=\"{m.Sr},{m.Sg},{m.Sb}\" to=\"{m.Tr},{m.Tg},{m.Tb}\" />");
        if (wrapInSpriteType)
            sb.AppendLine("</spriteType>");
        return sb.ToString();
    }
}

public enum PreviewBackground
{
    Transparent,
    Season
}

public sealed record PreviewOptions(
    bool Night = false,
    string Season = "spring",
    int Zoom = 1,
    PreviewBackground Background = PreviewBackground.Transparent,
    SpriteEffect? Effect = null);

public sealed record GalleryOptions(
    string Season = "spring",
    bool Night = false,
    int Zoom = 2,
    PreviewBackground Background = PreviewBackground.Season,
    int Columns = 8,
    int Padding = 4);

public sealed record GallerySheetSummary(
    string PluginId,
    ImmutableArray<string> SheetPaths,
    int RecipeCount,
    int FrameCount,
    int InvalidCropCount);

public sealed record GalleryExportResult(
    string SetId,
    string Version,
    string OutputDirectory,
    string IndexHtmlPath,
    ImmutableArray<GallerySheetSummary> Sheets,
    ImmutableArray<PluginLoadIssue> Warnings);

/// <summary>
/// Cross-platform .NET 10 replacements for the legacy ColorDiff and PicturePreviewer
/// authoring tools, built directly on PluginImageCodec and RenderRecipeCompiler.
/// </summary>
public static class PluginAuthoringTools
{
    public const int MaxPreviewZoom = 32;
    public const int MaxGalleryZoom = 8;

    private static readonly XmlReaderSettings SafeXmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true
    };

    public static string NormalizeSeason(string? season)
    {
        var normalized = (season ?? "spring").Trim().ToLowerInvariant();
        return normalized switch
        {
            "spring" => "spring",
            "summer" => "summer",
            "autumn" or "fall" => "autumn",
            "winter" => "winter",
            _ => throw new ArgumentException($"Unsupported season '{season}'. Expected spring, summer, autumn, or winter.")
        };
    }

    public static PreviewBackground ParseBackground(string? value)
    {
        var normalized = (value ?? "transparent").Trim().ToLowerInvariant();
        return normalized switch
        {
            "transparent" or "none" => PreviewBackground.Transparent,
            "season" or "ground" => PreviewBackground.Season,
            _ => throw new ArgumentException($"Unsupported background '{value}'. Expected transparent or season.")
        };
    }

    /// <summary>
    /// Seasonal day/night ground swatches matching legacy PicturePreviewer / ExAV terrain.
    /// </summary>
    public static RgbColor GetSeasonBackgroundColor(string season, bool night)
    {
        var s = NormalizeSeason(season);
        return (s, night) switch
        {
            ("winter", false) => new RgbColor(239, 235, 239),
            ("winter", true) => new RgbColor(90, 89, 99),
            (_, false) => new RgbColor(222, 195, 132),
            (_, true) => new RgbColor(66, 56, 57),
        };
    }

    public static ColorDiffResult DiffColorFiles(string basePath, string variantPath)
    {
        var baseImg = PluginImageCodec.DecodeAuto(File.ReadAllBytes(basePath), requireRgb8Png: false, owner: basePath);
        var variantImg = PluginImageCodec.DecodeAuto(File.ReadAllBytes(variantPath), requireRgb8Png: false, owner: variantPath);
        return DiffColors(baseImg, variantImg);
    }

    public static ColorDiffResult DiffColors(DecodedImage baseImage, DecodedImage variantImage)
    {
        if (baseImage.Width != variantImage.Width || baseImage.Height != variantImage.Height)
            throw new InvalidDataException(
                $"Images have different dimensions ({baseImage.Width}x{baseImage.Height} vs {variantImage.Width}x{variantImage.Height}).");

        var baseKey = ReadPixel(baseImage.Rgb, 0);
        var variantKey = ReadPixel(variantImage.Rgb, 0);
        var baseKeyNight = PluginImageCodec.NightColor(baseKey.R, baseKey.G, baseKey.B);
        var variantKeyNight = PluginImageCodec.NightColor(variantKey.R, variantKey.G, variantKey.B);

        var assoc = new Dictionary<RgbColor, RgbColor>();
        var conflicted = new HashSet<RgbColor>();
        var mappings = ImmutableArray.CreateBuilder<ColorMapEntry>();
        var conflicts = ImmutableArray.CreateBuilder<ColorDiffConflict>();
        var warnings = ImmutableArray.CreateBuilder<string>();

        if (baseKey != variantKey)
        {
            warnings.Add(
                $"Top-left transparency keys differ: base=({baseKey}), variant=({variantKey}). " +
                "Verify both sheets share the same transparency key.");
        }

        var width = baseImage.Width;
        var height = baseImage.Height;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var idx = (y * width + x) * 3;
                var src = ReadPixel(baseImage.Rgb, idx);
                var dst = ReadPixel(variantImage.Rgb, idx);

                if (assoc.TryGetValue(src, out var existing))
                {
                    if (existing != dst && conflicted.Add(src))
                        conflicts.Add(new ColorDiffConflict(src, existing, dst, x, y));
                }
                else
                {
                    assoc[src] = dst;
                    if (src != dst && !(src == baseKey && dst == variantKey))
                        mappings.Add(new ColorMapEntry(src.R, src.G, src.B, dst.R, dst.G, dst.B));
                }
            }
        }

        foreach (var m in mappings)
        {
            var src = new RgbColor(m.Sr, m.Sg, m.Sb);
            var dst = new RgbColor(m.Tr, m.Tg, m.Tb);

            if (src == baseKey)
                warnings.Add($"Source color ({src}) matches base top-left transparency key; transparent pixels are not color-mapped.");
            if (dst == variantKey)
                warnings.Add($"Target color ({dst}) matches variant top-left transparency key.");

            if (src != baseKey && PluginImageCodec.NightColor(src.R, src.G, src.B) == baseKeyNight)
                warnings.Add($"Source color ({src}) quarters to the same night color as transparency key ({baseKey}) and will become transparent under automatic night conversion.");
            if (dst != variantKey && PluginImageCodec.NightColor(dst.R, dst.G, dst.B) == variantKeyNight)
                warnings.Add($"Target color ({dst}) quarters to the same night color as transparency key ({variantKey}) and will become transparent under automatic night conversion.");

            if (IsNightLightMarker(src))
                warnings.Add($"Source color ({src}) is an ExAV automatic-night light marker and turns emissive at night.");
            if (IsNightLightMarker(dst))
                warnings.Add($"Target color ({dst}) is an ExAV automatic-night light marker and turns emissive at night.");
        }

        return new ColorDiffResult(mappings.ToImmutable(), conflicts.ToImmutable(), warnings.ToImmutable());
    }

    public static SpriteEffect ParseSpriteTypeXml(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return SpriteEffect.Simple;

        XDocument doc;
        try
        {
            using var sr = new StringReader(xml);
            using var reader = XmlReader.Create(sr, SafeXmlSettings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"Invalid <spriteType> XML: {ex.Message}", ex);
        }

        var root = doc.Root ?? throw new InvalidDataException("Empty <spriteType> XML.");
        if (root.Name.LocalName is not ("spriteType" or "colorVariation"))
            throw new InvalidDataException($"Expected <spriteType> or <colorVariation> root element, got <{root.Name.LocalName}>.");

        return RenderRecipeCompiler.ParseSpriteTypeElement(root);
    }

    public static byte[] RenderPreviewFile(string inputPath, string outputPath, PreviewOptions options)
    {
        var img = PluginImageCodec.DecodeAuto(File.ReadAllBytes(inputPath), requireRgb8Png: false, owner: inputPath);
        var png = RenderPreviewPng(img, options);
        var parent = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        File.WriteAllBytes(outputPath, png);
        return png;
    }

    public static byte[] RenderPreviewPng(DecodedImage image, PreviewOptions options)
    {
        if (options.Zoom < 1 || options.Zoom > MaxPreviewZoom)
            throw new ArgumentOutOfRangeException(nameof(options), $"Zoom must be between 1 and {MaxPreviewZoom} (got {options.Zoom}).");

        var season = NormalizeSeason(options.Season);
        var outWidth = (long)image.Width * options.Zoom;
        var outHeight = (long)image.Height * options.Zoom;
        if (outWidth > PluginImageCodec.MaxDimension || outHeight > PluginImageCodec.MaxDimension ||
            outWidth * outHeight > PluginImageCodec.MaxPixels)
        {
            throw new InvalidDataException(
                $"Preview output dimensions {outWidth}x{outHeight} exceed PNG limits ({PluginImageCodec.MaxDimension}x{PluginImageCodec.MaxDimension}, {PluginImageCodec.MaxPixels} px).");
        }

        var rgba = PluginImageCodec.BuildSurface(image.Rgb, image.Width, image.Height, options.Night);
        if (options.Effect != null && options.Effect.Kind != "simple")
            rgba = PluginImageCodec.ApplyEffect(rgba, options.Effect, options.Night);

        if (options.Background == PreviewBackground.Season)
        {
            var bg = GetSeasonBackgroundColor(season, options.Night);
            CompositeOverSolidBackground(rgba, bg);
        }

        var scaled = options.Zoom == 1
            ? rgba
            : ScaleNearestNeighbor(rgba, image.Width, image.Height, options.Zoom);

        return PluginImageCodec.EncodeRgbaPng((int)outWidth, (int)outHeight, scaled);
    }

    /// <summary>
    /// Compiles a plugin set with the exact server loader and exports per-plugin sprite
    /// contact sheets plus a static index.html for offline visual review.
    /// </summary>
    public static GalleryExportResult ExportGallery(
        string setDirectory,
        string outputDirectory,
        string? coreDirectory = null,
        GalleryOptions? options = null)
    {
        var opt = options ?? new GalleryOptions();
        if (opt.Zoom < 1 || opt.Zoom > MaxGalleryZoom)
            throw new ArgumentOutOfRangeException(nameof(options), $"Gallery zoom must be between 1 and {MaxGalleryZoom} (got {opt.Zoom}).");
        if (opt.Columns < 1 || opt.Columns > 64)
            throw new ArgumentOutOfRangeException(nameof(options), $"Gallery columns must be between 1 and 64 (got {opt.Columns}).");
        if (opt.Padding < 0 || opt.Padding > 32)
            throw new ArgumentOutOfRangeException(nameof(options), $"Gallery padding must be between 0 and 32 (got {opt.Padding}).");

        var season = NormalizeSeason(opt.Season);
        var variantKey = $"{season}/{(opt.Night ? "night" : "day")}";
        var bgColor = GetSeasonBackgroundColor(season, opt.Night);

        var tempCache = Path.Combine(Path.GetTempPath(), "ft-gallery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempCache);
        try
        {
            var summary = PluginPackCompiler.PrepareSet(setDirectory, tempCache, coreDirectory);
            var outFull = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(outFull);

            var urlPrefix = $"/api/content/{summary.Id}/{summary.ContentKey}/";
            using var catalogDoc = JsonDocument.Parse(File.ReadAllBytes(summary.CatalogPath));
            var root = catalogDoc.RootElement;
            var surfaceSets = root.GetProperty("surfaceSets");
            var renderRecipes = root.GetProperty("renderRecipes");

            var decodedSurfaces = new Dictionary<string, (int Width, int Height, byte[] Rgba)>(StringComparer.Ordinal);
            (int Width, int Height, byte[] Rgba) LoadSurface(string surfaceSetId)
            {
                var binding = surfaceSets.GetProperty(surfaceSetId).GetProperty(variantKey);
                var url = binding.GetProperty("image").GetProperty("url").GetString()!;
                if (decodedSurfaces.TryGetValue(url, out var cached)) return cached;

                var rel = url.StartsWith(urlPrefix, StringComparison.Ordinal)
                    ? url[urlPrefix.Length..]
                    : url.TrimStart('/');
                var fullPath = Path.Combine(summary.CacheDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
                var decoded = PluginImageCodec.DecodePngRgba(File.ReadAllBytes(fullPath), fullPath);
                decodedSurfaces[url] = decoded;
                return decoded;
            }

            var byPlugin = new Dictionary<string, List<JsonElement>>(StringComparer.Ordinal);
            foreach (var recipe in renderRecipes.EnumerateArray())
            {
                var handler = recipe.GetProperty("handler").GetString() ?? "";
                if (handler == "metadata") continue;
                var pluginId = recipe.GetProperty("pluginId").GetString() ?? "unknown";
                if (!byPlugin.TryGetValue(pluginId, out var list))
                {
                    list = [];
                    byPlugin[pluginId] = list;
                }
                list.Add(recipe);
            }

            var sheets = ImmutableArray.CreateBuilder<GallerySheetSummary>();
            var htmlEntries = new List<(string PluginId, ImmutableArray<string> Files, int Recipes, int Frames, int InvalidCrops, List<string> Diagnostics)>();

            foreach (var (pluginId, recipes) in byPlugin.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                var tiles = new List<SpriteTile>();
                var diagnostics = new List<string>();
                var invalidCount = 0;

                foreach (var recipe in recipes)
                {
                    var recipeId = recipe.GetProperty("id").GetString() ?? "";
                    var handler = recipe.GetProperty("handler").GetString() ?? "";
                    foreach (var frame in recipe.GetProperty("frames").EnumerateArray())
                    {
                        var status = frame.GetProperty("status").GetString() ?? "";
                        var frameKey = frame.GetProperty("key").GetString() ?? "";
                        if (status == "invisible") continue;
                        if (status == "invalid-source-crop")
                        {
                            invalidCount++;
                            diagnostics.Add($"{recipeId} ({handler}) / {frameKey}");
                            continue;
                        }
                        if (!frame.TryGetProperty("surfaceSet", out var ssProp) || ssProp.ValueKind != JsonValueKind.String)
                            continue;
                        if (!frame.TryGetProperty("rectangle", out var rectProp) || rectProp.ValueKind != JsonValueKind.Array)
                            continue;

                        var rect = rectProp.EnumerateArray().Select(e => e.GetInt32()).ToArray();
                        if (rect.Length != 4 || rect[2] <= 0 || rect[3] <= 0) continue;

                        var surface = LoadSurface(ssProp.GetString()!);
                        if (rect[0] < 0 || rect[1] < 0 || rect[0] + rect[2] > surface.Width || rect[1] + rect[3] > surface.Height)
                        {
                            invalidCount++;
                            diagnostics.Add($"{recipeId} ({handler}) / {frameKey}");
                            continue;
                        }

                        var cropped = CropRgba(surface.Rgba, surface.Width, rect[0], rect[1], rect[2], rect[3]);
                        tiles.Add(new SpriteTile(rect[2], rect[3], cropped));
                    }
                }

                var sheetFiles = ImmutableArray.CreateBuilder<string>();
                if (tiles.Count > 0)
                {
                    var pages = BuildContactSheetPages(tiles, opt, bgColor);
                    var baseName = SanitizeFileName(pluginId);
                    for (var p = 0; p < pages.Count; p++)
                    {
                        var fileName = pages.Count == 1 ? $"{baseName}.png" : $"{baseName}-{p + 1}.png";
                        var filePath = Path.Combine(outFull, fileName);
                        File.WriteAllBytes(filePath, pages[p]);
                        sheetFiles.Add(filePath);
                    }
                }

                var builtFiles = sheetFiles.ToImmutable();
                sheets.Add(new GallerySheetSummary(pluginId, builtFiles, recipes.Count, tiles.Count, invalidCount));
                htmlEntries.Add((pluginId, builtFiles, recipes.Count, tiles.Count, invalidCount, diagnostics));
            }

            // Economics columns come from the same bindings the server uses; a failure here
            // must not hide the sprites, so it is reported in the page instead.
            ContentReport? report = null;
            string? reportError = null;
            try { report = PluginContentReport.Build([summary.CatalogPath]); }
            catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                reportError = ex.Message;
            }

            var indexPath = Path.Combine(outFull, "index.html");
            WriteGalleryIndexHtml(indexPath, summary.Id, summary.Version, variantKey, opt, htmlEntries, report, reportError);

            return new GalleryExportResult(
                summary.Id,
                summary.Version,
                outFull,
                indexPath,
                sheets.ToImmutable(),
                summary.Warnings);
        }
        finally
        {
            try { if (Directory.Exists(tempCache)) Directory.Delete(tempCache, recursive: true); } catch { }
        }
    }

    private sealed record SpriteTile(int Width, int Height, byte[] Rgba);

    private static List<byte[]> BuildContactSheetPages(List<SpriteTile> tiles, GalleryOptions opt, RgbColor bgColor)
    {
        var pad = opt.Padding;
        var zoom = opt.Zoom;
        var rows = new List<(List<SpriteTile> Tiles, int Width, int Height)>();
        for (var i = 0; i < tiles.Count; i += opt.Columns)
        {
            var rowTiles = tiles.GetRange(i, Math.Min(opt.Columns, tiles.Count - i));
            var rowW = pad + rowTiles.Sum(t => t.Width * zoom + pad);
            var rowH = rowTiles.Max(t => t.Height * zoom);
            rows.Add((rowTiles, rowW, rowH));
        }

        // Partition rows into pages that stay well within PluginImageCodec limits.
        var pages = new List<byte[]>();
        var currentRows = new List<(List<SpriteTile> Tiles, int Width, int Height)>();
        var currentW = 0;
        var currentH = pad;

        void FlushPage()
        {
            if (currentRows.Count == 0) return;
            var sheetW = Math.Max(1, currentW);
            var sheetH = Math.Max(1, currentH);
            var rgba = new byte[sheetW * sheetH * 4];
            if (opt.Background == PreviewBackground.Season)
            {
                for (var i = 0; i < rgba.Length; i += 4)
                {
                    rgba[i] = bgColor.R;
                    rgba[i + 1] = bgColor.G;
                    rgba[i + 2] = bgColor.B;
                    rgba[i + 3] = 255;
                }
            }

            var y = pad;
            foreach (var row in currentRows)
            {
                var x = pad;
                foreach (var tile in row.Tiles)
                {
                    var scaled = zoom == 1 ? tile.Rgba : ScaleNearestNeighbor(tile.Rgba, tile.Width, tile.Height, zoom);
                    var tw = tile.Width * zoom;
                    var th = tile.Height * zoom;
                    BlitAlphaOver(rgba, sheetW, scaled, tw, th, x, y);
                    x += tw + pad;
                }
                y += row.Height + pad;
            }

            pages.Add(PluginImageCodec.EncodeRgbaPng(sheetW, sheetH, rgba));
            currentRows.Clear();
            currentW = 0;
            currentH = pad;
        }

        foreach (var row in rows)
        {
            var nextW = Math.Max(currentW, row.Width);
            var nextH = currentH + row.Height + pad;
            var exceeds = nextW > PluginImageCodec.MaxDimension ||
                          nextH > PluginImageCodec.MaxDimension ||
                          (long)nextW * nextH > PluginImageCodec.MaxPixels;
            if (exceeds && currentRows.Count > 0)
            {
                FlushPage();
                nextW = row.Width;
                nextH = pad + row.Height + pad;
            }
            if (nextW > PluginImageCodec.MaxDimension || nextH > PluginImageCodec.MaxDimension ||
                (long)nextW * nextH > PluginImageCodec.MaxPixels)
            {
                throw new InvalidDataException($"Contact sheet row ({nextW}x{nextH}) exceeds PNG size limits; lower --zoom or --columns.");
            }
            currentRows.Add(row);
            currentW = nextW;
            currentH = nextH;
        }
        FlushPage();
        return pages;
    }

    private static void WriteGalleryIndexHtml(
        string indexPath,
        string setId,
        string version,
        string variantKey,
        GalleryOptions opt,
        List<(string PluginId, ImmutableArray<string> Files, int Recipes, int Frames, int InvalidCrops, List<string> Diagnostics)> entries,
        ContentReport? report,
        string? reportError)
    {
        var sb = new StringBuilder();
        var totalRecipes = entries.Sum(e => e.Recipes);
        var totalFrames = entries.Sum(e => e.Frames);
        var totalInvalid = entries.Sum(e => e.InvalidCrops);
        sb.AppendLine("<!doctype html>");
        sb.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.AppendLine($"<title>{WebUtility.HtmlEncode(setId)} v{WebUtility.HtmlEncode(version)} — Sprite Gallery</title>");
        sb.AppendLine("<style>body{font:14px/1.4 system-ui,sans-serif;margin:24px;background:#e1e7e1;color:#162c2b}section{background:#fff;border:1px solid #a7b9b7;padding:12px 16px;margin:16px 0}img{image-rendering:pixelated;max-width:100%;display:block;margin:8px 0;background:repeating-conic-gradient(#c7d5c2 0% 25%,#dce6d8 0% 50%) 50%/16px 16px;border:1px solid #c5d1cf}.warn{color:#9a3412}" + PluginContentReport.TableCss + "</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>{WebUtility.HtmlEncode(setId)} <small>v{WebUtility.HtmlEncode(version)}</small></h1>");
        sb.AppendLine($"<p>Variant: <code>{WebUtility.HtmlEncode(variantKey)}</code> · Zoom: <code>{opt.Zoom}x</code> · Background: <code>{opt.Background.ToString().ToLowerInvariant()}</code> · {entries.Count} plugin(s), {totalRecipes} recipe(s), {totalFrames} frame(s), {totalInvalid} invalid crop(s).</p>");
        if (report != null && report.Entries.Length > 0)
            sb.AppendLine("<p>City buildings list their price per tile, which orders automatic development. " +
                          "<em>Pool #</em> ranks are within this set only; run <code>freetrain-plugins report</code> " +
                          "with several sets for the combined order.</p>");
        if (reportError != null)
            sb.AppendLine($"<p class=\"warn\">Development and population columns unavailable: {WebUtility.HtmlEncode(reportError)}</p>");
        var reportRows = report?.DevelopmentOrder.ToLookup(r => r.PluginId, StringComparer.Ordinal);
        foreach (var e in entries)
        {
            sb.AppendLine("<section>");
            sb.AppendLine($"<h2>{WebUtility.HtmlEncode(e.PluginId)}</h2>");
            sb.AppendLine($"<p>{e.Recipes} recipe(s) · {e.Frames} frame(s)" +
                          (e.InvalidCrops > 0 ? $" · <span class=\"warn\">{e.InvalidCrops} invalid crop(s)</span>" : "") +
                          "</p>");
            foreach (var file in e.Files)
            {
                var rel = WebUtility.HtmlEncode(Path.GetFileName(file));
                sb.AppendLine($"<img src=\"{rel}\" alt=\"{WebUtility.HtmlEncode(e.PluginId)}\" />");
            }
            if (reportRows != null && reportRows.Contains(e.PluginId))
                PluginContentReport.GalleryTable(sb, reportRows[e.PluginId]);
            if (e.Diagnostics.Count > 0)
            {
                sb.AppendLine("<details class=\"warn\"><summary>Out-of-bounds crop diagnostics</summary><ul>");
                foreach (var d in e.Diagnostics)
                    sb.AppendLine($"<li><code>{WebUtility.HtmlEncode(d)}</code></li>");
                sb.AppendLine("</ul></details>");
            }
            sb.AppendLine("</section>");
        }
        sb.AppendLine("</body></html>");
        File.WriteAllText(indexPath, sb.ToString(), new UTF8Encoding(false));
    }

    private static byte[] CropRgba(byte[] src, int srcWidth, int sx, int sy, int w, int h)
    {
        var dst = new byte[w * h * 4];
        var rowBytes = w * 4;
        for (var y = 0; y < h; y++)
            Buffer.BlockCopy(src, ((sy + y) * srcWidth + sx) * 4, dst, y * rowBytes, rowBytes);
        return dst;
    }

    private static void BlitAlphaOver(byte[] dst, int dstWidth, byte[] src, int srcWidth, int srcHeight, int dx, int dy)
    {
        for (var y = 0; y < srcHeight; y++)
        {
            var dstRow = ((dy + y) * dstWidth + dx) * 4;
            var srcRow = y * srcWidth * 4;
            for (var x = 0; x < srcWidth; x++)
            {
                var si = srcRow + x * 4;
                var a = src[si + 3];
                if (a == 0) continue;
                var di = dstRow + x * 4;
                if (a == 255)
                {
                    dst[di] = src[si];
                    dst[di + 1] = src[si + 1];
                    dst[di + 2] = src[si + 2];
                    dst[di + 3] = 255;
                }
                else
                {
                    var inv = 255 - a;
                    dst[di] = (byte)((src[si] * a + dst[di] * inv) / 255);
                    dst[di + 1] = (byte)((src[si + 1] * a + dst[di + 1] * inv) / 255);
                    dst[di + 2] = (byte)((src[si + 2] * a + dst[di + 2] * inv) / 255);
                    dst[di + 3] = (byte)Math.Min(255, a + (dst[di + 3] * inv) / 255);
                }
            }
        }
    }

    private static void CompositeOverSolidBackground(byte[] rgba, RgbColor bg)
    {
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] == 0)
            {
                rgba[i] = bg.R;
                rgba[i + 1] = bg.G;
                rgba[i + 2] = bg.B;
                rgba[i + 3] = 255;
            }
        }
    }

    private static byte[] ScaleNearestNeighbor(byte[] rgba, int width, int height, int zoom)
    {
        var outW = width * zoom;
        var outH = height * zoom;
        var dst = new byte[outW * outH * 4];
        for (var y = 0; y < height; y++)
        {
            var srcRow = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                var si = srcRow + x * 4;
                byte r = rgba[si], g = rgba[si + 1], b = rgba[si + 2], a = rgba[si + 3];
                for (var zy = 0; zy < zoom; zy++)
                {
                    var dstRow = ((y * zoom + zy) * outW + x * zoom) * 4;
                    for (var zx = 0; zx < zoom; zx++)
                    {
                        var di = dstRow + zx * 4;
                        dst[di] = r;
                        dst[di + 1] = g;
                        dst[di + 2] = b;
                        dst[di + 3] = a;
                    }
                }
            }
        }
        return dst;
    }

    private static RgbColor ReadPixel(byte[] rgb, int index) => new(rgb[index], rgb[index + 1], rgb[index + 2]);

    private static bool IsNightLightMarker(RgbColor c) =>
        (c.R == 8 && c.G == 0 && c.B == 0) ||
        (c.R == 0 && c.G == 8 && c.B == 0) ||
        (c.R == 0 && c.G == 0 && c.B == 8);

    private static string SanitizeFileName(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
            sb.Append(char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' ? ch : '_');
        return sb.Length == 0 ? "plugin" : sb.ToString();
    }
}
