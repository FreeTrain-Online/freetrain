<script lang="ts">
  import { roadCar, roadCarTitle, roadCarColorLabel } from './lib/road-cars.ts';
  import { roadAccessory, roadAccessoryTitle } from './lib/road-accessories.ts';
  import LandValue from './LandValue.svelte';
  import LandValueInspection from './LandValueInspection.svelte';
  import {fenceLabel,fenceSides} from './lib/fence-edit.ts';
  import RoadStyleDetails from './RoadStyleDetails.svelte';
  import {roadDirections,roadMask} from './lib/road-art.ts';
  import {isCrossing} from './lib/crossing-art.ts';
  import CityPopulation from './CityPopulation.svelte';
  import DevelopmentSettings,{type DevelopmentDraft} from './DevelopmentSettings.svelte';
  import AccountSummary from './AccountSummary.svelte';
  import PropertyTrade from './PropertyTrade.svelte';
  import SubsidiaryMarket from './SubsidiaryMarket.svelte';
  import BalanceSheet from './BalanceSheet.svelte';
  import BankCounter from './BankCounter.svelte';
  import Bankbook from './Bankbook.svelte';
  import {createLoanWarningTracker,formatBankDate} from './lib/bank-counter.ts';
  import StockPanels from './StockPanels.svelte';
  import {createNewsTracker,newsLines,type StockNews} from './lib/stock-market.ts';
  import {companyStatus} from './lib/subsidiary-market.ts';
  import BankruptcySettings from './BankruptcySettings.svelte';
  import {createRescueTracker,isGameOver,rescueNoticeText} from './lib/bankruptcy.ts';
  import type {AccountRescue} from './generated/contracts.ts';
  import CityOwnerInformation from './CityOwnerInformation.svelte';
  import StadiumProperties from './StadiumProperties.svelte';
  import {isStadium} from './lib/stadium-edit.ts';
  import {cityBuildingName,fixedCityInspection,completedFixedCityOwner,type FixedCityInspection} from './lib/fixed-city-edit.ts';
  import { clockChecked, clockCommands, clockItemEnabled, clockMenu, clockRateLabel, clockRateText, type ClockItem } from './lib/clock.ts';
  import { formatStatusClock } from './lib/game-time.ts';
  import type { HaltReason } from './generated/contracts.ts';
  import TrainColorControls from './TrainColorControls.svelte';
  import TrainInformation from './TrainInformation.svelte';
  import StationInformation from './StationInformation.svelte';
  import SignalInformation from './SignalInformation.svelte';
  import {signalRule} from './lib/train-signals.ts';
  import StationList from './StationList.svelte';
  import { stationCatalog } from './lib/station-building-edit.ts';
  import FleetDeploymentControls from './FleetDeploymentControls.svelte';
  import { isReferenceWorld, isTerrainWorld, isMixedWorld } from './lib/world-identity.ts';
  import { toolbar } from './lib/toolbar.ts';
  import { onMount, tick, untrack } from 'svelte';
  import { appName, messages, persistLocale, initialLocale } from './lib/localization.ts';
  import { createShellModel, catalog } from './lib/shell-model.ts';
  import { createRemoteSessionClient, leaveGame, protocolVersion } from './lib/remote-session-client.ts';
  import { installTestObservation } from './lib/test-observation.ts';
  import { createBrowserAudio } from './lib/browser-audio.ts';
  import DecisionModal from './DecisionModal.svelte';
  import { activatePrimary } from './lib/primary-action.ts';
  import type { PluginPack } from './lib/optional-content.ts';
  import AboutDialog from './AboutDialog.svelte';
  import ManualDialog from './ManualDialog.svelte';
  import { manualUrl } from './lib/manual-site.ts';
  import InstalledContent from './InstalledContent.svelte';
  import { installedPacks } from './lib/content-diagnostics.ts';
  import SchemeSelect from './SchemeSelect.svelte';
  import LanguageSelect from './LanguageSelect.svelte';
  import MusicControls from './MusicControls.svelte';
  import SoundEffectControls from './SoundEffectControls.svelte';
  import DefaultBellSettings from './DefaultBellSettings.svelte';
  import WorldInfoDialog from './WorldInfoDialog.svelte';
  import GameOverDialog from './GameOverDialog.svelte';
  import PlatformProperties from './PlatformProperties.svelte';
  import { resolvedPlatformStation } from './lib/platform-properties.ts';
  import { applyScheme, initialScheme } from './lib/ui-preferences.ts';
  import { preferenceWriteFailed, recordPreferenceWrite } from './lib/preference-storage.svelte.ts';
  import EmptyWorldControls from './EmptyWorldControls.svelte';
  import DevScenarioControls from './DevScenarioControls.svelte';
  import SaveControls from './SaveControls.svelte';
  import { pendingImport } from './lib/legacy-import.ts';
  import FleetControllerManager from './FleetControllerManager.svelte';
  import {junctionArrows,junctionVoxels} from './lib/diagram-map.ts';
  import FleetControllerAssignment from './FleetControllerAssignment.svelte';
  import FleetControls from './FleetControls.svelte';
  import MapView from './MapView.svelte';
  import SmoothTrainSettings from './SmoothTrainSettings.svelte';
  import { loadSmoothTrains, saveSmoothTrains } from './lib/smooth-trains.ts';
  import { parseWeatherPreview, resolveWeatherKind } from './lib/weather-overlay.ts';
  import NewsTicker from './NewsTicker.svelte';
  import ErrorDetails from './ErrorDetails.svelte';
  import MessageSettings from './MessageSettings.svelte';
  import { createEffectTriggers, createWebAudioOutput, effectGain, loadSoundPreferences, saveSoundPreferences } from './lib/sound-effects.ts';
  import { baseCatalog, bundledCatalog } from './lib/bundled-catalog.ts';
  import { bundledMusic, connectionTrack, createMusicPlayer, loadMusicPreferences, resolveMusicPreferences, saveMusicPreferences, type MusicEntry, type MusicMode, type MusicState } from './lib/bgm.ts';
  import { dismissMessage, emptyMessages, errorDetails, errorReport, isRejection, loadMessagePreferences, clearAnnouncement, postMessage, repeatsLatest, saveMessagePreferences, tickerLine, visibleBoxes, type Message, type MessageInput, type MessageState } from './lib/messages.ts';
  import { buildIdentity, saveFormatVersion } from './lib/app-identity.ts';
  import type { Locale, Messages } from './lib/localization.ts';
  import PanelFrame from './PanelFrame.svelte';
  import BuildingCatalog from './BuildingCatalog.svelte';
  import { compactPlacement, placesObjects } from './lib/compact-placement.svelte.ts';
  import { speedLimitAt } from './lib/speed-limit-display.ts';
  import { terrainDescription } from './lib/ground-cover.ts';
  import ObjectProvenance from './ObjectProvenance.svelte';
  import {signalTitle,speedTypes,catalogBrowsableCategories,catalogTool,toolCategory,specialRailId} from './lib/building-catalog.ts';
  import type { CatalogCategory, SignalDirection } from './lib/building-catalog.ts';
  import SessionGate from './SessionGate.svelte';
  import WorldLoading from './WorldLoading.svelte';
  import type { Selection } from './lib/map-renderer.ts';
  import { panels, menuBar, menuGroups, menuShortcut, type FleetTab, type SharesTab, type MenuBarId, type MenuItem, type Panel, type Tool, type ToolEntry } from './lib/game-ui.ts';
  import { dayNightChoices, dayNightLabelKeys, loadAppearanceChoice } from './lib/appearance.ts';
  import ToolIcon from './ToolIcon.svelte';
  import { loginName, participantLabel } from './lib/participants.ts';
  const icon = '/ui/about-freetrain-ol.png';
  const audio = createBrowserAudio(undefined, undefined, event => !!map?.departureVisible(event.location));
  // P9-09 (P9-D010, OWNER-SOUND-SWITCH-2026-12-08): one local sound-effect switch, default on, for the three
  // ExAV effects and the departure bells. Output starts at the first click or key press with the switch on
  // (P9-09-A02); construction and trains are heard where visible on this map, purchase/placement for own commands.
  const effectOutput = createWebAudioOutput();
  const effects = createEffectTriggers(effectOutput, position => !!map?.departureVisible(position));
  const soundAvailable = effectOutput.available;
  // Owner direction 15 December 2026: the switch and a local effects volume sit in the Music & sound effects panel.
  const storedSound = loadSoundPreferences();
  let soundPreferences = $state(storedSound);
  let soundStarted = $state(false), saveBusy = $state(false);
  effectOutput.setVolume(storedSound.volume); audio.setVolume(effectGain(storedSound.volume));
  $effect(() => { recordPreferenceWrite('sound', 'sound', saveSoundPreferences($state.snapshot(soundPreferences))); });
  function setSoundVolume(volume: number) {
    soundPreferences = { ...soundPreferences, volume }; effectOutput.setVolume(volume); audio.setVolume(effectGain(volume));
  }
  // BGM (owner decision 15 December 2026): a local choice of None, Ambient or one bundled track, and a volume,
  // independent of the sound-effect switch. Remembered music starts at the first click or key press and plays
  // only while the game view is live and the tab visible (lib/bgm.ts).
  let inspectedCatalog = $state<Awaited<ReturnType<typeof bundledCatalog>>>();
  $effect(() => { let active = true; void bundledCatalog().then(c => { if (active) inspectedCatalog = c; }).catch(() => {}); return () => { active = false; }; });
  let musicState = $state<MusicState>('off');
  let baseMusic = $state.raw<MusicEntry[]>([]), packMusic = $state.raw<MusicEntry[]>([]);
  let musicCatalogFailed = $state(false);
  let baseMusicLoaded = false, packMusicLoaded = false, disposed = false;
  const musicEntries = $derived([...baseMusic, ...packMusic]);
  const availableMusic = () => musicEntries.map(item => item.track);
  const music = createMusicPlayer({ tracks: availableMusic, onstate: value => { musicState = value; } });
  const storedMusic = loadMusicPreferences();
  let musicPreferences = $state(storedMusic);
  const connectionMusicOn = $derived(musicPreferences.mode !== 'none');
  music.setVolume(storedMusic.volume);
  function syncMusic() {
    const tracks = availableMusic();
    const preferences = resolveMusicPreferences(musicPreferences, baseMusicLoaded && packMusicLoaded ? tracks : null);
    if (preferences.track !== musicPreferences.track) musicPreferences = preferences;
    if (connecting) music.choose(connectionMusicOn ? 'track' : 'none', connectionTrack);
    else music.choose(preferences.mode, preferences.track);
  }
  async function loadBaseMusic() {
    musicCatalogFailed = false;
    try {
      const entries = bundledMusic(await baseCatalog());
      if (disposed) return;
      baseMusic = entries;
      baseMusicLoaded = true;
      syncMusic();
    } catch { if (!disposed) musicCatalogFailed = true; }
  }
  $effect(() => { recordPreferenceWrite('music', 'sound', saveMusicPreferences($state.snapshot(musicPreferences))); });
  function chooseMusic(mode: MusicMode, track: string) { musicPreferences = resolveMusicPreferences({ ...musicPreferences, mode, track }); music.choose(mode, track); music.unlock(); }
  function setMusicVolume(volume: number) { musicPreferences = { ...musicPreferences, volume }; music.setVolume(volume); }
  // Only from a trusted click or key press: browsers refuse audio started anywhere else.
  function startSound() {
    if (!soundAvailable || !soundPreferences.effects) return;
    soundStarted = true;
    effectOutput.enable();
    void audio.enable().then(ok => { if (!ok && soundPreferences.effects) soundStarted = false; });
  }
  // 効果音 あり/なし: the Music & sound effects panel switch, saved at once like GlobalOptions.save().
  function setSoundEffects(on: boolean) {
    if (!soundAvailable) return;
    soundPreferences = { ...soundPreferences, effects: on };
    if (on) startSound();
    else { soundStarted = false; audio.disable(); effectOutput.disable(); effects.reset(); }
  }
  // The connection screen's Music switch: None, or the latest other choice (Ambient without one).
  function setConnectionMusic(on: boolean) {
    musicPreferences = resolveMusicPreferences({ ...musicPreferences, mode: on ? musicPreferences.resume : 'none' });
    syncMusic();
    if (on) music.unlock();
  }
  let enabledContentHash = $state('');
  let enabledPacks = $state<PluginPack[]>([]);
  const model = createShellModel(() => createRemoteSessionClient((event, epoch) => { void audio.event(event, epoch).then(() => { if (soundStarted && !audio.enabled) soundStarted = false; }); }, content => {
    enabledPacks = content.packs;
    enabledContentHash = content.setHash;
    packMusic = content.music;
    packMusicLoaded = true;
    syncMusic();
  }), initialLocale());
  const dispose = () => { disposed = true; model.dispose(); audio.dispose(); effects.reset(); effectOutput.dispose(); music.dispose(); };
  // The model publishes replacement states containing validated immutable reads.
  // Preserve their identity for validation and incremental rendering caches.
  let view = $state.raw(model.state);
  let mapSelection = $state<Selection>();
  let map: MapView;
  let mapExportBusy = $state(false);
  let developmentDraft=$state<DevelopmentDraft>();
  let accountSummary=$state<ReturnType<typeof AccountSummary>>();
  let inspectorTrade=$state<ReturnType<typeof PropertyTrade>>();
  let subsidiaryMarket=$state<ReturnType<typeof SubsidiaryMarket>>();
  let bankCounter=$state<ReturnType<typeof BankCounter>>();
  // P8-12: one non-blocking notice per loan whose 30-day warning ran (ECON-D016), on every peer.
  const loanWarnings=createLoanWarningTracker();
  let loanNotices=$state<{id:string;due:string}[]>([]);
  // P8-16 (ECON-D039, owner-approved): market news that names a held company or the
  // whole economy is one non-blocking notice on every peer. OWNER-MARKET-NEWS-TICKER-2026-12-09:
  // every market news entry enters the news ticker.
  let stockPanels=$state<ReturnType<typeof StockPanels>>();
  const marketNews=createNewsTracker();
  let newsNotices=$state<{id:string;entry:StockNews}[]>([]);
  // P8-08: one non-blocking notice per rescue receipt (ECON-D006). Owner direction 8 December:
  // ExAV's 破産時にメッセージを表示 switch is gone; every rescue is always announced and always
  // enters the news ticker.
  let bankruptcyNotices=$state<{id:string;rescue:AccountRescue}[]>([]);
  const rescueTracker=createRescueTracker();
  // Hard bankruptcy: the Game Over dialog covers the game, except while the Owner replaces the
  // world from Saves (Load game) or New world. Closing that panel brings it back.
  let replacingWorld=$state(false);
  // P9-08 (P9-D005, P9-D017): one local message system. Every message is the news ticker's latest line
  // and enters its history (OWNER-NEWS-TICKER-2026-12-08). Errors
  // also become persistent messages when the preference asks; unexpected client errors always do, with
  // details (ErrorMessageBox). There is no timed status line (OWNER-MESSAGE-TICKER-2026-12-08).
  type MessageText = (text: Messages, locale: Locale) => string;
  let messagePreferences = $state(loadMessagePreferences());
  let messageState = $state.raw<MessageState<MessageText>>(emptyMessages());
  let errorReportOpen = $state<{ message?: string; details?: string }>();
  let errorReportOrigin: HTMLElement | undefined;
  $effect(() => { recordPreferenceWrite('messages', 'settings', saveMessagePreferences($state.snapshot(messagePreferences))); });
  let smoothTrains = $state(loadSmoothTrains());
  $effect(() => { recordPreferenceWrite('smooth-trains', 'settings', saveSmoothTrains(smoothTrains)); });
  const weatherPreview = parseWeatherPreview();
  const weatherKind = $derived(resolveWeatherKind(view.read?.mixed?.weather, weatherPreview));
  const weatherLabelKey = $derived(weatherKind === 'rain' ? 'weatherRain' : weatherKind === 'snow' ? 'weatherSnow' : 'weatherClear');
  function post(input: MessageInput<MessageText>) { messageState = postMessage(messageState, input, messagePreferences, Date.now()); }
  function gameMinute() { const current = model.state.read; return current && (isReferenceWorld(current) || isTerrainWorld(current) || isMixedWorld(current)) ? current.tick : undefined; }
  function messageLine(m: Message<MessageText>) { return tickerLine(m.text(text, view.locale), m.gameMinute ? formatStatusClock(m.gameMinute, view.locale) : undefined); }
  function reportClientError(error: unknown) {
    const message = error instanceof Error ? error.message : typeof error === 'string' ? error : String(error);
    const details = errorDetails(error);
    const render: MessageText = t => t.unexpectedError.replace('{message}', message);
    if (repeatsLatest(messageState, { source: 'client', key: render(messages.en, 'en') }, m => m.text(messages.en, 'en'), Date.now())) return;
    post({ kind: 'error', source: 'client', text: render, details, gameMinute: gameMinute() });
  }
  function openErrorReport(source: HTMLElement | undefined, error: { message?: string; details?: string }) { errorReportOrigin = source; errorReportOpen = error; }
  let colorDraft=$state<{configuration:import('./generated/contracts.ts').FleetColorTest;expectedRevision:string;epoch:string}>();
  let informationStationId=$state<string>();
  // P9-12: the ground last reported to the Land value inspection panel (local, cleared with the world).
  let landProbe=$state<import('./generated/contracts.ts').Position>();
  let informationTrainId=$state<string>(),followingTrainId=$state<string>();
  function chooseInformationTrain(id:string){informationTrainId=id;}
  // P9-03: the open menu. Wide layouts show ExAV's seven menus as command-bar launchers;
  // narrow layouts keep one Menu launcher whose first level ('list') lists them.
  let panel = $state<Panel>(), menu = $state<MenuBarId | 'list' | 'clock' | 'dayNight'>(), tool = $state<Tool>('inspect');
  let menuLauncher = $state<HTMLButtonElement>();
  let catalogOpen = $state(false), catalogCategory = $state<CatalogCategory>('signal');
  // P9-11: the category tree's disclosure, a request to show a task's current choice,
  // and the catalog component (View → 建物類別一覧 focuses its tree).
  let catalogTreeOpen = $state(false), catalogReveal = $state(0), buildingCatalog = $state<ReturnType<typeof BuildingCatalog>>();
  let catalogLauncher: HTMLElement | undefined;
  // P9-13: Game → Plugin list (PluginListDialog) or About (AboutDialog).
  let infoDialog = $state<'plugins' | 'about' | 'manual' | 'world-info'>();
  let manualStart = $state('');
  const dialogOpen = $derived(!!infoDialog);
  let renderState = $state<'loading' | 'ready' | 'failed'>('loading');
  let launcher: HTMLElement | undefined;
  let fleetControls=$state<FleetControls>(), fleetTab=$state<FleetTab>('purchase'), placementTrainId=$state<string>(), placementOutline=$state<import('./lib/map-renderer.ts').PlacementOutline>();
  // TrainPlacementController: while the Owned trains page is open, map clicks place and reverse the selected train.
  const placing=$derived(panel==='fleet'&&fleetTab==='owned');
  // TATModalController: the diagram whose locations are being set up by clicks on the map.
  let mapDiagramId=$state<string>();
  const diagramVoxels=$derived(mapDiagramId?view.read?.mixed?.voxels:undefined),diagramJunctions=$derived(diagramVoxels&&junctionVoxels(diagramVoxels));
  const mapDiagram=$derived(mapDiagramId?view.read?.mixed?.fleet?.controllers.find(c=>c.id===mapDiagramId):undefined);
  const diagramArrows=$derived(diagramJunctions&&junctionArrows(diagramJunctions,mapDiagram));
  // P9-05 appearance, shared by the Display panel and the game time's day/night sub-panel (P9-05-A07).
  let appearanceChoice = $state(loadAppearanceChoice());
  const platformSelection=$derived(mapSelection?.kind==='railway'&&mapSelection.component==='platform'?mapSelection.platformId:undefined);
  let fleetDirty=$state(false),fleetCanApply=$state(false),fleetDraft=$state('');
  // P8-19: the stadium's name draft joins the inspector's unsaved-draft guard.
  let stadiumProperties=$state<StadiumProperties>(),stadiumDirty=$state(false),stadiumCanApply=$state(false),stadiumDraft=$state('');
  let gameLauncher = $state<HTMLButtonElement>();
  let menuLeft = $state(0);
  let menuTop = $state(0);
  let scheme = $state(initialScheme());
  let savedSlot = $state<string>();
  let legacyReport = $state<string>();
  let droppedSave = $state<File>();
  function dragSave(event: DragEvent) {
    if (event.dataTransfer?.types.includes('Files') && view.role === 'owner') event.preventDefault();
  }
  function dropSave(event: DragEvent) {
    const file = event.dataTransfer?.files[0];
    if (!file || view.role !== 'owner' || !/\.(ftgd|ftgt|json|zip)$/i.test(file.name)) return;
    event.preventDefault();
    if (view.worldLoading) return;
    droppedSave = file; replacingWorld = gameOver;
    if (panel !== 'saves') openPanel('saves');
  }
  let navigation = $state<(() => void) | undefined>();
  let previousEpoch: string | undefined;
  const text = $derived(messages[view.locale]);
  const haltMessages = {
    cityConsumerUnavailable: 'haltCityConsumerUnavailable',
    controllerUnavailable: 'haltControllerUnavailable', minuteRejected: 'haltMinuteRejected', clockLimit: 'haltClockLimit',
    moneyLimit: 'haltMoneyLimit', economyConsumerUnavailable: 'haltEconomyConsumerUnavailable',
  } as const satisfies Record<HaltReason, keyof typeof text>;
  const read = $derived(view.read);
  const gameOver = $derived(isGameOver(read));
  // A same-socket state transfer keeps the completed world on screen.
  const synchronizing = $derived(view.connection === 'loading' && view.connectionStage === 'synchronizing');
  const live = $derived((view.connection === 'ready' || synchronizing) && !!read && !view.leaving && !view.signedOut && renderState === 'ready');
  // The connection screen before a game, as opposed to an interruption of one that was entered.
  let entered = $state(false);
  $effect(() => { if (live) entered = true; else if (!read) entered = false; });
  // The Open and save panel continues an import after a reload or a reconnection.
  $effect(() => {
    if (!live || view.role !== 'owner') return;
    untrack(() => { if (panel === 'saves' || !pendingImport()) return; replacingWorld = gameOver; openPanel('saves'); });
  });
  const connecting = $derived(!live && !entered && !view.leaving);
  $effect(() => { void connecting; untrack(syncMusic); });
  $effect(() => { music.setActive(live || connecting); });
  const train = $derived(mapSelection?.kind === 'train' ? read?.trains.find(item => item.id === mapSelection?.id) : undefined);
  const fleetTrain = $derived(mapSelection?.kind === 'train' ? read?.mixed?.fleet?.trains.find(item=>item.id===mapSelection?.id) : undefined);
  const selectedCarId = $derived(mapSelection?.kind === 'train' && 'carId' in mapSelection ? mapSelection.carId : undefined);
  const fleetCar = $derived(fleetTrain?.cars.find(c=>c.id===selectedCarId));
  const stationBuilding = $derived(mapSelection?.kind === 'station' ? read?.mixed?.stationGraph?.buildings.find(b=>b.id===mapSelection?.id) : undefined);
  const stationCatalogEntries = $derived(inspectedCatalog ? stationCatalog(inspectedCatalog, view.locale) : []);
  const station = $derived(mapSelection?.kind === 'station' ? read?.stations.find(item => item.id === mapSelection?.id) : undefined);
  const cityBuilding = $derived(mapSelection?.kind === 'building' ? read?.mixed?.city?.structures.find(b=>b.id===mapSelection?.id) : undefined);
  // StadiumStructure.onClick opens its property dialog: a completed stadium with its season.
  const cityStadium = $derived(cityBuilding&&isStadium(cityBuilding.definition)&&!cityBuilding.construction.length?read?.mixed?.economy?.stadiums.find(s=>s.ownerId===cityBuilding.id):undefined);
  const selectedFence=$derived.by(()=>{
    const selection=mapSelection;
    if(selection?.kind!=='fence')return;
    const {x,y,z}=selection.position;
    return read?.mixed?.city?.fences.find(f=>f.hostOwnerId===selection.hostOwnerId&&
      f.side===selection.side&&f.location.x===x&&f.location.y===y&&f.location.z===z);
  });
  const building = $derived(mapSelection?.kind === 'building' ? read?.buildings.find(item => item.id === mapSelection?.id) : undefined);
  const track = $derived(mapSelection?.kind === 'track' ? read?.tracks.find(item => (item.entityId ?? `${item.position.x},${item.position.y},${item.position.z}`) === mapSelection?.id) : undefined);
  const railwayVoxel = $derived(mapSelection?.kind === 'railway' ? read?.mixed?.voxels.find(v=>v.ownerId===mapSelection?.id&&v.position.x===mapSelection.position.x&&v.position.y===mapSelection.position.y&&v.position.z===mapSelection.position.z) : undefined);
  const selectedRoad = $derived(mapSelection?.kind==='railway'&&mapSelection.component==='road'?railwayVoxel?.traffic?.road:undefined);
  const selectedPlatform = $derived(mapSelection?.kind==='railway'&&mapSelection.component==='platform'?read?.mixed?.stationGraph?.platforms.find(p=>p.id===(mapSelection?.kind==='railway'?mapSelection.platformId:undefined)):undefined);
  const controllerStation = $derived(stationBuilding ?? resolvedPlatformStation(read, selectedPlatform?.id));
  // STRETCH-ROAD-CARS: a selected DummyCar accessory's type.
  const selectedRoadCar = $derived(mapSelection?.kind === 'railway' && mapSelection.component === 'accessory' ? roadCar(railwayVoxel?.traffic?.accessory?.definition.contributionId) : undefined);
  const selectedRoadAccessory = $derived(mapSelection?.kind === 'railway' && mapSelection.component === 'accessory' ? roadAccessory(railwayVoxel?.traffic?.accessory?.definition.contributionId) : undefined);
  const railwayDefinition = $derived(mapSelection?.kind === 'railway' ? mapSelection.component==='speedLimit' ? speedLimitAt(read?.mixed?.speedLimits,mapSelection.position,mapSelection.definition) : mapSelection.component==='rail' ? railwayVoxel?.traffic?.rail?.definition : mapSelection.component==='accessory' ? railwayVoxel?.traffic?.accessory?.definition : mapSelection.component==='platform' ? railwayVoxel?.traffic?.platform ?? (selectedPlatform?.kind==='wide'&&selectedPlatform.id===mapSelection.id ? read?.entities?.find(e=>e.id===selectedPlatform.id)?.definition : undefined) : railwayVoxel?.definition : undefined);
  const selectedSignalRule = $derived(mapSelection?.kind==='railway'&&mapSelection.component==='rail'?signalRule(railwayDefinition?.contributionId):undefined);
  const selectedSpeed = $derived(mapSelection?.kind === 'railway' && mapSelection.component === 'speedLimit' ? speedTypes.find(s=>s.id===railwayDefinition?.contributionId) : undefined);
  const selectedTerrain = $derived(mapSelection?.kind === 'terrain' && read ? terrainDescription(read, mapSelection.position, mapSelection.surface, view.locale, inspectedCatalog) : undefined);
  const mapObjectPosition = $derived(fleetCar?.state.location ?? train?.position ?? mapSelection?.position);
  const terrain = $derived(!!read && isTerrainWorld(read));
  const mixed = $derived(!!read && isMixedWorld(read));
  const reference = $derived(isReferenceWorld(read) || terrain || mixed);
  const worldHint = $derived(mixed ? text.mixedWorldHint : terrain ? text.terrainWorldHint : text.referenceWorldHint);
  const presenceLabel = $derived(view.participants ? text.sessionPresence.replace('{count}', String(view.participants.length)) : text.session);
  const clockDisabled = $derived(saveBusy || view.pending || view.connection !== 'ready' || !live || view.role === 'observer' || gameOver);
  const disabled = $derived(reference || clockDisabled);
  const nameLocked = $derived(view.role === 'observer' || gameOver || (reference && !mixed));
  const selected = $derived(catalog.find(item => item.id === view.selectedBuilding)!);
  const errorReportText = $derived(errorReportOpen ? errorReport(
    { app: appName, build: buildIdentity, protocol: protocolVersion, locale: view.locale, userAgent: navigator.userAgent, contentSet: enabledContentHash || undefined,
      packs: enabledPacks.map(p => p.id), worldEpoch: read?.worldEpoch, revision: read?.revision, ruleset: read?.ruleset, role: view.role,
      gameTime: gameMinute() ? formatStatusClock(gameMinute()!, view.locale) : undefined },
    { title: text.reportTitle, build: text.reportBuild, protocol: text.reportProtocol, contentSet: text.reportContentSet, packs: text.reportPacks, world: text.reportWorld,
      role: text.reportRole, gameTime: text.reportGameTime, locale: text.reportLocale, browser: text.reportBrowser, reported: text.reportReported, error: text.reportError,
      recent: text.reportRecent, steps: text.reportSteps, none: text.reportNone },
    { message: errorReportOpen.message, details: errorReportOpen.details, recent: messageState.history.slice(0, 20).map(messageLine), reportedAt: new Date() }) : '');
  const tickerLines = $derived(messageState.history.map(messageLine));
  const announcement = $derived(messageState.announcement);
  $effect(() => { recordPreferenceWrite('locale', 'settings', persistLocale(view.locale)); });
  $effect(() => { recordPreferenceWrite('scheme', 'settings', applyScheme(scheme)); });
  $effect(() => { if (view.connection !== 'ready') { audio.cancel(); effects.reset(); } });
  // P9-09: one applied publication is one source turn for the repeatable effects (P9-09-A03).
  $effect(() => { const current = read; if (view.connection === 'ready') untrack(() => effects.observe(current)); });
  $effect(() => { if (!live) { catalogOpen = false; panel = undefined; menu = undefined; mapSelection = undefined; navigation = undefined; infoDialog = undefined; } });
  $effect(() => {
    if (read) {
      if (previousEpoch && previousEpoch !== read.worldEpoch) { audio.cancel(); effects.reset(); if (panel === 'inspector') panel = undefined; menu = undefined; mapSelection = undefined; informationStationId=undefined; landProbe=undefined; informationTrainId=undefined; followingTrainId=undefined; colorDraft=undefined; developmentDraft=undefined; bankruptcyNotices=[]; loanNotices=[]; newsNotices=[]; navigation = undefined; }
      previousEpoch = read.worldEpoch;
    }
  });
  $effect(() => {
    const current=read,fresh=rescueTracker.observe(current);
    if(!fresh.length)return;
    // Newest last; a burst keeps the latest four so the map stays usable.
    untrack(()=>{bankruptcyNotices=[...bankruptcyNotices,...fresh.map(r=>({id:`${current!.worldEpoch}:${r.sequence}`,rescue:r}))].slice(-4);
      for(const r of fresh)post({kind:'notice',source:'economy',historyOnly:true,gameMinute:gameMinute(),text:(t,locale)=>rescueNoticeText(r,t,locale)});});
  });
  // The game is covered while another map loads: end what the pointer was doing and close the menus.
  $effect(() => { if (view.worldLoading) untrack(() => { map?.resetInteraction(); menu = undefined; }); });
  // Game over: put everything away for the dialog, but let a load that is under way finish.
  const gameOverShown = $derived(live && gameOver && !view.worldLoading && !(replacingWorld && (panel === 'saves' || panel === 'newWorld')));
  $effect(() => {
    if (!live || !gameOver) return;
    untrack(() => {
      map?.resetInteraction(); menu = undefined; catalogOpen = false; infoDialog = undefined; navigation = undefined;
      replacingWorld = saveBusy;
      if (!saveBusy) { discardDrafts(); void tick().then(() => { if (!replacingWorld) panel = undefined; }); }
    });
  });
  /** One-time framing, which ends any current follow. */
  // The train control strip's information button; it never closes the panel it names.
  function openTrainInformation(id: string, source: HTMLElement) { chooseInformationTrain(id); if (panel !== 'trains') openPanel('trains', source); }
  function moveToTrain(id: string) { followingTrainId = undefined; map.focusTrain(id); }
  function replaceAfterGameOver(target: 'saves' | 'newWorld') { replacingWorld = true; panel = target; }
  // The special-rail card follows the active garage/bridge/girder/tunnel task (P9-10).
  $effect(() => { const id = specialRailId(tool); if (id) untrack(() => { if (view.catalogSelections.specialRail !== id) model.selectCatalogItem('specialRail', id); }); });
  $effect(() => {
    const current=read,fresh=loanWarnings.observe(current);
    if(!fresh.length)return;
    untrack(()=>{loanNotices=[...loanNotices,...fresh.map(l=>({id:`${current!.worldEpoch}:${l.id}:${l.dueMinute}`,due:l.dueMinute}))].slice(-4);
      for(const l of fresh)post({kind:'notice',source:'economy',historyOnly:true,gameMinute:gameMinute(),text:t=>t.bankLoanWarning.replace('{date}',formatBankDate(l.dueMinute))});});
  });
  $effect(() => {
    const current=read,fresh=marketNews.observe(current);
    if(!fresh.length)return;
    untrack(()=>{newsNotices=[...newsNotices,...fresh.filter(n=>n.notice).map(({entry})=>({id:`${current!.worldEpoch}:${entry.sequence}`,entry}))].slice(-4);
      // A notice presents (and announces) its own entry; other news is announced from the ticker.
      for(const {entry,notice} of fresh)post({kind:'notice',source:'economy',historyOnly:notice,gameMinute:entry.minute,text:(t,locale)=>t.sharesNewsNotice.replace('{text}',newsLines(entry,locale as Locale).join(' / '))});});
  });
  // A failing automatic checkpoint (a port addition: ExAV saves only on request) is an error in the
  // ticker, and a box under the message-box style; recovery is a notice. Only changes are news.
  let priorCheckpoint: string | undefined;
  $effect(() => {
    const error = view.checkpointError;
    if (error !== priorCheckpoint) untrack(() => post(error
      ? { kind: 'error', source: 'server', gameMinute: gameMinute(), text: t => error === 'saveTooLarge' ? t.checkpointSaveTooLarge : t.checkpointFailed }
      : { kind: 'notice', source: 'server', gameMinute: gameMinute(), text: t => t.checkpointResumed }));
    priorCheckpoint = error;
  });
  // P9-08: a clock halt keeps its approved chip in the command bar and enters the ticker history once.
  let priorHalt: string | undefined;
  $effect(() => {
    const reason = read?.paused ? read.haltReason ?? undefined : undefined;
    if (reason && reason !== priorHalt) untrack(() => post({ kind: 'error', source: 'clock', historyOnly: true, gameMinute: gameMinute(), text: t => t[haltMessages[reason]] ?? t.haltMinuteRejected }));
    priorHalt = reason;
  });
  let priorCityInspection:FixedCityInspection|undefined;
  $effect(()=>{
    const next=read;
    const selected=mapSelection;
    if(next&&selected?.kind==='building'){
      const completed=completedFixedCityOwner(priorCityInspection,next,selected.id);
      if(completed)mapSelection={...selected,id:completed.id};
    }
    priorCityInspection=next&&mapSelection?.kind==='building'?fixedCityInspection(next,mapSelection.id):undefined;
  });
  $effect(()=>{if(informationTrainId&&!read?.mixed?.fleet?.trains.some(t=>t.id===informationTrainId)&&!read?.trains.some(t=>t.id===informationTrainId))informationTrainId=undefined;});
  $effect(()=>{if(informationStationId&&!read?.mixed?.stationGraph?.buildings.some(b=>b.id===informationStationId))informationStationId=undefined;});
  function moveStation(id:string){followingTrainId=undefined;map.focusStation(id);}
  function inspectStation(id:string){const b=read?.mixed?.stationGraph?.buildings.find(b=>b.id===id);if(b)select({kind:'station',id:b.id,position:b.location});}
  // P8-10 market window: Go frames the owner; Inspect opens its city inspector.
  function moveCity(id:string){followingTrainId=undefined;map.focusCity(id);}
  function inspectCity(id:string){const c=read?.mixed?.city?.structures.find(c=>c.id===id);if(c)select({kind:'building',id:c.id,position:c.location});}
  function syncMenuPosition() {
    const stage = document.querySelector<HTMLElement>('.map-stage');
    const stageRect = stage?.getBoundingClientRect();
    const buttonRect = menuLauncher?.getBoundingClientRect();
    if (!stageRect || !buttonRect) return;
    // Keep a right-hand menu (Help) inside the stage.
    menuLeft = Math.max(0, buttonRect.left - stageRect.left);
    // Keep a wide or right-hand menu inside the stage once it has rendered.
    void tick().then(() => {
      const nav = document.querySelector<HTMLElement>('#game-menu');
      if (nav) menuLeft = Math.max(0, Math.min(menuLeft, stageRect.width - nav.offsetWidth - 4));
    });
    menuTop = 0;
  }
  // A visible launcher: the one that opened the last menu, else Game (narrow) or File (wide).
  function visibleLauncher() {
    const shown = (b?: HTMLElement | null) => !!b?.isConnected && b.getClientRects().length > 0;
    return [menuLauncher, gameLauncher, document.querySelector<HTMLButtonElement>('.menu-bar button')].find(shown) as HTMLButtonElement | undefined;
  }
  function returnFocus() {
    // Menu items and panel controls can still be connected here, but disappear
    // when Svelte flushes the close. Return to a persistent launcher instead.
    const stable = launcher?.isConnected && launcher.getClientRects().length && !launcher.closest('#game-menu, #primary-panel');
    (stable ? launcher : visibleLauncher())?.focus({ preventScroll: true });
  }
  function focusFirstMenuItem() {
    void tick().then(() => [...document.querySelectorAll<HTMLButtonElement>('#game-menu button')].find(button => !button.disabled && button.getClientRects().length)?.focus({ preventScroll: true }));
  }
  function toggleMenu(next: MenuBarId | 'list' | 'clock' | 'dayNight', source: HTMLButtonElement) {
    // Changing speed keeps a reviewed draft or quote, as the speed select did (P9-04),
    // and so does a day/night choice; only an in-progress pointer gesture stops. Other
    // menus reset the map interaction.
    if (next === 'clock' || next === 'dayNight') map.suspendInput(); else map.resetInteraction();
    if (menu && menuLauncher === source) { menu = undefined; return; }
    menuLauncher = source; syncMenuPosition(); menu = next; focusFirstMenuItem();
  }
  // Narrow: a menu chosen from the Game list; Back (or Escape) returns to the list.
  function openSubmenu(next: MenuBarId) { menu = next; focusFirstMenuItem(); }
  function backToGame(group: MenuBarId) {
    menu = 'list';
    void tick().then(() => document.querySelector<HTMLButtonElement>(`#game-menu [data-menu-open="${group}"]`)?.focus({ preventScroll: true }));
  }
  function menuArrows(node: HTMLElement) {
    node.addEventListener('keydown', menuKey);
    return { destroy() { node.removeEventListener('keydown', menuKey); } };
  }
  // Wide: Left/Right move to the neighbouring ExAV menu, as in a menu bar.
  function menuKey(event: KeyboardEvent) {
    if (menu === 'list' || menu === 'clock' || menu === 'dayNight' || !menu || menuLauncher === gameLauncher || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
    event.preventDefault(); event.stopPropagation();
    const index = menuBar.findIndex(g => g.id === menu), next = menuBar[(index + (event.key === 'ArrowRight' ? 1 : menuBar.length - 1)) % menuBar.length];
    const button = document.querySelector<HTMLButtonElement>(`.menu-bar [data-menu-launcher="${next.id}"]`);
    if (button) { menuLauncher = button; syncMenuPosition(); menu = next.id; focusFirstMenuItem(); }
  }
  function request(action: () => void) {
    if (saveBusy) return;
    map?.resetInteraction(); menu = undefined;
    // Leaving a station or platform name field saves it; shortcuts act while the field still has focus.
    void model.saveName();
    if (fleetDirty||stadiumDirty) navigation = action;
    else action();
  }
  // Captured, so that it runs before the panel's own Return action (Close).
  function objectNameKey(event: KeyboardEvent & { currentTarget: HTMLInputElement }) {
    if (event.isComposing || event.keyCode === 229 || view.composing) { if (event.key === 'Enter') event.preventDefault(); return; }
    if (event.key === 'Enter') { event.preventDefault(); event.currentTarget.blur(); }
    // The first Escape restores the name; the next one closes the panel.
    else if (event.key === 'Escape' && view.draftDirty) { event.preventDefault(); event.stopPropagation(); model.resetDraft(); }
  }
  function closeMenu() { menu = undefined; visibleLauncher()?.focus({ preventScroll: true }); }
  function closeNow() { panel = undefined; menu = undefined; returnFocus(); }
  function closePanel() { request(closeNow); }
  function openPanel(next: Panel, source?: HTMLElement) {
    if (next === 'help') { manualStart = manualUrl(view.locale, panel, tool); infoDialog = 'manual'; menu = undefined; return; }
    if (next === 'catalog' && reference) {
      const nextOpen = !catalogOpen || !!panel || compactPlacement.minimized;
      request(() => {
        if (source) catalogLauncher = visibleLauncher();
        panel = undefined; catalogOpen = nextOpen; compactPlacement.stop();
        if (!nextOpen) void tick().then(() => closeCatalogFocus());
        // P9-11: CategoryTreeWnd is the View menu's docking content, so its item
        // opens the catalog with the category tree shown and focused.
        if (catalogOpen) void tick().then(() => buildingCatalog?.focusTree());
      });
      return;
    }
    const nextPanel = panel === next ? undefined : next;
    request(() => { if (source) launcher = source; panel = nextPanel; if (!panel) returnFocus(); });
  }
  // P9-03-A12: the strip's Trains toolbar opens Trains on a page; the page already open closes it.
  function openFleet(tab: FleetTab, source: HTMLElement) {
    if (panel === 'fleet' && fleetTab === tab) { openPanel('fleet', source); return; }
    if (panel === 'fleet') { launcher = source; fleetControls?.enter(tab); return; }
    request(() => { launcher = source; panel = 'fleet'; void tick().then(() => { if (panel === 'fleet') fleetControls?.enter(tab); }); });
  }
  // P9-12: Station.onRightClick opens StationInformationWindow; every other voxel's onRightClick
  // returns false, so a right click elsewhere does nothing (P9-12-A01).
  function inspectInformation(selection: Selection | undefined) {
    if (selection?.kind === 'station') select(selection, true);
  }
  function focusInspector(information: boolean) {
    void tick().then(() => {
      document.querySelector<HTMLElement>('.primary-panel h2')?.focus({ preventScroll: true });
      // A newly opened PanelFrame focuses its heading after this tick; Station information follows it.
      if (information) requestAnimationFrame(() => {
        const target = document.querySelector<HTMLElement>('.primary-panel .station-information h3');
        if (target) { target.focus({ preventScroll: true }); target.scrollIntoView({ block: 'start' }); }
      });
    });
  }
  function select(selection: Selection | undefined, information = false) {
    if (selection?.kind === mapSelection?.kind && selection?.id === mapSelection?.id &&
      (selection?.kind!=='station'&&selection?.kind!=='building'||selection.position.x===mapSelection!.position.x&&selection.position.y===mapSelection!.position.y&&selection.position.z===mapSelection!.position.z) &&
      (selection?.kind!=='train'||!('carId' in selection)||mapSelection?.kind==='train'&&'carId' in mapSelection&&selection.carId===mapSelection.carId) &&
      (selection?.kind!=='railway'||mapSelection?.kind==='railway'&&selection.component===mapSelection.component&&selection.position.x===mapSelection.position.x&&selection.position.y===mapSelection.position.y&&selection.position.z===mapSelection.position.z)) { if (selection) { panel = 'inspector'; menu = undefined; if (information) focusInspector(true); } return; }
    request(() => {
      mapSelection = selection;
      if(selection?.kind==='train')informationTrainId=selection.id;
      if (selection?.kind === 'station') {informationStationId=selection.id;model.selectStation(selection.id);}
      else if (selection?.kind === 'railway' && selection.component === 'platform' && selection.platformId) model.selectStation(selection.platformId);
      launcher = document.querySelector('canvas') ?? undefined;
      if (selection) { panel = 'inspector'; focusInspector(information); }
    });
  }
  // A task's Choose from catalog names its own category (P9-10).
  function showCatalog(category: CatalogCategory) {
    catalogCategory = placedCategory = category; catalogReveal++; compactPlacement.stop();
    catalogLauncher = document.activeElement instanceof HTMLElement && document.activeElement.closest('.tool-card') ? document.activeElement : document.querySelector<HTMLElement>('.tool-card button') ?? undefined;
    catalogOpen = true;
  }
  // The category of the open task's design; browsing the tree moves catalogCategory away from it.
  let placedCategory: CatalogCategory = 'signal';
  function reduceCatalog() {
    if (toolCategory(tool)) catalogCategory = placedCategory;
    if (placesObjects(tool)) compactPlacement.start(); else compactPlacement.options();
    map?.focusMap();
  }
  // On a phone the catalog belongs to its task: leaving the task by any route closes it.
  $effect(() => { if (tool === 'inspect') untrack(() => { if (compactPlacement.available) catalogOpen = false; }); });
  function closeCatalog() {
    catalogOpen = false;
    if (compactPlacement.available) void tick().then(() => map?.frameTask());
    closeCatalogFocus();
  }
  function closeCatalogFocus() {
    if (catalogLauncher?.isConnected) catalogLauncher.focus({ preventScroll: true });
    else if (visibleLauncher()) visibleLauncher()?.focus({ preventScroll: true });
    else map?.focusMap();
  }
  function chooseCatalogItem(category: CatalogCategory, id: string, direction?: SignalDirection, place = false) {
    if (view.pending || saveBusy || synchronizing) return;
    const choose = () => {
      catalogCategory = placedCategory = category;
      model.selectCatalogItem(category, id, direction);
      if (!clockDisabled && (terrain || mixed)) {
        panel = undefined;
        // The card opens its task and page; the tool's command is unchanged.
        const target = catalogTool(category, id);
        if (tool !== target.tool) map?.activateTool(target.tool, target.entry, false);
        else if (target.entry) map?.enterEntry(target.entry);
        if (category === 'station') void map?.selectStationBuilding();
        // A phone shrinks the catalog to its strip and shows the map.
        if (place && compactPlacement.available && placesObjects(tool)) { compactPlacement.start(); map?.focusMap(); }
      }
    };
    if (stadiumDirty) request(choose); else choose();
  }
  function requestTool(next: Tool, entry?: ToolEntry, toggle = true) { request(() => {
    closeNow(); map?.activateTool(next, entry, toggle);
    if ((tool === 'city' || tool === 'signal' || tool === 'stationary' || tool === 'station') && entry?.tool !== 'station') { catalogCategory = placedCategory = tool; catalogOpen = true; catalogReveal++; }
    // The passage/platform pages do not use the station-building catalog (P9-03).
    else if (entry?.tool === 'station' && entry.tab !== 'building') { catalogCategory = placedCategory = entry.tab; catalogOpen = false; }
    else {
      const category = entry?.tool === 'land' ? ({ buy: undefined, cover: 'ground', fence: 'fence' } as const)[entry.action] : toolCategory(tool);
      if (category) catalogCategory = placedCategory = category;
      // An open catalog follows the task, or closes for one that has no designs there; Inspect leaves it.
      if (catalogOpen && tool !== 'inspect') { if (category && catalogBrowsableCategories.some(c => c.id === category)) catalogReveal++; else catalogOpen = false; }
    }
  }); }
  // P9-03: Game menu items in ExAV menu-bar order (game-ui.ts menuGroups). A tool
  // item opens the same task as its tool strip button (never toggling it off) and
  // may choose the source dialog's mode; a panel item opens the same panel.
  function menuDisabled(item: MenuItem) {
    const target = item.target;
    if (target.kind === 'tool') return map?.availability(target.tool) !== 'enabled';
    if (target.kind === 'download-map') return mapExportBusy;
    return target.kind === 'leave' && saveBusy;
  }
  function menuVisible(item: MenuItem) {
    if (item.target.kind === 'world-info') return !!read?.terrain;
    return item.target.kind !== 'tool' || map?.availability(item.target.tool) !== 'hidden';
  }
  // A panel's item toggles it, like the old launcher; items for one page of a panel
  // (the Trains pages) always open it.
  const primaryMenuItem = (item: MenuItem) => item.target.kind === 'panel' && !item.target.tab;
  async function downloadMap() {
    if (!live || mapExportBusy) return;
    mapExportBusy = true;
    closeMenu();
    post({ kind: 'notice', source: 'client', text: t => t.preparingMapDownload });
    try {
      const worldName = read?.terrain?.name.trim().replace(/[<>:"/\\|?*\p{Cc}]/gu, '_') || text.unnamedWorld;
      const timestamp = new Date().toISOString().replace(/\.\d{3}Z$/, 'Z').replaceAll(':', '-');
      const png = await map.captureMap();
      const url = URL.createObjectURL(png);
      const link = document.createElement('a');
      link.href = url;
      link.download = `${worldName}_${timestamp}.png`;
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      post({ kind: 'notice', source: 'client', text: t => t.mapDownloadReady });
    } catch (error) {
      post({ kind: 'error', source: 'client', text: t => t.mapDownloadFailed, details: errorDetails(error) });
    } finally {
      mapExportBusy = false;
    }
  }
  function chooseMenu(item: MenuItem, source: HTMLElement) {
    const target = item.target;
    if (target.kind === 'panel' && target.panel === 'help') { manualStart = manualUrl(view.locale, panel, tool); closeMenu(); infoDialog = 'manual'; return; }
    if (target.kind === 'tool') requestTool(target.tool, target.entry, false);
    else if (target.kind === 'panel') {
      // On another of its pages the Stock market item goes to the first page; on that page it closes the panel.
      if (target.panel === 'shares' && !target.tab && panel === 'shares' && stockPanels?.current() !== 'market') {
        request(() => { launcher = visibleLauncher(); stockPanels?.enter('market', true); });
        return;
      }
      if (primaryMenuItem(item)) { openPanel(target.panel, source); return; }
      const tab = target.tab;
      request(() => {
        const open = panel === target.panel;
        launcher = visibleLauncher(); panel = target.panel; catalogOpen = false;
        if (tab) void tick().then(() => { if (panel === 'fleet') fleetControls?.enter(tab as FleetTab); else if (panel === 'shares') stockPanels?.enter(tab as SharesTab, open); });
      });
    }
    else if (target.kind === 'leave') { menu = undefined; leave(); }
    else if (target.kind === 'download-map') void downloadMap();
    else if (target.kind === 'plugins' || target.kind === 'about' || target.kind === 'world-info') { map.resetInteraction(); closeMenu(); infoDialog = target.kind; }
  }
  // P9-D007: one map view per page; View → Map and Ctrl+M give it keyboard focus.
  function focusMapView() { followingTrainId = undefined; map?.focusMap(); }

  function discardDrafts() { fleetControls?.discardDraft(); stadiumProperties?.discardDraft(); }
  async function resolveDraft(apply: boolean) {
    const action = navigation, epoch = read?.worldEpoch;
    if (apply) {
      if(stadiumDirty){if(!stadiumCanApply||!await stadiumProperties?.applyDraft())return;}
      else if(fleetDirty){if(!fleetCanApply||!await fleetControls?.applyDraft())return;}
      if(!live||read?.worldEpoch!==epoch||navigation!==action)return;
    } else discardDrafts();
    navigation = undefined; await tick(); action?.();
  }
  function leaveNow() { if (saveBusy) return; audio.disable(); effectOutput.disable(); effects.reset(); soundStarted = false; map?.resetInteraction(); void model.leave(leaveGame); }
  function leave() { if (!saveBusy) request(leaveNow); }
  function clock(kind: 'run' | 'pause' | 'step') {
    if (!clockDisabled && (kind !== 'step' || read?.paused)) void model.send({ kind });
  }
  // P9-04: the Time drop-down. A speed sets the shared rate and resumes a paused clock,
  // as ExAV's speed items start the timer; each command is confirmed before the next.
  async function chooseClock(item: ClockItem) {
    const commands = read ? clockCommands(item, read, view.role) : [];
    closeMenu();
    for (const command of commands) if (await model.send(command) !== true) break;
  }
  function key(event: KeyboardEvent) {
    if (live && view.worldLoading) return; // The loading screen covers the game.
    // P9-03: ExAV's only shortcuts, Ctrl+Q (終了 → Leave game) and Ctrl+M (マップ).
    const shortcut = menuShortcut(event);
    if (shortcut) {
      if (!live || synchronizing || navigation || dialogOpen) return;
      event.preventDefault();
      if (event.repeat) return;
      menu = undefined;
      if (shortcut === 'Control+Q') leave(); else focusMapView();
      return;
    }
    // Map picking keeps canvas focus; a disabled preview button can leave body
    // focused. Both should still activate the visible panel's default action.
    if (event.key === 'Enter' && live && !synchronizing && !menu && !navigation && !dialogOpen
      && event.target instanceof HTMLElement && event.target.matches('canvas, body, html')) {
      const scope = document.querySelector<HTMLElement>('.map-stage .primary-panel, .map-stage .tool-card[data-primary-scope], .map-stage .tool-card [data-primary-scope]');
      if (scope) activatePrimary(event, scope);
      return;
    }
    if (event.key !== 'Escape' || !live || event.isComposing || event.keyCode === 229) return;
    if (menu) { event.preventDefault(); if (menu !== 'list' && menu !== 'clock' && menu !== 'dayNight' && menuLauncher === gameLauncher) backToGame(menu); else closeMenu(); return; }
    if (catalogOpen && event.target instanceof HTMLElement && event.target.closest('#building-catalog')) { event.preventDefault(); closeCatalog(); return; }
    event.preventDefault();
    if(map?.closeStrip())return;
    if(panel==='inspector'&&inspectorTrade?.escape())return;
    if(panel==='inspector'&&stadiumProperties?.escape())return;
    if(panel==='accounts'&&accountSummary?.escape())return;
    if(panel==='market'&&subsidiaryMarket?.escape())return;
    if(panel==='bank'&&bankCounter?.escape())return;
    if(panel==='shares'&&stockPanels?.escape())return;
    if (panel) closePanel(); else map?.escape();
  }
  function uiFocus(event: FocusEvent) { if (!(event.target instanceof HTMLCanvasElement)) map?.suspendInput(); }
  $effect(() => { if (live) { void tick().then(() => map?.focusMap()); } });
  onMount(() => {
    void loadBaseMusic();
    const stopObservation = installTestObservation(() => ({ connection: model.state.connection, state: model.state.read }));
    // Every command result and connection failure is one message, read synchronously so none is lost.
    const unsubscribe = model.subscribe(next => {
      const previous = view.feedback; view = next;
      if (next.feedback === previous) return;
      // Owner direction 8 December: acceptance posts no message ("Confirmed by server" was debug-level noise).
      if (next.feedback === 'accepted') { if (next.acceptedCommand) effects.command(next.acceptedCommand); }
      else if (isRejection(next.feedback)) {
        const code = next.feedback;
        post({ kind: 'error', source: code === 'unavailable' || code === 'unresolved' || code === 'leaveFailed' ? 'connection' : 'command', gameMinute: gameMinute(), text: t => t[code] });
      } else if (next.feedback === 'waiting') messageState = clearAnnouncement(messageState); // A new command supersedes the announcement; the ticker keeps the old message.
    });
    // Driver.threadExceptionHandler → ErrorMessageBox. Cancellations and opaque cross-origin errors carry nothing to report.
    const pageError = (event: ErrorEvent) => { if (event.error !== undefined || event.message !== 'Script error.') reportClientError(event.error ?? event.message); };
    const rejection = (event: PromiseRejectionEvent) => { if (!(event.reason instanceof DOMException && event.reason.name === 'AbortError')) reportClientError(event.reason); };
    window.addEventListener('error', pageError); window.addEventListener('unhandledrejection', rejection);
    const audioVisibility = () => { music.visibility(); if (document.hidden) { audio.cancel(); effectOutput.stop(); } };
    document.addEventListener('visibilitychange', audioVisibility);
    // P9-09-A02: the first trusted click or key press with the switch on starts sound output. The connection
    // screen's Music switch starts music itself, so turning it off first plays nothing.
    const soundGesture = (event: Event) => { if (!event.isTrusted) return; if (!(event.target instanceof Element && event.target.closest('[data-music-switch]'))) music.unlock(); if (!soundStarted) startSound(); };
    window.addEventListener('pointerdown', soundGesture, true); window.addEventListener('keydown', soundGesture, true);
    const pagehide = (event: PageTransitionEvent) => { if (!event.persisted) dispose(); };
    const viewport = () => {
      const visible = window.visualViewport;
      // Pinch magnification keeps layout dimensions; keyboard occlusion reduces height.
      document.documentElement.style.setProperty('--viewport-height', `${visible ? visible.height * visible.scale : window.innerHeight}px`);
      document.documentElement.style.setProperty('--viewport-top', `${visible?.scale === 1 ? visible.offsetTop : 0}px`);
    };
    viewport(); window.addEventListener('resize', viewport); window.visualViewport?.addEventListener('resize', viewport); window.visualViewport?.addEventListener('scroll', viewport);
    window.addEventListener('pagehide', pagehide); document.addEventListener('focusin', uiFocus);
    return () => { window.removeEventListener('error', pageError); window.removeEventListener('unhandledrejection', rejection); stopObservation(); document.removeEventListener('visibilitychange', audioVisibility); window.removeEventListener('pointerdown', soundGesture, true); window.removeEventListener('keydown', soundGesture, true); window.removeEventListener('resize', viewport); window.visualViewport?.removeEventListener('scroll', viewport); window.visualViewport?.removeEventListener('resize', viewport); window.removeEventListener('pagehide', pagehide); document.removeEventListener('focusin', uiFocus); unsubscribe(); dispose(); };
  });
</script>

<svelte:head><title>{appName}</title></svelte:head>
<svelte:window onkeydown={key} ondragover={dragSave} ondrop={dropSave}/>
<div class="app-shell" class:gated={!live} data-shell="svelte">
  {#if live}
    <div class="command-bar" role="toolbar" aria-label={text.game} aria-describedby="mutation-help" use:toolbar>
      <img class="app-icon" src={icon} width="32" height="32" alt={appName}/>
      <button class="game-launcher" bind:this={gameLauncher} aria-expanded={!!menu && menuLauncher === gameLauncher} aria-controls="game-menu" onclick={event => toggleMenu('list', event.currentTarget)}>{text.menu} ▾</button>
      <div class="menu-bar" role="group" aria-label={text.game}>
        {#each menuBar as group (group.id)}
          <button data-menu-launcher={group.id} aria-expanded={menu === group.id && menuLauncher?.dataset.menuLauncher === group.id} aria-controls="game-menu" onclick={event => toggleMenu(group.id, event.currentTarget)}>{text[group.labelKey]} ▾</button>
        {/each}
      </div>
      <!-- P9-04: ExAV's Time button (tbTimer) toggles the clock; its drop-down chooses the speed. -->
      <div class="transport" role="group" aria-label={text.time}>
        <button class="clock-toggle" disabled={clockDisabled} onclick={() => model.send({ kind: read!.paused ? 'run' : 'pause' })}>{read?.paused ? '▶' : 'Ⅱ'} {text[read?.paused ? 'run' : 'pause']}</button>
        <button class="game-speed" data-menu-launcher="clock" data-rate={read?.playbackRate ?? 1} aria-haspopup="true" aria-expanded={menu === 'clock'} aria-controls="game-menu"
          aria-label={text.gameSpeedMenu.replace('{speed}', text[clockRateLabel(read?.playbackRate)])} title={text.gameSpeedHint}
          disabled={clockDisabled} onclick={event => toggleMenu('clock', event.currentTarget)}>{text[clockRateLabel(read?.playbackRate)]} ▾</button>
      </div>
      {#if reference}<span class="sr-only" data-testid="reference-world">{mixed ? text.mixedWorld : terrain ? text.terrainWorld : text.referenceWorld}</span>{/if}
      <span data-testid="clock-state">{text[read?.paused === false ? 'running' : 'paused']}</span>
      {#if read?.paused && read.haltReason}<span class="halt-reason" role="alert" data-testid="halt-reason" data-reason={read.haltReason} title={text.haltHint}>{text[haltMessages[read.haltReason]] ?? text.haltMinuteRejected}</span>{/if}
      <!-- P9-05-A07: the game time opens ExAV's day/night toolbar (toolBar2: 昼と夜, 常に昼, 常に夜) as a sub-panel. -->
      {#if reference}<button class="clock-summary" data-menu-launcher="dayNight" aria-haspopup="true" aria-expanded={menu === 'dayNight'} aria-controls="game-menu"
        title={`${text.dayNight}: ${text[dayNightLabelKeys[appearanceChoice.dayNight]]}`} onclick={event => toggleMenu('dayNight', event.currentTarget)}><ToolIcon name={appearanceChoice.dayNight} /><span data-testid="game-time">{formatStatusClock(read!.tick,view.locale)}</span><span aria-hidden="true">▾</span></button>{:else}
      <span class="clock-summary">{text.tick} <span data-testid="tick">{new Intl.NumberFormat(view.locale).format(BigInt(read!.tick))}</span></span>
      {/if}
      {#if weatherKind !== 'clear'}<span class="weather-summary" data-testid="weather-status" data-weather={weatherKind} title={`${text.weatherLabel}: ${text[weatherLabelKey]}`} aria-label={`${text.weatherLabel}: ${text[weatherLabelKey]}`}><ToolIcon name={weatherKind} /><span>{text[weatherLabelKey]}</span></span>{/if}
      <strong class="cash-summary" data-testid="current-funds" aria-label={`${text.cash}: ¥${new Intl.NumberFormat(view.locale).format(BigInt(read!.cash))}`} title={`${text.cash}: ¥${new Intl.NumberFormat(view.locale).format(BigInt(read!.cash))}`}>¥{new Intl.NumberFormat(view.locale).format(BigInt(read!.cash))}</strong>
      <div class="bar-end">
        <!-- The Session panel's launcher shows how many players are connected to this world. -->
        <button class="session-presence" aria-controls="primary-panel" aria-expanded={panel === 'session'} aria-label={presenceLabel} title={presenceLabel}
          onclick={event => openPanel('session', event.currentTarget)}><ToolIcon name="players" /><span data-testid="participant-count">{view.participants?.length ?? '–'}</span></button>
        <span class="sr-only" data-testid="participant-role">{text[view.role!]}</span>
        <span class="sr-only" data-testid="connection">{text[view.connection]}</span>
      </div>
    </div>
  {/if}
  <main class="map-stage" class:fleet-open={panel==='fleet'} class:right-panel={panel==='session'||panel==='inspector'||panel==='catalog'} class:wide-panel={panel==='accounts'||panel==='market'||panel==='bankbook'} class:fleet-placing={placing||!!mapDiagramId} class:with-catalog={live && catalogOpen && !panel} class:phone-catalog={live && catalogOpen && !panel && compactPlacement.available} class:catalog-minimized={live && catalogOpen && !panel && compactPlacement.minimized} class:compact-placement={live && !panel && placesObjects(tool) && compactPlacement.active}>
    <MapView bind:followingTrainId deploymentPicking={placing&&view.role!=='observer'} ondeploymentpick={(position,trainId)=>fleetControls?.pickOnMap(position,trainId)} ondeploymenthover={position=>fleetControls?.hoverOnMap(position)} {placementOutline} junctionArrows={diagramArrows} ondiagrampick={(picked,location)=>fleetControls?.pickDiagramTarget(picked,location)} directionTrainId={panel==='fleet'?placementTrainId:panel==='inspector'?fleetTrain?.id:undefined} landProbe={panel==='landValue'} landProbeAt={panel==='landValue'?landProbe:undefined} onlandprobe={p=>{if(landProbe?.x!==p.x||landProbe?.y!==p.y||landProbe?.z!==p.z)landProbe={...p};}} onsecondary={inspectInformation} bind:this={map} {model} view={{ ...view, pending: view.pending || saveBusy || synchronizing }} {live} {smoothTrains} {panel} inputSuspended={synchronizing || !!menu || !!navigation || dialogOpen} selection={mapSelection} onfleet={openFleet} ontraininformation={openTrainInformation} fleetTab={panel === 'fleet' ? fleetTab : undefined} bind:appearanceChoice ontool={requestTool} bind:tool bind:renderState onselect={select} onclose={closePanel} onclock={clock} onpassage={()=>{if(catalogCategory!=='passage')catalogOpen=false;}} oncatalog={showCatalog}>
      {#snippet ticker()}{#if messagePreferences.ticker}<NewsTicker lines={tickerLines} latestKind={messageState.history[0]?.kind} {text}/>{/if}{/snippet}
    </MapView>
    {#if live && menu}
      <button class="menu-dismiss" tabindex="-1" aria-label={text.closeMenu} onpointerdown={event => { event.preventDefault(); if (menu === 'clock' || menu === 'dayNight') map.suspendInput(); else map.resetInteraction(); }} onclick={closeMenu}></button>
      <nav id="game-menu" class="game-menu" class:clock-menu={menu === 'clock'} class:day-night-menu={menu === 'dayNight'} aria-label={menu === 'list' ? text.menu : menu === 'clock' ? text.gameSpeed : menu === 'dayNight' ? text.dayNight : text[menuBar.find(g => g.id === menu)!.labelKey]} use:toolbar={'vertical'} use:menuArrows style:left={`${menuLeft}px`} style:top={`${menuTop}px`}>
        {#if menu === 'dayNight'}
          <!-- toolBar2 toggle buttons: exactly one is pressed; the sub-panel stays open to show it. -->
          {#each dayNightChoices as choice (choice)}
            <button data-day-night={choice} aria-pressed={appearanceChoice.dayNight === choice} onclick={() => { appearanceChoice.dayNight = choice; }}><ToolIcon name={choice} /><span class="menu-label">{text[dayNightLabelKeys[choice]]}</span></button>
          {/each}
        {:else if menu === 'clock'}
          <!-- clockMenuUpdater: one item is checked, 一時停止 while paused. -->
          {#each clockMenu as item (item.source)}
            {@const checked = !!read && clockChecked(read) === item.source}
            <button data-clock-source={item.source} aria-pressed={checked} disabled={!read || clockDisabled || !clockItemEnabled(item, read, view.role)} onclick={() => chooseClock(item)}>
              <span class="menu-check" aria-hidden="true">{checked ? '✓' : ''}</span><span class="menu-label">{text[item.labelKey]}</span>{#if item.kind === 'rate'}<span class="menu-rate" aria-hidden="true">{clockRateText(item.rate)}</span>{/if}
            </button>
          {/each}
        {:else if menu === 'list'}
          <button class="overflow-session" aria-controls="primary-panel" onclick={() => openPanel('session', gameLauncher)}><span class="menu-label">{presenceLabel}</span></button>
          {#each menuBar as group (group.id)}
            <button data-menu-open={group.id} aria-haspopup="true" onclick={() => openSubmenu(group.id)}><span class="menu-label">{text[group.labelKey]}</span><span aria-hidden="true">▸</span></button>
          {/each}
        {#if reference}<p data-testid="menu-game-time">{formatStatusClock(read!.tick,view.locale)}</p>{:else}<p>{text.tick} {new Intl.NumberFormat(view.locale).format(BigInt(read!.tick))} · {text.cash} {new Intl.NumberFormat(view.locale).format(BigInt(read!.cash))}</p>{/if}
        {:else}
          {@const entry = menuBar.find(g => g.id === menu)!}
          {#if menuLauncher === gameLauncher}<button class="menu-back" onclick={() => backToGame(entry.id)}><span aria-hidden="true">◂</span> {text.menu}</button>{/if}
          {#each entry.groups.map(id => menuGroups.find(g => g.id === id)!) as group (group.id)}
          <div class="menu-group" role="group" aria-labelledby={`menu-group-${group.id}`} data-menu-group={group.id}>
          {#if !group.hideHeading && (entry.groups.length > 1 || menuLauncher === gameLauncher)}<h3 id={`menu-group-${group.id}`}>{text[group.labelKey]}</h3>{:else}<span id={`menu-group-${group.id}`} hidden>{text[group.labelKey]}</span>{/if}
          {#each group.items.filter(menuVisible) as item (item.sources[0])}
            {#if item.separator}<hr/>{/if}
            {@const target = item.target}
            <button data-menu-source={item.sources.join(' ')} disabled={menuDisabled(item)} aria-keyshortcuts={item.shortcut}
              aria-haspopup={target.kind === 'plugins' || target.kind === 'about' ? 'dialog' : undefined}
              aria-expanded={primaryMenuItem(item) && target.kind === 'panel' ? (target.panel === 'catalog' && reference ? catalogOpen && !panel : panel === target.panel) : undefined}
              aria-controls={target.kind === 'panel' ? (target.panel === 'catalog' && reference ? 'building-catalog' : 'primary-panel') : undefined}
              onclick={event => chooseMenu(item, event.currentTarget)}>
              <span class="menu-label">{text[item.labelKey]}</span>
              {#if item.shortcut}<kbd aria-hidden="true">{item.shortcut === 'Control+Q' ? 'Ctrl+Q' : 'Ctrl+M'}</kbd>{/if}
            </button>
          {/each}
          </div>
          {/each}
        {/if}
      </nav>
    {/if}
    {#if live && catalogOpen && !panel}
      <BuildingCatalog bind:this={buildingCatalog} bind:treeOpen={catalogTreeOpen} reveal={catalogReveal} filters={view.catalogFilters} locale={view.locale} category={catalogCategory} selections={view.catalogSelections} signalDirection={view.signalDirection} platformDirection={view.platformDirection} randomDesign={view.cityRandomDesign} oncitychoice={(id,patch)=>model.setCityChoice(id,patch)} onrandomdesign={enabled=>model.setCityRandomDesign(enabled)} onrandomize={designs=>chooseCatalogItem('city',designs[Math.floor(Math.random()*designs.length)],undefined,true)} cityChoices={view.cityChoices} queries={view.catalogQueries} onquery={(category,query)=>model.setCatalogQuery(category,query)} onfilter={(category,group,subgroup)=>model.setCatalogFilter(category,group,subgroup)} pending={view.pending || saveBusy || synchronizing} oncategory={value => { catalogCategory = value; }} onselect={chooseCatalogItem} onreduce={reduceCatalog} task={placesObjects(tool)} onclose={closeCatalog}/>
    {/if}
    {#if live && panel && panel !== 'view'}
      <!-- A name applies when its field loses focus; Return leaves the field and Escape restores the name. -->
      {#snippet objectName(label: string, maxlength: number)}
        <label class="field">{label}<input value={view.draft} {maxlength} disabled={nameLocked} oninput={event=>model.setDraft(event.currentTarget.value)} oncompositionstart={()=>model.setComposing(true)} oncompositionend={()=>model.setComposing(false)} onblur={()=>void model.saveName()} onkeydowncapture={objectNameKey}/></label>
      {/snippet}
      {#key panel}<PanelFrame width={panel === 'saves' ? '720px' : panel === 'bank' || panel === 'development' ? '880px' : panel === 'shares' ? '960px' : undefined} locale={view.locale} title={text[panels[panel]]} closeLabel={text.close} onclose={closePanel} primaryInContent={panel === 'fleet' || panel === 'newWorld' || panel === 'saves' || panel === 'development' || panel === 'market' || panel === 'bank' || panel === 'shares' || (panel === 'inspector' && !!cityStadium)}>
        {#if panel === 'fleet'}
          <FleetControls ondiagram={id=>{mapDiagramId=id;}} ontab={next => { fleetTab = next; }} ontrain={id=>{placementTrainId=id;}} onoutline={outline=>{placementOutline=outline;}} onmove={moveToTrain} bind:this={fleetControls} {model} {view} busy={saveBusy||synchronizing||!!menu||!!navigation||dialogOpen} requestNavigation={request} ondraft={(dirty,canApply,draft)=>{fleetDirty=dirty;fleetCanApply=canApply;fleetDraft=draft;}}/>
        {:else if panel === 'landValue'}
          <LandValueInspection {model} {view} position={landProbe} available={!!mixed}/>
        {:else if panel === 'trains'}
          <!-- P9-03-A14: TrainInformationWindow (列車情報) and MapView 列車追跡 as one panel. -->
          <TrainInformation fleet={read?.mixed?.fleet} locale={view.locale} trainId={informationTrainId} onselect={chooseInformationTrain} onmove={moveToTrain} following={followingTrainId} onfollow={id=>{followingTrainId=id;if(id)map.focusTrain(id);}}/>
        {:else if panel === 'stations'}
          <StationList {model} {view} selected={informationStationId} onselect={id=>request(()=>{informationStationId=id;})} onmove={moveStation} oninspect={inspectStation}/>
        {:else if panel === 'inspector'}
          {#if fleetTrain}<TrainInformation selectable={false} carId={selectedCarId} fleet={read?.mixed?.fleet} locale={view.locale} trainId={fleetTrain.id} onselect={chooseInformationTrain} onmove={moveToTrain} following={followingTrainId} onfollow={id=>{followingTrainId=id;if(id)map.focusTrain(id);}}/>{/if}
          <!-- A train's details above already name it and its position; the land below it is not about the train. -->
          {#if mapSelection && mapSelection.kind!=='train' && mapObjectPosition}<p data-testid="selected-object">{mapSelection.kind==='railway'&&mapSelection.component==='road'?text.roadObject:text[mapSelection.kind]} · {mapSelection.kind!=='fence'?`${mapSelection.id} · `:''}{mapObjectPosition.x}, {mapObjectPosition.y}, {mapObjectPosition.z}</p>{/if}
          {#if mixed && !cityBuilding && mapSelection?.kind!=='train' && mapObjectPosition}<LandValue {model} {view} position={mapObjectPosition}/>{/if}
          {#if train}
            <h3>{train.name}</h3><dl class="details"><div><dt>{text.cars}</dt><dd>{train.cars}</dd></div><div><dt>{text.position}</dt><dd data-testid="train-position">{train.position.x}, {train.position.y}, {train.position.z}</dd></div><div><dt>{text.trainState}</dt><dd data-testid="train-state">{text[train.state]}</dd></div></dl>
            <button onclick={() => map.focusTrain(train!.id)}>{text.findTrain}</button>
          {:else if fleetTrain && fleetCar}
            <FleetDeploymentControls {model} {view} trainId={fleetTrain.id} disabled={clockDisabled||synchronizing}/>
            <FleetControllerAssignment {model} {view} targetId={fleetTrain.id} effectiveLine="never" disabled={clockDisabled||synchronizing}/>
            <ObjectProvenance id={fleetCar.definition.contributionId} packId={fleetCar.definition.packId} locale={view.locale}/>
          {:else if stationBuilding}
            {@const definition = stationBuilding.definition}
            {@const catalogName = stationCatalogEntries.find(entry =>
              entry.reference.packId === definition.packId && entry.reference.contributionId === definition.contributionId)?.title}
            {#if catalogName}<dl class="details"><div><dt>{text.catalogName}</dt><dd data-testid="station-catalog-name">{catalogName}</dd></div></dl>{/if}
            {@render objectName(text.stationName, 128)}
            <ObjectProvenance id={definition.contributionId} packId={definition.packId} locale={view.locale}/>
            <button disabled={clockDisabled} onclick={()=>request(()=>{const p={...mapSelection!.position};panel=undefined;map.removeStation(p);})}>{text.stationRemove}</button>
          {:else if station}
            {@render objectName(text.stationName, 120)}
          {:else if cityBuilding}
            {@const company=companyStatus(read,cityBuilding.id)}
            {@const name=cityBuildingName(inspectedCatalog,cityBuilding.definition,view.locale)}
            <CityOwnerInformation building={cityBuilding} {name} {company} locale={view.locale}/>
            {#if cityStadium}{#key `${read!.worldEpoch}/${cityStadium.ownerId}`}<StadiumProperties bind:this={stadiumProperties} {model} {view} id={cityStadium.ownerId} disabled={clockDisabled||synchronizing} ondraft={(dirty,canApply,draft)=>{stadiumDirty=dirty;stadiumCanApply=canApply;stadiumDraft=draft;}}/>{/key}{/if}
            {#if read?.mixed?.city?.producers.some(p=>p.ownerId===cityBuilding.id)}
              <CityPopulation {model} {view} id={cityBuilding.id}/>
            {:else}
              <LandValue {model} {view} position={cityBuilding.location} building/>
            {/if}
            {#if cityBuilding.construction.length}<p data-testid="city-progress">{text.cityProgress}: {cityBuilding.construction.reduce((sum,v)=>sum+v.cell.state,0)}/{4*cityBuilding.construction.length}</p>{/if}
            {#if cityBuilding.halves.length}<ul data-testid="city-halves">{#each cityBuilding.halves as half}<li>{text[half.side==='back'?'cityHalfBack':'cityHalfFore']} · {text[(['signalNorth','signalEast','signalSouth','signalWest'] as const)[half.direction/2]]}<ObjectProvenance id={half.definition.contributionId} packId={half.definition.packId} locale={view.locale}/></li>{/each}</ul>{/if}
            {#snippet removeBuilding()}
              <button disabled={clockDisabled} onclick={()=>request(()=>{const p={...mapSelection!.position};panel=undefined;map.removeCity(p);})}>{text.cityRemove}</button>
            {/snippet}
            {#if company}
              {#key `${read!.worldEpoch}/${cityBuilding.id}`}
                <PropertyTrade bind:this={inspectorTrade} {model} {view} property={cityBuilding} {name}
                  mode={company.owned?'sell':'buy'} label={company.owned?text.citySellProperty:text.cityBuyProperty}
                  disabled={clockDisabled||synchronizing||(!company.owned&&!company.listed)}>
                  {#snippet children(button,statusText,reviewing)}
                    {#if !reviewing}<div class="form-actions">{@render button()}{@render removeBuilding()}</div>{/if}
                    {#if statusText}<p role="status" data-testid="market-status">{statusText}</p>{/if}
                  {/snippet}
                </PropertyTrade>
              {/key}
            {:else}
              {@render removeBuilding()}
            {/if}
            <ObjectProvenance id={cityBuilding.definition.contributionId} packId={cityBuilding.definition.packId} locale={view.locale}/>
          {:else if building}
            <dl class="details"><div><dt>{text.height}</dt><dd>{building.height}</dd></div><div><dt>{text.position}</dt><dd>{building.position.x}, {building.position.y}, {building.position.z}</dd></div></dl>
          {:else if track}{#if !track.shape.startsWith('normal')}<p>{text[track.shape as keyof typeof text]}</p>{/if}
          {:else if selectedRoad}
            <RoadStyleDetails definition={selectedRoad.definition} locale={view.locale} showName/>
            <dl class="details"><div><dt>{text.roadConnections}</dt><dd data-testid="road-connections">{roadDirections.filter((_, i) => roadMask(selectedRoad.edges) & (1 << i)).map(direction => text[direction]).join(' · ')}</dd></div></dl>
            <ObjectProvenance id={selectedRoad.definition.contributionId} packId={selectedRoad.definition.packId} locale={view.locale}/>
          {:else if platformSelection}
            {#snippet platformName()}{@render objectName(text.platformName, 128)}{/snippet}
            {#key `${read!.worldEpoch}/${platformSelection}`}<PlatformProperties nameField={platformName} {model} {view} id={platformSelection} disabled={clockDisabled||synchronizing} onremove={()=>request(()=>{const p={...mapSelection!.position};panel=undefined;map.removeStation(p);})}/>{/key}
            {#if railwayDefinition}<ObjectProvenance id={railwayDefinition.contributionId} packId={railwayDefinition.packId} locale={view.locale}/>{/if}
          {:else if mapSelection?.kind === 'railway' && (railwayVoxel || selectedPlatform) && railwayDefinition}
            <p data-testid="railway-component">{mapSelection.component==='accessory'&&isCrossing(railwayDefinition)?text.railwayCrossing:
              mapSelection.component==='accessory'&&selectedRoadCar?`${text.roadCarTask}: ${roadCarTitle(selectedRoadCar,view.locale)} · ${roadCarColorLabel(railwayVoxel?.traffic?.accessory?.color??0,view.locale)}`:
              mapSelection.component==='accessory'&&selectedRoadAccessory?`${text.roadAccessoryType}: ${roadAccessoryTitle(selectedRoadAccessory,view.locale,inspectedCatalog)}`:
              selectedSpeed?`${text.speedTask} · ${text[selectedSpeed.label]}`:
              selectedSignalRule?signalTitle(railwayDefinition.contributionId,view.locale):
              text[({road:'roadStyle',rail:'track',pier:'pier',support:'railwaySupport',accessory:'railwayAccessory',stationary:'stationaryTask',speedLimit:'speedTask',platform:'platformTab'} as const)[mapSelection.component]]}</p>
            <ObjectProvenance id={railwayDefinition.contributionId} packId={railwayDefinition.packId} locale={view.locale}/>
            {#if railwayVoxel?.traffic?.rail?.controllerId}<p>{text.controller}: {railwayVoxel?.traffic.rail.controllerId}</p>{/if}
            {#if railwayVoxel&&selectedSignalRule&&selectedSignalRule!=='signal'}
              {#key `${read!.worldEpoch}/${railwayVoxel.position.x},${railwayVoxel.position.y},${railwayVoxel.position.z}`}<SignalInformation {model} {view} position={railwayVoxel.position} rule={selectedSignalRule} disabled={clockDisabled||synchronizing} onlink={()=>request(()=>{const p={...railwayVoxel!.position};panel=undefined;map.linkSignal(p);})}/>{/key}
            {/if}
            {#if railwayVoxel?.traffic?.rail&&selectedSignalRule==='signal'}
              <FleetControllerManager {model} {view} location={railwayVoxel?.position} disabled={clockDisabled||synchronizing}/>
            {/if}
            {#if railwayVoxel?.supportedOwnerId}<p>{text.railwaySupportedOwner}: {railwayVoxel?.supportedOwnerId}</p>{/if}
          {:else if selectedFence}
            <p data-testid="fence-selection">{fenceLabel(selectedFence.definition.recipeId, view.locale, inspectedCatalog)} · {text[fenceSides[selectedFence.side]]}</p>
            <ObjectProvenance id={selectedFence.definition.contributionId} packId={selectedFence.definition.packId} locale={view.locale}/>
          {:else if selectedTerrain}
            <dl class="details"><div><dt>{text.terrain}</dt><dd data-testid="terrain-surface">{selectedTerrain.terrain}</dd></div>
              {#if selectedTerrain.cover!==undefined}<div><dt>{text.groundCover}</dt><dd data-testid="ground-cover">{selectedTerrain.cover??text.forestNone}</dd></div>{/if}</dl>
          {:else}<p>{mapSelection ? text.unavailableObject : text.pickObject}</p>{/if}
          {#if controllerStation || selectedPlatform}
            {#key `${read!.worldEpoch}/${controllerStation?.id ?? ''}/${selectedPlatform?.id ?? ''}`}<StationInformation {model} {view} stationId={controllerStation?.id} platformId={selectedPlatform?.id}/>{/key}
          {/if}
          {#if controllerStation}
            {#key `${read!.worldEpoch}/${controllerStation.id}/${selectedPlatform?.id ?? ''}/${selectedPlatform?.hostId ?? ''}`}
              <FleetControllerManager {model} {view} station location={controllerStation.location} disabled={clockDisabled||synchronizing}/>
            {/key}
          {/if}
        {:else if panel === 'catalog'}
          <p>{worldHint}</p>
        {:else if panel === 'newWorld'}
          <EmptyWorldControls creator={loginName(view.participantId)} contentIdentity={JSON.stringify([view.participantId,enabledContentHash])} locale={view.locale} epoch={read?.worldEpoch} revision={read?.revision} disabled={view.pending || view.connection !== 'ready' || view.role !== 'owner' || !reference} onbusy={value => { saveBusy = value; }} onmodal={() => map.resetInteraction()}/>
          <DevScenarioControls locale={view.locale} epoch={read?.worldEpoch} disabled={view.pending || view.connection !== 'ready' || view.role !== 'owner'} onmodal={() => map.resetInteraction()}/>
        {:else if panel === 'saves'}
          <SaveControls bind:slot={savedSlot} droppedFile={droppedSave} ondrophandled={() => { droppedSave = undefined; }} onreport={value => { legacyReport = value; }} onmodal={() => map.resetInteraction()} locale={view.locale} epoch={read?.worldEpoch} disabled={view.pending || view.connection !== 'ready' || view.role !== 'owner'} onbusy={value => { saveBusy = value; }} installed={installedPacks(enabledPacks)}/>
        {:else if panel === 'settings'}
          {#if preferenceWriteFailed('settings')}<p role="alert" data-testid="preferences-save-failed">{text.preferencesSaveFailed}</p>{/if}
          <SchemeSelect locale={view.locale} {scheme} onchange={value => { scheme = value; }}/>
          <LanguageSelect locale={view.locale} onchange={model.setLocale}/>
          <MessageSettings bind:preferences={messagePreferences} {text}/>
          <SmoothTrainSettings bind:enabled={smoothTrains} {text}/>
          <BankruptcySettings {model} {view}/>
          <!-- Owner direction 8 December: the color-test train settings come last. -->
          <TrainColorControls {model} {view} bind:draft={colorDraft}/>
        {:else if panel === 'sound'}
          {#if preferenceWriteFailed('sound')}<p role="alert" data-testid="preferences-save-failed">{text.preferencesSaveFailed}</p>{/if}
          <MusicControls locale={view.locale} preferences={musicPreferences} status={musicState} available={music.available}
            tracks={musicEntries} catalogFailed={musicCatalogFailed} onretrycatalog={loadBaseMusic}
            onchoose={chooseMusic} onvolume={setMusicVolume} onretry={() => { music.unlock(); music.retry(); }}/>
          <SoundEffectControls locale={view.locale} preferences={soundPreferences} available={soundAvailable}
            onswitch={setSoundEffects} onvolume={setSoundVolume}>
            <DefaultBellSettings {model} {view} volume={soundPreferences.volume}/>
          </SoundEffectControls>
        {:else if panel === 'development'}
          <DevelopmentSettings {model} {view} bind:draft={developmentDraft}/>
        {:else if panel === 'accounts'}
          {#key read?.worldEpoch}<AccountSummary bind:this={accountSummary} {model} {view}/>{/key}
        {:else if panel === 'balance'}
          {#key read?.worldEpoch}<BalanceSheet {model} {view}/>{/key}
        {:else if panel === 'market'}
          {#key read?.worldEpoch}<SubsidiaryMarket bind:this={subsidiaryMarket} {model} {view} ongo={moveCity} oninspect={inspectCity}/>{/key}
        {:else if panel === 'bank'}
          {#key read?.worldEpoch}<BankCounter bind:this={bankCounter} {model} {view}/>{/key}
        {:else if panel === 'bankbook'}
          <Bankbook {view} oncounter={source=>openPanel('bank',source)}/>
        {:else if panel === 'shares'}
          {#key read?.worldEpoch}<StockPanels bind:this={stockPanels} {model} {view}/>{/key}
        {:else if panel === 'session'}
          {#if view.connection !== 'ready'}<p>{text[view.connection]}</p>{/if}
          {#if view.participants}
            <h3>{text.sessionPlayers.replace('{count}', String(view.participants.length))}</h3>
            <ul class="participant-list" data-testid="session-participants">
              {#each view.participants as participant (participant.participantId)}
                {@const self = participant.participantId === view.participantId}
                <li data-participant-id={participant.participantId} data-role={participant.role} class:self>
                  <span class="participant-name">{participantLabel(participant.participantId, text.localParticipant)}{#if self}<span class="participant-you">{text.participantYou}</span>{/if}</span>
                  <span class="participant-role">{text[participant.role]}</span>
                </li>
              {/each}
            </ul>
          {/if}
          <div class="form-actions"><button disabled={saveBusy || view.pending} onclick={() => request(model.reconnect)}>{text.reconnect}</button><button disabled={saveBusy} onclick={leave}>{text.leaveGame}</button></div>
        {/if}
      </PanelFrame>{/key}
    {/if}
  </main>
  {#if legacyReport}
    <DecisionModal title={text.legacyReportTitle} oncancel={() => { legacyReport = undefined; }} wide>
      <textarea class="legacy-report" readonly aria-label={text.legacyReportTitle} value={legacyReport} onfocus={event => event.currentTarget.select()}></textarea>
      {#snippet actions()}<button onclick={() => { legacyReport = undefined; }}>{text.close}</button>{/snippet}
    </DecisionModal>
  {/if}
  {#if live && navigation}
    <DecisionModal leftAligned={fleetDirty} title={text[stadiumDirty?'stadiumDirtyTitle':'stockDirtyTitle']} oncancel={() => { navigation = undefined; }}>
      <p>{text[stadiumDirty?'stadiumDirtyHint':'stockDirtyHint']}</p><p>{stadiumDirty?stadiumDraft:fleetDraft}</p>
      {#snippet actions()}
        <button class="primary" disabled={stadiumDirty?!stadiumCanApply:!fleetCanApply} onclick={() => resolveDraft(true)}>{text[stadiumDirty?'stadiumOk':'rename']}</button>
        <button disabled={view.pending} onclick={() => resolveDraft(false)}>{text.discard}</button>
        <button onclick={() => { navigation = undefined; }}>{text.keepEditing}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  {#if !live}<SessionGate {model} {view} renderFailed={renderState === 'failed'} onleave={leaveNow} soundOn={soundAvailable && soundPreferences.effects} {soundAvailable} onsound={setSoundEffects} musicOn={music.available && connectionMusicOn} musicAvailable={music.available} onmusic={setConnectionMusic} {scheme} onscheme={value => { scheme = value; }}/>{/if}
  {#if live && view.worldLoading}<WorldLoading loading={view.worldLoading} {text} owner={view.role === 'owner'}/>{/if}
  {#if gameOverShown}<GameOverDialog {text} owner={view.role === 'owner'} onload={() => replaceAfterGameOver('saves')} onnew={() => replaceAfterGameOver('newWorld')} onleave={leaveNow}/>{/if}
  {#if errorReportOpen}<ErrorDetails report={errorReportText} {text} onclose={() => { errorReportOpen = undefined; const origin = errorReportOrigin; errorReportOrigin = undefined; if (origin?.isConnected) void tick().then(() => origin.focus({ preventScroll: true })); }}/>{/if}
  {#if live && infoDialog === 'plugins'}<InstalledContent locale={view.locale} packs={enabledPacks} onclose={() => { infoDialog = undefined; }}/>{/if}
  {#if live && infoDialog === 'world-info'}<WorldInfoDialog {model} {view} onclose={() => { infoDialog = undefined; }}/>{/if}
  {#if live && infoDialog === 'manual'}<ManualDialog locale={view.locale} src={manualStart} onclose={() => { infoDialog = undefined; }}/>{/if}
  {#if live && infoDialog === 'about'}<AboutDialog locale={view.locale} onclose={() => { infoDialog = undefined; }} identity={{ app: appName, build: buildIdentity, protocol: protocolVersion, saveFormat: saveFormatVersion,
    world: true, ruleset: read?.ruleset, contentVersion: read?.contentVersion }}/>{/if}
  {#if live}<p id="mutation-help" class="sr-only">{reference ? worldHint : text.observerHint}</p><p class="command-feedback sr-only" data-feedback={view.feedback} class:error={announcement?.kind === 'error'} data-error-cue={text.messageErrorPrefix} role="status" aria-live="polite" aria-atomic="true">{announcement ? announcement.text(text, view.locale) : view.feedback === 'waiting' ? text.waiting : ''}</p>
    <section class="bankruptcy-notices" aria-label={text.economyNotices} aria-live="polite" data-testid="bankruptcy-notices">
      {#each visibleBoxes(messageState) as box (box.id)}<p class="bankruptcy-notice message-box" role="alert" data-testid="message-box" data-source={box.source}><span class="message-icon" aria-hidden="true"></span><span><span class="sr-only">{text.messageErrorPrefix}</span>{box.text(text, view.locale)}</span>{#if box.details !== undefined}<button type="button" onclick={event => openErrorReport(event.currentTarget, { message: box.text(text, view.locale), details: box.details })}>{text.messageDetails}</button>{/if}<button type="button" aria-label={text.messageDismiss} onclick={() => { messageState = dismissMessage(messageState, box.id); }}>{text.messageOk}</button></p>{/each}
      {#each bankruptcyNotices as notice (notice.id)}<p class="bankruptcy-notice" data-sequence={notice.rescue.sequence}><span>{rescueNoticeText(notice.rescue,text,view.locale)}</span><button type="button" aria-label={text.bankruptcyDismiss} onclick={() => { bankruptcyNotices = bankruptcyNotices.filter(n => n.id !== notice.id); }}>×</button></p>{/each}
      {#each newsNotices as notice (notice.id)}<p class="bankruptcy-notice news-notice" data-testid="shares-news-notice" data-sequence={notice.entry.sequence} data-event={notice.entry.event}><span>{text.sharesNewsNotice.replace('{text}',newsLines(notice.entry,view.locale).join(' / '))}</span><button type="button" aria-label={text.bankruptcyDismiss} onclick={() => { newsNotices = newsNotices.filter(n => n.id !== notice.id); }}>×</button></p>{/each}
      {#each loanNotices as notice (notice.id)}<p class="bankruptcy-notice bank-notice" data-testid="bank-notice" data-due={notice.due}><span>{text.bankLoanWarning.replace('{date}',formatBankDate(notice.due))}</span><button type="button" aria-label={text.bankruptcyDismiss} onclick={() => { loanNotices = loanNotices.filter(n => n.id !== notice.id); }}>×</button></p>{/each}
    </section>{/if}
</div>
