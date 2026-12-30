import { maximumWorldObjects } from './world-limits.ts';
import type { SnapshotRead as Snapshot, CityRead as City } from './live-mixed-state.ts';
import type {Definition,MixedAction} from '../generated/contracts.ts';
import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.cityProfile;
import type {ReadState} from './session-client.ts';
import {WorldSpace,cellKey} from './map-geometry.ts';
import {terrainById} from './terrain-state.ts';
import {entitiesById,occupancyOf} from './entity-index.ts';
import {isImmutable,rowChanges} from './immutable-sharing.ts';
import type {EntityChanges} from './mixed-state.ts';
const equal=(a:unknown,b:unknown)=>a===b||JSON.stringify(a)===JSON.stringify(b);
const same=(a:Definition,b:Definition)=>a.packId===b.packId&&a.contributionId===b.contributionId&&a.recipeId===b.recipeId;
const key=(p:{x:number;y:number;z:number})=>`${p.x},${p.y},${p.z}`;
const max=9223372036854775807n;
const validatedHeat=new WeakSet<object>();
export const cityProfile=profile;
export const cityOwners=(c:City|undefined)=>c?[...c.properties,...c.structures,...c.ground,...c.fenceHosts]:[];
export const structureTimers=(s:City['structures'][number])=>[...s.construction.map(v=>v.callback),s.subsidiary?.callback];
export const cityTimers=(c:City|undefined):MixedAction[]=>c?[...c.structures.flatMap(structureTimers),c.heatCallback,c.developmentCallback].filter((a):a is MixedAction=>!!a):[];
// A composed profile binds tens of thousands of structures (GenericStructure children): index them.
const definitionKey=(d:Definition)=>`${d.packId}\n${d.contributionId}\n${d.recipeId}`;
const structuresByKey=new Map(profile.structures.map(s=>[definitionKey(s.reference),s]));
const structuresByRecipe=new Map(profile.structures.map(s=>[s.reference.recipeId,s]));
const groundByKey=new Map(profile.ground.map(s=>[definitionKey(s.reference),s]));
/** The city structure an exact definition names. */
export const cityStructure=(d:Definition)=>structuresByKey.get(definitionKey(d));
/** The city structure whose recipe is <id> (recipe IDs are unique across the enabled packs). */
export const cityStructureByRecipe=(id:string)=>structuresByRecipe.get(id);
const structureDefinition=cityStructure;
const groundDefinition=(d:Definition)=>groundByKey.get(definitionKey(d));
// P8-17: the soccer stadium structure (its own special-structure tool).
export const stadiumDefinition=(d:Definition)=>{const s=structureDefinition(d);return s?.kind==='stadium'?s:undefined;};
const price=(d:NonNullable<ReturnType<typeof structureDefinition>>,height:number)=>BigInt(d.unitPrice)*BigInt(d.kind==='variable'?height:1);
const producerIndexes=new WeakMap<object,ReadonlyMap<string,City['producers'][number]>>();
function producersById(rows:City['producers']) {
 let index=isImmutable(rows)?producerIndexes.get(rows):undefined;
 if(!index){index=new Map(rows.map(p=>[p.ownerId,p]));if(isImmutable(rows))producerIndexes.set(rows,index);}
 return index;
}
/** The checks of single rows, against the rows they refer to. */
function cityChecks(read:Snapshot,c:City) {
 const listeners=read.mixed!.stationGraph?.listeners??[],space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 const entities=entitiesById(read.entities!),producers=producersById(c.producers);
 const stadiums=new Map((read.mixed!.economy?.stadiums??[]).map(t=>[t.ownerId,t]));
 const owner=(o:{id:string;revision:string;location:{x:number;y:number;z:number}},d:Definition,sx:number,sy:number,sz:number,owned:boolean,reusable:boolean,value:bigint,transparent:boolean)=>{
  const e=entities.get(o.id);
  if(!e||e.revision!==o.revision||!equal(e.anchor,o.location)||!same(e.definition,d)||e.owned!==owned||e.silentlyReclaimable!==reusable||BigInt(e.value)!==value||value<0n||value>max||sx*sy*sz!==e.footprint.length)return false;
  const offsets=new Set(e.footprint.map(f=>key(f.offset)));
  return offsets.size===e.footprint.length&&e.footprint.every(f=>f.transparent===transparent&&f.offset.x>=0&&f.offset.x<sx&&f.offset.y>=0&&f.offset.y<sy&&f.offset.z>=0&&f.offset.z<sz);
 };
 const hasProducer=(id:string,d:Definition,height:number,required:boolean)=>{
  const p=producers.get(id);return required?!!p&&same(p.initialDefinition,d)&&p.initialHeight===height:!p;
 };
 const structure=(s:City['structures'][number])=>{const d=structureDefinition(s.definition);
  if(!d||s.height<d.minimumHeight||s.height>d.maximumHeight||s.halves.length>2||(d.kind==='half')!==(s.halves.length>0)||
   !hasProducer(s.id,s.definition,s.height,s.construction.length===0&&!!d.population))return false;
  if(s.halves.length&&(!s.owned||s.construction.length||new Set(s.halves.map(h=>h.side)).size!==s.halves.length||new Set(s.halves.map(h=>h.direction%4)).size!==1||s.halves.some(h=>{
   const v=structureDefinition(h.definition);return !v||v.kind!=='half'||!v.halfVariants.some(f=>f.direction===h.direction&&f.side===(h.side==='back'?0:1)&&f.color===h.color);
  })))return false;
  // A completed stadium (PThreeDimStructure) is valued at its declared price.
  const value=s.construction.length?0n:d.kind==='variable'||d.kind==='stadium'?price(d,s.height):BigInt(s.subsidiary?.marketPrice??'-1');
  if(!owner(s,s.definition,d.sizeX,d.sizeY,d.kind==='half'?1:s.height,s.owned,false,value,false))return false;
  if(s.construction.length){
   const offsets=new Set(s.construction.map(v=>key(v.offset)));
   if(s.owned||s.subsidiary||offsets.size!==d.sizeX*d.sizeY*s.height||s.construction.every(v=>v.cell.state===4)||s.construction.some(v=>
    v.offset.x<0||v.offset.x>=d.sizeX||v.offset.y<0||v.offset.y>=d.sizeY||v.offset.z<0||v.offset.z>=s.height||
    v.cell.needsDoor&&v.offset.x===0&&v.offset.y===d.sizeY-1||(v.cell.state<4)!==!!v.callback||
    v.callback&&(v.callback.handlerId!==`city/construction/${s.id}/${v.offset.x}/${v.offset.y}/${v.offset.z}`||v.callback.interval!=='0'||BigInt(v.callback.dueMinute)-BigInt(read.tick)>119n)))return false;
  }else if(d.kind==='stadium'?s.subsidiary||!s.owned||!stadiums.has(s.id)||!listeners.some(l=>l.providerId===s.id):!s.subsidiary)return false;
  if(d.kind==='stadium'&&s.caller!=='legacyplayer')return false;
  if(s.subsidiary&&(BigInt(s.subsidiary.marketPrice)<0n||BigInt(s.subsidiary.totalLandValue)<0n||s.subsidiary.callback&&
    (s.subsidiary.callback.handlerId!==`city/subsidiary/${s.id}`||s.subsidiary.callback.interval!=='0')))return false;
  return true;
 };
 const ground=(g:City['ground'][number])=>{const d=groundDefinition(g.definition);
  if(!d||!['land-0d','rice','vinyl'].includes(d.handler)||g.variant<0||
   (d.handler==='land-0d'?g.variant!==0:d.handler==='rice'?g.variant>8:g.variant>2)||
   !owner(g,g.definition,1,1,1,g.owned,true,BigInt(d.price),true)||!hasProducer(g.id,g.definition,1,!!d.population))return false;
  return true;
 };
 const box=(p:{x:number;y:number;z:number},x:number,y:number,z:number)=>x>0&&y>0&&z>0&&[p,{...p,x:p.x+x-1},{...p,y:p.y+y-1},{x:p.x+x-1,y:p.y+y-1,z:p.z+z-1}].every(v=>space.contains(v));
 const landValue=(v:City['landCache'][number])=>BigInt(v.landValue)>=0n&&BigInt(v.entityValue)>=0n&&box(v.corner,v.sizeX,v.sizeY,1);
 const plan=(p:City['plans'][number])=>{
  const scan=p.scanning;
  // A new plan keeps the default location until its first successful pick.
  const initialScan=p.phase==='start'&&scan?.x===0&&scan.y===0&&scan.z===0;
  if(!read.mixed!.stationGraph?.buildings.some(b=>b.id===p.stationId)||p.budget<0||p.work.length!==4||p.work.some(i=>i<0))return false;
  if(scan ? !initialScan&&!space.contains(scan) : p.phase!=='start')return false;
  if((p.phase==='fitplace'||p.phase==='build')&&(!p.selected||!scan||key(p.selected.site)!==key(scan)))return false;
  const v=p.selected;if(!v)return true;
  // FitPlace checks the footprint after a candidate has been published.
  if(!space.contains(v.site)||v.sizeX<1||v.sizeY<1||v.height<1||BigInt(v.value)<0n||BigInt(v.finalPrice)<0n)return false;
  const d=structureDefinition(v.definition),g=groundDefinition(v.definition);
  return !(d?d.computerCannotBuild||d.kind==='half'||v.sizeX!==d.sizeX||v.sizeY!==d.sizeY||v.height<d.minimumHeight||v.height>d.maximumHeight||BigInt(v.value)!==price(d,v.height)||v.value!==v.finalPrice:
   !g||g.computerCannotBuild||v.height!==1||v.sizeX<3||v.sizeX>5||v.sizeY<3||v.sizeY>5||BigInt(v.value)!==BigInt(g.price)*4n||BigInt(v.finalPrice)!==BigInt(g.price)*BigInt(v.sizeX)*BigInt(v.sizeY));
 };
 let byId:Map<string,City['structures'][number]>|undefined;const structures=()=>byId??=new Map(c.structures.map(s=>[s.id,s]));
 const listener=(l:typeof listeners[number],cityOwned:boolean)=>{
  if(!cityOwned)return !l.provider||l.provider.input==='controlled';
  const p=producers.get(l.providerId),v=l.provider;if(!p||!v)return false;
  const s=structures().get(l.providerId),d=s?structureDefinition(p.initialDefinition):undefined,g=s?undefined:groundDefinition(p.initialDefinition);
  // P8-17: the stadium's special listener mirrors its PopulationImpl populs/enters.
  if(d?.kind==='stadium'){const t=stadiums.get(l.providerId);
   if(!t||v.input!=='city-stadium'||!v.special||v.landValue!==0||v.xySize!==1||v.zSize!==1||
    !equal(v.population,{kind:'StadiumPopulation',base:t.base,factor:1,entering:t.entering,children:[],tables:[]}))return false;
   return true;}
  const population=d?.kind==='variable'?{kind:'MultiplierPopulation',base:0,factor:p.initialHeight,entering:0,children:[d.population],tables:[]}:d?.population??g?.population;
  if(v.input!==`city-${d?.kind??'ground'}`||v.special||v.xySize!==(d?d.sizeX*d.sizeY:1)||v.zSize!==(s&&d?.kind!=='half'?p.initialHeight:1)||!equal(v.population,population))return false;
  return true;
 };
 let occupancy:ReturnType<typeof occupancyOf>|undefined;const occupied=()=>occupancy??=occupancyOf(read.entities!);
 const fence=(f:City['fences'][number])=>{const d=groundDefinition(f.definition);
  return f.side>=0&&f.side<=3&&space.contains(f.location)&&occupied().get(cellKey(f.location))===f.hostOwnerId&&d?.handler==='fence'&&!d.remover;};
 return {fence,
  properties:(o:City['properties'][number])=>owner(o,profile.propertyDefinition,1,1,1,true,true,0n,false),
  fenceHosts:(o:City['fenceHosts'][number])=>owner(o,profile.fenceHostDefinition,1,1,1,true,true,0n,true),
  structures:structure,ground,plan,listener,landValue};
}
const validCityCallbacks=(c:City)=>!(c.heatCallback&&(c.heatCallback.handlerId!=='city/heat'||BigInt(c.heatCallback.interval)<=0n)||
 c.developmentCallback&&(c.developmentCallback.handlerId!=='city/development'||BigInt(c.developmentCallback.interval)<=0n));
