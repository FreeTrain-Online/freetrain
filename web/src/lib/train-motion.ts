import {validTrainMotion,type TrainMotionPose} from './train-motion-contract.ts';
import type { Definition, Position } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import { instantiate, placeholderBounds, type Layer, type Recipe } from './content-recipes.ts';
import { WorldSpace, type Point } from './map-geometry.ts';
import { trainCarLayer } from './train-renderer.ts';

type Pose=Readonly<TrainMotionPose>;
type Step=NonNullable<ReadState['trainMotion']>['steps'][number];
type Travel={step:Step;start:number;end:number};
type HeldTravel={step:Step;progress:number;wait:number};
// A 5 Hz publication fills one steady-play interval. Stretch the buffer
// gradually when confirmed server minutes arrive unevenly.
export const trainMotionBufferMs=200;
const maximumMotionBufferMs=400;
// Fill after Run, speed changes or foreground return while measuring server pace.
// Nominal pacing can drain the queue twice while a cold/Debug server warms up.
const startupMinimumMs=600,startupMaximumMs=1500;
/** Shorter frame gaps are covered by the motion buffer. */
export const motionInterruptionMs=250;
// After a longer interruption (a suspended computer, a blocking dialog), rejoin
// authority when no confirmed route is left to play.
const longInterruptionMs=2000;
// Packets that waited for the page are handled within this time of its return.
const deliverySettleMs=100;
const maximumQueuedSteps=32;
export type MovingCar={trainId:string;carId:string;from:Pose;to:Pose;progress:number;
  /** The car crosses the edge of the map in this step. */
  edge?:'leaving'|'entering';
  /** Its art. The published scene no longer holds a car that has left the map, while
   * the player still shows it on its way to the edge. */
  definition?:Definition};
const same=(a:Position,b:Position)=>a.x===b.x&&a.y===b.y&&a.z===b.z;
/** Whether a step starts where the last one ended. The exit is left out: the
 * controller picks a junction's exit when the train leaves it, so until then the
 * recorded exit of the leading car is only the straight-ahead guess. */
const joins=(a:Pose,b:Pose)=>same(a.position,b.position)&&a.heading===b.heading&&a.reversed===b.reversed&&
  a.slope?.climb===b.slope?.climb&&a.slope?.level===b.slope?.level;
/** Whether a step sets off the other way from where the last one ended. The car
 * then faces back from the exit it was shown with, so it looks the same. */
const turnsBack=(a:Pose,b:Pose)=>same(a.position,b.position)&&a.reversed!==b.reversed&&b.heading===(a.outgoing+4)%8&&
  a.slope?.climb===b.slope?.climb&&a.slope?.level===b.slope?.level;
/** The step with its cars leaving by the exits that the next step took. */
function withExits(step:Step,next:Step):Step {
  const exits=new Map(next.cars.map(c=>[c.carId,c.from.outgoing]));
  if(step.cars.every(c=>(exits.get(c.carId)??c.to.outgoing)===c.to.outgoing))return step;
  return {...step,cars:step.cars.map(c=>{
    const outgoing=exits.get(c.carId)??c.to.outgoing;
    return outgoing===c.to.outgoing?c:{...c,to:{...c.to,outgoing}};
  })};
}

/** Plays only complete confirmed steps on a buffered, contiguous timeline.
 * No extrapolation, controller calls, occupancy writes, or simulation clock. */
