import assert from 'node:assert/strict';
import {applyDelta,immutable,parseMessageValue} from '../src/lib/protocol.ts';
import {snapshotRead,type SnapshotRead} from '../src/lib/live-mixed-state.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {certifyCity} from '../src/lib/city-state.ts';
import {certifyEconomy} from '../src/lib/economy-state.ts';
import {certifyMixedQueue,certifyStations} from '../src/lib/station-state.ts';
import {entitiesById} from '../src/lib/entity-index.ts';
import {retainUnchanged,retainWhole,sameExcept} from '../src/lib/immutable-sharing.ts';
import type {Delta,Snapshot} from '../src/generated/contracts.ts';

// A live publication is validated against its validated predecessor, from the changed
// rows alone. Validation without a predecessor is the reference: it must agree.
const json=async(path:string)=>JSON.parse(await Deno.readTextFile(new URL(path,import.meta.url)));
const read=async(path:string)=>immutable(snapshotRead(parseMessageValue(await json(path)) as Snapshot));
const plus=(value:string,n=1)=>String(BigInt(value)+BigInt(n));
type Draft=any;
/** Copies the changed rows only: untouched rows stay the predecessor's own objects. */
const edit=(rows:Draft[],id:string,change:(row:Draft)=>Draft)=>rows.map(row=>(row.id??row.handlerId)===id?change(row):row);
function agree(name:string,next:Draft,before:SnapshotRead,expected?:boolean) {
 const {trainMotion:_,...state}=next;
 const full=validSnapshot(structuredClone(state)),live=validSnapshot({...next},before);
 assert.equal(live,full,`${name}: with predecessor ${live}, without ${full}`);
 if(expected!==undefined)assert.equal(live,expected,name);
}
const cityOf=(before:SnapshotRead)=>{
 const city=before.mixed!.city!,shop=city.structures.find(s=>s.subsidiary?.callback)!,station=before.mixed!.stationGraph!.buildings[0];
 return {city,shop,station};
};
/** A building is reappraised and its timer rescheduled while a station counts passengers. */
function publication(before:SnapshotRead):Draft {
 const {city,shop,station}=cityOf(before),m=before.mixed!,q=m.queue!,price=plus(shop.subsidiary!.marketPrice,7);
 const timer={...shop.subsidiary!.callback!,dueMinute:plus(shop.subsidiary!.callback!.dueMinute,60),order:q.nextOrder,registration:q.nextOrder};
 const revise=(e:Draft)=>({...e,revision:plus(e.revision)});
 return {...before,revision:plus(before.revision),
  entities:edit(edit(before.entities as Draft[],shop.id,e=>({...revise(e),value:price})),station.id,revise),
  mixed:{...m,geometryRevision:plus(before.revision),
   city:{...city,structures:edit(city.structures as Draft[],shop.id,s=>({...revise(s),subsidiary:{...s.subsidiary,marketPrice:price,callback:timer}}))},
   stationGraph:{...m.stationGraph!,buildings:edit(m.stationGraph!.buildings as Draft[],station.id,b=>({...revise(b),imports:{...b.imports,today:b.imports.today+1}}))},
   queue:{nextOrder:plus(q.nextOrder),pending:[...q.pending.filter(a=>a.handlerId!==timer.handlerId),timer].sort((a,b)=>
    Number(BigInt(a.dueMinute)-BigInt(b.dueMinute))||Number(BigInt(a.order)-BigInt(b.order)))}}};
}

Deno.test('a reappraised building and a station counter are proven from their own rows',async()=>{
 const before=await read('../../protocol/fixtures/snapshot-city.json');assert(validSnapshot(before));
 const {shop,station}=cityOf(before),next=publication(before),moved=new Set([shop.id,station.id]);
 agree('publication',next,before,true);
 // Without these proofs every publication would validate the whole world again.
 assert(certifyCity(before,next,moved));assert(certifyStations(before,next,moved));
 assert(certifyMixedQueue(before,next));assert(certifyEconomy(before,next)||!before.mixed!.economy);
});

