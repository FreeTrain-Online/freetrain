using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FreeTrain.Online.Contracts;

public static class ProtocolIdentity
{
    public const int Version = 20;
    public const int MaximumDeltaBytes = 16 * 1024 * 1024;
    public const int MaximumStateBytes = 256 * 1024 * 1024;
    public const int StateChunkBytes = 48 * 1024;
    public const string MixedRuleset = "mixed-railway-1";
    public const string MixedContent = "mixed-railway-content-1";
    // Everything a world holds besides its terrain: buildings, covered ground, road and track voxels.
    // Other bounds follow from it (MixedWire.MaximumMixedBytes, Clock.MaximumPending, protocol/schema.json,
    // web/src/lib/world-limits.ts).
    public const int MaximumWorldObjects = 65_536;
    // Loans and deposits together, which take no place in the world.
    public const int MaximumBankAssets = 8192;
    public const int MaximumAccountTransactions = 8192;
    // P8-08: rescue receipts published in the live projection.
    public const int MaximumRescues = 16;
    public const string ReferenceRuleset = "reference-spatial-4";
    public const string ReferenceContent = "reference-spatial-content-2";
    public static RequiredPackRead[] ReferencePacks => [new("reference-spatial", "2")];
}
public sealed record RequiredPackRead(string Id, string Version);

public static class WireJson
{
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowOutOfOrderMetadataProperties = true,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true
        };
        options.Converters.Add(new DecimalInt64Converter());
        options.Converters.Add(new DecimalInt128Converter());
        return options;
    }
}

// JSON long values are canonical decimal strings, never JS floating-point numbers.
public sealed class DecimalInt64Converter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected decimal string.");
        var text = reader.GetString();
        if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            || text != value.ToString(CultureInfo.InvariantCulture))
            throw new JsonException("Expected canonical Int64 decimal string.");
        return value;
    }
    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}
// P8-21 balance-sheet totals: Int128 canonical decimal strings, so a report that sums
// Int64 money never throws (ECON-D033). Only read-only reports carry them.
public sealed class DecimalInt128Converter : JsonConverter<Int128>
{
    public override Int128 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected decimal string.");
        var text = reader.GetString();
        if (!Int128.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            || text != value.ToString(CultureInfo.InvariantCulture))
            throw new JsonException("Expected canonical Int128 decimal string.");
        return value;
    }
    public override void Write(Utf8JsonWriter writer, Int128 value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CommandMessage), "command")]
[JsonDerivedType(typeof(SnapshotMessage), "snapshot")]
[JsonDerivedType(typeof(DeltaMessage), "delta")]
[JsonDerivedType(typeof(AcceptedMessage), "accepted")]
[JsonDerivedType(typeof(RejectedMessage), "rejected")]
[JsonDerivedType(typeof(JoinMessage), "join")]
[JsonDerivedType(typeof(ResyncMessage), "resync")]
[JsonDerivedType(typeof(HeartbeatMessage), "heartbeat")]
[JsonDerivedType(typeof(StateAppliedMessage), "stateApplied")]
[JsonDerivedType(typeof(InputResetMessage), "inputReset")]
[JsonDerivedType(typeof(SoundEventMessage), "soundEvent")]
[JsonDerivedType(typeof(DepartureBellMessage), "departureBell")]
[JsonDerivedType(typeof(StateChunkMessage), "stateChunk")]
[JsonDerivedType(typeof(SessionOfferMessage), "sessionOffer")]
[JsonDerivedType(typeof(PresenceMessage), "presence")]
[JsonDerivedType(typeof(CheckpointStatusMessage), "checkpointStatus")]
[JsonDerivedType(typeof(WorldLoadingMessage), "worldLoading")]
public abstract record WireMessage;

public sealed record StateChunkMessage(string TransferId, long WorldEpoch, long Revision, int Index, int Count,
    int TotalBytes, string Sha256, byte[] Data) : WireMessage;
public sealed record SessionOfferMessage(int ProtocolVersion, string ContentVersion, string ServerIncarnation,
    string SessionId, string ParticipantId, string Role, long WorldEpoch, string Ruleset, RequiredPackRead[] RequiredPacks) : WireMessage;
public sealed record StateTransferPayload(WireMessage Message, PackedTerrainRead? PackedTerrain);