export class TrainMotionPlayer {
  private read?:ReadState;
  private space?:WorldSpace;
  private art=new Map<string,Definition>();
  private sequence=0n;
  private queues=new Map<string,Travel[]>();
  private finished=new Map<string,Step>();
  private enabled=true;
  private clockSamples:{minute:bigint;time:number}[]=[];
  private wallMinute=50;
  private deliveryJitter=0;
  private sampledAt?:number;
  private clockFrom=-Infinity;
  private startup?:{since:number;lastPublication:number;measured:boolean;publications?:number;held?:Map<string,HeldTravel>};
  get buffering() {return !!this.startup;}
  get hasActiveTravel() {return this.queues.size>0;}
  private pastEdge(pose:Pose) {return !!this.space&&!this.space.containsHorizontal(pose.position);}
  private moving(trainId:string,{carId,from,to}:Step['cars'][number],progress:number):MovingCar {
    const edge=this.pastEdge(to)?'leaving':this.pastEdge(from)?'entering':undefined;
    return {trainId,carId,from,to,progress,definition:this.art.get(carId),...(edge?{edge}:{})};
  }
  /** Cars that enter the map later on the route. They are published on the map
   * already, so they are held past the edge, where nothing of them shows. */
  private approaching(trainId:string,queue:readonly Travel[]):MovingCar[] {
    const cars=new Map<string,MovingCar>(),current=new Set(queue[0].step.cars.map(c=>c.carId));
    for(const {step} of queue.slice(1))for(const c of step.cars)
      if(!current.has(c.carId)&&!cars.has(c.carId)&&this.pastEdge(c.from))cars.set(c.carId,this.moving(trainId,c,0));
    return [...cars.values()];
  }
  reset() {
    this.queues.clear();this.finished.clear();this.sequence=BigInt(this.read?.trainMotion?.sequence??'0');
    this.clockSamples=[];this.deliveryJitter=0;this.wallMinute=50/(this.read?.playbackRate??1);this.startup=undefined;this.clockFrom=-Infinity;
  }
  resume(now:number) {
    // Background animation frames may stop while publications keep arriving.
    // Rejoin current authority once, then fill from fresh confirmed steps.
    this.reset();
    const read=this.read;
    if(read&&!read.paused&&this.enabled&&(read.playbackRate??1)<=1&&read.trainMotion&&!read.trainMotion.reset) {
      this.startup={since:now,lastPublication:now,measured:false,publications:0};this.observeClock(read,now);
    }
  }
  /** Continues after a frame gap over motionInterruptionMs without a refill.
   * One heavy frame, or a covered window that still receives publications,
   * leaves a confirmed route to play. A route that ran short moves later by at
   * most the missed time, so no train steps back or waits for a new buffer. */
  recover(now:number,missed:number) {
    if(this.startup||!this.queues.size)return;
    const leads=[...this.queues.values()].map(queue=>queue.at(-1)!.end-now);
    if(missed>longInterruptionMs&&leads.every(lead=>lead<=0)){this.resume(now);return;}
    this.clockSamples=[];this.clockFrom=now+deliverySettleMs;
    const buffer=trainMotionBufferMs+this.deliveryJitter;
    let i=0;
    for(const queue of this.queues.values()) {
      const delay=Math.min(missed,buffer-leads[i++]);
      if(delay>0)for(const travel of queue){travel.start+=delay;travel.end+=delay;}
    }
  }
  private observeClock(read:ReadState,now:number) {
    // Packets that arrive during or just after missed frames may have waited for
    // the page, so their timing does not measure the server's pace.
    if(!this.startup&&(now<this.clockFrom||this.sampledAt!==undefined&&now-this.sampledAt>motionInterruptionMs))return;
    const minute=BigInt(read.tick),samples=this.clockSamples;
    const previous=samples.at(-1);
    if(previous?.minute===minute)return;
    if(previous&&!this.startup) {
      const deviation=Math.abs(now-previous.time-Number(minute-previous.minute)*this.wallMinute);
      this.deliveryJitter+=.25*(Math.min(maximumMotionBufferMs-trainMotionBufferMs,deviation)-this.deliveryJitter);
    }
    samples.push({minute,time:now});
    while(samples.length>2&&(samples.length>32||now-samples[1].time>2000))samples.shift();
    const elapsed=now-samples[0].time,minutes=minute-samples[0].minute;
    if(elapsed<500||minutes<2n)return;
    // Average several clock publications so a late packet does not change the
    // speed of a single voxel. Integer minutes stay bounded before conversion.
    const nominal=50/(read.playbackRate??1),observed=Math.max(nominal*.9,Math.min(nominal*20,elapsed/Number(minutes)));
    if(this.startup){this.wallMinute=observed;this.startup.measured=true;}
    else this.wallMinute+=.25*(observed-this.wallMinute);
  }
  setEnabled(enabled:boolean) {if(enabled!==this.enabled){this.enabled=enabled;this.reset();}}
  update(read:ReadState,now:number) {
    if(read===this.read)return;
    const before=this.read;
    const motion=read.trainMotion,sequence=BigInt(motion?.sequence??'0');
    const rateChanged=!!before&&before.playbackRate!==read.playbackRate;
    const rebuffer=rateChanged&&!before.paused&&!read.paused&&before.worldEpoch===read.worldEpoch&&
      this.enabled&&(read.playbackRate??1)<=1&&motion&&!motion.reset&&sequence>=this.sequence&&validTrainMotion(motion,read.tick);
    if(rebuffer) {
      // Retain the exact fractional pose and remaining confirmed route. Clearing
      // the queue here would snap forward to authority before filling it again.
      const poses=this.sample(now),held=new Map<string,HeldTravel>();
      for(const [id,queue] of this.queues) {
        const travel=queue[0],pose=poses.find(p=>p.trainId===id);
        const pending=this.startup?.held?.get(id);
        const wait=pending?.step===travel.step?pending.wait:Math.max(0,travel.start-now)/this.wallMinute;
        if(pose)held.set(id,{step:travel.step,progress:pose.progress,wait});
      }
      this.clockSamples=[];this.deliveryJitter=0;this.wallMinute=50/(read.playbackRate??1);
      this.startup={since:now,lastPublication:now,measured:false,held,publications:held.size?undefined:0};this.observeClock(read,now);
    }
    this.read=read;
    const {width,height,levels}=read.map;
    if(this.space?.horizontalSize!==width||this.space.verticalSize!==height)this.space=new WorldSpace(width,height,levels);
    if(!before||before.worldEpoch!==read.worldEpoch||rateChanged&&!rebuffer||before.paused||read.paused||
      !this.enabled||(read.playbackRate??1)>1||!motion||!validTrainMotion(motion,read.tick)||motion.reset||sequence<this.sequence) {
      this.reset();
      if(before?.paused&&!read.paused&&this.enabled&&(read.playbackRate??1)<=1&&motion&&!motion.reset) {
        this.startup={since:now,lastPublication:now,measured:false,publications:0};this.observeClock(read,now);
      }
      return;
    }
    if(this.startup)this.startup.lastPublication=now;
    this.observeClock(read,now);
    const buffer=trainMotionBufferMs+this.deliveryJitter;
    const steps=motion.steps.filter(s=>BigInt(s.sequence)>this.sequence);
    if(sequence>this.sequence&&(steps.length===0||BigInt(steps[0].sequence)!==this.sequence+1n)) {this.reset();return;}
    if(this.startup?.publications!==undefined&&steps.some(s=>s.cars.length))this.startup.publications++;
    let expected=this.sequence;
    const discontinuities=new Set<string>();
    const bufferedTails=new Set([...this.queues.values()].map(queue=>queue.at(-1)));
    const bufferedUntil=new Map([...this.queues].map(([id,queue])=>[id,queue.at(-1)!.end]));
    const trains=new Map(read.mixed?.fleet?.trains.map(t=>[t.id,t]));
    this.art=new Map(read.mixed?.fleet?.trains.flatMap(t=>t.cars.map(c=>[c.id,c.definition])));
    for(const step of steps) {
      if(BigInt(step.sequence)!==++expected||BigInt(step.minute)>BigInt(read.tick)){this.reset();return;}
      if(!step.cars.length){this.queues.delete(step.trainId);discontinuities.add(step.trainId);continue;}
      if(discontinuities.has(step.trainId))continue;
      const train=trains.get(step.trainId);if(!train)continue;
      const queue=this.queues.get(step.trainId)??[];
      const tail=queue.at(-1)?.step;
      const prior=before.mixed?.fleet?.trains.find(t=>t.id===step.trainId);
      // A step leaves out the cars past the edge of the map. A car that enters
      // starts there, and one that stays on the map may not be missing.
      const listed=new Set(step.cars.map(c=>c.carId));
      const continuous=tail?step.cars.every(c=>{const p=tail.cars.find(p=>p.carId===c.carId);return p?joins(p.to,c.from)||turnsBack(p.to,c.from):this.pastEdge(c.from);})&&
          tail.cars.every(p=>listed.has(p.carId)||this.pastEdge(p.to)):
        !!prior&&step.cars.every(c=>prior.cars.some(p=>p.id===c.carId&&(this.pastEdge(c.from)?p.state.kind==='outside':
          p.state.kind==='inside'&&p.state.location&&same(p.state.location,c.from.position)&&(prior.isReversed===c.from.reversed?p.state.heading===c.from.heading:
            // A car that turned back faces away from its exit, at most an eighth turn from where it came.
            [0,1,7].includes((c.from.heading-p.state.heading!+12)%8)))))&&
          prior.cars.every(p=>listed.has(p.id)||p.state.kind==='outside');
      // Without animation frames nothing consumes the queue. Drop travel that
      // is already over instead of losing the route at its length limit.
      if(!this.startup&&queue.length>=maximumQueuedSteps)while(queue.length>1&&now>=queue[0].end)queue.shift();
      if(!continuous||queue.length>=maximumQueuedSteps||!step.cars.every(c=>train.cars.some(p=>p.id===c.carId))){this.queues.delete(step.trainId);continue;}
      const previous=queue.at(-1);
      // A train that turns back does not take the exit it was heading for.
      if(previous&&previous.step.cars[0].to.reversed===step.cars[0].from.reversed) {
        const confirmed=withExits(previous.step,step),held=this.startup?.held?.get(step.trainId);
        if(held?.step===previous.step)held.step=confirmed;
        previous.step=confirmed;
      }
      const wait=previous?Math.max(0,Number(BigInt(step.minute)-BigInt(previous.step.minute))-previous.step.duration)*this.wallMinute:0;
      const start=previous?previous.end+wait:now+buffer;
      const native=step.duration*this.wallMinute;
      // Correct the buffer gradually through future travel, without moving the
      // current car or shifting a join. One publication may contain many steps.
      // After a stall a retained route can reach far beyond the largest buffer.
      // Play its new steps slightly faster until that delay is gone. A fresh
      // route keeps its native pace, however many steps arrive together.
      const until=bufferedUntil.get(step.trainId);
      const late=until!==undefined&&start-now-Math.min(trainMotionBufferMs,start-until)>maximumMotionBufferMs;
      const correction=late&&!wait?-native*.15:previous&&!wait&&bufferedTails.has(previous)&&queue.length===1
        ?Math.max(-native*.1,Math.min(native*.25,(buffer-(start-now))*.25)):0;
      const duration=native+correction;
      queue.push({step,start,end:start+duration});this.queues.set(step.trainId,queue);
      this.finished.delete(step.trainId);
    }
    this.sequence=sequence;
    // A reversal, withdrawal, unsupported step or placement can follow the last
    // recorded move in the same publication. Such a train must use current state.
    // A train that left the map waits where its last recorded move ended.
    const current=(id:string,step:Step)=>{
      const train=trains.get(id);
      return !!train&&step.cars.every(c=>train.isReversed===c.to.reversed&&train.cars.some(p=>p.id===c.carId&&p.state.kind===(this.pastEdge(c.to)?'outside':'inside')&&
        p.state.location&&same(p.state.location,c.to.position)&&p.state.heading===c.to.heading));
    };
    for(const [id,queue] of this.queues)if(!current(id,queue.at(-1)!.step))this.queues.delete(id);
    for(const [id,step] of this.finished)if(!current(id,step))this.finished.delete(id);
  }
  /** Where a car of a train with confirmed travel still to play is held or was
   * last joined, without consuming that travel. The published location is already
   * at the end of the route. Undefined once nothing is left to play. */
  heldPosition(trainId:string,carId:string,now:number):Position|undefined {
    const queue=this.queues.get(trainId),travel=this.startup?queue?.[0]:queue?.find(t=>now<t.end);
    return travel?.step.cars.find(c=>c.carId===carId)?.from.position;
  }
  sample(now:number,holdFinished=false):MovingCar[] {
    const result:MovingCar[]=[];
    this.sampledAt=now;
    if(!holdFinished)this.finished.clear();
    if(this.startup) {
      const elapsed=now-this.startup.since;
      const filled=this.startup.publications===undefined||this.startup.publications>=2;
      // Let a queued delivery burst drain before treating its old packets as
      // a slow server clock, including when refilling a retained route.
      const settled=now-this.startup.lastPublication>=32;
      if(elapsed>=startupMaximumMs||elapsed>=startupMinimumMs&&this.startup.measured&&filled&&settled) {
        // Re-time every confirmed step together, including genuine blocked
        // minutes. No queued route is consumed during the initial hold.
        for(const queue of this.queues.values()) {
          let previous:Travel|undefined;
          for(const travel of queue) {
            const held=this.startup.held?.get(travel.step.trainId);
            const progress=held?.step===travel.step?held.progress:0;
            const wait=previous?Math.max(0,Number(BigInt(travel.step.minute)-BigInt(previous.step.minute))-previous.step.duration)*this.wallMinute:0;
            const duration=travel.step.duration*this.wallMinute;
            travel.start=previous?previous.end+wait:now+(held?.step===travel.step?held.wait*this.wallMinute:0)-progress*duration;
            travel.end=travel.start+duration;previous=travel;
          }
        }
        this.startup=undefined;
      }else {
        for(const [trainId,queue] of this.queues) {
          const held=this.startup.held?.get(trainId);
          for(const car of queue[0].step.cars)result.push(this.moving(trainId,car,held?.step===queue[0].step?held.progress:0));
          result.push(...this.approaching(trainId,queue));
        }
        return result;
      }
    }
    for(const [id,queue] of this.queues) {
      while(queue.length&&now>=queue[0].end) {
        const step=queue.shift()!.step;
        if(!queue.length&&holdFinished)this.finished.set(id,step);
      }
      if(!queue.length){this.queues.delete(id);continue;}
      const {step,start,end}=queue[0],progress=Math.max(0,Math.min(1,(now-start)/(end-start)));
      for(const c of step.cars)result.push(this.moving(id,c,progress));
      result.push(...this.approaching(id,queue));
    }
    for(const [trainId,step] of this.finished)for(const car of step.cars)result.push(this.moving(trainId,car,1));
    return result;
  }
}

