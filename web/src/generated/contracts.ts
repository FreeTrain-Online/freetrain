/* Generated from protocol/schema.json. Run deno task generate:contracts. */

export type GameDocument =
  | WireMessage
  | SpatialQuery
  | SpatialPreview
  | CornerTerrainQuery
  | CornerTerrainPreview
  | RailwayQuery
  | RailwayPreview
  | SlopeQuery
  | SlopePreview
  | RemovalQuery
  | RemovalPreview
  | FleetTradeQuery
  | FleetTradePreview
  | FleetDeploymentQuery
  | FleetDeploymentPreview
  | StationBuildingQuery
  | StationBuildingPreview
  | ThinPlatformQuery
  | ThinPlatformPreview
  | WidePlatformQuery
  | WidePlatformPreview
  | PlatformPropertiesQuery
  | PlatformProperties
  | PassageQuery
  | PassagePreview
  | StationInformationQuery
  | StationInformation
  | SignalStatusQuery
  | SignalStatus
  | CityQuery
  | CityPreview
  | FixedCityPreview
  | LandPreview
  | LandValueMapQuery
  | LandValueMap
  | EconomyPreview
  | AccountReportQuery
  | AccountReport
  | AccountHistoryReport
  | SubsidiaryMarketReport
  | BalanceSheet;
export type WireMessage =
  | Join
  | Command
  | Accepted
  | Rejected
  | Snapshot
  | Delta
  | Resync
  | Heartbeat
  | StateApplied
  | InputReset
  | SoundEvent
  | StateChunk
  | SessionOffer
  | DepartureBell
  | Presence
  | CheckpointStatus
  | WorldLoading;
export type Counter = string;
export type Money = string;
export type Heading = number;
export type EntityId = string;
/**
 * Pass-monitor signals and the monitoring points they watch, sorted by position.
 *
 * @minItems 1
 * @maxItems 4096
 */
export type SignalLinkList = [SignalLink, ...SignalLink[]];
/**
 * @minItems 24
 * @maxItems 24
 */
export type PopulationTable = [
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number,
  number
];
/**
 * Shared clock rate; 1 is 50 ms per game minute. 0.5/1/2 are ExAV Slow/Normal/Fast, 8 is Fastest (P9-04, P9-D004) and 0.125/0.25 are viewing presets.
 */
export type PlaybackRate = 0.125 | 0.25 | 0.5 | 1 | 2 | 8;
/**
 * Passengers waiting now at each station where somebody waits; derived, never saved.
 *
 * @minItems 1
 * @maxItems 65536
 */
export type StationWaitingList = [StationWaiting, ...StationWaiting[]];
/**
 * Why the host paused the clock by itself. Reads carry it until a successful run or minute, or a world replacement; absent means no halt.
 */
export type HaltReason =
  | "cityConsumerUnavailable"
  | "controllerUnavailable"
  | "minuteRejected"
  | "clockLimit"
  | "moneyLimit"
  | "economyConsumerUnavailable";
export type CommandPayload =
  | {
      kind: "run";
    }
  | {
      kind: "pause";
    }
  | {
      kind: "step";
    }
  | {
      kind: "renameStation";
      stationId: string;
      expectedRevision: Counter;
      name: string;
    }
  | {
      kind: "buildTrack";
      position: Position;
      shape:
        | "eastWest"
        | "northSouth"
        | "curveSE"
        | "curveSW"
        | "curveNE"
        | "curveNW"
        | "junctionE"
        | "buffer"
        | "normal0"
        | "normal1"
        | "normal2"
        | "normal3"
        | "normal4"
        | "normal5"
        | "normal6"
        | "normal7"
        | "normal8"
        | "normal9"
        | "normal10"
        | "normal11";
    }
  | {
      kind: "removeTrack";
      position: Position;
      expectedRevision: Counter;
    }
  | {
      kind: "setController";
      trainId: string;
      expectedRevision: Counter;
      controller: "automatic" | "manual";
      leaseId: string;
    }
  | {
      kind: "controllerInput";
      trainId: string;
      inputSequence: Counter;
      pass: boolean;
      depart: boolean;
      reverse: boolean;
      left: boolean;
      right: boolean;
      reset: boolean;
      leaseId: string;
    }
  | {
      kind: "acquireControl";
      trainId: string;
    }
  | {
      kind: "releaseControl";
      trainId: string;
      leaseId: string;
    }
  | {
      kind: "editCorner";
      query: CornerTerrainQuery;
    }
  | {
      kind: "setAuthoringMode";
      expectedGeometryRevision: Counter;
      enabled: boolean;
    }
  | {
      kind: "linkSignal";
      signal: Position;
      /**
       * @maxItems 64
       */
      expected: Position[];
      /**
       * @maxItems 64
       */
      points: Position[];
    }
  | {
      kind: "editRailway";
      query: RailwayQuery;
    }
  | {
      kind: "editSlope";
      query: SlopeQuery;
    }
  | {
      kind: "removeObject";
      query: RemovalQuery;
    }
  | {
      kind: "tradeFleet";
      query: FleetTradeQuery;
      expectedPrice: Counter;
    }
  | {
      kind: "renameFleet";
      trainId: Counter;
      expectedRevision: Counter;
      name: string;
    }
  | {
      kind: "deployFleet";
      query: FleetDeploymentQuery;
    }
  | {
      kind: "setPlaybackRate";
      rate: PlaybackRate;
    }
  | {
      kind: "manageFleetController";
      action: "create" | "rename" | "copy" | "configure" | "delete" | "cleanJunctions";
      controllerId: Counter;
      expectedRevision: Counter;
      name: string;
      provider: ContentBinding | null;
      harbors:
        | []
        | [
            {
              location: Position;
              kind: "pass" | "fixed" | "daily" | "advanced";
              minutes: number;
              reverse: boolean;
            }
          ]
        | null;
      location: Position | null;
      junctions?:
        | []
        | [
            {
              location: Position;
              defaultRoute: "straight" | "curve";
            }
          ]
        | null;
      expectedGeometryRevision?: Counter | null;
    }
  | {
      kind: "assignFleetController";
      targetKind: "train" | "group";
      targetId: Counter;
      expectedRevision: Counter;
      controllerId: Counter;
      expectedControllerRevision: Counter;
    }
  | {
      kind: "editFleetRule";
      controllerId: EntityId;
      expectedRevision: Counter;
      location: Position;
      settingKind: "harbor" | "junction";
      operation: "add" | "replace" | "copy" | "move" | "remove" | "clear" | "append";
      index: number;
      offset: number;
      rule: FleetRule | null;
      expectedGeometryRevision: Counter | null;
      rulesBase64?: string | null;
    }
  | {
      kind: "manageFleetGroup";
      action: "create" | "rename" | "move";
      targetKind: "group" | "train";
      targetId: Counter;
      expectedRevision: Counter;
      name: string;
      parentId: Counter | null;
      expectedParentRevision: Counter | null;
    }
  | {
      kind: "configureFleetColor";
      expectedRevision: Counter;
      configuration: FleetColorTest;
    }
  | {
      kind: "configureCitySettings";
      expected: CitySettingsValues;
      settings: CitySettingsValues;
    }
  | {
      kind: "configureBankruptcy";
      expectedIncrement: EntityId;
      increment: EntityId;
      /**
       * True ends the game when funds run out; absent keeps the current rule.
       */
      hardBankruptcy?: boolean;
    }
  | {
      kind: "configureDefaultBell";
      expected: Definition;
      bell: Definition;
    }
  | {
      kind: "configureWorldInfo";
      expected: WorldInfo;
      info: WorldInfo;
    }
  | {
      kind: "editStationBuilding";
      query: StationBuildingQuery;
      expectedCost: Money;
    }
  | {
      kind: "editThinPlatform";
      query: ThinPlatformQuery;
      expectedCost: Money;
    }
  | {
      kind: "editWidePlatform";
      query: WidePlatformQuery;
      expectedCost: Money;
    }
  | {
      kind: "editPlatformProperties";
      query: PlatformPropertiesQuery;
      name: string;
      bell: Definition;
      /**
       * True keeps the standard bell itself; otherwise the standard bell means the default bell.
       */
      ownBell?: boolean;
      hostId: Counter | null;
      expectedHostRevision: Counter;
      expectedStationRevision: Counter;
    }
  | {
      kind: "editPassage";
      query: PassageQuery;
      expectedCost: Money;
    }
  | CancelCityConstruction
  | {
      kind: "editFixedCity";
      query: FixedCityQuery;
      expectedCost: Money;
    }
  | {
      kind: "tradeLand";
      query: LandQuery;
      expectedAmount: Money;
    }
  | InvestStadium
  | TradeSubsidiary
  | BorrowBank
  | DepositBank
  | RepayBank
  | CancelDeposit
  | TradeStock
  | RenameStadium;
export type LiveFleetPatch =
  | {
      replace: LiveFleetPatchReplacement;
    }
  | {
      changes: LiveFleetChanges;
    };
export type LiveQueuePatch =
  | {
      replace: LiveQueuePatchReplacement;
    }
  | {
      changes: LiveQueueChanges;
    };
export type LiveStationPatch =
  | {
      replace: LiveStationPatchReplacement;
    }
  | {
      changes: LiveStationChanges;
    };
export type LiveCityPatch =
  | {
      replace: LiveCityPatchReplacement;
    }
  | {
      changes: LiveCityChanges;
    };
export type LiveEconomyPatch =
  | {
      replace: LiveEconomyPatchReplacement;
    }
  | {
      changes: LiveEconomyChanges;
    };
export type LiveStocksPatch =
  | {
      replace: LiveStocksPatchReplacement;
    }
  | {
      changes: LiveStockChanges;
    };
/**
 * P8-21 Int128 money total as a canonical decimal string (a report never throws, ECON-D033).
 */
export type WideMoney = string;

