using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-06: the omission cascade and world validation. Applies P10-05's outcomes to the P10-04 model:
//   1. every holder whose reference is omitted (D1), or whose installed definition the port cannot
//      take ("incompatible definition", revalidation), is removed by its family's rule;
//      Where the player asked for substitutes (LegacySubstitutes), it takes a similar definition instead;
//   2. the contract cascades remove or adjust what depended on it (listeners, subsidiaries, voxels,
//      fleet membership, clock entries, ...), and MODEL-F05/F08 detached objects are dropped;
//   3. the result, a LegacyWorldModel holding only importable objects, is checked by the world
//      invariant validator (LegacyWorldValidator).
// Nothing is converted to the port's world here; the plan is the input of that conversion. The same
// model, resolution and definitions give byte-identical plans (CanonicalBytes).
// See doc/parity/parity-legacy-import-cascade.md.

/// <summary>What a removal or adjustment record is about.</summary>
public enum LegacyObjectKind
{
    PlacedObject, Voxel, DerivedVoxel, Signal, Road, Accessory, Land, Forest, Fence, Bell, Station, Platform, Listener, Structure,
    ConstructionSite, Subsidiary, Train, TrainController, TransactionHistory, Debt, BankInstrument, SearchPlan, DevelopmentPlan,
    ClockEntry, RepeatedTimer,
}

public enum LegacyRemovalReason
{
    /// <summary>A contribution reference P10-05 omitted (D1).</summary>
    Unresolved,
    /// <summary>The ID is installed, but the port cannot take its definition in this role (revalidation).</summary>
    Incompatible,
    /// <summary>Not in the world: still reachable from a timer or a market (MODEL-F05, MODEL-F08).</summary>
    Detached,
    /// <summary>A placed construction site without a completion (MODEL-F05): it could only remove its voxels.</summary>
    NoCompletion,
    /// <summary>P10-04 omitted the object: a CLR type the port does not know.</summary>
    UnknownPlacedType,
    /// <summary>P10-04 omitted the object: a source-derived type with other members.</summary>
    UnexpectedLayout,
    /// <summary>Removed because what it depended on was removed (<see cref="LegacyRemoval.CauseId"/>).</summary>
    Cascade,
}

/// <summary>One removed object. <see cref="Rule"/> is the contract family (a primary removal) or the cascade
/// that removed it; <see cref="Contribution"/> the ID that caused a primary removal.</summary>
public sealed record LegacyRemoval(int SourceId, LegacyObjectKind Kind, string TypeName, LegacyRemovalReason Reason, string Rule,
    LegacyLocation? Location, string? Contribution, int? CauseId, string? Detail);

public enum LegacyAdjustmentKind
{
    /// <summary>A signal was omitted; plain track stays in its voxel (D1).</summary>
    PlainTrack,
    /// <summary>Owned land or road content was omitted; the voxel is owned bare ground (land-ownership).</summary>
    OwnedBareGround,
    /// <summary>Unowned land content was omitted; its fences stay on a fence host (land-ownership).</summary>
    FenceHost,
    /// <summary>The train's or group's controller was removed; it takes ExAV's constructor default (CASCADE-F02).</summary>
    DefaultController,
    /// <summary>The platform's station was removed; the platform stays without a station.</summary>
    HostCleared,
    /// <summary>A listener lost removed stations (station-listeners).</summary>
    StationsDropped,
    /// <summary>A holder kept, its listener removed.</summary>
    ListenerCleared,
    /// <summary>A search plan's selected plan was dropped; development searches again (land-plans).</summary>
    PlanCleared,
    /// <summary>A 0.4 listener's reach was taken from its creator (MODEL-F01, CASCADE-F03).</summary>
    ListenerReach,
    /// <summary>Bank instruments were removed; the totals are recomputed by the port's bank (CASCADE-F04).</summary>
    BankTotalsStale,
}

public sealed record LegacyAdjustment(int SourceId, LegacyAdjustmentKind Kind, LegacyLocation? Location, string Detail);

/// <summary>A reference changed to another contribution, because it was unresolved or incompatible: a departure bell
/// replaced by the default bell (D1), or something an opt-in substitution replaced (<see cref="Kind"/> is set).</summary>
public sealed record LegacySubstitution(int HolderId, string Family, string Id, string TargetId, LegacyRemovalReason Reason)
{
    /// <summary>What was replaced; null for a bell.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public LegacyObjectKind? Kind { get; init; }
    /// <summary>The train of a car, or the structure of a half.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PartOf { get; init; }
    /// <summary>The substitute's own name, for a plugin the hints do not name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TargetName { get; init; }
}

/// <summary>A holder whose installed definition does not fit (the report's "incompatible definition").</summary>
public sealed record LegacyIncompatibility(int HolderId, string Family, string Id, string Detail);

public sealed record LegacyInvariantViolation(string Code, int? SourceId, string Detail);

/// <summary>The result of P10-06: the importable world and everything removed, adjusted or substituted on
/// the way, with the invariant violations of the result (none for a valid import).</summary>
public sealed class LegacyImportPlan
{
    /// <summary>The world with only importable objects. Lists keep the model's order.</summary>
    public required LegacyWorldModel World { get; init; }
    /// <summary>In source ID order, then kind.</summary>
    public required IReadOnlyList<LegacyRemoval> Removals { get; init; }
    public required IReadOnlyList<LegacyAdjustment> Adjustments { get; init; }
    public required IReadOnlyList<LegacySubstitution> Substitutions { get; init; }
    public required IReadOnlyList<LegacyIncompatibility> Incompatible { get; init; }
    /// <summary>Kept clock entries whose (declaring type, method) no sample or review covers, for the report.</summary>
    public required IReadOnlyList<LegacyClockEntry> Unreviewed { get; init; }
    public required IReadOnlyList<LegacyInvariantViolation> Violations { get; init; }

    public bool Valid => Violations.Count == 0;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(), new PackedBytes(), new PackedFloats() },
    };

    /// <summary>The plan as canonical JSON: the same input gives the same bytes. Byte and float arrays
    /// (ground levels, land value) are written as base64 of their little-endian values.</summary>
    public byte[] CanonicalBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    public string Digest() => Convert.ToHexStringLower(SHA256.HashData(CanonicalBytes()));

    private sealed class PackedBytes : JsonConverter<IReadOnlyList<byte>>
    {
        public override IReadOnlyList<byte> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetBytesFromBase64();
        public override void Write(Utf8JsonWriter writer, IReadOnlyList<byte> value, JsonSerializerOptions options) => writer.WriteBase64StringValue(value.ToArray());
    }

    private sealed class PackedFloats : JsonConverter<IReadOnlyList<float>>
    {
        public override IReadOnlyList<float> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var bytes = reader.GetBytesFromBase64();
            var result = new float[bytes.Length / 4];
            for (var i = 0; i < result.Length; i++) result[i] = BitConverter.ToSingle(bytes, i * 4);
            return result;
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlyList<float> value, JsonSerializerOptions options)
        {
            var bytes = new byte[value.Count * 4];
            for (var i = 0; i < value.Count; i++) System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4), value[i]);
            writer.WriteBase64StringValue(bytes);
        }
    }
}

public static class LegacyImportCascade
{
    // Rules beyond the contract's families and cascades (doc/parity/legacy-import-cascade.json).
    public const string DetachedObjects = "detached-objects";
    public const string OwnerVoxels = "owner-voxels";
    public const string ClockTargets = "clock-targets";
    public const string StationDependants = "station-dependants";
    public const string Population = "population";
    public const string ControllerFallback = "controller-fallback";
    public const string UnknownPlacedType = "unknown-placed-type";

    private const string TreeFamily = "plugin-land";
    private const string SingleRailRoad = "freetrain.world.rail.SingleRailRoad";
    private const string LandPropertyType = "freetrain.world.land.LandPropertyVoxel";

    /// <param name="substitutes">What to replace instead of removing it (opt-in); null for nothing.</param>
    public static LegacyImportPlan Apply(LegacyWorldModel model, LegacyResolution resolution, LegacyPortDefinitions definitions,
        LegacySubstitutes? substitutes = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(definitions);
        return new Cascade(model, resolution, definitions, substitutes).Run();
    }

    private sealed class Cascade(LegacyWorldModel model, LegacyResolution resolution, LegacyPortDefinitions definitions, LegacySubstitutes? substitutes)
    {
        private readonly Dictionary<(int Holder, string Slot), LegacyReferenceOutcome> slots =
            resolution.Outcomes.ToDictionary(o => (o.Reference.HolderId, o.Reference.Slot));
        private readonly Dictionary<int, LegacyResolvedId> populations = resolution.Populations.ToDictionary(p => p.ListenerId, p => p.Resolution);
        private readonly Dictionary<int, LegacyVoxelEntry> voxelById = model.Voxels.ToDictionary(v => v.SourceId);
        private readonly ILookup<int, LegacyVoxelEntry> voxelsByOwner = model.Voxels.Where(v => v.OwnerId is not null).ToLookup(v => v.OwnerId!.Value);