// Opt-in (`presence=true` on the session socket): the participants connected now, sent
// after the join and again whenever one connects or disconnects. Coalesced, never queued.
public sealed record PresenceRead(string ParticipantId, string Role);
public sealed record PresenceMessage(PresenceRead[] Participants) : WireMessage;
// Opt-in (`checkpointStatus=true` on the session socket): the outcome of the latest automatic
// checkpoint, sent after the join and again whenever it changes. Error is absent while
// checkpoints succeed, else saveTooLarge or checkpointFailed. Coalesced, never queued.
public sealed record CheckpointStatusMessage(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Error = null) : WireMessage;
// Opt-in (`worldLoading=true` on the session socket): whether the world is stopped because an Owner
// loads or imports another map, sent after the join and again when it starts or ends. Commands and
// queries are refused with the same code meanwhile. The end is sent after the first state that
// follows it. Coalesced, never queued.
public sealed record WorldLoadingMessage(bool Active,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ParticipantId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Source = null) : WireMessage;
public sealed record SoundEventMessage(string EventId, long WorldEpoch, string Kind) : WireMessage;
public sealed record EffectsBaselineMessage(long WorldEpoch, string LiveEpoch, long PublicationSequence);
public sealed record DepartureBellMessage(long WorldEpoch, string LiveEpoch, long PublicationSequence, int EffectOrdinal,
    long TrainId, long PlatformId, DefinitionRead Bell, PositionRead Location) : WireMessage;
public sealed record ResyncMessage : WireMessage;
public sealed record HeartbeatMessage : WireMessage;
public sealed record StateAppliedMessage(long WorldEpoch, long Revision) : WireMessage;
public sealed record InputResetMessage : WireMessage;

public sealed record JoinMessage(int ProtocolVersion, string ContentVersion, string ServerIncarnation,
    string SessionId, string ParticipantId, string Role, long WorldEpoch, [property: JsonConverter(typeof(NestedSnapshotConverter))] SnapshotMessage Snapshot,
    string Ruleset, RequiredPackRead[] RequiredPacks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AppliedRevisions = null) : WireMessage;
public sealed record CommandMessage(string RequestId, long ExpectedWorldEpoch, CommandPayload Payload) : WireMessage;
public sealed record AcceptedMessage(string RequestId, long WorldEpoch, long Sequence, long Tick, long Revision) : WireMessage;
public sealed record RejectedMessage(string RequestId, string Code, Dictionary<string, string> Arguments) : WireMessage;
public sealed record SnapshotMessage(long WorldEpoch, long Revision, long Tick, bool Paused, long Cash,
    MapRead Map, TrainRead[] Trains, StationRead[] Stations, BuildingRead[] Buildings, TrackRead[] Tracks,
    string Ruleset, string ContentVersion, RequiredPackRead[] RequiredPacks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SpatialEntityRead[]? Entities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TerrainRead? Terrain = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedRead? Mixed = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? PlaybackRate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TrainMotionRead? TrainMotion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EffectsBaselineMessage? EffectsBaseline = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LiveMixedRead? LiveMixed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HaltReason = null) : WireMessage;
public sealed record DeltaMessage(long WorldEpoch, long BaseRevision, long Revision, long Tick,
    bool Paused, long Cash, TrainRead[] Trains, StationRead[] Stations, BuildingRead[] Buildings,
    TrackRead[] Tracks, RemovedRead Removed, string Ruleset, string ContentVersion, RequiredPackRead[] RequiredPacks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SpatialEntityRead[]? Entities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TerrainDeltaRead? Terrain = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedRead? Mixed = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? PlaybackRate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TrainMotionRead? TrainMotion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CityHeatBaseRevision = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LiveMixedPatch? MixedPatch = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HaltReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EntityRevisionsRead? EntityRevisions = null) : WireMessage;
// With MixedPatch only: entities whose revision advanced and nothing else changed,
// as two parallel lists. Entities lists every other changed entity in full.
public sealed record EntityRevisionsRead(long[] Ids, long[] Revisions);
// Why the host paused the clock by itself. Reads carry it until a successful
// Run or minute, or a world replacement; an absent value means no halt.
public static class HaltReasons
{
    public const string CityConsumerUnavailable = "cityConsumerUnavailable";
    public const string ControllerUnavailable = "controllerUnavailable";
    public const string MinuteRejected = "minuteRejected";
    public const string ClockLimit = "clockLimit";
    // A scheduled booking would take funds past the largest Int64 amount (ECON-D033).
    public const string MoneyLimit = "moneyLimit";
    // A due economy callback has no reviewed consumer yet (stock updates before
    // P8-14) or meets an open owner question (ECON-Q002). The minute rolled back.
    public const string EconomyConsumerUnavailable = "economyConsumerUnavailable";
}
public sealed record RemovedRead(string[] TrainIds, string[] StationIds, string[] BuildingIds, PositionRead[] TrackPositions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long[]? EntityIds = null);
// Width/Height are H/V storage dimensions for hv.
public sealed record MapRead(int Width, int Height, int Levels, string CoordinateSystem);
public sealed record PositionRead(int X, int Y, int Z);
public sealed record TrackRead(PositionRead Position, string Shape, long Revision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? EntityId = null);
public sealed record DefinitionRead(string PackId, string ContributionId, string RecipeId);
public sealed record VoxelMemberRead(PositionRead Offset, bool Transparent);
public sealed record SpatialEntityRead(long Id, long Revision, DefinitionRead Definition, PositionRead Anchor,
    VoxelMemberRead[] Footprint, bool Owned, bool SilentlyReclaimable, long Value);
