import {currentQuote} from './quote-validity.ts';
import {cityCatalogChoice,fixedCityDefinition,type CityCatalogChoice} from './fixed-city-edit.ts';
import type { CornerTerrainQuery } from '../generated/contracts.ts';
import { platformPropertiesCommand } from './platform-properties.ts';
import { ownBellId, type PlatformBell } from './default-bell.ts';
import type { CommandPayload, Rejected, SpatialQuery } from '../generated/contracts.ts';
import type { CheckpointError, ConnectionStatus, FixtureBehavior, LoadingWorld, Participants, ReadState, SessionClient } from './session-client.ts';
import type { ConnectRefusal } from './session-close.ts';
import type { Locale } from './localization.ts';
import { initialCatalogSelection, isCatalogItem, signalDirections, emptyCatalogQueries, emptyCatalogFilters, catalogCategories, type SignalDirection, type CatalogCategory, type CatalogFilter } from './building-catalog.ts';
import { stocks } from './stock-catalog.ts';

// Imported reference families: a fixed pier and the condo's four supported heights.
export const catalog = Array.from({ length: 5 }, (_, index) => ({
  id: `catalog-${index + 1}`, family: index === 0 ? 'pier' as const : 'condo' as const,
  height: index === 0 ? 1 : index + 1, variant: 1,
}));
export interface ShellState {
  read?: ReadState;
  leaving: boolean;
  signedOut: boolean;
  retryAt?: number;
  // Why the server refuses this connection, kept while the client retries.
  refusal?: ConnectRefusal;
  connectionStage?: 'bootstrap' | 'joining' | 'synchronizing';
  authRequiredAgain?: boolean;
  anonymousAccess: boolean;
  participantId?: string;
  role?: 'owner' | 'operator' | 'observer';
  // Everyone connected to this world now, when the server reports it.
  participants?: Participants;
  // Why the server's automatic checkpoint is failing, as last reported. Kept across reconnects so
  // that a fresh join repeating the same outcome is not news.
  checkpointError?: CheckpointError;
  // Set while another map is loaded or imported. The world in `read` is stopped, or only a stand-in.
  worldLoading?: LoadingWorld;
  locale: Locale;
  draft: string;
  draftDirty: boolean;
  draftStationId?: string;
  draftInterrupted?: boolean;
  composing: boolean;
  pending: boolean;
  connection: ConnectionStatus;
  feedback: Rejected['code'] | 'idle' | 'waiting' | 'accepted' | 'unavailable' | 'unresolved' | 'leaveFailed';
  // Arguments of the last rejected command, e.g. a refused settings reason.
  feedbackArguments?: Record<string, string>;
  // The payload of this participant's last accepted command (P9-09 purchase/placement sound).
  acceptedCommand?: CommandPayload;
  behavior: FixtureBehavior;
  selectedBuilding: string;
  catalogSelections: Record<CatalogCategory, string>;
  signalDirection: SignalDirection;
  cityChoices: Record<string,CityCatalogChoice>;
  catalogQueries: Record<CatalogCategory,string>;
  // P9-11: the category tree's node below each category (source group/subgroup, '*' all).
  // Page state, never saved or shared.
  catalogFilters: Record<CatalogCategory,CatalogFilter>;
  // P9-10: local catalog choices beyond the contribution itself.
  platformDirection: SignalDirection;
  // MultiSelectorController cbRandDesign: pick a numbered design at random after each placement.
  cityRandomDesign: boolean;
  // TrainTradingDialog: the browsed train, its formation length, search and filters.
  trainCatalog: TrainCatalogState;
}
export interface TrainCatalogState { stock: string; lengths: Record<string, number>; query: string; company: string; type: string }
const stations = (read?:ReadState) => read?.mixed?.stationGraph?.buildings ?? read?.stations ?? [];
// What the name field edits: a station, or a platform (they share one set of IDs).
const platformById = (read: ReadState | undefined, id: string | undefined) => read?.mixed?.stationGraph?.platforms.find(item => item.id === id);
const namedObject = (read: ReadState | undefined, id: string | undefined): { id: string; name: string; revision: string } | undefined =>
  id ? stations(read).find(item => item.id === id) ?? platformById(read, id) : stations(read)[0];
