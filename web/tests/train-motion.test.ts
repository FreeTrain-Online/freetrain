import { bundledCatalog } from './helpers/prepared-content.ts';
import {trainTurnScene} from './helpers/train-turn-scene.ts';
import {trainSlopeScene} from './helpers/train-slope-scene.ts';
import assert from 'node:assert/strict';
import {TrainMotionPlayer,edgeCover,movingCarLayer,movingCarLayerAt,movingCarPath,movingCarReach,trainMotionBufferMs,motionInterruptionMs,compareTrainLayers} from '../src/lib/train-motion.ts';
import {validTrainMotion} from '../src/lib/train-motion-contract.ts';
import {trainCarLayer} from '../src/lib/train-renderer.ts';
import {trainSceneFixture} from './helpers/train-scene.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {inPolygon} from '../src/lib/terrain-renderer.ts';
import {WorldSpace,offset} from '../src/lib/map-geometry.ts';
import type {Snapshot,TrainMotionPose,TrainMotionStep} from '../src/generated/contracts.ts';
import type {RenderCatalog} from '../src/lib/content-recipes.ts';
const catalog=bundledCatalog() as RenderCatalog;
const source=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-fleet.json',import.meta.url))) as Snapshot;
const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!;
// Long routes need a map that they do not leave: only the player reads these positions.
function initial() {const s=trainSceneFixture(source,catalog,stock);s.map={...s.map,width:4096,height:4096};for(const c of s.mixed!.fleet!.trains[0].cars){c.state.location!.x+=2048;c.state.location!.y+=2048;}s.paused=false;s.playbackRate=.125;s.trainMotion={sequence:'0',reset:false,steps:[]};return s;}
function advance(s:Snapshot,count=1):Snapshot {
 const next=structuredClone(s),train=next.mixed!.fleet!.trains[0],steps:TrainMotionStep[]=[];
 for(let n=1;n<=count;n++){
  const cars=train.cars.map(c=>{
   const from={position:{...c.state.location!},heading:0,outgoing:0,reversed:false};
   c.state.location!.y--;return {carId:c.id,from,to:{...from,position:{...c.state.location!}}};
  });
  steps.push({sequence:String(BigInt(s.trainMotion!.sequence)+BigInt(n)),minute:String(BigInt(s.tick)+BigInt(n*2)),trainId:train.id,duration:2,cars});
 }
 next.tick=steps.at(-1)!.minute;next.trainMotion={sequence:steps.at(-1)!.sequence,reset:false,steps};return next;
}
Deno.test('committed coalesced moves replay each car at native duration through Normal and hold at underrun without changing state',()=>{
 for(const rate of [.125,.25,.5,1]) {
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=rate;
 const b=advance(a,3),bytes=JSON.stringify(b),duration=100/rate;
 player.update(a,0);player.update(b,10);
 assert.equal(player.sample(10).length,3);assert.equal(player.sample(10+duration/2+trainMotionBufferMs)[0].progress,.5);
 assert.deepEqual(player.sample(10+duration+trainMotionBufferMs)[0].from,b.trainMotion!.steps[1].cars[0].from);
 assert.deepEqual(player.sample(10+2*duration+trainMotionBufferMs)[0].from,b.trainMotion!.steps[2].cars[0].from);
 assert.deepEqual(player.sample(10+3*duration+trainMotionBufferMs),[]);assert.deepEqual(player.sample(10000),[]);assert.equal(JSON.stringify(b),bytes);
 }
});
Deno.test('completed train poses cover a retained scene until its replacement is ready',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;
 const b=advance(a);player.update(a,0);player.update(b,10);
 const held=player.sample(310,true);
 assert.equal(held.length,3);assert(held.every(car=>car.progress===1));
 assert(!player.hasActiveTravel,'a held pose should not schedule animation frames');
 assert.deepEqual(player.sample(1000,true),held,'finished cars disappeared while the raster was stale');
 const stop=structuredClone(b);
 stop.trainMotion={sequence:'2',reset:false,steps:[{...b.trainMotion!.steps[0],sequence:'2',cars:[]}]};
 const stopped=new TrainMotionPlayer();stopped.update(a,0);stopped.update(b,10);stopped.sample(310,true);
 stopped.update(stop,320);assert.deepEqual(stopped.sample(321,true),held,'a nonmoving step exposed the old raster');
 const c=advance(b);player.update(c,1010);
 const moving=player.sample(1011,true);
 assert.equal(moving.length,3);assert.deepEqual(moving[0].from,held[0].to);
 assert.deepEqual(player.sample(10000,false),[],'finished cars remained after the new raster settled');
 assert.deepEqual(player.sample(10001,true),[],'settled cars were restored after release');
 const withdrawn=structuredClone(b);withdrawn.mixed!.fleet!.trains=[];
 const other=new TrainMotionPlayer();other.update(a,0);other.update(b,10);other.sample(310,true);
 other.update(withdrawn,320);assert.deepEqual(other.sample(321,true),[],'withdrawn cars remained over the raster');
});
Deno.test('a departing train is held where it stands until its travel plays, although its published location is ahead',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;
 const train=a.mixed!.fleet!.trains[0],head=train.cars[0],rest={...head.state.location!};
 player.update(a,0);assert.equal(player.heldPosition(train.id,head.id,5),undefined,'a train at rest has no travel');
 const b=advance(a,2);player.update(b,10);
 assert.notDeepEqual(b.mixed!.fleet!.trains[0].cars[0].state.location,rest);
 assert.deepEqual(player.heldPosition(train.id,head.id,10),rest);
 assert.deepEqual(player.heldPosition(train.id,head.id,10+trainMotionBufferMs),rest);
 // Asking consumes nothing: the first step still plays from the start.
 const second=b.trainMotion!.steps[1];
 assert.deepEqual(player.heldPosition(train.id,head.id,10+trainMotionBufferMs+100),second.cars[0].from.position);
 assert.deepEqual(player.sample(10)[0].from.position,rest);
 assert.equal(player.heldPosition(train.id,head.id,10000),undefined);
});
Deno.test('Fast uses committed poses, clears queued animation, and resumes smoothing after returning to Normal',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;
 player.update(a,0);const b=advance(a);player.update(b,10);assert.equal(player.sample(20).length,3);
 const fast={...b,playbackRate:2};player.update(fast,30);assert.deepEqual(player.sample(40),[]);
 const c=advance(fast,3);player.update(c,50);assert.deepEqual(player.sample(60),[]);
 const normal={...c,playbackRate:1};player.update(normal,70);assert.deepEqual(player.sample(80),[]);
 player.update(advance(normal),90);assert.equal(player.sample(100).length,3);
});
Deno.test('Run fills confirmed history and calibrates a cold server before moving, without repeated startup underruns',()=>{
 for(const rate of [1,.5,.125]) {
  const player=new TrainMotionPlayer();let state=initial();state.paused=true;state.playbackRate=rate;
  player.update(state,0);state={...state,paused:false};player.update(state,10);
  // First callbacks include cold-server stalls, then settle above nominal cost.
  const interval=Math.max(240,100/rate),arrivals=[interval+60,interval+860];
  while(arrivals.at(-1)!<20_000)arrivals.push(arrivals.at(-1)!+interval);
  let next=0,lastY:number|undefined,started=false,firstMovement=0;
  for(let now=20;now<19_000;now+=10) {
   while(next<arrivals.length&&arrivals[next]<=now){state=advance(state);player.update(state,arrivals[next++]);}
   const before=JSON.stringify(state),cars=player.sample(now);
   assert.equal(JSON.stringify(state),before,'presentation changed authority');
   if(!cars.length){assert(!started,`startup underrun at ${rate}/${now}`);continue;}
   const c=cars[0],y=c.from.position.y+(c.to.position.y-c.from.position.y)*c.progress;
   if(lastY!==undefined&&y!==lastY){if(!started)firstMovement=now;started=true;}
   if(started&&lastY!==undefined)assert(y<lastY,`repeated hold at ${rate}/${now}`);
   lastY=y;
  }
  assert(started);assert(firstMovement<=Math.max(1520,arrivals[0]+10)); // Run at 10 ms, plus one sampled frame.
 }
});
Deno.test('one late coalesced publication does not prematurely finish a fresh refill',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;a.paused=true;player.update(a,0);
 const running={...a,paused:false};player.update(running,10);
 const b=advance(running,2);player.update(b,550);
 assert(player.buffering);assert.equal(player.sample(650)[0].progress,0);
 assert(player.buffering);assert.equal(player.sample(900)[0].progress,0);
 const c=advance(b);player.update(c,1250);assert.equal(player.sample(1250)[0].progress,0);
 const d=advance(c,8);player.update(d,1260); // Remaining queued packets arrive in a burst.
 assert(player.buffering);assert.equal(player.sample(1290)[0].progress,0);
 assert.equal(player.sample(1300)[0].progress,0);assert(!player.buffering);
 const progress=player.sample(1350)[0].progress;
 assert(progress>.3&&progress<.6,'calibration used stale, queued packets as server pacing');
});
Deno.test('running speed changes preserve fractional poses and confirmed routes while refilling at the new pace',()=>{
 for(const [fromRate,toRate] of [[1,.25],[.125,1],[.5,.125],[.25,.5]])for(const pacing of [1,1.8]) {
  const player=new TrainMotionPlayer(),a=initial();a.playbackRate=fromRate;player.update(a,0);
  let state=advance(a,3);player.update(state,10);
  const changed=210+50/fromRate,pose=player.sample(changed);
  assert.equal(pose[0].progress,.5);
  state={...state,playbackRate:toRate};player.update(state,changed);
  assert.deepEqual(player.sample(changed),pose,'speed change snapped a fractional car');
  const interval=100/toRate*pacing,until=changed+20_000;
  let arrival=changed+interval,lastY=pose[0].from.position.y-.5,started=false;
  for(let now=changed+10;now<until;now+=10) {
   while(arrival<=now){state=advance(state);player.update(state,arrival);arrival+=interval;}
   const bytes=JSON.stringify(state),cars=player.sample(now);assert.equal(JSON.stringify(state),bytes);
   assert.equal(cars.length,3,`${fromRate}/${toRate}/${pacing}: lost buffered cars`);
   const c=cars[0],y=c.from.position.y+(c.to.position.y-c.from.position.y)*c.progress;
   if(y<lastY)started=true;
   if(started)assert(y<lastY,`${fromRate}/${toRate}/${pacing}: repeated hold at ${now-changed}`);
   else assert.equal(y,lastY,'refilling jumped to authority');
   assert(lastY-y<.3,'speed transition skipped a recorded step');lastY=y;
  }
  assert(started);
 }
});
Deno.test('speed-change refills wait for delayed delivery bursts before calibrating retained travel',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=.25;player.update(a,0);
 let state=advance(a,3);player.update(state,10);
 const changed=410,pose=player.sample(changed);
 state={...state,playbackRate:1};player.update(state,changed);
 // The first delayed packet looks slow in isolation. The rest of its burst
 // carries the intervening confirmed moves and the actual new clock pace.
 state=advance(state);player.update(state,1010);
 assert.deepEqual(player.sample(1010),pose);assert(player.buffering);
 state=advance(state,5);player.update(state,1011);
 assert.deepEqual(player.sample(1042),pose);assert(player.buffering);
 const released=player.sample(1043);assert.equal(released.length,3);assert(Math.abs(released[0].progress-pose[0].progress)<1e-12);assert(!player.buffering);
 let arrival=1111,lastY=pose[0].from.position.y-pose[0].progress;
 for(let now=1053;now<7000;now+=10){
  while(arrival<=now){state=advance(state);player.update(state,arrival);arrival+=100;}
  const cars=player.sample(now);assert.equal(cars.length,3,'calibration overflowed or exhausted the retained queue');
  const car=cars[0],y=car.from.position.y-car.progress;
  assert(y<lastY,'playback held after the refill');assert(lastY-y<.3,'playback skipped confirmed travel');lastY=y;
 }
});
Deno.test('rapid speed changes retain the held pose, and Pause cancels the pending refill',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;player.update(a,0);
 let state=advance(a,3);player.update(state,10);const pose=player.sample(260);
 for(const [now,rate] of [[260,.25],[360,.5],[460,.125]]) {
  state={...state,playbackRate:rate};player.update(state,now);assert.deepEqual(player.sample(now+1),pose);
 }
 player.update({...state,paused:true},500);assert.deepEqual(player.sample(501),[]);
 assert.deepEqual(player.sample(2500),[]);
});
Deno.test('foreground resume discards background travel and refills fresh confirmed steps before continuous playback',()=>{
 for(const rate of [1,.5,.125]) {
  const player=new TrainMotionPlayer(),a=initial();a.playbackRate=rate;player.update(a,0);
  let state=advance(a,3);player.update(state,10);player.sample(250);
  // Publications continued while the browser stopped presenting frames.
  state=advance(state,5);player.update(state,900);
  const current={...state.mixed!.fleet!.trains[0].cars[0].state.location!};
  player.resume(1000);assert(player.buffering);assert.deepEqual(player.sample(1000),[]);
  const interval=Math.max(260,100/rate),arrivals=[1000+interval,1700+interval];
  while(arrivals.at(-1)!<16_000)arrivals.push(arrivals.at(-1)!+interval);
  let next=0,lastY:number|undefined,started=false;
  for(let now=1010;now<15_000;now+=10) {
   while(next<arrivals.length&&arrivals[next]<=now){state=advance(state);player.update(state,arrivals[next++]);}
   const bytes=JSON.stringify(state),cars=player.sample(now);assert.equal(JSON.stringify(state),bytes);
   if(!cars.length){assert(!started,'resume ran out of fresh history');continue;}
   const c=cars[0],y=c.from.position.y+(c.to.position.y-c.from.position.y)*c.progress;
   if(lastY===undefined)assert.deepEqual(c.from.position,current,'replayed stale background movement');
   if(lastY!==undefined&&y<lastY)started=true;
   if(started)assert(y<lastY!,`repeated foreground hold at ${rate}/${now}`);
   lastY=y;
  }
  assert(started);assert(!player.buffering);
 }
});
Deno.test('foreground resume respects Pause, Fast, reduced motion and canceled refills',()=>{
 for(const kind of ['paused','fast','disabled','pauseAfterResume']) {
  const player=new TrainMotionPlayer(),a=initial();a.playbackRate=kind==='fast'?2:1;a.paused=kind==='paused';
  player.update(a,0);let state=advance(a);player.update(state,100);
  if(kind==='disabled')player.setEnabled(false);
  player.resume(1000);
  if(kind==='pauseAfterResume'){assert(player.buffering);state={...state,paused:true};player.update(state,1100);}
  assert(!player.buffering);assert.deepEqual(player.sample(2500),[]);
 }
});
/** Plays Normal speed at 5 Hz with frames withheld from `from` for `gap` ms. A
 * blocked page also handles its one unconfirmed packet late, and the server then
 * sends the rest as one coalesced update. */
