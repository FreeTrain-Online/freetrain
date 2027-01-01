<script lang="ts">
 import LandControls from './LandControls.svelte';
 import {alignFenceEnd,fencePointerSide} from './lib/fence-edit.ts';
 import FixedCityControls from './FixedCityControls.svelte';
 import type {CityPointerTarget} from './lib/fixed-city-edit.ts';
  import {initialStationLabels,persistStationLabels} from './lib/station-labels.ts';
  import {labelFont,labelSizeRange,validLabelSize} from './lib/name-labels.ts';
  import {loadRailwayDisplay,saveRailwayDisplay} from './lib/railway-display.ts';
  import {parseWeatherPreview,resolveWeatherKind} from './lib/weather-overlay.ts';
  import {preferenceWriteFailed,recordPreferenceWrite} from './lib/preference-storage.svelte.ts';
  import {trainLocation,initialTrainLabels,persistTrainLabels} from './lib/train-information.ts';
  import { pickRailwayLocation } from './lib/railway-renderer.ts';
  import { createTerrainPainter, type PaintState, type PaintTarget } from './lib/terrain-painter.ts';
  import { isReferenceWorld, isTerrainWorld, isMixedWorld } from './lib/world-identity.ts';
  import { pickTerrainStrategy, pickTerrainIntersection } from './lib/terrain-edit.ts';
  import { dayNightChoices, dayNightLabelKeys, seasonChoices, seasonLabelKeys, latchSeason, loadAppearanceChoice, neutralAppearance, resolveAppearance, saveAppearanceChoice, type Appearance, type AppearanceChoice, type SeasonLatch } from './lib/appearance.ts';
  import { compactPlacement, placesObjects } from './lib/compact-placement.svelte.ts';
  import { showAppearance } from './lib/shown-appearance.svelte.ts';
  import { toolbar } from './lib/toolbar.ts';
  import { primaryAction } from './lib/primary-action.ts';
  import { onMount, untrack, tick } from 'svelte';
  import type { MapDrawObservation } from './lib/test-observation.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  import { messages, interpolate } from './lib/localization.ts';
  import { FrameMeter, type FrameStats } from './lib/frame-meter.ts';
  import { MapRenderer, type Selection } from './lib/map-renderer.ts';
  import { motionInterruptionMs } from './lib/train-motion.ts';
  import { landValueOverlay, type LandValueOverlay } from './lib/land-value-map.ts';
  import { pinch, same, tileAt, zoomAt, type Camera } from './lib/map-display.ts';
  import { createWheelClassifier } from './lib/map-input.ts';
  import { formatHeightCut, heightCutLabel, mapStepKey, heightCutWheelStep, loadMapViewOptions, panAccel, panStep, saveMapViewOptions, stepHeightCut, weatherEffectsChoices, weatherEffectsLabelKeys } from './lib/map-view-options.ts';
  import { snap } from './lib/map-geometry.ts';
  import { homeLocation, mapSpace } from './lib/map-space.ts';
  import { localSpatialPreview, matchesSpatialPreview } from './lib/spatial-preview.ts';
  import type { Position, Track, SpatialPreview } from './generated/contracts.ts';
  import { demoCameraAt, demoFallbackMap, loadDemoBackdrop, type DemoBackdrop } from './lib/demo-backdrop.ts';
  import { roadAccessories } from './lib/road-accessories.ts';
  import { tools, toolStrip, fleetStrip, activeStripItem, toolAvailability, type FleetTab, type StripButton, type StripItem, type Tool, type Panel, type ToolEntry } from './lib/game-ui.ts';
  import StationControls from './StationControls.svelte';
  import SlopeControls from './SlopeControls.svelte';
  import type { SlopePreview } from './generated/contracts.ts';
  import TrackControls from './TrackControls.svelte';
  import RemoveControls from './RemoveControls.svelte';
  import type { RailwayPreview } from './generated/contracts.ts';
  import CornerTerrainControls from './CornerTerrainControls.svelte';
  import RailToolIcon from './RailToolIcon.svelte';
  import ToolIcon, { isToolIconName } from './ToolIcon.svelte';
  import PanelFrame from './PanelFrame.svelte';
  import MapOverview from './MapOverview.svelte';
  import TrainStrip from './TrainStrip.svelte';
  import { signalOverlay, type SignalLinkDraft } from './lib/train-signals.ts';
  import { loadTrainStripPreference, saveTrainStripPreference, trainStripGroups } from './lib/train-strip.ts';
  import { centreOn, loadOverviewPreference, saveOverviewPreference, type OverviewPlan } from './lib/map-overview.ts';
  let { followingTrainId=$bindable(), model, view, live, smoothTrains, panel, inputSuspended, tool = $bindable('inspect'), renderState = $bindable('loading'), selection, deploymentPicking=false,ondeploymentpick,ondeploymenthover,placementOutline,junctionArrows,ondiagrampick,directionTrainId,landProbe=false,landProbeAt,onlandprobe,onsecondary, ontool, onselect, onclose, onclock, oncatalog, onpassage, onfleet, ontraininformation, fleetTab, appearanceChoice = $bindable(loadAppearanceChoice()), ticker }:
    {followingTrainId?:string; model: ShellModel; view: ShellState; live: boolean; smoothTrains: boolean; panel?: Panel; inputSuspended: boolean; tool?: Tool; renderState?: 'loading' | 'ready' | 'failed'; selection?: Selection;deploymentPicking?:boolean;ondeploymentpick:(p:Position|undefined,trainId?:string)=>void;/** The rail or ground under a mouse while deploymentPicking; undefined off the map. */ondeploymenthover?:(p?:Position)=>void;placementOutline?:import('./lib/map-renderer.ts').PlacementOutline;/** A diagram is being set up on the map (TATModalController): its default routes, and where a click goes. */junctionArrows?:readonly import('./lib/diagram-map.ts').JunctionArrow[];ondiagrampick?:(picked:Selection|undefined,location:Position|undefined)=>void;/** The placed train whose direction the white arrow shows. */directionTrainId?:string;
    /** P9-12: the Land value inspection panel (LandValueInspector) is open; hover, click or tap reports the pointed ground. */
    landProbe?:boolean;onlandprobe?:(p:Position)=>void;
    /** The ground last reported to the Land value inspection panel, outlined on its heatmap. */
    landProbeAt?:Position;
    /** P9-12: a right click in Inspect (MapView → Voxel.onRightClick). */
    onsecondary?:(selection:Selection|undefined)=>void; ontool:(tool:Tool,entry?:ToolEntry,toggle?:boolean)=>void; onselect: (selection: Selection | undefined) => void; onclose: () => void; oncatalog: (category: import('./lib/building-catalog.ts').CatalogCategory) => void; onpassage: () => void; onfleet: (tab: FleetTab, source: HTMLButtonElement) => void; ontraininformation: (id: string, source: HTMLElement) => void; fleetTab?: FleetTab; appearanceChoice?: AppearanceChoice; onclock: (kind: 'run' | 'pause' | 'step') => void;
    /** P9-08 news ticker (OWNER-NEWS-TICKER-2026-12-08), drawn first in the map controls so it floats to their left. */
    ticker?: import('svelte').Snippet } = $props();
  const text = $derived(messages[view.locale]);
  const liveScene = $derived((view.connection === 'ready' || view.connection === 'loading' && view.connectionStage === 'synchronizing') && !!view.read && !view.leaving && !view.signedOut);
  let canvas: HTMLCanvasElement;
  // WebGL2 paints the map on a canvas of its own. ?renderer=canvas2d asks for the Canvas 2D fallback.
  const webgl = new URLSearchParams(location.search).get('renderer') !== 'canvas2d';
  const weatherPreview = parseWeatherPreview();
  const weatherKind = $derived(resolveWeatherKind(view.read?.mixed?.weather, weatherPreview));
  let glCanvas = $state<HTMLCanvasElement>();
  let demoBackdrop = $state.raw<DemoBackdrop | null>(null);
  let demoOpacity = $state(1);
  let renderer: MapRenderer | undefined;
  const space = $derived(mapSpace(view.read?.map ?? demoBackdrop?.read.map ?? demoFallbackMap));
  let camera: Camera = { x: 0, y: 0, zoom: 1 };
  let toolActivation = 0;
  let narrowRailOffset=0;
  let zoomPercent = $state(100);
  let width = 0, height = 0, dirty = true, lastDpr = 0;
  let level = $state(1), heightCut = $state(15);
  let shape = $state<Track['shape']>('buffer');
  // P9-14: ConfigDialog's names, fonts and poles are local per browser with the source defaults (name-labels.ts,
  // railway-display.ts); a refused write is reported in the Display panel (preference-storage.svelte.ts).
  let stationLabels=$state(initialStationLabels());
  $effect(()=>{recordPreferenceWrite('station-labels','view',persistStationLabels({...stationLabels}));});
  let trainLabels=$state(initialTrainLabels());
  $effect(()=>{recordPreferenceWrite('train-labels','view',persistTrainLabels({...trainLabels}));});
  let railwayDisplay=$state(loadRailwayDisplay());
  $effect(()=>{recordPreferenceWrite('railway-display','view',saveRailwayDisplay({...railwayDisplay}));});
  // P9-06 (P9-D009): local per-browser hideTrees, default off; never world state. ExAV's drawBoundingBox
  // (描画範囲を表示(デバッグ)) is not ported (owner direction 14 December 2026, P9-06-A07).
  // ExAV's "樹木の描画を省略" (hide trees) is presented inverted, as a "Show trees" switch checked by default
  // (owner request); the stored and rendered flag stays hideTrees.
  let mapViewOptions=$state(loadMapViewOptions());
  // Port addition: the developer frame meter (Display panel). Updated once per meter window, not every frame.
  const frameMeter=new FrameMeter();
  let frameStats=$state<FrameStats>();
  $effect(()=>{recordPreferenceWrite('map-view','view',saveMapViewOptions({...mapViewOptions}));});
  // P9-07 minimap (P9-D002): the View switch is local per browser, default on. The minimap itself
  // collapses from the map navigation; it starts open on wide screens and behind its button on narrow ones.
  let overviewPreference=$state(loadOverviewPreference());
  $effect(()=>{recordPreferenceWrite('minimap','view',saveOverviewPreference({...overviewPreference}));});
  // STRETCH-TRAIN-STRIP: the strip shares the minimap's window and collapses with it. The choice
  // names its world, and is read through the live fleet, so a sold train or another world leaves none behind.
  let trainStripPreference=$state(loadTrainStripPreference());
  $effect(()=>{recordPreferenceWrite('train-strip','view',saveTrainStripPreference({...trainStripPreference}));});
  let stripChoice=$state<{epoch:string;id:string}>();
  const stripFleet=$derived(view.read?.mixed?.fleet);
  const stripGroups=$derived.by(()=>{void stripFleet;const rootLabel=text.groupRoot;return untrack(()=>view.read?trainStripGroups(view.read,rootLabel):[]);});
  const stripTrain=$derived(stripChoice&&stripChoice.epoch===view.read?.worldEpoch&&stripFleet?.trains.some(t=>t.id===stripChoice!.id)?stripChoice.id:undefined);
  const stripShown=$derived(trainStripPreference.visible&&stripGroups.length>0);
  function followFromStrip(id:string|undefined){if(!live||inputSuspended)return;followingTrainId=id;if(id)focusTrain(id);}
  let overviewOpen=$state<boolean>();
  let overview=$state<MapOverview>();
  $effect(()=>{void overview;dirty=true;});
  // Centring from the minimap is a user pan: it ends any train following, as a drag does.
  function centreOverview(point:{u:number;v:number},plan:OverviewPlan){
    if(!live||inputSuspended)return;
    cancelGesture();followingTrainId=undefined;
    camera=centreOn(plan,point,camera,width,height,visibleCenter());dirty=true;
  }
  function visibleWorldCentre(){const c=visibleCenter();return {x:camera.x+(c.x-width/2)/camera.zoom,y:camera.y+(c.y-height/2)/camera.zoom};}
  const cutLevels=$derived(view.read?.map.levels??demoBackdrop?.read.map.levels??demoFallbackMap.levels);
  // HeightCutMenuItem labels: なし (no cut) at the top level, 地表 at the water level, else relative to it.
  const heightCutText=(z:number)=>formatHeightCut(heightCutLabel(z,cutLevels,view.read?.terrain?.waterLevel??0),text);
  function changeHeightCut(step:number){const next=stepHeightCut(heightCut,step,cutLevels);if(next!==heightCut)heightCut=next;}
  // Port addition: the navigation's circled-digit button opens a vertical copy of the Display panel's slider.
  let heightCutOpen=$state(false);
  let heightCutControl=$state<HTMLElement>();
  $effect(()=>{if(!view.read||!live)heightCutOpen=false;});
  function dismissHeightCut(event:PointerEvent){if(heightCutOpen&&!heightCutControl?.contains(event.target as Node))heightCutOpen=false;}
  // P9-05 appearance (P9-D003): local per-browser choices over the shared clock.
  $effect(() => { recordPreferenceWrite('appearance', 'view', saveAppearanceChoice({ ...appearanceChoice })); });
  let seasonLatch: SeasonLatch | undefined;
  const appearance = $derived.by((): Appearance => {
    const read = view.read;
    if (!liveScene || !read) return neutralAppearance;
    const choice = { ...appearanceChoice };
    seasonLatch = latchSeason(untrack(() => seasonLatch), read.worldEpoch, read.tick, choice);
    return resolveAppearance(choice, read.tick, seasonLatch);
  });
  const night = $derived(appearance.night), season = $derived(appearance.season);
  $effect(() => { showAppearance({ season, night }); });
  let preview = $state<Position>(), selectedPosition = $state<Position>();
  // Land value inspection heatmap. The value field changes at each heat diffusion step
  // (CityHeat timer) and with station passenger deposits in between: refetch at once when
  // the timer moves, otherwise at most every 10 s while the world changes.
  let landValues=$state<LandValueOverlay>();
  let landFetch:{epoch:string;heatDue:string|null;revision:string;at:number;controller?:AbortController}|undefined;
  function stopLandValues(){landFetch?.controller?.abort();landFetch=undefined;if(landValues){landValues=undefined;dirty=true;}}
  $effect(()=>{
    const read=view.read;
    if(!landProbe||!liveScene||!read?.mixed||view.connection!=='ready'){untrack(stopLandValues);return;}
    const epoch=read.worldEpoch,heatDue=read.mixed.city?.heatCallback?.dueMinute??null,revision=read.revision;
    untrack(()=>{
      const now=performance.now(),last=landFetch;
      if(last&&last.epoch!==epoch){stopLandValues();}
      else if(last&&(last.controller||last.heatDue===heatDue&&(last.revision===revision||now-last.at<10000)))return;
      const controller=new AbortController(),request:NonNullable<typeof landFetch>={epoch,heatDue,revision,at:now,controller};landFetch=request;
      void model.landValueMap({expectedWorldEpoch:epoch},controller.signal).then(map=>{
        if(landFetch!==request)return;
        request.controller=undefined;
        const next=landValueOverlay(map,landValues);if(next!==landValues){landValues=next;dirty=true;}
      }).catch(()=>{if(landFetch===request)request.controller=undefined;});
    });
  });
  let railControls=$state<{cancelDraft:()=>boolean;usesAutomaticPick:()=>boolean;isRemoving?:()=>boolean;usesSlopePick?:()=>boolean;pickPosition?:(p:Position,append?:boolean,mouse?:boolean)=>void;hoverPosition?:(at?:()=>Position|undefined)=>void;hoverPlacement?:(p?:Position)=>void;placeAt?:(p:Position)=>boolean;linkSignal?:(p:Position)=>void}>();
  let landControls=$state<LandControls>(),landPicked=$state<{position:Position;side?:number}>(),landPreview=$state<import('./generated/contracts.ts').LandPreview>();
  let cityControls=$state<FixedCityControls>(),cityPicked=$state<Position>(),cityPreview=$state<import('./generated/contracts.ts').FixedCityPreview>();
  export async function removeCity(position:Position){if(tool!=='remove')activateTool('remove');await tick();removePicked={...position};}
  let stationControls=$state<StationControls>(),stationPicked=$state<Position>(),stationPreview=$state<import('./generated/contracts.ts').StationBuildingPreview>(),platformPreview=$state<import('./lib/wide-platform-edit.ts').StationAccessoryPreview>();
  export async function selectStationBuilding(){await tick();stationControls?.selectBuilding();}
  export async function removeStation(position:Position){if(tool!=='remove')activateTool('remove');await tick();removePicked={...position};}
  let removeControls=$state<{cancelDraft:()=>boolean;pickMode:()=> 'object'|'auto'|'level';hoverPlacement:(target?:Selection|Position)=>void;placeAt:(target:Selection|Position)=>boolean}>(),removePicked=$state<Selection|Position>();
  let removeLevel=$state(1),removalPath=$state<Position[]>([]);
  let railPicked=$state<Position>(),railPreview=$state<RailwayPreview>(),slopePreview=$state<SlopePreview>();
  let signalLinkDraft=$state.raw<SignalLinkDraft>();
  let railPoints=$state<Position[]>([]),railLevel=$state(1);
  const signals=$derived(signalOverlay(view.read,live&&tool==='signal'&&!panel,selection?.kind==='railway'?selection.position:undefined,signalLinkDraft));
  let cornerControls=$state<{cancelDraft:()=>boolean;cancelHold:()=>void;enter:(scope:'paint'|'rectangle'|'terrace')=>void;hoverPlacement:(target?:CornerTarget)=>void;placeAt:(target:CornerTarget)=>boolean}>();
  let rectangleMode=false;
  let cornerSelection=$state<Position>();
  let brushSize=$state(1),brushHover=$state<Position>();
  const terrainBrush=$derived.by(()=>{const position=brushHover??cornerSelection;return tool==='terrain'&&!panel&&paintingMode()&&position?{position,size:brushSize}:undefined;});
  let terrainStrategy=$state<string>();
  let paintState=$state<PaintState>({active:false,completed:0,status:'idle'});
  const painter=createTerrainPainter({get state(){return model.state;},previewCorner:(q,s)=>model.previewCorner(q,s),send:p=>model.send(p)},state=>{paintState=state;});
  const paintingMode=()=>terrainStrategy==='paintRaise'||terrainStrategy==='paintLower';
  let rectangleEnd=$state<Position>();
  let terrainSites=$state<{position:Position;skipped:boolean}[]>();
  let cornerGeneration=$state(0);
  type CornerTarget={position:Position;offsetX:number|null;offsetY:number|null;reverse:boolean;append?:boolean;painting?:boolean;soft?:boolean;place?:boolean};
  let cornerPicked=$state<CornerTarget>();
  let rawPosition:Position|undefined;
  let anchor=$state<Position>();
  let snapMode=$state<0|4|8>(0);
  let geometry=$state<SpatialPreview>();
  let geometryStatus=$state<'idle'|'checking'|'ready'|'failed'>('idle');
  let previewRequest:AbortController|undefined;
  let draftVersion = 0;
  let targetRevision = $state<string>();
  let uncertain = $state(false);
  let narrow = $state(false);
  const overviewExpanded=$derived(overviewOpen??!narrow);
  let epoch: string | undefined, mapSize: string | undefined;
  // moved: a pan has happened during this press; panned: the pointer is now beyond the pan threshold.
  let drag: { x: number; y: number; camera: Camera; moved: boolean; panned: boolean; accel: number; panOnly: boolean; paint: boolean; pointerId: number; touch?: { x: number; y: number } } | undefined;
  // Two fingers on the map, at their latest points. It replaces the first finger's drag.
  interface Pinch { ids: [number, number]; at: [{ x: number; y: number }, { x: number; y: number }] }
  let pinching: Pinch | undefined;
  const terrain = $derived(!!view.read && (isTerrainWorld(view.read) || isMixedWorld(view.read)));
  const railway = $derived(terrain || !!view.read && isMixedWorld(view.read));
  const reference = $derived(isReferenceWorld(view.read) || terrain || !!view.read && isMixedWorld(view.read));
  const worldHint = $derived(view.read && isMixedWorld(view.read) ? text.mixedWorldHint : terrain ? text.terrainWorldHint : text.referenceWorldHint);
  // Keep interaction resets tied to role changes, rather than every new view snapshot.
  const observer = $derived(view.role === 'observer');
  const blocked = $derived(view.pending || !live || observer);
  const selectedTrain = $derived(selection?.kind === 'train' ? view.read?.trains.find(t=>t.id===selection.id)??view.read?.mixed?.fleet?.trains.find(t=>t.id===selection.id) : undefined);
  const shapes: Exclude<Track['shape'], `normal${number}`>[] = ['buffer', 'eastWest', 'northSouth', 'curveSE', 'curveSW', 'curveNE', 'curveNW', 'junctionE'];
  let paintDelay:ReturnType<typeof setTimeout>|undefined;
  function cancelGesture() {
    clearTimeout(paintDelay);paintDelay=undefined;
    untrack(()=>cornerControls?.cancelHold());
    if(painter.state.active)painter.stop();
    if (drag && canvas.hasPointerCapture(drag.pointerId)) canvas.releasePointerCapture(drag.pointerId);
    drag = undefined;
    for (const id of pinching?.ids ?? []) if (canvas.hasPointerCapture(id)) canvas.releasePointerCapture(id);
    pinching = undefined;
  }
  // Losing one pointer ends the gesture it belongs to. A finger lifted from a pinch reports its lost
  // capture after the other finger has taken over the drag, which must go on.
  function lostPointer(event: PointerEvent) {
    if (pinching ? !pinching.ids.includes(event.pointerId) : drag && drag.pointerId !== event.pointerId) return;
    cancelGesture();
  }
  function clearTarget() { draftVersion++; previewRequest?.abort(); previewRequest=undefined;geometry=undefined;geometryStatus='idle';rawPosition=undefined;targetRevision=undefined;selectedPosition=undefined;preview=undefined;uncertain=false;dirty=true; }
  function cancelDraft() { untrack(()=>{landControls?.cancelDraft();landPicked=undefined;landPreview=undefined;cityControls?.cancelDraft();cityPicked=undefined;cityPreview=undefined;railControls?.cancelDraft();removeControls?.cancelDraft();stationControls?.cancelDraft();});stationPicked=undefined;stationPreview=undefined;platformPreview=undefined;removePicked=undefined;removalPath=[];railPicked=undefined;railPreview=undefined;slopePreview=undefined;railPoints=[];rectangleMode=false;terrainStrategy=undefined;rectangleEnd=undefined;terrainSites=undefined;untrack(()=>cornerGeneration++);cornerPicked=undefined;cornerSelection=undefined;clearTarget();anchor=undefined;snapMode=0; }
  async function chooseTarget(raw:Position) {
    clearTarget();rawPosition={...raw};
    const read=view.read;if(!read)return;
    const version=draftVersion;
    const query={expectedWorldEpoch:read.worldEpoch,position:{...raw},anchor:anchor?{...anchor}:null,snap:anchor?snapMode:0 as 0|4|8};
    try {
      const local=localSpatialPreview(read,query);
      selectedPosition=local.position;preview=selectedPosition;targetRevision=read.tracks.find(t=>same(t.position,local.position))?.revision;
      geometryStatus='checking';const request=previewRequest=new AbortController();dirty=true;
      const checked=await model.previewSpatial(query,request.signal);
      if(request.signal.aborted||version!==draftVersion||!live||view.read?.worldEpoch!==read.worldEpoch)return;
      if(!matchesSpatialPreview(local,checked))throw new Error('Spatial mismatch');
      geometry=checked;geometryStatus='ready';dirty=true;
    } catch { if(version===draftVersion){geometry=undefined;geometryStatus='failed';dirty=true;} }
  }
  function useAnchor() { if(selectedPosition&&geometry?.inside){const point={...selectedPosition};clearTarget();anchor=point;} }
  function changeSnap(value:string) { snapMode=Number(value) as 0|4|8; if(rawPosition)void chooseTarget({...rawPosition}); }
  export function departureVisible(position: Position) {
    if (!live || position.z > heightCut) return false;
    const p = space.center(position);
    const x = (p.x-camera.x)*camera.zoom+width/2, y = (p.y-camera.y)*camera.zoom+height/2;
    return x >= 0 && x < width && y >= 0 && y < height;
  }
  export function suspendInput() { cancelGesture(); }
  export function resetInteraction() { cancelGesture(); cancelDraft(); }
  export async function captureMap() {
    if (!live || !view.read || !renderer) throw new Error('Map unavailable');
    return await renderer.captureMap(view.read, {
      season, night, drawPoles: railwayDisplay.poles, drawSpeedLimits: railwayDisplay.speedLimits,
      hideTrees: mapViewOptions.hideTrees,
    }, mapViewOptions.showPassengers);
  }
  export function focusMap() { if (live) canvas.focus({ preventScroll: true }); }
  /** Closes the strip's open horizontal toolbar, if there is one. */
  export function closeStrip() { if(!stripOpen)return false; stripOpen=undefined; return true; }
  export function escape() {
    if(closeStrip())return;
    if(tool==='land'&&landControls?.cancelDraft()) {}
    else if(tool==='city'&&cityControls?.cancelDraft()) {}
    else if(tool==='station'&&stationControls?.cancelDraft()) { /* Clear the quote first. */ }
    else if(railway&&tool==='remove'&&removeControls?.cancelDraft()) { /* First Escape clears the object. */ }
    else if(railway&&(tool==='road'||tool==='build'||tool==='slope'||tool==='bridge'||tool==='girder'||tool==='tunnel'||tool==='speed'||tool==='stationary'||tool==='pole'||tool==='car'||tool==='accessory'||tool==='signal'||tool==='garage')&&railControls?.cancelDraft()) { /* First Escape clears the route. */ }
    else if(tool==='terrain'&&painter.state.active){painter.stop();}
    else if(tool==='terrain'&&cornerControls?.cancelDraft()) { /* First Escape clears the review. */ }
    else if (selectedPosition) cancelDraft();
    else if (compactPlacement.active) compactPlacement.stop();
    else if (tool !== 'inspect') activateTool('inspect');
    cancelGesture();
  }
  function key(event: KeyboardEvent, down: boolean) {
    if (!live || inputSuspended || event.isComposing || event.keyCode === 229 || event.target !== canvas) return;
    // P9-06 (P9-D008): Alt/Option with - / + / = steps the height cut; plain - / + / = zooms.
    const step = mapStepKey(event);
    if (step === 'cutDown' || step === 'cutUp') { event.preventDefault(); if (down) changeHeightCut(step === 'cutUp' ? 1 : -1); return; }
    if (down && (event.altKey || event.ctrlKey || event.metaKey)) return;
    if (event.code === 'Space') {
      event.preventDefault();
      if (down && !event.repeat) onclock(view.read?.paused ? 'run' : 'pause');
      return;
    }
    if (event.key.toLowerCase() === 'n' && view.read?.paused) {
      event.preventDefault();
      if (down && !event.repeat) onclock('step');
      return;
    }
    if (step) {
      event.preventDefault();
      if (down && !event.repeat) zoomStep(step === 'zoomIn' ? .25 : -.25);
      return;
    }
    if (tool === 'city' && !panel && !blocked) {
      const k = event.key.toLowerCase();
      if (k === 'q' || k === 'w') {
        if (!down) { event.preventDefault(); return; }
        if (!event.repeat && (k === 'q' ? cityControls?.rotateHalf() : cityControls?.flipHalf())) {
          event.preventDefault(); return;
        }
      }
    }
    const shortcut = tools.find(item=>item.shortcut.toLowerCase()===event.key.toLowerCase())?.id;
    if (shortcut) {
      event.preventDefault();
      if (down && !event.repeat && shortcut !== tool && availability(shortcut) === 'enabled') { stripOpen=undefined; ontool(shortcut); }
      return;
    }
  }
  export function availability(id: Tool) { return toolAvailability(id, { railway, terrain, reference, roadAccessories: roadAccessories.length > 0 }, blocked); }
  // Owner direction 29 December: a group's button opens its first task and a horizontal toolbar
  // of the group's tasks; choosing one, or working anywhere else, closes that toolbar.
  let stripOpen=$state<string>(),stripElement=$state<HTMLElement>(),flyout=$state<HTMLElement>(),flyoutAt=$state({x:0,y:0});
  const openGroup=$derived(live&&!panel?toolStrip.find(b=>b.id===stripOpen&&b.members.includes(tool)):undefined);
  // The Trains button's toolbar holds the pages of the Trains panel, so it stays open over that panel.
  const fleetId='fleet',fleetOpen=$derived(live&&panel==='fleet'&&stripOpen===fleetId);
  $effect(()=>{if(stripOpen&&!openGroup&&!fleetOpen)stripOpen=undefined;});
  const stripTarget=(button:StripButton)=>button.members.includes(tool)?tool:button.members[0];
  const currentItem=(button:StripButton)=>activeStripItem(button,tool,tool==='station'?stationControls?.page():tool==='land'?landControls?.editing():undefined);
  const stripLabel=(item:{id:string;label:StripItem['label']})=>reference&&item.id==='inspect'?text.referenceInspect:railway&&item.id==='build'?text.trackTask:reference&&item.id==='build'?text.spatialTarget:text[item.label];
  const groupButton=(id:string)=>stripElement?.querySelector<HTMLButtonElement>(`button[data-strip="${id}"]`);
  // The toolbar's first button lines up with the group's button, over the task card if need be: beside
  // the strip, or below it in a narrow layout, and never past the edge of the map.
  function placeFlyout(){
    const button=stripOpen&&groupButton(stripOpen);
    if(!button||!flyout||!stripElement)return;
    const stage=stripElement.getBoundingClientRect(),at=button.getBoundingClientRect(),inset=flyout.clientLeft+parseFloat(getComputedStyle(flyout).paddingLeft);
    const fit=(start:number,room:number)=>Math.max(0,Math.min(start-inset,room));
    flyoutAt={x:fit(at.left-stage.left,stage.width-flyout.offsetWidth),y:fit(at.top-stage.top,stage.height-flyout.offsetHeight)};
  }
  $effect(()=>{if((openGroup||fleetOpen)&&flyout)placeFlyout();});
  async function pressStrip(button:StripButton,event:MouseEvent){
    const items=button.items.filter(item=>availability(item.tool)!=='hidden'),active=button.members.includes(tool);
    if(items.length<2){stripOpen=undefined;ontool(stripTarget(button));return;}
    // The open group's button closes its task, as every strip button does.
    if(active&&openGroup?.id===button.id){stripOpen=undefined;ontool(tool);return;}
    if(!active)ontool(button.members[0],undefined,false);
    // A panel hides the task card, so the button brings the task back.
    else if(panel)ontool(tool,undefined,false);
    // An unsaved draft may still keep the previous task open.
    stripOpen=button.id;
    // Keyboard and assistive activation continue in the toolbar that opened.
    if(event.detail===0){await tick();flyout?.querySelector<HTMLButtonElement>('button[aria-pressed="true"]')?.focus();}
  }
  function chooseStripItem(button:StripButton,item:StripItem){
    const current=currentItem(button)?.id===item.id;
    stripOpen=undefined;
    if(current)focusMap();else ontool(item.tool,item.entry,false);
  }
  // The Trains button works like a group of tasks: it opens the first page and the toolbar, over an
  // open panel it brings the toolbar back, and with the toolbar open it closes the panel.
  async function pressFleet(event:MouseEvent){
    const button=event.currentTarget as HTMLButtonElement,page=fleetTab??fleetStrip[0].tab;
    if(fleetOpen){stripOpen=undefined;onfleet(page,button);return;}
    if(!fleetTab)onfleet(page,button);
    // An unsaved draft may still keep the panel closed.
    stripOpen=fleetId;
    if(event.detail===0){await tick();flyout?.querySelector<HTMLButtonElement>(`button[data-fleet-tab="${page}"]`)?.focus();}
  }
  function chooseFleetPage(page:FleetTab){
    stripOpen=undefined;
    // The work continues in the panel; closing it returns to the Trains button.
    document.querySelector<HTMLElement>('#primary-panel h2')?.focus({preventScroll:true});
    if(page!==fleetTab)onfleet(page,groupButton(fleetId)!);
  }
  function dismissStrip(event:PointerEvent){
    const target=event.target as Element;
    if(stripOpen&&!flyout?.contains(target)&&!target.closest?.('.tool-strip button[data-strip]'))stripOpen=undefined;
  }
  // A menu item always opens its task (no toggle back to Inspect) and may pick a
  // source mode; the toolbar button and letter shortcut toggle as before.
  // Open a source mode of the current task (a menu item or a catalog card, P9-03/P9-10).
  /** Opens the Signals task to link this pass-monitor signal to its points. */
  export function linkSignal(position: Position) { activateTool('signal', undefined, false); void tick().then(() => { if (tool === 'signal') railControls?.linkSignal?.(position); }); }
  export function enterEntry(entry: ToolEntry) {
    if (!live || tool !== entry.tool) return;
    if (entry.tool === 'station') stationControls?.enter(entry.tab);
    else if (entry.tool === 'land') landControls?.enter(entry.action);
    else cornerControls?.enter(entry.scope);
  }
  export function activateTool(next: Tool, entry?: ToolEntry, toggle = true) {
    if (!live || availability(next) !== 'enabled') return;
    canvas.dataset.toolActivation = String(++toolActivation);
    compactPlacement.stop();
    if(narrowRailOffset){camera={...camera,y:camera.y-narrowRailOffset};narrowRailOffset=0;dirty=true;}
    resetInteraction(); tool = toggle && next === tool && next !== 'inspect' ? 'inspect' : next;
    focusMap();
    if (entry && entry.tool === tool) void tick().then(() => enterEntry(entry));
    // A small world must remain reachable above the narrow tool sheet. Shift
    // only when opening the task; previews/confirmations preserve the camera.
    void tick().then(frameTask);
  }
  /** Moves the map above the open task card, once per task. A catalog over the whole map leaves a clear map behind it. */
  export function frameTask() {
    if(!live||!narrow||!railway||narrowRailOffset||!(tool==='land'||tool==='city'||tool==='station'||tool==='road'||tool==='build'||tool==='remove'||tool==='slope'||tool==='bridge'||tool==='girder'||tool==='tunnel'||tool==='speed'||tool==='stationary'||tool==='pole'||tool==='car'||tool==='accessory'||tool==='signal'||tool==='garage'))return;
    const card=document.querySelector('.track-task');
    if(!card?.getClientRects().length)return;
    const r=canvas.getBoundingClientRect(),top=card.getBoundingClientRect().top-r.top;
    narrowRailOffset=(height/2-Math.max(0,top)/2)/camera.zoom;
    camera={...camera,y:camera.y+narrowRailOffset};dirty=true;
  }
  function point(event: MouseEvent) { const r = canvas.getBoundingClientRect(); return { x: event.clientX - r.left, y: event.clientY - r.top }; }
  function move(event: PointerEvent) {
    if (!live || inputSuspended) return;
    const p = point(event);
    if (pinching) {
      const finger = pinching.ids.indexOf(event.pointerId);
      if (finger < 0) return;
      const from = pinching.at, to: typeof from = finger ? [from[0], p] : [p, from[1]];
      // Like the wheel, a pinch keeps following a train: the next frame centres it again.
      camera = pinch(camera, from, to, width, height); pinching.at = to; dirty = true;
      return;
    }
    if (drag?.touch && drag.pointerId === event.pointerId) drag.touch = p;
    if(drag?.paint){
      if(event.pointerId!==drag.pointerId)return;
      if(event.buttons!==1){cancelGesture();return;}
      const target=paintTarget(event);if(!target){cancelGesture();return;}
      if(Math.hypot(p.x-drag.x,p.y-drag.y)>3)drag.moved=true;
      if(drag.moved){
        clearTimeout(paintDelay);paintDelay=undefined;
        // A stroke begins at the pressed corner, however far the first move jumps.
        if(!painter.state.active)painter.start({...target,position:cornerSelection??target.position},terrainStrategy==='paintLower'?'lower':'raise',true,brushSize);
        painter.move(target);selectPaintTarget(target);
      }
      dirty=true;return;
    }
    if(tool==='terrain'&&paintingMode()&&!drag&&!panel){brushHover=event.pointerType==='mouse'?paintTarget(event)?.position:undefined;dirty=true;}
    if (drag) {
      // MapViewWindow.scrollByDrag: every button and tool pans beyond 5 px (P9-06).
      if (panDrag(drag, p)) { preview = undefined; return; }
      if (drag.moved) { dirty = true; return; }
    }
    // LandValueInspector.onMouseMove reports the ground under the pointer (GroundDisambiguator).
    if(landProbe&&!drag){const at=renderer?.pickLocation(p,{kind:'ground'});if(at)onlandprobe?.(at);}
    if(deploymentPicking&&event.pointerType==='mouse'&&!drag&&!blocked)ondeploymenthover?.(renderer?.pickLocation(p,{kind:'railOrGround'}));
    if(railway&&lineTool()&&!drag&&!panel&&!blocked)railControls?.hoverPosition?.(()=>railTarget(p));
    if(railway&&event.pointerType==='mouse'&&!drag&&!panel&&!blocked)placementControls()?.hoverPlacement(placementTarget(p,event));
    if (!railway && tool !== 'inspect' && tool !== 'terrain' && !panel && !view.pending && !uncertain) {
      const raw=tileAt(p,level,camera,width,height,space);
      preview=selectedPosition??(anchor?snap(raw,anchor,snapMode):raw);dirty=true;
    }
  }
  // Construction follows ExAV's controllers with a mouse: the ghost or removal
  // highlight follows the pointer and a left click builds or removes at once
  // (StructPlacementController, PlatformController, RailRoadController,
  // RectSelectorController, MountainController ...). Touch keeps tap, review
  // and Confirm, since it has no hover.
  // Each task decides whether it acts on click now (anchor set when needed):
  // when it does not, the click picks as for touch (lib/placement-hover.ts).
  type MousePlacement={hoverPlacement(target?:any):void;placeAt(target:any):boolean};
  const railTools=['road','car','accessory','build','slope','bridge','girder','tunnel','speed','stationary','pole','signal','garage'];
  // Two-point TrackControls tasks: the B end follows the pointer once A is set.
  const lineTool=()=>railTools.includes(tool)&&tool!=='slope'&&tool!=='car'&&tool!=='accessory';
  function placementControls():MousePlacement|undefined{
    if(tool==='city')return cityControls;
    if(tool==='station')return stationControls;
    if(tool==='land')return landControls;
    if(tool==='remove')return removeControls;
    if(tool==='terrain')return cornerControls;
    if(railTools.includes(tool))return railControls?.hoverPlacement&&railControls as MousePlacement;
  }
  function placementTarget(p:{x:number;y:number},event:PointerEvent){
    if(tool==='land')return landTarget(p);
    if(tool==='remove')return removeTarget(p);
    if(tool==='terrain')return cornerTarget(event);
    if(tool==='station')return stationTarget(p);
    if(railTools.includes(tool))return railTarget(p);
    return cityTarget(p);
  }
  function cityTarget(p:{x:number;y:number}):CityPointerTarget|undefined{
    const position=cityControls?.usesAutomaticPick()?renderer?.pickLocation(p,{kind:'ground'}):tileAt(p,railLevel,camera,width,height,space);
    if(!position)return;
    const projected=space.project(position);
    return {
      position,
      offset:{
        x:(p.x-width/2)/camera.zoom+camera.x-projected.x,
        y:(p.y-height/2)/camera.zoom+camera.y-projected.y,
      },
    };
  }
  function placeWithMouse(p:{x:number;y:number},event:PointerEvent){
    const controls=placementControls(),target=controls&&placementTarget(p,event);
    return !!target&&controls!.placeAt(target);
  }
  function stationTarget(p:{x:number;y:number}){
    const selected=stationControls?.isRemoving()?renderer?.pick(p,camera.zoom):undefined;
    return selected&&(selected.kind==='station'||selected.kind==='railway'&&selected.component==='platform')?{...selected.position}:stationControls?.usesAutomaticPick()?renderer?.pickLocation(p,stationControls?.pickPolicy()??{kind:'ground'}):tileAt(p,railLevel,camera,width,height,space);
  }
  function removeTarget(p:{x:number;y:number}){
    const pick=removeControls?.pickMode();
    return pick==='object'?renderer?.pick(p,camera.zoom):pick==='auto'?renderer?.pickLocation(p,{kind:'railOrGround'}):tileAt(p,removeLevel,camera,width,height,space);
  }
  function landTarget(p:{x:number;y:number}){
    const policy=landControls?.pickPolicy()??{kind:'ground'};
    const position=policy.kind==='sameLevel'?tileAt(p,policy.level,camera,width,height,space):renderer?.pickLocation(p,policy);
    if(!position)return;
    const anchor=landControls?.fenceAnchor();
    const aligned=anchor&&alignFenceEnd(anchor,position);
    const endpoint=aligned&&space.project(aligned);
    const side=anchor&&aligned&&endpoint?fencePointerSide(anchor,aligned,{
      x:Math.floor((p.x-width/2)/camera.zoom+camera.x-endpoint.x),
      y:Math.floor((p.y-height/2)/camera.zoom+camera.y-endpoint.y),
    }):undefined;
    return {position,side};
  }
  function railTarget(p:{x:number;y:number}){
    const normalStart=tool==='build'&&railControls?.usesAutomaticPick()&&view.read?.terrain;
    return normalStart?pickRailwayLocation(view.read!,{x:(p.x-width/2)/camera.zoom+camera.x,y:(p.y-height/2)/camera.zoom+camera.y},heightCut,{kind:'railOrGround'}):railControls?.usesAutomaticPick()?renderer?.pickLocation(p,{kind:tool==='slope'||tool==='speed'&&railControls?.usesSlopePick?.()?'slopeOrGround':tool==='speed'?'trafficOrGround':tool==='road'||tool==='car'?'roadOrGround':tool==='stationary'?(railControls?.isRemoving?.()?'stationaryOrGround':'ground'):'railOrGround'}):tileAt(p,railLevel,camera,width,height,space);
  }
  function paintTarget(event:PointerEvent):PaintTarget|undefined {
    const p=point(event),read=view.read;if(!read?.terrain||p.x<0||p.y<0||p.x>=width||p.y>=height)return;
    const world={x:(p.x-width/2)/camera.zoom+camera.x,y:(p.y-height/2)/camera.zoom+camera.y};
    const position=pickTerrainIntersection(read,world,heightCut);if(!position)return;
    return {position,offsetX:null,offsetY:null,reverse:event.shiftKey};
  }
  function selectPaintTarget(target:PaintTarget){
    cornerSelection=target.position;
    cornerPicked={...target,painting:true};
  }
  function cornerTarget(event:PointerEvent):CornerTarget|undefined{
    const p=point(event),read=view.read;if(!read?.terrain)return;
    const world={x:(p.x-width/2)/camera.zoom+camera.x,y:(p.y-height/2)/camera.zoom+camera.y};
    const intersection=paintingMode();
    const position=intersection?pickTerrainIntersection(read,world,heightCut):pickTerrainStrategy(read,world,heightCut,terrainStrategy);if(!position)return;
    const projected=space.project(position);
    return {position,offsetX:intersection?null:Math.max(0,Math.min(31,Math.floor(world.x-projected.x))),offsetY:intersection?null:Math.max(-32,Math.min(32,Math.floor(world.y-projected.y))),
      // Shift reverses a painted intersection, as it does a painting stroke (paintTarget).
      reverse:intersection?event.shiftKey:event.ctrlKey,soft:!intersection&&event.shiftKey};
  }
  // MountainController and TerraceController act on the clicked corner at once
  // (onClick): a mouse click applies a single-corner change; touch reviews it.
  function pickCorner(event:PointerEvent,append:boolean){
    const next=cornerTarget(event);if(!next)return;
    if(paintingMode())cornerSelection=next.position;
    cornerPicked={...next,append,place:event.pointerType==='mouse'};
  }
  // Pans while the truncated distance from the press exceeds 5 px, by the factor sampled at the press;
  // back within 5 px the view stays where the last pan left it (source scrollByDrag).
  function panDrag(state: NonNullable<typeof drag>, p: { x: number; y: number }) {
    const step = panStep(state, p, state.accel);
    state.panned = step.panned;
    if (!step.panned) return false;
    state.moved = true; followingTrainId = undefined;
    // P9-F008 corrected: ExAV also shifts 16 px left and 8 px up on every drag; the port follows the pointer only.
    camera = { ...state.camera, x: state.camera.x - step.dx / state.camera.zoom, y: state.camera.y - step.dy / state.camera.zoom };
    dirty = true; return true;
  }
  function down(event: PointerEvent) {
    if (!live || inputSuspended || event.button > 2) return;
    event.preventDefault(); focusMap();
    if (pinching) return;
    if (event.pointerType === 'touch' && drag?.touch && drag.pointerId !== event.pointerId) {
      // A second finger ends the first one's drag or painting stroke and starts a pinch in every tool.
      const next: Pinch = { ids: [drag.pointerId, event.pointerId], at: [drag.touch, point(event)] };
      cancelGesture(); pinching = next;
      for (const id of next.ids) canvas.setPointerCapture(id);
      return;
    }
    // OnMouseDown starts a drag for every button; Ctrl and Shift each double it (P9-06, MAN-W11).
    drag = { ...point(event), camera: { ...camera }, moved: false, panned: false, accel: panAccel(event), panOnly: event.button !== 0, paint: false, pointerId: event.pointerId, touch: event.pointerType === 'touch' ? point(event) : undefined };
    canvas.setPointerCapture(event.pointerId);
    if(event.button===0&&tool==='terrain'&&paintingMode()&&!blocked&&!panel){
      brushHover=undefined;
      drag.paint=true;const target=paintTarget(event);if(target){cornerSelection=target.position;dirty=true;paintDelay=setTimeout(()=>{paintDelay=undefined;selectPaintTarget(target);painter.start(target,terrainStrategy==='paintLower'?'lower':'raise',true,brushSize);},200);}return;
    }
  }
  function up(event: PointerEvent) {
    if (pinching) {
      const finger = pinching.ids.indexOf(event.pointerId);
      if (finger < 0) return;
      // The finger still down pans on from here; its release never clicks.
      const at = pinching.at[1 - finger], pointerId = pinching.ids[1 - finger]; pinching = undefined;
      drag = { ...at, camera: { ...camera }, moved: false, panned: false, accel: 1, panOnly: true, paint: false, pointerId, touch: at };
      return;
    }
    const was = drag,selectIntersection=was?.paint&&!was.moved&&paintDelay!==undefined;
    // OnMouseUp: a release that still pans moves the view and suppresses the click.
    const panned = !!was && !was.paint && live && !inputSuspended && was.pointerId === event.pointerId && panDrag(was, point(event));
    cancelGesture();
    if(selectIntersection&&!blocked&&!panel){pickCorner(event,false);return;}
    // P9-12: with no controller (Inspect), MapView sends a right click to the voxel's onRightClick; only
    // Station answers it (StationInformationWindow). The Land value inspection controller ignores it.
    if (live && !inputSuspended && was && was.pointerId === event.pointerId && !was.paint && !panned && event.button === 2
      && tool === 'inspect' && !landProbe && !deploymentPicking && !junctionArrows) { onsecondary?.(renderer?.pick(point(event), camera.zoom)); return; }
    if (!live || inputSuspended || !was || was.pointerId !== event.pointerId || was.paint || panned || was.panOnly || event.button !== 0) return;
    const p = point(event);
    // A click or tap reports the pointed ground too, so touch screens can inspect it (P9-12-A03).
    if (landProbe) { const at = renderer?.pickLocation(p, { kind: 'ground' }); if (at) onlandprobe?.(at); return; }
    // An observer can look at the settings, so this pick does not need the map to accept commands.
    if(junctionArrows){ondiagrampick?.(renderer?.pick(p,camera.zoom),renderer?.pickLocation(p,{kind:'railOrGround'}));return;}
    // Working on the map with a placement tool collapses its panels on a phone.
    if(railway&&placesObjects(tool)&&!deploymentPicking&&!blocked&&!panel)compactPlacement.start();
    if(deploymentPicking){
      if(blocked)return;
      const target=renderer?.pick(p,camera.zoom),location=renderer?.pickLocation(p,{kind:'railOrGround'});
      if(target||location)ondeploymentpick(location,target?.kind==='train'?target.id:undefined);
    }
    else if (tool === 'inspect') { onselect(renderer?.pick(p, camera.zoom)); }
    else if(tool==='terrain'&&!blocked&&!panel){if(!(event.pointerType==='mouse'&&placeWithMouse(p,event)))pickCorner(event,false);}
    else if(railway&&event.pointerType==='mouse'&&!blocked&&!panel&&placeWithMouse(p,event)){}
    else if(railway&&tool==='land'&&!blocked&&!panel){const target=landTarget(p);if(target)landPicked=target;}
    else if(railway&&tool==='city'&&!blocked&&!panel){cityPicked=cityControls?.usesAutomaticPick()?renderer?.pickLocation(p,{kind:'ground'}):tileAt(p,railLevel,camera,width,height,space);}
    else if(railway&&tool==='station'&&!blocked&&!panel)stationPicked=stationTarget(p);
    else if(railway&&tool==='remove'&&!blocked&&!panel){
      removePicked=removeTarget(p);
      if(!removePicked)removeControls?.cancelDraft();
    }
    else if(railway&&railTools.includes(tool)&&!blocked&&!panel){
      const picked=railTarget(p);
      // A mouse click on the B end builds or removes the quoted line at once.
      if(tool!=='slope'&&picked)railControls?.pickPosition?.(picked,event.shiftKey,event.pointerType==='mouse');else railPicked=picked;
    }
    else if (!blocked && !panel && !uncertain) { void chooseTarget(tileAt(p,level,camera,width,height,space)); }
    dirty = true;
  }
  async function commit() {
    if (blocked || panel || uncertain || !selectedPosition || !view.read || geometryStatus!=='ready'||!geometry?.inside||geometry.worldEpoch!==view.read.worldEpoch) return;
    const position = { ...selectedPosition }, submittedEpoch = epoch, submittedVersion = draftVersion;
    let accepted;
    if (tool === 'build') accepted = await model.send({ kind: 'buildTrack', position, shape });
    else if (tool === 'remove') {
      const track = view.read.tracks.find(t => same(t.position, position));
      if (track && track.revision === targetRevision) accepted = await model.send({ kind: 'removeTrack', position, expectedRevision: targetRevision! });
    }
    if (epoch !== submittedEpoch || draftVersion !== submittedVersion) return;
    if (accepted) cancelDraft();
    else if (view.feedback === 'unresolved') uncertain = true;
  }
  // The middle of the map area a panel leaves clear. Panels dock at either side, or across a narrow screen.
  function visibleCenter() {
    const r = canvas.getBoundingClientRect(), overlay = document.querySelector('.primary-panel')?.getBoundingClientRect();
    if (!overlay) return { x: width / 2, y: height / 2 };
    if (overlay.width >= r.width * .8) return { x: width / 2, y: Math.max(0, overlay.top - r.top) / 2 };
    const left = Math.max(0, overlay.left - r.left), right = Math.max(0, r.right - overlay.right);
    return { x: left > right ? left / 2 : width - right / 2, y: height / 2 };
  }
  export function zoom(factor: number) { if (!live) return;cancelGesture(); camera = zoomAt(camera, factor, visibleCenter(), width, height); dirty = true; }
  function zoomStep(delta: number) { zoom((camera.zoom + delta) / camera.zoom); }
  export function home() { zoom(1.5 / camera.zoom); }
  function frameWorld() {
    cancelGesture();
    narrowRailOffset=0;
    const read=view.read, location=homeLocation(read?.map??demoBackdrop?.read.map??demoFallbackMap);
    if(read?.terrain && (isTerrainWorld(read)||isMixedWorld(read))) {
      const h=Math.floor(read.map.width/2),v=Math.floor(read.map.height/2);
      location.z=Math.max(read.terrain.waterLevel,read.terrain.cells[v*read.map.width+h].ground);
    }
    camera = { ...space.center(location), zoom: Math.min(1.5, Math.max(.5, width / 850)) }; dirty = true;
  }
  function framePlatform(positions:Position[]) {
    if(!positions.length)return;
    const projected=positions.map(p=>space.center(p)),r=canvas.getBoundingClientRect(),overlay=document.querySelector('.station-task')?.getBoundingClientRect();
    const center=overlay ? overlay.width>=r.width*.8
      ? {x:width/2,y:Math.max(0,overlay.top-r.top)/2}
      : {x:(Math.max(0,overlay.right-r.left)+width)/2,y:height/2} : {x:width/2,y:height/2};
    const x=projected.reduce((n,p)=>n+p.x,0)/projected.length,y=projected.reduce((n,p)=>n+p.y,0)/projected.length;
    camera={...camera,x:x-(center.x-width/2)/camera.zoom,y:y-(center.y-height/2)/camera.zoom};
    heightCut=positions[0].z;dirty=true;
  }
  export function focusStation(id:string) {
    const station=view.read?.mixed?.stationGraph?.buildings.find(b=>b.id===id);
    if(!station||!live)return;
    const position=space.center(station.location),center=visibleCenter();
    followingTrainId=undefined;
    camera={...camera,x:position.x-(center.x-width/2)/camera.zoom,y:position.y-(center.y-height/2)/camera.zoom};
    heightCut=Math.max(heightCut,station.location.z);dirty=true;
  }
  // P8-10 MarketWindow 移動 (primaryMapView.moveTo(owner.locationClue)).
  export function focusCity(id:string) {
    const structure=view.read?.mixed?.city?.structures.find(s=>s.id===id);
    if(!structure||!live)return;
    const position=space.center(structure.location),center=visibleCenter();
    followingTrainId=undefined;
    camera={...camera,x:position.x-(center.x-width/2)/camera.zoom,y:position.y-(center.y-height/2)/camera.zoom};
    heightCut=Math.max(heightCut,structure.location.z);dirty=true;
  }
  export function focusTrain(id = selectedTrain?.id) {
    const location=trainLocation(view.read,id);
    if (location && id && live) {
      const position = renderer?.trainCenter(id)??space.center(location), center = visibleCenter();
      camera = { x: position.x - (center.x - width / 2) / camera.zoom, y: position.y - (center.y - height / 2) / camera.zoom, zoom: camera.zoom };
      dirty = true; focusMap();
    }
  }
  $effect(() => {
    const read = view.read;
    if (liveScene && read) {
      const size = `${read.map.width}x${read.map.height}`;
      if (epoch !== read.worldEpoch || mapSize !== size) {
        // The size differs in one epoch only after a page joined the stand-in of a game that then continued.
        // The loading screen covered it, so the panels stay open.
        if (epoch !== read.worldEpoch) renderState='loading';
        epoch = read.worldEpoch; mapSize = size; followingTrainId=undefined; heightCut=read.map.levels-1;railLevel=Math.min(railLevel,read.map.levels-1);removeLevel=Math.min(removeLevel,read.map.levels-1);resetInteraction(); compactPlacement.stop(); tool = 'inspect'; frameWorld();
      }
      demoOpacity = 1;
      renderer?.setRead(read); dirty = true;
    } else {
      // P9-07: a dropped connection pauses following; reconnecting to the same world resumes it while
      // the train is still placed. Leaving, signing out or a new world (epoch above) stops it.
      if(!view.read||view.leaving||view.signedOut)followingTrainId=undefined;
      resetInteraction(); tool = 'inspect';
      renderState = renderState === 'failed' ? 'failed' : 'loading';
      renderer?.setRead(demoBackdrop?.read);
      dirty = true;
      if (demoBackdrop) return;
      // Defer loading the demo backdrop during fast auto-join so authenticated startup pays zero cost.
      // On login, disconnect, or version mismatch screens, load immediately; during an active WebSocket
      // join/sync, skip loading the demo backdrop altogether.
      const immediate = view.connection !== 'loading' || view.signedOut || view.leaving;
      const slowBootstrap = view.connection === 'loading' && view.connectionStage === 'bootstrap';
      if (!immediate && !slowBootstrap) return;
      let cancelled = false;
      const start = () => {
        if (cancelled) return;
        void loadDemoBackdrop().then(loaded => {
          if (cancelled || !loaded) return;
          demoBackdrop = loaded;
          if (!liveScene) { renderer?.setRead(loaded.read); dirty = true; }
        });
      };
      if (immediate) { start(); return () => { cancelled = true; }; }
      const timer = setTimeout(start, 250);
      return () => { cancelled = true; clearTimeout(timer); };
    }
  });
  $effect(()=>{if(followingTrainId&&!trainLocation(view.read,followingTrainId))followingTrainId=undefined;});
  $effect(() => { if (inputSuspended) suspendInput(); });
  $effect(() => { if (observer || !live) resetInteraction(); });
  $effect(() => {
    if (selectedPosition && view.read?.tracks.find(t => same(t.position, selectedPosition!))?.revision !== targetRevision) cancelDraft();
  });
  $effect(() => { void panel; void level; void shape; cancelGesture(); cancelDraft(); });
  $effect(() => { void heightCut;cancelGesture(); });
  // Read each label property: bindings mutate the reactive objects in place.
  // Reading only their references misses visibility, font, size and color edits.
  $effect(() => { void {...stationLabels};void {...trainLabels};dirty = true; });
  $effect(() => { void followingTrainId;void panel;void directionTrainId;void placementOutline; void junctionArrows; void heightCut; void railwayDisplay.poles; void railwayDisplay.speedLimits; void mapViewOptions.hideTrees; void mapViewOptions.showPassengers; void mapViewOptions.weatherEffects; void weatherKind; void smoothTrains; void night; void season; void selection; void preview; void cornerSelection; void terrainBrush; void rectangleEnd; void terrainSites; void landPreview; void removalPath; void cityPreview; void stationPreview;void platformPreview;void railPreview; void slopePreview; void railPoints; void signals; void anchor; void tool; void landProbeAt; dirty = true; });
  onMount(() => {
    canvas.dataset.toolActivation = String(toolActivation);
    let active = true, frame = 0, readyDraw = false;
    const observedCanvas = canvas as HTMLCanvasElement & MapDrawObservation;
    const drawWaiters = new Set<{ resolve: () => void; reject: (error: Error) => void }>();
    observedCanvas.__freetrainWaitForDraw = async () => {
      await tick();
      if (!active) throw new Error('Map was destroyed before its draw');
      const bounds = canvas.getBoundingClientRect();
      if (!dirty && readyDraw && canvas.dataset.renderedReducedMotion === String(reduced.matches) && width === bounds.width && height === bounds.height) return;
      await new Promise<void>((resolve, reject) => drawWaiters.add({ resolve, reject }));
    };
    let resumeMotion=false,lastFrame:number|undefined;
    let demoTime=0,lastDemoTick:number|undefined,lastDemoPaint=-Infinity;
    const reduced=matchMedia('(prefers-reduced-motion: reduce)');
    const motion=()=>{lastDemoTick=undefined;renderer?.resetTrainMotion();dirty=true;};reduced.addEventListener('change',motion);
    const compact = matchMedia('(max-width: 639px)');
    const density = () => { narrow = compact.matches; }; density(); compact.addEventListener('change', density);
    const resize = new ResizeObserver(entries => { cancelGesture();width = entries[0].contentRect.width; height = entries[0].contentRect.height; dirty = true; }); resize.observe(canvas);
    renderer = new MapRenderer(canvas, () => { if (active) dirty = true; }, glCanvas);
    if (liveScene && view.read) { renderer.setRead(view.read); frameWorld(); }
    else if (demoBackdrop) renderer.setRead(demoBackdrop.read);
    dirty = true;
    const paint = (now:number) => {
      if (!active) return;
      // Refill once after a hidden page returns. A frame gap alone is one heavy
      // frame, or a covered window that does not report document.hidden. Its
      // confirmed route is still valid: play on. Window focus says nothing about
      // missed frames, because an unfocused window can stay visible.
      const missed=lastFrame===undefined?0:now-lastFrame;lastFrame=now;
      if(liveScene&&!document.hidden&&renderer) {
        if(resumeMotion){renderer.resumeTrainMotion(now);resumeMotion=false;dirty=true;}
        else if(missed>motionInterruptionMs){renderer.recoverTrainMotion(now,missed);dirty=true;}
      }
      const demo = !liveScene ? demoBackdrop : null;
      const animate = !!demo && !document.hidden && !reduced.matches;
      if (animate) {
        if (lastDemoTick !== undefined) demoTime += now - lastDemoTick;
        if (now - lastDemoPaint >= 1000 / 60) { dirty = true; lastDemoPaint = now; }
      }
      lastDemoTick = animate ? now : undefined;
      if (lastDpr !== devicePixelRatio) { lastDpr = devicePixelRatio; dirty = true; }
      const metering=mapViewOptions.frameRate&&liveScene&&!document.hidden;
      if(metering){const stats=frameMeter.frame(now);if(stats)frameStats=stats;}
      else if(frameStats){frameStats=undefined;frameMeter.reset();}
      if(followingTrainId&&live&&renderer&&trainLocation(view.read,followingTrainId)) {
        const position=renderer.trainCenter(followingTrainId,now)??space.center(trainLocation(view.read,followingTrainId)!);
        // The camera is the world point at the middle of the canvas, so this holds at any zoom. An open
        // panel does not shift it (owner direction 24 December).
        const {x,y}=position;
        if(camera.x!==x||camera.y!==y){camera={...camera,x,y};dirty=true;}
      }
      if (dirty && renderer && width && height && !document.hidden) {
        const drawStart=performance.now();
        try {
          let ready = false;
          if (liveScene) {
            ready = renderer.draw(camera, width, height, devicePixelRatio, { landValues:landProbe?landValues:undefined,landProbeAt,landPreview,cityPreview,stationPreview,platformPreview,stationLabels,trainLabels,smoothTrains:!reduced.matches&&live&&smoothTrains,motionTime:now,directionTrainId,placementOutline,junctionArrows,signalOverlay:signals,heightCut, level, drawPoles:railwayDisplay.poles, drawSpeedLimits:railwayDisplay.speedLimits, hideTrees:mapViewOptions.hideTrees, showPassengers:mapViewOptions.showPassengers, weather:weatherKind, weatherEffects:mapViewOptions.weatherEffects, reducedMotion:reduced.matches, night, season, selection, preview:cornerSelection?undefined:preview, terrainCorner:cornerSelection, terrainBrush, rectangleEnd, terrainSites, removalPath, railPreview, slopePreview, railPoints, anchor, shape, remove: tool === 'remove' });
          } else if (demo) {
            const effectiveTime = reduced.matches ? 0 : demoTime;
            const cam = demoCameraAt(demo.camera, demo.space, effectiveTime, width, height);
            demoOpacity = reduced.matches ? 1 : cam.opacity;
            const demoCars = demo.motion ? demo.motion.sample(effectiveTime) : undefined;
            ready = renderer.draw(cam.camera, width, height, devicePixelRatio, {
              heightCut: demo.heightCut, level: 1, season: demo.season, night: demo.night,
              shape: 'buffer', remove: false, reducedMotion: reduced.matches, demoTime: effectiveTime,
              demoMovingCars: demoCars, demoStepCount: demo.motion?.stepCount,
            });
          } else {
            // Still awaiting /api/bootstrap or /api/demo; paint neutral background cleanly.
            renderer.draw(camera, width, height, devicePixelRatio, { heightCut: 15, level: 1, night: false, shape: 'buffer', remove: false, demoTime: 0 });
          }
          canvas.dataset.scene = liveScene ? 'live' : 'demo';
          canvas.dataset.followingTrain=followingTrainId??'';canvas.dataset.cameraState=JSON.stringify(camera);
          if(liveScene)overview?.sync(camera,width,height);
          canvas.dataset.renderedTool=tool;canvas.dataset.renderedToolActivation=String(toolActivation);
          // Terrain revisions keep the completed scene visible while preparing
          // its replacement. Initial reveal still waits for a complete image.
          if (liveScene) { if(ready)renderState='ready'; zoomPercent = Math.round(camera.zoom * 100); }
          readyDraw = ready;
          if (readyDraw) {
            canvas.dataset.renderedReducedMotion = String(reduced.matches);
            for (const waiter of drawWaiters) waiter.resolve(); drawWaiters.clear();
          }
        } catch { readyDraw = false; if(liveScene)renderState = 'failed'; }
        if(metering)frameMeter.draw(performance.now()-drawStart);
        dirty = renderer.needsFrame;
      }
      frame = requestAnimationFrame(paint);
    }; frame = requestAnimationFrame(paint);
    const blur = () => { cancelGesture(); };
    const visibility = () => {
      lastDemoTick=undefined;blur();frameMeter.reset();
      if(document.hidden)renderer?.resetTrainMotion();
      resumeMotion=!document.hidden;lastFrame=undefined;dirty=true;
    };
    const classifyWheel = createWheelClassifier();
    const wheel = (event: WheelEvent) => {
      if (!live || inputSuspended) return;
      // P9-06 (P9-D008): Shift+wheel steps the height cut one level per event; plain wheel zooms or pans.
      const cutStep = heightCutWheelStep(event);
      if (cutStep !== undefined) { event.preventDefault(); cancelGesture(); if (cutStep) changeHeightCut(cutStep); return; }
      if (!event.deltaX && !event.deltaY) return;
      event.preventDefault(); cancelGesture();
      if (classifyWheel(event, performance.now()) === 'pan') {
        followingTrainId=undefined;
        camera = { ...camera, x: camera.x + event.deltaX / camera.zoom, y: camera.y + event.deltaY / camera.zoom };
      } else if (event.deltaY) {
        camera = zoomAt(camera, event.ctrlKey ? Math.exp(-event.deltaY * .01) : event.deltaY < 0 ? 1.15 : 1 / 1.15, point(event), width, height);
      }
      dirty = true;
    };
    // Safari reports a trackpad pinch as gesture events, not Ctrl+wheel. iOS also sends them for two fingers
    // on the screen; the pointer events above already handle those, so only the page zoom is stopped.
    let gestureScale: number | undefined;
    const gesture = (raw: Event) => {
      const event = raw as MouseEvent & { scale: number };
      if (event.type === 'gestureend') { gestureScale = undefined; return; }
      if (!live || inputSuspended) return;
      event.preventDefault();
      if (event.type === 'gesturestart') { gestureScale = drag?.touch || pinching ? undefined : event.scale; return; }
      if (!gestureScale || !(event.scale > 0)) return;
      cancelGesture();
      camera = zoomAt(camera, event.scale / gestureScale, point(event), width, height);
      gestureScale = event.scale; dirty = true;
    };
    const gestureEvents = ['gesturestart', 'gesturechange', 'gestureend'];
    for (const type of gestureEvents) canvas.addEventListener(type, gesture, { passive: false });
    canvas.addEventListener('wheel', wheel, { passive: false }); window.addEventListener('blur', blur); document.addEventListener('visibilitychange', visibility);
    return () => {
      delete observedCanvas.__freetrainWaitForDraw;
      for (const waiter of drawWaiters) waiter.reject(new Error('Map was destroyed before its draw'));
      drawWaiters.clear();
      compact.removeEventListener('change', density);reduced.removeEventListener('change',motion); active = false; resetInteraction(); cancelAnimationFrame(frame); resize.disconnect(); canvas.removeEventListener('wheel', wheel); for (const type of gestureEvents) canvas.removeEventListener(type, gesture); window.removeEventListener('blur', blur); document.removeEventListener('visibilitychange', visibility);
    };
  });
