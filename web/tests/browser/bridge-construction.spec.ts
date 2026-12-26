import { bundledCatalog } from '../helpers/prepared-content.ts';
import { waitForMapDraw } from './map-picking.ts';
import { assertExact } from './assertions.ts';
import { readFileSync } from 'node:fs';
import { expect,extended,test,type Browser,type Page } from './fixtures.ts';
import { sourcePixelCounts } from './pixel-helpers.ts';
import { closePanel,openPanel,ready,setHeightCut,canonicalState as state,expectTaskDisabled,openTask } from './browser-helpers.ts';
const catalog=bundledCatalog();
const bridge='{874B8BFD-1EF4-4828-9C5A-D0EA1049D28D}';
const compat='protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';

async function save(p:Page){return(await p.request.get('/api/saves/download')).body();}
async function replace(p:Page,bytes:Buffer){const s=await state(p);expect((await p.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:bytes})).ok()).toBe(true);await ready(p,(await p.locator("html").getAttribute("lang"))??"en");}
async function empty(p:Page){
 const s=await state(p),r=await p.request.post('/api/worlds/empty/preview',{data:{name:'Bridge workflow',dimensions:{h:30,v:42,z:6},waterLevel:1,epoch:s.worldEpoch,revision:s.revision}});expect(r.ok()).toBe(true);
 const c=await r.json();expect((await p.request.post('/api/worlds/empty/commit',{data:{id:c.id,requestHash:c.requestHash,candidateHash:c.candidateHash,epoch:s.worldEpoch,revision:s.revision}})).ok()).toBe(true);
 await expect(p.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','terrain-state-1');await ready(p);
}
async function target(p:Page,from=[30,27],to=[34,27],z=3,ja=false){
 for(const [name,value] of [[ja?'始点 X':'Start X',from[0]],[ja?'始点 Y':'Start Y',from[1]],[ja?'終点 X':'End X',to[0]],[ja?'終点 Y':'End Y',to[1]],[ja?'線路の高さ':'Track level',z]] as const)await p.getByLabel(name,{exact:true}).fill(String(value));
 await p.getByRole('button',{name:ja?'経路をプレビュー':'Preview route',exact:true}).click();
}
async function confirm(p:Page,ja=false,normal=false){await p.getByRole('button',{name:normal?'Confirm track change':ja?'鉄橋の変更を確定':'Confirm bridge change',exact:true}).click();await expect(p.getByTestId('rail-route')).toHaveCount(0);await expect(p.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');}
async function cut(p:Page,z:number){await setHeightCut(p,z);await expect(p.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-cut',String(z));}
async function click(p:Page,x:number,y:number,z:number,how:'click'|'move'|'tap'='click'){
 const q=await p.locator('canvas.world-canvas').evaluate((el,a)=>{const c=el as HTMLCanvasElement,r=c.getBoundingClientRect(),[cx,cy]=c.dataset.camera!.split(',').map(Number),zoom=Number(c.dataset.zoom);return{x:r.x+r.width/2+(16*(a.x+a.y-20)+16-cx)*zoom,y:r.y+r.height/2+(8*(-a.x+a.y+20)-16*a.z+8-cy)*zoom};},{x,y,z});
 if(how==='tap')await p.touchscreen.tap(q.x,q.y);else if(how==='move')await p.mouse.move(q.x,q.y);else await p.mouse.click(q.x,q.y);
}
const pixels=(p:Page,voxels:any[])=>sourcePixelCounts(p,catalog,voxels,'rail');

test('all four bridge directions retain exact source art, alternating piers, actual costs and save reopen remove',async({page})=>{
 test.setTimeout(90_000);
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  for(const [x,y,variants] of [[30,23,[3,4,4,4,5]],[34,27,[2,1,1,1,0]],[30,31,[5,4,4,4,3]],[26,27,[0,1,1,1,2]]] as const){
   await empty(page);await openTask(page,'bridge');const before=await save(page);
   await target(page,[30,27],[x,y]);await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByTestId('rail-cost')).toContainText('90,000,000');
   await assertExact(await save(page),before,"await save(page)");
   await confirm(page);const s=await state(page),rails=s.mixed.voxels.filter((v:any)=>v.traffic?.rail),piers=s.mixed.voxels.filter((v:any)=>v.kind==='pier');
   const dx=Math.sign(x-30),dy=Math.sign(y-27);expect(Array.from({length:5},(_,i)=>rails.find((v:any)=>v.position.x===30+i*dx&&v.position.y===27+i*dy).traffic.rail.variant)).toEqual(variants);
   expect(piers).toHaveLength(6);expect(rails.every((v:any)=>v.traffic.rail.definition.recipeId===bridge)).toBe(true);
   expect((await pixels(page,rails)).every(n=>n>10)).toBe(true);expect((await pixels(page,piers)).some(n=>n>10)).toBe(true);

   if(extended()||x===30&&y===23){
    const captured=await save(page);await replace(page,captured);await assertExact(await save(page),captured,"await save(page)");
    await cut(page,2);
    expect((await pixels(page,(await state(page)).mixed.voxels.filter((v:any)=>v.kind==='pier'))).some(n=>n>10)).toBe(true);
    await cut(page,5);await openTask(page,'bridge');await page.getByLabel('Track action',{exact:true}).selectOption('remove');await target(page,[30,27],[x,y]);
    await expect(page.getByTestId('rail-cost')).toContainText('30,000,000');await expect(page.locator('.rail-losses li')).toHaveCount(6);await confirm(page);
    expect((await state(page)).mixed.voxels).toHaveLength(0);expect((await state(page)).mixed.journalCursor).toBe('2');
   }
  }
 }finally{await replace(page,original);}
});

test('map short-span cancel and snapped long span synchronize with a peer and preserve the live canvas',async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page),ctx=await browser.newContext(),peer=await ctx.newPage();
 try{
  await empty(page);await peer.goto('/');await ready(peer);await openTask(page,'bridge');
  const canvas=page.locator('canvas.world-canvas');const before=await save(page);
  // AbstractLineController.onMouseMove: the span follows the pointer from A, and the B click builds it.
  await click(page,30,27,1);await click(page,31,27,1,'move');await expect(page.getByTestId('rail-status')).toContainText('route is legal');await expect(page.getByTestId('rail-cost')).toContainText('12,000,000');
  await assertExact(await save(page),before,"await save(page)");
  await click(page,31,27,1);await expect.poll(async()=>(await state(page)).mixed?.voxels.filter((v:any)=>v.traffic?.rail).length).toBe(2);await assertExact((await state(page)).mixed.voxels.filter((v:any)=>v.traffic?.rail).map((v:any)=>v.traffic.rail.variant),[2,0],"(await state(page)).mixed.voxels.filter((v:any)=>v.traffic?.rail).map((v:any)=>v.traffic.rail.variant)");
  const shortSave=await save(page);await replace(page,shortSave);await assertExact(await save(page),shortSave,"await save(page)");
  await openTask(page,'bridge');await page.getByLabel('Track action',{exact:true}).selectOption('remove');await target(page,[30,27],[31,27],1);await expect(page.getByTestId('rail-cost')).toContainText('4,000,000');await confirm(page);
  await page.getByLabel('Track action',{exact:true}).selectOption('lay');await canvas.evaluate(el=>(el as any).__bridgeIdentity=true);
  await target(page,[30,27],[34,29],3);await expect(page.getByTestId('rail-route')).toContainText('30, 27, 3 → 34, 27, 3');await confirm(page);
  await expect(peer.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','mixed-railway-1');await assertExact(await state(peer),await state(page),"await state(peer)");expect(await canvas.evaluate(el=>(el as any).__bridgeIdentity)).toBe(true);
  await target(page,[30,27],[34,29],3);await expect(page.getByTestId('rail-cost')).toContainText('90,000,000');await confirm(page);expect((await state(page)).mixed.journalCursor).toBe('4');
 }finally{await replace(page,original);await ctx.close();}
});

test('existing straight segments survive bridge construction, wrong axis rejects and blocked lower supports are omitted',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);await page.getByRole('button',{name:'Track',exact:true}).click();await target(page,[30,27],[32,27],1);await confirm(page,false,true);
  const existing=(await state(page)).mixed.voxels.filter((v:any)=>v.traffic?.rail);
  await openTask(page,'bridge');await target(page,[29,27],[34,27],1);await expect(page.getByTestId('rail-cost')).toContainText('36,000,000');await confirm(page);
  let s=await state(page);expect(existing.every((v:any)=>s.mixed.voxels.some((n:any)=>JSON.stringify(v)===JSON.stringify(n)))).toBe(true);
  await assertExact(s.mixed.voxels.filter((v:any)=>v.traffic?.rail?.definition.recipeId===bridge).map((v:any)=>[v.position.x,v.traffic.rail.variant]).sort((a:any,b:any)=>a[0]-b[0]),[[29,2],[33,2],[34,0]],"s.mixed.voxels.filter((v:any)=>v.traffic?.rail?.definition.recipeId===bridge).map((v:any)=>[v.position.x,");
  const before=await save(page);await target(page,[30,26],[30,28],1);await expect(page.getByTestId('rail-status')).not.toContainText('route is legal');await assertExact(await save(page),before,"await save(page)");
  await target(page,[29,27],[34,27],3);await expect(page.getByTestId('rail-cost')).toContainText('108,000,000');await expect(page.getByTestId('rail-cost')).toContainText('New piers: 0');await confirm(page);
  s=await state(page);expect(s.mixed.voxels.filter((v:any)=>v.kind==='pier')).toHaveLength(0);

 }finally{await replace(page,original);}
});