function interrupted(from:number,gap:number,blocked:boolean,framesFirst:boolean,until:number) {
 const player=new TrainMotionPlayer();let state=initial();state.playbackRate=1;player.update(state,0);
 const origin=state.mixed!.fleet!.trains[0].cars[0].state.location!.y;
 const track:{now:number;y:number;behind:number}[]=[];let last:number|undefined,pending=0,waiting=0;
 for(let now=2;now<until;now+=2) {
  const missing=now>=from&&now<from+gap;
  const deliver=()=>{
   if(now%200===0)pending+=2;
   if(!waiting){waiting=pending;pending=0;}
   if(!waiting||missing&&blocked)return;
   state=advance(state,waiting);player.update(state,now);waiting=0;
  };
  const paint=()=>{
   if(missing||now%16&&now!==from+gap)return;
   if(last!==undefined&&now-last>motionInterruptionMs)player.recover(now,now-last);
   last=now;const cars=player.sample(now);assert(!player.buffering,'an interruption started a refill');
   if(now<500)return;
   assert.equal(cars.length,3,`lost the route at ${now}`);
   const c=cars[0],y=c.from.position.y-c.progress;
   track.push({now,y,behind:y-(origin-now/100)});
  };
  if(framesFirst){paint();deliver();}else {deliver();paint();}
 }
 return track;
}
Deno.test('a heavy frame or a covered window continues the confirmed route without a hold, a jump or a lasting delay',()=>{
 for(const blocked of [false,true])for(const gap of [260,500,900,1500])for(const from of [3000,3070,3150])for(const framesFirst of [false,true]) {
  const name=`${blocked}/${gap}/${from}/${framesFirst}`,track=interrupted(from,gap,blocked,framesFirst,14_000);
  for(let i=1;i<track.length;i++) {
   const a=track[i-1],b=track[i],moved=a.y-b.y,elapsed=b.now-a.now;
   if(elapsed>motionInterruptionMs)assert(moved>=-1e-9,`${name}: stepped back`);
   else assert(moved>1e-9,`${name}: held at ${b.now}`);
   // One voxel takes 100 ms. Catching up may be slightly faster.
   assert(moved<=elapsed/100*1.3+1e-9,`${name}: jumped at ${b.now}`);
  }
  // Late packets must not pass for a slow server, which would delay the catch-up.
  const before=track.filter(p=>p.now<from).at(-1)!.behind,later=track.find(p=>p.now>=from+8000)!.behind;
  assert(later<before+7,`${name}: still ${later-before} voxels late after eight seconds`);
  assert(track.at(-1)!.behind<track.find(p=>p.now>=2900)!.behind+2.5,`${name}: stayed ${track.at(-1)!.behind} voxels behind`);
 }
});
Deno.test('a covered window keeps its route beyond the queue limit, and a long interruption without a route refills',()=>{
 for(let missed=2900;missed<=3700;missed+=100) {
  const covered=interrupted(3000,missed,false,false,8000),gap=covered.findIndex(p=>p.now>=3000+missed);
  for(let i=gap;i<covered.length;i++)assert(Math.abs(covered[i].behind-covered[i-1].behind)<.3,`${missed}: lost the server pace at ${covered[i].now}`);
 }
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;player.update(a,0);player.update(advance(a,2),10);
 player.sample(50);player.recover(10_050,10_000);assert(player.buffering);assert.deepEqual(player.sample(10_050),[]);
});
Deno.test('recovery leaves a refill, a pause and trains without a route alone',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=1;player.update(a,0);
 player.recover(5000,5000);assert(!player.buffering);
 const b=advance(a,3);player.update(b,5010);player.sample(5020);player.resume(5100);assert(player.buffering);
 player.recover(5500,400);assert(player.buffering);assert.deepEqual(player.sample(5500),[]);
 player.update({...b,paused:true},5600);player.recover(6000,400);
 assert(!player.buffering);assert.deepEqual(player.sample(6010),[]);
});
Deno.test('pause, step, reconnect/epoch, missing history, reversal and disabled motion discard travel',()=>{
 for(const starting of [false,true])for(const kind of ['pause','epoch','gap','reversal','withdrawal','reset','disabled']) {
  const player=new TrainMotionPlayer(),a=initial(),b=advance(a);
  if(starting)player.update({...a,paused:true},-10);
  player.update(a,0);player.update(b,10);assert.equal(player.sample(20).length,3);
  const c=structuredClone(b);
  if(kind==='pause')c.paused=true;
  if(kind==='epoch')c.worldEpoch=String(BigInt(c.worldEpoch)+1n);
  if(kind==='gap'){c.trainMotion!.sequence='9';c.trainMotion!.steps=[];}
  if(kind==='reversal')c.mixed!.fleet!.trains[0].isReversed=true;
  if(kind==='withdrawal')c.mixed!.fleet!.trains=[];
  if(kind==='reset')player.reset();
  if(kind==='disabled')player.setEnabled(false);
  player.update(c,30);assert.deepEqual(player.sample(40),[],kind);
 }
 const a=initial();a.paused=true;const player=new TrainMotionPlayer();player.update(a,0);const b=advance(a);player.update(b,1);assert.deepEqual(player.sample(2),[]);
});
Deno.test('straight and curved fractional geometry joins every authored endpoint in both orientations and all planar directions',()=>{
 for(const recipe of catalog.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler)))for(const reversed of [false,true])for(let heading=0;heading<8;heading++)for(const turn of [-1,0,1]) {
  const outgoing=(heading+turn+8)%8,directions=[[0,-1],[1,-1],[1,0],[1,1],[0,1],[-1,1],[-1,0],[-1,-1]],d=directions[outgoing];
  const from:TrainMotionPose={position:{x:30,y:20,z:2},heading,outgoing,reversed},to:TrainMotionPose={position:{x:30+d[0],y:20+d[1],z:2},heading:outgoing,outgoing,reversed};
  const car={trainId:'1',carId:'2',from,to,progress:0};
  for(const [progress,pose] of [[0,from],[1,to]] as const){
   const l=movingCarLayer(recipe,{...car,progress},15),expected=trainCarLayer(recipe,'2',[pose.position.x-15,pose.position.y,2],pose.heading,reversed,pose.outgoing);
   const origin=(l:typeof expected)=>({x:16*(l.position[0]+l.position[1])-l.frame.anchor![0],y:8*(l.position[1]-l.position[0])-32-l.frame.anchor![1]});
   const a=origin(l),b=origin(expected);assert(Math.abs(a.x-b.x)<1e-8,recipe.id);assert(Math.abs(a.y-b.y)<1e-8,recipe.id);assert.deepEqual(l.frame.rectangle,expected.frame.rectangle);
  }
  const middle=movingCarLayer(recipe,{...car,progress:.5},15);assert(middle.position.every(Number.isFinite));assert.equal(middle.entityId,'2');
 }
});
Deno.test('motion contract rejects duplicate identities, route shortcuts, future/unordered minutes and oversized histories',()=>{
 const a=initial(),b=advance(a,3);assert(validTrainMotion(b.trainMotion,b.tick));
 for(const kind of ['duplicate','shortcut','future','sequence','reversal','direction','count']) {
  const m=structuredClone(b.trainMotion!);
  if(kind==='duplicate')m.steps[0].cars.push(m.steps[0].cars[0]);
  if(kind==='shortcut')m.steps[0].cars[0].to.position.y-=3;
  if(kind==='future')m.steps[0].minute=String(BigInt(b.tick)+1n);
  if(kind==='sequence')m.steps[1].sequence='8';
  if(kind==='reversal')m.steps[0].cars[0].to.reversed=true;
  if(kind==='direction')m.steps[0].cars[0].to.heading=4;
  if(kind==='count')m.steps=Array.from({length:129},()=>m.steps[0]);
  assert(!validTrainMotion(m,b.tick),kind);
 }
});

