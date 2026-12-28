import { waitForMapDraw } from './map-picking.ts';
import { assertExact } from './assertions.ts';
import { readFileSync } from 'node:fs';
import { expect,test,type Page } from './fixtures.ts';
import { closePanel,confirmRemoval,openPanel,openTask,previewRemovalLine,ready,setHeightCut,canonicalState as state } from './browser-helpers.ts';
const mixed=readFileSync('../protocol/saves/mixed-v16.json');
const terrain=readFileSync('../protocol/saves/terrain-v16.json');
const save=async(page:Page)=>(await page.request.get('/api/saves/download')).body();
async function replace(page:Page,data:Buffer){const s=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data})).ok()).toBe(true);await ready(page);await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-assets','ready');}
// Touch keeps tap, review and Confirm; a mouse quotes what it hovers and a
// click removes it at once (ExAV RailRoadController.onClick).
test.use({hasTouch:true});
async function click(page:Page,x:number,y:number,how:'click'|'move'|'tap'='click'){
 // Cut and narrow tool layout changes settle on the animation frame; pick
 // against the completed raster and its camera, rather than an earlier frame.
 await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-presentation','ready');
 await waitForMapDraw(page);
 const p=await page.locator('canvas.world-canvas').evaluate((el,p)=>{
  const c=el as HTMLCanvasElement,r=c.getBoundingClientRect(),[cx,cy]=c.dataset.camera!.split(',').map(Number),zoom=Number(c.dataset.zoom);
  return {x:r.x+r.width/2+(p.x-cx)*zoom,y:r.y+r.height/2+(p.y-cy)*zoom};
 },{x,y});if(how==='tap')await page.touchscreen.tap(p.x,p.y);else if(how==='move')await page.mouse.move(p.x,p.y);else await page.mouse.click(p.x,p.y);
}
const confirm=(page:Page,ja=false)=>page.getByRole('button',{name:ja?'撤去を確定':'Confirm removal',exact:true});
const remove=(page:Page,ja=false)=>page.getByRole('button',{name:ja?'撤去':'Remove',exact:true});
async function revealForest(page:Page,ja=false){
 await setHeightCut(page,4);
 await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-cut','4');
}

async function empty(page:Page){
 const s=await state(page),response=await page.request.post('/api/worlds/empty/preview',{data:{name:'Removal lines',dimensions:{h:30,v:42,z:6},waterLevel:1,epoch:s.worldEpoch,revision:s.revision}});
 expect(response.ok()).toBe(true);const c=await response.json();
 expect((await page.request.post('/api/worlds/empty/commit',{data:{id:c.id,requestHash:c.requestHash,candidateHash:c.candidateHash,epoch:s.worldEpoch,revision:s.revision}})).ok()).toBe(true);
 await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','terrain-state-1');await ready(page);
}
async function build(page:Page,tool:'Track'|'Bridge',from:number[],to:number[],level=1){
 // Bridge sits in the Special rails strip group (06330134); openTask opens it in place.
 await openTask(page,tool==='Track'?'build':'bridge');
 // P7-23 added Remove to the Track panel (doc/parity/parity-road-crossings.md); building starts in Lay.
 if(tool==='Track')await expect(page.getByLabel('Track action',{exact:true})).toHaveValue('lay');
 for(const [label,value] of [['Start X',from[0]],['Start Y',from[1]],['End X',to[0]],['End Y',to[1]],['Track level',level]] as const)await page.getByLabel(label,{exact:true}).fill(String(value));
 await page.getByRole('button',{name:'Preview route',exact:true}).click();
 await page.getByRole('button',{name:tool==='Track'?'Confirm track change':'Confirm bridge change',exact:true}).click();await expect(page.getByTestId('rail-route')).toHaveCount(0);
 await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
}

test('Track defaults to Lay and one Remove line previews, cancels and removes tracks plus bridges across a gap in both peers',async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page),peer=await browser.newPage();
 try{
  await empty(page);await build(page,'Track',[30,27],[32,27]);await build(page,'Bridge',[34,27],[36,27]);await build(page,'Track',[30,29],[32,29]);
  await peer.goto('/');await ready(peer);const before=await save(page),read=await state(page);
  await previewRemovalLine(page,[30,27],[36,27]);await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','7');
  await expect(page.locator('.remove-task .rail-losses li')).toHaveCount(6);await assertExact(await save(page),before,"await save(page)");
  await page.getByRole('button',{name:'Cancel preview',exact:true}).click();await expect(confirm(page)).toBeDisabled();await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','0');await assertExact(await save(page),before,"await save(page)");
  await previewRemovalLine(page,[30,27],[36,27]);await confirmRemoval(page);
  await expect.poll(async()=>(await state(peer)).mixed.voxels.length).toBe(3);
  const after=await state(page);expect(after.mixed.voxels.every((v:any)=>v.position.y===29)).toBe(true);expect(after.tick).toBe(read.tick);expect(after.cash).toBe(read.cash);
  const bytes=await save(page);await page.reload();await ready(page);await assertExact(await save(page),bytes,"await save(page)");
 }finally{await peer.close();await replace(page,original);}
});

