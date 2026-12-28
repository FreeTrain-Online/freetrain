import assert from 'node:assert/strict';
import { decodeSavedHeat } from './helpers/saved-heat.ts';
import Ajv from 'ajv';
import schema from '../../protocol/save-v16.schema.json' with {type:'json'};
import literal from '../../protocol/fixtures/snapshot-city.json' with {type:'json'};
import railway from '../../protocol/fixtures/snapshot-mixed.json' with {type:'json'};
import removal from '../../protocol/fixtures/delta-city.json' with {type:'json'};
import save from './fixtures/city-v16.json' with {type:'json'};
import {parseMessageValue,immutable,applyDelta,parseCityPreview} from '../src/lib/protocol.ts';
import {cityQuery,currentCityDraft} from '../src/lib/city-edit.ts';
import {StateAssembler,stateChunkBytes} from '../src/lib/state-transfer.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import {cityProfile,validCity,validCitySuccessor} from '../src/lib/city-state.ts';
import {WorldSpace} from '../src/lib/map-geometry.ts';
import type {Snapshot,Delta,StateChunk} from '../src/generated/contracts.ts';
const snapshot=()=>parseMessageValue(structuredClone(literal)) as Snapshot;
Deno.test('heat references reconstruct the exact immutable predecessor and reject wrong bases, dimensions, payloads and incomplete snapshots',()=>{
 const before=immutable(snapshot()),full=structuredClone(removal) as Delta;
 const compact=structuredClone(full);compact.cityHeatBaseRevision=before.revision;
 const heat=compact.mixed!.city!.heat;heat.q=[];heat.back=[];heat.rho=[];
 const next=applyDelta(before,parseMessageValue(compact) as Delta);assert(next);
 assert.deepEqual(next,applyDelta(before,parseMessageValue(full) as Delta));
 assert.equal(next.mixed!.city!.heat,before.mixed!.city!.heat);
 assert.deepEqual(compact.mixed!.city!.heat.q,[],'The wire message is never mutated');
 for(const mutate of [
  (d:Delta)=>d.cityHeatBaseRevision='0',
  (d:Delta)=>d.worldEpoch='99',
  (d:Delta)=>d.mixed!.city!.heat.horizontalSize++,
  (d:Delta)=>d.mixed!.city!.heat.q.push(1),
  (d:Delta)=>delete d.mixed!.city,
  (d:Delta)=>delete d.cityHeatBaseRevision,
 ]){const bad=structuredClone(compact);mutate(bad);assert.equal(applyDelta(before,bad),undefined);}
 const incomplete=structuredClone(literal);incomplete.mixed.city.heat.q=[];incomplete.mixed.city.heat.back=[];incomplete.mixed.city.heat.rho=[];
 assert.throws(()=>parseMessageValue(incomplete));
 const changed=structuredClone(full);changed.mixed!.city!.heat.q[0]+=1;
 const replaced=applyDelta(before,parseMessageValue(changed) as Delta);assert(replaced);assert.notEqual(replaced.mixed!.city!.heat,before.mixed!.city!.heat);
 changed.mixed!.city!.heat.rho[0]=-1;assert.equal(applyDelta(before,changed),undefined);
});
Deno.test('station statistics preserve certified natural terrain while changed spatial owners still match full validation',()=>{
 const before=immutable(snapshot()),d:Delta={...structuredClone(removal) as Delta,baseRevision:before.revision,revision:String(BigInt(before.revision)+1n),tick:before.tick,cash:before.cash,
  mixed:structuredClone(before.mixed!),entities:[],removed:{trainIds:[],stationIds:[],buildingIds:[],trackPositions:[],entityIds:[]},terrain:{...structuredClone(removal.terrain),cells:[],occupants:[]}};
 const station=d.mixed!.stationGraph!.buildings[0];station.revision=String(BigInt(station.revision)+1n);station.imports.thisWeek++;
 d.mixed!.geometryRevision=d.revision;d.entities=[{...structuredClone(before.entities!.find(e=>e.id===station.id)!),revision:station.revision}];
 const next=applyDelta(before,parseMessageValue(d) as Delta);assert(next);
 assert.equal(next.terrain!.cells,before.terrain!.cells);assert.equal(next.terrain!.occupants,before.terrain!.occupants);assert.equal(next.mixed!.city!.heat,before.mixed!.city!.heat);
 assert.doesNotThrow(()=>parseMessageValue(structuredClone(next)));
 const removed=structuredClone(d);removed.mixed!.city!.structures.pop();assert.equal(applyDelta(before,removed),undefined);
 const malformed=structuredClone(d);malformed.entities![0].footprint[0].offset.x=100;assert.equal(applyDelta(before,malformed),undefined);
});
Deno.test('city current save/schema and snapshot retain q/back/rho, selected plan, caller, initial producer and half listener asymmetry',()=>{
 const validate=new Ajv({strict:true,validateFormats:false}).compile(schema);assert(validate(save),JSON.stringify(validate.errors));
 assert(!validate({...save,saveVersion:10}));
 const s=snapshot(),c=s.mixed!.city!;assert.equal(c.heat.q[0],-12.5);assert.equal(c.heat.back[0],8.25);assert.equal(c.heat.rho[0],0.25);
 assert.equal(c.landCache[0].entityValue,'500');assert.equal(c.plans[0].phase,'build');assert.equal(c.structures.find(o=>o.id==='20')!.caller,'catalogplayer');
 const g=s.mixed!.stationGraph!;assert.deepEqual(g.listeners[0].stations,['1','2','3','5']);assert.equal(g.listeners[0].provider!.input,'city-fixed');assert(!g.listenerMemberships.find(m=>m.stationId==='5')?.providers.includes('10'));
});
Deno.test('city snapshots accept a midnight plan and a candidate awaiting its fit check',()=>{
 const s=snapshot(),city=s.mixed!.city!,stationId=city.plans[0].stationId;
 const space=new WorldSpace(s.map.width,s.map.height,s.map.levels);
 const initialScan={x:0,y:0,z:0};
 assert(!space.contains(initialScan));
 city.plans=[{stationId,phase:'start',strength:24,budget:7,work:[0,0,0,0],scanning:initialScan,selected:null}];
 assert.doesNotThrow(()=>parseMessageValue(s));

 const ground=cityProfile.ground.find(g=>g.handler==='vinyl'&&!g.computerCannotBuild)!;
 const site=space.location({h:s.map.width-1,v:s.map.height-1,z:2});
 assert(!space.contains({...site,x:site.x+2,y:site.y+2}));
 const price=BigInt(ground.price);
 const plan=city.plans[0];
 plan.phase='fitplace';plan.scanning=site;
 plan.selected={definition:ground.reference,site,sizeX:3,sizeY:3,height:1,value:String(price*4n),finalPrice:String(price*9n)};
 assert.doesNotThrow(()=>parseMessageValue(s));
 plan.scanning=initialScan;
 assert.throws(()=>parseMessageValue(s));
 plan.scanning=space.location({h:0,v:0,z:2});
 assert.throws(()=>parseMessageValue(s));
});
Deno.test('city settings accept the growth switch, written only as false, and the city road switch, written only as true',()=>{
 const s=structuredClone(literal) as Snapshot;
 assert.equal(s.mixed!.city!.settings.growthEnabled,undefined);
 assert.equal(s.mixed!.city!.settings.cityRoads,undefined);
 s.mixed!.city!.settings.growthEnabled=false;s.mixed!.city!.settings.cityRoads=true;s.mixed!.city!.settings.balancedGrowth=true;
 assert.doesNotThrow(()=>parseMessageValue(s));
});
Deno.test('city malformed definitions, cells, producer provenance, handles, buffers, plans, fences and bounds reject before publication',()=>{
 const mutations:((s:Snapshot)=>void)[]=[
 s=>s.mixed!.city!.structures[0].definition.contributionId='missing',s=>s.mixed!.city!.structures[0].subsidiary=null,
 s=>s.mixed!.city!.structures[3].construction[0].callback!.handlerId='wrong',s=>s.mixed!.city!.structures[3].construction[0].cell.state=4,
 s=>s.mixed!.city!.structures[3].construction[0].offset.z=1,s=>s.mixed!.city!.structures[3].caller='unknown' as never,
 s=>s.mixed!.city!.heat.q.pop(),s=>s.mixed!.city!.heat.rho[0]=-1,s=>s.mixed!.city!.settings.maximumPricePower=0,
 s=>(s.mixed!.city!.settings as unknown as {growthEnabled:string}).growthEnabled='no',
 s=>(s.mixed!.city!.settings as unknown as {cityRoads:string}).cityRoads='yes',
  s=>(s.mixed!.city!.settings as unknown as {balancedGrowth:number}).balancedGrowth=1,
 s=>s.mixed!.city!.producers[0].ownerId='20',s=>s.mixed!.stationGraph!.listeners[0].provider!.input='controlled',
 s=>s.mixed!.stationGraph!.listeners[0].provider!.input='city-ground',s=>s.mixed!.stationGraph!.listeners[0].provider!.population.base++,
 s=>s.mixed!.city!.plans[0].stationId='999',s=>s.mixed!.city!.plans[0].selected!.finalPrice='0',
 s=>s.mixed!.city!.fences[0].hostOwnerId='999',s=>s.mixed!.city!.properties[0].id='1',
 s=>s.entities!.find(e=>e.id==='20')!.footprint[0].transparent=true,s=>s.mixed!.queue!.pending.pop(),
 s=>(s.mixed!.city as unknown as {extra:number}).extra=1,s=>delete (s.mixed!.city as unknown as {heat?:unknown}).heat,
 s=>s.mixed!.city!.properties=Array(8193).fill(s.mixed!.city!.properties[0]),s=>delete s.mixed!.city,
 ];
 for(const mutate of mutations){const s=structuredClone(literal) as Snapshot;mutate(s);assert.throws(()=>parseMessageValue(s));}
});
Deno.test('city validation checks every owner kind against voxels and restricts producers to structures and ground',()=>{
 const read=snapshot(),m=read.mixed!,c=m.city!;
 const voxel=(railway as Snapshot).mixed!.voxels[0];
 assert(validCity({...read,mixed:{...m,voxels:[voxel]}}));
 for(const owners of [c.structures,c.properties,c.ground,c.fenceHosts]){
  const ownerId=owners.at(-1)!.id;
  assert(!validCity({...read,mixed:{...m,voxels:[voxel,{...voxel,ownerId}]}}));
 }
 for(const ownerId of [c.properties[0].id,c.fenceHosts[0].id,'999']){
  const producers=[...c.producers,{...c.producers[0],ownerId}];
  assert(!validCity({...read,mixed:{...m,city:{...c,producers}}}));
 }
});
Deno.test('city successors match owners by ID and kind across reorderings and revisions',()=>{
 const {city,nextEntityId}=snapshot().mixed!,before=immutable(city!);
 const after=structuredClone(before);
 after.structures.reverse();after.producers.reverse();
 assert(validCitySuccessor(before,after,nextEntityId));
 const changedKind={...after,properties:after.fenceHosts,fenceHosts:after.properties};
 assert(!validCitySuccessor(before,changedKind,nextEntityId));
 const owner=after.structures.find(s=>s.id===before.structures[0].id)!;
 owner.revision='0';
 assert(!validCitySuccessor(before,after,nextEntityId));
 owner.revision='3';
 assert(validCitySuccessor(before,after,nextEntityId));
 owner.definition.recipeId='different';
 assert(!validCitySuccessor(before,after,nextEntityId));
});
Deno.test('city successors check producers and ordered fences even for retained owners',()=>{
 const {city,nextEntityId}=snapshot().mixed!;
 city!.fences.push({...city!.fences[0],side:1});
 const before=immutable(city!);
 const reordered={...before,fences:[...before.fences].reverse()};
 assert(!validCitySuccessor(before,reordered,nextEntityId));
 assert(validCitySuccessor(before,{...reordered,fenceHosts:[{...before.fenceHosts[0],revision:'1'}]},nextEntityId));
 const [producer,...rest]=before.producers;
 const removed={...before,producers:rest};
 assert(!validCitySuccessor(before,removed,nextEntityId));
 const revised={...removed,structures:before.structures.map(s=>s.id===producer.ownerId?{...s,revision:'2'}:s)};
 assert(validCitySuccessor(before,revised,nextEntityId));
 revised.producers.push({...producer,initialHeight:producer.initialHeight+1});
 assert(!validCitySuccessor(before,revised,nextEntityId));
});
Deno.test('city coherent removal delta cancels callbacks and owners once, preserves cached samples and rejects stale or malformed successors',()=>{
 const before=immutable(snapshot()),d=parseMessageValue(removal) as Delta,next=applyDelta(before,d);assert(next);
 assert(!next.mixed!.city!.structures.some(s=>s.id==='20'));assert(!next.entities!.some(e=>e.id==='20'));assert(!next.mixed!.queue!.pending.some(a=>a.handlerId.startsWith('city/construction/20/')));
 assert.deepEqual(next.mixed!.city!.landCache,before.mixed!.city!.landCache);assert.equal(applyDelta(next,d),undefined);
 for(const mutate of [
 (d:Delta)=>d.removed.entityIds=[],(d:Delta)=>d.mixed!.city!.structures=structuredClone(literal.mixed.city.structures) as never,
 (d:Delta)=>{d.mixed!.city!.properties[0].revision='1';d.mixed!.city!.properties[0].location.x++;},
 (d:Delta)=>d.mixed!.city!.structures[0].caller='automated',
 ]){const bad=structuredClone(d);mutate(bad);assert.equal(applyDelta(before,bad),undefined);}
});
Deno.test('city previews are read-only and drafts tolerate simulation progress and expire on age, epoch, content or owner revision',()=>{
 const read=immutable(snapshot()),q=cityQuery(read,'20')!;assert(currentCityDraft(read,q));
 assert(currentCityDraft({...read,revision:String(BigInt(read.revision)+1n),tick:String(BigInt(read.tick)+720n)},q));
 const p={query:q,canCancel:true,reason:null,cost:'0',structure:read.mixed!.city!.structures.find(s=>s.id==='20')!};assert.deepEqual(parseCityPreview(p),p);
 for(const mutate of [(s:Snapshot)=>s.tick=String(BigInt(s.tick)+721n),(s:Snapshot)=>s.worldEpoch='2',(s:Snapshot)=>s.contentVersion='unknown',(s:Snapshot)=>s.mixed!.city!.structures[3].revision='1']){
  const s=structuredClone(read) as Snapshot;mutate(s);assert(!currentCityDraft(s,q));
 }
 assert.throws(()=>parseCityPreview({...p,cost:'1'}));assert.throws(()=>parseCityPreview({...p,query:{...q,ownerId:'10'}}));assert.equal(cityQuery(read,'999'),undefined);
});
Deno.test('bounded city chunks publish only the complete checksum-validated owner and listener graph',async()=>{
 const s=snapshot(),message={...s,terrain:undefined,entities:save.spatial.entities};
 const data=new TextEncoder().encode(JSON.stringify({message,packedTerrain:save.packedTerrain})+' '.repeat(stateChunkBytes));
 const sha256=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',data)),n=>n.toString(16).padStart(2,'0')).join('');
 const assembler=new StateAssembler();let result;
 for(let offset=0;offset<data.length;offset+=stateChunkBytes){const chunk:StateChunk={type:'stateChunk',transferId:'c'.repeat(32),worldEpoch:s.worldEpoch,revision:s.revision,
  index:offset/stateChunkBytes,count:Math.ceil(data.length/stateChunkBytes),totalBytes:data.length,sha256,data:btoa(String.fromCharCode(...data.slice(offset,offset+stateChunkBytes)))};
  result=await assembler.accept(chunk);if(offset+stateChunkBytes<data.length)assert.equal(result,undefined);
 }
 assert.deepEqual(result,s);
});