Deno.test('ramp translation joins every authored pitch/height endpoint continuously in both directions and orientations',()=>{
 for(const recipe of catalog.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler)))
 for(const climb of [0,2,4,6] as const)for(const downhill of [false,true])for(const reversed of [false,true]) {
  const route=trainSlopeScene(source,catalog,stock,climb,downhill,reversed);
  const origin=(l:ReturnType<typeof trainCarLayer>)=>({x:16*(l.position[0]+l.position[1])-l.frame.anchor![0],y:8*(l.position[1]-l.position[0])-16*l.position[2]-l.frame.anchor![1]});
  let previous:ReturnType<typeof origin>|undefined;
  for(let step=0;step<6;step++) {
   const from=route.pose(step),to=route.pose(step+1),car={trainId:'1',carId:'2',from,to,progress:0};
   for(const [progress,pose] of [[0,from],[1,to]] as const) {
    const actual=movingCarLayer(recipe,{...car,progress},route.space.centerX),p=pose.position;
    const expected=trainCarLayer(recipe,'2',[p.x-route.space.centerX,p.y,p.z],pose.heading,reversed,pose.outgoing,pose.slope);
    const a=origin(actual),b=origin(expected);
    assert(Math.abs(a.x-b.x)<1e-8,recipe.id);assert(Math.abs(a.y-b.y)<1e-8,recipe.id);
    assert.deepEqual(actual.frame.rectangle,expected.frame.rectangle);
   }
   for(let n=0;n<=100;n++) {
    const progress=n/100,layer=movingCarLayer(recipe,{...car,progress},route.space.centerX),p=origin(layer);
    assert(layer.position.every(Number.isFinite));
    // Sprite pitches can change at entry/exit; their common centre translates
    // uniformly across the discrete storage-Z transition and every join.
    const expectedZ=(pose:TrainMotionPose)=>pose.position.z+(pose.slope?[0,.25,-.5,-.25][pose.slope.level]:0);
    assert(Math.abs(layer.position[2]-(expectedZ(from)+(expectedZ(to)-expectedZ(from))*progress))<1e-8);
    if(previous)assert(Math.hypot(p.x-previous.x,p.y-previous.y)<.3,'ramp anchor jumped');
    previous=p;
   }
  }
 }
});

