import assert from 'node:assert/strict';
import {bundledCatalog} from './helpers/prepared-content.ts';
import {bundledProfiles} from '../src/lib/content-profiles.ts';
import {signalTypes} from '../src/lib/building-catalog.ts';
import {patchMixed,snapshotRead} from '../src/lib/live-mixed-state.ts';
import {immutable,parseMessageValue,parseSignalStatus} from '../src/lib/protocol.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {anyOccupied,isSignalRule,linkedPoints,signalOverlay,signalRule,signalRuleAt,signalRules,watchingSignals} from '../src/lib/train-signals.ts';
import type {LiveMixedPatch,Position,Snapshot} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

const json=async(path:string)=>JSON.parse(await Deno.readTextFile(new URL(path,import.meta.url)));
const binding=(rule:string)=>bundledProfiles.railwayProfile.bindings.find(b=>b.handler===rule)!.reference;
const at=(x:number,y=0,z=1):Position=>({x,y,z});
const voxel=(x:number,rule?:string,car=false)=>({position:at(x),traffic:{rail:{pattern:4,definition:rule?binding(rule):{contributionId:'rail'}},car:car?{carId:'1'}:null}});
const read=(mixed:Record<string,unknown>)=>({mixed}) as unknown as ReadState;
const track=[voxel(1,'blocksystemsignal'),voxel(2),voxel(3,'passmonitorsignal'),voxel(4,'passmonitorsignal'),voxel(5,'monitoringpoint',true),voxel(6,'monitoringpoint'),voxel(7,'signal')];
const links=[{signal:at(3),point:at(5)},{signal:at(3),point:at(6)},{signal:at(4),point:at(6)}];
const world=read({voxels:track,signalLinks:links,routeReservations:[{trainId:'8',voxels:[at(2),at(3)]}]});

Deno.test('the catalogue offers every signal rule once and each has a picture',()=>{
  assert.deepEqual(new Set(signalTypes.map(t=>t.rule)),new Set(signalRules));
  const catalog=bundledCatalog() as unknown as {renderRecipes:{id:string}[]};
  for(const type of signalTypes){
    assert.equal(signalRule(type.id),type.rule);
    assert(catalog.renderRecipes.some(r=>r.id===type.id),type.id);
  }
  assert.equal(signalRule('rail'),undefined);assert.equal(signalRule(undefined),undefined);assert.equal(isSignalRule('junction'),false);
});

Deno.test('links are read from both ends and a point counts any car',()=>{
  assert.equal(signalRuleAt(world,at(5)),'monitoringpoint');assert.equal(signalRuleAt(world,at(2)),undefined);
  assert.deepEqual(linkedPoints(world,at(3)),[at(5),at(6)]);assert.deepEqual(watchingSignals(world,at(6)),[at(3),at(4)]);
  assert.deepEqual(linkedPoints(undefined,at(3)),[]);
  assert.equal(anyOccupied(world,[at(6),at(5)]),true);assert.equal(anyOccupied(world,[at(6)]),false);assert.equal(anyOccupied(world,[]),false);
});

Deno.test('the map shows all links in the Signals task and only the selected ones otherwise',()=>{
  assert.deepEqual(signalOverlay(world,true,undefined),{links,reserved:[at(2),at(3)]});
  assert.deepEqual(signalOverlay(world,false,at(3)),{links:links.slice(0,2),reserved:[]});
  assert.deepEqual(signalOverlay(world,false,at(6)),{links:links.slice(1),reserved:[]});
  assert.deepEqual(signalOverlay(world,false,at(1)),{links:[],reserved:[at(2),at(3)]});
  for(const other of [undefined,at(2),at(7)])assert.equal(signalOverlay(world,false,other),undefined);
  // An unconfirmed draft replaces the links of its own signal only.
  assert.deepEqual(signalOverlay(world,true,undefined,{signal:at(3),points:[at(6)]})!.links,[links[2],{signal:at(3),point:at(6)}]);
  assert.equal(signalOverlay(read({voxels:track}),true,undefined),undefined);assert.equal(signalOverlay(undefined,true,undefined),undefined);
});

