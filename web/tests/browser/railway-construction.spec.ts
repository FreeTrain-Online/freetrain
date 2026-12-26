import { waitForMapDraw } from './map-picking.ts';
import { assertExact } from './assertions.ts';
import { createHash } from 'node:crypto';
import type { StateChunk } from '../../src/generated/contracts.ts';
import { expect,test,type Browser,type Page } from './fixtures.ts';
import { closePanel,confirmRemoval,openPanel,previewRemovalLine,ready,setHeightCut,canonicalState as state } from './browser-helpers.ts';
const compat='protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
async function save(page:Page){return (await page.request.get('/api/saves/download')).body();}
async function replace(page:Page,bytes:Buffer){const s=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:bytes})).ok()).toBe(true);}
async function empty(page:Page,locale='en'){
 const s=await state(page);const response=await page.request.post('/api/worlds/empty/preview',{data:{name:'Playable railway',dimensions:{h:30,v:42,z:6},waterLevel:1,epoch:s.worldEpoch,revision:s.revision}});expect(response.ok()).toBe(true);
 const c=await response.json();expect((await page.request.post('/api/worlds/empty/commit',{data:{id:c.id,requestHash:c.requestHash,candidateHash:c.candidateHash,epoch:s.worldEpoch,revision:s.revision}})).ok()).toBe(true);
 await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','terrain-state-1');await ready(page,locale);
}
async function target(page:Page,from=[30,27],to=[34,27],level=1,ja=false){
 for(const [name,value] of [[ja?'始点 X':'Start X',from[0]],[ja?'始点 Y':'Start Y',from[1]],[ja?'終点 X':'End X',to[0]],[ja?'終点 Y':'End Y',to[1]],[ja?'線路の高さ':'Track level',level]] as const)await page.getByLabel(name,{exact:true}).fill(String(value));
 await page.getByRole('button',{name:ja?'経路をプレビュー':'Preview route',exact:true}).click();
 await expect(page.getByTestId('rail-status')).toContainText(ja?'施工可能':'route is legal');
}
async function confirm(page:Page,ja=false){await page.getByRole('button',{name:ja?'線路の変更を確定':'Confirm track change',exact:true}).click();await expect(page.getByTestId('rail-route')).toHaveCount(0);await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');await expect(page.getByRole('button',{name:ja?'線路の変更を確定':'Confirm track change',exact:true})).toBeDisabled();}
async function click(page:Page,x:number,y:number,z=1,mode:'click'|'hover'|'shift'|'preview'='click'){
 const p=await page.locator('canvas.world-canvas').evaluate((el,a)=>{const c=el as HTMLCanvasElement,r=c.getBoundingClientRect(),[cx,cy]=c.dataset.camera!.split(',').map(Number),zoom=Number(c.dataset.zoom);return {x:r.x+r.width/2+(16*(a.x+a.y-20)+16-cx)*zoom,y:r.y+r.height/2+(8*(-a.x+a.y+20)-16*a.z+8-cy)*zoom};},{x,y,z});
 if(mode==='preview'){await page.mouse.move(p.x,p.y);await page.getByRole('button',{name:'Preview route',exact:true}).click();await page.locator('canvas.world-canvas').focus();}
 else if(mode==='hover')await page.mouse.move(p.x,p.y);
 else{if(mode==='shift')await page.keyboard.down('Shift');await page.mouse.click(p.x,p.y);if(mode==='shift')await page.keyboard.up('Shift');}
}

test('hover previews and Shift-click nodes build one continuous route without preview mutations',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);const bytes=await save(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();
  await click(page,30,27);
  await click(page,32,27,1,'hover');
  await expect(page.getByTestId('rail-status')).toContainText('route is legal');
  await expect(page.getByTestId('rail-route')).toContainText('30, 27, 1 → 32, 27, 1');
  await expect(page.getByRole('button',{name:'Confirm track change',exact:true})).toBeDisabled();
  await click(page,34,27,1,'hover');
  await expect(page.getByTestId('rail-route')).toContainText('30, 27, 1 → 34, 27, 1');
  await assertExact(await save(page),bytes,"await save(page)");
  await click(page,32,29,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('2/10');
  await click(page,36,29,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('3/10');
  const response=page.waitForResponse(r=>r.url().includes('/api/railway/preview')&&r.request().postDataJSON().to.x===38);
  await click(page,38,27,1,'hover');
  const preview=await (await response).json();
  expect(preview.query.via).toEqual([{x:32,y:29,z:1},{x:36,y:29,z:1}]);
  const expected=[[30,27],[31,28],[32,29],[33,29],[34,29],[35,29],[36,29],[37,28],[38,27]];
  expect(preview.cells.map((c:any)=>[c.position.x,c.position.y])).toEqual(expected);
  await expect(page.getByTestId('rail-status')).toContainText('route is legal');
  await assertExact(await save(page),bytes,"await save(page)");
  await click(page,38,27);
  await expect(page.getByTestId('rail-route')).toHaveCount(0);
  await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  const built=await state(page);
  await assertExact(built.mixed.voxels.filter((v:any)=>v.traffic?.rail).map((v:any)=>[v.position.x,v.position.y]).sort(),[...expected].sort(),"built.mixed.voxels.filter((v:any)=>v.traffic?.rail).map((v:any)=>[v.position.x,v.position.y]).sort()");
  expect(built.mixed.journalCursor).toBe('1');
  await click(page,30,30);await click(page,32,30,1,'shift');await page.keyboard.press('Escape');
  await expect(page.getByTestId('rail-nodes')).toContainText('0/10');
 }finally{await replace(page,original);}
});

test('a plain endpoint click builds exactly once and never builds an illegal endpoint or an old hover route',async({page})=>{
 let commands=0;
 // transport-test: Inspect command identity and inject close/replay/stale transport behavior.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();
  route.onMessage(message=>{if(JSON.parse(String(message)).payload?.kind==='editRailway')commands++;server.send(message);});
 });
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);const bytes=await save(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();
  await click(page,30,27);await click(page,34,27,1,'hover');
  await expect(page.getByTestId('rail-status')).toContainText('route is legal');
  await click(page,30,27);
  await expect(page.getByTestId('rail-status')).toHaveText('Choose two different points.');
  expect(commands).toBe(0);await assertExact(await save(page),bytes,"await save(page)");
  await click(page,32,27);
  await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  const built=await state(page);
  await assertExact(built.mixed.voxels.filter((v:any)=>v.traffic?.rail).map((v:any)=>v.position.x).sort(),[30,31,32],"built.mixed.voxels.filter((v:any)=>v.traffic?.rail).map((v:any)=>v.position.x).sort()");
  await page.keyboard.press('Enter');
  expect(commands).toBe(1);
  await expect(page.getByTestId('rail-nodes')).toContainText('0/10');
 }finally{await replace(page,original);}
});

