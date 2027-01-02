import type {CityHalfSelection,Definition,Position,FixedCityQuery} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import type {Point} from './map-geometry.ts';
import type {RenderCatalog} from './content-recipes.ts';
import {cityProfile,cityStructureByRecipe} from './city-state.ts';
import {contentText} from './content-localization.ts';
import {catalogContribution,catalogHasPack} from './catalog-index.ts';
import {railwayRevision} from './railway-edit.ts';
export {stationBuildingFence as fixedCityFence} from './station-building-edit.ts';
// Exact authored identities carry their own footprint and baked orientation.
export const fixedCityDefinitions=cityProfile.structures.filter(d=>['fixed','variable','half','stadium'].includes(d.kind));
export interface CityCatalogChoice {height:number;side:'back'|'fore';direction:0|2|4|6;color:number}
export interface CityPointerTarget {position:Position;offset?:Point}
/** A city building definition (fixed, variable, half-voxel or the soccer stadium) by recipe ID. */
export const fixedCityDefinition=cityStructureByRecipe;
export function cityCatalogChoice(id:string,choices:Record<string,CityCatalogChoice>={}):CityCatalogChoice {
 const d=fixedCityDefinition(id)!;
 const v=d.halfVariants.find(v=>v.direction===0&&v.side===0)??d.halfVariants[0];
 return choices[id]??{height:d.minimumHeight,side:v?.side===1?'fore':'back',direction:(v?.direction??0) as 0|2|4|6,color:v?.color??0};
}
/** Screen-space parallelogram of one half-voxel inside a diamond of half-axes (rx, ry),
 * matching ExAV jp.co.tripod.chiname.lib.halfvoxel HVCursor / HVControllerImpl geometry. */
export function halfVoxelPolygon(direction:number,side:'back'|'fore',center:Point,rx:number,ry:number):[Point,Point,Point,Point] {
 const n={x:center.x,y:center.y-ry},e={x:center.x+rx,y:center.y},s={x:center.x,y:center.y+ry},w={x:center.x-rx,y:center.y};
 const nw={x:center.x-rx/2,y:center.y-ry/2},ne={x:center.x+rx/2,y:center.y-ry/2},se={x:center.x+rx/2,y:center.y+ry/2},sw={x:center.x-rx/2,y:center.y+ry/2};
 if(direction===2||direction===6)return side==='back'?[w,n,ne,sw]:[sw,ne,e,s];
 return side==='back'?[n,e,se,nw]:[nw,se,s,w];
}
/** Front edge segment and outward screen-space vector for the active half-voxel. */
export function halfVoxelFrontEdge(direction:number,side:'back'|'fore',center:Point,rx:number,ry:number):{a:Point;b:Point;out:Point} {
 const n={x:center.x,y:center.y-ry},e={x:center.x+rx,y:center.y},s={x:center.x,y:center.y+ry},w={x:center.x-rx,y:center.y};
 const nw={x:center.x-rx/2,y:center.y-ry/2},ne={x:center.x+rx/2,y:center.y-ry/2},se={x:center.x+rx/2,y:center.y+ry/2},sw={x:center.x-rx/2,y:center.y+ry/2};
 if(direction===0)return {a:side==='back'?nw:w,b:side==='back'?n:nw,out:{x:-rx/2,y:-ry/2}};
 if(direction===2)return {a:side==='back'?n:ne,b:side==='back'?ne:e,out:{x:rx/2,y:-ry/2}};
 if(direction===4)return {a:side==='back'?e:se,b:side==='back'?se:s,out:{x:rx/2,y:ry/2}};
 return {a:side==='back'?sw:s,b:side==='back'?w:sw,out:{x:-rx/2,y:ry/2}};
}
/** SVG polygon points string for a 20x12 half-diamond icon (center 10,6, rx=9, ry=5). */
export function halfDiamondSvgPoints(direction:number,side:'back'|'fore'):string {
 return halfVoxelPolygon(direction,side,{x:10,y:6},9,5).map(p=>`${p.x},${p.y}`).join(' ');
}
/** Which half of a voxel a tile-local offset (relative to WorldSpace.project) lies on for the given facing axis. */
export function halfPointerSide(direction:number,offset:Point):'back'|'fore' {
 const dx=offset.x-16,dy=(offset.y-8)*2;
 return direction===2||direction===6?(dx+dy<0?'back':'fore'):(dx-dy>0?'back':'fore');
}
/** Resolve context-aware half selection when hovering/clicking with a mouse (HVControllerImpl parity):
 * - Placing onto a 1-half voxel automatically targets the open opposite half along the matching axis.
 * - Removing from a 1-half voxel targets that sole half; on a 2-half voxel, picks the half under the pointer. */
