using System.Text.Json.Serialization;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-04: the typed legacy world model. LegacyWorldMapper fills it from an adapted
// LegacyWorld (P10-03). Every record keeps the source object ID of the ExAV object it was read
// from (SourceId, and *Id/*Ids for references), so P10-05 to P10-07 can resolve, omit and
// report by object. Contribution IDs are kept as written (strings); nothing is resolved here.
// See doc/parity/parity-legacy-import-model.md.

/// <summary>A voxel coordinate (ExAV <c>freetrain.world.Location</c>).</summary>
public readonly record struct LegacyLocation(int X, int Y, int Z)
{
    public override string ToString() => $"({X},{Y},{Z})";
}

/// <summary>An ExAV direction index 0–7: N, NE, E, SE, S, SW, W, NW (<c>Direction.directions</c>).</summary>
public readonly record struct LegacyDirection(int Index)
{
    public static readonly string[] Names = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    public override string ToString() => Names[Index];
}

/// <summary>An absolute ExAV time in minutes (<c>Time.currentTime</c>, signed Int64).</summary>
public readonly record struct LegacyTime(long Minutes);

// ------------------------------------------------------------------------------------------------ voxels

public enum LegacyVoxelKind
{
    Mountain, Terrace, Traffic, BridgePier, SlopeFiller, SlopeSupport, Land, LandProperty, FatPlatform,
    Structure, ConstructionSite, HalfVoxel,
    /// <summary>A voxel type the port does not know (unported plugin code); omitted (P10-04 cascade unknown-placed-type).</summary>
    Unknown,
}

/// <summary>One entry of <c>World.voxels</c> (<c>SparseVoxelArray</c>). The array is indexed by ExAV's
/// isometric (h, v, z) coordinates; <see cref="Location"/> is the (x, y, z) location <c>World.toXYZ</c>
/// gives for the entry's index position, checked against the voxel's own <c>loc</c>. <see cref="OwnerId"/> is the object the voxel belongs to: the structure, platform,
/// construction site, slope entity or (for a pier) the traffic voxel it supports.</summary>
public sealed record LegacyVoxelEntry(int SourceId, LegacyLocation Location, LegacyVoxelKind Kind, string TypeName, int? OwnerId);

/// <summary>The four fence slots of a voxel (<c>AbstractVoxelImpl.fence</c>, indexed N/E/S/W by
/// <c>Direction.index / 2</c>): a fence contribution ID or null each.</summary>
public sealed record LegacyFences(IReadOnlyList<string?> Slots, bool Show)
{
    public bool Any => Slots.Any(s => s is not null);
}

/// <summary>A terrain voxel. ExAV packs the corner heights as <c>(NE&lt;&lt;12)|(SE&lt;&lt;8)|(SW&lt;&lt;4)|NW</c>.</summary>
public sealed record LegacyMountainVoxel(int SourceId, LegacyLocation Location, short HeightData, long TreePrice, bool Owned, LegacyFences Fences)
{
    public int NorthEast => (HeightData >> 12) & 15;
    public int SouthEast => (HeightData >> 8) & 15;
    public int SouthWest => (HeightData >> 4) & 15;
    public int NorthWest => HeightData & 15;
    /// <summary>The trees planted here, or null. Flat ground with trees is a terrain voxel too.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public LegacyTrees? Trees { get; init; }
}

/// <summary>Trees on a terrain voxel (<c>MountainVoxel.setTrees</c>), as (dx, dy, sprite) triples. ExAV's ForestBuilder
/// saves the pictures it draws, not its contribution ID: <see cref="Picture"/> is that of the trees (null if it cannot be
/// read) and <see cref="GroundPicture"/> that of the ground under them, if any.</summary>
/// <param name="Contribution">The installed forest the cascade matched to the pictures.</param>
public sealed record LegacyTrees(string? Picture, string? GroundPicture, IReadOnlyList<byte> Patterns, string? Contribution = null);

public sealed record LegacyTerraceVoxel(int SourceId, LegacyLocation Location, IReadOnlyList<byte> Heights, LegacyFences Fences);

// ------------------------------------------------------------------------------------------------ track

