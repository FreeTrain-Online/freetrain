import {currentCityDraft} from './city-edit.ts';
import {currentEconomyDraft} from './economy-edit.ts';
import { createDepartureEvents } from './departure-events.ts';
import { loadEnabledContent, type EnabledContent } from './optional-content.ts';
import type { Accepted, Command, Join, Rejected, SoundEvent, DepartureBell } from '../generated/contracts.ts';
import { MoneyLimitError, type CheckpointError, type ConnectionStatus, type LoadingWorld, type Participants, type ReadState, type SessionClient } from './session-client.ts';
import { applyDelta, immutable, parseMessage, parseSpatialPreview, parseCornerPreview, parseRailwayPreview, parseSlopePreview, parseRemovalPreview, parseCityPreview, parseEconomyPreview, parseFixedCityPreview, parseLandPreview, parseStationBuildingPreview, parseThinPlatformPreview, parsePassagePreview, parseWidePlatformPreview, parsePlatformProperties, parseSignalStatus, parseStationInformation, parseLandValueMap, parseAccountReport, parseAccountHistory, parseSubsidiaryMarket, parseBalanceSheet, parseFleetTradePreview, parseFleetDeploymentPreview } from './protocol.ts';
import { removalQueryKey } from './object-removal.ts';
import { isRailwayPromotion, railwayQueryKey, slopeQueryKey, RailwayPreviewRequestError } from './railway-edit.ts';
import {snapshotRead} from './live-mixed-state.ts';
import { IncompatibleWorldError, sameIdentity, isMixedWorld } from './world-identity.ts';
import { StateAssembler } from './state-transfer.ts';
import {connectRefusal, reconnectSchedule, sessionCloseReason, type ConnectRefusal} from './session-close.ts';