Deno.test('coalesced slope history stays buffered across elevation changes and rejects malformed ramp routes',()=>{
 for(const climb of [0,2,4,6] as const)for(const downhill of [false,true])for(const reversed of [false,true])for(const underground of [false,true]) {
  const route=trainSlopeScene(source,catalog,stock,climb,downhill,reversed,underground),a=route.snapshot(0),b=route.snapshot(7);
  assert(validSnapshot(a));assert(validSnapshot(b));
  a.paused=b.paused=false;a.playbackRate=b.playbackRate=.125;a.tick='0';b.tick='14';a.trainMotion={sequence:'0',reset:false,steps:[]};
  b.trainMotion={sequence:'7',reset:false,steps:Array.from({length:7},(_,n)=>({sequence:String(n+1),minute:String((n+1)*2),trainId:b.mixed!.fleet!.trains[0].id,duration:2,
   cars:b.mixed!.fleet!.trains[0].cars.map((c,i)=>({carId:c.id,from:route.pose(n-i),to:route.pose(n+1-i)}))}))};
  assert(validTrainMotion(b.trainMotion,b.tick));
  const player=new TrainMotionPlayer();player.update(a,0);player.update(b,10);
  for(let n=0;n<7;n++)assert.equal(player.sample(210+n*800+400).length,3,'lost buffered ramp route');
  for(const kind of ['height','level','climb','entry','turn']) {
   const motion=structuredClone(b.trainMotion),car=motion.steps[2].cars[0];
   if(kind==='height')car.to.position.z+=1;
   if(kind==='level')car.to.slope!.level=car.from.slope!.level;
   if(kind==='climb')car.to.slope!.climb=((climb+2)%8) as typeof climb;
   if(kind==='entry')motion.steps[0].cars[0].to.slope!.level=2;
   if(kind==='turn')car.to.outgoing=(car.to.heading+1)%8;
   assert(!validTrainMotion(motion,b.tick),kind);
  }
 }
});

