using System.Collections.Immutable;
using System.Text.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

public static class MixedWire
{
    private static readonly JsonSerializerOptions Json = WireJson.CreateOptions();
    // Everything mixed except the three city heat buffers. Heat never enters the live
    // wire or a delta, and its size follows the map alone, so it is bounded by
    // HeatUpperBound within the whole state limit instead of being serialized on every
    // command (a heated 1500x1090 field reaches ~70 MiB of JSON numbers). Transitions
    // still enforce the full delta cap.
    internal const int MaximumMixedBytes = 16 * 1024 * 1024;
    // Longest System.Text.Json Single ("-1.23456789E-38") plus its separator. The
    // compact save form (HeatCodec) is always shorter, so one bound covers saves and
    // full snapshots.
    private const int MaximumHeatNumberBytes = 16;
    // Inclusive: exactly MaximumMixedBytes is admitted.
    internal static void CheckMixed(long bytes)
    {
        if (bytes > MaximumMixedBytes) throw new InvalidDataException("saveTooLarge");
    }
    internal static long HeatUpperBound(MixedWorld world) => world.City?.State.Heat is not {} heat ? 0 :
        3 * (checked((long)heat.Q.Length * MaximumHeatNumberBytes) + 2);
    private sealed record ByteCount(long Value);
    private sealed record WorldBytes(long MixedWithoutAccounts, long Railway);
    private sealed record QueueSection([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedQueueRead? Queue);
    private static readonly ConstructionAccountsRead emptyAccounts = new(0, 0, []);
    private static readonly CityHeatRead emptyHeat = new(0, 0, [], [], []);
    private static readonly long emptyAccountBytes = Count(emptyAccounts);
    // Values contain counts only, never exposed mutable wire arrays or worlds.
    private static readonly ConditionalWeakTable<MixedWorld, WorldBytes> worldBytes = new();
    private static readonly ConditionalWeakTable<ConstructionAccounts, ByteCount> accountBytes = new();
    private sealed record RailwayOwners(ImmutableArray<SpatialEntity> Entities);
    private static readonly ConditionalWeakTable<MixedWorld, RailwayOwners> railwayOwners = new();
    private static long Count<T>(T value) => JsonByteCount.Count(value, Json, MaximumMixedBytes);

    private sealed record Publication(MixedRead Mixed, SpatialEntityRead[] Railway, SpatialEntityRead[] Combined);
    private static readonly ConditionalWeakTable<MixedConstructionState, Publication> publications = new();
    private static readonly ConditionalWeakTable<MixedConstructionState, Publication> livePublications = new();
    private static Publication Published(MixedSessionState state, bool live = false) =>
        (live ? livePublications : publications).GetValue(state.Construction,_ =>
    {
        var railway = RailwayEntities(state.World);
        var terrain = TerrainWire.Snapshot(state.CaptureTerrain(),1);
        return new(live ? Read(state.Construction, emptyAccounts) : Read(state.Construction),railway,terrain.Entities!.Concat(railway).OrderBy(e => e.Id).ToArray());
    });
    private static PositionRead P(Location p)=>new(p.X,p.Y,p.Z);
    private static DefinitionRead? Read(DefinitionReference? d) => d == null ? null : new(d.PackId,d.ContributionId,d.RecipeId);
    private static DefinitionReference? Restore(DefinitionRead? d) => d == null ? null : new(d.PackId,d.ContributionId,d.RecipeId);
    private static AccountTransactionRead ReadTransaction(AccountTransaction t) => new(t.Sequence,
        t.WorldRevision,t.AbsoluteMinute,t.Operation,t.Genre.SourceId(),t.Expenditure,t.TopUps,t.CashAfter,t.Revenue);
    private static AccountTransaction RestoreTransaction(AccountTransactionRead t) => new(t.Sequence,t.WorldRevision,t.AbsoluteMinute,t.Operation,
        AccountGenres.FromSourceId(t.Genre),t.Expenditure,t.TopUps,t.CashAfter,t.Revenue);
    private static AccountRecorderRead ReadRecorder(AccountRecorder r) =>
        new(r.Day,r.Month,r.Year,r.Yesterday,r.LastMonth,r.LastYear,r.DayAgo.ToArray(),r.MonthAgo.ToArray());
    private static AccountRecorder RestoreRecorder(AccountRecorderRead r) =>
        new(r.Day,r.Month,r.Year,r.Yesterday,r.LastMonth,r.LastYear,[..r.DayAgo],[..r.MonthAgo]);
    private static ConstructionAccountsRead ReadAccounts(ConstructionAccounts a) =>
        new(a.InitialCash,a.Settings.BankruptcyIncrement,a.Transactions.Select(ReadTransaction).ToArray(),
            a.Baseline is not {} b ? null : new(b.TopUps,ReadTransaction(b.Last),Enum.GetValues<AccountGenre>()
                .Select(g => new AccountGenreHistoryRead(g.SourceId(),ReadRecorder(b.History[g].Sales),ReadRecorder(b.History[g].Expenditures))).ToArray()));
    private static AccountBaseline? RestoreBaseline(AccountBaselineRead? b)
    {
        if (b == null) return null;
        var genres = Enum.GetValues<AccountGenre>();
        if (b.History.Length != genres.Length || b.History.Where((h,i) => h.Genre != genres[i].SourceId()).Any())
            throw new ArgumentException("Invalid account history genres.");
        return new(b.TopUps,RestoreTransaction(b.Last),new(b.History.Select(h => new AccountGenreHistory(RestoreRecorder(h.Sales),RestoreRecorder(h.Expenditures))).ToImmutableArray()));
    }
    public static MixedRead Read(MixedConstructionState state)
    {
        if (state.Accounts.Transactions.Length > ProtocolIdentity.MaximumAccountTransactions)
            throw new InvalidDataException("saveTooLarge");
        return Read(state, ReadAccounts(state.Accounts));
    }
    private static MixedRead Read(MixedConstructionState state, ConstructionAccountsRead accounts)
    {
        var w = state.World; var a = state.Accounts;
        if (w.Voxels.Any(v => v.Traffic?.Rail?.ControllerId != null)) throw new ArgumentException("Reserved signal controller must be null (TRAIN-D010).");
        if (w.Voxels.Length > ProtocolIdentity.MaximumRailwayVoxels || a.Transactions.Length > ProtocolIdentity.MaximumAccountTransactions)
            throw new InvalidDataException("saveTooLarge");
        return new(w.Revision,w.Spatial.NextEntityId,w.Voxels.OrderBy(v => v.OwnerId).ThenBy(v => v.Position.X).ThenBy(v => v.Position.Y).ThenBy(v => v.Position.Z).Select(v =>
            new RailwayVoxelRead(new(v.Position.X,v.Position.Y,v.Position.Z),v.OwnerId,v.Kind.ToString().ToLowerInvariant(),
                v.Traffic is not {} t ? null : new(t.Rail is not {} r ? null : new(Read(r.Definition)!,r.Pattern,r.Variant,
                    r.TerrainBackup is {} b ? new(b.NE,b.SE,b.SW,b.NW) : null,r.Direction,r.ControllerId),
                    t.Road is {} road ? new(Read(road.Definition)!,road.Edges) : null,
                    t.Accessory is {} accessory ? new(Read(accessory.Definition)!,accessory.Direction,
                        w.Profile.Resolve(accessory.Definition).Handler == RailwayHandler.DummyCar ? accessory.Color : null) : null,
                    t.Car is {} car ? new(Read(car.Definition)!,car.TrainId,car.CarId) : null,Read(t.Platform)),
                Read(v.Definition),v.Sprite,v.DrawGroundBelow,v.DrawGroundAbove,v.SupportedOwnerId,v.Construction is {} site ? new(site.State,site.Ground,site.NeedsDoor) : null)).ToArray(),
            w.Slopes.OrderBy(s => s.EntityId).Select(s => new SlopeOwnerRead(s.EntityId,s.Climb.Index)).ToArray(),
            accounts,
            w.SpeedLimits.Locations.Any() ? new(w.SpeedLimits.Low.Select(P).ToArray(),w.SpeedLimits.Medium.Select(P).ToArray(),w.SpeedLimits.Fast.Select(P).ToArray()) : null, FleetWire.Read(w.Fleet), StationGraph: StationWire.Read(w.Stations), City: CityWire.Read(w.City),
            Economy: EconomyWire.Read(w.Economy));
    }
    public static IReadOnlyDictionary<string, Action> ConstructionBindings(MixedRead data) => data.Voxels
        .Where(v => v.Construction is {State: < 4}).ToDictionary(v => StationaryConstruction.Handler(new(
            new(v.Position.X,v.Position.Y,v.Position.Z),v.OwnerId,RailwayVoxelKind.Stationary)), _ => (Action)(() => {}))
        .Concat((data.Fleet?.Trains ?? []).Where(t => t.State != "unplaced")
            .Select(t => new KeyValuePair<string, Action>(MixedSessionState.TrainHandler(t.Id), () => {})))
        .Concat(CityWire.Timers(data.City).Select(t => new KeyValuePair<string, Action>(t.HandlerId, () => {})))
        .Concat(StationWire.Timers(data.StationGraph).Select(t => new KeyValuePair<string, Action>(t.HandlerId, () => {})))
        .Concat(EconomyWire.Timers(data.Economy).Select(t => new KeyValuePair<string, Action>(t.HandlerId, () => {})))
        .ToDictionary();
    public static IReadOnlyDictionary<Location, QuarterCorners> TunnelBackups(MixedRead data, RailwayProfile profile) =>
        data.Voxels.Where(v => v.Traffic?.Rail is {} r && profile.Resolve(Restore(r.Definition)!).Handler == RailwayHandler.Tunnel)
            .ToDictionary(v => new Location(v.Position.X,v.Position.Y,v.Position.Z), v => {
                var b=v.Traffic!.Rail!.TerrainBackup ?? throw new ArgumentException("Missing tunnel backup.");
                return new QuarterCorners(b.NE,b.SE,b.SW,b.NW);
            });
    public static MixedConstructionState Restore(MixedRead data, RailwayProfile profile, TerrainWorld terrain, SpatialEntityRead[] railwayEntities)
    {
        if (data.Voxels.Length > ProtocolIdentity.MaximumRailwayVoxels || data.Slopes.Length > ProtocolIdentity.MaximumRailwayVoxels / 8 ||
            data.Accounts.Transactions.Length > ProtocolIdentity.MaximumAccountTransactions || railwayEntities.Length > ProtocolIdentity.MaximumRailwayVoxels)
            throw new ArgumentException("Mixed state limit.");
        if (data.Voxels.Any(v => v.Traffic?.Rail?.ControllerId != null)) throw new ArgumentException("Reserved signal controller must be null (TRAIN-D010).");
        var voxels = data.Voxels.Select(v => new RailwayVoxel(new(v.Position.X,v.Position.Y,v.Position.Z),v.OwnerId,
            Enum.GetValues<RailwayVoxelKind>().Single(k => k.ToString().ToLowerInvariant() == v.Kind),
            v.Traffic is not {} t ? null : new(t.Rail is {} r ? new(Restore(r.Definition)!,r.Pattern,r.Variant,
                r.TerrainBackup is {} b ? new QuarterCorners(b.NE,b.SE,b.SW,b.NW) : null,r.Direction,r.ControllerId) : null,
                t.Road is {} road ? new(Restore(road.Definition)!,road.Edges) : null,
                t.Accessory is {} accessory ? Accessory(accessory) : null,
                t.Car is {} car ? new(Restore(car.Definition)!,car.TrainId,car.CarId) : null,Restore(t.Platform)),
            Restore(v.Definition),v.Sprite,v.DrawGroundBelow,v.DrawGroundAbove,v.SupportedOwnerId,v.Construction is {} site ? new(site.State,site.Ground,site.NeedsDoor) : null));
        // A colour is carried exactly by DummyCar accessories.
        AccessoryComponent Accessory(AccessoryComponentRead a)
        {
            var definition = Restore(a.Definition)!;
            return (profile.Resolve(definition).Handler == RailwayHandler.DummyCar) == (a.Color != null)
                ? new(definition, a.Direction, a.Color ?? 0) : throw new ArgumentException("Invalid accessory colour.");
        }
        static ImmutableArray<Location> Locations(PositionRead[] list) => list.Length<=ProtocolIdentity.MaximumRailwayVoxels ? list.Select(p=>new Location(p.X,p.Y,p.Z)).ToImmutableArray() : throw new ArgumentException("Speed-limit list limit.");
        var spatial = TerrainWire.Spatial(data.NextEntityId,railwayEntities);
        var world = new MixedWorld(profile,terrain,spatial with { Entities = terrain.Spatial.Entities.AddRange(spatial.Entities) },voxels,
            data.Slopes.Select(s => new SlopeOwnership(s.EntityId,new(s.Climb))),data.GeometryRevision,
            data.SpeedLimits is {} limits ? new SpeedLimits(Locations(limits.Low),Locations(limits.Medium),Locations(limits.Fast)) : null,
            FleetWire.Restore(data.Fleet, profile.FleetProfile), StationWire.Restore(data.StationGraph, profile.Stations), CityWire.Restore(data.City,profile.City),
            EconomyWire.Restore(data.Economy));
        var accounts = ConstructionAccounts.Restore(new(data.Accounts.InitialCash,new(data.Accounts.BankruptcyIncrement),
            data.Accounts.Transactions.Select(RestoreTransaction).ToImmutableArray(),RestoreBaseline(data.Accounts.Baseline)));
        return new(world,accounts);
    }
    public static MixedRead Read(MixedSessionState state)
    {
        var data = Published(state).Mixed;
        var clock = state.Clock.Capture();
        return data with { Queue = HasQueue(state.World) ? FleetWire.Queue(clock) : null };
    }
    // Fleet, station, city and economy callbacks share the one saved queue.
    private static bool HasQueue(MixedWorld w) => w.Fleet != null || w.Stations != null || w.City != null || w.Economy != null;
    public static SpatialEntityRead[] RailwayEntities(MixedWorld world)
    {
        // Share immutable owner membership, while keeping each caller's mutable
        // wire arrays independent. Publication, admission and saves reuse it.
        var owners = railwayOwners.GetValue(world, w =>
        {
            var terrainIds = w.Terrain.Spatial.Entities.Select(e => e.Id).ToHashSet();
            return new(w.Spatial.Entities.Where(e => !terrainIds.Contains(e.Id)).ToImmutableArray());
        });
        return owners.Entities.Select(TerrainWire.Entity).ToArray();
    }
    public static SnapshotMessage Snapshot(MixedSessionState state, long epoch)
    {
        var terrain = TerrainWire.Snapshot(state.CaptureTerrain(),epoch);
        return terrain with { Ruleset = ProtocolIdentity.MixedRuleset, ContentVersion = ProtocolIdentity.MixedContent,
            Cash = state.Construction.Accounts.Cash, Entities = Published(state).Combined, Mixed = Read(state) };
    }
    public static SnapshotMessage LiveSnapshot(MixedSessionState state, long epoch)
    {
        var terrain = TerrainWire.Snapshot(state.CaptureTerrain(),epoch);
        var publication = Published(state, live: true);
        var data = publication.Mixed;
        var city = data.City;
        var queue = HasQueue(state.World) ? FleetWire.Queue(state.Clock.Capture()) : null;
        return terrain with
        {
            Ruleset = ProtocolIdentity.MixedRuleset, ContentVersion = ProtocolIdentity.MixedContent,
            Cash = state.Construction.Accounts.Cash, Entities = publication.Combined,
            LiveMixed = new(data.GeometryRevision, data.NextEntityId, state.Construction.Accounts.LastSequence,
                state.Construction.Accounts.Settings.BankruptcyIncrement, Rescues(state.Construction.Accounts),
                data.Voxels, data.Slopes, data.SpeedLimits, data.Fleet, queue, data.StationGraph,
                city == null ? null : new(city.Format, city.Properties, city.Structures, city.Ground, city.Producers,
                    city.Fences, city.Settings, city.Plans, city.LandCache, city.FenceHosts, city.HeatCallback, city.DevelopmentCallback),
                data.Economy)
        };
    }
    // P8-08: the newest retained rescue receipts. Cached per immutable accounts value
    // so unchanged publications share one array (and compare by reference).
    private static readonly ConditionalWeakTable<ConstructionAccounts, AccountRescueRead[]> rescues = new();
    internal static AccountRescueRead[] Rescues(ConstructionAccounts accounts) => rescues.GetValue(accounts, a =>
        a.RecentRescues(ProtocolIdentity.MaximumRescues).Select(r => new AccountRescueRead(r.Entry.Sequence,r.Entry.AbsoluteMinute,
            r.Entry.Operation,r.Entry.Genre.SourceId(),r.Entry.TopUps,r.Increment,r.Entry.CashAfter)).ToArray());
    // Bound complete save/snapshot bytes; successor delta bytes are checked below.
    public static void ValidateAdmission(MixedSessionState state)
    {
        var sizes = AdmissionBytes(state);
        if (SaveCodec.TerrainSaveUpperBound(state.CaptureTerrain()) +
            sizes.Railway + sizes.Mixed + HeatUpperBound(state.World) + 4096 > ProtocolIdentity.MaximumStateBytes)
            throw new InvalidDataException("saveTooLarge");
    }
    // Build private projections for sizing. Snapshot readers can mutate their
    // wire arrays; cached counts must be certified by immutable domain objects.
    internal static (long Mixed, long Railway) AdmissionBytes(MixedSessionState state)
    {
        if (state.Construction.Accounts.Transactions.Length > ProtocolIdentity.MaximumAccountTransactions)
            throw new InvalidDataException("saveTooLarge");
        var sizes = worldBytes.GetValue(state.World, world =>
        {
            var data = Read(new MixedConstructionState(world), emptyAccounts);
            // Heat buffers are bounded separately (HeatUpperBound); count the rest
            // with an empty heat object in place.
            if (data.City is {} city) data = data with { City = city with { Heat = emptyHeat } };
            // Remove only complete JSON values, preserving property names,
            // separators and null omission through the ordinary serializer.
            return new(checked(Count(data) - emptyAccountBytes),
                JsonByteCount.Count(RailwayEntities(world),Json,ProtocolIdentity.MaximumStateBytes));
        });
        var accounts = accountBytes.GetValue(state.Construction.Accounts, a => new(Count(ReadAccounts(a)))).Value;
        var queue = HasQueue(state.World) ? FleetWire.Queue(state.Clock.Capture()) : null;
        var queueBytes = queue == null ? 0 : Count(new QueueSection(queue)) - 1; // two braces -> one comma
        var mixedBytes = checked(sizes.MixedWithoutAccounts + accounts + queueBytes);
        CheckMixed(mixedBytes);
        return (mixedBytes, sizes.Railway);
    }
    public static void ValidateTransition(MixedSessionState before, MixedSessionState after)
    {
        ValidateAdmission(after);
        var delta = StateDifference.Between(LiveSnapshot(before,1),LiveSnapshot(after,1));
        JsonByteCount.Count<WireMessage>(delta,Json,ProtocolIdentity.MaximumDeltaBytes);
    }

}