Deno.test('a live publication is refused exactly when full validation refuses it',async()=>{
 const before=await read('../../protocol/fixtures/snapshot-city.json'),{city,shop,station}=cityOf(before),handler=shop.subsidiary!.callback!.handlerId;
 const retained=[...city.properties,...city.structures,...city.ground].find(o=>o.id!==shop.id)!;
 const entity=(n:Draft,id:string,change:(e:Draft)=>Draft)=>{n.entities=edit(n.entities,id,change);};
 const structure=(n:Draft,change:(s:Draft)=>Draft)=>{n.mixed.city={...n.mixed.city,structures:edit(n.mixed.city.structures,shop.id,change)};};
 const building=(n:Draft,change:(b:Draft)=>Draft)=>{n.mixed.stationGraph={...n.mixed.stationGraph,buildings:edit(n.mixed.stationGraph.buildings,station.id,change)};};
 const queue=(n:Draft,change:(rows:Draft[])=>Draft[])=>{n.mixed.queue={...n.mixed.queue,pending:change(n.mixed.queue.pending)};};
 const both=(n:Draft,change:(timer:Draft)=>Draft)=>{queue(n,rows=>edit(rows,handler,change));structure(n,s=>({...s,subsidiary:{...s.subsidiary,callback:change(s.subsidiary.callback)}}));};
 const other=before.mixed!.queue!.pending.find(a=>a.handlerId!==handler)!;
 const refused:[string,(n:Draft)=>void][]=[
  ['a retained city row whose owner was revised',n=>entity(n,retained.id,e=>({...e,revision:plus(e.revision)}))],
  ['a price without its spatial value',n=>entity(n,shop.id,e=>({...e,value:shop.subsidiary!.marketPrice}))],
  ['a spatial value of an unrevised owner',n=>entity(n,retained.id,e=>({...e,value:plus(e.value)}))],
  ['ownership that only the entity changed',n=>entity(n,shop.id,e=>({...e,owned:!e.owned}))],
  ['a city row behind its owner',n=>structure(n,s=>({...s,revision:shop.revision}))],
  ['a negative price',n=>{structure(n,s=>({...s,subsidiary:{...s.subsidiary,marketPrice:'-1'}}));entity(n,shop.id,e=>({...e,value:'-1'}));}],
  ['another definition',n=>structure(n,s=>({...s,definition:{...s.definition,recipeId:'unknown'}}))],
  ['a station row behind its owner',n=>building(n,b=>({...b,revision:station.revision}))],
  ['a station counter that is not a number',n=>building(n,b=>({...b,imports:{...b.imports,thisWeek:Infinity}}))],
  ['a child the station does not host',n=>building(n,b=>({...b,children:[...b.children,'9999']}))],
  ['a station moved away from its owner',n=>building(n,b=>({...b,location:{...b.location,x:b.location.x+1}}))],
  ['a station without one of its timers',n=>building(n,b=>({...b,hourTimer:b.hourTimer?null:other}))],
  ['a timer the queue does not have',n=>queue(n,rows=>rows.filter(a=>a.handlerId!==handler))],
  ['a queued action the timer does not match',n=>queue(n,rows=>edit(rows,handler,a=>({...a,registration:'0'})))],
  ['a queued action without its timer',n=>structure(n,s=>({...s,subsidiary:{...s.subsidiary,callback:null}}))],
  ['a timer kept in the queue after it was dropped twice',n=>queue(n,rows=>[...rows,rows.at(-1)])],
  ['an unknown action',n=>queue(n,rows=>[...rows,{...rows.at(-1),handlerId:'train/9999',order:plus(n.mixed.queue.nextOrder,-1)}])],
  ['an order another action holds',n=>both(n,t=>({...t,order:other.order,registration:other.order}))],
  ['a registration another action holds',n=>both(n,t=>({...t,registration:other.registration}))],
  ['an order the queue has not allocated',n=>both(n,t=>({...t,order:plus(n.mixed.queue.nextOrder)}))],
  ['a timer that is already due',n=>both(n,t=>({...t,dueMinute:n.tick}))],
  ['a queue out of order',n=>queue(n,rows=>[...rows].reverse())],
  ['a clock past the first action',n=>{n.tick=n.mixed.queue.pending[0].dueMinute;}],
  ['an allocator behind its queue',n=>{n.mixed.queue={...n.mixed.queue,nextOrder:'1'};}],
 ];
 for(const [name,change] of refused){const next=publication(before);change(next);agree(name,next,before,false);}
 // The clock may pass freely up to the first deadline.
 const later=publication(before);later.tick=plus(later.mixed.queue.pending[0].dueMinute,-1);agree('later clock',later,before);
});

