using System.Collections.Immutable;
using System.Text.Json;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    // Real cities take 600 to 1,000 bytes an object, so this leaves room for a full world.
    internal const int MaximumMixedBytes = 64 * 1024 * 1024;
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
    private sealed record BellSection(DefinitionRead DefaultBell);
    private sealed record WeatherSection(WeatherRead Weather);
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
        var railway = RailwayEntities(state.World, share: live);
        var terrain = TerrainWire.Snapshot(state.CaptureTerrain(),1);
        return new(live ? Read(state.Construction, emptyAccounts, share: true) : Read(state.Construction),railway,ById(terrain.Entities!,railway));
    });
    // Both lists come from spatial indexes, which keep their entities in id order,
    // so a merge yields what a stable sort by id would.
    private static SpatialEntityRead[] ById(SpatialEntityRead[] a, SpatialEntityRead[] b)
    {
        static bool Sorted(SpatialEntityRead[] list) { for (var i = 1; i < list.Length; i++) if (list[i - 1].Id >= list[i].Id) return false; return true; }
        if (!Sorted(a) || !Sorted(b)) return a.Concat(b).OrderBy(e => e.Id).ToArray();
        var merged = new SpatialEntityRead[a.Length + b.Length];
        int i = 0, j = 0, k = 0;
        while (i < a.Length && j < b.Length) merged[k++] = a[i].Id <= b[j].Id ? a[i++] : b[j++];
        while (i < a.Length) merged[k++] = a[i++];
        while (j < b.Length) merged[k++] = b[j++];
        return merged;
    }
    // Positions are distinct within a world, so the key is unique and an unstable sort is exact.
    private static RailwayVoxel[] Ordered(ImmutableArray<RailwayVoxel> voxels)
    {
        var sorted = voxels.ToArray();
        Array.Sort(sorted, static (a, b) => a.OwnerId != b.OwnerId ? a.OwnerId.CompareTo(b.OwnerId) :
            a.Position.X != b.Position.X ? a.Position.X.CompareTo(b.Position.X) :
            a.Position.Y != b.Position.Y ? a.Position.Y.CompareTo(b.Position.Y) : a.Position.Z.CompareTo(b.Position.Z));
        return sorted;
    }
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
                .Select(g => new AccountGenreHistoryRead(g.SourceId(),ReadRecorder(b.History[g].Sales),ReadRecorder(b.History[g].Expenditures))).ToArray()),a.Settings.Hard ? true : null);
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
    private static RailwayVoxelRead Voxel(RailwayVoxel v, RailwayProfile profile) =>
        new(new(v.Position.X,v.Position.Y,v.Position.Z),v.OwnerId,v.Kind.ToString().ToLowerInvariant(),
            v.Traffic is not {} t ? null : new(t.Rail is not {} r ? null : new(Read(r.Definition)!,r.Pattern,r.Variant,
                r.TerrainBackup is {} b ? new(b.NE,b.SE,b.SW,b.NW) : null,r.Direction,r.ControllerId),
                t.Road is {} road ? new(Read(road.Definition)!,road.Edges) : null,
                t.Accessory is {} accessory ? new(Read(accessory.Definition)!,accessory.Direction,
                    profile.Resolve(accessory.Definition).Handler == RailwayHandler.DummyCar ? accessory.Color : null) : null,
                t.Car is {} car ? new(Read(car.Definition)!,car.TrainId,car.CarId) : null,Read(t.Platform)),
            Read(v.Definition),v.Sprite,v.DrawGroundBelow,v.DrawGroundAbove,v.SupportedOwnerId,v.Construction is {} site ? new(site.State,site.Ground,site.NeedsDoor) : null);
    // A voxel's accessory colour depends on its profile, so rows are shared per profile.
    private static readonly ConditionalWeakTable<RailwayProfile, SharedRows<RailwayVoxel, RailwayVoxelRead>> voxels = new();
    private static readonly SharedRows<SpeedLimits, SpeedLimitsRead> speedLimits = new(l => new(l.Low.Select(P).ToArray(),l.Medium.Select(P).ToArray(),l.Fast.Select(P).ToArray()));
    private static readonly SharedRows<SignalLink[], SignalLinkRead[]> signalLinks = new(l => l.Select(r => new SignalLinkRead(P(r.Signal),P(r.Point))).ToArray());
    private static readonly SharedRows<RouteReservation, RouteReservationRead> reservations = new(r => new(r.TrainId,r.Voxels.Select(P).ToArray()));
    private static MixedRead Read(MixedConstructionState state, ConstructionAccountsRead accounts, bool share = false)
    {
        var w = state.World; var a = state.Accounts;
        if (w.Voxels.Any(v => v.Traffic?.Rail?.ControllerId != null)) throw new ArgumentException("Reserved signal controller must be null (TRAIN-D010).");
        if (w.Voxels.Length > ProtocolIdentity.MaximumWorldObjects || a.Transactions.Length > ProtocolIdentity.MaximumAccountTransactions)
            throw new InvalidDataException("saveTooLarge");
        var profile = w.Profile;
        var rows = voxels.GetValue(profile, p => new(v => Voxel(v, p)));
        return new(w.Revision,w.Spatial.NextEntityId,Array.ConvertAll(Ordered(w.Voxels), v => rows.Read(v,share)),
            w.Slopes.OrderBy(s => s.EntityId).Select(s => new SlopeOwnerRead(s.EntityId,s.Climb.Index)).ToArray(),
            accounts,
            w.SpeedLimits.Locations.Any() ? speedLimits.Read(w.SpeedLimits,share) : null, FleetWire.Read(w.Fleet,share), StationGraph: StationWire.Read(w.Stations,share),
            City: CityWire.Read(w.City,share), Economy: EconomyWire.Read(w.Economy,share),
            SignalLinks: w.Signals.Links.IsEmpty ? null : signalLinks.Read(ImmutableCollectionsMarshal.AsArray(w.Signals.Links)!,share),
            RouteReservations: w.Signals.Reservations.IsEmpty ? null : w.Signals.Reservations.Select(r => reservations.Read(r,share)).ToArray(),
            SignalQueue: w.Signals.Waiting.IsEmpty ? null : w.Signals.Waiting.ToArray());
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
        if (data.Voxels.Length > ProtocolIdentity.MaximumWorldObjects || data.Slopes.Length > ProtocolIdentity.MaximumWorldObjects / 8 ||
            data.Accounts.Transactions.Length > ProtocolIdentity.MaximumAccountTransactions || railwayEntities.Length > ProtocolIdentity.MaximumWorldObjects)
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
        static ImmutableArray<Location> Locations(PositionRead[] list) => list.Length<=ProtocolIdentity.MaximumWorldObjects ? list.Select(p=>new Location(p.X,p.Y,p.Z)).ToImmutableArray() : throw new ArgumentException("Speed-limit list limit.");
        // Buildings whose contribution ID was replaced take the installed definition everywhere they are recorded.
        var city = CityWire.Restore(data.City,profile.City);
        var stations = StationWire.RebindProviders(data.StationGraph,CityWire.ReboundProducers(data.City,city),(id,landValue) => city!.Provider(id,landValue));
        var spatial = TerrainWire.Spatial(data.NextEntityId,CityWire.RebindEntities(railwayEntities,data.City,city));
        var world = new MixedWorld(profile,terrain,spatial with { Entities = terrain.Spatial.Entities.AddRange(spatial.Entities) },voxels,
            data.Slopes.Select(s => new SlopeOwnership(s.EntityId,new(s.Climb))),data.GeometryRevision,
            data.SpeedLimits is {} limits ? new SpeedLimits(Locations(limits.Low),Locations(limits.Medium),Locations(limits.Fast)) : null,
            FleetWire.Restore(data.Fleet, profile.FleetProfile), StationWire.Restore(stations, profile.Stations), city,
            EconomyWire.Restore(data.Economy),Signals(data));
        var accounts = ConstructionAccounts.Restore(new(data.Accounts.InitialCash,new(data.Accounts.BankruptcyIncrement,data.Accounts.HardBankruptcy ?? false),
            data.Accounts.Transactions.Select(RestoreTransaction).ToImmutableArray(),RestoreBaseline(data.Accounts.Baseline)));
        return new(world,accounts);
    }
    // An empty list is never written, so it is refused rather than read as absent.
    private static TrainSignals? Signals(MixedRead data)
    {
        if (data.SignalLinks == null && data.RouteReservations == null && data.SignalQueue == null) return null;
        if (data.SignalLinks is { Length: 0 or > TrainSignals.MaximumLinks } || data.RouteReservations is { Length: 0 or > StockAdmission.MaximumFleetTrains } ||
            data.RouteReservations?.Any(r => r.Voxels.Length > BlockRoute.MaximumVoxels) == true ||
            data.SignalQueue is { Length: 0 or > StockAdmission.MaximumFleetTrains })
            throw new ArgumentException("Invalid train signal state.");
        static Location L(PositionRead p) => new(p.X,p.Y,p.Z);
        return new((data.SignalLinks ?? []).Select(l => new SignalLink(L(l.Signal),L(l.Point))).ToImmutableArray(),
            (data.RouteReservations ?? []).Select(r => new RouteReservation(r.TrainId,r.Voxels.Select(L).ToImmutableArray())).ToImmutableArray(),
            (data.SignalQueue ?? []).ToImmutableArray());
    }
    public static MixedRead Read(MixedSessionState state)
    {
        var data = Published(state).Mixed;
        var clock = state.Clock.Capture();
        return data with { Queue = HasQueue(state.World) ? FleetWire.Queue(clock) : null, DefaultBell = Read(state.DefaultBell), Weather = Read(state.Weather) };
    }
    // The session constructor checks that the bell is installed.
    internal static DefinitionReference? DefaultBell(MixedRead data) => Restore(data.DefaultBell);
    internal static WeatherRead? Read(WeatherState weather) =>
        weather.IsDefault ? null : new(WeatherModel.ToWire(weather.Kind), weather.ChangedMinute);
    internal static WeatherState Weather(MixedRead data) => data.Weather is not {} w ? WeatherState.Clear :
        new(WeatherModel.FromWire(w.Kind), w.ChangedMinute);
    // Fleet, station, city and economy callbacks share the one saved queue.
    private static bool HasQueue(MixedWorld w) => w.Fleet != null || w.Stations != null || w.City != null || w.Economy != null;
    private static readonly SharedRows<SpatialEntity, SpatialEntityRead> entities = new(TerrainWire.Entity);
    public static SpatialEntityRead[] RailwayEntities(MixedWorld world) => RailwayEntities(world, share: false);
    private static SpatialEntityRead[] RailwayEntities(MixedWorld world, bool share)
    {
        // Share immutable owner membership, while keeping each caller's mutable
        // wire arrays independent. Publication, admission and saves reuse it.
        var owners = railwayOwners.GetValue(world, w =>
        {
            var terrainIds = w.Terrain.Spatial.Entities.Select(e => e.Id).ToHashSet();
            return new(w.Spatial.Entities.Where(e => !terrainIds.Contains(e.Id)).ToImmutableArray());
        });
        return owners.Entities.Select(e => entities.Read(e,share)).ToArray();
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
                data.Economy, Read(state.DefaultBell), state.Construction.Accounts.Settings.Hard ? true : null, Read(state.Weather), Waiting(state),
                data.SignalLinks, data.RouteReservations)
        };
    }
    private static StationWaitingRead[]? Waiting(MixedSessionState state)
    {
        if (state.World.Stations is not {} graph) return null;
        var rows = StationCatchment.WaitingStations(graph, state.Clock.Time, state.Weather.Kind);
        return rows.IsEmpty ? null : rows.Select(r => new StationWaitingRead(r.StationId, r.Count)).ToArray();
    }
    // P8-08: the newest retained rescue receipts. Cached per immutable accounts value
    // so unchanged publications share one array (and compare by reference).
    private static readonly ConditionalWeakTable<ConstructionAccounts, AccountRescueRead[]> rescues = new();
    internal static AccountRescueRead[] Rescues(ConstructionAccounts accounts) => rescues.GetValue(accounts, a =>
        a.RecentRescues(ProtocolIdentity.MaximumRescues).Select(r => new AccountRescueRead(r.Entry.Sequence,r.Entry.AbsoluteMinute,
            r.Entry.Operation,r.Entry.Genre.SourceId(),r.Entry.TopUps,r.Increment,r.Entry.CashAfter)).ToArray());
    private const string ObjectLimit = "worldObjectLimit";
    /// <summary>Whether <see cref="ValidateAdmission"/> refused a world for its number of objects.</summary>
    public static bool IsObjectLimit(Exception error) => error.Data.Contains(ObjectLimit);
    // Bound complete save/snapshot bytes; successor delta bytes are checked below.
    public static void ValidateAdmission(MixedSessionState state)
    {
        // Loading refuses more objects than this, so such a world must never be saved.
        if (state.World.ObjectCount > ProtocolIdentity.MaximumWorldObjects)
            throw new InvalidDataException("saveTooLarge") { Data = { [ObjectLimit] = true } };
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
        var bellBytes = state.DefaultBell == null ? 0 : Count(new BellSection(Read(state.DefaultBell)!)) - 1;
        var weatherBytes = state.Weather.IsDefault ? 0 : Count(new WeatherSection(Read(state.Weather)!)) - 1;
        var mixedBytes = checked(sizes.MixedWithoutAccounts + accounts + queueBytes + bellBytes + weatherBytes);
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
