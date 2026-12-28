using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-07: the import report (OWNER-IMPORT-D3). Built from the P10-04 model, the P10-05 resolution and the
// P10-06 plan, it lists every plugin the import could not take, grouped by plugin as the D2 identity index
// names it (title, author, origin suite, or "unknown plugin" with the ID):
//   - per entry: outcome (omitted, incompatible, substituted), family, the IDs with their instance counts,
//     a few sample locations and, for an omitted ID an installed but disabled optional set provides, that set;
//   - the objects removed with them, the other removals (detached, unknown plugin code), the adjustments;
//   - the non-content state dropped (BGM, view options), the defaults given, the continuation limits
//     (SAVE-004), unreviewed clock handlers and validator findings;
//   - the source: file name, size, SHA-256, profile, encoding, trailing bytes.
// It is not persisted (D3): the text goes to a read-only dialog (P10-09). The JSON form (CanonicalBytes)
// exists only for the CLI and tests. See doc/parity/parity-legacy-import-report.md.

/// <summary>What happened to an ID's instances.</summary>
public enum LegacyReportOutcome
{
    /// <summary>No installed plugin provides the ID (D1): its objects are removed.</summary>
    Omitted,
    /// <summary>Installed, but the port cannot take its definition in this role (P10-06 revalidation): removed.</summary>
    Incompatible,
    /// <summary>A departure bell replaced by the bundled default bell (D1).</summary>
    Substituted,
}

/// <summary>The file an import read. <see cref="FormatterFromContent"/>: ExAV would read the file with the
/// other formatter (IMPORT-F03); the port reads its content.</summary>
public sealed record LegacyReportSource(string? FileName, long Bytes, string Sha256, long TrailingBytes, bool FormatterFromContent)
{
    public static LegacyReportSource From(byte[] data, string? fileName, LegacyWorld world)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(world);
        return new(fileName is null ? null : Path.GetFileName(fileName), data.LongLength, Convert.ToHexStringLower(SHA256.HashData(data)),
            world.Source.TrailingBytes, world.Adaptations.Any(a => a.Kind == LegacyAdaptationKind.FormatterFromContent));
    }
}

/// <summary>One ID of an entry. <see cref="DisabledPackId"/>: an installed optional set that provides the
/// omitted ID but is not enabled for this world.</summary>
public sealed record LegacyReportId(string Id, int Instances, string? DisabledPackId = null);

/// <summary>One outcome of one family within a plugin. <see cref="Instances"/> counts distinct holders (a
/// station with two slots is one instance); <see cref="Locations"/> holds up to
/// <see cref="LegacyImportReport.SampleLocations"/> distinct locations in source ID order.
/// <see cref="PackIds"/>: for incompatible IDs, the installed sets that provide them.</summary>
public sealed record LegacyReportEntry(LegacyReportOutcome Outcome, string Family, IReadOnlyList<LegacyReportId> Ids, int Instances,
    IReadOnlyList<LegacyLocation> Locations, IReadOnlyList<string> Details, IReadOnlyList<string> PackIds);

/// <summary>A plugin of the report. An unknown ID (in no suite) is its own group: <see cref="Suite"/> and
/// <see cref="Directory"/> are null and <see cref="UnknownId"/> is set. <see cref="AlsoIn"/> lists the other
/// suites that declare or generate its IDs.</summary>
public sealed record LegacyReportPlugin(string? Suite, string? Directory, string? Title, string? Author, string? UnknownId,
    IReadOnlyList<string> AlsoIn, IReadOnlyList<LegacyReportEntry> Entries);

/// <summary>A counted kind (an object kind, adjustment kind or clock handler).</summary>
public sealed record LegacyReportCount(string Key, int Count);

/// <summary>Removals that no plugin caused: <see cref="LegacyRemovalReason.Detached"/>,
/// <see cref="LegacyRemovalReason.NoCompletion"/> and the P10-04 omissions, by kind, with the unknown type names.</summary>
public sealed record LegacyReportOtherRemoval(LegacyRemovalReason Reason, IReadOnlyList<LegacyReportCount> Kinds, IReadOnlyList<LegacyReportCount> Types);

/// <summary>Reference and ID counts. <see cref="ResolvedReferences"/> and <see cref="KeptReferences"/> differ
/// when a resolved reference sits on a removed holder (CASCADE-F06).</summary>
public sealed record LegacyReportTotals(int References, int ResolvedReferences, int KeptReferences, int Ids, int IdsImported,
    int IdsOmitted, int IdsIncompatible, int IdsSubstituted);

public sealed record LegacyReportDropped(string? Bgm, string? BgmName, string? BgmFile, int? NightSpriteMode, int VoxelChangeListeners);

/// <summary>Kept track that ends at ExAV's map edge but short of the actual one: how many track voxels, and samples.</summary>
public sealed record LegacyReportOldEdge(int Tracks, IReadOnlyList<LegacyLocation> Locations);

public sealed class LegacyImportReport
{
    public const int SchemaVersion = 1;
    /// <summary>The most sample locations an entry lists.</summary>
    public const int SampleLocations = 3;
    /// <summary>The family of an unresolved listener population whose ID no contribution reference holds (RESOLVE-F06).</summary>
    public const string PopulationFamily = "population";

