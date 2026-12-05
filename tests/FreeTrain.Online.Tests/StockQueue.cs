using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Tests;

// P8-14 (ECON-D037): every bundled mixed world opens its stock market on its first
// advanced minute, so its two six-hourly stock callbacks share the queue with the
// owner a test is about. Tests of other owners read the queue without them; the
// stock schedule itself is covered by StockEconomyTests and EconomySchedulerTests.
internal static class StockQueue
{
    public static bool IsStock(ScheduledAction a) =>
        a.HandlerId is EconomyHandlers.StockMajor or EconomyHandlers.StockMinor;
    public static ImmutableArray<ScheduledAction> WithoutStocks(this ImmutableArray<ScheduledAction> pending) =>
        [.. pending.Where(a => !IsStock(a))];
    public static ImmutableArray<ScheduledAction> Owned(this ClockState clock) => clock.Pending.WithoutStocks();
    // Every stream but the stock market's own (which its opening and updates draw).
    public static string OtherStreams(RandomStreamsState random) => System.Text.Json.JsonSerializer.Serialize(
        random.Streams.Where(s => !s.Id.StartsWith("stock-", StringComparison.Ordinal)).ToArray());
    // The published queue without the stock updates.
    public static FreeTrain.Online.Contracts.MixedActionRead[] WithoutStocks(this FreeTrain.Online.Contracts.MixedActionRead[] pending) =>
        [.. pending.Where(a => a.HandlerId is not (EconomyHandlers.StockMajor or EconomyHandlers.StockMinor))];
    // A delta whose minute opened the stock market, as it would be without the
    // opening: no economy section, no stock callbacks, the two stock registrations
    // removed from later orders, and one world revision less. Asserts the opening.
    public static System.Text.Json.Nodes.JsonNode WithoutOpening(System.Text.Json.Nodes.JsonNode delta)
    {
        static long L(System.Text.Json.Nodes.JsonNode? n) => long.Parse(n!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
        static string S(long v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var d = delta.DeepClone(); var mixed = d["mixed"]!.AsObject();
        var stocks = mixed["economy"]!["stocks"]!;
        if (stocks["companies"]!.AsArray().Count == 0 || mixed["economy"]!["stadiums"]!.AsArray().Count != 0) throw new InvalidOperationException("Not a stock opening.");
        mixed.Remove("economy");
        var queue = mixed["queue"]!; var pending = queue["pending"]!.AsArray();
        var opened = pending.Where(a => a!["handlerId"]!.GetValue<string>() is EconomyHandlers.StockMajor or EconomyHandlers.StockMinor).ToArray();
        if (opened.Length != 2) throw new InvalidOperationException("Not a stock opening.");
        var first = opened.Min(a => L(a!["order"]));
        foreach (var a in opened) pending.Remove(a);
        foreach (var a in pending)
            foreach (var key in new[] { "order", "registration" })
                if (L(a![key]) > first) a[key] = S(L(a[key]) - 2);
        queue["nextOrder"] = S(L(queue["nextOrder"]) - 2);
        d["revision"] = S(L(d["revision"]) - 1); mixed["geometryRevision"] = S(L(mixed["geometryRevision"]) - 1);
        return d;
    }
    // Opens the stock market on detached state exactly as the live minute does
    // (creation draws, then the major and minor registrations; one world revision).
    public static (MixedConstructionState Construction, ClockState Clock, RandomStreamsState Random) OpenStocks(
        MixedConstructionState s, ClockState c, RandomStreamsState r)
    {
        var random = RandomStreams.Restore(r); var w = s.World; var time = new GameTime(c.AbsoluteMinute);
        var stocks = StockEconomy.Open(w.Profile.StockMarket!, time, StockDraws.From(random));
        var (major, minor) = StockMarketSchedule.FirstDelays(time);
        var m = new ScheduledAction(c.NextOrder, c.NextOrder, c.AbsoluteMinute + major, EconomyHandlers.StockMajor, StockMarketState.UpdateInterval);
        var n = new ScheduledAction(c.NextOrder + 1, c.NextOrder + 1, c.AbsoluteMinute + minor, EconomyHandlers.StockMinor, StockMarketState.UpdateInterval);
        var economy = (w.Economy?.State ?? EconomyState.Empty) with { Stocks = stocks with { MajorCallback = m, MinorCallback = n } };
        var construction = s.ReplaceEconomy(w.Revision, new EconomyGraph(economy), [], time, EconomyOperations.StockOpen);
        return (construction, c with { NextOrder = c.NextOrder + 2, Pending = [.. c.Pending.Add(m).Add(n).OrderBy(a => a.DueMinute).ThenBy(a => a.Order)] },
            random.Capture());
    }
    // The world revision a stock market opening adds between two worlds.
    public static long Opened(MixedWorld before, MixedWorld after) =>
        before.Economy?.State.Stocks == null && after.Economy?.State.Stocks != null ? 1 : 0;
}