        private readonly HashSet<int> removed = new();
        private readonly HashSet<(int, string)> cleared = new();
        private readonly Dictionary<(int, string), string> substituted = new();
        private readonly List<LegacyRemoval> removals = new();
        private readonly List<LegacyAdjustment> adjustments = new();
        private readonly List<LegacySubstitution> substitutions = new();
        private readonly List<LegacyIncompatibility> incompatible = new();

        private void Remove(int id, LegacyObjectKind kind, string type, LegacyRemovalReason reason, string rule, LegacyLocation? location,
            string? contribution = null, int? cause = null, string? detail = null)
        {
            if (removed.Add(id)) removals.Add(new(id, kind, type, reason, rule, location, contribution, cause, detail));
        }

        private void Adjust(int id, LegacyAdjustmentKind kind, LegacyLocation? location, string detail) => adjustments.Add(new(id, kind, location, detail));

        private readonly record struct Fault(LegacyRemovalReason Reason, string Id, string Family, string? Detail);

        /// <summary>Whether the holder's reference in <paramref name="slot"/> blocks it: unresolved, or resolved
        /// but rejected by <paramref name="revalidate"/> (a detail string, null when it fits). No reference: no fault.</summary>
        private Fault? Check(int holder, string slot, Func<LegacyResolvedId, string?> revalidate)
        {
            if (!slots.TryGetValue((holder, slot), out var outcome)) return null;
            var r = outcome.Resolution;
            if (!r.Kept) return new(LegacyRemovalReason.Unresolved, r.Id, outcome.Reference.Family, null);
            var detail = revalidate(r);
            if (detail is null) return null;
            incompatible.Add(new(holder, outcome.Reference.Family, r.Id, detail));
            return new(LegacyRemovalReason.Incompatible, r.Id, outcome.Reference.Family, detail);
        }

        // ---------------------------------------------------------------------------- opt-in substitution

        /// <summary>The matcher when the import may replace objects.</summary>
        private readonly LegacySubstitutes? objects = substitutes is { Options.Objects: true } ? substitutes : null;
        /// <summary>Voxels of a replaced building that its smaller substitute does not fill.</summary>
        private readonly HashSet<int> trimmed = new();
        /// <summary>The population of replaced holders: by holder and old ID for half-tile buildings, whose halves each
        /// have one, else by holder alone.</summary>
        private readonly Dictionary<(int Holder, string? Population), LegacySubstitute> populated = new();