public enum LegacyRailPatternGroup { Single, Junction, Slope, UndergroundSlope }

/// <summary>A built-in rail pattern (<c>RailPattern</c>, pinned 883cf7d): IDs 0–11 single, 12–27
/// junction, 28–43 slope and 44–59 underground slope. <see cref="Directions"/> are the direction
/// indices the rails extend to.</summary>
public sealed record LegacyRailPattern(int Id, LegacyRailPatternGroup Group, IReadOnlyList<int> Directions, int? ClimbDirection, int? Level, int? ZDiff);

public enum LegacyRailKind
{
    Single, Junction, Slope, Bridge, Tunnel, SteelSupported, Garage, Signal, Passageway,
    /// <summary>A track lane of a thin or fat platform (<c>YardRailRoad</c>).</summary>
    PlatformLane,
}

public enum LegacyPlatformOutlook { Plain, Stair, Passageway }

/// <summary>The rail road of a traffic voxel. Fields after <see cref="Pattern"/> are present only
/// for the kinds that have them.</summary>
public sealed record LegacyRail(int SourceId, LegacyRailKind Kind, string TypeName, LegacyRailPattern Pattern)
{
    public int? PictureIndex { get; init; }
    /// <summary>Tunnel: the four corner heights and the south-or-west side.</summary>
    public IReadOnlyList<byte>? TunnelHeights { get; init; }
    public LegacyDirection? TunnelSide { get; init; }
    /// <summary>Slope: the shared <c>SlopeEntity</c> and its cube.</summary>
    public int? SlopeEntityId { get; init; }
    public LegacyLocation? SlopeCorner { get; init; }
    public LegacyLocation? SlopeSize { get; init; }
    /// <summary>Signal: its contribution and facing.</summary>
    public string? SignalContribution { get; init; }
    public LegacyDirection? SignalDirection { get; init; }
    /// <summary>Platform lane: the platform and the lane's index along it.</summary>
    public int? PlatformId { get; init; }
    public int? LaneIndex { get; init; }
    /// <summary>Thin platform lane: outlook, roof, and the outlook's own fields.</summary>
    public LegacyPlatformOutlook? Outlook { get; init; }
    public bool? HasRoof { get; init; }
    public bool? StairUpward { get; init; }
    public bool? PassagewayHasBridge { get; init; }
    public int? PassagewayRailType { get; init; }
}

/// <summary><c>RoadStyle</c>: MajorRoadType, SidewalkType, lanes and option (all bytes).</summary>
public readonly record struct LegacyRoadStyle(byte Type, byte Sidewalk, byte Lanes, byte Option);

/// <summary>A road on a traffic voxel (<c>AbstractRoadContributionImpl+RoadImpl</c>). ExAV keeps the
/// style twice (the impl's and <c>Road._style</c>); both are kept as written. <see cref="Directions"/>
/// is <c>RoadPattern.dirs</c>, one bit per direction.</summary>
public sealed record LegacyRoad(int SourceId, string TypeName, string? Contribution, LegacyRoadStyle Style, LegacyRoadStyle ImplStyle, byte Directions);

public enum LegacyAccessoryKind { ElectricPole, RailroadCrossing, ParkedCar, RoadAccessory }

/// <summary><c>TrafficVoxel.Accessory</c>. A railroad crossing has no contribution; the port derives
/// crossings from track and road, so its state is kept for the report only.</summary>
public sealed record LegacyAccessory(int SourceId, LegacyAccessoryKind Kind, string TypeName, string? Contribution, int? Index, int? Color);

public sealed record LegacyTrafficVoxel(int SourceId, LegacyLocation Location, LegacyRail? Rail, LegacyRoad? Road, LegacyAccessory? Accessory, LegacyFences Fences);

/// <summary>A voxel ExAV derives from another object: a bridge pier under a traffic voxel, or a
/// slope's filler and support voxels. The port rebuilds them from their owner.</summary>
public sealed record LegacyDerivedVoxel(int SourceId, LegacyLocation Location, LegacyVoxelKind Kind, string TypeName, int OwnerId, LegacyFences Fences);