for(const closeMode of ['click','shift'] as const)
test(`a final ${closeMode==='shift'?'Shift':'plain'} click on the initial node builds a complete closed loop`,async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);const bytes=await save(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();
  await click(page,30,27);
  const nodes=[[32,27],[34,25],[34,23],[32,21],[30,21],[28,23],[28,25]];
  for(const [x,y] of nodes)await click(page,x,y,1,'shift');
  const response=page.waitForResponse(r=>r.url().includes('/api/railway/preview')&&r.request().postDataJSON().to.x===30&&r.request().postDataJSON().to.y===27);
  await click(page,30,27,1,'hover');
  const preview=await (await response).json();expect(preview.legal).toBe(true);expect(preview.cells).toHaveLength(16);
  expect(new Set(preview.cells.map((c:any)=>`${c.position.x},${c.position.y}`)).size).toBe(16);
  expect(preview.cost).toBe('96000000');
  await assertExact(await save(page),bytes,"await save(page)");
  await click(page,30,27,1,closeMode);
  await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  const built=await state(page),rails=built.mixed.voxels.filter((v:any)=>v.traffic?.rail);
  expect(rails.map((v:any)=>v.position).sort((a:any,b:any)=>a.x-b.x||a.y-b.y)).toEqual(preview.cells.map((c:any)=>c.position).sort((a:any,b:any)=>a.x-b.x||a.y-b.y));
  expect(built.mixed.journalCursor).toBe('1');
  await expect(page.getByTestId('rail-nodes')).toContainText('0/10');
 }finally{await replace(page,original);}
});