public sealed record TrainRead(string Id, long Revision, string Name, PositionRead Position, int Cars, string Controller,
    int Heading, PositionRead[] CarPositions, int[] CarHeadings, string State, ControlLeaseRead? ControlLease);
public sealed record ControlLeaseRead(string ParticipantId, string LeaseId, long ExpiresAt);
public sealed record StationRead(string Id, long Revision, string Name, PositionRead Position);
public sealed record BuildingRead(string Id, string DefinitionId, PositionRead Position, int Height);

// Read-only geometry, never a placement permission or cost quote.
public sealed record SpatialQuery(long ExpectedWorldEpoch, PositionRead Position, PositionRead? Anchor, int Snap);
public sealed record ProjectedPointRead(int A, int B);
public sealed record StoragePositionRead(int H, int V, int Z);
public sealed record SpatialPreviewRead(long WorldEpoch, long Revision, string Ruleset, string ContentVersion,
    RequiredPackRead[] RequiredPacks, PositionRead Position, bool Inside, ProjectedPointRead Projected,
    StoragePositionRead? Storage, int? Heading, int? Distance);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(AcquireControlCommand), "acquireControl")]
[JsonDerivedType(typeof(ReleaseControlCommand), "releaseControl")]
[JsonDerivedType(typeof(RunCommand), "run")]
[JsonDerivedType(typeof(PauseCommand), "pause")]
[JsonDerivedType(typeof(StepCommand), "step")]
[JsonDerivedType(typeof(SetPlaybackRateCommand), "setPlaybackRate")]
[JsonDerivedType(typeof(RenameStationCommand), "renameStation")]
[JsonDerivedType(typeof(BuildTrackCommand), "buildTrack")]
[JsonDerivedType(typeof(RemoveTrackCommand), "removeTrack")]
[JsonDerivedType(typeof(SetControllerCommand), "setController")]
[JsonDerivedType(typeof(ControllerInputCommand), "controllerInput")]
[JsonDerivedType(typeof(EditCornerCommand), "editCorner")]
[JsonDerivedType(typeof(SetAuthoringModeCommand), "setAuthoringMode")]
[JsonDerivedType(typeof(EditRailwayCommand), "editRailway")]
[JsonDerivedType(typeof(LinkSignalCommand), "linkSignal")]
[JsonDerivedType(typeof(CancelCityConstructionCommand), "cancelCityConstruction")]
[JsonDerivedType(typeof(TradeLandCommand), "tradeLand")]
[JsonDerivedType(typeof(EditFixedCityCommand), "editFixedCity")]
[JsonDerivedType(typeof(EditStationBuildingCommand), "editStationBuilding")]
[JsonDerivedType(typeof(EditPassageCommand), "editPassage")]
[JsonDerivedType(typeof(EditThinPlatformCommand), "editThinPlatform")]
[JsonDerivedType(typeof(EditWidePlatformCommand), "editWidePlatform")]
[JsonDerivedType(typeof(EditPlatformPropertiesCommand), "editPlatformProperties")]
[JsonDerivedType(typeof(EditSlopeCommand), "editSlope")]
[JsonDerivedType(typeof(RemoveObjectCommand), "removeObject")]
[JsonDerivedType(typeof(TradeFleetCommand), "tradeFleet")]
[JsonDerivedType(typeof(RenameFleetCommand), "renameFleet")]
[JsonDerivedType(typeof(ManageFleetControllerCommand), "manageFleetController")]
[JsonDerivedType(typeof(EditFleetRuleCommand), "editFleetRule")]
[JsonDerivedType(typeof(AssignFleetControllerCommand), "assignFleetController")]
[JsonDerivedType(typeof(ManageFleetGroupCommand), "manageFleetGroup")]
[JsonDerivedType(typeof(ConfigureFleetColorCommand), "configureFleetColor")]
[JsonDerivedType(typeof(DeployFleetCommand), "deployFleet")]
[JsonDerivedType(typeof(ConfigureCitySettingsCommand), "configureCitySettings")]
[JsonDerivedType(typeof(InvestStadiumCommand), "investStadium")]
[JsonDerivedType(typeof(ConfigureBankruptcyCommand), "configureBankruptcy")]
[JsonDerivedType(typeof(ConfigureDefaultBellCommand), "configureDefaultBell")]
[JsonDerivedType(typeof(ConfigureWorldInfoCommand), "configureWorldInfo")]
[JsonDerivedType(typeof(TradeSubsidiaryCommand), "tradeSubsidiary")]
[JsonDerivedType(typeof(BorrowBankCommand), "borrowBank")]
[JsonDerivedType(typeof(DepositBankCommand), "depositBank")]
[JsonDerivedType(typeof(RepayBankCommand), "repayBank")]
[JsonDerivedType(typeof(CancelDepositCommand), "cancelDeposit")]
[JsonDerivedType(typeof(TradeStockCommand), "tradeStock")]
[JsonDerivedType(typeof(RenameStadiumCommand), "renameStadium")]
public abstract record CommandPayload;
public sealed record FleetDeploymentQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    string ExpectedContentVersion, long TrainId, string Action, PositionRead? Tail, bool Reverse);
public sealed record FleetDeploymentCarRead(long CarId, PositionRead Location, int Heading);
public sealed record FleetDeploymentPreviewRead(FleetDeploymentQuery Query, bool Legal, string? Reason, bool IsReversed, FleetDeploymentCarRead[] Cars);
public sealed record DeployFleetCommand(FleetDeploymentQuery Query) : CommandPayload;
public sealed record FleetTradeQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, ContentBindingRead? Definition, int Length, int Quantity, long TrainId);
public sealed record FleetTradePreviewRead(FleetTradeQuery Query, long Price, long NormalCapacity, long SeatedCapacity, long PackedCapacity);
public sealed record TradeFleetCommand(FleetTradeQuery Query, long ExpectedPrice) : CommandPayload;
public sealed record RenameFleetCommand(long TrainId, long ExpectedRevision, string Name) : CommandPayload;
public sealed record ManageFleetControllerCommand(string Action, long ControllerId, long ExpectedRevision,
    string Name, ContentBindingRead? Provider, FleetHarborRead[]? Harbors, PositionRead? Location = null,
    FleetJunctionRead[]? Junctions = null, long? ExpectedGeometryRevision = null) : CommandPayload;
