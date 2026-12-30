import { bundledCatalog, bundledProfilesData } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import {stationScene,addStation,addRail} from './helpers/station-scene.ts';
import {passengerRecipe} from '../src/lib/platform-passengers.ts';
import {platformWarningRecipe} from '../src/lib/platform-warning.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {RailwayRenderPlan} from '../src/lib/railway-renderer.ts';
import {StationRenderPlan} from '../src/lib/station-renderer.ts';
import {RecipeImageCache,type RenderCatalog} from '../src/lib/content-recipes.ts';
import {immutable} from '../src/lib/protocol.ts';
import {move,offset,WorldSpace} from '../src/lib/map-geometry.ts';
import type {Heading,Snapshot,StationPlatform} from '../src/generated/contracts.ts';

const catalog=bundledCatalog() as RenderCatalog,day={season:'spring',night:false} as const,view={x:0,y:0,zoom:1},length=4;
const images=()=>new RecipeImageCache(async media=>{const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
/** A disconnected platform: slim on its own track, or wide with a track on its right. */
function platform(s:Snapshot,kind:'thin'|'wide',direction:Heading,roof=false):StationPlatform {
  const m=s.mixed!,space=new WorldSpace(s.map.width,s.map.height,s.map.levels),location={x:20,y:20,z:2},id=m.nextEntityId;m.nextEntityId=String(BigInt(id)+1n);
  const definition=(id:string)=>({packId:s.requiredPacks[0].id,contributionId:id,recipeId:id}),wide=kind==='wide';
  const p:StationPlatform={id,revision:'0',kind,location,direction:direction as 0,length,name:'PF',roof,lane0:true,lane1:false,bell:bundledProfilesData().stationProfile.bells[0],hostId:null,children:[],yards:[],dayTimer:null};
  if(wide){const d=offset(direction);s.entities!.push({id,revision:'0',anchor:location,definition:definition(`system:fat-${direction/2%2}`),
    footprint:Array.from({length},(_,i)=>({offset:{x:d.x*i,y:d.y*i,z:0},transparent:false})),owned:true,silentlyReclaimable:false,value:'0'});}
  for(let i=0,at=wide?move(location,(direction+2)%8 as Heading):location;i<length;i++,at=move(at,direction)) {
    const {h,v}=space.storage(at),owner=addRail(s,h,v),voxel=m.voxels.at(-1)!,pattern=direction%4===0?10:4,covered=roof&&i>=length/4&&i<length*3/4;
    voxel.traffic!.rail!.pattern=pattern;voxel.traffic!.rail!.definition=definition(`system:pattern/${pattern}`);
    voxel.traffic!.platform=definition(wide?'system:yard':`system:thin-${direction+(covered?1:0)}`);
    p.yards.push({trafficOwnerId:owner,location:at,lane:0,index:i,roof:covered,outlook:{kind:'plain',material:'concrete',bridge:false,upward:false}});
  }
  m.stationGraph!.platforms.push(p);return p;
}
const icons=(scene:TerrainScene)=>scene.operations.filter(o=>'layer' in o&&o.layer.recipeId===platformWarningRecipe);
const connected=(s:Snapshot,hostId:string)=>{const next=structuredClone(s);next.mixed!.stationGraph!.platforms[0].hostId=hostId;next.mixed!.stationGraph!.buildings[0].children=[next.mixed!.stationGraph!.platforms[0].id];return next;};

Deno.test('a platform with no host shows the ExAV warning on its first voxel, in front of all its art',async()=>{
  for(const kind of ['thin','wide'] as const)for(const direction of [0,2,4,6] as const)for(const roof of kind==='thin'?[false,true]:[false]) {
    const s=stationScene(64,48),p=platform(s,kind,direction,roof),scene=await TerrainScene.prepare(s,catalog,images(),day,7),found=icons(scene);
    assert.equal(found.length,1);
    const icon=found[0];assert('layer' in icon&&icon.target.kind==='railway'&&icon.target.platformId===p.id);
    assert.deepEqual(icon.target.position,p.location);
    // blt(pt.X+8, pt.Y) of the 14x13 caution.bmp.
    const {x,y}=new WorldSpace(64,48,8).project(p.location);
    assert.deepEqual(scene.boundsFor(icon),{left:x+8,top:y,right:x+22,bottom:y+13});
    const own=scene.operations.filter(o=>o.target.kind==='railway'&&JSON.stringify(o.target.position)===JSON.stringify(p.location));
    assert.equal(own.at(-1),icon);assert(own.length>1);
    // A click on it finds the platform.
    const hit=scene.pick({x:x+15.5,y:y+6.5},view);assert(hit?.kind==='railway'&&hit.platformId===p.id);
    // Hidden with the platform.
    assert.equal(icons(await TerrainScene.prepare(s,catalog,images(),day,1)).length,0);
  }
});
Deno.test('the night does not darken the warning',()=>{
  const frame=catalog.renderRecipes.find(r=>r.id===platformWarningRecipe)!.frames[0],surfaces=catalog.surfaceSets[frame.surfaceSet!];
  assert.equal(new Set(Object.values(surfaces).map(s=>s.image.url)).size,1);
});
Deno.test('connecting and disconnecting a platform redraws its first voxel and the ground around it',async()=>{
  for(const kind of ['thin','wide'] as const) {
    const s=stationScene(64,48),b=addStation(s),p=platform(s,kind,2),cache=images(),cell=new WorldSpace(64,48,8).storage(p.location);
    const alone=immutable(s),linked=immutable(connected(s,b.id));
    const before=await TerrainScene.prepare(alone,catalog,cache,day,7),after=await TerrainScene.prepare(linked,catalog,cache,day,7,before);
    assert.equal(icons(after).length,0);const changed=after.changedColumns(before)!;
    // Like all art, the icon also masks the grid lines of the ground next to it.
    assert(changed.includes(cell.v*64+cell.h));
    assert(changed.every(i=>Math.abs(Math.floor(i/64)-cell.v)<=2&&Math.abs(i%64-cell.h)<=1));
    const again=await TerrainScene.prepare(alone,catalog,cache,day,7,after);
    assert.deepEqual(again.operations,before.operations);
  }
});
Deno.test('retained plans follow a host that comes or goes while the platform rows stay the same',()=>{
  for(const kind of ['thin','wide'] as const) {
    const s=stationScene(64,48),b=addStation(s);platform(s,kind,2);
    // As a live publication does: only the platform row is new, its yards are the same frozen rows.
    const read=immutable(s),graph=read.mixed!.stationGraph!,next=immutable({...read,mixed:{...read.mixed!,stationGraph:{...graph,platforms:[{...graph.platforms[0],hostId:b.id}]}}}) as Snapshot;
    const plans=(read:Snapshot,old?:{railway:RailwayRenderPlan;stations:StationRenderPlan})=>({railway:new RailwayRenderPlan(read,catalog,day,old?.railway),stations:StationRenderPlan.prepare(read,catalog,day,old?.stations)});
    const count=(p:ReturnType<typeof plans>)=>[...p.railway.layers,...p.stations.layers].filter(l=>l.recipeId===platformWarningRecipe).length;
    const alone=plans(read),linked=plans(next,alone);
    assert.deepEqual([count(alone),count(linked),count(plans(read,linked))],[1,0,1]);
  }
});
Deno.test('people are not painted twice where the warning is',async()=>{
  const s=stationScene(64,48),p=platform(s,'thin',2),scene=await TerrainScene.prepare(s,catalog,images(),day,7,undefined,undefined,new Map([[p.id,{first:0,count:20}]]));
  assert.equal(scene.operations.filter(o=>'layer' in o&&o.layer.recipeId===passengerRecipe).length,20);
});