// ------------------------------------------------------------------------------------------------ land

public enum LegacyLandKind { Static, Creek, Forest, RiceField, VinylHouse }

/// <summary>A land voxel holding a land contribution, with its ownership, fences and listener.</summary>
public sealed record LegacyLandVoxel(int SourceId, LegacyLocation Location, LegacyLandKind Kind, string TypeName, string? Contribution,
    bool Owned, LegacyFences Fences, int? ListenerId)
{
    public int? CreekDirection { get; init; }
    public IReadOnlyList<byte>? ForestPatterns { get; init; }
    public int? VinylHouseIndex { get; init; }
    /// <summary>Rice field: <c>RiceFieldVoxel.xIndex</c>/<c>yIndex</c> (P10-08 amendment).</summary>
    public int? RiceX { get; init; }
    public int? RiceY { get; init; }
}

/// <summary>Owned land without content (<c>LandPropertyVoxel</c>).</summary>
public sealed record LegacyLandPropertyVoxel(int SourceId, LegacyLocation Location, LegacyFences Fences);

/// <summary>P10-06: unowned bare ground that keeps the fences of its omitted land content (the port's
/// fence host). <see cref="SourceId"/> is the omitted voxel's.</summary>
public sealed record LegacyFenceHost(int SourceId, LegacyLocation Location, LegacyFences Fences);

// ------------------------------------------------------------------------------------------------ stations

/// <summary>A station transport log; <c>lastweekperday</c> is the stable field (0.4's <c>lastweek</c>
/// is dropped and this defaulted, PROFILE-F03).</summary>
public sealed record LegacyTransportLog(int Today, int Yesterday, double ThisWeek, double LastWeekPerDay);

public enum LegacyPlatformKind { Thin, Fat }

/// <summary>A platform. <see cref="Detached"/>: none of its lanes or voxels is in the world (MODEL-F08).
/// <see cref="HostId"/> is <c>Platform._host</c>, a <c>PlatformHost</c>: a station or another platform
/// (ExAV platforms form a host tree whose root is a station, CASCADE-F05).</summary>
public sealed record LegacyPlatform(int SourceId, LegacyPlatformKind Kind, string TypeName, string Name, LegacyLocation Location,
    LegacyDirection Direction, int Length, string? BellContribution, int? HostId, LegacyTimerHandle? RepeatHandle,
    IReadOnlyList<int> LaneRailIds, IReadOnlyList<int> PlatformVoxelIds)
{
    public bool Detached { get; init; }
}

/// <summary>A station. <see cref="Contribution"/> is <c>Station.type</c>; <see cref="StructureContribution"/>
/// the hidden inherited <c>Structure.type</c> slot, kept as written. Old saves have the hour/day
/// handles (<c>repeatHandler1/24</c>), stable saves the aligned ones (<c>repeatHandler1just/24just</c>).</summary>
public sealed record LegacyStation(int SourceId, string TypeName, string? Contribution, string? StructureContribution, string Name,
    LegacyLocation BaseLocation, int GonePassengers, int AccumulatedUnloadedPassengers, int AccumulatedLoadedPassengers,
    LegacyTransportLog Trains, LegacyTransportLog Import, LegacyTransportLog Export,
    IReadOnlyList<int> ListenerIds, IReadOnlyList<int>? SpecialListenerIds,
    LegacyTimerHandle? HourHandle, LegacyTimerHandle? DayHandle, LegacyTimerHandle? HourJustHandle, LegacyTimerHandle? DayJustHandle)
{
    /// <summary>None of its voxels is in the world (MODEL-F08).</summary>
    public bool Detached { get; init; }
}

/// <summary>How a listener's population reach (<c>XYSize</c>, <c>ZSize</c>) is taken.</summary>
public enum LegacyListenerReach
{
    /// <summary>The sizes as written (stable saves).</summary>
    AsWritten,
    /// <summary>A 0.4 land listener: the sizes loaded as 0 (PROFILE-F04); the port uses (1, 1), the
    /// two-argument constructor every land creator calls (MODEL-F01).</summary>
    LandDefault,
    /// <summary>A 0.4 structure listener: the sizes loaded as 0; the port uses the footprint of the
    /// resolved structure contribution, as <c>PopulatedStructure</c> and <c>VarHeightBuilding</c>
    /// pass it (MODEL-F01, applied once P10-05 resolves the contribution).</summary>
    StructureFootprint,
}