const renameCommand = (read: ReadState, target: { id: string; revision: string }, name: string): CommandPayload => {
  const platform = platformById(read, target.id);
  return platform ? platformPropertiesCommand(read, platform, { name }) : { kind: 'renameStation', stationId: target.id, expectedRevision: target.revision, name };
};
export function createShellModel(connect: () => SessionClient, locale: Locale, reconnectDelay = 200) {
  let state: ShellState = { locale, leaving: false, signedOut: false, anonymousAccess: false, draftDirty: false, draft: '', composing: false, pending: false, connection: 'loading', feedback: 'idle', behavior: 'normal', selectedBuilding: catalog[0].id, catalogSelections: { ...initialCatalogSelection }, signalDirection: 0, cityChoices:{},catalogQueries:emptyCatalogQueries(),catalogFilters:emptyCatalogFilters(), platformDirection: 2, cityRandomDesign: false, trainCatalog: { stock: stocks[0].id, lengths: {}, query: '', company: '', type: '' } };
  let client: SessionClient | undefined;
  let unsubscribe: (() => void) | undefined;
  let unsubscribeStatus: (() => void) | undefined;
  let unsubscribePresence: (() => void) | undefined;
  let unsubscribeCheckpoint: (() => void) | undefined;
  let unsubscribeLoading: (() => void) | undefined;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let generation = 0;
  let disposed = false;
  let dirty = false;
  let leaveRequested = false;
  let authorizedBefore = false;
  let stationId: string | undefined;
  // The object's name when the edit began.
  let draftBase: string | undefined;
  // The name on its way to the server.
  let savingName: { id: string | undefined; done: Promise<void> } | undefined;
  let savingPlatform: Promise<boolean> | undefined;
  const showName = () => { const target = namedObject(state.read, stationId); draftBase = target?.name; update({ draft: target?.name ?? '' }); };
  const listeners = new Set<(state: ShellState) => void>();
  const update = (patch: Partial<ShellState>) => {
    state = { ...state, ...patch, draftDirty: dirty, draftStationId: stationId };
    for (const listener of listeners) listener(state);
  };
  const release = () => {
    generation++;
    clearTimeout(timer);
    unsubscribe?.(); unsubscribe = undefined;
    unsubscribeStatus?.(); unsubscribeStatus = undefined;
    unsubscribePresence?.(); unsubscribePresence = undefined;
    unsubscribeCheckpoint?.(); unsubscribeCheckpoint = undefined;
    unsubscribeLoading?.(); unsubscribeLoading = undefined;
    client?.dispose(); client = undefined;
  };
  const startReconnect = (delay: number) => {
    if (disposed || state.leaving || leaveRequested) return;
    const ambiguous = (state.pending && client?.mode === 'remote') || state.feedback === 'unresolved';
    release();
    update({ connection: 'loading', retryAt: undefined, connectionStage: 'bootstrap', pending: false, participants: undefined, feedback: ambiguous ? 'unresolved' : 'idle' });
    timer = setTimeout(() => {
      try {
        client = connect();
        const current = generation;
        const activeClient = client;
        unsubscribe = client.subscribe(read => {
          if (disposed || current !== generation || leaveRequested) return;
          if (state.signedOut) { update({ connection: 'accessRequired', anonymousAccess: activeClient.anonymousAccess ?? false }); return; }
          if (state.read && state.read.worldEpoch !== read.worldEpoch) {
            const interrupted = dirty; dirty = false; stationId = undefined; draftBase = undefined;
            update({ draftInterrupted: state.draftInterrupted || interrupted });
          }
          authorizedBefore = true;
          const settled = !dirty && (!savingName || savingName.id !== stationId), name = namedObject(read, stationId)?.name;
          if (settled) draftBase = name;
          update({ read, participantId: client?.participantId, role: client?.role, connection: 'ready', ...(settled ? { draft: name ?? '' } : {}) });
        });
        unsubscribePresence = client.subscribePresence?.(participants => {
          if (!disposed && current === generation && !leaveRequested && !state.signedOut) update({ participants });
        });
        unsubscribeCheckpoint = client.subscribeCheckpoint?.(checkpointError => {
          if (!disposed && current === generation && !leaveRequested && checkpointError !== state.checkpointError) update({ checkpointError });
        });
        unsubscribeLoading = client.subscribeLoading?.(worldLoading => {
          if (!disposed && current === generation && !leaveRequested && !state.signedOut) update({ worldLoading });
        });
        unsubscribeStatus = client.subscribeStatus?.(connection => {
          if (disposed || current !== generation || leaveRequested) return;
          if (state.signedOut && connection === 'ready') return;
          if (connection !== 'ready' && !(connection === 'loading' && activeClient.connectionStage === 'synchronizing')) {
            const interrupted = dirty; dirty = false; draftBase = undefined; stationId = undefined;
            update({ draft: '', composing: false, draftInterrupted: state.draftInterrupted || interrupted });
          }
          update({ connection, retryAt: activeClient.retryAt, refusal: activeClient.refusal, connectionStage: activeClient.connectionStage, authRequiredAgain: activeClient.authRequiredAgain || (connection === 'accessRequired' && authorizedBefore && !state.signedOut), anonymousAccess: client?.anonymousAccess ?? false,
            ...(connection !== 'ready' && !(connection === 'loading' && activeClient.connectionStage === 'synchronizing') ? { pending: false } : {}),
            ...(connection === 'accessRequired' ? { read: undefined, role: undefined, participantId: undefined, participants: undefined, worldLoading: undefined, draft: '', composing: false } : {}),
            ...(client?.unresolved ? { feedback: 'unresolved' } : connection === 'disconnected' ? { feedback: 'unavailable' }
              : connection === 'ready' && state.feedback === 'unavailable' ? { feedback: 'idle' } : {}),
          });
        });
      } catch { release(); update({ connection: 'disconnected', feedback: 'unavailable' }); }
    }, delay);
  };
  const reconnect = () => startReconnect(reconnectDelay);
  const send = async (payload: CommandPayload) => {
    if (disposed || !client || !state.read || state.pending || state.connection !== 'ready') return false;
    const current = generation;
    update({ pending: true, feedback: 'waiting', feedbackArguments: undefined, acceptedCommand: undefined });
    try {
      const result = await client.send({ type: 'command', requestId: crypto.randomUUID(), expectedWorldEpoch: state.read!.worldEpoch, payload });
      if (disposed || current !== generation) return;
      if (result.type === 'accepted') {
        update({ pending: false, feedback: 'accepted', acceptedCommand: payload });
        return true;
      } else {
        update({ pending: false, feedback: result.code, feedbackArguments: result.arguments });
        return false;
      }
    } catch {
      if (!disposed && current === generation) update({ pending: false, feedback: client?.unresolved ? 'unresolved' : 'unavailable' });
      return false;
    }
  };
  // Inspector fields save by themselves. `pending` stays clear: it would disable the field, or the button
  // whose press took the focus, and swallow that click. Trains and the clock revise stations all the time,
  // so a stale revision alone is sent again from the newer state; `build` decides what is a real conflict
  // ('staleRevision') and what is already in place (nothing).
  const directEdit = () => {
    const active = client, current = generation, epoch = state.read?.worldEpoch;
    if (!active || !epoch) return;
    const live = () => !disposed && current === generation && state.read?.worldEpoch === epoch;
    const newer = (read: ReadState) => new Promise<boolean>(resolve => {
      const finish = () => { clearTimeout(expiry); listeners.delete(check); resolve(state.read !== read); };
      const check = () => { if (!live() || state.read !== read) finish(); };
      const expiry = setTimeout(finish, 1000);
      listeners.add(check); check();
    });
    const attempt = async (build: (read: ReadState) => CommandPayload | 'staleRevision' | undefined): Promise<ShellState['feedback'] | undefined> => {
      for (let tries = 1; live(); tries++) {
        const read = state.read!, payload = build(read);
        if (!payload || payload === 'staleRevision') return payload;
        const result = await active.send({ type: 'command', requestId: crypto.randomUUID(), expectedWorldEpoch: epoch, payload });
        if (result.type === 'accepted') { await newer(read); return; }
        if (result.code !== 'staleRevision' || tries === 5 || !await newer(read)) return result.code;
      }
    };
    return { live, async apply(build: Parameters<typeof attempt>[0]) {
      let failure: ShellState['feedback'] | undefined;
      try { failure = await attempt(build); } catch { failure = active.unresolved ? 'unresolved' : 'unavailable'; }
      // Passing through 'waiting' announces the same refusal again.
      if (failure && live()) { update({ feedback: 'waiting', feedbackArguments: undefined }); update({ feedback: failure }); }
      return !failure && live();
    } };
  };
  startReconnect(0);
  return {
    get state() { return state; },
    async previewFleetTrade(query:import('../generated/contracts.ts').FleetTradeQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewFleetTrade)throw new Error('Unavailable');
      const result=await active.previewFleetTrade(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale fleet quote');
      return result;
    },
    async previewFleetDeployment(query:import('../generated/contracts.ts').FleetDeploymentQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewFleetDeployment)throw new Error('Unavailable');
      const result=await active.previewFleetDeployment(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale fleet quote');
      return result;
    },
    async previewRemoval(query:import('../generated/contracts.ts').RemovalQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewRemoval)throw new Error('Unavailable');
      const result=await active.previewRemoval(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale removal preview');
      return result;
    },
    async previewSlope(query:import('../generated/contracts.ts').SlopeQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewSlope)throw new Error('Unavailable');
      const result=await active.previewSlope(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale slope preview');
      return result;
    },
    async previewLand(query:import('../generated/contracts.ts').LandQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewLand)throw new Error('Unavailable');
      const result=await active.previewLand(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale city preview');
      return result;
    },
    async previewFixedCity(query:import('../generated/contracts.ts').FixedCityQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewFixedCity)throw new Error('Unavailable');
      const result=await active.previewFixedCity(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale city preview');
      return result;
    },
    async previewStationBuilding(query:import('../generated/contracts.ts').StationBuildingQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewStationBuilding)throw new Error('Unavailable');
      const result=await active.previewStationBuilding(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale station preview');
      return result;
    },
    async previewPassage(query:import('../generated/contracts.ts').PassageQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewPassage)throw new Error('Unavailable');
      const result=await active.previewPassage(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale station preview');
      return result;
    },
    async previewThinPlatform(query:import('../generated/contracts.ts').ThinPlatformQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewThinPlatform)throw new Error('Unavailable');
      const result=await active.previewThinPlatform(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale station preview');
      return result;
    },
    async cityInformation(query:import('../generated/contracts.ts').CityQuery,signal:AbortSignal) {
      const active=client,current=generation;
      if(disposed||state.connection!=='ready'||!active?.previewCity)throw new Error('City information unavailable');
      const result=await active.previewCity(query,signal);
      if(disposed||signal.aborted||generation!==current||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch||state.read?.tick!==query.expectedMinute||state.read?.revision!==query.expectedRevision)throw new Error('Stale city information');
      return result;
    },
    async landValueMap(query:import('../generated/contracts.ts').LandValueMapQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.landValueMap)throw new Error('Unavailable');
      const result=await active.landValueMap(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch||
        state.read.map.width!==result.horizontalSize||state.read.map.height!==result.verticalSize)throw new Error('Stale land value map');
      return result;
    },
    async signalStatus(query:import('../generated/contracts.ts').SignalStatusQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.signalStatus)throw new Error('Unavailable');
      const result=await active.signalStatus(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale signal status');
      return result;
    },
    async stationInformation(query:import('../generated/contracts.ts').StationInformationQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.stationInformation)throw new Error('Unavailable');
      const result=await active.stationInformation(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch||!query.latest&&(state.read?.revision!==query.expectedRevision||state.read?.tick!==query.expectedMinute))throw new Error('Stale station information');
      return result;
    },
    async accountReport(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.accountReport)throw new Error('Unavailable');
      const result=await active.accountReport(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale account report');
      return result;
    },
    async accountHistory(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.accountHistory)throw new Error('Unavailable');
      const result=await active.accountHistory(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale account history');
      return result;
    },
    async subsidiaryMarket(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.subsidiaryMarket)throw new Error('Unavailable');
      const result=await active.subsidiaryMarket(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale subsidiary market');
      return result;
    },
    async balanceSheet(query:import('../generated/contracts.ts').AccountReportQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.balanceSheet)throw new Error('Unavailable');
      const result=await active.balanceSheet(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale balance sheet');
      return result;
    },
    async previewEconomy(query:import('../generated/contracts.ts').EconomyQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewEconomy)throw new Error('Unavailable');
      const result=await active.previewEconomy(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale economy preview');
      return result;
    },
    async platformProperties(query:import('../generated/contracts.ts').PlatformPropertiesQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.platformProperties)throw new Error('Unavailable');
      const result=await active.platformProperties(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale platform properties');
      return result;
    },
    async previewWidePlatform(query:import('../generated/contracts.ts').WidePlatformQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewWidePlatform)throw new Error('Unavailable');
      const result=await active.previewWidePlatform(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale station preview');
      return result;
    },
    async previewRailway(query:import('../generated/contracts.ts').RailwayQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewRailway)throw new Error('Unavailable');
      const result=await active.previewRailway(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale railway preview');
      return result;
    },
    async previewCorner(query:CornerTerrainQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewCorner)throw new Error('Unavailable');
      const result=await active.previewCorner(query,signal);
      if(disposed||signal.aborted||current!==generation||client!==active||state.connection!=='ready'||!currentQuote(state.read,query))throw new Error('Stale corner preview');
      return result;
    },
    async previewSpatial(query:SpatialQuery,signal:AbortSignal) {
      const current=generation,active=client;
      if(disposed||state.connection!=='ready'||!active?.previewSpatial)throw new Error('Unavailable');
      const result=await active.previewSpatial(query,signal);
      if(disposed||current!==generation||client!==active||state.read?.worldEpoch!==query.expectedWorldEpoch)throw new Error('Stale spatial preview');
      return result;
    },
    subscribe(listener: (state: ShellState) => void) { listeners.add(listener); listener(state); return () => { listeners.delete(listener); }; },
    setLocale(locale: Locale) { update({ locale }); },
    setDraft(draft: string) { dirty = true; update({ draft, draftInterrupted: false }); },
    setComposing(composing: boolean) { update({ composing }); },
    setBehavior(behavior: FixtureBehavior) { update({ behavior }); },
    selectBuilding(selectedBuilding: string) { update({ selectedBuilding }); },
    setCatalogQuery(category:CatalogCategory,query:string) { update({catalogQueries:{...state.catalogQueries,[category]:query}}); },
    // A subgroup is only chosen inside its group.
    setCatalogFilter(category:CatalogCategory,group:string,subgroup='*') {
      if(!catalogCategories.some(c=>c.id===category)||typeof group!=='string'||typeof subgroup!=='string'||group==='*'&&subgroup!=='*')return;
      update({catalogFilters:{...state.catalogFilters,[category]:{group,subgroup}}});
    },
    setCityChoice(id:string,patch:Partial<CityCatalogChoice>) {
      if(state.pending||!isCatalogItem('city',id))return;
      update({cityChoices:{...state.cityChoices,[id]:{...cityCatalogChoice(id,state.cityChoices),...patch}}});
    },
    selectCatalogItem(category: CatalogCategory, id: string, direction?: SignalDirection) {
      if (state.pending || !isCatalogItem(category, id)) return;
      const choice = category === 'city' ? cityCatalogChoice(id, state.cityChoices) : undefined;
      if (direction !== undefined && !((category === 'signal' || category === 'platform') && signalDirections.some(d => d.value === direction) ||
        choice && [fixedCityDefinition(id)].some(d => d?.kind === 'half' && d.halfVariants.some(v => v.direction === direction && v.side === (choice.side === 'fore' ? 1 : 0) && v.color === choice.color)))) return;
      update({ catalogSelections: { ...state.catalogSelections, [category]: id },
        ...(direction !== undefined && category === 'signal' ? { signalDirection: direction } : {}),
        ...(direction !== undefined && category === 'platform' ? { platformDirection: direction } : {}),
        ...(direction !== undefined && choice ? { cityChoices: { ...state.cityChoices, [id]: { ...choice, direction } } } : {}) });
    },
    // RoadContribution.previewPattern: a preview-only choice of sample layout.
    setCityRandomDesign(cityRandomDesign: boolean) { update({ cityRandomDesign }); },
    // MultiSelectorController.randomize / previewBox_Click: a random design of the same card.
    randomizeCityDesign(designs: readonly string[], random = Math.random) {
      const valid = designs.filter(id => isCatalogItem('city', id));
      if (state.pending || !state.cityRandomDesign || valid.length < 2) return;
      update({ catalogSelections: { ...state.catalogSelections, city: valid[Math.floor(random() * valid.length) % valid.length] } });
    },
    selectTrain(stock: string) {
      if (state.pending || !stocks.some(s => s.id === stock)) return;
      update({ trainCatalog: { ...state.trainCatalog, stock } });
    },
    setTrainLength(stock: string, length: number) {
      const s = stocks.find(s => s.id === stock);
      if (state.pending || !s?.lengths.includes(length)) return;
      update({ trainCatalog: { ...state.trainCatalog, lengths: { ...state.trainCatalog.lengths, [stock]: length } } });
    },
    setTrainSearch(patch: Partial<Pick<TrainCatalogState, 'query' | 'company' | 'type'>>) {
      update({ trainCatalog: { ...state.trainCatalog, ...patch, ...(patch.company !== undefined && patch.type === undefined ? { type: '' } : {}) } });
    },
    /** Shows a station's or a platform's name in the name field. */
    selectStation(id: string) { stationId = id; dirty = false; showName(); update({ composing: false, draftInterrupted: false }); },
    resetDraft() { dirty = false; showName(); },
    // The name field saves when it loses focus. An empty name, or one a peer has changed meanwhile,
    // goes back to the current name. Without an edit, waits for the name being saved.
    async saveName() {
      if (!dirty) return savingName?.done;
      const edit = directEdit(), id = stationId, base = draftBase, name = state.draft.trim(), earlier = savingName?.done;
      dirty = false;
      if (!edit || !name || name === base || !namedObject(state.read, id)) { showName(); update({ composing: false }); return earlier; }
      // An edit that begins before the confirmation starts from this name.
      draftBase = name;
      update({ draft: name, composing: false });
      const saving = savingName = { id, done: Promise.resolve() };
      saving.done = (async () => {
        await earlier;
        const accepted = await edit.apply(read => {
          const target = namedObject(read, id);
          if (target?.name === name) return;
          return target && target.name === base ? renameCommand(read, target, name) : 'staleRevision';
        });
        const latest = savingName === saving;
        if (latest) savingName = undefined;
        if (!edit.live() || !latest || stationId !== id) return;
        if (!dirty) showName();
        else if (!accepted && draftBase === name) draftBase = namedObject(state.read, id)?.name;
      })();
      await saving.done;
    },
    /** Saves a platform's connection or bell as soon as it is picked; picks apply in order, and the last one stays. */
    savePlatform(id: string, change: { hostId?: string | null; bell?: PlatformBell }): Promise<boolean> {
      const edit = directEdit(), earlier = savingPlatform, name = savingName?.done;
      return savingPlatform = (async () => {
        await earlier; await name;
        return !!edit && edit.apply(read => {
          const platform = platformById(read, id);
          if (!platform) return 'staleRevision';
          const same = (change.hostId === undefined || change.hostId === platform.hostId) && (!change.bell || ownBellId(change.bell) === ownBellId(platform));
          return same ? undefined : platformPropertiesCommand(read, platform, change);
        });
      })();
    },
    async leave(revoke: () => Promise<void>) {
      if (disposed || state.leaving) return;
      leaveRequested = true;
      release();
      const current = generation;
      const unresolved = state.feedback === 'unresolved' || state.pending;
      dirty = false; stationId = undefined; draftBase = undefined;
      update({ leaving: true, read: undefined, participantId: undefined, role: undefined, participants: undefined, worldLoading: undefined, anonymousAccess: false,
        draft: '', composing: false, pending: false, connection: 'loading', retryAt: undefined, refusal: undefined, feedback: unresolved ? 'unresolved' : 'idle' });
      try {
        await revoke();
        if (disposed || current !== generation) return;
        leaveRequested = false;
        update({ leaving: false, signedOut: true });
        startReconnect(0);
      } catch {
        if (!disposed && current === generation) update({ leaving: false, connection: 'disconnected', feedback: 'leaveFailed' });
      }
    },
    connectAuthorized() { if (leaveRequested || state.leaving) return; update({ signedOut: false }); startReconnect(0); },
    send, reconnect,
    dispose() { disposed = true; release(); listeners.clear(); },
  };
}
export type ShellModel = ReturnType<typeof createShellModel>;
