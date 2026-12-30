import { maximumWorldObjects } from './world-limits.ts';
import { actionOrder, type SnapshotRead as Snapshot } from './live-mixed-state.ts';
import {rowChanges,sameExcept} from './immutable-sharing.ts';
import type {EntityChanges} from './mixed-state.ts';
import {cityTimers,structureTimers} from './city-state.ts';
import {economyTimers} from './economy-state.ts';
import {entitiesById} from './entity-index.ts';
import type {StationGraph,MixedAction,StationPlatform,Population,RailwayVoxel} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.stationProfile;
const rail = bundledProfiles.railwayProfile;
const systemPackId = bundledProfiles.railwayProfile.trafficOwner.packId;
import {fleetRailPorts} from './fleet-state.ts';
import {move,WorldSpace} from './map-geometry.ts';
import {maximumGameMinute} from './game-time.ts';
import {standardBellId} from './default-bell.ts';
const equal=(a:unknown,b:unknown)=>a===b||JSON.stringify(a)===JSON.stringify(b);
const key=(p:{x:number;y:number;z:number})=>`${p.x},${p.y},${p.z}`;
const validName=(s:string)=>s.trim().length>0&&!/[\u0000-\u001f\u007f-\u009f]/u.test(s);
const unique=(ids:string[])=>new Set(ids).size===ids.length;
export function validPopulation(root:Population):boolean {
 let count=0;
 const visit=(p:Population,depth:number):boolean=>{
  if(depth>16||++count>256)return false;
  const n=p.children.length,t=p.tables.length;
  const valid=p.kind==='CombinationPopulation'?t===0:
   p.kind==='MultiplierPopulation'||p.kind==='PersistentPopulation'?n===1&&t===0:
   p.kind==='HourlyPopulation'?n===0&&t===4:p.kind==='HourlyWeeklyPopulation'?n===0&&t===14:n===0&&t===0;
  return valid&&p.children.every(c=>visit(c,depth+1));
 };return visit(root,0);
}
export function stationTimers(g:StationGraph|undefined):MixedAction[]{return [...(g?.buildings??[]).flatMap(b=>[b.hourTimer,b.dayTimer]),...(g?.platforms??[]).map(p=>p.dayTimer)].filter((t):t is MixedAction=>t!==null);}
/** The queue's actions of unfinished railway construction. They have no timer of their own. */
const constructionActions=(voxels:readonly RailwayVoxel[])=>voxels.filter(v=>v.construction&&v.construction.state<4)
 .map(v=>`construction/${v.ownerId}/${v.position.x}/${v.position.y}/${v.position.z}`);
export function validMixedQueue(read:Snapshot):boolean {
 const m=read.mixed!,q=m.queue;
 if(!m.fleet&&!m.stationGraph&&!m.city&&!m.economy)return q===undefined;
 if(!q)return false;
 const timers=new Map([...stationTimers(m.stationGraph),...cityTimers(m.city),...economyTimers(m.economy)].map(t=>[t.handlerId,t]));
 const expected=new Map(constructionActions(m.voxels).map(id=>[id,true]));
 for(const t of m.fleet?.trains??[])if(t.state!=='unplaced')expected.set(`train/${t.id}`,false);
 for(const id of timers.keys())expected.set(id,false);
 const orders=new Set<string>(),registrations=new Set<string>();let priorMinute=-1n,priorOrder=-1n;
 for(const a of q.pending){const due=BigInt(a.dueMinute),order=BigInt(a.order),timer=timers.get(a.handlerId);
  if(!expected.has(a.handlerId)||orders.has(a.order)||registrations.has(a.registration)||order>=BigInt(q.nextOrder)||
   BigInt(a.registration)>order||BigInt(a.interval)>maximumGameMinute||due<=BigInt(read.tick)||due>maximumGameMinute||due<priorMinute||due===priorMinute&&order<=priorOrder||
   (timer?!equal(timer,a):a.interval!=='0'||a.registration!==a.order)||expected.get(a.handlerId)&&due-BigInt(read.tick)>119n)return false;
  expected.delete(a.handlerId);orders.add(a.order);registrations.add(a.registration);priorMinute=due;priorOrder=order;
 }
 return expected.size===0;
}
/** The queued actions of rows that differ between two reads, by handler: the owner's
 * timer, or null for construction, which has none. */
