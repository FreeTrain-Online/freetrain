import { bundledCatalog, bundledProfilesData } from './helpers/prepared-content.ts';
import { PluginContentError, RecipeImageCache, RasterCache, instantiate, traversal, composeTrain, validateCatalog, halfBlend, missingArtRecipes, placeholderColor, type RenderCatalog, type Recipe } from '../src/lib/content-recipes.ts';
import { MediaLoadError, missingAssets } from '../src/lib/missing-assets.ts';
import { objectOrigin } from '../src/lib/object-provenance.ts';
import { catalogItems } from '../src/lib/building-catalog.ts';
const stationaryTypes = bundledProfilesData().stationaryTypes;
const assert=(value:unknown,message='Assertion failed')=>{if(!value)throw new Error(message);};
const equal=(a:unknown,b:unknown)=>assert(JSON.stringify(a)===JSON.stringify(b),JSON.stringify([a,b]));
const c=bundledCatalog() as RenderCatalog;
const byHandler=(handler:string)=>c.renderRecipes.find(r=>r.handler===handler)!;
Deno.test('catalog groups all 54 exact variants without merging plugins, heights or prices across locales',()=>{
  const en=catalogItems('stationary','en',c),ja=catalogItems('stationary','ja',c);
  equal(en.map(g=>g.variants.length),[8,8,8,8,6,12,2,1,1]);
  equal(en.map(g=>g.id),ja.map(g=>g.id));
  const ids=en.flatMap(g=>g.variants.map(v=>v.id));
  equal(ids,stationaryTypes.map(t=>t.id)); assert(new Set(ids).size===54);
  equal(en[0].title,'Brick pier'); equal(ja[0].title,'レンガ橋脚');
  assert(en[0].id!==en[6].id && en[0].title===en[6].title);
  equal(catalogItems('signal','en',c).map(g=>g.variants.length),[1,1,1,1,1]);
});
Deno.test('object provenance retains original XML plugin author/title and never guesses missing credits',()=>{
  equal(objectOrigin(c,'{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}'),{author:'川口耕介',plugin:'鉄道用信号機'});
  equal(objectOrigin(c,'{98619BD4-46C3-4B91-85FE-11147914F2A5}-A'),{author:'いっちー',plugin:'もっともっと橋脚'});
  equal(objectOrigin(c,'not-a-contribution'),undefined);
  const missing=structuredClone(c);
  missing.plugins!.find(p=>p.id==='org.kohsuke.freetrain.rail.signal')!.author='';
  equal(objectOrigin(missing,'{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}'),{plugin:'鉄道用信号機'});
  delete missing.plugins;
  equal(objectOrigin(missing,'{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}'),undefined);
});
Deno.test('all compiled source recipes and masks validate and exact identity rejects drift',()=>{
  validateCatalog(c);assert(c.renderRecipes.length>=812);
  const invalid=structuredClone(c);invalid.renderRecipes.push(invalid.renderRecipes[0]);
  let failure:unknown;try{validateCatalog(invalid);}catch(error){failure=error;}
  assert(failure instanceof PluginContentError&&failure.pluginId===invalid.renderRecipes[0].pluginId&&failure.contributionId===invalid.renderRecipes[0].id);
});
Deno.test('variable buildings assemble every declared height with source top-first overlap priority',()=>{
  for(const r of c.renderRecipes.filter(r=>r.handler==='variable-height')) {
    for(let height=Number(r.fields.minHeight);height<=Number(r.fields.maxHeight);height++) {
      const layers=instantiate(r,'building',[5,6,2],{height});
      assert(layers.every(l=>l.position[2]>=2 && l.position[2]<2+height));
      const top=layers.filter(l=>l.position[2]===height+1);assert(top.length>0);assert(top.every(l=>l.frame.key.startsWith('top/0/')));
    }
  }
});
Deno.test('train compositions preserve body defaults and tail-wins single-car source behavior',()=>{
  const r=c.renderRecipes.find(r=>r.handler==='train-composition' && (r.fields.composition as Record<string,string>).tail)!;
  const comp=r.fields.composition as Record<string,string>;
  equal(composeTrain(c,r.id,1),[comp.tail]);equal(composeTrain(c,r.id,3),[comp.head??comp.body,comp.body,comp.tail]);
  for(const car of c.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler))) {
    const n=car.fields.asymmetric?16:8;
    for(let angle=0;angle<n;angle++)assert(instantiate(car,'car',[0,0,0],{angle}).length===1);
  }
});
Deno.test('draw and reverse picking share traversal, cut, crop anchor and variant alpha mask',async()=>{
  const r=byHandler('land-0d'),f=r.frames[0],key='spring/day',rows=c.masks[f.masks![key]];
  const row=rows.findIndex(row=>row.includes('1')),column=rows[row].indexOf('1');
  const layers=[...instantiate(r,'back',[0,0,0]),...instantiate(r,'front',[0,0,0])];
  equal(traversal(layers).map(l=>l.entityId),['back','front']);equal(traversal(layers,-1),[]);
  const cache=new RecipeImageCache(async media=>{
    const b=Object.values(c.surfaceSets).flatMap(s=>Object.values(s)).find(b=>b.image.url===media.url)!;
    return {image:{} as CanvasImageSource,width:b.width,height:b.height};
  });
  const ready=await cache.ready(c,layers,{season:'spring',night:false}), calls:unknown[][]=[];
  const ctx={imageSmoothingEnabled:true,drawImage:(...args:unknown[])=>calls.push(args)} as unknown as CanvasRenderingContext2D;
  const view={x:100,y:100,zoom:2};ready.draw(ctx,view);assert(calls.length===2);
  const x=100-f.anchor![0]*2+column*2+1,y=100-f.anchor![1]*2+row*2+1;
  assert(ready.pick(x,y,view)?.entityId==='front');assert(!ready.pick(x,y,{...view,heightCut:-1}));
  assert(!ready.pick(-100,-100,view));
  equal(halfBlend([255,3,9,255],[1,5,8,255]),[127,3,8,255]);
  equal(halfBlend([255,3,9,0],[1,5,8,255]),[1,5,8,255]);
});
Deno.test('scene readiness resolves shared sprite and base sheets once without dropping layers',async()=>{
  const [layer]=instantiate(byHandler('land-0d'),'ground',[0,0,0]);
  const surface=layer.frame.surfaceSet!,base=Object.keys(c.surfaceSets).find(id=>id!==surface)!;
  const frame={...layer.frame,baseSurfaceSet:base};
  const layers=Array.from({length:100},(_,i)=>({...layer,entityId:String(i),frame}));
  const cache=new RecipeImageCache(),requests:string[]=[];
  cache.get=async media=>{
    requests.push(media.url);
    const binding=[surface,base].map(id=>c.surfaceSets[id]['spring/day']).find(b=>b.image===media)!;
    return {image:{} as CanvasImageSource,width:binding.width,height:binding.height};
  };
  const scene=await cache.ready(c,layers,{season:'spring',night:false});
  equal(requests,[surface,base].map(id=>c.surfaceSets[id]['spring/day'].image.url));
  assert(scene.layers===layers);
});
Deno.test('asset readiness deduplicates concurrent decodes and evicts failures for retry',async()=>{
  const media=Object.values(c.surfaceSets)[0]['spring/day'].image;
  let attempts=0;const cache=new RecipeImageCache(async()=>{attempts++;if(attempts===1)throw new Error('offline');return {image:{} as CanvasImageSource,width:1,height:1};});
  await Promise.allSettled([cache.get(media),cache.get(media)]);assert(attempts===1);
  await Promise.all([cache.get(media),cache.get(media)]);assert(attempts===2);
});

