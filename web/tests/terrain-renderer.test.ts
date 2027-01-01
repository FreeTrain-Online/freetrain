import { bundledCatalog, bundledProfilesData } from './helpers/prepared-content.ts';
import { shareSnapshotValidation } from '../src/lib/world-identity.ts';
import { MapRenderer, type MapOptions } from '../src/lib/map-renderer.ts';
import { TerrainScene, mountainPoints, treeOffset, mountainColor, terrainColor, hsv } from '../src/lib/terrain-renderer.ts';
import { RecipeImageCache, type RenderCatalog, type Variant, type View } from '../src/lib/content-recipes.ts';
import type { Snapshot } from '../src/generated/contracts.ts';
import { WorldSpace, move } from '../src/lib/map-geometry.ts';
import { TerrainViewport, mergeDamage } from '../src/lib/terrain-viewport.ts';
import { TrainCompositor } from '../src/lib/train-compositor.ts';
import { TerrainOperationIndex } from '../src/lib/terrain-operation-index.ts';
import { creekPreviewLayers, groundCatalogDefinitions, landQuery } from '../src/lib/land-edit.ts';
import { parseLandPreview, immutable } from '../src/lib/protocol.ts';
import { shareTerrainValidation } from '../src/lib/terrain-state.ts';
import { fenceDefinitions } from '../src/lib/fence-edit.ts';
import { addCity, cityScene, fixedDefinitions } from './helpers/city-scene.ts';
function assert(v:unknown,message='Assertion failed'):asserts v {if(!v)throw new Error(message);}
function equal(a:unknown,b:unknown){assert(JSON.stringify(a)===JSON.stringify(b),`${JSON.stringify(a)} != ${JSON.stringify(b)}`);}
const catalog=bundledCatalog() as RenderCatalog;
const original=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-terrain.json',import.meta.url))) as Snapshot;
const day:Variant={season:'spring',night:false};
const cache=()=>new RecipeImageCache(async media=>{const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
function flat(w=1,h=1,g=1):Snapshot {
  const s=structuredClone(original);s.map.width=w;s.map.height=h;s.entities=[];s.terrain!.occupants=[];s.terrain!.waterLevel=0;
  s.terrain!.cells=Array.from({length:w*h},()=>({ground:g,surface:'cut'}));
  const request=JSON.parse(s.terrain!.provenance.requestJson);request.Dimensions={H:w,V:h,Z:6};s.terrain!.provenance.requestJson=JSON.stringify(request);return s;
}
function mountain(cs=[4,0,0,0],forest=false) {
  const s=flat(),o=structuredClone(original.terrain!.occupants[1]),e=structuredClone(original.entities![1]);
  [o.ne,o.se,o.sw,o.nw]=cs;if(!forest)o.forest=null;
  e.anchor={x:0,y:0,z:1};e.value=forest?'100':'0';e.footprint[0].transparent=cs.every(c=>c===0);
  s.entities=[e];s.terrain!.occupants=[o];return s;
}
const view={x:0,y:0,zoom:1};
/** Runs with a clock that advances 4 ms at each reading. The viewport slices its work and
 * measures camera speed by time; on the real clock, a slow machine turns a jump into a fast
 * pan, which holds back the panning buffer for longer than a test's frame limit.
 * rest() lets a second pass, so that the next jump starts from a camera at rest. */
async function withViewport(run:(scene:TerrainScene,viewport:TerrainViewport,ctx:CanvasRenderingContext2D,canvases:{width:number;height:number}[],rest:()=>void)=>void|Promise<void>) {
  const descriptor=Object.getOwnPropertyDescriptor(globalThis,'OffscreenCanvas'),canvases:{width:number;height:number}[]=[];
  const context=()=>{
    let scale=1;
    return new Proxy({setTransform:(a:number)=>{scale=a;},getTransform:()=>({a:scale})},{get:(target,key)=>Reflect.get(target,key)??(()=>{})}) as unknown as CanvasRenderingContext2D;
  };
  class Canvas {
    private ctx=context();
    constructor(public width:number,public height:number){canvases.push(this);}
    getContext(){return this.ctx;}
  }
  Object.defineProperty(globalThis,'OffscreenCanvas',{configurable:true,writable:true,value:Canvas});
  const now=Object.getOwnPropertyDescriptor(performance,'now');let time=0;
  Object.defineProperty(performance,'now',{configurable:true,writable:true,value:()=>time+=4});
  try {
    const scene=await TerrainScene.prepare(flat(200,100),catalog,cache(),day,5);
    await run(scene,new TerrainViewport(scene),context(),canvases,()=>{time+=1000;});
  }finally{
    if(now)Object.defineProperty(performance,'now',now);else Reflect.deleteProperty(performance,'now');
    if(descriptor)Object.defineProperty(globalThis,'OffscreenCanvas',descriptor);else Reflect.deleteProperty(globalThis,'OffscreenCanvas');
  }
}
Deno.test('progressive terrain publishes matching picks atomically and cancels a newer camera when returning to the completed view',async()=>{
  await withViewport((scene,viewport,ctx,_canvases,rest)=>{
    const a={x:0,y:32,zoom:1},b={x:-128,y:32,zoom:1};
    const settle=(v:typeof a)=>{for(let n=0;n<1000;n++)if(!viewport.draw(ctx,v,128,96,1).pending)return;throw new Error('Viewport never settled');};
    assert(!viewport.draw(ctx,a,128,96,1).ready);assert(!viewport.pick({x:16,y:24},a));
    settle(a);const operations=scene.operations;
    equal(viewport.pick({x:16,y:24},a)?.position,{x:49,y:0,z:1});
    rest();assert(viewport.draw(ctx,b,128,96,1).pending);
    assert(scene.operations===operations,'Unfinished work must not replace pick operations');
    // x120 in the shifted camera is newly exposed beyond the old image.
    assert(!viewport.pick({x:120,y:24},b));
    assert(!viewport.draw(ctx,a,128,96,1).pending,'Returning Home must cancel obsolete work');
    for(let n=0;n<5;n++)assert(!viewport.draw(ctx,a,128,96,1).pending);
    assert(scene.operations===operations);
    settle(b);assert(scene.operations!==operations);
    equal(viewport.pick({x:16,y:24},b)?.position,{x:53,y:4,z:1});
  });
});
Deno.test('small gameplay maps retain terrain pixels between animation frames',async()=>{
  await withViewport(async(_scene,_viewport,ctx)=>{
    const scene=await TerrainScene.prepare(flat(16,32),catalog,cache(),day,5);
    assert(scene.supportsViewport,'Small maps must use the retained viewport too');
    const viewport=new TerrainViewport(scene),camera={x:0,y:32,zoom:1};
    for(let n=0;n<1000;n++)if(!viewport.draw(ctx,camera,128,96,1).pending)break;
    let repaints=0;const paint=scene.paintOperations.bind(scene);
    scene.paintOperations=(...args)=>{repaints++;return paint(...args);};
    for(let n=0;n<60;n++)assert(!viewport.draw(ctx,camera,128,96,1).pending);
    equal(repaints,0);
  });
});
Deno.test('cold views and uncovered pans publish visible terrain and picks before completing the panning buffer',async()=>{
 await withViewport((_scene,viewport,ctx,_canvases,rest)=>{
  for(const camera of [{x:0,y:32,zoom:1},{x:-2000,y:32,zoom:1}]) {
   rest();assert(!viewport.draw(ctx,camera,128,96,1).settled);
   let revealed=false;
   for(let n=0;n<1000;n++) {
    const state=viewport.draw(ctx,camera,128,96,1);
    if(state.settled){assert(state.pending,'Visible terrain should precede background prefetch');revealed=true;break;}
   }
   assert(revealed);assert(viewport.pick({x:16,y:24},camera));
   let complete=false;
   for(let n=0;n<1000;n++)if(!viewport.draw(ctx,camera,128,96,1).pending){complete=true;break;}
   assert(complete);
  }
 });
});

Deno.test('damage merging joins overlapping or adjacent regions and keeps distant ones apart',()=>{
 equal(mergeDamage([]),[]);
 equal(mergeDamage([{left:0,top:0,right:10,bottom:10},{left:300,top:200,right:320,bottom:220}]),[{left:0,top:0,right:10,bottom:10},{left:300,top:200,right:320,bottom:220}]);
 equal(mergeDamage([{left:0,top:0,right:10,bottom:10},{left:15,top:0,right:30,bottom:10}]),[{left:0,top:0,right:30,bottom:10}]);
 // The second merge grows the first region onto one it had already passed.
 equal(mergeDamage([{left:0,top:0,right:10,bottom:10},{left:100,top:0,right:110,bottom:10},{left:5,top:5,right:105,bottom:8}]),[{left:0,top:0,right:110,bottom:10}]);
});
Deno.test('distant local edits repaint separate damage regions instead of their union',async()=>{
 const {parseMessage,applyDelta,immutable}=await import('../src/lib/protocol.ts');
 const before=immutable(parseMessage(JSON.stringify(flat(200,100))) as Snapshot),space=new WorldSpace(200,100,6);
 // Two certified mountains at opposite corners of the view, like two trains or construction sites.
 const definition={packId:before.requiredPacks[0].id,contributionId:'system:terrain/mountain',recipeId:'geometry:quarter-mountain-1'};
 const ids=[before.terrain!.nextEntityId,String(BigInt(before.terrain!.nextEntityId)+1n)];
 const anchors=[space.location({h:1,v:4,z:1}),space.location({h:10,v:30,z:1})];
 const delta:import('../src/generated/contracts.ts').Delta={type:'delta',worldEpoch:before.worldEpoch,baseRevision:before.revision,revision:String(BigInt(before.revision)+1n),tick:before.tick,paused:true,cash:'0',ruleset:before.ruleset,contentVersion:before.contentVersion,requiredPacks:before.requiredPacks,
  trains:[],stations:[],buildings:[],tracks:[],removed:{trainIds:[],stationIds:[],buildingIds:[],trackPositions:[],entityIds:[]},
  entities:ids.map((id,i)=>({id,revision:'0',definition,anchor:anchors[i],footprint:[{offset:{x:0,y:0,z:0},transparent:false}],owned:false,silentlyReclaimable:false,value:'0'})),
  terrain:{waterLevel:0,constructionMode:false,geometryRevision:String(BigInt(before.terrain!.geometryRevision)+1n),nextEntityId:String(BigInt(before.terrain!.nextEntityId)+2n),cells:[],
   occupants:ids.map(entityId=>({entityId,kind:'mountain' as const,ne:1,se:0,sw:0,nw:0,creekConnections:0,forest:null}))}};
 const after=applyDelta(before,delta) as Snapshot;assert(after);
 await withViewport(async(_scene,_viewport,ctx)=>{
  const scene=await TerrainScene.prepare(before,catalog,cache(),day,5),viewport=new TerrainViewport(scene),camera={x:0,y:32,zoom:1};
  const settle=()=>{for(let n=0;n<10000;n++){const r=viewport.draw(ctx,camera,400,300,1);if(!r.pending)return r;}throw new Error('Viewport never settled');};
  const settled=settle();
  const next=await TerrainScene.prepare(after,catalog,cache(),day,5,scene);
  let replayed=0;const paint=next.paintOperations.bind(next);
  next.paintOperations=(...args)=>{replayed+=args[4].length;return paint(...args);};
  viewport.setScene(next);const result=viewport.draw(ctx,camera,400,300,1);
  assert(result.ready&&!result.pending&&result.updateKind==='local','Distant local edits must patch the retained raster');
  for(const [i,anchor] of anchors.entries()){const c=space.center(anchor);equal(viewport.pick({x:c.x+camera.x,y:c.y+camera.y},camera)?.id,ids[i]);}
  assert(replayed<settled.drawn/4,`Separate regions must replay only nearby operations (${replayed} of ${settled.drawn})`);
 });
});
Deno.test('offscreen edits on small maps retain complete source operations for a later pan',async()=>{
 await withViewport(async(_scene,_viewport,ctx,_canvases,rest)=>{
  const before=flat(64,64),scene=await TerrainScene.prepare(before,catalog,cache(),day,5),viewport=new TerrainViewport(scene);
  const settle=(v:{x:number;y:number;zoom:number})=>{for(let n=0;n<10000;n++)if(!viewport.draw(ctx,v,128,96,1).pending)return;throw new Error('Viewport never settled');};
  const first={x:0,y:32,zoom:1};settle(first);
  const after=structuredClone(before);after.revision='2';after.terrain!.geometryRevision='2';after.terrain!.cells[60*64+40].ground=2;
  const next=await TerrainScene.prepare(after,catalog,cache(),day,5,scene),complete=next.operations;
  viewport.setScene(next);settle(first);
  assert(next.operations===complete,'A clipped local patch must not replace the complete small-map scene');
  const far={x:-1280,y:-432,zoom:1};rest();settle(far);
  equal(viewport.pick({x:16,y:24},far)?.position,{x:41,y:70,z:2});
 });
});
Deno.test('local spatial updates retain source order, replace both moving-car entries, and remove obsolete hits',async()=>{
  await withViewport((scene)=>{
    const recipe=catalog.renderRecipes.find(r=>r.handler==='train-car')!;
    const car=(column:number,carId:string)=>{
      const base=scene.columnOperations(column)[0];
      return {...base,target:{kind:'train' as const,id:'train',carId,position:base.target.position,definition:{packId:catalog.packId,contributionId:recipe.id,recipeId:recipe.id}}};
    };
    const first=car(0,'a'),second=car(1,'b'),ground=scene.columnOperations(2)[0],original=[first,second,ground];
    const index=new TerrainOperationIndex(scene,original),a=car(1,'a'),b=car(0,'b');
    index.replace(scene,new Map([[1,[a]],[0,[b]]]));
    assert(index.cars.get('a')===a&&index.cars.get('b')===b,'Changing columns must retain both car identities');
    equal(index.operations,[b,a,ground]);equal(original,[first,second,ground]);
    equal(index.query({left:-1000,top:-1000,right:1000,bottom:1000}),[b,a,ground]);
    index.replace(scene,new Map([[0,[]]]));
    assert(!index.cars.has('b'));
    equal(index.query({left:-1000,top:-1000,right:1000,bottom:1000}),[a,ground]);
  });
});
Deno.test('geometry replacement retains the completed viewport and matching picks until the new buffer is complete',async()=>{
  await withViewport(async(_scene,viewport,ctx,canvases)=>{
    const camera={x:0,y:32,zoom:1},point={x:16,y:24};
    const settle=()=>{for(let n=0;n<1000;n++)if(!viewport.draw(ctx,camera,128,96,1).pending)return;throw new Error('Viewport never settled');};
    settle();assert(viewport.pick(point,camera)?.position.z===1);
    const raised=await TerrainScene.prepare(flat(200,100,2),catalog,cache(),day,5);
    viewport.setScene(raised);
    const pending=viewport.draw(ctx,camera,128,96,1);
    assert(pending.ready&&pending.pending,'Replacement must keep displaying the completed image');
    assert(viewport.pick(point,camera)?.position.z===1,'Pending geometry must not replace visible picks');
    // A newer revision discards unfinished work, while preserving the front buffer.
    const newer=await TerrainScene.prepare(flat(200,100,3),catalog,cache(),day,5);
    viewport.setScene(newer);
    assert(viewport.draw(ctx,camera,128,96,1).ready);
    settle();assert(viewport.pick(point,camera)?.position.z===3);
    viewport.setScene(raised);assert(viewport.draw(ctx,camera,128,96,1).ready);
    settle();assert(viewport.pick(point,camera)?.position.z===2);
    // A staged reveal can leave the spare smaller than the full 256x288 buffer.
    assert(canvases.filter(c=>c.width>=160&&c.height>=120).length===2,'Geometry revisions must reuse the two viewport buffers');
  });
});
Deno.test('cached terrain covers small pans and refreshes before the buffered edge is exposed',async()=>{
  await withViewport((scene,viewport,ctx)=>{
    const camera={x:0,y:32,zoom:1};
    for(let n=0;n<1000;n++)if(!viewport.draw(ctx,camera,128,96,1).pending)break;
    const operations=scene.operations;
    const smallPan={...camera,x:-24,y:16};
    assert(!viewport.draw(ctx,smallPan,128,96,1).pending,'The safe interior must reuse the cached image');
    assert(scene.operations===operations);
    // This point lies beyond the original viewport, inside the overscan.
    const point={x:120,y:24};
    equal(viewport.pick(point,smallPan)?.position,scene.pick(point,smallPan)?.position);
    assert(viewport.pick(point,smallPan),'Cached offscreen terrain must be available immediately');
    const edgePan={...camera,x:-40};
    assert(viewport.draw(ctx,edgePan,128,96,1).pending,'Refresh must start before exhausting the margin');
    assert(viewport.pick(point,edgePan),'The old buffer must cover the viewport during refresh');
    assert(!viewport.draw(ctx,camera,128,96,1).pending,'Returning to the safe interior cancels the edge refresh');
    assert(scene.operations===operations);
    for(const direction of [-1,1]) {
      assert(!viewport.draw(ctx,{...camera,y:camera.y+direction*40},128,96,1).pending,'Vertical pans must reuse the larger safe interior');
      assert(viewport.draw(ctx,{...camera,y:camera.y+direction*60},128,96,1).pending,'Vertical refresh must start halfway through the full-viewport margin');
      assert(!viewport.draw(ctx,camera,128,96,1).pending);
    }
  });
});
Deno.test('progressive terrain completes during continuous small pans without restarting its build',async()=>{
  await withViewport((scene,viewport,ctx)=>{
    // Force one generator step per frame so the camera moves during both build
    // and paint work, independent of the machine running the test.
    const descriptor=Object.getOwnPropertyDescriptor(performance,'now');let time=0;
    Object.defineProperty(performance,'now',{configurable:true,value:()=>time+=6});
    const original=scene.viewportOperations.bind(scene);let builds=0;
    scene.viewportOperations=function*(...args:Parameters<typeof original>){builds++;yield* original(...args);};
    try {
      let ready=false;
      for(let n=0;n<1000;n++) {
        const camera={x:-n*.01,y:32,zoom:1};
        if(viewport.draw(ctx,camera,128,96,1).ready) {
          assert(viewport.pick({x:16,y:24},camera),'Completed moving view must publish picks');
          ready=true;break;
        }
      }
      assert(ready,'Rendering must finish while the camera keeps moving within its coverage');
      equal(builds,1);
    }finally {
      if(descriptor)Object.defineProperty(performance,'now',descriptor);else Reflect.deleteProperty(performance,'now');
    }
  });
});
Deno.test('progressive viewport keeps continuous camera picking and bounds backing images on fractional-DPI and large windows',async()=>{
  await withViewport((_scene,viewport,ctx,canvases)=>{
    const v={x:0,y:32,zoom:1.15};
    for(let n=0;n<1000;n++)if(!viewport.draw(ctx,v,128,96,1.3).pending)break;
    equal(viewport.pick({x:16*1.15,y:32-8*1.15},v)?.position,{x:49,y:0,z:1});
    viewport.draw(ctx,v,5000,3000,3);
    viewport.draw(ctx,{...v,zoom:1.2},5100,3100,3);
    assert(canvases.length<100,'Camera requests must reuse viewport images');
    assert(canvases.every(c=>c.width*c.height<=16_777_216),'Backing images must stay within the pixel bound');
  });
});
Deno.test('local scene publications cannot starve initial rendering or zoom refinement and publish the latest picks',async()=>{
  await withViewport(async(scene,viewport,ctx)=>{
    const raised=flat(200,100);raised.terrain!.cells[0].ground=2;
    const edited=await TerrainScene.prepare(raised,catalog,cache(),day,5);
    // These two fixtures differ only at column zero, as a certified edit would.
    scene.changedColumns=edited.changedColumns=()=>[0];
    const descriptor=Object.getOwnPropertyDescriptor(performance,'now');let time=0;
    Object.defineProperty(performance,'now',{configurable:true,value:()=>time+=6});
    let current=scene;
    try {
      for(const zoom of [1,.5,2]) {
        const camera={x:0,y:32,zoom};let complete=false;
        const previousZoom=viewport.presentation?.view.zoom;
        for(let frame=0;frame<1000;frame++) {
          if(frame%3===0){current=current===scene?edited:scene;viewport.setScene(current);}
          const result=viewport.draw(ctx,camera,128,96,1);
          if(frame===0&&previousZoom!==undefined)equal(result.renderZoom,previousZoom);
          if(!result.pending) {
            assert(viewport.presentation?.scene===current,'Completed pixels and picks must use the latest publication');
            const point={x:16*zoom,y:32-8*zoom-(current===edited?16*zoom:0)};
            equal(viewport.pick(point,camera)?.position.z,current===edited?2:1);
            complete=true;break;
          }
        }
        assert(complete,`Local updates starved rendering at zoom ${zoom}`);
      }
    }finally {
      if(descriptor)Object.defineProperty(performance,'now',descriptor);else Reflect.deleteProperty(performance,'now');
    }
  });
});
Deno.test('dense visible masks defer a small patch without changing the displayed index or picks',async()=>{
 await withViewport(async(_scene,_viewport,ctx)=>{
  const {stationScene}=await import('./helpers/station-scene.ts');
  const read=stationScene(16,16),raised=structuredClone(read);
  for(const cell of raised.terrain!.cells)cell.ground=3;
  const first=await TerrainScene.prepare(read,catalog,cache(),day,7);
  const next=await TerrainScene.prepare(raised,catalog,cache(),day,7,first);
  const camera={x:0,y:48,zoom:1},viewport=new TerrainViewport(first);
  const draw=()=>viewport.draw(ctx,camera,512,320,1);
  const settle=()=>{for(let n=0;n<100;n++)if(!draw().pending)return;throw new Error('Unfinished viewport');};
  settle();
  const front=viewport.presentation!;
  equal(next.changedColumns(first)?.length,256);
  const masks=Array.from({length:32},(_,i)=>({key:String(i),left:0,top:0,rows:['0']}));
  for(const op of next.operations)if('points' in op)op.terrainMasks=masks;
  viewport.setScene(next);
  assert(draw().pending&&viewport.presentation!.scene===first);
  assert(front.index.operations===front.operations);
  equal(viewport.pick({x:16,y:24},camera)?.position.z,2);
  settle();
  assert(viewport.presentation!.scene===next);
  equal(viewport.pick({x:16,y:8},camera)?.position.z,3);
 });
});
Deno.test('large compatible publications advance during a rebuild stream, then catch up and restore overscan',async()=>{
  await withViewport(async(_scene,_viewport,ctx)=>{
    const camera={x:0,y:48,zoom:1};
    const columns=Array.from({length:64*40},(_,i)=>i);
    const scenes:TerrainScene[]=[];
    for(let i=0;i<12;i++){
      const scene=await TerrainScene.prepare(flat(64,40,1+i%2),catalog,cache(),day,5);
      // Simulate a certified broad edit, even when two snapshots have the same height.
      scene.changedColumns=()=>columns;
      scenes.push(scene);
    }
    const viewport=new TerrainViewport(scenes[0]);
    const draw=()=>viewport.draw(ctx,camera,128,96,1);
    const settle=()=>{for(let n=0;n<100;n++)if(!draw().pending)return;throw new Error('Unfinished viewport');};
    settle();
    const descriptor=Object.getOwnPropertyDescriptor(performance,'now');let time=0;
    Object.defineProperty(performance,'now',{configurable:true,value:()=>time+=9});
    try {
      let shown=0,advances=0;
      for(let i=1;i<scenes.length;i++){
        viewport.setScene(scenes[i]);
        for(let frame=0;frame<4;frame++){
          const result=draw(),front=viewport.presentation!,index=scenes.indexOf(front.scene);
          assert(result.pending&&!result.settled,'A lagging reveal must request another frame');
          assert(index>=shown&&index<i,'Only advance to a finished scene');
          if(index===shown)continue;
          shown=index;advances++;
          equal([front.width,front.height],[160,120]);
          assert(front.operations.length<front.scene.operations.length,'Exclude offscreen operations from the index');
          assert(front.index.operations===front.operations);
          const z=1+index%2;
          equal(viewport.pick({x:16,y:camera.y+8-16*z},camera)?.position.z,z);
        }
      }
      assert(advances>=2,'Large publications starved the viewport');
    }finally{
      if(descriptor)Object.defineProperty(performance,'now',descriptor);else Reflect.deleteProperty(performance,'now');
    }
    settle();
    assert(viewport.presentation!.scene===scenes.at(-1));
    equal([viewport.presentation!.width,viewport.presentation!.height],[256,288]);
    equal(viewport.pick({x:16,y:24},camera)?.position.z,2);
  });
});
Deno.test('a missed publication replaces redundant prefetch but keeps offscreen car sources for interpolation',async()=>{
  await withViewport(async(_scene,_viewport,ctx)=>{
    const {trainSceneFixture}=await import('./helpers/train-scene.ts');
    const source=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-fleet.json',import.meta.url))) as Snapshot;
    const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!;
    const before=await TerrainScene.prepare(trainSceneFixture(source,catalog,stock),catalog,cache(),day,5);
    const next=await TerrainScene.prepare(trainSceneFixture(source,catalog,stock,true),catalog,cache(),day,5);
    const viewport=new TerrainViewport(before),draw=()=>viewport.draw(ctx,{x:0,y:32,zoom:1},80,64,1);
    const reveal=()=>{for(let n=0;n<100;n++)if(draw().settled)return;throw new Error('Missing reveal');};
    reveal();
    assert(draw().pending,'Start prefetch');
    const original=before.viewportOperations.bind(before);
    let obsoleteBatches=0;
    before.viewportOperations=function*(...args){obsoleteBatches++;yield* original(...args);};
    // The full-map diff is compatible but exceeds the area budget of the small reveal.
    next.changedColumns=()=>Array.from({length:16*32},(_,i)=>i);
    viewport.setScene(next);
    reveal();
    equal(obsoleteBatches,0);
    const front=viewport.presentation!;
    assert(front.scene===next&&front.width===100);
    const cars=next.operations.filter(op=>op.target.kind==='train');
    assert(cars.length>0&&cars.every(op=>front.view.x+next.boundsFor(op).left>front.width));
    equal([...front.index.cars.values()],cars);
  });
});
Deno.test('older camera work cannot roll back a local patch when the latest edit is too large',async()=>{
  await withViewport(async(first,viewport,ctx)=>{
    const camera={x:0,y:48,zoom:1},zoomed={...camera,zoom:1.5};
    const draw=(v:View)=>viewport.draw(ctx,v,128,96,1);
    for(let n=0;n<1000;n++)if(!draw(camera).pending)break;
    assert(draw(zoomed).pending);
    const raised=flat(200,100);raised.terrain!.cells[0].ground=2;
    const local=await TerrainScene.prepare(raised,catalog,cache(),day,5);
    local.changedColumns=()=>[0];
    viewport.setScene(local);
    assert(viewport.presentation?.scene===local);
    const latest=await TerrainScene.prepare(flat(200,100,3),catalog,cache(),day,5);
    latest.changedColumns=()=>Array.from({length:20000},(_,i)=>i);
    viewport.setScene(latest);
    let restored=false,settled=false;
    for(let n=0;n<1000;n++){
      const state=draw(zoomed),front=viewport.presentation!;
      assert(front.scene!==first,'An older camera build replaced a newer local patch');
      if(front.scene===local&&front.view.zoom===zoomed.zoom){
        restored=true;
        assert(state.pending&&!state.settled);
        equal(viewport.pick({x:24,y:12},zoomed)?.position.z,2);
      }
      if(!state.pending){settled=true;break;}
    }
    assert(restored&&settled&&viewport.presentation!.scene===latest);
  });
});
Deno.test('discard a pan buffer when an offscreen patch to the front is too large at the new camera',async()=>{
  await withViewport(async(_scene,_viewport,ctx)=>{
    const first=await TerrainScene.prepare(flat(64,40),catalog,cache(),day,5);
    const viewport=new TerrainViewport(first),draw=(x:number)=>viewport.draw(ctx,{x,y:48,zoom:1},128,96,1);
    for(let n=0;n<100;n++)if(!draw(0).pending)break;
    assert(draw(-1280).pending);
    // The edit covers the new view but misses every pixel in the displayed one.
    const read=flat(64,40),columns:number[]=[];
    read.terrain!.cells.forEach((cell,i)=>{if(i%64>=32){cell.ground=2;columns.push(i);}});
    const edited=await TerrainScene.prepare(read,catalog,cache(),day,5);
    edited.changedColumns=()=>columns;
    viewport.setScene(edited);
    assert(viewport.presentation?.scene===edited);
    // The jump may be sampled as a fast pan, which holds the refill back until the next speed sample,
    // 0.1 s later: wait by the clock.
    for(const end=performance.now()+2000;performance.now()<end;){
      const state=draw(-1280);
      assert(viewport.presentation?.scene===edited,'Stale pixels or picks during the pan');
      if(!state.pending){
        equal(viewport.pick({x:16,y:24},{x:-1280,y:48,zoom:1})?.position.z,2);
        return;
      }
    }
    throw new Error('Pan did not recover after discarding its obsolete buffer');
  });
});
Deno.test('zooming out replaces the buffer and publishes newly visible terrain without a pan',async()=>{
  await withViewport((scene,viewport,ctx)=>{
    const width=128,height=96,center={x:1600,y:400};
    const camera=(zoom:number)=>({x:width/2-center.x*zoom,y:height/2-center.y*zoom,zoom});
    const settle=(view:View)=>{
      for(let n=0;n<1000;n++)if(!viewport.draw(ctx,view,width,height,1.3).pending)return;
      throw new Error('Zoomed viewport never settled');
    };
    settle(camera(4));
    let operations=scene.operations;
    const point={x:8,y:height/2};
    assert(!viewport.pick(point,camera(.5)),'The initial buffer must exclude the newly exposed edge');
    // Include zooms sharing a physical raster scale as well as scale changes.
    for(const zoom of [2,1.5,1.3,1,.8,.5]) {
      const view=camera(zoom);
      assert(viewport.draw(ctx,view,width,height,1.3).pending,'A zoom change must request further frames');
      assert(scene.operations===operations,'Pending zoom work must preserve visible picks');
      let revealed=false;
      for(let n=0;n<1000;n++) {
        const result=viewport.draw(ctx,view,width,height,1.3);
        if(scene.operations!==operations) {
          assert(result.pending,'The visible reveal must publish before the full panning buffer finishes');
          assert(viewport.pick(point,view),'The reveal must already cover the newly visible edge');
          revealed=true;break;
        }
      }
      assert(revealed,'Zoom must show newly visible terrain before background buffering');
      const revealCount=scene.operations.length;
      settle(view);
      assert(scene.operations!==operations,'Zoom must publish a replacement without any pan');
      assert(scene.operations.length>revealCount,'Background work must expand the revealed area into the full buffer');
      operations=scene.operations;
      const expected=scene.pick(point,view);
      assert(expected,'Newly exposed edge must contain terrain');
      equal(viewport.pick(point,view)?.position,expected.position);
      assert(!viewport.draw(ctx,view,width,height,1.3).pending,'The replacement must settle at the unchanged camera');
    }
  });
});
Deno.test('local publications reuse terrain polygon rasters and update only changed animation spatial entries',async()=>{
  await withViewport(async(scene,viewport,ctx,canvases)=>{
    const camera={x:0,y:32,zoom:.5};
    for(let n=0;n<1000;n++)if(!viewport.draw(ctx,camera,128,96,1).pending)break;
    const compositor=new TrainCompositor(),operations=[...scene.operations];
    assert(operations.length>100);
    compositor.draw(ctx,camera,128,96,scene,operations,catalog,[],200,49);
    const bounds=scene.boundsFor.bind(scene);let examined=0;
    scene.boundsFor=op=>{examined++;return bounds(op);};
    operations[0]={...operations[0]};
    compositor.draw(ctx,camera,128,96,scene,operations,catalog,[],200,49);
    assert(examined<=2,'One changed operation must not rebuild every spatial entry');

    const read=mountain(),first=await TerrainScene.prepare(read,catalog,cache(),day,5);
    const before=canvases.length;
    first.paintOperations(ctx,view,128,96,first.operations);
    assert(canvases.length>before,'The terrain fixture must rasterize a polygon');
    const allocated=canvases.length;
    const next=await TerrainScene.prepare(read,catalog,cache(),day,5,first);
    next.paintOperations(ctx,view,128,96,next.operations);
    equal(canvases.length,allocated);
  });
});
Deno.test('terrain projection uses diagonal NE/SE/SW/NW quarters and source tree slope arithmetic',()=>{
  equal(mountainPoints({ne:4,se:1,sw:0,nw:2}),[{x:16,y:-16},{x:32,y:4},{x:16,y:16},{x:0,y:0}]);
  equal(treeOffset({ne:4,sw:0},{x:30,y:15}),{x:30,y:22});
  equal(treeOffset({ne:0,sw:4},{x:17,y:9}),{x:17,y:2});
  equal(treeOffset({ne:1,sw:0},{x:16,y:3}),{x:16,y:-5});
  equal(hsv([60,162,90]),[63,96,31]);equal(terrainColor([63,96,31],true),'#0f1807');
  const o={ne:4,se:0,sw:0,nw:0};
  assert(mountainColor(o,day,false)!==mountainColor(o,{season:'winter',night:false},false));
  equal(mountainColor(o,day,true,true),mountainColor(o,{season:'winter',night:true},true,true));
});
Deno.test('terrain picks literal independent ground, sloping face, clipping plane, sea plane and underwater targets',async()=>{
  const ground=await TerrainScene.prepare(flat(),catalog,cache(),day,5);
  equal(ground.pick({x:16,y:-8},view)?.position,{x:0,y:0,z:1});
  assert(!ground.pick({x:0,y:-16},view));assert(!ground.pick({x:-1,y:-8},view));
  const slope=await TerrainScene.prepare(mountain(),catalog,cache(),day,5);
  equal(slope.pick({x:16,y:-25},view)?.surface,'mountain');
  equal(slope.pick({x:48,y:-25},{x:16,y:25,zoom:2})?.surface,'mountain');
  const clipped=await TerrainScene.prepare(mountain(),catalog,cache(),day,1);
  assert(!clipped.pick({x:16,y:-25},view));equal(clipped.pick({x:16,y:-8},view)?.surface,'mountain');
  const underground=await TerrainScene.prepare(flat(1,1,3),catalog,cache(),day,1);
  equal(underground.pick({x:16,y:-8},view)?.surface,'underground');
  const sea=flat();sea.terrain!.waterLevel=3;
  const full=await TerrainScene.prepare(sea,catalog,cache(),day,5);
  equal(full.pick({x:16,y:-40},view)?.surface,'water');assert(!full.pick({x:16,y:-8},view));
  const under=await TerrainScene.prepare(sea,catalog,cache(),day,4);
  equal(under.pick({x:16,y:-8},view)?.surface,'ground');assert(!under.pick({x:16,y:-40},view));
});
Deno.test('terrain stored H/V boundaries include every asymmetric edge without phantom border cells',async()=>{
  const s=flat(2,3),scene=await TerrainScene.prepare(s,catalog,cache(),day,5),space=new WorldSpace(2,3,6);
  // Literal source coordinates for the four H/V corners, at z1.
  for(const [p,q] of [[{x:1,y:0,z:1},{x:16,y:-8}],[{x:2,y:1,z:1},{x:48,y:-8}],[{x:0,y:1,z:1},{x:16,y:8}],[{x:1,y:2,z:1},{x:48,y:8}]] as const) {
    equal(space.center(p),q);equal(scene.pick(q,view)?.position,p);
  }
  assert(!scene.pick({x:-2,y:0},view));assert(!scene.pick({x:82,y:0},view));
});
Deno.test('realized trees use selected sprite, saved order and alpha masks across all season/night variants without new decodes on revisit',async()=>{
  const s=mountain([0,0,0,0],true);s.terrain!.occupants[0].forest!.trees=[{x:16,y:8,sprite:0}];
  const before=JSON.stringify(s);let decodes=0;const images=new RecipeImageCache(async media=>{decodes++;const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
  for(const season of ['spring','summer','autumn','winter'] as const)for(const night of [false,true]) {
    const scene=await TerrainScene.prepare(s,catalog,images,{season,night},5);
    // Cedar tree's opaque centre is above its terrain diamond; its corner is transparent.
    equal(scene.pick({x:16,y:-35},view)?.surface,'forest');assert(!scene.pick({x:0,y:-48},view));
    const layers=scene.operations.filter(op=>'layer' in op).map(op=>'layer' in op?op.layer:undefined);
    equal(layers.at(-1)?.frame.key,'tree/0');
  }
  const count=decodes;await TerrainScene.prepare(s,catalog,images,day,5);equal(decodes,count);
  equal(JSON.stringify(s),before);
  equal(s.terrain!.occupants[0].forest!.trees,[{x:16,y:8,sprite:0}]);
});
Deno.test('terrain is ready with the bundled recipes and rejects missing recipes',async()=>{
  const c=structuredClone(catalog);c.renderRecipes=c.renderRecipes.filter(r=>!original.entities!.some(e=>e.definition.recipeId===r.id));
  let rejected=false;try{await TerrainScene.prepare(original,c,cache(),day,2);}catch{rejected=true;}assert(rejected);
  await TerrainScene.prepare(original,catalog,cache(),day,5);
});
Deno.test('creek connection variants and terrace front pixels retain entity targets and ground occlusion',async()=>{
  for(let mask=0;mask<16;mask++) {
    const s=flat(),e=structuredClone(original.entities![2]),o=structuredClone(original.terrain!.occupants[2]);
    e.anchor={x:0,y:0,z:1};o.creekConnections=mask;s.entities=[e];s.terrain!.occupants=[o];
    const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
    const creek=scene.operations.find(op=>'layer' in op&&op.layer.recipeId===e.definition.recipeId)!;
    assert('layer' in creek);equal(creek.layer.frame.selector.connections,[1,4,5].includes(mask)?5:[2,8,10].includes(mask)?10:mask);
    equal(scene.pick({x:16,y:-8},view)?.id,'3');
  }
  const s=flat(1,1,2),e=structuredClone(original.entities![0]),o=structuredClone(original.terrain!.occupants[0]);e.anchor={x:0,y:0,z:1};s.entities=[e];s.terrain!.occupants=[o];s.terrain!.cells[0].surface='terrace';
  const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
  equal(scene.pick({x:16,y:-2},view)?.surface,'terrace');equal(scene.pick({x:16,y:-24},view)?.surface,'ground');
  const cut=await TerrainScene.prepare(s,catalog,cache(),day,0);equal(cut.pick({x:16,y:8},view)?.surface,'underground');
  const terraceCut=await TerrainScene.prepare(s,catalog,cache(),day,1);equal(terraceCut.pick({x:16,y:-8},view)?.surface,'terrace');
});
Deno.test('neighboring voxel grid strokes stay behind opaque creek pixels',async()=>{
  const s=flat(1,2),e=structuredClone(original.entities![2]),o=structuredClone(original.terrain!.occupants[2]);
  e.anchor={x:0,y:0,z:1};s.entities=[e];s.terrain!.occupants=[o];
  const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
  const neighborGrid=scene.columnOperations(1).find(op=>'points' in op&&op.color==='transparent');
  const sharedEdge={x:23,y:-3.5};
  assert(neighborGrid?.terrainMasks?.some(m=>m.rows[Math.floor(sharedEdge.y-m.top)]?.[Math.floor(sharedEdge.x-m.left)]==='1'));
  equal(scene.pick(sharedEdge,view)?.id,e.id);
});
Deno.test('exposed cut steps above water draw and pick the water plane and mask neighboring ground grids',async()=>{
  const s=flat(3,5,1),space=new WorldSpace(3,5,6);
  s.terrain!.waterLevel=1;
  s.terrain!.cells[2*3+1]={ground:2,surface:'cut'};
  const raised=space.location({h:1,v:2,z:2}),gap={...raised,z:1};
  const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
  equal(scene.pick(space.center(gap),view)?.surface,'water');
  equal(scene.pick(space.center(gap),view)?.position,gap);
  equal(scene.pick(space.center(raised),view)?.surface,'ground');
  equal(scene.pick(space.center(raised),view)?.position,raised);
  // S and W neighbors draw after the water diamond; their ground grid must mask its pixels.
  for(const d of [4,6] as const) {
    const neighbor=move(gap,d),ns=space.storage(neighbor);
    const grid=scene.columnOperations(ns.v*3+ns.h).find(op=>'points' in op&&op.color==='transparent'&&op.edge==='#bbab73');
    const c=space.center(gap);
    assert(grid?.terrainMasks?.some(m=>m.rows[Math.floor(c.y-m.top)]?.[Math.floor(c.x-m.left)]==='1'));
  }
  // Once the SW foreground tile (v+2) covers the z=waterLevel diamond, no hidden water polygon is emitted.
  s.terrain!.cells[4*3+1]={ground:2,surface:'cut'};
  const covered=await TerrainScene.prepare(s,catalog,cache(),day,5);
  assert(!covered.columnOperations(2*3+1).some(op=>op.target.kind==='terrain'&&op.target.surface==='water'));
});
Deno.test('owned creek review admits ordered route skips and exact junction art',()=>{
  const definition=groundCatalogDefinitions.find(d=>d.handler==='creek')!.reference;
  const start={x:8,y:8,z:1},middle={x:9,y:8,z:1},end={x:9,y:9,z:1};
  const query=landQuery(original,end,start,'cover',definition)!;
  const cells=[
    {position:start,status:'placeable',value:'0',ownerId:null,definition,creekConnections:4},
    {position:middle,status:'placeable',value:'0',ownerId:'3',definition,creekConnections:15},
    {position:end,status:'protected',value:'0',ownerId:'4'},
  ];
  const preview={query,legal:true,reason:null,amount:'1600000',cells,reclaimed:[],positions:[start,middle,end]};
  const parsed=parseLandPreview(preview);
  equal(creekPreviewLayers(catalog,parsed,0,1,0).map(l=>l.frame.rectangle),[[96,0,32,16],[64,0,32,16]]);
  equal(creekPreviewLayers(catalog,parsed,0,0,0),[]);
  equal(creekPreviewLayers(catalog,parsed,0,1,2),[]);
  for(const change of [
    {amount:'1200000'},
    {cells:[cells[0],cells[2],cells[1]]},
    {cells:[cells[0],{...cells[1],creekConnections:4},cells[2]]},
    {cells:[cells[0],cells[1],{...cells[2],creekConnections:8}]},
  ]){
    let rejected=false;
    try{parseLandPreview({...preview,...change});}catch{rejected=true;}
    assert(rejected);
  }
});
Deno.test('terrace rims follow the upper block perimeter without shared edges or wall outlines',async()=>{
  for(const direction of [0,2,4,6] as const)for(const raised of [false,true]) {
    const s=flat(3,5,2),space=new WorldSpace(3,5,6),base=space.location({h:1,v:2,z:1});
    const neighbor=move(base,direction);if(raised)neighbor.z++;
    for(const [i,p] of [base,neighbor].entries()) {
      const e=structuredClone(original.entities![0]),o=structuredClone(original.terrain!.occupants[0]);
      e.id=String(i+1);e.anchor=p;o.entityId=e.id;s.entities!.push(e);s.terrain!.occupants.push(o);
      const {h,v}=space.storage(p);s.terrain!.cells[v*3+h]={ground:p.z+1,surface:'terrace'};
    }
    const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
    const rims=scene.operations.filter(op=>'points' in op&&op.edge==='#605420');
    equal(rims.length,raised?8:6);
    assert(rims.every(op=>op.target.surface==='ground'),'Only upper rims should be outlined');
    const cut=await TerrainScene.prepare(s,catalog,cache(),day,1);
    assert(!cut.operations.some(op=>'points' in op&&op.edge==='#605420'),'Hidden tops must not leave wall outlines');
  }
  const s=flat(1,1,2),e=structuredClone(original.entities![0]),o=structuredClone(original.terrain!.occupants[0]);
  e.anchor={x:0,y:0,z:1};s.entities=[e];s.terrain!.occupants=[o];s.terrain!.cells[0].surface='terrace';
  const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
  equal(scene.operations.filter(op=>'points' in op&&op.edge==='#605420').length,4);
  for(const [season,night,groundEdge,terraceEdge] of [
    ['spring',false,'#bbab73','#605420'],['spring',true,'#2e2a1c','#181508'],
    ['winter',false,'#c0c8d8','#606880'],['winter',true,'#303236','#181a20'],
  ] as const) {
    const variantScene=await TerrainScene.prepare(s,catalog,cache(),{season,night},5);
    const outlines=variantScene.operations.filter(op=>'points' in op&&op.edge);
    equal(outlines.map(op=>'points' in op&&op.edge),[groundEdge,...Array(4).fill(terraceEdge)]);
    equal(variantScene.pick({x:16,y:-24},view)?.surface,'ground');
  }
});
Deno.test('flat terrain rims mark upper height boundaries in every direction and variant',async()=>{
  for(const [season,night,edge] of [
    ['spring',false,'#605420'],['spring',true,'#181508'],
    ['winter',false,'#606880'],['winter',true,'#181a20'],
  ] as const)for(const [i,direction] of ([2,4,6,0] as const).entries()) {
    const s=flat(3,5,2),space=new WorldSpace(3,5,6),base=space.location({h:1,v:2,z:2});
    const neighbor=move(base,direction),{h,v}=space.storage(neighbor);
    s.terrain!.cells[v*3+h].ground=1;
    const scene=await TerrainScene.prepare(s,catalog,cache(),{season,night},5);
    const rims=scene.operations.filter(op=>'points' in op&&op.edge===edge);
    equal(rims.length,4);
    const rim=rims.find(op=>op.target.position.x===base.x&&op.target.position.y===base.y)!;
    assert('points' in rim);equal(rim.target.surface,'ground');equal(rim.target.position.z,2);
    const q=space.project(base),points=mountainPoints({ne:0,se:0,sw:0,nw:0});
    equal(rim.points,[points[i],points[(i+1)%4]].map(p=>({x:q.x+p.x,y:q.y+p.y})));
    const cut=await TerrainScene.prepare(s,catalog,cache(),{season,night},1);
    assert(!cut.operations.some(op=>'points' in op&&op.edge===edge),'Hidden tops must not leave rims');
  }
  const level=await TerrainScene.prepare(flat(3,5,2),catalog,cache(),day,5);
  assert(!level.operations.some(op=>'points' in op&&op.edge==='#605420'),'Level tile joins keep their faint grid');
});
Deno.test('natural plateau rims remain distinct where lower slopes meet the top, but not at level water',async()=>{
  for(const [direction,corners] of [[2,[0,0,4,4]],[4,[4,0,0,4]],[6,[4,4,0,0]],[0,[0,4,4,0]]] as const) {
    const s=flat(3,5,2),space=new WorldSpace(3,5,6),base=space.location({h:1,v:2,z:2});
    const neighbor={...move(base,direction),z:1},{h,v}=space.storage(neighbor);
    s.terrain!.cells[v*3+h].ground=1;
    const slope=mountain([...corners]),e=slope.entities![0],o=slope.terrain!.occupants[0];
    e.anchor=neighbor;s.entities=[e];o.position=neighbor;s.terrain!.occupants=[o];
    const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
    equal(scene.operations.filter(op=>'points' in op&&op.edge==='#605420'&&op.target.position.x===base.x&&op.target.position.y===base.y).length,1);
  }
  const s=flat(3,5,2);s.terrain!.waterLevel=2;s.terrain!.cells[7].ground=1;
  const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
  assert(!scene.operations.some(op=>'points' in op&&op.edge==='#605420'),'Water at the top height has no exposed drop');
});
Deno.test('all 21 exact forest treatments render overlays only on flat Mountains and cliffs use pinned quarter recipes',async()=>{
  const profile=bundledProfilesData().terrainProfile;
  for(const definition of profile.definitions.filter((d:any)=>d.treeSpriteCount>0)) {
    const s=mountain([0,0,0,0],true);s.terrain!.occupants[0].forest!.definition=definition.reference;
    s.terrain!.occupants[0].forest!.trees=[{x:16,y:8,sprite:0}];
    const scene=await TerrainScene.prepare(s,catalog,cache(),day,5);
    const overlay=scene.operations.some(op=>'layer' in op&&op.layer.frame.key==='ground');
    equal(overlay,/-[mg]$/.test(definition.reference.recipeId));
    s.terrain!.occupants[0].ne=4;s.entities![0].footprint[0].transparent=false;
    const slope=await TerrainScene.prepare(s,catalog,cache(),day,5);
    assert(!slope.operations.some(op=>'layer' in op&&op.layer.frame.key==='ground'));
  }
  const scene=await TerrainScene.prepare(mountain([0,1,2,3]),catalog,cache(),day,5);
  const cliffs=scene.operations.filter(op=>'layer' in op&&op.layer.recipeId.startsWith('system:cliff/'));
  equal(cliffs.map(op=>'layer' in op?op.layer.recipeId:''),['system:cliff/0/3/2','system:cliff/1/2/1']);
});
Deno.test('terrain palettes define 8 dark-to-bright HSV entries for every season and water',async()=>{
  const {default:copy}=await import('../src/lib/terrain-palettes.json',{with:{type:'json'}});
  equal(Object.keys(copy.palettes),['spring','summer','autumn','winter','water']);
  for(const colors of Object.values(copy.palettes)) {
    equal(colors.length,8);
    for(let i=0;i<colors.length;i++) {
      const [h,s,v]=colors[i];
      assert(h>=0&&h<=240&&s>=0&&s<=240&&v>=0&&v<=240);
      if(i>0) assert(v>colors[i-1][2]);
    }
  }
});
Deno.test('pre-connection landscape uses valid continuous terrain, realized forests, coast, cuts and terraces without gameplay entities or a creek',async()=>{
  const {demoScene,demoCamera}=await import('../src/lib/demo-scene.ts');
  const {parseMessage}=await import('../src/lib/protocol.ts');
  const snapshot=parseMessage(JSON.stringify({...demoScene,worldEpoch:'1'})) as Snapshot;
  assert(snapshot.terrain&&snapshot.entities);
  assert(Object.isFrozen(demoScene.terrain!.occupants[0]));
  equal(snapshot.trains,[]);equal(snapshot.tracks,[]);equal(snapshot.buildings,[]);
  const t=snapshot.terrain;
  const {sha256}=await import('../src/lib/content-recipes.ts');
  equal(await sha256(new TextEncoder().encode(t.provenance.requestJson)),t.provenance.requestHash);
  assert(t.cells.some(c=>c.ground<t.waterLevel)&&t.cells.some(c=>c.ground>t.waterLevel+2));
  assert(t.cells.filter(c=>c.surface==='natural').length>t.cells.length*.9);
  assert(!t.occupants.some(o=>o.kind==='creek'));
  assert(t.occupants.filter(o=>o.forest).every(o=>snapshot.entities!.find(e=>e.id===o.entityId)!.anchor.z>t.waterLevel));
  for(const kind of ['mountain','terrace'])assert(t.occupants.some(o=>o.kind===kind));
  assert(t.occupants.some(o=>o.ne>0&&o.ne<4));assert(t.occupants.some(o=>o.forest?.trees.length));
  const before=JSON.stringify(demoScene),scene=await TerrainScene.prepare(demoScene,catalog,cache(),day,15);
  assert(scene.operations.some(op=>op.target.surface==='water'));assert(scene.operations.some(op=>op.target.surface==='forest'));
  const under=await TerrainScene.prepare(demoScene,catalog,cache(),day,4);
  assert(under.operations.some(op=>op.target.surface==='underground'));
  equal(JSON.stringify(demoScene),before);
  for(const [w,h] of [[1920,1080],[1280,900],[360,800]])assert(Number.isFinite(demoCamera(w,h).zoom)&&demoCamera(w,h).zoom>0);
});
Deno.test('decorative loop closes with reciprocal source rail ports on a clear level bed; cars follow continuously and wrap independently',async()=>{
  const {demoLoop,demoLoopPeriod,demoCar}=await import('../src/lib/demo-railway-path.ts');
  const {demoScene}=await import('../src/lib/demo-scene.ts');
  const {directionTo}=await import('../src/lib/map-geometry.ts');
  const {default:rails}=await import('../../src/FreeTrain.Online.Content/reference-spatial.json',{with:{type:'json'}});
  const space=new WorldSpace(48,96,16),t=demoScene.terrain!;
  const {demoGround}=await import('../src/lib/demo-terrain.ts');
  const {inPolygon}=await import('../src/lib/terrain-renderer.ts');
  assert(demoLoop.length>100);equal(new Set(demoLoop.map(l=>`${l.position.x},${l.position.y}`)).size,demoLoop.length);
  for(let i=0;i<demoLoop.length;i++) {
    const {position:p,pattern}=demoLoop[i],a=demoLoop[(i+demoLoop.length-1)%demoLoop.length].position,b=demoLoop[(i+1)%demoLoop.length].position;
    assert(rails.normalRailPorts[pattern].includes(directionTo(p,a))&&rails.normalRailPorts[pattern].includes(directionTo(p,b)));
    const s=space.storage(p);equal(t.cells[s.v*48+s.h].ground,4);
    equal(demoGround(p.x,p.y).ground,4);
    assert([-4,-3,-2,-1,0,1,2,3,4].some(x=>[-4,-3,-2,-1,0,1,2,3,4].some(y=>demoGround(p.x+x,p.y+y).ground<4)));
    assert(!demoScene.entities!.some(e=>e.anchor.x===p.x&&e.anchor.y===p.y&&e.anchor.z===p.z));
  }
  // Every dry part of the island lies inside the circuit or in its narrow
  // outer beach strip, including the northern peninsula.
  for(const p of space.ground())if(demoGround(p.x,p.y).ground>=4&&!inPolygon(p,demoLoop.map(l=>l.position))) {
    assert(demoLoop.some(l=>Math.max(Math.abs(l.position.x-p.x),Math.abs(l.position.y-p.y))<=3));
  }
  const headings=demoLoop.map((l,i)=>directionTo(l.position,demoLoop[(i+1)%demoLoop.length].position));
  const runs:number[]=[];
  headings.forEach((h,i)=>{if(i===0||h!==headings[i-1])runs.push(1);else runs[runs.length-1]++;});
  assert(runs.length<=20&&Math.min(...runs)>=4&&Math.max(...runs)>=12);
  const angles=new Set<number>();let bentFollowers=false;
  for(let time=0;time<demoLoopPeriod;time+=125) {
    const head=demoCar(time,0),tail=demoCar(time,2);angles.add(head.angle);bentFollowers||=head.angle!==tail.angle;
    assert(Math.hypot(head.position.x-tail.position.x,head.position.y-tail.position.y)>1);
    const next=demoCar(time+.01,0);assert(Math.hypot(next.position.x-head.position.x,next.position.y-head.position.y)<.001);
  }
  equal(angles.size,16);assert(bentFollowers);
  equal(demoCar(0,0),demoCar(demoLoopPeriod,0));equal(demoCar(0,2),demoCar(demoLoopPeriod,2));
  assert(!t.occupants.some(o=>o.kind==='creek'));equal(demoScene.tracks,[]);equal(demoScene.trains,[]);
});
Deno.test('decorative rail and composed train use ready prepared art and reject missing car recipes',async()=>{
  const {DemoRailway}=await import('../src/lib/demo-railway.ts');
  await DemoRailway.prepare(catalog,cache());
  const missing={...catalog,renderRecipes:catalog.renderRecipes.filter(r=>r.id!=='{3983B298-ADB1-4905-94E5-03B7AAE5A221}-h')};
  let rejected=false;try{await DemoRailway.prepare(missing,cache());}catch{rejected=true;}assert(rejected);
});
Deno.test('synthetic rail-bed blending has no cut exemptions and restores the northeast slope occupants',async()=>{
  const {demoScene}=await import('../src/lib/demo-scene.ts');
  const {demoGroundGrid,demoSpace}=await import('../src/lib/demo-terrain.ts');
  const {demoCorridor}=await import('../src/lib/demo-railway-path.ts');
  const {validSnapshot}=await import('../src/lib/world-identity.ts');
  const read=structuredClone(demoScene) as Snapshot,t=read.terrain!;
  const grid=demoGroundGrid(demoCorridor(1));let slopes=0;
  assert(t.cells.every(c=>c.surface==='natural'||c.surface==='terrace'));
  for(let v=29;v<=31;v++)for(let h=32;h<=33;h++) {
    const c=t.cells[v*48+h],p=demoSpace.location({h,v,z:c.ground});
    equal(c.surface,'natural');
    equal(c.ground,grid[v*48+h].ground);
    if(grid[v*48+h].corners.some(n=>n!==0)) {
      const entity=read.entities!.find(e=>e.anchor.x===p.x&&e.anchor.y===p.y&&e.anchor.z===p.z);
      const o=t.occupants.find(o=>o.entityId===entity?.id&&o.kind==='mountain');
      assert(o);equal([o.ne,o.se,o.sw,o.nw],grid[v*48+h].corners);slopes++;
    }
  }
  assert(slopes>0);
  // Remove only the intentional inland Terrace garden. Validate the underlying
  // complete natural surface so no cut/terrace exemption can conceal a seam.
  t.cells=grid.map(c=>({ground:c.ground,surface:'natural'}));
  const terraces=new Set(t.occupants.filter(o=>o.kind==='terrace').map(o=>o.entityId));
  t.occupants=t.occupants.filter(o=>!terraces.has(o.entityId));read.entities=read.entities!.filter(e=>!terraces.has(e.id));
  assert(validSnapshot(read));
  for(const c of grid)assert(c.corners.every(n=>n>=0&&n<=4));
});

Deno.test('map publications reuse equal visuals and ignore a superseded preparation',async()=>{
  await withViewport(async(scene,_viewport,ctx)=>{
    const canvas={width:128,height:96,dataset:{},getContext:()=>ctx} as unknown as HTMLCanvasElement;
    let invalidations=0;
    const renderer=new MapRenderer(canvas,()=>invalidations++);
    const read=flat(200,100),prepare=TerrainScene.prepare;
    Object.assign(renderer,{catalog:Promise.resolve(catalog),packKey:`${read.requiredPacks[0].id}@${read.requiredPacks[0].version}`});
    const requests:PromiseWithResolvers<TerrainScene>[]=[];
    TerrainScene.prepare=()=>{
      const request=Promise.withResolvers<TerrainScene>();requests.push(request);return request.promise;
    };
    const draw=()=>renderer.draw({x:0,y:0,zoom:1},128,96,1,
      {heightCut:5,level:1,night:false,shape:'eastWest',remove:false});
    const flush=()=>new Promise(resolve=>setTimeout(resolve,0));
    try {
      renderer.setRead(read);draw();await flush();
      renderer.setRead({...structuredClone(read),tick:'99',revision:'99'});draw();await flush();
      equal(requests.length,1);
      renderer.setRead({...read,terrain:{...read.terrain!,geometryRevision:'100'},revision:'100'});draw();await flush();
      equal(requests.length,2);
      requests[0].resolve(scene);await flush();
      equal(invalidations,0);assert(!draw());
      requests[1].resolve(scene);await flush();
      equal(invalidations,1);
      for(let n=0;n<1000&&!draw();n++)assert(renderer.needsFrame);
      equal(canvas.dataset.renderRevision,'100');
    } finally {TerrainScene.prepare=prepare;}
  });
});

Deno.test('map republishes when only ground cover or owned land changes on an otherwise unchanged world',async()=>{
  await withViewport(async(scene,_viewport,ctx)=>{
    const canvas={width:128,height:96,dataset:{},getContext:()=>ctx} as unknown as HTMLCanvasElement;
    const renderer=new MapRenderer(canvas,()=>{});
    const base=flat(200,100),prepare=TerrainScene.prepare;
    Object.assign(renderer,{catalog:Promise.resolve(catalog),packKey:`${base.requiredPacks[0].id}@${base.requiredPacks[0].version}`});
    let requests=0;
    TerrainScene.prepare=()=>{requests++;return Promise.resolve(scene);};
    const draw=()=>renderer.draw({x:0,y:0,zoom:1},128,96,1,
      {heightCut:5,level:1,night:false,shape:'eastWest',remove:false});
    const flush=()=>new Promise(resolve=>setTimeout(resolve,0));
    const city=(ground:unknown[],properties:unknown[])=>({...base,mixed:{voxels:[],slopes:[],speedLimits:[],city:{ground,properties,structures:[],fences:[]}}}) as unknown as Snapshot;
    const farm={id:'7',revision:'1',definition:{packId:'p',contributionId:'c',recipeId:'r'},location:{x:1,y:1,z:1},owned:true,variant:0};
    try {
      renderer.setRead(city([],[]));draw();await flush();
      equal(requests,1);
      // The clock is paused: tick and every other visual stay the same.
      renderer.setRead({...city([farm],[]),revision:'2'});draw();await flush();
      equal(requests,2);
      renderer.setRead({...city([farm],[{id:'8',revision:'1',location:{x:2,y:1,z:1}}]),revision:'3'});draw();await flush();
      equal(requests,3);
      renderer.setRead({...city([farm],[{id:'8',revision:'1',location:{x:2,y:1,z:1}}]),revision:'4'});draw();await flush();
      equal(requests,3);
    } finally {TerrainScene.prepare=prepare;}
  });
});

Deno.test('map sprite changes retain the front buffer through preparation and progressive rendering',async()=>{
  await withViewport(async(scene,_viewport,ctx,canvases)=>{
    const prepare=TerrainScene.prepare;
    let complete!:(scene:TerrainScene)=>void,invalidated!:()=>void;
    let preparationStarted=Promise.withResolvers<void>();
    const images:unknown[]=[];
    ctx.drawImage=((image:unknown)=>{images.push(image);}) as typeof ctx.drawImage;
    const canvas={width:128,height:96,dataset:{},getContext:()=>ctx} as unknown as HTMLCanvasElement;
    const renderer=new MapRenderer(canvas,()=>invalidated());
    const read=flat(200,100);
    // Use the real scene/raster pipeline with controlled asynchronous preparation.
    Object.assign(renderer,{catalog:Promise.resolve(catalog),packKey:`${read.requiredPacks[0].id}@${read.requiredPacks[0].version}`});
    TerrainScene.prepare=()=>new Promise(resolve=>{complete=resolve;preparationStarted.resolve();});
    const camera={x:0,y:0,zoom:1};
    let options:MapOptions={heightCut:5,level:1,night:false,shape:'eastWest',remove:false};
    const draw=()=>{images.length=0;return renderer.draw(camera,128,96,1,options);};
    const settle=()=>{for(let n=0;n<1000;n++){draw();if(!renderer.needsFrame)return;}throw new Error('Map never settled');};
    const prepared=async(next:TerrainScene)=>{
      const ready=new Promise<void>(resolve=>{invalidated=resolve;});
      // Catalog/color preparation can cross several promise boundaries. Observe
      // the actual scene request instead of assuming one microtask starts it.
      await preparationStarted.promise;preparationStarted=Promise.withResolvers<void>();
      complete(next);await ready;
    };
    try {
      renderer.setRead(read);assert(!draw());await prepared(scene);settle();
      let front=images[0];assert(front);
      for(const variant of [{season:'spring',night:true},{season:'winter',night:true},{season:'winter',night:false}] as Variant[]) {
        options={...options,night:variant.night,season:variant.season};
        assert(draw(),'Loading sprites must retain a drawable scene');
        assert(images[0]===front,'Asynchronous preparation must preserve the front buffer');
        const replacement=await prepare(flat(200,100),catalog,cache(),variant,5);
        await prepared(replacement);
        assert(draw());assert(renderer.needsFrame);
        assert(images[0]===front,'The first progressive frame must still present the old buffer');
        settle();assert(images[0]!==front,'The completed replacement must flip buffers');
        front=images[0];
      }
      // A staged reveal can leave the spare smaller than the full 256x288 buffer.
      assert(canvases.filter(c=>c.width>=160&&c.height>=120).length===2,'Sprite changes must reuse the two viewport buffers');
      renderer.setRead({...read,worldEpoch:'another-world'});
      assert(!draw(),'A different world must not retain the previous world buffer');
      assert(images.length===0);
    } finally {TerrainScene.prepare=prepare;}
  });
});

Deno.test('map half-building previews use the selected side and direction sprite',async()=>{
 await withViewport(async(scene,_viewport,ctx)=>{
  const {fixedCityDefinitions}=await import('../src/lib/fixed-city-edit.ts');
  const read=flat(200,100),images=cache(),prepare=TerrainScene.prepare;
  const canvas={width:128,height:96,dataset:{},getContext:()=>ctx} as unknown as HTMLCanvasElement;
  const renderer=new MapRenderer(canvas);
  const ready=images.ready.bind(images);
  let frames:import('../src/lib/content-recipes.ts').Layer[]=[];
  images.ready=(content,layers,variant)=>{
   const ghosts=layers.filter(l=>l.entityId==='station-preview');
   if(ghosts.length)frames=[...ghosts];
   return ready(content,layers,variant);
  };
  TerrainScene.prepare=async()=>scene;
  Object.assign(renderer,{catalog:Promise.resolve(catalog),packKey:`${read.requiredPacks[0].id}@${read.requiredPacks[0].version}`,terrainCache:images});
  renderer.setRead(read);
  try{
   for(const d of fixedCityDefinitions.filter(d=>d.kind==='half'))for(const side of ['back','fore'] as const)for(const direction of [0,2,4,6] as const){
    frames=[];
    const position={x:0,y:0,z:1};
    const options:MapOptions={heightCut:5,level:1,night:false,shape:'eastWest',remove:false,
     cityPreview:{query:{expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:'0',expectedMinute:read.tick,expectedContentVersion:read.contentVersion,action:'place',position,definition:d.reference,ownerId:'0',expectedOwnerRevision:'0',half:{side,direction,color:0}},legal:true,reason:null,cost:d.unitPrice,positions:[position],losses:[]}};
    for(let n=0;n<100&&!frames.length;n++){renderer.draw({x:0,y:0,zoom:1},128,96,1,options);await Promise.resolve();}
    equal(frames.length,1);
    equal(frames[0].frame.selector,{direction,side:side==='fore'?0:1,color:0});
    const authored=catalog.renderRecipes.find(r=>r.id===d.reference.recipeId)!.frames.find(f=>f.selector.direction===direction&&f.selector.side===(side==='fore'?0:1))!;
    equal(frames[0].frame.anchor,authored.anchor);equal(frames[0].frame.rectangle,authored.rectangle);
   }
  }finally{TerrainScene.prepare=prepare;}
 });
});

Deno.test('certified local terrain edits patch the completed raster and picks atomically, while global changes retain the full redraw',async()=>{
 const {parseMessage,applyDelta,immutable}=await import('../src/lib/protocol.ts');
 const before=immutable(parseMessage(JSON.stringify(flat(200,100))) as Snapshot);
 const position=new WorldSpace(200,100,6).location({h:3,v:2,z:1});
 const definition={packId:before.requiredPacks[0].id,contributionId:'system:terrain/mountain',recipeId:'geometry:quarter-mountain-1'};
 const delta:import('../src/generated/contracts.ts').Delta={type:'delta',worldEpoch:before.worldEpoch,baseRevision:before.revision,revision:String(BigInt(before.revision)+1n),tick:before.tick,paused:true,cash:'0',ruleset:before.ruleset,contentVersion:before.contentVersion,requiredPacks:before.requiredPacks,
  trains:[],stations:[],buildings:[],tracks:[],removed:{trainIds:[],stationIds:[],buildingIds:[],trackPositions:[],entityIds:[]},
  entities:[{id:before.terrain!.nextEntityId,revision:'0',definition,anchor:position,footprint:[{offset:{x:0,y:0,z:0},transparent:false}],owned:false,silentlyReclaimable:false,value:'0'}],
  terrain:{waterLevel:0,constructionMode:false,geometryRevision:String(BigInt(before.terrain!.geometryRevision)+1n),nextEntityId:String(BigInt(before.terrain!.nextEntityId)+1n),cells:[],occupants:[{entityId:before.terrain!.nextEntityId,kind:'mountain',ne:1,se:0,sw:0,nw:0,creekConnections:0,forest:null}]}};
 const after=applyDelta(before,delta) as Snapshot;assert(after);
 await withViewport(async(_unused,_viewport,ctx)=>{
  const scene=await TerrainScene.prepare(before,catalog,cache(),day,5),viewport=new TerrainViewport(scene),camera={x:0,y:32,zoom:1};
  for(let n=0;n<1000;n++)if(!viewport.draw(ctx,camera,128,96,1).pending)break;
  const prior=scene.operations,edited=await TerrainScene.prepare(after,catalog,cache(),day,5,scene);
  let replayed=0;const paint=edited.paintOperations.bind(edited);
  edited.paintOperations=(...args)=>{replayed+=args[4].length;return paint(...args);};
  const images:unknown[]=[];ctx.drawImage=((image:unknown)=>images.push(image)) as typeof ctx.drawImage;
  viewport.draw(ctx,camera,128,96,1);const front=images.at(-1);
  viewport.setScene(edited);const result=viewport.draw(ctx,camera,128,96,1);
  assert(result.ready&&!result.pending,'A local edit must not rebuild the overscanned viewport');
  assert(scene.operations===prior,'The previous immutable scene must keep its old picks');
  assert(images.at(-1)===front,'Local changes must not copy the entire retained image');
  assert(replayed<prior.length/2,'Local repaint must query nearby operations instead of scanning the viewport');
  equal(viewport.pick({x:112,y:36},camera)?.id,before.terrain!.nextEntityId);
  const water={...delta,baseRevision:after.revision,revision:String(BigInt(after.revision)+1n),entities:[],terrain:{...delta.terrain!,waterLevel:1,geometryRevision:String(BigInt(after.terrain!.geometryRevision)+1n),occupants:[]}};
  const changed=applyDelta(after,water) as Snapshot;assert(changed);
  viewport.setScene(await TerrainScene.prepare(changed,catalog,cache(),day,5,edited));
  assert(viewport.draw(ctx,camera,128,96,1).pending,'A global water change must use the full redraw');
 });
});

/** Uneven ground with buildings, whose tall art reaches far from its own cell. */
function skyline(width:number,height:number):Snapshot {
  const s=cityScene(width,height);
  const definition=(size:number)=>fixedDefinitions.filter(d=>d.sizeX===size&&d.sizeY===size).sort((a,b)=>b.minimumHeight-a.minimumHeight)[0];
  for(let v=12,n=0;v<height-8;v+=12)for(let h=6;h<width-6;h+=9,n++)addCity(s,definition(1+n%2),h,v,n%5===4?0:undefined);
  return s;
}
/** The world without one of its buildings, as a later publication gives it. */
function demolish(read:Snapshot,id:string,edit:number):Snapshot {
  const city=read.mixed!.city!,revision=String(BigInt(read.revision)+BigInt(edit));
  return {...read,revision,entities:read.entities!.filter(e=>e.id!==id),mixed:{...read.mixed!,geometryRevision:revision,
    city:{...city,structures:city.structures.filter(b=>b.id!==id),producers:city.producers.filter(p=>p.ownerId!==id)}}};
}
const structure=(operations:readonly unknown[])=>operations.map(op=>JSON.stringify(op));
Deno.test('panned, refilled and patched images hold exactly what a fresh image of the same view holds',async()=>{
  await withViewport(async(_scene,_viewport,ctx)=>{
    for(const [width,height] of [[200,100],[64,72]]) {
      const images=cache(),read=skyline(width,height);
      const finished=new Set(read.mixed!.city!.structures.filter(b=>!b.construction.length).map(b=>b.id));
      let scene=await TerrainScene.prepare(read,catalog,images,day,31);
      assert(scene.boundedCells===(width===200));
      const viewport=new TerrainViewport(scene),now=performance.now;
      // Every reading takes time, so that images are built over many frames.
      let time=0;performance.now=()=>time+=.4;
      let edited:ReturnType<TerrainScene['boundsFor']>|undefined;
      const check=()=>{
        const p=viewport.presentation!,reaches=(op:(typeof p.operations)[number])=>{
          const b=scene.boundsFor(op),v=p.view;
          return v.x+b.right*v.zoom>=0&&v.y+b.bottom*v.zoom>=0&&v.x+b.left*v.zoom<=p.width&&v.y+b.top*v.zoom<=p.height;
        };
        assert(p.scene===scene);
        const fresh=[...scene.viewportOperations(p.view,p.width,p.height)].flat().filter(reaches);
        assert(fresh.length>100);
        equal(structure(p.operations),structure(fresh));
        const boxes=Array.from({length:6},(_,n)=>{const left=(p.width*n/7-p.view.x)/p.view.zoom,top=(p.height*n/7-p.view.y)/p.view.zoom;return {left,top,right:left+90,bottom:top+70};});
        for(const box of edited?[...boxes,edited]:boxes) {
          equal(structure(p.index.query(box)),structure(p.operations.filter(op=>{const b=scene.boundsFor(op);return b.left<=box.right&&b.right>=box.left&&b.top<=box.bottom&&b.bottom>=box.top;})));
        }
      };
      try {
        const camera={x:width===200?-1500:-250,y:-60,zoom:.5};let published=0,last:unknown,edits=0,patched=0;
        const frame=()=>{time+=16;const state=viewport.draw(ctx,camera,240,160,1);if(viewport.presentation&&viewport.presentation.view!==last){last=viewport.presentation.view;published++;check();}return state;};
        const settle=()=>{for(let n=0;n<4000;n++)if(!frame().pending)return;throw new Error('Viewport never settled');};
        settle();
        // A slow and a fast pan each way, partly over the map's edges.
        for(const [dx,dy,frames] of [[-3,0,40],[-30,0,14],[25,2,20],[0,-9,14],[4,3,30]]) {
          const before=published;
          for(let n=0;n<frames;n++){camera.x+=dx;camera.y+=dy;frame();}
          // An edit while an image is still being filled.
          const buildings=viewport.presentation!.operations.filter(op=>finished.has(op.target.id)),middle=buildings[buildings.length>>1];
          edited=scene.boundsFor(middle);check();
          const next=demolish(read,middle.target.id,++edits);
          scene=await TerrainScene.prepare(next,catalog,images,day,31,scene);viewport.setScene(scene);
          // An edit too large to patch leaves the old image until the refill.
          if(viewport.presentation!.scene===scene){patched++;check();}
          settle();check();assert(published>before);
        }
        assert(patched>0);
      }finally{performance.now=now;}
    }
  });
});
Deno.test('a small map scene that keeps unchanged cells equals a fresh scene after each edit',async()=>{
  const images=cache();let read=immutable(skyline(40,60)),scene=await TerrainScene.prepare(read,catalog,images,day,31);
  const row=<T,>(rows:readonly T[],i:number,value:T)=>rows.map((v,n)=>n===i?value:v);
  const terrain=(next:Partial<NonNullable<Snapshot['terrain']>>)=>({terrain:{...read.terrain!,...next}});
  const city=(next:object)=>({mixed:{...read.mixed!,city:{...read.mixed!.city!,...next}}});
  const entities=read.entities!,{structures:buildings,producers}=read.mixed!.city!,site=buildings.findIndex(b=>b.construction.length);
  const edits:(()=>object)[]=[
    ()=>terrain({cells:row(read.terrain!.cells,24*40+10,{...read.terrain!.cells[24*40+10],ground:3})}),
    ()=>city({structures:row(read.mixed!.city!.structures,site,{...buildings[site],construction:row(buildings[site].construction,0,{...buildings[site].construction[0],cell:{...buildings[site].construction[0].cell,state:1}})})}),
    ()=>({...city({structures:buildings.slice(1),producers:producers.filter(p=>p.ownerId!==buildings[0].id)}),entities:entities.filter(e=>e.id!==buildings[0].id)}),
    ()=>({...city({structures:buildings,producers}),entities}),
    ()=>terrain({cells:read.terrain!.cells.map((c,i)=>i%7?c:{...c,ground:2})}),
    ()=>city({fences:[{hostOwnerId:buildings[0].id,location:buildings[0].location,side:2,definition:fenceDefinitions.find(d=>!d.remover)!.reference}]}),
    ()=>city({fences:[]}),
    ()=>({revision:'99'}),
  ];
  for(const edit of edits) {
    const before=read;read=immutable({...read,...edit()} as Snapshot);
    // A live publication certifies terrain it did not touch, which allows the reuse.
    if(read.terrain===before.terrain){shareTerrainValidation(before,read);shareSnapshotValidation(before,read);}
    const next=await TerrainScene.prepare(read,catalog,images,day,31,scene),fresh=await TerrainScene.prepare(structuredClone(read),catalog,images,day,31);
    equal(structure(next.operations),structure(fresh.operations));
    // Every column that differs is reported, or its pixels would stay outdated.
    const changed=new Set(next.changedColumns(scene));
    for(let i=0;i<40*60;i++)if(!changed.has(i))equal(structure(next.columnOperations(i)),structure(scene.columnOperations(i)));
    scene=next;
  }
});