/// <summary>A station listener (<c>StationListenerImpl</c>): the land or structure that sends
/// population to up to four stations. <see cref="Population"/> is the structure contribution ID
/// its population resolves through (IMPORT-F08). <see cref="XYSize"/> and <see cref="ZSize"/> are
/// as written; <see cref="Reach"/> says how the port takes them.</summary>
public sealed record LegacyStationListener(int SourceId, int? HolderId, LegacyLocation Location, IReadOnlyList<int> StationIds,
    string? Population, int XYSize, int ZSize, LegacyListenerReach Reach)
{
    /// <summary>A <c>SpecialStationListenerImpl</c> (a stadium's, P10-07a FIXTURE-F05): no reach sizes (0 here), and its
    /// population is the holder's own <c>Population</c> object, not a contribution (<see cref="Population"/> is null).</summary>
    public bool Special { get; init; }
}

// ------------------------------------------------------------------------------------------------ structures

public enum LegacyStructureKind { RailStationary, Commercial, VarHeightBuilding, HalfVoxel, Stadium }

/// <summary>One half of a half-voxel structure (<c>freetrain.world.structs.hv.ContributionReference</c>).</summary>
public sealed record LegacyHalfVoxelPart(int SourceId, string? Contribution, int PatternIndex, int ColorIndex, int HighlightIndex, int PlaceSide, LegacyDirection FrontFace);

/// <summary>A serialized soccer game, including games retained only by a pending clock callback.</summary>
public sealed record LegacyStadiumGame(int SourceId, int StadiumId, string? OpponentName, int OpponentStrength, int OpponentPopularity,
    LegacyTime Date, string? Score, int Audience, int ReturningAudience);

/// <summary>The soccer stadium's own state (source-derived in P10-07a; measured by the owner's stadium sample, P10-08).</summary>
public sealed record LegacyStadiumState(string? StadiumName, string? TeamName, int Strength, int Popularity, int Matches, int Wins, int Draws,
    int Capacity, IReadOnlyList<int> FutureGameIds, IReadOnlyList<int> PastGameIds, int? PopulationId, int? SpecialListenerId, LegacyTimerHandle? RepeatHandle)
{
    public IReadOnlyList<LegacyStadiumGame> Games { get; init; } = [];
    public int Base { get; init; } = 10;
    public int Entering { get; init; } = 10;
}

public sealed record LegacyStructure(int SourceId, LegacyStructureKind Kind, string TypeName, string? Contribution, LegacyLocation BaseLocation,
    IReadOnlyList<int> VoxelIds)
{
    /// <summary>Commercial: the hidden inherited <c>Structure.type</c> slot, kept as written.</summary>
    public string? StructureContribution { get; init; }
    public int? SubsidiaryId { get; init; }
    public int? ListenerId { get; init; }
    public int? Height { get; init; }
    public LegacyHalfVoxelPart? Fore { get; init; }
    public LegacyHalfVoxelPart? Back { get; init; }
    public LegacyStadiumState? Stadium { get; init; }
    /// <summary>None of its voxels is in the world (MODEL-F08).</summary>
    public bool Detached => VoxelIds.Count == 0;
}

/// <summary>A construction site's completion: the delegate target that builds the structure when the
/// site completes (the six ExAV creators), or none (a 0.4 site has a null handler).</summary>
public sealed record LegacyCompletion(int TargetId, string TargetType, string Method, string? Contribution, LegacyLocation? Location, int? Height, bool? Owned);

/// <summary>One placed construction voxel's progress (<c>ConstructionSite+VoxelImpl</c>): state (empty,
/// bone 1–3, walled, abandoned = 0–5), ground art (0–6) and whether its fence has a door.</summary>
public sealed record LegacySiteCell(int VoxelId, int State, int Ground, bool NeedsDoor);

