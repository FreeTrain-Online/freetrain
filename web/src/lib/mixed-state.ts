import { maximumWorldObjects } from './world-limits.ts';
import type { MixedRead, SnapshotRead as Snapshot } from './live-mixed-state.ts';
import {certifyCity,cityProfile,validCity} from './city-state.ts';
import {certifyEconomy,validEconomy} from './economy-state.ts';
import {entitiesById,entityPositions,footprintCells,keepOccupancy,shareOccupancy,takeOccupancy,type Entity,type EntityIndex} from './entity-index.ts';
import {isImmutable,rowChanges,sameExcept} from './immutable-sharing.ts';
import {certifyMixedQueue,certifyStations,validDefaultBell,validStations,validMixedQueue} from './station-state.ts';
import {fleetRailPorts,railwayBinding,sameFleetGraph,validFleet,validTrains} from './fleet-state.ts';
import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.railwayProfile;
import ports from '../../../src/FreeTrain.Online.Content/reference-spatial.json' with {type:'json'};
import type {Definition,Position,RailwayVoxel,SpatialEntity} from '../generated/contracts.ts';
import {validTerrain,certifyMixedTerrain,shareTerrainValidation,terrainById} from './terrain-state.ts';
import {WorldSpace,cellKey,move} from './map-geometry.ts';
import {maximumGameMinute} from './game-time.ts';
import {isSignalRule,signalRules} from './train-signals.ts';
export const railwayProfile=profile;
const same=(a:Definition|null,b:Definition|null)=>a===b||!!a&&!!b&&a.packId===b.packId&&a.contributionId===b.contributionId&&a.recipeId===b.recipeId;
const samePosition=(a:Position,b:Position)=>a.x===b.x&&a.y===b.y&&a.z===b.z;
const maximum=9223372036854775807n,minimum=-9223372036854775808n;
const validatedMixed=new WeakSet<object>();
function sameTerrainData(before:Snapshot,after:Snapshot):boolean {
 const a=before.terrain!,b=after.terrain!;
 return before.worldEpoch===after.worldEpoch&&before.map===after.map&&a.cells===b.cells&&a.occupants===b.occupants&&
  sameExcept(a,b,'cells','occupants');
}
/** Whether two voxels of one cell differ in their car at most. */
const sameTrack=(v:RailwayVoxel,o:RailwayVoxel)=>v===o||sameExcept(v,o,'traffic')&&(v.traffic&&o.traffic?sameExcept(v.traffic,o.traffic,'car'):v.traffic===o.traffic);
// Only reuse a certificate for immutable, already validated predecessors. These
// comparisons cover every static field, including tunnel backups and footprints.
// Returns the entities whose revision changed, or undefined for changed geometry.
// A city owner's price and ownership may change with its revision: the city's row
// checks compare both, and a retained row of a moved owner is stale.
function movedEntities(before:Snapshot,after:Snapshot):ReadonlySet<string>|undefined {
 const old=before.entities!,now=after.entities!,moved=new Set<string>(),repriced=new Set<string>();
 if(!sameTerrainData(before,after)||old.length!==now.length)return;
 if(now!==old)for(let i=0;i<now.length;i++){
  const e=now[i],o=old[i];if(e===o)continue;
  if(!sameExcept(e,o,'revision','value','owned'))return;
  if(e.revision!==o.revision)moved.add(e.id);
  if(e.value!==o.value||e.owned!==o.owned){if(e.revision===o.revision)return;repriced.add(e.id);}
 }
 const city=after.mixed!.city;
 if(repriced.size&&city)for(const rows of [city.structures,city.ground,city.properties,city.fenceHosts])for(const row of rows)repriced.delete(row.id);
 if(repriced.size)return;
 // Runtime station/city records (statistics, timers, heat, construction stages)
 // are validated below. Only owner classification and spatial data certify the
 // unchanged occupancy graph; removing an owner row must invalidate this path.
 const groups=(m:NonNullable<Snapshot['mixed']>)=>[m.city?.properties,m.city?.structures,m.city?.ground,m.city?.fenceHosts,m.stationGraph?.buildings,m.stationGraph?.platforms];
 const x=before.mixed!,y=after.mixed!;
 const prior=groups(x);
 if(groups(y).some((rows,i)=>rows!==prior[i]&&(rows?.length!==prior[i]?.length||rows?.some((r,j)=>r!==prior[i]![j]&&r.id!==prior[i]![j].id))))return;
 const equal=(a:unknown,b:unknown)=>a===b||JSON.stringify(a)===JSON.stringify(b);
 if(!equal(x.slopes,y.slopes)||!equal(x.speedLimits,y.speedLimits)||x.voxels.length!==y.voxels.length)return;
 return x.voxels===y.voxels||y.voxels.every((v,i)=>sameTrack(v,x.voxels[i]))?moved:undefined;
}
export function shareMixedValidation(before:object,after:object) {
 if(isImmutable(before)&&validatedMixed.has(before))validatedMixed.add(after);
}
// Stations reserve IDs against the fleet. The queue expects one action per
// placed train. Movement alone changes neither of these inputs.
function sameFleetMembership(a:MixedRead['fleet'],b:MixedRead['fleet']):boolean {
 if(a===b)return true;
 if(!a||!b)return false;
 const sameIds=(x:{id:string}[],y:{id:string}[])=>x===y||x.length===y.length&&x.every((v,i)=>v.id===y[i].id);
 return sameIds(a.groups,b.groups)&&sameIds(a.controllers,b.controllers)&&sameIds(a.trains,b.trains)&&
  a.trains.every((t,i)=>(t.state==='unplaced')===(b.trains[i].state==='unplaced')&&sameIds(t.cars,b.trains[i].cars));
}
const sameSignals=(a:MixedRead,b:MixedRead)=>a.signalLinks===b.signalLinks&&a.routeReservations===b.routeReservations&&a.signalQueue===b.signalQueue;
/** As TrainSignals.Validate: sorted links with both ends in place, routes on track that never overlap, and a queue of placed trains. */
function validSignals(m:MixedRead):boolean {
 const links=m.signalLinks??[],reservations=m.routeReservations??[],queue=m.signalQueue??[];
 if(!links.length&&!reservations.length&&!queue.length)return true;
 const placed=(id:string)=>!!m.fleet?.trains.some(t=>t.id===id&&t.state!=='unplaced');
 const named=new Set([...links.flatMap(l=>[l.signal,l.point]),...reservations.flatMap(r=>r.voxels)].map(cellKey)),rails=new Map<number,string|undefined>();
 for(const v of m.voxels){const rail=v.traffic?.rail;if(rail){const cell=cellKey(v.position);if(named.has(cell))rails.set(cell,railwayBinding(rail.definition)?.handler);}}
 const order=(a:Position,b:Position)=>a.x-b.x||a.y-b.y||a.z-b.z,reserved=new Set<number>();
 return new Set(queue).size===queue.length&&queue.every(placed)&&links.every((l,i)=>rails.get(cellKey(l.signal))==='passmonitorsignal'&&rails.get(cellKey(l.point))==='monitoringpoint'&&
   (i===0||(order(links[i-1].signal,l.signal)||order(links[i-1].point,l.point))<0))&&
  reservations.every((r,i)=>(i===0||BigInt(reservations[i-1].trainId)<BigInt(r.trainId))&&
   placed(r.trainId)&&
   r.voxels.every(p=>{const cell=cellKey(p),free=!reserved.has(cell);reserved.add(cell);return free&&rails.has(cell);}));
}
/** What a successor changed about the entities of its validated predecessor. */
export interface EntityChanges {
 /** Entities with another revision, and those added or removed. */
 moved:ReadonlySet<string>;
 /** Entities whose own data, voxels or kind of owner changed. Empty when no geometry changed. */
 rebuilt:ReadonlySet<string>;
 /** Whether a traffic voxel under a platform or a passage changed. */
 stationTracks:boolean;
}
type Voxels=ReadonlyMap<number,RailwayVoxel>;
type VoxelOwners=ReadonlyMap<string,readonly RailwayVoxel[]>;
type Slope=NonNullable<Snapshot['mixed']>['slopes'][number];
/** Voxels by cell and by owner, or undefined when one lies outside the map or two share a cell. */
function indexVoxels(rows:readonly RailwayVoxel[],space:WorldSpace):{voxels:Voxels;owners:VoxelOwners}|undefined {
 const voxels=new Map<number,RailwayVoxel>(),owners=new Map<string,RailwayVoxel[]>();
 for(const v of rows){
  const cell=cellKey(v.position);
  if(!space.contains(v.position)||voxels.has(cell))return;
  voxels.set(cell,v);const group=owners.get(v.ownerId);if(group)group.push(v);else owners.set(v.ownerId,[v]);
 }
 return {voxels,owners};
}
/** The checks of single railway owners and voxels, against the rows they refer to. */
function railwayChecks(read:Snapshot,entities:Pick<EntityIndex,'has'>,voxels:Voxels,owners:VoxelOwners,slopes:ReadonlyMap<string,Slope>) {
 const m=read.mixed!,binding=(d:Definition|null)=>d&&railwayBinding(d);
 const at=(p:Position)=>{const v=voxels.get(cellKey(p));return v&&samePosition(v.position,p)?v:undefined;};
 const entity=(e:Entity):boolean=>{
  const group=owners.get(e.id),s=slopes.get(e.id);
  if(!group||group.length!==e.footprint.length||e.owned!==(group[0].construction===undefined)||e.silentlyReclaimable||e.value!=='0')return false;
  for(const f of e.footprint){const v=at({x:e.anchor.x+f.offset.x,y:e.anchor.y+f.offset.y,z:e.anchor.z+f.offset.z});if(v?.ownerId!==e.id||group[0].kind!=='stationary'&&!f.transparent)return false;}
  if(group[0].kind==='stationary'){
   const b=binding(e.definition),type=b&&'stationary' in b?b.stationary:undefined;
   const site=group[0].construction!==undefined;
   if(!type||group.length!==type.sizeX*type.sizeY*type.height||site&&group.every(v=>v.construction?.state===4)||
    e.footprint.some(f=>f.transparent!==(!site&&type.sizeX===1&&type.sizeY===1))||
    group.some(v=>v.kind!=='stationary'||!same(v.definition,e.definition)||(v.construction!==undefined)!==site||
     v.construction?.needsDoor&&v.position.x===e.anchor.x&&v.position.y===e.anchor.y+type.sizeY-1||v.position.x<e.anchor.x||v.position.x>=e.anchor.x+type.sizeX||v.position.y<e.anchor.y||v.position.y>=e.anchor.y+type.sizeY||v.position.z<e.anchor.z||v.position.z>=e.anchor.z+type.height))return false;
  }else if(s){
   if(!same(e.definition,profile.slopeOwner)||group.length!==8)return false;
   for(let i=0;i<4;i++){
    let p=e.anchor;for(let j=0;j<i;j++)p=move(p,s.climb);p={...p,z:e.anchor.z+Math.floor(i/2)};
    const rail=at(p),pair=at({...p,z:e.anchor.z+(i<2?1:0)}),pattern=rail?.traffic?.rail?.pattern??-1,expected=28+s.climb/2*4+i;
    if(rail?.ownerId!==e.id||rail.kind!=='traffic'||pattern!==expected&&pattern!==expected+16||pair?.ownerId!==e.id||
       pair.kind!==(i<2?'slopefiller':pattern>=44?'slopewall':'slopesupport')||i>=2&&pair.sprite!==s.climb+i-2)return false;
   }
  }else if(group.length!==1||!samePosition(group[0].position,e.anchor)||!['traffic','pier'].includes(group[0].kind)||
      !same(e.definition,group[0].kind==='traffic'?profile.trafficOwner:group[0].definition))return false;
  return true;
 };
 const voxel=(v:RailwayVoxel):boolean=>{
  if(v.construction!==undefined&&(!v.construction||!Number.isInteger(v.construction.state)||v.construction.state<0||v.construction.state>4||!Number.isInteger(v.construction.ground)||v.construction.ground<0||v.construction.ground>6||typeof v.construction.needsDoor!=='boolean'))return false;
  if(v.kind==='stationary')
   return v.traffic===null&&binding(v.definition)?.handler==='stationary'&&v.sprite===0&&v.supportedOwnerId===null&&v.drawGroundBelow&&v.drawGroundAbove;
  if(v.construction!==undefined)return false;
  if(v.kind!=='traffic'){
   if(v.traffic!==null||v.kind==='slopefiller'&&(v.definition!==null||v.sprite!==0)||v.kind!=='pier'&&v.supportedOwnerId!==null||
      v.kind==='pier'&&(!v.drawGroundBelow||!v.drawGroundAbove))return false;
   if(v.kind!=='slopefiller'){const b=binding(v.definition);if(!b||b.handler!==v.kind||b.variant>=0&&b.variant!==v.sprite)return false;}
   if(v.kind==='pier'){
    const id=v.supportedOwnerId;if(!id||BigInt(id)>=BigInt(m.nextEntityId))return false;
    if(entities.has(id)&&!owners.get(id)?.some(o=>(o.traffic?.rail||o.traffic?.road)&&o.position.x===v.position.x&&o.position.y===v.position.y&&o.position.z>v.position.z))return false;
   }
   return true;
  }
  const c=v.traffic;
  if(!c||v.definition!==null||v.sprite!==0||v.supportedOwnerId!==null||!v.drawGroundBelow||!v.drawGroundAbove||!c.rail&&!c.road&&!c.accessory)return false;
  const r=c.rail;
  if(r){
   const b=binding(r.definition),h=b?.handler;
   if(!h||!['normal','junction','slope','bridge','girder','tunnel','garage',...signalRules].includes(h)||
      ['normal','junction','slope'].includes(h)&&b!.variant!==r.pattern||h!=='slope'&&r.pattern>=28||h==='slope'&&!slopes.has(v.ownerId)||
      (r.terrainBackup!==null)!==(h==='tunnel')||r.controllerId!==null||
      ['normal','junction','slope'].includes(h)&&(r.variant!==0||r.direction!==0)||h==='girder'&&r.variant>3||isSignalRule(h)&&r.variant>3||
      ['tunnel','garage'].includes(h)&&r.variant>1)return false;
   if(r.terrainBackup&&Object.values(r.terrainBackup).some(c=>c>4*(read.map.levels-v.position.z)-1))return false;
   if(['bridge','girder','tunnel','garage',...signalRules].includes(h)){
    const p=ports.normalRailPorts[r.pattern];if(!p||(p[0]+4)%8!==p[1]||h!=='girder'&&p[0]%2!==0||
      isSignalRule(h)&&(r.direction%2!==0||!p.includes(r.direction)))return false;
   }
  }
  if(c.road&&(!m.city||!cityProfile.roads.some(d=>same(d,c.road!.definition))||c.road.edges<1||(c.road.edges&~0x55)!==0)||c.car&&!m.fleet&&binding(c.car.definition)?.handler!=='car'||
     c.platform&&(!r||!m.stationGraph?.platforms.some(p=>p.yards.some(y=>y.trafficOwnerId===v.ownerId))))return false;
  if(c.accessory){const h=binding(c.accessory.definition)?.handler;
   if(h==='crossing'){
    const rail=r&&fleetRailPorts(r.pattern);
    if(!c.road||!rail||rail.length!==2||rail[0]%2!==0||(rail[0]+4)%8!==rail[1])return false;
    const perpendicular=rail[0]%4===0?68:17;
    if((c.road.edges&perpendicular)!==perpendicular)return false;
    if(c.accessory.color!==undefined)return false;
   }else if(h==='dummycar'){
    // STRETCH-ROAD-CARS: a coloured DummyCar always stands on a road.
    const colors=binding(c.accessory.definition)?.colors??0,color=c.accessory.color;
    if(!c.road||c.accessory.direction>1||color===undefined||color===null||!Number.isInteger(color)||color<0||color>=colors)return false;
   }else if(h==='roadaccessory'){
    if(!c.road||c.accessory.direction>1||c.accessory.color!==undefined)return false;
   }else if(h!=='pole'||c.accessory.direction>1||c.accessory.color!==undefined)return false;
  }
  return true;
 };
 const speedLimits=()=>!m.speedLimits||[m.speedLimits.low,m.speedLimits.medium,m.speedLimits.fast].every(list=>list.length<=maximumWorldObjects&&list.every(p=>at(p)?.traffic));
 return {entity,voxel,speedLimits};
}
/** The spatial owners outside the railway. City and station validators check them. Thin
 * platforms share railway traffic cells and have no spatial owner of their own. */
