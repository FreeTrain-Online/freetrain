import { bundledProfilesData } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import Ajv from 'ajv';
import {applyDelta,immutable,parseMessage,parseMessageValue,parseFleetDeploymentPreview} from '../src/lib/protocol.ts';
import {StateAssembler,stateChunkBytes} from '../src/lib/state-transfer.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import type {Snapshot,Delta,StateChunk} from '../src/generated/contracts.ts';
import {fleetRecoveryReason} from '../src/lib/fleet-recovery.ts';
const root=new URL('../../prototype/protocol/',import.meta.url);
const json=async(path:string)=>JSON.parse(await Deno.readTextFile(new URL(path,root)));
const scene=async()=>parseMessageValue(await json('fixtures/snapshot-fleet.json')) as Snapshot;
Deno.test('reversal preview accepts Inside and fully Outside consists while preserving placement and withdrawal guards',()=>{
 const p={query:{expectedWorldEpoch:'1',expectedRevision:'1',expectedMinute:'1',expectedContentVersion:'mixed-railway-content-1',trainId:'1',action:'reverse',tail:null,reverse:false},legal:true,reason:null,isReversed:true,
  cars:[{carId:'2',location:{x:24,y:20,z:2},heading:4}]};
 assert.deepEqual(parseFleetDeploymentPreview(p),p);p.cars=[];assert.deepEqual(parseFleetDeploymentPreview(p),p);
 p.query.action='place';assert.throws(()=>parseFleetDeploymentPreview(p));p.query.action='withdraw';assert.deepEqual(parseFleetDeploymentPreview(p),p);
 p.cars=[{carId:'2',location:{x:24,y:20,z:2},heading:4}];assert.throws(()=>parseFleetDeploymentPreview(p));
 p.query.action='reverse';p.cars.push(structuredClone(p.cars[0]));assert.throws(()=>parseFleetDeploymentPreview(p));
});
Deno.test('recovery feedback distinguishes missing reciprocal rail, foreign and own occupancy without changing a snapshot',async()=>{
 const read=await scene();read.map={...read.map,width:64,height:64,levels:8};
 const t=read.mixed!.fleet!.trains[0];t.state='emergencystopping';
 t.cars[0].state={kind:'inside',location:{x:24,y:20,z:2},heading:0,countdown:null};
 const v=read.mixed!.voxels[0];v.position={x:24,y:20,z:2};
 v.traffic!.rail={...v.traffic!.rail!,pattern:10,definition:{packId:'exav-stable-bundled',contributionId:'system:pattern/10',recipeId:'system:pattern/10'}};
 read.mixed!.voxels=[v];assert.equal(fleetRecoveryReason(read,t),'fleetMissingTrack');
 const next=structuredClone(v);next.position={x:24,y:19,z:2};read.mixed!.voxels.push(next);
 assert.equal(fleetRecoveryReason(read,t),'fleetOccupiedTrack'); // own car also blocks
 next.traffic!.car!.trainId='999';assert.equal(fleetRecoveryReason(read,t),'fleetOccupiedTrack');
 next.traffic!.rail!.pattern=4;assert.equal(fleetRecoveryReason(read,t),'fleetMissingTrack');
 next.traffic!.rail!.pattern=10;next.traffic!.car=null;
 const before=JSON.stringify(read);assert.equal(fleetRecoveryReason(read,t),'fleetRetry');assert.equal(JSON.stringify(read),before);
 t.state='moving';assert.equal(fleetRecoveryReason(read,t),undefined);
});
Deno.test('source deployment and withdrawal deltas publish exact occupancy, native initial delay and retained inventory to two peers',async()=>{
 let one=immutable(await scene()),two=immutable(await scene());const source=one;
 for(const action of ['placement','withdrawal']){
  const delta=parseMessageValue(await json(`fixtures/delta-fleet-${action}.json`)) as Delta;
  const a=applyDelta(one,delta),b=applyDelta(two,structuredClone(delta));assert(a&&b);assert.deepEqual(a,b);
  const train=a.mixed!.fleet!.trains[1];assert.equal(train.id,'20');assert.equal(a.cash,source.cash);
  assert.deepEqual(a.mixed!.fleet!.groups,source.mixed!.fleet!.groups);assert.deepEqual(a.mixed!.accounts,source.mixed!.accounts);
  assert.deepEqual(a.mixed!.voxels[2].traffic!.rail,source.mixed!.voxels[2].traffic!.rail);
  assert.equal(a.entities!.find(e=>e.id==='9')!.revision,action==='placement'?'1':'2');
  if(action==='placement'){
   assert.equal(train.state,'moving');assert.deepEqual(train.cars[0].state,{kind:'inside',location:{x:3,y:2,z:2},heading:0,countdown:null});
   assert.equal(a.mixed!.queue!.pending[1].dueMinute,'130083');assert.equal(a.mixed!.voxels[2].traffic!.car!.carId,'21');
   for(const change of [(d:Delta)=>d.mixed!.queue!.pending.pop(),(d:Delta)=>d.mixed!.voxels[2].traffic!.car=null,
    (d:Delta)=>d.mixed!.fleet!.trains[1].cars[0].state.heading=2]){
    const bad=structuredClone(delta);change(bad);assert.equal(applyDelta(one,bad),undefined);
   }
  }else{
   assert.equal(train.state,'unplaced');assert.equal(train.cars[0].state.location,null);assert.equal(a.mixed!.voxels[2].traffic!.car,null);
   assert.deepEqual(a.mixed!.queue!.pending,source.mixed!.queue!.pending);assert.equal(a.mixed!.queue!.nextOrder,'9007199254740995');
  }
  one=a;two=b;
 }
 assert.equal(source.mixed!.fleet!.trains[1].state,'unplaced');assert.equal(source.mixed!.queue!.nextOrder,'9007199254740994');
});
Deno.test('source rr.dir1 on a curve without an opposite port survives decoding while impossible normal and special headings reject',async()=>{
 const source=await scene(),rail=source.mixed!.voxels[0].traffic!.rail!,car=source.mixed!.fleet!.trains[0].cars[0];
 rail.pattern=11;rail.definition={packId:rail.definition.packId,contributionId:'system:pattern/11',recipeId:'system:pattern/11'};
 car.state.heading=0;assert.equal((parseMessage(JSON.stringify(source)) as Snapshot).mixed!.fleet!.trains[0].cars[0].state.heading,0);
 car.state.heading=2;assert.throws(()=>parseMessage(JSON.stringify(source)));
 // The literal tunnel has N/S ports: a special-purpose guide cannot turn an eighth.
 const special=await json('fixtures/delta-fleet-placement.json') as Delta;
 const placed=applyDelta(immutable(await scene()),special);assert(placed);
 const bad=structuredClone(placed) as Snapshot;bad.mixed!.fleet!.trains[1].cars[0].state.heading=1;
 assert.throws(()=>parseMessage(JSON.stringify(bad)));
});
Deno.test('source-priced sale delta removes reversed Inside/Outside stock and books revenue coherently for two peers',async()=>{
 const one=immutable(await scene()),two=immutable(await scene());
 const delta=parseMessageValue(await json('fixtures/delta-fleet-sale.json')) as Delta;
 const a=applyDelta(one,delta),b=applyDelta(two,structuredClone(delta));assert(a&&b);assert.deepEqual(a,b);
 assert.equal(a.cash,'7050000000');assert.equal(a.mixed!.accounts.transactions.at(-1)!.revenue,'50000000');
 assert.equal(a.mixed!.accounts.transactions.at(-1)!.expenditure,'0');
 assert.deepEqual(a.mixed!.fleet!.trains.map(t=>t.id),['20']);assert.deepEqual(a.mixed!.fleet!.groups[1].members,[]);
 assert.equal(a.mixed!.fleet!.controllers.length,one.mixed!.fleet!.controllers.length);
 assert.equal(a.mixed!.voxels[0].traffic!.car,null);assert.deepEqual(a.mixed!.queue!.pending,[]);
 assert.equal(a.mixed!.nextEntityId,one.mixed!.nextEntityId);assert.equal(a.entities!.find(e=>e.id==='7')!.revision,'1');
 assert.equal(one.cash,'7000000000');assert.equal(one.mixed!.fleet!.trains.length,2);
 const bad:((d:Delta)=>void)[]=[
  d=>d.mixed!.accounts.transactions.at(-1)!.revenue='50000001',
  d=>d.mixed!.accounts.transactions.at(-1)!.expenditure='1',
  d=>d.mixed!.accounts.transactions.at(-1)!.revenue='-1',
  d=>d.mixed!.accounts.transactions.at(-1)!.revenue='9223372036854775808',
  d=>d.mixed!.accounts.transactions[0].revenue='1',
  d=>d.mixed!.queue=structuredClone(one.mixed!.queue),
  d=>d.mixed!.fleet!.groups[1].members=['17'],
 ];
 for(const change of bad){const d=structuredClone(delta);change(d);assert.equal(applyDelta(one,d),undefined);}
 // Exact Int64 revenue and cash arithmetic beyond the JS safe integer boundary.
 const read=structuredClone(a) as Snapshot;read.mixed!.accounts.initialCash='9007199254740993';
 read.mixed!.accounts.transactions=[{...read.mixed!.accounts.transactions.at(-1)!,sequence:'1',revenue:'9007199254740993',cashAfter:'18014398509481986'}];
 read.cash='18014398509481986';assert.equal((parseMessage(JSON.stringify(read)) as Snapshot).cash,read.cash);
 read.mixed!.accounts.transactions[0].revenue='9223372036854775807';
 assert.throws(()=>parseMessage(JSON.stringify(read)));
 const save=await json('saves/fleet-v15.json');save.mixed=structuredClone(a.mixed);save.spatial.entities=read.entities!.filter(e=>BigInt(e.id)>=7n);
 save.revision=a.revision;save.clock.pending=[];
 const validate=new Ajv({strict:true}).compile(await json('save-v15.schema.json'));
 assert(validate(save),JSON.stringify(validate.errors));
});
Deno.test('literal Save10 fleet preserves reversed stock, shared controllers, absent harbor locations and exact queue integers',async()=>{
 const read=await scene(),f=read.mixed!.fleet!,q=read.mixed!.queue!;
 assert.equal(read.mixed!.nextEntityId,'9007199254741003');assert.equal(q.pending[0].registration,'9007199254740993');
 assert.deepEqual(f.trains[0].cars.map(c=>c.id),['19','18']);assert.equal(f.trains[1].purchaseMinute,null);
 assert.deepEqual(f.groups[0].members,['20','16']);assert.equal(f.controllers[3].harbors[0].location.x,-123);
 const schema=await json('save-v15.schema.json'),save=await json('saves/fleet-v15.json');
 const validate=new Ajv({strict:true}).compile(schema);assert(validate(save),JSON.stringify(validate.errors));
 assert.equal(validate({...save,saveVersion:8}),false);
 assert.throws(()=>parseMessage(JSON.stringify({...read,mixed:{...read.mixed,queue:{...q,nextOrder:9007199254740994}}})));
});
Deno.test('complete fleet delta removes inventory and unused controllers coherently for two immutable peers',async()=>{
 const one=immutable(await scene()),two=immutable(await scene()),delta=parseMessageValue(await json('fixtures/delta-fleet.json')) as Delta;
 const a=applyDelta(one,delta),b=applyDelta(two,structuredClone(delta));assert(a&&b);assert.deepEqual(a,b);
 assert.equal(a.mixed!.fleet!.trains.length,1);assert.equal(a.mixed!.fleet!.controllers.length,3);
 assert.deepEqual(a.mixed!.fleet!.groups[0].members,['16']);assert.equal(a.mixed!.fleet!.trains[0].name,'Renamed');
 assert.equal(a.mixed!.queue!.pending[0].dueMinute,'130084');assert.equal(one.mixed!.fleet!.trains.length,2);
 assert(Object.isFrozen(a.mixed!.fleet!.trains[0].cars));
});
Deno.test('fleet graph, original cars, exact provider identities, reserved signal ownership and queues fail before exposure',async()=>{
 const source=await scene();const mutations:((s:Snapshot)=>void)[]=[
 s=>s.mixed!.fleet!.trains[0].controllerId='999',s=>s.mixed!.fleet!.groups[1].parentId='16',
 s=>s.mixed!.fleet!.groups[0].members.reverse(), // order is legal; covered separately below
 s=>s.mixed!.fleet!.trains[0].cars[0].originalIndex=0,
 s=>s.mixed!.fleet!.trains[0].definition.version='999',s=>s.mixed!.fleet!.controllers[3].provider!.contributionId='unknown',
 s=>s.mixed!.fleet!.trains[0].cars[0].state.countdown=10,s=>s.mixed!.voxels[0].traffic!.car!.carId='18',
 s=>s.mixed!.fleet!.trains[0].purchaseMinute='130082',s=>s.mixed!.fleet!.trains[0].passengers=2147483647,
 s=>s.mixed!.fleet!.trains[0].cars[1].state.countdown=101,
 s=>s.mixed!.fleet!.trains[0].cars[1].state.location={x:1,y:0,z:2147483647},
 s=>s.mixed!.voxels[3].traffic!.rail!.controllerId='15',s=>s.mixed!.fleet!.controllers[3].harbors.push(s.mixed!.fleet!.controllers[3].harbors[0]),
 s=>s.mixed!.queue!.pending[0].dueMinute=s.tick,s=>s.mixed!.queue!.pending.push(s.mixed!.queue!.pending[0]),
 s=>s.mixed!.queue!.pending[0].handlerId='train/20',s=>s.mixed!.queue!.pending[0].interval='1',s=>delete s.mixed!.queue,
 ];
 for(const [i,mutate] of mutations.entries()){
  const s=structuredClone(source);mutate(s);
  if(i===2){assert.deepEqual((parseMessage(JSON.stringify(s)) as Snapshot).mixed!.fleet!.groups[0].members,['16','20']);continue;}
  assert.throws(()=>parseMessage(JSON.stringify(s)),undefined,`mutation ${i}`);
 }
});
Deno.test('delta revisions, car ownership, built-ins and allocator high-water reject without mutating peers',async()=>{
 const before=immutable(await scene()),original=await json('fixtures/delta-fleet.json') as Delta;
 const mutations:((d:Delta)=>void)[]=[
 d=>d.mixed!.fleet!.trains[0].revision='0',d=>d.mixed!.fleet!.groups[0].revision='0',d=>d.mixed!.geometryRevision='5',
 d=>d.mixed!.fleet!.trains[0].cars[0].revision='-1',d=>d.mixed!.fleet!.trains[0].cars[0].definition.recipeId='unknown',
 d=>d.mixed!.fleet!.controllers[0].id='22',d=>d.mixed!.fleet!.groups[1].id='22',d=>d.mixed!.nextEntityId='22',
 d=>d.mixed!.queue!.nextOrder='9007199254740993',
 ];
 for(const mutate of mutations){const d=structuredClone(original);mutate(d);assert.equal(applyDelta(before,d),undefined);}
 assert.equal(before.mixed!.fleet!.trains[0].name,'共有列車');
});
Deno.test('queue-only callback successor is coherent without a geometry revision and cannot disappear in scalar publication',async()=>{
 const before=immutable(await scene()),d=await json('fixtures/delta-fleet.json') as Delta;
 d.mixed={...structuredClone(before.mixed!),queue:d.mixed!.queue};
 const next=applyDelta(before,d);assert(next);assert.equal(next.mixed!.geometryRevision,'5');assert.equal(next.mixed!.queue!.pending[0].dueMinute,'130084');
 const missing=structuredClone(d);missing.mixed!.queue!.pending=[];assert.equal(applyDelta(before,missing),undefined);
 const expired=structuredClone(d);expired.mixed=structuredClone(before.mixed!);assert.equal(applyDelta(before,expired),undefined);
 const rewind=structuredClone(d);rewind.tick='130080';assert.equal(applyDelta(before,rewind),undefined);
});
Deno.test('out-of-order fleet chunks publish only the complete validated header to two peers',async()=>{
 const snapshot=await scene(),save=await json('saves/fleet-v15.json');
 const bytes=new TextEncoder().encode(JSON.stringify({message:{...snapshot,terrain:undefined,entities:save.spatial.entities},packedTerrain:save.packedTerrain})+' '.repeat(2*stateChunkBytes));
 const sha256=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),n=>n.toString(16).padStart(2,'0')).join('');
 const chunks:StateChunk[]=[];
 for(let offset=0;offset<bytes.length;offset+=stateChunkBytes)chunks.push({type:'stateChunk',transferId:'c'.repeat(32),worldEpoch:'1',revision:snapshot.revision,index:chunks.length,count:Math.ceil(bytes.length/stateChunkBytes),totalBytes:bytes.length,sha256,data:btoa(String.fromCharCode(...bytes.slice(offset,offset+stateChunkBytes)))});
 for(const peer of [new StateAssembler(),new StateAssembler()]){
  let result;for(const c of [chunks[1],chunks[0],...chunks.slice(2)]){result=await peer.accept(c);if(c!==chunks.at(-1))assert.equal(result,undefined);}
  assert.deepEqual(result,snapshot);
 }
});
Deno.test('protocol6 peers reject under protocol8 even with otherwise exact identity',async()=>{
 const s=await scene();assert.throws(()=>parseMessage(JSON.stringify({type:'sessionOffer',protocolVersion:6,contentVersion:s.contentVersion,ruleset:s.ruleset,requiredPacks:s.requiredPacks,worldEpoch:'1',serverIncarnation:'old',sessionId:'shared',participantId:'owner',role:'owner'})));
});

