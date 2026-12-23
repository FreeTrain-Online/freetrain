import assert from 'node:assert/strict';
import {applyDelta,immutable,parseMessageValue} from '../src/lib/protocol.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import {expandTrainMotion,validTrainMotion} from '../src/lib/train-motion-contract.ts';
import type {Delta,Snapshot,TrainMotion} from '../src/generated/contracts.ts';

// Protocol 20 compact rows. LivePatchCompactionTests (FREETRAIN_TRAIN_MOVE_OUTPUT)
// writes the live snapshot before four moves of one train, their delta and the
// resulting snapshot.
const read=async(name:string)=>JSON.parse(await Deno.readTextFile(new URL(`./fixtures/train-move.${name}.json`,import.meta.url)));
const live=(value:unknown)=>immutable(snapshotRead(parseMessageValue(value) as Snapshot));
const parse=(value:unknown)=>parseMessageValue(value) as Delta;
const plain=(value:unknown)=>JSON.parse(JSON.stringify(value));

Deno.test('a compact train move rebuilds the exact published state',async()=>{
 const base=live(await read('before')),next=applyDelta(base,parse(await read('delta'))),after=live(await read('snapshot'));
 assert(next);
 // The snapshot retains the whole motion history; a delta carries only its new steps.
 const {trainMotion,...state}=plain(next),{trainMotion:history,...expected}=plain(after);
 assert.deepEqual(state,expected);
 assert.deepEqual(trainMotion.steps,history.steps.slice(-4));
 // The same text too: member order matters to the row comparisons.
 assert.equal(JSON.stringify(next.mixed!.voxels),JSON.stringify(after.mixed!.voxels));
 assert.equal(JSON.stringify(next.mixed!.fleet),JSON.stringify(after.mixed!.fleet));
 assert.equal(JSON.stringify(next.entities),JSON.stringify(after.entities));
 // Untouched rows stay shared, for the incremental render plans.
 assert(next.mixed!.voxels.some((v,i)=>v===base.mixed!.voxels[i]));
 assert(next.mixed!.voxels.some((v,i)=>v!==base.mixed!.voxels[i]&&v.traffic!.car));
 assert.equal(next.mixed!.fleet!.controllers,base.mixed!.fleet!.controllers);
});

Deno.test('a second move reuses the voxel positions of the first',async()=>{
 const base=live(await read('before')),delta=await read('delta'),next=applyDelta(base,parse(delta));assert(next);
 // The same moves back: the cars return to exactly the voxels they left.
 const back=structuredClone(delta),old=base.mixed!.fleet!.trains[0],move=back.mixedPatch.fleet.changes.moves[0];
 back.baseRevision=next.revision;back.revision=String(BigInt(next.revision)+1n);
 back.mixedPatch.geometryRevision=String(BigInt(next.mixed!.geometryRevision)+1n);
 move.revision=String(BigInt(move.revision)+1n);
 move.cars=old.cars.map(c=>[1,c.state.location!.x,c.state.location!.y,c.state.location!.z,c.state.heading]);
 back.entityRevisions.revisions=back.entityRevisions.revisions.map((r:string)=>String(BigInt(r)+1n));
 delete back.trainMotion;delete back.mixedPatch.queue;
 const returned=applyDelta(next,parse(back));assert(returned);
 assert.deepEqual(returned.mixed!.voxels,base.mixed!.voxels);
});

