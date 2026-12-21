import type {Definition,LandPreview,Position} from '../generated/contracts.ts';
import {cityProfile} from './city-state.ts';
import {instantiate,traversal,type Recipe,type RenderCatalog} from './content-recipes.ts';
import {catalogContribution} from './catalog-index.ts';
import {contentText} from './content-localization.ts';
import {messages,type Locale} from './localization.ts';
import type {Point} from './map-geometry.ts';

const fencePrefix='{3C004934-9F91-46C1-C477-CA3AD090FC3A}-';
const names={
 '0':'fenceWorksite','1a':'fenceWhite','1b':'fenceDark','2':'fenceWire','3':'fenceRailedWall',
 '4':'fenceLowHedge','5':'fenceHighHedge','6a':'fenceConcrete','6b':'fenceBlock','7':'fenceBrick',
 '8':'fenceShrubs','8a':'fenceShrubsWire','8b':'fenceShrubsHedge','8c':'fenceShrubsConcrete',
 '8c2':'fenceShrubsBlock','8d':'fenceShrubsBrick',
} as const;
export const fenceDefinitions=cityProfile.ground.filter(d=>d.handler==='fence');
export const fenceName=(id:string)=>id.startsWith(fencePrefix)?names[id.slice(fencePrefix.length) as keyof typeof names]:'fenceRemoval';
/** Localized display label for any fence definition (bundled or from an optional plugin set). */
export function fenceLabel(id:string,locale:Locale,catalog?:RenderCatalog):string {
 const bundledKey=id.startsWith(fencePrefix)?names[id.slice(fencePrefix.length) as keyof typeof names]:undefined;
 if(bundledKey)return messages[locale][bundledKey];
 const def=fenceDefinitions.find(d=>d.reference.recipeId===id);
 if(def?.remover)return messages[locale].fenceRemoval;
 const contrib=catalog&&catalogContribution(catalog,id);
 if(contrib){
  const name=contentText(catalog,contrib,'name',contrib.name??'',locale);
  const group=contentText(catalog,contrib,'group',contrib.group??'',locale);
  if(name||group)return name||group;
 }
 return id;
}
export const fenceSides=['signalNorth','signalEast','signalSouth','signalWest'] as const;
export const findFence=(d:Definition|null|undefined)=>fenceDefinitions.find(f=>f.reference.packId===d?.packId&&
 f.reference.contributionId===d?.contributionId&&f.reference.recipeId===d?.recipeId);

export function alignFenceEnd(anchor:Position,end:Position):Position {
 return Math.abs(end.x-anchor.x)>=Math.abs(end.y-anchor.y)?{...end,y:anchor.y}:{...end,x:anchor.x};
}

/** ExAV chooses the side in the projected diamond of the aligned endpoint. */
export function fencePointerSide(anchor:Position,end:Position,offset:Point):number {
 if(end.x!==anchor.x)return offset.y<8?0:2;
 if(end.y!==anchor.y)return offset.x>15?1:3;
 if(offset.x>15)return offset.y<8?1:2;
 return offset.y<8?0:3;
}

export function fenceSelection(anchor:Position,rawEnd:Position,side?:number) {
 const end=side===undefined?rawEnd:alignFenceEnd(anchor,rawEnd);
 const minX=Math.min(anchor.x,end.x),maxX=Math.max(anchor.x,end.x),minY=Math.min(anchor.y,end.y),maxY=Math.max(anchor.y,end.y);
 const area=(maxX-minX+1)*(maxY-minY+1);
 if(end.z!==anchor.z||area>4096||side!==undefined&&(side%2===0?end.y!==anchor.y:end.x!==anchor.x))return;
 const selection=new Map<string,{position:Position;sides:number[]}>();
 const select=(x:number,y:number,s:number)=>{
  const key=`${x},${y}`,existing=selection.get(key);
  if(existing)existing.sides.push(s);
  else selection.set(key,{position:{x,y,z:anchor.z},sides:[s]});
 };
 for(let x=minX;x<=maxX;x++){
  if(side===undefined){select(x,minY,0);select(x,maxY,2);}
  else for(let y=minY;y<=maxY;y++)select(x,y,side);
 }
 if(side===undefined)for(let y=minY;y<=maxY;y++){select(minX,y,3);select(maxX,y,1);}
 return {area,cells:[...selection.values()]};
}

export function fenceLayer(recipe:Recipe, id:string, p:Position, centerX:number, side:number) {
 return instantiate(recipe,id,[p.x-centerX,p.y,p.z],{selectors:{direction:side*2}})[0];
}

export function fencePreviewLayers(catalog:RenderCatalog,preview:LandPreview,centerX:number,cut:number,water:number) {
 if(!preview.legal||preview.query.action!=='fence')return [];
 const definition=findFence(preview.query.definition);
 const recipe=catalog.renderRecipes.find(r=>r.id===definition?.reference.recipeId&&r.handler==='fence');
 if(!recipe)return [];
 return traversal(preview.cells.flatMap(c=>c.position.z<water?[]:(c.fenceEdges??[])
   .filter(e=>!definition!.remover||e.previous!==null)
   .map(e=>fenceLayer(recipe,'fence-preview',c.position,centerX,e.side))),cut);
}