/** Fractional cars share a continuous isometric depth order. Rounding to a
 * voxel lets adjacent bodies exchange depth repeatedly at a curve boundary. */
export function compareTrainLayers(a:Layer,b:Layer):number {
  const [x,y,z]=a.position,[xx,yy,zz]=b.position;
  for(const difference of [(y-x)-(yy-xx),(x+y)-(xx+yy),z-zz])
    if(Math.abs(difference)>1e-8)return difference;
  // Ignore numerical noise on a shared depth plane; identities settle exact
  // ties independently of formation order or the latest published voxel.
  return a.entityId.length-b.entityId.length||(a.entityId<b.entityId?-1:a.entityId>b.entityId?1:0);
}

function poseAngle(p:Pose) {let diff=(p.outgoing-p.heading+8)%8;if(diff===7)diff=-1;return (p.heading*2+diff+16)%16;}
function visualCenter(recipe:Recipe,p:Pose,centerX:number) {
  // Four authored ramp anchors rise by a quarter voxel. Levels 2/3 are
  // stored in the upper voxel, so their positive screen offsets lower them.
  if(p.slope)return {x:p.position.x-centerX,y:p.position.y,z:p.position.z+[0,.25,-.5,-.25][p.slope.level]};
  const l=trainCarLayer(recipe,'sample',[p.position.x-centerX,p.position.y,p.position.z],p.heading,p.reversed,p.outgoing);
  const base=instantiate(recipe,'sample',[0,0,0],{angle:recipe.fields.asymmetric===true?((poseAngle(p)+(p.reversed?8:0))%16):poseAngle(p)&7})[0];
  const dx=base.frame.anchor![0]-l.frame.anchor![0],dy=base.frame.anchor![1]-l.frame.anchor![1]-(-9);
  return {x:p.position.x-centerX+dx/32-dy/16,y:p.position.y+dx/32+dy/16,z:p.position.z};
}
/** One car's travel over one step: everything about its curve that does not
 * depend on progress. Playback samples a step for several frames, so callers
 * can keep the path instead of measuring the same curve every frame. */