    public required LegacyReportSource Source { get; init; }
    public required LegacyProfile Profile { get; init; }
    public required string WorldName { get; init; }
    public required LegacyLocation Size { get; init; }
    public required int WaterLevel { get; init; }
    public required LegacyReportTotals Totals { get; init; }
    /// <summary>Kept objects, for the confirmation (P10-09): fixed keys in a fixed order.</summary>
    public required IReadOnlyList<LegacyReportCount> Kept { get; init; }
    /// <summary>Objects removed because a plugin is missing or does not fit, by kind.</summary>
    public required IReadOnlyList<LegacyReportCount> Removed { get; init; }
    /// <summary>Objects removed with what they depended on (reason <see cref="LegacyRemovalReason.Cascade"/>), by kind.</summary>
    public required IReadOnlyList<LegacyReportCount> Dependants { get; init; }
    public required IReadOnlyList<LegacyReportOtherRemoval> OtherRemovals { get; init; }
    public required IReadOnlyList<LegacyReportCount> Adjustments { get; init; }
    public required IReadOnlyList<LegacyReportPlugin> Plugins { get; init; }
    /// <summary>Null when no track ends there.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LegacyReportOldEdge? OldEdge { get; init; }
    public required LegacyReportDropped Dropped { get; init; }
    public required LegacyPortDefaults Defaults { get; init; }
    public required IReadOnlyList<string> ContinuationLimits { get; init; }
    public required IReadOnlyList<LegacyReportCount> Unreviewed { get; init; }
    public required IReadOnlyList<LegacyInvariantViolation> Violations { get; init; }

    public bool Valid => Violations.Count == 0;
    /// <summary>Whether anything content-related was lost or changed (for the confirmation, P10-09).</summary>
    public bool Partial => Plugins.Count > 0 || Removed.Count > 0 || OtherRemovals.Count > 0;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The report as canonical JSON (CLI and tests only, D3): the same input gives the same bytes.</summary>
    public byte[] CanonicalBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    public string Digest() => Convert.ToHexStringLower(SHA256.HashData(CanonicalBytes()));

    // ------------------------------------------------------------------------------------------------ build

