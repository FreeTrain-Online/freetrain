import type {ReadState} from './session-client.ts';
type Entity=NonNullable<ReadState['entities']>[number];
type Positions=ReadonlyMap<string,number>;
export interface EntityIndex {get(id:string):Entity|undefined;has(id:string):boolean}
const positions=new WeakMap<readonly Entity[],Positions>();
/** Row positions by ID. Immutable transport arrays own their index weakly, so
 * superseded worlds can be collected. Never cache mutable/unvalidated caller-owned arrays. */
export function entityPositions(entities:readonly Entity[]):Positions {
 let index=Object.isFrozen(entities)?positions.get(entities):undefined;
 if(!index){index=new Map(entities.map((e,i)=>[e.id,i]));if(Object.isFrozen(entities))positions.set(entities,index);}
 return index;
}
/** A successor with the same IDs in the same order keeps its predecessor's positions. */
export function shareEntityPositions(before:readonly Entity[],after:readonly Entity[]) {
 if(Object.isFrozen(after))positions.set(after,entityPositions(before));
}
export function entitiesById(entities:readonly Entity[]):EntityIndex {
 const index=entityPositions(entities);
 return {get:id=>{const i=index.get(id);return i===undefined?undefined:entities[i];},has:id=>index.has(id)};
}
