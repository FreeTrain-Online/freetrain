import assert from 'node:assert/strict';
import {applyDelta,immutable,parseMessage,parseMessageValue} from '../src/lib/protocol.ts';
import {snapshotRead,type SnapshotRead} from '../src/lib/live-mixed-state.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {certifySpace,certifyTerrain} from '../src/lib/mixed-state.ts';
import {certifyCity} from '../src/lib/city-state.ts';
import {certifyEconomy} from '../src/lib/economy-state.ts';
import {certifyMixedQueue,certifyStations} from '../src/lib/station-state.ts';
import {entitiesById,footprintCells,occupancyOf} from '../src/lib/entity-index.ts';
import {isImmutable,recordImmutable,retainUnchanged,retainWhole,rowChanges,sameExcept} from '../src/lib/immutable-sharing.ts';
import {cellKey} from '../src/lib/map-geometry.ts';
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
 const {shop,station}=cityOf(before),next=publication(before),changes={moved:new Set([shop.id,station.id]),rebuilt:new Set<string>(),stationTracks:false};
 agree('publication',next,before,true);
 // Without these proofs every publication would validate the whole world again.
 assert(certifyCity(before,next,changes));assert(certifyStations(before,next,changes));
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

let seed=0;
const random=(n:number)=>{seed=Math.imul(seed^seed>>>15,2246822519)+0x6d2b79f5|0;return (seed>>>0)%n;};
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

Deno.test('random single corruptions get the verdict of full validation',async()=>{
 const pairs:[string,SnapshotRead,Draft][]=[];
 for(const name of ['train-move','economy-v16.json','city-population']){
  const before=await read(`./fixtures/${name}.before.json`),next=applyDelta(before,parseMessageValue(await json(`./fixtures/${name}.delta.json`)) as Delta);
  assert(next);pairs.push([name,before,next]);
 }
 const city=await read('../../protocol/fixtures/snapshot-city.json');pairs.push(['city',city,publication(city)]);
 seed=20261223;let refused=0;
 for(let i=0;i<600;i++){
  const [name,before,valid]=pairs[i%pairs.length],next={...valid,mixed:{...valid.mixed}};path='';
  const sections=['voxels','fleet','queue','stationGraph','city','economy'].filter(k=>next.mixed[k]),section=random(sections.length+1);
  if(section===sections.length)next.entities=corrupt(next.entities);else next.mixed[sections[section]]=corrupt(next.mixed[sections[section]]);
  agree(`${name} ${sections[section]??'entities'}${path}`,next,before);
  if(!validSnapshot({...next},before))refused++;
 }
 assert(refused>200&&refused<600,`${refused} refused`);
});

// Every kind of construction and removal, recorded from the game's own commands by
// ConstructionPublicationTests.cs: the world, its publications, and the last world.
async function construction() {
 const lines=(await Deno.readTextFile(new URL('./fixtures/construction.jsonl',import.meta.url))).trim().split('\n');
 const worlds=[immutable(snapshotRead(parseMessage(lines[0]) as Snapshot))];
 for(const line of lines.slice(1,-1)){const next=applyDelta(worlds.at(-1)!,parseMessage(line) as Delta);assert(next,`publication ${worlds.length}`);worlds.push(next as SnapshotRead);}
 return {worlds,last:snapshotRead(parseMessage(lines.at(-1)!) as Snapshot)};
}
const cellsOf=(entities:Draft)=>new Map((entities as Parameters<typeof occupancyOf>[0]).flatMap(e=>footprintCells(e).map(p=>[cellKey(p),e.id] as const)));

