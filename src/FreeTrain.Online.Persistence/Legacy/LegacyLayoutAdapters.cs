namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>P10-03 explicit layout adapters: every member edit that lifts an ExAV 0.4 or 0.6
/// layout to the stable 2.1.1.12 layout, per type.
/// <para>How stable ExAV loads an older save decides each rule. Its BinaryFormatter tolerates
/// the difference: a member the save lacks keeps its CLR default (no field initializer or
/// constructor runs), and a member stable no longer declares is ignored. Stable declares only
/// the two <c>passagewayRailType</c> fields <c>[OptionalField]</c>, but guards the others
/// against null (<c>Station.speciallisteners</c>, <c>Train.boughtThisTrain</c>) and repairs the
/// accounting state with two <c>[OnDeserialized]</c> methods (IMPORT-F10). The adapters
/// reproduce that load. tools/legacy-import/review-legacy-profiles.py holds the same rules, proves they
/// cover every measured difference, and writes them to the profile table, which a test
/// compares with this list.</para></summary>
internal static class LegacyLayoutAdapters
{
    public enum Rule { Default, Repair, Drop, Widen }

    public static readonly IReadOnlyDictionary<string, (string Member, Rule Rule)[]> Rules = new Dictionary<string, (string, Rule)[]>(StringComparer.Ordinal)
    {
        // Stock-market timer handles (0.4, 0.6 lack them). Null handles; the registrations
        // themselves are in the saved clock queue, which P10-04 maps.
        ["freetrain.finance.stock.Economy"] = [("repeatHandlerMajorUpdateEvent", Rule.Default), ("repeatHandlerMinorUpdateEvent", Rule.Default)],
        // 0.4: an instance event field; stable makes it static, so it is not serialized.
        ["freetrain.world.World+StationCollection"] = [("OnStationConstruction", Rule.Drop)],
        // 0.4: TransactionHistory.OnDeserializedMethod creates the five summary views.
        ["freetrain.world.accounting.TransactionHistory"] =
            [("yesterday", Rule.Repair), ("lastmonth", Rule.Repair), ("lastyear", Rule.Repair), ("dayAgo", Rule.Repair), ("monthAgo", Rule.Repair)],
        // 0.4: Recorder.OnDeserializedMethod allocates the two history arrays; the three totals stay 0.
        ["freetrain.world.accounting.TransactionHistory+Recorder"] =
            [("_yesterdayTotal", Rule.Default), ("_lastmonthTotal", Rule.Default), ("_lastyearTotal", Rule.Default),
             ("_dayAgoTotal", Rule.Repair), ("_monthAgoTotal", Rule.Repair)],
        // 0.4: departure-bell repeat handle of a platform; null until the bell is rescheduled.
        ["freetrain.world.rail.FatPlatform"] = [("Platform+repeatHandler", Rule.Default)],
        ["freetrain.world.rail.ThinPlatform"] = [("Platform+repeatHandler", Rule.Default)],
        // 0.4: [OptionalField(VersionAdded=5)]; the default 0 is pwrtConcrete, which is also the initializer.
        ["freetrain.world.rail.ThinPlatform+PassagewayPlatform"] = [("passagewayRailType", Rule.Default)],
        ["freetrain.world.rail.ThinPlatform+StairPlatform"] = [("passagewayRailType", Rule.Default)],
        // 0.4: four station timer handles and the special-listener set (stable checks it for null);
        // the old instance event OnStationChanged is ignored.
        ["freetrain.world.rail.Station"] =
            [("repeatHandler1", Rule.Default), ("repeatHandler24", Rule.Default), ("repeatHandler1just", Rule.Default),
             ("repeatHandler24just", Rule.Default), ("speciallisteners", Rule.Default), ("OnStationChanged", Rule.Drop)],
        // 0.4, 0.6: purchase time unknown, as for ExAV's own starter trains (null).
        ["freetrain.world.rail.Train"] = [("boughtThisTrain", Rule.Default)],
        // 0.4: not a rename. lastweekperday is a log-scaled daily figure (Station.cs 502–513); ExAV
        // ignores lastweek and starts lastweekperday at 0 until the next weekly update.
        ["freetrain.world.rail.TransportLog"] = [("lastweek", Rule.Drop), ("lastweekperday", Rule.Default)],
        // 0.4: the readonly reach sizes stay 0, so ExAV's population formula caps such a listener
        // at 10 (StationListenerImpl.cs 62). Recorded as a defaulted member for P10-04.
        ["freetrain.world.structs.StationListenerImpl"] = [("XYSize", Rule.Default), ("ZSize", Rule.Default)],
        // 0.4, 0.6: Int32 → Int64; reflection widens the value on load.
        ["freetrain.world.terrain.MountainVoxel"] = [("treePrice", Rule.Widen)],
        // P10-07a (FIXTURE-F03): the 0.4 city's Int32 finalPrice; the stable source declares long.
        ["freetrain.world.development.SearchPlan"] = [("finalPrice", Rule.Widen)],
    };

