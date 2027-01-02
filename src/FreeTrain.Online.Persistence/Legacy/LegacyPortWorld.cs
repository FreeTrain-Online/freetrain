using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-08: port-world construction. Converts a P10-06 plan (LegacyImportPlan.World: only importable
// objects) into the port's world, family by family, as domain objects (TerrainWorld, railway voxels,
// StationGraph, CityGraph, FleetGraph, EconomyGraph, ConstructionAccounts, the clock queue and the
// random streams). The result is written as Save 15 bytes and read back through the port's own load
// admission (SaveCodec.ReadWorld, MixedWire.ValidateAdmission): the admitted session is what an import
// replaces the world with. The same plan, catalog and profile give identical bytes.
//
// Every object the plan keeps becomes its port object. Nothing stands in for an omitted object (D1):
// the cascade already removed what does not resolve, and the converter adds nothing in its place.
// State the port derives or does not hold is dropped with a conversion note, never invented.
// See doc/parity/parity-legacy-import-conversion.md.

/// <summary>Why a conversion note was written.</summary>
public enum LegacyPortNoteKind
{
    /// <summary>An ExAV timer whose work the port does without a timer (history rollover, bank/stock status, re-registrations).</summary>
    DerivedTimer,
    /// <summary>An ExAV timer of a handler no review covers; nothing in the port runs it.</summary>
    UnreviewedTimer,
    /// <summary>A station hour/day timer moved to the port's aligned phase (0.4 phase, SAVE-004-STATIONS).</summary>
    RealignedTimer,
    /// <summary>A port callback ExAV did not have queued; registered as the port registers it.</summary>
    RegisteredTimer,
    /// <summary>ExAV state the port has no place for (core Debt, ECON-D005).</summary>
    UnrepresentedState,
    /// <summary>A value recomputed on import (stock accounts, bank totals, pre-yen subsidiary prices).</summary>
    Recomputed,
    /// <summary>Unsaved ExAV random state; the port's new-world seeding applies (SAVE-004-RANDOM).</summary>
    Seeded,
    /// <summary>A terrain discontinuity the port records as a cut surface.</summary>
    CutSurface,
}

/// <summary>One conversion note: what happened to which source object, for the import report.</summary>
public sealed record LegacyPortNote(LegacyPortNoteKind Kind, int? SourceId, LegacyLocation? Location, string Detail);

/// <summary>The converted world: the admitted session, its Save 15 bytes and the conversion notes.</summary>
public sealed class LegacyPortWorld
{
    /// <summary>The admitted session; null when the caller admits <see cref="Save"/> itself (the server's final load does).</summary>
    public required MixedSessionState? State { get; init; }
    /// <summary>The Save 15 document <see cref="State"/> was admitted from.</summary>
    public required byte[] Save { get; init; }
    public required IReadOnlyList<LegacyPortNote> Notes { get; init; }
    /// <summary>Port entity IDs by legacy source object ID, for diagnostics and tests.</summary>
    public required IReadOnlyDictionary<int, long> Identities { get; init; }
    public string Digest => Convert.ToHexStringLower(SHA256.HashData(Save));
}

/// <summary>Converting the plan failed: the port's admission (or a conversion rule) refused it.
/// The current world is unchanged; the message names the rule.</summary>
public sealed class LegacyConversionException(string message, Exception? inner = null) : Exception(message, inner);

public static partial class LegacyPortWorldBuilder
{
    /// <summary>The bundled pack the import's terrain, rail and city definitions resolve in.</summary>
    /// <param name="plan">The P10-06 plan; must be valid.</param>
    /// <param name="catalog">The catalog the plan was resolved against (P10-05).</param>
    /// <param name="profile">The trusted railway profile the world loads into.</param>
    /// <param name="sourceSha256">SHA-256 of the source file (provenance).</param>
    /// <param name="progress">Called with the phase name (terrain, railway, stations, city, fleet, economy, encode, admit) as each starts.</param>
    /// <param name="admit">False when the caller's own load admits the bytes (the server's LoadSave), which saves a second decode.</param>
    public static LegacyPortWorld Build(LegacyImportPlan plan, LegacyContributionCatalog catalog, RailwayProfile profile, string sourceSha256,
        CancellationToken cancellation = default, Action<string>? progress = null, bool admit = true)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(profile);
        if (!plan.Valid) throw new LegacyConversionException($"The plan has {plan.Violations.Count} invariant violations.");
        var builder = new Builder(plan.World, catalog, profile, sourceSha256, cancellation, progress);
        MixedSessionState session;
        try { session = builder.Build(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException)
        { throw new LegacyConversionException("conversion: " + ex.Message, ex); }
        byte[] save;
        MixedSessionState? admitted = null;
        try
        {
            cancellation.ThrowIfCancellationRequested(); progress?.Invoke("encode");
            save = SaveCodec.Write(session);
            if (admit) { cancellation.ThrowIfCancellationRequested(); progress?.Invoke("admit"); admitted = Admit(save, profile); }
        }
        catch (InvalidDataException ex) { throw new LegacyConversionException("admission: " + ex.Message + (ex.InnerException is { } i ? ": " + i.Message : ""), ex); }
        return new() { State = admitted, Save = save, Notes = builder.Notes, Identities = builder.Identities };
    }

    /// <summary>The port's own load admission of a converted world (the same path as opening a save).</summary>
    public static MixedSessionState Admit(byte[] save, RailwayProfile profile) =>
        SaveCodec.ReadWorld(save, (r, c, p) => profile.Terrain.Matches(r, c, p) ? profile.Terrain : null,
            (r, c, p) => r == RailwayProfile.Ruleset && c == RailwayProfile.ContentVersion &&
                profile.Terrain.Matches(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? profile : null).Mixed
        ?? throw new InvalidDataException("incompatibleSave");

    private static Location L(LegacyLocation p) => new(p.X, p.Y, p.Z);

    private sealed partial class Builder
    {
        private readonly LegacyWorldModel w;
        private readonly LegacyContributionCatalog catalog;
        private readonly RailwayProfile profile;
        private readonly LegacyPortDefinitions definitions;
        private readonly string sourceSha256;
        private readonly CancellationToken cancellation;
        private readonly Action<string>? progress;
        private readonly WorldSpace space;
        public readonly List<LegacyPortNote> Notes = [];
        public readonly Dictionary<int, long> Identities = [];
        private long nextId = 1;
        private readonly long now;
        private readonly RandomStreams random = new(RandomStreams.ReferenceSeed);

        // Clock: ExAV entries are kept with their due time and insertion ID (Order); callbacks the
        // port adds take fresh orders from the queue's next ID.
        private readonly List<ScheduledAction> pending = [];
        private long nextOrder;
        // ExAV queue entries by the object their handler targets, consumed as each family maps them.
        private readonly Dictionary<int, LegacyRepeatedTimer> repeated;
        private readonly Dictionary<int, LegacyClockEntry> repeatedEntries = [];
        private readonly ILookup<int, LegacyClockEntry> oneShots;
        private readonly HashSet<int> consumed = [];

        public Builder(LegacyWorldModel world, LegacyContributionCatalog catalog, RailwayProfile profile, string sourceSha256, CancellationToken cancellation,
            Action<string>? progress)
        {
            w = world; this.catalog = catalog; this.profile = profile; this.sourceSha256 = sourceSha256; this.cancellation = cancellation; this.progress = progress;
            definitions = LegacyPortDefinitions.FromProfile(profile);
            space = new(w.Size.X, w.Size.Y, w.Size.Z);
            now = w.Clock.Current.Minutes;
            nextOrder = w.Clock.NextInsertionId;
            repeated = w.Clock.RepeatedTimers.ToDictionary(t => t.SourceId);
            foreach (var e in w.Clock.Entries.Where(e => e.RepeatedTimerId is not null)) repeatedEntries[e.RepeatedTimerId!.Value] = e;
            oneShots = w.Clock.Entries.Where(e => e.RepeatedTimerId is null && e.Handler.TargetId is not null).ToLookup(e => e.Handler.TargetId!.Value);
        }

        private long Allocate(int? sourceId = null)
        {
            var id = nextId++;
            if (sourceId is { } s) Identities[s] = id;
            return id;
        }

        private void Note(LegacyPortNoteKind kind, int? sourceId, LegacyLocation? location, string detail) => Notes.Add(new(kind, sourceId, location, detail));

        private LegacyResolvedId Resolve(string id, bool bell = false) => LegacyContributionResolver.Resolve(id, bell, catalog);

        // ------------------------------------------------------------------------------------ clock

        /// <summary>The queue entry of a repeated timer (by its handle), mapped to a port callback.</summary>
        private ScheduledAction? Repeated(LegacyTimerHandle? handle, string handler, long interval) =>
            handle is null ? null : RepeatedById(handle.RepeatedTimerId, handler, interval);

        private ScheduledAction? RepeatedById(int timerId, string handler, long interval)
        {
            if (!repeatedEntries.TryGetValue(timerId, out var entry) || !repeated.TryGetValue(timerId, out var timer)) return null;
            if (timer.IntervalMinutes != interval)
                throw new ArgumentException($"timer {timerId} runs every {timer.IntervalMinutes} minutes; the port's {handler} every {interval}");
            consumed.Add(entry.SourceId);
            var action = new ScheduledAction(entry.InsertionId, entry.InsertionId, entry.Due.Minutes, handler, interval);
            pending.Add(action);
            return action;
        }

        /// <summary>The repeated timers whose handler targets <paramref name="target"/> with <paramref name="method"/>.</summary>
        private IEnumerable<LegacyRepeatedTimer> TimersOf(int target, string method) =>
            w.Clock.RepeatedTimers.Where(t => t.Handler.TargetId == target && t.Handler.Method == method && repeatedEntries.ContainsKey(t.SourceId));

        /// <summary>The one-shot queue entry targeting <paramref name="target"/>, mapped to a port callback.</summary>
        private ScheduledAction? OneShot(int target, string declaringType, string method, string handler)
        {
            var entry = oneShots[target].FirstOrDefault(e => e.Handler.DeclaringType == declaringType && e.Handler.Method == method && !consumed.Contains(e.SourceId));
            if (entry is null) return null;
            consumed.Add(entry.SourceId);
            var action = new ScheduledAction(entry.InsertionId, entry.InsertionId, entry.Due.Minutes, handler, 0);
            pending.Add(action);
            return action;
        }

        /// <summary>A callback ExAV did not have queued, registered the way the port registers it.</summary>
        private ScheduledAction Register(string handler, long due, long interval, int? sourceId, string why)
        {
            var order = nextOrder++;
            var action = new ScheduledAction(order, order, due, handler, interval);
            pending.Add(action);
            Note(LegacyPortNoteKind.RegisteredTimer, sourceId, null, $"{handler}: {why}");
            return action;
        }

        /// <summary>Every ExAV entry no family mapped: a timer whose work the port derives, or an unreviewed one.</summary>
        private void DropUnmapped()
        {
            foreach (var e in w.Clock.Entries)
            {
                if (consumed.Contains(e.SourceId)) continue;
                var handler = e.RepeatedTimerId is { } t && repeated.TryGetValue(t, out var timer) ? timer.Handler : e.Handler;
                var name = $"{handler.DeclaringType}.{handler.Method}";
                if (e.Kind == LegacyClockHandlerKind.Unreviewed || e.RepeatedTimerId is { } r && repeated.TryGetValue(r, out var rt) && !rt.Reviewed)
                    Note(LegacyPortNoteKind.UnreviewedTimer, e.SourceId, null, $"{name} due {e.Due.Minutes}");
                else Note(LegacyPortNoteKind.DerivedTimer, e.SourceId, null, $"{name} due {e.Due.Minutes}" + DerivedReason(handler));
            }
        }

        private static string DerivedReason(LegacyHandler h) => (h.DeclaringType, h.Method) switch
        {
            ("freetrain.world.accounting.TransactionHistory+Recorder", "onClock") => ": the port rolls account history over lazily at midnight",
            ("freetrain.views.bank.BankModule", "statusClockHandler") => ": the port derives the bank's opening hours from the clock",
            ("freetrain.finance.stock.StockCompanyModule", "statusClockHandler") => ": the port derives the market's opening hours from the clock",
            _ => ": its object is not in the port's world",
        };

        private ClockState Clock()
        {
            var ordered = pending.OrderBy(a => a.DueMinute).ThenBy(a => a.Order).ToImmutableArray();
            if (ordered.Select(a => a.HandlerId).Distinct(StringComparer.Ordinal).Count() != ordered.Length)
                throw new ArgumentException("two ExAV timers map to one port callback");
            return new(now, nextOrder, ordered);
        }

        // ------------------------------------------------------------------------------------ build

        public MixedSessionState Build()
        {
            if (w.Size.X > WorldCreationProfile.MaxSide || w.Size.Y > WorldCreationProfile.MaxSide || w.Size.Z > WorldCreationProfile.MaxLevels)
                throw new ArgumentException("world too large");
            var name = string.IsNullOrWhiteSpace(w.Name) || w.Name.Length > 128 || w.Name.Any(char.IsControl) ? "ExAV" : w.Name;
            var request = new ImportedWorldRequest(WorldCreationProfile.Id, name, new(w.Size.X, w.Size.Y, w.Size.Z), w.WaterLevel,
                w.Profile.Name, sourceSha256);
            var issues = WorldCreationProfile.Validate(request);
            if (!issues.IsEmpty) throw new ArgumentException("world header: " + string.Join(", ", issues.Select(i => i.Code)));

            Phase("terrain");
            var terrain = Terrain(name);
            Phase("railway");
            var railway = Railway(terrain);
            Phase("stations");
            var stations = Stations(railway);
            Phase("city");
            var city = City(terrain, railway, stations);
            Phase("fleet");
            var fleet = Fleet(railway);
            Phase("economy");
            var economy = Economy(city);
            var accounts = Accounts();
            DropUnmapped();
            var clock = Clock();

            var terrainWorld = TerrainWorld(terrain, name, railway.TunnelBackups);
            var entities = terrainWorld.Spatial.Entities.AddRange(railway.Entities).AddRange(stations.Entities).AddRange(city.Entities)
                .Sort((a, b) => a.Id.CompareTo(b.Id));
            var world = new MixedWorld(profile, terrainWorld, new(nextId, entities), railway.Voxels.Values, railway.Slopes, revision: 1,
                speedLimits: railway.SpeedLimits, fleet: fleet, stations: stations.Graph, city: city.Graph, economy: economy, signals: railway.Signals);
            var construction = new MixedConstructionState(world, accounts);
            return new MixedSessionState(construction, TerrainProvenance.From(request), clock: clock, paused: true, random: Random(), revision: 1);
        }

        private void Phase(string name) { cancellation.ThrowIfCancellationRequested(); progress?.Invoke(name); }

        // ------------------------------------------------------------------------------------ random

        // SAVE-004-RANDOM: ExAV saves only the stock economy's System.Random (otherObjects[key+"rand"]).
        // Every other stream takes the port's new-world seeding (RandomStreams.ReferenceSeed), as for a
        // world created in the port; the stock-economy stream continues ExAV's generator exactly.
        private RandomStreamsState Random()
        {
            var state = random.Capture();
            Note(LegacyPortNoteKind.Seeded, null, null, "unsaved ExAV generators (development, effects, tables, construction) take the port's new-world seed");
            if (w.StockMarket?.Random is not { } r) return state;
            // System.Random: Next() advances inext and inextp (1..55) before reading SeedArray[inext];
            // GameRandom reads values[index] = SeedArray[index + 1], so index = inext mod 55, and
            // inextp is always inext + 21 (mod 55) in a generator System.Random wrote.
            if (r.Seeds.Count != 56 || r.Next is < 0 or > 55 || r.NextP is < 0 or > 55 || ((r.NextP - r.Next) % 55 + 55) % 55 != 21)
                throw new ArgumentException($"stock economy random state is not a System.Random (inext {r.Next}, inextp {r.NextP})");
            var values = r.Seeds.Skip(1).ToImmutableArray();
            var stream = new RandomStreamState("stock-economy", new(r.Next % 55, values));
            return state with { Streams = state.Streams.Select(s => s.Id == "stock-economy" ? stream : s).ToImmutableArray() };
        }

        // ------------------------------------------------------------------------------------ accounts

        // AccountManager._liquidAssets is the cash. Account histories (World.otherObjects, one per
        // genre) are the baseline's per-genre history as of the import minute; the journal starts empty.
        private ConstructionAccounts Accounts()
        {
            foreach (var d in w.Account.Debts)
                Note(LegacyPortNoteKind.UnrepresentedState, d.SourceId, null,
                    $"core Debt {d.Amount} (genre {d.Genre}): the port has no core debt ledger (ECON-D005); only bank loans are debts");
            var genres = Enum.GetValues<AccountGenre>();
            var history = AccountHistory.Zero.Genres.ToBuilder();
            foreach (var h in w.Histories)
            {
                if (h.Genre is null) continue;
                var genre = genres.Where(g => g.SourceId() == h.Genre).Select(g => (AccountGenre?)g).SingleOrDefault();
                if (genre is null) continue; // the cascade removes histories of genres the port does not book under
                history[(int)genre.Value] = new(Recorder(h.Sales), Recorder(h.Expenditures));
            }
            var accounts = new AccountHistory(history.MoveToImmutable());
            if (accounts.IsZero) return ConstructionAccounts.Restore(new(w.Account.LiquidAssets, new(), []));
            var last = new AccountTransaction(1, 1, now, "legacyImport", AccountGenre.Others, 0, 0, w.Account.LiquidAssets);
            return ConstructionAccounts.Restore(new(w.Account.LiquidAssets, new(), [], new(0, last, accounts)));

            static AccountRecorder Recorder(LegacyRecorder r) => new(r.Day, r.Month, r.Year, r.Yesterday, r.LastMonth, r.LastYear,
                Fixed(r.DayAgo, AccountRecorder.DayAgoLength), Fixed(r.MonthAgo, AccountRecorder.MonthAgoLength));
            static ImmutableArray<long> Fixed(IReadOnlyList<long> values, int length) =>
                values.Count == length ? [.. values] : values.Count == 0 ? [.. new long[length]]
                    : throw new ArgumentException($"history window of {values.Count} entries, expected {length}");
        }
    }
}