public sealed record AssignFleetControllerCommand(string TargetKind, long TargetId, long ExpectedRevision,
    long ControllerId, long ExpectedControllerRevision) : CommandPayload;
public sealed record ManageFleetGroupCommand(string Action, string TargetKind, long TargetId, long ExpectedRevision,
    string Name, long? ParentId, long? ExpectedParentRevision) : CommandPayload;
public sealed record EditFleetRuleCommand(long ControllerId, long ExpectedRevision, PositionRead Location,
    string SettingKind, string Operation, int Index, int Offset, FleetRuleRead? Rule, long? ExpectedGeometryRevision = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RulesBase64 = null) : CommandPayload;
public sealed record AcquireControlCommand(string TrainId) : CommandPayload;
public sealed record ReleaseControlCommand(string TrainId, string LeaseId) : CommandPayload;
public sealed record RunCommand : CommandPayload;
public sealed record PauseCommand : CommandPayload;
public sealed record StepCommand : CommandPayload;
public sealed record SetPlaybackRateCommand(double Rate) : CommandPayload;
public sealed record RenameStationCommand(string StationId, long ExpectedRevision, string Name) : CommandPayload;
public sealed record BuildTrackCommand(PositionRead Position, string Shape) : CommandPayload;
public sealed record RemoveTrackCommand(PositionRead Position, long ExpectedRevision) : CommandPayload;
// Exact station contribution identity includes its authored orientation.
public sealed record CityHalfSelectionRead(string Side, int Direction, int Color);
public sealed record FixedCityQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, PositionRead Position, DefinitionRead? Definition,
    long OwnerId, long ExpectedOwnerRevision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Height = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CityHalfSelectionRead? Half = null);
public sealed record FixedCityPreviewRead(FixedCityQuery Query, bool Legal, string? Reason, long Cost,
    PositionRead[] Positions, RailwayLossRead[] Losses);
public sealed record EditFixedCityCommand(FixedCityQuery Query, long ExpectedCost) : CommandPayload;
public sealed record StationBuildingQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, PositionRead Position, DefinitionRead? Definition,
    long StationId, long ExpectedStationRevision);
public sealed record StationBuildingPreviewRead(StationBuildingQuery Query, bool Legal, string? Reason, long Cost,
    PositionRead[] Positions, RailwayLossRead[] Losses);
public sealed record EditStationBuildingCommand(StationBuildingQuery Query, long ExpectedCost) : CommandPayload;
public sealed record PassageQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, PositionRead From, PositionRead To, string Material, string Part = "passage");
public sealed record PassagePreviewRead(PassageQuery Query, bool Legal, string? Reason, long Cost, PositionRead[] Positions);
public sealed record EditPassageCommand(PassageQuery Query, long ExpectedCost) : CommandPayload;
public sealed record ThinPlatformQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, PositionRead Position, int Direction, int Length, bool Roof,
    long PlatformId, long ExpectedPlatformRevision);
public sealed record ThinPlatformPreviewRead(ThinPlatformQuery Query, bool Legal, string? Reason, long Cost,
    PositionRead[] Positions);
public sealed record EditThinPlatformCommand(ThinPlatformQuery Query, long ExpectedCost) : CommandPayload;
public sealed record WidePlatformQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, long ExpectedMinute,
    string ExpectedContentVersion, string Action, PositionRead Position, int Direction, int Length, bool SecondLane,
    long PlatformId, long ExpectedPlatformRevision);
