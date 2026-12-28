using System.Collections.Immutable;
using System.Text.Json.Serialization;
namespace FreeTrain.Online.Contracts;

// P7 city continuation: data only; no delegates or derived indexes.
public sealed record CityPropertyRead(long Id, long Revision, PositionRead Location);
public sealed record CityFenceHostRead(long Id, long Revision, PositionRead Location);
public sealed record CityGroundRead(long Id, long Revision, DefinitionRead Definition, PositionRead Location, bool Owned, int Variant);
public sealed record CityHalfRead(DefinitionRead Definition, string Side, int Direction, int Color);
public sealed record CitySubsidiaryRead(long MarketPrice, long TotalLandValue, MixedActionRead? Callback);
public sealed record CityConstructionVoxelRead(PositionRead Offset, ConstructionCellRead Cell, MixedActionRead? Callback);
public sealed record CityStructureRead(long Id, long Revision, DefinitionRead Definition, PositionRead Location, int Height, bool Owned, CitySubsidiaryRead? Subsidiary, CityHalfRead[] Halves, CityConstructionVoxelRead[] Construction, string Caller);
public sealed record CityProducerRead(long OwnerId, DefinitionRead InitialDefinition, int InitialHeight);
public sealed record CityFenceRead(long HostOwnerId, PositionRead Location, int Side, DefinitionRead Definition);
public sealed record CitySelectedPlanRead(DefinitionRead Definition, PositionRead Site, int SizeX, int SizeY, int Height, long Value, long FinalPrice);
public sealed record CitySearchPlanRead(long StationId, string Phase, double Strength, int Budget, int[] Work, PositionRead? Scanning, CitySelectedPlanRead? Selected);
public sealed record CityLandCacheRead(PositionRead Corner, int SizeX, int SizeY, long LandValue, long EntityValue);
public sealed record CityHeatRead(int HorizontalSize, int VerticalSize, ImmutableArray<float> Q, ImmutableArray<float> Back, ImmutableArray<float> Rho);
// GrowthEnabled (not ExAV): absent means enabled, so it is written only as false
// and saves from before the switch read back unchanged. CityRoads and
// BalancedGrowth (not ExAV) are the reverse: absent means off, so they are
// written only as true.
public sealed record CitySettingsRead(double StrengthDiffusion, double PopulationPower, int PopulationBase, double PopulationScale, double LandPriceScale, double ReplacementFactor, double MaximumPricePower, float Alpha, float Diffusion, int UpdateFrequencyHours, double LandValuePower, float BareConductivity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? GrowthEnabled = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CityRoads = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BalancedGrowth = null);
public sealed record CityRead(int Format, CityPropertyRead[] Properties, CityStructureRead[] Structures, CityGroundRead[] Ground, CityProducerRead[] Producers, CityFenceRead[] Fences, CityHeatRead Heat, CitySettingsRead Settings, CitySearchPlanRead[] Plans, CityLandCacheRead[] LandCache, CityFenceHostRead[] FenceHosts, MixedActionRead? HeatCallback, MixedActionRead? DevelopmentCallback);

// P7-28: the eleven DevelopConfigure fields in source dialog order. Every value
// is a JSON number; the cadence is admitted as an integer by the server.
// GrowthEnabled is the non-ExAV growth switch; absent means enabled. CityRoads and
// BalancedGrowth are the non-ExAV city road and building choice switches; absent
// means off.
public sealed record CitySettingsValuesRead(double LandPriceScale, double MaximumPricePower, double StrengthDiffusion,
    double ReplacementFactor, double PopulationScale, double PopulationPower, double Alpha, double UpdateFrequencyHours,
    double LandValuePower, double Diffusion, double BareConductivity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? GrowthEnabled = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CityRoads = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BalancedGrowth = null);
// Compare-and-set on the complete current values; no partial assignment.
public sealed record ConfigureCitySettingsCommand(CitySettingsValuesRead Expected, CitySettingsValuesRead Settings) : CommandPayload;

public sealed record CityQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    string ExpectedContentVersion, long OwnerId, long ExpectedOwnerRevision);
public sealed record CityPreviewRead(CityQuery Query, bool CanCancel, string? Reason, long Cost, CityStructureRead Structure, CityPopulationRead? Population = null);
public sealed record CityPopulationRead(int Residents, int Outgoing, int Incoming, int LandValue);
public sealed record CancelCityConstructionCommand(CityQuery Query) : CommandPayload;

public sealed record LandQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, PositionRead Anchor, PositionRead End,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefinitionRead? Definition = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? FenceSide = null);
public sealed record LandCellRead(PositionRead Position, string Status, long Value, long? OwnerId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefinitionRead? Definition = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CreekConnections = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LandFenceEdgeRead[]? FenceEdges = null);
public sealed record LandFenceEdgeRead(int Side, DefinitionRead? Previous);
public sealed record LandReclamationRead(long OwnerId, PositionRead Position, long Value, long RemovalCost);
public sealed record LandPreviewRead(LandQuery Query, bool Legal, string? Reason, long Amount,
    LandCellRead[] Cells, LandReclamationRead[] Reclaimed, PositionRead[] Positions);
public sealed record TradeLandCommand(LandQuery Query, long ExpectedAmount) : CommandPayload;
// Land value inspection heatmap: World.landValue for every storage (h,v) column, row-major
// (Values[v*HorizontalSize+h]). Read-only; the latest state at ObservedRevision/ObservedMinute.
public sealed record LandValueMapQuery(long ExpectedWorldEpoch);
public sealed record LandValueMapRead(LandValueMapQuery Query, long ObservedRevision, long ObservedMinute,
    int HorizontalSize, int VerticalSize, int[] Values);