    public static LegacyImportReport Create(LegacyReportSource source, LegacyWorldModel model, LegacyResolution resolution, LegacyImportPlan plan,
        LegacyContributionCatalog? installed = null, LegacyIdentityIndex? index = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(plan);
        index ??= LegacyIdentityIndex.Shipped;
        var locations = Locations(model);

        // Instances per (outcome, family, ID): distinct holders, in source ID order.
        var instances = new Dictionary<(LegacyReportOutcome Outcome, string Family, string Id), SortedSet<int>>();
        var details = new Dictionary<(LegacyReportOutcome, string, string), SortedSet<string>>();
        var packs = new Dictionary<(LegacyReportOutcome, string, string), SortedSet<string>>();
        void Add(LegacyReportOutcome outcome, string family, string id, int holder, string? detail = null, string? pack = null)
        {
            var key = (outcome, family, id);
            if (!instances.TryGetValue(key, out var set)) instances[key] = set = new();
            set.Add(holder);
            if (detail is not null)
            {
                if (!details.TryGetValue(key, out var d)) details[key] = d = new(StringComparer.Ordinal);
                d.Add(detail);
            }
            if (pack is not null)
            {
                if (!packs.TryGetValue(key, out var p)) packs[key] = p = new(StringComparer.Ordinal);
                p.Add(pack);
            }
        }

        var incompatibleHolders = plan.Incompatible.Select(i => (i.HolderId, i.Id)).ToHashSet();
        foreach (var o in resolution.Outcomes.Where(o => o.Resolution.Tier == LegacyResolutionTier.Omitted && !incompatibleHolders.Contains((o.Reference.HolderId, o.Reference.Id))))
            Add(LegacyReportOutcome.Omitted, o.Reference.Family, o.Reference.Id, o.Reference.HolderId);
        // A bell the resolver gave the default bell but the port does not bind is removed instead (no default bell).
        foreach (var r in plan.Removals.Where(r => r is { Kind: LegacyObjectKind.Bell, Reason: LegacyRemovalReason.Unresolved, Contribution: not null }))
            Add(LegacyReportOutcome.Omitted, r.Rule, r.Contribution!, r.SourceId);
        var referenced = resolution.Outcomes.Where(o => o.Resolution.Tier == LegacyResolutionTier.Omitted).Select(o => o.Reference.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var p in resolution.Populations.Where(p => !p.Resolution.Kept && !referenced.Contains(p.Resolution.Id)))
            Add(LegacyReportOutcome.Omitted, PopulationFamily, p.Resolution.Id, p.ListenerId);
        var substituted = plan.Substitutions.Select(s => (s.HolderId, s.Id)).ToHashSet();
        foreach (var s in plan.Substitutions)
            Add(LegacyReportOutcome.Substituted, s.Family, s.Id, s.HolderId,
                s.Reason == LegacyRemovalReason.Incompatible ? "installed, but the port binds no such bell" : null);
        var targetPacks = resolution.Outcomes.GroupBy(o => o.Resolution.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(o => o.Resolution.PackId).FirstOrDefault(p => p is not null), StringComparer.Ordinal);
        foreach (var i in plan.Incompatible.Where(i => !substituted.Contains((i.HolderId, i.Id))))
            Add(LegacyReportOutcome.Incompatible, i.Family, i.Id, i.HolderId, i.Detail, targetPacks.GetValueOrDefault(i.Id));

        // Group by plugin: the first identity match (suite order), or the unknown ID itself.
        var suiteOrder = index.Suites.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var groups = new Dictionary<(string? Suite, string Key), (LegacyPluginIdentity? Plugin, SortedSet<string> AlsoIn, List<(LegacyReportOutcome, string, string)> Keys)>();
        foreach (var key in instances.Keys)
        {
            var matches = index.Find(key.Id);
            var plugin = matches.FirstOrDefault()?.Plugin;
            var groupKey = plugin is null ? ((string?)null, key.Id) : (plugin.Suite.Id, plugin.Directory);
            if (!groups.TryGetValue(groupKey, out var group)) groups[groupKey] = group = (plugin, new SortedSet<string>(StringComparer.Ordinal), new());
            foreach (var m in matches.Where(m => plugin is not null && m.Plugin.Suite.Id != plugin.Suite.Id)) group.AlsoIn.Add(m.Plugin.Suite.Id);
            group.Keys.Add(key);
        }

        var plugins = groups
            .OrderBy(g => g.Key.Suite is null ? int.MaxValue : suiteOrder[g.Key.Suite])
            .ThenBy(g => g.Key.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var entries = g.Value.Keys.GroupBy(k => (k.Item1, k.Item2))
                    .OrderBy(e => e.Key.Item1).ThenBy(e => e.Key.Item2, StringComparer.Ordinal)
                    .Select(e =>
                    {
                        var keys = e.OrderBy(k => k.Item3, StringComparer.Ordinal).ToArray();
                        var ids = keys.Select(k => new LegacyReportId(k.Item3, instances[k].Count,
                            k.Item1 == LegacyReportOutcome.Omitted && installed is not null && LegacyContributionResolver.Resolve(k.Item3, bell: false, installed) is { Kept: true } r
                                ? r.PackId : null)).ToArray();
                        var holders = keys.SelectMany(k => instances[k]).Distinct().Order().ToArray();
                        var at = holders.Select(h => locations.TryGetValue(h, out var l) ? l : (LegacyLocation?)null).OfType<LegacyLocation>()
                            .Distinct().Take(SampleLocations).ToArray();
                        return new LegacyReportEntry(e.Key.Item1, e.Key.Item2, ids, holders.Length, at,
                            keys.SelectMany(k => details.GetValueOrDefault(k) ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(SampleLocations).ToArray(),
                            keys.SelectMany(k => packs.GetValueOrDefault(k) ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
                    }).ToArray();
                var p = g.Value.Plugin;
                return new LegacyReportPlugin(p?.Suite.Id, p?.Directory, p?.Title, p?.Author, p is null ? g.Key.Key : null,
                    g.Value.AlsoIn.OrderBy(s => suiteOrder[s]).ToArray(), entries);
            }).ToArray();

        var idsOmitted = instances.Keys.Where(k => k.Outcome == LegacyReportOutcome.Omitted).Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
        var idsIncompatible = instances.Keys.Where(k => k.Outcome == LegacyReportOutcome.Incompatible).Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
        var idsSubstituted = instances.Keys.Where(k => k.Outcome == LegacyReportOutcome.Substituted).Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
        var affected = idsOmitted.Concat(idsIncompatible).Concat(idsSubstituted).ToHashSet(StringComparer.Ordinal);
        var totals = new LegacyReportTotals(resolution.Outcomes.Count, resolution.Outcomes.Count(o => o.Resolution.Kept), plan.World.Contributions.Count,
            resolution.Ids.Count, resolution.Ids.Count(i => !affected.Contains(i.Id)), idsOmitted.Count, idsIncompatible.Count, idsSubstituted.Count);

        static IReadOnlyList<LegacyReportCount> Count(IEnumerable<string> keys) =>
            keys.GroupBy(k => k, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new LegacyReportCount(g.Key, g.Count())).ToArray();
        static IReadOnlyList<LegacyReportCount> CountKinds(IEnumerable<LegacyRemoval> removals) =>
            removals.GroupBy(r => r.Kind).OrderBy(g => g.Key).Select(g => new LegacyReportCount(g.Key.ToString(), g.Count())).ToArray();

        var primary = new[] { LegacyRemovalReason.Unresolved, LegacyRemovalReason.Incompatible };
        var other = new[] { LegacyRemovalReason.Detached, LegacyRemovalReason.NoCompletion, LegacyRemovalReason.UnknownPlacedType, LegacyRemovalReason.UnexpectedLayout };
        var w = plan.World;
        var bgm = model.Dropped.CurrentBgmContribution;
        return new LegacyImportReport
        {
            Source = source,
            Profile = model.Profile,
            WorldName = model.Name,
            Size = model.Size,
            WaterLevel = model.WaterLevel,
            Totals = totals,
            Kept =
            [
                new("track", w.Traffic.Count(t => t.Rail is not null)),
                new("signals", w.Traffic.Count(t => t.Rail?.Kind == LegacyRailKind.Signal)),
                new("stations", w.Stations.Count),
                new("platforms", w.Platforms.Count),
                new("trains", w.Trains.Count),
                new("cars", w.Trains.Sum(t => t.Cars.Count)),
                new("roads", w.Traffic.Count(t => t.Road is not null)),
                new("land", w.Land.Count),
                new("structures", w.Structures.Count),
                new("sites", w.ConstructionSites.Count),
            ],
            // A bell substituted for want of a default is not a removal of content; bells without one are.
            Removed = CountKinds(plan.Removals.Where(r => primary.Contains(r.Reason))),
            Dependants = CountKinds(plan.Removals.Where(r => r.Reason == LegacyRemovalReason.Cascade)),
            OtherRemovals = other.Select(reason => (reason, rows: plan.Removals.Where(r => r.Reason == reason).ToArray()))
                .Where(x => x.rows.Length > 0)
                .Select(x => new LegacyReportOtherRemoval(x.reason, CountKinds(x.rows),
                    x.reason is LegacyRemovalReason.UnknownPlacedType or LegacyRemovalReason.UnexpectedLayout ? Count(x.rows.Select(r => r.TypeName)) : []))
                .ToArray(),
            Adjustments = plan.Adjustments.GroupBy(a => a.Kind).OrderBy(g => g.Key).Select(g => new LegacyReportCount(g.Key.ToString(), g.Count())).ToArray(),
            Plugins = plugins,
            OldEdge = FindOldEdge(model.Size, w.Traffic),
            Dropped = new(bgm, bgm is null ? null : index.Name(bgm), model.Dropped.CurrentBgmFile, model.Dropped.NightSpriteMode, model.Dropped.VoxelChangeListeners),
            Defaults = model.Defaults,
            ContinuationLimits = model.ContinuationLimits.Select(l => l.Id).ToArray(),
            Unreviewed = Count(plan.Unreviewed.Select(e => $"{e.Handler.DeclaringType}.{e.Handler.Method}")),
            Violations = plan.Violations,
        };
    }

    // ExAV hides the top and bottom rows of the map and sends trains outside there. The port shows them, so
    // its trains leave only at the actual edge (TerrainWorld.IsTrainBorder). Track laid to ExAV's edge
    // therefore turns trains back until the player extends it.
    private static LegacyReportOldEdge? FindOldEdge(LegacyLocation size, IReadOnlyList<LegacyTrafficVoxel> traffic)
    {
        var space = new WorldSpace(size.X, size.Y, size.Z);
        var patterns = traffic.Where(t => t.Rail is not null).ToDictionary(t => new Location(t.Location.X, t.Location.Y, t.Location.Z), t => t.Rail!.Pattern.Id);
        // The step a train takes (FleetMovement.Next), out of each port of the track.
        bool EndsAtOldEdge(Location p, int pattern) => RailwayTopology.Ports(pattern).Any(port =>
        {
            var go = new Heading(port);
            var next = p.Move(go);
            if (pattern >= 28) next = next with { Z = next.Z + SlopeRailwayConstruction.ZDiff(pattern, go) };
            return space.ContainsHorizontal(next) && TerrainWorld.IsSourceTrainBorder(space, next) &&
                !(patterns.TryGetValue(next, out var joined) && RailwayTopology.HasPort(joined, go.Opposite));
        });
        var ends = traffic.Where(t => t.Rail is { } r && EndsAtOldEdge(new(t.Location.X, t.Location.Y, t.Location.Z), r.Pattern.Id))
            .OrderBy(t => t.SourceId).Select(t => t.Location).ToArray();
        return ends.Length == 0 ? null : new(ends.Length, ends.Take(SampleLocations).ToArray());
    }

    /// <summary>Where each holder of a contribution reference is: voxels, rails, roads, accessories, land,
    /// stations, platforms, structures and their halves, sites and their completions, cars (and their train,
    /// at its first placed car) and development plans. Genres and controllers have none.</summary>
    private static Dictionary<int, LegacyLocation> Locations(LegacyWorldModel model)
    {
        var map = new Dictionary<int, LegacyLocation>();
        void At(int? id, LegacyLocation? location)
        {
            if (id is int i && location is LegacyLocation l) map.TryAdd(i, l);
        }
        foreach (var v in model.Voxels) At(v.SourceId, v.Location);
        foreach (var t in model.Traffic) { At(t.SourceId, t.Location); At(t.Rail?.SourceId, t.Location); At(t.Road?.SourceId, t.Location); At(t.Accessory?.SourceId, t.Location); }
        foreach (var l in model.Land) At(l.SourceId, l.Location);
        foreach (var l in model.LandProperty) At(l.SourceId, l.Location);
        foreach (var m in model.Mountains) At(m.SourceId, m.Location);
        foreach (var t in model.Terraces) At(t.SourceId, t.Location);
        foreach (var d in model.DerivedVoxels) At(d.SourceId, d.Location);
        foreach (var s in model.Stations) At(s.SourceId, s.BaseLocation);
        foreach (var p in model.Platforms) At(p.SourceId, p.Location);
        foreach (var l in model.Listeners) At(l.SourceId, l.Location);
        foreach (var s in model.Structures) { At(s.SourceId, s.BaseLocation); At(s.Fore?.SourceId, s.BaseLocation); At(s.Back?.SourceId, s.BaseLocation); }
        foreach (var s in model.ConstructionSites) { At(s.SourceId, s.BaseLocation); At(s.Completion?.TargetId, s.Completion?.Location ?? s.BaseLocation); }
        foreach (var t in model.Trains)
        {
            foreach (var c in t.Cars) At(c.SourceId, c.State.Location);
            At(t.SourceId, t.Cars.Select(c => c.State.Location).FirstOrDefault(l => l is not null));
        }
        foreach (var p in model.Development.StationPlans) At(p.Plan?.SourceId, p.Plan?.Location);
        return map;
    }

    // ------------------------------------------------------------------------------------------------ text

    /// <summary>The report as plain text, in English or Japanese, for the read-only dialog (D3).</summary>
    public string ToText(bool japanese = false, LegacyIdentityIndex? index = null)
    {
        index ??= LegacyIdentityIndex.Shipped;
        var t = new Text(japanese);
        var suites = index.Suites.ToDictionary(s => s.Id, s => japanese ? s.Japanese : s.English, StringComparer.Ordinal);
        var b = new StringBuilder();
        void Line(string text = "") => b.Append(text).Append('\n');

        Line(t.L("FreeTrain Online import report (ExAV save)", "FreeTrain Online 読み込みレポート（ExAV のセーブ）"));
        Line();
        Line(t.L("File: ", "ファイル: ") + (Source.FileName ?? t.L("(unnamed)", "（名前なし）")) + t.L($" ({t.N(Source.Bytes)} bytes)", $"（{t.N(Source.Bytes)} バイト）"));
        Line("SHA-256: " + Source.Sha256);
        var encoding = Profile.Encoding == LegacySaveEncoding.Binary ? t.L("binary", "バイナリ") : "SOAP";
        Line(t.L($"Format: {ProfileName(Profile.Id)} (FreeTrain.Core {Profile.CoreVersion}), {encoding}",
            $"形式: {ProfileName(Profile.Id)}（FreeTrain.Core {Profile.CoreVersion}）、{encoding}"));
        Line(t.L($"World: {WorldName}, {Size.X} × {Size.Y} × {Size.Z}, water level {WaterLevel}",
            $"ワールド: {WorldName}、{Size.X} × {Size.Y} × {Size.Z}、水位 {WaterLevel}"));
        if (Source.TrailingBytes > 0)
            Line(t.L($"Ignored {t.N(Source.TrailingBytes)} bytes after the saved world, left by an earlier longer save (as ExAV does).",
                $"セーブデータの後ろにある {t.N(Source.TrailingBytes)} バイト（以前の長いセーブの残り）は、ExAV と同様に無視しました。"));
        if (Source.FormatterFromContent)
            Line(t.L("ExAV would read this file name with the other format; the file was read by its content.",
                "このファイル名では ExAV は別の形式で読み込みます。内容から形式を判定して読み込みました。"));

        Line();
        Line(t.L("Summary", "概要"));
        Line("  " + t.L($"Plugin IDs: {t.N(Totals.Ids)}; imported {t.N(Totals.IdsImported)}, omitted {t.N(Totals.IdsOmitted)}, incompatible {t.N(Totals.IdsIncompatible)}, substituted {t.N(Totals.IdsSubstituted)}",
            $"プラグイン ID: {t.N(Totals.Ids)}（読み込み {t.N(Totals.IdsImported)}、省略 {t.N(Totals.IdsOmitted)}、非互換 {t.N(Totals.IdsIncompatible)}、置き換え {t.N(Totals.IdsSubstituted)}）"));
        Line("  " + t.L($"Plugin references: {t.N(Totals.References)}; {t.N(Totals.ResolvedReferences)} found, {t.N(Totals.KeptReferences)} kept in the imported world",
            $"プラグインの参照: {t.N(Totals.References)}（見つかったもの {t.N(Totals.ResolvedReferences)}、読み込んだワールドに残るもの {t.N(Totals.KeptReferences)}）"));
        Line("  " + t.L("Kept: ", "残るもの: ") + t.Counts(Kept.Where(c => c.Count > 0).Select(c => (t.KeptName(c.Key), c.Count))));
        if (Removed.Count > 0) Line("  " + t.L("Removed (missing or incompatible plugin): ", "削除（プラグインがない、または非互換）: ") + t.Counts(Removed.Select(t.Kind)));
        if (Dependants.Count > 0) Line("  " + t.L("Removed with them: ", "あわせて削除: ") + t.Counts(Dependants.Select(t.Kind)));
        if (!Partial) Line("  " + t.L("Every object of the save is imported.", "セーブのすべてのオブジェクトを読み込みます。"));
        if (OldEdge is { } edge)
        {
            var at = string.Join(", ", edge.Locations) + (edge.Tracks > edge.Locations.Count ? ", …" : "");
            Line("  " + t.L($"Track ending at ExAV's map edge: {t.N(edge.Tracks)}, at {at}", $"ExAV のマップの端で終わる線路: {t.N(edge.Tracks)}（位置: {at}）"));
            Line("    " + t.L("Here trains leave the map only at its actual edge, and turn back where this track ends. To send trains off the map as in ExAV, extend the track to the actual edge.",
                "このゲームでは、列車はマップの実際の端からだけ外へ出ます。これらの線路では終端で折り返します。ExAV と同じように列車をマップの外へ出すには、線路を実際の端まで延ばしてください。"));
        }

        if (Plugins.Count > 0)
        {
            Line();
            Line(t.L($"Plugins not imported ({Plugins.Count})", $"読み込めなかったプラグイン（{Plugins.Count}）"));
            // REPORT-F01: entries count the save's holders, including detached ones (also under "Other removals").
            Line(t.L("Counts include every object of the save that uses the plugin, also those listed under \"Other removals\".",
                "件数には、そのプラグインを使うセーブ内のすべてのオブジェクトを含みます（「その他の削除」のものも含みます）。"));
            var n = 0;
            foreach (var p in Plugins)
            {
                Line();
                var name = p.UnknownId is not null ? t.L("unknown plugin ", "不明なプラグイン ") + p.UnknownId
                    : p.Title is null || p.Title == p.Directory ? p.Directory! : $"{p.Title} ({p.Directory})";
                Line($"{++n}. {name}");
                if (p.UnknownId is not null)
                    Line("   " + t.L("In no known plugin set.", "既知のどのプラグインセットにもありません。"));
                else
                {
                    if (p.Author is not null) Line("   " + t.L("Author: ", "作者: ") + p.Author);
                    Line("   " + t.L("Plugin set: ", "プラグインセット: ") + suites[p.Suite!]);
                    if (p.AlsoIn.Count > 0) Line("   " + t.L("Also in: ", "ほかのセット: ") + t.List(p.AlsoIn.Select(s => suites[s])));
                }
                foreach (var e in p.Entries)
                {
                    Line("   " + t.Outcome(e.Outcome) + " — " + t.Family(e.Family) + ": " + t.L($"{t.N(e.Instances)} instance{(e.Instances == 1 ? "" : "s")}", $"{t.N(e.Instances)} 件"));
                    Line("     ID: " + string.Join(", ", e.Ids.Select(i => i.Instances > 1 && e.Ids.Count > 1 ? $"{i.Id} ×{t.N(i.Instances)}" : i.Id)));
                    if (e.Locations.Count > 0)
                        Line("     " + t.L("At ", "位置: ") + string.Join(", ", e.Locations.Select(l => l.ToString())) + (e.Instances > e.Locations.Count ? ", …" : ""));
                    if (e.Outcome == LegacyReportOutcome.Substituted)
                        Line("     " + t.L("Replaced by the default bell: ", "標準のベルに置き換え: ") + index.Name(LegacyContributionResolver.DefaultBellId, japanese));
                    if (e.Outcome == LegacyReportOutcome.Incompatible && e.PackIds.Count > 0)
                        Line("     " + t.L("Installed in: ", "インストール先: ") + string.Join(", ", e.PackIds));
                    foreach (var d in e.Details) Line("     " + t.L("Reason: ", "理由: ") + d);
                    foreach (var pack in e.Ids.Select(i => i.DisabledPackId).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
                        Line("     " + t.L($"Provided by the optional set \"{pack}\", which is installed but not enabled for this world.",
                            $"追加コンテンツ「{pack}」に含まれています。インストールされていますが、このワールドでは有効になっていません。"));
                }
            }
        }

        if (OtherRemovals.Count > 0)
        {
            Line();
            Line(t.L("Other removals", "その他の削除"));
            foreach (var o in OtherRemovals)
            {
                Line("  " + t.Reason(o.Reason) + ": " + t.Counts(o.Kinds.Select(t.Kind)));
                foreach (var type in o.Types) Line("    " + type.Key + (type.Count > 1 ? $" ×{t.N(type.Count)}" : ""));
            }
        }

        if (Adjustments.Count > 0)
        {
            Line();
            Line(t.L("Adjusted", "調整"));
            foreach (var a in Adjustments) Line("  " + t.Adjustment(a.Key) + ": " + t.N(a.Count));
        }

        Line();
        Line(t.L("Not imported (not world content)", "読み込まないもの（ワールドの内容ではないもの）"));
        if (Dropped.Bgm is not null)
            Line("  " + t.L("Background music: ", "BGM: ") + Dropped.BgmName + t.L(" (music is chosen in each browser)", "（BGM はブラウザごとに選びます）"));
        else if (Dropped.BgmFile is not null)
            Line("  " + t.L("Background music: a local file, not opened: ", "BGM: ローカルファイル（開きません）: ") + Dropped.BgmFile);
        else
            Line("  " + t.L("Background music: none", "BGM: なし"));
        if (Dropped.NightSpriteMode is not null) Line("  " + t.L("View options (day and night display)", "表示オプション（昼夜の表示）"));
        if (Dropped.VoxelChangeListeners > 0)
            Line("  " + t.L($"Event subscriptions, rebuilt by the game: {t.N(Dropped.VoxelChangeListeners)}", $"イベントの登録（ゲームが作り直します）: {t.N(Dropped.VoxelChangeListeners)}"));

        Line();
        Line(t.L("Defaults for state ExAV does not save", "ExAV が保存しない状態の既定値"));
        Line("  " + t.L("City growth: ", "都市の発展: ") + (Defaults.GrowthEnabled ? t.L("enabled", "有効") : t.L("paused", "一時停止")));
        Line("  " + t.L("Train colour test: ", "車両の色テスト: ") + (Defaults.ColorTestOverride ? t.L("on", "オン") : t.L("off", "オフ")));

        Line();
        Line(t.L("Limits on continuing the ExAV world", "ExAV のワールドを続けるうえでの制限"));
        foreach (var id in ContinuationLimits) Line("  " + id + ": " + t.Limit(id));

        if (Unreviewed.Count > 0)
        {
            Line();
            Line(t.L("Scheduled events of unreviewed code (kept, not run until reviewed)", "未確認のプログラムの予定イベント（残しますが、確認されるまで実行しません）"));
            foreach (var u in Unreviewed) Line("  " + u.Key + (u.Count > 1 ? $" ×{t.N(u.Count)}" : ""));
        }

        if (Violations.Count > 0)
        {
            Line();
            Line(t.L($"The imported world is not consistent ({Violations.Count}); it cannot be loaded:", $"読み込んだワールドに矛盾があります（{Violations.Count}）。読み込めません:"));
            foreach (var v in Violations) Line("  " + v.Code + (v.SourceId is int id ? $" #{id}" : "") + ": " + v.Detail);
        }
        return b.ToString();
    }

    public static string ProfileName(LegacyProfileId id) => id switch
    {
        LegacyProfileId.Exav04 => "ExAV 0.4",
        LegacyProfileId.Exav06 => "ExAV 0.6",
        _ => "ExAV 2.1.1.12",
    };

    /// <summary>The report's EN/JA vocabulary. Families, kinds and adjustments use the game's glossary terms
    /// (web/src/locales/glossary.json) where one exists.</summary>
    internal sealed class Text(bool japanese)
    {
        public string L(string en, string ja) => japanese ? ja : en;
        public string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
        public string List(IEnumerable<string> items) => string.Join(japanese ? "、" : ", ", items);

        public static readonly IReadOnlyDictionary<string, (string En, string Ja)> Families = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["departure-bells"] = ("Departure bells", "発車ベル"),
            ["stations"] = ("Stations", "駅"),
            ["signals"] = ("Signals", "信号"),
            ["electric-poles"] = ("Electric poles", "架線柱"),
            ["trains"] = ("Trains and cars", "列車と車両"),
            ["roads"] = ("Roads", "道路"),
            ["static-land"] = ("Land", "土地"),
            ["creeks"] = ("Creeks", "小川"),
            ["rail-side-structures"] = ("Railway accessories", "鉄道アクセサリ"),
            ["commercial-structures"] = ("Buildings", "建物"),
            ["construction-sites"] = ("Construction sites", "建設現場"),
            ["account-genre-history"] = ("Account histories", "勘定科目の履歴"),
            ["var-height-buildings"] = ("Variable-height buildings", "高さ可変の建物"),
            ["half-voxel-structures"] = ("Half-tile buildings", "半ボクセル建築"),
            ["stadiums"] = ("Soccer stadiums", "サッカースタジアム"),
            ["plugin-land"] = ("Forests, ricefields and greenhouses", "森林・水田・ビニールハウス"),
            ["parked-cars"] = ("Cars on roads", "道路の自動車"),
            ["road-accessories"] = ("Road accessories", "道路アクセサリ"),
            ["fences"] = ("Fences", "柵"),
            ["land-plans"] = ("Development land plans", "発展の土地計画"),
            ["account-genre-instruments"] = ("Debts, loans and deposits", "負債・借入金・預金"),
            ["manual-train-controllers"] = ("Manual controllers", "手動ダイヤグラム"),
            [PopulationFamily] = ("Population of buildings", "建物の人口"),
        };

        public static readonly IReadOnlyDictionary<LegacyObjectKind, (string En, string Ja)> Kinds = new Dictionary<LegacyObjectKind, (string, string)>
        {
            [LegacyObjectKind.PlacedObject] = ("placed objects", "配置物"),
            [LegacyObjectKind.Voxel] = ("voxels", "ボクセル"),
            [LegacyObjectKind.DerivedVoxel] = ("piers and slope voxels", "橋脚・斜面のボクセル"),
            [LegacyObjectKind.Signal] = ("signals", "信号"),
            [LegacyObjectKind.Road] = ("roads", "道路"),
            [LegacyObjectKind.Accessory] = ("track and road accessories", "線路・道路の付属物"),
            [LegacyObjectKind.Land] = ("land", "土地"),
            [LegacyObjectKind.Fence] = ("fences", "柵"),
            [LegacyObjectKind.Bell] = ("departure bells", "発車ベル"),
            [LegacyObjectKind.Station] = ("stations", "駅"),
            [LegacyObjectKind.Platform] = ("platforms", "ホーム"),
            [LegacyObjectKind.Listener] = ("population sources", "人口の発生源"),
            [LegacyObjectKind.Structure] = ("buildings and structures", "建物・構造物"),
            [LegacyObjectKind.ConstructionSite] = ("construction sites", "建設現場"),
            [LegacyObjectKind.Subsidiary] = ("subsidiaries", "子会社"),
            [LegacyObjectKind.Train] = ("trains", "列車"),
            [LegacyObjectKind.TrainController] = ("controllers", "ダイヤグラム"),
            [LegacyObjectKind.TransactionHistory] = ("account histories", "勘定科目の履歴"),
            [LegacyObjectKind.Debt] = ("debts", "負債"),
            [LegacyObjectKind.BankInstrument] = ("bank loans and deposits", "銀行の借入金・預金"),
            [LegacyObjectKind.SearchPlan] = ("development searches", "発展の候補探索"),
            [LegacyObjectKind.DevelopmentPlan] = ("development plans", "発展計画"),
            [LegacyObjectKind.ClockEntry] = ("scheduled events", "予定イベント"),
            [LegacyObjectKind.RepeatedTimer] = ("repeating timers", "定期タイマー"),
        };

        public static readonly IReadOnlyDictionary<LegacyAdjustmentKind, (string En, string Ja)> Adjustments = new Dictionary<LegacyAdjustmentKind, (string, string)>
        {
            [LegacyAdjustmentKind.PlainTrack] = ("Signals replaced by plain track", "信号を普通の線路に置き換え"),
            [LegacyAdjustmentKind.OwnedBareGround] = ("Roads and land left as owned bare ground", "所有地の更地として残る道路・土地"),
            [LegacyAdjustmentKind.FenceHost] = ("Unowned ground keeping only its fences", "柵だけが残る所有していない土地"),
            [LegacyAdjustmentKind.DefaultController] = ("Trains or groups given the default controller", "標準のダイヤグラムに戻した列車・グループ"),
            [LegacyAdjustmentKind.HostCleared] = ("Platforms left without a station", "駅がなくなったホーム"),
            [LegacyAdjustmentKind.StationsDropped] = ("Population sources that lost a station", "駅を失った人口の発生源"),
            [LegacyAdjustmentKind.ListenerCleared] = ("Objects that lost their population source", "人口の発生源を失ったもの"),
            [LegacyAdjustmentKind.PlanCleared] = ("Development plans that search again", "候補を探し直す発展計画"),
            [LegacyAdjustmentKind.ListenerReach] = ("ExAV 0.4 population reach taken from its builder", "ExAV 0.4 の人口の範囲を建設元から設定"),
            [LegacyAdjustmentKind.BankTotalsStale] = ("Bank totals to recalculate", "再計算する銀行の合計"),
        };

        public static readonly IReadOnlyDictionary<LegacyRemovalReason, (string En, string Ja)> Reasons = new Dictionary<LegacyRemovalReason, (string, string)>
        {
            [LegacyRemovalReason.Detached] = ("Not in the world (kept alive only by old timers or the market)", "ワールドにないもの（古いタイマーや市場からのみ参照）"),
            [LegacyRemovalReason.NoCompletion] = ("Construction sites that can never complete", "完成しない建設現場"),
            [LegacyRemovalReason.UnknownPlacedType] = ("Objects of unknown plugin code", "不明なプラグインのプログラムによるオブジェクト"),
            [LegacyRemovalReason.UnexpectedLayout] = ("Objects with an unexpected data layout", "想定外のデータ形式のオブジェクト"),
        };

        public static readonly IReadOnlyDictionary<string, (string En, string Ja)> KeptNames = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["track"] = ("track voxels", "線路ボクセル"),
            ["signals"] = ("signals", "信号"),
            ["stations"] = ("stations", "駅"),
            ["platforms"] = ("platforms", "ホーム"),
            ["trains"] = ("trains", "列車"),
            ["cars"] = ("cars", "車両"),
            ["roads"] = ("road voxels", "道路ボクセル"),
            ["land"] = ("land voxels", "土地ボクセル"),
            ["structures"] = ("buildings and structures", "建物・構造物"),
            ["sites"] = ("construction sites", "建設現場"),
        };

        /// <summary>The SAVE-004 continuation limits, as the report states them (the model keeps the developer text).</summary>
        public static readonly IReadOnlyDictionary<string, (string En, string Ja)> Limits = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["SAVE-004-QUEUE"] = ("Scheduled events keep their time and order; each is mapped to the game's own handler, never run as ExAV code.",
                "予定イベントは時刻と順序を保ちます。ExAV のプログラムとしては実行せず、ゲーム自身の処理に対応付けます。"),
            ["SAVE-004-HANDLES"] = ("Repeating timers continue at their saved interval; none is registered twice.",
                "定期タイマーは保存された間隔で続きます。二重には登録しません。"),
            ["SAVE-004-STATIONS"] = ("Stations from ExAV 0.4 keep their 0.4 hourly and daily timing, as stable ExAV does.",
                "ExAV 0.4 の駅は、安定版 ExAV と同じく 0.4 の毎時・毎日の時刻を保ちます。"),
            ["SAVE-004-RANDOM"] = ("Only the stock market's random state is saved; other random events start from a new seed.",
                "保存されている乱数の状態は株式市場のものだけです。ほかの乱数は新しい種から始まります。"),
            ["SAVE-004-DERIVED"] = ("State ExAV rebuilds on load (cars on voxels, rail nodes, event subscriptions, sprites) is rebuilt by the game.",
                "ExAV が読み込み時に作り直す状態（ボクセル上の車両、線路のノード、イベントの登録、画像）は、ゲームが作り直します。"),
            ["SAVE-004-PURCHASE"] = ("Trains with no saved purchase time keep none.",
                "購入時刻が保存されていない列車には購入時刻を設定しません。"),
        };

        private string Pick((string En, string Ja) pair) => japanese ? pair.Ja : pair.En;
        public string Family(string id) => Families.TryGetValue(id, out var name) ? Pick(name) : id;
        /// <summary>"name count" pairs: no plural forms are needed in either language. Empty: "none".</summary>
        public string Counts(IEnumerable<(string Name, int Count)> counts) =>
            counts.Select(c => $"{c.Name} {N(c.Count)}").ToArray() is { Length: > 0 } items ? List(items) : L("none", "なし");
        public (string, int) Kind(LegacyReportCount c) =>
            (Enum.TryParse<LegacyObjectKind>(c.Key, out var kind) && Kinds.TryGetValue(kind, out var name) ? Pick(name) : c.Key, c.Count);
        public string KeptName(string key) => KeptNames.TryGetValue(key, out var name) ? Pick(name) : key;
        public string Adjustment(string key) => Enum.TryParse<LegacyAdjustmentKind>(key, out var kind) && Adjustments.TryGetValue(kind, out var name) ? Pick(name) : key;
        public string Reason(LegacyRemovalReason reason) => Reasons.TryGetValue(reason, out var name) ? Pick(name) : reason.ToString();
        public string Limit(string id) => Limits.TryGetValue(id, out var text) ? Pick(text) : id;
        public string Outcome(LegacyReportOutcome outcome) => outcome switch
        {
            LegacyReportOutcome.Omitted => L("Omitted (not installed)", "省略（インストールされていない）"),
            LegacyReportOutcome.Incompatible => L("Incompatible definition", "定義が非互換"),
            _ => L("Substituted", "置き換え"),
        };
    }
}

