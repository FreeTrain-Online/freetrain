import assert from 'node:assert/strict';
import { applyDelta, immutable, parseMessage } from '../src/lib/protocol.ts';
import { snapshotRead } from '../src/lib/live-mixed-state.ts';
import { unpackTerrain } from '../src/lib/state-transfer.ts';
import { loginName } from '../src/lib/participants.ts';
import { forestCount, objectCount, voxelCounts, worldInfo } from '../src/lib/world-info.ts';
import { bundledProfiles } from '../src/lib/content-profiles.ts';
import type { Delta, Snapshot } from '../src/generated/contracts.ts';

const json=async(path:string)=>JSON.parse(await Deno.readTextFile(new URL(path,import.meta.url)));
const terrainText='../../protocol/fixtures/snapshot-terrain.json';
const full={name:'堀竹鉄道',author:'operator-1',description:'First\nSecond'};

Deno.test('a renamed world is valid, and control characters are not',async()=>{
 const s=await json(terrainText);
 const named=(info:object)=>parseMessage(JSON.stringify({...s,terrain:{...s.terrain,...info}})) as Snapshot;
 assert.deepEqual(worldInfo(named(full).terrain!),full);
 for(const bad of [{name:'a\nb'},{author:'a\tb'},{description:'a\u0000'},{author:'x'.repeat(129)},{description:'x'.repeat(2001)}])
  assert.throws(()=>named(bad),JSON.stringify(bad).slice(0,40));
});
Deno.test('packed terrain carries the author and description only when present',async()=>{
 const {packedTerrain}=await json('../../protocol/saves/terrain-v16.json'),{map}=await json(terrainText);
 assert.deepEqual(Object.keys(worldInfo(unpackTerrain(packedTerrain,map).terrain)),['name']);
 assert.deepEqual(worldInfo(unpackTerrain({...packedTerrain,...full},map).terrain),full);
});
Deno.test('a delta replaces the whole information without touching terrain or railways',async()=>{
 const terrain=immutable(parseMessage(await Deno.readTextFile(new URL(terrainText,import.meta.url))) as Snapshot);
 const mixed=immutable(snapshotRead(parseMessage(JSON.stringify(await json('./fixtures/train-move.before.json'))) as Snapshot));
 const mixedTemplate=await json('./fixtures/train-move.delta.json');delete mixedTemplate.trainMotion;delete mixedTemplate.entityRevisions;
 const change=(from:any,info:unknown,revised=false)=>applyDelta(from,parseMessage(JSON.stringify({
  ...(from.mixed?{...mixedTemplate,mixedPatch:{geometryRevision:from.mixed.geometryRevision,nextEntityId:from.mixed.nextEntityId,
    journalCursor:from.mixed.journalCursor,bankruptcyIncrement:revised?'100000000000':from.mixed.bankruptcyIncrement}}
   :{type:'delta',worldEpoch:from.worldEpoch,trains:[],stations:[],buildings:[],tracks:[],ruleset:from.ruleset,contentVersion:from.contentVersion,requiredPacks:from.requiredPacks,
     removed:{trainIds:[],stationIds:[],buildingIds:[],trackPositions:[],entityIds:[]}}),
  baseRevision:from.revision,revision:String(BigInt(from.revision)+1n),tick:from.tick,paused:from.paused,cash:from.cash,entities:[],
  terrain:{waterLevel:from.terrain.waterLevel,constructionMode:from.terrain.constructionMode,geometryRevision:from.terrain.geometryRevision,
   nextEntityId:from.terrain.nextEntityId,cells:[],occupants:[],...(info?{info}:{})},
 })) as Delta);
 for(const from of [terrain,mixed]){
  const named=change(from,full);assert(named);assert.deepEqual(worldInfo(named.terrain!),full);
  assert.equal(named.terrain!.cells,from.terrain!.cells);assert.equal(named.terrain!.occupants,from.terrain!.occupants);assert(!('info' in named.terrain!));
  const kept=change(named,undefined);assert(kept);assert.deepEqual(worldInfo(kept.terrain!),full);
  // An absent author or description is a removed one.
  const cleared=change(kept,{name:'B'});assert(cleared);assert.deepEqual(worldInfo(cleared.terrain!),{name:'B'});assert(!('author' in cleared.terrain!));
  let refused:unknown;try{refused=change(from,{name:'a\nb'});}catch{/* also a refusal */}
  assert.equal(refused,undefined);
 }
 // Together with another change, which takes the complete path.
 const both=change(mixed,full,true);assert(both);assert.deepEqual(worldInfo(both.terrain!),full);assert(!('info' in both.terrain!));
});
Deno.test('only a signed-in player has a name to put on a world',()=>{
 assert.equal(loginName('operator-1'),'operator-1');assert.equal(loginName('local-3f2a9c0d'),undefined);assert.equal(loginName(undefined),undefined);
});
Deno.test('the counts are of what stands in the world, without the terrain itself',async()=>{
 const read=async(name:string)=>snapshotRead(parseMessage(JSON.stringify(await json(`../../protocol/fixtures/snapshot-${name}.json`))) as Snapshot);
 const ground=await read('terrain');
 assert.equal(objectCount(ground),0);assert.deepEqual(voxelCounts(undefined),{track:0,signals:0,roads:0});
 assert.equal(forestCount(ground.terrain!.occupants),ground.terrain!.occupants.filter(o=>o.forest).length);assert(forestCount(ground.terrain!.occupants)>0);
 const stations=await read('stations');
 assert.equal(voxelCounts(stations.mixed!.voxels).track,stations.mixed!.voxels.filter(v=>v.traffic?.rail).length);
 assert(objectCount(stations)>0);
 const rail=(id:string)=>({...stations.mixed!.voxels[0],traffic:{...stations.mixed!.voxels[0].traffic!,rail:{...stations.mixed!.voxels[0].traffic!.rail!,definition:{packId:'fto-bundled',contributionId:id,recipeId:id}}}});
 const id=(handler:string)=>bundledProfiles.railwayProfile.bindings.find(b=>b.handler===handler)!.reference.contributionId;
 assert.deepEqual(voxelCounts([rail(id('signal')),rail(id('blocksystemsignal')),rail(id('monitoringpoint'))]),{track:3,signals:2,roads:0});
});