Deno.test('coalesced city publications accept advanced owner revisions and newly created then revised owners without permitting allocator reuse',()=>{
 const before=immutable(snapshot()),d=structuredClone(removal) as Delta;
 d.revision=String(BigInt(before.revision)+8n);d.mixed!.geometryRevision=d.revision;
 const host=d.mixed!.city!.fenceHosts[0];host.revision='3';d.mixed!.city!.fences[0].side=1;
 d.entities=[{...structuredClone(literal.entities.find(e=>e.id===host.id)!),revision:'3'}] as Delta['entities'];
 const original=d.mixed!.city!.properties[0],created={...structuredClone(original),id:'21',revision:'3',location:{x:24,y:22,z:2}};
 d.mixed!.city!.properties.push(created);d.mixed!.nextEntityId='22';
 d.entities!.push({...structuredClone(literal.entities.find(e=>e.id===original.id)!),id:created.id,revision:created.revision,anchor:created.location});
 const next=applyDelta(before,parseMessageValue(d) as Delta);assert(next);assert.equal(next.mixed!.city!.properties.at(-1)!.revision,'3');
 const reused=structuredClone(d);reused.mixed!.city!.properties.at(-1)!.id='19';reused.entities!.at(-1)!.id='19';assert.equal(applyDelta(before,reused),undefined);
});
Deno.test('live heat publication retains exact Single diffusion, both buffers and repeated timer cookies',async()=>{
 const before=JSON.parse(await Deno.readTextFile(new URL('./fixtures/city-heat-v16.json',import.meta.url)));
 const after=parseMessageValue(JSON.parse(await Deno.readTextFile(new URL('./fixtures/city-heat-v16.json.snapshot.json',import.meta.url)))) as Snapshot;
 const heat=after.mixed!.city!.heat,index=(h:number,v:number)=>h*(heat.verticalSize+2)+v;
 // Save 16 stores heat compactly; snapshots keep number arrays.
 const saved=before.mixed.city.heat,cells=(saved.horizontalSize+2)*(saved.verticalSize+2);
 const savedQ=decodeSavedHeat(saved.q,cells),savedBack=decodeSavedHeat(saved.back,cells,savedQ),savedRho=decodeSavedHeat(saved.rho,cells);
 assert.equal(savedQ[index(2,2)],10);assert.equal(savedBack[index(2,2)],0);assert.equal(savedRho[index(1,1)],Math.fround(0.8));
 assert.equal(heat.back[index(2,2)],savedQ[index(2,2)]); // diffusion moved q into back
 assert.equal(heat.q[index(2,2)],3.7559996); // server round-trip Single representation
 assert.equal(heat.back[index(2,2)],10);
 assert.equal(after.mixed!.city!.heatCallback!.registration,before.mixed.city.heatCallback.registration);
 assert.equal(BigInt(after.mixed!.city!.heatCallback!.dueMinute)-BigInt(before.mixed.city.heatCallback.dueMinute),600n);
 const bad=structuredClone(after);bad.mixed!.city!.heat.q[index(2,2)]=Infinity;assert.throws(()=>parseMessageValue(bad));
});