export interface Join {
  type: "join";
  protocolVersion: 20;
  contentVersion: string;
  serverIncarnation: string;
  sessionId: string;
  participantId: string;
  worldEpoch: Counter;
  snapshot: Snapshot;
  role: "owner" | "operator" | "observer";
  ruleset: string;
  /**
   * @maxItems 32
   */
  requiredPacks: RequiredPack[];
  appliedRevisions?: true;
}
export interface Snapshot {
  type: "snapshot";
  worldEpoch: Counter;
  revision: Counter;
  tick: Counter;
  paused: boolean;
  cash: Money;
  map: Map;
  trains: Train[];
  stations: Station[];
  buildings: Building[];
  tracks: Track[];
  ruleset: string;
  contentVersion: string;
  /**
   * @maxItems 32
   */
  requiredPacks: RequiredPack[];
  /**
   * @maxItems 3400000
   */
  entities?: SpatialEntity[];
  terrain?: Terrain;
  mixed?: Mixed;
  playbackRate?: PlaybackRate;
  trainMotion?: TrainMotion;
  effectsBaseline?: EffectsBaseline;
  liveMixed?: LiveMixed;
  haltReason?: HaltReason;
}
export interface Map {
  width: number;
  height: number;
  levels: number;
  coordinateSystem: "hv";
}
export interface Train {
  id: string;
  revision: Counter;
  name: string;
  position: Position;
  cars: number;
  controller: "automatic" | "manual";
  /**
   * @minItems 1
   */
  carPositions: [Position, ...Position[]];
  state: "moving" | "station" | "buffer" | "blocked";
  controlLease: ControlLease | null;
  heading: Heading;
  /**
   * @minItems 1
   */
  carHeadings: [Heading, ...Heading[]];
}
export interface Position {
  x: number;
  y: number;
  z: number;
}
export interface ControlLease {
  participantId: string;
  leaseId: string;
  expiresAt: Counter;
}
export interface Station {
  id: string;
  revision: Counter;
  name: string;
  position: Position;
}
export interface Building {
  id: string;
  definitionId: string;
  position: Position;
  height: number;
}
export interface Track {
  position: Position;
  shape:
    | "eastWest"
    | "northSouth"
    | "curveSE"
    | "curveSW"
    | "curveNE"
    | "curveNW"
    | "junctionE"
    | "buffer"
    | "normal0"
    | "normal1"
    | "normal2"
    | "normal3"
    | "normal4"
    | "normal5"
    | "normal6"
    | "normal7"
    | "normal8"
    | "normal9"
    | "normal10"
    | "normal11";
  revision: Counter;
  entityId?: EntityId;
}
export interface RequiredPack {
  id: string;
  version: string;
}
export interface SpatialEntity {
  id: EntityId;
  revision: Counter;
  definition: Definition;
  anchor: Position;
  /**
   * @minItems 1
   * @maxItems 65536
   */
  footprint: [VoxelMember, ...VoxelMember[]];
  owned: boolean;
  silentlyReclaimable: boolean;
  value: Money;
}
export interface Definition {
  packId: string;
  contributionId: string;
  recipeId: string;
}
export interface VoxelMember {
  offset: Position;
  transparent: boolean;
}
export interface Terrain {
  name: string;
  /**
   * Who made the world; absent when unknown.
   */
  author?: string;
  /**
   * Free text about the world, with line feeds; absent when empty.
   */
  description?: string;
  waterLevel: number;
  constructionMode: boolean;
  geometryRevision: Counter;
  nextEntityId: EntityId;
  provenance: TerrainProvenance;
  /**
   * @maxItems 1700000
   */
  cells: TerrainCell[];
  /**
   * @maxItems 3400000
   */
  occupants: TerrainOccupant[];
}
export interface TerrainProvenance {
  profile: "terrain-generation-1";
  source: "empty" | "heightmap" | "generated" | "imported";
  requestHash: string;
  requestJson: string;
}
export interface TerrainCell {
  ground: number;
  surface: "natural" | "cut" | "terrace";
}
export interface TerrainOccupant {
  entityId: EntityId;
  kind: "mountain" | "terrace" | "creek";
  ne: number;
  se: number;
  sw: number;
  nw: number;
  forest: Forest | null;
  creekConnections: number;
}
export interface Forest {
  definition: Definition;
  /**
   * @maxItems 254
   */
  trees: TerrainTree[];
}
export interface TerrainTree {
  x: number;
  y: number;
  sprite: number;
}
export interface Mixed {
  geometryRevision: Counter;
  nextEntityId: EntityId;
  /**
   * @maxItems 65536
   */
  voxels: RailwayVoxel[];
  /**
   * @maxItems 8192
   */
  slopes: SlopeOwner[];
  accounts: ConstructionAccounts;
  defaultBell?: Definition;
  weather?: Weather;
  signalLinks?: SignalLinkList;
  /**
   * @minItems 1
   * @maxItems 128
   */
  routeReservations?: [RouteReservation, ...RouteReservation[]];
  /**
   * The trains held at block signals, in the order they came. In saves only.
   *
   * @minItems 1
   * @maxItems 128
   */
  signalQueue?: [EntityId, ...EntityId[]];
  speedLimits?: SpeedLimits;
  fleet?: Fleet;
  queue?: MixedQueue;
  stationGraph?: StationGraph;
  city?: City;
  economy?: Economy;
}
export interface RailwayVoxel {
  position: Position;
  ownerId: EntityId;
  kind: "traffic" | "slopefiller" | "slopesupport" | "slopewall" | "pier" | "stationary";
  traffic: Traffic | null;
  definition: Definition | null;
  sprite: number;
  drawGroundBelow: boolean;
  drawGroundAbove: boolean;
  supportedOwnerId: EntityId | null;
  construction?: ConstructionCell;
}
export interface Traffic {
  rail: RailComponent | null;
  road: RoadComponent | null;
  accessory: AccessoryComponent | null;
  car: CarComponent | null;
  platform: Definition | null;
}
export interface RailComponent {
  definition: Definition;
  pattern: number;
  variant: number;
  terrainBackup: Corners | null;
  direction: number;
  controllerId: null;
}
export interface Corners {
  ne: number;
  se: number;
  sw: number;
  nw: number;
}
export interface RoadComponent {
  definition: Definition;
  edges: number;
}
export interface AccessoryComponent {
  definition: Definition;
  direction: number;
  /**
   * A DummyCar accessory's colour variation; present exactly for DummyCar accessories (Save 15).
   */
  color?: number;
}
export interface CarComponent {
  definition: Definition;
  trainId: EntityId;
  carId: EntityId;
}
export interface ConstructionCell {
  state: number;
  ground: number;
  needsDoor: boolean;
}
export interface SlopeOwner {
  entityId: EntityId;
  climb: 0 | 2 | 4 | 6;
}
export interface ConstructionAccounts {
  initialCash: Money;
  bankruptcyIncrement: EntityId;
  /**
   * The most recent journal entries, oldest first; at most 8192 are retained.
   *
   * @maxItems 8192
   */
  transactions: AccountTransaction[];
  baseline?: AccountBaseline;
  /**
   * Written only as true: the game ends when funds run out. Otherwise the bankruptcy increment is added.
   */
  hardBankruptcy?: true;
}
export interface AccountTransaction {
  sequence: EntityId;
  worldRevision: EntityId;
  absoluteMinute: Counter;
  operation: string;
  genre:
    | "{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}"
    | "{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}"
    | "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}"
    | "{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}"
    | "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}";
  expenditure: Counter;
  topUps: Counter;
  cashAfter: Counter;
  revenue?: Counter;
}
/**
 * What journal entries older than the retained window folded into: cumulative rescue count, the last folded entry, and per-genre history (in genre order) as of its minute. Absent until the journal first overflows.
 */
export interface AccountBaseline {
  topUps: Counter;
  last: AccountTransaction;
  /**
   * @minItems 5
   * @maxItems 5
   */
  history: [AccountGenreHistory, AccountGenreHistory, AccountGenreHistory, AccountGenreHistory, AccountGenreHistory];
}
export interface AccountGenreHistory {
  genre:
    | "{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}"
    | "{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}"
    | "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}"
    | "{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}"
    | "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}";
  sales: AccountRecorder;
  expenditures: AccountRecorder;
}
/**
 * Source TransactionHistory.Recorder: today, this month before today, this year before this month, the previous day/month/fiscal year, and the 32-day and 13-month windows.
 */