Deno.test('malformed compact rows are refused',async()=>{
 const base=live(await read('before')),good=await read('delta');
 const moves=(d:any)=>d.mixedPatch.fleet.changes.moves;
 const refused:[string,(d:any)=>void][]=[
  ['unknown train',d=>{moves(d)[0].id='99';}],
  ['duplicate move',d=>{moves(d).push(structuredClone(moves(d)[0]));}],
  ['stale train revision',d=>{moves(d)[0].revision='1';}],
  ['missing car',d=>{moves(d)[0].cars.pop();}],
  ['zero advance with a pose',d=>{moves(d)[0].cars[0][0]=0;}],
  ['truncated pose',d=>{moves(d)[0].cars[0].pop();}],
  ['heading out of range',d=>{moves(d)[0].cars[0][4]=8;}],
  ['countdown out of range',d=>{moves(d)[0].cars[0].push(101);}],
  ['car off the track',d=>{moves(d)[0].cars[0][3]+=1;}],
  ['two cars on one voxel',d=>{moves(d)[0].cars[1]=moves(d)[0].cars[0];}],
  ['move and row for one train',d=>{d.mixedPatch.fleet.changes.trains={upsert:[structuredClone(base.mixed!.fleet!.trains[0])]};}],
  ['revision list lengths',d=>{d.entityRevisions.revisions.pop();}],
  ['unknown entity',d=>{d.entityRevisions.ids[0]='9999';}],
  ['repeated entity',d=>{d.entityRevisions.ids[1]=d.entityRevisions.ids[0];}],
  ['stale entity revision',d=>{d.entityRevisions.revisions[0]='0';}],
  ['cars moved without revising their voxels',d=>{delete d.entityRevisions;}],
  ['past queue deadline',d=>{d.mixedPatch.queue.changes.pending.upsert[0].dueMinute=d.tick;}],
 ];
 for(const [name,mutate] of refused){const d=structuredClone(good);mutate(d);assert.equal(applyDelta(base,parse(d)),undefined,name);}
 // The queue has no order member: its rows are sorted by due minute, then order.
 const ordered=structuredClone(good);ordered.mixedPatch.queue.changes.pending.order=['train/36'];
 assert.throws(()=>parse(ordered),/Invalid protocol message/);
});

Deno.test('a company row changes only the members it names',async()=>{
 const base=live(await read('before')),good=await read('delta'),company=base.mixed!.economy!.stocks!.companies[0];
 const price=structuredClone(good);
 price.mixedPatch.economy={changes:{stocks:{changes:{companies:{upsert:[{id:company.id,price:company.price+1}]}}}}};
 const next=applyDelta(base,parse(price));assert(next);
 const stocks=next.mixed!.economy!.stocks!;
 assert.deepEqual(plain(stocks.companies[0]),plain({...company,price:company.price+1}));
 assert.equal(stocks.companies[0].daily,company.daily);
 assert.equal(stocks.companies[1],base.mixed!.economy!.stocks!.companies[1]);
 assert.equal(stocks.businesses,base.mixed!.economy!.stocks!.businesses);
 const unknown=structuredClone(price);unknown.mixedPatch.economy.changes.stocks.changes.companies.upsert[0].id='unlisted';
 assert.equal(applyDelta(base,parse(unknown)),undefined);
 const replaced=structuredClone(price);replaced.mixedPatch.economy.changes.stocks={replace:{value:plain(base.mixed!.economy!.stocks)}};
 assert.equal(applyDelta(base,parse(replaced)),undefined);
});

Deno.test('packed motion steps unpack slopes, heights and orientation',()=>{
 // East up a slope of climb 2: flat, then levels 0 to 3; the second car follows.
 const motion:TrainMotion={sequence:'3',reset:false,steps:[
  {sequence:'2',minute:'5',trainId:'9',duration:2,reversed:true,cars:['10','11'],path:[31,20,2,2,2,2,30,20,2,2,2,2],slopes:[5,6,4,5]},
  {sequence:'3',minute:'6',trainId:'9',duration:2,reversed:true,cars:[],path:[]}]};
 const read=expandTrainMotion(motion);assert(read);assert(validTrainMotion(read,'6'));
 const flat={heading:2,outgoing:2,reversed:true};
 assert.deepEqual(read.steps[0].cars[0],{carId:'10',from:{position:{x:31,y:20,z:2},...flat,slope:{climb:2,level:1}},
  to:{position:{x:32,y:20,z:3},...flat,slope:{climb:2,level:2}}});
 assert.deepEqual(read.steps[0].cars[1].to,read.steps[0].cars[0].from);
 assert.deepEqual(read.steps[1].cars,[]);
 for(const mutate of [
  (s:TrainMotion['steps'][number])=>{s.path.pop();},(s:TrainMotion['steps'][number])=>{s.slopes!.pop();},
  (s:TrainMotion['steps'][number])=>{s.path[3]=8;},(s:TrainMotion['steps'][number])=>{s.path[4]=-1;}]) {
  const bad=structuredClone(motion);mutate(bad.steps[0]);assert.equal(expandTrainMotion(bad),undefined);
 }
});