Deno.test('effective controller follows explicit delegation and preserves null/root fallback for unavailable-control diagnostics',async()=>{
 const {effectiveFleetController}=await import('../src/lib/fleet-state.ts');
 const fleet=(await scene()).mixed!.fleet!,train=fleet.trains[0],simple=fleet.controllers.find(c=>c.kind==='simple')!;
 const delegation=fleet.controllers.find(c=>c.kind==='delegation')!,timetable=fleet.controllers.find(c=>c.kind==='timetable')!;
 train.controllerId=timetable.id;assert.equal(effectiveFleetController(fleet,train.id)?.id,timetable.id);
 train.controllerId=null;assert.equal(effectiveFleetController(fleet,train.id)?.id,simple.id);
 train.controllerId=delegation.id;
 const group=fleet.groups.find(g=>g.id===train.groupId)!;group.controllerId=timetable.id;
 assert.equal(effectiveFleetController(fleet,train.id)?.id,timetable.id);
 group.controllerId=delegation.id;const root=fleet.groups.find(g=>g.id===fleet.rootGroupId)!;root.controllerId=delegation.id;
 assert.equal(effectiveFleetController(fleet,train.id)?.id,simple.id);
 assert.equal(effectiveFleetController(fleet,'missing'),undefined);
});

Deno.test('coalesced fleet revisions accept multiple committed updates while rejecting rewind and unversioned changes',async()=>{
 const before=immutable(await scene()),delta=await json('fixtures/delta-fleet.json') as Delta;
 const train=delta.mixed!.fleet!.trains[0];
 train.revision=String(BigInt(before.mixed!.fleet!.trains[0].revision)+3n);
 train.cars[0].revision=String(BigInt(before.mixed!.fleet!.trains[0].cars[0].revision)+3n);
 const next=applyDelta(before,parseMessageValue(delta) as Delta);assert(next);
 assert.equal(next.mixed!.fleet!.trains[0].revision,train.revision);
 const rewind=structuredClone(delta);rewind.mixed!.fleet!.trains[0].revision=String(BigInt(before.mixed!.fleet!.trains[0].revision)-1n);
 assert.equal(applyDelta(before,rewind),undefined);
 const unversioned=structuredClone(delta);unversioned.mixed!.fleet!.trains[0].revision=before.mixed!.fleet!.trains[0].revision;
 assert.equal(applyDelta(before,unversioned),undefined);
});