export interface MovingCarPath {
  readonly recipe:Recipe;readonly carId:string;readonly from:Pose;readonly to:Pose;readonly centerX:number;
  readonly a:Centre;readonly b:Centre;readonly u:Point;readonly v:Point;
  readonly distances:readonly number[];
  /** Layers at the origin, by planar angle or by the ramp pose they belong to. */
  readonly layers:Map<number|Pose,Layer>;
}
type Centre={x:number;y:number;z:number};
/** Cubic centre-line joins authored voxel anchors with the incoming/outgoing
 * tangent. Existing sixteen angular frames turn independently for each car.
 * Arc-length sampling keeps native per-voxel duration without a bend speed pulse. */
export function movingCarPath(recipe:Recipe,{carId,from,to}:Pick<MovingCar,'carId'|'from'|'to'>,centerX:number):MovingCarPath {
  const a=visualCenter(recipe,from,centerX),b=visualCenter(recipe,to,centerX);
  const length=Math.hypot(b.x-a.x,b.y-a.y);
  const tangent=(p:Pose)=>{const angle=poseAngle(p)*Math.PI/8;return {x:Math.sin(angle)*length,y:-Math.cos(angle)*length};};
  const u=tangent(from),v=tangent(to),distances=[0];
  let last=curvePoint(a,b,u,v,0);
  for(let i=1;i<=16;i++){const next=curvePoint(a,b,u,v,i/16);distances.push(distances[i-1]+Math.hypot(next.x-last.x,next.y-last.y));last=next;}
  return {recipe,carId,from,to,centerX,a,b,u,v,distances,layers:new Map()};
}
function curvePoint(a:Point,b:Point,u:Point,v:Point,t:number):Point {
  return {x:(2*t**3-3*t*t+1)*a.x+(t**3-2*t*t+t)*u.x+(-2*t**3+3*t*t)*b.x+(t**3-t*t)*v.x,
    y:(2*t**3-3*t*t+1)*a.y+(t**3-2*t*t+t)*u.y+(-2*t**3+3*t*t)*b.y+(t**3-t*t)*v.y};
}
export function movingCarLayerAt(path:MovingCarPath,progress:number):Layer {
  const {recipe,carId,from,to,a,b,u,v,distances,layers}=path;
  const distance=distances[16]*progress;let i=1;while(i<16&&distances[i]<distance)i++;
  const t=((i-1)+(distance-distances[i-1])/(distances[i]-distances[i-1]||1))/16,p=curvePoint(a,b,u,v,t);
  const z=a.z+(b.z-a.z)*progress,pose=progress<.5?from:to;
  let key:number|Pose=pose;
  if(!pose.slope) {
    const dx=(6*t*t-6*t)*a.x+(3*t*t-4*t+1)*u.x+(-6*t*t+6*t)*b.x+(3*t*t-2*t)*v.x;
    const dy=(6*t*t-6*t)*a.y+(3*t*t-4*t+1)*u.y+(-6*t*t+6*t)*b.y+(3*t*t-2*t)*v.y;
    key=(Math.round(Math.atan2(dx,-dy)*8/Math.PI)+16+(from.reversed?8:0))%16;
    if(recipe.fields.asymmetric!==true)key&=7;
  }
  let layer=layers.get(key);
  if(!layer) {
    if(typeof key==='number') {
      const flat=instantiate(recipe,carId,[0,0,0],{angle:key})[0];
      layer={...flat,frame:{...flat.frame,anchor:[flat.frame.anchor![0],flat.frame.anchor![1]+9]}};
    }else {
      // Pitch artwork is quantized; translation and elevation remain continuous.
      // Its authored height offset is already included in the centre-line Z.
      layer=trainCarLayer(recipe,carId,[0,0,0],key.heading,key.reversed,key.outgoing,{...key.slope!,level:0});
    }
    layers.set(key,layer);
  }
  const [x,y,h]=layer.position;
  return {...layer,position:[p.x+x,p.y+y,z+h]};
}
export function movingCarLayer(recipe:Recipe,car:MovingCar,centerX:number):Layer {
  return movingCarLayerAt(movingCarPath(recipe,car,centerX),car.progress);
}