Deno.test('adjoining ramps retain continuous uphill, downhill, crest and valley routes',()=>{
 for(const heading of [0,2,4,6] as const)for(const downhill of [false,true])for(const crest of [false,true]) {
  const climb=(downhill?(heading+4)%8:heading) as 0|2|4|6,level=downhill?0:3;
  const from:TrainMotionPose={position:{x:30,y:20,z:3},heading,outgoing:heading,reversed:false,slope:{climb,level}};
  const [dx,dy]=[[0,-1],[1,0],[0,1],[-1,0]][heading/2];
  const to:TrainMotionPose={...from,position:{x:30+dx,y:20+dy,z:3},slope:{climb:crest?((climb+4)%8) as typeof climb:climb,level:crest?level:downhill?3:0}};
  const car={trainId:'1',carId:'2',from,to,progress:.5};
  assert(validTrainMotion({sequence:'1',reset:false,steps:[{sequence:'1',minute:'1',trainId:'1',duration:2,cars:[car]}]},'1'));
  assert(movingCarLayer(catalog.renderRecipes.find(r=>r.handler==='train-car')!,car,15).position.every(Number.isFinite));
 }
});

Deno.test('a sequenced discontinuity suppresses subsequent travel in the same publication and resumes from the next confirmed state',()=>{
 const player=new TrainMotionPlayer(),a=initial(),b=advance(a);player.update(a,0);player.update(b,10);assert.equal(player.sample(20).length,3);
 const c=advance(b,2);c.trainMotion!.steps[0].cars=[];
 assert(validTrainMotion(c.trainMotion,c.tick));player.update(c,30);assert.deepEqual(player.sample(40),[]);
 const d=advance(c);player.update(d,50);assert.equal(player.sample(60).length,3);
});

/** Three cars go straight up to a junction, where the train turns. The server
 * records the straight exit for the leading car until it leaves the junction. */
function junctionRoute(turn:number) {
 const directions=[[0,-1],[1,-1],[1,0],[1,1],[0,1],[-1,1],[-1,0],[-1,-1]],junction=4,start=initial();start.playbackRate=1;
 const train=start.mixed!.fleet!.trains[0],outgoing=(n:number)=>n<junction?0:(turn+8)%8,at=[{...train.cars[2].state.location!}];
 for(let n=0;n<14;n++){const [dx,dy]=directions[outgoing(n)],p=at[n];at.push({x:p.x+dx,y:p.y+dy,z:p.z});}
 const pose=(n:number,exit=outgoing(n)):TrainMotionPose=>({position:at[n],heading:n?outgoing(n-1):0,outgoing:exit,reversed:false});
 const place=(s:Snapshot,moves:number)=>s.mixed!.fleet!.trains[0].cars.forEach((c,i)=>{c.state={kind:'inside',location:at[moves+2-i],heading:pose(moves+2-i).heading,countdown:null};});
 place(start,0);
 return {start,junction,move(s:Snapshot,count:number):Snapshot {
  const next=structuredClone(s),done=Number(s.trainMotion!.sequence);
  const steps=Array.from({length:count},(_,k)=>{
   const n=done+k;
   return {sequence:String(n+1),minute:String(BigInt(start.tick)+BigInt(2*(n+1))),trainId:train.id,duration:2,cars:train.cars.map((c,i)=>{
    const from=n+2-i;return {carId:c.id,from:pose(from),to:pose(from+1,i===0&&from+1===junction?0:undefined)};
   })};
  });
  place(next,done+count);next.tick=steps.at(-1)!.minute;next.trainMotion={sequence:String(done+count),reset:false,steps};return next;
 }};
}
Deno.test('a train that turns at a junction keeps its buffered route, however its steps are split into publications',()=>{
 const recipe=catalog.renderRecipes.find(r=>r.handler==='train-car')!;
 for(const turn of [-1,1])for(const batch of [1,2,3,5]) {
  const {start,move,junction}=junctionRoute(turn),player=new TrainMotionPlayer(),name=`${turn}/${batch}`;
  player.update(start,0);let state=start,previous:number[][]|undefined,corrected=false;
  for(let now=10;now<10*100;now+=10) {
   const done=Number(state.trainMotion!.sequence);
   if((now-10)%(batch*100)===0&&done<10) {
    state=move(state,batch);assert(validTrainMotion(state.trainMotion,state.tick));
    const bytes=JSON.stringify(state);player.update(state,now);assert.equal(JSON.stringify(state),bytes,'playback changed the publication');
   }
   const cars=player.sample(now);assert.equal(cars.length,3,`${name}: lost the route at ${now}`);
   for(const car of cars)if(car.carId===cars[0].carId&&car.to.heading===0&&car.to.outgoing!==0)corrected=true;
   const drawn=cars.map(car=>movingCarLayer(recipe,car,15).position);
   if(previous)for(const [i,p] of drawn.entries())assert(Math.hypot(p[0]-previous[i][0],p[1]-previous[i][1])<.2,`${name}: jumped at ${now}`);
   previous=drawn;
  }
  assert(corrected,`${name}: the leading car aimed straight ahead at voxel ${junction}`);
 }
});
/** Three cars run up to the end of a track, on a bend or straight, and back.
 * The move back reverses the formation, as the server records it. */