function validSettings(c:City):boolean {
 // The three switches (not ExAV) are the only non-numbers: growthEnabled is written only as false, the others only as true.
 const {growthEnabled,cityRoads,balancedGrowth,...numbers}=c.settings;
 return [growthEnabled,cityRoads,balancedGrowth].every(v=>v===undefined||typeof v==='boolean')&&Object.values(numbers).every(v=>Number.isFinite(v))&&
  c.settings.updateFrequencyHours>=1&&c.settings.maximumPricePower!==0&&Number.isFinite(1/c.settings.maximumPricePower);
}
const uniqueFences=(c:City)=>new Set(c.fences.map(f=>`${key(f.location)}/${f.side}`)).size===c.fences.length;
export function validCity(read:Snapshot):boolean {
 const c=read.mixed?.city;
 // A city discriminator cannot be laundered through controlled/foreign owners.
 const listeners=read.mixed?.stationGraph?.listeners??[];
 if(!c)return listeners.every(l=>!l.provider||l.provider.input==='controlled');
 const check=cityChecks(read,c);
 const owners=cityOwners(c),ids=new Set(owners.map(o=>o.id)),producers=producersById(c.producers);
 const reserved=new Set([...(read.mixed!.stationGraph?.buildings??[]).map(o=>o.id),
  ...(read.mixed!.stationGraph?.platforms??[]).map(o=>o.id),...(read.mixed!.fleet?.trains??[]).flatMap(t=>[t.id,...t.cars.map(v=>v.id)]),
  ...(read.mixed!.fleet?.groups??[]).map(o=>o.id),...(read.mixed!.fleet?.controllers??[]).map(o=>o.id)]);
 if(c.format!==1||owners.length>maximumWorldObjects||ids.size!==owners.length||owners.some(o=>reserved.has(o.id)||terrainById(read.terrain!.occupants,o.id,v=>v.entityId)||BigInt(o.id)<1n||BigInt(o.revision)<0n)||
  producers.size!==c.producers.length||c.structures.reduce((n,s)=>n+s.construction.length,0)>maximumWorldObjects)return false;
 // City owners and railway voxels are disjoint. Check the whole set once
 // instead of scanning the railway for every building and parcel.
 if(ids.size&&read.mixed!.voxels.some(v=>ids.has(v.ownerId)))return false;
 const structures=new Map(c.structures.map(s=>[s.id,s])),groundIds=new Set(c.ground.map(g=>g.id));
 if(c.producers.some(p=>!structures.has(p.ownerId)&&!groundIds.has(p.ownerId)))return false;
 const heat=c.heat,n=(read.map.width+2)*(read.map.height+2);
 if((heat===undefined)!==(read.mixed?.journalCursor!==undefined))return false;
 if(heat){
 const reusableHeat=isImmutable(heat)&&[heat.q,heat.back,heat.rho].every(isImmutable);
 if(heat.horizontalSize!==read.map.width||heat.verticalSize!==read.map.height||heat.q.length!==n||heat.back.length!==n||heat.rho.length!==n||
  (!reusableHeat||!validatedHeat.has(heat))&&([heat.q,heat.back,heat.rho].some(a=>a.some(v=>!Number.isFinite(v)||Math.abs(v)>3.4028234663852886e38))||heat.rho.some(v=>v<0)))return false;
 if(reusableHeat)validatedHeat.add(heat);
 }
 if(!validSettings(c))return false;
 if(!c.structures.every(check.structures)||!c.ground.every(check.ground)||!c.properties.every(check.properties)||!c.fenceHosts.every(check.fenceHosts))return false;
 if(!uniqueFences(c)||!c.fences.every(check.fence))return false;
 if(new Set(c.landCache.map(v=>`${key(v.corner)}/${v.sizeX}/${v.sizeY}`)).size!==c.landCache.length||!c.landCache.every(check.landValue))return false;
 if(new Set(c.plans.map(p=>p.stationId)).size!==c.plans.length||!c.plans.every(check.plan))return false;
 if(!validCityCallbacks(c))return false;
 const timers=cityTimers(c);if(new Set(timers.map(t=>t.handlerId)).size!==timers.length)return false;
 return listeners.every(l=>check.listener(l,ids.has(l.providerId)));
}
const ownerKinds=['properties','structures','ground','fenceHosts'] as const;
/** Proves the city valid from its validated predecessor by checking the changed rows, and
 * the rows that refer to them. The caller has established which entities changed, that all
 * owners are distinct, and that city owners own no voxels. False means unproven:
 * validCity decides. Time only advances, which cannot invalidate a retained row. */
