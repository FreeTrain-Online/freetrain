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

    private static RowPatch<T>? Rows<T>(T[] before, T[] after, Func<T, string> key, Func<T, T, bool>? same = null) where T : class
    {
        same ??= Equal;
        if (ReferenceEquals(before, after) || before.Length == 0 && after.Length == 0) return null;
        if (Aligned(before, after, key, same) is {} changed)
            return changed.Count == 0 ? null : new(changed.ToArray());
        var old = before.ToDictionary(key);
        var next = after.ToDictionary(key);
        var removed = old.Keys.Where(id => !next.ContainsKey(id)).ToArray();
        var upsert = after.Where(row => !old.TryGetValue(key(row), out var prior) || !same(prior, row)).ToArray();
        var targetOrder = after.Select(key);
        var defaultOrder = old.Keys.Where(next.ContainsKey).Concat(upsert.Select(key).Where(id => !old.ContainsKey(id)));
        var order = defaultOrder.SequenceEqual(targetOrder) ? null : targetOrder.ToArray();
        return removed.Length == 0 && upsert.Length == 0 && order == null ? null :
            new(upsert.Length == 0 ? null : upsert, removed.Length == 0 ? null : removed, order);
    }

    // The common publication keeps every row at its index: then nothing is
    // removed or reordered, and only the rows that differ are upserted, in order.
    // Null when the keys do not line up, for the general difference.
    private static List<T>? Aligned<T>(T[] before, T[] after, Func<T, string> key, Func<T, T, bool> same) where T : class
    {
        if (before.Length != after.Length) return null;
        var changed = new List<T>();
        for (var i = 0; i < after.Length; i++)
        {
            if (ReferenceEquals(before[i], after[i])) continue;
            if (key(before[i]) != key(after[i])) return null;
            if (!same(before[i], after[i])) changed.Add(after[i]);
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
            Rows(before.Voxels, after.Voxels, row => $"{Id(row.OwnerId)}/{Position(row.Position)}",
                before.Fleet != null && after.Fleet != null ? EqualButCar : null),
            Rows(before.Slopes, after.Slopes, row => Id(row.EntityId)),
            Field(before.SpeedLimits, after.SpeedLimits),
            Section(before.Fleet, after.Fleet, Fleet),
            Section(before.Queue, after.Queue, Queue),
            Section(before.StationGraph, after.StationGraph, Stations),
            Section(before.City, after.City, City),
            Section(before.Economy, after.Economy, Economy),
            Equal(before.Rescues, after.Rescues) ? null : after.Rescues,
            Field(before.DefaultBell, after.DefaultBell), after.HardBankruptcy, Field(before.Weather, after.Weather),
            Field(before.Waiting, after.Waiting), Field(before.SignalLinks, after.SignalLinks),
            Rows(before.RouteReservations ?? [], after.RouteReservations ?? [], row => Id(row.TrainId)));

    // Every car on a voxel belongs to the attached fleet, whose own changes place it.
    private static bool EqualButCar(RailwayVoxelRead left, RailwayVoxelRead right) => Equal(left, right) ||
        left.Traffic is {} a && right.Traffic is {} b && a.Car != b.Car && Equal(left with { Traffic = a with { Car = b.Car } }, right);

    private static LiveFleetChanges? Fleet(FleetRead before, FleetRead after)
    {
        var (trains, moves) = Trains(before.Trains, after.Trains);
        var changes = new LiveFleetChanges(after.RootGroupId, trains,
            Rows(before.Groups, after.Groups, row => Id(row.Id)),
            Rows(before.Controllers, after.Controllers, row => Id(row.Id)),
            Field(before.ColorTest, after.ColorTest), moves);
        return changes is { Trains: null, Groups: null, Controllers: null, ColorTest: null, Moves: null }
            && before.RootGroupId == after.RootGroupId ? null : changes;
    }

    // Running trains change on every publication: name what a move changes, not the whole row.
    private static (RowPatch<FleetTrainRead>? Trains, LiveTrainMoveRead[]? Moves) Trains(FleetTrainRead[] before, FleetTrainRead[] after)
    {
        var rows = Rows(before, after, row => Id(row.Id));
        if (rows?.Upsert is not {} upsert) return (rows, null);
        var old = before.ToDictionary(t => t.Id);
        var moves = new List<LiveTrainMoveRead>(); var full = new List<FleetTrainRead>();
        foreach (var train in upsert)
            if (old.TryGetValue(train.Id, out var prior) && Move(prior, train) is {} move) moves.Add(move);
            else full.Add(train);
        if (moves.Count == 0) return (rows, null);
        rows = rows with { Upsert = full.Count == 0 ? null : full.ToArray() };
        return (rows is { Upsert: null, Remove: null, Order: null } ? null : rows, moves.ToArray());
    }

    private static LiveTrainMoveRead? Move(FleetTrainRead before, FleetTrainRead after)
    {
        if (after.Revision <= before.Revision || before.Name != after.Name || before.Definition != after.Definition || before.GroupId != after.GroupId ||
            before.ControllerId != after.ControllerId || before.IsReversed != after.IsReversed ||
            before.PurchaseMinute != after.PurchaseMinute || before.Cars.Length != after.Cars.Length) return null;
        int[][]? cars = null;
        for (var i = 0; i < after.Cars.Length; i++)
        {
            var (a, b) = (before.Cars[i], after.Cars[i]);
            if (Equal(a, b)) continue;
            if (a.Id != b.Id || a.OriginalIndex != b.OriginalIndex || a.Definition != b.Definition) return null;
            var advance = b.Revision - a.Revision;
            if (advance is < 1 or > int.MaxValue || b.State is not { Location: {} p, Heading: {} heading }) return null;
            if (cars == null) { cars = new int[after.Cars.Length][]; Array.Fill(cars, [0]); }
            cars[i] = b.State.Countdown is {} countdown ? [(int)advance, p.X, p.Y, p.Z, heading, countdown] : [(int)advance, p.X, p.Y, p.Z, heading];
        }
        return new(after.Id, after.Revision, Changed(before.State, after.State), Value(before.Passengers, after.Passengers),
            Field(before.BoardingOrigin, after.BoardingOrigin), Value(before.Forwarding, after.Forwarding),
            Value(before.MoveCount, after.MoveCount), Value(before.StopCallCount, after.StopCallCount), cars);
    }

    private static T? Value<T>(T before, T after) where T : struct => WireEquality.Equal(before, after) ? null : after;
    private static T? Changed<T>(T? before, T after) where T : class => Equal(before, after) ? null : after;

    private static LiveQueueChanges? Queue(MixedQueueRead before, MixedQueueRead after)
    {
        var pending = Rows(before.Pending, after.Pending, row => row.HandlerId);
        // Rescheduling one action moves its row, which would list every pending id. The
        // clock's order is a rule of the queue, so the decoder sorts instead.
        if (pending?.Order != null) pending = pending with { Order = null };
        if (pending is { Upsert: null, Remove: null }) pending = null;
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
            Section(before.Stocks, after.Stocks, Stocks),
            Rows(before.Stadiums, after.Stadiums, row => Id(row.OwnerId)));
        return changes is { Subsidiaries: null, Bank: null, Stocks: null, Stadiums: null } ? null : changes;
    }

    // A stock update moves the price of nearly every company; its candle history,
    // the bulk of a row, changes once a day.
    private static LiveStockChanges? Stocks(StockMarketRead before, StockMarketRead after)
    {
        RowPatch<LiveStockCompanyRead>? companies = null;
        if (Rows(before.Companies, after.Companies, row => row.Id) is {} rows)
        {
            var old = before.Companies.ToDictionary(c => c.Id);
            companies = new(rows.Upsert?.Select(c => Company(old.GetValueOrDefault(c.Id), c)).ToArray(), rows.Remove, rows.Order);
        }
        var changes = new LiveStockChanges(Changed(before.BusinessTrend, after.BusinessTrend), Changed(before.NextEventDays, after.NextEventDays),
            Rows(before.Businesses, after.Businesses, row => row.Id), companies,
            Changed(before.MajorCallback, after.MajorCallback), Changed(before.MinorCallback, after.MinorCallback), Changed(before.News, after.News));
        return changes is { BusinessTrend: null, NextEventDays: null, Businesses: null, Companies: null, MajorCallback: null, MinorCallback: null, News: null }
            ? null : changes;
    }

    private static LiveStockCompanyRead Company(StockCompanyRead? a, StockCompanyRead b) => a == null
        ? new(b.Id, b.Capital, b.Sales, b.Brand, b.Marketing, b.Quality, b.Rationality, b.Development, b.Trend, b.Total, b.InMarket, b.Owned,
            b.MoneySpent, b.Dividend, b.Price, b.ProperPrice, b.Today, b.Daily, b.Monthly)
        : new(b.Id, Value(a.Capital, b.Capital), Value(a.Sales, b.Sales), Value(a.Brand, b.Brand), Value(a.Marketing, b.Marketing),
            Value(a.Quality, b.Quality), Value(a.Rationality, b.Rationality), Value(a.Development, b.Development), Changed(a.Trend, b.Trend),
            Value(a.Total, b.Total), Value(a.InMarket, b.InMarket), Value(a.Owned, b.Owned), Value(a.MoneySpent, b.MoneySpent),
            Value(a.Dividend, b.Dividend), Value(a.Price, b.Price), Value(a.ProperPrice, b.ProperPrice), Changed(a.Today, b.Today),
            Changed(a.Daily, b.Daily), Changed(a.Monthly, b.Monthly));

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
