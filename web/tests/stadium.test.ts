import assert from 'node:assert/strict';
import {parseMessageValue} from '../src/lib/protocol.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {stadiumAt,stadiumDefinition,stadiumQuery,isStadium} from '../src/lib/stadium-edit.ts';
import {CityRenderPlan} from '../src/lib/city-renderer.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {RecipeImageCache} from '../src/lib/content-recipes.ts';
import {variableCityArt} from '../src/lib/variable-city-art.ts';
import type {RenderCatalog} from '../src/lib/content-recipes.ts';
import type {Snapshot} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-17: EconomyPersistenceTests' world carries a real completed stadium (host
// 5) with its special listener, as StadiumStructure's constructor leaves it.
const raw=JSON.parse(await Deno.readTextFile(new URL('./fixtures/economy-v14.json.before.json',import.meta.url)));
const fresh=()=>snapshotRead(parseMessageValue(structuredClone(raw)) as Snapshot) as Snapshot&ReadState;
const catalog=variableCityArt(JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json',import.meta.url))) as RenderCatalog);

Deno.test('the stadium definition is the 10x6x2 anonymous structure and the fixture binds it to its state and listener',()=>{
 assert.deepEqual([stadiumDefinition.reference.contributionId,stadiumDefinition.sizeX,stadiumDefinition.sizeY,stadiumDefinition.minimumHeight,
  stadiumDefinition.unitPrice,stadiumDefinition.capacity,stadiumDefinition.population?.kind],
  ['{0EB17496-838E-43c8-941F-896EAF9396AF}',10,6,2,'330000000',40000,'StadiumPopulation']);
 const s=fresh();assert(validSnapshot(s));
 const host=s.mixed!.city!.structures.find(b=>isStadium(b.definition))!;
 assert.deepEqual([host.id,host.owned,host.subsidiary,host.caller,host.construction.length],['5',true,null,'legacyplayer',0]);
 const listener=s.mixed!.stationGraph!.listeners.find(l=>l.providerId===host.id)!,state=s.mixed!.economy!.stadiums[0];
 assert.deepEqual([listener.provider!.input,listener.provider!.special,listener.provider!.population.base,listener.provider!.population.entering],
  ['city-stadium',true,state.base,state.entering]);
});

Deno.test('forged stadium hosts, listeners and capacities reject the whole snapshot',()=>{
 type Live=any; // the raw wire projection, mutated before parsing (parsing freezes it)
 const forge=(f:(m:Live)=>void)=>{const r=structuredClone(raw);f(r.liveMixed);
  try{return validSnapshot(snapshotRead(parseMessageValue(r) as Snapshot) as Snapshot);}catch{return false;}};
 const host=(m:Live)=>m.city.structures.find((b:Live)=>isStadium(b.definition));
 const listener=(m:Live)=>m.stationGraph.listeners.find((l:Live)=>l.providerId===host(m).id);
 assert.equal(forge(()=>{}),true);
 assert.equal(forge(m=>{host(m).subsidiary={marketPrice:'1',totalLandValue:'0',callback:null};}),false);
 assert.equal(forge(m=>{host(m).caller='catalogplayer';}),false);
 assert.equal(forge(m=>{listener(m).provider.population.entering=11;}),false);
 assert.equal(forge(m=>{listener(m).provider.special=false;}),false);
 assert.equal(forge(m=>{listener(m).provider.landValue=7;}),false);
 assert.equal(forge(m=>{m.stationGraph.listeners=m.stationGraph.listeners.filter((l:Live)=>l.providerId!==host(m).id);}),false);
 assert.equal(forge(m=>{m.economy.stadiums[0].capacity=39999;}),false);
 assert.equal(forge(m=>{m.economy.stadiums=[];}),false);
});

Deno.test('the stadium tool places by definition and removes only a completed stadium it picks',()=>{
 const s=fresh(),host=s.mixed!.city!.structures.find(b=>isStadium(b.definition))!,inside={...host.location,x:host.location.x+9,y:host.location.y+5,z:host.location.z+1};
 const place=stadiumQuery(s,{x:3,y:4,z:2},false)!;
 assert.deepEqual([place.action,place.definition?.contributionId,place.ownerId,place.height],['place',stadiumDefinition.reference.contributionId,'0',undefined]);
 assert.equal(stadiumAt(s,inside)?.id,host.id);
 const remove=stadiumQuery(s,inside,true)!;
 assert.deepEqual([remove.action,remove.definition,remove.ownerId,remove.expectedOwnerRevision],['remove',null,host.id,host.revision]);
 assert.equal(stadiumQuery(s,{...inside,x:host.location.x+10},true),undefined);
 // Another city company is not selectable by the stadium tool.
 const other=s.mixed!.city!.structures.find(b=>!isStadium(b.definition))!;
 assert.equal(stadiumAt(s,other.location),undefined);
});

const images=()=>new RecipeImageCache(async media=>{const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
Deno.test('stadium.bmp and its night override render every visible cell with exact owner picks and the blue height cut',async()=>{
 const s=fresh(),host=s.mixed!.city!.structures.find(b=>isStadium(b.definition))!;
 const recipe=catalog.renderRecipes.find(r=>r.id===stadiumDefinition.reference.recipeId)!;
 assert.equal(recipe.handler,'fixed-3d');
 const visible=recipe.frames.filter(f=>f.status!=='invisible');assert.equal(visible.length,75);assert.equal(recipe.frames.length,120);
 for(const night of [false,true]){
  const plan=new CityRenderPlan(s,catalog,{season:'summer',night});
  const layers=plan.layers.filter(l=>l.entityId===host.id);
  assert.equal(layers.length,visible.length);
  assert(layers.every(l=>l.frame.masks?.[`summer/${night?'night':'day'}`]));
  // StadiumStructure.heightCutColor (51,115,179) on the base cells below the cut.
  const cut=[...plan.columnIndices].flatMap(i=>plan.operations(i,host.location.z,0,false)).filter(o=>o.target.id===host.id);
  assert.equal(cut.length,stadiumDefinition.sizeX*stadiumDefinition.sizeY);
  assert(cut.every(o=>'color' in o&&o.color==='#3373b3'));
  // Opaque pixels of the drawn sprite pick the stadium owner (alpha masks).
  const scene=await TerrainScene.prepare(s,catalog,images(),{season:'summer',night},s.map.levels-1);let picked=0;
  for(const o of scene.operations)if(o.target.id===host.id&&'layer' in o){const l=o.layer,[x,y,z]=l.position,[ax,ay]=l.frame.anchor!,
    mask=catalog.masks[l.frame.masks![`summer/${night?'night':'day'}`]],row=mask.findIndex(r=>r.includes('1'));if(row<0)continue;
   if(scene.pick({x:16*(x+y)-ax+mask[row].indexOf('1')+.5,y:8*(y-x)-16*z-ay+row+.5},{x:0,y:0,zoom:1})?.id===host.id)picked++;}
  assert(picked>0);
 }
 const day=catalog.pictures?.find(p=>p.id===stadiumDefinition.reference.contributionId)?.variants[0];
 assert.match(day!.day.path,/stadium\.bmp$/);assert.match(day!.night.path,/stadium_n\.bmp$/);
});