const spatialOwners=(m:NonNullable<Snapshot['mixed']>)=>[m.city?.properties,m.city?.structures,m.city?.ground,m.city?.fenceHosts,
 m.stationGraph?.buildings,m.stationGraph?.platforms.filter(p=>p.kind==='wide')] as (readonly {id:string}[]|undefined)[];
/** The natural corners that tunnels removed, by column, or undefined for an impossible tunnel. */
function tunnelCorners(read:Snapshot):ReadonlyMap<number,number>|undefined {
 const corners=new Map<number,number>(),space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 for(const v of read.mixed!.voxels){
  const c=v.traffic?.rail?.terrainBackup;
  // The voxel checks allow a backup on tunnels only, and no tunnel without one.
  if(!c)continue;
  const p=v.position;if(!space.contains(p))return;
  const s=space.storage(p),i=s.v*read.map.width+s.h;
  if(read.terrain!.cells[i].ground!==p.z||corners.has(i))return;
  corners.set(i,c.ne<<12|c.se<<8|c.sw<<4|c.nw);
 }
 return corners;
}
/** Natural terrain without the owners that stand on it. */
function naturalTerrain(read:Snapshot):Snapshot {
 const terrainIds=new Set(read.terrain!.occupants.map(o=>o.entityId));
 return {...read,cash:'0',entities:read.entities!.filter(e=>terrainIds.has(e.id)),mixed:undefined};
}
/** Proves the natural terrain valid from a validated predecessor: the rows, cells and tunnel
 * boundaries that changed, and their neighbors. False means unproven: validTerrain decides. */
