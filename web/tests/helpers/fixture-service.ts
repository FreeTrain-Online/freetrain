import type { SnapshotRead as Snapshot } from '../../src/lib/live-mixed-state.ts';
import type { Rejected } from '../../src/generated/contracts.ts';
import type { FixtureBehavior, ReadState, SessionClient } from '../../src/lib/session-client.ts';

const initialFixture: Snapshot = {
  type: 'snapshot',
  worldEpoch: '1',
  revision: '0',
  tick: '0',
  paused: true,
  cash: '1000000',
  map: { width: 32, height: 64, levels: 8, coordinateSystem: 'hv' },
  trains: [{
    id: 'train-1', revision: '0', name: 'Local 1', position: { x: 12, y: 8, z: 1 }, cars: 3,
    controller: 'automatic', heading: 2,
    carPositions: [{ x: 12, y: 8, z: 1 }, { x: 11, y: 8, z: 1 }, { x: 10, y: 8, z: 1 }],
    carHeadings: [2, 2, 2], state: 'moving', controlLease: null,
  }],
  stations: [{ id: 'station-1', revision: '0', name: '中央駅', position: { x: 20, y: 8, z: 1 } }],
  buildings: [],
  tracks: [],
  ruleset: 'reference-spatial-4',
  contentVersion: 'reference-spatial-content-2',
  requiredPacks: [{ id: 'reference-spatial', version: '2' }],
};

type DeepReadonly<T> = T extends object ? { readonly [K in keyof T]: DeepReadonly<T[K]> } : T;

function freeze<T extends object>(value: T): DeepReadonly<T> {
  Object.values(value).forEach(child => { if (child && typeof child === 'object') freeze(child); });
  return Object.freeze(value) as DeepReadonly<T>;
}

// UI fixture only: no clock, movement, network, persistence or simulation rules.
// One service survives connection replacement so reconnect recovers confirmed edits.
export function createFixtureService(delays: { normal: number; delayed?: number } = { normal: 180, delayed: 900 }) {
  let state = freeze(structuredClone(initialFixture) as Snapshot);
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
