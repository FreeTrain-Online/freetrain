import assert from 'node:assert/strict';
import {messages} from '../src/lib/localization.ts';
import {alignFenceEnd,fenceDefinitions,fenceLayer,fenceName,fencePointerSide,fencePreviewLayers} from '../src/lib/fence-edit.ts';
import {cityProfile} from '../src/lib/city-state.ts';
import {RecipeImageCache,type RenderCatalog,type Variant} from '../src/lib/content-recipes.ts';
import {WorldSpace} from '../src/lib/map-geometry.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {applyDelta,immutable,parseLandPreview,parseMessageValue} from '../src/lib/protocol.ts';
import {catalogPreviewLayers} from '../src/lib/catalog-preview.ts';
import {addCity,cityScene} from './helpers/city-scene.ts';
import {addRail} from './helpers/station-scene.ts';
import type {Delta} from '../src/generated/contracts.ts';

const catalog=JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json',import.meta.url))) as RenderCatalog;
const spring:Variant={season:'spring',night:false};
const images=new RecipeImageCache(async media=>{
 const source=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;
 return {image:{} as CanvasImageSource,width:source.width,height:source.height};
});
const removerId='{1CEA6341-70DA-4C06-C477-D67403CBD03E}';
const worksiteId='{3C004934-9F91-46C1-C477-CA3AD090FC3A}-0';
const hedgeId='{3C004934-9F91-46C1-C477-CA3AD090FC3A}-4';
const definition=(id:string)=>fenceDefinitions.find(d=>d.reference.recipeId===id)!.reference;
const view={x:0,y:0,zoom:1};

Deno.test('all 17 prepared fence recipes use source direction crops and have bilingual labels and nonempty seasonal alpha',()=>{
 const recipes=catalog.renderRecipes.filter(r=>r.handler==='fence');
 assert.equal(recipes.length,17);assert.equal(fenceDefinitions.length,17);
 for(const recipe of recipes){
  const name=fenceName(recipe.id);
  assert(messages.en[name]&&messages.ja[name],recipe.id);
  assert.equal(catalogPreviewLayers(catalog,recipe.id).length,16);
  for(let side=0;side<4;side++){
   const l=fenceLayer(recipe,'fixture',{x:14,y:12,z:2},15,side);
   assert.deepEqual(l.frame.rectangle,[(recipe.id===worksiteId?[0,32,64,96]:[64,96,0,32])[side],0,32,32]);
   assert.deepEqual(l.frame.anchor,[0,16]);
   assert.equal(l.frame.stage,side<2?0:40);
   assert.equal(l.frame.selector.direction,side*2);
   for(const season of ['spring','summer','autumn','winter'])for(const light of ['day','night']){
    const mask=catalog.masks[l.frame.masks![`${season}/${light}`]];
    assert.equal(mask.length,32);
    assert(mask.some(r=>r.includes('1'))&&mask.some(r=>r.includes('0')));
   }
  }
 }
});

Deno.test('a single voxel uses four independent sides and the remover ghost shows only reviewed changes',()=>{
 const position={x:14,y:12,z:2};
 const edge=(side:number,previous=null as ReturnType<typeof definition>|null)=>({side,previous});
 const base={
  query:{expectedWorldEpoch:'1',expectedGeometryRevision:'2',expectedMinute:'0',expectedContentVersion:'mixed-railway-content-1',
   action:'fence',anchor:position,end:position,definition:definition(worksiteId)},
  legal:true,reason:null,amount:'1',cells:[{position,status:'placeable',value:'0',ownerId:null,
   fenceEdges:[edge(0),edge(2),edge(3),edge(1)]}],reclaimed:[],positions:[position],
 };
 const quote=parseLandPreview(base);
 assert.deepEqual(fencePreviewLayers(catalog,quote,15,2,0).map(l=>l.frame.selector.direction),[0,2,4,6]);
 assert.equal(fencePreviewLayers(catalog,quote,15,1,0).length,0);
 const q={...base.query,definition:definition(removerId),fenceSide:2};
 const c={...base.cells[0],status:'removable',ownerId:'2',fenceEdges:[edge(2,definition(hedgeId))]};
 const removal={...base,query:q,amount:'0',cells:[c]};
 assert.equal(fencePreviewLayers(catalog,parseLandPreview(removal),15,2,0)[0].recipeId,removerId);
 for(const bad of [{amount:'1'},{cells:[{...c,fenceEdges:[edge(0,definition(hedgeId))]}]},{cells:[{...c,fenceEdges:[edge(2,definition(removerId))]}]},
  {cells:[{...c,ownerId:null}]},{positions:[{...position,x:15}]}])assert.throws(()=>parseLandPreview({...removal,...bad}));
 assert.deepEqual(alignFenceEnd(position,{x:16,y:14,z:2}),{x:16,y:12,z:2});
 assert.equal(fencePointerSide(position,{x:16,y:12,z:2},{x:14,y:8}),2);
 assert.equal(fencePointerSide(position,{x:14,y:14,z:2},{x:16,y:8}),1);
 assert.deepEqual([[10,5],[20,5],[20,10],[10,10]].map(([x,y])=>fencePointerSide(position,position,{x,y})),[0,1,2,3]);
});

