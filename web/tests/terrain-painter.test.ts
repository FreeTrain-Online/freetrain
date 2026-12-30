import {createTerrainPainter,strokeCorners,type PaintState,type PaintTarget} from '../src/lib/terrain-painter.ts';
import {brushCorners,largestBrush,underBrush} from '../src/lib/terrain-edit.ts';
import {WorldSpace} from '../src/lib/map-geometry.ts';
import type {ShellModel,ShellState} from '../src/lib/shell-model.ts';
import type {CornerTerrainQuery,CornerTerrainPreview,CommandPayload} from '../src/generated/contracts.ts';
const assert=(x:unknown)=>{if(!x)throw new Error('Assertion failed');};
const deferred=<T>()=>{let resolve!:(value:T)=>void;const promise=new Promise<T>(r=>resolve=r);return{promise,resolve};};
async function until(test:()=>boolean){const limit=performance.now()+2000;while(!test()){if(performance.now()>limit)throw new Error('Deadline');await new Promise(r=>setTimeout(r,1));}}
const target=(x=20):PaintTarget=>({position:{x,y:20,z:1},offsetX:16,offsetY:2,reverse:false});
const corners=(c:CommandPayload)=>c.kind==='editCorner'?[c.query,...c.query.stroke??[]].map(s=>s.position.x):[];
async function harness(){
 const read=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-terrain.json',import.meta.url)));
 read.map.width=30;read.map.height=42;read.terrain.cells=Array.from({length:1260},()=>({ground:1,surface:'natural'}));
 const state={read,connection:'ready',role:'owner',pending:false,feedback:'idle',leaving:false,signedOut:false} as ShellState;
 const queries:CornerTerrainQuery[]=[],commands:CommandPayload[]=[],events:PaintState[]=[];
 let previewGate:ReturnType<typeof deferred<void>>|undefined,sendGate:ReturnType<typeof deferred<boolean>>|undefined;
 const model={get state(){return state;},async previewCorner(q:CornerTerrainQuery){queries.push(q);await previewGate?.promise;return {worldEpoch:q.expectedWorldEpoch,geometryRevision:q.expectedGeometryRevision,position:q.position,action:q.action,legal:true,reason:null,changes:[],skipped:[],cost:'0'} as CornerTerrainPreview;},async send(c:CommandPayload){commands.push(c);state.pending=true;const accepted=sendGate?await sendGate.promise:true;state.pending=false;if(accepted){if(state.read!.mixed)state.read!.mixed.geometryRevision=String(BigInt(state.read!.mixed.geometryRevision)+1n);else state.read!.terrain!.geometryRevision=String(BigInt(state.read!.terrain!.geometryRevision)+1n);state.feedback='accepted';}return accepted;}} as Pick<ShellModel,'state'|'previewCorner'|'send'>;
 const painter=createTerrainPainter(model,e=>events.push(e),1);
 return{state,queries,commands,events,painter,previewGate:(g:ReturnType<typeof deferred<void>>)=>previewGate=g,sendGate:(g:ReturnType<typeof deferred<boolean>>)=>sendGate=g};
}
Deno.test('held painting repeats with fresh revisions, serializes commits and gathers the corners crossed meanwhile into one edit',async()=>{
 const h=await harness(),gate=deferred<boolean>();h.sendGate(gate);
 try{
  assert(h.painter.start(target(),'raise'));await until(()=>h.commands.length===1);
  for(let x=21;x<30;x++)h.painter.move(target(x));
  assert(h.queries.length===1&&h.commands.length===1);
  gate.resolve(true);await until(()=>h.commands.length>=2);h.painter.stop();
  const a=h.commands[0],b=h.commands[1];assert(a.kind==='editCorner'&&b.kind==='editCorner');
  if(a.kind==='editCorner'&&b.kind==='editCorner'){assert(BigInt(b.query.expectedGeometryRevision)>BigInt(a.query.expectedGeometryRevision));assert(corners(b).join()==='21,22,23,24,25,26,27,28,29');}
 }finally{h.painter.stop();gate.resolve(true);}
});
Deno.test('a fast drag fills the corners between pointer samples, in edits no larger than the server accepts',async()=>{
 const h=await harness(),gate=deferred<boolean>();h.sendGate(gate);
 try{
  assert(h.painter.start(target(),'raise'));await until(()=>h.commands.length===1);
  // One jump of the pointer, then enough back and forth for a second edit.
  h.painter.move({...target(),position:{x:24,y:22,z:1}});
  for(let i=0;i<12;i++)h.painter.move(target(i%2?20:28));
  gate.resolve(true);await until(()=>h.commands.length>=3);h.painter.stop();
  const [,b,c]=h.commands;if(b.kind!=='editCorner'||c.kind!=='editCorner')throw new Error('Unexpected command');
  const sites=[b.query,...b.query.stroke!];
  assert(sites.slice(0,4).map(s=>`${s.position.x}/${s.position.y}`).join()==='21/21,22/21,23/22,24/22');
  assert(sites.length===strokeCorners&&corners(c).length>1);
  const all=[...sites,c.query,...c.query.stroke!];
  assert(all.every((s,i)=>!i||Math.max(Math.abs(s.position.x-all[i-1].position.x),Math.abs(s.position.y-all[i-1].position.y))===1));
 }finally{h.painter.stop();gate.resolve(true);}
});
Deno.test('a larger target edits its whole square, then only the corners it newly covers, and its square again at rest',async()=>{
 const h=await harness(),gate=deferred<boolean>();h.sendGate(gate);
 const sites=(i:number)=>{const c=h.commands[i];if(c.kind!=='editCorner')throw new Error('Unexpected command');return [c.query,...c.query.stroke??[]].map(s=>`${s.position.x}/${s.position.y}`);};
 try{
  assert(h.painter.start(target(),'raise',true,3));await until(()=>h.commands.length===1);
  assert(sites(0)[0]==='20/20'&&sites(0).length===9&&new Set(sites(0)).size===9&&sites(0).includes('19/19')&&sites(0).includes('21/21'));
  h.painter.move(target(22));gate.resolve(true);await until(()=>h.commands.length>=3);h.painter.stop();
  assert(sites(1).sort().join()==='22/19,22/20,22/21,23/19,23/20,23/21');
  assert(sites(2)[0]==='22/20'&&sites(2).length===9);
 }finally{h.painter.stop();gate.resolve(true);}
});
Deno.test('the largest target is one edit, and corners outside the map are left out',async()=>{
 const h=await harness();
 assert(brushCorners({x:20,y:20,z:1},largestBrush).length===strokeCorners);
 for(let size=1;size<=largestBrush;size++){const at={x:5,y:6,z:1},square=brushCorners(at,size);assert(square.length===size*size&&square[0]===at&&square.every(p=>underBrush(p,at,size)));}
 assert(!underBrush({x:7,y:6,z:1},{x:5,y:6,z:1},3)&&!underBrush({x:3,y:6,z:1},{x:5,y:6,z:1},4)&&underBrush({x:7,y:6,z:1},{x:5,y:6,z:1},4));
 const space=new WorldSpace(30,42,6),edge=space.location({h:0,v:20,z:1});
 assert(h.painter.start({position:edge,offsetX:null,offsetY:null,reverse:false},'raise',false,largestBrush));await until(()=>h.commands.length===1);
 const c=h.commands[0];if(c.kind!=='editCorner')throw new Error('Unexpected command');
 const all=[c.query,...c.query.stroke!];assert(all.length<strokeCorners&&all.every(q=>space.containsHorizontal(q.position)));h.painter.stop();
});
Deno.test('release during a commit drops the corners still waiting',async()=>{
 const h=await harness(),gate=deferred<boolean>();h.sendGate(gate);
 assert(h.painter.start(target(),'raise'));await until(()=>h.commands.length===1);
 h.painter.move(target(29));h.painter.stop();gate.resolve(true);
 await new Promise(r=>setTimeout(r,10));assert(h.commands.length===1&&!h.painter.state.active);
});
Deno.test('release during an outstanding preview prevents every later commit; no stroke is replayed',async()=>{
 const h=await harness(),gate=deferred<void>();h.previewGate(gate);
 assert(h.painter.start(target(),'lower'));await until(()=>h.queries.length===1);h.painter.stop();gate.resolve();
 await new Promise(r=>setTimeout(r,10));assert(h.commands.length===0&&!h.painter.state.active);
});
Deno.test('role, epoch and expired quote changes fence a captured paint preview before commit',async()=>{
 for(const change of ['role','epoch','expiry'] as const){const h=await harness(),gate=deferred<void>();h.previewGate(gate);
  assert(h.painter.start(target(),'raise'));await until(()=>h.queries.length===1);
  if(change==='role')h.state.role='observer';else if(change==='epoch')h.state.read!.worldEpoch='99';else h.state.read!.tick=String(BigInt(h.state.read!.tick)+721n);
  gate.resolve();await until(()=>!h.painter.state.active);assert(h.commands.length===0);h.painter.stop();
 }
});
Deno.test('reverse target reverses paint and an ambiguous outcome stops without resubmission',async()=>{
 const h=await harness(),gate=deferred<boolean>();h.sendGate(gate);
 assert(h.painter.start({...target(),reverse:true},'raise'));await until(()=>h.commands.length===1);
 assert(h.commands[0].kind==='editCorner'&&h.commands[0].query.action==='lower');h.state.feedback='unresolved';gate.resolve(false);
 await until(()=>!h.painter.state.active);await new Promise(r=>setTimeout(r,10));assert(h.commands.length===1&&!h.painter.start(target(),'raise'));h.painter.stop();
});

