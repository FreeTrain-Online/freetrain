using System.Globalization;
using System.Text;
using FreeTrain.Online.Content;
using FreeTrain.Online.Content.Loader;

namespace FreeTrain.Online.Plugins.Cli;

public static class Program
{
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            PrintUsage(stdout);
            return 0;
        }

        try
        {
            return args[0] switch
            {
                "check" => RunCheck(args[1..], stdout, stderr),
                "prepare" => RunPrepare(args[1..], stdout, stderr),
                "color-diff" => RunColorDiff(args[1..], stdout, stderr),
                "preview" => RunPreview(args[1..], stdout, stderr),
                "gallery" => RunGallery(args[1..], stdout, stderr),
                "report" => RunReport(args[1..], stdout, stderr),
                _ => UnknownCommand(args[0], stdout, stderr)
            };
        }
        catch (PluginLoadException ex)
        {
            foreach (var issue in ex.Issues)
                stderr.WriteLine(issue);
            return 1;
        }
        catch (Exception ex)
        {
            stderr.WriteLine("error: " + ex.Message);
            return 1;
        }
    }

    private static int RunCheck(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var dirs = new List<string>();
        string? coreDir = null;
        string? galleryOut = null;
        var season = "spring";
        var night = false;
        var zoom = 2;
        var bg = PreviewBackground.Season;
        var columns = 8;

        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];
            else if (args[i] == "--gallery" && i + 1 < args.Length) galleryOut = args[++i];
            else if (args[i] == "--season" && i + 1 < args.Length) season = args[++i];
            else if (args[i] == "--night") night = true;
            else if (args[i] == "--zoom" && i + 1 < args.Length) zoom = ParseIntArg("--zoom", args[++i]);
            else if (args[i] == "--bg" && i + 1 < args.Length) bg = PluginAuthoringTools.ParseBackground(args[++i]);
            else if (args[i] == "--columns" && i + 1 < args.Length) columns = ParseIntArg("--columns", args[++i]);
            else if (args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unknown or incomplete option '{args[i]}'.");
            else dirs.Add(args[i]);
        }
        if (dirs.Count == 0)
        {
            stderr.WriteLine("Usage: freetrain-plugins check <plugin-set-dir> [<plugin-set-dir>...] [--core-dir <dir>] [--gallery <out-dir>]");
            return 2;
        }

        var result = PluginPackCompiler.CheckSets(dirs, coreDir);
        foreach (var w in result.Warnings)
            stdout.WriteLine(w);
        foreach (var e in result.Errors)
            stderr.WriteLine(e);

        if (!result.Ok)
        {
            stderr.WriteLine($"FAILED: {result.Errors.Length} error(s), {result.Warnings.Length} warning(s).");
            return 1;
        }

        stdout.WriteLine($"OK: {result.Sets.Length} set(s), {result.PluginCount} plugin(s), {result.ContributionCount} contribution(s), {result.Warnings.Length} warning(s).");

        if (galleryOut != null)
        {
            var gopt = new GalleryOptions(season, night, zoom, bg, columns);
            for (var i = 0; i < dirs.Count; i++)
            {
                var target = dirs.Count == 1 ? galleryOut : Path.Combine(galleryOut, result.Sets[i].Id);
                var exported = PluginAuthoringTools.ExportGallery(dirs[i], target, coreDir, gopt);
                stdout.WriteLine($"Gallery: {exported.SetId} v{exported.Version} -> {exported.IndexHtmlPath} ({exported.Sheets.Length} plugin sheet(s))");
            }
        }
        return 0;
    }

    private static int RunPrepare(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var setDirs = new List<string>();
        string? outputDir = null;
        string? coreDir = null;
        string? readOnlyCache = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--output" && i + 1 < args.Length) outputDir = args[++i];
            else if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];
            else if (args[i] == "--readonly-cache" && i + 1 < args.Length) readOnlyCache = args[++i];
            else if (args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unknown or incomplete option '{args[i]}'.");
            else setDirs.Add(args[i]);
        }
        if (setDirs.Count == 0 || outputDir == null)
        {
            stderr.WriteLine("Usage: freetrain-plugins prepare <plugin-set-dir> [<plugin-set-dir>...] --output <cache-dir> [--core-dir <dir>] [--readonly-cache <dir>]");
            return 2;
        }

        // Like server startup, optional sets prepare in the given order against the bundled pack and
        // every set prepared before them, so a set may depend on an earlier one.
        List<PreparedPackSummary>? references = null;
        foreach (var setDir in setDirs)
        {
            if (references == null && PluginXmlParser.ParsePluginSet(setDir).Id != PreparedContentCatalog.BundledPackId)
                references = [PluginPackCompiler.PrepareSet(PluginPackCompiler.LocateBundledPluginsDirectory(), outputDir, coreDir, readOnlyCache)];
            var summary = PluginPackCompiler.PrepareSet(setDir, outputDir, coreDir, readOnlyCache, references);
            foreach (var w in summary.Warnings)
                stdout.WriteLine(w);
            stdout.WriteLine($"Prepared {summary.Id} v{summary.Version} (key={summary.ContentKey}) -> {summary.CacheDirectory}");
            references?.Add(summary);
        }
        return 0;
    }

    private static int RunColorDiff(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? basePath = null;
        string? variantPath = null;
        string? outputPath = null;
        var mapsOnly = false;

        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--maps-only") mapsOnly = true;
            else if ((args[i] is "--output" or "-o") && i + 1 < args.Length) outputPath = args[++i];
            else if (args[i].StartsWith("-", StringComparison.Ordinal)) throw new ArgumentException($"Unknown or incomplete option '{args[i]}'.");
            else if (basePath == null) basePath = args[i];
            else if (variantPath == null) variantPath = args[i];
            else throw new ArgumentException($"Unexpected argument '{args[i]}'.");
        }

        if (basePath == null || variantPath == null)
        {
            stderr.WriteLine("Usage: freetrain-plugins color-diff <base-image> <variant-image> [--maps-only] [--output <file>]");
            return 2;
        }

        var diff = PluginAuthoringTools.DiffColorFiles(basePath, variantPath);
        foreach (var warning in diff.Warnings)
            stderr.WriteLine("warning: " + warning);
        foreach (var conflict in diff.Conflicts)
            stderr.WriteLine("error: " + conflict);

        var xml = diff.FormatXml(wrapInSpriteType: !mapsOnly);
        if (outputPath != null)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.WriteAllText(outputPath, xml, new UTF8Encoding(false));
        }
        else
        {
            stdout.Write(xml);
        }

        return diff.HasConflicts ? 1 : 0;
    }

    private static int RunPreview(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? inputPath = null;
        string? outputPath = null;
        var night = false;
        var season = "spring";
        var zoom = 1;
        var bg = PreviewBackground.Transparent;
        string? spriteTypeSpec = null;

        for (var i = 0; i < args.Length; i++)
        {
            if ((args[i] is "--output" or "-o") && i + 1 < args.Length) outputPath = args[++i];
            else if (args[i] == "--night") night = true;
            else if (args[i] == "--season" && i + 1 < args.Length) season = args[++i];
            else if (args[i] == "--zoom" && i + 1 < args.Length) zoom = ParseIntArg("--zoom", args[++i]);
            else if (args[i] == "--bg" && i + 1 < args.Length) bg = PluginAuthoringTools.ParseBackground(args[++i]);
            else if (args[i] == "--sprite-type" && i + 1 < args.Length) spriteTypeSpec = args[++i];
            else if (args[i].StartsWith("-", StringComparison.Ordinal)) throw new ArgumentException($"Unknown or incomplete option '{args[i]}'.");
            else if (inputPath == null) inputPath = args[i];
            else throw new ArgumentException($"Unexpected argument '{args[i]}'.");
        }

        if (inputPath == null || outputPath == null)
        {
            stderr.WriteLine("Usage: freetrain-plugins preview <image> --output <out.png> [--night] [--season spring|summer|autumn|winter] [--zoom 1..32] [--bg transparent|season] [--sprite-type <xml-or-@file>]");
            return 2;
        }

        SpriteEffect? effect = null;
        if (spriteTypeSpec != null)
        {
            var xml = spriteTypeSpec.StartsWith('@')
                ? File.ReadAllText(spriteTypeSpec[1..])
                : spriteTypeSpec;
            effect = PluginAuthoringTools.ParseSpriteTypeXml(xml);
        }

        var options = new PreviewOptions(night, season, zoom, bg, effect);
        var png = PluginAuthoringTools.RenderPreviewFile(inputPath, outputPath, options);
        stdout.WriteLine($"Preview written to {Path.GetFullPath(outputPath)} ({png.Length} bytes, {PluginAuthoringTools.NormalizeSeason(season)}/{(night ? "night" : "day")}, {zoom}x).");
        return 0;
    }

    private static int RunGallery(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? setDir = null;
        string? outputDir = null;
        string? coreDir = null;
        var season = "spring";
        var night = false;
        var zoom = 2;
        var bg = PreviewBackground.Season;
        var columns = 8;

        for (var i = 0; i < args.Length; i++)
        {
            if ((args[i] is "--output" or "-o") && i + 1 < args.Length) outputDir = args[++i];
            else if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];
            else if (args[i] == "--season" && i + 1 < args.Length) season = args[++i];
            else if (args[i] == "--night") night = true;
            else if (args[i] == "--zoom" && i + 1 < args.Length) zoom = ParseIntArg("--zoom", args[++i]);
            else if (args[i] == "--bg" && i + 1 < args.Length) bg = PluginAuthoringTools.ParseBackground(args[++i]);
            else if (args[i] == "--columns" && i + 1 < args.Length) columns = ParseIntArg("--columns", args[++i]);
            else if (args[i].StartsWith("-", StringComparison.Ordinal)) throw new ArgumentException($"Unknown or incomplete option '{args[i]}'.");
            else if (setDir == null) setDir = args[i];
            else throw new ArgumentException($"Unexpected argument '{args[i]}'.");
        }

        if (setDir == null || outputDir == null)
        {
            stderr.WriteLine("Usage: freetrain-plugins gallery <plugin-set-dir> --output <out-dir> [--core-dir <dir>] [--season spring|summer|autumn|winter] [--night] [--zoom 1..8] [--bg transparent|season] [--columns <n>]");
            return 2;
        }

        var result = PluginAuthoringTools.ExportGallery(
            setDir,
            outputDir,
            coreDir,
            new GalleryOptions(season, night, zoom, bg, columns));

        foreach (var w in result.Warnings)
            stdout.WriteLine(w);

        var totalFrames = result.Sheets.Sum(s => s.FrameCount);
        var totalInvalid = result.Sheets.Sum(s => s.InvalidCropCount);
        stdout.WriteLine(
            $"Gallery {result.SetId} v{result.Version}: {result.Sheets.Length} plugin(s), {totalFrames} frame(s), {totalInvalid} invalid crop(s) -> {result.IndexHtmlPath}");
        return 0;
    }

    private const string ReportUsage =
        "Usage: freetrain-plugins report <set-dir> [<set-dir>...] [--core-dir <dir>] [--kind development|population|all] " +
        "[--format markdown|csv|json|html] [--locale <lang>] [--output <file>]";

    private static int RunReport(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var dirs = new List<string>();
        string? coreDir = null;
        string? outputPath = null;
        string? locale = null;
        var kind = ContentReportKind.All;
        var format = ContentReportFormat.Markdown;

        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];
            else if ((args[i] is "--output" or "-o") && i + 1 < args.Length) outputPath = args[++i];
            else if (args[i] == "--locale" && i + 1 < args.Length) locale = args[++i];
            else if (args[i] == "--kind" && i + 1 < args.Length) kind = PluginContentReport.ParseKind(args[++i]);
            else if (args[i] == "--format" && i + 1 < args.Length) format = PluginContentReport.ParseFormat(args[++i]);
            else if (args[i].StartsWith("-", StringComparison.Ordinal)) throw new ArgumentException($"Unknown or incomplete option '{args[i]}'.");
            else dirs.Add(args[i]);
        }
        if (dirs.Count == 0)
        {
            stderr.WriteLine(ReportUsage);
            return 2;
        }

        var (report, warnings) = PluginContentReport.BuildFromSets(dirs, coreDir, locale);
        // Warnings go to stderr so stdout stays a clean CSV/JSON/Markdown document.
        foreach (var w in warnings)
            stderr.WriteLine(w);

        var text = PluginContentReport.Render(report, kind, format);
        if (outputPath != null)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.WriteAllText(outputPath, text, new UTF8Encoding(false));
            stderr.WriteLine($"Report: {report.Entries.Length} definition(s) from {report.Packs.Length} pack(s) -> {Path.GetFullPath(outputPath)}");
        }
        else
        {
            stdout.Write(text);
        }
        return 0;
    }

    private static int ParseIntArg(string flag, string raw)
    {
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new ArgumentException($"Expected integer for {flag}, got '{raw}'.");
        return value;
    }

    private static int UnknownCommand(string cmd, TextWriter stdout, TextWriter stderr)
    {
        stderr.WriteLine($"Unknown command '{cmd}'.");
        PrintUsage(stdout);
        return 2;
    }

    private static void PrintUsage(TextWriter stdout)
    {
        stdout.WriteLine("freetrain-plugins — FreeTrain Online plugin set validator, pack builder, and art tools");
        stdout.WriteLine();
        stdout.WriteLine("Commands:");
        stdout.WriteLine("  check <set-dir>... [--core-dir <dir>] [--gallery <out-dir>]");
        stdout.WriteLine("      Validate plugin set(s) without starting a server (optionally emit contact sheets)");
        stdout.WriteLine("  prepare <set-dir> [<set-dir>...] --output <cache-dir> [--core-dir <dir>] [--readonly-cache <dir>]");
        stdout.WriteLine("      Build content-keyed prepared packs into cache, in order; later sets may depend on earlier ones");
        stdout.WriteLine("  color-diff <base-image> <variant-image> [--maps-only] [--output <file>]");
        stdout.WriteLine("      Diff two same-size sprite sheets and emit <spriteType name=\"colorMapped\"> XML");
        stdout.WriteLine("  preview <image> --output <out.png> [--night] [--season <name>] [--zoom 1..32] [--bg transparent|season] [--sprite-type <xml-or-@file>]");
        stdout.WriteLine("      Render a standalone PNG preview with ExAV night, transparency, and spriteType effects");
        stdout.WriteLine("  gallery <set-dir> --output <out-dir> [--core-dir <dir>] [--season <name>] [--night] [--zoom 1..8] [--bg transparent|season] [--columns <n>]");
        stdout.WriteLine("      Export per-plugin sprite contact sheets and an offline index.html for visual review");
        stdout.WriteLine("  report <set-dir>... [--core-dir <dir>] [--kind development|population|all] [--format markdown|csv|json|html] [--locale <lang>] [--output <file>]");
        stdout.WriteLine("      List city buildings in automatic development order (price per tile) and their population");
    }
}