function terminalRoute(turn:number) {
 const directions=[[0,-1],[1,-1],[1,0],[1,1],[0,1],[-1,1],[-1,0],[-1,-1]],start=initial(),end=4;start.playbackRate=1;
 const ids=start.mixed!.fleet!.trains[0].cars.map(c=>c.id),exit=(n:number)=>n<3?0:(turn+8)%8,at=[{...start.mixed!.fleet!.trains[0].cars[2].state.location!}];
 for(let n=0;n<end;n++){const [dx,dy]=directions[exit(n)],p=at[n];at.push({x:p.x+dx,y:p.y+dy,z:p.z});}
 const out=(n:number):TrainMotionPose=>({position:at[n],heading:n?exit(n-1):0,outgoing:exit(n),reversed:false});
 const back=(n:number):TrainMotionPose=>({position:at[n],heading:(out(n).outgoing+4)%8,outgoing:(out(n).heading+4)%8,reversed:true});
 // Moves 1 and 2 arrive at the end. Moves 3 and 4 go back.
 const moves=[0,1].map(k=>ids.map((carId,i)=>({carId,from:out(k+2-i),to:out(k+3-i)})));
 moves.push(...[0,1].map(k=>ids.toReversed().map((carId,i)=>({carId,from:back(end-2+i-k),to:back(end-3+i-k)}))));
 const place=(s:Snapshot,cars:{carId:string;pose:TrainMotionPose}[])=>{
  const train=s.mixed!.fleet!.trains[0];train.isReversed=cars[0].pose.reversed;
  train.cars=cars.map(({carId,pose})=>({...train.cars.find(c=>c.id===carId)!,state:{kind:'inside',location:pose.position,heading:pose.heading,countdown:null}}));
 };
 place(start,moves[0].map(c=>({carId:c.carId,pose:c.from})));
 return {start,move(s:Snapshot,count:number,wait=0):Snapshot {
  const next=structuredClone(s),done=Number(s.trainMotion!.sequence),trainId=start.mixed!.fleet!.trains[0].id;
  const steps=Array.from({length:count},(_,k)=>({sequence:String(done+k+1),minute:String(BigInt(s.tick)+BigInt(wait+2*(k+1))),trainId,duration:2,cars:moves[done+k]}));
  place(next,moves[done+count-1].map(c=>({carId:c.carId,pose:c.to})));
  next.tick=steps.at(-1)!.minute;next.trainMotion={sequence:String(done+count),reset:false,steps};return next;
 }};
}
Deno.test('a train that reverses at its last stop stays there until it rolls back, with and without a wait',()=>{
 for(const recipe of catalog.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler)))for(const turn of [-1,0,1])for(const wait of [0,20]) {
  const {start,move}=terminalRoute(turn),player=new TrainMotionPlayer(),name=`${recipe.id}/${turn}/${wait}`,departure=210+wait*50;
  player.update(start,0);let state=start,previous:Map<string,ReturnType<typeof movingCarLayer>>|undefined,rolled=false;
  for(let now=10;now<departure+400;now+=10) {
   const publish=now===10||now===110?0:now===departure?wait:now===departure+100?0:undefined;
   if(publish!==undefined){state=move(state,1,publish);assert(validTrainMotion(state.trainMotion,state.tick));player.update(state,now);}
   const cars=player.sample(now,true);assert.equal(cars.length,3,`${name}: lost the route at ${now}`);
   const drawn=new Map(cars.map(car=>[car.carId,movingCarLayer(recipe,car,15)]));
   if(previous)for(const [id,layer] of drawn) {
    const old=previous.get(id)!;
    assert(Math.hypot(layer.position[0]-old.position[0],layer.position[1]-old.position[1])<.2,`${name}: jumped at ${now}`);
   }
   if(cars[0].from.reversed&&cars[0].progress===0)for(const [id,layer] of drawn)assert.deepEqual(layer.frame.rectangle,previous!.get(id)!.frame.rectangle,`${name}: changed its picture while it stood`);
   rolled||=cars[0].from.reversed&&cars[0].progress>0;previous=drawn;
  }
  assert(rolled,name);
 }
});
Deno.test('a junction exit confirmed during a speed-change refill keeps the held fractional pose',()=>{
 const {start,move}=junctionRoute(1),player=new TrainMotionPlayer();player.update(start,0);
 let state=move(start,2);player.update(state,10);
 const pose=player.sample(360);assert.equal(pose[0].progress,.5); // On the last step, into the junction.
 state={...state,playbackRate:.5};player.update(state,360);assert(player.buffering);
 state=move(state,1);player.update(state,560);
 const held=player.sample(570);
 assert.deepEqual(held.map(c=>[c.carId,c.from,c.progress]),pose.map(c=>[c.carId,c.from,c.progress]));
 assert.equal(held[0].to.outgoing,1);
});
Deno.test('all slow rates join confirmed steps continuously through publication jitter and slightly slower server pacing',()=>{
 for(const rate of [.125,.25,.5])for(const pacing of [1,1.08]) {
  const player=new TrainMotionPlayer();let state=initial();state.playbackRate=rate;player.update(state,0);
  const interval=100/rate*pacing,jitter=[40,0,70,10,100,20,0,60];
  const arrivals=Array.from({length:60},(_,i)=>(i+1)*interval+jitter[i%jitter.length]);
  let next=0,previous:{x:number;y:number}|undefined,held=0,frames=0,maxDelta=0;
  for(let now=0;now<arrivals.at(-1)!-interval;now+=10) {
   while(next<arrivals.length&&arrivals[next]<=now){state=advance(state);player.update(state,arrivals[next]);next++;}
   const cars=player.sample(now);
   if(now<arrivals[0]+trainMotionBufferMs+100||next===0)continue;
   assert.equal(cars.length,3,`underrun at ${rate}/${pacing}/${now}`);
   const c=cars[0],p={x:c.from.position.x+(c.to.position.x-c.from.position.x)*c.progress,y:c.from.position.y+(c.to.position.y-c.from.position.y)*c.progress};
   if(previous){const delta=Math.hypot(p.x-previous.x,p.y-previous.y);if(delta<1e-8)held++;maxDelta=Math.max(maxDelta,delta);}
   previous=p;frames++;
  }
  assert.equal(held,0,`${rate}/${pacing} paused at a voxel`);assert(frames>100);assert(maxDelta<.1,'a join jumped');
 }
});
Deno.test('native blocked intervals remain holds, and history loss never extrapolates beyond a confirmed endpoint',()=>{
 const player=new TrainMotionPlayer(),a=initial(),b=advance(a);a.playbackRate=b.playbackRate=.5;player.update(a,0);player.update(b,200);
 const c=advance(b);c.tick=String(BigInt(c.tick)+2n);c.trainMotion!.steps[0].minute=c.tick;player.update(c,600);
 // First travel is 400..600, followed by two blocked minutes (200ms).
 assert.equal(player.sample(700)[0].progress,0);assert.equal(player.sample(900)[0].progress,.5);
 assert.deepEqual(player.sample(10000),[]);
});
Deno.test('startup calibration retains real blocked minutes between confirmed moves',()=>{
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=.5;a.paused=true;player.update(a,0);
 const running={...a,paused:false};player.update(running,10);
 const b=advance(running);player.update(b,210);
 const c=advance(b);c.tick=String(BigInt(c.tick)+2n);c.trainMotion!.steps[0].minute=c.tick;
 player.update(c,610);assert.equal(player.sample(610)[0].progress,0);
 assert.equal(player.sample(650)[0].progress,0); // Finish after the delivery burst settles.
 assert.equal(player.sample(750)[0].progress,.5);
 assert.equal(player.sample(950)[0].progress,0); // Two genuinely blocked minutes.
 assert.equal(player.sample(1150)[0].progress,.5);
 assert.deepEqual(player.sample(1250),[]);
});
Deno.test('changing speed during a genuine blocked interval preserves its remaining game minutes',()=>{
 for(const rapid of [false,true]) {
 const player=new TrainMotionPlayer(),a=initial();a.playbackRate=.5;player.update(a,0);
 const b=advance(a);player.update(b,200);
 const c=advance(b);c.tick=String(BigInt(c.tick)+2n);c.trainMotion!.steps[0].minute=c.tick;player.update(c,600);
 assert.equal(player.sample(700)[0].progress,0); // One blocked minute remains.
 let slower={...c,playbackRate:.25};player.update(slower,700);
 if(rapid){slower={...slower,playbackRate:.125};player.update(slower,800);}
 const calibrated=rapid?2400:1500,minute=rapid?400:200;
 player.update({...slower,tick:String(BigInt(slower.tick)+4n)},calibrated);
 // Release after the publication burst has drained, retaining the blocked wait.
 const settled=calibrated+32;
 assert.equal(player.sample(settled)[0].progress,0);
 assert.equal(player.sample(settled+minute/2)[0].progress,0);
 assert.equal(player.sample(settled+minute*1.5)[0].progress,.25);
 assert.deepEqual(player.sample(settled+minute*3),[]);
 }
});