Deno.test('construction leads to the world of the server and carries its occupancy along',async()=>{
 const {worlds,last}=await construction(),{trainMotion:_a,...client}=worlds.at(-1)!,{trainMotion:_b,...server}=last;
 // Appended rows can stand at another place than in the server's own order.
 const sorted=(v:Draft):Draft=>Array.isArray(v)?v.map(sorted).sort((a,b)=>JSON.stringify(a)<JSON.stringify(b)?-1:1):
  v&&typeof v==='object'?Object.fromEntries(Object.keys(v).sort().map(k=>[k,sorted(v[k])])):v;
 const plain=(v:unknown)=>JSON.parse(JSON.stringify(v));
 assert.deepEqual(sorted(plain(client)),sorted(plain(server)));
 // The occupancy was changed in place by every publication, never filled again.
 assert.deepEqual([...occupancyOf(worlds.at(-1)!.entities!)].sort(),[...cellsOf(last.entities)].sort());
 // An earlier world is still a valid predecessor after its occupancy moved on.
 for(const [i,world] of worlds.entries())assert.deepEqual(occupancyOf(world.entities!),cellsOf(world.entities),`world ${i}`);
});

Deno.test('construction is proven from its own rows',async()=>{
 const {worlds}=await construction(),unproven:string[]=[];
 for(let i=1;i<worlds.length;i++){
  const before=worlds[i-1],next=worlds[i],changes=certifySpace(before,next);
  assert(certifyTerrain(before,next),`terrain ${i}`);assert(changes,`space ${i}`);assert(certifyCity(before,next,changes),`city ${i}`);
  if(!certifyStations(before,next,changes))unproven.push(`stations ${i}`);
  if(!certifyMixedQueue(before,next))unproven.push(`queue ${i}`);
 }
 // Only an edited station or platform is worth validating all (few) stations again.
 assert.deepEqual(unproven,['stations 5','stations 6','stations 14','stations 15']);
 // Removing owners that are not terrain keeps the terrain rows themselves.
 assert(worlds.slice(1).some((w,i)=>w.entities!.length<worlds[i].entities!.length&&w.terrain!.occupants===worlds[i].terrain!.occupants));
});

