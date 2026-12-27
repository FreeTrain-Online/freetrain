import { bundledCatalog } from './helpers/prepared-content.ts';
import { shareSnapshotValidation } from '../src/lib/world-identity.ts';
import {shareTerrainValidation} from '../src/lib/terrain-state.ts';
import {trainSceneFixture} from './helpers/train-scene.ts';
import assert from 'node:assert/strict';
import {trainCarLayer,carOutgoing} from '../src/lib/train-renderer.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {TrainCompositor,addDamage} from '../src/lib/train-compositor.ts';
import {TerrainOperationIndex} from '../src/lib/terrain-operation-index.ts';
import {movingCarLayer,type MovingCar} from '../src/lib/train-motion.ts';
import {RailwayRenderPlan} from '../src/lib/railway-renderer.ts';
import {RecipeImageCache,type RenderCatalog,type Variant} from '../src/lib/content-recipes.ts';
import {WorldSpace} from '../src/lib/map-geometry.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {immutable} from '../src/lib/protocol.ts';
import type {Snapshot,Definition} from '../src/generated/contracts.ts';
const catalog=bundledCatalog() as RenderCatalog;
const fixtures=JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/train-fixtures.json',import.meta.url)));
const source=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-fleet.json',import.meta.url))) as Snapshot;
const stocks=catalog.renderRecipes.filter(r=>r.handler==='train-composition');
const definition=(id:string):Definition=>({packId:catalog.packId,contributionId:id,recipeId:id});
const day:Variant={season:'spring',night:false};
const cache=(decoded=new Set<string>())=>new RecipeImageCache(async media=>{
 decoded.add(media.url);const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;
 return {image:{} as CanvasImageSource,width:b.width,height:b.height};
});
const sceneFixture=(stock=stocks[0],reversed=false)=>trainSceneFixture(source,catalog,stock,reversed);
Deno.test('all 448 independent source car poses retain exact crops, sixteen angles, curve/ramp anchors and independent reversal',()=>{
 const recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
 for(const row of fixtures.groups.rendering.cases){
  const i=row.input,e=row.expected,recipe=recipes.get(i.recipe)!,before=JSON.stringify(recipe);
  const l=trainCarLayer(recipe,'car',[1,2,3],i.heading,i.isReversed,i.outgoing,i.kind==='slope'?{climb:i.climb,level:i.level}:undefined);
  assert.deepEqual(l.frame.rectangle,e.rectangle,row.id);assert.deepEqual(l.frame.anchor,e.offset.map((n:number)=>n===0?0:-n),row.id);
  assert.deepEqual(l.position,[1,2,3]);assert.equal(l.entityId,'car');assert.equal(JSON.stringify(recipe),before);
 }
});
Deno.test('every bundled formation and car including both tails/colors renders and alpha-picks stable train/car IDs in all eight variants',async()=>{
 const recipes=new Set<string>();
 for(const stock of stocks)for(const reversed of [false,true])for(const season of ['spring','summer','autumn','winter'] as const)for(const night of [false,true]){
  const s=sceneFixture(stock,reversed);assert(validSnapshot(s),stock.id);const before=JSON.stringify(s);
  const scene=await TerrainScene.prepare(s,catalog,cache(),{season,night},5),ops=scene.operations.filter(o=>o.target.kind==='train');
  assert.equal(ops.length,3);for(const op of ops){assert('layer' in op);assert(op.target.kind==='train');recipes.add(op.layer.recipeId);
   const [x,y,z]=op.layer.position,[ax,ay]=op.layer.frame.anchor!,mask=catalog.masks[op.layer.frame.masks![`${season}/${night?'night':'day'}`]];let hit=false;
   for(let b=0;b<32&&!hit;b++)for(let a=0;a<32&&!hit;a++)if(mask[b][a]==='1'){
    const p={x:16*(x+y)-ax+a+.5,y:8*(y-x)-16*z-ay+b+.5};const picked=scene.pick(p,{x:0,y:0,zoom:1});
    if(picked?.kind==='train'&&picked.carId===op.target.carId){assert.equal(picked.id,'17');hit=true;}
   }assert(hit,op.layer.recipeId);
  }
  assert.equal(JSON.stringify(s),before);assert.equal((await TerrainScene.prepare(s,catalog,cache(),{season,night},1)).operations.filter(o=>o.target.kind==='train').length,0);
 }assert.equal(recipes.size,8);
});
Deno.test('live cars preserve Traffic rail/accessory foreground occlusion for bridges, girders, tunnels, garages, both signals and poles',async()=>{
 const {railwayProfile}=await import('../src/lib/mixed-state.ts');
 const handlers=['bridge','girder','tunnel','garage','signal'];
 const bindings=railwayProfile.bindings.filter(b=>handlers.includes(b.handler));assert(bindings.length>5);
 for(const b of bindings)for(const season of ['spring','summer','autumn','winter'] as const)for(const night of [false,true]){
  const s=sceneFixture(),v=s.mixed!.voxels[0],r=v.traffic!.rail!;r.definition=b.reference;r.variant=0;r.direction=0;
  if(b.handler==='tunnel')r.terrainBackup={ne:0,se:0,sw:0,nw:0};
  // Art dispatch fixture: domain legality for each subtype is covered by P4;
  // retain real fleet occupancy and validate composed plan order here.
  const plan=new RailwayRenderPlan(s,catalog,{season,night}),space=new WorldSpace(16,32,6),st=space.storage(v.position);
  const ops=plan.operations(st.v*16+st.h,5,0,true,2).filter(o=>o.target.position.z===2);
  const car=ops.findIndex(o=>o.target.kind==='train');assert(car>=0,b.handler);
  for(const [i,op] of ops.entries())if(op.target.kind==='railway'&&'layer' in op){
   assert((op.layer.frame.stage??20)<30?i<car:i>car,b.handler);
  }
 }
});
Deno.test('junction drawing follows the actual predecessor route while a simple head stays straight',()=>{
 const s=sceneFixture(),t=s.mixed!.fleet!.trains[0],r=s.mixed!.voxels[1].traffic!.rail!;r.pattern=27;
 t.cars[1].state.heading=4;r.definition=definition('system:pattern/27');
 t.cars[0].state.location={...t.cars[1].state.location!,y:t.cars[1].state.location!.y+1};
 assert.equal(carOutgoing(s,t,1,r,'junction'),4);
 t.cars[0].state.location!.x--;assert.equal(carOutgoing(s,t,1,r,'junction'),5);
 t.cars[0].state.heading=4;assert.equal(carOutgoing(s,t,0,r,'junction'),4);
});
Deno.test('tunnel occlusion uses complete neighbor topology and invalidates a portal when its neighbor changes',async()=>{
 const {railwayProfile}=await import('../src/lib/mixed-state.ts');
 const s=sceneFixture(),tunnel=railwayProfile.bindings.find(b=>b.handler==='tunnel')!;
 for(const v of s.mixed!.voxels)Object.assign(v.traffic!.rail!,{definition:tunnel.reference,variant:1,terrainBackup:{ne:0,se:0,sw:0,nw:0}});
 const before=new RailwayRenderPlan(s,catalog,day),space=new WorldSpace(16,32,6);
 const column=(i:number)=>{const p=space.storage(s.mixed!.voxels[i].position);return p.v*16+p.h;};
 const kinds=(plan:RailwayRenderPlan,i:number)=>plan.operations(column(i),5,0,true,2).filter(o=>'layer' in o&&o.target.kind==='railway').map(o=>'tunnel' in o?o.tunnel:undefined);
 assert.deepEqual(kinds(before,0),['interior','interior']);assert.deepEqual(kinds(before,2),['portal','portal']);
 const next=structuredClone(s);next.mixed!.voxels[1].traffic!.rail={...sceneFixture().mixed!.voxels[1].traffic!.rail!};
 const after=new RailwayRenderPlan(next,catalog,day);
 assert.deepEqual(kinds(after,0),['portal','portal']);assert.deepEqual(kinds(before,0),['interior','interior']);
 assert.deepEqual(new Set(after.changedColumns(before)),new Set([column(0),column(1)]));
});
Deno.test('choice-junction heads render without evaluating shared controllers',()=>{
 const s=sceneFixture(),t=s.mixed!.fleet!.trains[0],r=s.mixed!.voxels[0].traffic!.rail!;
 r.pattern=27;r.definition=definition('system:pattern/27');t.cars[0].state.heading=4;
 for(const kind of ['timetable','delegation','simple']) {
  t.controllerId=s.mixed!.fleet!.controllers.find(c=>c.kind===kind)!.id;
  const before=JSON.stringify(s);assert.equal(carOutgoing(s,t,0,r,'junction'),4);assert.equal(JSON.stringify(s),before);
 }
});
Deno.test('motion/reversal changes only dependent columns, reuses decoded assets and clears old Inside slots on withdrawal/Outside',async()=>{
 const decoded=new Set<string>(),images=cache(decoded),s=sceneFixture(stocks[3]);
 // Move a car onto existing track; moving its entire Traffic voxel would also
 // build/remove track and correctly invalidate neighboring grid masks.
 const destination=structuredClone(s.mixed!.voxels[0]);destination.ownerId='30';destination.position.y--;destination.traffic!.car=null;
 const owner=structuredClone(s.entities![0]);owner.id='30';owner.anchor=destination.position;
 s.entities!.push(owner);s.mixed!.voxels.push(destination);s.mixed!.nextEntityId='31';
 const before=await TerrainScene.prepare(s,catalog,images,day,5),count=decoded.size;
 const after=structuredClone(s);after.revision='7';after.mixed!.geometryRevision='7';
 const train=after.mixed!.fleet!.trains[0],car=train.cars[0];car.state.location={...destination.position};
 after.mixed!.voxels.at(-1)!.traffic!.car=after.mixed!.voxels[0].traffic!.car;after.mixed!.voxels[0].traffic!.car=null;
 const moved=await TerrainScene.prepare(after,catalog,images,day,5,before);assert.equal(decoded.size,count);
 // An ordinary car move must not inspect the complete terrain operation list
 // to rediscover unchanged static grid masks (the large-map regression).
 const originalOperations=before.operations;let reads=0;
 Object.defineProperty(before,'operations',{configurable:true,get(){reads++;return originalOperations;}});
 const columns=moved.changedColumns(before)!;assert.equal(columns.length,2);assert.equal(reads,0);
 assert(columns.every(i=>moved.sameMaskedGround(i,before)),'Car motion must not consume the mask rebuild budget');
 Object.defineProperty(before,'operations',{configurable:true,writable:true,value:originalOperations});
 const old=before.operations.find(o=>o.target.kind==='train'&&o.target.carId==='19');
 assert.equal(moved.operations.find(o=>o.target.kind==='train'&&o.target.carId==='19'),old);
 const outside=structuredClone(after);outside.mixed!.voxels.at(-1)!.traffic!.car=null;outside.mixed!.fleet!.trains[0].cars[0].state.kind='outside';
 // The pure plan does not draw unplaced/Outside state without a Traffic slot.
 const plan=new RailwayRenderPlan(outside,catalog,day);assert.equal(plan.layers.filter(l=>l.entityId==='18').length,0);
 const reversed=structuredClone(s),t=reversed.mixed!.fleet!.trains[0];t.isReversed=true;t.cars.reverse();
 for(const c of t.cars)c.state.heading=4;
 const turned=await TerrainScene.prepare(reversed,catalog,images,day,5,before);
 // Reverse travel plus reverse formation preserves the physical body facing.
 assert.deepEqual(turned.changedColumns(before),[]);
});
// Live reads are frozen and keep unchanged rows: successor plans reuse those columns.
const voxelColumns=(read:Snapshot)=>{
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 return [...new Set(read.mixed!.voxels.map(v=>{const p=space.storage(v.position);return p.v*read.map.width+p.h;}))];
};
const assertFresh=(plan:RailwayRenderPlan,read:Snapshot)=>{
 const fresh=new RailwayRenderPlan(structuredClone(read),catalog,day);
 assert.deepEqual(plan.layers,fresh.layers);assert.deepEqual(plan.changedColumns(fresh),[]);
 for(const i of voxelColumns(read))assert.deepEqual(plan.operations(i,5,0,true,2),fresh.operations(i,5,0,true,2));
};
Deno.test('a frozen successor plan keeps untouched columns and matches a fresh plan after a car move',async()=>{
 const s=sceneFixture(stocks[3]);
 const track=(id:string,dy:number)=>{
  const v=structuredClone(s.mixed!.voxels[0]);v.ownerId=id;v.position.y-=dy;v.traffic!.car=null;
  const owner=structuredClone(s.entities![0]);owner.id=id;owner.anchor=v.position;s.entities!.push(owner);s.mixed!.voxels.push(v);
 };
 track('30',1);track('31',2);s.mixed!.nextEntityId='32';
 const before=immutable(s),beforePlan=new RailwayRenderPlan(before,catalog,day);
 const voxels=before.mixed!.voxels,train=before.mixed!.fleet!.trains[0],destination=voxels.length-2;
 const car=train.cars[0],moved={...train,cars:[{...car,state:{...car.state,location:voxels[destination].position}},...train.cars.slice(1)]};
 const after=immutable({...before,revision:'7',mixed:{...before.mixed!,geometryRevision:'7',
  voxels:voxels.map((v,i)=>i===0?{...v,traffic:{...v.traffic!,car:null}}:i===destination?{...v,traffic:{...v.traffic!,car:voxels[0].traffic!.car}}:v),
  fleet:{...before.mixed!.fleet!,trains:[moved]}}});
 const plan=new RailwayRenderPlan(after,catalog,day,beforePlan);
 assertFresh(plan,after);
 const space=new WorldSpace(16,32,6),index=(v:typeof voxels[number])=>{const p=space.storage(v.position);return p.v*16+p.h;};
 // The empty track keeps its operations; the cars' columns are rebuilt.
 const untouched=index(voxels.at(-1)!);
 assert(plan.operations(untouched,5,0,true,2).every((op,i)=>op===beforePlan.operations(untouched,5,0,true,2)[i]));
 assert.deepEqual(new Set(plan.changedColumns(beforePlan)),new Set([index(voxels[0]),index(voxels[destination])]));
 assert.notEqual(plan.operations(index(voxels[1]),5,0,true,2)[0],beforePlan.operations(index(voxels[1]),5,0,true,2)[0]);
 // Mutable fixtures are never reused by identity.
 const mutable=structuredClone(s),mutablePlan=new RailwayRenderPlan(mutable,catalog,day);
 mutable.mixed!.voxels.at(-1)!.traffic!.rail!.pattern=11;mutable.mixed!.voxels.at(-1)!.traffic!.rail!.definition=definition('system:pattern/11');
 assertFresh(new RailwayRenderPlan(mutable,catalog,day,mutablePlan),mutable);
 // The scene adopts the same damage as with unshared rows.
 const images=cache(),scene=await TerrainScene.prepare(before,catalog,images,day,5);
 const shared=await TerrainScene.prepare(after,catalog,images,day,5,scene),copied=await TerrainScene.prepare(structuredClone(after),catalog,images,day,5,scene);
 assert.deepEqual(new Set(shared.changedColumns(scene)),new Set(copied.changedColumns(scene)));
 const fresh=async(read:Snapshot)=>(await TerrainScene.prepare(structuredClone(read),catalog,images,day,5)).operations;
 // Cached bounds are hidden: they never change an operation's structure.
 for(const op of shared.operations)shared.boundsFor(op);
 assert.deepEqual(shared.operations,await fresh(after));
 // A live publication also certifies the terrain: columns without the car are taken as they are.
 const certified=immutable({...after});shareTerrainValidation(before,certified);shareSnapshotValidation(before,certified);
 const kept=await TerrainScene.prepare(certified,catalog,images,day,5,scene);
 assert.deepEqual(kept.operations,await fresh(after));assert.deepEqual(new Set(kept.changedColumns(scene)),new Set(shared.changedColumns(scene)));
 // Changed track art in a reused column replaces its grid masks too.
 const bent=immutable({...after,mixed:{...after.mixed!,voxels:after.mixed!.voxels.map((v,i,all)=>i===all.length-1?
  {...v,traffic:{...v.traffic!,rail:{...v.traffic!.rail!,pattern:11,definition:definition('system:pattern/11')}}}:v)}});
 const bentShared=await TerrainScene.prepare(bent,catalog,images,day,5,shared),bentCopied=await TerrainScene.prepare(structuredClone(bent),catalog,images,day,5,shared);
 assert.deepEqual(bentShared.operations,await fresh(bent));
 assert.deepEqual(new Set(bentShared.changedColumns(shared)),new Set(bentCopied.changedColumns(shared)));
});
Deno.test('a reused column follows a changed tunnel neighbor and speed limits',async()=>{
 const {railwayProfile}=await import('../src/lib/mixed-state.ts');
 const s=sceneFixture(),tunnel=railwayProfile.bindings.find(b=>b.handler==='tunnel')!;
 for(const v of s.mixed!.voxels){v.traffic!.car=null;Object.assign(v.traffic!.rail!,{definition:tunnel.reference,variant:1,terrainBackup:{ne:0,se:0,sw:0,nw:0}});}
 s.mixed!.fleet!.trains[0].cars.forEach(c=>{c.state={kind:'outside',location:null,heading:null,countdown:null} as unknown as typeof c.state;});
 const before=immutable(s),beforePlan=new RailwayRenderPlan(before,catalog,day),voxels=before.mixed!.voxels;
 const plain=sceneFixture().mixed!.voxels[1].traffic!.rail!;
 const after=immutable({...before,mixed:{...before.mixed!,voxels:voxels.map((v,i)=>i===1?{...v,traffic:{...v.traffic!,rail:plain}}:v)}});
 const plan=new RailwayRenderPlan(after,catalog,day,beforePlan);
 assertFresh(plan,after);
 const space=new WorldSpace(16,32,6),column=(i:number)=>{const p=space.storage(voxels[i].position);return p.v*16+p.h;};
 assert.deepEqual(new Set(plan.changedColumns(beforePlan)),new Set([column(0),column(1)]));
 const first=(p:RailwayRenderPlan,i:number)=>p.operations(column(i),5,0,true,2)[0];
 assert.equal(first(plan,2),first(beforePlan,2));assert.notEqual(first(plan,0),first(beforePlan,0));
 // A changed speed limit set is a new context: nothing is reused.
 const limited=immutable({...after,mixed:{...after.mixed!,speedLimits:{low:[voxels[2].position],medium:[],fast:[]}}});
 const slow=new RailwayRenderPlan(limited,catalog,day,plan);
 assertFresh(slow,limited);assert.deepEqual(slow.changedColumns(plan),[column(2)]);assert.notEqual(first(slow,0),first(plan,0));
});
Deno.test('offscreen and height-cut cars preflight exact recipes/variants and image failures never substitute a sprite',async()=>{
 const s=trainSceneFixture(source,catalog,stocks[0],false,200,100),id=s.mixed!.fleet!.trains[0].cars[0].definition.recipeId,before=JSON.stringify(s);
 await assert.rejects(()=>TerrainScene.prepare(s,{...catalog,renderRecipes:catalog.renderRecipes.filter(r=>r.id!==id)},cache(),day,1),/Car binding unavailable/);
 const missing=structuredClone(catalog),recipe=missing.renderRecipes.find(r=>r.id===id)!;
 for(const f of recipe.frames)delete f.masks!['spring/day'];
 await assert.rejects(()=>TerrainScene.prepare(s,missing,cache(),day,1),/Car variant unavailable/);
 // P10-10 (owner direction, 17 December): an image failure never fails the world; the car draws as the red X placeholder.
 const {missingAssets}=await import('../src/lib/missing-assets.ts');missingAssets.clear();
 const broken=new RecipeImageCache(()=>Promise.reject(new Error('missing sheet')));
 const scene=await TerrainScene.prepare(s,catalog,broken,day,5);assert.equal(JSON.stringify(s),before);
 const ops=[...scene.viewportOperations({x:0,y:0,zoom:1},8000,8000)].flat(),cars=ops.filter(o=>o.target.kind==='train'&&'layer' in o);
 assert(cars.length>0);const draws:unknown[]=[];let strokes=0;
 scene.paintOperations(new Proxy({drawImage:(...a:unknown[])=>draws.push(a),stroke:()=>{strokes++;},getTransform:()=>({a:1})},{get:(t,k)=>Reflect.get(t,k)??(()=>{})}) as unknown as CanvasRenderingContext2D,{x:0,y:0,zoom:1},1e6,1e6,cars);
 assert.equal(draws.length,0);assert(strokes>0,'Placeholders are drawn');assert(missingAssets.list.some(e=>e.contributionId===id&&e.kind==='picture'));missingAssets.clear();
});