public sealed record LegacyConstructionSite(int SourceId, LegacyLocation BaseLocation, LegacyLocation Size, int UncompletedVoxels,
    LegacyCompletion? Completion, IReadOnlyList<int> VoxelIds)
{
    /// <summary>The placed voxels' progress, in <see cref="VoxelIds"/> order (P10-08 amendment).</summary>
    public IReadOnlyList<LegacySiteCell> Cells { get; init; } = [];
    /// <summary>None of its voxels is in the world (MODEL-F08).</summary>
    public bool Detached => VoxelIds.Count == 0;
}

public sealed record LegacySubsidiary(int SourceId, int? OwnerId, bool IsOwned, long Price, long TotalLandValue);

// ------------------------------------------------------------------------------------------------ fleet

public enum LegacyCarStateKind { Unplaced, Inside, Outside }

public sealed record LegacyCarState(LegacyCarStateKind Kind, LegacyLocation? Location, LegacyDirection? Direction, int? TimeLeft);

public sealed record LegacyTrainCar(int SourceId, string? Contribution, int Index, LegacyCarState State);

/// <summary>A train controller reference: a singleton (simple or delegation) or a controller object.</summary>
public sealed record LegacyControllerRef(LegacyControllerKind Kind, int? ControllerId);

public enum LegacyControllerKind { Simple, Delegation, Tat, Manual, Unknown }

/// <summary>A train. <see cref="BoughtAt"/> is null for ExAV's starter trains and for 0.4/0.6 saves
/// (no purchase time is invented, ECON-D042).</summary>
public sealed record LegacyTrain(int SourceId, string? Contribution, string Name, IReadOnlyList<LegacyTrainCar> Cars, int State, string StateName,
    LegacyTime? BoughtAt, int StopCallCount, int MoveCount, bool Forwarding, bool IsReversed, int Passenger,
    LegacyCarState? PassengerSourceState, LegacyControllerRef? Controller, int? GroupId);

public sealed record LegacyTrainGroup(int SourceId, string Name, int? ParentId, LegacyControllerRef? Controller, IReadOnlyList<int> ItemIds);

public sealed record LegacyTimeMask(int Month, int Day, int DayOfWeek, int Hour, int Minutes);

/// <summary>A TAT rule: a time mask and the route (junction) or action (station) it selects.</summary>
public sealed record LegacyTatRule(int SourceId, LegacyTimeMask Mask, int Value);

public sealed record LegacyTatJunction(int SourceId, LegacyLocation Location, int DefaultRoute, IReadOnlyList<LegacyTatRule> Rules);

public enum LegacyTatHandlerKind { Pass, FixedDuration, OnceADay, Advanced }

public sealed record LegacyTatStationHandler(int SourceId, LegacyLocation Location, LegacyTatHandlerKind Kind, string TypeName)
{
    public long? DurationMinutes { get; init; }
    public bool? TurnAround { get; init; }
    public int? Minutes { get; init; }
    public long? MinimumStopMinutes { get; init; }
    public IReadOnlyList<LegacyTatRule>? Rules { get; init; }
}

/// <summary>A controller in <c>World.trainControllers</c>.</summary>
public sealed record LegacyTrainController(int SourceId, LegacyControllerKind Kind, string TypeName, string? Name, string? Contribution,
    IReadOnlyList<LegacyTatJunction> Junctions, IReadOnlyList<LegacyTatStationHandler> Stations);

// ------------------------------------------------------------------------------------------------ clock

/// <summary>A delegate target: the object a handler is bound to and the method (its declaring type as
/// written). The importer never invokes it; P10-06 maps reviewed pairs to typed port callbacks.</summary>
public sealed record LegacyHandler(int? TargetId, string? TargetType, string DeclaringType, string Method);

/// <summary>A returned <c>registerRepeated</c> handle: a delegate to <c>RepeatedTimer.onClock</c>.</summary>
public sealed record LegacyTimerHandle(int RepeatedTimerId);

public enum LegacyClockHandlerKind
{
    /// <summary>A repeated timer re-arming itself (<c>Clock+RepeatedTimer.onClock</c>).</summary>
    Repeated,
    /// <summary>A one-shot of a reviewed (target type, method) pair.</summary>
    OneShot,
    /// <summary>A pair no sample or review covers; kept for P10-06 to map or report.</summary>
    Unreviewed,
}