test('two map picks keep one level and a mode change discards an in-flight line preview',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);let release=()=>{};
 try{
  await empty(page);await build(page,'Track',[30,27],[34,27]);await remove(page).click();await page.getByLabel('Removal selection',{exact:true}).selectOption('line');
  // Canonical centres on this 30 by 42 map, including the current camera/zoom.
  await click(page,16*(30+27-20)+16,8*(-30+27+20)-16+8);await expect(page.getByLabel('Start X',{exact:true})).toHaveValue('30');
  await expect(page.getByLabel('Removal level',{exact:true})).toHaveValue('1');
  // The line follows the pointer from A; leaving the map drops it, and the B click removes it at once.
  await click(page,16*(34+27-20)+16,8*(-34+27+20)-16+8,'move');await expect(confirm(page)).toBeEnabled();await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','5');
  await page.mouse.move(0,0);await expect(confirm(page)).toBeDisabled();await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','0');
  await click(page,16*(34+27-20)+16,8*(-34+27+20)-16+8);await expect.poll(async()=>(await state(page)).mixed.voxels.length).toBe(0);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','0');const before=await save(page);
  let intercepted!:()=>void;const received=new Promise<void>(r=>intercepted=r),waiting=new Promise<void>(r=>release=r);
  await page.route('**/api/removal/preview?**',async route=>{const response=await route.fetch();intercepted();await waiting;await route.fulfill({response});});
  await page.getByLabel('Removal selection',{exact:true}).selectOption('line');
  for(const [label,value] of [['Start X',30],['Start Y',27],['End X',34],['End Y',27],['Removal level',1]] as const)await page.getByLabel(label,{exact:true}).fill(String(value));
  await page.getByRole('button',{name:'Preview removal',exact:true}).click();await received;await page.getByLabel('Removal selection',{exact:true}).selectOption('single');release();
  await expect(confirm(page)).toBeDisabled();await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','0');await assertExact(await save(page),before,"await save(page)");
 }finally{release();await replace(page,original);}
});

test('Japanese narrow two-point removal accepts keyboard coordinates and confirms the complete line',async({browser})=>{
 const context=await browser.newContext({viewport:{width:390,height:844},locale:'ja-JP',deviceScaleFactor:2}),page=await context.newPage();
 await page.goto('/');await ready(page,'ja');const original=await save(page);
 try{
  const s=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:mixed})).ok()).toBe(true);await ready(page,'ja');
  await previewRemovalLine(page,[1,0],[1,2],4,true);await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-removal-path-cells','3');
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);

  await page.locator('canvas.world-canvas').focus();await page.keyboard.press('Enter');await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  await expect.poll(async()=>(await state(page)).mixed.voxels.length).toBe(1);
 }finally{const s=await state(page);await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:original});await context.close();}
});

test('Remove picks one rail with its pier, previews/cancels, then confirms once in both peers and survives reload', { tag: '@smoke' }, async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page),peer=await browser.newPage();
 // transport-test: Count outgoing removal commands while preview is unavailable.
 let commands=0;await page.routeWebSocket('**/api/session?*',route=>{const server=route.connectToServer();route.onMessage(m=>{if(JSON.parse(String(m)).payload?.kind==='removeObject')commands++;server.send(m);});});
 try{
  await replace(page,mixed);await page.reload();await ready(page);await peer.goto('/');await ready(peer);
  await remove(page).click();await expect(page.getByRole('heading',{name:'Remove',exact:true})).toBeVisible();
  await expect(page.getByLabel('Track action',{exact:true})).toHaveCount(0);
  // A mouse hover quotes the rail and its pier; leaving the map drops the quote.
  await click(page,16.5,-55.5,'move');await expect(confirm(page)).toBeEnabled();await expect(page.getByTestId('remove-target')).toContainText('Railway');
  await expect(page.locator('.remove-task li')).toHaveCount(2);const before=await save(page),read=await state(page);
  await page.mouse.move(0,0);await expect(confirm(page)).toBeDisabled();await assertExact(await save(page),before,"await save(page)");
  // A tap reviews the same quote; Cancel preview discards it.
  await click(page,16.5,-55.5,'tap');await expect(confirm(page)).toBeEnabled();
  await page.getByRole('button',{name:'Cancel preview',exact:true}).click();await expect(confirm(page)).toBeDisabled();await assertExact(await save(page),before,"await save(page)");
  // The click removes at once, as ExAV's RailRoadController.onClick does.
  await click(page,16.5,-55.5);
  await expect.poll(async()=>(await state(peer)).mixed.voxels.length).toBe(2);await expect(confirm(page)).toBeDisabled();
  await page.keyboard.press('Enter');expect(commands).toBe(1);const after=await state(page);
  expect(after.mixed.voxels.some((v:any)=>['7','8'].includes(v.ownerId))).toBe(false);expect(after.cash).toBe(read.cash);expect(after.tick).toBe(read.tick);await assertExact(after.terrain,read.terrain,"after.terrain");
  const removed=await save(page);await page.reload();await ready(page);await assertExact(await save(page),removed,"await save(page)");
 }finally{await peer.close();await replace(page,original);}
});