</script>

<svelte:window onpointerdown={event=>{dismissHeightCut(event);dismissStrip(event);}} onresize={placeFlyout}/>

{#snippet toolIcon(icon:string)}{#if isToolIconName(icon)}<ToolIcon name={icon}/>{:else}<RailToolIcon {...{[icon]:true}}/>{/if}{/snippet}

<div class="map-viewport" class:demo={!live} style:opacity={!live && demoOpacity < 1 ? demoOpacity : undefined} inert={!live} aria-hidden={!live}>
  {#if webgl}<canvas bind:this={glCanvas} class="world-canvas-gl" aria-hidden="true"></canvas>{/if}
  <canvas bind:this={canvas} class="world-canvas" class:layered={webgl} data-tool={live ? tool : undefined} style:cursor={tool==='remove'||tool==='terrain'&&paintingMode()?'crosshair':undefined} tabindex={live ? 0 : -1} aria-label={text.mapCanvas} aria-describedby="map-help" onpointerdown={down} onpointermove={move} onpointerup={up} oncontextmenu={event => { if (live) event.preventDefault(); }} onpointercancel={lostPointer} onlostpointercapture={lostPointer} onpointerleave={() => { ondeploymenthover?.();railControls?.hoverPosition?.();placementControls()?.hoverPlacement(); brushHover=undefined; if (!drag) { preview = selectedPosition; dirty = true; } }} onkeydown={event => key(event, true)} onkeyup={event => key(event, false)} onblur={()=>{cancelGesture();}}></canvas>
  {#if frameStats}<output class="frame-meter" data-testid="frame-meter" aria-label={text.frameMeter}>{interpolate(text.frameRateMeter,{fps:Math.round(frameStats.fps),paint:frameStats.paintMs.toFixed(1),worst:Math.round(frameStats.worstMs)})}</output>{/if}
</div>
{#if live}
  <div bind:this={stripElement} class="tool-strip" role="toolbar" aria-orientation={narrow ? 'horizontal' : 'vertical'} aria-label={text.mapTools} aria-describedby="mutation-help" onscroll={placeFlyout} use:toolbar={narrow ? 'horizontal' : 'vertical'}>
    {#each toolStrip.filter(item=>availability(stripTarget(item))!=='hidden') as item (item.id)}
      {@const label=stripLabel(item)}
      {@const group=item.items.filter(i=>availability(i.tool)!=='hidden').length>1}
      <button class:tool-group={group} data-strip={item.id} data-tools={item.members.join(' ')} aria-label={label} title={`${label}${item.shortcut?` (${item.shortcut})`:''}${item.id==='terrain'&&!terrain?` · ${text.terrainUnavailable}`:''}`} aria-keyshortcuts={item.shortcut} aria-describedby={item.id==='terrain'&&!terrain?'terrain-unavailable':undefined} aria-pressed={item.members.includes(tool)} aria-expanded={group?openGroup?.id===item.id:undefined} aria-controls={group&&openGroup?.id===item.id?'tool-flyout':undefined} disabled={availability(stripTarget(item)) === 'disabled'} onclick={event=>pressStrip(item,event)}>{@render toolIcon(item.icon)}</button>
      {#if item.id === 'inspect'}
        <!-- P9-03-A12: ExAV's three train buttons are the toolbar of one Trains button. -->
        <button class="tool-group" data-strip={fleetId} aria-label={text.fleet} title={text.fleet} aria-pressed={panel==='fleet'} aria-expanded={fleetOpen} aria-controls={fleetOpen?'tool-flyout':undefined} onclick={pressFleet}><ToolIcon name={fleetStrip[0].icon}/></button>
      {/if}
    {/each}
  </div>
  {#if openGroup||fleetOpen}
    {#key stripOpen}
    <div bind:this={flyout} id="tool-flyout" class="tool-flyout" role="toolbar" aria-orientation="horizontal" aria-label={openGroup?stripLabel(openGroup):text.fleet} tabindex="-1" style:--flyout-x={`${flyoutAt.x}px`} style:--flyout-y={`${flyoutAt.y}px`} use:toolbar={'horizontal'} onkeydown={event=>{if(event.key==='Escape'){event.preventDefault();event.stopPropagation();const id=stripOpen!;stripOpen=undefined;groupButton(id)?.focus();}}}>
      {#if openGroup}{#each openGroup.items.filter(item=>availability(item.tool)!=='hidden') as item (item.id)}
        {@const label=stripLabel(item)}
        <button data-strip-item={item.id} aria-label={label} title={`${label}${item.shortcut?` (${item.shortcut})`:''}`} aria-keyshortcuts={item.shortcut} aria-pressed={currentItem(openGroup)?.id===item.id} disabled={availability(item.tool)==='disabled'} onclick={()=>chooseStripItem(openGroup,item)}>{@render toolIcon(item.icon)}</button>
      {/each}{:else}{#each fleetStrip as entry (entry.tab)}
        <button data-fleet-tab={entry.tab} aria-label={text[entry.label]} title={text[entry.label]} aria-pressed={fleetTab===entry.tab} onclick={()=>chooseFleetPage(entry.tab)}><ToolIcon name={entry.icon}/></button>
      {/each}{/if}
    </div>
    {/key}
  {/if}
  {#if !terrain}<span id="terrain-unavailable" class="sr-only">{text.terrainUnavailable}</span>{/if}
  <div class="map-navigation">
    {@render ticker?.()}
    <button aria-label={text.zoomOut} onclick={() => zoomStep(-.25)}>−</button><button class="zoom-level" aria-label={text.homeMap} title={text.homeMap} aria-describedby="map-zoom-level" onclick={home}>{zoomPercent}%</button><span id="map-zoom-level" class="sr-only">{text.zoomLevel}: {zoomPercent}%</span><button aria-label={text.zoomIn} onclick={() => zoomStep(.25)}>＋</button>
    {#if view.read && live}
      <div class="height-cut-control" bind:this={heightCutControl}>
        <button class="height-cut-toggle" data-testid="height-cut-toggle" aria-label={`${text.heightCut}: ${heightCutText(heightCut)}`} title={`${text.heightCut}: ${heightCutText(heightCut)}`} aria-expanded={heightCutOpen} aria-controls="height-cut-popup" onclick={()=>{heightCutOpen=!heightCutOpen;}}><span class="height-cut-badge" aria-hidden="true">{heightCut}</span></button>
        {#if heightCutOpen}
          <div id="height-cut-popup" class="height-cut-popup" role="group" aria-label={text.heightCut}>
            <input aria-label={text.heightCut} aria-valuetext={heightCutText(heightCut)} aria-orientation="vertical" type="range" min="0" max={view.read.map.levels-1} bind:value={heightCut} onkeydown={event=>{if(event.key==='Escape'){event.stopPropagation();heightCutOpen=false;heightCutControl?.querySelector('button')?.focus();}}} {@attach el=>{el.focus();}}/>
          </div>
        {/if}
      </div>
    {/if}
    <span class="sr-only" aria-live="polite" data-testid="height-cut-announcement">{view.read ? `${text.heightCut}: ${heightCutText(heightCut)}` : ''}</span>
    {#if overviewPreference.visible && view.read && liveScene}<button class="minimap-toggle" aria-label={text.minimap} title={text.minimap} aria-expanded={overviewExpanded} aria-controls="map-overview" onclick={()=>{overviewOpen=!overviewExpanded;}}><ToolIcon name="minimap" /></button>{/if}
  </div>
  {#if overviewPreference.visible && view.read && liveScene && overviewExpanded}
    <div id="map-overview" class="map-overview" role="group" aria-label={text.minimap}>
      {#if stripShown}<TrainStrip groups={stripGroups} selected={stripTrain} following={followingTrainId} {text} onselect={id=>{stripChoice=id?{epoch:view.read!.worldEpoch,id}:undefined;}} onfollow={followFromStrip} oninformation={ontraininformation}/>{/if}
      <MapOverview bind:this={overview} read={view.read} {text} {narrow} highlight={stripShown?stripTrain:undefined} worldCentre={visibleWorldCentre} oncentre={centreOverview}/>
    </div>
  {/if}
  {#if panel === 'view'}
    <PanelFrame locale={view.locale} title={text.display} closeLabel={text.close} {onclose}>
      <div class="map-options">
        {#if preferenceWriteFailed('view')}<p role="alert" data-testid="preferences-save-failed">{text.preferencesSaveFailed}</p>{/if}
        <label><input type="checkbox" bind:checked={railwayDisplay.poles}/>{text.showPoles}</label>
        <label><input type="checkbox" bind:checked={railwayDisplay.speedLimits}/>{text.showSpeedLimits}</label>
        <label><input type="checkbox" checked={!mapViewOptions.hideTrees} onchange={e=>{mapViewOptions.hideTrees=!e.currentTarget.checked;}}/>{text.showTrees}</label>
        <label><input type="checkbox" bind:checked={mapViewOptions.showPassengers}/>{text.showPassengers}</label>
        <label><input type="checkbox" bind:checked={overviewPreference.visible}/>{text.showMinimap}</label>
        <label class="sub-option"><input type="checkbox" bind:checked={trainStripPreference.visible} disabled={!overviewPreference.visible}/>{text.showTrainStrip}</label>
        <label><input type="checkbox" bind:checked={mapViewOptions.frameRate}/>{text.frameRate}</label>
        <label class="field">{text.dayNight}<select aria-label={text.dayNight} bind:value={appearanceChoice.dayNight}>{#each dayNightChoices as choice (choice)}<option value={choice}>{text[dayNightLabelKeys[choice]]}</option>{/each}</select></label>
        <label class="field">{text.season}<select aria-label={text.season} bind:value={appearanceChoice.season}>{#each seasonChoices as choice (choice)}<option value={choice}>{text[seasonLabelKeys[choice]]}</option>{/each}</select></label>
        <label class="field">{text.weatherEffects}<select aria-label={text.weatherEffects} bind:value={mapViewOptions.weatherEffects}>{#each weatherEffectsChoices as choice (choice)}<option value={choice}>{text[weatherEffectsLabelKeys[choice]]}</option>{/each}</select></label>
        <!-- P9-14: ConfigDialog's name check boxes and フォント tab, one group per name kind with the source's black sample. -->
        <fieldset class="name-labels" data-testid="station-name-options"><legend>{text.stationNames}</legend>
          <label><input type="checkbox" bind:checked={stationLabels.visible}/>{text.stationNamesVisible}</label>
          <label class="field">{text.stationNameFont}<select aria-label={text.stationNameFont} bind:value={stationLabels.font}><option value="sans-serif">{text.fontSans}</option><option value="serif">{text.fontSerif}</option><option value="monospace">{text.fontMono}</option></select></label>
          <label class="field">{text.stationNameSize}<input aria-label={text.stationNameSize} type="number" min={labelSizeRange.min} max={labelSizeRange.max} value={stationLabels.size} onchange={e=>{const n=Number(e.currentTarget.value);if(validLabelSize(n))stationLabels.size=n;else e.currentTarget.value=String(stationLabels.size);}}/></label>
          <label class="field">{text.stationNameColor}<input aria-label={text.stationNameColor} type="color" bind:value={stationLabels.color}/></label>
          <p class="name-sample" data-testid="station-name-sample" style:font={labelFont(stationLabels)} style:color={stationLabels.color}>{text.stationNameSample}</p>
        </fieldset>
        <fieldset class="name-labels" data-testid="train-name-options"><legend>{text.trainNames}</legend>
          <label><input type="checkbox" bind:checked={trainLabels.visible}/>{text.trainNamesVisible}</label>
          <label class="field">{text.trainNameFont}<select aria-label={text.trainNameFont} bind:value={trainLabels.font}><option value="sans-serif">{text.fontSans}</option><option value="serif">{text.fontSerif}</option><option value="monospace">{text.fontMono}</option></select></label>
          <label class="field">{text.trainNameSize}<input aria-label={text.trainNameSize} type="number" min={labelSizeRange.min} max={labelSizeRange.max} value={trainLabels.size} onchange={e=>{const n=Number(e.currentTarget.value);if(validLabelSize(n))trainLabels.size=n;else e.currentTarget.value=String(trainLabels.size);}}/></label>
          <label class="field">{text.trainNameColor}<input aria-label={text.trainNameColor} type="color" bind:value={trainLabels.color}/></label>
          <p class="name-sample" data-testid="train-name-sample" style:font={labelFont(trainLabels)} style:color={trainLabels.color}>{text.trainNameSample}</p>
        </fieldset>
      </div>
    </PanelFrame>
  {/if}
  {#if tool === 'terrain' && terrain && !panel}
    {#key cornerGeneration}<CornerTerrainControls bind:this={cornerControls} bind:brush={brushSize} {model} {view} {paintState} onadjust={(position,direction,continuous)=>{cornerSelection={...position};painter.start({position,offsetX:null,offsetY:null,reverse:false},direction,continuous,brushSize);dirty=true;}} onpaintstop={cancelGesture} picked={cornerPicked} onmode={(value,strategy)=>{cancelGesture();cornerSelection=undefined;rectangleMode=value;terrainStrategy=strategy;}} onpreview={(p,end,sites)=>{preview=p;rectangleEnd=end;terrainSites=sites;dirty=true;}} onreset={()=>{cornerPicked=undefined;cornerSelection=undefined;cancelGesture();}}/>{/key}
  {/if}
  {#if railway && tool === 'slope' && !panel}
    {#key cornerGeneration}<SlopeControls bind:this={railControls} {model} {view} picked={railPicked} bind:level={railLevel} {heightCut} onpreview={p=>{slopePreview=p;dirty=true;}} onpoints={p=>{railPoints=p;dirty=true;}} onreveal={z=>{heightCut=z;}}/>{/key}
  {/if}
  {#if railway && tool === 'remove' && !panel}
    {#key cornerGeneration}<RemoveControls oncitypreview={p=>{cityPreview=p;dirty=true;}} onstationpreview={p=>{stationPreview=p;dirty=true;}} bind:this={removeControls} {model} {view} picked={removePicked} bind:level={removeLevel} {heightCut} onpreview={p=>{terrainSites=[...(p?.positions??[]).map(position=>({position,skipped:false})),...(p?.skipped??[]).map(s=>({position:s.position,skipped:true}))];removalPath=p?.path??[];dirty=true;}} onpoints={p=>{railPoints=p;dirty=true;}} onreset={()=>{removePicked=undefined;}} onreveal={()=>{heightCut=removeLevel;}}/>{/key}
  {/if}
  {#if railway && tool==='land' && !panel}
    {#key cornerGeneration}<LandControls {oncatalog} bind:this={landControls} {model} {view} picked={landPicked} bind:level={railLevel} {heightCut} onpreview={p=>{landPreview=p?.legal&&['fence','cover','buy'].includes(p.query.action)?p:undefined;terrainSites=p?.cells.length?p.cells.map(c=>({position:c.position,skipped:!['buyable','sellable','placeable','removable'].includes(c.status)})):p?.positions.map(position=>({position,skipped:false}));dirty=true;}} onreveal={()=>{heightCut=railLevel;}}/>{/key}
  {/if}
  {#if railway && tool==='city' && !panel}
    {#key cornerGeneration}<FixedCityControls bind:this={cityControls} {model} {view} picked={cityPicked} bind:level={railLevel} {heightCut} onpreview={p=>{cityPreview=p;dirty=true;}} onreveal={()=>{heightCut=view.read!.map.levels-1;}} {oncatalog}/>{/key}
  {/if}
  {#if railway && tool==='station' && !panel}
    {#key cornerGeneration}<StationControls {oncatalog} {onpassage} onframe={framePlatform} bind:this={stationControls} onplatformpreview={p=>{platformPreview=p;dirty=true;}} {model} {view} picked={stationPicked} bind:level={railLevel} {heightCut} onpreview={p=>{stationPreview=p;dirty=true;}} onclearpick={()=>{stationPicked=undefined;focusMap();}} onreveal={()=>{heightCut=view.read!.map.levels-1;}}/>{/key}
  {/if}
  {#if railway && (tool === 'build' || tool === 'road' || tool === 'car' || tool === 'accessory' || tool === 'bridge' || tool === 'girder' || tool === 'tunnel' || tool === 'speed' || tool === 'stationary' || tool === 'pole' || tool === 'signal' || tool === 'garage') && !panel}
    {#key cornerGeneration}<TrackControls {oncatalog} infrastructure={tool==='road'?'road':tool==='car'?'car':tool==='accessory'?'accessory':tool==='speed'?'speed':tool==='stationary'?'stationary':tool==='pole'?'pole':tool==='signal'?'signal':tool==='garage'?'garage':tool==='tunnel'?'tunnel':tool==='girder'?'girder':tool==='bridge'?'bridge':'normal'} bind:this={railControls} {model} {view} picked={railPicked} bind:level={railLevel} {heightCut} onpreview={p=>{railPreview=p;dirty=true;}} onpoints={p=>{railPoints=p;dirty=true;}} onreveal={()=>{heightCut=railLevel;}} onlinkdraft={draft=>{signalLinkDraft=draft;}}/>{/key}
  {/if}
  {#if !railway && tool !== 'inspect' && tool !== 'terrain' && !panel}
    <section class="tool-card" use:primaryAction aria-label={reference ? text.spatialTarget : text[tool === 'build' ? 'buildTool' : 'removeTool']}>
      <h2>{reference ? text.spatialTarget : text[tool === 'build' ? 'buildTool' : 'removeTool']}</h2>
      <div class="form-actions">
        <label>{text.buildLevel}<select aria-label={text.buildLevel} bind:value={level} disabled={view.pending}>{#each Array.from({length:reference ? view.read!.map.levels:2},(_,i)=>i) as z}<option value={z}>{z}</option>{/each}</select></label>
        {#if tool === 'build' && !reference}<label>{text.trackShape}<select aria-label={text.trackShape} bind:value={shape} disabled={view.pending}>{#each shapes as s}<option value={s}>{text[s]}</option>{/each}</select></label>{/if}
      </div>
      <p data-testid="preview-position">{selectedPosition ? `${selectedPosition.x}, ${selectedPosition.y}, ${selectedPosition.z}` : text[panel ? 'closePanelToTarget' : 'pickTile']}</p>
      {#if tool==='build'}
        <div class="form-actions"><label>{text.snapDirection}<select aria-label={text.snapDirection} value={snapMode} onchange={event=>changeSnap(event.currentTarget.value)} disabled={view.pending}><option value={0}>{text.snapNone}</option><option value={4}>{text.snapFour}</option><option value={8}>{text.snapEight}</option></select></label><button disabled={view.pending||!geometry?.inside} onclick={useAnchor}>{text.useAnchor}</button></div>
        {#if anchor}<p data-testid="snap-anchor">{text.snapAnchor}: {anchor.x}, {anchor.y}, {anchor.z}</p>{#if !reference}<p class="hint">{text.alignmentHint}</p>{/if}{/if}
      {/if}
      <p data-testid="geometry-status" aria-live="polite">{text[geometryStatus==='checking'?'checkingGeometry':geometryStatus==='failed'?'geometryFailed':geometryStatus==='ready'?(geometry?.inside?'geometryChecked':'outsideMap'):'pickTile']}</p>
      {#if geometry?.heading!==null&&geometry?.heading!==undefined}<p data-testid="preview-heading">{text.directionLabel}: {text[(['headingNorth','headingNorthEast','headingEast','headingSouthEast','headingSouth','headingSouthWest','headingWest','headingNorthWest'] as const)[geometry.heading]]} · {text.distanceLabel}: {geometry.distance}</p>{/if}
      <p class="hint">{reference ? worldHint : text.unvalidatedPreview}</p>
      {#if !['idle', 'accepted', 'waiting'].includes(view.feedback)}<p>{text[view.feedback]}</p>{/if}
      {#if selectedPosition && selectedPosition.z > heightCut}<button onclick={() => { heightCut = level; }}>{text.revealPreview}</button>{/if}
      <div class="form-actions"><button class="primary" disabled={reference || blocked || !!panel || uncertain || !selectedPosition || geometryStatus!=='ready'||!geometry?.inside || (tool === 'remove' && !view.read?.tracks.some(t => same(t.position, selectedPosition!)))} onclick={commit}>{text.confirmTrack}</button><button disabled={view.pending||(!selectedPosition&&!anchor)} onclick={cancelDraft}>{text.cancelPreview}</button></div>
    </section>
  {/if}
  <div class="sr-only" data-testid="map-selection" aria-live="polite" aria-atomic="true">{text[tool === 'build' ? 'buildTool' : tool === 'remove' ? 'removeTool' : 'inspectTool']} · {tool !== 'inspect' && panel ? text.closePanelToTarget : selection ? `${text[selection.kind]} · ${selection.id}` : text.pickObject}</div>
  <span id="map-help" class="sr-only">{worldHint}</span>
{/if}