    /// <summary>FreeTrain and FreeTrain Ex 1.0.*: the 0.4 rules, except that Station never had the old event and
    /// Train has no <c>_forwarding</c> (ExAV added non-stop orders in 2008; false is "not forwarding").
    /// The .NET 1.1 Comparer has no members.</summary>
    public static readonly IReadOnlyDictionary<string, (string Member, Rule Rule)[]> FreeTrainRules = new Dictionary<string, (string, Rule)[]>(Rules, StringComparer.Ordinal)
    {
        ["System.Collections.Comparer"] = [("CompareInfo", Rule.Default)],
        ["freetrain.world.rail.Station"] =
            [("repeatHandler1", Rule.Default), ("repeatHandler24", Rule.Default), ("repeatHandler1just", Rule.Default),
             ("repeatHandler24just", Rule.Default), ("speciallisteners", Rule.Default)],
        ["freetrain.world.rail.Train"] = [("boughtThisTrain", Rule.Default), ("_forwarding", Rule.Default)],
        // Int32 → Int64, as finalPrice: ExAV widened the land values.
        ["freetrain.world.development.ULV"] = [("landValue", Rule.Widen), ("entityValue", Rule.Widen)],
        // FreeTrain 1.0 soccer stadium: derived from PopulatedStructure (ordinary stationListener, no
        // capacity, no PopulationImpl, no annual counters, no repeatHandler, no returning audience, no opponent popularity).
        ["freetrain.world.soccerstadium.Game"] = [("_returingAudience", Rule.Default)],
        ["freetrain.world.soccerstadium.OpponentTeam"] = [("popularity", Rule.Default)],
        ["freetrain.world.soccerstadium.StadiumStructure"] =
            [("_maches", Rule.Default), ("_wins", Rule.Default), ("_draws", Rule.Default),
             ("specialstationListener", Rule.Repair), ("_population", Rule.Default), ("capacity", Rule.Default),
             ("repeatHandler", Rule.Default), ("PopulatedStructure+stationListener", Rule.Drop)],
    };

    /// <summary>The summary view each repaired TransactionHistory member holds.</summary>
    public static readonly IReadOnlyDictionary<string, string> HistorySummaries = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["yesterday"] = "freetrain.world.accounting.TransactionHistory+YesterdayTransactionSummary",
        ["lastmonth"] = "freetrain.world.accounting.TransactionHistory+LastMonthTransactionSummary",
        ["lastyear"] = "freetrain.world.accounting.TransactionHistory+LastYearTransactionSummary",
        ["dayAgo"] = "freetrain.world.accounting.TransactionHistory+DayAgoTransactionSummary",
        ["monthAgo"] = "freetrain.world.accounting.TransactionHistory+MonthAgoTransactionSummary",
    };

    /// <summary>Recorder history array lengths (TransactionHistory.cs: new long[32], new long[13]).</summary>
    public static readonly IReadOnlyDictionary<string, int> RecorderArrays = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["_dayAgoTotal"] = 32,
        ["_monthAgoTotal"] = 13,
    };

    /// <summary>The rules must equal the difference between the two layouts exactly.</summary>
    public static void Verify(IReadOnlyDictionary<string, (string Member, Rule Rule)[]> table, string type, LegacyLayoutVariant from, LegacyLayoutVariant to)
    {
        if (!table.TryGetValue(type, out var rules)) throw new InvalidOperationException($"No adapter for {from} → {to}");
        var a = Slots(from.Members);
        var b = Slots(to.Members);
        var expected = new List<(string, string)>();
        foreach (var (slot, i) in a)
        {
            if (!b.TryGetValue(slot, out var j)) expected.Add((slot.Name, "drop"));
            else if (!from.Members[i].SameShape(to.Members[j]))
            {
                if (from.Members[i].Primitive != LegacyPrimitiveType.Int32 || to.Members[j].Primitive != LegacyPrimitiveType.Int64)
                    throw new InvalidOperationException($"{type}.{slot.Name}: unreviewed member change");
                expected.Add((slot.Name, "widen"));
            }
        }
        foreach (var (slot, _) in b)
            if (!a.ContainsKey(slot)) expected.Add((slot.Name, "added"));
        var actual = rules.Select(r => (r.Member, r.Rule is Rule.Default or Rule.Repair ? "added" : RuleName(r.Rule)));
        if (!expected.Order().SequenceEqual(actual.Order()))
            throw new InvalidOperationException($"Adapter rules for {type} do not match {from} → {to}");
    }

    /// <summary>Member slots by name and occurrence: Station has two "type" members.</summary>
    public static Dictionary<(string Name, int Occurrence), int> Slots(IReadOnlyList<LegacyLayoutMember> members)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var slots = new Dictionary<(string, int), int>();
        for (var i = 0; i < members.Count; i++)
        {
            var n = seen[members[i].Name] = seen.GetValueOrDefault(members[i].Name) + 1;
            slots[(members[i].Name, n)] = i;
        }
        return slots;
    }

    public static string RuleName(Rule rule) => rule switch
    {
        Rule.Default => "default", Rule.Repair => "repair", Rule.Drop => "drop", _ => "widen",
    };
}