export interface AccountRecorder {
  day: Counter;
  month: Counter;
  year: Counter;
  yesterday: Counter;
  lastMonth: Counter;
  lastYear: Counter;
  /**
   * @minItems 32
   * @maxItems 32
   */
  dayAgo: [
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter
  ];
  /**
   * @minItems 13
   * @maxItems 13
   */
  monthAgo: [
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter
  ];
}
export interface Weather {
  kind: "clear" | "rain" | "snow";
  changedMinute: Counter;
}
export interface SignalLink {
  signal: Position;
  point: Position;
}
export interface RouteReservation {
  trainId: EntityId;
  /**
   * The track up to the next block signal, in driving order.
   *
   * @minItems 1
   * @maxItems 1024
   */
  voxels: [Position, ...Position[]];
}
export interface SpeedLimits {
  /**
   * @maxItems 65536
   */
  low: Position[];
  /**
   * @maxItems 65536
   */
  medium: Position[];
  /**
   * @maxItems 65536
   */
  fast: Position[];
}
export interface Fleet {
  rootGroupId: EntityId;
  /**
   * @minItems 0
   * @maxItems 128
   */
  trains: FleetTrain[];
  /**
   * @minItems 1
   * @maxItems 256
   */
  groups: [FleetGroup, ...FleetGroup[]];
  /**
   * @minItems 2
   * @maxItems 256
   */
  controllers: [FleetController, FleetController, ...FleetController[]];
  colorTest?: FleetColorTest;
}
export interface FleetTrain {
  id: EntityId;
  revision: Counter;
  name: string;
  definition: ContentBinding;
  groupId: EntityId;
  controllerId: EntityId | null;
  /**
   * @minItems 1
   * @maxItems 100
   */
  cars: [FleetCar, ...FleetCar[]];
  isReversed: boolean;
  state: "unplaced" | "moving" | "stoppingatstation" | "stoppingatsignal" | "emergencystopping";
  passengers: number;
  boardingOrigin: FleetPose | null;
  forwarding: boolean;
  moveCount: number;
  stopCallCount: number;
  purchaseMinute: Counter | null;
}
export interface ContentBinding {
  packId: string;
  version: string;
  contributionId: string;
}
export interface FleetCar {
  id: EntityId;
  revision: Counter;
  originalIndex: number;
  definition: Definition;
  state: FleetPose;
}
export interface FleetPose {
  kind: "unplaced" | "inside" | "outside";
  location: Position | null;
  heading: number | null;
  countdown: number | null;
}
export interface FleetGroup {
  id: EntityId;
  revision: Counter;
  name: string;
  parentId: EntityId | null;
  controllerId: EntityId | null;
  /**
   * @minItems 0
   * @maxItems 384
   */
  members: EntityId[];
}
export interface FleetController {
  id: EntityId;
  revision: Counter;
  name: string;
  kind: "simple" | "delegation" | "timetable";
  provider: ContentBinding | null;
  /**
   * @minItems 0
   * @maxItems 8192
   */
  harbors: FleetHarbor[];
  /**
   * @maxItems 8192
   */
  junctions?: FleetJunction[];
}
export interface FleetHarbor {
  location: Position;
  kind: "pass" | "fixed" | "daily" | "advanced";
  minutes: number;
  reverse: boolean;
  /**
   * @maxItems 1024
   */
  rules?: FleetRule[];
}
export interface FleetRule {
  month: -1 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12;
  day:
    | -1
    | 1
    | 2
    | 3
    | 4
    | 5
    | 6
    | 7
    | 8
    | 9
    | 10
    | 11
    | 12
    | 13
    | 14
    | 15
    | 16
    | 17
    | 18
    | 19
    | 20
    | 21
    | 22
    | 23
    | 24
    | 25
    | 26
    | 27
    | 28
    | 29
    | 30
    | 31;
  dayOfWeek: number;
  hour: number;
  minutes: -1 | 0 | 10 | 20 | 30 | 40 | 50;
  action:
    | "pass"
    | "stop"
    | "go"
    | "reverse"
    | "forwarding"
    | "reverseforwarding"
    | "reverse2"
    | "rforwarding2"
    | "straight"
    | "curve";
}
export interface FleetJunction {
  location: Position;
  defaultRoute: "straight" | "curve";
  /**
   * @maxItems 1024
   */
  rules?: FleetRule[];
}
export interface FleetColorTest {
  revision: Counter;
  template: Definition;
  body: string;
  line1: string;
  line2: string;
  line3: string;
}
export interface MixedQueue {
  nextOrder: Counter;
  /**
   * @minItems 0
   * @maxItems 262144
   */
  pending: MixedAction[];
}
export interface MixedAction {
  registration: Counter;
  order: Counter;
  dueMinute: Counter;
  handlerId: string;
  interval: Counter;
}
export interface StationGraph {
  nextStationName: number;
  nextPlatformName: number;
  /**
   * @maxItems 65536
   */
  buildings: StationBuilding[];
  /**
   * @maxItems 65536
   */
  platforms: StationPlatform[];
  /**
   * @maxItems 65536
   */
  passages: StationPassage[];
  /**
   * @maxItems 65536
   */
  listeners: StationListener[];
  /**
   * @maxItems 65536
   */
  listenerMemberships: StationListenerMembership[];
}
export interface StationBuilding {
  id: EntityId;
  revision: Counter;
  definition: Definition;
  location: Position;
  name: string;
  /**
   * @maxItems 65536
   */
  children: EntityId[];
  passengers: StationPassengers;
  imports: StationLog;
  exports: StationLog;
  trains: StationLog;
  hourTimer: MixedAction | null;
  dayTimer: MixedAction | null;
}
export interface StationPassengers {
  gone: number;
  accumulatedLoaded: number;
  accumulatedUnloaded: number;
}
export interface StationLog {
  today: number;
  yesterday: number;
  thisWeek: number;
  lastWeekPerDay: number;
}
export interface StationPlatform {
  id: EntityId;
  revision: Counter;
  kind: "thin" | "wide";
  location: Position;
  direction: 0 | 2 | 4 | 6;
  length: number;
  name: string;
  roof: boolean;
  lane0: boolean;
  lane1: boolean;
  bell: Definition;
  hostId: EntityId | null;
  /**
   * @maxItems 65536
   */
  children: EntityId[];
  /**
   * @maxItems 65536
   */
  yards: PlatformYard[];
  /**
   * Written only as true: a player chose the standard bell itself. Otherwise the standard bell means that the platform rings the default bell.
   */
  ownBell?: boolean;
  dayTimer: MixedAction | null;
}
export interface PlatformYard {
  trafficOwnerId: EntityId;
  location: Position;
  lane: number;
  index: number;
  roof: boolean;
  outlook: PlatformOutlook;
}
export interface PlatformOutlook {
  kind: "plain" | "passage" | "stair";
  material: "concrete" | "brown" | "green";
  bridge: boolean;
  upward: boolean;
}
export interface StationPassage {
  trafficOwnerId: EntityId;
  location: Position;
  direction: 0 | 2 | 4 | 6;
  material: "concrete" | "brown" | "green";
}
export interface StationListener {
  providerId: EntityId;
  /**
   * @maxItems 4
   */
  stations:
    [] | [EntityId] | [EntityId, EntityId] | [EntityId, EntityId, EntityId] | [EntityId, EntityId, EntityId, EntityId];
  provider?: StationProvider;
}
export interface StationProvider {
  population: Population;
  landValue: number;
  zSize: number;
  special: boolean;
  input: "controlled" | "city-fixed" | "city-variable" | "city-half" | "city-ground" | "city-stadium";
  xySize: number;
}
export interface Population {
  kind:
    | "AgriculturalPopulation"
    | "BarPopulation"
    | "BusinessInnPopulation"
    | "LeisureHotelPopulation"
    | "LeisureLandPopulation"
    | "OfficePopulation"
    | "ResidentialPopulation"
    | "RestaurantPopulation"
    | "SchoolPopulation"
    | "ShopperPopulation"
    | "ConstantPopulation"
    | "CombinationPopulation"
    | "MultiplierPopulation"
    | "PersistentPopulation"
    | "HourlyPopulation"
    | "HourlyWeeklyPopulation"
    | "StadiumPopulation";
  base: number;
  factor: number;
  entering: number;
  /**
   * @maxItems 256
   */
  children: Population[];
  /**
   * @maxItems 14
   */
  tables:
    | []
    | [PopulationTable]
    | [PopulationTable, PopulationTable]
    | [PopulationTable, PopulationTable, PopulationTable]
    | [PopulationTable, PopulationTable, PopulationTable, PopulationTable]
    | [PopulationTable, PopulationTable, PopulationTable, PopulationTable, PopulationTable]
    | [PopulationTable, PopulationTable, PopulationTable, PopulationTable, PopulationTable, PopulationTable]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ]
    | [
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable,
        PopulationTable
      ];
}
export interface StationListenerMembership {
  stationId: EntityId;
  /**
   * @maxItems 65536
   */
  providers: EntityId[];
}
export interface City {
  format: 1;
  /**
   * @maxItems 65536
   */
  properties: CityProperty[];
  /**
   * @maxItems 65536
   */
  structures: CityStructure[];
  /**
   * @maxItems 65536
   */
  ground: CityGround[];
  /**
   * @maxItems 65536
   */
  producers: CityProducer[];
  /**
   * @maxItems 262144
   */
  fences: CityFence[];
  heat: CityHeat;
  settings: CitySettings;
  /**
   * @maxItems 65536
   */
  plans: CitySearchPlan[];
  /**
   * @maxItems 8192
   */
  landCache: CityLandCache[];
  /**
   * @maxItems 65536
   */
  fenceHosts: CityFenceHost[];
  heatCallback: MixedAction | null;
  developmentCallback: MixedAction | null;
}
export interface CityProperty {
  id: EntityId;
  revision: Counter;
  location: Position;
}
export interface CityStructure {
  id: EntityId;
  revision: Counter;
  definition: Definition;
  location: Position;
  height: number;
  owned: boolean;
  subsidiary: CitySubsidiary | null;
  /**
   * @maxItems 2
   */
  halves: [] | [CityHalf] | [CityHalf, CityHalf];
  /**
   * @maxItems 65536
   */
  construction: CityConstructionVoxel[];
  caller: "legacyplayer" | "catalogplayer" | "automated";
}
export interface CitySubsidiary {
  marketPrice: Counter;
  totalLandValue: Counter;
  callback: MixedAction | null;
}
export interface CityHalf {
  definition: Definition;
  side: "back" | "fore";
  direction: 0 | 2 | 4 | 6;
  color: number;
}
export interface CityConstructionVoxel {
  offset: Position;
  cell: ConstructionCell;
  callback: MixedAction | null;
}
export interface CityGround {
  id: EntityId;
  revision: Counter;
  definition: Definition;
  location: Position;
  owned: boolean;
  variant: number;
}
export interface CityProducer {
  ownerId: EntityId;
  initialDefinition: Definition;
  initialHeight: number;
}
export interface CityFence {
  hostOwnerId: EntityId;
  location: Position;
  side: number;
  definition: Definition;
}
export interface CityHeat {
  horizontalSize: number;
  verticalSize: number;
  /**
   * @maxItems 1708196
   */
  q: number[];
  /**
   * @maxItems 1708196
   */
  back: number[];
  /**
   * @maxItems 1708196
   */
  rho: number[];
}
export interface CitySettings {
  strengthDiffusion: number;
  populationPower: number;
  populationBase: number;
  populationScale: number;
  landPriceScale: number;
  replacementFactor: number;
  maximumPricePower: number;
  alpha: number;
  diffusion: number;
  updateFrequencyHours: number;
  landValuePower: number;
  bareConductivity: number;
  /**
   * Not an ExAV setting: false pauses automatic city development. Absent means enabled; snapshots write it only as false.
   */
  growthEnabled?: boolean;
  /**
   * Not an ExAV setting: true lets the city build roads and place new buildings beside them. Absent means off; snapshots write it only as true.
   */
  cityRoads?: boolean;
  /**
   * Not an ExAV setting: true gives every building design one chance and limits farmland when the city chooses what to build. Absent means off; snapshots write it only as true.
   */
  balancedGrowth?: boolean;
}
export interface CitySearchPlan {
  stationId: EntityId;
  phase: "start" | "selectstruct1" | "selectstruct2" | "fitplace" | "build" | "end";
  strength: number;
  budget: number;
  /**
   * @minItems 4
   * @maxItems 4
   */
  work: [number, number, number, number];
  scanning: Position | null;
  selected: CitySelectedPlan | null;
}
export interface CitySelectedPlan {
  definition: Definition;
  site: Position;
  sizeX: number;
  sizeY: number;
  height: number;
  value: Counter;
  finalPrice: Counter;
}
export interface CityLandCache {
  corner: Position;
  sizeX: number;
  sizeY: number;
  landValue: Counter;
  entityValue: Counter;
}
export interface CityFenceHost {
  id: EntityId;
  revision: Counter;
  location: Position;
}
/**
 * P8-05 economy continuation (Economy format 1): subsidiary market, bank, stock market and soccer stadiums with their exact callbacks.
 */