Deno.test('natural fixed building completion publishes fresh owner, actual population, both station directions and its timer atomically',async()=>{
 const read=async(name:string)=>JSON.parse(await Deno.readTextFile(new URL('./fixtures/fixed-city-v16.json'+name,import.meta.url)));
 const saved=await read(''),after=parseMessageValue(await read('.snapshot.json')) as Snapshot;
 const delta=parseMessageValue(await read('.delta.json')) as Delta;
 const before=immutable(parseMessageValue(await read('.before.json')) as Snapshot);
 const applied=applyDelta(before,delta);assert(applied);assert.deepEqual(JSON.parse(JSON.stringify(applied)),after);
 assert.equal(applyDelta(applied,delta),undefined);
 const partial=structuredClone(delta);partial.mixed!.stationGraph!.listeners[0].providerId=saved.mixed.city.structures[0].id;
 assert.equal(applyDelta(before,partial),undefined);
 const site=saved.mixed.city.structures[0],owner=after.mixed!.city!.structures[0];
 assert.equal(site.construction.length,1);assert.equal(site.construction[0].cell.state,3);
 assert.equal(saved.mixed.stationGraph.listeners.length,0);assert.equal(saved.mixed.city.producers.length,0);
 assert.notEqual(owner.id,site.id);assert.deepEqual(owner.construction,[]);assert.equal(owner.owned,true);
 assert.equal(owner.subsidiary!.totalLandValue,'30');
 const listener=after.mixed!.stationGraph!.listeners[0];
 assert.equal(listener.providerId,owner.id);assert.equal(listener.provider!.input,'city-fixed');
 assert.equal(listener.provider!.population.kind,'ResidentialPopulation');assert.equal(listener.provider!.population.base,10);
 assert.equal(listener.provider!.landValue,30);assert.equal(listener.provider!.xySize,1);assert.equal(listener.provider!.zSize,1);
 assert.deepEqual(listener.stations,['1']);assert.deepEqual(after.mixed!.stationGraph!.listenerMemberships[0].providers,[owner.id]);
 assert(delta.removed.entityIds.includes(site.id));assert(delta.entities!.some(e=>e.id===owner.id));
 assert(after.mixed!.queue!.pending.some(a=>a.handlerId===`city/subsidiary/${owner.id}`));
 assert(!after.mixed!.queue!.pending.some(a=>a.handlerId.startsWith(`city/construction/${site.id}/`)));
 const bad=structuredClone(after);bad.mixed!.city!.producers=[];assert.throws(()=>parseMessageValue(bad));
 const stale=structuredClone(after);stale.mixed!.stationGraph!.listeners[0].providerId=site.id;assert.throws(()=>parseMessageValue(stale));
});