test('illegal topology draws red nodes and segments even without server route cells, then recovers',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 const colors=async(samples:{x:number;y:number;offset?:number;color:number[]}[])=>page.locator('canvas.world-canvas').evaluate((el,samples)=>{
  const canvas=el as HTMLCanvasElement,r=canvas.getBoundingClientRect(),[cx,cy]=canvas.dataset.camera!.split(',').map(Number),zoom=Number(canvas.dataset.zoom),dpr=canvas.width/r.width;
  return samples.map(p=>{
   const x=(r.width/2+(16*(p.x+p.y-20)+16-cx)*zoom+(p.offset??0))*dpr;
   const y=(r.height/2+(8*(-p.x+p.y+20)-16+8-cy)*zoom)*dpr;
   const pixels=canvas.getContext('2d')!.getImageData(Math.round(x)-2,Math.round(y)-2,5,5).data;
   for(let i=0;i<pixels.length;i+=4)if(p.color.every((v,j)=>pixels[i+j]===v))return true;
   return false;
  });
 },samples);
 try{
  await empty(page);const bytes=await save(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();
  await click(page,30,27);await click(page,34,27,1,'shift');
  const response=page.waitForResponse(r=>r.url().includes('/api/railway/preview')&&r.request().postDataJSON().to.y===23);
  await click(page,34,23,1,'hover');
  const rejected=await (await response).json();expect(rejected.legal).toBe(false);expect(rejected.cells).toEqual([]);
  await expect.poll(()=>colors([{x:34,y:23,offset:10,color:[176,0,32]},{x:34,y:25,color:[176,0,32]}])).toEqual([true,true]);
  await click(page,38,23,1,'hover');
  await expect(page.getByTestId('rail-status')).toContainText('route is legal');
  await expect.poll(()=>colors([{x:34,y:27,offset:10,color:[18,110,121]},{x:36,y:25,color:[8,126,99]}])).toEqual([true,true]);
  await assertExact(await save(page),bytes,"await save(page)");
 }finally{await replace(page,original);}
});

test('Shift-click removes other nodes while preserving the start node',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);const bytes=await save(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();
  await click(page,30,27);await click(page,32,29,1,'shift');await click(page,36,29,1,'preview');
  await expect(page.getByTestId('rail-nodes')).toContainText('3/10');
  const response=page.waitForResponse(r=>r.url().includes('/api/railway/preview')&&r.request().postDataJSON().to.x===36&&!r.request().postDataJSON().via?.length);
  await click(page,32,29,1,'shift');
  const preview=await (await response).json();
  expect(preview.query.via??[]).toEqual([]);
  await expect(page.getByTestId('rail-nodes')).toContainText('2/10');
  await expect(page.getByRole('button',{name:'Confirm track change',exact:true})).toBeEnabled();
  // Removing the endpoint resumes pointer preview from the remaining start.
  await click(page,36,29,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('1/10');
  await expect(page.getByRole('button',{name:'Confirm track change',exact:true})).toBeDisabled();
  await click(page,32,29,1,'shift');await click(page,36,29,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('3/10');
  // Removing the last intermediate node leaves the earlier nodes in order.
  await click(page,36,29,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('2/10');
  await expect(page.getByTestId('rail-route')).toContainText('30, 27, 1 → 32, 29, 1');
  await click(page,30,27,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('3/10');
  await expect(page.getByLabel('Start X',{exact:true})).toHaveValue('30');
  await expect(page.getByLabel('Start Y',{exact:true})).toHaveValue('27');
  await expect(page.getByTestId('rail-route')).toContainText('30, 27, 1 → 30, 27, 1');
  await page.getByRole('button',{name:'Cancel preview',exact:true}).click();
  await click(page,30,27);await click(page,30,27,1,'shift');
  await expect(page.getByTestId('rail-nodes')).toContainText('1/10');
  await expect(page.getByLabel('Start X',{exact:true})).toHaveValue('30');
  await expect(page.getByTestId('rail-route')).toHaveCount(0);
  await assertExact(await save(page),bytes,"await save(page)");
 }finally{await replace(page,original);}
});

for (const focus of ['map', 'preview button', 'preview form']) {
 test(`Return confirms track changes from the ${focus} without replaying the command`, async ({page}) => {
  let commands=0;
 // transport-test: Inspect command identity and inject close/replay/stale transport behavior.
  await page.routeWebSocket('**/api/session?*',route=>{
   const server=route.connectToServer();
   route.onMessage(message=>{if(JSON.parse(String(message)).payload?.kind==='editRailway')commands++;server.send(message);});
  });
  await page.goto('/');await ready(page);const original=await save(page);
  try {
   await empty(page);await page.getByRole('button',{name:'Track',exact:true}).click();
   const canvas=page.locator('canvas.world-canvas'),primary=page.getByRole('button',{name:'Confirm track change',exact:true});
   if(focus==='map') {
    await click(page,30,27);await click(page,34,27,1,'preview');await expect(canvas).toBeFocused();
   } else {
    await target(page);
    if(focus==='preview button')await page.getByRole('button',{name:'Preview route',exact:true}).focus();
    else await expect(page.locator('body')).toBeFocused();
   }
   await expect(primary).toBeEnabled();const before=await save(page);
   await page.keyboard.press('Shift+Enter');
   await page.evaluate(()=>document.activeElement?.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true})));
   await assertExact(await save(page),before,"await save(page)");expect(commands).toBe(0);
   await page.keyboard.press('Enter');
   await expect(page.getByTestId('rail-route')).toHaveCount(0);
   await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
   await expect(primary).toBeDisabled();
   expect((await state(page)).mixed.voxels).toHaveLength(5);
   await canvas.focus();await page.keyboard.press('Enter');
   expect(commands).toBe(1);
  } finally {await replace(page,original);}
 });
}

