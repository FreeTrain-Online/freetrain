import type {Position} from '../generated/contracts.ts';

// Hover-to-preview, click-to-build placement with a mouse.
// ExAV's placement controllers (StructPlacementController, MultiSelectorController,
// PlatformController, StationPassagewayController, ...) draw an alpha-blended
// ghost at the voxel under the mouse (onMouseMove) and build there on onClick.
// Two-point tools (passages, land, fences) place their anchor with the first
// click as before; the far end then follows the pointer and the next click builds.
// The host task owns the quote; this only tracks the pointed target.
export interface PlacementHoverHost<T> {
  /** The task builds on click now (place mode, anchor set when needed, not blocked). */
  placing():boolean;
  /** Key of the quote the task currently shows, or '' for none or a non-hover quote. */
  key():string;
  /** Drops the shown hover quote (a two-point task keeps its anchor). */
  clear():void;
  /** Quotes the target under key; with place, builds once the quote is legal. */
  quote(target:T,key:string,place:boolean):void;
  /** The shown quote is ready and legal. */
  ready():boolean;
  commit():void;
}

export const placementKey=(p:Position)=>`${p.x},${p.y},${p.z}`;

export interface PlacementHover<T> {
  /** Pointer moved over target, or left the map (undefined). */
  hover(target?:T):void;
  /** Left click at target. False when the task does not build on click now:
   * the caller then picks as for touch (anchor, removal, ...). */
  place(target:T):boolean;
  /** After a build, show the ghost again where the pointer still rests. */
  resume():void;
}

export function createPlacementHover<T=Position>(host:PlacementHoverHost<T>,keyOf:(target:T)=>string=placementKey as (target:T)=>string):PlacementHover<T> {
  let last:T|undefined;
  return {
    hover(target) {
      if(target===undefined){const was=last;last=undefined;if(was!==undefined&&host.key()===keyOf(was))host.clear();return;}
      if(!host.placing()){last=undefined;return;}
      last=target;
      const key=keyOf(target);
      if(key!==host.key())host.quote(target,key,false);
    },
    place(target) {
      if(!host.placing())return false;
      last=target;
      const key=keyOf(target);
      if(key===host.key()&&host.ready())host.commit();else host.quote(target,key,true);
      return true;
    },
    resume() {
      if(last!==undefined&&host.placing()&&host.key()==='')host.quote(last,keyOf(last),false);
    },
  };
}
