import type { SnapshotRead as Snapshot } from './live-mixed-state.ts';
import fixture from '../../../prototype/protocol/fixtures/snapshot.json' with { type: 'json' };
import type { Accepted, Command, Rejected, CornerTerrainQuery, CornerTerrainPreview, SpatialQuery, SpatialPreview, PresenceParticipant } from '../generated/contracts.ts';

type DeepReadonly<T> = T extends object ? { readonly [K in keyof T]: DeepReadonly<T[K]> } : T;
export type ReadState = DeepReadonly<Snapshot>;
// The participants connected to the session now (server order: owners, operators, observers).
export type Participants = readonly Readonly<PresenceParticipant>[];
export type ConnectionStatus = 'loading' | 'ready' | 'disconnected' | 'accessRequired' | 'incompatible';
// A quote refused because funds would leave the range the server can record (ECON-D033).
export class MoneyLimitError extends Error {}
export interface SessionClient {
  readonly anonymousAccess?: boolean;
  readonly connectionStage?: 'bootstrap' | 'joining' | 'synchronizing';
  readonly retryAt?: number;
  readonly authRequiredAgain?: boolean;
  readonly participantId?: string;
  readonly role?: 'owner' | 'operator' | 'observer';
  readonly mode: 'fixture' | 'remote';
  subscribe(listener: (state: ReadState) => void): () => void;
  subscribeStatus?(listener: (status: ConnectionStatus) => void): () => void;
  subscribePresence?(listener: (participants: Participants) => void): () => void;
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
function freeze<T extends object>(value: T): DeepReadonly<T> {
  Object.values(value).forEach(child => { if (child && typeof child === 'object') freeze(child); });
  return Object.freeze(value) as DeepReadonly<T>;
}
export type FixtureBehavior = 'normal' | 'delayed' | 'rejected';

// UI fixture only: no clock, movement, network, persistence or simulation rules.
// One service survives connection replacement so reconnect recovers confirmed edits.
export function createFixtureService(delays = { normal: 180, delayed: 900 }) {
  let state = freeze(structuredClone(fixture) as Snapshot);
  let behavior: FixtureBehavior = 'normal';
  const connections = new Set<Set<(state: ReadState) => void>>();
  const publish = (next: Snapshot) => {
    state = freeze(structuredClone(next));
    for (const listeners of connections) for (const listener of listeners) listener(state);
  };
  return {
    setBehavior(next: FixtureBehavior) { behavior = next; },
    publish,
    get diagnostics() {
      return { connections: connections.size, subscriptions: [...connections].reduce((n, listeners) => n + listeners.size, 0) };
    },
    connect(): SessionClient {
      const listeners = new Set<(state: ReadState) => void>();
      const pending = new Map<ReturnType<typeof setTimeout>, () => void>();
      let disposed = false;
      connections.add(listeners);
      return {
        mode: 'fixture', participantId: 'fixture-owner', role: 'owner',
        subscribePresence(listener) { listener([{ participantId: 'fixture-owner', role: 'owner' }]); return () => {}; },
        subscribe(listener) {
          if (disposed) throw new Error('Connection disposed');
          listeners.add(listener);
          listener(state);
          return () => { listeners.delete(listener); };
        },
        send(command) {
          const reject = (code: Rejected['code']): Rejected => ({ type: 'rejected', requestId: command.requestId, code, arguments: {} });
          if (disposed) return Promise.resolve(reject('notAuthorized'));
          const outcome = behavior;
          return new Promise(resolve => {
            const timer = setTimeout(() => {
              pending.delete(timer);
              if (outcome === 'rejected') return resolve(reject('invalidInput'));
              if (command.expectedWorldEpoch !== state.worldEpoch) return resolve(reject('staleEpoch'));
              const next = structuredClone(state) as Snapshot;
              const payload = command.payload;
              switch (payload.kind) {
                case 'setPlaybackRate': next.playbackRate = payload.rate; break;
                case 'run': next.paused = false; delete next.haltReason; break;
                case 'pause': next.paused = true; break;
                case 'step': next.tick = String(BigInt(next.tick) + 1n); break;
                case 'acquireControl': {
                  const train = next.trains.find(t => t.id === payload.trainId);
                  if (!train) return resolve(reject('invalidInput'));
                  train.controlLease = { participantId: 'fixture-owner', leaseId: 'fixture-lease', expiresAt: String(Date.now() + 5000) };
                  train.revision = String(BigInt(train.revision) + 1n);
                  break;
                }
                case 'releaseControl': {
                  const train = next.trains.find(t => t.id === payload.trainId);
                  if (!train) return resolve(reject('invalidInput'));
                  train.controlLease = null;
                  train.revision = String(BigInt(train.revision) + 1n);
                  break;
                }
                case 'setController': {
                  const train = next.trains.find(t => t.id === payload.trainId);
                  if (!train) return resolve(reject('invalidInput'));
                  if (train.revision !== payload.expectedRevision) return resolve(reject('staleRevision'));
                  train.controller = payload.controller;
                  train.revision = String(BigInt(train.revision) + 1n);
                  break;
                }
                case 'renameStation': {
                  const station = next.stations.find(s => s.id === payload.stationId);
                  if (!station || !payload.name.trim() || payload.name.length > 120) return resolve(reject('invalidInput'));
                  if (station.revision !== payload.expectedRevision) return resolve(reject('staleRevision'));
                  station.name = payload.name.trim();
                  station.revision = String(BigInt(station.revision) + 1n);
                  break;
                }
                default: return resolve(reject('invalidInput'));
              }
              next.revision = String(BigInt(next.revision) + 1n);
              publish(next);
              resolve({ type: 'accepted', requestId: command.requestId, worldEpoch: next.worldEpoch, sequence: next.revision, revision: next.revision, tick: next.tick });
            }, delays[outcome === 'delayed' ? 'delayed' : 'normal']);
            pending.set(timer, () => resolve(reject('notAuthorized')));
          });
        },
        dispose() {
          disposed = true;
          listeners.clear();
          connections.delete(listeners);
          for (const [timer, cancel] of pending) { clearTimeout(timer); cancel(); }
          pending.clear();
        },
      };
    },
  };
}