async function wireCommand(browser:Browser,q:any,secret?:string,duplicate=false){
 const page=await browser.newPage();let finish!:(message:any)=>void;
 const receipt=new Promise<any>(resolve=>finish=resolve);
 try{
  if(secret)expect((await page.request.post('/api/access',{data:{secret}})).ok()).toBe(true);
 // transport-test: Inspect command identity and inject close/replay/stale transport behavior.
  await page.routeWebSocket('**/api/session?*',route=>{
   const server=route.connectToServer();let sent=false,replayed=false;
   const command=JSON.stringify({type:'command',requestId:'railway-receipt',expectedWorldEpoch:q.expectedWorldEpoch,payload:{kind:'editRailway',query:q}});
   route.onMessage(message=>{
    server.send(message);
    const m=JSON.parse(String(message));
    if(sent||m.type!=='stateApplied'||m.worldEpoch!==q.expectedWorldEpoch)return;
    sent=true;server.send(command);
   });
   server.onMessage(message=>{
    const m=JSON.parse(String(message));route.send(message);
    if(m.requestId!=='railway-receipt')return;
    if(m.type==='accepted'&&duplicate&&!replayed){replayed=true;server.send(command);return;}
    if(m.type==='rejected'||m.type==='accepted')finish(m);
   });
  });
  await page.goto('/');await ready(page);
  if(secret){await expect(page.getByRole('button',{name:'Track',exact:true})).toBeDisabled();expect((await page.request.post('/api/railway/preview?'+compat,{data:q})).ok()).toBe(true);}
  return await receipt;
 }finally{await page.close();}
}

test('first track confirmation keeps the live world visible during a delayed railway promotion',async({page})=>{
 let delay=false,release=()=>{};
 // transport-test: Inspect command identity and inject close/replay/stale transport behavior.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer(),parts:Buffer[]=[],held:(string|Buffer)[]=[];
  let waiting=false;
  release=()=>{delay=false;waiting=false;for(const message of held.splice(0))route.send(message);};
  server.onMessage(message=>{
   if(waiting){held.push(message);return;}
   const m=JSON.parse(String(message));
   if(delay&&(m.type==='stateChunk'||m.type==='snapshot')){
    const chunk=m.type==='stateChunk'?m as StateChunk:{type:'stateChunk',transferId:'a'.repeat(32),worldEpoch:m.worldEpoch,revision:m.revision};
    if(m.type==='stateChunk'){
     parts[m.index]=Buffer.from(m.data,'base64');
     if(parts.filter(Boolean).length!==m.count)return;
    }else parts.push(Buffer.from(JSON.stringify({message:m,packedTerrain:null})));
    // Pad the real payload to force multiple valid chunks even on a tiny map.
    const bytes=Buffer.concat([...parts,Buffer.alloc(48*1024,32)]),size=48*1024;
    const sha256=createHash('sha256').update(bytes).digest('hex');
    for(let offset=0,index=0;offset<bytes.length;offset+=size,index++){
     const next=JSON.stringify({...chunk,index,count:Math.ceil(bytes.length/size),totalBytes:bytes.length,sha256,data:bytes.subarray(offset,offset+size).toString('base64')});
     if(index===0)route.send(next);else held.push(next);
    }
    waiting=true;return;
   }
   route.send(message);
  });
  route.onMessage(message=>server.send(message));
 });
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);
  const canvas=page.locator('canvas.world-canvas'),epoch=await canvas.getAttribute('data-world-epoch'),camera=await canvas.getAttribute('data-camera');
  await page.getByRole('button',{name:'Track',exact:true}).click();await target(page);
  delay=true;await page.getByRole('button',{name:'Confirm track change',exact:true}).click();
  await expect(page.getByTestId('connection')).toHaveText('Connecting…');
  await expect(canvas).toHaveAttribute('data-scene','live');
  await expect(canvas).toHaveAttribute('data-world-epoch',epoch!);
  await expect(page.locator('.app-shell')).not.toHaveClass(/gated/);
  await expect(page.getByRole('button',{name:'Track',exact:true})).toHaveAttribute('aria-pressed','true');
  await expect(page.getByRole('button',{name:'Confirm track change',exact:true})).toBeDisabled();
  await expect(page.locator('.transport button').first()).toBeDisabled();
  release();
  await expect(canvas).toHaveAttribute('data-ruleset','mixed-railway-1');await ready(page);
  await expect(canvas).toHaveAttribute('data-refinement','ready');
  await expect(canvas).toHaveAttribute('data-camera',camera!);
  await expect(canvas).toHaveAttribute('data-world-epoch',epoch!);
  await expect(page.getByRole('button',{name:'Track',exact:true})).toHaveAttribute('aria-pressed','true');
 }finally{release();await replace(page,original);}
});