test('Japanese narrow DPR2 bridge task retains costs, keyboard shortcut, cancel and exact reopen',async({browser})=>{
 const ctx=await browser.newContext({viewport:{width:430,height:920},deviceScaleFactor:2}),page=await ctx.newPage();await page.goto('/');await ready(page);const original=await save(page);
 try{
  await empty(page);await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await closePanel(page);
  await page.locator('canvas.world-canvas').focus();await page.keyboard.press('b');await expect(page.getByRole('heading',{name:'鉄橋',exact:true})).toBeVisible();
  await target(page,[30,27],[34,29],3,true);await expect(page.getByTestId('rail-cost')).toContainText('90,000,000');await expect(page.getByRole('button',{name:'鉄橋の変更を確定',exact:true})).toBeInViewport();
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);
  await expect(page.locator('.tool-card button.primary')).toHaveCount(1);
  await expect(page.getByRole('button',{name:'鉄橋の変更を確定',exact:true})).toHaveClass('primary');
  await page.getByLabel('始点 X',{exact:true}).focus();await page.keyboard.press('Enter');
  await expect(page.getByTestId('rail-route')).toHaveCount(0);await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  const captured=await save(page);await replace(page,captured);await assertExact(await save(page),captured,"await save(page)");
 }finally{await replace(page,original);await ctx.close();}
});

