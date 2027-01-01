import type { SnapshotRead as Snapshot } from './live-mixed-state.ts';
import {landPropertyArt} from './land-property-art.ts';
import {crossingCatalog,isCrossing} from './crossing-art.ts';
import {CityRenderPlan,type CityTarget,type FenceTarget} from './city-renderer.ts';
import { speedLimitCatalog } from './speed-limit-display.ts';
import { terrainLookup, terrainChangedColumns } from './terrain-state.ts';
// Stable ExAV 2.1.1.12: QuarterViewDrawer, MountainVoxel.drawGround/drawTrees,
// TerraceVoxel.draw and ColorMap. Original authors; LGPL-2.1-or-later.
import type { Position, TerrainOccupant } from '../generated/contracts.ts';
import { WorldSpace, move, type Point } from './map-geometry.ts';
import { RecipeImageCache, RasterCache, rasterKey, rasterName, rasterPair, creekArtConnection, missingArtRecipes, pixelPhase, placeholderBounds, type RenderCatalog, type Layer, type Variant, type ReadyScene, type SpriteImage, type View } from './content-recipes.ts';
import {chipPixels,diamond,groundChip,type GroundKind,type TerrainMask} from './ground-chip.ts';
import { isTerrainWorld, isMixedWorld, validSnapshot } from './world-identity.ts';
import { RailwayRenderPlan, pickRailwayLocation, type RailwayTarget, type RailwayPickPolicy } from './railway-renderer.ts';
import paletteData from './terrain-palettes.json' with { type: 'json' };
import type { ReadState } from './session-client.ts';
import type { TrainTarget } from './train-renderer.ts';
import {StationRenderPlan,type StationTarget} from './station-renderer.ts';
import {PassengerRenderPlan,passengerCatalog,type Crowds} from './platform-passengers.ts';
import {landValueShade,type LandValueOverlay} from './land-value-map.ts';
type Occupant=NonNullable<ReadState['terrain']>['occupants'][number];
export interface TerrainTarget { kind:'terrain'; id:string; position:Position; surface:'ground'|'mountain'|'water'|'underground'|'terrace'|'forest'|'creek'|'cliff' }
export type SceneTarget=TerrainTarget|RailwayTarget|TrainTarget|StationTarget|CityTarget|FenceTarget;
type GridEntry={mask:TerrainMask;z:number;rail:boolean;right:number;bottom:number};
/** A structure column's grid masks and the plan columns they came from. */
type GridColumn={railway?:readonly unknown[];station?:string;city?:string;ground:number;entries:readonly GridEntry[]};
const emptyGrid:readonly GridEntry[]=[];
// Bounds are cached on each operation, not in a WeakMap: V8 completes a large
// WeakMap in the final, single-threaded pause of a major GC, which reached ~300 ms
// once scene preparation stopped producing garbage. Scenes of one identity share
// the token, so they share cached bounds. Hidden properties leave operations
// structurally unchanged.
const boundsOwner=Symbol('bounds owner'),boundsValue=Symbol('bounds');
// The raster name of a polygon, or of a sprite's terrain masks, kept the same way.
const shapeName=Symbol('shape name');
// The map column of its position. Operations never pass to a world of another size.
const columnValue=Symbol('column');
type CachedBounds={[boundsOwner]?:object;[boundsValue]?:Bounds};
type CachedShape={[shapeName]?:number};
function remember(op:object,key:symbol,value:unknown) {
  if(Object.hasOwn(op,key))(op as Record<symbol,unknown>)[key]=value;
  else Object.defineProperty(op,key,{value,writable:true,configurable:true});
}
function sameMasks(a:readonly GridEntry[]=emptyGrid,b:readonly GridEntry[]=emptyGrid):boolean {
  if(a===b)return true;
  if(a.length!==b.length)return false;
  for(let i=0;i<a.length;i++){
    const x=a[i],y=b[i];
    if(x===y)continue;
    if(x.z!==y.z||x.rail!==y.rail||x.mask.key!==y.mask.key||x.mask.left!==y.mask.left||
       x.mask.top!==y.mask.top||x.right!==y.right||x.bottom!==y.bottom)return false;
  }
  return true;
}
type Operation = ({ target:SceneTarget; points:Point[]; color:string; edge?:string } | {target:SceneTarget; layer:Layer;widePlatformAxis?:'x'|'y'}) & {tunnel?:'portal'|'interior';terrainMasks?:readonly TerrainMask[]};
export type TerrainOperation = Operation;
// Keep the plan signatures separate. Re-encoding them as JSON for every cell
// copies and escapes the same sprite data on every publication.
type CellSignature={
  terrain:string;grid:readonly GridEntry[];railway?:string;station?:string;city?:string;passengers?:string;band?:number;
};
type CachedCell={signature:CellSignature;operations:Operation[]};
function sameCell(a:CellSignature,b:CellSignature):boolean {
  return a===b||a.terrain===b.terrain&&a.railway===b.railway&&a.station===b.station&&
    a.city===b.city&&a.passengers===b.passengers&&a.band===b.band&&sameMasks(a.grid,b.grid);
}
type Bounds={left:number;top:number;right:number;bottom:number};
export function hsv([H,S,V]:readonly number[]):number[] {
  const h=H/40,s=S/240,v=V/240,i=Math.trunc(h),f=i%2?h-i:1-(h-i);
  const m=Math.trunc(256*v*(1-s)),n=Math.trunc(256*v*(1-s*f)),o=Math.trunc(256*v);
  return [[o,n,m],[n,o,m],[m,o,n],[m,n,o],[n,m,o],[o,m,n]][i%6];
}
/** The grid's lines on flat land. */
export const groundGridColor=(variant:Pick<Variant,'season'|'night'>)=>terrainColor(variant.season==='winter'?[192,200,216]:[187,171,115],variant.night);
export function terrainColor(rgb:readonly number[],night:boolean):string {return '#'+rgb.map(n=>(night?Math.trunc(n/4):n).toString(16).padStart(2,'0')).join('');}
export function mountainColor(o:Pick<TerrainOccupant,'ne'|'se'|'sw'|'nw'>,variant:Pick<Variant,'season'|'night'>,underwater:boolean,cut=false):string {
  const colors=paletteData.palettes[underwater?'water':variant.season];
  const dv=o.sw-o.ne,dh=o.se-o.nw;
  const index=cut?3:Math.min(colors.length-1,Math.trunc(colors.length*Math.abs(80*(dh-dv)-20*(dh+dv)+2560)/Math.sqrt((dh*dh+dv*dv+512)*2*(6400+400+6400))));
  // The source cut face uses the palette directly, without night mapping.
  return terrainColor(hsv(colors[index]),cut?false:variant.night);
}
/** The lines around a slope above water. */
export const mountainEdge=(variant:Pick<Variant,'season'|'night'>)=>terrainColor(hsv(paletteData.palettes[variant.season][0]),variant.night);
export function mountainPoints(o:Pick<TerrainOccupant,'ne'|'se'|'sw'|'nw'>):Point[] {
  return [{x:16,y:-4*o.ne},{x:32,y:8-4*o.se},{x:16,y:16-4*o.sw},{x:0,y:8-4*o.nw}];
}
export function treeOffset(o:Pick<TerrainOccupant,'ne'|'sw'>,tree:{x:number;y:number}):Point {
  const h=o.ne-o.sw;
  return {x:tree.x,y:Math.trunc(tree.y*(h+4)/4)+(h>0?-8:2)};
}
export function inPolygon(p:Point,points:readonly Point[]):boolean {
  let inside=false;
  for(let i=0,j=points.length-1;i<points.length;j=i++) {
    const a=points[j],b=points[i],cross=(p.x-a.x)*(b.y-a.y)-(p.y-a.y)*(b.x-a.x);
    if(Math.abs(cross)<1e-8&&p.x>=Math.min(a.x,b.x)&&p.x<=Math.max(a.x,b.x)&&p.y>=Math.min(a.y,b.y)&&p.y<=Math.max(a.y,b.y))return true;
    if((a.y>p.y)!==(b.y>p.y)&&p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
  }
  return inside;
}
/** A scene is built from a validated immutable read. No random draws or world
 * mutation. Operations preserve the source v/h/z traversal and sprite anchors. */
export class TerrainScene {
  private gridBuckets=new Map<string,GridEntry[]>();
  private gridColumns=new Map<number,GridColumn>();
  private boundsIdentity:object={};
  // Clipped polygon and masked sprite rasters, shared by same-identity scenes.
  private shapes=new RasterCache();
  private raster?:{image:OffscreenCanvas;spare?:OffscreenCanvas;view:View;width:number;height:number;dpr:number;drawn:number};
  private viewKey='';
  private cellCache=new Map<number,CachedCell>();
  private cacheIdentity='';
  /** Whether this scene shows the night artwork. */
  night=false;
  private gridMasks?:(index:number)=>readonly GridEntry[];
  private read?:Snapshot;
  private space?:WorldSpace;
  private railway?:RailwayRenderPlan;
  private stations?:StationRenderPlan;
  private city?:CityRenderPlan;
  private passengers?:PassengerRenderPlan;
  private columnBuilder?:(index:number)=>Operation[];
  private heat?:LandValueOverlay;
  private locationPicker?:(p:Point,view:View,policy:RailwayPickPolicy)=>Position|undefined;
  private constructor(public operations:readonly Operation[],private ready:ReadyScene,
    private region?:{build:(h0:number,h1:number,v0:number,v1:number)=>Operation[];width:number;height:number;levels:number;marginX:number;marginY:number;
      /** Lowest and highest level a column draws on; undefined if it holds structures. */
      span:(index:number)=>readonly [number,number]|undefined},
    private background='#d8e5d9') {}
  get supportsViewport():boolean {return !!this.columnBuilder;}
  retainViewportOperations(operations:readonly TerrainOperation[]) {
    // Small maps retain their complete scene for future viewport rebuilds.
    // A locally patched raster can omit changed columns outside its bounds.
    if(this.region)this.operations=operations;
  }
  get backgroundColor():string {return this.background;}
  private viewBounds(view:View,width:number,height:number) {
    const r=this.region!;
    return {
      h0:Math.max(0,Math.floor((-view.x/view.zoom-r.marginX)/32)-1),
      h1:Math.min(r.width,Math.ceil(((width-view.x)/view.zoom+r.marginX)/32)+1),
      v0:Math.max(0,Math.floor((-view.y/view.zoom-r.marginY)/8)-1),
      v1:Math.min(r.height,Math.ceil(((height-view.y)/view.zoom+16*(r.levels-1)+r.marginY)/8)+1),
    };
  }
  /** True when operations are built for the cells of a view, not the whole map. */
  get boundedCells():boolean {return !!this.region;}
  /** Bounded source-ordered batches let the live viewport yield between cells. */
  *viewportOperations(view:View,width:number,height:number):Generator<readonly Operation[]> {
    if(!this.region){yield this.operations;return;}
    yield* this.viewportCells(view,[{left:0,top:0,right:width,bottom:height}])!.operations();
  }
  /** The cells whose art can reach any of these rectangles of a view. Undefined
   * for a small map, whose complete operations are already prepared. */
  viewportCells(view:View,rectangles:readonly Bounds[]) {
    const region=this.region;if(!region)return;
    const areas=rectangles.map(b=>({...this.viewBounds({...view,x:view.x-b.left,y:view.y-b.top},b.right-b.left,b.bottom-b.top),
      top:(b.top-view.y)/view.zoom-region.marginY,bottom:(b.bottom-view.y)/view.zoom+region.marginY})).filter(a=>a.h1>a.h0&&a.v1>a.v0);
    /** Disjoint column index ranges in source order, each within one row. */
    function *ranges():Generator<readonly [number,number]> {
      const last=Math.max(0,...areas.map(a=>a.v1));
      for(let v=Math.min(last,...areas.map(a=>a.v0));v<last;v++) {
        const row=areas.filter(a=>v>=a.v0&&v<a.v1).sort((a,b)=>a.h0-b.h0),start=v*region!.width;
        for(let i=0;i<row.length;) {
          const h0=row[i].h0;let h1=row[i].h1;
          for(i++;i<row.length&&row[i].h0<=h1;i++)h1=Math.max(h1,row[i].h1);
          yield [start+h0,start+h1];
        }
      }
    }
    // The rows allow for every level of the map. Bare terrain draws on a few
    // known levels only, which leaves out most of the extra rows.
    const contains=(index:number):boolean=>{
      const h=index%region.width,v=Math.floor(index/region.width);let span:readonly [number,number]|undefined,asked=false;
      for(const a of areas) {
        if(h<a.h0||h>=a.h1||v<a.v0||v>=a.v1)continue;
        if(!asked){asked=true;span=region.span(index);}
        if(!span||8*v+16-16*span[0]>=a.top&&8*v-16*span[1]<=a.bottom)return true;
      }
      return false;
    };
    return {
      ranges,contains,
      *operations():Generator<readonly Operation[]> {
        for(const [first,last] of ranges())for(let i=first;i<last;) {
          if(!contains(i)){i++;continue;}
          let end=i+1;while(end<last&&end-i<128&&contains(end))end++;
          const h=i%region.width,v=Math.floor(i/region.width);
          yield region.build(h,h+end-i,v,v+1);i=end;
        }
      },
    };
  }
  private prepareView(view:View,width:number,height:number) {
    const r=this.region;if(!r)return;
    // Projection is x=32H+16(V%2), y=8V−16Z. Include the full elevation
    // range and sprite/realized-tree overhang before restricting stored rows.
    const {h0,h1,v0,v1}=this.viewBounds(view,width,height);
    const key=[h0,h1,v0,v1].join(',');
    if(key!==this.viewKey){this.operations=r.build(h0,h1,v0,v1);this.viewKey=key;}
  }
  /** With heat, the scene is the land value inspection heatmap: terrain shape only (ground,
   * slopes, cliffs, terraces, water), each ground face filled with its land value band.
   * Rail, roads, stations, buildings, fences, trees, forest floor and creeks are omitted. */
  static async prepare(read:ReadState,catalog:RenderCatalog,cache:RecipeImageCache,variant:Variant,heightCut:number,previous?:TerrainScene,heat?:LandValueOverlay,crowds?:Crowds):Promise<TerrainScene> {
    // Validation only reads its argument; retain the immutable transport view.
    if(!(isTerrainWorld(read)||isMixedWorld(read))||!validSnapshot(read as Snapshot))throw new Error('Unsupported terrain read');
    if(!Number.isInteger(heightCut)||heightCut<0)throw new Error('Invalid terrain height cut');
    // The base catalog is the system pack's; a composed world requires it among other packs.
    if(!read.requiredPacks.some(p=>p.id===catalog.packId&&p.version===catalog.version))throw new Error('Terrain catalog mismatch');
    if(read.mixed?.speedLimits)catalog=speedLimitCatalog(catalog);
    if(read.mixed?.voxels.some(v=>v.traffic?.accessory&&isCrossing(v.traffic.accessory.definition)))catalog=crossingCatalog(catalog);
    // Apply crop corrections after catalog extensions so downstream consumers
    // receive the same cached, provenance-checked catalog identity.
    catalog=landPropertyArt(catalog);
    if(crowds?.size)catalog=passengerCatalog(catalog);
    const t=read.terrain!,space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
    if(heat&&(heat.width!==read.map.width||heat.height!==read.map.height||heat.bands.length!==read.map.width*read.map.height))throw new Error('Land value overlay mismatch');
    const heatEdge='rgba(70,20,10,.22)';
    const planStart=performance.now();
    // Train moves change few columns: each plan reuses unchanged work from the previous scene.
    const railway=read.mixed?new RailwayRenderPlan(read,catalog,variant,previous?.railway):undefined;
    const stations=StationRenderPlan.prepare(read,catalog,variant,previous?.stations),city=CityRenderPlan.prepare(read,catalog,variant,previous?.city);
    const passengers=new PassengerRenderPlan(read,heat?undefined:crowds);
    const cacheIdentity=JSON.stringify([read.worldEpoch,read.requiredPacks,read.map,variant,heightCut,read.mixed?.fleet?.colorTest,!!heat]);
    let reusable=railway&&previous?.cacheIdentity===cacheIdentity?previous.cellCache:undefined;
    // A validated, unchanged terrain index covers ground, neighboring slopes,
    // backing terraces and terrain definitions even when railway owners move.
    const sameTerrain=!!reusable&&!!previous?.read&&t.cells===previous.read.terrain!.cells&&
      t.waterLevel===previous.read.terrain!.waterLevel&&terrainChangedColumns(previous.read,read as Snapshot)?.length===0;
    const cellCache=new Map<number,CachedCell>();
    const finish=(scene:TerrainScene)=>{
      scene.night=variant.night;
      // Only lazy or terrain-only scenes need bucket comparisons. A complete
      // mixed scene already has the exact mask dependencies of every column.
      scene.gridBuckets=gridBuckets;
      if(large||!railway){
        scene.gridMasks=index=>{
          const cached=cellCache.get(index);
          if(cached)return cached.signature.grid;
          const p=space.location({h:index%read.map.width,v:Math.floor(index/read.map.width),z:t.cells[index].ground});
          return drawsGround(p,isFlat(at.get(key(p))))?terrainMasks(p):emptyGrid;
        };
      }else {reusable=undefined;unchanged=undefined;}
      scene.cellCache=cellCache;scene.gridColumns=gridColumns;scene.cacheIdentity=cacheIdentity;scene.heat=heat;scene.read=read as Snapshot;scene.space=space;scene.railway=railway;scene.stations=stations;scene.city=city;scene.passengers=passengers;
      if(previous?.cacheIdentity===cacheIdentity) {
        scene.boundsIdentity=previous.boundsIdentity;scene.shapes=previous.shapes;
      }
      // The retained viewport builder shares this preparation's closure scope.
      // Keep reusable cache data, but release the previous scene so publications
      // cannot form a chain retaining every old world read and sprite cache.
      previous=undefined;
      scene.columnBuilder=index=>build(index%read.map.width,index%read.map.width+1,Math.floor(index/read.map.width),Math.floor(index/read.map.width)+1);
      scene.locationPicker=(p,view,policy)=>pickRailwayLocation(read,{x:(p.x-view.x)/view.zoom,y:(p.y-view.y)/view.zoom},heightCut,policy);
      return scene;
    };
    let ops:Operation[]=[],layers:Layer[]=[];
    const cells=new Map<number,Operation[]>(),maximumCachedCells=65536,large=read.map.width*read.map.height>16384;
    const recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
    const carTemplates:Layer[]=[];
    // A car past the edge of the map may still be shown leaving it.
    const carRecipes=new Set(read.mixed?.fleet?.trains.flatMap(t=>t.cars.filter(c=>c.state.kind!=='unplaced').map(c=>c.definition.recipeId)));
    for(const id of carRecipes) {
      const recipe=recipes.get(id);if(!recipe)throw new Error('Car binding unavailable');
      for(const frame of recipe.frames.filter(f=>f.selector.angle!==undefined)) {
        if(frame.status!=='ready'||!frame.masks?.[`${variant.season}/${variant.night?'night':'day'}`])throw new Error('Car variant unavailable');
        carTemplates.push({entityId:'motion-template',recipeId:id,frame,position:[0,0,0]});
      }
    }

    const lookup=terrainLookup(read as Snapshot),entities={get:(id:string)=>lookup.entity(id)},at={get:(key:number)=>lookup.occupant(key)};
    const key=(p:Position)=>{const s=space.storage(p);return s.h<0||s.h>=read.map.width||s.v<0||s.v>=read.map.height||p.z<0||p.z>=read.map.levels?-1:(s.v*read.map.width+s.h)*read.map.levels+p.z;};
    const full=heightCut>=read.map.levels-1,cut=Math.min(heightCut,read.map.levels-1);
    const groundEdge=groundGridColor(variant);
    const rimEdge=terrainColor(variant.season==='winter'?[96,104,128]:[96,84,32],variant.night);
    // Keep grid strokes behind buildable and creek pixels, and same-level ground fills
    // behind rail overhangs, without changing terrain's source depth order.
    let gridBuckets=new Map<string,GridEntry[]>();
    const gridEntry=(layer:Layer,level:number,rail=false):GridEntry|undefined=>{
      const f=layer.frame,maskId=f.masks?.[`${variant.season}/${variant.night?'night':'day'}`],rows=maskId?catalog.masks[maskId]:undefined;
      if(!maskId||!rows||!f.anchor||!f.rectangle)return;
      const [x,y,z]=layer.position,[ax,ay]=f.anchor,[,,w,h]=f.rectangle;
      const left=16*(x+y)-ax,top=8*(y-x)-16*z-ay;
      return {mask:{left,top,rows,key:maskId},z:level,rail,right:left+w,bottom:top+h};
    };
    const addGridEntry=(entry:GridEntry)=>{
      const {left,top}=entry.mask;
      for(let by=Math.floor(top/64);by<=Math.floor(entry.bottom/64);by++)for(let bx=Math.floor(left/64);bx<=Math.floor(entry.right/64);bx++) {
        const key=`${bx},${by}`,bucket=gridBuckets.get(key)??[];bucket.push(entry);gridBuckets.set(key,bucket);
      }
    };
    const addGridMask=(layer:Layer,level:number,rail=false)=>{const entry=gridEntry(layer,level,rail);if(entry)addGridEntry(entry);};
    // A column whose plan columns, ground and water are unchanged keeps its masks.
    const gridColumns=new Map<number,GridColumn>();
    const previousGrid=previous?.cacheIdentity===cacheIdentity&&previous.read?.terrain!.waterLevel===t.waterLevel?previous.gridColumns:undefined;
    let sameGrid=!!previousGrid;
    if(railway&&!heat)for(const index of new Set([...stations.columnIndices,...city.columnIndices,...read.mixed!.voxels.map(v=>{const s=space.storage(v.position);return s.v*read.map.width+s.h;})])) {
      const railOps=railway.column(index),ground=t.cells[index].ground,old=previousGrid?.get(index);
      const station=stations.signature(index),built=city.signature(index);
      let column=old&&old.railway===railOps&&old.station===station&&old.city===built&&old.ground===ground?old:undefined;
      if(!column) {
        const entries:GridEntry[]=[];
        for(const op of [...railway.operations(index,cut,t.waterLevel,full,ground),...stations.operations(index,cut,t.waterLevel,full),...city.operations(index,cut,t.waterLevel,full),...city.fenceOperations(index,cut,t.waterLevel,full)])if('layer' in op&&op.target.kind!=='train') {
          const entry=gridEntry(op.layer,op.target.position.z,op.target.kind==='railway'&&op.target.component==='rail');
          if(entry)entries.push(entry);
        }else if(op.target.kind==='building'&&'terrainMasks' in op) { // The chip under a half-tile building.
          const {z}=op.target.position,mask=chipPixels(space.project(op.target.position));
          entries.push({mask,z,rail:false,right:mask.left+32,bottom:mask.top+16});
        }
        // Most rebuilt columns only had a car arrive or leave, which adds no mask.
        column={railway:railOps,station,city:built,ground,entries:old&&sameMasks(entries,old.entries)?old.entries:entries};
      }
      gridColumns.set(index,column);
      if(column.entries!==old?.entries)sameGrid=false;
    }
    // Every mask of the previous scene still applies, and no other: share its buckets.
    if(sameGrid&&sameTerrain&&previousGrid!.size===gridColumns.size)gridBuckets=previous!.gridBuckets;
    else for(const column of gridColumns.values())for(const entry of column.entries)addGridEntry(entry);
    const terrainRecipes=lookup.recipes(),creekLayers=new Map<string,Layer>();
    if(!heat&&[...terrainRecipes].some(id=>recipes.get(id)?.handler==='creek'))for(const occupant of t.occupants) {
      if(occupant.kind!=='creek')continue;
      const entity=entities.get(occupant.entityId)!,p=entity.anchor;
      if(p.z>cut||full&&p.z<t.waterLevel)continue;
      const recipeId=entity.definition.recipeId,connection=creekArtConnection(occupant.creekConnections);
      const frame=recipes.get(recipeId)?.frames.find(f=>f.selector.connections===connection);
      if(!frame||frame.status!=='ready'||!frame.masks?.[`${variant.season}/${variant.night?'night':'day'}`])throw new Error('Missing creek frame');
      const layer:Layer={entityId:entity.id,recipeId,frame,position:[p.x-space.centerX,p.y,p.z]};
      creekLayers.set(entity.id,layer);
      if(gridBuckets!==previous?.gridBuckets)addGridMask(layer,p.z);
    }
    // Only the flat ground chip and its grid consume masks. Keep all mask
    // sources in the buckets: they can still overhang exposed neighbors.
    const isFlat=(surface:Occupant|undefined)=>surface?.kind!=='mountain'||
      surface.ne===0&&surface.se===0&&surface.sw===0&&surface.nw===0;
    /** ExAV QuarterViewDrawer paints z=waterLevel water even when ground>waterLevel.
     * Skip columns at the map's lower edge or already covered by their SW (v+2) tile. */
    const waterUnderGround=(h:number,v:number,ground:number):boolean=>{
      if(!full||ground<=t.waterLevel||v+2>=read.map.height)return false;
      const fg=t.cells[(v+2)*read.map.width+h];
      if(fg.surface==='terrace'&&fg.ground-1===t.waterLevel+1)return false;
      if(fg.ground===t.waterLevel+1&&isFlat(at.get(key(space.location({h,v:v+2,z:fg.ground})))))return false;
      return true;
    };
    const showsWaterAt=(p:Position,h:number,v:number,c:typeof t.cells[number]):boolean=>{
      if(!full||c.ground===t.waterLevel)return false;
      if(c.ground>t.waterLevel&&!waterUnderGround(h,v,c.ground))return false;
      return !(c.surface==='terrace'&&c.ground-1===t.waterLevel&&at.get(key({...p,z:t.waterLevel}))?.kind==='terrace');
    };
    const drawsBareGround=(p:Position,flat:boolean)=>flat&&!heat&&p.z<=cut&&(!full||p.z>=t.waterLevel);
    const drawsGround=(p:Position,flat:boolean)=>drawsBareGround(p,flat)&&
      !stations.contains(p)&&!city.contains(p)&&(!railway||railway.drawGround(p,read.map.levels));
    const terrainMasks=(p:Position):readonly GridEntry[]=>{
      if(!gridBuckets.size)return emptyGrid;
      const q=space.project(p),left=q.x-2,top=q.y-2,right=q.x+34,bottom=q.y+18;
      let found:Set<GridEntry>|undefined;
      for(let by=Math.floor(top/64);by<=Math.floor(bottom/64);by++)for(let bx=Math.floor(left/64);bx<=Math.floor(right/64);bx++)
        for(const e of gridBuckets.get(`${bx},${by}`)??emptyGrid)
          // Below the waterline a cut shows the chip without a grid stroke.
          if(e.z>=p.z&&(p.z>=t.waterLevel||e.rail&&e.z===p.z)&&
             e.mask.left<=right&&e.right>=left&&e.mask.top<=bottom&&e.bottom>=top)(found??=new Set()).add(e);
      return found?[...found]:emptyGrid;
    };
    const addSprite=(id:string,frameKey:string|undefined,p:Position,target:TerrainTarget,offset:Point={x:0,y:0})=>{
      const recipe=recipes.get(id),frame=frameKey===undefined?recipe?.frames[0]:recipe?.frames.find(f=>f.key===frameKey);
      if(!frame){
        if(catalog[missingArtRecipes]?.has(id)){
          const layer:Layer={entityId:target.id,recipeId:id,frame:{key:'placeholder',cell:[0,0,0],status:'invalid-source-crop',selector:{}},position:[p.x-space.centerX,p.y,p.z]};
          layers.push(layer);ops.push({target,layer});return;
        }
        throw new Error('Terrain recipe unavailable: '+id+'/'+frameKey);
      }
      if(frame.status!=='ready'||!frame.masks?.[`${variant.season}/${variant.night?'night':'day'}`])throw new Error('Terrain recipe unavailable: '+id+'/'+frameKey);
      const layer:Layer={entityId:target.id,recipeId:id,frame:{...frame,anchor:[frame.anchor![0]-offset.x,frame.anchor![1]-offset.y]},position:[p.x-space.centerX,p.y,p.z]};
      layers.push(layer);ops.push({target,layer});
    };
    const addPolygon=(p:Position,target:TerrainTarget,points:readonly Point[],color:string,edge?:string)=>{
      const q=space.project(p);ops.push({target,points:points.map(a=>({x:q.x+a.x,y:q.y+a.y})),color,edge});
    };
    const addChip=(kind:GroundKind,p:Position,target:TerrainTarget,protect?:readonly TerrainMask[])=>{
      for(const shape of groundChip(kind,variant.night,space.project(p),protect))ops.push({target,...shape});
    };
    // With the same terrain and masks, only columns whose plans changed differ.
    // A small map builds every column for each publication: take the rest as they are.
    let unchanged:((index:number)=>CachedCell|undefined)|undefined;
    if(!large&&!heat&&railway&&reusable&&gridBuckets===previous!.gridBuckets) {
      const changed=new Set([...railway.changedColumns(previous!.railway!),...stations.changedColumns(previous!.stations!),...city.changedColumns(previous!.city!),...passengers.changedColumns(previous!.passengers!)]),cells=reusable;
      unchanged=index=>changed.has(index)?undefined:cells.get(index);
    }
    /** Columns with a saved voxel, station, city object or fence. Everything
     * drawn on the others is terrain, between the ground and the water level. */
    const structured=(index:number)=>railway?.column(index)!==undefined||stations.columnIndices.has(index)||city.columnIndices.has(index);
    const build=(h0:number,h1:number,v0:number,v1:number):Operation[]=>{
    ops=[];layers=[];
    const cacheCells=large&&(h1-h0)*(v1-v0)<=maximumCachedCells;
    for(let v=v0;v<v1;v++)for(let h=h0;h<h1;h++) {
      const index=v*read.map.width+h,cached=cacheCells?cells.get(index):undefined;
      if(cached){ops.push(...cached);continue;}
      const kept=unchanged?.(index);
      if(kept) {
        cellCache.set(index,kept);ops.push(...kept.operations);
        for(const op of kept.operations)if('layer' in op)layers.push(op.layer);
        continue;
      }
      const start=ops.length;
      let signature:CellSignature|undefined;
      let reused:CachedCell|undefined;
      try {
      const cell=t.cells[v*read.map.width+h],base=space.location({h,v,z:cell.ground});
      const surface=at.get(key(base)),flat=isFlat(surface),bare=!structured(index);
      const groundVisible=bare?drawsBareGround(base,flat):drawsGround(base,flat);
      // Skip dependency serialization for cells that cannot enter the bounded
      // reuse cache and have no previous operations to compare.
      if(railway&&(cellCache.size<maximumCachedCells||reusable?.has(index))) {
        // Terrain faces can overhang a neighbor. Include its corners/ground in
        // the dependency key, alongside this column's exact saved operations.
        const old=reusable?.get(index);
        const terrain=sameTerrain&&old?old.signature.terrain:JSON.stringify([t.waterLevel,cell,...[base,move(base,0),move(base,2),move(base,4),move(base,5),move(base,6)].map(p=>{
          const s=space.storage(p),nc=space.containsHorizontal(p)?t.cells[s.v*read.map.width+s.h]:null;
          const gp=nc?{...p,z:nc.ground}:p,surface=at.get(key(gp)),backing=at.get(key({...gp,z:gp.z-1}));
          return [nc,surface,backing,surface&&entities.get(surface.entityId)?.definition,backing&&entities.get(backing.entityId)?.definition];
        })]);
        signature=heat?{terrain,grid:emptyGrid,band:heat.bands[index]}:
          {terrain,grid:groundVisible?terrainMasks(base):emptyGrid,railway:railway.signature(index),station:stations.signature(index),city:city.signature(index),passengers:passengers.signature(index)};
        if(old&&sameCell(old.signature,signature)){
          reused=old;ops.push(...old.operations);
          for(const op of old.operations)if('layer' in op)layers.push(op.layer);
          continue;
        }
      }
      const target=(p:Position,surface:TerrainTarget['surface'],id?:string):TerrainTarget=>({kind:'terrain',id:id??`cell:${h},${v}`,position:{...p},surface});
      const terrace=at.get(key({...base,z:base.z-1}));
      if(showsWaterAt(base,h,v,cell)) {
        // ExAV paints the water plane with emptyChip.drawShape(waterSurfaceColor),
        // matching the 15-row staircase of neighboring ground chips and land sprites.
        const p={...base,z:t.waterLevel};
        if(heat||!stations.contains(p)&&!city.contains(p))addChip('surface',p,target(p,'water'));
        if(cell.ground<t.waterLevel)continue;
      }
      const visibleTerrace=terrace?.kind==='terrace'&&base.z-1<=cut&&(!full||base.z-1>=t.waterLevel);
      if(visibleTerrace) {
        const p={...base,z:base.z-1},tt=target(p,'terrace',terrace.entityId);
        addSprite(entities.get(terrace.entityId)!.definition.recipeId,undefined,p,tt);
      }
      if(cut<cell.ground) {
        // A nontransparent Terrace at the cut owns this voxel; the source
        // draws its sprite instead of an underground chip over it.
        if(!(terrace?.kind==='terrace'&&cut===base.z-1)&&(heat||!stations.contains({...base,z:cut})&&!city.contains({...base,z:cut})&&(!railway||railway.drawGround({...base,z:cut},read.map.levels))))addChip('underground',{...base,z:cut},target({...base,z:cut},'underground'));
        continue;
      }
      const mountain=surface?.kind==='mountain'?surface:undefined;
      if(flat&&heat) {
        const ground=target(base,'ground');
        addPolygon(base,ground,diamond,landValueShade(heat.bands[index]),heatEdge);
        for(const [i,d] of ([2,4,6,0] as const).entries()) {
          const neighbor=move(base,d),s=space.storage(neighbor);
          const nc=space.containsHorizontal(neighbor)?t.cells[s.v*read.map.width+s.h]:undefined;
          if(nc&&Math.max(nc.ground,full?t.waterLevel:0)<base.z)addPolygon(base,ground,[diamond[i],diamond[(i+1)%4]],'transparent',rimEdge);
        }
      }else if(groundVisible) {
        const ground=target(base,'ground');
        // Same-level rails can extend into an otherwise empty neighbor's diamond.
        // Protect those pixels from its filled chip as well as its grid stroke.
        const grid=signature?.grid??terrainMasks(base);
        const railMasks=grid.filter(e=>e.rail&&e.z===base.z).map(e=>e.mask);
        addChip(base.z<t.waterLevel?'water':variant.season==='winter'?'winter':'spring',base,ground,railMasks);
        if(base.z>=t.waterLevel){
          addPolygon(base,ground,diamond,'transparent',groundEdge);
          const masks=grid.map(e=>e.mask);
          if(full&&base.z===t.waterLevel)for(const d of [0,2] as const) {
            const neighbor=move(base,d);
            if(!space.containsHorizontal(neighbor))continue;
            const ns=space.storage(neighbor),nc=t.cells[ns.v*read.map.width+ns.h];
            if(showsWaterAt(neighbor,ns.h,ns.v,nc))masks.push(chipPixels(space.project(neighbor)));
          }
          if(masks.length)ops[ops.length-1].terrainMasks=masks;
        }
        // Outline the upper rim even when the lower cell's slope reaches this
        // top: that continuous join is the normal edge of a natural plateau.
        if(visibleTerrace||base.z>=t.waterLevel)for(const [i,d] of ([2,4,6,0] as const).entries()) {
          const neighbor=move(base,d),s=space.storage(neighbor);
          const nc=space.containsHorizontal(neighbor)?t.cells[s.v*read.map.width+s.h]:undefined;
          const terraceRim=visibleTerrace&&!(nc?.ground===base.z&&at.get(key({...neighbor,z:base.z-1}))?.kind==='terrace');
          const drop=nc&&Math.max(nc.ground,full?t.waterLevel:0)<base.z;
          if(terraceRim||drop)addPolygon(base,ground,[diamond[i],diamond[(i+1)%4]],'transparent',rimEdge);
        }
      }
      if(mountain) {
        const mt=target(base,'mountain',mountain.entityId),clipped=!full&&cut===base.z;
        if(clipped)addPolygon(base,mt,diamond,mountainColor(mountain,variant,base.z<t.waterLevel,true));
        else if(!flat) {
          if(heat)addPolygon(base,mt,mountainPoints(mountain),landValueShade(heat.bands[index],mountain),heatEdge);
          else addPolygon(base,mt,mountainPoints(mountain),mountainColor(mountain,variant,base.z<t.waterLevel),base.z<t.waterLevel?terrainColor([0,0,128],variant.night):mountainEdge(variant));
          for(const [side,d,l,r] of [[0,6,mountain.nw,mountain.sw],[1,4,mountain.sw,mountain.se]]) {
            const neighbor=move(base,d),s=space.storage(neighbor),inside=space.containsHorizontal(neighbor),nc=inside?t.cells[s.v*read.map.width+s.h]:undefined;
            if(l+r>0&&(!nc||nc.ground<=base.z)&&at.get(key(neighbor))?.kind!=='mountain')addSprite(`system:cliff/${side}/${l}/${r}`,undefined,base,target(base,'cliff',mountain.entityId),{x:side*16,y:0});
          }
        }
        if(mountain.forest&&!heat) {
          const id=mountain.forest.definition.recipeId;
          if(!clipped&&flat&&recipes.get(id)?.frames.some(f=>f.key==='ground'))addSprite(id,'ground',base,target(base,'forest',mountain.entityId));
          // Source still draws trees at its cut face. Preserve saved array order.
          // GlobalOptions.hideTrees (P9-06, P9-D009): MountainVoxel.draw skips drawTrees and keeps the
          // ground. No tree operation exists, so picking follows the visible pixels.
          if(!variant.hideTrees)for(const tree of mountain.forest.trees)addSprite(id,`tree/${tree.sprite}`,base,target(base,'forest',mountain.entityId),treeOffset(mountain,tree));
        }
      } else if(surface?.kind==='creek'&&!heat) {
        const layer=creekLayers.get(surface.entityId);
        if(!layer)throw new Error('Missing creek frame');
        layers.push(layer);ops.push({target:target(base,'creek',surface.entityId),layer});
      }
      } finally {
        // Every column is complete before the next H/V cell: source Z order,
        // then Traffic's before / car / after passes at that voxel.
        if(railway) {
          // Bare terrain is already in Z order.
          if(!reused&&structured(index)) {
            const column=ops.splice(start);
            const groundCount=column.length;
            if(!heat){
              column.push(...passengers.place(index,[...railway.operations(index,cut,t.waterLevel,full,t.cells[index].ground),...stations.operations(index,cut,t.waterLevel,full)]),...city.operations(index,cut,t.waterLevel,full));
            }
            const fences=heat?[]:city.fenceOperations(index,cut,t.waterLevel,full);
            // Plain terrain precedes the voxel. North and east are painted
            // behind its payload, south and west in front of it.
            if(fences.length){
              const ground=new Set(column.slice(0,groundCount).filter(op=>op.target.kind==='terrain'&&
                ['ground','water','underground'].includes(op.target.surface)));
              const pass=(op:Operation)=>op.target.kind==='fence'?op.target.side<2?1:3:ground.has(op)?0:2;
              column.push(...fences);
              column.sort((a,b)=>a.target.position.z-b.target.position.z||pass(a)-pass(b));
            }else column.sort((a,b)=>a.target.position.z-b.target.position.z);
            ops.push(...column);
          }
          if(signature&&cellCache.size<maximumCachedCells)cellCache.set(index,reused??{signature,operations:ops.slice(start)});
        }
        if(cacheCells)cells.set(index,ops.slice(start));
      }
    }
    if(cells.size>maximumCachedCells)for(const id of cells.keys()) {
      const h=id%read.map.width,v=Math.floor(id/read.map.width);
      if(h<h0||h>=h1||v<v0||v>=v1)cells.delete(id);
      if(cells.size<=maximumCachedCells)break;
    }
    return ops;
    };
    // Both scene shapes share the backdrop; small maps used to keep the day color at night.
    const background=read.worldEpoch==='local-demo-only'?'#0072bc':variant.night?'#17232b':'#d8e5d9';
    if(read.map.width*read.map.height<=16384) {
      // When planning already took a frame, give the browser a chance to
      // present the retained scene before building all columns. Yield once,
      // only on compatible updates. The caller still checks the requested key.
      if(reusable&&performance.now()-planStart>=16&&typeof globalThis.scheduler?.yield==='function')await scheduler.yield();
      const all=build(0,read.map.width,0,read.map.height);
      return finish(new TerrainScene(all,await cache.ready(catalog,heat?layers:[...layers,...carTemplates,...(railway?.layers??[]),...stations.layers,...city.layers,...passengers.layers],variant),undefined,background));
    }
    // Decode each required frame/surface once. Terrain instances and their
    // operations are materialized only for the current viewport, in source order.
    const templates:Layer[]=[];let marginX=32,marginY=64;
    for(const recipe of catalog.renderRecipes)if(terrainRecipes.has(recipe.id)||recipe.id.startsWith('system:cliff/')) {
      for(const frame of recipe.frames)if(frame.status==='ready'&&frame.masks?.[`${variant.season}/${variant.night?'night':'day'}`]) {
        templates.push({entityId:'template',recipeId:recipe.id,frame,position:[0,0,0]});
        const [ax,ay]=frame.anchor!,[,,w,h]=frame.rectangle!;
        marginX=Math.max(marginX,Math.abs(ax)+w+32);marginY=Math.max(marginY,Math.abs(ay)+h+64);
      }
    }
    const structures=heat?[]:[...(railway?.layers??[]),...stations.layers,...city.layers,...passengers.layers];
    templates.push(...(heat?[]:carTemplates),...structures);
    for(const l of structures) {
      if(!l.frame.anchor||!l.frame.rectangle)continue;
      const [ax,ay]=l.frame.anchor,[,,w,h]=l.frame.rectangle;marginX=Math.max(marginX,Math.abs(ax)+w+32);marginY=Math.max(marginY,Math.abs(ay)+h+64);
    }
    return finish(new TerrainScene([],await cache.ready(catalog,templates,variant),{build,width:read.map.width,height:read.map.height,levels:read.map.levels,marginX,marginY,
      span:index=>{if(structured(index))return;const ground=t.cells[index].ground;return [Math.min(ground-1,cut,waterUnderGround(index%read.map.width,Math.floor(index/read.map.width),ground)?t.waterLevel:cut),Math.max(ground,full?t.waterLevel:0)];}},background));
  }
  changedColumns(previous:TerrainScene):readonly number[]|undefined {
    if(this.cacheIdentity!==previous.cacheIdentity||!this.read||!previous.read)return;
    if(!!this.railway!==!!previous.railway)return;
    const terrain=this.railway&&this.read.terrain!.geometryRevision===previous.read.terrain!.geometryRevision?[]:terrainChangedColumns(previous.read,this.read);
    if(!terrain)return;
    // The displayed raster and a pending rebuild can be different ages.
    // Compare each against its own prepared cells, including mask overhangs.
    if(this.railway&&!this.region&&!previous.region){
      const changed=new Set(terrain);
      for(const [index,cell] of this.cellCache){
        const old=previous.cellCache.get(index);
        if(!old||!sameCell(cell.signature,old.signature))changed.add(index);
      }
      return [...changed];
    }
    // Moving cars never alter the static ground/grid masks. Compare the small
    // mask buckets first; only changed buckets can damage neighboring ground.
    const candidates=new Set<number>(),space=this.space!,w=space.horizontalSize,h=space.verticalSize;
    if(this.gridBuckets!==previous.gridBuckets)for(const k of new Set([...this.gridBuckets.keys(),...previous.gridBuckets.keys()])){
      if(sameMasks(this.gridBuckets.get(k),previous.gridBuckets.get(k)))continue;
      const [bx,by]=k.split(',').map(Number),corners=[];
      // terrainMasks tests a ground diamond from (-2,-2) to (34,18).
      // Project the expanded bucket at both extreme ground heights. Storage
      // coordinates are affine apart from rounding; two extra cells bound it.
      for(const z of [0,space.levels-1])for(const x of [bx*64-34,(bx+1)*64+2])for(const y of [by*64-18,(by+1)*64+2])corners.push(space.storage(space.pick({x,y},z)));
      const h0=Math.max(0,Math.min(...corners.map(s=>s.h))-2),h1=Math.min(w-1,Math.max(...corners.map(s=>s.h))+2);
      const v0=Math.max(0,Math.min(...corners.map(s=>s.v))-2),v1=Math.min(h-1,Math.max(...corners.map(s=>s.v))+2);
      for(let v=v0;v<=v1;v++)for(let x=h0;x<=h1;x++)candidates.add(v*w+x);
    }
    const changed=new Set(terrain);
    for(const i of candidates)if(!sameMasks(this.gridMasks?.(i),previous.gridMasks?.(i)))changed.add(i);
    // The heatmap omits structures; only terrain and changed land value bands repaint.
    if(this.heat&&previous.heat){for(let i=0;i<this.heat.bands.length;i++)if(this.heat.bands[i]!==previous.heat.bands[i])changed.add(i);}
    else if(this.railway&&previous.railway){
      for(const i of this.railway.changedColumns(previous.railway))changed.add(i);
      for(const i of this.stations!.changedColumns(previous.stations!))changed.add(i);
      for(const i of this.city!.changedColumns(previous.city!))changed.add(i);
      for(const i of this.passengers!.changedColumns(previous.passengers!))changed.add(i);
    }
    return [...changed];
  }
  columnIndex(op:TerrainOperation):number {
    const known=(op as TerrainOperation&{[columnValue]?:number})[columnValue];
    if(known!==undefined)return known;
    const s=this.space!.storage(op.target.position),column=s.v*this.space!.horizontalSize+s.h;
    if(Object.isExtensible(op))remember(op,columnValue,column);
    return column;
  }
  columnOperations(index:number):readonly TerrainOperation[] {
    return this.cellCache.get(index)?.operations??this.columnBuilder!(index);
  }
  /** Moving cars can replace a column while its clipped ground stays reusable. */
  sameMaskedGround(index:number,previous:TerrainScene):boolean {
    const a=this.cellCache.get(index)?.signature,b=previous.cellCache.get(index)?.signature;
    return !!a&&!!b&&a.terrain===b.terrain&&sameMasks(a.grid,b.grid);
  }
  boundsFor(op:TerrainOperation):Bounds {return this.operationBounds(op);}
  spriteImage(l:Layer):SpriteImage {return this.ready.sheet(l);}
  lacksArt(l:Layer):boolean {return this.ready.lacksArt(l);}
  draw(ctx:CanvasRenderingContext2D,view:View,width:number,height:number):number {
    this.prepareView(view,width,height);
    const dpr=typeof ctx.getTransform==='function'?ctx.getTransform().a:1;
    if(this.region&&dpr>0&&Number.isFinite(dpr)&&typeof OffscreenCanvas!=='undefined'&&Math.ceil(width*dpr)*Math.ceil(height*dpr)<=16777216) {
      const old=this.raster;
      const reusable=old&&old.width===width&&old.height===height&&old.dpr===dpr&&old.view.zoom===view.zoom;
      if(reusable&&old.view.x===view.x&&old.view.y===view.y){ctx.drawImage(old.image,0,0,width,height);return old.drawn;}
      const image=reusable?(old.spare??new OffscreenCanvas(Math.round(width*dpr),Math.round(height*dpr))):new OffscreenCanvas(Math.round(width*dpr),Math.round(height*dpr)),paint=image.getContext('2d')!;
      const dx=reusable?view.x-old.view.x:width,dy=reusable?view.y-old.view.y:height;
      let clips:Bounds[]|undefined;
      if(reusable&&Math.abs(dx)<width&&Math.abs(dy)<height&&Math.abs(dx*dpr-Math.round(dx*dpr))<1e-7&&Math.abs(dy*dpr-Math.round(dy*dpr))<1e-7) {
        paint.setTransform(1,0,0,1,0,0);paint.imageSmoothingEnabled=false;paint.globalCompositeOperation='copy';paint.drawImage(old.image,Math.round(dx*dpr),Math.round(dy*dpr));paint.globalCompositeOperation='source-over';
        clips=[];
        if(dx)clips.push({left:dx>0?0:width+dx,top:0,right:dx>0?dx:width,bottom:height});
        if(dy)clips.push({left:0,top:dy>0?0:height+dy,right:width,bottom:dy>0?dy:height});
      }
      paint.setTransform(dpr,0,0,dpr,0,0);paint.save();
      if(clips){paint.beginPath();for(const b of clips)paint.rect(b.left,b.top,b.right-b.left,b.bottom-b.top);paint.clip();}
      // Composite antialiased terrain onto the same opaque map background once.
      // Re-copying translucent edge pixels would otherwise accumulate rounding.
      paint.fillStyle=this.background;paint.fillRect(0,0,width,height);
      const drawn=this.paint(paint as unknown as CanvasRenderingContext2D,view,width,height,clips);paint.restore();
      this.raster={image,spare:reusable?old.image:undefined,view:{...view},width,height,dpr,drawn};ctx.drawImage(image,0,0,width,height);return drawn;
    }
    return this.paint(ctx,view,width,height);
  }
  private operationBounds(op:Operation):Bounds {
    const cached=op as Operation&CachedBounds;
    if(cached[boundsOwner]===this.boundsIdentity)return cached[boundsValue]!;
    let b:Bounds;
    if('layer' in op) {
      const l=op.layer,[x,y,z]=l.position;
      const px=16*(x+y),py=8*(y-x)-16*z;
      if(l.frame.anchor&&l.frame.rectangle){
        const [ax,ay]=l.frame.anchor,[,,w,h]=l.frame.rectangle;
        const left=px-ax,top=py-ay;b={left,top,right:left+w,bottom:top+h};
      }else{
        b={left:px+placeholderBounds.left,top:py+placeholderBounds.top,right:px+placeholderBounds.right,bottom:py+placeholderBounds.bottom};
      }
      if(this.ready.lacksArt(l)) {
        // P10-10: the placeholder covers the whole voxel even where the missing sprite would not.
        b={left:Math.min(b.left,px+placeholderBounds.left),top:Math.min(b.top,py+placeholderBounds.top),
          right:Math.max(b.right,px+placeholderBounds.right),bottom:Math.max(b.bottom,py+placeholderBounds.bottom)};
      }
    }else {
      let left=Infinity,top=Infinity,right=-Infinity,bottom=-Infinity;
      for(const p of op.points){left=Math.min(left,p.x);top=Math.min(top,p.y);right=Math.max(right,p.x);bottom=Math.max(bottom,p.y);}
      const pad=op.edge?2:1;b={left:left-pad,top:top-pad,right:right+pad,bottom:bottom+pad};
    }
    if(Object.isExtensible(op)){remember(op,boundsValue,b);remember(op,boundsOwner,this.boundsIdentity);}
    return b;
  }
  /** An operation never changes, so its name is computed once. */
  private shape(op:Operation,describe:()=>string):number {
    const known=(op as Operation&CachedShape)[shapeName];
    if(known!==undefined)return known;
    const name=rasterName(describe());
    if(Object.isExtensible(op))remember(op,shapeName,name);
    return name;
  }
  /** Names an operation's holes, relative to its bounds. */
  maskKey(op:Operation,b:Bounds):string {
    return (op.terrainMasks??[]).map(m=>[m.key,m.left-b.left,m.top-b.top].join(',')).join('/');
  }
  private paintPolygon(ctx:CanvasRenderingContext2D,view:View,op:Extract<Operation,{points:Point[]}>,dpr:number):boolean {
    if(typeof OffscreenCanvas==='undefined')return false;
    const b=this.operationBounds(op),scale=view.zoom*dpr;
    const [ix,fx]=pixelPhase((view.x+b.left*view.zoom)*dpr),[iy,fy]=pixelPhase((view.y+b.top*view.zoom)*dpr);
    const shape=this.shape(op,()=>[op.color,op.edge??'',this.maskKey(op,b),...op.points.flatMap(p=>[p.x-b.left,p.y-b.top])].join('/'));
    const width=Math.ceil((b.right-b.left)*scale+fx),height=Math.ceil((b.bottom-b.top)*scale+fy);
    const image=this.shapes.get(rasterKey(shape,scale,fx,fy),width,height,paint=>{
      this.clipTerrain(paint,op,(x,y)=>({x:(x-b.left)*scale+fx,y:(y-b.top)*scale+fy}),width,height);paint.beginPath();
      op.points.forEach((p,i)=>{const x=(p.x-b.left)*scale+fx,y=(p.y-b.top)*scale+fy;i?paint.lineTo(x,y):paint.moveTo(x,y);});
      paint.closePath();paint.fillStyle=op.color;paint.fill();
      if(op.edge){paint.strokeStyle=op.edge;paint.lineWidth=scale;paint.stroke();}
    });
    if(!image)return false;
    ctx.drawImage(image,ix/dpr,iy/dpr,width/dpr,height/dpr);return true;
  }
  /** Ground sprites beside rails carry terrain masks. Rebuilding their clip
   * path costs a regex scan and hundreds of rects, and the compositor replays
   * these track beds under every moving train each frame, so cache the clipped
   * sprite like paintPolygon does. This composes ReadyScene's pixel-stable
   * crop at the same phase (all non-train sprites take that path), so it
   * matches the uncached clip and copy. Like
   * paintPolygon, a mask edge within ~1e-4 px of a pixel center (fractional
   * dpr) can round to the other side of it than an uncached clip would. */
  private paintMaskedSprite(ctx:CanvasRenderingContext2D,view:View,op:Extract<Operation,{layer:Layer}>,dpr:number):boolean {
    if(typeof OffscreenCanvas==='undefined'||op.target.kind==='train')return false;
    const b=this.operationBounds(op),[,,w,h]=op.layer.frame.rectangle!,scale=view.zoom*dpr;
    const [ix,fx]=pixelPhase((view.x+b.left*view.zoom)*dpr),[iy,fy]=pixelPhase((view.y+b.top*view.zoom)*dpr);
    const masks=this.shape(op,()=>'masks/'+this.maskKey(op,b));
    const width=Math.ceil(w*scale+fx),height=Math.ceil(h*scale+fy);
    const image=this.shapes.get(rasterKey(rasterPair(this.ready.spriteName(op.layer),masks),scale,fx,fy),width,height,paint=>{
      this.clipTerrain(paint,op,(x,y)=>({x:(x-b.left)*scale+fx,y:(y-b.top)*scale+fy}),width,height);
      this.ready.rasterize(paint,op.layer,fx,fy,scale);
    });
    if(!image)return false;
    ctx.drawImage(image,ix/dpr,iy/dpr,width/dpr,height/dpr);return true;
  }
  private clipTerrain(ctx:CanvasRenderingContext2D|OffscreenCanvasRenderingContext2D,op:Pick<Operation,'terrainMasks'>,project:(x:number,y:number)=>Point,width:number,height:number) {
    // Separate clips make overlapping sprite masks a union of holes.
    for(const mask of op.terrainMasks??[]) {
      ctx.beginPath();ctx.rect(0,0,width,height);
      for(let y=0;y<mask.rows.length;y++)for(const match of mask.rows[y].matchAll(/1+/g)) {
        const a=project(mask.left+match.index!,mask.top+y),b=project(mask.left+match.index!+match[0].length,mask.top+y+1);
        ctx.rect(a.x,a.y,b.x-a.x,b.y-a.y);
      }
      ctx.clip('evenodd');
    }
  }
  private paint(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,clips?:Bounds[]):number {
    return this.paintOperations(ctx,view,width,height,this.operations,clips);
  }
  paintOperations(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,operations:readonly Operation[],clips?:Bounds[],dpr=ctx.getTransform().a):number {
    let drawn=0;const placeholders=new Set<string>();
    ctx.imageSmoothingEnabled=false;
    for(const op of operations) {
      const b=this.operationBounds(op),left=view.x+b.left*view.zoom,top=view.y+b.top*view.zoom,right=view.x+b.right*view.zoom,bottom=view.y+b.bottom*view.zoom;
      if(right<0||bottom<0||left>width||top>height)continue;
      drawn++;
      if(clips&&!clips.some(c=>right>=c.left&&bottom>=c.top&&left<=c.right&&top<=c.bottom))continue;
      if('layer' in op) {
        // P10-10: art missing in this browser draws as a red X across the voxel, outside terrain clips.
        if(this.ready.lacksArt(op.layer)){this.ready.paintPlaceholder(ctx,view,op.layer,placeholders);continue;}
        if(op.terrainMasks&&this.paintMaskedSprite(ctx,view,op,dpr))continue;
        if(op.terrainMasks){ctx.save();this.clipTerrain(ctx,op,(x,y)=>({x:view.x+x*view.zoom,y:view.y+y*view.zoom}),width,height);}
        this.ready.paintNormal(ctx,view,op.layer,op.target.kind!=='train',dpr);
        if(op.terrainMasks)ctx.restore();
        continue;
      }
      if(this.paintPolygon(ctx,view,op,dpr))continue;
      const points=op.points.map(p=>({x:view.x+p.x*view.zoom,y:view.y+p.y*view.zoom}));
      if(points.every(p=>p.x<0)||points.every(p=>p.x>width)||points.every(p=>p.y<0)||points.every(p=>p.y>height))continue;
      if(op.terrainMasks){ctx.save();this.clipTerrain(ctx,op,(x,y)=>({x:view.x+x*view.zoom,y:view.y+y*view.zoom}),width,height);}
      ctx.beginPath();points.forEach((p,i)=>i?ctx.lineTo(p.x,p.y):ctx.moveTo(p.x,p.y));ctx.closePath();ctx.fillStyle=op.color;ctx.fill();
      if(op.edge){ctx.strokeStyle=op.edge;ctx.lineWidth=view.zoom;ctx.stroke();}
      if(op.terrainMasks)ctx.restore();
    }
    return drawn;
  }
  pick(p:Point,view:View):SceneTarget|undefined {
    return this.pickOperations(p,view,this.operations);
  }
  pickLocation(p:Point,view:View,policy:RailwayPickPolicy):Position|undefined {
    return this.locationPicker?.(p,view,policy);
  }
  pickOperations(p:Point,view:View,operations:readonly Operation[]):SceneTarget|undefined {
    const world={x:(p.x-view.x)/view.zoom,y:(p.y-view.y)/view.zoom};
    for(let i=operations.length-1;i>=0;i--) {
      const op=operations[i];
      const b=this.operationBounds(op);if(world.x<b.left||world.x>b.right||world.y<b.top||world.y>b.bottom)continue;
      if(op.terrainMasks?.some(m=>m.rows[Math.floor(world.y-m.top)]?.[Math.floor(world.x-m.left)]==='1'))continue;
      if('layer' in op ? this.ready.pick(p.x,p.y,view,[op.layer]) : inPolygon(world,op.points))return {...op.target,position:{...op.target.position}};
    }
  }
}
