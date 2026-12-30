import type { SnapshotRead as Snapshot } from './live-mixed-state.ts';
import type { Accepted, Command, Rejected, CornerTerrainQuery, CornerTerrainPreview, SpatialQuery, SpatialPreview, PresenceParticipant, CheckpointStatus, WorldLoading } from '../generated/contracts.ts';
import type { ConnectRefusal } from './session-close.ts';

export type DeepReadonly<T> = T extends object ? { readonly [K in keyof T]: DeepReadonly<T[K]> } : T;
export type ReadState = DeepReadonly<Snapshot>;
// The participants connected to the session now (server order: owners, operators, observers).
export type Participants = readonly Readonly<PresenceParticipant>[];
// Why the server's automatic checkpoint is failing (see protocol README, Checkpoint status).
export type CheckpointError = NonNullable<CheckpointStatus['error']>;
// Who stopped the world to load or import another map (see protocol README, World loading).
export type LoadingWorld = Readonly<Pick<WorldLoading, 'participantId' | 'source'>>;
export type ConnectionStatus = 'loading' | 'ready' | 'disconnected' | 'accessRequired' | 'incompatible';
// A quote refused because funds would leave the range the server can record (ECON-D033).
export class MoneyLimitError extends Error {}
export interface SessionClient {
  readonly anonymousAccess?: boolean;
  readonly connectionStage?: 'bootstrap' | 'joining' | 'synchronizing';
  readonly retryAt?: number;
  readonly refusal?: ConnectRefusal;
  readonly authRequiredAgain?: boolean;
  readonly participantId?: string;
  readonly role?: 'owner' | 'operator' | 'observer';
  readonly mode: 'fixture' | 'remote';
  subscribe(listener: (state: ReadState) => void): () => void;
  subscribeStatus?(listener: (status: ConnectionStatus) => void): () => void;
  subscribePresence?(listener: (participants: Participants) => void): () => void;
  subscribeCheckpoint?(listener: (error: CheckpointError | undefined) => void): () => void;
  subscribeLoading?(listener: (loading: LoadingWorld | undefined) => void): () => void;
  readonly unresolved?: boolean;
  send(command: Command): Promise<Accepted | Rejected>;
  previewFleetTrade?(query:import('../generated/contracts.ts').FleetTradeQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').FleetTradePreview>;
  previewFleetDeployment?(query:import('../generated/contracts.ts').FleetDeploymentQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').FleetDeploymentPreview>;
  previewCorner?(query:CornerTerrainQuery,signal:AbortSignal):Promise<CornerTerrainPreview>;
  previewSlope?(query:import('../generated/contracts.ts').SlopeQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').SlopePreview>;
  previewCity?(query:import('../generated/contracts.ts').CityQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').CityPreview>;
  previewEconomy?(query:import('../generated/contracts.ts').EconomyQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').EconomyPreview>;
  previewStationBuilding?(query:import('../generated/contracts.ts').StationBuildingQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').StationBuildingPreview>;
  previewLand?(query:import('../generated/contracts.ts').LandQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').LandPreview>;
  previewFixedCity?(query:import('../generated/contracts.ts').FixedCityQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').FixedCityPreview>;
  previewPassage?(query:import('../generated/contracts.ts').PassageQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').PassagePreview>;
  previewThinPlatform?(query:import('../generated/contracts.ts').ThinPlatformQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').ThinPlatformPreview>;
  landValueMap?(query:import('../generated/contracts.ts').LandValueMapQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').LandValueMap>;
  /** What a single-track signal answers the train standing at it. */
  signalStatus?(query:import('../generated/contracts.ts').SignalStatusQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').SignalStatus>;
  stationInformation?(query:import('../generated/contracts.ts').StationInformationQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').StationInformation>;
  accountReport?(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').AccountReport>;
  accountHistory?(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').AccountHistoryReport>;
  subsidiaryMarket?(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').SubsidiaryMarketReport>;
  balanceSheet?(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').BalanceSheet>;
  platformProperties?(query:import('../generated/contracts.ts').PlatformPropertiesQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').PlatformProperties>;
  previewWidePlatform?(query:import('../generated/contracts.ts').WidePlatformQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').WidePlatformPreview>;
  previewRailway?(query:import('../generated/contracts.ts').RailwayQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').RailwayPreview>;
  previewRemoval?(query:import('../generated/contracts.ts').RemovalQuery,signal:AbortSignal):Promise<import('../generated/contracts.ts').RemovalPreview>;
  previewSpatial?(query:SpatialQuery,signal:AbortSignal):Promise<SpatialPreview>;
  dispose(): void;
}
export type FixtureBehavior = 'normal' | 'delayed' | 'rejected';