/** A 2D context stub recording sprite draws and the strokes' style and segment ends. */
function recordingContext() {
  const sprites:unknown[][]=[],strokes:{style:string;points:[number,number][]}[]=[];let points:[number,number][]=[];
  const ctx={imageSmoothingEnabled:true,strokeStyle:'',lineWidth:1,lineJoin:'',lineCap:'',drawImage:(...args:unknown[])=>sprites.push(args),
    save(){},restore(){},beginPath(){points=[];},closePath(){},moveTo(x:number,y:number){points.push([x,y]);},lineTo(x:number,y:number){points.push([x,y]);},
    stroke(){strokes.push({style:String(ctx.strokeStyle),points});}};
  return {ctx:ctx as unknown as CanvasRenderingContext2D,sprites,strokes};
}
Deno.test('P10-10: missing media draws a red X placeholder per object voxel, stays pickable and is reported once',async()=>{
  missingAssets.clear();
  const variant={season:'spring',night:false} as const,key='spring/day',view={x:0,y:0,zoom:1};
  const road=byHandler('road'),fence=byHandler('fence');
  const roadLayers=instantiate(road,'road-1',[0,0,0]),fenceLayers=instantiate(fence,'fence-1',[1,0,0]);
  const broken=roadLayers[0].frame.surfaceSet!,brokenUrl=c.surfaceSets[broken][key].image.url;
  assert(fenceLayers.every(l=>l.frame.surfaceSet!==broken&&l.frame.baseSurfaceSet!==broken),'Fixture recipes share no surface');
  const requests:string[]=[];
  const cache=new RecipeImageCache(async media=>{
    requests.push(media.url);
    if(media.url===brokenUrl)throw new MediaLoadError('unavailable','404');
    const b=Object.values(c.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;
    return {image:{} as CanvasImageSource,width:b.width,height:b.height};
  });
  const road2=instantiate(road,'road-2',[2,0,0]),layers=[...roadLayers,...road2,...fenceLayers];
  const scene=await cache.ready(c,layers,variant);
  assert(scene.layers===layers,'Every layer is kept');
  assert(scene.placeholders.has(road.id)&&scene.lacksArt(roadLayers[0])&&!scene.lacksArt(fenceLayers[0]));
  // The road's art is never drawn; each road voxel gets one red X however many frames it has, and the fence draws normally.
  const drawn=recordingContext();
  scene.draw(drawn.ctx,view,{kind:'normal'},traversal(layers));
  equal(drawn.sprites.length,fenceLayers.length);
  equal(drawn.strokes.length,new Set([...roadLayers,...road2].map(l=>l.entityId+l.position.join())).size);
  assert(drawn.strokes.every(s=>s.style===placeholderColor));
  // A voxel's hexagon (16,-16)…(0,-8) from its projected point, then the X's two diagonals through the voxel centre (16,0).
  const [x,y,z]=roadLayers[0].position,ox=16*(x+y),oy=8*(y-x)-16*z;
  const expected=[[16,-16],[32,-8],[32,8],[16,16],[0,8],[0,-8],[0,-8],[32,8],[32,-8],[0,8]].map(([px,py])=>[ox+px,oy+py]);
  assert(drawn.strokes.some(s=>JSON.stringify(s.points)===JSON.stringify(expected)),'The voxel outline and X');
  const single=recordingContext();scene.paintNormal(single.ctx,view,roadLayers[0]);equal([single.sprites.length,single.strokes.length],[0,1]);
  // The placeholder picks like the object: inside the voxel's hexagon, not outside it.
  equal(scene.pick(ox+16,oy,view,traversal(roadLayers))?.entityId,'road-1');
  assert(!scene.pick(ox+1,oy-15,view,traversal([roadLayers[0]])));
  equal(missingAssets.list,[{kind:'picture',packId:c.packId,pluginId:road.pluginId,contributionId:road.id,url:brokenUrl,reason:'unavailable'}]);
  // Scenes are prepared per publication: the failure is remembered, not refetched.
  const count=requests.filter(u=>u===brokenUrl).length;
  await cache.ready(c,layers,variant);equal(requests.filter(u=>u===brokenUrl).length,count);
  // A derived catalog can name a recipe it cannot draw (the colour-test car without its template).
  const derived={...c,[missingArtRecipes]:new Set([fence.id])};
  assert((await cache.ready(derived,fenceLayers,variant)).lacksArt(fenceLayers[0]));
  // An extent that differs from the catalog is a mismatch, also a placeholder.
  missingAssets.clear();
  const wrong=new RecipeImageCache(async()=>({image:{} as CanvasImageSource,width:1,height:1}));
  assert((await wrong.ready(c,fenceLayers,variant)).lacksArt(fenceLayers[0]));
  assert(missingAssets.list.length>0&&missingAssets.list.every(e=>e.reason==='mismatch'&&e.contributionId===fence.id));
  // A new cache (new world or catalog) retries, and a success clears the entry.
  const healed=new RecipeImageCache(async media=>{const b=Object.values(c.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
  assert(!(await healed.ready(c,fenceLayers,variant)).lacksArt(fenceLayers[0]));equal(missingAssets.list,[]);
});
function withCanvases(run:(canvases:{width:number;height:number}[])=>Promise<void>|void) {
  const descriptor=Object.getOwnPropertyDescriptor(globalThis,'OffscreenCanvas'),canvases:{width:number;height:number}[]=[];
  const context=()=>{let scale=1;return new Proxy({setTransform:(a:number)=>{scale=a;},getTransform:()=>({a:scale})},{get:(t,k)=>Reflect.get(t,k)??(()=>{})}) as unknown as CanvasRenderingContext2D;};
  class Canvas {private ctx=context();constructor(public width:number,public height:number){canvases.push(this);}getContext(){return this.ctx;}}
  Object.defineProperty(globalThis,'OffscreenCanvas',{configurable:true,writable:true,value:Canvas});
  return Promise.resolve(run(canvases)).finally(()=>{if(descriptor)Object.defineProperty(globalThis,'OffscreenCanvas',descriptor);else Reflect.deleteProperty(globalThis,'OffscreenCanvas');});
}
Deno.test('raster cache evicts the least recently used raster past its budget',()=>withCanvases(()=>{
  const cache=new RasterCache(3*4*100),draws:string[]=[],get=(key:string)=>cache.get(key,10,10,()=>draws.push(key));
  const a=get('a');get('b');get('c');assert(get('a')===a,'A hit returns the same raster');
  get('d');equal(draws,['a','b','c','d']);
  get('a');get('c');equal(draws,['a','b','c','d'],'Recently used rasters survive');
  get('b');equal(draws,['a','b','c','d','b'],'The least recently used raster was evicted');
  equal(cache.get('huge',4096,1025,()=>{}),undefined);
}));
Deno.test('scaled sprite crops survive across scenes prepared from one image cache',()=>withCanvases(async canvases=>{
  const images=new RecipeImageCache(async media=>{const b=Object.values(c.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
  const layers=instantiate(byHandler('road'),'1',[0,0,0]),view={x:.25,y:0,zoom:1.5},variant={season:'spring',night:false} as const;
  const ctx=new OffscreenCanvas(1,1).getContext('2d')! as unknown as CanvasRenderingContext2D,before=canvases.length;
  const first=await images.ready(c,layers,variant);first.paintNormal(ctx,view,layers[0],true);
  equal(canvases.length,before+1);
  const next=await images.ready(c,layers,variant);next.paintNormal(ctx,view,layers[0],true);
  equal(canvases.length,before+1);
  const night=await images.ready(c,layers,{season:'spring',night:true});night.paintNormal(ctx,view,layers[0],true);
  equal(canvases.length,before+2);
}));
