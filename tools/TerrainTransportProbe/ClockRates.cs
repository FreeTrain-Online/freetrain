using System.Diagnostics;
using System.Text.Json;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;

// P9-04 empirical gate for the Fastest preset (P9-D004). Each world is loaded from a
// save and run in real time through the production SessionHost.PumpRealtime on a 50 ms
// PeriodicTimer, as SessionDriver does. Publication follows NetworkSession.Tick: one
// live snapshot per 200 ms slot for mixed worlds (100 ms otherwise), differenced from
// the previous one and serialized with the production OutboundWire. Nothing is written
// to the world; the probe records wall-clock pacing, never game results.
static class ClockRates
{
    static readonly double[] DefaultRates = [1, 2, 8];
    public static async Task Run(string output, double seconds, string[] saves, bool unbudgeted)
    {
        var results = new List<object>();
        foreach (var path in saves)
            foreach (var rate in DefaultRates)
            {
                results.Add(await Measure(path, rate, seconds, budget: true));
                if (unbudgeted && rate > 2) results.Add(await Measure(path, rate, seconds, budget: false));
            }
        var document = new
        {
            probe = "TerrainTransportProbe --clock-rates",
            pump = "50 ms PeriodicTimer, SessionHost.PumpRealtime",
            fastestBudgetMs = SessionHost.FastestPumpBudget.TotalMilliseconds,
            seconds,
            host = new { Environment.ProcessorCount, Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                Os = System.Runtime.InteropServices.RuntimeInformation.OSDescription },
            results,
        };
        var text = JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true });
        if (output != "-") File.WriteAllText(output, text + "\n");
        Console.WriteLine(text);
    }

    static double Percentile(List<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToArray();
        return Math.Round(sorted[Math.Min(sorted.Length - 1, (int)Math.Floor(p * sorted.Length))], 2);
    }

    static async Task<object> Measure(string path, double rate, double seconds, bool budget)
    {
        var bytes = File.ReadAllBytes(path);
        using var host = SessionComposition.CreateSavedHost(bytes);
        var owner = new ParticipantContext("operator-1");
        async Task Send(CommandPayload payload)
        {
            var pending = host.Enqueue(owner, new(Guid.NewGuid().ToString(), host.WorldEpoch, payload));
            host.Pump();
            if (await pending is RejectedMessage rejected) throw new InvalidOperationException($"{payload.GetType().Name}: {rejected.Code}");
        }
        await Send(new SetPlaybackRateCommand(rate));
        if (host.Snapshot().Paused) await Send(new RunCommand());
        // Warm the JIT and caches outside the measured window.
        var warm = DateTimeOffset.UtcNow;
        for (var i = 0; i < 20; i++) host.PumpRealtime(warm.AddMilliseconds(50 * i));
        GC.Collect(); GC.WaitForPendingFinalizers();

        var startMinute = host.Snapshot().Tick;
        var pumpMs = new List<double>(); var intervals = new List<double>(); var publishMs = new List<double>(); var deltaBytes = new List<double>();
        var interval = host.IsMixed ? 200 : 100;
        long lastSlot = -1; SnapshotMessage? previous = host.LiveSnapshot();
        (int Bytes, long Minute, Dictionary<string, int> Fields) largest = (0, 0, []);
        var wall = Stopwatch.StartNew(); double? lastStart = null; long allocated = GC.GetTotalAllocatedBytes();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (wall.Elapsed.TotalSeconds < seconds && await timer.WaitForNextTickAsync())
        {
            var start = wall.Elapsed.TotalMilliseconds;
            if (lastStart is { } last) intervals.Add(start - last);
            lastStart = start;
            var now = DateTimeOffset.UtcNow;
            var pump = Stopwatch.StartNew();
            host.PumpRealtime(now, budget ? null : () => TimeSpan.Zero);
            pumpMs.Add(pump.Elapsed.TotalMilliseconds);
            if (host.Snapshot().Paused) throw new InvalidOperationException($"{Path.GetFileName(path)} halted: {host.HaltReason}");
            var slot = now.UtcTicks / TimeSpan.TicksPerMillisecond / 100;
            var publication = slot - slot % (interval / 100);
            if (publication <= lastSlot) continue;
            lastSlot = publication;
            var publish = Stopwatch.StartNew();
            var next = host.LiveSnapshot();
            var delta = StateDifference.Between(previous!, next);
            var encoded = OutboundWire.Serialize(delta);
            var size = encoded.Length;
            publishMs.Add(publish.Elapsed.TotalMilliseconds); deltaBytes.Add(size);
            if (size > largest.Bytes) largest = (size, next.Tick, Fields(encoded));
            previous = next;
        }
        var elapsed = wall.Elapsed.TotalSeconds;
        var minutes = host.Snapshot().Tick - startMinute;
        var achieved = minutes / (elapsed * 20);
        return new
        {
            world = Path.GetFileName(path), saveBytes = bytes.Length,
            saveSha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), mixed = host.IsMixed, rate, budget, seconds = Math.Round(elapsed, 2), minutes,
            achievedRate = Math.Round(achieved, 3), achievedShare = Math.Round(achieved / rate, 3),
            pumpMs = new { p50 = Percentile(pumpMs, .5), p95 = Percentile(pumpMs, .95), max = Math.Round(pumpMs.DefaultIfEmpty().Max(), 2) },
            serviceIntervalMs = new { p50 = Percentile(intervals, .5), p95 = Percentile(intervals, .95), max = Math.Round(intervals.DefaultIfEmpty().Max(), 2) },
            publications = publishMs.Count,
            publishMs = new { p50 = Percentile(publishMs, .5), p95 = Percentile(publishMs, .95) },
            deltaBytes = new { p50 = Percentile(deltaBytes, .5), p95 = Percentile(deltaBytes, .95), max = deltaBytes.DefaultIfEmpty().Max(),
                perSecond = Math.Round(deltaBytes.Sum() / elapsed) },
            allocatedMBPerSecond = Math.Round((GC.GetTotalAllocatedBytes() - allocated) / elapsed / 1e6, 1),
            largestDelta = new { bytes = largest.Bytes, minute = largest.Minute, hour = largest.Minute / 60 % 24,
                fields = largest.Fields.OrderByDescending(f => f.Value).Take(4).ToDictionary() },
        };
    }

    // Serialized size of each field of the delta, two levels deep, to name what dominates.
    static Dictionary<string, int> Fields(ReadOnlyMemory<byte> encoded)
    {
        using var document = JsonDocument.Parse(encoded);
        var sizes = new Dictionary<string, int>();
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object)
                foreach (var inner in property.Value.EnumerateObject())
                    sizes[property.Name + "." + inner.Name] = inner.Value.GetRawText().Length;
            else sizes[property.Name] = property.Value.GetRawText().Length;
        }
        return sizes;
    }
}