test('Remove clears a forest while preserving its terrain and rejects bare ground with terrain-tool guidance',async({page})=>{
 await page.goto('/');await ready(page);const original=await save(page);
 try{
  await replace(page,terrain);await revealForest(page);const before=await state(page);await remove(page).click();
  await click(page,0,-58,'move');await expect(confirm(page)).toBeEnabled();await expect(page.getByTestId('remove-target')).toContainText('Forest');
  await assertExact(await state(page),before,"await state(page)");await click(page,0,-58);await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');await expect(confirm(page)).toBeDisabled();
  const after=await state(page);expect(after.terrain.occupants.every((o:any)=>o.forest===null)).toBe(true);
  await assertExact(after.terrain.cells,before.terrain.cells,"after.terrain.cells");expect(after.mixed).toBeUndefined();expect(after.tick).toBe(before.tick);
  await click(page,16,-33);await expect(confirm(page)).toBeDisabled();await expect(page.getByTestId('remove-status')).toContainText('Modify terrain');
 }finally{await replace(page,original);}
});

test('peer removal invalidates an object preview and late responses cannot restore its confirmation',async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page),peer=await browser.newPage();let release=()=>{};
 try{
  await replace(page,mixed);await peer.goto('/');await ready(peer);await remove(page).click();await remove(peer).click();
  await click(page,16.5,-55.5,'tap');await expect(confirm(page)).toBeEnabled();
  const waiting=new Promise<void>(r=>release=r);let intercepted!:()=>void;const received=new Promise<void>(r=>intercepted=r);
  await page.route('**/api/removal/preview?**',async route=>{const response=await route.fetch();intercepted();await waiting;await route.fulfill({response});});
  await click(page,16.5,-55.5,'tap');await received;
  await click(peer,16.5,-40.5,'move');await expect(confirm(peer)).toBeEnabled();await expect(peer.getByTestId('remove-target')).toContainText('Pier');
  await click(peer,16.5,-40.5);await expect(peer.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  release();await expect(confirm(page)).toBeEnabled();await confirm(page).click();await expect(page.getByTestId('remove-status')).toContainText('world changed');await expect(confirm(page)).toBeDisabled();
  expect((await state(page)).mixed.voxels.some((v:any)=>v.ownerId==='7')).toBe(true);
  await page.unroute('**/api/removal/preview?**');await click(page,16.5,-55.5,'tap');await expect(confirm(page)).toBeEnabled();await expect(page.locator('.remove-task li')).toHaveCount(1);
 }finally{release();await peer.close();await replace(page,original);}
});

test('Escape and panels discard object drafts; observers cannot activate Remove',async({page,browser})=>{
 await page.goto('/');await ready(page);const original=await save(page),observer=await browser.newPage();
 try{
  await replace(page,mixed);await remove(page).click();await click(page,16.5,-55.5,'tap');await expect(confirm(page)).toBeEnabled();const before=await save(page);
  await page.keyboard.press('Escape');await expect(confirm(page)).toBeDisabled();await expect(remove(page)).toHaveAttribute('aria-pressed','true');
  await page.keyboard.press('Escape');await expect(remove(page)).toHaveAttribute('aria-pressed','false');
  await remove(page).click();await click(page,16.5,-55.5,'tap');await expect(confirm(page)).toBeEnabled();await openPanel(page,'help');await closePanel(page);await expect(confirm(page)).toBeDisabled();await assertExact(await save(page),before,"await save(page)");
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);await observer.goto('/');await ready(observer);await expect(remove(observer)).toBeDisabled();
 }finally{await observer.close();await replace(page,original);}
});

test('Japanese narrow Remove keeps selection reachable and confirms a forest with Return',async({browser})=>{
 const context=await browser.newContext({viewport:{width:390,height:844},locale:'ja-JP',deviceScaleFactor:2,hasTouch:true}),page=await context.newPage();
 await page.goto('/');await ready(page,'ja');const original=await save(page);
 try{
  const s=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:terrain})).ok()).toBe(true);await ready(page,'ja');await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-assets','ready');
  await revealForest(page,true);await remove(page,true).click();expect(await page.evaluate(()=>scrollX)).toBe(0);await click(page,0,-58,'tap');await expect(confirm(page,true)).toBeEnabled();await expect(page.getByTestId('remove-target')).toContainText('森林');
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);

  await page.keyboard.press('Enter');await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');await expect(confirm(page,true)).toBeDisabled();expect((await state(page)).terrain.occupants.every((o:any)=>o.forest===null)).toBe(true);
 }finally{const s=await state(page);await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:original});await context.close();}
});