test('two map points preview/cancel/build, attach, branch and remove in two peers without replacing canvas, camera or shared time', { tag: '@smoke' }, async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page);const context=await browser.newContext(),peer=await context.newPage();
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 try{
  await empty(page);await peer.goto('/');await ready(peer);const before=await state(page),bytes=await save(page),canvas=page.locator('canvas.world-canvas');
  await canvas.evaluate(el=>el.dataset.instance='track-canvas');const camera=await canvas.getAttribute('data-camera'),zoom=await canvas.getAttribute('data-zoom');
  let bootstrap=0;page.on('request',r=>{if(r.url().includes('/api/bootstrap'))bootstrap++;});
  await page.getByRole('button',{name:'Track',exact:true}).click();await click(page,30,27);await expect(page.getByLabel('Start X',{exact:true})).toHaveValue('30');
  await click(page,34,27,1,'preview');await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByTestId('rail-cost')).toContainText('30,000,000');
  await assertExact(await save(page),bytes,"await save(page)");
  await page.getByRole('button',{name:'Cancel preview',exact:true}).click();await assertExact(await save(page),bytes,"await save(page)");
  await target(page);await confirm(page);await expect(canvas).toHaveAttribute('data-ruleset','mixed-railway-1');await expect(peer.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','mixed-railway-1');await ready(peer);
  const built=await state(page);expect(built.mixed.voxels).toHaveLength(5);await assertExact(await state(peer),built,"await state(peer)");expect(built.tick).toBe(before.tick);expect(built.worldEpoch).toBe(before.worldEpoch);await assertExact(built.terrain,before.terrain,"built.terrain");
  await expect(canvas).toHaveAttribute('data-instance','track-canvas');await expect(canvas).toHaveAttribute('data-camera',camera!);await expect(canvas).toHaveAttribute('data-zoom',zoom!);expect(bootstrap).toBe(0);
  await target(page,[34,27],[36,27]);await confirm(page);await target(page,[32,27],[34,29]);await confirm(page);
  await expect.poll(async()=>(await state(peer)).mixed.voxels.find((v:any)=>v.position.x===32&&v.position.y===27).traffic.rail.pattern).toBe(23);
  const builtBytes=await save(page);await replace(page,builtBytes);await ready(page);await previewRemovalLine(page,[34,27],[36,27]);await confirmRemoval(page);
  await expect.poll(async()=>(await state(peer)).mixed.voxels.some((v:any)=>v.position.x===36&&v.position.y===27)).toBe(false);
  expect((await state(page)).tick).toBe(before.tick);expect(errors).toEqual([]);
 }finally{await replace(page,original);await context.close();}
});