/// <summary>One <c>PriorityQueue</c> entry: due time, equal-time insertion order and handler.</summary>
public sealed record LegacyClockEntry(int SourceId, LegacyTime Due, int InsertionId, LegacyClockHandlerKind Kind, LegacyHandler Handler, int? RepeatedTimerId);

public sealed record LegacyRepeatedTimer(int SourceId, LegacyHandler Handler, long IntervalMinutes, bool Reviewed);

/// <summary>The world clock: current time, the next insertion ID and the queue in source order
/// (due time, then insertion ID: ExAV's <c>Entry.CompareTo</c>).</summary>
public sealed record LegacyClock(LegacyTime Current, int NextInsertionId, IReadOnlyList<LegacyClockEntry> Entries, IReadOnlyList<LegacyRepeatedTimer> RepeatedTimers);

// ------------------------------------------------------------------------------------------------ development and economy

/// <summary><c>LandValue</c> as written: three <c>float[H + 2, V + 2]</c> fields indexed by isometric
/// (h + 1, v + 1).</summary>
public sealed record LegacyLandValue(int SourceId, int H, int V, int Width, int Height, IReadOnlyList<float> Q, IReadOnlyList<float> Back, IReadOnlyList<float> Rho);

public sealed record LegacyPlan(int SourceId, string TypeName, string? Contribution, LegacyLocation? Location, int? Height);

public sealed record LegacySearchPlan(int SourceId, int? StationId, double Strength, int Vie, int Phase, IReadOnlyList<int> Work, LegacyLocation Scanning,
    int FinalPrice, LegacyPlan? Plan);

/// <summary>A cached land value (<c>DevelopmentAlgorithm.ULVs</c>, keyed by its cube's corner).</summary>
public sealed record LegacyUlv(int SourceId, LegacyLocation? Key, long LandValue, long EntityValue);

public sealed record LegacyDevelopment(int SourceId, IReadOnlyList<LegacyUlv> Ulvs, IReadOnlyList<LegacySearchPlan> StationPlans);

/// <summary>A <c>TransactionHistory.Recorder</c>: totals, and the day/month ring buffers (repaired
/// to zero for 0.4 saves, IMPORT-F10).</summary>
public sealed record LegacyRecorder(long Day, long Month, long Year, long Yesterday, long LastMonth, long LastYear,
    IReadOnlyList<long> DayAgo, IReadOnlyList<long> MonthAgo)
{
    /// <summary>The recorder object: its daily <c>onClock</c> timer targets it (P10-06 drops the timer with its history).</summary>
    public int SourceId { get; init; }
}

/// <summary>An accounting genre's history (<c>World.otherObjects</c>, keyed by the genre contribution).</summary>
public sealed record LegacyTransactionHistory(int SourceId, string? Genre, LegacyRecorder Sales, LegacyRecorder Expenditures);

public sealed record LegacyDebt(int SourceId, long Amount, LegacyTime? Due, string? Genre);

public sealed record LegacyAccount(long LiquidAssets, long TotalDebts, IReadOnlyList<LegacyDebt> Debts);

public enum LegacyBankInstrumentKind { Loan, Deposit }

/// <summary>A bank loan (<c>DebtEx</c>) or fixed deposit (source-derived: no sample holds one).</summary>
public sealed record LegacyBankInstrument(int SourceId, LegacyBankInstrumentKind Kind, string TypeName, string? Genre, long Corpus, double Interest,
    LegacyTime? Due, LegacyTime? Beginning, long? TotalPeriodMinutes, long? UnitPeriodMinutes, LegacyTime? LastUnitTime, bool Canceled,
    LegacyHandler? UnitHandler, LegacyTimerHandle? RepeatHandle)
{
    public long? InterestFixed { get; init; }
    public bool? AutoContinue { get; init; }
    public double? MinimumInterestRate { get; init; }
}