function changedActions(previous:Snapshot,read:Snapshot) {
 const gone=new Map<string,MixedAction|null>(),fresh=new Map<string,MixedAction|null>(),a=previous.mixed!,b=read.mixed!;
 type Timers=readonly (MixedAction|null|undefined)[];
 const put=(index:typeof gone,timers:Timers)=>{for(const t of timers)if(t)index.set(t.handlerId,t);};
 const compare=<T extends object>(old:readonly T[]|undefined,now:readonly T[]|undefined,timers:(row:T)=>Timers)=>{
  const rows=rowChanges(old,now);
  for(const row of rows.gone)put(gone,timers(row));
  for(const row of rows.fresh)put(fresh,timers(row));
 };
 compare(a.stationGraph?.buildings,b.stationGraph?.buildings,s=>[s.hourTimer,s.dayTimer]);
 compare(a.stationGraph?.platforms,b.stationGraph?.platforms,p=>[p.dayTimer]);
 compare(a.city?.structures,b.city?.structures,structureTimers);
 put(gone,[a.city?.heatCallback,a.city?.developmentCallback]);put(fresh,[b.city?.heatCallback,b.city?.developmentCallback]);
 if(a.economy!==b.economy){put(gone,economyTimers(a.economy));put(fresh,economyTimers(b.economy));}
 const sites=rowChanges(a.voxels,b.voxels);
 for(const id of constructionActions(sites.gone))gone.set(id,null);
 for(const id of constructionActions(sites.fresh))fresh.set(id,null);
 // An action of a row that changed otherwise is retained: only its deadline can move.
 for(const [id,t] of fresh)if(gone.has(id)&&equal(gone.get(id),t)){gone.delete(id);fresh.delete(id);}
 return {gone,fresh};
}
/** Proves the queue valid from its validated predecessor by checking the changed
 * actions against the changed rows that expect them. The caller has established that
 * placed trains are unchanged and that the owners' own timers are valid.
 * False means unproven: validMixedQueue decides. */
