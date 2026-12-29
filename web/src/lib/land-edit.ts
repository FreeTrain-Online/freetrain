import {cityProfile} from './city-state.ts';
export const groundCatalogDefinitions=cityProfile.ground.filter(d=>['land-0d','random-land','forest','rice','vinyl','creek'].includes(d.handler));
export const mixedGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='random-land');
export const staticGroundDefinitions=cityProfile.ground.filter(d=>d.handler==='land-0d');
import type {LandPreview,LandQuery,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {railwayRevision} from './railway-edit.ts';
import {instantiate,traversal,type Layer,type Recipe,type RenderCatalog,type Vec3} from './content-recipes.ts';
import {landPropertyArt,landPropertyRecipe} from './land-property-art.ts';
export function landQuery(read:ReadState,anchor:Position,end:Position,action:LandQuery['action'],definition?:LandQuery['definition'],fenceSide?:number):LandQuery|undefined {
 const revision=railwayRevision(read);if(revision===undefined)return;
 return {expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:revision,expectedMinute:read.tick,
  expectedContentVersion:read.contentVersion as LandQuery['expectedContentVersion'],action,anchor:{...anchor},end:{...end},...(definition?{definition}:{}),
  ...(fenceSide===undefined?{}:{fenceSide})};
}

export const forestGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='forest');
const forestSpecies={
 '{FBD0CD06-016A-4037-AB15-02040218CBAA}':'treeCedar',
 '{4B732903-B207-4693-9CF7-19AED4E42604}':'treePine',
 '{CE18E96E-336B-4C8A-80E6-F149DAEFD6E4}':'treeCamphor',
 '{88868086-3B45-46B5-A3F1-8D0E735DBD1C}':'treeMaple',
 '{77961EC1-0406-42C7-A5F5-ADEC3555400E}':'treeGinkgo',
 '{DF43FB52-E197-451D-B4A3-1114BBFF69D9}':'treeBeech',
 '{25656A24-5E4F-46B5-C477-ECC58BDF8F6F}':'treeBamboo',
} as const;
const forestGrounds={'':'forestNatural','-m':'forestMountain','-g':'forestGrass'} as const;
export function forestGroundLabels(id:string){
 const end=id.indexOf('}')+1;
 return {species:forestSpecies[id.slice(0,end) as keyof typeof forestSpecies],ground:forestGrounds[id.slice(end) as keyof typeof forestGrounds]};
}

export const riceGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='rice');
export const vinylGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='vinyl');

export function creekPreviewLayers(catalog:RenderCatalog,preview:LandPreview,centerX:number,cut:number,waterLevel:number) {
 const recipe=catalog.renderRecipes.find(r=>r.id===preview.query.definition?.recipeId&&r.handler==='creek');
 if(!preview.legal||!recipe)return [];
 return traversal(preview.cells.flatMap(({position:{x,y,z},creekConnections})=>
   creekConnections===undefined||z<waterLevel?[]:instantiate(recipe,'creek-preview',[x-centerX,y,z],{selectors:{connections:creekConnections}})),cut);
}

/** The game chooses cover art at random; pictures and ghosts always make the same choices. */
export function coverChance(x:number,y:number,i=0):number {
 let n=Math.imul(x+97,374761393)^Math.imul(y+89,668265263)^Math.imul(i+1,1274126177);n=Math.imul(n^n>>>13,1103515245);return (n^n>>>16)>>>0;
}
/** ForestBuilder: up to twice the density of trees, each somewhere on the voxel. */
export function forestCellLayers(recipe:Recipe,position:Vec3):Layer[] {
 const [x,y]=position,ground=recipe.frames.find(f=>f.key==='ground'),kinds=recipe.frames.filter(f=>f.key.startsWith('tree/')),density=Number(recipe.fields.density??1);
 const at=(frame:Layer['frame'],dx=0,dy=0):Layer=>({entityId:`${x}/${y}`,recipeId:recipe.id,position,frame:{...frame,cell:[0,0,0],anchor:[frame.anchor![0]-dx,frame.anchor![1]-dy]}});
 const trees=Array.from({length:1+coverChance(x,y)%Math.max(1,2*density)},(_,i)=>{
  const r=coverChance(x,y,i+1),a=r%16,b=(r>>>4)%16;
  return {dx:a+b,dy:(b-a>>1)+10,kind:kinds[(r>>>8)%kinds.length]};
 }).sort((a,b)=>a.dy-b.dy);
 return [...(ground?[at(ground)]:[]),...trees.map(t=>at(t.kind,t.dx,t.dy))];
}
/** Land bought and ground cover placed, as DefaultControllerImpl, RiceFieldBuilder, VinylHouseBuilder and
 * LandPropertyController draw them. Rice and vinyl pieces follow StaticGroundConstruction.Variant. The
 * quote names the mixed cover chosen for each voxel, but not a forest's trees: those are an example. */
export function coverPreviewLayers(source:RenderCatalog,preview:LandPreview,centerX:number,cut:number,waterLevel:number):Layer[] {
 const {action,anchor,end}=preview.query;
 if(!preview.legal||action!=='buy'&&action!=='cover')return [];
 const catalog=action==='buy'?landPropertyArt(source):source,recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
 const minX=Math.min(anchor.x,end.x),maxX=Math.max(anchor.x,end.x),minY=Math.min(anchor.y,end.y),maxY=Math.max(anchor.y,end.y);
 const third=(min:number,value:number,max:number)=>value===min?0:value===max?2:1;
 return traversal(preview.cells.flatMap(({position:{x,y,z},status,definition})=>{
  if(status!==(action==='buy'?'buyable':'placeable')||z<waterLevel)return [];
  const recipe=recipes.get(action==='buy'?landPropertyRecipe:definition?.recipeId??''),at:Vec3=[x-centerX,y,z];
  if(!recipe||recipe.handler==='creek')return [];
  if(recipe.handler==='forest')return forestCellLayers(recipe,at);
  const selectors:Record<string,number>|undefined=recipe.handler==='rice'?{x:third(minX,x,maxX),y:third(minY,y,maxY)}:
   recipe.handler==='vinyl'?{index:recipe.fields.axis==='x'?2-third(minX,x,maxX):y===maxY?2:y===minY?0:1}:undefined;
  // Some covers' source rectangles run on into the next sprite of their sheet. The ground in front hides
  // that on the map; a translucent ghost would show it, so it ends at its own voxel's lower corner.
  return instantiate(recipe,'cover-preview',at,selectors?{selectors}:{}).map(l=>{
   if(!l.frame.rectangle||!l.frame.anchor)return l;
   const [left,top,width,height]=l.frame.rectangle;
   return {...l,frame:{...l.frame,rectangle:[left,top,width,Math.min(height,l.frame.anchor[1]+16)] as typeof l.frame.rectangle}};
  });
 }),cut);
}