/// <summary><c>BankModule</c>. The totals are kept as written; P10-06 recomputes them from the
/// instruments and reports a difference (ECON-D011/D035).</summary>
public sealed record LegacyBank(int SourceId, long TotalDebt, long TotalDeposit, IReadOnlyList<LegacyBankInstrument> Loans, IReadOnlyList<LegacyBankInstrument> Deposits);

public sealed record LegacySubsidiaryMarket(int SourceId, string Key, IReadOnlyList<int> OnSaleIds);

public sealed record LegacyTrend(int CurrentLevel, int TurningLevel, int TargetLevel, double Attenuation, double Velocity, double Acceleration, int Steps);

public sealed record LegacyStockPrice(int Low, int High, int Start, int End);

public sealed record LegacyStockData(long MoneySpend, int Total, int InMarket, int Own, double DividendUnit, int CurrentPriceUnit,
    LegacyStockPrice Today, IReadOnlyList<LegacyStockPrice> Daily, IReadOnlyList<LegacyStockPrice> Monthly, int DataCounts);

public sealed record LegacyCompany(int SourceId, string Id, string Name, string BusinessType, LegacyStockData Stock, LegacyTrend Trend, long Capital,
    long SalesIdeal, int Brand, int Marketing, int Quality, int Rationality, int Development);

public sealed record LegacyBusinessType(int SourceId, string Id, string Name, LegacyTrend Trend)
{
    /// <summary><c>BusinessType._mkt_scale</c>: saved, and changed by market events (P10-08 amendment).</summary>
    public long MarketScale { get; init; }
}

/// <summary><c>System.Random</c>'s state as <c>RandomEx</c> saves it (<c>otherObjects[key+"rand"]</c>).</summary>
public sealed record LegacyRandomState(int SourceId, int Next, int NextP, IReadOnlyList<int> Seeds);

/// <summary>The stock market (<c>Economy</c>): typed companies, business types, trend, phases, random
/// state and timer handles. The event tables (<c>EventManager</c>) are a fixed plugin definition plus
/// a pending-event queue; their root is kept by ID for P10-06.</summary>
public sealed record LegacyStockMarket(int SourceId, int? EventsId, LegacyTrend BusinessTrend, int Phase1, int Phase2,
    IReadOnlyList<LegacyCompany> Companies, IReadOnlyList<LegacyBusinessType> BusinessTypes, LegacyRandomState? Random,
    LegacyTimerHandle? MajorHandle, LegacyTimerHandle? MinorHandle, int? ModuleId)
{
    /// <summary><c>EventManager.nextX_Day</c>: the day each of the eight event frequencies fires next
    /// (P10-08 amendment; empty when the events root is absent).</summary>
    public IReadOnlyList<long> NextEventDays { get; init; } = [];
}

/// <summary>nanashi's <c>RelationHolder</c>: each pair names the rail road of a pass-monitor signal and of a monitoring point.</summary>
public sealed record LegacySignalLinks(int SourceId, IReadOnlyList<(int SignalId, int PointId)> Links);

public sealed record LegacySpeedLimit(int SourceId, IReadOnlyList<LegacyLocation> Low, IReadOnlyList<LegacyLocation> Medium, IReadOnlyList<LegacyLocation> Fast);

// ------------------------------------------------------------------------------------------------ omissions, dropped state, references

public enum LegacyOmissionReason
{
    /// <summary>A placed object of a CLR type the port does not know (cascade unknown-placed-type).</summary>
    UnknownPlacedType,
    /// <summary>A source-derived placed type whose members are not those of the pinned source.</summary>
    UnexpectedLayout,
}

public sealed record LegacyOmission(int SourceId, string TypeName, LegacyOmissionReason Reason, string Where, LegacyLocation? Location);

/// <summary>State read and dropped (cascade dropped-state): the current BGM (IMPORT-F06; a temporary
/// BGM is a local file name, never opened) and the view options (OWNER-APPEARANCE).</summary>
public sealed record LegacyDroppedState(string? CurrentBgmContribution, string? CurrentBgmFile, int? NightSpriteMode, int VoxelChangeListeners);

