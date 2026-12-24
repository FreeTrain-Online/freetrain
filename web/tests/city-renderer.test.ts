import { bundledCatalog } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import {cityScene,addCity,fixedDefinitions} from './helpers/city-scene.ts';
import {addRail,addStation} from './helpers/station-scene.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {CityRenderPlan} from '../src/lib/city-renderer.ts';
import {RecipeImageCache,type RenderCatalog,type Variant} from '../src/lib/content-recipes.ts';
import {WorldSpace} from '../src/lib/map-geometry.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {cityProfile} from '../src/lib/city-state.ts';
import {immutable} from '../src/lib/protocol.ts';
import {fenceDefinitions} from '../src/lib/fence-edit.ts';
const catalog=bundledCatalog() as RenderCatalog;
const day:Variant={season:'spring',night:false},view={x:0,y:0,zoom:1};
const images=(c=catalog,onDecode=()=>{})=>new RecipeImageCache(async media=>{onDecode();const b=Object.values(c.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
const ops=(s:TerrainScene)=>s.operations.filter(o=>o.target.kind==='building');
Deno.test('all 66 fixed definitions render prepared members and stable alpha picks in eight appearances',async()=>{
 assert.equal(fixedDefinitions.length,66);
 for(const d of fixedDefinitions){const s=cityScene(),b=addCity(s,d);assert(validSnapshot(s),d.reference.recipeId);const bytes=JSON.stringify(s);
  for(const season of ['spring','summer','autumn','winter'] as const)for(const night of [false,true]){
   const scene=await TerrainScene.prepare(s,catalog,images(),{season,night},31),layers=ops(scene),recipe=catalog.renderRecipes.find(r=>r.id===d.reference.recipeId)!;
   assert.equal(layers.length,recipe.frames.filter(f=>f.status!=='invisible').length);let found=false;
   for(const o of layers){assert('layer' in o);assert.equal(o.target.id,b.id);const l=o.layer,[x,y,z]=l.position,[ax,ay]=l.frame.anchor!,mask=catalog.masks[l.frame.masks![`${season}/${night?'night':'day'}`]],row=mask.findIndex(r=>r.includes('1'));if(row<0)continue;
    const point={x:16*(x+y)-ax+mask[row].indexOf('1')+.5,y:8*(y-x)-16*z-ay+row+.5};
    if(scene.pick(point,view)?.id===b.id){found=true;assert.equal(scene.pick({x:point.x*.75+7,y:point.y*.75+9},{x:7,y:9,zoom:.75})?.id,b.id);}
   }assert(found,d.reference.recipeId);
  }assert.equal(JSON.stringify(s),bytes);
 }
});
Deno.test('a successor city plan is reused only for the same catalog, appearance and frozen rows',()=>{
 const s=cityScene();addCity(s,fixedDefinitions[0],10,22);
 const read=immutable(s),plan=CityRenderPlan.prepare(read,catalog,day),city=read.mixed!.city!;
 const copy=(structures:typeof city.structures)=>immutable({...read,mixed:{...read.mixed!,city:{...city,structures}}});
 assert.equal(CityRenderPlan.prepare(copy([...city.structures]),catalog,day,plan),plan);
 // A replaced row that draws the same, such as a repriced building, keeps the plan.
 const row=city.structures[0];
 assert.equal(CityRenderPlan.prepare(copy([{...row,revision:String(Number(row.revision)+1),owned:!row.owned}]),catalog,day,plan),plan);
 // The rows just accepted are the ones the next publication is compared with.
 assert.equal(CityRenderPlan.prepare(copy([...city.structures]),catalog,day,plan),plan);
 for(const change of [{id:row.id+'0'},{location:{...row.location,x:row.location.x+1}},{definition:fixedDefinitions[1].reference}])
  assert.notEqual(CityRenderPlan.prepare(copy([{...row,...change}]),catalog,day,plan),plan);
 assert.notEqual(CityRenderPlan.prepare({...read,mixed:{...read.mixed!,city:{...city,structures:[{...row}]}}},catalog,day,plan),plan);
 assert.notEqual(CityRenderPlan.prepare(read,catalog,{season:'winter',night:false},plan),plan);
 assert.notEqual(CityRenderPlan.prepare(read,{...catalog},day,plan),plan);
 const mutable=structuredClone(s),own=CityRenderPlan.prepare(mutable,catalog,day);
 assert.notEqual(CityRenderPlan.prepare(mutable,catalog,day,own),own);
});
Deno.test('all fixed footprint members including invisible cells get source brown silhouettes at every cut',async()=>{
 for(const d of fixedDefinitions){const s=cityScene(),b=addCity(s,d),space=new WorldSpace(40,60,32);
  for(let cut=0;cut<=2+b.height;cut++){
   const scene=await TerrainScene.prepare(s,catalog,images(),day,cut),art=ops(scene);
   if(cut<2){assert.equal(art.length,0);continue;}if(cut>=2+b.height){assert(art.every(o=>'layer' in o));continue;}
   assert.equal(art.length,d.sizeX*d.sizeY);
   for(const op of art){assert('points' in op);assert.equal(op.color,'#b37333');assert.equal(scene.pick(space.center(op.target.position),view)?.id,b.id);}
   assert(!scene.operations.some(o=>o.target.kind==='terrain'&&art.some(a=>a.target.position.x===o.target.position.x&&a.target.position.y===o.target.position.y)));
  }
 }
});
Deno.test('saved construction states grounds doors and connectivity retain source pass order at cuts',async()=>{
 const d=fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2&&d.minimumHeight===3)!;
 for(let stage=0;stage<5;stage++)for(let ground=0;ground<7;ground++)for(const door of [false,true]){
  const s=cityScene(),b=addCity(s,d,10,22,stage,ground,door);assert(validSnapshot(s));
  const scene=await TerrainScene.prepare(s,catalog,images(),day,2),art=ops(scene);assert(art.every(o=>'layer' in o));
  const part=(x:number,y:number)=>art.filter(o=>o.target.position.x===b.location.x+x&&o.target.position.y===b.location.y+y).map(o=>'layer' in o?o.layer.recipeId.replace('system:construction/',''):'cut');
  assert.deepEqual(part(0,1),stage===0?['ground/'+ground,'fence/2/0','fence/3/0']:stage<4?['ground/0',`bones/${stage-1}/1100`,'fence/2/0','fence/3/0']:['bones/2/1100','wall/2','wall/3','fence/2/0','fence/3/0']);
  assert(part(1,1).includes(`fence/2/${door?1:0}`));
  assert.equal(ops(await TerrainScene.prepare(s,catalog,images(),day,31)).some(o=>o.target.position.z===4),stage>0);
 }
});
Deno.test('every fixed selector binds every construction stage and source traversal without completed-art substitutes',()=>{
 for(const d of fixedDefinitions)for(let stage=0;stage<5;stage++){
  const s=cityScene(),b=addCity(s,d,10,22,stage),plan=new CityRenderPlan(s,catalog,day);assert(validSnapshot(s));
  assert.equal(plan.columnIndices.size,d.sizeX*d.sizeY);assert(plan.layers.every(l=>l.recipeId.startsWith('system:construction/')));
  for(const index of plan.columnIndices){const operations=plan.operations(index,31,0,true);assert(operations.every(o=>o.target.id===b.id&&'layer' in o));}
 }
});
Deno.test('city stage/build/removal invalidate full footprints and preserve unrelated operations and image cache',async()=>{
 const s=cityScene(),railId=addRail(s,30,50);let decoded=0;const cache=images(catalog,()=>decoded++);
 const empty=await TerrainScene.prepare(s,catalog,cache,day,31),built=structuredClone(s),b=addCity(built,fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2)!,10,22,0);
 const site=await TerrainScene.prepare(built,catalog,cache,day,31,empty);assert(site.changedColumns(empty)!.length>=4);
 const next=structuredClone(built);next.mixed!.city!.structures[0].construction[0].cell.ground=4;
 const stage=await TerrainScene.prepare(next,catalog,cache,day,31,site);assert(stage.changedColumns(site)!.length>0);
 const complete=cityScene();addRail(complete,30,50);addCity(complete,fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2)!);
 const done=await TerrainScene.prepare(complete,catalog,cache,day,31,stage),count=decoded;
 const again=await TerrainScene.prepare(complete,catalog,cache,day,31,done);assert.equal(decoded,count);assert.deepEqual(again.changedColumns(done),[]);
 const removed=await TerrainScene.prepare(s,catalog,cache,day,31,done);assert(removed.changedColumns(done)!.length>=4);assert.equal(ops(removed).length,0);
 assert(removed.operations.includes(empty.operations.find(o=>o.target.id===railId)!));assert(ops(site).length>0);
});
Deno.test('construction masks skip opaque neighbors and still invalidate exposed ground in complete and lazy scenes',async()=>{
 for(const width of [40,200]){
  const cache=images(),s=cityScene(width,100);
  const unit=fixedDefinitions.find(d=>d.sizeX===1&&d.sizeY===1&&d.minimumHeight===1)!;
  addCity(s,unit,9,21);addStation(s,undefined,10,21);
  const built=structuredClone(s);addCity(built,unit,10,22,0);
  const before=await TerrainScene.prepare(s,catalog,cache,day,31);
  const city=21*width+9,station=city+1,open=23*width+10;
  const retained=before.columnOperations(city);
  const next=await TerrainScene.prepare(built,catalog,cache,day,31,before);
  // Leave the station uncached in both lazy scenes for the bucket comparison.
  const changed=new Set(next.changedColumns(before));
  assert(!changed.has(city)&&!changed.has(station));
  assert.equal(next.columnOperations(city)[0],retained[0]);
  assert(changed.has(open)&&next.columnOperations(open).some(op=>op.terrainMasks?.length));
  assert(!next.sameMaskedGround(open,before));
  const removed=await TerrainScene.prepare(s,catalog,cache,day,31,next);
  assert.deepEqual(new Set(removed.changedColumns(next)),changed);
  assert.deepEqual(removed.columnOperations(open),before.columnOperations(open));
 }
});
Deno.test('localized city mask damage covers every changed full-render ground column at stage transitions and removal',async()=>{
 const cache=images(catalog),s=cityScene(),built=structuredClone(s);
 addCity(built,fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2)!,10,22,0);
 const staged=structuredClone(built);for(const v of staged.mixed!.city!.structures[0].construction)v.cell.state=v.cell.state===4?4:3;
 const complete=cityScene();addCity(complete,fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2)!);
 let prior=await TerrainScene.prepare(s,catalog,cache,day,31);
 const signatures=(scene:TerrainScene)=>{
  const columns=new Map<number,unknown[]>();for(const op of scene.operations){const i=scene.columnIndex(op),rows=columns.get(i)??[];rows.push(op);columns.set(i,rows);}
  return new Map([...columns].map(([i,ops])=>[i,JSON.stringify(ops)]));
 };
 for(const read of [built,staged,complete,s]){
  const next=await TerrainScene.prepare(read,catalog,cache,day,31,prior),changed=new Set(next.changedColumns(prior)!);
  const a=signatures(prior),b=signatures(next);
  for(const i of new Set([...a.keys(),...b.keys()]))if(a.get(i)!==b.get(i))assert(changed.has(i),`Changed full-render column ${i} was not invalidated`);
  prior=next;
 }
});
Deno.test('complete city scenes compare against both the displayed and pending revisions',async()=>{
 const cache=images(catalog),s=cityScene(128,128);
 const d=fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2)!;
 addCity(s,d,10,22,0);addCity(s,d,92,96,0);
 const base=immutable(s);
 const displayed=await TerrainScene.prepare(base,catalog,cache,day,31);
 const advance=(before:typeof base,index:number)=>{
  const mixed=structuredClone(before.mixed!);
  for(const block of mixed.city!.structures[index].construction)block.cell.state=3;
  const next=immutable({...before,mixed});
  assert(validSnapshot(next,before));
  return next;
 };
 const first=advance(base,0),pending=await TerrainScene.prepare(first,catalog,cache,day,31,displayed);
 const second=advance(first,1),latest=await TerrainScene.prepare(second,catalog,cache,day,31,pending);
 const fresh=await TerrainScene.prepare(second,catalog,cache,day,31);
 const a=pending.changedColumns(displayed)!,b=latest.changedColumns(pending)!;
 assert(a.length>=4&&b.length>=4);
 assert.deepEqual(new Set(latest.changedColumns(displayed)),new Set([...a,...b]));
 assert.deepEqual(latest.changedColumns(fresh),[]);
 assert.deepEqual(latest.operations,fresh.operations);
 assert.equal(latest.columnOperations(0),displayed.columnOperations(0));
});
Deno.test('missing or malformed fixed and construction art blocks readiness above cuts and offscreen',()=>{
 const s=cityScene(200,100),b=addCity(s,fixedDefinitions[0],150,70);
 for(const mutate of [(c:RenderCatalog)=>{c.renderRecipes=c.renderRecipes.filter(r=>r.id!==b.definition.recipeId);},(c:RenderCatalog)=>{c.renderRecipes.find(r=>r.id===b.definition.recipeId)!.frames=[];},(c:RenderCatalog)=>{c.renderRecipes.find(r=>r.id===b.definition.recipeId)!.frames[0].cell=[9,0,0];},(c:RenderCatalog)=>{delete c.renderRecipes.find(r=>r.id===b.definition.recipeId)!.frames[0].masks!['spring/day'];}]){
  const c=structuredClone(catalog);mutate(c);assert.throws(()=>new CityRenderPlan(s,c,day));
 }
 const site=cityScene();addCity(site,fixedDefinitions[0],10,22,0);const c=structuredClone(catalog);c.renderRecipes=c.renderRecipes.filter(r=>r.id!=='system:construction/ground/0');assert.throws(()=>new CityRenderPlan(site,c,day));
});
Deno.test('opaque city cells suppress water/underground art and full view skips submerged members',async()=>{
 const s=cityScene(),b=addCity(s,fixedDefinitions.find(d=>d.minimumHeight===3)!);s.terrain!.waterLevel=3;
 assert(ops(await TerrainScene.prepare(s,catalog,images(),day,31)).every(o=>o.target.position.z>=3));
 const buried=structuredClone(s);buried.terrain!.waterLevel=0;buried.terrain!.cells.forEach(c=>c.ground=4);assert(validSnapshot(buried));
 const cut=await TerrainScene.prepare(buried,catalog,images(),day,2);assert.equal(cut.pick(new WorldSpace(40,60,32).center(b.location),view)?.id,b.id);
});