export function certifyTerrain(previous:Snapshot,read:Snapshot,natural=naturalTerrain(read)):boolean {
 const t=read.terrain!,prior=entitiesById(previous.entities!),priorTunnels=tunnelCorners(previous),tunnels=tunnelCorners(read),ids=new Set<string>();
 if(!priorTunnels||!tunnels)return false;
 for(const e of natural.entities!)if(prior.get(e.id)!==e)ids.add(e.id);
 // Mixed ownership can change while natural terrain and its tunnel boundaries stay
 // identical. Reuse only after checking every terrain owner and backup.
 if(!ids.size&&sameTerrainData(previous,read)&&natural.entities!.length===t.occupants.length&&
  tunnels.size===priorTunnels.size&&[...tunnels].every(([i,corners])=>priorTunnels.get(i)===corners))shareTerrainValidation(previous,natural);
 else {
  const {gone,fresh}=rowChanges(previous.terrain!.occupants,t.occupants);
  for(const o of [...gone,...fresh])ids.add(o.entityId);
  if(!certifyMixedTerrain(previous,natural,ids,priorTunnels,tunnels))return false;
 }
 shareTerrainValidation(natural,read);return true;
}
function validMixedTerrain(read:Snapshot,previous?:Snapshot):boolean {
 const natural=naturalTerrain(read);
 if(previous&&certifyTerrain(previous,read,natural))return true;
 const tunnels=tunnelCorners(read);
 if(!tunnels||!validTerrain(natural,tunnels))return false;
 shareTerrainValidation(natural,read);return true;
}
/** Proves the entities and voxels valid from a validated predecessor: occupancy, railway
 * owners, voxels, slopes and speed limits. Only added, removed and changed rows are checked,
 * and the rows that refer to them. The terrain is valid already. City and station owners are
 * known to be distinct and to own no voxels; their own rows are still to be checked.
 * Undefined means unproven: the full validation decides. */
