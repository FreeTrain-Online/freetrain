import type { MixedRead, SnapshotRead as Snapshot } from './live-mixed-state.ts';
import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.fleetProfile;
import railPorts from '../../../src/FreeTrain.Online.Content/reference-spatial.json' with {type:'json'};
const railwayProfile = bundledProfiles.railwayProfile;
import type {FleetPose,Fleet,ContentBinding,Definition} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {WorldSpace,int32} from './map-geometry.ts';
import {validFleetRule,maximumLocationRules,maximumControllerRules} from './fleet-controllers.ts';
type ReadFleet=NonNullable<NonNullable<ReadState['mixed']>['fleet']>;
const key=(p:{x:number;y:number;z:number})=>`${p.x},${p.y},${p.z}`;
const samePosition=(a:{x:number;y:number;z:number},b:{x:number;y:number;z:number})=>a.x===b.x&&a.y===b.y&&a.z===b.z;
const equal=(a:unknown,b:unknown)=>a===b||JSON.stringify(a)===JSON.stringify(b);
const binding=(a:ContentBinding,b:ContentBinding)=>a.packId===b.packId&&a.version===b.version&&a.contributionId===b.contributionId;
// A composed profile has thousands of rows. The first match wins, as in a linear search.
function firstBy<T>(rows:readonly T[],key:(row:T)=>string){const index=new Map<string,T>();for(const row of rows)if(!index.has(key(row)))index.set(key(row),row);return index;}
const bindingKey=(b:ContentBinding)=>`${b.packId}\n${b.version}\n${b.contributionId}`,definitionKey=(d:Definition)=>`${d.packId}\n${d.contributionId}\n${d.recipeId}`;
const stocks=firstBy(profile.trains,s=>bindingKey(s.binding)),carTypes=firstBy(profile.cars,c=>c.reference.contributionId);
const railwayBindings=firstBy(railwayProfile.bindings,b=>definitionKey(b.reference));
/** The railway binding an exact definition names. */
export const railwayBinding=(d:Definition)=>railwayBindings.get(definitionKey(d));
const name=(s:string)=>s.trim().length>0&&!/[\u0000-\u001f\u007f-\u009f]/u.test(s);
const junctionPorts=[[1,5,4],[1,5,6],[2,6,5],[2,6,7],[3,7,6],[3,7,0],[4,0,7],[4,0,1],[5,1,0],[5,1,2],[6,2,1],[6,2,3],[7,3,2],[7,3,4],[0,4,3],[0,4,5]];
export function fleetRailPorts(pattern:number):number[]{return pattern<12?railPorts.normalRailPorts[pattern]:pattern<28?junctionPorts[pattern-12]:[Math.floor((pattern-28)%16/4)*2,(Math.floor((pattern-28)%16/4)*2+4)%8];}
function pose(s:FleetPose):boolean {
 return s.kind==='unplaced'?s.location===null&&s.heading===null&&s.countdown===null:
  s.location!==null&&s.heading!==null&&(s.kind==='inside'?s.countdown===null:s.countdown!==null);
}
export function validFleet(read:Snapshot):boolean {return validFleetGraph(read)&&validTrains(read);}
/** Whether validFleetGraph's inputs are those of a validated predecessor. IDs,
 * members and placement are compared by the caller (sameFleetMembership). */