Deno.test('live fleet updates reuse certified static terrain and retain the same result as full validation',async()=>{
 const source=await json('fixtures/snapshot-fleet.json') as Snapshot;
 let reads=0;
 source.terrain!.cells=new Proxy(source.terrain!.cells,{get(target,key,receiver){
  if(typeof key==='string'&&/^\d+$/.test(key))reads++;
  return Reflect.get(target,key,receiver);
 }});
 const before=immutable(parseMessageValue(source) as Snapshot);
 const d=parseMessageValue(await json('fixtures/delta-fleet.json')) as Delta;
 const clock={...structuredClone(d),tick:before.tick,mixed:JSON.parse(JSON.stringify(before.mixed))};
 const clockRead=applyDelta(before,clock);assert(clockRead);
 reads=0;assert(validSnapshot(clockRead as Snapshot));assert.equal(reads,0);
 reads=0;const next=applyDelta(before,d);assert(next);assert.equal(reads,0);
 assert.equal(next.terrain!.cells,before.terrain!.cells);
 assert.equal(validSnapshot(JSON.parse(JSON.stringify(next))),true);
 const subsequent={...structuredClone(d),baseRevision:next.revision,revision:String(BigInt(next.revision)+1n),mixed:JSON.parse(JSON.stringify(next.mixed))};
 subsequent.mixed.fleet.trains[0].revision=String(BigInt(subsequent.mixed.fleet.trains[0].revision)+1n);
 subsequent.mixed.fleet.trains[0].name='Second confirmed name';
 subsequent.mixed.geometryRevision=String(BigInt(subsequent.mixed.geometryRevision)+1n);
 reads=0;assert(applyDelta(next,subsequent));assert.equal(reads,0);
 // Static corruption must fall back to full validation and still fail closed.
 for(const mutate of [(x:Delta)=>x.mixed!.voxels[0].traffic!.rail!.pattern=59,
  (x:Delta)=>x.terrain!.waterLevel=6,
  (x:Delta)=>x.mixed!.fleet!.trains[0].cars[0].state.location!.x=2,
  (x:Delta)=>x.mixed!.accounts.transactions[0].cashAfter='1',
  (x:Delta)=>x.mixed!.queue!.pending=[]]){
  const bad=structuredClone(d);mutate(bad);assert.equal(applyDelta(before,bad),undefined);
 }
});
Deno.test('Outside recovery feedback uses first connected return in source order even with a free alternate',async()=>{
 const read=await scene();const train=read.mixed!.fleet!.trains[0];train.state='emergencystopping';
 train.cars[0].state={kind:'outside',location:{x:40,y:20,z:2},heading:2,countdown:0};
 const sample=structuredClone(read.mixed!.voxels[0]);sample.traffic!.rail!.pattern=4;
 sample.position={x:40,y:19,z:2};read.mixed!.voxels=[sample];
 const alternate=structuredClone(sample);alternate.position.y=21;alternate.traffic!.car=null;read.mixed!.voxels.push(alternate);
 const original=JSON.stringify(read);assert.equal(fleetRecoveryReason(read,train),'fleetOccupiedReturn');assert.equal(JSON.stringify(read),original);
 sample.traffic!.car=null;assert.equal(fleetRecoveryReason(read,train),'fleetRetry');
 sample.traffic!.rail!.pattern=10;alternate.traffic!.rail!.pattern=10;assert.equal(fleetRecoveryReason(read,train),'fleetMissingReturn');
 train.cars[0].state.countdown=10;assert.equal(fleetRecoveryReason(read,train),'fleetRetry');
 train.state='moving';assert.equal(fleetRecoveryReason(read,train),undefined);
});
Deno.test('Outside diagonal feedback retains truncating source matrix order for every heading',async()=>{
 const fixture=JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/train-fixtures.json',import.meta.url)));
 let count=0;
 for(const row of fixture.groups.outside.cases.filter((row:any)=>row.id.startsWith('return-'))){
  const read=await scene(),train=read.mixed!.fleet!.trains[0],input=row.input;
  // The same independent source literals used by the portable return tests.
  train.state='emergencystopping';train.cars[0].state={kind:'outside',location:{x:input.car.location[0],y:input.car.location[1],z:input.car.location[2]},heading:input.car.heading,countdown:0};
  const template=read.mixed!.voxels[0];
  read.mixed!.voxels=input.connected.map((index:number)=>{const v=structuredClone(template),p=row.expected.candidates[index];v.position={x:p[0],y:p[1],z:p[2]};
   v.traffic!.rail!.pattern=[10,1,4,7][input.car.heading%4];if(!input.occupied.includes(index))v.traffic!.car=null;return v;});
  assert.equal(fleetRecoveryReason(read,train),input.occupied.includes(row.expected.selected)?'fleetOccupiedReturn':row.expected.selected===null?'fleetMissingReturn':'fleetRetry',row.id);count++;
 }
 assert.equal(count,56);
});