test('automatic map picking builds visible surface track above level one and reuses elevated rail height',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);
  const authored=JSON.parse((await save(page)).toString());authored.packedTerrain.cells=Buffer.alloc(30*42,0x44).toString('base64');authored.packedTerrain.geometryRevision='1';authored.revision='1';
  // One high-ground start permits a legal elevated extension to lower ground.
  const cells=Buffer.from(authored.packedTerrain.cells,'base64');for(const x of [33,34])cells[(27-(x-20))*30+Math.floor((x-20+27)/2)]=0x42;authored.packedTerrain.cells=cells.toString('base64');
  await replace(page,Buffer.from(JSON.stringify(authored)));await ready(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();await expect(page.getByLabel('Auto-detect start level',{exact:true})).toBeChecked();
  await click(page,30,27,4);await expect(page.getByLabel('Track level',{exact:true})).toHaveValue('4');await expect(page.getByTestId('rail-level-state')).toContainText('Detected level: 4');
  await click(page,32,27,4,'preview');await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByTestId('rail-cost')).toContainText('18,000,000');
  await confirm(page);await expect.poll(async()=>(await state(page)).mixed?.voxels.filter((v:any)=>v.traffic?.rail).length).toBe(3);
  expect((await state(page)).mixed.voxels.filter((v:any)=>v.traffic?.rail).every((v:any)=>v.position.z===4)).toBe(true);
  // This is an actual alpha-mask rail inspector pick after the preview is gone.
  await page.getByRole('button',{name:'Inspect',exact:true}).click();await expect.poll(async()=>{await click(page,31,27,4);const label=page.getByTestId('selected-object');return await label.count()?label.textContent():'';}).toContain('Railway ·');
  await expect(page.getByTestId('selected-object')).toContainText('31, 27, 4');await closePanel(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();
  await click(page,32,27,4);await click(page,34,27,4,'preview');await expect(page.getByTestId('rail-status')).toContainText('route is legal');
  await expect(page.getByTestId('rail-route')).toContainText('32, 27, 4 → 34, 27, 4');await expect(page.getByTestId('rail-cost')).toContainText('New piers: 4');await confirm(page);
  // Confirmation precedes asynchronous art preparation. Wait for the completed
  // visible scene before asking its geometric picker to target the new rail.
  await page.getByRole('button',{name:'Inspect',exact:true}).click();await expect.poll(async()=>{await click(page,34,27,4);const label=page.getByTestId('selected-object');return await label.count()?label.textContent():'';}).toContain('34, 27, 4');
  await closePanel(page);await page.getByRole('button',{name:'Track',exact:true}).click();
  // The next A sits on elevated rail above ground 2, so its rail level wins.
  await click(page,34,27,4);await expect(page.getByLabel('Track level',{exact:true})).toHaveValue('4');await click(page,36,27,4,'preview');await expect(page.getByTestId('rail-status')).toContainText('route is legal');

 }finally{await replace(page,original);}
});

test('automatic coordinate levels, cut-aware picking and explicit manual override retain one flat route height',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);const authored=JSON.parse((await save(page)).toString());authored.packedTerrain.cells=Buffer.alloc(30*42,0x44).toString('base64');authored.packedTerrain.geometryRevision='1';authored.revision='1';
  await replace(page,Buffer.from(JSON.stringify(authored)));await ready(page);await page.getByRole('button',{name:'Track',exact:true}).click();
  for(const [name,value] of [['Start X',30],['Start Y',27]] as const)await page.getByLabel(name,{exact:true}).fill(String(value));
  await page.getByRole('button',{name:'Pick end on map',exact:true}).click();await expect(page.getByLabel('Track level',{exact:true})).toHaveValue('4');await click(page,32,27,4,'preview');
  await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByTestId('rail-route')).toContainText('30, 27, 4 → 32, 27, 4');
  // Changing the start coordinates re-detects its level on the next preview.
  for(const [name,value] of [['Start X',30],['Start Y',28],['End X',32],['End Y',28]] as const)await page.getByLabel(name,{exact:true}).fill(String(value));
  await page.getByRole('button',{name:'Preview route',exact:true}).click();await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByLabel('Track level',{exact:true})).toHaveValue('4');
  await page.getByLabel('Track level',{exact:true}).fill('1');await expect(page.getByLabel('Auto-detect start level',{exact:true})).not.toBeChecked();await page.getByRole('button',{name:'Preview route',exact:true}).click();
  await expect(page.getByTestId('rail-route')).toContainText('30, 28, 1 → 32, 28, 1');await expect(page.getByTestId('rail-level-state')).toContainText('Manual level: 1');
  await page.getByLabel('Auto-detect start level',{exact:true}).check();await page.getByRole('button',{name:'Preview route',exact:true}).click();await expect(page.getByLabel('Track level',{exact:true})).toHaveValue('4');
  // Escape discards the previewed draft so the next click picks a new start (opening the Display panel used to do this).
  await page.locator('canvas.world-canvas').focus();await page.keyboard.press('Escape');await setHeightCut(page,2);await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-cut','2');
  await click(page,30,27,2);await expect(page.getByLabel('Track level',{exact:true})).toHaveValue('2');await click(page,32,27,2,'preview');
  await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByTestId('rail-route')).toContainText('30, 27, 2 → 32, 27, 2');
 }finally{await replace(page,original);}
});

