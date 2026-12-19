using FreeTrain.Online.Content.Loader;

namespace FreeTrain.Online.Plugins.Cli;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            PrintUsage();
            return 0;
        }

        try
        {
            return args[0] switch
            {
                "check" => RunCheck(args[1..]),
                "prepare" => RunPrepare(args[1..]),
                "parity-check" => RunParityCheck(args[1..]),
                _ => UnknownCommand(args[0])
            };
        }
        catch (PluginLoadException ex)
        {
            foreach (var issue in ex.Issues)
                Console.Error.WriteLine(issue);
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 1;
        }
    }

    private static int RunCheck(string[] args)
    {
        var dirs = new List<string>();
        string? coreDir = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];
            else dirs.Add(args[i]);
        }
        if (dirs.Count == 0)
        {
            Console.Error.WriteLine("Usage: freetrain-plugins check <plugin-set-dir> [<plugin-set-dir>...] [--core-dir <dir>]");
            return 2;
        }

        var result = PluginPackCompiler.CheckSets(dirs, coreDir);
        foreach (var w in result.Warnings)
            Console.WriteLine(w);
        foreach (var e in result.Errors)
            Console.Error.WriteLine(e);

        if (!result.Ok)
        {
            Console.Error.WriteLine($"FAILED: {result.Errors.Length} error(s), {result.Warnings.Length} warning(s).");
            return 1;
        }

        Console.WriteLine($"OK: {result.Sets.Length} set(s), {result.PluginCount} plugin(s), {result.ContributionCount} contribution(s), {result.Warnings.Length} warning(s).");
        return 0;
    }

    private static int RunPrepare(string[] args)
    {
        string? setDir = null;
        string? outputDir = null;
        string? coreDir = null;
        string? readOnlyCache = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--output" && i + 1 < args.Length) outputDir = args[++i];
            else if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];
            else if (args[i] == "--readonly-cache" && i + 1 < args.Length) readOnlyCache = args[++i];
            else if (setDir == null) setDir = args[i];
            else throw new ArgumentException($"Unexpected argument '{args[i]}'.");
        }
        if (setDir == null || outputDir == null)
        {
            Console.Error.WriteLine("Usage: freetrain-plugins prepare <plugin-set-dir> --output <cache-dir> [--core-dir <dir>] [--readonly-cache <dir>]");
            return 2;
        }

        var summary = PluginPackCompiler.PrepareSet(setDir, outputDir, coreDir, readOnlyCache);
        foreach (var w in summary.Warnings)
            Console.WriteLine(w);
        Console.WriteLine($"Prepared {summary.Id} v{summary.Version} (key={summary.ContentKey}) -> {summary.CacheDirectory}");
        return 0;
    }

    private static int RunParityCheck(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: freetrain-plugins parity-check <bundled-plugin-set-dir> <review.json> [--core-dir <dir>]");
            return 2;
        }
        string? coreDir = null;
        for (var i = 2; i < args.Length; i++)
            if (args[i] == "--core-dir" && i + 1 < args.Length) coreDir = args[++i];

        var res = ReviewParityChecker.CompareAgainstReview(args[0], args[1], coreDir);
        foreach (var d in res.Diffs)
            Console.Error.WriteLine($"DIFF: {d.PluginId} {d.ContributionId ?? ""} {d.Field}: expected={d.Expected} actual={d.Actual}");
        if (!res.Ok)
        {
            Console.Error.WriteLine($"PARITY DRIFT: {res.Diffs.Length} difference(s) across {res.PluginsChecked} plugins / {res.ContributionsChecked} contributions.");
            return 1;
        }
        Console.WriteLine($"PARITY OK: {res.PluginsChecked} plugins, {res.ContributionsChecked} contributions match review.json.");
        return 0;
    }

    private static int UnknownCommand(string cmd)
    {
        Console.Error.WriteLine($"Unknown command '{cmd}'.");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("freetrain-plugins — FreeTrain Online plugin set validator and pack builder");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  check <set-dir>... [--core-dir <dir>]               Validate plugin set(s) without starting a server");
        Console.WriteLine("  prepare <set-dir> --output <cache-dir>              Build content-keyed prepared pack into cache");
        Console.WriteLine("  parity-check <bundled-dir> <review.json>            Compare parsed bundled manifests against ExAV review.json");
    }
}