export function certifySpace(previous:Snapshot,read:Snapshot):EntityChanges|undefined {
 const a=previous.mixed!,b=read.mixed!,old=previous.entities!,now=read.entities!;
 if(previous.map!==read.map||previous.worldEpoch!==read.worldEpoch||!a.city!==!b.city||!a.stationGraph!==!b.stationGraph||!a.fleet||!b.fleet)return;
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),entities=entitiesById(now),prior=entitiesById(old);
 if(entityPositions(now).size!==now.length)return;
 const moved=new Set<string>(),rebuilt=new Set<string>(),{gone,fresh}=rowChanges(old,now);
 const reshaped=(e:Entity,o:Entity|undefined)=>!o||!sameExcept(e,o,'revision','value','owned','definition','silentlyReclaimable');
 for(const e of fresh){
  const o=prior.get(e.id);
  // Every retained ID is below the predecessor's allocator, so a new one is unused.
  if(!o){if(BigInt(e.id)<BigInt(a.nextEntityId)||BigInt(e.id)>=BigInt(b.nextEntityId))return;}
  else if(sameExcept(e,o,'revision')){if(e.revision!==o.revision)moved.add(e.id);continue;}
  else if(e.revision===o.revision)return;
  moved.add(e.id);rebuilt.add(e.id);
 }
 for(const e of gone)if(!entities.has(e.id)){moved.add(e.id);rebuilt.add(e.id);}
 const occupied=takeOccupancy(old);
 for(const e of gone)if(reshaped(e,entities.get(e.id)))for(const p of footprintCells(e))occupied.delete(cellKey(p));
 for(const e of fresh)if(reshaped(e,prior.get(e.id)))for(const p of footprintCells(e)){
  const cell=cellKey(p);if(!space.contains(p)||occupied.has(cell))return;occupied.set(cell,e.id);
 }
 keepOccupancy(now,occupied);
 const index=indexVoxels(b.voxels,space);if(!index)return;
 const {voxels,owners}=index;let stationTracks=false,voxelsRebuilt=false;
 if(a.voxels!==b.voxels){
  const passages=new Set((a.stationGraph?.passages??[]).map(p=>cellKey(p.location))),rows=rowChanges(a.voxels,b.voxels);
  const replaced=new Map(rows.gone.map(v=>[cellKey(v.position),v]));
  const touch=(v:RailwayVoxel)=>{voxelsRebuilt=true;rebuilt.add(v.ownerId);stationTracks||=!!v.traffic?.platform||passages.has(cellKey(v.position));};
  for(const v of rows.fresh){const cell=cellKey(v.position),o=replaced.get(cell);if(o&&sameTrack(v,o))replaced.delete(cell);else touch(v);}
  for(const o of replaced.values())touch(o);
 }
 const slopes=new Map(b.slopes.map(s=>[s.entityId,s])),slopeRows=rowChanges(a.slopes,b.slopes);
 if(slopes.size!==b.slopes.length||[...slopes.keys()].some(id=>!owners.has(id)))return;
 for(const s of [...slopeRows.gone,...slopeRows.fresh])rebuilt.add(s.entityId);
 // An entity can change hands without changing itself.
 const transferred=<T extends object>(before:readonly T[]|undefined,after:readonly T[]|undefined,id:(row:T)=>string)=>{
  const rows=rowChanges(before,after),left=new Set(rows.gone.map(id));
  for(const row of rows.fresh)if(!left.delete(id(row)))rebuilt.add(id(row));
  for(const lost of left)rebuilt.add(lost);
 };
 transferred(previous.terrain!.occupants,read.terrain!.occupants,o=>o.entityId);
 const before=spatialOwners(a),foreign=new Set<string>();
 let count=0;
 for(const [i,rows] of spatialOwners(b).entries()){
  for(const o of rows??[]){foreign.add(o.id);count++;}
  transferred(before[i],rows,o=>o.id);
 }
 if(foreign.size!==count)return;
 const check=railwayChecks(read,entities,voxels,owners,slopes),occupants=read.terrain!.occupants;
 for(const id of rebuilt){
  const e=entities.get(id),group=owners.get(id),natural=!!terrainById(occupants,id,o=>o.entityId);
  if(!e||natural||foreign.has(id)){if(group||natural&&foreign.has(id)||!e&&foreign.has(id))return;continue;}
  if(!check.entity(e)||!group!.every(check.voxel))return;
 }
 // A retained pier can lose the track it supports.
 if(rebuilt.size&&!b.voxels.every(v=>v.kind!=='pier'||check.voxel(v)))return;
 if((voxelsRebuilt||a.speedLimits!==b.speedLimits)&&!check.speedLimits())return;
 if((voxelsRebuilt||!sameSignals(a,b))&&!validSignals(b))return;
 return {moved,rebuilt,stationTracks};
}
/** Validates everything that is not spatial. Every certify function proves its section
 * valid from the validated predecessor and the changed rows. An unproven section gets the
 * full validation it always had. */
