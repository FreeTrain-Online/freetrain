import { actionOrder, type SnapshotRead as Snapshot } from './live-mixed-state.ts';
import {sameExcept} from './immutable-sharing.ts';
import {cityTimers,structureTimers} from './city-state.ts';
import {economyTimers} from './economy-state.ts';
import {entitiesById} from './entity-index.ts';
import type {StationGraph,MixedAction,StationPlatform,Population} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.stationProfile;
const rail = bundledProfiles.railwayProfile;
const systemPackId = bundledProfiles.railwayProfile.trafficOwner.packId;
import {fleetRailPorts} from './fleet-state.ts';
import {move,WorldSpace} from './map-geometry.ts';
import {maximumGameMinute} from './game-time.ts';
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
export function validMixedQueue(read:Snapshot):boolean {
 const m=read.mixed!,q=m.queue;
 if(!m.fleet&&!m.stationGraph&&!m.city&&!m.economy)return q===undefined;
 if(!q)return false;
 const timers=new Map([...stationTimers(m.stationGraph),...cityTimers(m.city),...economyTimers(m.economy)].map(t=>[t.handlerId,t]));
 const expected=new Map(m.voxels.filter(v=>v.construction&&v.construction.state<4).map(v=>[`construction/${v.ownerId}/${v.position.x}/${v.position.y}/${v.position.z}`,true]));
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
/** The timers of owner rows that differ between two reads, by handler. */
function changedTimers(previous:Snapshot,read:Snapshot) {
 const gone=new Map<string,MixedAction>(),fresh=new Map<string,MixedAction>(),a=previous.mixed!,b=read.mixed!;
 type Timers=(MixedAction|null|undefined)[];
 const put=(index:Map<string,MixedAction>,timers:Timers)=>{for(const t of timers)if(t)index.set(t.handlerId,t);};
 const pair=<T>(old:readonly T[]|undefined,now:readonly T[]|undefined,timers:(row:T)=>Timers)=>{
  if(old===now)return true;
  if(old?.length!==now?.length)return false;
  now!.forEach((row,i)=>{if(row!==old![i]){put(gone,timers(old![i]));put(fresh,timers(row));}});
  return true;
 };
 if(!pair(a.stationGraph?.buildings,b.stationGraph?.buildings,s=>[s.hourTimer,s.dayTimer])||
  !pair(a.stationGraph?.platforms,b.stationGraph?.platforms,p=>[p.dayTimer])||
  !pair(a.city?.structures,b.city?.structures,structureTimers))return;
 put(gone,[a.city?.heatCallback,a.city?.developmentCallback]);put(fresh,[b.city?.heatCallback,b.city?.developmentCallback]);
 if(a.economy!==b.economy){put(gone,economyTimers(a.economy));put(fresh,economyTimers(b.economy));}
 for(const [id,t] of fresh)if(gone.has(id)&&equal(gone.get(id),t)){gone.delete(id);fresh.delete(id);}
 return {gone,fresh};
}
/** Proves the queue valid from its validated predecessor by checking the changed
 * actions against the changed timers. The caller has established that placed trains
 * and construction sites are unchanged and that the owners' own timers are valid.
 * False means unproven: validMixedQueue decides. */
export function certifyMixedQueue(previous:Snapshot,read:Snapshot):boolean {
 const p=previous.mixed!.queue,q=read.mixed!.queue,tick=BigInt(read.tick);
 if(!p||!q||BigInt(q.nextOrder)<BigInt(p.nextOrder))return false;
 const changes=changedTimers(previous,read);if(!changes)return false;
 const {gone,fresh}=changes,removed=new Map<string,MixedAction>(),added:MixedAction[]=[],a=p.pending,b=q.pending;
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
  if(timer){
   if(!!old!==gone.has(id)||!equal(timer,x))return false;
   fresh.delete(id);gone.delete(id);
  }else if(!old||!/^(train|construction)\//.test(id)||x.interval!=='0'||x.registration!==x.order||id.startsWith('construction/')&&due-tick>119n)return false;
 }
 return !fresh.size&&removed.size===gone.size&&[...gone.keys()].every(id=>removed.has(id))&&(!b.length||BigInt(b[0].dueMinute)>tick);
}
const validTimer=(read:Snapshot,t:MixedAction|null,id:string,interval:string)=>!t||t.handlerId===id&&t.interval===interval&&BigInt(t.registration)<=BigInt(t.order)&&
 BigInt(t.dueMinute)>BigInt(read.tick)&&BigInt(t.dueMinute)<=maximumGameMinute&&BigInt(t.dueMinute)-BigInt(read.tick)<=BigInt(interval)&&
 (!id.startsWith('station/')||BigInt(t.dueMinute)%BigInt(interval)===0n);
const validBuildingTimers=(read:Snapshot,b:StationGraph['buildings'][number])=>(b.hourTimer===null)===(b.dayTimer===null)&&
 validTimer(read,b.hourTimer,`station/${b.id}/hour`,'60')&&validTimer(read,b.dayTimer,`station/${b.id}/day`,'1440');
const validLogs=(b:StationGraph['buildings'][number])=>[b.imports,b.exports,b.trains].every(l=>Number.isFinite(l.thisWeek)&&Number.isFinite(l.lastWeekPerDay));
/** Proves the stations valid from their validated predecessor when only counters,
 * statistics, timers and listener inputs changed. The caller has established that
 * spatial data and all owner IDs are unchanged, passes the owners whose spatial
 * revision moved, and validates the queue, which holds every retained timer to its
 * deadline and all timers to distinct orders. False means unproven: validStations decides. */
export function certifyStations(previous:Snapshot,read:Snapshot,moved:ReadonlySet<string>):boolean {
 const p=previous.mixed!.stationGraph,g=read.mixed!.stationGraph,entities=entitiesById(read.entities!);
 if(!p||!g||g.passages!==p.passages||g.listenerMemberships!==p.listenerMemberships||
  g.buildings.length!==p.buildings.length||g.platforms.length!==p.platforms.length||g.listeners.length!==p.listeners.length)return false;
 const revised=(o:{id:string;revision:string})=>entities.get(o.id)?.revision===o.revision;
 return g.buildings.every((b,i)=>{const old=p.buildings[i];
  return b===old?!moved.has(b.id):sameExcept(b,old,'revision','passengers','imports','exports','trains','hourTimer','dayTimer')&&
   revised(b)&&validBuildingTimers(read,b)&&validLogs(b);
 })&&g.platforms.every((b,i)=>{const old=p.platforms[i];
  return b===old?b.kind!=='wide'||!moved.has(b.id):sameExcept(b,old,'revision','dayTimer')&&
   (b.kind!=='wide'||revised(b))&&validTimer(read,b.dayTimer,`platform/${b.id}/day`,'1440');
 })&&(g.listeners===p.listeners||g.listeners.every((l,i)=>{const old=p.listeners[i];
  return l===old||sameExcept(l,old,'provider')&&!l.provider===!old.provider&&(!l.provider||validPopulation(l.provider.population));}));
}
export function validStations(read:Snapshot):boolean {
 const m=read.mixed!,g=m.stationGraph;
 if(!g)return !m.voxels.some(v=>v.traffic?.platform);
 if(g.buildings.length+g.platforms.length+g.passages.length>8192||g.platforms.reduce((n,p)=>n+p.yards.length,0)>8192||
  g.buildings.reduce((n,b)=>n+b.children.length,0)+g.platforms.reduce((n,p)=>n+p.children.length,0)>8192||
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
  if(!profile.bells.some(b=>equal(b,p.bell))||!validTimer(read,p.dayTimer,`platform/${p.id}/day`,'1440')||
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
  g.listenerMemberships.some(l=>!buildings.has(l.stationId)||!unique(l.providers)||l.providers.some(id=>{
   const p=providers.get(id);return !p||p.provider&&!p.stations.some(s=>s===l.stationId);
  })))return false;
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