// Each case breaks one rule between rows and keeps everything else consistent, so that
// only the check of that rule can refuse it.
Deno.test('rows that refer to changed rows are checked with them',async()=>{
 const {worlds}=await construction(),built=worlds[9];
 const edited=(world:SnapshotRead,change:(n:Draft,m:Draft)=>void):Draft=>{
  const revision=plus(world.revision),n:Draft={...world,revision,mixed:{...world.mixed,geometryRevision:revision}};
  change(n,n.mixed);return n;
 };
 const settled=(world:SnapshotRead,change:(n:Draft,m:Draft)=>void)=>{const n=immutable(edited(world,change)) as SnapshotRead;assert(validSnapshot(n));return n;};
 const entity=(n:Draft,id:string,change:(e:Draft)=>Draft=e=>e)=>{n.entities=edit(n.entities,id,e=>({...change(e),revision:plus(e.revision)}));};
 const without=(rows:Draft[],id:string)=>rows.filter(r=>(r.id??r.providerId??r.ownerId)!==id);
 const voxel=(m:Draft,ownerId:string,change:(v:Draft)=>Draft)=>{m.voxels=m.voxels.map((v:Draft)=>v.ownerId===ownerId?change(v):v);};
 const graph=(m:Draft,change:(g:Draft)=>Draft)=>{m.stationGraph={...m.stationGraph,...change(m.stationGraph)};};
 const farm=built.mixed!.city!.ground[0].id,house=built.mixed!.city!.structures.find(s=>s.location.x===28)!.id,station=built.mixed!.stationGraph!.buildings[0].id;
 const track=built.mixed!.voxels.find(v=>v.position.x===22&&v.position.y===16)!.ownerId;
 const waiting=settled(built,(_,m)=>graph(m,g=>({listeners:[...g.listeners,{providerId:track,stations:[],provider:null}]})));
 const served=settled(built,(_,m)=>graph(m,g=>({listeners:g.listeners.map((l:Draft)=>l.providerId===farm?{...l,stations:[station]}:l),listenerMemberships:[{stationId:station,providers:[farm]}]})));
 const cases:[string,SnapshotRead,Draft][]=[
  ['terrain that only its entities remember',worlds[1],edited(worlds[1],n=>{n.terrain={...n.terrain,occupants:[]};})],
  ['ground that no longer meets its neighbors',built,edited(built,n=>{n.terrain={...n.terrain,cells:n.terrain.cells.map((c:Draft,i:number)=>i===1000?{...c,ground:c.ground+1}:c)};})],
  ['a building on another one',worlds[8],edited(built,(n,m)=>{
   const at=m.city.structures.find((s:Draft)=>s.location.x===24).location;
   entity(n,house,e=>({...e,anchor:at}));m.city={...m.city,structures:edit(m.city.structures,house,s=>({...s,location:at,revision:plus(s.revision)}))};
  })],
  ['new owners that the allocator has not issued',worlds[6],edited(worlds[7],(_,m)=>{m.nextEntityId=worlds[6].mixed!.nextEntityId;})],
  ['a pier whose bridge moved away',built,edited(built,(n,m)=>{
   const id=m.voxels.find((v:Draft)=>v.kind==='pier').supportedOwnerId,at={x:24,y:16,z:6};
   entity(n,id,e=>({...e,anchor:at}));voxel(m,id,v=>({...v,position:at}));
  })],
  ['a platform without its yard',built,edited(built,(n,m)=>{
   const id=m.stationGraph.platforms[0].yards[0].trafficOwnerId;
   entity(n,id);voxel(m,id,v=>({...v,traffic:{...v.traffic,platform:null}}));
  })],
  ['a listener that lost its owner',waiting,edited(waiting,(n,m)=>{n.entities=without(n.entities,track);m.voxels=m.voxels.filter((v:Draft)=>v.ownerId!==track);})],
  ['a station with a listener that left it',served,edited(served,(_,m)=>graph(m,g=>({listeners:g.listeners.map((l:Draft)=>l.providerId===farm?{...l,stations:[]}:l)})))],
  ['a farm without its producer',built,edited(built,(_,m)=>{m.city={...m.city,producers:without(m.city.producers,farm)};graph(m,g=>({listeners:without(g.listeners,farm)}));})],
  ['a producer without its farm',built,edited(built,(n,m)=>{n.entities=without(n.entities,farm);m.city={...m.city,ground:without(m.city.ground,farm)};graph(m,g=>({listeners:without(g.listeners,farm)}));})],
  ['a tunnel that remembers another slope',built,edited(built,(n,m)=>{
   const id=m.voxels.find((v:Draft)=>v.traffic?.rail?.terrainBackup).ownerId;
   entity(n,id);voxel(m,id,v=>{const rail=v.traffic.rail,b=rail.terrainBackup;return {...v,traffic:{...v.traffic,rail:{...rail,terrainBackup:{...b,ne:b.ne+1}}}};});
  })],
  ['an action that nothing expects',built,edited(built,(_,m)=>{const q=m.queue,order=q.nextOrder;
   m.queue={nextOrder:plus(order),pending:[...q.pending,{registration:order,order,dueMinute:plus(q.pending.at(-1).dueMinute),handlerId:'train/9999',interval:'0'}]};})],
 ];
 for(const [name,before,next] of cases)agree(name,next,before,false);
});