Deno.test('cars outside the view are not replayed but still count, stay hidden and report their position',async()=>{
 const s=sceneFixture(),scene=await TerrainScene.prepare(s,catalog,cache(),day,5),train=s.mixed!.fleet!.trains[0],centerX=new WorldSpace(16,32,6).centerX;
 const cars:MovingCar[]=train.cars.map(c=>{const from={position:c.state.location!,heading:0,outgoing:0,reversed:false};
  return {trainId:train.id,carId:c.id,from,to:{...from,position:{...from.position,y:from.position.y-1}},progress:.25};});
 let copies=0,queries=0;
 const ctx={getTransform:()=>({a:1}),drawImage:()=>copies++} as unknown as CanvasRenderingContext2D;
 const compositor=new TrainCompositor(),bounds=scene.boundsFor.bind(scene);
 const draw=(moving:MovingCar[])=>compositor.draw(ctx,{x:-5000,y:0,zoom:1},300,200,scene,scene.operations,catalog,moving,16,centerX);
 draw([]);scene.boundsFor=op=>{queries++;return bounds(op);};
 assert.deepEqual(draw(cars),{cars:3,operations:0});
 assert.equal(copies,0);assert.equal(queries,3,'only the raster car is measured');
 for(const car of cars) {
  const original=scene.operations.find(o=>o.target.kind==='train'&&o.target.carId===car.carId)!;assert('layer' in original);
  const [x,y,z]=movingCarLayer(catalog.renderRecipes.find(r=>r.id===original.layer.recipeId)!,car,centerX).position;
  assert.deepEqual(compositor.position(car.carId),{x:x+centerX,y,z});
 }
 // The next frame reports new progress, and a car that stopped moving has none.
 draw([{...cars[0],progress:.75}]);
 assert.notDeepEqual(compositor.position(cars[0].carId),undefined);
 assert(compositor.position(cars[0].carId)!.y<cars[0].from.position.y-.6);
 assert.equal(compositor.position(cars[1].carId),undefined);
});
Deno.test('overlapping damage joins only where one replay is cheaper, and every box stays covered',()=>{
 const box=(x:number,y:number,w=40,h=30)=>({left:x,top:y,right:x+w,bottom:y+h});
 const add=(boxes:ReturnType<typeof box>[])=>{const damage:ReturnType<typeof box>[]=[];for(const b of boxes)addDamage(damage,b);
  for(const b of boxes) {
   // Whole boxes stay in one replay, so no sprite is cut at a seam of its own damage.
   assert(damage.some(d=>d.left<=b.left&&d.top<=b.top&&d.right>=b.right&&d.bottom>=b.bottom));
  }return damage;};
 assert.equal(add([box(0,0),box(0,0),box(5,3,10,10)]).length,1,'contained boxes join');
 assert.equal(add([box(0,0),box(16,8)]).length,1,'neighboring cars join');
 assert.equal(add([box(0,0),box(200,0)]).length,2,'separate trains stay separate');
 assert.equal(add([box(0,0,600,30),box(300,20,40,400)]).length,2,'crossing trains do not fill the corner between them');
 const long=Array.from({length:20},(_,i)=>box(16*i,8*i)),area=(b:ReturnType<typeof box>)=>(b.right-b.left)*(b.bottom-b.top);
 const damage=add(long);assert(damage.length>1);
 assert(damage.reduce((sum,b)=>sum+area(b),0)<area(long.reduce((a,b)=>({...a,right:b.right,bottom:b.bottom})))*.7,'a diagonal train must not replay its bounding rectangle');
});
Deno.test('moving cars stay behind a multi-voxel station building on the near side when crossing tile boundaries',async()=>{
 const {bundledProfiles}=await import('../src/lib/content-profiles.ts');
 const d=bundledProfiles.stationProfile.definitions.find(entry=>entry.reference.recipeId==='{000B7EA8-D97B-4BD0-899F-B3808E7339AF}')!;
 const space=new WorldSpace(24,48,6),location=space.location({h:8,v:20,z:2}),trackX=location.x+d.sizeX;
 const s=trainSceneFixture(source,catalog,stocks[0],false,24,48),mixed=s.mixed!,train=mixed.fleet!.trains[0],car=train.cars[0];
 train.cars=[car];car.state.location={x:trackX,y:location.y+2,z:location.z};car.state.heading=4;
 const template=structuredClone(mixed.voxels[0]),entityTemplate=structuredClone(s.entities![0]);
 mixed.voxels=[];s.entities=[];
 for(let i=0;i<4;i++){
  const id=String(i+1),position={x:trackX,y:location.y+1+i,z:location.z},v=structuredClone(template);
  v.ownerId=id;v.position=position;
  v.traffic!.rail={...v.traffic!.rail!,pattern:10,definition:{packId:catalog.packId,contributionId:'system:pattern/10',recipeId:'system:pattern/10'}};
  v.traffic!.car=i===1?{trainId:train.id,carId:car.id,definition:car.definition}:null;
  mixed.voxels.push(v);s.entities.push({...structuredClone(entityTemplate),id,anchor:position});
 }
 const footprint=[];
 for(let x=0;x<d.sizeX;x++)for(let y=0;y<d.sizeY;y++)for(let z=0;z<d.height;z++)footprint.push({offset:{x,y,z},transparent:false});
 const log=()=>({today:0,yesterday:0,thisWeek:0,lastWeekPerDay:0});
 s.entities.push({id:'40',revision:'0',definition:d.reference,anchor:location,owned:true,silentlyReclaimable:false,value:'0',footprint});
 mixed.stationGraph={nextStationName:2,nextPlatformName:1,platforms:[],passages:[],listeners:[],listenerMemberships:[],
  buildings:[{id:'40',revision:'0',definition:d.reference,location,name:'Station',children:[],
   passengers:{gone:0,accumulatedLoaded:0,accumulatedUnloaded:0},imports:log(),exports:log(),trains:log(),hourTimer:null,dayTimer:null}]};
 mixed.nextEntityId='50';
 const scene=await TerrainScene.prepare(s,catalog,cache(),day,5),compositor=new TrainCompositor();
 const recipe=catalog.renderRecipes.find(r=>r.id===car.definition.recipeId)!;
 const buildingOps=scene.operations.filter(o=>o.target.kind==='station');
 const carOp=scene.operations.find(o=>o.target.kind==='train')!;
 const view={x:0,y:0,zoom:1};
 const noop=new Proxy({getTransform:()=>({a:1}),setTransform:()=>{},clearRect:()=>{},fillRect:()=>{},save:()=>{},restore:()=>{},beginPath:()=>{},rect:()=>{},clip:()=>{},drawImage:()=>{},stroke:()=>{},fill:()=>{},closePath:()=>{},moveTo:()=>{},lineTo:()=>{},globalCompositeOperation:'source-over',fillStyle:'',imageSmoothingEnabled:false},{get:(t,k)=>Reflect.get(t,k)??(()=>{})});
 const originalOffscreen=globalThis.OffscreenCanvas;
 (globalThis as Record<string,unknown>).OffscreenCanvas=class{width:number;height:number;constructor(w:number,h:number){this.width=w;this.height=h;}getContext(){return noop;}};
 try{
  let checked=0,visible=0;
  for(const progress of [.49,.5,.51,.55]){
   const moving:MovingCar={trainId:train.id,carId:car.id,
    from:{position:{x:trackX,y:location.y+1,z:location.z},heading:4,outgoing:4,reversed:false},
    to:{position:{x:trackX,y:location.y+2,z:location.z},heading:4,outgoing:4,reversed:false},progress};
   compositor.draw(noop as unknown as CanvasRenderingContext2D,view,4000,4000,scene,scene.operations,catalog,[moving],space.horizontalSize,space.centerX);
   const sprite={target:carOp.target,layer:movingCarLayer(recipe,moving,space.centerX)};
   const box=scene.boundsFor(sprite);
   // The WebGL map paints the same car in one piece, less its covers.
   const {layers,hidden}=compositor.layers(view,4000,4000,scene,scene.operations,catalog,[moving],space.horizontalSize,space.centerX,new TerrainOperationIndex(scene,scene.operations));
   assert.deepEqual([...hidden],[car.id]);assert.equal(layers.length,1);
   for(let y=Math.floor(box.top);y<=Math.ceil(box.bottom);y++)for(let x=Math.floor(box.left);x<=Math.ceil(box.right);x++){
    const p={x:x+.5,y:y+.5};
    if(!scene.pickOperations(p,view,[sprite]))continue;
    const shows=!scene.pickOperations(p,view,layers[0].covers);visible+=+shows;
    assert.equal(compositor.pick(p,view)?.kind==='train',shows,`painted and picked cars differ at progress=${progress} (${x},${y})`);
    if(!scene.pickOperations(p,view,buildingOps))continue;
    checked++;
    assert.equal(compositor.pick(p,view)?.kind,'station',`car leaked over station at progress=${progress} (${x},${y})`);
   }
  }
  assert(checked>0&&visible>0);
 }finally{(globalThis as Record<string,unknown>).OffscreenCanvas=originalOffscreen;}
});