Deno.test('variable stacks match 18 independent source layer-order fixtures including overlay and short top precedence',async()=>{
 const fixtures=JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/city-fixtures.json',import.meta.url)));
 const {instantiate}=await import('../src/lib/content-recipes.ts');
 const template=catalog.renderRecipes.find(r=>r.handler==='variable-height')!;
 for(const row of fixtures.groups.variableRecipes.cases){
  const i=row.input,frame=template.frames[0],frames=[];
  for(const [prefix,n] of [['bottom',i.bottoms],['top',i.tops]] as const)for(let z=0;z<n;z++)frames.push({...frame,key:`${prefix}/${z}/0`,cell:[0,0,0] as [number,number,number]});
  frames.push({...frame,key:'middle/0',cell:[0,0,0]});
  const recipe={...template,fields:{...template.fields,minHeight:'1',maxHeight:'20',bottomCount:i.bottoms,topCount:i.tops,overlay:i.overlay},frames};
  const layers=instantiate(recipe,'1',[0,0,0],{height:i.height});
  const actual=Array.from({length:i.height},(_,z)=>layers.filter(l=>l.position[2]===z).map(l=>l.frame.key.startsWith('middle')?'middle':l.frame.key.split('/').slice(0,2).join(':')));
  assert.deepEqual(actual,row.expected.layers,row.id);
 }
});
Deno.test('all 55 variable definitions at min and max heights bind stacks, gray cuts, stable owners and all appearances',async()=>{
 const {cityProfile}=await import('../src/lib/city-state.ts');const definitions=cityProfile.structures.filter(d=>d.kind==='variable');assert.equal(definitions.length,55);
 for(const d of definitions)for(const height of new Set([d.minimumHeight,d.maximumHeight])){
  const s=cityScene(),b=addCity(s,d,10,22,undefined,0,false,height);assert(validSnapshot(s),d.reference.recipeId);
  for(const season of ['spring','summer','autumn','winter'] as const)for(const night of [false,true]){
   const plan=new CityRenderPlan(s,catalog,{season,night}),recipe=catalog.renderRecipes.find(r=>r.id===d.reference.recipeId)!;
   assert.equal(plan.columnIndices.size,d.sizeX*d.sizeY);
   for(let z=0;z<height;z++){
    const prefix=z>=height-Number(recipe.fields.topCount)?`top/${height-z-1}/`:z<Number(recipe.fields.bottomCount)?`bottom/${z}/`:'middle/';
    assert(plan.layers.filter(l=>l.position[2]===2+z).every(l=>l.frame.key.startsWith(prefix)));
    assert.equal(plan.layers.filter(l=>l.position[2]===2+z).length,recipe.frames.filter(f=>f.key.startsWith(prefix)&&f.status!=='invisible').length);
   }
   const cut=[...plan.columnIndices].flatMap(i=>plan.operations(i,2,0,false));assert.equal(cut.length,d.sizeX*d.sizeY);assert(cut.every(o=>'color' in o&&o.color==='#808080'&&o.target.id===b.id));
  }
  const scene=await TerrainScene.prepare(s,catalog,images(),day,31);let found=false;
  for(const op of ops(scene))if('layer' in op){const l=op.layer,[x,y,z]=l.position,mask=catalog.masks[l.frame.masks!['spring/day']],row=mask.findIndex(r=>r.includes('1'));if(row<0)continue;
   const q={x:16*(x+y)-l.frame.anchor![0]+mask[row].indexOf('1')+.5,y:8*(y-x)-16*z-l.frame.anchor![1]+row+.5};if(scene.pick(q,view)?.id===b.id)found=true;
  }assert(found);
 }
});