        private void Replace(int holder, LegacyObjectKind kind, string target, string targetName, int? partOf, params string[] names)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in names)
            {
                if (!slots.TryGetValue((holder, slot), out var o)) continue;
                substituted[(holder, slot)] = target;
                if (seen.Add(o.Reference.Id))
                    substitutions.Add(new(holder, o.Reference.Family, o.Reference.Id, target, o.Resolution.Kept ? LegacyRemovalReason.Incompatible : LegacyRemovalReason.Unresolved)
                        { Kind = kind, PartOf = partOf, TargetName = targetName });
            }
        }

        /// <summary>The voxels of an object that a smaller one from the same base location fills, or null if some are
        /// missing. The others leave the world.</summary>
        private int[]? Trim(IEnumerable<int> voxelIds, LegacyLocation corner, LegacyBuildingSubstitute b)
        {
            var filled = voxelIds.ToLookup(id => voxelById.TryGetValue(id, out var v) &&
                v.Location.X >= corner.X && v.Location.X < corner.X + b.SizeX && v.Location.Y >= corner.Y && v.Location.Y < corner.Y + b.SizeY &&
                v.Location.Z >= corner.Z && v.Location.Z < corner.Z + b.Height);
            var kept = filled[true].ToArray();
            if (kept.Length != b.SizeX * b.SizeY * b.Height) return null;
            trimmed.UnionWith(filled[false]);
            return kept;
        }

        // ---------------------------------------------------------------------------- geometry

        private readonly record struct Box(LegacyLocation Corner, int X, int Y, int Z, int Count)
        {
            public int Volume => X * Y * Z;
            public override string ToString() => $"{X}×{Y}×{Z}";
        }

        private Box? Extent(IEnumerable<int> voxelIds)
        {
            var locations = voxelIds.Select(id => voxelById.TryGetValue(id, out var v) ? v.Location : (LegacyLocation?)null).OfType<LegacyLocation>().ToArray();
            if (locations.Length == 0) return null;
            int x0 = locations.Min(l => l.X), y0 = locations.Min(l => l.Y), z0 = locations.Min(l => l.Z);
            return new(new(x0, y0, z0), locations.Max(l => l.X) - x0 + 1, locations.Max(l => l.Y) - y0 + 1, locations.Max(l => l.Z) - z0 + 1, locations.Length);
        }

        /// <summary>A kept object must fill exactly its definition's box, anchored at its base location.</summary>
        private static string? Footprint(Box? box, LegacyLocation baseLocation, int x, int y, int z)
        {
            if (box is not { } b) return "no voxels in the world";
            if ((b.X, b.Y, b.Z) != (x, y, z)) return $"footprint {b} differs from the definition's {x}×{y}×{z}";
            if (b.Count != b.Volume) return $"footprint {b} has {b.Count} of {b.Volume} voxels";
            if (b.Corner != baseLocation) return $"footprint corner {b.Corner} differs from the base location {baseLocation}";
            return null;
        }

        // ---------------------------------------------------------------------------- run

        public LegacyImportPlan Run()
        {
            foreach (var o in model.Omissions)
                Remove(o.SourceId, LegacyObjectKind.PlacedObject, o.TypeName,
                    o.Reason == LegacyOmissionReason.UnknownPlacedType ? LegacyRemovalReason.UnknownPlacedType : LegacyRemovalReason.UnexpectedLayout,
                    UnknownPlacedType, o.Location, detail: o.Where);

            var stations = Stations();
            var structures = Structures();
            var sites = Sites();
            var platforms = Platforms();
            var (land, property, fenceHosts) = Land();
            var traffic = Traffic(property);
            var (trains, controllers) = Fleet();
            var keptControllers = controllers.Select(c => c.SourceId).ToHashSet();
            var (histories, account, bank) = Accounts();
            var development = Development();
            var subsidiaries = Subsidiaries();
            var listeners = Listeners(structures);

            // Station listener sets and platform hosts follow the removals above.
            var keptListeners = listeners.Select(l => l.SourceId).ToHashSet();
            stations = stations.Select(s => s with
            {
                ListenerIds = s.ListenerIds.Where(keptListeners.Contains).ToArray(),
                SpecialListenerIds = s.SpecialListenerIds?.Where(keptListeners.Contains).ToArray(),
            }).ToList();
            platforms = Hosts(platforms, stations);
            structures = structures.Select(s =>
            {
                if (s.ListenerId is int l && !keptListeners.Contains(l)) { Adjust(s.SourceId, LegacyAdjustmentKind.ListenerCleared, s.BaseLocation, $"listener {l} removed"); s = s with { ListenerId = null }; }
                if (s.SubsidiaryId is int sub && removed.Contains(sub)) s = s with { SubsidiaryId = null };
                if (s.Stadium is { } st && st.SpecialListenerId is int sl && !keptListeners.Contains(sl)) s = s with { Stadium = st with { SpecialListenerId = null } };
                return s;
            }).ToList();
            land = land.Select(v =>
            {
                if (v.ListenerId is not int l || keptListeners.Contains(l)) return v;
                Adjust(v.SourceId, LegacyAdjustmentKind.ListenerCleared, v.Location, $"listener {l} removed");
                return v with { ListenerId = null };
            }).ToList();
            var keptSubsidiaries = subsidiaries.Select(s => s.SourceId).ToHashSet();
            var markets = model.SubsidiaryMarkets.Select(m => m with { OnSaleIds = m.OnSaleIds.Where(keptSubsidiaries.Contains).ToArray() }).ToList();

            var (voxels, derived) = Voxels(traffic);
            var clock = Clock(trains, subsidiaries, voxels, stations, platforms);

            var world = new LegacyWorldModel
            {
                Profile = model.Profile,
                Name = model.Name,
                Size = model.Size,
                WaterLevel = model.WaterLevel,
                GroundLevels = model.GroundLevels,
                Clock = clock,
                Voxels = voxels,
                Mountains = Mountains(),
                Terraces = model.Terraces.Select(t => t with { Fences = Fences(t.SourceId, t.Fences, t.Location) }).ToArray(),
                Traffic = traffic,
                DerivedVoxels = derived,
                Land = land,
                LandProperty = property,
                Platforms = platforms,
                Stations = stations,
                Listeners = listeners,
                Structures = structures,
                ConstructionSites = sites,
                Subsidiaries = subsidiaries,
                Trains = trains,
                TrainGroups = Groups(keptControllers),
                RootTrainGroupId = model.RootTrainGroupId,
                TrainControllers = controllers,
                Development = development,
                LandValue = model.LandValue,
                Account = account,
                Histories = histories,
                SubsidiaryMarkets = markets,
                Bank = bank,
                StockMarket = model.StockMarket,
                SpeedLimit = model.SpeedLimit,
                SignalLinks = model.SignalLinks,
                Contributions = Contributions(),
                Omissions = [],
                Dropped = model.Dropped,
                Defaults = model.Defaults,
                ContinuationLimits = model.ContinuationLimits,
                FenceHosts = fenceHosts,
            };

            var violations = LegacyWorldValidator.Validate(world).ToList();
            // Every reference left in the world resolves, or names a substitute.
            foreach (var r in world.Contributions)
                if (r.Id != LegacyContributionResolver.DefaultBellId && !substituted.ContainsKey((r.HolderId, r.Slot)) && !(slots.TryGetValue((r.HolderId, r.Slot), out var o) && o.Resolution.Kept))
                    violations.Add(new("unresolvedReference", r.HolderId, $"{r.HolderType}.{r.Slot} {r.Id}"));

            return new LegacyImportPlan
            {
                World = world,
                Removals = removals.OrderBy(r => r.SourceId).ThenBy(r => r.Kind).ToArray(),
                Adjustments = adjustments.OrderBy(a => a.SourceId).ThenBy(a => a.Kind).ToArray(),
                Substitutions = substitutions.OrderBy(s => s.HolderId).ToArray(),
                Incompatible = incompatible.OrderBy(i => i.HolderId).ThenBy(i => i.Id, StringComparer.Ordinal).ToArray(),
                Unreviewed = clock.Entries.Where(e => e.Kind == LegacyClockHandlerKind.Unreviewed).ToArray(),
                Violations = violations,
            };
        }

        // ---------------------------------------------------------------------------- stations and platforms

        private List<LegacyStation> Stations()
        {
            var kept = new List<LegacyStation>();
            foreach (var s in model.Stations)
            {
                if (s.Detached)
                {
                    Remove(s.SourceId, LegacyObjectKind.Station, s.TypeName, LegacyRemovalReason.Detached, DetachedObjects, s.BaseLocation, s.Contribution,
                        detail: "not in World.stations' voxels (MODEL-F08)");
                    continue;
                }
                string? Fit(LegacyResolvedId r) => definitions.Station(r) is not { } d ? "no port station definition"
                    : Footprint(Extent(voxelsByOwner[s.SourceId].Select(v => v.SourceId)), s.BaseLocation, d.SizeX, d.SizeY, d.Height);
                if ((Check(s.SourceId, "type", Fit) ?? Check(s.SourceId, "Structure.type", Fit)) is { } f)
                {
                    var own = voxelsByOwner[s.SourceId].Select(v => v.SourceId).ToArray();
                    if (Extent(own) is { } box && objects?.Station(f.Id, box.X, box.Y, box.Z) is { } b && Trim(own, s.BaseLocation, b) is not null)
                    {
                        Replace(s.SourceId, LegacyObjectKind.Station, b.Id, b.Name, null, "type", "Structure.type");
                        kept.Add(s with { Contribution = b.Id, StructureContribution = s.StructureContribution is null ? null : b.Id });
                        continue;
                    }
                    Remove(s.SourceId, LegacyObjectKind.Station, s.TypeName, f.Reason, f.Family, s.BaseLocation, f.Id, detail: f.Detail);
                    continue;
                }
                kept.Add(s);
            }
            // An omitted station: its search plan goes (station-dependants); its voxels and timers follow below.
            return kept;
        }

        private List<LegacyPlatform> Platforms()
        {
            var kept = new List<LegacyPlatform>();
            foreach (var p in model.Platforms)
            {
                if (p.Detached)
                {
                    Remove(p.SourceId, LegacyObjectKind.Platform, p.TypeName, LegacyRemovalReason.Detached, DetachedObjects, p.Location,
                        detail: "no lane or voxel in the world (MODEL-F08)");
                    continue;
                }
                kept.Add(Bell(p));
            }
            return kept;
        }

        /// <summary>CASCADE-F05: a platform's host is a station or another platform. When a host goes, ExAV's
        /// <c>Platform.host</c> setter disconnects every node below it (<c>onHostDisconnected</c>), and a host is
        /// only taken when its chain reaches a station. A kept platform keeps its host only if the chain of kept
        /// platforms reaches a kept station.</summary>
        private List<LegacyPlatform> Hosts(List<LegacyPlatform> platforms, List<LegacyStation> stations)
        {
            var keptStations = stations.Select(s => s.SourceId).ToHashSet();
            var byId = platforms.ToDictionary(p => p.SourceId);
            bool Reaches(LegacyPlatform p)
            {
                var host = p.HostId;
                for (var depth = 0; depth <= byId.Count; depth++)
                {
                    if (host is not int h) return false;
                    if (keptStations.Contains(h)) return true;
                    if (!byId.TryGetValue(h, out var next)) return false;
                    host = next.HostId;
                }
                return false;
            }
            return platforms.Select(p =>
            {
                if (p.HostId is not int host || Reaches(p)) return p;
                Adjust(p.SourceId, LegacyAdjustmentKind.HostCleared, p.Location,
                    removed.Contains(host) ? $"host {host} removed" : $"host {host} does not reach a kept station");
                return p with { HostId = null };
            }).ToList();
        }

        /// <summary>D1: an unresolved bell, or one the port does not bind, becomes the default bell when the
        /// port binds it; otherwise the platform keeps no bell.</summary>
        private LegacyPlatform Bell(LegacyPlatform p)
        {
            if (!slots.TryGetValue((p.SourceId, "bellSound"), out var outcome)) return p;
            var r = outcome.Resolution;
            var installed = r.Tier is LegacyResolutionTier.Exact or LegacyResolutionTier.Generated;
            if (installed && definitions.Bell(r)) return p;
            var reason = installed ? LegacyRemovalReason.Incompatible : LegacyRemovalReason.Unresolved;
            if (installed) incompatible.Add(new(p.SourceId, outcome.Reference.Family, r.Id, "no port departure bell"));
            // The resolver's DefaultBell tier already targets the default bell; an installed but unbound bell takes it here.
            if (r.Tier == LegacyResolutionTier.DefaultBell && definitions.Bell(r) || installed && definitions.DefaultBell)
            {
                substitutions.Add(new(p.SourceId, outcome.Reference.Family, r.Id, LegacyContributionResolver.DefaultBellId, reason));
                substituted[(p.SourceId, "bellSound")] = LegacyContributionResolver.DefaultBellId;
                return p with { BellContribution = LegacyContributionResolver.DefaultBellId };
            }
            cleared.Add((p.SourceId, "bellSound"));
            removals.Add(new(p.SourceId, LegacyObjectKind.Bell, p.TypeName, reason, outcome.Reference.Family, p.Location, r.Id, null,
                "no default bell is bound: the platform keeps no bell"));
            return p with { BellContribution = null };
        }

        // ---------------------------------------------------------------------------- structures and sites

        private List<LegacyStructure> Structures()
        {
            var kept = new List<LegacyStructure>();
            foreach (var s in model.Structures)
            {
                if (s.Detached)
                    Remove(s.SourceId, LegacyObjectKind.Structure, s.TypeName, LegacyRemovalReason.Detached, DetachedObjects, s.BaseLocation, s.Contribution,
                        detail: "no voxel in the world (MODEL-F08)");
                else if (StructureFault(s) is { } f)
                {
                    if (Substitute(s, f.Id) is { } substitute)
                    {
                        kept.Add(substitute);
                        continue;
                    }
                    Remove(s.SourceId, LegacyObjectKind.Structure, s.TypeName, f.Reason, f.Family, s.BaseLocation, f.Id, detail: f.Detail);
                }
                else
                {
                    kept.Add(s);
                    continue;
                }
                foreach (var part in new[] { s.Fore, s.Back }.OfType<LegacyHalfVoxelPart>()) removed.Add(part.SourceId);
                // structure-dependants: population (listener), subsidiary and special listener; voxels and timers follow below.
                if (s.ListenerId is int l)
                    Remove(l, LegacyObjectKind.Listener, "freetrain.world.structs.StationListenerImpl", LegacyRemovalReason.Cascade, "structure-dependants", s.BaseLocation, cause: s.SourceId);
                if (s.Stadium?.SpecialListenerId is int sl)
                    Remove(sl, LegacyObjectKind.Listener, "freetrain.world.structs.SpecialStationListenerImpl", LegacyRemovalReason.Cascade, "structure-dependants", s.BaseLocation, cause: s.SourceId);
            }
            return kept;
        }

        /// <summary>The structure with a similar definition, or null. A stadium has a club and games of its own, so
        /// nothing stands in for it.</summary>
        private LegacyStructure? Substitute(LegacyStructure s, string id)
        {
            if (objects is null || Extent(s.VoxelIds) is not { } box) return null;
            switch (s.Kind)
            {
                case LegacyStructureKind.Stadium:
                    return null;
                case LegacyStructureKind.HalfVoxel:
                    if (Footprint(box, s.BaseLocation, 1, 1, 1) is not null) return null;
                    bool Fits(LegacyHalfVoxelPart p) => slots.TryGetValue((p.SourceId, "contrib"), out var o) && o.Resolution.Kept &&
                        definitions.Structure(o.Resolution) is { Kind: CityStructureKind.Half };
                    // hv.PlaceSide: fore = 0, back = 1 (as LegacyPortWorldBuilder.Half).
                    var parts = new[] { s.Fore, s.Back }.OfType<LegacyHalfVoxelPart>().Where(p => !Fits(p))
                        .Select(p => (Part: p, New: p.Contribution is { } c ? objects.Half(c, p.FrontFace.Index, p.PlaceSide == 0 ? 0 : 1) : null)).ToArray();
                    if (parts.Any(p => p.New is null)) return null;
                    foreach (var (part, half) in parts)
                    {
                        Replace(part.SourceId, LegacyObjectKind.Structure, half!.Id, half.Name, s.SourceId, "contrib");
                        populated[(s.SourceId, part.Contribution)] = half;
                    }
                    LegacyHalfVoxelPart? New(LegacyHalfVoxelPart? p) =>
                        p is null ? null : parts.FirstOrDefault(x => x.Part.SourceId == p.SourceId).New is { } half ? p with { Contribution = half.Id } : p;
                    return s with { Fore = New(s.Fore), Back = New(s.Back) };
                default:
                    var railSide = s.Kind == LegacyStructureKind.RailStationary;
                    if ((railSide ? objects.RailSide(id, box.X, box.Y, box.Z) : objects.Building(id, box.X, box.Y, box.Z, s.ListenerId is not null)) is not { } b ||
                        Trim(s.VoxelIds, s.BaseLocation, b) is not { } voxels) return null;
                    Replace(s.SourceId, LegacyObjectKind.Structure, b.Id, b.Name, null, "type", "Structure.type");
                    populated[(s.SourceId, null)] = b;
                    return s with
                    {
                        Kind = railSide ? s.Kind : b.Kind == CityStructureKind.Variable ? LegacyStructureKind.VarHeightBuilding : LegacyStructureKind.Commercial,
                        Contribution = b.Id,
                        StructureContribution = s.StructureContribution is null ? null : b.Id,
                        Height = b.Kind == CityStructureKind.Variable ? b.Height : null,
                        VoxelIds = voxels,
                    };
            }
        }

        private Fault? StructureFault(LegacyStructure s)
        {
            var box = Extent(s.VoxelIds);
            switch (s.Kind)
            {
                case LegacyStructureKind.HalfVoxel:
                    // A half unresolved: the whole structure goes (no partial object).
                    string? Half(LegacyResolvedId r) => definitions.Structure(r) is { Kind: CityStructureKind.Half }
                        ? Footprint(box, s.BaseLocation, 1, 1, 1) : "no port half-voxel definition";
                    return (s.Fore is { } fore ? Check(fore.SourceId, "contrib", Half) : null) ?? (s.Back is { } back ? Check(back.SourceId, "contrib", Half) : null);
                case LegacyStructureKind.RailStationary:
                    return Check(s.SourceId, "type", r => definitions.Rail(r, RailwayHandler.Stationary)?.Stationary is { } t
                        ? Footprint(box, s.BaseLocation, t.SizeX, t.SizeY, t.Height) : "no port rail-side structure binding");
                default:
                    var expected = s.Kind switch
                    {
                        LegacyStructureKind.Commercial => CityStructureKind.Fixed,
                        LegacyStructureKind.VarHeightBuilding => CityStructureKind.Variable,
                        _ => CityStructureKind.Stadium,
                    };
                    string? City(LegacyResolvedId r)
                    {
                        if (definitions.Structure(r) is not { } d || d.Kind != expected) return $"no port {expected.ToString().ToLowerInvariant()} structure definition";
                        var height = s.Kind == LegacyStructureKind.VarHeightBuilding ? s.Height ?? 0 : d.MinimumHeight;
                        if (height < d.MinimumHeight || height > d.MaximumHeight) return $"height {height} outside {d.MinimumHeight}–{d.MaximumHeight}";
                        return Footprint(box, s.BaseLocation, d.SizeX, d.SizeY, height);
                    }
                    return Check(s.SourceId, "type", City) ?? Check(s.SourceId, "Structure.type", City);
            }
        }

        private List<LegacyConstructionSite> Sites()
        {
            var kept = new List<LegacyConstructionSite>();
            foreach (var s in model.ConstructionSites)
            {
                const string type = "freetrain.world.structs.ConstructionSite";
                if (s.Detached)
                    Remove(s.SourceId, LegacyObjectKind.ConstructionSite, type, LegacyRemovalReason.Detached, DetachedObjects, s.BaseLocation,
                        s.Completion?.Contribution, detail: "no voxel in the world (MODEL-F05, MODEL-F08)");
                else if (s.Completion is null)
                    Remove(s.SourceId, LegacyObjectKind.ConstructionSite, type, LegacyRemovalReason.NoCompletion, "construction-sites", s.BaseLocation,
                        detail: "null completion handler: ExAV would throw on completion (MODEL-F05)");
                else if (SiteFault(s, s.Completion) is { } f)
                {
                    // Each voxel of a site has progress of its own, so the substitute must have the site's size.
                    // A site does not say whether its building will have people; most do.
                    if (objects?.Building(f.Id, s.Size.X, s.Size.Y, s.Size.Z, populated: true, exact: true) is { } b)
                    {
                        Replace(s.Completion.TargetId, LegacyObjectKind.ConstructionSite, b.Id, b.Name, null, "contribution", "contrib");
                        kept.Add(s with { Completion = s.Completion with { Contribution = b.Id, Height = b.Kind == CityStructureKind.Variable ? b.Height : null } });
                        continue;
                    }
                    Remove(s.SourceId, LegacyObjectKind.ConstructionSite, type, f.Reason, f.Family, s.BaseLocation, f.Id, detail: f.Detail);
                }
                else
                {
                    kept.Add(s);
                    continue;
                }
                if (s.Completion is { } completion) removed.Add(completion.TargetId);
            }
            return kept;
        }

        private Fault? SiteFault(LegacyConstructionSite s, LegacyCompletion c)
        {
            var slot = slots.ContainsKey((c.TargetId, "contribution")) ? "contribution" : "contrib";
            return Check(c.TargetId, slot, r =>
            {
                if (definitions.Structure(r) is not { Kind: CityStructureKind.Fixed or CityStructureKind.Variable } d) return "no port fixed or variable-height structure definition";
                var height = d.Kind == CityStructureKind.Variable ? c.Height ?? 0 : d.MinimumHeight;
                if (height < d.MinimumHeight || height > d.MaximumHeight) return $"height {height} outside {d.MinimumHeight}–{d.MaximumHeight}";
                if ((s.Size.X, s.Size.Y, s.Size.Z) != (d.SizeX, d.SizeY, height)) return $"site {s.Size.X}×{s.Size.Y}×{s.Size.Z} differs from the definition's {d.SizeX}×{d.SizeY}×{height}";
                return null;
            });
        }

        // ---------------------------------------------------------------------------- land and traffic

        private (List<LegacyLandVoxel>, List<LegacyLandPropertyVoxel>, List<LegacyFenceHost>) Land()
        {
            var kept = new List<LegacyLandVoxel>();
            var property = model.LandProperty.Select(p => p with { Fences = Fences(p.SourceId, p.Fences, p.Location) }).ToList();
            var hosts = model.FenceHosts.Select(h => h with { Fences = Fences(h.SourceId, h.Fences, h.Location) }).Where(h => h.Fences.Any).ToList();
            foreach (var v in model.Land)
            {
                var fences = Fences(v.SourceId, v.Fences, v.Location);
                var handler = LandHandler(v.Kind);
                var fault = Check(v.SourceId, "contrib", r => definitions.Ground(r)?.Handler == handler ? null : $"no port {handler} land definition");
                if (fault is not { } f)
                {
                    kept.Add(v with { Fences = fences });
                    continue;
                }
                // A creek's pictures join up, so only its own kind could continue it.
                if (v.Kind != LegacyLandKind.Creek && objects?.Ground(f.Id, handler, LastTreeSprite(v.ForestPatterns ?? []), (v.ForestPatterns?.Count ?? 0) / 3) is { } g)
                {
                    Replace(v.SourceId, LegacyObjectKind.Land, g.Id, g.Name, null, "contrib");
                    populated[(v.SourceId, null)] = g;
                    kept.Add(v with { Contribution = g.Id, Fences = fences });
                    continue;
                }
                Remove(v.SourceId, LegacyObjectKind.Land, v.TypeName, f.Reason, f.Family, v.Location, f.Id, detail: f.Detail);
                if (v.ListenerId is int l)
                    Remove(l, LegacyObjectKind.Listener, "freetrain.world.structs.StationListenerImpl", LegacyRemovalReason.Cascade, "land-ownership", v.Location, cause: v.SourceId);
                BareGround(v.SourceId, v.Location, v.Owned, fences, property, hosts, v.TypeName);
            }
            return (kept, property, hosts);
        }

        // ---------------------------------------------------------------------------- terrain

        private LegacyMountainVoxel[] Mountains()
        {
            // One forest gets one substitute, which must do for its densest voxel.
            var needs = model.Mountains.Where(m => m.Trees is not null).GroupBy(m => (m.Trees!.Picture, m.Trees.GroundPicture))
                .ToDictionary(g => g.Key, g => (Trees: g.Max(m => m.Trees!.Patterns.Count / 3), LastSprite: g.Max(m => LastTreeSprite(m.Trees!.Patterns))));
            return model.Mountains.Select(m => m with
            {
                Fences = Fences(m.SourceId, m.Fences, m.Location),
                Trees = m.Trees is { } trees ? Trees(m, trees, needs[(trees.Picture, trees.GroundPicture)]) : null,
            }).ToArray();
        }

        /// <summary>The trees with the installed forest that draws them, else null: the terrain stays without them.</summary>
        private LegacyTrees? Trees(LegacyMountainVoxel m, LegacyTrees trees, (int Trees, int LastSprite) need)
        {
            var forest = trees.Picture is { } picture ? definitions.Forest(picture, trees.GroundPicture) : null;
            var malformed = MalformedTrees(trees.Patterns);
            var detail = malformed ?? (forest is null ? null : trees.Patterns.Count / 3 > 2 * forest.TreeDensity
                ? $"{trees.Patterns.Count / 3} trees on a voxel, the definition permits {2 * forest.TreeDensity}"
                : LastTreeSprite(trees.Patterns) is var last && last >= forest.TreeSpriteCount ? $"tree picture {last}, the definition has {forest.TreeSpriteCount}" : null);
            if (forest is not null && detail is null) return trees with { Contribution = forest.Reference.ContributionId };

            var reason = detail is null ? LegacyRemovalReason.Unresolved : LegacyRemovalReason.Incompatible;
            if (detail is not null && trees.Picture is not null) incompatible.Add(new(m.SourceId, TreeFamily, trees.Picture, detail));
            if (malformed is null && trees.Picture is { } id && objects?.Ground(id, "forest", need.LastSprite, need.Trees) is { } b)
            {
                substitutions.Add(new(m.SourceId, TreeFamily, id, b.Id, reason) { Kind = LegacyObjectKind.Forest, TargetName = b.Name });
                return trees with { Contribution = b.Id };
            }
            // Not Remove(): the terrain voxel itself stays.
            removals.Add(new(m.SourceId, LegacyObjectKind.Forest, "freetrain.world.terrain.MountainVoxel", reason, TreeFamily, m.Location, trees.Picture, null, detail));
            return null;
        }

        /// <summary>Patterns no forest draws (ForestBuilder.createRandomTrees keeps x in 0–30 and y in 0–15), else null.</summary>
        private static string? MalformedTrees(IReadOnlyList<byte> patterns)
        {
            if (patterns.Count % 3 != 0) return "tree patterns are not (dx, dy, sprite) triples";
            for (var i = 0; i < patterns.Count; i += 3)
                if (patterns[i] > 30 || patterns[i + 1] > 15) return $"tree at ({patterns[i]}, {patterns[i + 1]}) is outside its voxel";
            return null;
        }

        /// <summary>The highest tree picture that (dx, dy, sprite) triples use, else -1.</summary>
        private static int LastTreeSprite(IReadOnlyList<byte> patterns) =>
            patterns.Where((_, i) => i % 3 == 2).Select(b => (int)b).DefaultIfEmpty(-1).Max();

        /// <summary>The port ground handler a placed land voxel's contribution must have (CityProfiles).</summary>
        private static string LandHandler(LegacyLandKind kind) => kind switch
        {
            LegacyLandKind.Static => "land-0d",
            LegacyLandKind.Creek => "creek",
            LegacyLandKind.Forest => "forest",
            LegacyLandKind.RiceField => "rice",
            _ => "vinyl",
        };

        /// <summary>land-ownership: an owned voxel stays owned bare ground (LandPropertyVoxel, fences kept); an
        /// unowned one keeps only its fences, on a fence host.</summary>
        private readonly HashSet<int> bareGround = new();
        private readonly HashSet<int> fenceHosted = new();

        private void BareGround(int id, LegacyLocation location, bool owned, LegacyFences fences, List<LegacyLandPropertyVoxel> property,
            List<LegacyFenceHost> hosts, string type)
        {
            if (owned)
            {
                property.Add(new(id, location, fences));
                bareGround.Add(id);
                Adjust(id, LegacyAdjustmentKind.OwnedBareGround, location, $"{type} → owned bare ground");
            }
            else if (fences.Any)
            {
                hosts.Add(new(id, location, fences));
                fenceHosted.Add(id);
                Adjust(id, LegacyAdjustmentKind.FenceHost, location, $"{type} → unowned bare ground keeping its fences");
            }
        }

        private List<LegacyTrafficVoxel> Traffic(List<LegacyLandPropertyVoxel> property)
        {
            var kept = new List<LegacyTrafficVoxel>();
            var hosts = new List<LegacyFenceHost>();
            foreach (var t in model.Traffic)
            {
                var rail = t.Rail;
                if (rail is { Kind: LegacyRailKind.Signal } signal &&
                    Check(signal.SourceId, "type", r => definitions.Signal(r) is null ? "no port signal binding" : null) is { } sf)
                {
                    if (objects?.Signal(sf.Id) is { } b)
                    {
                        Replace(signal.SourceId, LegacyObjectKind.Signal, b.Id, b.Name, null, "type");
                        rail = signal with { SignalContribution = b.Id };
                    }
                    else
                    {
                        // D1: the signal goes, plain track stays.
                        removals.Add(new(signal.SourceId, LegacyObjectKind.Signal, signal.TypeName, sf.Reason, sf.Family, t.Location, sf.Id, null, sf.Detail));
                        cleared.Add((signal.SourceId, "type"));
                        rail = signal with { Kind = LegacyRailKind.Single, TypeName = SingleRailRoad, SignalContribution = null, SignalDirection = null };
                        Adjust(t.SourceId, LegacyAdjustmentKind.PlainTrack, t.Location, $"signal {signal.SourceId} → plain track");
                    }
                }
                var road = t.Road;
                if (road is not null && Check(road.SourceId, "contribution", r => definitions.Road(r) ? null : "no port road definition") is { } rf)
                {
                    if (objects?.Road(rf.Id, road.Style) is { } b)
                    {
                        Replace(road.SourceId, LegacyObjectKind.Road, b.Id, b.Name, null, "contribution");
                        road = road with { Contribution = b.Id };
                    }
                    else
                    {
                        Remove(road.SourceId, LegacyObjectKind.Road, road.TypeName, rf.Reason, rf.Family, t.Location, rf.Id, detail: rf.Detail);
                        road = null;
                    }
                }
                var accessory = t.Accessory;
                if (accessory is not null && AccessoryFault(accessory, t.Road is not null && road is null, road is not null, rail is not null) is { } af)
                {
                    if (af.Reason != LegacyRemovalReason.Cascade && Substitute(accessory, af.Id!) is { } other) accessory = other;
                    else
                    {
                        Remove(accessory.SourceId, LegacyObjectKind.Accessory, accessory.TypeName, af.Reason, af.Rule, t.Location, af.Id,
                            af.Reason == LegacyRemovalReason.Cascade ? t.Road?.SourceId : null, af.Detail);
                        accessory = null;
                    }
                }
                var fences = Fences(t.SourceId, t.Fences, t.Location);
                if (rail is null && road is null && accessory is null)
                {
                    // TrafficVoxel.isOwned is always true (CASCADE-F01): the voxel stays owned bare ground.
                    BareGround(t.SourceId, t.Location, owned: true, fences, property, hosts, "freetrain.world.TrafficVoxel");
                    continue;
                }
                kept.Add(t with { Rail = rail, Road = road, Accessory = accessory, Fences = fences });
            }
            return kept;
        }

        private LegacyAccessory? Substitute(LegacyAccessory a, string id)
        {
            if (objects is null) return null;
            int? color = a.Color;
            LegacySubstitute? b;
            if (a.Kind == LegacyAccessoryKind.ParkedCar)
            {
                if (objects.ParkedCar(id) is not { } parked) return null;
                b = parked.Car;
                if (color is int c) color = Math.Max(0, c) % Math.Max(1, parked.Colors);
            }
            else b = a.Kind == LegacyAccessoryKind.ElectricPole ? objects.Pole(id) : objects.RoadAccessory(id);
            if (b is null) return null;
            Replace(a.SourceId, LegacyObjectKind.Accessory, b.Id, b.Name, null, "contrib");
            return a with { Contribution = b.Id, Color = color };
        }

        private readonly record struct AccessoryFault_(LegacyRemovalReason Reason, string Rule, string? Id, string? Detail);

        private AccessoryFault_? AccessoryFault(LegacyAccessory a, bool roadRemoved, bool hasRoad, bool hasRail)
        {
            Fault? f;
            switch (a.Kind)
            {
                case LegacyAccessoryKind.ElectricPole:
                    f = Check(a.SourceId, "contrib", r => definitions.Rail(r, RailwayHandler.Pole) is null ? "no port electric pole binding" : null);
                    break;
                case LegacyAccessoryKind.RailroadCrossing:
                    // The port derives crossings from track and road; without both there is none.
                    return roadRemoved || !hasRail ? new(LegacyRemovalReason.Cascade, "roads", null, "crossing without its road") : null;
                case LegacyAccessoryKind.ParkedCar:
                    // ExAV keeps a car or road accessory whose road was removed; the port has none without a road.
                    if (!hasRoad) return new(LegacyRemovalReason.Cascade, "roads", a.Contribution, "parked car without its road");
                    f = Check(a.SourceId, "contrib", r => definitions.Rail(r, RailwayHandler.DummyCar) is not { } b ? "no port parked car binding"
                        : a.Color is int c && (c < 0 || c >= b.Colors) ? $"colour {c} outside {b.Colors} colours" : null);
                    break;
                default:
                    if (!hasRoad) return new(LegacyRemovalReason.Cascade, "roads", a.Contribution, "road accessory without its road");
                    f = Check(a.SourceId, "contrib", r => definitions.Rail(r, RailwayHandler.RoadAccessory) is null ? "no port road accessory binding" : null);
                    break;
            }
            return f is { } x ? new(x.Reason, x.Family, x.Id, x.Detail) : null;
        }

        /// <summary>fence-slots: an unresolved or unbound fence clears its slot only.</summary>
        private LegacyFences Fences(int holder, LegacyFences fences, LegacyLocation location)
        {
            if (!fences.Any) return fences;
            string?[]? slotsOut = null;
            for (var i = 0; i < fences.Slots.Count; i++)
            {
                if (fences.Slots[i] is null) continue;
                var slot = $"fence[{i}]";
                if (Check(holder, slot, r => definitions.Fence(r) ? null : "no port fence definition") is not { } f) continue;
                slotsOut ??= fences.Slots.ToArray();
                if (objects?.Fence(f.Id) is { } b)
                {
                    Replace(holder, LegacyObjectKind.Fence, b.Id, b.Name, null, slot);
                    slotsOut[i] = b.Id;
                    continue;
                }
                slotsOut[i] = null;
                cleared.Add((holder, slot));
                removals.Add(new(holder, LegacyObjectKind.Fence, "freetrain.world.Fence", f.Reason, f.Family, location, f.Id, null, $"slot {i}: {f.Detail}".TrimEnd(':', ' ')));
            }
            return slotsOut is null ? fences : fences with { Slots = slotsOut };
        }

        // ---------------------------------------------------------------------------- fleet

        private (List<LegacyTrain>, List<LegacyTrainController>) Fleet()
        {
            var controllers = new List<LegacyTrainController>();
            foreach (var c in model.TrainControllers)
            {
                // The port has no manual controller kind (FleetControllerKind: simple, delegation, timetable).
                // Report manual controllers as incompatible even after org.kohsuke.freetrain.tc.manual is retired.
                if (c.Kind == LegacyControllerKind.Manual)
                {
                    var outcome = slots.GetValueOrDefault((c.SourceId, "parent"));
                    var id = outcome?.Resolution.Id ?? c.Contribution ?? "";
                    var family = outcome?.Reference.Family ?? "manual-controller";
                    const string detail = "no port manual train controller binding";
                    incompatible.Add(new(c.SourceId, family, id, detail));
                    Remove(c.SourceId, LegacyObjectKind.TrainController, c.TypeName, LegacyRemovalReason.Incompatible, family, null, id, detail: detail);
                    continue;
                }
                controllers.Add(c);
            }
            var keptControllers = controllers.Select(c => c.SourceId).ToHashSet();
            var faults = model.Trains.Select(t => (Train: t, Fault: TrainFault(t))).ToArray();
            // Substitutes fill the fleet only up to the port's limits, after the trains that need none.
            var (room, carRoom) = (StockAdmission.MaximumFleetTrains - faults.Count(x => x.Fault is null),
                StockAdmission.MaximumFleetCars - faults.Where(x => x.Fault is null).Sum(x => x.Train.Cars.Count));
            var trains = new List<LegacyTrain>();
            foreach (var (t, fault) in faults)
            {
                var train = t;
                if (fault is { } f)
                {
                    if (room > 0 && t.Cars.Count <= carRoom && Substitute(t, f.Id) is { } other)
                    {
                        train = other;
                        room--;
                        carRoom -= t.Cars.Count;
                    }
                    else
                    {
                        Remove(t.SourceId, LegacyObjectKind.Train, "freetrain.world.rail.Train", f.Reason, f.Family, null, f.Id, detail: f.Detail);
                        foreach (var car in t.Cars) removed.Add(car.SourceId);
                        continue;
                    }
                }
                trains.Add(train with { Controller = Controller(t.SourceId, t.Controller, LegacyControllerKind.Simple, keptControllers) });
            }
            return (trains, controllers);
        }

        private Fault? TrainFault(LegacyTrain t)
        {
            // Unresolved (the train or any car) before incompatible (the formation).
            var fault = Check(t.SourceId, "type", _ => null);
            foreach (var car in t.Cars)
            {
                if (fault is not null) break;
                fault = Check(car.SourceId, "type", _ => null);
            }
            return fault ?? Check(t.SourceId, "type", r => Formation(t, r));
        }

        /// <summary>The train with the cars of a similar type, in its current order (a reversed train is its formation
        /// back to front). Its place, state, passengers and controller stay.</summary>
        private LegacyTrain? Substitute(LegacyTrain t, string id)
        {
            // A car's plugin may be the missing one; the train's own ID says what it was.
            if (slots.TryGetValue((t.SourceId, "type"), out var own)) id = own.Reference.Id;
            if (substitutes is not { Options.Trains: true } || t.Cars.Count == 0 || substitutes.Train(id, t.Cars.Count) is not { } type) return null;
            var cars = type.Create(t.Cars.Count).Cars.Select(c => c.Reference.ContributionId).ToArray();
            if (t.IsReversed) Array.Reverse(cars);
            Replace(t.SourceId, LegacyObjectKind.Train, type.Binding.ContributionId, type.Text.Name, null, "type");
            for (var i = 0; i < cars.Length; i++) Replace(t.Cars[i].SourceId, LegacyObjectKind.Train, cars[i], type.Text.Name, t.SourceId, "type");
            return t with { Contribution = type.Binding.ContributionId, Cars = t.Cars.Select((c, i) => c with { Contribution = cars[i] }).ToArray() };
        }

        /// <summary>A kept train must be a formation its port train type builds: a permitted length whose cars
        /// are, in order, the cars the type composes for it. ExAV's Train.reverse swaps the car array in place and
        /// toggles isReversed (Train.cs:463), so a reversed train must be that formation back to front. The port's
        /// FleetTrain keeps the same current head-to-tail order, so the train itself is left as written.</summary>
        private string? Formation(LegacyTrain t, LegacyResolvedId r)
        {
            if (definitions.Train(r) is not { } type) return "no port train type";
            var length = t.Cars.Count;
            if (!type.PermittedLengths.Contains(length)) return $"{length} cars is not a permitted length of the port train type";
            var expected = type.Create(length).Cars.Select(c => c.Reference.ContributionId).ToArray();
            if (t.IsReversed) Array.Reverse(expected);
            var actual = t.Cars.Select(c => slots.TryGetValue((c.SourceId, "type"), out var o) ? o.Resolution.TargetId : c.Contribution).ToArray();
            return expected.SequenceEqual(actual, StringComparer.Ordinal) ? null
                : $"cars [{string.Join(", ", actual)}] differ from the port's {(t.IsReversed ? "reversed " : "")}{length}-car formation [{string.Join(", ", expected)}]";
        }

        /// <summary>CASCADE-F02: a removed, detached (deleted in FreeTrain/ExAV, leaving trains pointing at it) or
        /// unknown controller falls back to ExAV's constructor default: Train → SimpleTrainControllerImpl,
        /// TrainGroup → DelegationTrainControllerImpl.</summary>
        private LegacyControllerRef? Controller(int holder, LegacyControllerRef? controller, LegacyControllerKind fallback, HashSet<int> keptControllers)
        {
            if (controller is null) return null;
            var gone = controller.Kind == LegacyControllerKind.Unknown ||
                controller.Kind is LegacyControllerKind.Tat or LegacyControllerKind.Manual && (controller.ControllerId is not int id || !keptControllers.Contains(id));
            if (!gone) return controller;
            var reason = controller.Kind != LegacyControllerKind.Unknown && controller.ControllerId is int missing && !removed.Contains(missing)
                ? "not in World.trainControllers" : "removed";
            Adjust(holder, LegacyAdjustmentKind.DefaultController, null, $"controller {controller.ControllerId} {reason} → {fallback.ToString().ToLowerInvariant()}");
            return new(fallback, null);
        }

        private List<LegacyTrainGroup> Groups(HashSet<int> keptControllers) => model.TrainGroups.Select(g => g with
        {
            ItemIds = g.ItemIds.Where(i => !removed.Contains(i)).ToArray(),
            Controller = Controller(g.SourceId, g.Controller, LegacyControllerKind.Delegation, keptControllers),
        }).ToList();

        // ---------------------------------------------------------------------------- economy and development

        private (List<LegacyTransactionHistory>, LegacyAccount, LegacyBank?) Accounts()
        {
            string? Genre(LegacyResolvedId r) => definitions.Genre(r) ? null : "no port accounting genre";
            var histories = new List<LegacyTransactionHistory>();
            foreach (var h in model.Histories)
            {
                if (Check(h.SourceId, "otherObjects", Genre) is { } f)
                {
                    Remove(h.SourceId, LegacyObjectKind.TransactionHistory, "freetrain.world.accounting.TransactionHistory", f.Reason, f.Family, null, f.Id, detail: f.Detail);
                    removed.Add(h.Sales.SourceId);
                    removed.Add(h.Expenditures.SourceId);
                    continue;
                }
                histories.Add(h);
            }
            var debts = new List<LegacyDebt>();
            foreach (var d in model.Account.Debts)
            {
                if (Check(d.SourceId, "genre", Genre) is { } f)
                    Remove(d.SourceId, LegacyObjectKind.Debt, "freetrain.world.accounting.Debt", f.Reason, f.Family, null, f.Id, detail: f.Detail);
                else debts.Add(d);
            }
            var bank = model.Bank;
            if (bank is not null)
            {
                List<LegacyBankInstrument> Keep(IEnumerable<LegacyBankInstrument> list)
                {
                    var result = new List<LegacyBankInstrument>();
                    foreach (var i in list)
                        if (Check(i.SourceId, "genre", Genre) is { } f)
                            Remove(i.SourceId, LegacyObjectKind.BankInstrument, i.TypeName, f.Reason, f.Family, null, f.Id, detail: f.Detail);
                        else result.Add(i);
                    return result;
                }
                var loans = Keep(bank.Loans);
                var deposits = Keep(bank.Deposits);
                if (loans.Count != bank.Loans.Count || deposits.Count != bank.Deposits.Count)
                    Adjust(bank.SourceId, LegacyAdjustmentKind.BankTotalsStale, null,
                        $"{bank.Loans.Count - loans.Count} loans and {bank.Deposits.Count - deposits.Count} deposits removed: totals as written ({bank.TotalDebt}, {bank.TotalDeposit}) are recomputed by the port's bank");
                bank = bank with { Loans = loans, Deposits = deposits };
            }
            return (histories, model.Account with { Debts = debts }, bank);
        }

        private LegacyDevelopment Development()
        {
            var plans = new List<LegacySearchPlan>();
            foreach (var p in model.Development.StationPlans)
            {
                if (p.StationId is int station && removed.Contains(station))
                {
                    Remove(p.SourceId, LegacyObjectKind.SearchPlan, "freetrain.world.development.SearchPlan", LegacyRemovalReason.Cascade, StationDependants,
                        null, cause: station);
                    if (p.Plan is { } gone) removed.Add(gone.SourceId);
                    continue;
                }
                if (p.Plan is { } plan && Check(plan.SourceId, "contrib", r => PlanFit(plan, r)) is { } f)
                {
                    Remove(plan.SourceId, LegacyObjectKind.DevelopmentPlan, plan.TypeName, f.Reason, f.Family, plan.Location, f.Id, detail: f.Detail);
                    Adjust(p.SourceId, LegacyAdjustmentKind.PlanCleared, plan.Location, $"plan {plan.SourceId} dropped: development searches again");
                    plans.Add(p with { Plan = null });
                    continue;
                }
                plans.Add(p);
            }
            return model.Development with { StationPlans = plans };
        }

        private string? PlanFit(LegacyPlan plan, LegacyResolvedId r) => plan.TypeName.EndsWith(".LandPlan", StringComparison.Ordinal)
            ? definitions.Ground(r) is { Handler: not ("fence" or "terrain-tool") } ? null : "no port land definition"
            : definitions.Structure(r) is { Kind: CityStructureKind.Fixed or CityStructureKind.Variable } ? null : "no port fixed or variable-height structure definition";

        private List<LegacySubsidiary> Subsidiaries()
        {
            var structureSubsidiaries = model.Structures.Where(s => s.SubsidiaryId is not null)
                .GroupBy(s => s.SubsidiaryId!.Value).ToDictionary(g => g.Key, g => g.First().SourceId);
            var kept = new List<LegacySubsidiary>();
            foreach (var s in model.Subsidiaries)
            {
                // structure-dependants: the subsidiary of a removed (or detached) structure goes with it.
                var owner = s.OwnerId ?? structureSubsidiaries.GetValueOrDefault(s.SourceId);
                if (removed.Contains(owner) || structureSubsidiaries.TryGetValue(s.SourceId, out var holder) && removed.Contains(holder))
                {
                    Remove(s.SourceId, LegacyObjectKind.Subsidiary, "freetrain.world.subsidiaries.SubsidiaryCompany", LegacyRemovalReason.Cascade,
                        "structure-dependants", null, cause: owner);
                    continue;
                }
                kept.Add(s);
            }
            return kept;
        }

        // ---------------------------------------------------------------------------- listeners

        private List<LegacyStationListener> Listeners(List<LegacyStructure> structures)
        {
            var byId = structures.ToDictionary(s => s.SourceId);
            var kept = new List<LegacyStationListener>();
            foreach (var l in model.Listeners)
            {
                if (removed.Contains(l.SourceId)) continue;
                if (l.HolderId is int holder && (removed.Contains(holder) || bareGround.Contains(holder) || fenceHosted.Contains(holder)))
                {
                    Remove(l.SourceId, LegacyObjectKind.Listener, l.Special ? "freetrain.world.structs.SpecialStationListenerImpl" : "freetrain.world.structs.StationListenerImpl",
                        LegacyRemovalReason.Cascade, "structure-dependants", l.Location, cause: holder);
                    continue;
                }
                var listener = l;
                if (!l.Special && l.HolderId is int replaced &&
                    (populated.TryGetValue((replaced, l.Population), out var substitute) || populated.TryGetValue((replaced, null), out substitute)))
                {
                    // The substitute's people replace the original's.
                    if (!substitute.HasPopulation)
                    {
                        Remove(l.SourceId, LegacyObjectKind.Listener, "freetrain.world.structs.StationListenerImpl", LegacyRemovalReason.Cascade,
                            "structure-dependants", l.Location, cause: replaced, detail: "the substitute has no population");
                        continue;
                    }
                    listener = l with { Population = substitute.Id };
                }
                // RESOLVE-F06: population follows its structure; an unresolved one leaves nothing to send.
                else if (populations.TryGetValue(l.SourceId, out var population) && !population.Kept)
                {
                    Remove(l.SourceId, LegacyObjectKind.Listener, "freetrain.world.structs.StationListenerImpl", LegacyRemovalReason.Unresolved, Population,
                        l.Location, population.Id);
                    continue;
                }
                var gone = l.StationIds.Where(removed.Contains).ToArray();
                if (gone.Length > 0)
                {
                    listener = listener with { StationIds = l.StationIds.Where(s => !removed.Contains(s)).ToArray() };
                    Adjust(l.SourceId, LegacyAdjustmentKind.StationsDropped, l.Location, $"stations {string.Join(", ", gone)} removed");
                }
                // MODEL-F01 / CASCADE-F03: a 0.4 listener takes the reach its creator passes. Land (and HVStructure)
                // use the two-argument constructor, (1, 1); PopulatedStructure passes (size.x × size.y, size.z) and
                // VarHeightBuilding (X × Y, height): the kept structure's box, which revalidation proved equals it.
                if (l.Reach != LegacyListenerReach.AsWritten)
                {
                    var (xy, z) = (1, 1);
                    if (l.Reach == LegacyListenerReach.StructureFootprint && l.HolderId is int h && byId.TryGetValue(h, out var s) &&
                        s.Kind != LegacyStructureKind.HalfVoxel && Extent(s.VoxelIds) is { } box)
                        (xy, z) = (box.X * box.Y, box.Z);
                    listener = listener with { XYSize = xy, ZSize = z };
                    Adjust(l.SourceId, LegacyAdjustmentKind.ListenerReach, l.Location, $"{l.Reach}: reach ({xy}, {z})");
                }
                kept.Add(listener);
            }
            return kept;
        }

        // ---------------------------------------------------------------------------- voxels and clock

        private (List<LegacyVoxelEntry>, List<LegacyDerivedVoxel>) Voxels(List<LegacyTrafficVoxel> traffic)
        {
            var keptOwners = new HashSet<int>(model.Stations.Concat<object>(model.Structures).Concat(model.ConstructionSites).Concat(model.Platforms)
                .Select(o => o switch
                {
                    LegacyStation s => s.SourceId,
                    LegacyStructure s => s.SourceId,
                    LegacyConstructionSite s => s.SourceId,
                    LegacyPlatform p => p.SourceId,
                    _ => 0,
                }).Where(id => !removed.Contains(id)));
            var railTraffic = traffic.Where(t => t.Rail is not null).Select(t => t.SourceId).ToHashSet();
            var slopeEntities = traffic.Where(t => t.Rail?.SlopeEntityId is not null).Select(t => t.Rail!.SlopeEntityId!.Value).ToHashSet();
            bool DerivedKept(LegacyVoxelKind kind, int owner) => kind == LegacyVoxelKind.BridgePier && railTraffic.Contains(owner) || slopeEntities.Contains(owner);

            var voxels = new List<LegacyVoxelEntry>();
            foreach (var v in model.Voxels)
            {
                if (removed.Contains(v.SourceId) && !bareGround.Contains(v.SourceId)) continue;
                if (fenceHosted.Contains(v.SourceId) || trimmed.Contains(v.SourceId)) continue;
                if (bareGround.Contains(v.SourceId))
                {
                    voxels.Add(v with { Kind = LegacyVoxelKind.LandProperty, TypeName = LandPropertyType, OwnerId = null });
                    continue;
                }
                switch (v.Kind)
                {
                    case LegacyVoxelKind.Structure or LegacyVoxelKind.FatPlatform or LegacyVoxelKind.ConstructionSite or LegacyVoxelKind.HalfVoxel
                        when v.OwnerId is int owner && !keptOwners.Contains(owner):
                        Remove(v.SourceId, LegacyObjectKind.Voxel, v.TypeName, LegacyRemovalReason.Cascade, OwnerVoxels, v.Location, cause: owner);
                        continue;
                    case LegacyVoxelKind.BridgePier or LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport
                        when v.OwnerId is int owner && !DerivedKept(v.Kind, owner):
                        Remove(v.SourceId, LegacyObjectKind.DerivedVoxel, v.TypeName, LegacyRemovalReason.Cascade, OwnerVoxels, v.Location, cause: owner);
                        continue;
                }
                voxels.Add(v);
            }
            var derived = model.DerivedVoxels.Where(d => !removed.Contains(d.SourceId))
                .Select(d => d with { Fences = Fences(d.SourceId, d.Fences, d.Location) }).ToList();
            return (voxels, derived);
        }

        private LegacyClock Clock(List<LegacyTrain> trains, List<LegacySubsidiary> subsidiaries, List<LegacyVoxelEntry> voxels,
            List<LegacyStation> stations, List<LegacyPlatform> platforms)
        {
            var keptTrains = trains.Select(t => t.SourceId).ToHashSet();
            var keptSubsidiaries = subsidiaries.Select(s => s.SourceId).ToHashSet();
            var siteVoxels = voxels.Where(v => v.Kind == LegacyVoxelKind.ConstructionSite).Select(v => v.SourceId).ToHashSet();
            var keptStations = stations.Select(s => s.SourceId).ToHashSet();
            var keptPlatforms = platforms.Select(p => p.SourceId).ToHashSet();

            // A reviewed handler needs its target kept; any other target must not have been removed.
            bool TargetKept(LegacyHandler h)
            {
                if (h.TargetId is not int target) return true;
                return (h.DeclaringType, h.Method) switch
                {
                    ("freetrain.world.rail.Train", "clockHandler") => keptTrains.Contains(target),
                    ("freetrain.world.structs.ConstructionSite+VoxelImpl", "clockHandler") => siteVoxels.Contains(target),
                    ("freetrain.world.subsidiaries.SubsidiaryCompany", "clockHandler") => keptSubsidiaries.Contains(target),
                    ("freetrain.world.rail.Station", _) => keptStations.Contains(target),
                    ("freetrain.world.rail.Platform", _) => keptPlatforms.Contains(target),
                    _ => !removed.Contains(target),
                };
            }

            var timers = new List<LegacyRepeatedTimer>();
            foreach (var t in model.Clock.RepeatedTimers)
            {
                if (TargetKept(t.Handler)) timers.Add(t);
                else Remove(t.SourceId, LegacyObjectKind.RepeatedTimer, $"{t.Handler.DeclaringType}.{t.Handler.Method}", Reason(t.Handler.TargetId),
                    ClockTargets, null, cause: t.Handler.TargetId, detail: $"every {t.IntervalMinutes} minutes");
            }
            var keptTimers = timers.Select(t => t.SourceId).ToHashSet();
            var entries = new List<LegacyClockEntry>();
            foreach (var e in model.Clock.Entries)
            {
                var keep = e.Kind == LegacyClockHandlerKind.Repeated ? e.RepeatedTimerId is int timer && keptTimers.Contains(timer) : TargetKept(e.Handler);
                if (keep) entries.Add(e);
                else
                {
                    var target = e.Kind == LegacyClockHandlerKind.Repeated ? model.Clock.RepeatedTimers.FirstOrDefault(t => t.SourceId == e.RepeatedTimerId)?.Handler : e.Handler;
                    Remove(e.SourceId, LegacyObjectKind.ClockEntry, target is null ? e.Handler.DeclaringType : $"{target.DeclaringType}.{target.Method}",
                        Reason(target?.TargetId), ClockTargets, null, cause: target?.TargetId, detail: $"due {e.Due.Minutes}, insertion {e.InsertionId}");
                }
            }
            return model.Clock with { Entries = entries, RepeatedTimers = timers };

            // A timer whose target was never in the model at all (the 0.4 site voxel) is detached.
            LegacyRemovalReason Reason(int? target) => target is int id && removed.Contains(id) ? LegacyRemovalReason.Cascade : LegacyRemovalReason.Detached;
        }

        /// <summary>The references left: a removed holder's go; bare ground keeps only its fence slots; cleared
        /// slots go; a substituted reference names its substitute.</summary>
        private IReadOnlyList<LegacyContributionReference> Contributions() => model.Contributions
            .Where(r => !cleared.Contains((r.HolderId, r.Slot)))
            .Where(r => bareGround.Contains(r.HolderId) || fenceHosted.Contains(r.HolderId)
                ? r.Slot.StartsWith("fence[", StringComparison.Ordinal)
                : !removed.Contains(r.HolderId))
            .Select(r => substituted.TryGetValue((r.HolderId, r.Slot), out var id) ? r with { Id = id } : r)
            .ToArray();
    }
}