Deno.test('random single corruptions get the verdict of full validation',async()=>{
 const pairs:[string,SnapshotRead,Draft][]=[];
 for(const name of ['train-move','economy-v16.json','city-population']){
  const before=await read(`./fixtures/${name}.before.json`),next=applyDelta(before,parseMessageValue(await json(`./fixtures/${name}.delta.json`)) as Delta);
  assert(next);pairs.push([name,before,next]);
 }
 const city=await read('../../protocol/fixtures/snapshot-city.json');pairs.push(['city',city,publication(city)]);
 let seed=20261223;const random=(n:number)=>{seed=Math.imul(seed^seed>>>15,2246822519)+0x6d2b79f5|0;return (seed>>>0)%n;};
 const leaf=(v:unknown)=>typeof v==='number'?[v+1,v-1,0][random(3)]:typeof v==='boolean'?!v:v===null?'1':
  /^\d+$/.test(String(v))?[plus(String(v)),'0',plus(String(v),1440)][random(3)]:`${v}x`;
 let path='';
 const corrupt=(v:Draft):Draft=>{
  if(!v||typeof v!=='object')return leaf(v);
  const keys=Object.keys(v);if(!keys.length)return v;
  const key=keys[random(keys.length)];path+=`.${key}`;
  if(!Array.isArray(v))return {...v,[key]:corrupt(v[key])};
  const rows=v.slice(),i=Number(key),j=random(rows.length);
  switch(random(8)){case 0:rows.splice(i,1);break;case 1:[rows[i],rows[j]]=[rows[j],rows[i]];break;case 2:rows[i]=rows[j];break;default:rows[i]=corrupt(rows[i]);}
  return rows;
 };
 let refused=0;
 for(let i=0;i<600;i++){
  const [name,before,valid]=pairs[i%pairs.length],next={...valid,mixed:{...valid.mixed}};path='';
  const sections=['voxels','fleet','queue','stationGraph','city','economy'].filter(k=>next.mixed[k]),section=random(sections.length+1);
  if(section===sections.length)next.entities=corrupt(next.entities);else next.mixed[sections[section]]=corrupt(next.mixed[sections[section]]);
  agree(`${name} ${sections[section]??'entities'}${path}`,next,before);
  if(!validSnapshot({...next},before))refused++;
 }
 assert(refused>200&&refused<600,`${refused} refused`);
});

Deno.test('rebuilt rows keep the identity that full comparison would keep',async()=>{
 const before=await read('./fixtures/train-move.before.json'),next=applyDelta(before,parseMessageValue(await json('./fixtures/train-move.delta.json')) as Delta);assert(next);
 for(const key of Object.keys(next.mixed!) as (keyof typeof next.mixed)[])assert.equal(retainUnchanged(before.mixed![key],next.mixed![key]),next.mixed![key],key);
 // Entity lookups follow the successor's rows although the positions are the predecessor's.
 for(const e of next.entities!)assert.equal(entitiesById(next.entities!).get(e.id),e);
 assert.equal(entitiesById(next.entities!).get('9999'),undefined);
 const row=Object.freeze({a:1,b:Object.freeze([1,2])});
 assert.equal(retainWhole(row,{...row}),row);assert.notEqual(retainWhole(row,{...row,a:2} as typeof row),row);
 assert(sameExcept(row,{a:2,b:Object.freeze([1,2])} as typeof row,'a'));assert(!sameExcept(row,{a:1,b:Object.freeze([2,1])} as typeof row,'a'));
});