/// <summary>Port state ExAV saves do not have, given its default (cascade dropped-state, P9 handoff):
/// city growth enabled, no colour-test override (ExAV keeps the colour test in a static).</summary>
public sealed record LegacyPortDefaults(bool GrowthEnabled, bool ColorTestOverride);

/// <summary>One contribution reference, for P10-05 to resolve and P10-06 to omit by family.</summary>
public sealed record LegacyContributionReference(int HolderId, string HolderType, string Slot, string Family, string Id);

/// <summary>A stated limit on continuing the ExAV world (SAVE-004).</summary>
public sealed record LegacyContinuationLimit(string Id, string Text);

// ------------------------------------------------------------------------------------------------ world

/// <summary>The typed legacy world (P10-04). Lists are in source object ID order, except
/// <see cref="Voxels"/> (index order: z, then block, then cell) and the clock queue (due order).</summary>
public sealed class LegacyWorldModel
{
    public required LegacyProfile Profile { get; init; }
    public required string Name { get; init; }
    public required LegacyLocation Size { get; init; }
    public required int WaterLevel { get; init; }
    /// <summary><c>World.groundLevels</c> as written: <c>byte[Size.X, Size.Y]</c> row-major, indexed by
    /// isometric (h, v) (<c>World.toHV</c>), not by (x, y).</summary>
    public required IReadOnlyList<byte> GroundLevels { get; init; }
    public required LegacyClock Clock { get; init; }

    public required IReadOnlyList<LegacyVoxelEntry> Voxels { get; init; }
    public required IReadOnlyList<LegacyMountainVoxel> Mountains { get; init; }
    public required IReadOnlyList<LegacyTerraceVoxel> Terraces { get; init; }
    public required IReadOnlyList<LegacyTrafficVoxel> Traffic { get; init; }
    public required IReadOnlyList<LegacyDerivedVoxel> DerivedVoxels { get; init; }
    public required IReadOnlyList<LegacyLandVoxel> Land { get; init; }
    public required IReadOnlyList<LegacyLandPropertyVoxel> LandProperty { get; init; }

    public required IReadOnlyList<LegacyPlatform> Platforms { get; init; }
    public required IReadOnlyList<LegacyStation> Stations { get; init; }
    public required IReadOnlyList<LegacyStationListener> Listeners { get; init; }
    public required IReadOnlyList<LegacyStructure> Structures { get; init; }
    public required IReadOnlyList<LegacyConstructionSite> ConstructionSites { get; init; }
    public required IReadOnlyList<LegacySubsidiary> Subsidiaries { get; init; }

    public required IReadOnlyList<LegacyTrain> Trains { get; init; }
    public required IReadOnlyList<LegacyTrainGroup> TrainGroups { get; init; }
    public required int RootTrainGroupId { get; init; }
    public required IReadOnlyList<LegacyTrainController> TrainControllers { get; init; }

    public required LegacyDevelopment Development { get; init; }
    public required LegacyLandValue LandValue { get; init; }
    public required LegacyAccount Account { get; init; }
    public required IReadOnlyList<LegacyTransactionHistory> Histories { get; init; }
    public required IReadOnlyList<LegacySubsidiaryMarket> SubsidiaryMarkets { get; init; }
    public required LegacyBank? Bank { get; init; }
    public required LegacyStockMarket? StockMarket { get; init; }
    public required LegacySpeedLimit? SpeedLimit { get; init; }
    public LegacySignalLinks? SignalLinks { get; init; }

    public required IReadOnlyList<LegacyContributionReference> Contributions { get; init; }
    public required IReadOnlyList<LegacyOmission> Omissions { get; init; }
    public required LegacyDroppedState Dropped { get; init; }
    public required LegacyPortDefaults Defaults { get; init; }
    public required IReadOnlyList<LegacyContinuationLimit> ContinuationLimits { get; init; }
    /// <summary>P10-06: fences left on unowned bare ground after its land content was omitted (cascade
    /// land-ownership), or saved on empty ground (<c>FenceBuilder+DummyVoxel</c>). The port keeps them on a fence host.</summary>
    public IReadOnlyList<LegacyFenceHost> FenceHosts { get; init; } = [];
}
