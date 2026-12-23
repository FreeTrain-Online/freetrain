import type { MixedRead, SnapshotRead as Snapshot } from './live-mixed-state.ts';
import {certifyCity,cityOwners,cityProfile,validCity} from './city-state.ts';
import {certifyEconomy,validEconomy} from './economy-state.ts';
import {entitiesById} from './entity-index.ts';
import {sameExcept} from './immutable-sharing.ts';
import {certifyMixedQueue,certifyStations,validStations,validMixedQueue} from './station-state.ts';
import {fleetRailPorts,railwayBinding,sameFleetGraph,validFleet,validTrains} from './fleet-state.ts';
import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.railwayProfile;
import ports from '../../../src/FreeTrain.Online.Content/reference-spatial.json' with {type:'json'};
import type {Definition,RailwayVoxel,SpatialEntity} from '../generated/contracts.ts';
import {validTerrain,shareTerrainValidation} from './terrain-state.ts';
import {WorldSpace,move} from './map-geometry.ts';
import {maximumGameMinute} from './game-time.ts';
export const railwayProfile=profile;
const same=(a:Definition|null,b:Definition|null)=>a===b||!!a&&!!b&&a.packId===b.packId&&a.contributionId===b.contributionId&&a.recipeId===b.recipeId;
const key=(p:{x:number;y:number;z:number})=>`${p.x},${p.y},${p.z}`;
const maximum=9223372036854775807n,minimum=-9223372036854775808n;
const validatedMixed=new WeakSet<object>();
function sameTerrainData(before:Snapshot,after:Snapshot):boolean {
 const a=before.terrain!,b=after.terrain!;
 return before.worldEpoch===after.worldEpoch&&before.map===after.map&&a.cells===b.cells&&a.occupants===b.occupants&&
  sameExcept(a,b,'cells','occupants');
}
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
 return x.voxels===y.voxels||y.voxels.every((v,i)=>{const o=x.voxels[i];
  return v===o||sameExcept(v,o,'traffic')&&(v.traffic&&o.traffic?sameExcept(v.traffic,o.traffic,'car'):v.traffic===o.traffic);})?moved:undefined;
}
export function shareMixedValidation(before:object,after:object) {
 if(Object.isFrozen(before)&&validatedMixed.has(before))validatedMixed.add(after);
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
export function validMixed(read:Snapshot,previous?:Snapshot):boolean {
 const m=read.mixed,t=read.terrain;
 if(!m||!t||!read.entities||read.tracks.length||read.trains.length||read.stations.length||read.buildings.length||
    BigInt(m.geometryRevision)>BigInt(read.revision)||BigInt(m.geometryRevision)<BigInt(t.geometryRevision)||BigInt(m.nextEntityId)<BigInt(t.nextEntityId))return false;
 let moved:ReadonlySet<string>|undefined;
 if(previous&&Object.isFrozen(previous)&&validatedMixed.has(previous)&&
    BigInt(read.tick)>=BigInt(previous.tick)&&BigInt(m.nextEntityId)>=BigInt(previous.mixed!.nextEntityId)&&
    read.requiredPacks[0].id===previous.requiredPacks[0].id&&(moved=movedEntities(previous,read))) {
  const prior=previous.mixed!,tick=BigInt(read.tick);
  if(tick>maximumGameMinute||!(m.accounts!==undefined&&m.accounts===prior.accounts?read.cash===previous.cash:validMixedAccounts(read)))return false;
  // Every certify function proves its section valid from the validated predecessor and
  // the changed rows. An unproven section gets the full validation it always had.
  const membershipChanged=!sameFleetMembership(m.fleet,prior.fleet),unproven=(proof:()=>boolean)=>membershipChanged||!proof();
  if((m.fleet!==prior.fleet||m.voxels!==prior.voxels)&&
    !(!membershipChanged&&sameFleetGraph(prior.fleet,m.fleet)?validTrains(read):validFleet(read)))return false;
  // movedEntities permits car movement and spatial revision changes.
  // Retained city and station owners must still match their spatial revisions.
  const graph=m.stationGraph;
  if(moved.size){
   const stale=(o:{id:string})=>moved!.has(o.id);
   if(graph&&graph===prior.stationGraph&&(graph.buildings.some(stale)||graph.platforms.some(p=>p.kind==='wide'&&stale(p))))return false;
   if(m.city&&m.city===prior.city&&[m.city.properties,m.city.structures,m.city.ground,m.city.fenceHosts].some(rows=>rows.some(stale)))return false;
  }
  if((graph!==prior.stationGraph||membershipChanged)&&unproven(()=>certifyStations(previous,read,moved!))&&!validStations(read))return false;
  // The validated queue is sorted and includes every station timer. Advancing
  // time can only invalidate its earliest deadline, even when nothing was patched.
  if(m.queue!==prior.queue||membershipChanged||graph!==prior.stationGraph||m.city!==prior.city||m.economy!==prior.economy){
   if(unproven(()=>certifyMixedQueue(previous,read))&&!validMixedQueue(read))return false;
  }else if(m.queue?.pending.length&&BigInt(m.queue.pending[0].dueMinute)<=tick)return false;
  // Geometry fixes station IDs and validFleet excludes all spatial owners.
  if((m.city!==prior.city||graph?.listeners!==prior.stationGraph?.listeners||m.economy?.stadiums!==prior.economy?.stadiums||
      (m.journalCursor===undefined)!==(prior.journalCursor===undefined))&&!certifyCity(previous,read,moved)&&!validCity(read))return false;
  if((m.economy!==prior.economy||m.city?.structures!==prior.city?.structures)&&!certifyEconomy(previous,read)&&!validEconomy(read))return false;
  shareTerrainValidation(previous,read);validatedMixed.add(read);return true;
 }
 const terrainIds=new Set(t.occupants.map(o=>o.entityId)),terrainEntities=read.entities.filter(e=>terrainIds.has(e.id));
 const terrainRead={...read,cash:'0',entities:terrainEntities,mixed:undefined};
 const tunnelCorners=new Map<number,number>(),boundarySpace=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 for(const v of m.voxels){const r=v.traffic?.rail,b=r&&railwayBinding(r.definition);
  if(b?.handler==='tunnel'){
   const p=v.position,c=r!.terrainBackup;if(!c||!boundarySpace.contains(p))return false;
   const s=boundarySpace.storage(p),i=s.v*read.map.width+s.h;
   if(t.cells[i].ground!==p.z||tunnelCorners.has(i))return false;
   tunnelCorners.set(i,c.ne<<12|c.se<<8|c.sw<<4|c.nw);
  }
 }
 // Mixed ownership can change while natural terrain and its tunnel boundaries
 // stay identical. Reuse only after checking every terrain owner and backup.
 const priorEntities=previous&&entitiesById(previous.entities!);
 const terrainUnchanged=!!previous&&Object.isFrozen(previous)&&validatedMixed.has(previous)&&
  sameTerrainData(previous,read)&&terrainEntities.length===t.occupants.length&&terrainEntities.every(e=>priorEntities!.get(e.id)===e)&&
  JSON.stringify(previous.mixed!.voxels.filter(v=>v.traffic?.rail?.terrainBackup).map(v=>[v.position,v.traffic!.rail!.terrainBackup]))===
  JSON.stringify(m.voxels.filter(v=>v.traffic?.rail?.terrainBackup).map(v=>[v.position,v.traffic!.rail!.terrainBackup]));
 if(terrainUnchanged)shareTerrainValidation(previous!,terrainRead);
 else if(!validTerrain(terrainRead,tunnelCorners))return false;
 shareTerrainValidation(terrainRead,read);
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),occupied=new Set<string>();
 const entities=new Map<string,SpatialEntity>(),owners=new Map<string,RailwayVoxel[]>(),voxels=new Map<string,RailwayVoxel>();
 const binding=(d:Definition|null)=>d&&railwayBinding(d);
 for(const e of read.entities){
  if(entities.has(e.id)||BigInt(e.id)>=BigInt(m.nextEntityId))return false;entities.set(e.id,e);
  for(const f of e.footprint){const p={x:e.anchor.x+f.offset.x,y:e.anchor.y+f.offset.y,z:e.anchor.z+f.offset.z},k=key(p);
   if(!space.contains(p)||occupied.has(k))return false;occupied.add(k);}
 }
 for(const v of m.voxels){
  if(!space.contains(v.position)||voxels.has(key(v.position))||terrainIds.has(v.ownerId)||!entities.has(v.ownerId))return false;
  voxels.set(key(v.position),v);const group=owners.get(v.ownerId)??[];group.push(v);owners.set(v.ownerId,group);
 }
 if(m.speedLimits)for(const list of [m.speedLimits.low,m.speedLimits.medium,m.speedLimits.fast]) {
  if(list.length>8192||list.some(p=>!voxels.get(key(p))?.traffic))return false;
 }
 const slopes=new Map(m.slopes.map(s=>[s.entityId,s]));if(slopes.size!==m.slopes.length)return false;
 // City and station validators check their own spatial owners. Thin platforms
 // share railway traffic cells and have no spatial owner of their own.
 const cityAndStationIds=new Set<string>();
 for(const owner of cityOwners(m.city))cityAndStationIds.add(owner.id);
 for(const building of m.stationGraph?.buildings??[])cityAndStationIds.add(building.id);
 for(const platform of m.stationGraph?.platforms??[])if(platform.kind==='wide')cityAndStationIds.add(platform.id);
 for(const e of read.entities){
  if(terrainIds.has(e.id)||cityAndStationIds.has(e.id))continue;
  const group=owners.get(e.id),s=slopes.get(e.id);
  if(!group||group.length!==e.footprint.length||e.owned!==(group[0].construction===undefined)||e.silentlyReclaimable||e.value!=='0')return false;
  for(const f of e.footprint){const v=voxels.get(key({x:e.anchor.x+f.offset.x,y:e.anchor.y+f.offset.y,z:e.anchor.z+f.offset.z}));if(v?.ownerId!==e.id||group[0].kind!=='stationary'&&!f.transparent)return false;}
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
    const rail=voxels.get(key(p)),pair=voxels.get(key({...p,z:e.anchor.z+(i<2?1:0)})),pattern=rail?.traffic?.rail?.pattern??-1,expected=28+s.climb/2*4+i;
    if(rail?.ownerId!==e.id||rail.kind!=='traffic'||pattern!==expected&&pattern!==expected+16||pair?.ownerId!==e.id||
       pair.kind!==(i<2?'slopefiller':pattern>=44?'slopewall':'slopesupport')||i>=2&&pair.sprite!==s.climb+i-2)return false;
   }
  }else if(group.length!==1||key(group[0].position)!==key(e.anchor)||!['traffic','pier'].includes(group[0].kind)||
      !same(e.definition,group[0].kind==='traffic'?profile.trafficOwner:group[0].definition))return false;
 }
 if([...slopes.keys()].some(id=>!owners.has(id)))return false;
 const cars=new Set<string>();
 for(const v of m.voxels){
  if(v.construction!==undefined&&(!v.construction||!Number.isInteger(v.construction.state)||v.construction.state<0||v.construction.state>4||!Number.isInteger(v.construction.ground)||v.construction.ground<0||v.construction.ground>6||typeof v.construction.needsDoor!=='boolean'))return false;
  if(v.kind==='stationary'){
   if(v.traffic!==null||binding(v.definition)?.handler!=='stationary'||v.sprite!==0||v.supportedOwnerId!==null||!v.drawGroundBelow||!v.drawGroundAbove)return false;
   continue;
  }
  if(v.construction!==undefined)return false;
  if(v.kind!=='traffic'){
   if(v.traffic!==null||v.kind==='slopefiller'&&(v.definition!==null||v.sprite!==0)||v.kind!=='pier'&&v.supportedOwnerId!==null||
      v.kind==='pier'&&(!v.drawGroundBelow||!v.drawGroundAbove))return false;
   if(v.kind!=='slopefiller'){const b=binding(v.definition);if(!b||b.handler!==v.kind||b.variant>=0&&b.variant!==v.sprite)return false;}
   if(v.kind==='pier'){
    const id=v.supportedOwnerId;if(!id||BigInt(id)>=BigInt(m.nextEntityId))return false;
    if(entities.has(id)&&!owners.get(id)?.some(o=>(o.traffic?.rail||o.traffic?.road)&&o.position.x===v.position.x&&o.position.y===v.position.y&&o.position.z>v.position.z))return false;
   }
   continue;
  }
  const c=v.traffic;
  if(!c||v.definition!==null||v.sprite!==0||v.supportedOwnerId!==null||!v.drawGroundBelow||!v.drawGroundAbove||!c.rail&&!c.road&&!c.accessory)return false;
  const r=c.rail;
  if(r){
   const b=binding(r.definition),h=b?.handler;
   if(!h||!['normal','junction','slope','bridge','girder','tunnel','garage','signal'].includes(h)||
      ['normal','junction','slope'].includes(h)&&b!.variant!==r.pattern||h!=='slope'&&r.pattern>=28||h==='slope'&&!slopes.has(v.ownerId)||
      (r.terrainBackup!==null)!==(h==='tunnel')||r.controllerId!==null||
      ['normal','junction','slope'].includes(h)&&(r.variant!==0||r.direction!==0)||h==='girder'&&r.variant>3||h==='signal'&&r.variant>3||
      ['tunnel','garage'].includes(h)&&r.variant>1)return false;
   if(r.terrainBackup&&Object.values(r.terrainBackup).some(c=>c>4*(read.map.levels-v.position.z)-1))return false;
   if(['bridge','girder','tunnel','garage','signal'].includes(h)){
    const p=ports.normalRailPorts[r.pattern];if(!p||(p[0]+4)%8!==p[1]||h!=='girder'&&p[0]%2!==0||
      h==='signal'&&(r.direction%2!==0||!p.includes(r.direction)))return false;
   }
  }
  if(c.road&&(!m.city||!cityProfile.roads.some(d=>same(d,c.road!.definition))||c.road.edges<1||(c.road.edges&~0x55)!==0)||c.car&&!m.fleet&&binding(c.car.definition)?.handler!=='car'||
     c.platform&&(!r||!m.stationGraph?.platforms.some(p=>p.yards.some(y=>y.trafficOwnerId===v.ownerId))))return false;
  if(c.car){if(cars.has(c.car.carId))return false;cars.add(c.car.carId);}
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
   }else if(h!=='pole'||c.accessory.direction>1||c.accessory.color!==undefined)return false;
  }
 }
 if(!validMixedAccounts(read)||!validFleet(read)||!validStations(read)||!validMixedQueue(read)||!validCity(read)||!validEconomy(read))return false;
 validatedMixed.add(read);return true;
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
  cash+=revenue-amount;if(cash<minimum||cash>maximum)return false;
  // P8-08: an entry may have been rescued under an earlier Owner setting. Its own
  // increment is (cashAfter - remainder) / topUps; it must be current or offered,
  // with the source loop's minimal count (ConstructionAccounts.RescueIncrement).
  const rescue=BigInt(e.topUps),after=BigInt(e.cashAfter);
  if(rescue===0n?cash<0n||after!==cash:cash>=0n||(after-cash)%rescue!==0n||
     !rescueIncrementAllowed((after-cash)/rescue,increment)||after<0n||after>=(after-cash)/rescue)return false;
  cash=after;topUps+=rescue;
  if(cash>maximum||topUps>maximum||sequence>maximum)return false;
  revision=r;minute=time;operation=e.operation;
 }
 return cash===BigInt(read.cash);
}