export interface Economy {
  format: 1;
  subsidiaries: SubsidiaryMarket;
  bank: Bank;
  stocks: StockMarket | null;
  /**
   * @maxItems 256
   */
  stadiums: Stadium[];
}
/**
 * P8-05 subsidiary market: the BUY list ordered by listing minute then id, and half owners owned as subsidiaries. SELL is derived.
 */
export interface SubsidiaryMarket {
  /**
   * @maxItems 65536
   */
  listed: SubsidiaryListing[];
  /**
   * @maxItems 65536
   */
  ownedHalves: EntityId[];
}
export interface SubsidiaryListing {
  structureId: EntityId;
  listedMinute: Counter;
}
/**
 * Running totals are source state (ECON-D011) and may differ from any sum of the lists.
 */
export interface Bank {
  /**
   * @maxItems 8192
   */
  loans: BankLoan[];
  /**
   * @maxItems 8192
   */
  deposits: BankDeposit[];
  totalDebt: Money;
  totalDeposit: Money;
  nextAssetId: EntityId;
}
export interface BankLoan {
  id: EntityId;
  principal: EntityId;
  rate: number;
  startMinute: Counter;
  dueMinute: Counter;
  fixedInterest: Counter;
  closed: boolean;
  dueCallback: MixedAction;
  warningCallback: MixedAction | null;
}
export interface BankDeposit {
  id: EntityId;
  principal: EntityId;
  rate: number;
  minimumRate: number;
  startMinute: Counter;
  dueMinute: Counter;
  renewAtDue: boolean;
  closed: boolean;
  dueCallback: MixedAction;
}
export interface StockMarket {
  businessTrend: StockTrend;
  /**
   * @minItems 8
   * @maxItems 8
   */
  nextEventDays: [Counter, Counter, Counter, Counter, Counter, Counter, Counter, Counter];
  /**
   * @maxItems 256
   */
  businesses: StockBusiness[];
  /**
   * @maxItems 1024
   */
  companies: StockCompany[];
  majorCallback: MixedAction;
  minorCallback: MixedAction;
  /**
   * The newest 16 fired economic events, oldest first (ECON-D039).
   *
   * @maxItems 16
   */
  news:
    | []
    | [StockNews]
    | [StockNews, StockNews]
    | [StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ];
}
export interface StockTrend {
  current: number;
  turning: number;
  target: number;
  velocity: number;
  steps: number;
}
export interface StockBusiness {
  id: string;
  marketScale: Money;
  trend: StockTrend;
}
export interface StockCompany {
  id: string;
  capital: Money;
  sales: Money;
  brand: number;
  marketing: number;
  quality: number;
  rationality: number;
  development: number;
  trend: StockTrend;
  total: number;
  inMarket: number;
  owned: number;
  moneySpent: Counter;
  dividend: number;
  price: number;
  properPrice: number;
  today: StockCandle;
  /**
   * @minItems 31
   * @maxItems 31
   */
  daily: [
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle
  ];
  /**
   * @minItems 31
   * @maxItems 31
   */
  monthly: [
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle
  ];
}
export interface StockCandle {
  start: number;
  high: number;
  low: number;
  end: number;
}
/**
 * P8-16 market news entry (ECON-D039, owner-approved design): one fired economic event (EventManager.update) with its game minute, a sequence that increases by one per recorded event, and one line per executed action that has a description.
 */
export interface StockNews {
  sequence: Counter;
  minute: Counter;
  event: string;
  /**
   * @minItems 1
   * @maxItems 64
   */
  lines: [StockNewsLine, ...StockNewsLine[]];
}
/**
 * One executed action's message: its description key (the P8-13 overlay key without /description) and the names that replace %target%.
 */
export interface StockNewsLine {
  key: string;
  /**
   * @maxItems 64
   */
  names: StockNewsName[];
}
/**
 * P8-16 market news target name token (ECON-D039, Target.getTargetNames): economy (経済), a business type or company by id, or the source connectors and (と) and others (など), whose id is null.
 */
export interface StockNewsName {
  kind: "economy" | "business" | "company" | "and" | "others";
  id: string | null;
}
export interface Stadium {
  ownerId: EntityId;
  stadiumName: string | null;
  teamName: string | null;
  capacity: number;
  strength: number;
  popularity: number;
  matches: number;
  wins: number;
  draws: number;
  base: number;
  entering: number;
  /**
   * @maxItems 64
   */
  games: StadiumGame[];
  /**
   * @maxItems 64
   */
  past: EntityId[];
  nextGameId: EntityId;
  decayCallback: MixedAction;
  newYearCallback: MixedAction;
}
export interface StadiumGame {
  id: EntityId;
  opponent: number;
  dateMinute: Counter;
  result: StadiumResult | null;
  playCallback: MixedAction | null;
  timeoutCallback: MixedAction | null;
  returnStartCallback: MixedAction | null;
  returnEndCallback: MixedAction | null;
}
export interface StadiumResult {
  score: StadiumScore;
  audience: number;
  returningAudience: number;
}
export interface StadiumScore {
  home: number;
  away: number;
}
export interface TrainMotion {
  sequence: string;
  reset: boolean;
  /**
   * @maxItems 128
   */
  steps: TrainMotionStep[];
}
export interface TrainMotionStep {
  sequence: string;
  minute: string;
  trainId: string;
  duration: number;
  /**
   * Car IDs in train order, without the cars that are past the edge of the map before and after the move. An empty array explicitly resets this train after an unsupported or discontinuous transition.
   *
   * @maxItems 100
   */
  cars: string[];
  reversed: boolean;
  /**
   * Six numbers per car: the x, y, z and heading it left, the heading it moved with, and the heading it will leave the arrival voxel with.
   *
   * @maxItems 600
   */
  path: number[];
  /**
   * Two numbers per car, departure then arrival: climb * 2 + level on a slope voxel, else -1. Absent when no car touches a slope.
   *
   * @maxItems 200
   */
  slopes?: number[];
}
export interface EffectsBaseline {
  worldEpoch: Counter;
  liveEpoch: string;
  publicationSequence: Counter;
}
export interface LiveMixed {
  geometryRevision: Counter;
  nextEntityId: EntityId;
  /**
   * @maxItems 65536
   */
  voxels: RailwayVoxel[];
  /**
   * @maxItems 8192
   */
  slopes: SlopeOwner[];
  defaultBell?: Definition;
  weather?: Weather;
  waiting?: StationWaitingList;
  signalLinks?: SignalLinkList;
  /**
   * @minItems 1
   * @maxItems 128
   */
  routeReservations?: [RouteReservation, ...RouteReservation[]];
  speedLimits?: SpeedLimits;
  fleet?: Fleet;
  queue?: MixedQueue;
  stationGraph?: StationGraph;
  city?: LiveCity;
  /**
   * Last booked account sequence; zero before any booking.
   */
  journalCursor: string;
  /**
   * P8-08 shared bankruptcy increment used by later bookings.
   */
  bankruptcyIncrement: string;
  /**
   * Written only as true: the game ends when funds run out. A patch always carries the current value.
   */
  hardBankruptcy?: true;
  /**
   * P8-08: the newest retained journal entries that needed rescues, oldest first.
   *
   * @maxItems 16
   */
  rescues:
    | []
    | [AccountRescue]
    | [AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ];
  economy?: Economy;
}
export interface StationWaiting {
  stationId: EntityId;
  count: number;
}
export interface LiveCity {
  format: 1;
  /**
   * @maxItems 65536
   */
  properties: CityProperty[];
  /**
   * @maxItems 65536
   */
  structures: CityStructure[];
  /**
   * @maxItems 65536
   */
  ground: CityGround[];
  /**
   * @maxItems 65536
   */
  producers: CityProducer[];
  /**
   * @maxItems 262144
   */
  fences: CityFence[];
  settings: CitySettings;
  /**
   * @maxItems 65536
   */
  plans: CitySearchPlan[];
  /**
   * @maxItems 8192
   */
  landCache: CityLandCache[];
  /**
   * @maxItems 65536
   */
  fenceHosts: CityFenceHost[];
  heatCallback: MixedAction | null;
  developmentCallback: MixedAction | null;
}
/**
 * P8-08: a retained journal entry that needed bankruptcy rescues, with the increment it was rescued by.
 */