export function sameFleetGraph(before:MixedRead['fleet'],after:MixedRead['fleet']):boolean {
 return !!before&&!!after&&before.rootGroupId===after.rootGroupId&&before.colorTest===after.colorTest&&
  before.groups===after.groups&&before.controllers===after.controllers&&before.trains.length===after.trains.length&&
  before.trains.every((t,i)=>t===after.trains[i]||t.groupId===after.trains[i].groupId);
}
function validFleetGraph(read:Snapshot):boolean {
 const m=read.mixed!,f=m.fleet;if(!f)return true;
 if(f.colorTest && (BigInt(f.colorTest.revision)<1n || !profile.colorTemplates.some(t=>equal(t,f.colorTest!.template)) || ![f.colorTest.body,f.colorTest.line1,f.colorTest.line2,f.colorTest.line3].every(c=>c.length===7&&/^#[0-9a-f]{6}$/.test(c))))return false;
 if(f.trains.reduce((n,t)=>n+t.cars.length,0)>1024)return false;
 const spatial=entitiesById(read.entities!),ids=new Set<string>();
 for(const row of [...f.trains,...f.trains.flatMap(t=>t.cars),...f.groups,...f.controllers]){
  if(ids.has(row.id)||spatial.has(row.id)||BigInt(row.id)>=BigInt(m.nextEntityId))return false;ids.add(row.id);
 }
 const groups=new Map(f.groups.map(g=>[g.id,g])),controllers=new Map(f.controllers.map(c=>[c.id,c]));
 const root=groups.get(f.rootGroupId),reference=(id:string|null)=>id===null||controllers.has(id);
 if(!root||root.parentId!==null||f.controllers.filter(c=>c.kind==='simple').length!==1||f.controllers.filter(c=>c.kind==='delegation').length!==1)return false;
 for(const c of f.controllers){
  if(!name(c.name)||(['simple','delegation'].includes(c.kind)?c.provider!==null:!c.provider||!profile.providers.some(p=>p.kind===c.kind&&binding(c.provider!,p.binding)))||
   c.kind!=='timetable'&&(c.harbors.length||(c.junctions?.length??0))||
   new Set((c.junctions??[]).map(j=>key(j.location))).size!==(c.junctions?.length??0)||new Set(c.harbors.map(h=>key(h.location))).size!==c.harbors.length||
   c.harbors.some(h=>(h.kind==='pass'||h.kind==='advanced')&&(h.minutes!==0||h.reverse)||h.kind==='daily'&&h.minutes>=1440||h.kind!=='advanced'&&!!h.rules?.length||
    (h.rules?.length??0)>maximumLocationRules||h.rules?.some(r=>!validFleetRule(r,false)))||
   c.junctions?.some(j=>(j.rules?.length??0)>maximumLocationRules||j.rules?.some(r=>!validFleetRule(r,true)))||
   [...c.harbors,...c.junctions??[]].reduce((n,s)=>n+(s.rules?.length??0),0)>maximumControllerRules)return false;
 }
 for(const g of f.groups){
  if(!name(g.name)||!reference(g.controllerId)||g.id!==root.id&&(!g.parentId||!groups.has(g.parentId)))return false;
  const expected=new Set([...f.groups.filter(c=>c.parentId===g.id).map(c=>c.id),...f.trains.filter(t=>t.groupId===g.id).map(t=>t.id)]);
  if(g.members.length!==expected.size||g.members.some(id=>!expected.delete(id)))return false;
  const seen=new Set<string>();let current:typeof g|undefined=g;
  while(current){if(seen.has(current.id))return false;seen.add(current.id);current=current.parentId===null?undefined:groups.get(current.parentId);}
 }
 return true;
}
/** Every train's stock, formation, passengers and poses, and that the cars on the
 * voxels are exactly the cars inside. The graph supplies valid groups and controllers. */
export function validTrains(read:Snapshot):boolean {
 const m=read.mixed!,f=m.fleet;if(!f)return true;
 const groups=new Set(f.groups.map(g=>g.id)),controllers=new Set(f.controllers.map(c=>c.id));
 const reference=(id:string|null)=>id===null||controllers.has(id);
 const occupied=new Map<string,typeof m.voxels[number]>();
 for(const v of m.voxels)if(v.traffic?.car){if(occupied.has(v.traffic.car.carId))return false;occupied.set(v.traffic.car.carId,v);}
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 for(const t of f.trains){
  const stock=stocks.get(bindingKey(t.definition));
  if(!stock||!name(t.name)||!groups.has(t.groupId)||!reference(t.controllerId)||t.purchaseMinute!==null&&BigInt(t.purchaseMinute)>BigInt(read.tick))return false;
  const n=t.cars.length;let formation:string[];
  if(stock.body){formation=Array(n).fill(stock.body);if(stock.head)formation[0]=stock.head;if(stock.tail)formation[n-1]=stock.tail;}
  else {const pattern=(stock.patterns as string[][]).find(p=>p.length===n);if(!pattern)return false;formation=pattern;}
  const definitions=formation.map(id=>carTypes.get(id)!);
  const normal=definitions.reduce((n,c)=>n+c.normal,0),seated=definitions.reduce((n,c)=>n+(c.seated>=0&&c.seated<=c.normal?c.seated:c.normal),0),packed=seated+(normal-seated)*2;
  if(stock.pricePerCar*n>2147483647||normal>2147483647||packed>2147483647||t.passengers>packed||
   t.boardingOrigin!==null&&(!pose(t.boardingOrigin)||t.boardingOrigin.kind==='unplaced'))return false;
  for(const [i,c] of t.cars.entries()){
   const original=t.isReversed?n-i-1:i;
   if(c.originalIndex!==original||!equal(c.definition,definitions[original].reference)||!pose(c.state)||(t.state==='unplaced')!==(c.state.kind==='unplaced'))return false;
   const s=c.state;
   if(s.kind==='inside'){
    const v=occupied.get(c.id),r=v?.traffic?.rail,car=v?.traffic?.car;
    if(!v||!r||!car||!samePosition(v.position,s.location!)||car.trainId!==t.id||!equal(car.definition,c.definition))return false;
    // Source placement starts at rr.dir1, even on a curve with no opposite port.
    // Normal/junction guides can turn one eighth; special-purpose/slope guides keep heading.
    const edges=fleetRailPorts(r.pattern),handler=railwayBinding(r.definition)?.handler;
    if(!edges.includes(s.heading!)&&!((handler==='normal'||handler==='junction')&&
      [((s.heading!+7)%8),((s.heading!+1)%8)].some(d=>edges.includes(d))))return false;
    occupied.delete(c.id);
   }else if(s.kind==='outside'){
    const p=s.location!,storage=space.storage(p);
    if(!(storage.h<0||storage.h>=read.map.width||storage.v<int32(2*p.z)||int32(read.map.height-int32(2*int32(read.map.levels-p.z)))<=storage.v))return false;
   }
  }
 }
 if(occupied.size)return false;
 return true;
}

// A complete fleet replacement in a mixed delta carries deletions atomically.
// Preserve fixed car ownership, built-ins/groups, allocator high-water and revisions.
export function validFleetSuccessor(before:ReadFleet|undefined,after:Fleet|undefined,firstNewId:string):boolean {
 if(!before)return !after||[...after.trains,...after.trains.flatMap(t=>t.cars),...after.groups,...after.controllers].every(r=>BigInt(r.id)>=BigInt(firstNewId)&&r.revision==='0');
 if(!after||before.rootGroupId!==after.rootGroupId)return false;
 if(before.colorTest && (!after.colorTest || BigInt(after.colorTest.revision)<BigInt(before.colorTest.revision) || after.colorTest.revision===before.colorTest.revision&&!equal(after.colorTest,before.colorTest)))return false;
 if(before===after)return true;
 // A row that is the predecessor's own object has nothing to compare, nor have its cars.
 const kept=(a:readonly object[],b:readonly object[])=>{const rows=new Set(a);return new Set(b.filter(row=>rows.has(row)));};
 const same=new Set([...kept(before.trains,after.trains),...kept(before.groups,after.groups),...kept(before.controllers,after.controllers)]);
 const members=(f:ReadFleet)=>[...f.trains.filter(t=>!same.has(t)).flatMap(t=>[{...t,memberType:'train'},...t.cars.map(c=>({...c,owner:t.id,memberType:'car'}))]),
  ...f.groups.filter(g=>!same.has(g)).map(g=>({...g,memberType:'group'})),...f.controllers.filter(c=>!same.has(c)).map(c=>({...c,memberType:'controller'}))];
 const old=new Map(members(before).map(r=>[r.id,r])),now=new Map(members(after).map(r=>[r.id,r]));
 for(const g of before.groups)if(!same.has(g)&&!now.has(g.id))return false;
 for(const c of before.controllers)if(!same.has(c)&&['simple','delegation'].includes(c.kind)&&!now.has(c.id))return false;
 for(const row of now.values()){
  const b=old.get(row.id);
  if(!b){if(BigInt(row.id)<BigInt(firstNewId)||row.revision!=='0')return false;continue;}
  // A publication may coalesce several committed movements or commands.
  // Revisions must advance for changed records, but need not advance by one.
  if(row.memberType!==b.memberType||row.revision===b.revision&&!equal(row,b)||BigInt(row.revision)<BigInt(b.revision))return false;
  if('cars' in row&&'cars' in b&&(!equal(row.definition,b.definition)||!equal(row.cars.map(c=>c.id).sort(),b.cars.map(c=>c.id).sort())))return false;
  if('owner' in row&&'owner' in b&&(row.owner!==b.owner||row.originalIndex!==b.originalIndex||!equal(row.definition,b.definition)))return false;
  if('provider' in row&&'provider' in b&&(row.kind!==b.kind||!equal(row.provider,b.provider)))return false;
 }
 return true;
}

// Source Train.getController: only explicit delegation walks parent groups;
// a null assignment and an exhausted delegation chain fall back to Simple.
export function effectiveFleetController(fleet:ReadFleet,trainId:string) {
 const train=fleet.trains.find(t=>t.id===trainId);if(!train)return undefined;
 let id=train.controllerId,group=fleet.groups.find(g=>g.id===train.groupId);
 const seen=new Set<string>();
 while(id!==null&&fleet.controllers.find(c=>c.id===id)?.kind==='delegation'&&group){
  if(seen.has(group.id))return undefined;seen.add(group.id);
  id=group.controllerId;group=fleet.groups.find(g=>g.id===group!.parentId);
 }
 const controller=fleet.controllers.find(c=>c.id===id);
 return !controller||controller.kind==='delegation'?fleet.controllers.find(c=>c.kind==='simple'):controller;
}

export function effectiveFleetGroupController(fleet:ReadFleet,groupId:string) {
 const groups=new Map(fleet.groups.map(g=>[g.id,g])),controllers=new Map(fleet.controllers.map(c=>[c.id,c]));
 const seen=new Set<string>();let group=groups.get(groupId);
 while(group){
  if(seen.has(group.id))return undefined;seen.add(group.id);
  if(group.controllerId===null)return fleet.controllers.find(c=>c.kind==='simple');
  const controller=controllers.get(group.controllerId);if(!controller)return undefined;
  if(controller.kind!=='delegation')return controller;
  if(group.parentId===null)return fleet.controllers.find(c=>c.kind==='simple');
  group=groups.get(group.parentId);
 }
 return undefined;
}
import {entitiesById} from './entity-index.ts';
