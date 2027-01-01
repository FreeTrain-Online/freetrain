import {drawDirectionArrow} from './direction-arrow.ts';
import { roadCarPreviewLayers } from './road-cars.ts';
import { roadAccessoryPreviewLayers } from './road-accessories.ts';
import {passageGhost} from './passage-edit.ts';
import {widePlatformGhost} from './wide-platform-edit.ts';
import {thinPlatformGhost} from './thin-platform-edit.ts';
import {fixedCityAt,fixedCityDefinitions,halfVoxelFrontEdge,halfVoxelPolygon} from './fixed-city-edit.ts';
import {stationDefinitions} from './station-building-edit.ts';
import {TrainColorCatalog} from './train-colors.ts';
import { TrainMotionPlayer, type MovingCar } from './train-motion.ts';
import { TrainCompositor } from './train-compositor.ts';
import { crossingFlash, isCrossing } from './crossing-art.ts';
import { brushCorners, terrainCornerPoint } from './terrain-edit.ts';
import type { Position, Track } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import { toScreen, visible, type Camera } from './map-display.ts';
import { offset, type SpatialMap, type Point } from './map-geometry.ts';
import { normalPorts } from './world-identity.ts';
import { mapSpace } from './map-space.ts';
import { TerrainScene, type SceneTarget } from './terrain-renderer.ts';
import { TerrainViewport } from './terrain-viewport.ts';
import { WebGLMapView } from './webgl-map-view.ts';
import { renderMapPng, yieldMapExport } from './map-png.ts';
import { RecipeImageCache, instantiate, traversal, type RenderCatalog, type Variant } from './content-recipes.ts';
import { bundledCatalog } from './bundled-catalog.ts';
import { referencedRecipes, withRecipes } from './pack-catalogs.ts';
import { bundledPackId } from './object-provenance.ts';
// Every required pack: a composed world changes identity when any pack changes.
const packKeyOf = (read: { requiredPacks: readonly { id: string; version: string }[] }) =>
  read.requiredPacks.map(p => `${p.id}@${p.version}`).sort().join(',');
/** The optional recipes a read needed and the catalog they gave, to walk only what changed next time. */
type References = { state: ReadState['mixed']; ids: ReadonlySet<string>; base: RenderCatalog; ready: Promise<RenderCatalog> };
// The composed catalog plus the recipe shards of every optional definition the world references
// (mixed state plus terrain forests, terraces, creeks and entities).
function worldCatalog(catalog: RenderCatalog, read: ReadState, previous?: References): References {
  const ids = referencedRecipes(read.mixed, bundledPackId, previous);
  for (const o of read.terrain?.occupants ?? [])
    if (o.forest && o.forest.definition.packId !== bundledPackId) ids.add(o.forest.definition.recipeId);
  for (const e of read.entities ?? [])
    if (e.definition.packId !== bundledPackId) ids.add(e.definition.recipeId);
  // References only accumulate, so the same number is the same set.
  const ready = previous?.base === catalog && previous.ids.size === ids.size ? previous.ready : withRecipes(catalog, ids);
  return { state: read.mixed, ids, base: catalog, ready };
}
import { isTerrainWorld, isMixedWorld } from './world-identity.ts';
import type { RailwayPickPolicy } from './railway-renderer.ts';
import type { TerrainOperationIndex } from './terrain-operation-index.ts';
import {stationNamePositions,type StationLabels} from './station-labels.ts';
import {labelFont,labelPixels} from './name-labels.ts';
import {coverPreviewLayers,creekPreviewLayers} from './land-edit.ts';
import {landPropertyArt} from './land-property-art.ts';
import {railPreviewLayers,railPreviewRecipes,slopePreviewLayers,trainPreviewLayers} from './rail-ghost.ts';
import {speedLimitCatalog} from './speed-limit-display.ts';
import {MapGhost,previewId} from './map-ghost.ts';
import {fencePreviewLayers} from './fence-edit.ts';
import {roadPreviewLayers} from './road-art.ts';
import {PlatformCrowds} from './platform-passengers.ts';
import {resolveDisplayedWeather, WeatherOverlayPlayer, type WeatherKind} from './weather-overlay.ts';
import type {WeatherEffectsChoice} from './map-view-options.ts';
/** Equal projections of two row lists. Unchanged rows keep their identity
 * between publications, so only replaced rows are serialized. */
function sameRows<T>(a:readonly T[]|undefined,b:readonly T[]|undefined,project:(row:T)=>unknown=row=>row):boolean {
  if(a===b)return true;
  if(!a||!b||a.length!==b.length)return false;
  for(let i=0;i<a.length;i++)if(a[i]!==b[i]&&JSON.stringify(project(a[i]))!==JSON.stringify(project(b[i])))return false;
  return true;
}
/** Everything the terrain scene draws, apart from the closed-crossing flash. */
function sameVisuals(a:ReadState,b:ReadState):boolean {
  if(a.terrain?.geometryRevision!==b.terrain?.geometryRevision)return false;
  const x=a.mixed,y=b.mixed;
  if(!x||!y)return x===y;
  return sameRows(x.voxels,y.voxels)&&sameRows(x.slopes,y.slopes)&&
    (x.speedLimits===y.speedLimits||JSON.stringify(x.speedLimits)===JSON.stringify(y.speedLimits))&&
    sameRows(x.stationGraph?.buildings,y.stationGraph?.buildings,b=>[b.id,b.definition,b.location])&&
    sameRows(x.stationGraph?.platforms,y.stationGraph?.platforms,p=>[p.id,p.kind,p.location,p.direction,p.length,p.roof,p.hostId===null,p.yards])&&
    sameRows(x.city?.structures,y.city?.structures,b=>[b.id,b.definition,b.location,b.height,b.construction,b.halves])&&
    sameRows(x.city?.fences,y.city?.fences)&&
    // Ground cover and owned land are drawn from these rows. Without them a
    // placement on a paused world never changes the key, so it stays invisible
    // until some unrelated visual (e.g. a moving train) changes it.
    sameRows(x.city?.ground,y.city?.ground,g=>[g.id,g.revision,g.definition,g.location,g.variant])&&
    sameRows(x.city?.properties,y.city?.properties,p=>[p.id,p.revision,p.location])&&
    sameRows(x.fleet?.trains,y.fleet?.trains,t=>[t.id,t.isReversed,t.cars.map(c=>[c.id,c.definition,c.state])]);
}
export type Selection = SceneTarget | { kind: 'train' | 'station' | 'building' | 'track'; id: string; position: Position };
/** The cells a click would fill with a train or, when it cannot stand there, the pointed track. */
export interface PlacementOutline {legal:boolean;cells:Position[];/** The quote of a train that can stand there. */train?:import('../generated/contracts.ts').FleetDeploymentPreview}
export interface MapOptions {
  /** Optional moving train cars supplied by a recorded demo backdrop. */
  demoMovingCars?:readonly MovingCar[];
  /** Total recorded motion steps of the active demo backdrop (for diagnostics). */
  demoStepCount?:number;
  /** Land value inspection heatmap: terrain only, ground faces colored by band (P9-12 extension). */
  landValues?:import('./land-value-map.ts').LandValueOverlay;
  /** The ground cell the land value inspection last reported. */
  landProbeAt?:Position;
  landPreview?:import('../generated/contracts.ts').LandPreview; cityPreview?:import('../generated/contracts.ts').FixedCityPreview; platformPreview?:import('./wide-platform-edit.ts').StationAccessoryPreview; stationPreview?:import('../generated/contracts.ts').StationBuildingPreview; stationLabels?:StationLabels; trainLabels?:import('./train-information.ts').TrainLabels; smoothTrains?:boolean; motionTime?:number; directionTrainId?:string; placementOutline?:PlacementOutline; /** The links of pass-monitor signals and the track reserved by single-track ones. */signalOverlay?:import('./train-signals.ts').SignalOverlay; /** The default routes of the diagram being set up on the map. */junctionArrows?:readonly import('./diagram-map.ts').JunctionArrow[]; terrainCorner?:Position; /** The square of corners a terrain brush covers. */ terrainBrush?:{position:import('../generated/contracts.ts').Position;size:number}; slopePreview?:import('../generated/contracts.ts').SlopePreview; railPreview?:import('../generated/contracts.ts').RailwayPreview; /** Picked points of a route that nothing else on the map shows. */railPoints?:Position[]; drawPoles?:boolean; drawSpeedLimits?:boolean; hideTrees?:boolean; /** Draw the people waiting on platforms; default on. */showPassengers?:boolean; weather?:WeatherKind; weatherEffects?:WeatherEffectsChoice; reducedMotion?:boolean; heightCut: number; level: number; night: boolean; season?:Variant['season']; demoTime?:number; selection?: Selection; preview?: Position; rectangleEnd?: Position; terrainSites?: {position:Position;skipped:boolean}[]; removalPath?:Position[]; anchor?: Position; shape: Track['shape']; remove: boolean; }