async function wire(browser:Browser,q:any,secret?:string,duplicate=false){
 const p=await browser.newPage();let finish!:(m:any)=>void;const receipt=new Promise<any>(r=>finish=r);
 try{
  if(secret)expect((await p.request.post('/api/access',{data:{secret}})).ok()).toBe(true);
 // transport-test: Hold and duplicate construction receipts to test replay behavior.
  await p.routeWebSocket('**/api/session?*',route=>{const server=route.connectToServer();let sent=false,replayed=false;
   const c=JSON.stringify({type:'command',requestId:'bridge-receipt',expectedWorldEpoch:q.expectedWorldEpoch,payload:{kind:'editRailway',query:q}});
   // Commands before the client acknowledges its state are refused as `synchronizing`.
   route.onMessage(message=>{server.send(message);const m=JSON.parse(String(message));
    if(sent||m.type!=='stateApplied'||m.worldEpoch!==q.expectedWorldEpoch)return;
    sent=true;server.send(c);
   });
   server.onMessage(message=>{const m=JSON.parse(String(message));route.send(message);
    // A duplicate replays after the first receipt and must be answered from it.
    if(m.type==='accepted'&&duplicate&&!replayed){replayed=true;server.send(c);return;}
    if(m.type==='rejected'||m.type==='accepted')finish(m);
   });
  });await p.goto('/');await ready(p);
  if(secret)await expectTaskDisabled(p,'bridge');
  return await receipt;
 }finally{await p.close();}
}

test('late bridge previews cannot replace edited drafts, Observer commits reject and duplicate receipts book once',async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page);let release=()=>{};
 try{
  await empty(page);await openTask(page,'bridge');
  let delayed=false;const held=new Promise<void>(resolve=>release=resolve);
  await page.route('**/api/railway/preview?*',async route=>{const response=await route.fetch();if(!delayed){delayed=true;await held;}await route.fulfill({response});});
  await target(page);await expect.poll(()=>delayed).toBe(true);await page.getByLabel('End X',{exact:true}).fill('35');release();await page.unrouteAll({behavior:'wait'});await waitForMapDraw(page);await expect(page.getByRole('button',{name:'Confirm bridge change',exact:true})).toBeDisabled();
  await target(page);const s=await state(page),q={expectedWorldEpoch:s.worldEpoch,expectedGeometryRevision:s.terrain.geometryRevision,expectedContentVersion:s.contentVersion,from:{x:30,y:27,z:3},to:{x:34,y:27,z:3},action:'lay',routing:'closest',infrastructure:'bridge'};
  const before=await save(page);expect((await wire(browser,q,'observer-test')).code).toBe('notAuthorized');await assertExact(await save(page),before,"await save(page)");
  {const r=await wire(browser,q,undefined,true);expect(r.type,JSON.stringify(r)).toBe('accepted');}await expect(page.getByTestId('rail-status')).toContainText('changed');expect((await state(page)).mixed.journalCursor).toBe('1');
  expect((await wire(browser,q)).code).toBe('staleRevision');
 }finally{release();await replace(page,original);}
});