public sealed record WidePlatformPreviewRead(WidePlatformQuery Query, bool Legal, string? Reason, long Cost,
    PositionRead[] Positions);
public sealed record EditWidePlatformCommand(WidePlatformQuery Query, long ExpectedCost) : CommandPayload;
public sealed record PlatformPropertiesQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision,
    string ExpectedContentVersion, long PlatformId, long ExpectedPlatformRevision);
public sealed record PlatformHostCandidateRead(long Id, long Revision, PositionRead Location, bool IsStation,
    long StationId, long StationRevision, PositionRead StationLocation);
public sealed record PlatformPropertiesRead(PlatformPropertiesQuery Query, PlatformHostCandidateRead[] Candidates);
// OwnBell: see StationPlatformRead.
public sealed record EditPlatformPropertiesCommand(PlatformPropertiesQuery Query, string Name, DefinitionRead Bell,
    long? HostId, long ExpectedHostRevision, long ExpectedStationRevision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? OwnBell = null) : CommandPayload;
// The world's default departure bell (not ExAV), Owner only. Expected is the bell the
// Owner saw; a different current value is staleRevision.
public sealed record ConfigureDefaultBellCommand(DefinitionRead Expected, DefinitionRead Bell) : CommandPayload;
// The world's name, author and description, Owner only. Expected is what the Owner saw.
public sealed record ConfigureWorldInfoCommand(WorldInfoRead Expected, WorldInfoRead Info) : CommandPayload;
public sealed record RemovalQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, string ExpectedContentVersion,
    PositionRead Position, long ExpectedEntityId, long ExpectedEntityRevision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PositionRead? End = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ExpectedMinute = null);
public sealed record RemoveObjectCommand(RemovalQuery Query) : CommandPayload;
public sealed record RemovalSkipRead(PositionRead Position, string Reason);
public sealed record RemovalPreviewRead(RemovalQuery Query, bool Legal, string? Reason, string ObjectKind,
    PositionRead[] Positions, PositionRead[] Path, RemovalSkipRead[] Skipped);
public sealed record SetControllerCommand(string TrainId, long ExpectedRevision, string Controller, string LeaseId) : CommandPayload;
public sealed record ControllerInputCommand(string TrainId, long InputSequence, bool Pass, bool Depart,
    bool Reverse, bool Left, bool Right, bool Reset, string LeaseId) : CommandPayload;

// Nested snapshots retain the same discriminator as standalone snapshots.
public sealed class NestedSnapshotConverter : JsonConverter<SnapshotMessage>
{
    public override SnapshotMessage Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        => JsonSerializer.Deserialize<WireMessage>(ref reader, options) as SnapshotMessage
            ?? throw new JsonException("Expected a snapshot message.");
    public override void Write(Utf8JsonWriter writer, SnapshotMessage value, JsonSerializerOptions options)
        => JsonSerializer.Serialize<WireMessage>(writer, value, options);
}

// H/V row-major cells. Domain enums have explicit portable string identities.
public sealed record TerrainCellRead(int Ground, string Surface);
public sealed record TerrainTreeRead(int X, int Y, int Sprite);
public sealed record ForestRead(DefinitionRead Definition, TerrainTreeRead[] Trees);
public sealed record TerrainOccupantRead(long EntityId, string Kind, int NE, int SE, int SW, int NW,
    ForestRead? Forest, int CreekConnections);
public sealed record TerrainProvenanceRead(string Profile, string Source, string RequestHash, string RequestJson);
// Name, author and description as a whole: an absent member is an empty one. A terrain delta
// has it only when it changed.
public sealed record WorldInfoRead(string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Author = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);
public sealed record TerrainRead(string Name, int WaterLevel, bool ConstructionMode, long GeometryRevision,
    long NextEntityId, TerrainProvenanceRead Provenance, TerrainCellRead[] Cells, TerrainOccupantRead[] Occupants,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Author = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);
public sealed record TerrainCellChangeRead(int Index, int Ground, string Surface);
public sealed record TerrainDeltaRead(int WaterLevel, bool ConstructionMode, long GeometryRevision, long NextEntityId,
    TerrainCellChangeRead[] Cells, TerrainOccupantRead[] Occupants,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorldInfoRead? Info = null);

// Packed actual terrain; byte arrays use canonical base64 in JSON.
public sealed record PackedTerrainRead(string Encoding, string Name, int WaterLevel, bool ConstructionMode,
    long GeometryRevision, long NextEntityId, TerrainProvenanceRead Provenance,
    DefinitionRead[] Definitions, byte[] Cells, int OccupantCount, byte[] Occupants,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Author = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);

// Additive terrain tool contract; durable state uses Save9 / protocol7.
public sealed record CornerTerrainQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, PositionRead Position,
    string Action, int? OffsetX = null, int? OffsetY = null, CornerTerrainSite[]? Stroke = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RectangleTerrainSelection? Rectangle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefinitionRead? Forest = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ExpectedMinute = null);