Deno.test('positive signal waits have contextual labels without inventing a saved signal state',async()=>{
 const {fleetWaitingAtSignal}=await import('../src/lib/fleet-recovery.ts');
 const read=await scene(),train=read.mixed!.fleet!.trains[0],voxel=read.mixed!.voxels[0];
 train.state='stoppingatstation';train.cars[0].state={kind:'inside',location:{...voxel.position},heading:2,countdown:null};
 const before=JSON.stringify(read);
 assert.equal(fleetWaitingAtSignal(read,train),false);
 for(const id of ['{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}','{6FA55842-E693-414f-A120-0A3D0C613B21}']){
  const profile=bundledProfilesData().railwayProfile;
  voxel.traffic!.rail!.definition=profile.bindings.find(b=>b.reference.contributionId===id)!.reference;
  const saved=JSON.stringify(read);assert.equal(fleetWaitingAtSignal(read,train),true);assert.equal(JSON.stringify(read),saved);
  train.state='moving';assert.equal(fleetWaitingAtSignal(read,train),false);train.state='stoppingatstation';
  train.cars[0].state.kind='outside';assert.equal(fleetWaitingAtSignal(read,train),false);train.cars[0].state.kind='inside';
 }
 assert.equal(train.state,'stoppingatstation');assert.notEqual(JSON.stringify(read),before);
});