const live=async()=>{
  const state=structuredClone(snapshotRead(parseMessageValue(await json('./fixtures/train-move.before.json')) as Snapshot)) as Snapshot;
  const free=state.mixed!.voxels.filter(v=>v.traffic?.rail&&!v.traffic.car&&v.traffic.rail.definition.contributionId!==binding('signal').contributionId);
  return {state,free};
};
Deno.test('a world with links and reservations is checked as the server checks it',async()=>{
  const {state,free}=await live();
  const straight=free.filter(v=>[4,10].includes(v.traffic!.rail!.pattern));assert(straight.length>=3);
  const [signal,point,plain]=straight,train=state.mixed!.fleet!.trains.find(t=>t.state!=='unplaced')!;
  const definition=(rule:string)=>({...binding(rule)}) as typeof signal.definition;
  for(const [v,rule] of [[signal,'passmonitorsignal'],[point,'monitoringpoint']] as const)v.traffic!.rail!.definition=definition(rule)!;
  const check=(edit:(m:NonNullable<Snapshot['mixed']>)=>void)=>{const next=structuredClone(state);edit(next.mixed!);return validSnapshot(next);};
  const link={signal:signal.position,point:point.position};
  assert(check(()=>{}));assert(check(m=>{m.signalLinks=[link];}));
  assert(!check(m=>{m.signalLinks=[link,link];}),'repeated link');
  assert(!check(m=>{m.signalLinks=[{signal:point.position,point:signal.position}];}),'ends exchanged');
  assert(!check(m=>{m.signalLinks=[{signal:signal.position,point:plain.position}];}),'point on plain track');
  assert(check(m=>{m.routeReservations=[{trainId:train.id,voxels:[plain.position]}];}));
  assert(!check(m=>{m.routeReservations=[{trainId:'9999',voxels:[plain.position]}];}),'unknown train');
  assert(!check(m=>{m.routeReservations=[{trainId:train.id,voxels:[plain.position,plain.position]}];}),'track reserved twice');
  assert(!check(m=>{m.routeReservations=[{trainId:train.id,voxels:[{...plain.position,z:plain.position.z+1}]}];}),'not on track');
  assert(check(m=>{m.signalQueue=[train.id];}));
  assert(!check(m=>{m.signalQueue=[train.id,train.id];}),'train queued twice');
  assert(!check(m=>{m.signalQueue=['9999'];}),'unknown train in the queue');
});

Deno.test('live patches replace links and update reservations by train',async()=>{
  const {state}=await live(),before=immutable(state).mixed!;
  const patch=(from:typeof before,extra:object)=>patchMixed(from,{geometryRevision:from.geometryRevision,nextEntityId:from.nextEntityId,journalCursor:from.journalCursor,bankruptcyIncrement:(from as {accounts?:{bankruptcyIncrement:string}}).accounts?.bankruptcyIncrement??'0',...extra} as unknown as LiveMixedPatch);
  const row=(trainId:string,...xs:number[])=>({trainId,voxels:xs.map(x=>at(x))});
  const first=patch(before,{signalLinks:{value:links.slice(0,1)},routeReservations:{upsert:[row('2',1,2),row('5',7)]}});
  assert.deepEqual(first.signalLinks,links.slice(0,1));assert.deepEqual(first.routeReservations!.map(r=>r.trainId),['2','5']);
  const second=patch(first,{routeReservations:{upsert:[row('2',2)],remove:['5']}});
  assert.equal(second.signalLinks,first.signalLinks);assert.deepEqual(second.routeReservations,[row('2',2)]);
  const last=patch(second,{signalLinks:{value:null},routeReservations:{remove:['2']}});
  assert(!('signalLinks' in last)&&!('routeReservations' in last));
  // An untouched list stays the same object, so the state is not checked again.
  assert.equal(patch(second,{}).routeReservations,second.routeReservations);
});

Deno.test('a signal status names its train and the trains it waits for',async()=>{
  const good=await json('../../protocol/fixtures/signal-status.json');assert.deepEqual(parseSignalStatus(good),good);
  const free={...good,trainId:null,waitingFor:[],routeLength:0};assert.deepEqual(parseSignalStatus(free),free);
  for(const bad of [{...good,cars:0},{...good,waitingFor:['12']},{...free,routeLength:3},{...free,waitingFor:['11']},{...free,complete:false}])assert.throws(()=>parseSignalStatus(bad));
});
