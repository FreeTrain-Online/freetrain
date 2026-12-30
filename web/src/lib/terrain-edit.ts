import type { SnapshotRead as Snapshot } from './live-mixed-state.ts';
import { terrainProfile, terrainLookup, isValidatedTerrain } from './terrain-state.ts';
import type { CornerTerrainSite, Position } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import { WorldSpace, type Point } from './map-geometry.ts';

/** The slope, forest or creek at this exact voxel. */
export function surfaceOccupant(read:ReadState,position:Position) {
  if(!read.terrain)return;
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  if(!space.containsHorizontal(position)||position.z<0||position.z>=read.map.levels)return;
  const s=space.storage(position);
  return isValidatedTerrain(read)
    ?terrainLookup(read as Snapshot).occupant((s.v*read.map.width+s.h)*read.map.levels+position.z)
    :read.terrain.occupants.find(o=>read.entities?.some(e=>e.id===o.entityId&&e.anchor.x===position.x&&e.anchor.y===position.y&&e.anchor.z===position.z));
}

// Canonical selection: the NE vertex of this cell, shared with (x,y-1),
// (x+1,y-1), and (x+1,y). Keep X/Y fixed while the terrain height changes.
export function terrainCornerPoint(read:ReadState,position:Position):Point|undefined {
  if(!read.terrain)return;
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  if(!space.containsHorizontal(position))return;
  const s=space.storage(position),ground=read.terrain.cells[s.v*read.map.width+s.h].ground;
  const occupant=surfaceOccupant(read,{...position,z:ground});
  const p=space.project({...position,z:ground});
  return {x:p.x+16,y:p.y-4*(occupant?.kind==='mountain'?occupant.ne:0)};
}

/** The largest square of corners one atomic edit can hold (terrain-painter.ts strokeCorners).
 *  FreeTrain SE drew a disabled "Target Size" of 1 to 10 and left its loop commented out. */
export const largestBrush=8;
/** The square of corners a brush changes, the pointed corner first. An even square reaches one corner further along +X and +Y. */
export function brushCorners(position:Position,size:number):Position[] {
  const from=-Math.floor((size-1)/2),steps=Array.from({length:size},(_,i)=>from+i);
  const rest=steps.flatMap(dy=>steps.map(dx=>({...position,x:position.x+dx,y:position.y+dy}))).filter(p=>p.x!==position.x||p.y!==position.y);
  return [position,...rest];
}
export const underBrush=(corner:Position,position:Position,size:number)=>{
  const from=-Math.floor((size-1)/2),dx=corner.x-position.x-from,dy=corner.y-position.y-from;
  return dx>=0&&dx<size&&dy>=0&&dy<size;
};
/** Edit sites on the ground of each corner; corners outside the map are left out. */
export function cornerSites(read:ReadState,corners:readonly {position:Position;offsetX:number|null;offsetY:number|null;action:'raise'|'lower'}[]):CornerTerrainSite[] {
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  return corners.filter(c=>space.containsHorizontal(c.position)).map(c=>{
    const s=space.storage(c.position);
    return {position:{...c.position,z:read.terrain!.cells[s.v*read.map.width+s.h].ground},action:c.action,offsetX:c.offsetX,offsetY:c.offsetY};
  });
}

export function pickTerrainIntersection(read:ReadState,point:Point,heightCut:number):Position|undefined {
  const picked=pickTerrainGround(read,point,heightCut);if(!picked)return;
  // Visit the four vertices of the picked diamond; measure actual projected
  // heights, so the marker follows slopes as well as flat ground.
  let best:Position|undefined,distance=Infinity;
  for(const [dx,dy] of [[0,0],[0,1],[-1,1],[-1,0]]){
    const p={x:picked.x+dx,y:picked.y+dy,z:picked.z},corner=terrainCornerPoint(read,p);
    if(!corner)continue;
    const d=(point.x-corner.x)**2+(point.y-corner.y)**2;
    if(d<distance){best=p;distance=d;}
  }
  return best;
}

// QuarterViewDrawer.fromABToXYZ + GroundDisambiguator. Terrain tools target
// the source ground ray, independently of tree alpha, the sea plane and sprites.
export function pickTerrainGround(read:ReadState,point:Point,heightCut:number):Position|undefined {
  if(!read.terrain)return;
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  for(let z=Math.min(heightCut,read.map.levels-1);z>=0;z--){
    const p=space.pick({x:Math.floor(point.x),y:Math.floor(point.y)},z);
    if(!space.contains(p))continue;
    const s=space.storage(p);
    if(read.terrain.cells[s.v*read.map.width+s.h].ground===z)return p;
  }
}

export const terrainReasons = {invalidInput:'cornerInvalid',outside:'outsideMap',unmatchedCorners:'cornerUnmatched',groundLevel:'cornerGround',cornerLimit:'cornerLimit',floor:'cornerFloor',occupied:'cornerOccupied',roof:'cornerRoof',capacityLimit:'cornerCapacity',noChange:'terrainNoChange',inconsistentNeighbors:'repairInconsistent',unrepresentableHeight:'repairUnrepresentable',mountainRequired:'mountainRequired',terraceRequired:'terraceRequired',higherNeighbor:'higherNeighbor'} as const;

// One compact column index per immutable entity array; no scene rebuild or sprite-alpha dependency.
const strategyIndexes=new WeakMap<object,{mountain:Uint8Array;terrace:Uint8Array}>();
export function pickTerrainStrategy(read:ReadState,point:Point,heightCut:number,strategy?:string):Position|undefined {
  if(!strategy||strategy==='placeTerrace'||strategy==='removeCut'||!read.terrain||!read.entities)return pickTerrainGround(read,point,heightCut);
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  let index=strategyIndexes.get(read.entities);
  if(!index){
    index={mountain:new Uint8Array(read.map.width*read.map.height),terrace:new Uint8Array(read.map.width*read.map.height)};
    const kinds=new Map(terrainProfile.definitions.filter(d=>d.treeSpriteCount===0).map(d=>[d.reference.contributionId,d.kind]));
    for(const e of read.entities){const kind=kinds.get(e.definition.contributionId);if(kind!=='mountain'&&kind!=='terrace')continue;
      const s=space.storage(e.anchor);index[kind][s.v*read.map.width+s.h]=e.anchor.z+1;}
    strategyIndexes.set(read.entities,index);
  }
  const heights=index[strategy==='removeTerrace'?'terrace':'mountain'];
  for(let z=Math.min(heightCut,read.map.levels-1);z>=0;z--){
    const p=space.pick({x:Math.floor(point.x),y:Math.floor(point.y)},z);
    if(!space.contains(p))continue;
    const s=space.storage(p);if(heights[s.v*read.map.width+s.h]===z+1)return p;
  }
  return pickTerrainGround(read,point,heightCut);
}