test('late previews, stale correction, Observer rejection and participant receipt deduplication preserve one atomic booking',async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page);const context=await browser.newContext(),peer=await context.newPage();
 let release=()=>{};const held=new Promise<void>(r=>release=r);
 try{
  await empty(page);await page.getByRole('button',{name:'Track',exact:true}).click();let delayed=false;
  await page.route('**/api/railway/preview?*',async route=>{const response=await route.fetch();if(!delayed){delayed=true;await held;}await route.fulfill({response});});
  const first=target(page,[30,27],[34,27]);await expect.poll(()=>delayed).toBe(true);
  await target(page,[30,28],[34,28]);release();await first;await expect(page.getByTestId('rail-route')).toContainText('30, 28, 1 → 34, 28, 1');
  await peer.goto('/');await ready(peer);await peer.getByRole('button',{name:'Track',exact:true}).click();await target(peer,[30,30],[34,30]);await confirm(peer);
  // The first construction promotes terrain to the mixed content profile.
  await expect(page.getByRole('button',{name:'Confirm track change',exact:true})).toBeDisabled();
  await target(page,[30,28],[34,28]);await confirm(page);expect((await state(page)).mixed.journalCursor).toBe('2');
  const current=await state(page),q={expectedWorldEpoch:current.worldEpoch,expectedGeometryRevision:current.mixed.geometryRevision,expectedContentVersion:current.contentVersion,from:{x:30,y:32,z:1},to:{x:34,y:32,z:1},action:'lay',routing:'closest'};
  expect((await wireCommand(browser,q,'observer-test')).code).toBe('notAuthorized');
  // Independent Owner participant: resend one identical request ID twice.
  expect((await wireCommand(browser,q,undefined,true)).type).toBe('accepted');
  expect((await state(page)).mixed.journalCursor).toBe('3');
 }finally{release();await replace(page,original);await context.close();}
});

test('elevated and buried normal routes build, preview exact support losses, save/reopen and remove',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);
  // Authored terrain fixture: one clear cut at ground 3, all other ground 1.
  const authored=JSON.parse((await save(page)).toString()),cells=Buffer.from(authored.packedTerrain.cells,'base64');cells[17*30+18]=0x43;
  authored.packedTerrain.cells=cells.toString('base64');authored.packedTerrain.geometryRevision='1';authored.revision='1';await replace(page,Buffer.from(JSON.stringify(authored)));await ready(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();await target(page,[30,27],[32,27],3);await expect(page.getByTestId('rail-cost')).toContainText('42,000,000');await expect(page.getByTestId('rail-cost')).toContainText('New piers: 4');await confirm(page);
  const elevated=await save(page);await replace(page,elevated);await ready(page);await previewRemovalLine(page,[30,27],[32,27],3);await expect(page.locator('.remove-task .rail-losses li')).toHaveCount(7);await confirmRemoval(page);
  await page.getByRole('button',{name:'Track',exact:true}).click();await target(page,[30,29],[32,29],0);await expect(page.getByTestId('rail-cost')).toContainText('36,000,000');await confirm(page);
  const buried=await save(page);await replace(page,buried);await ready(page);await setHeightCut(page,0);await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-cut','0');
  await previewRemovalLine(page,[30,29],[32,29],0);await confirmRemoval(page);expect((await state(page)).mixed.voxels).toHaveLength(0);
 }finally{await replace(page,original);}
});