public sealed record RectangleTerrainSelection(PositionRead End, bool Soft = false);
public sealed record CornerTerrainSite(PositionRead Position, string Action, int? OffsetX = null, int? OffsetY = null);
public sealed record EditCornerCommand(CornerTerrainQuery Query) : CommandPayload;
public sealed record SetAuthoringModeCommand(long ExpectedGeometryRevision, bool Enabled) : CommandPayload;
public sealed record CornerTerrainChangeRead(PositionRead Position, int BeforeGround, int AfterGround,
    int BeforeNE, int BeforeSE, int BeforeSW, int BeforeNW, int AfterNE, int AfterSE, int AfterSW, int AfterNW,
    bool Remove, bool LosesForest, bool LosesOwnership);
public sealed record CornerTerrainPreviewRead(long WorldEpoch, long GeometryRevision, PositionRead Position,
    string Action, bool Legal, string? Reason, long Cost, CornerTerrainChangeRead[] Changes, CornerTerrainSkipRead[] Skipped,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AuthoringDecorationRead[]? Decorations = null);
public sealed record AuthoringDecorationRead(PositionRead Position, ForestRead? Forest, int CreekConnections);
public sealed record CornerTerrainSkipRead(PositionRead Position, string Reason);

// Additive normal-track task; prices and candidate graphs are never command inputs.
public sealed record RailwayQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, string ExpectedContentVersion,
    PositionRead From, PositionRead To, string Action, string Routing, string Infrastructure = "normal", string TunnelRouting = "exact", string SignalType = "{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}", int SignalDirection = 0, string PoleType = "{DDF7F835-8100-45fd-8AE7-EC498796D387}", string StationaryType = "", string Speed = "low", bool SpeedSlope = false, int SpeedClimb = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PositionRead[]? Via = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ExpectedMinute = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefinitionRead? RoadDefinition = null,
    // Infrastructure "car" (Protocol 19, STRETCH-ROAD-CARS): the DummyCar
    // contribution and colour variation to place; both null for removal.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CarType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CarColor = null,
    // Infrastructure "accessory" (additive to Protocol 20): the RoadAccessory
    // contribution to place; null for removal.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccessoryType = null,
    // Infrastructure "road" (additive to Protocol 20, STRETCH-DIAGONAL-ROADS):
    // legs may also run diagonally, as a staircase of corners.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Diagonal = false);
public sealed record EditRailwayCommand(RailwayQuery Query) : CommandPayload;
// Points is the complete new set for this pass-monitor signal; Expected is the set it replaces.
public sealed record LinkSignalCommand(PositionRead Signal, PositionRead[] Expected, PositionRead[] Points) : CommandPayload;
public sealed record RoadPatternRead(DefinitionRead Definition, int Mask);
public sealed record RailwayRouteCellRead(PositionRead Position, int? BeforePattern, int? AfterPattern, bool ProtectedByCar,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoadPatternRead? BeforeRoad = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoadPatternRead? AfterRoad = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RoadCost = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CreatesCrossing = null);
public sealed record RailwayLossRead(string Kind, PositionRead Position, long OwnerId, long? SupportedOwnerId);
public sealed record RailwayPreviewRead(RailwayQuery Query, bool Legal, string? Reason, long Cost, bool ReverseBend,
    RailwayRouteCellRead[] Cells, PositionRead[] AddedPiers, RailwayLossRead[] Losses);

public sealed record SlopeQuery(long ExpectedWorldEpoch, long ExpectedGeometryRevision, string ExpectedContentVersion,
    PositionRead Position, int Climb, string Action,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ExpectedMinute = null);
public sealed record EditSlopeCommand(SlopeQuery Query) : CommandPayload;
public sealed record SlopeMemberRead(PositionRead Position, string Kind, int? Pattern, bool DrawGroundBelow, bool DrawGroundAbove);
public sealed record SlopeRailPositionRead(int Level, PositionRead Position, int Pattern, int ZDiff, int ZAngle);
public sealed record SlopePreviewRead(SlopeQuery Query, bool Legal, string? Reason, long Cost, PositionRead Base, int Climb,
    SlopeMemberRead[] Members, SlopeRailPositionRead[] Rails, PositionRead[] AddedPiers, RailwayLossRead[] Losses);

// Complete bounded railway/account publication, replaced atomically on every mixed delta.
// Terrain geometry and railway geometry have separate revisions and allocator high-water marks.
public sealed record CornersRead(int NE, int SE, int SW, int NW);
public sealed record RailComponentRead(DefinitionRead Definition, int Pattern, int Variant, CornersRead? TerrainBackup,
    int Direction, long? ControllerId);
