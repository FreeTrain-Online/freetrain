// STRETCH-PLATFORM-PASSENGERS, not in ExAV: silhouettes of the passengers who wait on
// the platforms. The server publishes how many wait at each station. Who boards is the
// ExAV rule (StationPassengerExchange); this file only decides who is seen where.
import type {PlatformYard,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {runtimeSurfaces,type Frame,type Layer,type RenderCatalog,type SpriteImage} from './content-recipes.ts';
import {WorldSpace,offset} from './map-geometry.ts';
import {platformWarningRecipe} from './platform-warning.ts';
import type {TerrainOperation} from './terrain-renderer.ts';

/** How many waiting passengers one silhouette stands for. */
export const passengersPerSilhouette=10;
/** Game minutes in which an empty platform fills up to the people waiting for it. */
export const fillMinutes=120;
/** People arrive in steps of so many game minutes: each step redraws the platforms. */
export const arrivalStep=5;

type Platform=NonNullable<NonNullable<ReadState['mixed']>['stationGraph']>['platforms'][number];
const key=(p:Position)=>`${p.x},${p.y},${p.z}`;

// ---- Standing room --------------------------------------------------------------------------

/** Where a person's feet are, in pixels from the voxel's origin. `short` people leave
 * out their legs, where a full-height one would cover the roof. */
interface Spot {x:number;feet:number;short:boolean}
/** The floor of the thin platform art, by direction: two staggered rows along its strip.
 * Directions 0 and 6 are in front of the track, 2 and 4 behind it. */
function thinSpots(direction:number,roof:boolean):Spot[] {
  const front=direction===0||direction===6,mirrored=direction===2||direction===6,spots:Spot[]=[];
  for(let i=0;i<7;i++) {
    const feet=front?i+7:i,near=front?2*feet-13:2*feet+15,far=front?2*feet-10:2*feet+18;
    for(const [x,short] of [[near,false],[far,roof]] as const)spots.push({x:mirrored?31-x:x,feet,short});
  }
  return spots;
}
/** The raised floor of the wide platform art, around the bench in its middle. */
const wideSpots:Spot[]=[-3,-1,1,3].flatMap(i=>[-3,-1,1,3].map(j=>({x:16+2*(i-j),feet:4+i+j,short:false})));

interface Room {position:Position;spot:Spot}
const rooms=new WeakMap<readonly PlatformYard[],readonly Room[]>();
/** Every place to stand, in the order in which people take them: scattered, and the same
 * for everybody who looks. Stairs and passages stay clear. */
export function standingRoom(platform:Platform):readonly Room[] {
  const known=rooms.get(platform.yards);if(known)return known;
  const d=offset(platform.direction),room:Room[]=!platform.yards.length?[]:platform.kind==='wide'
    ?Array.from({length:platform.length},(_,i)=>({x:platform.location.x+d.x*i,y:platform.location.y+d.y*i,z:platform.location.z}))
      .flatMap(position=>wideSpots.map(spot=>({position,spot})))
    :platform.yards.filter(y=>y.outlook.kind==='plain')
      .flatMap(y=>thinSpots(platform.direction,y.roof).map(spot=>({position:y.location,spot})));
  for(let i=room.length-1;i>0;i--){const j=mix(Number(BigInt(platform.id)%65521n),i)%(i+1);[room[i],room[j]]=[room[j],room[i]];}
  rooms.set(platform.yards,room);return room;
}
function mix(a:number,b:number):number {
  let n=Math.imul(a+1,0x9e3779b1)^Math.imul(b+1,0x85ebca6b);
  n=Math.imul(n^n>>>15,0x2c1b3c6d);n=Math.imul(n^n>>>12,0x297a2d39);
  return (n^n>>>15)>>>0;
}

// ---- Who is there ---------------------------------------------------------------------------

/** People come in turn, and the first to come is the first to board: those present are
 * numbers `first` to `first+count-1`. */
export interface Crowd {readonly first:number;readonly count:number}
export type Crowds=ReadonlyMap<string,Crowd>;

/** Follows the published reads. A crowd never shows more people than wait: it grows with
 * the clock towards them, and a train that boards takes its own passengers away. */
export class PlatformCrowds {
  current:Crowds=new Map();
  private arriving=new Map<string,number>();
  private origins=new Map<string,string|undefined>();
  private epoch?:string;
  private tick=0;
  /** Takes the next read. True when somebody came or went. */
  update(read:ReadState):boolean {
    const graph=read.mixed?.stationGraph,trains=read.mixed?.fleet?.trains??[],tick=Number(read.tick);
    const fresh=this.epoch!==read.worldEpoch||tick<this.tick,elapsed=fresh?0:Math.floor(tick/arrivalStep)-Math.floor(this.tick/arrivalStep);
    const boarded=new Map<string,number>(),origins=new Map<string,string|undefined>();
    for(const train of trains) {
      const at=train.boardingOrigin?.location,origin=at?key(at):undefined;origins.set(train.id,origin);
      // Unloading clears the origin, so a new one is a train that has just boarded there.
      if(!fresh&&origin&&this.origins.has(train.id)&&this.origins.get(train.id)!==origin)boarded.set(origin,(boarded.get(origin)??0)+train.passengers);
    }
    this.epoch=read.worldEpoch;this.tick=tick;this.origins=origins;
    const next=new Map<string,Crowd>(),arriving=new Map<string,number>();
    const waiting=new Map((read.mixed?.waiting??[]).map(w=>[w.stationId,w.count]));
    for(const [station,platforms] of waiting.size&&graph?stationPlatforms(graph.platforms,waiting):[])platforms.forEach((platform,i)=>{
      // The people waiting at a station spread evenly over its platforms.
      const all=waiting.get(station)!,own=Math.floor(all/platforms.length)+(i<all%platforms.length?1:0);
      const target=Math.min(standingRoom(platform).length,Math.ceil(own/passengersPerSilhouette));
      if(fresh){if(target)next.set(platform.id,{first:0,count:target});return;}
      let {first,count}=this.current.get(platform.id)??{first:0,count:0},share=this.arriving.get(platform.id)??0;
      const passengers=boarded.size?platform.yards.reduce((n,y)=>n+(boarded.get(key(y.location))??0),0):0;
      const gone=Math.max(Math.min(count,Math.ceil(passengers/passengersPerSilhouette)),count-target);
      first+=gone;count-=gone;
      if(count<target) {
        share+=elapsed*arrivalStep*target/fillMinutes;
        const come=Math.min(target-count,Math.floor(share));count+=come;share-=come;
        arriving.set(platform.id,count<target?share:0);
      }
      if(count||first)next.set(platform.id,{first,count});
    });
    this.arriving=arriving;
    const changed=next.size!==this.current.size||[...next].some(([id,c])=>{const old=this.current.get(id);return old?.first!==c.first||old.count!==c.count;});
    if(changed)this.current=next;
    return changed;
  }
}
/** The platforms where trains can stop for each of these stations. A platform can be
 * connected through other platforms. */
function stationPlatforms(platforms:readonly Platform[],stations:ReadonlyMap<string,number>):Map<string,Platform[]> {
  const byId=new Map(platforms.map(p=>[p.id,p])),result=new Map<string,Platform[]>();
  for(const platform of platforms) {
    let host=platform.hostId;while(host&&byId.has(host))host=byId.get(host)!.hostId;
    if(!host||!stations.has(host)||!standingRoom(platform).length)continue;
    const list=result.get(host)??[];list.push(platform);result.set(host,list);
  }
  return result;
}

// ---- Drawing --------------------------------------------------------------------------------

/** One pixel wide and three high: head, body, legs. */
const looks=[['#f0c8a0','#f4f4ec','#303848'],['#f0c8a0','#3860b0','#202838'],['#e8b890','#c83838','#282830'],['#f0c8a0','#e0b030','#383028'],
  ['#e8b890','#38a088','#283038'],['#f0c8a0','#a8a8b8','#282830'],['#e8b890','#e080a8','#403848'],['#f0c8a0','#202028','#202028']];
export const passengerRecipe='system:platform-passengers';
const variants=['spring','summer','autumn','winter'].flatMap(s=>['day','night'].map(t=>`${s}/${t}`));
const rectangles=looks.map((_,i)=>[[i,0,1,3],[i,0,1,2]] as [number,number,number,number][]);
const frames=new Map<string,Frame>();
function frameOf({x,feet,short}:Spot,look:number,stage:number|undefined):Frame {
  const id=`${x},${feet},${short},${look},${stage}`;let frame=frames.get(id);
  if(!frame) {
    const rectangle=rectangles[look][short?1:0],mask=`${passengerRecipe}/${rectangle[3]}`;
    frames.set(id,frame={key:'passenger',cell:[0,0,0],status:'ready',rectangle,anchor:[-x,rectangle[3]-1-feet],stage,selector:{},
      surfaceSet:passengerRecipe,baseSurfaceSet:passengerRecipe,masks:Object.fromEntries(variants.map(v=>[v,mask]))});
  }
  return frame;
}
let sheets:{day:SpriteImage;night:SpriteImage}|undefined;
function drawSheet(night:boolean):SpriteImage {
  const width=looks.length,height=3,image=new OffscreenCanvas(width,height),paint=image.getContext('2d');
  // Unit tests check the geometry without a painter.
  if(paint)looks.forEach((colors,x)=>colors.forEach((color,y)=>{
    // Platforms are lit: at night the people on them are dimmed less than the land.
    const rgb=[1,3,5].map(i=>Math.trunc(parseInt(color.slice(i,i+2),16)/(night?2:1)));
    paint.fillStyle=`rgb(${rgb.join(',')})`;paint.fillRect(x,y,1,1);
  }));
  return {image,width,height};
}
const catalogs=new WeakMap<RenderCatalog,RenderCatalog>();
/** The catalog with the silhouettes, which this module draws itself. */
export function passengerCatalog(catalog:RenderCatalog):RenderCatalog {
  const known=catalogs.get(catalog);if(known)return known;
  sheets??={day:drawSheet(false),night:drawSheet(true)};
  const binding={image:{url:'',sha256:'',bytes:0},width:looks.length,height:3,sourcePath:''};
  const result:RenderCatalog={...catalog,
    surfaceSets:{...catalog.surfaceSets,[passengerRecipe]:Object.fromEntries(variants.map(v=>[v,binding]))},
    masks:{...catalog.masks,[`${passengerRecipe}/3`]:['1','1','1'],[`${passengerRecipe}/2`]:['1','1']},
    [runtimeSurfaces]:new Map([...(catalog[runtimeSurfaces]??[]),...variants.map(v=>[`${passengerRecipe}/${v}`,v.endsWith('night')?sheets!.night:sheets!.day] as const)])};
  catalogs.set(catalog,result);catalogs.set(result,result);return result;
}

type Person={spot:Spot;look:number};
/** The people on each map column, to paint right after the platform they stand on. */
export class PassengerRenderPlan {
  /** Every frame a scene needs decoded. */
  readonly layers:readonly Layer[];
  private columns=new Map<number,Map<string,Person[]>>();
  private signatures=new Map<number,string>();
  private centerX:number;
  constructor(read:ReadState,crowds:Crowds|undefined) {
    const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);this.centerX=space.centerX;
    for(const platform of crowds?.size?read.mixed?.stationGraph?.platforms??[]:[]) {
      const crowd=crowds!.get(platform.id);if(!crowd)continue;
      const room=standingRoom(platform),seed=Number(BigInt(platform.id)%65521n);
      for(let n=crowd.first;n<crowd.first+Math.min(crowd.count,room.length);n++) {
        const {position,spot}=room[n%room.length],s=space.storage(position),index=s.v*space.horizontalSize+s.h;
        const column=this.columns.get(index)??new Map<string,Person[]>(),people=column.get(key(position))??[];
        people.push({spot,look:mix(seed,n)%looks.length});column.set(key(position),people);this.columns.set(index,column);
      }
    }
    // Nearer people cover those behind them.
    for(const [index,column] of this.columns) {
      for(const people of column.values())people.sort((a,b)=>a.spot.feet-b.spot.feet||a.spot.x-b.spot.x);
      this.signatures.set(index,[...column].map(([at,people])=>`${at}:${people.map(p=>`${p.spot.x},${p.spot.feet},${p.look}`).join(' ')}`).sort().join('|'));
    }
    this.layers=this.columns.size?[{entityId:'passengers',recipeId:passengerRecipe,frame:frameOf(wideSpots[0],0,20),position:[0,0,0]}]:[];
  }
  signature(index:number):string|undefined {return this.signatures.get(index);}
  changedColumns(previous:PassengerRenderPlan):number[] {
    return [...new Set([...this.signatures.keys(),...previous.signatures.keys()])].filter(i=>this.signature(i)!==previous.signature(i));
  }
  /** A column's operations with its people. They take the platform's own place in front of
   * or behind a train, and a click on them finds the platform. */
  place(index:number,operations:TerrainOperation[]):TerrainOperation[] {
    const column=this.columns.get(index);if(!column)return operations;
    return operations.flatMap(op=>{
      if(!('layer' in op)||op.target.kind!=='railway'||op.target.component!=='platform'||op.layer.recipeId===platformWarningRecipe)return [op];
      const {target,layer,widePlatformAxis}=op,p=target.position;
      return [op,...(column.get(key(p))??[]).map(({spot,look}):TerrainOperation=>({target,...(widePlatformAxis?{widePlatformAxis}:{}),
        layer:{entityId:layer.entityId,recipeId:passengerRecipe,frame:frameOf(spot,look,layer.frame.stage),position:[p.x-this.centerX,p.y,p.z]}}))];
    });
  }
}
