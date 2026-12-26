import type {ReadState} from './session-client.ts';
import {cellKey} from './map-geometry.ts';
import {isImmutable} from './immutable-sharing.ts';
export type Entity=NonNullable<ReadState['entities']>[number];
type Positions=ReadonlyMap<string,number>;
export interface EntityIndex {get(id:string):Entity|undefined;has(id:string):boolean}
const positions=new WeakMap<readonly Entity[],Positions>();
/** Row positions by ID. Immutable transport arrays own their index weakly, so
 * superseded worlds can be collected. Never cache mutable/unvalidated caller-owned arrays. */
export function entityPositions(entities:readonly Entity[]):Positions {
 let index=isImmutable(entities)?positions.get(entities):undefined;
 if(!index){index=new Map(entities.map((e,i)=>[e.id,i]));if(isImmutable(entities))positions.set(entities,index);}
 return index;
}
/** A successor with the same IDs in the same order keeps its predecessor's positions. */
export function shareEntityPositions(before:readonly Entity[],after:readonly Entity[]) {
 if(isImmutable(after))positions.set(after,entityPositions(before));
}
export function entitiesById(entities:readonly Entity[]):EntityIndex {
 const index=entityPositions(entities);
 return {get:id=>{const i=index.get(id);return i===undefined?undefined:entities[i];},has:id=>index.has(id)};
}

/** The owner of every occupied cell. */
export type Occupancy=Map<number,string>;
const occupancies=new WeakMap<readonly Entity[],Occupancy>();
export const footprintCells=(e:Entity)=>e.footprint.map(({offset:o})=>({x:e.anchor.x+o.x,y:e.anchor.y+o.y,z:e.anchor.z+o.z}));
/** Fills an occupancy from entities whose footprints are known to be inside the map. */
export function occupancyOf(entities:readonly Entity[]):Occupancy {
 let cells=occupancies.get(entities);
 if(!cells){cells=new Map();for(const e of entities)for(const p of footprintCells(e))cells.set(cellKey(p),e.id);keepOccupancy(entities,cells);}
 return cells;
}
export function keepOccupancy(entities:readonly Entity[],cells:Occupancy){if(isImmutable(entities))occupancies.set(entities,cells);}
/** Hands the predecessor's occupancy over for a change in place. A world has one live
 * successor, so its cells are never copied; a second successor fills them again. */
export function takeOccupancy(entities:readonly Entity[]):Occupancy {
 const cells=occupancyOf(entities);occupancies.delete(entities);return cells;
}
/** A successor whose entities occupy the same cells keeps the predecessor's occupancy, if any. */
export function shareOccupancy(before:readonly Entity[],after:readonly Entity[]) {
 const cells=before===after?undefined:occupancies.get(before);
 if(cells&&isImmutable(after)){occupancies.delete(before);occupancies.set(after,cells);}
}
