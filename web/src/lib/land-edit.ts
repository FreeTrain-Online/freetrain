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