/// <summary>P10-03 to P10-07 in one call: read and adapt, map, resolve, cascade and report. P10-08's
/// analyse (dry run) step calls it; the result replaces nothing.</summary>
public sealed record LegacyImportAnalysis(LegacyWorldModel Model, LegacyResolution Resolution, LegacyImportPlan Plan, LegacyImportReport Report)
{
    /// <param name="catalog">The bundled catalog and the enabled packs (what the import may resolve to).</param>
    /// <param name="definitions">The port definitions of the profile the import loads into.</param>
    /// <param name="installed">Packs installed on the server but not enabled for the world; named in the report.</param>
    /// <param name="progress">Called with the phase name (read, map, resolve, cascade, report) as each phase starts.</param>
    /// <param name="cancellation">Checked between phases; the analysis replaces nothing, so stopping is always safe.</param>
    public static LegacyImportAnalysis Run(byte[] data, string? fileName, LegacyContributionCatalog catalog, LegacyPortDefinitions definitions,
        LegacyContributionCatalog? installed = null, LegacyIdentityIndex? index = null, LegacyReadLimits? limits = null,
        Action<string>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        progress?.Invoke("read");
        var world = LegacyImport.Read(data, fileName, limits);
        cancellation.ThrowIfCancellationRequested(); progress?.Invoke("map");
        var model = LegacyWorldMapper.Map(world);
        cancellation.ThrowIfCancellationRequested(); progress?.Invoke("resolve");
        var resolution = LegacyContributionResolver.Resolve(model, catalog, index);
        cancellation.ThrowIfCancellationRequested(); progress?.Invoke("cascade");
        var plan = LegacyImportCascade.Apply(model, resolution, definitions);
        cancellation.ThrowIfCancellationRequested(); progress?.Invoke("report");
        var report = LegacyImportReport.Create(LegacyReportSource.From(data, fileName, world), model, resolution, plan, installed, index);
        return new(model, resolution, plan, report);
    }
}