/** What lies past the edge of the map for a car that crosses it, in world
 * pixels. Cutting this out of the car makes it slide off the map, or onto it.
 * All of the car shows at its place on the map and none at the place past the
 * edge, so nothing appears or disappears at once at either end. */
export function edgeCover({from,to,progress,edge}:MovingCar,centerX:number):Point[] {
  const [on,past,t]=edge==='entering'?[to,from,1-progress]:[from,to,progress];
  const ground=(x:number,y:number)=>({x:16*(x+y),y:8*(y-x)});
  const dx=past.position.x-on.position.x,dy=past.position.y-on.position.y,out=ground(dx,dy);
  // Along the edge: the direction of travel turned right by a quarter.
  const side=ground(-dy,dx),start=ground(on.position.x-centerX,on.position.y);
  // A car stands about ten pixels high. Its roof passes the edge first when it
  // goes up the screen and last when it goes down. Sixteenths keep corners exact.
  const [first,last]=out.y<0?[-10,2]:[2,-10],lift=Math.round(16*(first+(last-first)*t))/16;
  const x=start.x+16+out.x/2,y=start.y+8-16*past.position.z+out.y/2+lift;
  // Three voxels each way hide the largest bundled car.
  return [[1,0],[-1,0],[-1,1],[1,1]].map(([s,o])=>({x:x+3*(s*side.x+o*out.x),y:y+3*(s*side.y+o*out.y)}));
}

