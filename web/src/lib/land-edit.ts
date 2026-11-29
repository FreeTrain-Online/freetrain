import {cityProfile} from './city-state.ts';
export const groundCatalogDefinitions=cityProfile.ground.filter(d=>['land-0d','random-land','forest','rice','vinyl','creek'].includes(d.handler));
export const mixedGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='random-land');
export const staticGroundDefinitions=cityProfile.ground.filter(d=>d.handler==='land-0d');
import type {LandPreview,LandQuery,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {railwayRevision} from './railway-edit.ts';
import {instantiate,traversal,type RenderCatalog} from './content-recipes.ts';
export function landQuery(read:ReadState,anchor:Position,end:Position,action:LandQuery['action'],definition?:LandQuery['definition'],fenceSide?:number):LandQuery|undefined {
 const revision=railwayRevision(read);if(revision===undefined)return;
 return {expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:revision,expectedMinute:read.tick,
  expectedContentVersion:read.contentVersion as LandQuery['expectedContentVersion'],action,anchor:{...anchor},end:{...end},...(definition?{definition}:{}),
  ...(fenceSide===undefined?{}:{fenceSide})};
}

export const forestGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='forest');
const forestSpecies=['treeCedar','treePine','treeCamphor','treeMaple','treeGinkgo','treeBeech'] as const;
export function forestGroundLabels(id:string){
 const i=forestGroundDefinitions.findIndex(d=>d.reference.recipeId===id);
 return {species:forestSpecies[i%6],ground:(['forestNatural','forestMountain','forestGrass'] as const)[Math.floor(i/6)]};
}

export const riceGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='rice');
export const vinylGroundDefinitions=groundCatalogDefinitions.filter(d=>d.handler==='vinyl');

export function creekPreviewLayers(catalog:RenderCatalog,preview:LandPreview,centerX:number,cut:number,waterLevel:number) {
 const recipe=catalog.renderRecipes.find(r=>r.id===preview.query.definition?.recipeId&&r.handler==='creek');
 if(!preview.legal||!recipe)return [];
 return traversal(preview.cells.flatMap(({position:{x,y,z},creekConnections})=>
   creekConnections===undefined||z<waterLevel?[]:instantiate(recipe,'creek-preview',[x-centerX,y,z],{selectors:{connections:creekConnections}})),cut);
}