Deno.test('terrain scene paints behind and in front of a host, picks exact alpha, and invalidates removal',async()=>{
 const s=cityScene(),building=addCity(s,undefined,10,22,0);
 const space=new WorldSpace(s.map.width,s.map.height,s.map.levels);
 const hostPosition=space.location({h:12,v:22,z:2}),city=s.mixed!.city!;
 const id=s.mixed!.nextEntityId;
 const previous=await TerrainScene.prepare(s,catalog,images,spring,31);
 const next=structuredClone(s);
 next.entities!.push({id,revision:'0',anchor:hostPosition,definition:cityProfile.fenceHostDefinition,
  footprint:[{offset:{x:0,y:0,z:0},transparent:true}],owned:true,silentlyReclaimable:true,value:'0'});
 next.mixed!.nextEntityId=String(BigInt(id)+1n);
 next.mixed!.city!.fenceHosts.push({id,revision:'0',location:hostPosition});
 for(const [hostOwnerId,location] of [[id,hostPosition],[building.id,building.location]] as const)
  for(const side of [0,1,2,3])next.mixed!.city!.fences.push({hostOwnerId,location,side,definition:definition(hedgeId)});
 const scene=await TerrainScene.prepare(next,catalog,images,spring,31,previous);
 const atBuilding=scene.operations.filter(o=>o.target.position.x===building.location.x&&o.target.position.y===building.location.y&&o.target.position.z===2);
 assert.deepEqual(atBuilding.slice(0,2).map(o=>o.target.kind==='fence'?o.target.side:-1),[0,1]);
 assert(atBuilding.slice(2,-2).every(o=>'layer' in o&&o.layer.recipeId.startsWith('system:construction/')));
 assert.deepEqual(atBuilding.slice(-2).map(o=>o.target.kind==='fence'?o.target.side:-1),[2,3]);
 const origin=space.project(hostPosition),point={x:origin.x+24.5,y:origin.y+10.5};
 const pick=scene.pick(point,view);
 assert.equal(pick?.kind,'fence');assert(pick?.kind==='fence'&&pick.side===2);
 assert.notEqual(scene.pick(space.center(hostPosition),view)?.kind,'fence');
 const restored=await TerrainScene.prepare(s,catalog,images,spring,31,scene);
 assert.notEqual(restored.pick(point,view)?.kind,'fence');
 assert(scene.changedColumns(previous)!.length>=2);
 assert(restored.changedColumns(scene)!.length>=2);
 assert(!(await TerrainScene.prepare(next,catalog,images,spring,1)).operations.some(o=>o.target.kind==='fence'));
 assert.equal(city.fences.length,0);
});

Deno.test('coalesced rail creation and fence edit retain the new Traffic owner and reject impossible owner revisions',()=>{
 const before=immutable(cityScene()),after=structuredClone(before);
 const hostOwnerId=addRail(after,10,22);
 const owner=after.entities!.find(e=>e.id===hostOwnerId)!;
 owner.revision='1';
 after.mixed!.city!.fences.push({hostOwnerId,location:owner.anchor,side:2,definition:definition(hedgeId)});
 after.mixed!.geometryRevision='2';
 const delta:Delta={
  type:'delta',baseRevision:before.revision,revision:String(BigInt(before.revision)+2n),
  worldEpoch:before.worldEpoch,tick:before.tick,paused:before.paused,cash:before.cash,ruleset:before.ruleset,
  contentVersion:before.contentVersion,requiredPacks:before.requiredPacks,entities:after.entities,
  mixed:after.mixed,terrain:{geometryRevision:'0',nextEntityId:'1',waterLevel:0,constructionMode:false,cells:[],occupants:[]},
  trains:[],stations:[],buildings:[],tracks:[],removed:{trainIds:[],stationIds:[],buildingIds:[],trackPositions:[],entityIds:[]},
 };
 const applied=applyDelta(before,parseMessageValue(delta) as Delta);
 assert.equal(applied?.entities?.[0].revision,'1');
 assert.equal(applied?.mixed?.city?.fences[0].hostOwnerId,hostOwnerId);
 const impossible=structuredClone(delta);
 impossible.entities![0].revision='2';
 assert.equal(applyDelta(before,impossible),undefined);
});