public sealed record RoadComponentRead(DefinitionRead Definition, int Edges);
// Color: present exactly for a DummyCar accessory (Save 15, STRETCH-ROAD-CARS).
public sealed record AccessoryComponentRead(DefinitionRead Definition, int Direction,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Color = null);
public sealed record CarComponentRead(DefinitionRead Definition, long TrainId, long CarId);
public sealed record TrafficRead(RailComponentRead? Rail, RoadComponentRead? Road, AccessoryComponentRead? Accessory,
    CarComponentRead? Car, DefinitionRead? Platform);
public sealed record ConstructionCellRead(int State, int Ground, bool NeedsDoor);
public sealed record RailwayVoxelRead(PositionRead Position, long OwnerId, string Kind, TrafficRead? Traffic,
    DefinitionRead? Definition, int Sprite, bool DrawGroundBelow, bool DrawGroundAbove, long? SupportedOwnerId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConstructionCellRead? Construction = null);
public sealed record SlopeOwnerRead(long EntityId, int Climb);
public sealed record AccountTransactionRead(long Sequence, long WorldRevision, long AbsoluteMinute, string Operation,
    string Genre, long Expenditure, long TopUps, long CashAfter,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long Revenue = 0);
// Transactions is the bounded recent journal. Baseline, absent until the journal
// first overflows, carries what older entries folded into.
public sealed record ConstructionAccountsRead(long InitialCash, long BankruptcyIncrement, AccountTransactionRead[] Transactions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccountBaselineRead? Baseline = null,
    // Written only as true: the game ends when funds run out. Absent means rescues.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? HardBankruptcy = null);
public sealed record AccountBaselineRead(long TopUps, AccountTransactionRead Last, AccountGenreHistoryRead[] History);
public sealed record AccountGenreHistoryRead(string Genre, AccountRecorderRead Sales, AccountRecorderRead Expenditures);
public sealed record AccountRecorderRead(long Day, long Month, long Year, long Yesterday, long LastMonth, long LastYear,
    long[] DayAgo, long[] MonthAgo);
public sealed record MixedRead(long GeometryRevision, long NextEntityId, RailwayVoxelRead[] Voxels, SlopeOwnerRead[] Slopes,
    ConstructionAccountsRead Accounts, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SpeedLimitsRead? SpeedLimits = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FleetRead? Fleet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedQueueRead? Queue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StationGraphRead? StationGraph = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CityRead? City = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EconomyRead? Economy = null,
    // The default departure bell; absent means the standard bell.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefinitionRead? DefaultBell = null,
    // Shared seasonal weather; absent means initial Clear (changedMinute 0).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WeatherRead? Weather = null,
    // Absent when a world has none: links of pass-monitor signals, track reserved by block signals, and the
    // trains held at block signals in the order they came. The last is saved only; live play does not send it.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SignalLinkRead[]? SignalLinks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RouteReservationRead[]? RouteReservations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long[]? SignalQueue = null);
public sealed record SignalLinkRead(PositionRead Signal, PositionRead Point);
public sealed record RouteReservationRead(long TrainId, PositionRead[] Voxels);
public sealed record WeatherRead(string Kind, long ChangedMinute);
public sealed record SpeedLimitsRead(PositionRead[] Low, PositionRead[] Medium, PositionRead[] Fast);

// Explicit data-only fleet contract. IDs/counters use the canonical Int64 converter.
public sealed record ContentBindingRead(string PackId, string Version, string ContributionId);
public sealed record FleetPoseRead(string Kind, PositionRead? Location, int? Heading, int? Countdown);
public sealed record FleetCarRead(long Id, long Revision, int OriginalIndex, DefinitionRead Definition, FleetPoseRead State);
public sealed record FleetTrainRead(long Id, long Revision, string Name, ContentBindingRead Definition, long GroupId,
    long? ControllerId, FleetCarRead[] Cars, bool IsReversed, string State, int Passengers,
    FleetPoseRead? BoardingOrigin, bool Forwarding, int MoveCount, int StopCallCount, long? PurchaseMinute);
public sealed record FleetGroupRead(long Id, long Revision, string Name, long? ParentId, long? ControllerId, long[] Members);
public sealed record FleetRuleRead(int Month, int Day, int DayOfWeek, int Hour, int Minutes, string Action);
public sealed record FleetJunctionRead(PositionRead Location, string DefaultRoute,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FleetRuleRead[]? Rules = null);
public sealed record FleetHarborRead(PositionRead Location, string Kind, int Minutes, bool Reverse,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FleetRuleRead[]? Rules = null);
public sealed record FleetControllerRead(long Id, long Revision, string Name, string Kind, ContentBindingRead? Provider, FleetHarborRead[] Harbors,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FleetJunctionRead[]? Junctions = null);
public sealed record ConfigureFleetColorCommand(long ExpectedRevision, FleetColorTestRead Configuration) : CommandPayload;
public sealed record FleetColorTestRead(long Revision, DefinitionRead Template, string Body, string Line1, string Line2, string Line3);
public sealed record FleetRead(long RootGroupId, FleetTrainRead[] Trains, FleetGroupRead[] Groups, FleetControllerRead[] Controllers,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FleetColorTestRead? ColorTest = null);
public sealed record MixedActionRead(long Registration, long Order, long DueMinute, string HandlerId, long Interval);
public sealed record MixedQueueRead(long NextOrder, MixedActionRead[] Pending);

// Ephemeral presentation history; never part of a durable world/save.
// One committed voxel move of every car, packed. Path holds six numbers per car:
// the x, y, z and heading it left, the heading it left and arrived with, and the
// heading it will leave the arrival voxel with. The arrival voxel follows from the
// departure, that heading and the departure slope. Slopes holds two numbers per car,
// departure then arrival: climb * 2 + level on a slope voxel, else -1. It is absent
// when no car touches a slope. Reversed is the train's orientation.
// Cars leaves out those that are past the edge of the map before and after the move.
// A car that crosses the edge starts or ends in the voxel just past it.
// A train that reverses and moves in the same minute records that move in its new
// orientation and order, from the place where it stood.
// Empty Cars marks a train discontinuity (such as a reversal without a move). A train
// that is wholly past the edge records no steps.
public sealed record TrainMotionStepRead(long Sequence, long Minute, long TrainId, int Duration, bool Reversed, long[] Cars, int[] Path,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Slopes = null);
public sealed record TrainMotionRead(long Sequence, bool Reset, TrainMotionStepRead[] Steps);

// Canonical P6 state. Array order is durable, including host children and yards.
public sealed record StationLogRead(int Today, int Yesterday, double ThisWeek, double LastWeekPerDay);
public sealed record StationPassengersRead(int Gone, int AccumulatedLoaded, int AccumulatedUnloaded);
public sealed record StationBuildingRead(long Id, long Revision, DefinitionRead Definition, PositionRead Location,
    string Name, long[] Children, StationPassengersRead Passengers, StationLogRead Imports, StationLogRead Exports,
    StationLogRead Trains, MixedActionRead? HourTimer, MixedActionRead? DayTimer);
public sealed record PlatformOutlookRead(string Kind, string Material, bool Bridge, bool Upward);
public sealed record PlatformYardRead(long TrafficOwnerId, PositionRead Location, int Lane, int Index, bool Roof, PlatformOutlookRead Outlook);
// The standard bell means that the platform rings the world's default bell (DefaultBell),
// unless OwnBell is true: then a player chose the standard bell itself. It is written only
// as true, so older saves read as platforms without a bell of their own.
public sealed record StationPlatformRead(long Id, long Revision, string Kind, PositionRead Location, int Direction,
    int Length, string Name, bool Roof, bool Lane0, bool Lane1, DefinitionRead Bell, long? HostId,
    long[] Children, PlatformYardRead[] Yards, MixedActionRead? DayTimer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? OwnBell = null);
public sealed record StationPassageRead(long TrafficOwnerId, PositionRead Location, int Direction, string Material);
public sealed record StationGraphRead(int NextStationName, int NextPlatformName, StationBuildingRead[] Buildings,
    StationPlatformRead[] Platforms, StationPassageRead[] Passages, StationListenerRead[] Listeners, StationListenerMembershipRead[] ListenerMemberships);
public sealed record StationListenerRead(long ProviderId, long[] Stations,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StationProviderRead? Provider = null);
public sealed record StationProviderRead(PopulationRead Population, int LandValue, int XYSize, int ZSize, bool Special, string Input);
public sealed record PopulationRead(string Kind, int Base, int Factor, int Entering, PopulationRead[] Children, int[][] Tables);
public sealed record StationListenerMembershipRead(long StationId, long[] Providers);

// Read-only current-state query, independent of the saved station graph.
public sealed record StationInformationQuery(long ExpectedWorldEpoch, long ExpectedRevision, long ExpectedMinute,
    long StationId, long PlatformId, long TrainId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Latest = false);
public sealed record StationInformationRead(StationInformationQuery Query, int? Demand, int? Waiting,
    int? AverageBoarded, int? AverageAlighted, int? StopIndex, int? YardIndex, long? ControllerId, string Reason, int WaitMinutes, long ObservedRevision, long ObservedMinute);

// Read-only: what a block signal answers the train standing at it now.
public sealed record SignalStatusQuery(long ExpectedWorldEpoch, PositionRead Signal);
/// <param name="Cars">Cars of a train stopped here that stand clear of the nearest junction behind the signal.</param>
/// <param name="TrainId">The train standing at the signal and facing it.</param>
/// <param name="WaitingFor">The trains on its way, nearest first. Empty when it may go.</param>
/// <param name="Complete">False when the route is too long to find its end.</param>
public sealed record SignalStatusRead(SignalStatusQuery Query, int Cars, long? TrainId, long[] WaitingFor, int RouteLength, bool Complete);