type Bounds={left:number;top:number;right:number;bottom:number};
const spriteExtents=new WeakMap<Recipe,Bounds>();
/** Every car frame around its drawing origin, with the moving anchor's rise.
 * Starts from the voxel that a missing sprite's placeholder covers. */
function spriteExtent(recipe:Recipe):Bounds {
  let b=spriteExtents.get(recipe);if(b)return b;
  b={...placeholderBounds};
  for(const {anchor,rectangle} of recipe.frames) {
    if(!anchor||!rectangle)continue;
    const left=-anchor[0],top=-anchor[1]-9;
    b.left=Math.min(b.left,left);b.top=Math.min(b.top,top);
    b.right=Math.max(b.right,left+rectangle[2]);b.bottom=Math.max(b.bottom,top+rectangle[3]);
  }
  spriteExtents.set(recipe,b);return b;
}
/** World-pixel box holding the car's sprite at every progress of its step. It is
 * slightly large and costs no curve, so cars off screen can be skipped first. */
export function movingCarReach(recipe:Recipe,{from,to}:Pick<MovingCar,'from'|'to'>,centerX:number):Bounds {
  const p=from.position,q=to.position,sprite=spriteExtent(recipe);
  const ax=16*(p.x-centerX+p.y),bx=16*(q.x-centerX+q.y);
  const ay=8*(p.y-p.x+centerX)-16*p.z,by=8*(q.y-q.x+centerX)-16*q.z;
  // The cubic stays inside its control polygon, whose inner points lie a third
  // of a tangent from the ends. Authored centres add up to 3 px across and, on
  // ramps, half a voxel of height. Half a voxel covers centres moving apart.
  const span=(Math.hypot(q.x-p.x,q.y-p.y)+.5)*Math.SQRT2/3,x=3+16*span,y=8+8*span;
  return {left:Math.min(ax,bx)-x+sprite.left,top:Math.min(ay,by)-y+sprite.top,
    right:Math.max(ax,bx)+x+sprite.right,bottom:Math.max(ay,by)+y+sprite.bottom};
}