export function resolveHalfPointerSelection(
 read:ReadState,position:Position,definitionId:string,choice:CityCatalogChoice,action:'place'|'remove',offset?:Point
):CityHalfSelection|undefined {
 const d=fixedCityDefinition(definitionId);
 if(!d||d.kind!=='half')return undefined;
 const existing=fixedCityAt(read,position);
 if(action==='remove'){
  if(!existing?.halves.length)return {side:choice.side,direction:choice.direction,color:choice.color};
  if(existing.halves.length===1)return {side:existing.halves[0].side,direction:existing.halves[0].direction as 0|2|4|6,color:choice.color};
  const targetSide=offset?halfPointerSide(existing.halves[0].direction,offset):choice.side;
  const matched=existing.halves.find(h=>h.side===targetSide)??existing.halves[0];
  return {side:matched.side,direction:matched.direction as 0|2|4|6,color:choice.color};
 }
 if(existing?.halves.length===1){
  const only=existing.halves[0];
  const openSide:'back'|'fore'=only.side==='back'?'fore':'back';
  const openSideNum=openSide==='fore'?1:0;
  const axis=only.direction%4;
  const candidates=[
   ...(choice.direction%4===axis?[choice.direction]:[]),
   only.direction,
   (only.direction+4)%8,
  ];
  const dir=candidates.find(c=>d.halfVariants.some(v=>v.side===openSideNum&&v.direction===c&&v.color===choice.color));
  if(dir!==undefined)return {side:openSide,direction:dir as 0|2|4|6,color:choice.color};
 }
 return {side:choice.side,direction:choice.direction,color:choice.color};
}
export function fixedCityAt(read:ReadState,p:Position){return read.mixed?.city?.structures.find(b=>{
 const d=fixedCityDefinition(b.definition.recipeId);
 return d&&p.x>=b.location.x&&p.x<b.location.x+d.sizeX&&p.y>=b.location.y&&p.y<b.location.y+d.sizeY&&p.z>=b.location.z&&p.z<b.location.z+(d.kind==='half'?1:b.height);
});}
export function fixedCityQuery(read:ReadState,position:Position,definition:FixedCityQuery['definition'],remove=false,height?:number,half?:FixedCityQuery['half']):FixedCityQuery|undefined{
 const revision=railwayRevision(read);if(revision===undefined)return;
 const b=remove?fixedCityAt(read,position):undefined;if(remove&&!b)return;
 return {expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:revision,expectedMinute:read.tick,expectedContentVersion:read.contentVersion as FixedCityQuery['expectedContentVersion'],action:remove?'remove':'place',position,definition:remove?null:definition,ownerId:b?.id??'0',expectedOwnerRevision:b?.revision??'0',...(!remove&&height!==undefined?{height}:{}),...(half?{half}:{})};
}
function contribField(c: NonNullable<RenderCatalog['contributions']>[number], tag: string): string {
  const direct = (c as Record<string, unknown>)[tag];
  if (typeof direct === 'string') return direct;
  return c.declaration?.children.find(n => n.tag === tag)?.text ?? '';
}
// A GenericStructure child has no row of its own: its text, categories and player flag are its parent's,
// and its parent's <design> names the variant (MultiSelectorController's design label). Any other building's
// label is its own <type> text; the contribution's `type` property is an internal name and never shown.
export function fixedCityCatalog(catalog:RenderCatalog,locale:string){return fixedCityDefinitions.flatMap(d=>{
 const c=catalogContribution(catalog,d.reference.contributionId);
 if(!c||(c.playerCannotBuild ?? c.declaration?.children.some(n=>n.tag==='playerCannotBuild')))return [];
 const localized=(tag:string)=>contentText(catalog,c,tag,contribField(c,tag),locale);
 const sourceGroup=contribField(c,'group'),sourceSubgroup=contribField(c,'subgroup');
 return [{...d,pluginId:c.pluginId,title:localized('name')||localized('group'),description:localized('description'),
  orientation:d.generatedFrom?localized('design'):contentText(catalog,c,'type',c.declaration?.children.find(n=>n.tag==='type')?.text??'',locale),sourceGroup,sourceSubgroup,group:localized('group'),subgroup:localized('subgroup')}];
});}
// Commercial/VarHeightBuilding.name is the definition name for every city
// definition, including computer-only ones absent from the player catalog.
export function cityDefinitionName(catalog:RenderCatalog,contributionId:string,locale:string):string|undefined{
 const c=catalogContribution(catalog,contributionId);if(!c)return;
 const localized=(tag:string)=>contentText(catalog,c,tag,contribField(c,tag),locale);
 return localized('name')||localized('group')||undefined;
}
export function cityBuildingName(catalog:RenderCatalog|undefined,definition:Pick<Definition,'packId'|'contributionId'>,locale:string):string{
 const {packId,contributionId}=definition;
 return (catalog&&catalogHasPack(catalog,packId)?cityDefinitionName(catalog,contributionId,locale):undefined)??contributionId;
}
// Completion replaces the site identity. Follow only that one source lifecycle
// handoff; deletion, rebuilding and replacement must not select another object.
export interface FixedCityInspection {epoch:string;id:string;definition:Definition;location:Position;height:number;allocator:string}
export function fixedCityInspection(read:ReadState,id:string):FixedCityInspection|undefined{
 const site=read.mixed?.city?.structures.find(b=>b.id===id);
 if(!site?.construction.length)return;
 return {epoch:read.worldEpoch,id,definition:{...site.definition},location:{...site.location},height:site.height,allocator:read.mixed!.nextEntityId};
}
export function completedFixedCityOwner(site:FixedCityInspection|undefined,after:ReadState,id:string){
 if(!site||site.id!==id||site.epoch!==after.worldEpoch||after.mixed?.city?.structures.some(b=>b.id===id))return;
 return after.mixed?.city?.structures.find(b=>!b.construction.length&&BigInt(b.id)>=BigInt(site.allocator)&&
  b.definition.packId===site.definition.packId&&b.definition.contributionId===site.definition.contributionId&&b.definition.recipeId===site.definition.recipeId&&
  b.location.x===site.location.x&&b.location.y===site.location.y&&b.location.z===site.location.z&&b.height===site.height);
}