Deno.test('the authored Mitsui sheets provide in-bounds crops and preserve blank cells in every appearance',()=>{
 const picture='{98D10236-1A52-455B-8D86-7FD3B9B26994}';
 const mitsui=catalog.renderRecipes.filter(r=>r.frames.some(f=>f.pictureId===picture));
 assert.equal(mitsui.length,4);
 for(const recipe of mitsui){
  assert.equal(recipe.status,'ready');
  for(const frame of recipe.frames.filter(f=>f.status!=='invisible')){
   assert.equal(frame.status,'ready');
   const [x,y,w,h]=frame.rectangle!;
   assert(x>=0&&y>=0&&w>0&&h>0);
   const appearances=Object.entries(frame.masks!);
   assert.equal(appearances.length,8);
   for(const [appearance,mask] of appearances){
    const sheet=catalog.surfaceSets[frame.surfaceSet!][appearance];
    assert.deepEqual([sheet.width,sheet.height],[416,360]);
    assert(x+w<=sheet.width&&y+h<=sheet.height);
    const rows=catalog.masks[mask];
    assert.equal(rows.length,h);assert(rows.every(row=>row.length===w));
   }
  }
 }
 const blankCells=[
  {id:'{D57200E0-8E73-4899-8EEC-0E9AC95C3D40}-0:0',invisible:'middle/4',transparent:['top/0/0','middle/0','middle/3','middle/9']},
  {id:'{D57200E0-8E73-4899-8EEC-0E9AC95C3D40}-0:3',invisible:'middle/5',transparent:['middle/4','middle/11']},
 ];
 for(const {id,invisible,transparent} of blankCells){
  const {frames}=mitsui.find(r=>r.id===id)!;
  assert.equal(frames.find(f=>f.key===invisible)!.status,'invisible');
  for(const key of transparent){
   const frame=frames.find(f=>f.key===key)!;
   assert.equal(frame.status,'ready');
   for(const mask of Object.values(frame.masks!))assert(catalog.masks[mask].every(row=>!row.includes('1')));
  }
 }
});
Deno.test('missing variable-height stack frames block rendering readiness',async()=>{
 const s=cityScene();const {cityProfile}=await import('../src/lib/city-state.ts');addCity(s,cityProfile.structures.find(d=>d.kind==='variable')!);
 const broken=structuredClone(catalog),recipe=broken.renderRecipes.find(r=>r.id===s.mixed!.city!.structures[0].definition.recipeId)!;recipe.frames=recipe.frames.filter(f=>!f.key.startsWith('top/'));
 assert.throws(()=>new CityRenderPlan(s,broken,day));
});
Deno.test('P10-10: a building whose picture fails to load draws red X placeholders, stays pickable and the rest of the world draws',async()=>{
 const {missingAssets,MediaLoadError}=await import('../src/lib/missing-assets.ts');
 const {placeholderColor}=await import('../src/lib/content-recipes.ts');
 for(const [w,h] of [[40,60],[200,100]] as const){
  missingAssets.clear();
  const s=cityScene(w,h),d=fixedDefinitions[0],b=addCity(s,d,10,22),recipe=catalog.renderRecipes.find(r=>r.id===d.reference.recipeId)!;
  const broken=new Set(recipe.frames.filter(f=>f.status!=='invisible').flatMap(f=>[f.surfaceSet!,f.baseSurfaceSet!]).map(id=>catalog.surfaceSets[id]['spring/day'].image.url));
  const cache=new RecipeImageCache(async media=>{if(broken.has(media.url))throw new MediaLoadError('decode','corrupt');const x=Object.values(catalog.surfaceSets).flatMap(Object.values).find(x=>x.image.url===media.url)!;return {image:{} as CanvasImageSource,width:x.width,height:x.height};});
  const scene=await TerrainScene.prepare(s,catalog,cache,day,31);
  const draws:unknown[]=[],strokes:string[]=[];
  const ctx=new Proxy({drawImage:(...a:unknown[])=>draws.push(a),strokeStyle:'',stroke(){strokes.push(String(this.strokeStyle));},getTransform:()=>({a:1})},{get:(t,k)=>Reflect.get(t,k)??(()=>{})}) as unknown as CanvasRenderingContext2D;
  const operations=[...scene.viewportOperations({x:0,y:0,zoom:1},4000,4000)].flat();
  const art=operations.filter(o=>o.target.kind==='building'&&'layer' in o);assert(art.length>0,'The building still has render operations');
  scene.paintOperations(ctx,{x:0,y:0,zoom:1},1e6,1e6,art);
  assert.equal(draws.length,0,'The missing art is never drawn');
  const voxels=new Set(art.map(o=>'layer' in o?o.layer.position.join():''));
  assert.equal(strokes.length,voxels.size,'One red X per occupied voxel');assert(strokes.every(c=>c===placeholderColor));
  for(const o of art){assert('layer' in o);const [x,y,z]=o.layer.position;assert.equal(scene.pickOperations({x:16*(x+y)+16,y:8*(y-x)-16*z},view,art)?.id,b.id);}
  assert(missingAssets.list.length>0&&missingAssets.list.every(e=>e.contributionId===recipe.id&&e.reason==='decode'&&e.kind==='picture'));
 }
 missingAssets.clear();
});
Deno.test('a plan built from the previous one equals a fresh plan through a series of city changes',()=>{
 const s=cityScene(),sizes=[[1,1],[2,2],[1,1],[2,2]];
 sizes.forEach(([x,y],i)=>addCity(s,fixedDefinitions.find(d=>d.sizeX===x&&d.sizeY===y)!,6+i*7,22,i<2?undefined:i-2));
 let read=immutable(s),plan=CityRenderPlan.prepare(read,catalog,day);
 const city=()=>read.mixed!.city!;
 const set=(next:object)=>({...read,mixed:{...read.mixed!,city:{...city(),...next}}}) as typeof read;
 const swap=(i:number,next:object)=>set({structures:city().structures.map((b,n)=>n===i?{...b,...next}:b)});
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),at=(h:number,v:number)=>space.location({h,v,z:2});
 const rice=cityProfile.ground.find(d=>d.handler==='rice')!.reference,hedge=fenceDefinitions.find(d=>!d.remover)!.reference;
 const field=(variant:number,h:number,v:number)=>({id:String(80+h),revision:'0',definition:rice,location:at(h,v),owned:false,variant});
 const fence=(side:number)=>({hostOwnerId:city().structures[0].id,location:city().structures[0].location,side,definition:hedge});
 const removed=city().structures[1],step=(b:typeof removed,state:number)=>b.construction.map(c=>({...c,cell:{...c.cell,state}}));
 const edits:(()=>typeof read)[]=[
  ()=>swap(2,{construction:step(city().structures[2],2)}),
  ()=>swap(3,{construction:step(city().structures[3],4)}),
  ()=>swap(3,{construction:[],owned:true}),
  ()=>set({structures:city().structures.filter(b=>b!==removed)}),
  ()=>set({structures:[removed,...city().structures]}),
  ()=>set({structures:[...city().structures].reverse()}),
  ()=>swap(0,{subsidiary:{marketPrice:'1',totalLandValue:'2',callback:null}}),
  ()=>set({ground:[field(0,8,30),field(4,9,30)],properties:[{id:'92',revision:'0',location:at(12,30)}],fences:[fence(0),fence(1)]}),
  ()=>set({ground:[field(3,8,30),city().ground[1]],properties:[{id:'92',revision:'1',location:at(13,30)}]}),
  ()=>set({ground:[city().ground[1]],properties:[],fences:[city().fences[1],fence(2)]}),
  ()=>({...read,terrain:{...read.terrain!,cells:read.terrain!.cells.map(c=>({...c,ground:1}))}}),
 ];
 const rows=(p:CityRenderPlan)=>[...p.columnIndices].sort((a,b)=>a-b).map(i=>[i,p.operations(i,31,0,true)]);
 for(const edit of edits){
  read=immutable(edit());const before=plan;plan=CityRenderPlan.prepare(read,catalog,day,before);
  const fresh=new CityRenderPlan(structuredClone(read),catalog,day);
  assert.deepEqual(rows(plan),rows(fresh));assert.deepEqual(plan.layers,fresh.layers);
 }
});