Deno.test('mixed-world painting uses infrastructure revision and revalidates across unrelated accessory edits',async()=>{
 const h=await harness();
 h.state.read!.mixed={geometryRevision:'18'} as NonNullable<typeof h.state.read>['mixed'];
 const terrainRevision=h.state.read!.terrain!.geometryRevision;
 try{
  assert(h.painter.start(target(),'raise'));await until(()=>h.commands.length>=2);h.painter.stop();
  assert(h.queries[0].expectedGeometryRevision==='18'&&h.queries[1].expectedGeometryRevision==='19');
  assert(h.state.read!.terrain!.geometryRevision===terrainRevision);
  const gate=deferred<void>();h.previewGate(gate);const count=h.commands.length;
  assert(h.painter.start(target(),'raise'));await until(()=>h.queries.length>count);
  h.state.read!.mixed!.geometryRevision='99';gate.resolve();await until(()=>h.commands.length>count);h.painter.stop();
  assert(h.commands.length>count);
 }finally{h.painter.stop();}
});

Deno.test('selected intersection repeats without screen offsets and accessibility activation edits only once',async()=>{
 const h=await harness();
 const selected={...target(),offsetX:null,offsetY:null};
 try{
  assert(h.painter.start(selected,'raise'));await until(()=>h.commands.length>=3);h.painter.stop();
  assert(h.queries.every(q=>q.position.x===20&&q.position.y===20&&q.offsetX===null&&q.offsetY===null));
  const count=h.commands.length;
  assert(h.painter.start(selected,'lower',false));await until(()=>!h.painter.state.active);
  await new Promise(r=>setTimeout(r,10));assert(h.commands.length===count+1);
 }finally{h.painter.stop();}
});