interface Item { position: Position; kind: 'train'|'station'|'building'|'track'; id: string; heading?: number; shape?: Track['shape']; cut?: boolean; }
export class MapRenderer {
  private visualRead?:ReadState;
  private visualFlash:number|null=null;
  private visualRevision=0;
  private motion=new TrainMotionPlayer();
  private crowds=new PlatformCrowds();
  private crowdRevision=0;
  private weatherOverlay=new WeatherOverlayPlayer();
  private lastMoving=new Map<string,MovingCar>();
  private compositor=new TrainCompositor();
  private renderCatalog?:RenderCatalog;
  private stationGhost=new MapGhost(()=>this.invalidate());
  private landGhost=new MapGhost(()=>this.invalidate());
  private roadGhost=new MapGhost(()=>this.invalidate());
  private railGhost=new MapGhost(()=>this.invalidate());
  private slopeGhost=new MapGhost(()=>this.invalidate());
  private trainGhost=new MapGhost(()=>this.invalidate());
  private motionPainted=false;
  resetTrainMotion() {this.motion.reset();this.lastMoving.clear();this.motionPainted=false;}
  resumeTrainMotion(now:number) {this.motion.resume(now);this.motionPainted=false;}
  recoverTrainMotion(now:number,missed:number) {this.motion.recover(now,missed);if(this.motion.buffering)this.motionPainted=false;}
  private items: Item[]=[];
  private hits: { item: Item; x: number; y: number }[]=[];
  private read?: ReadState;
  private space?: SpatialMap;
  private buildings = new Map<string,ReadState['buildings'][number]>();
  private terrainCache=new RecipeImageCache();
  private colorCatalog=new TrainColorCatalog(this.terrainCache);
  private catalog?:Promise<RenderCatalog>;
  private references?:References;
  private packKey='';
  private terrainKey='';
  private terrainPreparedKey='';
  private terrainWorldKey='';
  private terrainScene?:TerrainScene;
  private terrainViewport?:TerrainViewport|WebGLMapView;
  needsFrame=false;
  private terrainError?:unknown;
  private terrainView?:{x:number;y:number;zoom:number};
  /** With `glCanvas`, a canvas right below the other one, WebGL2 paints the map and
   * its trains there, and this canvas keeps the previews and labels. */
  constructor(private canvas: HTMLCanvasElement, private invalidate=()=>{}, private glCanvas?: HTMLCanvasElement) {
    // Phones take the context away in the background. Canvas 2D fills in until it is back.
    const change=(lost:boolean)=>(event:Event)=>{
      event.preventDefault();this.glLost=lost;
      if(this.terrainViewport&&this.terrainScene)this.terrainViewport=this.newViewport(this.terrainScene);
      this.invalidate();
    };
    glCanvas?.addEventListener('webglcontextlost',change(true));glCanvas?.addEventListener('webglcontextrestored',change(false));
  }
  private glLost=false;
  private dropViewport() {if(this.terrainViewport instanceof WebGLMapView)this.terrainViewport.dispose();this.terrainViewport=undefined;}
  private newViewport(scene:TerrainScene):TerrainViewport|WebGLMapView {
    if(this.terrainViewport instanceof WebGLMapView)this.terrainViewport.dispose();
    if(this.glCanvas&&!this.glLost) {
      try {return new WebGLMapView(this.glCanvas,scene,this.read!.map);}
      catch(error) {console.warn('The map falls back to Canvas 2D.',error);this.glCanvas=undefined;}
    }
    return new TerrainViewport(scene);
  }
  setRead(read: ReadState | undefined) {
    if (!read) {
      this.read=undefined;this.space=undefined;this.visualRead=undefined;this.visualFlash=null;
      this.terrainKey='';this.terrainPreparedKey='';this.terrainWorldKey='';this.terrainScene=undefined;
      this.dropViewport();this.terrainView=undefined;this.references=undefined;this.lastMoving.clear();
      this.motion.reset();this.weatherOverlay.reset();this.items=[];this.buildings.clear();
      delete this.canvas.dataset.demoTrain;delete this.canvas.dataset.demoLoop;
      return;
    }
    if(this.read&&this.read.worldEpoch!==read.worldEpoch){this.lastMoving.clear();this.weatherOverlay.reset();}
    this.motion.update(read,performance.now());
    this.read=read;
    const closedCrossing=read.mixed?.voxels.some(v=>{
      const traffic=v.traffic;
      return traffic?.car&&traffic.accessory&&isCrossing(traffic.accessory.definition);
    });
    const flash=closedCrossing?crossingFlash(read.tick):null;
    // Compare the full visual payload once per publication. Draws only need
    // a local change counter, including while an older preparation is pending.
    if(!this.visualRead||this.visualFlash!==flash||!sameVisuals(this.visualRead,read))this.visualRevision++;
    // Followed while hidden too, so showing passengers again needs no catching up.
    if(this.crowds.update(read))this.crowdRevision++;
    this.visualRead=read;this.visualFlash=flash;
    delete this.canvas.dataset.demoTrain;delete this.canvas.dataset.demoLoop;
    this.space=mapSpace(read.map);
    this.buildings=new Map(read.buildings.map(building=>[building.id,building]));
    this.items = [
      ...read.tracks.map(track => ({ position: track.position, kind:'track' as const,id:track.entityId??`${track.position.x},${track.position.y},${track.position.z}`,shape:track.shape })),
      ...read.stations.map(station => ({position:station.position,kind:'station' as const,id:station.id})),
      ...read.trains.flatMap(train => train.carPositions.map((position,index) => ({
        // Server supplies each car's heading, including followers at corners.
        position,kind:'train' as const,id:train.id,heading:train.carHeadings[index],
      }))),
      ...read.buildings.flatMap(building => Array.from({length:building.height},(_,z) => ({
        position:{...building.position,z:building.position.z+z}, kind:'building' as const,id:building.id,
      }))),
    ].sort((a,b) => (a.position.y-a.position.x)-(b.position.y-b.position.x) || a.position.z-b.position.z || this.layer(a)-this.layer(b));
  }
  // Inspired by the Map Capture plugin (jp.geocities.freetrain_ft.mapCapture) by nanashi
  async captureMap(read: ReadState, variant: Variant, showPassengers = true): Promise<Blob> {
    const { width, height, levels } = read.map;
    const heightCut = levels - 1;
    if (!isTerrainWorld(read) && !isMixedWorld(read)) {
      // The reference map uses the same Canvas renderer as the live view.
      const copy = document.createElement('canvas');
      const renderer = new MapRenderer(copy);
      renderer.setRead(read);
      const left = -2, top = -16 * heightCut - 2;
      const imageWidth = width * 32 + 20, imageHeight = height * 8 + 12 - top;
      renderer.draw({ x: left + imageWidth / 2, y: top + imageHeight / 2, zoom: 1 },
        imageWidth, imageHeight, 1, { ...variant, heightCut, level: heightCut, shape: 'buffer', remove: false });
      return new Promise((resolve, reject) => {
        copy.toBlob(blob => blob ? resolve(blob) : reject(new Error('Map PNG encoding failed')), 'image/png');
      });
    }

    const currentPack = this.packKey === packKeyOf(read);
    const cache = currentPack ? this.terrainCache : new RecipeImageCache();
    const colors = currentPack ? this.colorCatalog : new TrainColorCatalog(cache);
    const { ready } = worldCatalog(await (currentPack ? this.catalog ?? bundledCatalog() : bundledCatalog()), read), catalog = await ready;
    const colored = await colors.prepare(catalog, read.mixed?.fleet?.colorTest);
    const scene = await TerrainScene.prepare(read, colored, cache, variant, heightCut, this.terrainScene, undefined, showPassengers ? this.crowds.current : undefined);

    // Include all projected artwork, including sprites overhanging the edge cells.
    let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
    let deadline = performance.now() + 16;
    for (const batch of scene.viewportOperations({ x: 0, y: 0, zoom: 1 }, width * 32, height * 8 + 16)) {
      for (const op of batch) {
        const bounds = scene.boundsFor(op);
        left = Math.min(left, bounds.left);
        top = Math.min(top, bounds.top);
        right = Math.max(right, bounds.right);
        bottom = Math.max(bottom, bounds.bottom);
      }
      if (performance.now() >= deadline) {
        await yieldMapExport();
        deadline = performance.now() + 16;
      }
    }
    if (!Number.isFinite(left)) throw new Error('No map artwork to export');
    left = Math.floor(left);
    top = Math.floor(top);
    return renderMapPng(Math.ceil(right) - left, Math.ceil(bottom) - top, (ctx, x, y, w, h) => {
      const view = { x: -left - x, y: -top - y, zoom: 1 };
      ctx.fillStyle = scene.backgroundColor;
      ctx.fillRect(0, 0, w, h);
      const operations = [...scene.viewportOperations(view, w, h)].flat();
      scene.paintOperations(ctx, view, w, h, operations);
    });
  }
  trainCenter(id:string,now=performance.now()):Point|undefined {
    const train=this.read?.trains.find(t=>t.id===id);if(!this.space)return;
    const head=this.read?.mixed?.fleet?.trains.find(t=>t.id===id)?.cars[0];
    const location=head?.state.location??train?.position;if(!location)return;
    // A train at rest is not painted as a moving car. When its departure arrives,
    // the published location is a step ahead while the car still waits for the
    // motion buffer: stay with the car, or a following camera jumps there and back.
    const p=head&&((this.motionPainted?this.compositor.position(head.id):undefined)??this.motion.heldPosition(id,head.id,now))||location;
    const centerX=Math.trunc((this.read!.map.height-1)/2);
    return {x:16*(p.x-centerX+p.y)+16,y:8*(p.y-p.x+centerX)-16*p.z+8};
  }
  private layer(item: Item) { return {track:0,building:1,station:2,train:3}[item.kind]; }
  draw(camera: Camera, width: number, height: number, dpr: number, options: MapOptions) {
    this.needsFrame=false;
    const start=performance.now(), ctx=this.canvas.getContext('2d')!;
    if (this.canvas.width!==Math.round(width*dpr) || this.canvas.height!==Math.round(height*dpr)) {
      this.canvas.width=Math.round(width*dpr); this.canvas.height=Math.round(height*dpr);
    }
    ctx.setTransform(dpr,0,0,dpr,0,0); ctx.imageSmoothingEnabled=false;
    const decorative=options.demoTime!==undefined;
    ctx.fillStyle=options.night?'#17232b':'#d8e5d9'; ctx.fillRect(0,0,width,height);
    this.hits=[]; let drawn=0, culled=0;
    if (!this.read || !this.space) return false;
    if(isTerrainWorld(this.read)||isMixedWorld(this.read)) {
      const read=this.read,variant={season:options.season??'spring',night:options.night,drawPoles:options.drawPoles!==false,drawSpeedLimits:options.drawSpeedLimits!==false,hideTrees:options.hideTrees===true};
      const worldKey=JSON.stringify([read.worldEpoch,read.requiredPacks,read.map,decorative]);
      const presentationKey=JSON.stringify([worldKey,variant,options.heightCut,read.mixed?.fleet?.colorTest,options.landValues?.key]);
      const landValues=options.landValues;
      const showPassengers=options.showPassengers!==false;
      const key=JSON.stringify([presentationKey,this.visualRevision,showPassengers?this.crowdRevision:null]);
      if(this.terrainKey!==key) {
        this.canvas.dataset.presentation='pending';
        // Keep the front buffer during edits and sprite/cut changes in this world.
        // setScene renders into the spare buffer and flips only when complete.
        if(this.terrainWorldKey!==worldKey){this.terrainScene=undefined;this.dropViewport();this.terrainView=undefined;this.references=undefined;}
        this.terrainKey=key;this.terrainWorldKey=worldKey;this.terrainError=undefined;
        const packKey=packKeyOf(read);
        if(this.packKey!==packKey){this.packKey=packKey;this.catalog=undefined;this.references=undefined;this.terrainCache=new RecipeImageCache();this.colorCatalog=new TrainColorCatalog(this.terrainCache);}
        this.catalog??=bundledCatalog();const crowds=showPassengers?this.crowds.current:undefined;
        this.catalog.then(c=>(this.references=worldCatalog(c,read,this.references)).ready).then(c=>this.colorCatalog.prepare(c,read.mixed?.fleet?.colorTest)).then(c=>Promise.all([TerrainScene.prepare(read,c,this.terrainCache,variant,options.heightCut,this.terrainScene,landValues,crowds),Promise.resolve(c)])).then(([scene,c])=>{
          if(this.terrainKey===key){
            this.renderCatalog=c;this.terrainScene=scene;this.terrainPreparedKey=key;
            if(scene.supportsViewport&&typeof OffscreenCanvas!=='undefined') {
              if(this.terrainViewport)this.terrainViewport.setScene(scene);
              else this.terrainViewport=this.newViewport(scene);
            }else this.dropViewport();
            this.invalidate();
          }
        }).catch(error=>{this.references=undefined;if(this.terrainKey===key){this.terrainError=error;this.invalidate();}});
      }
      if(this.terrainError){this.canvas.dataset.assets='failed';throw this.terrainError;}
      this.canvas.dataset.assets=this.terrainScene?'ready':'loading';
      if(!this.terrainScene)return false;
      this.terrainView={x:width/2-camera.x*camera.zoom,y:height/2-camera.y*camera.zoom,zoom:camera.zoom};
      const gl=this.terrainViewport instanceof WebGLMapView?this.terrainViewport:undefined;
      this.canvas.dataset.renderer=gl?'webgl2':'canvas2d';
      let progressive:ReturnType<WebGLMapView['prepare']>&{drawn?:number}|undefined;
      try {progressive=gl?gl.prepare(this.terrainView,width,height):(this.terrainViewport as TerrainViewport|undefined)?.draw(ctx,this.terrainView,width,height,dpr);}
      catch(error) {
        if(!gl)throw error;
        // Art that this painter cannot hold: draw this and later frames the other way.
        console.warn('The map falls back to Canvas 2D.',error);
        gl.dispose();this.glCanvas=undefined;this.terrainViewport=new TerrainViewport(this.terrainScene);this.invalidate();
        this.canvas.dataset.assets='loading';this.needsFrame=true;return false;
      }
      this.needsFrame=progressive?.pending??false;
      // The previous scene stays usable while replacement assets/raster work
      // finish. Expose completion separately from retained-buffer readiness.
      const presentationReady=this.terrainPreparedKey===key&&(progressive?progressive.settled:true);
      this.canvas.dataset.presentation=presentationReady?'ready':'pending';
      if(this.canvas.dataset.presentation==='ready')this.canvas.dataset.renderRevision=read.revision;
      this.canvas.dataset.refinement=progressive?.pending?'pending':'ready';
      this.canvas.dataset.terrainUpdate=progressive?.updateKind??'full';
      this.canvas.dataset.renderZoom=String(progressive?.renderZoom??camera.zoom);
      if(progressive&&!progressive.ready){this.canvas.dataset.assets='loading';return false;}
      let count=gl?0:progressive?.drawn??this.terrainScene.draw(ctx,this.terrainView,width,height);
      const demoCars=options.demoMovingCars;
      if(demoCars?.length){
        this.canvas.dataset.demoLoop=String(options.demoStepCount??demoCars.length);
        const lead=demoCars[0];
        this.canvas.dataset.demoTrain=JSON.stringify({trainId:lead.trainId,carId:lead.carId,from:lead.from.position,to:lead.to.position,progress:+lead.progress.toFixed(3)});
      }
      this.motion.setEnabled(!decorative&&options.smoothTrains!==false);
      // The heatmap hides trains with every other structure.
      // A completed route still covers its old raster car until the matching
      // scene is visible. Otherwise the old car flashes back when the queue drains.
      const sampled=demoCars?[]:landValues?[]:this.motion.sample(options.motionTime??performance.now(),!presentationReady);
      const moving=demoCars?[...demoCars]:[...sampled];
      if(!demoCars&&!presentationReady&&!landValues&&!read.paused&&(read.playbackRate??1)<=1&&options.smoothTrains!==false) {
        const present=new Set(sampled.map(car=>car.carId));
        const inside=new Set(read.mixed?.fleet?.trains.flatMap(train=>train.cars.filter(car=>car.state.kind==='inside').map(car=>car.id)));
        // A car that has left the map stays hidden until the scene drops it too.
        for(const [id,car] of this.lastMoving)if(!present.has(id)&&(inside.has(id)||car.edge==='leaving'))
          moving.push(car.edge==='leaving'?{...car,progress:1}:car);
      }
      this.needsFrame ||= !landValues&&this.motion.hasActiveTravel;
      const completed=this.terrainViewport?.presentation??{scene:this.terrainScene,operations:this.terrainScene.operations};
      this.motionPainted=false;
      const centerX=Math.trunc((read.map.height-1)/2);
      if(gl) {
        const cars=this.renderCatalog&&moving.length&&'index' in completed
          ?this.compositor.layers(this.terrainView,width,height,completed.scene,completed.operations,this.renderCatalog,moving,read.map.width,centerX,completed.index as TerrainOperationIndex):undefined;
        count=gl.paint(this.terrainView,width,height,dpr,cars?.hidden??new Set(),cars?.layers??[]);
        ctx.clearRect(0,0,width,height);
        this.motionPainted=!!cars?.hidden.size;
        this.canvas.dataset.movingCars=String(cars?.hidden.size??0);this.canvas.dataset.motionOperations=String(cars?.operations??0);
      }else if(this.renderCatalog&&moving.length) {
        const stats=this.compositor.draw(ctx,this.terrainView,width,height,completed.scene,completed.operations,this.renderCatalog,moving,read.map.width,centerX,'view' in completed?completed as unknown as {view:import('./content-recipes.ts').View;width:number;height:number}:undefined);
        this.motionPainted=stats.cars>0;
        this.canvas.dataset.movingCars=String(stats.cars);this.canvas.dataset.motionOperations=String(stats.operations);
      }else {this.canvas.dataset.movingCars='0';this.canvas.dataset.motionOperations='0';}
      this.lastMoving=new Map((this.motionPainted?moving:[]).map(car=>[car.carId,car]));
      this.canvas.dataset.trainMotion=this.motionPainted?'smooth':'discrete';
      this.canvas.dataset.trainMotionPhase=this.motionPainted?(this.motion.buffering?'buffering':'playing'):'discrete';
      this.canvas.dataset.trainMotionPose=this.motionPainted&&moving[0]?JSON.stringify(this.compositor.position(moving[0].carId)):'';
      const weatherKind=options.weather??'clear';
      const weatherEffects=options.weatherEffects??'changing';
      const displayedWeather=resolveDisplayedWeather(weatherKind,weatherEffects);
      const weatherEnabled=!landValues&&weatherEffects!=='alwaysSunny';
      // Follow the artwork on screen, not the requested time of day: the scene for
      // nightfall takes some frames to prepare, and the shade must last until it shows.
      const weatherResult=this.weatherOverlay.draw(ctx,{kind:displayedWeather,enabled:weatherEnabled,night:completed.scene.night,reducedMotion:options.reducedMotion===true,now:options.motionTime??start,camera,width,height});
      this.needsFrame ||= weatherResult.animating;
      this.canvas.dataset.weather=weatherKind;
      this.canvas.dataset.weatherRendered=weatherResult.rendered;
      this.canvas.dataset.weatherEffects=weatherEffects;
      const selected=options.selection;
      const selectedPosition=selected?.kind==='train'&&'carId' in selected
        ?(this.motionPainted?this.compositor.position(selected.carId):undefined)??read.mixed?.fleet?.trains.find(t=>t.id===selected.id)?.cars.find(c=>c.id===selected.carId)?.state.location??undefined:selected?.position;
      this.canvas.dataset.landValueMap=landValues&&this.terrainPreparedKey===key?landValues.key:'';
      const probe=options.landProbeAt;
      if(landValues&&probe&&probe.z<=options.heightCut) {
        const p=toScreen(probe,camera,width,height,this.space),rx=16*camera.zoom,ry=8*camera.zoom;
        ctx.beginPath();ctx.moveTo(p.x-rx,p.y);ctx.lineTo(p.x,p.y-ry);ctx.lineTo(p.x+rx,p.y);ctx.lineTo(p.x,p.y+ry);ctx.closePath();
        ctx.strokeStyle='#202020';ctx.lineWidth=3;ctx.stroke();ctx.strokeStyle='#ffffff';ctx.lineWidth=1.5;ctx.stroke();
      }
      for(const [position,color] of [[options.preview,'#126e79'],[selectedPosition,'#ffeaa0']] as const) {
        // The heatmap hides what a selection marks; only its own probe outline shows.
        if(!position||landValues||position.z>options.heightCut)continue;
        const q={x:16*(position.x-Math.trunc((read.map.height-1)/2)+position.y)+16,y:8*(position.y-position.x+Math.trunc((read.map.height-1)/2))-16*position.z+8};
        const p={x:(q.x-camera.x)*camera.zoom+width/2,y:(q.y-camera.y)*camera.zoom+height/2},z=camera.zoom;
        ctx.beginPath();ctx.moveTo(p.x,p.y-8*z);ctx.lineTo(p.x+16*z,p.y);ctx.lineTo(p.x,p.y+8*z);ctx.lineTo(p.x-16*z,p.y);ctx.closePath();ctx.strokeStyle=color;ctx.lineWidth=2;ctx.stroke();
      }
      const brush=options.terrainBrush,brushShown=!!brush&&brush.size>1&&brush.position.z<=options.heightCut;
      this.canvas.dataset.terrainBrush=brushShown?`${brush.position.x},${brush.position.y},${brush.size}`:'';
      if(brushShown){
        // Every corner that will change, and the square around them along the ground.
        const at=(p:import('../generated/contracts.ts').Position)=>{const q=terrainCornerPoint(read,p);return q&&{x:(q.x-camera.x)*camera.zoom+width/2,y:(q.y-camera.y)*camera.zoom+height/2};};
        const corners=brushCorners(brush.position,brush.size),xs=corners.map(p=>p.x),ys=corners.map(p=>p.y);
        const left=Math.min(...xs),right=Math.max(...xs),top=Math.min(...ys),bottom=Math.max(...ys),z=brush.position.z,rim=[];
        for(let x=left;x<right;x++)rim.push({x,y:top,z});for(let y=top;y<bottom;y++)rim.push({x:right,y,z});
        for(let x=right;x>left;x--)rim.push({x,y:bottom,z});for(let y=bottom;y>top;y--)rim.push({x:left,y,z});
        ctx.beginPath();for(const p of rim){const q=at(p);if(q)ctx.lineTo(q.x,q.y);}ctx.closePath();
        ctx.strokeStyle='#126e79';ctx.lineWidth=2;ctx.stroke();
        ctx.beginPath();for(const p of corners){const q=at(p);if(q){ctx.moveTo(q.x+2*camera.zoom,q.y);ctx.arc(q.x,q.y,2*camera.zoom,0,2*Math.PI);}}
        ctx.fillStyle='#126e79';ctx.fill();ctx.strokeStyle='#ffeaa0';ctx.lineWidth=1;ctx.stroke();
      }
      const vertex=options.terrainCorner&&terrainCornerPoint(read,options.terrainCorner);
      this.canvas.dataset.terrainCorner=options.terrainCorner?`${options.terrainCorner.x},${options.terrainCorner.y}`:'';
      if(vertex&&options.terrainCorner!.z<=options.heightCut){
        const x=(vertex.x-camera.x)*camera.zoom+width/2,y=(vertex.y-camera.y)*camera.zoom+height/2;
        ctx.beginPath();ctx.arc(x,y,5.5*camera.zoom,0,2*Math.PI);
        ctx.fillStyle='#ffeaa0aa';ctx.fill();ctx.strokeStyle='#126e79';ctx.lineWidth=2;ctx.stroke();
        ctx.beginPath();ctx.arc(x,y,2*camera.zoom,0,2*Math.PI);ctx.fillStyle='#126e79';ctx.fill();
      }
      const land=options.landPreview;
      const water=options.heightCut>=read.map.levels-1?read.terrain!.waterLevel:0;
      // The ghosts of the tools below: the art each quote would build, in place of an outline
      // where the art can be prepared. Illegal work and removals have only the outline.
      const ghostCatalog=this.renderCatalog,ghostCenterX=Math.trunc((read.map.height-1)/2);
      const quoteKey=(preview:object|undefined)=>preview&&ghostCatalog?JSON.stringify([read.worldEpoch,previewId(preview),variant,options.heightCut,water]):'';
      const drawGhost=(ghost:MapGhost)=>ghost.draw(ctx,this.terrainView!,width,height);
      this.landGhost.update(quoteKey(land),async()=>{
        const needed=[land!.query.definition,...land!.cells.map(c=>c.definition)].flatMap(d=>d&&d.packId!==bundledPackId?[d.recipeId]:[]);
        const loaded=landPropertyArt(await withRecipes(ghostCatalog!,new Set(needed)));
        const layers=land!.query.action==='fence'?fencePreviewLayers(loaded,land!,ghostCenterX,options.heightCut,water):
          [...creekPreviewLayers(loaded,land!,ghostCenterX,options.heightCut,water),...coverPreviewLayers(loaded,land!,ghostCenterX,options.heightCut,water)];
        return layers.length?this.terrainCache.ready(loaded,layers,variant):undefined;
      });
      // Bought land keeps its tint: its art can look the same as the ground around it.
      const landCovered=!!land&&land.query.action!=='buy'&&this.landGhost.covers;
      for(const site of options.terrainSites??[]) {
        if(site.position.z>options.heightCut||landCovered&&!site.skipped)continue;
        const p=toScreen(site.position,camera,width,height,this.space);ctx.strokeStyle=site.skipped?'#b00020':options.remove?'#bf4a19':'#126e79';ctx.fillStyle=site.skipped?'#b0002030':options.remove?'#bf4a1940':'#126e7940';ctx.lineWidth=2;
        ctx.beginPath();ctx.moveTo(p.x,p.y-8*camera.zoom);ctx.lineTo(p.x+16*camera.zoom,p.y);ctx.lineTo(p.x,p.y+8*camera.zoom);ctx.lineTo(p.x-16*camera.zoom,p.y);ctx.closePath();ctx.fill();ctx.stroke();
      }
      drawGhost(this.landGhost);
      const fencePreview=land?.query.action==='fence',creekPreview=land?.cells.some(c=>c.creekConnections!==undefined)===true;
      this.canvas.dataset.creekGhostCells=String(creekPreview?this.landGhost.size:0);
      this.canvas.dataset.fenceGhostEdges=String(fencePreview?this.landGhost.size:0);
      this.canvas.dataset.coverGhostSprites=String(fencePreview||creekPreview?0:this.landGhost.size);
      // The ghost uses the server's exact visited cells and patterns. A height
      // cut hides the overlay at that level just as it hides constructed rail.
      ctx.save();
      const removal=options.removalPath??[];
      this.canvas.dataset.removalPathCells=String(removal.length);
      if(removal.length>1){
        ctx.strokeStyle='#bf4a19';ctx.lineWidth=2;ctx.setLineDash([5,3]);ctx.beginPath();let started=false;
        for(const position of removal){
          if(position.z>options.heightCut)continue;
          const p=toScreen(position,camera,width,height,this.space);
          if(started)ctx.lineTo(p.x,p.y);else{ctx.moveTo(p.x,p.y);started=true;}
        }
        ctx.stroke();ctx.setLineDash([]);
      }
      const limits=read.mixed?.speedLimits;
      this.canvas.dataset.speedLimitCells=String(limits?new Set([...limits.low,...limits.medium,...limits.fast].map(p=>`${p.x},${p.y},${p.z}`)).size:0);
      const platform=options.platformPreview;
      const station=options.cityPreview??options.stationPreview;
      const ghost=station??platform;
      this.canvas.dataset.cityGhostCells=String(options.cityPreview?.positions.length??0);
      this.canvas.dataset.stationGhostCells=String(ghost?.positions.length??0);
      const stationType=station?[...stationDefinitions,...fixedCityDefinitions.map(d=>({...d,height:d.minimumHeight}))].find(d=>d.reference.recipeId===station.query.definition?.recipeId):undefined;
      const stationCap=station&&stationType&&(!('kind' in stationType)||stationType.kind!=='half')&&options.heightCut!==read.map.levels-1&&options.heightCut<station.query.position.z+(options.cityPreview?.query.height??stationType.height);
      this.stationGhost.update(quoteKey(ghost?.legal&&!stationCap&&ghost.query.action==='place'?ghost:undefined),async()=>{
        const entries=platform?('from' in platform.query?passageGhost(read,platform as import('../generated/contracts.ts').PassagePreview):'secondLane' in platform.query?widePlatformGhost(platform.query,platform.positions):thinPlatformGhost(platform.query,platform.positions)):[{position:station!.query.position,recipeId:station!.query.definition!.recipeId}];
        const catalog=await withRecipes(ghostCatalog!,entries.map(e=>e.recipeId));
        const layers=traversal(entries.flatMap(e=>{const recipe=catalog.renderRecipes.find(r=>r.id===e.recipeId);if(!recipe)throw new Error('Preview recipe unavailable');const p=e.position;return instantiate(recipe,'station-preview',[p.x-Math.trunc((read.map.height-1)/2),p.y,p.z],{height:options.cityPreview?.query.height,...(options.cityPreview?.query.half?{selectors:{direction:options.cityPreview.query.half.direction,side:options.cityPreview.query.half.side==='fore'?0:1,color:options.cityPreview.query.half.color}}:{})}).map(l=>'stage' in e?{...l,frame:{...l.frame,stage:e.stage as number}}:l);})).filter(l=>l.position[2]<=options.heightCut&&(options.heightCut!==read.map.levels-1||l.position[2]>=read.terrain!.waterLevel));
        return this.terrainCache.ready(catalog,layers,variant);
      });
      this.canvas.dataset.stationGhostReady=ghost?.legal&&(ghost.query.action==='remove'||stationCap||this.stationGhost.ready)?'true':'false';
      const cityHalf=options.cityPreview?.query.half;
      let halfOverlayTag='';
      if(ghost){
        ctx.save();
        const ghostPositions=ghost.positions.length?ghost.positions:['from' in ghost.query?ghost.query.from:ghost.query.position];
        const strokeColor=ghost.legal?(ghost.query.action==='remove'?'#bf4a19':'#087e63'):'#b00020';
        if(cityHalf){
          // The sprite alone does not say which half or front it takes, so this cursor stays.
          // Draw the half-voxel cursor under the ghost sprite (ExAV HVControllerImpl / HVCursor parity):
          // place mode shades the active half inside the full tile diamond and marks the front edge;
          // remove mode highlights only the targeted half parallelogram.
          for(const position of ghostPositions){
            if(position.z>options.heightCut)continue;
            const existing=ghost.query.action==='remove'?fixedCityAt(read,position):undefined;
            const overlayDirection=existing?.halves.find(h=>h.side===cityHalf.side)?.direction??existing?.halves[0]?.direction??cityHalf.direction;
            halfOverlayTag=`${ghost.query.action}:${cityHalf.side}:${overlayDirection}`;
            const p=toScreen(position,camera,width,height,this.space),rx=16*camera.zoom,ry=8*camera.zoom;
            const poly=halfVoxelPolygon(overlayDirection,cityHalf.side,p,rx,ry);
            ctx.beginPath();ctx.moveTo(poly[0].x,poly[0].y);ctx.lineTo(poly[1].x,poly[1].y);ctx.lineTo(poly[2].x,poly[2].y);ctx.lineTo(poly[3].x,poly[3].y);ctx.closePath();
            ctx.fillStyle=ghost.legal?(ghost.query.action==='remove'?'rgba(191,74,25,0.42)':'rgba(8,126,99,0.32)'):'rgba(176,0,32,0.32)';
            ctx.fill();
            ctx.strokeStyle=strokeColor;ctx.lineWidth=2;ctx.stroke();
            if(ghost.query.action==='place'){
              ctx.beginPath();ctx.moveTo(p.x-rx,p.y);ctx.lineTo(p.x,p.y-ry);ctx.lineTo(p.x+rx,p.y);ctx.lineTo(p.x,p.y+ry);ctx.closePath();
              ctx.lineWidth=1.5;ctx.stroke();
              const front=halfVoxelFrontEdge(overlayDirection,cityHalf.side,p,rx,ry);
              ctx.beginPath();ctx.moveTo(front.a.x,front.a.y);ctx.lineTo(front.b.x,front.b.y);
              ctx.lineWidth=3;ctx.stroke();
              const mx=(front.a.x+front.b.x)/2,my=(front.a.y+front.b.y)/2;
              const len=Math.hypot(front.out.x,front.out.y)||1,ux=front.out.x/len,uy=front.out.y/len;
              const tick=Math.max(4,4.5*camera.zoom);
              ctx.beginPath();ctx.moveTo(mx,my);ctx.lineTo(mx+ux*tick,my+uy*tick);
              ctx.lineWidth=2;ctx.stroke();
            }
          }
          drawGhost(this.stationGhost);
        }else{
          drawGhost(this.stationGhost);
          ctx.strokeStyle=strokeColor;ctx.lineWidth=2;
          if(!this.stationGhost.covers)for(const position of ghostPositions){
            if(position.z>options.heightCut)continue;
            const p=toScreen(position,camera,width,height,this.space),rx=16*camera.zoom,ry=8*camera.zoom;
            ctx.beginPath();ctx.moveTo(p.x-rx,p.y);ctx.lineTo(p.x,p.y-ry);ctx.lineTo(p.x+rx,p.y);ctx.lineTo(p.x,p.y+ry);ctx.closePath();if(stationCap&&position.z===('from' in ghost.query?ghost.query.from:ghost.query.position).z){ctx.fillStyle='#808080';ctx.fill();}ctx.stroke();
          }
        }
        ctx.strokeStyle=strokeColor;ctx.lineWidth=2;
        for(const loss of station?.losses??[]){const p=toScreen(loss.position,camera,width,height,this.space);ctx.beginPath();ctx.moveTo(p.x-5,p.y-5);ctx.lineTo(p.x+5,p.y+5);ctx.moveTo(p.x+5,p.y-5);ctx.lineTo(p.x-5,p.y+5);ctx.stroke();}
        ctx.restore();
      }
      this.canvas.dataset.cityHalfOverlay=halfOverlayTag;
      const rail=options.railPreview;
      const road=rail?.legal&&(rail.query.infrastructure==='road'||(rail.query.infrastructure==='car'||rail.query.infrastructure==='accessory')&&rail.query.action==='lay')?rail:undefined;
      this.roadGhost.update(quoteKey(road),async()=>{
        const {query,cells}=road!,needed=new Set<string>();
        if(query.infrastructure==='car'&&query.carType)needed.add(query.carType);
        if(query.infrastructure==='accessory'&&query.accessoryType)needed.add(query.accessoryType);
        if(query.roadDefinition)needed.add(query.roadDefinition.recipeId);
        for(const cell of cells)if(cell.afterRoad)needed.add(cell.afterRoad.definition.recipeId);
        const catalog=await withRecipes(ghostCatalog!,needed);
        const layers=query.infrastructure==='car'?roadCarPreviewLayers(catalog,road!,read,ghostCenterX,options.heightCut):query.infrastructure==='accessory'?roadAccessoryPreviewLayers(catalog,road!,read,ghostCenterX,options.heightCut):roadPreviewLayers(catalog,road!,read,ghostCenterX,options.heightCut,water);
        return this.terrainCache.ready(catalog,layers,variant);
      });
      drawGhost(this.roadGhost);
      const track=rail?.legal&&!road&&rail.query.action==='lay'?rail:undefined;
      this.railGhost.update(quoteKey(track),async()=>{
        const catalog=speedLimitCatalog(await withRecipes(ghostCatalog!,railPreviewRecipes(track!)));
        return this.terrainCache.ready(catalog,railPreviewLayers(catalog,track!,ghostCenterX,options.heightCut,water),variant);
      });
      drawGhost(this.railGhost);
      this.canvas.dataset.railGhostSprites=String(this.railGhost.size);
      this.canvas.dataset.roadGhostCells=String(this.roadGhost.size);
      if(rail){
        ctx.strokeStyle=rail.legal?(rail.query.action==='remove'?'#bf4a19':'#087e63'):'#b00020';ctx.lineWidth=3;
        const covered=rail.query.action==='lay'&&(this.railGhost.covers||this.roadGhost.covers);
        ctx.beginPath();let started=false;
        // Rejected topology can have no cells. Keep the requested segments
        // visible so the invalid route still has clear feedback on the map.
        const route=covered?[]:rail.cells.length?rail.cells.map(cell=>cell.position):rail.legal?[]:[rail.query.from,...(rail.query.via??[]),rail.query.to];
        if(!covered&&rail.legal&&rail.query.via?.length&&rail.query.from.x===rail.query.to.x&&rail.query.from.y===rail.query.to.y&&rail.query.from.z===rail.query.to.z)route.push(rail.query.from);
        for(const position of route){
          if(position.z>options.heightCut)continue;
          const p=toScreen(position,camera,width,height,this.space);
          if(started)ctx.lineTo(p.x,p.y);else {ctx.moveTo(p.x,p.y);started=true;}
        }
        ctx.stroke();
        for(const loss of rail.losses){
          // A tunnel always takes the hill on its way: a cross on every voxel would say nothing.
          if(loss.position.z>options.heightCut||covered&&rail.query.infrastructure==='tunnel'&&loss.kind==='reclamation')continue;
          const p=toScreen(loss.position,camera,width,height,this.space),r=5*camera.zoom;
          ctx.beginPath();ctx.moveTo(p.x-r,p.y-r);ctx.lineTo(p.x+r,p.y+r);ctx.moveTo(p.x+r,p.y-r);ctx.lineTo(p.x-r,p.y+r);ctx.stroke();
        }
      }
      const slope=options.slopePreview,space=this.space;
      this.slopeGhost.update(quoteKey(slope?.legal&&slope.query.action==='lay'?slope:undefined),async()=>
        this.terrainCache.ready(ghostCatalog!,slopePreviewLayers(ghostCatalog!,slope!,ghostCenterX,options.heightCut,water),variant));
      drawGhost(this.slopeGhost);
      this.canvas.dataset.slopeGhostSprites=String(this.slopeGhost.size);
      this.canvas.dataset.slopeGhostCells=String(slope?.members.length??0);
      if(slope){
        ctx.strokeStyle=slope.legal?(slope.query.action==='remove'?'#bf4a19':'#087e63'):'#b00020';
        ctx.lineWidth=2;
        const diamond=(position:Position)=>{
          if(position.z>options.heightCut)return;
          const p=toScreen(position,camera,width,height,space),rx=14*camera.zoom,ry=7*camera.zoom;
          ctx.beginPath();ctx.moveTo(p.x-rx,p.y);ctx.lineTo(p.x,p.y-ry);ctx.lineTo(p.x+rx,p.y);ctx.lineTo(p.x,p.y+ry);ctx.closePath();ctx.stroke();
        };
        if(!this.slopeGhost.covers){
          for(const m of slope.members){ctx.setLineDash(m.kind==='traffic'?[]:[5,3]);diamond(m.position);}
          ctx.setLineDash([1,3]);for(const p of slope.addedPiers)diamond(p);
          ctx.setLineDash([]);
        }
        for(const loss of slope.losses){
          if(loss.position.z>options.heightCut)continue;
          const p=toScreen(loss.position,camera,width,height,this.space),r=5*camera.zoom;
          ctx.beginPath();ctx.moveTo(p.x-r,p.y-r);ctx.lineTo(p.x+r,p.y+r);ctx.moveTo(p.x+r,p.y-r);ctx.lineTo(p.x-r,p.y+r);ctx.stroke();
        }
      }
      const outline=options.placementOutline;
      this.trainGhost.update(quoteKey(outline?.legal?outline.train:undefined),async()=>
        this.terrainCache.ready(ghostCatalog!,trainPreviewLayers(ghostCatalog!,read,outline!.train!,variant,ghostCenterX,options.heightCut),variant));
      drawGhost(this.trainGhost);
      this.canvas.dataset.trainGhostSprites=String(this.trainGhost.size);
      this.canvas.dataset.placementOutline=outline?`${outline.legal?'legal':'illegal'} ${outline.cells.map(c=>`${c.x},${c.y},${c.z}`).join(' ')}`:'';
      if(outline&&!this.trainGhost.covers){
        ctx.strokeStyle=outline.legal?'#087e63':'#b00020';ctx.fillStyle=outline.legal?'#0c9c8840':'#b0002040';ctx.lineWidth=2;
        for(const cell of outline.cells){
          if(cell.z>options.heightCut)continue;
          const p=toScreen(cell,camera,width,height,this.space),rx=14*camera.zoom,ry=7*camera.zoom;
          ctx.beginPath();ctx.moveTo(p.x-rx,p.y);ctx.lineTo(p.x,p.y-ry);ctx.lineTo(p.x+rx,p.y);ctx.lineTo(p.x,p.y+ry);ctx.closePath();ctx.fill();ctx.stroke();
        }
      }
      const signals=options.signalOverlay;
      this.canvas.dataset.reservedCells=String(signals?.reserved.length??0);
      this.canvas.dataset.signalLinks=(signals?.links??[]).map(l=>[l.signal,l.point].map(p=>`${p.x},${p.y},${p.z}`).join('>')).join(' ');
      ctx.fillStyle='#e8a01a66';
      for(const cell of signals?.reserved??[]){
        if(cell.z>options.heightCut)continue;
        const p=toScreen(cell,camera,width,height,this.space),rx=14*camera.zoom,ry=7*camera.zoom;
        if(p.x< -rx||p.x>width+rx||p.y< -ry||p.y>height+ry)continue;
        ctx.beginPath();ctx.moveTo(p.x-rx,p.y);ctx.lineTo(p.x,p.y-ry);ctx.lineTo(p.x+rx,p.y);ctx.lineTo(p.x,p.y+ry);ctx.closePath();ctx.fill();
      }
      for(const {signal,point} of signals?.links??[]){
        if(Math.min(signal.z,point.z)>options.heightCut)continue;
        const a=toScreen(signal,camera,width,height,this.space),b=toScreen(point,camera,width,height,this.space);
        // A light edge keeps the line visible on dark ground and at night. The dot marks the point.
        for(const [stroke,lineWidth] of [['#fff',4],['#8a2be2',2]] as const){
          ctx.strokeStyle=stroke;ctx.lineWidth=lineWidth;ctx.beginPath();ctx.moveTo(a.x,a.y);ctx.lineTo(b.x,b.y);ctx.stroke();
          ctx.beginPath();ctx.arc(b.x,b.y,4,0,Math.PI*2);ctx.stroke();
        }
        ctx.fillStyle='#8a2be2';ctx.fill();
      }
      const drawnArrows:string[]=[];
      for(const {position,heading,ruled} of options.junctionArrows??[]){
        if(position.z>options.heightCut)continue;
        const p=toScreen(position,camera,width,height,this.space),margin=16*camera.zoom;
        if(p.x< -margin||p.x>width+margin||p.y< -margin||p.y>height+margin)continue;
        drawDirectionArrow(ctx,heading,p.x,p.y,camera.zoom,{lift:2,dark:ruled});
        drawnArrows.push(`${position.x},${position.y},${position.z}:${heading}${ruled?':rules':''}`);
      }
      this.canvas.dataset.junctionArrows=drawnArrows.join(' ');
      this.canvas.dataset.railPoints=(options.railPoints??[]).map(p=>`${p.x},${p.y},${p.z}`).join(' ');
      const illegalRoute=rail?.legal===false||slope?.legal===false;
      for(const position of options.railPoints??[]){
        if(position.z>options.heightCut)continue;
        const p=toScreen(position,camera,width,height,this.space);
        ctx.fillStyle=illegalRoute?'#ffe3e8':'#fff';ctx.strokeStyle=illegalRoute?'#b00020':'#126e79';ctx.lineWidth=2;ctx.beginPath();ctx.arc(p.x,p.y,5,0,Math.PI*2);ctx.fill();ctx.stroke();
      }
      ctx.restore();
      if(options.preview && options.rectangleEnd && options.preview.z<=options.heightCut){
        const a=options.preview,b=options.rectangleEnd;
        const vertices=[a,{x:b.x,y:a.y,z:a.z},b,{x:a.x,y:b.y,z:a.z}];
        ctx.beginPath();vertices.forEach((v,i)=>{const p=toScreen(v,camera,width,height,this.space!);if(i)ctx.lineTo(p.x,p.y);else ctx.moveTo(p.x,p.y);});
        ctx.closePath();ctx.strokeStyle='#126e79';ctx.lineWidth=2;ctx.stroke();
      }
      const stationLabels=options.stationLabels;
      if(stationLabels?.visible){
        ctx.save();ctx.font=labelFont(stationLabels);ctx.textAlign='center';ctx.textBaseline='top';
        for(const p of stationNamePositions(read)) {
          const x=(p.x-camera.x)*camera.zoom+width/2,y=(p.y-camera.y)*camera.zoom+height/2;
          if(x< -256||x>width+256||y< -labelPixels(stationLabels.size)||y>height)continue;
          ctx.fillStyle='#000000';ctx.fillText(p.name,x+1,y+1);ctx.fillStyle=stationLabels.color;ctx.fillText(p.name,x,y);
        }ctx.restore();
      }
      const labels=options.trainLabels;
      if(labels?.visible&&!landValues){
        ctx.save();ctx.font=labelFont(labels);ctx.textAlign='center';ctx.textBaseline='bottom';
        for(const train of read.mixed?.fleet?.trains??[]){
          const head=train.cars[0];if(head.state.kind!=='inside'||head.state.location!.z>options.heightCut)continue;
          const center=this.trainCenter(train.id);if(!center)continue;
          const x=(center.x-camera.x)*camera.zoom+width/2,y=(center.y-camera.y)*camera.zoom+height/2-14*camera.zoom;
          if(x< -256||x>width+256||y<0||y>height+labelPixels(labels.size))continue;
          ctx.lineWidth=3;ctx.strokeStyle='#202020';ctx.strokeText(train.name,x,y);ctx.fillStyle=labels.color;ctx.fillText(train.name,x,y);
        }ctx.restore();
      }
      const head=read.mixed?.fleet?.trains.find(t=>t.id===options.directionTrainId)?.cars[0].state;
      const arrow=head?.kind==='inside'&&head.location!.z<=options.heightCut?this.trainCenter(options.directionTrainId!):undefined;
      this.canvas.dataset.directionArrow=arrow?String(head!.heading):'';
      if(arrow)drawDirectionArrow(ctx,head!.heading!,(arrow.x-camera.x)*camera.zoom+width/2,(arrow.y-camera.y)*camera.zoom+height/2,camera.zoom);
      this.canvas.dataset.drawn=String(count);this.canvas.dataset.culled=String(Math.max(0,this.terrainScene.operations.length-count));
      this.canvas.dataset.paintMs=(performance.now()-start).toFixed(2);
      this.canvas.dataset.zoom=camera.zoom.toFixed(3);this.canvas.dataset.camera=`${camera.x.toFixed(1)},${camera.y.toFixed(1)}`;
      this.canvas.dataset.coordinateSystem=read.map.coordinateSystem;this.canvas.dataset.ruleset=read.ruleset;this.canvas.dataset.worldEpoch=read.worldEpoch;
      this.canvas.dataset.headings='';
      this.canvas.dataset.terrainVariant=`${variant.season}/${variant.night?'night':'day'}`;
      this.canvas.dataset.hideTrees=String(variant.hideTrees);this.canvas.dataset.showPassengers=String(showPassengers);
      this.canvas.dataset.terrainCut=String(options.heightCut);
      return true;
    }
    this.terrainKey='';this.terrainWorldKey='';this.terrainScene=undefined;this.dropViewport();this.terrainView=undefined;
    const space=this.space;
    const screen=(p:Position)=>toScreen(p,camera,width,height,space);
    const zoom=camera.zoom;
    const diamond=(p:Point,color:string,stroke?:string) => {
      ctx.beginPath(); ctx.moveTo(p.x,p.y-8*zoom);ctx.lineTo(p.x+16*zoom,p.y);ctx.lineTo(p.x,p.y+8*zoom);ctx.lineTo(p.x-16*zoom,p.y);ctx.closePath();
      ctx.fillStyle=color;ctx.fill();if(stroke){ctx.strokeStyle=stroke;ctx.lineWidth=1;ctx.stroke();}
    };
    for(const cell of space.ground()) {
      const {x,y}=cell, p=screen(cell);
      if(!visible(p.x-16*zoom,p.y-8*zoom,32*zoom,16*zoom,width,height)){culled++;continue;}
      const color=options.night?'#263b35':options.season==='winter'?'#e5ecea':(x+y)%2?'#aec49f':'#b5c9a6';
      diamond(p,color,options.night?'#30463b':'#a1b795');drawn++;
    }
    for(const item of this.items) {
      if(item.position.z>options.heightCut) continue;
      const p=screen(item.position);
      const building=this.buildings.get(item.id);
      const cut=item.kind==='building' && building && building.position.z+building.height-1>options.heightCut;
      if(cut) {
        if(item.position.z!==building.position.z) continue;
        if(!visible(p.x-16*zoom,p.y-8*zoom,32*zoom,16*zoom,width,height)){culled++;continue;}
        diamond(p,'#d7b883','#705c42');this.hits.push({item:{...item,cut:true},...p});drawn++;continue;
      }
      if(!visible(p.x-20*zoom,p.y-20*zoom,40*zoom,40*zoom,width,height)){culled++;continue;}
      if(item.kind==='train'&&item.heading!==undefined) {
        // Spatial marker for diagonal headings until P2 supplies canonical car frames.
        const d=offset(item.heading), dx=16*(d.x+d.y),dy=8*(d.y-d.x),length=Math.hypot(dx,dy);
        const ux=dx/length,uy=dy/length;
        ctx.beginPath();ctx.moveTo(p.x+ux*12*zoom,p.y+uy*12*zoom);
        ctx.lineTo(p.x-ux*9*zoom-uy*5*zoom,p.y-uy*9*zoom+ux*5*zoom);
        ctx.lineTo(p.x-ux*9*zoom+uy*5*zoom,p.y-uy*9*zoom-ux*5*zoom);ctx.closePath();ctx.fillStyle='#e3c65e';ctx.fill();
      } else if(item.shape) {
        diamond(p,options.night?'#444548':'#b5b7ad');
        // Draw each port as a connected half rail. Curves/junctions follow the host topology.
        for(const port of (normalPorts(item.shape)??[]).map(offset)) {
          const q={x:8*(port.x+port.y),y:4*(port.y-port.x)},base={x:0,y:0};
          ctx.beginPath();ctx.moveTo(p.x,p.y);ctx.lineTo(p.x+(q.x-base.x)*zoom,p.y+(q.y-base.y)*zoom);
          ctx.strokeStyle=options.night?'#a4b0b5':'#44575c';ctx.lineWidth=5*zoom;ctx.stroke();
          ctx.strokeStyle='#e1dacc';ctx.lineWidth=zoom;ctx.stroke();
        }
        if(item.shape==='buffer'){ctx.fillStyle='#b8593c';ctx.fillRect(p.x-3*zoom,p.y-4*zoom,6*zoom,8*zoom);}
      } else if(item.kind==='station') {
        ctx.fillStyle=options.night?'#aaa277':'#f1d58c';ctx.fillRect(p.x-16*zoom,p.y-15*zoom,32*zoom,7*zoom);
      }
      this.hits.push({item,...p});drawn++;
    }
    if(options.preview && options.preview.z<=options.heightCut) {
      const p=screen(options.preview);
      if(options.anchor) {
        const a=screen(options.anchor);ctx.beginPath();ctx.moveTo(a.x,a.y);ctx.lineTo(p.x,p.y);ctx.strokeStyle='#126e79';ctx.lineWidth=zoom;ctx.stroke();
        diamond(a,'#ffffff33','#126e79');
      }
      diamond(p,options.remove?'#d86a5377':'#4ba2a177','#fff');
      ctx.strokeStyle=options.remove?'#b63128':'#126e79';ctx.lineWidth=3*zoom;
      if(options.remove){ctx.beginPath();ctx.moveTo(p.x-7*zoom,p.y-4*zoom);ctx.lineTo(p.x+7*zoom,p.y+4*zoom);ctx.moveTo(p.x+7*zoom,p.y-4*zoom);ctx.lineTo(p.x-7*zoom,p.y+4*zoom);ctx.stroke();}
    }
    if(options.selection) {
      const selected=options.selection;
      const position=selected.kind==='train'?this.read.trains.find(train=>train.id===selected.id)?.position:selected.position;
      if(position&&position.z<=options.heightCut)diamond(screen(position),'#ffffff22','#ffeaa0');
    }
    this.canvas.dataset.drawn=String(drawn);this.canvas.dataset.culled=String(culled);
    this.canvas.dataset.paintMs=(performance.now()-start).toFixed(2);
    this.canvas.dataset.zoom=camera.zoom.toFixed(3);this.canvas.dataset.camera=`${camera.x.toFixed(1)},${camera.y.toFixed(1)}`;
    this.canvas.dataset.assets='ready';
    this.canvas.dataset.coordinateSystem=this.read.map.coordinateSystem;
    this.canvas.dataset.ruleset=this.read.ruleset;
    this.canvas.dataset.worldEpoch=this.read.worldEpoch;
    this.canvas.dataset.headings=this.read.trains.flatMap(train=>train.carHeadings).join(',');
    return true;
  }
  /** Controller geometry from the same completed scene as the visible pixels. */
  pickLocation(p:Point,policy:RailwayPickPolicy):Position|undefined {
    if(!this.read||!(isTerrainWorld(this.read)||isMixedWorld(this.read))||this.terrainError||!this.terrainScene||!this.terrainView)return;
    return this.terrainViewport?this.terrainViewport.pickLocation(p,this.terrainView,policy):this.terrainScene.pickLocation(p,this.terrainView,policy);
  }
  pick(p:Point,zoom:number):Selection|undefined {
    if(this.read&&(isTerrainWorld(this.read)||isMixedWorld(this.read))) {
      if(this.terrainError||!this.terrainScene||!this.terrainView)return;
      if(this.motionPainted)return this.compositor.pick(p,this.terrainView);
      return this.terrainViewport?this.terrainViewport.pick(p,this.terrainView):this.terrainScene.pick(p,this.terrainView);
    }
    for(let i=this.hits.length-1;i>=0;i--) {
      const {item,x,y}=this.hits[i]; let hit=false;
      if(item.kind==='station') hit=Math.abs(p.x-x)<=16*zoom && p.y>=y-15*zoom && p.y<=y-8*zoom;
      else hit=Math.abs(p.x-x)/(16*zoom)+Math.abs(p.y-y)/(8*zoom)<=1;
      if(hit)return {kind:item.kind,id:item.id,position:item.position};
    }
  }
}