test('Japanese narrow DPR2 keyboard controls keep the canvas and shared clock, cancel on Escape and survive reopen',async({browser})=>{
 const context=await browser.newContext({viewport:{width:390,height:844},deviceScaleFactor:2,locale:'ja-JP'}),page=await context.newPage();await page.goto('/');await ready(page,'ja');const original=await save(page);
 try{
  await empty(page,'ja');const before=await state(page);await page.getByRole('button',{name:'線路',exact:true}).focus();await page.keyboard.press('Enter');await waitForMapDraw(page);
  const camera=await page.locator('canvas.world-canvas').getAttribute('data-camera');await page.getByRole('button',{name:'線路',exact:true}).click();await page.getByRole('button',{name:'線路',exact:true}).click();await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-camera',camera!);
  await target(page,[30,27],[34,27],1,true);await page.getByLabel('始点の高さを自動検出',{exact:true}).check();await page.getByRole('button',{name:'経路をプレビュー',exact:true}).click();await expect(page.getByTestId('rail-level-state')).toContainText('検出した高さ: 1');await expect(page.getByTestId('rail-cost')).toBeInViewport();
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);
  await page.keyboard.press('Escape');await expect(page.getByRole('button',{name:'線路の変更を確定',exact:true})).toBeDisabled();
  await target(page,[30,27],[34,27],1,true);await confirm(page,true);expect((await state(page)).tick).toBe(before.tick);
  const bytes=await save(page);await page.reload();await ready(page,'ja');await assertExact(await save(page),bytes,"await save(page)");await openPanel(page,'help','ja');await expect(page.locator('.primary-panel')).toContainText('遠回りの探索は行いません');
 }finally{await replace(page,original);await context.close();}
});

test('a lost construction acknowledgement recovers the committed route without replay or another confirmation',async({page})=>{
 let dropped=false,commands=0;
 // transport-test: Inspect command identity and inject close/replay/stale transport behavior.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();
  route.onMessage(message=>{const m=JSON.parse(String(message));if(m.type==='command'&&m.payload.kind==='editRailway')commands++;server.send(message);});
  server.onMessage(message=>{const m=JSON.parse(String(message));if(m.type==='accepted'&&!dropped){dropped=true;server.close();route.close();return;}route.send(message);});
 });
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);await page.getByRole('button',{name:'Track',exact:true}).click();await target(page);
  await page.getByRole('button',{name:'Confirm track change',exact:true}).click();await expect(page.locator('.command-feedback')).toContainText('unresolved');await ready(page);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','mixed-railway-1');
  expect((await state(page)).mixed.journalCursor).toBe('1');expect(commands).toBe(1);
  // A fresh task still requires recovery from the unresolved outcome.
  if(!await page.getByRole('button',{name:'Preview route',exact:true}).count())await page.getByRole('button',{name:'Track',exact:true}).click();
  await expect(page.getByRole('button',{name:'Confirm track change',exact:true})).toBeDisabled();await expect(page.getByRole('button',{name:'Preview route',exact:true})).toBeDisabled();
 }finally{await replace(page,original);}
});

// Typed X/Y fields, the Pick start/end buttons and Preview are developer aids (src/lib/dev-mode.ts);
// players see the level and preview by picking on the map.
test.describe('player view',()=>{
 test.use({coordinateFields:false});
 test('construction dialogs hide the X/Y fields, pick and preview buttons and still preview on the map',async({page})=>{
  await page.goto('/');await ready(page);const original=await save(page);
  try{
   await empty(page);
   await page.getByRole('button',{name:'Track',exact:true}).click();
   for(const name of ['Start X','Start Y','End X','End Y'])await expect(page.getByLabel(name,{exact:true})).toHaveCount(0);
   await expect(page.getByLabel('Track level',{exact:true})).toBeVisible();
   for(const name of ['Pick start on map','Pick end on map','Preview route'])await expect(page.getByRole('button',{name,exact:true})).toHaveCount(0);
   await click(page,30,27);await expect(page.getByTestId('rail-level-state')).toContainText('Detected level: 1');
   await click(page,34,27,1,'hover');await expect(page.getByTestId('rail-route')).toContainText('30, 27, 1 → 34, 27, 1');
   await expect(page.getByTestId('rail-status')).toContainText('route is legal');
   await page.getByRole('button',{name:'Remove',exact:true}).click();
   await expect(page.getByLabel('Voxel X',{exact:true})).toHaveCount(0);
   await expect(page.getByRole('button',{name:'Preview removal',exact:true})).toHaveCount(0);
   await expect(page.getByLabel('Removal level',{exact:true})).toBeVisible();
  }finally{await replace(page,original);}
 });
});
