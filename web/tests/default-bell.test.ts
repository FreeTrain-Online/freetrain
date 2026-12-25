import assert from 'node:assert/strict';
import {bundledProfilesData} from './helpers/prepared-content.ts';
import {applyDelta,immutable,parseMessage} from '../src/lib/protocol.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import {defaultBellId,ownBellId,platformBell,standardBellId} from '../src/lib/default-bell.ts';
import type {Delta,Snapshot} from '../src/generated/contracts.ts';

const bells=bundledProfilesData().stationProfile.bells;
const standard=bells.find(b=>b.contributionId===standardBellId)!,other=bells.find(b=>b.contributionId!==standardBellId)!;
const text=()=>Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-stations.json',import.meta.url));
const scene=async(edit:(s:any)=>void=()=>{})=>{const s=JSON.parse(await text());edit(s);return parseMessage(JSON.stringify(s)) as Snapshot;};

Deno.test('the standard bell follows the world default unless the platform chose it',()=>{
 assert.equal(ownBellId({bell:standard}),'');
 assert.equal(ownBellId({bell:standard,ownBell:true}),standardBellId);
 assert.equal(ownBellId({bell:other}),other.contributionId);
 for(const id of ['',standardBellId,other.contributionId])assert.equal(ownBellId(platformBell(bells,id)!),id);
 assert.deepEqual(platformBell(bells,''),{bell:standard});
 assert.equal(platformBell(bells,'missing'),undefined);
});
Deno.test('a snapshot accepts an installed default bell and refuses redundant or unknown ones',async()=>{
 assert.equal(defaultBellId(undefined),standardBellId);
 assert.equal(defaultBellId(await scene()),standardBellId);
 assert.equal(defaultBellId(await scene(s=>{(s.mixed??s.liveMixed).defaultBell=other;})),other.contributionId);
 await scene(s=>{Object.assign((s.mixed??s.liveMixed).stationGraph.platforms[0],{bell:standard,ownBell:true});});
 for(const edit of [(s:any)=>{(s.mixed??s.liveMixed).defaultBell=standard;},(s:any)=>{(s.mixed??s.liveMixed).defaultBell={...other,recipeId:'missing'};},
  (s:any)=>{Object.assign((s.mixed??s.liveMixed).stationGraph.platforms[0],{bell:other,ownBell:true});},
  (s:any)=>{Object.assign((s.mixed??s.liveMixed).stationGraph.platforms[0],{bell:standard,ownBell:false});}])await assert.rejects(()=>scene(edit));
});
Deno.test('a delta changes and clears the default bell without a geometry revision',async()=>{
 const base=JSON.parse(await Deno.readTextFile(new URL('./fixtures/train-move.before.json',import.meta.url)));
 const before=immutable(snapshotRead(parseMessage(JSON.stringify(base)) as Snapshot)),mixed=before.mixed!;
 const change=(from:typeof before,value:unknown)=>applyDelta(from,parseMessage(JSON.stringify({
  ...template,baseRevision:from.revision,revision:String(BigInt(from.revision)+1n),cash:from.cash,tick:from.tick,entities:[],
  mixedPatch:{geometryRevision:mixed.geometryRevision,nextEntityId:mixed.nextEntityId,journalCursor:mixed.journalCursor,bankruptcyIncrement:mixed.bankruptcyIncrement,defaultBell:{value}},
 })) as Delta);
 const template=JSON.parse(await Deno.readTextFile(new URL('./fixtures/train-move.delta.json',import.meta.url)));
 delete template.trainMotion;delete template.entityRevisions;
 const set=change(before,other);assert(set);assert.equal(defaultBellId(set),other.contributionId);assert.equal(set.mixed!.voxels,mixed.voxels);
 const cleared=change(set,null);assert(cleared);assert.equal(defaultBellId(cleared),standardBellId);
 let refused:unknown;try{refused=change(before,{...other,recipeId:'missing'});}catch{/* also a refusal */}
 assert.equal(refused,undefined);
});