Deno.test('adjacent cars retain continuous depth at both ends of a tight turn without rounded-voxel order flips',()=>{
 const recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
 for(const [rotation,turn] of [[3,1],[5,-1],[0,-1],[2,1]])for(const reversed of [false,true]) {
  const route=trainTurnScene(source,catalog,stock,rotation,turn,reversed),train=route.snapshot(3).mixed!.fleet!.trains[0];
  const last=[0,0],flips=[0,0];
  for(let step=3;step<11;step++)for(let frame=0;frame<100;frame++) {
   const layers=train.cars.map((car,i)=>movingCarLayer(recipes.get(car.definition.recipeId)!,{trainId:train.id,carId:car.id,from:route.pose(step-i),to:route.pose(step-i+1),progress:frame/100},route.space.centerX));
   for(let i=0;i<2;i++){
    const a=layers[i],b=layers[i+1],depth=(a.position[1]-a.position[0])-(b.position[1]-b.position[0]),horizontal=(a.position[0]+a.position[1])-(b.position[0]+b.position[1]);
    const expected=Math.abs(depth)>1e-8?Math.sign(depth):Math.sign(horizontal),actual=Math.sign(compareTrainLayers(a,b));
    assert.equal(actual,expected,`${rotation}/${turn}/${reversed}/${step}/${frame}/${i}`);
    if(last[i]&&last[i]!==actual)flips[i]++;last[i]=actual;
   }
  }
  for(const count of flips)assert(count<=1,`spurious car depth flips: ${rotation}/${turn}/${reversed}: ${flips}`);
 }
});
Deno.test('shared-depth car ties tolerate floating point noise and use stable identity, independent of input order',()=>{
 const recipe=catalog.renderRecipes.find(r=>r.handler==='train-car')!,pose={position:{x:30,y:20,z:2},heading:3,outgoing:3,reversed:false};
 const a=movingCarLayer(recipe,{trainId:'1',carId:'18',from:pose,to:{...pose,position:{x:31,y:21,z:2}},progress:.5},15);
 const b={...a,entityId:'19',position:[a.position[0]+1e-12,a.position[1]-1e-12,a.position[2]] as [number,number,number]};
 assert(compareTrainLayers(a,b)<0);assert(compareTrainLayers(b,a)>0);assert.equal(compareTrainLayers(a,a),0);
});

Deno.test('a kept step path samples like a fresh one, and its reach holds the whole sprite at every progress',()=>{
 const directions=[[0,-1],[1,-1],[1,0],[1,1],[0,1],[-1,1],[-1,0],[-1,-1]],centerX=15;
 for(const recipe of catalog.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler)))for(const reversed of [false,true]) {
  const steps:{from:TrainMotionPose;to:TrainMotionPose}[]=[];
  for(let heading=0;heading<8;heading++)for(const turn of [-1,0,1])for(const next of [-1,0,1]) {
   const outgoing=(heading+turn+8)%8,[dx,dy]=directions[outgoing];
   steps.push({from:{position:{x:30,y:20,z:2},heading,outgoing,reversed},to:{position:{x:30+dx,y:20+dy,z:2},heading:outgoing,outgoing:(outgoing+next+8)%8,reversed}});
  }
  for(const climb of [0,2,4,6] as const)for(const downhill of [false,true]) {
   const route=trainSlopeScene(source,catalog,stock,climb,downhill,reversed);
   for(let step=0;step<6;step++)steps.push({from:route.pose(step),to:route.pose(step+1)});
  }
  for(const {from,to} of steps) {
   const path=movingCarPath(recipe,{carId:'2',from,to},centerX),reach=movingCarReach(recipe,{from,to},centerX);
   for(let n=0;n<=20;n++) {
    const layer=movingCarLayerAt(path,n/20);
    assert.deepEqual(layer,movingCarLayer(recipe,{trainId:'1',carId:'2',from,to,progress:n/20},centerX));
    const [x,y,z]=layer.position,[ax,ay]=layer.frame.anchor!,[,,w,h]=layer.frame.rectangle!;
    const left=16*(x+y)-ax,top=8*(y-x)-16*z-ay;
    assert(left>=reach.left&&top>=reach.top&&left+w<=reach.right&&top+h<=reach.bottom,`${recipe.id} leaves its reach at ${n/20}`);
   }
   assert(reach.right-reach.left<160&&reach.bottom-reach.top<130,'a loose reach would stop culling');
  }
 }
});

/** Three cars leave a 16x32 map on straight track and come back on it. `at(0)`
 * is the last voxel on the map and `at(1)` the one past its edge. */