Deno.test('corrupted construction gets the verdict of full validation',async()=>{
 const {worlds}=await construction();seed=20261224;
 // Mostly rows that the publication changed, or rows it removed.
 const rows=(now:Draft[],old:Draft[]):Draft[]=>{
  const {gone,fresh}=rowChanges(old,now),result=now.slice(),touched=fresh.filter(row=>row&&typeof row==='object');
  if(!now.length&&!gone.length)return result;
  const i=touched.length&&random(4)?now.indexOf(touched[random(touched.length)]):random(now.length||1),op=random(9);path+=`[${i}]/${op}`;
  if(gone.length&&(op===0||!now.length))result.push(gone[random(gone.length)]);
  else if(op===1)result.splice(i,1);
  else if(op===2)result.push(result[i]);
  else if(op===3&&gone.length)result[i]=gone[random(gone.length)];
  else result[i]=corrupt(result[i]);
  return result;
 };
 let refused=0,cases=0;
 for(let round=0;round<30;round++)for(let i=1;i<worlds.length;i++){
  const before:Draft=worlds[i-1],next:Draft={...worlds[i],mixed:{...worlds[i].mixed},terrain:{...worlds[i].terrain}},m=next.mixed,p=before.mixed;path='';
  const inside=(name:string)=>{
   const keys=Object.keys(m[name]).filter(k=>Array.isArray(m[name][k])&&(m[name][k].length||p[name][k].length)),k=keys[random(keys.length)];
   path=`${name}.${k}`;if(k)m[name]={...m[name],[k]:rows(m[name][k],p[name][k])};
  };
  switch(random(9)){
   case 0:case 1:path='entities';next.entities=rows(next.entities,before.entities);break;
   case 2:case 3:path='voxels';m.voxels=rows(m.voxels,p.voxels);break;
   case 4:inside('city');break;
   case 5:inside('stationGraph');break;
   case 6:path='queue';m.queue={...m.queue,pending:rows(m.queue.pending,p.queue.pending)};break;
   case 7:path='occupants';next.terrain.occupants=rows(next.terrain.occupants,before.terrain.occupants);break;
   default:path='slopes';m.slopes=rows(m.slopes,p.slopes);
  }
  agree(`publication ${i} ${path}`,next,before);cases++;
  if(!validSnapshot({...next},before))refused++;
 }
 assert(refused>cases/3&&refused<cases,`${refused} of ${cases} refused`);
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

const frozenThroughout=(value:unknown,path='state'):void=>{
 if(!value||typeof value!=='object')return;
 assert(isImmutable(value),`${path} is not immutable`);
 for(const [key,child] of Object.entries(value))frozenThroughout(child,`${path}.${key}`);
};
Deno.test('every publication is frozen throughout, down to its smallest rows',async()=>{
 for(const [i,world] of (await construction()).worlds.entries())frozenThroughout(world,`publication ${i}`);
 // A frozen outside proves nothing about the inside.
 frozenThroughout(immutable(Object.freeze({small:{x:1},rows:Object.freeze([{at:{x:1}}])})));
});

Deno.test('long arrays are recorded instead of frozen, and only a recorded one counts as immutable',()=>{
 const rows=()=>Array.from({length:100},(_,i)=>({id:i})),read=immutable({long:rows(),short:[{id:0}]});
 assert(isImmutable(read.long)&&!Object.isFrozen(read.long)&&Object.isFrozen(read.long[0]));
 assert(Object.isFrozen(read.short)&&Object.isFrozen(read));
 // A copy or an array nobody vouched for must not be trusted by identity.
 assert(!isImmutable(rows())&&!isImmutable(read.long.slice())&&isImmutable(Object.freeze(rows())));
 assert(isImmutable(recordImmutable(rows())));
});
Deno.test('client code asks isImmutable, because Object.isFrozen misses recorded arrays',async()=>{
 const root=new URL('../src/',import.meta.url),found:string[]=[];
 const scan=async(dir:URL):Promise<void>=>{
  for await(const entry of Deno.readDir(dir)){
   if(entry.isDirectory)await scan(new URL(entry.name+'/',dir));
   else if(/\.(ts|svelte)$/.test(entry.name)&&entry.name!=='immutable-sharing.ts'&&(await Deno.readTextFile(new URL(entry.name,dir))).includes('Object.isFrozen'))found.push(entry.name);
  }
 };
 await scan(root);assert.deepEqual(found,[]);
});

Deno.test('freezing records large values only and does not walk them again',()=>{
 const calls=(target:Draft,name:string,run:()=>void)=>{
  const original=target[name];let n=0;target[name]=function(this:unknown,...args:unknown[]){n++;return original.apply(this,args);};
  try{run();}finally{target[name]=original;}
  return n;
 };
 // One entry per row or car position made V8 stop the page to rebuild the table.
 const cells=Array.from({length:5000},()=>({ground:2,surface:'natural'})),cars=Array.from({length:5000},(_,i)=>({carId:String(i),from:{position:{x:i,y:0,z:0}}}));
 const state={terrain:{cells},cars,wide:{sites:Array.from({length:20},()=>({x:0}))}};
 const recorded=calls(WeakSet.prototype,'add',()=>immutable(state));
 assert(recorded>0&&recorded<10,`${recorded} values recorded`);frozenThroughout(state);
 const frozen=calls(Object,'freeze',()=>immutable({...state,terrain:{...state.terrain},tick:'1'}));
 assert(frozen<10,`${frozen} values frozen again`);
});