export interface AccountRescue {
  sequence: EntityId;
  absoluteMinute: Counter;
  operation: string;
  genre:
    | "{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}"
    | "{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}"
    | "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}"
    | "{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}"
    | "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}";
  topUps: EntityId;
  increment: EntityId;
  cashAfter: Counter;
}
export interface Command {
  type: "command";
  requestId: string;
  expectedWorldEpoch: Counter;
  payload: CommandPayload;
}
export interface CornerTerrainQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  position: Position;
  action:
    | "raise"
    | "lower"
    | "repair"
    | "placeTerrace"
    | "removeTerrace"
    | "placeCut"
    | "removeCut"
    | "plantForest"
    | "placeCreek";
  offsetX: number | null;
  offsetY: number | null;
  stroke: CornerTerrainSite[] | null;
  rectangle?: RectangleTerrainSelection | null;
  forest?: Definition | null;
  expectedMinute?: Counter;
}
export interface CornerTerrainSite {
  position: Position;
  action: "raise" | "lower";
  offsetX: number | null;
  offsetY: number | null;
}
export interface RectangleTerrainSelection {
  end: Position;
  soft: boolean;
}
export interface RailwayQuery {
  /**
   * @maxItems 8
   */
  via?:
    | []
    | [Position]
    | [Position, Position]
    | [Position, Position, Position]
    | [Position, Position, Position, Position]
    | [Position, Position, Position, Position, Position]
    | [Position, Position, Position, Position, Position, Position]
    | [Position, Position, Position, Position, Position, Position, Position]
    | [Position, Position, Position, Position, Position, Position, Position, Position];
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  to: Position;
  action: "lay" | "remove";
  routing: "closest" | "source" | "alternate";
  from: Position;
  poleType?: string;
  signalType?: string;
  signalDirection?: 0 | 2 | 4 | 6;
  tunnelRouting?: "exact" | "portals" | "portals-auto";
  infrastructure?:
    | "normal"
    | "bridge"
    | "girder"
    | "tunnel"
    | "garage"
    | "signal"
    | "pole"
    | "stationary"
    | "speed"
    | "road"
    | "car"
    | "accessory";
  stationaryType?: string;
  speed?: "low" | "medium" | "fast";
  speedSlope?: boolean;
  speedClimb?: 0 | 2 | 4 | 6;
  roadDefinition?: Definition;
  /**
   * Infrastructure car, action lay: the DummyCar contribution ID (STRETCH-ROAD-CARS). Absent otherwise.
   */
  carType?: string;
  /**
   * Infrastructure car, action lay: the colour variation index. Absent otherwise.
   */
  carColor?: number;
  /**
   * Infrastructure accessory, action lay: the RoadAccessory contribution ID. Absent otherwise.
   */
  accessoryType?: string;
  /**
   * Infrastructure road only: each leg snaps to the nearest of eight directions instead of four (STRETCH-DIAGONAL-ROADS).
   */
  diagonal?: boolean;
  expectedMinute?: Counter;
}
export interface SlopeQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "lay" | "remove";
  position: Position;
  climb: 0 | 2 | 4 | 6;
  expectedMinute?: Counter;
}
export interface RemovalQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  position: Position;
  expectedEntityId: Counter;
  expectedEntityRevision: Counter;
  end?: Position | null;
  expectedMinute?: Counter;
}
export interface FleetTradeQuery {
  expectedWorldEpoch: Counter;
  expectedRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: string;
  action: "buy" | "sell";
  definition: ContentBinding | null;
  length: number;
  quantity: number;
  trainId: Counter;
}
export interface FleetDeploymentQuery {
  expectedWorldEpoch: Counter;
  expectedRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: string;
  trainId: Counter;
  action: "place" | "withdraw" | "reverse";
  tail: Position | null;
  reverse: boolean;
}
/**
 * P7-28 DevelopConfigure fields in source dialog order. JSON numbers cannot carry NaN or Infinity; the server admits the cadence as a positive Int32 integer and the three Single fields within float32.
 */
export interface CitySettingsValues {
  landPriceScale: number;
  maximumPricePower: number;
  strengthDiffusion: number;
  replacementFactor: number;
  populationScale: number;
  populationPower: number;
  alpha: number;
  updateFrequencyHours: number;
  landValuePower: number;
  diffusion: number;
  bareConductivity: number;
  /**
   * Not an ExAV setting: false pauses automatic city development. Absent means enabled.
   */
  growthEnabled?: boolean;
  /**
   * Not an ExAV setting: true lets the city build roads and place new buildings beside them. Absent means off.
   */
  cityRoads?: boolean;
  /**
   * Not an ExAV setting: true gives every building design one chance and limits farmland when the city chooses what to build. Absent means off.
   */
  balancedGrowth?: boolean;
}
/**
 * The world's name, author and description as a whole.
 */
export interface WorldInfo {
  name: string;
  /**
   * Who made the world; absent when unknown.
   */
  author?: string;
  /**
   * Free text about the world, with line feeds; absent when empty.
   */
  description?: string;
}
export interface StationBuildingQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "place" | "remove";
  position: Position;
  definition: Definition | null;
  stationId: Counter;
  expectedStationRevision: Counter;
}
export interface ThinPlatformQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "place" | "remove";
  position: Position;
  direction: 0 | 2 | 4 | 6;
  length: number;
  roof: boolean;
  platformId: Counter;
  expectedPlatformRevision: Counter;
}
export interface WidePlatformQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "place" | "remove" | "addLane" | "removeLane";
  position: Position;
  direction: 0 | 2 | 4 | 6;
  length: number;
  platformId: Counter;
  expectedPlatformRevision: Counter;
  secondLane: boolean;
}
export interface PlatformPropertiesQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  platformId: Counter;
  expectedPlatformRevision: Counter;
}
export interface PassageQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "place" | "remove";
  from: Position;
  to: Position;
  material: "concrete" | "brown" | "green";
  part?: "passage" | "stairs";
}
export interface CancelCityConstruction {
  kind: "cancelCityConstruction";
  query: CityQuery;
}
export interface CityQuery {
  expectedWorldEpoch: Counter;
  expectedRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: string;
  ownerId: EntityId;
  expectedOwnerRevision: Counter;
}
export interface FixedCityQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "place" | "remove";
  position: Position;
  definition: Definition | null;
  ownerId: Counter;
  expectedOwnerRevision: Counter;
  height?: number;
  half?: CityHalfSelection;
}
export interface CityHalfSelection {
  side: "back" | "fore";
  direction: 0 | 2 | 4 | 6;
  color: number;
}
export interface LandQuery {
  expectedWorldEpoch: Counter;
  expectedGeometryRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: "terrain-content-1" | "mixed-railway-content-1";
  action: "buy" | "sell" | "inspect" | "cover" | "removeCover" | "bulldoze" | "fence";
  anchor: Position;
  end: Position;
  definition?: Definition | null;
  fenceSide?: number;
}
export interface InvestStadium {
  kind: "investStadium";
  query: EconomyQuery;
  action: "reinforce" | "publicize";
  expectedCost: Money;
}
/**
 * Read-only economy inspection and quote fence (P8-05). Numeric subjects use canonical decimal ids.
 */
export interface EconomyQuery {
  expectedWorldEpoch: Counter;
  expectedRevision: Counter;
  expectedMinute: Counter;
  expectedContentVersion: string;
  subject: "subsidiary" | "loan" | "deposit" | "company" | "stadium" | "bank";
  id: string;
}
/**
 * P8-09 subsidiary market buy or sell (SubsidiaryCompany.buy/sell) at the reviewed current market price under the Subsidiaries genre; the session revalidates the price, listing (buy) and ownership (sell).
 */
export interface TradeSubsidiary {
  kind: "tradeSubsidiary";
  query: EconomyQuery;
  action: "buy" | "sell";
  expectedPrice: Money;
}
/**
 * P8-11 BankModule.borrow at the counter: earn the amount under Others and open a loan for 1, 3 or 5 years. The session re-reviews the bank quote and refuses a closed counter or an amount above the current debt limit (the reviewing client clamps).
 */
export interface BorrowBank {
  kind: "borrowBank";
  query: EconomyQuery;
  years: 1 | 3 | 5;
  amount: EntityId;
}
/**
 * P8-11 BankModule.deposit at the counter: spend the amount under Others into a fixed deposit for 1, 3 or 5 years (renewed at maturity unless cancelled). Refused when closed or above current cash (the reviewing client clamps).
 */
export interface DepositBank {
  kind: "depositBank";
  query: EconomyQuery;
  years: 1 | 3 | 5;
  amount: EntityId;
}
/**
 * P8-11 BankModule.repay over the selected loans in order: each is repaid in full while the remainder exceeds its amountToday, then partially. Refused when closed or above the selection's amountToday total.
 */
export interface RepayBank {
  kind: "repayBank";
  query: EconomyQuery;
  /**
   * @minItems 1
   * @maxItems 8192
   */
  loans: [EntityId, ...EntityId[]];
  amount: EntityId;
}
/**
 * P8-11 BankModule.cancelDeposit: now earns each selected deposit's amountToday (amountDue once due) under Others and closes it (expectedAmount is that total); atMaturity stops renewal and books nothing (expectedAmount 0).
 */
export interface CancelDeposit {
  kind: "cancelDeposit";
  query: EconomyQuery;
  /**
   * @minItems 1
   * @maxItems 8192
   */
  deposits: [EntityId, ...EntityId[]];
  mode: "now" | "atMaturity";
  expectedAmount: Counter;
}
/**
 * P8-15 stock market buy or sell (StockMarketForm 購入/売却 through StockCompanyModule.buy/sell): amount trading units of 100 shares at the reviewed unit price, spending amount*price plus the 1% truncated commission (buy) or earning amount*price less it (sell) under Others, with price impact price*amount/total. The session revalidates the company quote's price, then refuses (never re-clamps) more units than the market floats (buy) or than are held (sell), more than the MAX the current cash allows (buy, calcBuyableStocks), and a stored price out of the Int32 range (ECON-D019). P8-16 (ECON-D038, owner-directed correction of ECON-D018): trades are admitted only while the market is open (weekdays 09:00-17:00); the company quote's reason is operationUnavailable otherwise, so a review held across the close is staleRevision and a trade on a closed quote is operationUnavailable.
 */
export interface TradeStock {
  kind: "tradeStock";
  query: EconomyQuery;
  action: "buy" | "sell";
  amount: number;
  expectedPrice: Money;
}
/**
 * P8-19 stadium properties OK (StadiumPropertyDialog.onOK): set the stadium and team names at once, free, with no booking or draw. Names are trimmed; empty is unnamed (null, shown as the localized contribution name, ECON-D029); more than 256 characters or a control character is invalidInput. The expected names are the confirmed names the draft was edited from (null when unnamed): a peer's rename since then is staleRevision, while game phases, which advance the owner's revision, do not stale a draft. A removed stadium is staleRevision.
 */
