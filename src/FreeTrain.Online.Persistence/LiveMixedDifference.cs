using System.Globalization;
using FreeTrain.Online.Contracts;

namespace FreeTrain.Online.Persistence;

internal static class LiveMixedDifference
{
    private static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Position(PositionRead value) => FormattableString.Invariant($"{value.X}/{value.Y}/{value.Z}");

    // Live publications share unchanged rows (SharedRows), so the reference test
    // settles almost every comparison.
    private static bool Equal<T>(T left, T right) => ReferenceEquals(left, right) || WireEquality.Equal(left, right);

    private static RowPatch<T>? Rows<T>(T[] before, T[] after, Func<T, string> key) where T : class
    {
        if (ReferenceEquals(before, after) || before.Length == 0 && after.Length == 0) return null;
        if (Aligned(before, after, key) is {} changed)
            return changed.Count == 0 ? null : new(changed.ToArray());
        var old = before.ToDictionary(key);
        var next = after.ToDictionary(key);
        var removed = old.Keys.Where(id => !next.ContainsKey(id)).ToArray();
        var upsert = after.Where(row => !old.TryGetValue(key(row), out var prior) || !Equal(prior, row)).ToArray();
        var targetOrder = after.Select(key);
        var defaultOrder = old.Keys.Where(next.ContainsKey).Concat(upsert.Select(key).Where(id => !old.ContainsKey(id)));
        var order = defaultOrder.SequenceEqual(targetOrder) ? null : targetOrder.ToArray();
        return removed.Length == 0 && upsert.Length == 0 && order == null ? null :
            new(upsert.Length == 0 ? null : upsert, removed.Length == 0 ? null : removed, order);
    }

    // The common publication keeps every row at its index: then nothing is
    // removed or reordered, and only the rows that differ are upserted, in order.
    // Null when the keys do not line up, for the general difference.
    private static List<T>? Aligned<T>(T[] before, T[] after, Func<T, string> key) where T : class
    {
        if (before.Length != after.Length) return null;
        var changed = new List<T>();
        for (var i = 0; i < after.Length; i++)
        {
            if (ReferenceEquals(before[i], after[i])) continue;
            if (key(before[i]) != key(after[i])) return null;
            if (!Equal(before[i], after[i])) changed.Add(after[i]);
        }
        return changed;
    }

    private static FieldPatch<T>? Field<T>(T? before, T? after) where T : class =>
        Equal(before, after) ? null : new(after);

    private static SectionPatch<T, TChanges>? Section<T, TChanges>(T? before, T? after,
        Func<T, T, TChanges?> diff) where T : class where TChanges : class
    {
        if (ReferenceEquals(before, after)) return null;
        if (before == null || after == null) return new(new(after), null);
        return diff(before, after) is {} changes ? new(null, changes) : null;
    }

    public static LiveMixedPatch Between(LiveMixedRead before, LiveMixedRead after) =>
        new(after.GeometryRevision, after.NextEntityId, after.JournalCursor, after.BankruptcyIncrement,
            Rows(before.Voxels, after.Voxels, row => $"{Id(row.OwnerId)}/{Position(row.Position)}"),
            Rows(before.Slopes, after.Slopes, row => Id(row.EntityId)),
            Field(before.SpeedLimits, after.SpeedLimits),
            Section(before.Fleet, after.Fleet, Fleet),
            Section(before.Queue, after.Queue, Queue),
            Section(before.StationGraph, after.StationGraph, Stations),
            Section(before.City, after.City, City),
            Section(before.Economy, after.Economy, Economy),
            Equal(before.Rescues, after.Rescues) ? null : after.Rescues);

    private static LiveFleetChanges? Fleet(FleetRead before, FleetRead after)
    {
        var changes = new LiveFleetChanges(after.RootGroupId,
            Rows(before.Trains, after.Trains, row => Id(row.Id)),
            Rows(before.Groups, after.Groups, row => Id(row.Id)),
            Rows(before.Controllers, after.Controllers, row => Id(row.Id)),
            Field(before.ColorTest, after.ColorTest));
        return changes is { Trains: null, Groups: null, Controllers: null, ColorTest: null }
            && before.RootGroupId == after.RootGroupId ? null : changes;
    }

    private static LiveQueueChanges? Queue(MixedQueueRead before, MixedQueueRead after)
    {
        var pending = Rows(before.Pending, after.Pending, row => row.HandlerId);
        return pending == null && before.NextOrder == after.NextOrder ? null : new(after.NextOrder, pending);
    }

    private static LiveStationChanges? Stations(StationGraphRead before, StationGraphRead after)
    {
        var changes = new LiveStationChanges(after.NextStationName, after.NextPlatformName,
            Rows(before.Buildings, after.Buildings, row => Id(row.Id)),
            Rows(before.Platforms, after.Platforms, row => Id(row.Id)),
            Rows(before.Passages, after.Passages, row => Id(row.TrafficOwnerId)),
            Rows(before.Listeners, after.Listeners, row => Id(row.ProviderId)),
            Rows(before.ListenerMemberships, after.ListenerMemberships, row => Id(row.StationId)));
        return changes is { Buildings: null, Platforms: null, Passages: null, Listeners: null, ListenerMemberships: null }
            && before.NextStationName == after.NextStationName && before.NextPlatformName == after.NextPlatformName ? null : changes;
    }

    private static LiveEconomyChanges? Economy(EconomyRead before, EconomyRead after)
    {
        var changes = new LiveEconomyChanges(
            Equal(before.Subsidiaries, after.Subsidiaries) ? null : after.Subsidiaries,
            Equal(before.Bank, after.Bank) ? null : after.Bank,
            Field(before.Stocks, after.Stocks),
            Rows(before.Stadiums, after.Stadiums, row => Id(row.OwnerId)));
        return changes is { Subsidiaries: null, Bank: null, Stocks: null, Stadiums: null } ? null : changes;
    }

    private static LiveCityChanges? City(LiveCityRead before, LiveCityRead after)
    {
        var changes = new LiveCityChanges(
            Rows(before.Properties, after.Properties, row => Id(row.Id)),
            Rows(before.Structures, after.Structures, row => Id(row.Id)),
            Rows(before.Ground, after.Ground, row => Id(row.Id)),
            Rows(before.Producers, after.Producers, row => Id(row.OwnerId)),
            Rows(before.Fences, after.Fences, row => FormattableString.Invariant($"{Position(row.Location)}/{row.Side}")),
            before.Settings == after.Settings ? null : after.Settings,
            Rows(before.Plans, after.Plans, row => Id(row.StationId)),
            Rows(before.LandCache, after.LandCache, row => FormattableString.Invariant($"{Position(row.Corner)}/{row.SizeX}/{row.SizeY}")),
            Rows(before.FenceHosts, after.FenceHosts, row => Id(row.Id)),
            Field(before.HeatCallback, after.HeatCallback),
            Field(before.DevelopmentCallback, after.DevelopmentCallback));
        return changes is { Properties: null, Structures: null, Ground: null, Producers: null, Fences: null,
            Settings: null, Plans: null, LandCache: null, FenceHosts: null, HeatCallback: null, DevelopmentCallback: null }
            ? null : changes;
    }
}