const transferDeadlineMs = 32_000;
/** The session protocol this client speaks (also named in `compatibility`); error reports quote it. */
export const protocolVersion = 20;
const compatibility = 'protocolVersion=20&contentVersion=reference-spatial-content-2&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
export async function authorize(secret: string): Promise<boolean> {
  const response = await fetch('/api/access', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ secret }), signal: AbortSignal.timeout(5000) });
  return response.ok;
}
export async function leaveGame(): Promise<void> {
  const response = await fetch('/api/leave', { method: 'POST', credentials: 'same-origin', signal: AbortSignal.timeout(5000) });
  if (!response.ok) throw new Error('Leave game could not be confirmed');
}
// A retry is automatic only on the same open socket, with the same request ID,
// within the server's advertised/documented two-minute in-memory receipt window.
// Any connection loss ends pending operations as unresolved; they are never replayed.
export function createRemoteSessionClient(onSound?: (event: SoundEvent | DepartureBell, epoch: string) => void, onContent?: (content: EnabledContent) => void): SessionClient {
  const departures = createDepartureEvents();
  const listeners = new Set<(read: ReadState) => void>();
  const statuses = new Set<(status: ConnectionStatus) => void>();
  // A fresh roster follows every join, so a previous connection's list is replaced at once.
  const presenceListeners = new Set<(participants: Participants) => void>();
  let participants: Participants | undefined;
  // The server's automatic checkpoint outcome, reported after every join (undefined: saving works).
  const checkpointListeners = new Set<(error: CheckpointError | undefined) => void>();
  let checkpointKnown = false, checkpointError: CheckpointError | undefined;
  // Whether an Owner loads another map, reported after every join (undefined: the world runs).
  const loadingListeners = new Set<(loading: LoadingWorld | undefined) => void>();
  let loadingKnown = false, loading: LoadingWorld | undefined;
  const pending = new Map<string, { command: Command; resolve: (value: Accepted | Rejected) => void; reject: (error: Error) => void; timer: ReturnType<typeof setTimeout>; attempts: number }>();
  const controller = new AbortController();
  let socket: WebSocket | undefined;
  let read: ReadState | undefined;
  let join: Join | undefined;
  let status: ConnectionStatus = 'loading';
  let disposed = false;
  let selectedCompatibility = compatibility;
  let anonymousAccess = false;
  let connectionStage: 'bootstrap' | 'joining' | 'synchronizing' = 'bootstrap';
  let retryAt: number | undefined;
  // Kept while retrying, so the explanation stays until a retry has another outcome.
  let refusal: ConnectRefusal | undefined;
  let authorizedBefore = false;
  let authRequiredAgain = false;
  let reconnectTimer: ReturnType<typeof setTimeout> | undefined;
  let heartbeat: ReturnType<typeof setInterval> | undefined;
  let connectionTimer: ReturnType<typeof setTimeout> | undefined;
  let attempts = 0;
  let readySince: number | undefined;
  let resyncing = false;
  let unresolved = false;
  const setStatus = (next: ConnectionStatus) => { status = next; for (const listener of statuses) listener(next); };
  const publish = (next: ReadState) => { read = immutable(next); for (const listener of listeners) listener(read); };
  const clearPending = () => {
    if (pending.size) unresolved = true;
    for (const item of pending.values()) { clearTimeout(item.timer); item.reject(new Error('unresolved')); }
    pending.clear();
  };
  const fail = (reason = 'transportLost', planned = false, refused?: ConnectRefusal) => {
    refusal = refused;
    if (!disposed) console.warn('[FreeTrain] Session reconnecting', { reason });
    clearInterval(heartbeat); clearTimeout(connectionTimer); clearPending();
    if (socket) { socket.onclose = null; socket.close(4001,sessionCloseReason(reason)); socket = undefined; }
    join = undefined; departures.reset();
    const schedule = reconnectSchedule(attempts, readySince === undefined ? undefined : performance.now() - readySince, planned);
    attempts = schedule.attempts;
    readySince = undefined;
    if (disposed) return;
    const delay = schedule.delay;
    retryAt = Date.now() + delay;
    setStatus('disconnected');
    clearTimeout(reconnectTimer);
    reconnectTimer = setTimeout(connect, delay);
  };
  const suspend = () => { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ type: 'inputReset' })); };
  const incompatible = () => {
    clearInterval(heartbeat);clearTimeout(connectionTimer);clearTimeout(reconnectTimer);clearPending();
    if(socket){socket.onclose=null;socket.close();socket=undefined;}
    join=undefined;read=undefined;setStatus('incompatible');
  };
  const visibility = () => { if (document.hidden) suspend(); };
  const blur = () => suspend();
  document.addEventListener('visibilitychange', visibility);
  window.addEventListener('blur', blur);
  const connect = async () => {
    if (disposed) return;
    retryAt = undefined; connectionStage = 'bootstrap';
    setStatus('loading');
    try {
      const response = await fetch(`/api/bootstrap?${compatibility}&metadataOnly=true`, { signal: AbortSignal.any([controller.signal, AbortSignal.timeout(5000)]), credentials: 'same-origin' });
      if (disposed) return;
      if (response.status === 401) {
        const access = await response.json().catch(() => ({}));
        if (disposed) return;
        anonymousAccess = access.anonymousAccess === true;
        authRequiredAgain = authorizedBefore; read = undefined; refusal = undefined;
        return setStatus('accessRequired');
      }
      if (response.status === 426) return setStatus('incompatible');
      if (!response.ok) throw new Error('Bootstrap failed');
      const contentHash=response.headers.get('X-FreeTrain-Content-Set');
      if(contentHash) {
        const content=await loadEnabledContent(contentHash,AbortSignal.any([controller.signal,AbortSignal.timeout(30000)]));
        if(disposed) return;
        selectedCompatibility=compatibility+'&packSetHash='+encodeURIComponent(content.setHash);
        onContent?.(content);
      }
      const bootstrap = parseMessage(await response.text());
      if (bootstrap.type !== 'join' && bootstrap.type !== 'sessionOffer') throw new Error('Expected session offer');
      connectionStage = 'joining'; setStatus('loading');
      const url = new URL(`/api/session?${selectedCompatibility}`, location.href);
      url.searchParams.set('appliedRevisions', 'true');
      url.searchParams.set('presence', 'true');
      url.searchParams.set('checkpointStatus', 'true');
      url.searchParams.set('worldLoading', 'true');
      url.searchParams.set('refusalReason', 'true');
      url.protocol = location.protocol === 'https:' ? 'wss:' : 'ws:';
      const current = socket = new WebSocket(url);
      const acknowledge = ({worldEpoch, revision}: {worldEpoch: string; revision: string}) => {
        if (join?.appliedRevisions && current.readyState === WebSocket.OPEN)
          current.send(JSON.stringify({type: 'stateApplied', worldEpoch, revision}));
      };
      connectionTimer = setTimeout(()=>fail('joinTimeout'), transferDeadlineMs);
      const assembly = new StateAssembler();
      let receiving=Promise.resolve(),queued=0;
      current.onmessage = event => {
        if(++queued>32){console.warn('[FreeTrain] Session receive queue exceeded',{queued});current.close(4002,'receive-queue-limit');return;}
        receiving=receiving.then(async()=>{
        queued--;
        if (disposed || socket !== current) return;
        let packetType='unparsed';
        try {
          let message = parseMessage(event.data);
          packetType=message.type;
          if(message.type==='stateChunk') {
            if(!assembly.pending) {
              connectionStage='synchronizing';setStatus('loading');clearTimeout(connectionTimer);
              connectionTimer=setTimeout(()=>fail('stateTransferTimeout'), transferDeadlineMs);
            }
            const complete=await assembly.accept(message);
            if(!complete||disposed||socket!==current)return;
            message=complete;
          } else if(assembly.pending)throw new Error('State interrupted');
          switch (message.type) {
            case 'join':
              if (message.protocolVersion !== protocolVersion || !sameIdentity(bootstrap,message) || message.worldEpoch !== message.snapshot.worldEpoch) throw new Error('Compatibility mismatch');
              if(isMixedWorld(message.snapshot)&&!message.snapshot.liveMixed)throw new IncompatibleWorldError('Missing live projection');
              clearTimeout(connectionTimer); join = message; refusal = undefined; resyncing = false; readySince = performance.now(); authorizedBefore = true; authRequiredAgain = false;
              departures.reset(message.snapshot.effectsBaseline);
              publish(snapshotRead(message.snapshot)); acknowledge(message.snapshot); setStatus('ready');
              if (document.hidden) suspend();
              break;
            case 'snapshot':
              if (!join) throw new Error('Snapshot before join');
              if(isMixedWorld(message)&&!message.liveMixed)throw new IncompatibleWorldError('Missing live projection');
              if(read&&(BigInt(message.worldEpoch)<BigInt(read.worldEpoch)||message.worldEpoch===read.worldEpoch&&BigInt(message.revision)<BigInt(read.revision)))throw new Error('Stale snapshot');
              // A validated replacement may select another supported whole
              // profile. Re-bootstrap its exact pack identity before revealing it.
              if(!sameIdentity(join,message)){
                if(read&&isRailwayPromotion(read,snapshotRead(message)))join={...join,ruleset:message.ruleset,contentVersion:message.contentVersion,requiredPacks:message.requiredPacks,snapshot:message};
                else {fail('worldProfileChanged',true);break;}
              }
              clearTimeout(connectionTimer); resyncing = false;
              if (read && read.worldEpoch !== message.worldEpoch) clearPending();
              departures.reset(message.effectsBaseline);
              publish(snapshotRead(message)); acknowledge(message); setStatus('ready'); break;
            case 'delta': {
              if (resyncing) break;
              const next = read && applyDelta(read, message);
              if (next) { publish(next); acknowledge(next); }
              else {
                console.warn('[FreeTrain] Session delta requires resync',{worldEpoch:message.worldEpoch,baseRevision:message.baseRevision,revision:message.revision});
                resyncing = true; connectionStage = 'synchronizing'; setStatus('loading'); current.send(JSON.stringify({ type: 'resync' }));
                connectionTimer = setTimeout(()=>fail('resyncTimeout'), join?.appliedRevisions ? transferDeadlineMs : 5000);
              }
              break;
            }
            case 'departureBell':
              if (read && departures.accept(message, read.worldEpoch) && status === 'ready') onSound?.(message, read.worldEpoch);
              break;
            case 'soundEvent':
              if (read && status === 'ready') onSound?.(message, read.worldEpoch);
              break;
            case 'checkpointStatus':
              checkpointKnown = true; checkpointError = message.error;
              for (const listener of checkpointListeners) listener(checkpointError);
              break;
            case 'worldLoading':
              loadingKnown = true; loading = message.active ? Object.freeze({ participantId: message.participantId, source: message.source }) : undefined;
              for (const listener of loadingListeners) listener(loading);
              break;
            case 'presence':
              participants = Object.freeze(message.participants.map(p => Object.freeze({ ...p })));
              for (const listener of presenceListeners) listener(participants);
              break;
            case 'accepted': case 'rejected': {
              const item = pending.get(message.requestId);
              if (!item) break;
              clearTimeout(item.timer); pending.delete(message.requestId);
              item.resolve(message); break;
            }
            default: throw new Error('Unexpected server message');
          }
        } catch (error) {
          console.warn('[FreeTrain] Session packet rejected',{type:packetType,reason:error instanceof Error?error.message:String(error)});
          // Browser callers may use 1000 or application codes 3000–4999.
          // 1002 throws InvalidAccessError here and poisons the receive chain.
          if(error instanceof IncompatibleWorldError)incompatible();else current.close(4002,sessionCloseReason(error instanceof Error?error.message:'invalid-session-packet'));
        }
        });
      };
      current.onopen = () => { heartbeat = setInterval(() => { if (current.readyState === WebSocket.OPEN) current.send('{"type":"heartbeat"}'); }, 5000); };
      current.onclose = event => fail(`socketClosed/${event.code}${event.reason?'/'+event.reason:''}`, false, connectRefusal(event.code));
      current.onerror = () => { /* onclose handles reconnect and ambiguous results. */ };
    } catch (error) { if (!disposed) {if(error instanceof IncompatibleWorldError)incompatible();else fail(error instanceof Error?error.message:'bootstrapFailed');} }
  };
  void connect();
  return {
    mode: 'remote',
    get connectionStage() { return connectionStage; },
    get retryAt() { return retryAt; },
    get refusal() { return refusal; },
    get authRequiredAgain() { return authRequiredAgain; },
    get anonymousAccess() { return anonymousAccess; },
    get participantId() { return join?.participantId; },
    get role() { return join?.role; },
    get unresolved() { return unresolved; },
    subscribe(listener) { listeners.add(listener); if (read) listener(read); return () => { listeners.delete(listener); }; },
    subscribeStatus(listener) { statuses.add(listener); listener(status); return () => { statuses.delete(listener); }; },
    subscribeCheckpoint(listener) { checkpointListeners.add(listener); if (checkpointKnown) listener(checkpointError); return () => { checkpointListeners.delete(listener); }; },
    subscribeLoading(listener) { loadingListeners.add(listener); if (loadingKnown) listener(loading); return () => { loadingListeners.delete(listener); }; },
    subscribePresence(listener) { presenceListeners.add(listener); if (participants) listener(participants); return () => { presenceListeners.delete(listener); }; },
    async previewCorner(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/terrain/corner/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(5000)])});
      if(!response.ok)throw new Error('Corner preview failed');
      const preview=parseCornerPreview(await response.json());
      const expected=query.rectangle&&query.action!=='plantForest'&&query.action!=='placeCreek'?{x:Math.min(query.position.x,query.rectangle.end.x),y:Math.min(query.position.y,query.rectangle.end.y),z:query.position.z}:query.position;
      if(disposed||join!==identity||status!=='ready'||preview.worldEpoch!==query.expectedWorldEpoch||BigInt(preview.geometryRevision)<BigInt(query.expectedGeometryRevision)||preview.action!==query.action||query.offsetX===null&&(preview.position.x!==expected.x||preview.position.y!==expected.y||preview.position.z!==expected.z))throw new Error('Stale corner preview');
      return preview;
    },
    async previewSlope(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/railway/slope/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Slope preview failed');
      const preview=parseSlopePreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||slopeQueryKey(preview.query)!==slopeQueryKey(query))throw new Error('Stale railway preview');
      return preview;
    },
    async previewRemoval(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/removal/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Removal preview failed');
      const preview=parseRemovalPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||removalQueryKey(preview.query)!==removalQueryKey(query))throw new Error('Stale removal preview');
      return preview;
    },
    async previewCity(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity||!read||!currentCityDraft(read,query))throw new Error('Unavailable');
      const response=await fetch(`/api/city/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('City preview failed');
      const preview=parseCityPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||!read||!currentCityDraft(read,query)||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale city preview');
      return preview;
    },
    async previewEconomy(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity||!read||!currentEconomyDraft(read,query))throw new Error('Unavailable');
      const response=await fetch(`/api/economy/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Economy preview failed');
      const preview=parseEconomyPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||!read||!currentEconomyDraft(read,query)||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale economy preview');
      return preview;
    },
    async previewLand(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/land/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('City preview failed');
      const preview=parseLandPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale city preview');
      return preview;
    },
    async previewFixedCity(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/city/fixed/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('City preview failed');
      const preview=parseFixedCityPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale city preview');
      return preview;
    },
    async previewStationBuilding(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/station/building/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Station preview failed');
      const preview=parseStationBuildingPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale station preview');
      return preview;
    },
    async previewPassage(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/station/passage/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Station preview failed');
      const preview=parsePassagePreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale station preview');
      return preview;
    },
    async previewThinPlatform(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/station/platform/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Station preview failed');
      const preview=parseThinPlatformPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale station preview');
      return preview;
    },
    async landValueMap(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/land/values?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Land value map unavailable');
      const map=parseLandValueMap(await response.json());
      if(disposed||join!==identity||status!=='ready'||map.query.expectedWorldEpoch!==query.expectedWorldEpoch)throw new Error('Stale land value map');
      return map;
    },
    async signalStatus(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/railway/signal?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Signal status unavailable');
      const result=parseSignalStatus(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(result.query)!==JSON.stringify(query))throw new Error('Stale signal status');
      return result;
    },
    async stationInformation(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/station/information?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Station information unavailable');
      const information=parseStationInformation(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(information.query)!==JSON.stringify(query))throw new Error('Stale station information');
      return information;
    },
    async accountReport(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/economy/accounts?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Account report unavailable');
      const report=parseAccountReport(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(report.query)!==JSON.stringify(query))throw new Error('Stale account report');
      return report;
    },
    async accountHistory(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/economy/account-history?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Account history unavailable');
      const history=parseAccountHistory(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(history.query)!==JSON.stringify(query))throw new Error('Stale account history');
      return history;
    },
    async subsidiaryMarket(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/economy/subsidiary-market?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Subsidiary market unavailable');
      const market=parseSubsidiaryMarket(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(market.query)!==JSON.stringify(query))throw new Error('Stale subsidiary market');
      return market;
    },
    async balanceSheet(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/economy/balance-sheet?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Balance sheet unavailable');
      const sheet=parseBalanceSheet(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(sheet.query)!==JSON.stringify(query))throw new Error('Stale balance sheet');
      return sheet;
    },
    async platformProperties(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/station/platform/properties?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Platform properties failed');
      const properties=parsePlatformProperties(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(properties.query)!==JSON.stringify(query))throw new Error('Stale platform properties');
      return properties;
    },
    async previewWidePlatform(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/station/wide-platform/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Station preview failed');
      const preview=parseWidePlatformPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale station preview');
      return preview;
    },
    async previewRailway(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/railway/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(response.status===400)throw new RailwayPreviewRequestError('Railway preview request rejected');
      if(!response.ok)throw new Error('Railway preview failed');
      const preview=parseRailwayPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||railwayQueryKey(preview.query)!==railwayQueryKey(query))throw new Error('Stale railway preview');
      return preview;
    },
    async previewFleetTrade(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/fleet/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(response.status===400&&(await response.json().catch(()=>null))?.code==='moneyLimit')throw new MoneyLimitError('Fleet quote exceeds the money limit');
      if(!response.ok)throw new Error('Fleet quote unavailable');
      const preview=parseFleetTradePreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale fleet quote');
      return preview;
    },
    async previewFleetDeployment(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/fleet/deployment/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(10000)])});
      if(!response.ok)throw new Error('Fleet quote unavailable');
      const preview=parseFleetDeploymentPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||JSON.stringify(preview.query)!==JSON.stringify(query))throw new Error('Stale fleet quote');
      return preview;
    },
    async previewSpatial(query,signal) {
      const identity=join;
      if(disposed||status!=='ready'||!identity)throw new Error('Unavailable');
      const response=await fetch(`/api/spatial/preview?${selectedCompatibility}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(query),credentials:'same-origin',signal:AbortSignal.any([signal,controller.signal,AbortSignal.timeout(5000)])});
      if(!response.ok)throw new Error('Spatial preview failed');
      const preview=parseSpatialPreview(await response.json());
      if(disposed||join!==identity||status!=='ready'||preview.worldEpoch!==query.expectedWorldEpoch||!sameIdentity(identity,preview))throw new Error('Stale spatial preview');
      return preview;
    },
    send(command) {
      if (disposed || status !== 'ready' || socket?.readyState !== WebSocket.OPEN || pending.size >= 32 || pending.has(command.requestId)) return Promise.reject(new Error('Unavailable'));
      return new Promise((resolve, reject) => {
        const retry = () => {
          const item = pending.get(command.requestId);
          if (!item) return;
          if (join && status === 'loading') {
            item.timer = setTimeout(retry, 2000);
            return;
          }
          if (++item.attempts >= 3) {
            fail(`commandAcknowledgementTimeout/${item.command.payload.kind}`); return;
          }
          if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(command));
          item.timer = setTimeout(retry, 2000);
        };
        pending.set(command.requestId, { command, resolve, reject, timer: setTimeout(retry, 2000), attempts: 0 });
        socket!.send(JSON.stringify(command));
      });
    },
    dispose() {
      disposed = true; controller.abort(); clearTimeout(reconnectTimer); clearInterval(heartbeat); clearTimeout(connectionTimer);
      document.removeEventListener('visibilitychange', visibility); window.removeEventListener('blur', blur);
      clearPending(); listeners.clear(); statuses.clear();
      if (socket) { socket.onclose = null; socket.close(); }
    },
  };
}