function edgeTrip() {
 const start=trainSceneFixture(source,catalog,stock),space=new WorldSpace(16,32,6),train=start.mixed!.fleet!.trains[0];
 start.paused=false;start.playbackRate=1;start.trainMotion={sequence:'0',reset:false,steps:[]};
 const column=train.cars[0].state.location!;let y=column.y;while(space.containsHorizontal({...column,y:y-1}))y--;
 const at=(n:number)=>({...column,y:y-n});
 // Voxel numbers of the cars after each move: out, a wait past the edge, then back.
 const out=(moves:number,i:number)=>Math.min(1,moves-i),back=(moves:number,i:number)=>Math.min(1,1-(moves-i));
 const place=(s:Snapshot,returning:boolean,moves:number)=>s.mixed!.fleet!.trains[0].cars.forEach((c,i)=>{
  const n=(returning?back:out)(moves,i);
  c.state=n===1?{kind:'outside',location:at(1),heading:0,countdown:50}:{kind:'inside',location:at(n),heading:returning?4:0,countdown:null};
 });
 place(start,false,0);
 return {start,at,move(s:Snapshot,returning:boolean,done:number,count:number):Snapshot {
  const next=structuredClone(s),rule=returning?back:out,heading=returning?4:0;
  const steps=Array.from({length:count},(_,k)=>({sequence:String(BigInt(s.trainMotion!.sequence)+BigInt(k+1)),minute:String(BigInt(s.tick)+BigInt(2*(k+1))),
   trainId:train.id,duration:2,cars:train.cars.flatMap((c,i)=>{
    const from=rule(done+k,i),to=rule(done+k+1,i),pose=(n:number):TrainMotionPose=>({position:at(n),heading,outgoing:heading,reversed:false});
    return from===to?[]:[{carId:c.id,from:pose(from),to:pose(to)}];
   })}));
  place(next,returning,done+count);next.tick=steps.at(-1)!.minute;next.trainMotion={sequence:steps.at(-1)!.sequence,reset:false,steps:steps as unknown as TrainMotionStep[]};return next;
 },wait(s:Snapshot):Snapshot {
  const next=structuredClone(s);next.tick=String(BigInt(s.tick)+100n);next.trainMotion!.steps=[];
  for(const c of next.mixed!.fleet!.trains[0].cars)c.state.countdown=0;
  return next;
 }};
}
Deno.test('every car glides off the map and back onto it, however the steps are split into publications',()=>{
 for(const batch of [1,2,3]) {
  const {start,at,move,wait}=edgeTrip(),player=new TrainMotionPlayer(),ids=start.mixed!.fleet!.trains[0].cars.map(c=>c.id);
  const recipes=new Map(start.mixed!.fleet!.trains[0].cars.map(c=>[c.id,c.definition.recipeId]));
  player.update(start,0);
  let state=start,now=10;
  const seen=new Map<string,number>(),flags=new Set<string>();
  const watch=(until:number,returning:boolean)=>{
   for(;now<until;now+=5)for(const car of player.sample(now)) {
    const y=car.from.position.y+(car.to.position.y-car.from.position.y)*car.progress,last=seen.get(car.carId);
    // A voxel takes 100 ms, give or take the player's gradual buffer correction.
    if(last!==undefined)assert(Math.abs(y-last)<=.065&&(returning?y>=last:y<=last),`${batch}: ${car.carId} jumped from ${last} to ${y}`);
    seen.set(car.carId,y);
    const crosses=returning?car.from.position.y===at(1).y:car.to.position.y===at(1).y;
    assert.equal(car.definition?.recipeId,recipes.get(car.carId),'a car published past the edge has no art in the scene');
    assert.equal(car.edge,crosses?returning?'entering':'leaving':undefined);if(car.edge)flags.add(`${car.edge}/${car.carId}`);
   }
  };
  const run=(returning:boolean,moves:number)=>{
   for(let done=0;done<moves;) {
    const count=Math.min(batch,moves-done);state=move(state,returning,done,count);done+=count;
    assert(validTrainMotion(state.trainMotion as never,state.tick));player.update(state as never,now);watch(now+100*count,returning);
   }
  };
  run(false,3);
  // The countdown past the edge publishes on, while the last car still plays its exit.
  state=wait(state);player.update(state as never,now);watch(now+1000,false);
  assert.deepEqual([...seen.keys()].sort(),[...ids].sort());
  for(const id of ids)assert(seen.get(id)!<at(1).y+.06,`${batch}: ${id} stopped at ${seen.get(id)}`);
  assert.deepEqual(player.sample(now),[]);
  for(const id of ids)seen.set(id,at(1).y);
  run(true,5);watch(now+1000,true);
  for(const [i,id] of ids.entries())assert(seen.get(id)!>at(-4+i).y-.06,`${batch}: ${id} came back to ${seen.get(id)}`);
  assert.equal(flags.size,6);
 }
});
Deno.test('cars that enter later wait past the edge, and a car missing on the map drops the route',()=>{
 const {start,at,move,wait}=edgeTrip(),player=new TrainMotionPlayer(),ids=start.mixed!.fleet!.trains[0].cars.map(c=>c.id);
 const gone=wait(move(start,false,0,3));
 player.update(gone as never,0);player.update(move(gone,true,0,3) as never,10);
 // All three are published on the map, but only the first one has begun to enter.
 const cars=player.sample(10+trainMotionBufferMs+50);
 assert.deepEqual(cars.map(c=>[c.carId,c.edge,c.progress]),[[ids[0],'entering',.5],[ids[1],'entering',0],[ids[2],'entering',0]]);
 assert.deepEqual(cars[1].from.position,at(1));
 const broken=move(start,false,0,2),other=new TrainMotionPlayer();
 broken.trainMotion!.steps[1].cars.pop();
 other.update(start as never,0);other.update(broken as never,10);assert.deepEqual(other.sample(20),[]);
});
Deno.test('the map edge hides nothing of a car on the map and all of a car past it, for every bundled car and direction',()=>{
 const recipes=catalog.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler));assert(recipes.length>0);
 for(const recipe of recipes)for(const reversed of [false,true])for(let heading=0;heading<8;heading++) {
  const {x:dx,y:dy}=offset(heading),pose=(n:number):TrainMotionPose=>({position:{x:10+n*dx,y:10+n*dy,z:1},heading,outgoing:heading,reversed});
  const shown=(from:number,to:number,progress:number,edge:'leaving'|'entering')=>{
   const car={trainId:'1',carId:'2',from:pose(from),to:pose(to),progress,edge},{frame,position:[x,y,z]}=movingCarLayer(recipe,car,4),cover=edgeCover(car,4);
   const left=16*(x+y)-frame.anchor![0],top=8*(y-x)-16*z-frame.anchor![1];let visible=0,pixels=0;
   catalog.masks[frame.masks!['spring/day']].forEach((row,v)=>{for(let u=0;u<row.length;u++)if(row[u]==='1'){pixels++;visible+=+!inPolygon({x:left+u+.5,y:top+v+.5},cover);}});
   return visible/pixels;
  };
  const name=`${recipe.id}/${reversed}/${heading}`,part=[0,.25,.5,.75,1].map(t=>shown(0,1,t,'leaving'));
  assert.equal(part[0],1,name);assert.equal(part[4],0,name);
  for(let i=1;i<5;i++)assert(part[i]<part[i-1]||part[i]===0,`${name}: ${part}`);
  assert(part[2]>.2&&part[2]<.8,`${name}: ${part}`);
  assert.equal(shown(-1,0,0,'entering'),0,name);assert.equal(shown(-1,0,1,'entering'),1,name);
 }
});
