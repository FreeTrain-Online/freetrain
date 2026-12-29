import type {Position,StationBuildingQuery} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import type {RenderCatalog} from './content-recipes.ts';
import {contentText} from './content-localization.ts';
import {catalogContribution} from './catalog-index.ts';
import {railwayRevision} from './railway-edit.ts';
import {constructionFence} from './quote-validity.ts';
import { bundledProfiles } from './content-profiles.ts';
const profile = bundledProfiles.stationProfile;
export const stationDefinitions=profile.definitions;
export const stationBuildingFence=constructionFence;
export function stationBuildingAt(read:ReadState,p:Position){
 return read.mixed?.stationGraph?.buildings.find(b=>{
  const d=stationDefinitions.find(d=>d.reference.recipeId===b.definition.recipeId);
  return d&&p.x>=b.location.x&&p.x<b.location.x+d.sizeX&&p.y>=b.location.y&&p.y<b.location.y+d.sizeY&&p.z>=b.location.z&&p.z<b.location.z+d.height;
 });
}
export function stationBuildingQuery(read:ReadState,position:Position,definition:StationBuildingQuery['definition'],remove=false):StationBuildingQuery|undefined {
 const revision=railwayRevision(read);if(revision===undefined)return;
 const b=remove?stationBuildingAt(read,position):undefined;
 if(remove&&!b)return;
 return {expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:revision,expectedMinute:read.tick,expectedContentVersion:read.contentVersion as StationBuildingQuery['expectedContentVersion'],action:remove?'remove':'place',position,definition:remove?null:definition,stationId:b?.id??'0',expectedStationRevision:b?.revision??'0'};
}
// Authored orientations are separate contributions. Never rotate an existing
// footprint or infer another contribution's heading from its dimensions.
export function stationCatalog(catalog:RenderCatalog,locale:string){return stationDefinitions.map(d=>{
 const contribution=catalogContribution(catalog,d.reference.contributionId)!;
 // <type> names an authored orientation; the contribution's own `type` is its kind ("station").
 const field=(tag:string)=>{const direct=tag==='type'?undefined:(contribution as Record<string,unknown>)[tag];return typeof direct==='string'?direct:contribution.declaration?.children.find(c=>c.tag===tag)?.text??'';};
 const localized=(tag:string)=>contentText(catalog,contribution,tag,field(tag),locale);
 // The typed row carries price and upkeep; an optional pack's recipe loads with its shard only when drawn.
 const number=(tag:'price'|'operationCost')=>{const direct=(contribution as Record<string,unknown>)[tag];
  return typeof direct==='number'||typeof direct==='string'?String(direct):String(catalog.renderRecipes.find(r=>r.id===d.reference.recipeId)?.fields[tag]??0);};
 return {...d,pluginId:contribution.pluginId,familyId:field('group')||field('name'),familyTitle:localized('group')||localized('name'),title:localized('name')||localized('group'),description:localized('description'),orientation:localized('type'),price:number('price'),upkeep:number('operationCost')};
});}
