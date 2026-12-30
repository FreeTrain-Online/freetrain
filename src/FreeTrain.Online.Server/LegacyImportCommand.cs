using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

internal static class LegacyImportCommand
{
    public static LegacyContributionCatalog BundledCatalog() => ImportCatalog(OptionalPluginRegistry.Empty);

    /// <summary>
    /// What a converted world can bind (L1, following W1): the bundled catalog and every enabled pack's
    /// prepared records, GenericStructure children included. Read from the typed rules, never a pack's
    /// whole catalog.
    /// </summary>
    public static LegacyContributionCatalog ImportCatalog(OptionalPluginRegistry registry)
    {
        using var bundled = JsonDocument.Parse(File.ReadAllBytes(PreparedContentCatalog.BundledPack.CatalogPath));
        var entries = LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId, bundled.RootElement).ToList();
        foreach (var pack in registry.Rules)
            entries.AddRange(pack.Definitions.Select(d => new LegacyCatalogEntry(d.Id, d.Type, pack.PackId,
                d.Type == LegacyGeneratedRecipe.GenericStructureType ? LegacyGeneratedRecipe.FromRow(d.Declaration) : null)));
        return LegacyContributionCatalog.Create(entries);
    }

    public static int Run(string[] args)
    {
        // --timings prints each phase's wall time, the working set and the bytes allocated to stderr (P10-08 budgets).
        // The peak resident size needs an outside measurement (macOS reports no peak working set to .NET).
        var timings = args.Contains("--timings");
        var substitute = new LegacySubstitutionOptions(args.Contains("--substitute-trains"), args.Contains("--substitute-objects"));
        args = args.Where(a => a is not ("--timings" or "--substitute-trains" or "--substitute-objects")).ToArray();
        var maximumBytes = new LegacyImportOptions().MaximumBytes;
        if (Array.IndexOf(args, "--max-bytes") is var maxAt && maxAt >= 0)
        {
            if (maxAt + 1 >= args.Length || !long.TryParse(args[maxAt + 1], NumberStyles.None, CultureInfo.InvariantCulture, out maximumBytes) || maximumBytes == 0)
            { Console.Error.WriteLine("--max-bytes needs a positive byte count"); return 2; }
            args = [.. args[..maxAt], .. args[(maxAt + 2)..]];
        }
        // The enabled packs a converted world binds, as the server would load them (--plugin-dir, --plugin-cache).
        string[] pluginDirectories;
        string? pluginCache;
        try { (pluginDirectories, _, pluginCache, args) = PluginStartup.ParseArgumentsWithOptions(args); }
        catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 2; }
        var reportAt = Array.IndexOf(args, "--report");
        if (args.Length < 4 || args[0] != "--import-legacy" || reportAt < 2 || reportAt + 1 >= args.Length ||
            args.Length != (Array.IndexOf(args, "--save") >= 0 ? 6 : 4))
        {
            Console.Error.WriteLine("usage: --import-legacy IN --report OUT.json [--save OUT] [--substitute-trains] [--substitute-objects] [--max-bytes N] [--timings] [--plugin-dir DIR]... [--plugin-cache DIR]");
            return 2;
        }
        var clock = Stopwatch.StartNew();
        string? phase = null;
        void Progress(string next)
        {
            if (timings && phase != null) Console.Error.WriteLine($"{phase}\t{clock.Elapsed.TotalMilliseconds:F0} ms");
            phase = next; clock.Restart();
        }
        try
        {
            var input = args[1];
            Progress("catalog");
            var registry = PluginStartup.Load(pluginDirectories, cacheDirectory: pluginCache).GetAwaiter().GetResult();
            var catalog = ImportCatalog(registry);
            var profile = registry.Profile;
            using var stream = File.OpenRead(input);
            var analysis = LegacyImportAnalysis.Run(stream, Path.GetFileName(input), catalog,
                LegacyPortDefinitions.FromProfile(profile), limits: LegacyReadLimits.ForFileBytes(maximumBytes), progress: Progress,
                substitutes: substitute.Any ? new LegacySubstitutes(substitute, catalog, profile) : null);
            File.WriteAllBytes(args[reportAt + 1], analysis.Report.CanonicalBytes());
            if (Array.IndexOf(args, "--save") is var saveAt && saveAt >= 0)
            {
                if (!analysis.Plan.Valid) throw new InvalidDataException("invalidImportPlan");
                File.WriteAllBytes(args[saveAt + 1], LegacyPortWorldBuilder.Build(analysis.Plan, catalog,
                    profile, analysis.Report.Source.Sha256, progress: Progress).Save);
            }
            Progress("done");
            if (timings) Console.Error.WriteLine($"working set\t{Environment.WorkingSet / (1024 * 1024)} MiB\nallocated\t{GC.GetTotalAllocatedBytes() / (1024 * 1024)} MiB");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or LegacySaveFormatException or LegacyConversionException or InvalidDataException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
