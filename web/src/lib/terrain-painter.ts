import {currentQuote} from './quote-validity.ts';
import { railwayRevision } from './railway-edit.ts';
import type { CornerTerrainQuery, Position } from '../generated/contracts.ts';
import type { ShellModel } from './shell-model.ts';
import { brushCorners, cornerSites, underBrush } from './terrain-edit.ts';

export type PaintTarget={position:Position;offsetX:number|null;offsetY:number|null;reverse:boolean};
export type PaintState={active:boolean;completed:number;status:'idle'|'painting'|'blocked'|'stopped'|'failed';reason?:string};
/** The server's limit for one atomic edit: the query's own corner and a stroke of 63. */
export const strokeCorners=64;
/** The corners a straight move passes after `from`, ending at `to`. */
function crossed(from:Position,to:PaintTarget):PaintTarget[] {
 const dx=to.position.x-from.x,dy=to.position.y-from.y,steps=Math.max(Math.abs(dx),Math.abs(dy));
 return Array.from({length:steps},(_,i)=>i===steps-1?to:{...to,offsetX:null,offsetY:null,
  position:{...to.position,x:from.x+Math.round(dx*(i+1)/steps),y:from.y+Math.round(dy*(i+1)/steps)}});
}
// MountainController edits on every mouse move, in memory. Here an edit is a round trip to the
// server, so each one carries every corner crossed since the last: dragging follows the pointer
// without gaps, and only a pointer at rest repeats at `interval`. A larger brush adds the corners it
// newly covers as it moves, so one pass changes each corner once, and its whole square at rest.
// One preview/commit at a time. Release or a lost connection drops the corners still waiting.
export function createTerrainPainter(model:Pick<ShellModel,'state'|'previewCorner'|'send'>,changed:(state:PaintState)=>void,interval=100){
 let generation=0,targetVersion=0,timer:ReturnType<typeof setTimeout>|undefined,request:AbortController|undefined;
 let blockedTarget:string|undefined,strokeEpoch:string|undefined;
 let target:PaintTarget|undefined,anchor:Position|undefined,path:PaintTarget[]=[],action:'raise'|'lower'='raise',size=1,busy=false;
 let state:PaintState={active:false,completed:0,status:'idle'},repeat=true;
 const publish=(patch:Partial<PaintState>)=>{state={...state,...patch};changed(state);};
 const square=(t:PaintTarget):PaintTarget[]=>size===1?[t]:brushCorners(t.position,size).map(position=>({...t,position,offsetX:null,offsetY:null}));
 const available=()=>{const s=model.state;return s.connection==='ready'&&!!s.read?.terrain&&(s.role==='owner'||s.role==='operator')&&(!state.active||strokeEpoch===s.read?.worldEpoch)&&!s.leaving&&!s.signedOut&&s.feedback!=='unresolved';};
 function stop(status:PaintState['status']='stopped',reason?:string){generation++;clearTimeout(timer);request?.abort();request=undefined;anchor=undefined;path=[];publish({active:false,status,reason});}
 async function dab(){
  if(!state.active||busy)return;
  if(!available())return stop('failed');
  const s=model.state,read=s.read!,t=target;if(!t)return;
  if(s.pending){timer=setTimeout(dab,interval);return;}
  const key=`${read.worldEpoch}/${railwayRevision(read)!}/${targetVersion}`;
  if(blockedTarget===key){timer=setTimeout(dab,interval);return;}
  const id=generation,version=targetVersion;
  const started=performance.now();
  const corners=path.length?path.splice(0,strokeCorners):square(anchor?{...t,position:anchor,offsetX:null,offsetY:null}:t);
  const [first,...rest]=cornerSites(read,corners.map(c=>({...c,action:c.reverse?(action==='raise'?'lower':'raise'):action})));
  if(!first){publish({status:'blocked',reason:'outside'});timer=setTimeout(dab,path.length?0:interval);return;}
  const query:CornerTerrainQuery={expectedWorldEpoch:read.worldEpoch,expectedMinute:read.tick,expectedGeometryRevision:railwayRevision(read)!,
   ...first,stroke:rest.length?rest:null};
  busy=true;request=new AbortController();publish({status:'painting',reason:undefined});
  try{
   const preview=await model.previewCorner(query,request.signal);
   if(id!==generation||!state.active)return;
   const current=model.state;
   if(!available()||current.pending||!currentQuote(current.read,query))return stop('failed','staleRevision');
   if(!preview.legal){if(!path.length)blockedTarget=key;if(!repeat)stop('blocked',preview.reason??'invalidInput');else publish({status:'blocked',reason:preview.reason??'invalidInput'});return;}
   // Releasing while the read-only preview was pending prevents this command.
   const accepted=await model.send({kind:'editCorner',query});
   if(id!==generation||!state.active)return;
   if(!accepted)return stop('failed',model.state.feedback);
   if(model.state.read?.worldEpoch!==query.expectedWorldEpoch||!available())return stop('failed');
   if(version===targetVersion&&!rest.length)anchor={...preview.position};
   publish({completed:state.completed+1+rest.length-preview.skipped.length,status:'painting'});
   if(!repeat)stop();
  }catch{if(id===generation&&state.active)stop('failed');}
  finally{busy=false;if(id===generation&&state.active)timer=setTimeout(dab,path.length?0:Math.max(0,interval-(performance.now()-started)));}
 }
 return {
  get state(){return state;},
  start(next:PaintTarget,direction:'raise'|'lower',continuous=true,brush=1){
   if(busy||model.state.pending||!available())return false;
   stop('idle');repeat=continuous;strokeEpoch=model.state.read!.worldEpoch;target=next;size=brush;path=square(next);targetVersion++;action=direction;publish({active:true,completed:0,status:'painting'});void dab();return true;
  },
  move(next:PaintTarget){
   if(!state.active||!target)return;
   const corners=crossed(target.position,next);let last=target.position;
   // Moving within one corner's reach is still the same corner; it only may reverse.
   if(!corners.length&&next.reverse===target.reverse){target=next;return;}
   target=next;anchor=undefined;targetVersion++;
   for(const c of corners){const covered=last;path.push(...square(c).filter(p=>!underBrush(p.position,covered,size)));last=c.position;}
   if(!busy){clearTimeout(timer);timer=setTimeout(dab,0);}
  },
  stop(){stop();},
 };
}