Deno.test('compact live mixed state reconstructs city and queue removals atomically on the exact predecessor', () => {
 const canonical=structuredClone(literal) as Snapshot;
 const {accounts,city,...base}=canonical.mixed!;
 const {heat: _heat,...liveCity}=city!;
 const {mixed: _mixed,...header}=canonical;
 const read=immutable(snapshotRead(parseMessageValue({
  ...header,liveMixed:{...base,city:liveCity,journalCursor:String(accounts.transactions.length),
   bankruptcyIncrement:accounts.bankruptcyIncrement,rescues:[]},
 }) as Snapshot));
 const legacy=structuredClone(removal) as Delta;
 const {mixed: target,...delta}=legacy;
 const patch:NonNullable<Delta['mixedPatch']>={
  geometryRevision:target!.geometryRevision,nextEntityId:target!.nextEntityId,journalCursor:String(accounts.transactions.length),
  bankruptcyIncrement:accounts.bankruptcyIncrement,
  city:{changes:{structures:{remove:city!.structures.filter(before=>!target!.city!.structures.some(after=>after.id===before.id)).map(row=>row.id)}}},
  queue:{changes:{nextOrder:target!.queue!.nextOrder,pending:{
   remove:base.queue!.pending.filter(before=>!target!.queue!.pending.some(after=>after.handlerId===before.handlerId)).map(row=>row.handlerId),
  }}},
 };
 const message={...delta,mixedPatch:patch};
 const after=applyDelta(read,parseMessageValue(message) as Delta);
 assert(after);
 const {accounts: journal,city: successorCity,...sections}=target!;
 const {heat: _successorHeat,...expectedCity}=successorCity!;
 assert.deepEqual(after.mixed,{...sections,city:expectedCity,journalCursor:String(journal.transactions.length),
  bankruptcyIncrement:journal.bankruptcyIncrement,rescues:[]});
 assert.equal(after.mixed!.voxels,read.mixed!.voxels);
 assert.equal(after.mixed!.stationGraph,read.mixed!.stationGraph);
 assert.equal(after.mixed!.city!.properties,read.mixed!.city!.properties);

 for(const mutate of [
  (value:Delta)=>{value.baseRevision='0';},
  (value:Delta)=>{value.worldEpoch='999';},
  (value:Delta)=>{delete value.mixedPatch;},
  (value:Delta)=>{value.cash='1';},
  (value:Delta)=>{value.mixedPatch!.city={changes:{structures:{remove:['999']}}};},
  (value:Delta)=>{value.mixedPatch!.city={changes:{structures:{remove:['20','20']}}};},
  (value:Delta)=>{value.mixedPatch!.city={changes:{structures:{order:['20']}}};},
  (value:Delta)=>{delete value.mixedPatch!.queue;},
 ]) {
  const invalid=structuredClone(message);
  mutate(invalid);
  assert.equal(applyDelta(read,invalid),undefined);
 }
});