export function certifyMixedQueue(previous:Snapshot,read:Snapshot):boolean {
 const p=previous.mixed!.queue,q=read.mixed!.queue,tick=BigInt(read.tick);
 if(!p||!q||BigInt(q.nextOrder)<BigInt(p.nextOrder))return false;
 const {gone,fresh}=changedActions(previous,read),removed=new Map<string,MixedAction>(),added:MixedAction[]=[],a=p.pending,b=q.pending;
 // Both queues are sorted, so walking them together finds the differing actions.
 // Retained actions keep the predecessor's order; only additions can break it.
 for(let i=0,j=0,addition=false;i<a.length||j<b.length;){
  const same=i<a.length&&j<b.length&&a[i]===b[j];
  if(!same&&(j===b.length||i<a.length&&actionOrder(a[i],b[j])<=0)){removed.set(a[i].handlerId,a[i]);i++;continue;}
  if(j&&(addition||!same)&&actionOrder(b[j-1],b[j])>=0)return false;
  if(same)i++;else added.push(b[j]);
  addition=!same;j++;
 }
 // An order or registration allocated since the predecessor cannot repeat a retained one.
 const allocated=BigInt(p.nextOrder),orders=new Set<string>(),registrations=new Set<string>();
 for(const x of added){
  const id=x.handlerId,due=BigInt(x.dueMinute),order=BigInt(x.order),registration=BigInt(x.registration),old=removed.get(id),timer=fresh.get(id);
  if(order<allocated||order>=BigInt(q.nextOrder)||registration>order||registration<allocated&&x.registration!==old?.registration||
   orders.has(x.order)||registrations.has(x.registration)||BigInt(x.interval)>maximumGameMinute||due<=tick||due>maximumGameMinute)return false;
  orders.add(x.order);registrations.add(x.registration);removed.delete(id);
  if(fresh.has(id)){
   if(!!old!==gone.has(id)||timer&&!equal(timer,x))return false;
   fresh.delete(id);gone.delete(id);
  }else if(!old||gone.has(id)||!/^(train|construction)\//.test(id))return false;
  if(!timer&&(x.interval!=='0'||x.registration!==x.order||id.startsWith('construction/')&&due-tick>119n))return false;
 }
 return !fresh.size&&removed.size===gone.size&&[...gone.keys()].every(id=>removed.has(id))&&(!b.length||BigInt(b[0].dueMinute)>tick);
}
const validTimer=(read:Snapshot,t:MixedAction|null,id:string,interval:string)=>!t||t.handlerId===id&&t.interval===interval&&BigInt(t.registration)<=BigInt(t.order)&&
 BigInt(t.dueMinute)>BigInt(read.tick)&&BigInt(t.dueMinute)<=maximumGameMinute&&BigInt(t.dueMinute)-BigInt(read.tick)<=BigInt(interval)&&
 (!id.startsWith('station/')||BigInt(t.dueMinute)%BigInt(interval)===0n);
const validBuildingTimers=(read:Snapshot,b:StationGraph['buildings'][number])=>(b.hourTimer===null)===(b.dayTimer===null)&&
 validTimer(read,b.hourTimer,`station/${b.id}/hour`,'60')&&validTimer(read,b.dayTimer,`station/${b.id}/day`,'1440');
const validLogs=(b:StationGraph['buildings'][number])=>[b.imports,b.exports,b.trains].every(l=>Number.isFinite(l.thisWeek)&&Number.isFinite(l.lastWeekPerDay));
type Listener=StationGraph['listeners'][number];
type Membership=StationGraph['listenerMemberships'][number];
/** A membership names listeners that include its station, unless they are not provided yet. */
const member=(l:Membership,id:string,p:Listener|undefined)=>!!p&&(!p.provider||p.stations.some(s=>s===l.stationId));
/** Proves the stations valid from their validated predecessor when their buildings,
 * platforms and passages are the same. Counters, statistics and timers can change, and
 * listeners can come and go. The caller has established which entities changed, and
 * validates the queue, which holds every retained timer to its deadline and all timers
 * to distinct orders. False means unproven: validStations decides. */
export function certifyStations(previous:Snapshot,read:Snapshot,{moved,rebuilt,stationTracks}:EntityChanges):boolean {
 const p=previous.mixed!.stationGraph,g=read.mixed!.stationGraph,entities=entitiesById(read.entities!);
 if(!p||!g||stationTracks||g.passages!==p.passages||g.buildings.length!==p.buildings.length||g.platforms.length!==p.platforms.length)return false;
 const revised=(o:{id:string;revision:string})=>entities.get(o.id)?.revision===o.revision;
 if(!g.buildings.every((b,i)=>{const old=p.buildings[i];
  return !rebuilt.has(b.id)&&(b===old?!moved.has(b.id):sameExcept(b,old,'revision','passengers','imports','exports','trains','hourTimer','dayTimer')&&
   revised(b)&&validBuildingTimers(read,b)&&validLogs(b));
 })||!g.platforms.every((b,i)=>{const old=p.platforms[i];
  return !rebuilt.has(b.id)&&(b===old?b.kind!=='wide'||!moved.has(b.id):sameExcept(b,old,'revision','dayTimer')&&
   (b.kind!=='wide'||revised(b))&&validTimer(read,b.dayTimer,`platform/${b.id}/day`,'1440'));
 }))return false;
 const listeners=rowChanges(p.listeners,g.listeners),memberships=rowChanges(p.listenerMemberships,g.listenerMemberships);
 // Only an entity that went away can leave a retained listener behind.
 const lost=new Set([...rebuilt].filter(id=>!entities.has(id)));
 if(!listeners.gone.length&&!listeners.fresh.length&&!memberships.gone.length&&!memberships.fresh.length&&!lost.size)return true;
 const providers=new Map(g.listeners.map(l=>[l.providerId,l])),buildings=new Set(g.buildings.map(b=>b.id)),platforms=new Set(g.platforms.map(b=>b.id));
 if(providers.size!==g.listeners.length||[...lost].some(id=>providers.has(id))||listeners.fresh.some(l=>
   !entities.has(l.providerId)||buildings.has(l.providerId)||platforms.has(l.providerId)||!unique(l.stations)||l.stations.some(id=>!buildings.has(id))||
   l.provider&&!validPopulation(l.provider.population)))return false;
 if(!unique(g.listenerMemberships.map(l=>l.stationId))||g.listenerMemberships.reduce((n,l)=>n+l.providers.length,0)>32768||
  memberships.fresh.some(l=>!buildings.has(l.stationId)||!unique(l.providers)))return false;
 const changed=new Set([...listeners.gone,...listeners.fresh].map(l=>l.providerId)),own=new Set(memberships.fresh);
 return g.listenerMemberships.every(l=>l.providers.every(id=>!own.has(l)&&!changed.has(id)||member(l,id,providers.get(id))));
}
/** The world's default bell is an installed one, and absent when it is the standard bell. */
export const validDefaultBell=(read:Snapshot)=>{const b=read.mixed!.defaultBell;
 return !b||b.contributionId!==standardBellId&&profile.bells.some(x=>equal(x,b));};
export function validStations(read:Snapshot):boolean {
 const m=read.mixed!,g=m.stationGraph;
 if(!g)return !m.voxels.some(v=>v.traffic?.platform);
 if(g.buildings.length+g.platforms.length+g.passages.length>maximumWorldObjects||g.platforms.reduce((n,p)=>n+p.yards.length,0)>maximumWorldObjects||
  g.buildings.reduce((n,b)=>n+b.children.length,0)+g.platforms.reduce((n,p)=>n+p.children.length,0)>maximumWorldObjects||
  g.listenerMemberships.reduce((n,l)=>n+l.providers.length,0)>32768)return false;
 const members=[...g.buildings,...g.platforms],ids=new Set(members.map(b=>b.id));
 const fleetIds=new Set([...(m.fleet?.trains??[]),...(m.fleet?.trains??[]).flatMap(t=>t.cars),...(m.fleet?.groups??[]),...(m.fleet?.controllers??[])].map(x=>x.id));
 if(ids.size!==members.length||members.some(b=>fleetIds.has(b.id)||BigInt(b.id)>=BigInt(m.nextEntityId)||!validName(b.name)||!unique(b.children)))return false;
 const buildings=new Map(g.buildings.map(b=>[b.id,b])),platforms=new Map(g.platforms.map(p=>[p.id,p]));
 const entities=entitiesById(read.entities!),voxels=new Map(m.voxels.map(v=>[key(v.position),v]));
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 const owner=(id:string,revision:string,location:{x:number;y:number;z:number},definition:unknown,offsets:{x:number;y:number;z:number}[])=>{
  const e=entities.get(id);return !!e&&e.revision===revision&&equal(e.anchor,location)&&equal(e.definition,definition)&&e.owned&&!e.silentlyReclaimable&&e.value==='0'&&
   e.footprint.length===offsets.length&&e.footprint.every(f=>!f.transparent&&offsets.some(p=>key(p)===key(f.offset)))&&
   offsets.every(o=>{const p={x:location.x+o.x,y:location.y+o.y,z:location.z+o.z};return space.contains(p)&&!voxels.has(key(p));});
 };
 for(const b of g.buildings){
  const d=profile.definitions.find(d=>equal(d.reference,b.definition));if(!d)return false;
  const offsets=[];for(let x=0;x<d.sizeX;x++)for(let y=0;y<d.sizeY;y++)for(let z=0;z<d.height;z++)offsets.push({x,y,z});
  if(!owner(b.id,b.revision,b.location,b.definition,offsets)||!validBuildingTimers(read,b)||!validLogs(b))return false;
 }
 const yards=new Set<string>(),yardOwners=new Set<string>();
 // Port-defined station art belongs to the system pack, not necessarily the first required pack.
 const definition=(id:string)=>({packId:systemPackId,contributionId:id,recipeId:id});
 const center=(p:StationPlatform,i:number)=>{let q=p.location;for(let j=0;j<i;j++)q=move(q,p.direction);return q;};
 const traffic=(id:string,location:{x:number;y:number;z:number},direction:number)=>{
  const v=voxels.get(key(location)),r=v?.traffic?.rail,ports=r&&fleetRailPorts(r.pattern);
  return v?.kind==='traffic'&&v.ownerId===id&&r&&rail.bindings.some(b=>b.handler==='normal'&&equal(b.reference,r.definition))&&
   ports?.includes(direction)&&(ports[0]+4)%8===ports[1]?v:undefined;
 };
 for(const p of g.platforms){
  if(!profile.bells.some(b=>equal(b,p.bell))||p.ownBell!==undefined&&(!p.ownBell||p.bell.contributionId!==standardBellId)||!validTimer(read,p.dayTimer,`platform/${p.id}/day`,'1440')||
   p.kind==='thin'&&(!p.lane0||p.lane1||entities.has(p.id))||p.kind==='wide'&&p.roof||
   p.yards.length!==p.length*(Number(p.lane0)+Number(p.lane1)))return false;
  if(p.kind==='wide'){
   const offsets=Array.from({length:p.length},(_,i)=>{const q=center(p,i);return {x:q.x-p.location.x,y:q.y-p.location.y,z:0};});
   if(!owner(p.id,p.revision,p.location,definition(`system:fat-${p.direction/2%2}`),offsets))return false;
  }
  const seen=new Set<string>();
  for(const y of p.yards){const k=`${y.lane}/${y.index}`,o=y.outlook;
   const pos=p.kind==='thin'?center(p,y.index):move(center(p,y.index),(p.direction+(y.lane===0?2:6))%8);
   const roof=p.kind==='thin'&&p.roof&&y.index>=Math.trunc(p.length/4)&&y.index<p.length-Math.trunc(p.length/4);
   const v=traffic(y.trafficOwnerId,y.location,p.direction);
   if(seen.has(k)||yards.has(key(y.location))||yardOwners.has(y.trafficOwnerId)||y.index>=p.length||!(y.lane===0?p.lane0:p.lane1)||
    !equal(pos,y.location)||y.roof!==roof||!v||!equal(v.traffic!.platform,definition(p.kind==='thin'?`system:thin-${p.direction+(roof?1:0)}`:'system:yard'))||
    (p.kind==='wide'||o.kind==='plain')&&(o.kind!=='plain'||o.material!=='concrete'||o.bridge||o.upward)||o.kind==='passage'&&o.upward||o.kind==='stair'&&o.bridge)return false;
   seen.add(k);yards.add(key(y.location));yardOwners.add(y.trafficOwnerId);
  }
  const path=new Set<string>();let current:StationPlatform|undefined=p;
  while(current){if(path.has(current.id))return false;path.add(current.id);
   const host=current.hostId;if(host===null){if(p.hostId!==null)return false;break;}
   const parent=buildings.get(host)??platforms.get(host);if(!parent||!parent.children.includes(current.id))return false;
   current=platforms.get(host);
  }
 }
 for(const b of members)for(const id of b.children)if(platforms.get(id)?.hostId!==b.id)return false;
 for(const v of m.voxels)if(v.traffic?.platform&&!yards.has(key(v.position)))return false;
 for(const p of g.passages){const v=traffic(p.trafficOwnerId,p.location,p.direction);
  if(!v||v.traffic!.platform||yards.has(key(p.location))||yardOwners.has(p.trafficOwnerId))return false;
  yards.add(key(p.location));yardOwners.add(p.trafficOwnerId);
 }
 const providers=new Map(g.listeners.map(l=>[l.providerId,l]));
 if(providers.size!==g.listeners.length||!unique(g.listenerMemberships.map(l=>l.stationId))||g.listeners.some(l=>
   !entities.has(l.providerId)||ids.has(l.providerId)||!unique(l.stations)||l.stations.some(id=>!buildings.has(id))||l.provider&&!validPopulation(l.provider.population))||
  g.listenerMemberships.some(l=>!buildings.has(l.stationId)||!unique(l.providers)||!l.providers.every(id=>member(l,id,providers.get(id)))))return false;
 const timers=stationTimers(g);return unique(timers.map(t=>t.registration))&&unique(timers.map(t=>t.order));
}
export function validStationSuccessor(before:NonNullable<ReadState['mixed']>['stationGraph'],after:StationGraph|undefined,firstId:string,previous:Snapshot,next:Snapshot):boolean {
 if(before===after)return true;
 if(!after)return !before;
 if(before&&(after.nextStationName<before.nextStationName||after.nextPlatformName<before.nextPlatformName))return false;
 // A row that is the predecessor's own object has nothing to compare.
 const own=new Set<object>([...before?.buildings??[],...before?.platforms??[]]),same=new Set<object>([...after.buildings,...after.platforms].filter(b=>own.has(b)));
 const rows=(g:NonNullable<ReadState['mixed']>['stationGraph'])=>[...(g?.buildings??[]).filter(b=>!same.has(b)).map(b=>({...b,type:'building'})),...(g?.platforms??[]).filter(p=>!same.has(p)).map(p=>({...p,type:'platform'}))];
 const old=new Map(rows(before).map(b=>[b.id,b]));
 for(const b of rows(after)){const a=old.get(b.id);
  if(!a){if(BigInt(b.id)<BigInt(firstId)||b.revision!=='0')return false;continue;}
  if(b.type!==a.type||BigInt(b.revision)<BigInt(a.revision)||b.revision===a.revision&&!equal(b,a)||!equal(b.location,a.location))return false;
  if('definition'in b&&'definition'in a&&!equal(b.definition,a.definition))return false;
  if('kind'in b&&'kind'in a&&['kind','direction','length','roof'].some(k=>!equal(b[k as keyof typeof b],a[k as keyof typeof a])))return false;
 }
 if(before?.listenerMemberships!==after.listenerMemberships)for(const b of after.buildings)if(before?.buildings.some(a=>a.id===b.id&&a.revision===b.revision)&&
  !equal(before.listenerMemberships.find(l=>l.stationId===b.id)?.providers??[],after.listenerMemberships.find(l=>l.stationId===b.id)?.providers??[]))return false;
 // Only changed listener or passage payloads require a revised spatial owner.
 if(before?.listeners===after.listeners&&before.passages===after.passages)return true;
 const prior=entitiesById(previous.entities!),current=entitiesById(next.entities!);
 const unchanged=(id:string)=>current.has(id)&&current.get(id)!.revision===prior.get(id)?.revision;
 if(before?.listeners!==after.listeners){
  const a=new Map(before?.listeners.map(l=>[l.providerId,l])),b=new Map(after.listeners.map(l=>[l.providerId,l]));
  for(const id of new Set([...a.keys(),...b.keys()])){
   const x=a.get(id),y=b.get(id);
   if(x!==y&&(!equal(x?.stations??[],y?.stations??[])||!equal(x?.provider,y?.provider))&&unchanged(id))return false;
  }
 }
 if(before?.passages!==after.passages){
  const a=new Map(before?.passages.map(p=>[p.trafficOwnerId,p])),b=new Map(after.passages.map(p=>[p.trafficOwnerId,p]));
  for(const id of new Set([...a.keys(),...b.keys()]))if(!equal(a.get(id),b.get(id))&&unchanged(id))return false;
 }
 return true;
}