export function certifyCity(previous:Snapshot,read:Snapshot,{moved,rebuilt}:EntityChanges):boolean {
 const a=previous.mixed!,b=read.mixed!,p=a.city,c=b.city;
 if(!p||!c||c.format!==p.format||c.heat!==p.heat||a.economy?.stadiums!==b.economy?.stadiums||
  (a.journalCursor===undefined)!==(b.journalCursor===undefined)||c.settings!==p.settings&&!validSettings(c))return false;
 const check=cityChecks(read,c),old=a.stationGraph?.listeners,listeners=b.stationGraph?.listeners??[];
 const producerRows=rowChanges(p.producers,c.producers),listenerRows=rowChanges(old,listeners);
 // Owners whose own row can be retained while a row that refers to them changed.
 const related=new Set([...producerRows.gone,...producerRows.fresh].map(row=>row.ownerId));
 for(const l of listenerRows.gone)related.add(l.providerId);
 let resized=false;
 for(const kind of ownerKinds) {
  type Row=City[OwnerKind][number];
  const rows:readonly Row[]=c[kind],valid=check[kind] as (row:Row)=>boolean,changes=rowChanges<Row>(p[kind],rows);
  const fresh=new Set(changes.fresh),left=new Set(changes.gone.map(o=>o.id));
  for(const o of changes.fresh){
   if(BigInt(o.id)<1n||BigInt(o.revision)<0n||!valid(o))return false;
   if(!left.delete(o.id)){resized=true;related.add(o.id);}
  }
  for(const id of left){resized=true;related.add(id);}
  if((moved.size||related.size)&&rows.some(o=>!fresh.has(o)&&(moved.has(o.id)||related.has(o.id)&&!valid(o))))return false;
 }
 if(resized&&cityOwners(c).length>maximumWorldObjects||c.structures!==p.structures&&c.structures.reduce((n,s)=>n+s.construction.length,0)>maximumWorldObjects)return false;
 // An owner without the row that a producer belongs to must have no producer.
 if(resized||c.producers!==p.producers){
  const producers=producersById(c.producers),hosts=new Set([...c.structures,...c.ground].map(o=>o.id));
  if(producers.size!==c.producers.length||[...related].some(id=>producers.has(id)&&!hosts.has(id)))return false;
 }
 if(c.fences!==p.fences&&!uniqueFences(c)||(c.fences!==p.fences||rebuilt.size)&&!c.fences.every(check.fence))return false;
 if(c.landCache!==p.landCache&&(new Set(c.landCache.map(v=>`${key(v.corner)}/${v.sizeX}/${v.sizeY}`)).size!==c.landCache.length||!c.landCache.every(check.landValue)))return false;
 if(c.plans!==p.plans&&new Set(c.plans.map(v=>v.stationId)).size!==c.plans.length||(c.plans!==p.plans||rebuilt.size)&&!c.plans.every(check.plan))return false;
 // Every timer's handler names its owner, so the row checks imply distinct handlers.
 if(!validCityCallbacks(c))return false;
 if(old===b.stationGraph?.listeners&&!related.size)return true;
 const owned=new Set(cityOwners(c).map(o=>o.id)),fresh=new Set(listenerRows.fresh);
 return listeners.every(l=>!fresh.has(l)&&!related.has(l.providerId)||check.listener(l,owned.has(l.providerId)));
}
type ReadCity=NonNullable<NonNullable<ReadState['mixed']>['city']>;
type OwnerKind=typeof ownerKinds[number];
// validCity guarantees at most one producer per owner. A host can have several fences,
// whose order within that host is part of the same-revision comparison.
const producersByOwner=(city:ReadCity)=>new Map(city.producers.map(p=>[p.ownerId,p]));
function fencesByHost(city:ReadCity){
 const hosts=new Map<string,ReadCity['fences'][number][]>();
 for(const fence of city.fences){
  const group=hosts.get(fence.hostOwnerId);
  if(group)group.push(fence);else hosts.set(fence.hostOwnerId,[fence]);
 }
 return hosts;
}
export function validCitySuccessor(before:ReadCity|undefined,after:City|undefined,allocator:string):boolean {
 if(before===after)return true;
 if(!after)return !before;
 if(!before)return cityOwners(after).every(o=>BigInt(o.id)>=BigInt(allocator));
 const producersChanged=before.producers!==after.producers,fencesChanged=before.fences!==after.fences;
 if(!producersChanged&&!fencesChanged&&ownerKinds.every(kind=>before[kind]===after[kind]))return true;
 const old=new Map<string,{kind:OwnerKind;owner:ReadCity[OwnerKind][number]}>();
 // Without related changes, a row that is the predecessor's own object has nothing to compare.
 const all=producersChanged||fencesChanged;
 for(const kind of ownerKinds)for(const [i,owner] of before[kind].entries())if(all||owner!==after[kind][i])old.set(owner.id,{kind,owner});
 const oldProducers=producersChanged?producersByOwner(before):undefined,newProducers=producersChanged?producersByOwner(after):undefined;
 const oldFences=fencesChanged?fencesByHost(before):undefined,newFences=fencesChanged?fencesByHost(after):undefined;
 for(const kind of ownerKinds)for(const [i,o] of after[kind].entries()){
  if(!all&&o===before[kind][i])continue;
  const entry=old.get(o.id);
  if(!entry){if(BigInt(o.id)<BigInt(allocator))return false;continue;}
  if(entry.kind!==kind)return false;
  const prior=entry.owner;
  // Related rows can change even when the owner object itself was retained.
  const a=oldProducers?.get(o.id),b=newProducers?.get(o.id);
  if(o.revision===prior.revision){
   if(!equal(o,prior)||!equal(a,b)||!equal(oldFences?.get(o.id),newFences?.get(o.id)))return false;
   continue;
  }
  if(BigInt(o.revision)<BigInt(prior.revision)||!equal(o.location,prior.location))return false;
  if('definition' in o&&'definition' in prior&&!equal(o.definition,prior.definition))return false;
  if(a&&b&&!equal(a,b))return false;
 }
 return true;
}