export interface RenameStadium {
  kind: "renameStadium";
  ownerId: EntityId;
  expectedStadiumName: string | null;
  expectedTeamName: string | null;
  stadiumName: string;
  teamName: string;
}
export interface Accepted {
  type: "accepted";
  requestId: string;
  worldEpoch: Counter;
  sequence: Counter;
  tick: Counter;
  revision: Counter;
}
export interface Rejected {
  type: "rejected";
  requestId: string;
  code:
    | "invalidPlacement"
    | "staleEpoch"
    | "staleRevision"
    | "insufficientFunds"
    | "notAuthorized"
    | "queueFull"
    | "invalidInput"
    | "requestConflict"
    | "retryWindowFull"
    | "synchronizing"
    | "leaseRequired"
    | "controlBusy"
    | "operationUnavailable"
    | "controllerReferenced"
    | "moneyLimit"
    | "worldObjectLimit"
    | "gameOver";
  arguments: {
    [k: string]: string;
  };
}
export interface Delta {
  type: "delta";
  worldEpoch: Counter;
  baseRevision: Counter;
  revision: Counter;
  tick: Counter;
  trains: Train[];
  stations: Station[];
  buildings: Building[];
  removed: Removed;
  paused: boolean;
  cash: Money;
  tracks: Track[];
  ruleset: string;
  contentVersion: string;
  /**
   * @maxItems 32
   */
  requiredPacks: RequiredPack[];
  /**
   * @maxItems 3400000
   */
  entities?: SpatialEntity[];
  terrain?: TerrainDelta;
  mixed?: Mixed;
  playbackRate?: PlaybackRate;
  trainMotion?: TrainMotion;
  /**
   * Reuse predecessor city heat at this exact base revision; dimensions must match and all three transmitted buffers must be empty. Snapshots never use this reference.
   */
  cityHeatBaseRevision?: string;
  mixedPatch?: LiveMixedPatch;
  haltReason?: HaltReason;
  entityRevisions?: EntityRevisions;
}
export interface Removed {
  trainIds: string[];
  stationIds: string[];
  buildingIds: string[];
  trackPositions: Position[];
  /**
   * @maxItems 3400000
   */
  entityIds?: EntityId[];
}
export interface TerrainDelta {
  info?: WorldInfo;
  waterLevel: number;
  constructionMode: boolean;
  geometryRevision: Counter;
  nextEntityId: EntityId;
  /**
   * @maxItems 1700000
   */
  cells: TerrainCellChange[];
  /**
   * @maxItems 3400000
   */
  occupants: TerrainOccupant[];
}
export interface TerrainCellChange {
  index: number;
  ground: number;
  surface: "natural" | "cut" | "terrace";
}
export interface LiveMixedPatch {
  geometryRevision: Counter;
  nextEntityId: EntityId;
  /**
   * Last booked account sequence; zero before any booking.
   */
  journalCursor: string;
  voxels?: LiveVoxelRows;
  slopes?: LiveSlopeRows;
  defaultBell?: LiveDefaultBellField;
  weather?: LiveWeatherField;
  waiting?: LiveStationWaitingField;
  signalLinks?: LiveSignalLinksField;
  routeReservations?: LiveRouteReservationRows;
  speedLimits?: LiveSpeedLimitsField;
  fleet?: LiveFleetPatch;
  queue?: LiveQueuePatch;
  stationGraph?: LiveStationPatch;
  city?: LiveCityPatch;
  economy?: LiveEconomyPatch;
  /**
   * P8-08 shared bankruptcy increment used by later bookings.
   */
  bankruptcyIncrement: string;
  /**
   * Written only as true: the game ends when funds run out. A patch always carries the current value.
   */
  hardBankruptcy?: true;
  /**
   * P8-08: when present, replaces the rescue receipt list.
   *
   * @maxItems 16
   */
  rescues?:
    | []
    | [AccountRescue]
    | [AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue, AccountRescue]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ]
    | [
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue,
        AccountRescue
      ];
}
export interface LiveVoxelRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [RailwayVoxel, ...RailwayVoxel[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveSlopeRows {
  /**
   * @minItems 1
   * @maxItems 8192
   */
  upsert?: [SlopeOwner, ...SlopeOwner[]];
  /**
   * @minItems 1
   * @maxItems 8192
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 8192
   */
  order?: [string, ...string[]];
}
export interface LiveDefaultBellField {
  value: Definition | null;
}
export interface LiveWeatherField {
  value: Weather | null;
}
export interface LiveStationWaitingField {
  value: StationWaitingList | null;
}
export interface LiveSignalLinksField {
  value: SignalLinkList | null;
}
export interface LiveRouteReservationRows {
  /**
   * @minItems 1
   * @maxItems 128
   */
  upsert?: [RouteReservation, ...RouteReservation[]];
  /**
   * @minItems 1
   * @maxItems 128
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 128
   */
  order?: [string, ...string[]];
}
export interface LiveSpeedLimitsField {
  value: SpeedLimits | null;
}
export interface LiveFleetPatchReplacement {
  value: Fleet | null;
}
export interface LiveFleetChanges {
  rootGroupId: EntityId;
  trains?: LiveTrainRows;
  groups?: LiveGroupRows;
  controllers?: LiveControllerRows;
  colorTest?: LiveColorTestField;
  /**
   * @minItems 1
   * @maxItems 128
   */
  moves?: [LiveTrainMove, ...LiveTrainMove[]];
}
export interface LiveTrainRows {
  /**
   * @minItems 1
   * @maxItems 128
   */
  upsert?: [FleetTrain, ...FleetTrain[]];
  /**
   * @minItems 1
   * @maxItems 128
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 128
   */
  order?: [string, ...string[]];
}
export interface LiveGroupRows {
  /**
   * @minItems 1
   * @maxItems 256
   */
  upsert?: [FleetGroup, ...FleetGroup[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  order?: [string, ...string[]];
}
export interface LiveControllerRows {
  /**
   * @minItems 1
   * @maxItems 256
   */
  upsert?: [FleetController, ...FleetController[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  order?: [string, ...string[]];
}
export interface LiveColorTestField {
  value: FleetColorTest | null;
}
/**
 * A running train that kept its identity, assignment and car order. Missing members reuse the predecessor.
 */
export interface LiveTrainMove {
  id: EntityId;
  revision: Counter;
  state?: "unplaced" | "moving" | "stoppingatstation" | "stoppingatsignal" | "emergencystopping";
  passengers?: number;
  boardingOrigin?: {
    value: FleetPose | null;
  };
  forwarding?: boolean;
  moveCount?: number;
  stopCallCount?: number;
  /**
   * One entry per car in train order: [0] when unchanged, [revision advance, x, y, z, heading] inside the map, with the countdown appended outside it.
   *
   * @minItems 1
   * @maxItems 100
   */
  cars?: [
    (
      | [number]
      | [number, number]
      | [number, number, number]
      | [number, number, number, number]
      | [number, number, number, number, number]
      | [number, number, number, number, number, number]
    ),
    ...(
      | [number]
      | [number, number]
      | [number, number, number]
      | [number, number, number, number]
      | [number, number, number, number, number]
      | [number, number, number, number, number, number]
    )[]
  ];
}
export interface LiveQueuePatchReplacement {
  value: MixedQueue | null;
}
export interface LiveQueueChanges {
  nextOrder: Counter;
  pending?: LiveQueueRows;
}
/**
 * The queue is ordered by due minute, then order; the decoder restores that order.
 */
export interface LiveQueueRows {
  /**
   * @minItems 1
   * @maxItems 262144
   */
  upsert?: [MixedAction, ...MixedAction[]];
  /**
   * @minItems 1
   * @maxItems 262144
   */
  remove?: [string, ...string[]];
}
export interface LiveStationPatchReplacement {
  value: StationGraph | null;
}
export interface LiveStationChanges {
  nextStationName: number;
  nextPlatformName: number;
  buildings?: LiveStationBuildingRows;
  platforms?: LivePlatformRows;
  passages?: LivePassageRows;
  listeners?: LiveListenerRows;
  listenerMemberships?: LiveMembershipRows;
}
export interface LiveStationBuildingRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [StationBuilding, ...StationBuilding[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LivePlatformRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [StationPlatform, ...StationPlatform[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LivePassageRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [StationPassage, ...StationPassage[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveListenerRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [StationListener, ...StationListener[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveMembershipRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [StationListenerMembership, ...StationListenerMembership[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveCityPatchReplacement {
  value: LiveCity | null;
}
export interface LiveCityChanges {
  properties?: LiveCityPropertyRows;
  structures?: LiveCityStructureRows;
  ground?: LiveGroundRows;
  producers?: LiveProducerRows;
  fences?: LiveFenceRows;
  plans?: LivePlanRows;
  landCache?: LiveLandCacheRows;
  fenceHosts?: LiveFenceHostRows;
  settings?: CitySettings;
  heatCallback?: LiveHeatTimerField;
  developmentCallback?: LiveDevelopmentTimerField;
}
export interface LiveCityPropertyRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [CityProperty, ...CityProperty[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveCityStructureRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [CityStructure, ...CityStructure[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveGroundRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [CityGround, ...CityGround[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveProducerRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [CityProducer, ...CityProducer[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveFenceRows {
  /**
   * @minItems 1
   * @maxItems 262144
   */
  upsert?: [CityFence, ...CityFence[]];
  /**
   * @minItems 1
   * @maxItems 262144
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 262144
   */
  order?: [string, ...string[]];
}
export interface LivePlanRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [CitySearchPlan, ...CitySearchPlan[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveLandCacheRows {
  /**
   * @minItems 1
   * @maxItems 8192
   */
  upsert?: [CityLandCache, ...CityLandCache[]];
  /**
   * @minItems 1
   * @maxItems 8192
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 8192
   */
  order?: [string, ...string[]];
}
export interface LiveFenceHostRows {
  /**
   * @minItems 1
   * @maxItems 65536
   */
  upsert?: [CityFenceHost, ...CityFenceHost[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 65536
   */
  order?: [string, ...string[]];
}
export interface LiveHeatTimerField {
  value: MixedAction | null;
}
export interface LiveDevelopmentTimerField {
  value: MixedAction | null;
}
export interface LiveEconomyPatchReplacement {
  value: Economy | null;
}
/**
 * Changed economy members; subsidiaries and bank are replaced whole, stocks name their changed members, stadium rows are keyed by owner id.
 */
export interface LiveEconomyChanges {
  subsidiaries?: SubsidiaryMarket;
  bank?: Bank;
  stocks?: LiveStocksPatch;
  stadiums?: LiveStadiumRows;
}
export interface LiveStocksPatchReplacement {
  value: StockMarket | null;
}
export interface LiveStockChanges {
  businessTrend?: StockTrend;
  /**
   * @minItems 8
   * @maxItems 8
   */
  nextEventDays?: [Counter, Counter, Counter, Counter, Counter, Counter, Counter, Counter];
  businesses?: LiveStockBusinessRows;
  companies?: LiveStockCompanyRows;
  majorCallback?: MixedAction;
  minorCallback?: MixedAction;
  /**
   * The newest 16 fired economic events, oldest first (ECON-D039).
   *
   * @maxItems 16
   */
  news?:
    | []
    | [StockNews]
    | [StockNews, StockNews]
    | [StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews, StockNews]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ]
    | [
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews,
        StockNews
      ];
}
export interface LiveStockBusinessRows {
  /**
   * @minItems 1
   * @maxItems 256
   */
  upsert?: [StockBusiness, ...StockBusiness[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  order?: [string, ...string[]];
}
export interface LiveStockCompanyRows {
  /**
   * @minItems 1
   * @maxItems 1024
   */
  upsert?: [LiveStockCompany, ...LiveStockCompany[]];
  /**
   * @minItems 1
   * @maxItems 1024
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 1024
   */
  order?: [string, ...string[]];
}
/**
 * A company names only its changed members, unless it is new.
 */
export interface LiveStockCompany {
  id: string;
  capital?: Money;
  sales?: Money;
  brand?: number;
  marketing?: number;
  quality?: number;
  rationality?: number;
  development?: number;
  trend?: StockTrend;
  total?: number;
  inMarket?: number;
  owned?: number;
  moneySpent?: Counter;
  dividend?: number;
  price?: number;
  properPrice?: number;
  today?: StockCandle;
  /**
   * @minItems 31
   * @maxItems 31
   */
  daily?: [
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle
  ];
  /**
   * @minItems 31
   * @maxItems 31
   */
  monthly?: [
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle,
    StockCandle
  ];
}
export interface LiveStadiumRows {
  /**
   * @minItems 1
   * @maxItems 256
   */
  upsert?: [Stadium, ...Stadium[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  remove?: [string, ...string[]];
  /**
   * @minItems 1
   * @maxItems 256
   */
  order?: [string, ...string[]];
}
/**
 * With mixedPatch only: entities whose revision advanced and nothing else changed, as two parallel lists.
 */
export interface EntityRevisions {
  /**
   * @minItems 1
   * @maxItems 3400000
   */
  ids: [EntityId, ...EntityId[]];
  /**
   * @minItems 1
   * @maxItems 3400000
   */
  revisions: [Counter, ...Counter[]];
}
export interface Resync {
  type: "resync";
}
export interface Heartbeat {
  type: "heartbeat";
}
export interface StateApplied {
  type: "stateApplied";
  worldEpoch: Counter;
  revision: Counter;
}
export interface InputReset {
  type: "inputReset";
}
export interface SoundEvent {
  type: "soundEvent";
  eventId: string;
  worldEpoch: Counter;
  kind: "stationArrived";
}
export interface StateChunk {
  type: "stateChunk";
  transferId: string;
  worldEpoch: Counter;
  revision: Counter;
  index: number;
  count: number;
  totalBytes: number;
  sha256: string;
  data: string;
}
export interface SessionOffer {
  type: "sessionOffer";
  protocolVersion: 20;
  contentVersion: string;
  serverIncarnation: string;
  sessionId: string;
  participantId: string;
  worldEpoch: Counter;
  role: "owner" | "operator" | "observer";
  ruleset: string;
  /**
   * @maxItems 32
   */
  requiredPacks: RequiredPack[];
}
export interface DepartureBell {
  type: "departureBell";
  worldEpoch: Counter;
  liveEpoch: string;
  publicationSequence: Counter;
  effectOrdinal: number;
  trainId: Counter;
  platformId: Counter;
  bell: Definition;
  location: Position;
}
/**
 * Opt-in (presence=true on the session socket): every participant connected now, owners first, then operators and observers, each by ID. Sent after the join and whenever the roster changes.
 */
export interface Presence {
  type: "presence";
  /**
   * @maxItems 256
   */
  participants: PresenceParticipant[];
}
export interface PresenceParticipant {
  participantId: string;
  role: "owner" | "operator" | "observer";
}
/**
 * Opt-in (checkpointStatus=true on the session socket): the outcome of the latest automatic checkpoint. error is absent while checkpoints succeed. Sent after the join and whenever the outcome changes.
 */
export interface CheckpointStatus {
  type: "checkpointStatus";
  error?: "saveTooLarge" | "checkpointFailed";
}
/**
 * Opt-in (worldLoading=true on the session socket): whether the world is stopped while an Owner loads (save) or imports (import) another map. Sent after the join, when it starts, and after the first state that follows its end.
 */
export interface WorldLoading {
  type: "worldLoading";
  active: boolean;
  participantId?: string;
  source?: "save" | "import";
}
export interface SpatialQuery {
  expectedWorldEpoch: Counter;
  position: Position;
  anchor: Position | null;
  snap: 0 | 4 | 8;
}
export interface SpatialPreview {
  worldEpoch: Counter;
  revision: Counter;
  ruleset: string;
  contentVersion: string;
  /**
   * @maxItems 32
   */
  requiredPacks: RequiredPack[];
  position: Position;
  inside: boolean;
  projected: ProjectedPoint;
  storage: StoragePosition | null;
  heading: Heading | null;
  distance: number | null;
}
export interface ProjectedPoint {
  a: number;
  b: number;
}
export interface StoragePosition {
  h: number;
  v: number;
  z: number;
}
export interface CornerTerrainPreview {
  worldEpoch: Counter;
  geometryRevision: Counter;
  position: Position;
  action:
    | "raise"
    | "lower"
    | "repair"
    | "placeTerrace"
    | "removeTerrace"
    | "placeCut"
    | "removeCut"
    | "plantForest"
    | "placeCreek";
  legal: boolean;
  reason:
    | (
        | "invalidInput"
        | "outside"
        | "unmatchedCorners"
        | "groundLevel"
        | "cornerLimit"
        | "floor"
        | "occupied"
        | "roof"
        | "capacityLimit"
        | "noChange"
        | "inconsistentNeighbors"
        | "unrepresentableHeight"
        | "mountainRequired"
        | "terraceRequired"
        | "higherNeighbor"
      )
    | null;
  cost: Money;
  /**
   * @maxItems 256
   */
  changes: CornerTerrainChange[];
  /**
   * @maxItems 64
   */
  skipped: CornerTerrainSkip[];
  /**
   * @maxItems 64
   */
  decorations?: AuthoringDecoration[];
}
export interface CornerTerrainChange {
  position: Position;
  beforeGround: number;
  afterGround: number;
  beforeNE: number;
  beforeSE: number;
  beforeSW: number;
  beforeNW: number;
  afterNE: number;
  afterSE: number;
  afterSW: number;
  afterNW: number;
  remove: boolean;
  losesForest: boolean;
  losesOwnership: boolean;
}
export interface CornerTerrainSkip {
  position: Position;
  reason:
    | "invalidInput"
    | "outside"
    | "unmatchedCorners"
    | "groundLevel"
    | "cornerLimit"
    | "floor"
    | "occupied"
    | "roof"
    | "capacityLimit"
    | "noChange"
    | "inconsistentNeighbors"
    | "unrepresentableHeight"
    | "mountainRequired"
    | "terraceRequired"
    | "higherNeighbor";
}
export interface AuthoringDecoration {
  position: Position;
  forest: Forest | null;
  creekConnections: number;
}
export interface RailwayPreview {
  query: RailwayQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  reverseBend: boolean;
  /**
   * @maxItems 8192
   */
  cells: RailwayRouteCell[];
  /**
   * @maxItems 65536
   */
  addedPiers: Position[];
  /**
   * @maxItems 24576
   */
  losses: RailwayLoss[];
}
export interface RailwayRouteCell {
  position: Position;
  beforePattern: number | null;
  afterPattern: number | null;
  protectedByCar: boolean;
  beforeRoad?: RoadPattern;
  afterRoad?: RoadPattern;
  roadCost?: Counter;
  createsCrossing?: boolean;
}
export interface RoadPattern {
  definition: Definition;
  mask: number;
}
export interface RailwayLoss {
  kind: "pier" | "reclamation" | "accessory" | "roadCar" | "fence";
  position: Position;
  ownerId: Counter;
  supportedOwnerId: Counter | null;
}
export interface SlopePreview {
  query: SlopeQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  base: Position;
  climb: 0 | 2 | 4 | 6;
  /**
   * @maxItems 8
   */
  members:
    | []
    | [SlopeMember]
    | [SlopeMember, SlopeMember]
    | [SlopeMember, SlopeMember, SlopeMember]
    | [SlopeMember, SlopeMember, SlopeMember, SlopeMember]
    | [SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember]
    | [SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember]
    | [SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember]
    | [SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember, SlopeMember];
  /**
   * @maxItems 4
   */
  rails:
    | []
    | [SlopeRailPosition]
    | [SlopeRailPosition, SlopeRailPosition]
    | [SlopeRailPosition, SlopeRailPosition, SlopeRailPosition]
    | [SlopeRailPosition, SlopeRailPosition, SlopeRailPosition, SlopeRailPosition];
  /**
   * @maxItems 65536
   */
  addedPiers: Position[];
  /**
   * @maxItems 24576
   */
  losses: RailwayLoss[];
}
export interface SlopeMember {
  position: Position;
  kind: "traffic" | "slopefiller" | "slopesupport" | "slopewall";
  pattern: number | null;
  drawGroundBelow: boolean;
  drawGroundAbove: boolean;
}
export interface SlopeRailPosition {
  level: number;
  position: Position;
  pattern: number;
  zDiff: -1 | 0 | 1;
  zAngle: 0 | 2 | 4 | 6;
}
export interface RemovalPreview {
  query: RemovalQuery;
  legal: boolean;
  reason: string | null;
  objectKind: "terrain" | "forest" | "creek" | "terrace" | "slope" | "pier" | "railway" | "line" | "groundCover";
  /**
   * @maxItems 65536
   */
  positions: Position[];
  /**
   * @maxItems 8192
   */
  path: Position[];
  /**
   * @maxItems 65536
   */
  skipped: RemovalSkip[];
}
export interface RemovalSkip {
  position: Position;
  reason: string;
}
export interface FleetTradePreview {
  query: FleetTradeQuery;
  price: Counter;
  normalCapacity: Counter;
  seatedCapacity: Counter;
  packedCapacity: Counter;
}
export interface FleetDeploymentPreview {
  query: FleetDeploymentQuery;
  legal: boolean;
  reason: string | null;
  isReversed: boolean;
  /**
   * @maxItems 100
   */
  cars: FleetDeploymentCar[];
}
export interface FleetDeploymentCar {
  carId: Counter;
  location: Position;
  heading: number;
}
export interface StationBuildingPreview {
  query: StationBuildingQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  /**
   * @maxItems 32768
   */
  positions: Position[];
  /**
   * @maxItems 24576
   */
  losses: RailwayLoss[];
}
export interface ThinPlatformPreview {
  query: ThinPlatformQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  /**
   * @maxItems 32768
   */
  positions: Position[];
}
export interface WidePlatformPreview {
  query: WidePlatformQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  /**
   * @maxItems 32768
   */
  positions: Position[];
}
export interface PlatformProperties {
  query: PlatformPropertiesQuery;
  /**
   * @maxItems 65536
   */
  candidates: PlatformHostCandidate[];
}
export interface PlatformHostCandidate {
  id: Counter;
  revision: Counter;
  location: Position;
  isStation: boolean;
  stationId: Counter;
  stationRevision: Counter;
  stationLocation: Position;
}
export interface PassagePreview {
  query: PassageQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  /**
   * @maxItems 32768
   */
  positions: Position[];
}
export interface StationInformationQuery {
  expectedWorldEpoch: Counter;
  expectedRevision: Counter;
  expectedMinute: Counter;
  stationId: Counter;
  platformId: Counter;
  trainId: Counter;
  latest?: boolean;
}
export interface StationInformation {
  query: StationInformationQuery;
  demand: number | null;
  waiting: number | null;
  averageBoarded: number | null;
  averageAlighted: number | null;
  stopIndex: number | null;
  yardIndex: number | null;
  controllerId: Counter | null;
  reason:
    | "disconnected"
    | "noPlatform"
    | "noTrain"
    | "unplaced"
    | "direction"
    | "length"
    | "away"
    | "position"
    | "pass"
    | "forwarding"
    | "wait"
    | "ready";
  waitMinutes: number;
  observedRevision: Counter;
  observedMinute: Counter;
}
export interface SignalStatusQuery {
  expectedWorldEpoch: Counter;
  signal: Position;
}
export interface SignalStatus {
  query: SignalStatusQuery;
  cars: number;
  trainId: Counter | null;
  /**
   * @maxItems 128
   */
  waitingFor: Counter[];
  routeLength: number;
  complete: boolean;
}
export interface CityPreview {
  query: CityQuery;
  canCancel: boolean;
  reason: string | null;
  cost: Counter;
  structure: CityStructure;
  population?: null | {
    residents: number;
    outgoing: number;
    incoming: number;
    landValue: number;
  };
}
export interface FixedCityPreview {
  query: FixedCityQuery;
  legal: boolean;
  reason: string | null;
  cost: Money;
  /**
   * @maxItems 32768
   */
  positions: Position[];
  /**
   * @maxItems 24576
   */
  losses: RailwayLoss[];
}
export interface LandPreview {
  query: LandQuery;
  legal: boolean;
  reason: string | null;
  amount: Money;
  /**
   * @maxItems 32768
   */
  cells: LandCell[];
  /**
   * @maxItems 32768
   */
  reclaimed: LandReclamation[];
  /**
   * @maxItems 32768
   */
  positions: Position[];
}
export interface LandCell {
  position: Position;
  status:
    | "buyable"
    | "sellable"
    | "outside"
    | "underground"
    | "owned"
    | "protected"
    | "notProperty"
    | "vacant"
    | "placeable"
    | "removable"
    | "uneven"
    | "notCover";
  value: Money;
  ownerId: Counter | null;
  definition?: Definition;
  creekConnections?: number;
  /**
   * @minItems 1
   * @maxItems 4
   */
  fenceEdges?:
    | [LandFenceEdge]
    | [LandFenceEdge, LandFenceEdge]
    | [LandFenceEdge, LandFenceEdge, LandFenceEdge]
    | [LandFenceEdge, LandFenceEdge, LandFenceEdge, LandFenceEdge];
}
export interface LandFenceEdge {
  side: number;
  previous: Definition | null;
}
export interface LandReclamation {
  ownerId: Counter;
  position: Position;
  value: Money;
  removalCost: Money;
}
export interface LandValueMapQuery {
  expectedWorldEpoch: Counter;
}
/**
 * World.landValue for every storage (h,v) column, row-major: values[v*horizontalSize+h].
 */
export interface LandValueMap {
  query: LandValueMapQuery;
  observedRevision: Counter;
  observedMinute: Counter;
  horizontalSize: number;
  verticalSize: number;
  /**
   * @maxItems 1708196
   */
  values: number[];
}
/**
 * Exactly one inspected subject accompanies the quote amount.
 */
export interface EconomyPreview {
  query: EconomyQuery;
  reason: string | null;
  amount: Money;
  subsidiary?: SubsidiaryQuote;
  loan?: BankLoan;
  deposit?: BankDeposit;
  company?: StockCompany;
  stadium?: Stadium;
  bank?: BankCounter;
}
/**
 * Subsidiary inspection. P8-09 adds the market window's profit (収支), sales (売上) and cost (経費) columns; profit and sales may be negative.
 */
export interface SubsidiaryQuote {
  structureId: EntityId;
  listed: boolean;
  owned: boolean;
  listedMinute: Counter | null;
  marketPrice: Money;
  profit: Money;
  sales: Money;
  cost: Money;
}
/**
 * P8-11 bank counter quote (subject bank, id 1): BankModule.status, the next opening (now when open, else the next weekday 09:00; ECON-D014), the ECON-D012 debt limit (the quote amount; may be negative), the running totals, the three offered terms' rates and every instrument in id order.
 */
export interface BankCounter {
  status: "open" | "closed" | "holiday";
  nextOpening: Counter;
  debtLimit: Money;
  totalDebt: Money;
  totalDeposit: Money;
  /**
   * @minItems 3
   * @maxItems 3
   */
  terms: [BankTerm, BankTerm, BankTerm];
  /**
   * @maxItems 8192
   */
  loans: BankInstrument[];
  /**
   * @maxItems 8192
   */
  deposits: BankInstrument[];
}
export interface BankTerm {
  years: 1 | 3 | 5;
  loanRate: number;
  depositRate: number;
}
/**
 * One loan or deposit as the counter values it: amountToday (what repaying or cancelling it now involves) and amountDue (at maturity).
 */
export interface BankInstrument {
  id: EntityId;
  amountToday: Money;
  amountDue: Money;
}
export interface AccountReportQuery {
  expectedWorldEpoch: Counter;
  expectedRevision: Counter;
  expectedMinute: Counter;
  latest?: boolean;
}
export interface AccountReport {
  query: AccountReportQuery;
  cash: Money;
  debts: Money;
  /**
   * @minItems 5
   * @maxItems 5
   */
  genres: [AccountGenreReport, AccountGenreReport, AccountGenreReport, AccountGenreReport, AccountGenreReport];
  journalCursor: Counter;
  observedRevision: Counter;
  observedMinute: Counter;
}
export interface AccountGenreReport {
  genre:
    | "{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}"
    | "{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}"
    | "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}"
    | "{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}"
    | "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}";
  sales: AccountPeriods;
  expenditures: AccountPeriods;
}
export interface AccountPeriods {
  today: Counter;
  yesterday: Counter;
  thisMonth: Counter;
  lastMonth: Counter;
  thisYear: Counter;
  lastYear: Counter;
}
export interface AccountHistoryReport {
  query: AccountReportQuery;
  /**
   * @minItems 5
   * @maxItems 5
   */
  genres: [AccountGenreWindows, AccountGenreWindows, AccountGenreWindows, AccountGenreWindows, AccountGenreWindows];
  journalCursor: Counter;
  observedRevision: Counter;
  observedMinute: Counter;
}
export interface AccountGenreWindows {
  genre:
    | "{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}"
    | "{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}"
    | "{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}"
    | "{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}"
    | "{2669F15B-66F2-4c77-8A48-1A20783EB9F5}";
  sales: AccountWindows;
  expenditures: AccountWindows;
}
export interface AccountWindows {
  /**
   * @minItems 31
   * @maxItems 31
   */
  daysAgo: [
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter
  ];
  /**
   * @minItems 12
   * @maxItems 12
   */
  monthsAgo: [
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter,
    Counter
  ];
}
/**
 * P8-10 subsidiary market window lists as observed at the current minute: sell is every owned company in structure order, buy the listed companies newest listing first. Read-only; a trade reviews one company through EconomyPreview.
 */
export interface SubsidiaryMarketReport {
  query: AccountReportQuery;
  /**
   * @maxItems 65536
   */
  sell: SubsidiaryQuote[];
  /**
   * @maxItems 65536
   */
  buy: SubsidiaryQuote[];
  observedRevision: Counter;
  observedMinute: Counter;
}
/**
 * P8-21 computed balance sheet (a port adaptation of BalanceSheetForm's sample page): cash, bank deposits (totalDeposit), securities (assessed), owned subsidiaries (market price), owned land (land value), trains (resale); loans (totalDebt); assets, liabilities and net = assets - liabilities. Read-only; ECON-D007/D041/D042.
 */
export interface BalanceSheet {
  query: AccountReportQuery;
  cash: Money;
  deposits: BalanceSheetLine;
  securities: BalanceSheetLine;
  subsidiaries: BalanceSheetLine;
  land: BalanceSheetLine;
  trains: BalanceSheetLine;
  assets: WideMoney;
  loans: BalanceSheetLine;
  liabilities: WideMoney;
  net: WideMoney;
  journalCursor: Counter;
  observedRevision: Counter;
  observedMinute: Counter;
}
/**
 * One balance-sheet line: its amount and the number of items it values.
 */
export interface BalanceSheetLine {
  amount: WideMoney;
  count: number;
}
