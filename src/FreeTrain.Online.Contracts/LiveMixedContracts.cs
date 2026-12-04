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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EconomyRead? Economy = null);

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

// BankruptcyIncrement is always present; Rescues, when present, replaces the list.
public sealed record LiveMixedPatch(long GeometryRevision, long NextEntityId, long JournalCursor, long BankruptcyIncrement,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<RailwayVoxelRead>? Voxels = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<SlopeOwnerRead>? Slopes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<SpeedLimitsRead>? SpeedLimits = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<FleetRead, LiveFleetChanges>? Fleet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<MixedQueueRead, LiveQueueChanges>? Queue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<StationGraphRead, LiveStationChanges>? StationGraph = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<LiveCityRead, LiveCityChanges>? City = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionPatch<EconomyRead, LiveEconomyChanges>? Economy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccountRescueRead[]? Rescues = null);

public sealed record LiveFleetChanges(long RootGroupId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<FleetTrainRead>? Trains = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<FleetGroupRead>? Groups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowPatch<FleetControllerRead>? Controllers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldPatch<FleetColorTestRead>? ColorTest = null);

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
