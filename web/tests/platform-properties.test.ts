import assert from 'node:assert/strict';
import {parsePlatformProperties,parseMessage} from '../src/lib/protocol.ts';
import {platformHostKey,platformPropertiesCommand,platformPropertiesQuery,resolvedPlatformStation} from '../src/lib/platform-properties.ts';
import {createShellModel} from '../src/lib/shell-model.ts';
import type {Snapshot} from '../src/generated/contracts.ts';
const scene=async()=>parseMessage(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-stations.json',import.meta.url))) as Snapshot;
Deno.test('the connection list is read again only for changes that can affect it',async()=>{
 const read=await scene(),g=read.mixed!.stationGraph!,p=g.platforms[0],key=platformHostKey(read,p.id);assert(key);
 const changed=(mutate:(r:Snapshot)=>void)=>{const next=structuredClone(read);mutate(next);return platformHostKey(next,p.id)!==key;};
 // Trains, passengers, the clock and other construction revise the world and its stations all the time.
 assert(!changed(r=>{r.tick=String(BigInt(r.tick)+60n);r.mixed!.geometryRevision=String(BigInt(r.mixed!.geometryRevision!)+3n);const b=r.mixed!.stationGraph!.buildings[0];b.revision='999';b.name='Renamed';b.passengers.gone++;}));
 assert(changed(r=>{r.worldEpoch='999';}));assert(changed(r=>{r.mixed!.stationGraph!.platforms[0].revision='999';}));
 assert(changed(r=>{r.mixed!.stationGraph!.buildings=[];}));assert(changed(r=>{r.mixed!.stationGraph!.buildings[0].location.x++;}));
 assert(changed(r=>{r.mixed!.stationGraph!.platforms.push({...r.mixed!.stationGraph!.platforms[0],id:'999999'});}));
 assert.equal(platformHostKey(read,'999999'),undefined);
});
Deno.test('one platform command changes only what is asked and names every current revision',async()=>{
 const read=await scene(),g=read.mixed!.stationGraph!,p=g.platforms[0],b=g.buildings.find(b=>b.id===p.hostId)!;p.ownBell=true;b.revision='7';
 const named=platformPropertiesCommand(read,p,{name:'New / 新'});
 assert.deepEqual(named,{kind:'editPlatformProperties',query:platformPropertiesQuery(read,p),name:'New / 新',bell:p.bell,ownBell:true,hostId:b.id,expectedHostRevision:'7',expectedStationRevision:'7'});
 const second={...p,id:'999999',revision:'4',hostId:null};g.platforms.push(second);
 const chained=platformPropertiesCommand(read,second,{hostId:p.id});
 assert.deepEqual([chained.name,chained.hostId,chained.expectedHostRevision,chained.expectedStationRevision,chained.query.expectedPlatformRevision],[p.name,p.id,p.revision,'7','4']);
 const cleared=platformPropertiesCommand(read,p,{hostId:null,bell:{bell:p.bell}});
 assert.deepEqual([cleared.hostId,cleared.expectedHostRevision,cleared.expectedStationRevision,cleared.ownBell],[null,'0','0',undefined]);
});
Deno.test('the shared name field saves a platform with its connection and bell unchanged',async()=>{
 const read=await scene(),p=read.mixed!.stationGraph!.platforms[0];let publish:(s:Snapshot)=>void=()=>{},sent:any;
 const client:any={mode:'remote',role:'operator',subscribe:(f:any)=>{publish=f;f(read);return()=>{};},dispose:()=>{},send:async(c:any)=>{sent=c;p.name=c.payload.name;p.revision=String(BigInt(p.revision)+1n);publish(structuredClone(read));return {type:'accepted'};}};
 const before={...p},model=createShellModel(()=>client,'en',0);
 try{
  await new Promise(r=>setTimeout(r,10));model.selectStation(p.id);assert.equal(model.state.draft,before.name);
  model.setDraft(' East 1 / 東 ');await model.saveName();
  assert.deepEqual([sent.payload.kind,sent.payload.name,sent.payload.hostId,sent.payload.bell,sent.payload.query.expectedPlatformRevision],['editPlatformProperties','East 1 / 東',before.hostId,before.bell,before.revision]);
  assert.deepEqual([model.state.draft,model.state.draftDirty,model.state.pending],['East 1 / 東',false,false]);
 }finally{model.dispose();}
});
Deno.test('platform picks save in order without blocking the panel, resend after a train call, and report a refusal',async()=>{
 const read=await scene(),g=read.mixed!.stationGraph!,p=g.platforms[0],b=g.buildings.find(b=>b.id===p.hostId)!;let publish:(s:Snapshot)=>void=()=>{},refuse=false;const sent:any[]=[];
 const revise=()=>{b.revision=String(BigInt(b.revision)+1n);publish(structuredClone(read));};
 const client:any={mode:'remote',role:'operator',subscribe:(f:any)=>{publish=f;f(structuredClone(read));return()=>{};},dispose:()=>{},send:async(c:any)=>{
  sent.push(c.payload);if(sent.length===1)revise(); // A train calls while the first pick is on its way.
  await new Promise(r=>setTimeout(r,1));
  if(refuse)return {type:'rejected',code:'invalidInput'};
  const host=g.buildings.find(b=>b.id===c.payload.hostId);
  if(c.payload.query.expectedPlatformRevision!==p.revision||(host?.revision??'0')!==c.payload.expectedStationRevision)return {type:'rejected',code:'staleRevision'};
  Object.assign(p,{hostId:c.payload.hostId,bell:c.payload.bell,ownBell:c.payload.ownBell,name:c.payload.name,revision:String(BigInt(p.revision)+1n)});publish(structuredClone(read));return {type:'accepted'};}};
 const model=createShellModel(()=>client,'en',0),other={...p.bell,contributionId:'other-bell'};
 try{
  await new Promise(r=>setTimeout(r,10));model.selectStation(p.id);model.setDraft('Named first');
  const picks=[model.saveName(),model.savePlatform(p.id,{bell:{bell:other}}),model.savePlatform(p.id,{hostId:null})];assert.equal(model.state.pending,false);
  await Promise.all(picks);
  assert.deepEqual([p.name,p.bell.contributionId,p.hostId],['Named first','other-bell',null]);assert.equal(model.state.feedback,'idle');
  const count=sent.length;assert.equal(await model.savePlatform(p.id,{hostId:null}),true);assert.equal(sent.length,count);
  b.revision='50';publish(structuredClone(read));assert.equal(await model.savePlatform(p.id,{hostId:b.id}),true);assert.deepEqual([p.hostId,sent.at(-1).expectedStationRevision],[b.id,'50']);
  refuse=true;assert.equal(await model.savePlatform(p.id,{hostId:null}),false);assert.deepEqual([p.hostId,model.state.feedback],[b.id,'invalidInput']);
 }finally{model.dispose();}
});
Deno.test('platform properties response rejects duplicate self inconsistent and malformed candidate identities',async()=>{
 const read=await scene(),p=read.mixed!.stationGraph!.platforms[0],b=read.mixed!.stationGraph!.buildings[0];
 const value={query:platformPropertiesQuery(read,p),candidates:[{id:b.id,revision:b.revision,location:b.location,isStation:true,stationId:b.id,stationRevision:b.revision,stationLocation:b.location}]};
 for(const mutate of [(v:any)=>v.candidates.push(v.candidates[0]),(v:any)=>v.candidates[0].id=p.id,(v:any)=>v.candidates[0].stationRevision='999',
  (v:any)=>v.candidates[0].id=1,(v:any)=>v.candidates[0].id='01',(v:any)=>v.extra=true]){const v=structuredClone(value);mutate(v);assert.throws(()=>parsePlatformProperties(v));}
});
Deno.test('station controller keys resolve platform chains and stop on disconnected, removed or cyclic hosts',async()=>{
 const read=await scene(),g=read.mixed!.stationGraph!,station=g.buildings[0],first=g.platforms[0];
 const second={...first,id:'999999',hostId:first.id};g.platforms.push(second);
 const before=JSON.stringify(read);
 assert.deepEqual(resolvedPlatformStation(read,second.id)?.location,station.location);
 assert.equal(resolvedPlatformStation(read,station.id)?.id,station.id);
 assert.equal(JSON.stringify(read),before);
 first.hostId=null;assert.equal(resolvedPlatformStation(read,second.id),undefined);
 first.hostId=station.id;g.buildings=[];assert.equal(resolvedPlatformStation(read,second.id),undefined);
 first.hostId=second.id;assert.equal(resolvedPlatformStation(read,second.id),undefined);
 assert.equal(resolvedPlatformStation(undefined,second.id),undefined);
});
