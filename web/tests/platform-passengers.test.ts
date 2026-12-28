import { bundledCatalog, bundledProfilesData } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import {stationScene,addStation,addRail} from './helpers/station-scene.ts';
import {arrivalStep,fillMinutes,passengerRecipe,passengersPerSilhouette,PlatformCrowds,standingRoom} from '../src/lib/platform-passengers.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {RecipeImageCache,type RenderCatalog} from '../src/lib/content-recipes.ts';
import {move,WorldSpace} from '../src/lib/map-geometry.ts';
import type {Heading,Snapshot,StationPlatform} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

const catalog=bundledCatalog() as RenderCatalog,day={season:'spring',night:false} as const,view={x:0,y:0,zoom:1};
const images=()=>new RecipeImageCache(async media=>{const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
function platform(s:Snapshot,direction:Heading,roof:boolean,length:number,hostId:string|null,location={x:20,y:20,z:2}):StationPlatform {
  const m=s.mixed!,space=new WorldSpace(s.map.width,s.map.height,s.map.levels),id=m.nextEntityId;m.nextEntityId=String(BigInt(id)+1n);
  const definition=(id:string)=>({packId:s.requiredPacks[0].id,contributionId:id,recipeId:id});
  const p:StationPlatform={id,revision:'0',kind:'thin',location,direction:direction as 0,length,name:'PF',roof,lane0:true,lane1:false,bell:bundledProfilesData().stationProfile.bells[0],hostId,children:[],yards:[],dayTimer:null};
  for(let i=0,at=location;i<length;i++,at=move(at,direction)) {
    const {h,v}=space.storage(at),owner=addRail(s,h,v),voxel=m.voxels.at(-1)!,pattern=direction%4===0?10:4;
    voxel.traffic!.rail!.pattern=pattern;voxel.traffic!.rail!.definition=definition(`system:pattern/${pattern}`);
    voxel.traffic!.platform=definition(`system:thin-${direction+(roof?1:0)}`);
    p.yards.push({trafficOwnerId:owner,location:at,lane:0,index:i,roof,outlook:{kind:'plain',material:'concrete',bridge:false,upward:false}});
  }
  m.stationGraph!.platforms.push(p);return p;
}
const wide=(direction:0|2):StationPlatform=>({...platform(stationScene(64,48),direction,false,1,null),kind:'wide'});
/** The read some minutes later. */
const at=(s:Snapshot,minute:number,waiting:Record<string,number>,boarded?:{at:{x:number;y:number;z:number};passengers:number}|null)=>({...s,tick:String(minute),mixed:{...s.mixed!,
  waiting:Object.entries(waiting).map(([stationId,count])=>({stationId,count})),
  ...(boarded===undefined?{}:{fleet:{trains:[{id:'900',passengers:boarded?.passengers??0,boardingOrigin:boarded&&{kind:'inside',location:boarded.at,heading:2,countdown:null}}]}})}}) as unknown as ReadState;

Deno.test('everybody stands on the drawn floor, one person to a place',()=>{
  const opaque=(recipeId:string,x:number,y:number)=>{
    const frame=catalog.renderRecipes.find(r=>r.id===recipeId)!.frames[0],[ax,ay]=frame.anchor!;
    return catalog.masks[frame.masks!['spring/day']][y+ay]?.[x+ax]==='1';
  };
  for(const direction of [0,2,4,6] as const)for(const roof of [false,true]) {
    const p=platform(stationScene(64,48),direction,roof,8,null),room=standingRoom(p);
    assert.equal(room.length,8*14);assert.equal(new Set(room.map(r=>JSON.stringify(r))).size,room.length);
    for(const {spot} of room)assert(opaque(`system:thin-${direction+(roof?1:0)}`,spot.x,spot.feet),JSON.stringify([direction,roof,spot]));
  }
  for(const direction of [0,2] as const)for(const {spot} of standingRoom(wide(direction)))assert(opaque(`system:fat-${direction/2}`,spot.x,spot.feet),JSON.stringify(spot));
});
Deno.test('stairs, passages and platforms without a track hold nobody',()=>{
  const p=platform(stationScene(64,48),2,false,4,null),all=standingRoom(p).length;
  const yards=p.yards.map((y,i)=>i?y:{...y,outlook:{kind:'stair' as const,material:'brown' as const,bridge:false,upward:false}});
  assert.equal(standingRoom({...p,yards}).length,all*3/4);
  assert.equal(standingRoom({...p,kind:'wide',yards:[]}).length,0);
});
Deno.test('a crowd fills with the clock up to the people waiting, and loses those who board',()=>{
  const s=stationScene(64,48),b=addStation(s),p=platform(s,2,false,4,b.id),crowds=new PlatformCrowds();
  const count=()=>crowds.current.get(p.id)?.count??0,start=arrivalStep*1000;
  // Nobody waits, so nobody is seen.
  assert.equal(crowds.update(at(s,start,{},null)),false);assert.equal(count(),0);
  let previous=0;
  for(let minute=1;minute<=fillMinutes;minute++) {
    crowds.update(at(s,start+minute,{[b.id]:300},null));
    assert(count()>=previous&&count()<=300/passengersPerSilhouette);previous=count();
    if(minute===fillMinutes/2)assert.equal(count(),15);
  }
  assert.equal(count(),30);
  // The clock stands still: nobody comes.
  assert.equal(crowds.update(at(s,start+fillMinutes,{[b.id]:300},null)),false);
  // 120 of the 300 board here. The first to come are the first to go.
  assert(crowds.update(at(s,start+fillMinutes+1,{[b.id]:180},{at:p.yards[3].location,passengers:120})));
  assert.deepEqual(crowds.current.get(p.id),{first:12,count:18});
  // The same train under way takes nobody else.
  assert.equal(crowds.update(at(s,start+fillMinutes+2,{[b.id]:180},{at:p.yards[3].location,passengers:120})),false);
  // Fewer people wait in the next hour.
  crowds.update(at(s,start+fillMinutes+3,{[b.id]:41},null));assert.equal(count(),5);
  crowds.update(at(s,start+fillMinutes+4,{},null));assert.equal(count(),0);
});
Deno.test('boarding thins out a full platform even when more people wait than it holds',()=>{
  const s=stationScene(64,48),b=addStation(s),p=platform(s,2,false,4,b.id),q=platform(s,2,false,4,p.id,{x:20,y:26,z:2}),crowds=new PlatformCrowds();
  crowds.update(at(s,1000,{[b.id]:10000},null));
  const full=standingRoom(p).length;
  // A platform connected through another one shares the station's passengers.
  assert.deepEqual([p,q].map(x=>crowds.current.get(x.id)?.count),[full,full]);
  crowds.update(at(s,1001,{[b.id]:9700},{at:p.yards[0].location,passengers:300}));
  assert.deepEqual([p,q].map(x=>crowds.current.get(x.id)?.count),[full-30,full]);
  // Another world starts from its own state.
  const other=at(s,900,{[b.id]:20},null);crowds.update({...other,worldEpoch:'other'});
  assert.deepEqual([p,q].map(x=>crowds.current.get(x.id)?.count),[1,1]);
});
Deno.test('people are painted right after their platform, pick it, and change only its columns',async()=>{
  for(const direction of [0,2] as const) {
    const s=stationScene(64,48),p=platform(s,direction,false,3,null),cache=images();
    const empty=await TerrainScene.prepare(s,catalog,cache,day,7),crowd=new Map([[p.id,{first:5,count:20}]]);
    const scene=await TerrainScene.prepare(s,catalog,cache,day,7,empty,undefined,crowd);
    const people=scene.operations.filter(o=>'layer' in o&&o.layer.recipeId===passengerRecipe);
    assert.equal(people.length,20);
    assert.deepEqual(scene.operations.filter(o=>!people.includes(o)),empty.operations);
    const space=new WorldSpace(64,48,8),cells=p.yards.map(y=>{const c=space.storage(y.location);return c.v*64+c.h;});
    assert.deepEqual([...scene.changedColumns(empty)!].sort(),cells.sort());
    for(const op of people) {
      assert('layer' in op&&op.target.kind==='railway'&&op.target.platformId===p.id);
      // The platform's own pass: in front of the track or behind it.
      assert.equal(op.layer.frame.stage,direction===0?40:20);
      const box=scene.boundsFor(op),hit=scene.pick({x:box.left+.5,y:box.top+.5},view);
      assert(hit?.kind==='railway'&&hit.platformId===p.id);
    }
    // Hidden with their platform by a height cut, and never on the land value map.
    const cut=await TerrainScene.prepare(s,catalog,cache,day,1,undefined,undefined,crowd);
    assert(!cut.operations.some(o=>'layer' in o&&o.layer.recipeId===passengerRecipe));
    const gone=await TerrainScene.prepare(s,catalog,cache,day,7,scene,undefined,new Map());
    assert.deepEqual(gone.operations,empty.operations);
  }
});