Deno.test('a car that the scene no longer holds slides off the map where its last track shows, painted and picked alike',async()=>{
 const read=sceneFixture(),train=read.mixed!.fleet!.trains[0],car=train.cars[0],space=new WorldSpace(16,32,6),view={x:200,y:200,zoom:1};
 // Move the train up to the edge: its first car has left, and the others follow.
 const column=car.state.location!;let edge=column.y;while(space.containsHorizontal({...column,y:edge-1}))edge--;
 const at=(n:number)=>({...column,y:edge-n});
 train.cars.forEach((c,i)=>{c.state=i?{kind:'inside',location:at(1-i),heading:0,countdown:null}:{kind:'outside',location:at(1),heading:0,countdown:100};});
 read.mixed!.voxels.forEach((v,i)=>{
  v.position=read.entities![i].anchor=at(-i);const c=train.cars[i+1];
  v.traffic!.car=c?{definition:c.definition,trainId:train.id,carId:c.id}:null;
 });
 assert(validSnapshot(read));
 const pose={heading:0,outgoing:0,reversed:false};
 for(const cut of [5,1])for(const progress of [0,.5,1]) {
  const scene=await TerrainScene.prepare(read,catalog,cache(),day,cut),index=new TerrainOperationIndex(scene,scene.operations),compositor=new TrainCompositor();
  assert(!index.cars.has(car.id));
  const moving=train.cars.map((c,i):MovingCar=>({trainId:train.id,carId:c.id,from:{...pose,position:at(-i)},to:{...pose,position:at(1-i)},progress,
   ...(i?{}:{edge:'leaving',definition:c.definition})}));
  const composed=compositor.layers(view,4000,4000,scene,scene.operations,catalog,moving,16,space.centerX,index),hidden=composed.hidden;
  const layers=composed.layers.filter(l=>l.op.target.kind==='train'&&l.op.target.carId===car.id);
  // A height cut below the track hides the car with it.
  if(cut<2){assert.equal(layers.length,0);assert(!hidden.has(car.id));continue;}
  assert.equal(layers.length,1);assert(!scene.lacksArt((layers[0].op as {layer:never}).layer));
  const box=scene.boundsFor(layers[0].op);let pixels=0,visible=0;
  for(let y=Math.floor(box.top);y<=box.bottom;y++)for(let x=Math.floor(box.left);x<=box.right;x++) {
   const p={x:view.x+x+.5,y:view.y+y+.5};if(!scene.pickOperations(p,view,[layers[0].op]))continue;
   const shows=!scene.pickOperations(p,view,layers[0].covers);pixels++;visible+=+shows;
   const picked=compositor.pick(p,view),name=`${progress} ${x},${y}`;
   // Where the car shows, only the car behind it can still lie in front.
   assert.equal(picked?.kind==='train',shows||picked?.kind==='train'&&picked.carId!==car.id,name);
   if(!shows)assert(picked?.kind!=='train'||picked.carId!==car.id,name);
  }
  assert(pixels>0);
  if(progress===1)assert.equal(visible,0);else if(progress===0)assert.equal(visible,pixels);else assert(visible>0&&visible<pixels);
 }
});
