using System.Text.Json.Serialization;

namespace FreeTrain.Online.Contracts;

// The live projection carries a journal cursor: the last booked account sequence
// (zero before any booking). The balance is Snapshot/Delta.Cash. P8-08 adds the
// shared bankruptcy increment and the newest retained rescue receipts (at most
// MaximumRescues, oldest first) for per-client bankruptcy notifications.
public sealed record LiveMixedRead(long GeometryRevision, long NextEntityId, long JournalCursor,
    long BankruptcyIncrement, AccountRescueRead[] Rescues,
    RailwayVoxelRead[] Voxels, SlopeOwnerRead[] Slopes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SpeedLimitsRead? SpeedLimits = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FleetRead? Fleet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedQueueRead? Queue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StationGraphRead? StationGraph = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LiveCityRead? City = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EconomyRead? Economy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefinitionRead? DefaultBell = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? HardBankruptcy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WeatherRead? Weather = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StationWaitingRead[]? Waiting = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SignalLinkRead[]? SignalLinks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RouteReservationRead[]? RouteReservations = null);

// Passengers waiting at a station now, derived from its catchment: live only, never saved.
// Stations where nobody waits are left out, and the list is absent when it is empty.
public sealed record StationWaitingRead(long StationId, int Count);

public sealed record LiveCityRead(int Format, CityPropertyRead[] Properties, CityStructureRead[] Structures,
    CityGroundRead[] Ground, CityProducerRead[] Producers, CityFenceRead[] Fences, CitySettingsRead Settings,
    CitySearchPlanRead[] Plans, CityLandCacheRead[] LandCache, CityFenceHostRead[] FenceHosts,
    MixedActionRead? HeatCallback, MixedActionRead? DevelopmentCallback);

// Missing members reuse their exact predecessor. Upsert introduces or updates a
// row, Remove names an existing row, and Order is present only for reordering.
public sealed record RowPatch<T>(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] T[]? Upsert = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Remove = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Order = null);

// Missing wrapper means reuse. A null value explicitly clears the member.
public sealed record FieldPatch<T>(T? Value) where T : class;
public sealed record SectionPatch<T, TChanges>(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<T>? Replace = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TChanges? Changes = null) where T : class where TChanges : class;

// With a fleet on both sides, a voxel whose only change is its fleet car is not
// listed: the decoder derives traffic.car from the target fleet's inside cars.
// BankruptcyIncrement is always present; Rescues, when present, replaces the list.
// HardBankruptcy is the complete current value too: true, or absent when off.
public sealed record LiveMixedPatch(long GeometryRevision, long NextEntityId, long JournalCursor, long BankruptcyIncrement,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<RailwayVoxelRead>? Voxels = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<SlopeOwnerRead>? Slopes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<SpeedLimitsRead>? SpeedLimits = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<FleetRead, LiveFleetChanges>? Fleet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<MixedQueueRead, LiveQueueChanges>? Queue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<StationGraphRead, LiveStationChanges>? StationGraph = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<LiveCityRead, LiveCityChanges>? City = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<EconomyRead, LiveEconomyChanges>? Economy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccountRescueRead[]? Rescues = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<DefinitionRead>? DefaultBell = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? HardBankruptcy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<WeatherRead>? Weather = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<StationWaitingRead[]>? Waiting = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<SignalLinkRead[]>? SignalLinks = null,
    // Rows by train. A missing list on either side counts as empty.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<RouteReservationRead>? RouteReservations = null);

public sealed record LiveFleetChanges(long RootGroupId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<FleetTrainRead>? Trains = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<FleetGroupRead>? Groups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<FleetControllerRead>? Controllers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<FleetColorTestRead>? ColorTest = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LiveTrainMoveRead[]? Moves = null);

// A running train that kept its identity, assignment and car order. Missing members
// reuse the predecessor. Cars holds one entry per car in train order: [0] for an
// unchanged car, else [revision advance, x, y, z, heading] for a car inside the map,
// with its countdown appended for a car outside it. Every other train change is a
// complete Trains row.
public sealed record LiveTrainMoveRead(long Id, long Revision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? State = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Passengers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<FleetPoseRead>? BoardingOrigin = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Forwarding = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MoveCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StopCallCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[][]? Cars = null);

// The queue is always ordered by due minute, then order, so Pending never carries an
// Order: the decoder restores it.
public sealed record LiveQueueChanges(long NextOrder,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<MixedActionRead>? Pending = null);

public sealed record LiveStationChanges(int NextStationName, int NextPlatformName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StationBuildingRead>? Buildings = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StationPlatformRead>? Platforms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StationPassageRead>? Passages = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StationListenerRead>? Listeners = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StationListenerMembershipRead>? ListenerMemberships = null);

public sealed record LiveCityChanges(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityPropertyRead>? Properties = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityStructureRead>? Structures = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityGroundRead>? Ground = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityProducerRead>? Producers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityFenceRead>? Fences = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CitySettingsRead? Settings = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CitySearchPlanRead>? Plans = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityLandCacheRead>? LandCache = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<CityFenceHostRead>? FenceHosts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<MixedActionRead>? HeatCallback = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<MixedActionRead>? DevelopmentCallback = null);

// Businesses and Companies are keyed by id. A company row names only the members
// that changed, unless the company is new.
public sealed record LiveStockChanges(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockTrendRead? BusinessTrend = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long[]? NextEventDays = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<StockBusinessRead>? Businesses = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<LiveStockCompanyRead>? Companies = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedActionRead? MajorCallback = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedActionRead? MinorCallback = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockNewsRead[]? News = null);

public sealed record LiveStockCompanyRead(string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Capital = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Sales = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Brand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Marketing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Quality = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Rationality = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Development = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockTrendRead? Trend = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Total = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? InMarket = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Owned = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MoneySpent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Dividend = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Price = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ProperPrice = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockCandleRead? Today = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockCandleRead[]? Daily = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockCandleRead[]? Monthly = null);