function validSections(previous:Snapshot,read:Snapshot,changes:EntityChanges):boolean {
 const m=read.mixed!,prior=previous.mixed!,tick=BigInt(read.tick),{moved}=changes,rebuilt=changes.rebuilt.size>0;
 if(tick>maximumGameMinute||!(m.accounts!==undefined&&m.accounts===prior.accounts?read.cash===previous.cash:validMixedAccounts(read)))return false;
 if(m.defaultBell!==prior.defaultBell&&!validDefaultBell(read))return false;
 if(m.weather!==prior.weather&&!validWeather(read))return false;
 if((m.waiting!==prior.waiting||m.stationGraph?.buildings!==prior.stationGraph?.buildings)&&!validWaiting(read))return false;
 const membershipChanged=!sameFleetMembership(m.fleet,prior.fleet),unproven=(proof:()=>boolean)=>membershipChanged||!proof();
 if((m.fleet!==prior.fleet||m.voxels!==prior.voxels)&&
   !(!membershipChanged&&sameFleetGraph(prior.fleet,m.fleet)?validTrains(read):validFleet(read)))return false;
 // Retained city and station owners must still match their spatial revisions.
 const graph=m.stationGraph;
 if(moved.size){
  const stale=(o:{id:string})=>moved.has(o.id);
  if(graph&&graph===prior.stationGraph&&(graph.buildings.some(stale)||graph.platforms.some(p=>p.kind==='wide'&&stale(p))))return false;
  if(m.city&&m.city===prior.city&&[m.city.properties,m.city.structures,m.city.ground,m.city.fenceHosts].some(rows=>rows.some(stale)))return false;
 }
 if((graph!==prior.stationGraph||membershipChanged||rebuilt)&&unproven(()=>certifyStations(previous,read,changes))&&!validStations(read))return false;
 // The validated queue is sorted and includes every station timer. Advancing
 // time can only invalidate its earliest deadline, even when nothing was patched.
 if(m.queue!==prior.queue||membershipChanged||graph!==prior.stationGraph||m.city!==prior.city||m.economy!==prior.economy||rebuilt){
  if(unproven(()=>certifyMixedQueue(previous,read))&&!validMixedQueue(read))return false;
 }else if(m.queue?.pending.length&&BigInt(m.queue.pending[0].dueMinute)<=tick)return false;
 // validFleet excludes all spatial owners, and certifySpace every shared one.
 if((m.city!==prior.city||graph?.listeners!==prior.stationGraph?.listeners||m.economy?.stadiums!==prior.economy?.stadiums||rebuilt||
     (m.journalCursor===undefined)!==(prior.journalCursor===undefined))&&!certifyCity(previous,read,changes)&&!validCity(read))return false;
 return m.economy===prior.economy&&m.city?.structures===prior.city?.structures||certifyEconomy(previous,read)||validEconomy(read);
}
export function validMixed(read:Snapshot,previous?:Snapshot):boolean {
 const m=read.mixed,t=read.terrain;
 if(!m||!t||!read.entities||read.tracks.length||read.trains.length||read.stations.length||read.buildings.length||
    BigInt(m.geometryRevision)>BigInt(read.revision)||BigInt(m.geometryRevision)<BigInt(t.geometryRevision)||BigInt(m.nextEntityId)<BigInt(t.nextEntityId))return false;
 const trusted=previous&&isImmutable(previous)&&validatedMixed.has(previous)?previous:undefined;
 const successor=trusted&&BigInt(read.tick)>=BigInt(trusted.tick)&&BigInt(m.nextEntityId)>=BigInt(trusted.mixed!.nextEntityId)&&
  read.requiredPacks[0].id===trusted.requiredPacks[0].id?trusted:undefined;
 const moved=successor&&movedEntities(successor,read);
 if(moved){
  if(!sameSignals(successor!.mixed!,m)&&!validSignals(m))return false;
  shareOccupancy(successor!.entities!,read.entities);
  if(!validSections(successor!,read,{moved,rebuilt:new Set(),stationTracks:false}))return false;
  shareTerrainValidation(successor!,read);validatedMixed.add(read);return true;
 }
 if(!validMixedTerrain(read,trusted))return false;
 const changes=successor&&certifySpace(successor,read);
 if(changes){if(!validSections(successor!,read,changes))return false;validatedMixed.add(read);return true;}
 const terrainIds=new Set(t.occupants.map(o=>o.entityId));
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),occupied=new Map<number,string>(),entities=new Map<string,SpatialEntity>();
 for(const e of read.entities){
  if(entities.has(e.id)||BigInt(e.id)>=BigInt(m.nextEntityId))return false;entities.set(e.id,e);
  for(const p of footprintCells(e)){const cell=cellKey(p);if(!space.contains(p)||occupied.has(cell))return false;occupied.set(cell,e.id);}
 }
 keepOccupancy(read.entities,occupied);
 const index=indexVoxels(m.voxels,space);
 if(!index||m.voxels.some(v=>terrainIds.has(v.ownerId)||!entities.has(v.ownerId)))return false;
 const {voxels,owners}=index,slopes=new Map(m.slopes.map(s=>[s.entityId,s]));
 if(slopes.size!==m.slopes.length||[...slopes.keys()].some(id=>!owners.has(id)))return false;
 const check=railwayChecks(read,entities,voxels,owners,slopes),foreign=new Set(spatialOwners(m).flatMap(rows=>(rows??[]).map(o=>o.id)));
 if(!check.speedLimits()||!validSignals(m))return false;
 for(const e of read.entities)if(!terrainIds.has(e.id)&&!foreign.has(e.id)&&!check.entity(e))return false;
 const cars=new Set<string>();
 for(const v of m.voxels){
  if(!check.voxel(v))return false;
  const car=v.traffic?.car;if(car){if(cars.has(car.carId))return false;cars.add(car.carId);}
 }
 if(!validMixedAccounts(read)||!validFleet(read)||!validDefaultBell(read)||!validWeather(read)||!validWaiting(read)||!validStations(read)||!validMixedQueue(read)||!validCity(read)||!validEconomy(read))return false;
 validatedMixed.add(read);return true;
}
/** Each station is listed once. The schema holds the counts to one or more. */
function validWaiting(read:Snapshot):boolean {
 const waiting=read.mixed?.waiting;
 if(!waiting)return true;
 const stations=new Set(read.mixed!.stationGraph?.buildings.map(b=>b.id));
 return waiting.every(w=>stations.delete(w.stationId));
}
function validWeather(read:Snapshot):boolean {
 const w=read.mixed?.weather;
 if(!w)return true;
 if(w.kind!=='clear'&&w.kind!=='rain'&&w.kind!=='snow')return false;
 const changed=BigInt(w.changedMinute),tick=BigInt(read.tick);
 return changed>=0n&&changed<=maximumGameMinute&&changed<=tick;
}
const accountGenres=['{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}','{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}','{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}','{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}','{2669F15B-66F2-4c77-8A48-1A20783EB9F5}'];
// P8-08 (ECON-D006): ConfigDialog's three offers, plus the world's current value.
export const offeredBankruptcyIncrements=['10000000000','100000000000','1000000000000'] as const;
const rescueIncrementAllowed=(value:bigint,current:bigint)=>value===current||offeredBankruptcyIncrements.some(o=>BigInt(o)===value);
// Live rescue receipts: at most 16 retained entries, oldest first, booked no later
// than the cursor and the clock, each a minimal source rescue by a positive increment.
function validRescues(rescues:NonNullable<Snapshot['mixed']>['rescues'],current:string|undefined,cursor:string,tick:string):boolean {
 if(!rescues||current===undefined||rescues.length>16)return false;
 let previous=0n,minute=0n;
 for(const r of rescues){
  const sequence=BigInt(r.sequence),at=BigInt(r.absoluteMinute),increment=BigInt(r.increment),after=BigInt(r.cashAfter);
  if(sequence<=previous||sequence>BigInt(cursor)||at<minute||at>BigInt(tick)||!r.operation.trim()||
     !rescueIncrementAllowed(increment,BigInt(current))||after>=increment||BigInt(r.topUps)*increment>maximum)return false;
  previous=sequence;minute=at;
 }
 return true;
}
function validMixedAccounts(read:Snapshot):boolean {
 const m=read.mixed!;
 const accounts=m.accounts;
 if(m.journalCursor!==undefined)return accounts===undefined&&validRescues(m.rescues,m.bankruptcyIncrement,m.journalCursor,read.tick);
 if(!accounts||m.rescues!==undefined||m.bankruptcyIncrement!==undefined)return false;
 let cash=BigInt(accounts.initialCash),sequence=1n,revision=0n,minute=0n,operation='',topUps=0n;
 const increment=BigInt(accounts.bankruptcyIncrement);if(increment<=0n)return false;
 // Entries older than the retained journal are folded into the baseline.
 const base=accounts.baseline;
 if(base){
  const last=base.last;
  if(BigInt(base.topUps)<BigInt(last.topUps)||BigInt(last.worldRevision)>BigInt(m.geometryRevision)||BigInt(last.absoluteMinute)>BigInt(read.tick)||
    BigInt(last.expenditure)>0n&&BigInt(last.revenue??'0')>0n||base.history.length!==accountGenres.length||base.history.some((h,i)=>h.genre!==accountGenres[i]))return false;
  cash=BigInt(last.cashAfter);sequence=BigInt(last.sequence)+1n;topUps=BigInt(base.topUps);
  revision=BigInt(last.worldRevision);minute=BigInt(last.absoluteMinute);operation=last.operation;
  if(cash<minimum||cash>maximum)return false;
 }
 for(const e of accounts.transactions){
  const r=BigInt(e.worldRevision),time=BigInt(e.absoluteMinute),amount=BigInt(e.expenditure),revenue=BigInt(e.revenue??'0');
  if(BigInt(e.sequence)!==sequence++||r<1n||r<revision||r>BigInt(m.geometryRevision)||time<minute||time>BigInt(read.tick)||
     r===revision&&(time!==minute||e.operation!==operation)||!e.operation.trim()||e.operation.length>128||/[\u0000-\u001f\u007f-\u009f]/u.test(e.operation))return false;
  if(amount>0n&&revenue>0n)return false;
  const before=cash;cash+=revenue-amount;if(cash<minimum||cash>maximum)return false;
  // P8-08: an entry may have been rescued under an earlier Owner setting. Its own
  // increment is (cashAfter - remainder) / topUps; it must be current or offered,
  // with the source loop's minimal count (ConstructionAccounts.RescueIncrement).
  // Under hard bankruptcy an entry that ran out of funds, and any after it, leaves zero.
  const rescue=BigInt(e.topUps),after=BigInt(e.cashAfter);
  const over=accounts.hardBankruptcy&&after===0n&&(cash<0n||before===0n);
  if(rescue===0n?!over&&(cash<0n||after!==cash):cash>=0n||(after-cash)%rescue!==0n||
     !rescueIncrementAllowed((after-cash)/rescue,increment)||after<0n||after>=(after-cash)/rescue)return false;
  cash=after;topUps+=rescue;
  if(cash>maximum||topUps>maximum||sequence>maximum)return false;
  revision=r;minute=time;operation=e.operation;
 }
 return cash===BigInt(read.cash);
}
