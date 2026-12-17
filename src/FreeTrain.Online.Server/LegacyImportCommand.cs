using System.Diagnostics;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

internal static class LegacyImportCommand
{
    public static LegacyContributionCatalog BundledCatalog()
    {
        using var stream = typeof(PreparedContentCatalog).Assembly.GetManifestResourceStream("BundledCatalog")!;
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(
            PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()));
    }

    public static int Run(string[] args)
    {
        // --timings prints each phase's wall time, the working set and the bytes allocated to stderr (P10-08 budgets).
        // The peak resident size needs an outside measurement (macOS reports no peak working set to .NET).
        var timings = args.Contains("--timings");
        args = args.Where(a => a != "--timings").ToArray();
        var reportAt = Array.IndexOf(args, "--report");
        if (args.Length < 4 || args[0] != "--import-legacy" || reportAt < 2 || reportAt + 1 >= args.Length ||
            args.Length != (Array.IndexOf(args, "--save") >= 0 ? 6 : 4))
        {
            Console.Error.WriteLine("usage: --import-legacy IN --report OUT.json [--save OUT] [--timings]");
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
            var catalog = BundledCatalog();
            var analysis = LegacyImportAnalysis.Run(File.ReadAllBytes(input), Path.GetFileName(input), catalog,
                LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled), progress: Progress);
            File.WriteAllBytes(args[reportAt + 1], analysis.Report.CanonicalBytes());
            if (Array.IndexOf(args, "--save") is var saveAt && saveAt >= 0)
            {
                if (!analysis.Plan.Valid) throw new InvalidDataException("invalidImportPlan");
                File.WriteAllBytes(args[saveAt + 1], LegacyPortWorldBuilder.Build(analysis.Plan, catalog,
                    RailwayProfiles.Bundled, analysis.Report.Source.Sha256, progress: Progress).Save);
            }
            Progress("done");
            if (timings) Console.Error.WriteLine($"working set\t{Environment.WorkingSet / (1024 * 1024)} MiB\nallocated\t{GC.GetTotalAllocatedBytes() / (1024 * 1024)} MiB");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or LegacySaveFormatException or LegacyConversionException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
