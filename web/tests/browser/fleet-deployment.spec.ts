import { bundledCatalog } from '../helpers/prepared-content.ts';
import {openTask,chooseDirection,savedMixed} from './browser-helpers.ts';
import { requireMixedState } from './session.ts';
import { restartWorldServer } from './session.ts';
import { assertExact, waitForExact } from './assertions.ts';
import type { ObservedSession } from './session.ts';
import {browserFixture} from './generated-fixtures.ts';
import {test,expect,type Page,type WebSocketRoute} from './fixtures.ts';
import {canonicalState as state,closePanel,openPanel,ready,withoutStocks,chooseTrainLength,stepClock,actOnTrainAt} from './browser-helpers.ts';
import {settled} from './layout-helpers.ts';
import {mkdirSync,readFileSync} from 'node:fs';
const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const evidence=process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!;
const save=async(p:Page)=>(await p.request.get('/api/saves/download')).body();

for(const locale of ['en','ja'] as const)test(`${locale} reversal recovery preserves identities timer and accounts through peer restart`,async({page,browser,baseURL,worldServer})=>{
 test.setTimeout(90000);const text=locale==='ja'?ja:en,errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const initial=await state(page),isolated=JSON.parse(readFileSync('tests/helpers/moving-fleet-v16.json','utf8'));
 // Retain the occupied cells of a purchased/deployed ring as an isolated
 // straight consist for TRAIN-D001's both-null retry.
 isolated.mixed.voxels=isolated.mixed.voxels.filter((v:any)=>v.traffic?.car);
 const owners=new Set(isolated.mixed.voxels.map((v:any)=>v.ownerId));isolated.spatial.entities=isolated.spatial.entities.filter((e:any)=>owners.has(e.id));
 for(const v of isolated.mixed.voxels){v.traffic.rail.pattern=10;v.traffic.rail.definition.contributionId=v.traffic.rail.definition.recipeId='system:pattern/10';}
 isolated.paused=true;
 const upload=await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:JSON.stringify(isolated)});expect(upload.ok(),await upload.text()).toBe(true);
 await page.goto('/');await ready(page);await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption(locale);await closePanel(page);
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  await peer.goto('/');await ready(peer);await owned(page,text);
  const before=await state(page),train=before.mixed.fleet.trains[0],saved=await save(page),canvas=page.locator('canvas.world-canvas');
  await canvas.evaluate(el=>el.dataset.instance='recovery-preserved');const camera=await canvas.getAttribute('data-camera');
  const reverse=page.getByRole('button',{name:text.fleetReverse,exact:true});await expect(reverse).toBeEnabled();
  await assertExact(await save(page),saved,"await save(page)");await stepClock(peer);
  await expect.poll(async()=>BigInt((await state(page)).tick)).toBe(BigInt(before.tick)+1n);const current=await state(page);
  // The second press of a double click falls on the disabled button.
  await reverse.dblclick();
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].isReversed).toBe(true);let s=await state(page);
  await assertExact(s.mixed.fleet.trains[0].cars.map((c:any)=>c.id),train.cars.map((c:any)=>c.id).reverse(),"s.mixed.fleet.trains[0].cars.map((c:any)=>c.id)");
  expect(s.mixed.fleet.trains[0].isReversed).toBe(true);await assertExact(s.mixed.queue,current.mixed.queue,"s.mixed.queue");await assertExact(s.mixed.journalCursor,before.mixed.journalCursor,"s.mixed.journalCursor");
  await waitForExact(async()=>(await state(peer)).mixed.fleet,s.mixed.fleet,"async()=>(await state(peer)).mixed.fleet");
  await expect(canvas).toHaveAttribute('data-camera',camera!);
  await closePanel(page);await pickRecoveryCar(page,s);
  await expect(page.locator('.train-information')).toHaveAttribute('data-car-id','39');await expect(page.getByTestId('information-state')).toContainText(text.moving);
  await owned(page,text);
  await stepClock(peer);
  await expect(page.getByTestId('fleet-recovery-reason')).toContainText(text.fleetMissingTrack);
  s=await state(page);expect(s.mixed.fleet.trains[0].state).toBe('emergencystopping');expect(s.mixed.fleet.trains[0].isReversed).toBe(false);expect(s.mixed.fleet.trains[0].moveCount).toBe(0);await assertExact(s.mixed.journalCursor,before.mixed.journalCursor,"s.mixed.journalCursor");expect(withoutStocks(s.mixed.queue.pending)).toHaveLength(1);
  await expect(canvas).toHaveAttribute('data-instance','recovery-preserved');
  mkdirSync(evidence,{recursive:true});await page.screenshot({path:`${evidence}/emergency-${locale}.png`});
  const stopped=await save(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:stopped})).ok()).toBe(true);await ready(page,locale);await ready(peer);await assertExact(await save(page),stopped,"await save(page)");
  await restartWorldServer(worldServer);for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);
  await page.reload();await ready(page,locale);await peer.reload();await ready(peer);await assertExact(await save(page),stopped,"await save(page)");await owned(page,text);
  await expect(page.getByTestId('fleet-recovery-reason')).toContainText(text.fleetMissingTrack);
  if(locale==='ja'){
   await page.setViewportSize({width:390,height:844});await page.locator('.primary-panel .sheet-toggle').click();
   await page.locator('html').evaluate(el=>el.style.fontSize='200%');
   await page.getByRole('button',{name:text.fleetReverse,exact:true}).scrollIntoViewIfNeeded();
   await expect(page.getByRole('button',{name:text.fleetReverse,exact:true})).toBeVisible();
   expect(await page.locator('.primary-panel').evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBe(true);
   await page.screenshot({path:`${evidence}/emergency-ja-narrow.png`});
   await page.locator('html').evaluate(el=>el.style.fontSize='');await page.setViewportSize({width:1280,height:900});
  }
  for(let n=0;n<2;n++)await stepClock(peer);
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].isReversed).toBe(true);
  // Repair the south approach from an unoccupied cell with the real rail tool.
  await closePanel(page);await openTask(page,'build');
  for(const [name,value] of [[text.railFromX,24],[text.railFromY,21],[text.railToX,24],[text.railToY,24],[text.buildLevel,2]] as const)await page.getByLabel(name,{exact:true}).fill(String(value));
  await page.getByRole('button',{name:text.railCheck,exact:true}).click();await page.getByRole('button',{name:text.confirmTrack,exact:true}).click();await expect(page.getByTestId('rail-route')).toHaveCount(0);
  await page.getByRole('button',{name:text.referenceInspect,exact:true}).click();
  for(let n=0;n<2;n++)await stepClock(peer);
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].moveCount).toBe(1);s=await state(page);
  expect(s.mixed.fleet.trains[0].state).toBe('moving');await assertExact(s.mixed.fleet.trains[0].cars[0].state.location,{x:24,y:21,z:2},"s.mixed.fleet.trains[0].cars[0].state.location");expect(withoutStocks(s.mixed.queue.pending)).toHaveLength(1);
  await owned(page,text);await expect(page.getByTestId('fleet-recovery-reason')).toHaveCount(0);
  await page.screenshot({path:`${evidence}/recovery-${locale}.png`});
  await waitForExact(async()=>(await state(peer)).mixed,s.mixed,"async()=>(await state(peer)).mixed");await expect(canvas).toHaveAttribute('data-presentation','ready');expect(errors).toEqual([]);
 }finally{await context.close();}
});
async function clickCell(page:Page,x:number,y:number,z:number,action:'click'|'hover'='click'){
 await settled(page);
 const centerX=Math.trunc(((await state(page)).map.height-1)/2);
 const p=await page.locator('canvas.world-canvas').evaluate((el,a)=>{const c=el as HTMLCanvasElement,r=c.getBoundingClientRect(),[cx,cy]=c.dataset.camera!.split(',').map(Number),zoom=Number(c.dataset.zoom);return{x:r.x+r.width/2+(16*(a.x+a.y-a.centerX)+16-cx)*zoom,y:r.y+r.height/2+(8*(-a.x+a.y+a.centerX)-16*a.z+8-cy)*zoom};},{x,y,z,centerX});
 if(action==='hover')await page.mouse.move(p.x,p.y);else await page.mouse.click(p.x,p.y);
}
async function pickRecoveryCar(page:Page,s:any){
 const canvas=page.locator('canvas.world-canvas');await expect(canvas).toHaveAttribute('data-render-revision',s.revision);
 const car=s.mixed.fleet.trains[0].cars[0],p=car.state.location,center=Math.trunc((s.map.height-1)/2);
 const catalog=bundledCatalog();
 // Straight symmetric stock: pick an actual roof-mask pixel at origin +(0,-9).
 const frame=catalog.renderRecipes.find((r:any)=>r.id===car.definition.recipeId).frames.find((f:any)=>f.selector.angle===((car.state.heading*2)&7));
 const mask=catalog.masks[frame.masks['spring/day']];let sample:{a:number;b:number}|undefined;
 for(let b=1;b<12&&!sample;b++)for(let a=5;a<27&&!sample;a++)if(mask[b][a]==='1')sample={a,b};
 expect(sample).toBeDefined();
 const q={x:16*(p.x-center+p.y)+sample!.a+.5,y:8*(p.y-p.x+center)-16*p.z-9+sample!.b+.5};
 const pan=await canvas.evaluate((el,q)=>{const r=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return Math.abs(q.x-x)*z>r.width/3||Math.abs(q.y-y)*z>r.height/3?{deltaX:(q.x-x)*z,deltaY:(q.y-y)*z,deltaMode:0}:undefined;},q);
 if(pan){const before=await canvas.getAttribute('data-camera');await canvas.dispatchEvent('wheel',pan);await expect(canvas).not.toHaveAttribute('data-camera',before!);}
 await expect(canvas).toHaveAttribute('data-presentation','ready');await settled(page);
 const point=await canvas.evaluate((el,q)=>{const r=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return{x:r.x+r.width/2+(q.x-x)*z,y:r.y+r.height/2+(q.y-y)*z};},q);
 await page.mouse.click(point.x,point.y);
}
async function owned(page:Page,text:typeof en){
 await openPanel(page,'fleet',text===ja?'ja':'en');await page.getByRole('button',{name:new RegExp(`^${text.ownedStock}`)}).click();await page.locator('.catalog-item-main').first().click();
}
async function build(page:Page,text:typeof en){
 const s=await state(page),r=await page.request.post('/api/worlds/empty/preview',{data:{name:'First playable fleet',dimensions:{h:30,v:42,z:6},waterLevel:1,epoch:s.worldEpoch,revision:s.revision}});expect(r.ok()).toBe(true);
 const c=await r.json();expect((await page.request.post('/api/worlds/empty/commit',{data:{id:c.id,requestHash:c.requestHash,candidateHash:c.candidateHash,epoch:s.worldEpoch,revision:s.revision}})).ok()).toBe(true);
 await ready(page,text===ja?'ja':'en');
 // Build the actual P4 ramp, then attach ground and elevated approaches.
 await openTask(page,'slope');
 for(const [name,value] of [[text.slopeX,30],[text.slopeY,27],[text.slopeLevel,1]] as const)await page.getByLabel(name,{exact:true}).fill(String(value));
 await chooseDirection(page,text.slopeDirection,2);await page.getByRole('button',{name:text.slopeCheck,exact:true}).click();
 await page.getByRole('button',{name:text.slopeConfirm,exact:true}).click();await expect(page.getByTestId('slope-base')).toHaveCount(0);
 await openTask(page,'build');
 for(const [from,to,z] of [[27,30,1],[33,36,2]]){
  for(const [name,value] of [[text.railFromX,from],[text.railFromY,27],[text.railToX,to],[text.railToY,27],[text.buildLevel,z]] as const)await page.getByLabel(name,{exact:true}).fill(String(value));
  await page.getByRole('button',{name:text.railCheck,exact:true}).click();await page.getByRole('button',{name:text.confirmTrack,exact:true}).click();await expect(page.getByTestId('rail-route')).toHaveCount(0);
 }
 await page.getByRole('button',{name:text.referenceInspect,exact:true}).click();
}
for(const locale of ['en','ja'] as const)test(`${locale} playable purchase deploy ramp run inspect withdraw redeploy and checkpoint with a peer`,{tag:locale==='en'?['@smoke']:[]},async({page,browser,baseURL,worldServer})=>{
 test.setTimeout(90000);const text=locale==='ja'?ja:en,errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 let socket:WebSocketRoute|undefined,last:any;const receipts:any[]=[];
 // transport-test: Replay exact deployment requests and verify stale-query rejection.
 await page.routeWebSocket('**/api/session?*',route=>{const server=route.connectToServer();socket=server;route.onMessage(m=>{const d=JSON.parse(String(m));if(d.payload?.kind==='deployFleet')last=d;server.send(m);});server.onMessage(m=>{const d=JSON.parse(String(m));if(['accepted','rejected'].includes(d.type))receipts.push(d);route.send(m);});});
 await page.goto('/');await ready(page);await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption(locale);await closePanel(page);
 await build(page,text);
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  await peer.goto('/');await ready(peer);await openPanel(page,'fleet',locale);
  await chooseTrainLength(page,2);await page.getByRole('button',{name:text.stockBuy,exact:true}).click();await page.getByRole('button',{name:new RegExp(`^${text.ownedStock}`)}).click();await page.locator('.catalog-item-main').first().click();
  const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.dataset.instance='deployment-preserved');const camera=await canvas.getAttribute('data-camera');const bought=await save(page);
  // TrainPlacementController's facts, and no arrow for a train that is not on the map.
  await expect(page.getByTestId('owned-cars')).toHaveText('2');await expect(page.getByTestId('owned-capacity')).toHaveText(/^\d+$/);
  for(const id of ['owned-type','owned-speed','owned-trip-range'])await expect(page.getByTestId(id)).not.toHaveText(/^(—|…|)$/);
  await expect(canvas).toHaveAttribute('data-direction-arrow','');
  const withdraw=page.locator('.fleet-details').getByRole('button',{name:text.deploymentWithdraw,exact:true}),move=page.getByRole('button',{name:text.trainMove,exact:true}),reverse=page.getByRole('button',{name:text.fleetReverse,exact:true});
  // An unplaced train has the hint where its actions will be, and the pointed track shows what a click would do.
  const hint=page.getByText(text.deploymentHint,{exact:true});await expect(hint).toBeVisible();await expect(withdraw).toBeDisabled();for(const button of [reverse,move])await expect(button).toHaveCount(0);
  await clickCell(page,28,27,1,'hover');await expect(canvas).toHaveAttribute('data-placement-outline','legal 29,27,1 28,27,1');await expect(canvas).toHaveAttribute('data-train-ghost-sprites','2');await page.screenshot({path:`${evidence}/deployment-outline-${locale}.png`});
  await clickCell(page,36,27,2,'hover');await expect(canvas).toHaveAttribute('data-placement-outline','illegal 36,27,2');await expect(canvas).toHaveAttribute('data-train-ghost-sprites','0');await page.screenshot({path:`${evidence}/deployment-outline-illegal-${locale}.png`});
  await clickCell(page,28,30,1,'hover');await expect(canvas).toHaveAttribute('data-placement-outline','');
  await clickCell(page,28,27,1,'hover');await expect(canvas).toHaveAttribute('data-placement-outline',/^legal/);await page.getByRole('heading',{level:2}).first().hover();await expect(canvas).toHaveAttribute('data-placement-outline','');
  await assertExact(await save(page),bought,"await save(page)");
  await actOnTrainAt(page,[31,27,1]);await expect(page.getByText(text.deploymentMissingRail,{exact:true})).toBeVisible();await assertExact(await save(page),bought,"await save(page)");
  await stepClock(peer);await clickCell(page,28,27,1);await expect(reverse).toBeEnabled();await expect(move).toBeEnabled();await expect(hint).toHaveCount(0);await expect(canvas).toHaveAttribute('data-placement-outline','');await expect(page.getByRole('alert')).toHaveCount(0);
  let s=await state(page);await assertExact(s.mixed.fleet.trains[0].cars.map((c:any)=>c.state.location.x),[29,28],"s.mixed.fleet.trains[0].cars.map((c:any)=>c.state.location.x)");await assertExact((await state(peer)).mixed,s.mixed,"(await state(peer)).mixed");
  await expect(canvas).toHaveAttribute('data-direction-arrow','2');
  mkdirSync(evidence,{recursive:true});await page.screenshot({path:`${evidence}/deployment-${locale}.png`});
  // Elsewhere a placed train stays put; on the train itself a click turns it round, and again turns it back.
  const standing=await save(page);await clickCell(page,30,27,1);await expect(page.getByText(text.deploymentPlaced,{exact:true})).toBeVisible();await assertExact(await save(page),standing,"await save(page)");
  await clickCell(page,28,27,1);await expect(canvas).toHaveAttribute('data-direction-arrow','6');await expect(page.getByRole('alert')).toHaveCount(0);
  await page.screenshot({path:`${evidence}/deployment-reversed-${locale}.png`});
  await clickCell(page,28,27,1);await expect(canvas).toHaveAttribute('data-direction-arrow','2');
  const deployed=await save(page),n=receipts.length;socket!.send(JSON.stringify(last));await expect.poll(()=>receipts.length).toBe(n+1);expect(receipts.at(-1).type).toBe('accepted');await assertExact(await save(page),deployed,"await save(page)");
  socket!.send(JSON.stringify({...last,requestId:'old-deploy-new-id'}));await expect.poll(()=>receipts.at(-1)?.requestId).toBe('old-deploy-new-id');expect(receipts.at(-1).code).toBe('staleRevision');
  // Actual shared Run/Pause and native callbacks cross the source ramp height.
  await peer.getByRole('button',{name:/Run/}).first().click();await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].cars.some((c:any)=>c.state.location?.z===2)).toBe(true);await peer.getByRole('button',{name:/Pause/}).first().click();
  await expect.poll(async()=>(await state(page)).paused).toBe(true);s=await state(page);
  expect((await savedMixed(page)).accounts.transactions.some((t:any)=>t.operation==='trainMove')).toBe(true);
  await closePanel(page);const car=s.mixed.fleet.trains[0].cars[0];
  // Inspect the actual car at its independently projected cell center.
  await clickCell(page,car.state.location.x,car.state.location.y,car.state.location.z);
  await expect(page.locator('.train-information')).toHaveAttribute('data-car-id',car.id);
  await expect(canvas).toHaveAttribute('data-instance','deployment-preserved');await expect(canvas).toHaveAttribute('data-camera',camera!);
  await owned(page,text);const accounts=s.mixed.journalCursor;await expect(move).toBeEnabled();await withdraw.click();
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].state).toBe('unplaced');await expect(canvas).toHaveAttribute('data-direction-arrow','');await expect(withdraw).toBeDisabled();await expect(hint).toBeVisible();
  s=await state(page);expect(s.mixed.fleet.trains[0].state).toBe('unplaced');await assertExact(s.mixed.journalCursor,accounts,"s.mixed.journalCursor");await assertExact(withoutStocks(s.mixed.queue.pending),[],"s.mixed.queue.pending");
  const expectedReversed=!s.mixed.fleet.trains[0].isReversed;await actOnTrainAt(page,[28,27,1]);await expect(reverse).toBeEnabled();await reverse.click();
  await expect(canvas).toHaveAttribute('data-direction-arrow','6');s=await state(page);expect(s.mixed.fleet.trains[0].isReversed).toBe(expectedReversed);const saved=await save(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:saved})).ok()).toBe(true);await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(s.worldEpoch);await ready(peer);
  await assertExact(await save(page),saved,"await save(page)");await restartWorldServer(worldServer);for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);await page.reload();await ready(page,locale);await peer.reload();await ready(peer);
  await assertExact(await save(page),saved,"await save(page)");await assertExact((await state(peer)).mixed.fleet,JSON.parse(saved.toString()).mixed.fleet,"(await state(peer)).mixed.fleet");
  const before=(await state(page)).tick;await stepClock(peer);await stepClock(peer);await expect.poll(async()=>BigInt((await state(page)).tick)).toBe(BigInt(before)+2n);
  expect((await state(page)).mixed.fleet.trains[0].moveCount).toBeGreaterThan(s.mixed.fleet.trains[0].moveCount);expect(errors).toEqual([]);
 }finally{await context.close();}
});

test('Japanese narrow placement keeps name drafts, ignores a held repeat and disables observer mutations',async({page,browser,baseURL})=>{
 const initial=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:readFileSync('../protocol/saves/fleet-v16.json')})).ok()).toBe(true);
 await page.setViewportSize({width:390,height:844});await page.goto('/');await ready(page);await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await openPanel(page,'fleet','ja');
 await page.getByRole('button',{name:/^保有車両/}).click();await page.locator('.catalog-item-main').last().click();await page.locator('.primary-panel .sheet-toggle').click();
 await page.locator('html').evaluate(el=>el.style.fontSize='200%');
 const before=await save(page);
 await page.getByLabel(ja.stockName,{exact:true}).fill('編集中');
 await expect(page.locator('.deployment-controls').getByLabel('X',{exact:true})).toBeDisabled();
 await page.getByRole('button',{name:ja.resetDraft,exact:true}).click();
 let release!:()=>void;const held=new Promise<void>(r=>release=r);let requests=0;
 await page.route('**/api/fleet/deployment/preview?*',async route=>{const response=await route.fetch();requests++;await held;await route.fulfill({response});});
 const z=page.locator('.deployment-controls').getByLabel('Z',{exact:true});
 try{
  // One action at a time: nothing changes, and a repeat does nothing, until the server has answered.
  await actOnTrainAt(page,[3,2,2]);await expect.poll(()=>requests).toBe(1);await expect(z).toBeDisabled();
  await page.keyboard.press('Enter');expect(requests).toBe(1);await assertExact(await save(page),before,"await save(page)");
 }finally{release();}
 await expect(page.getByRole('button',{name:ja.fleetReverse,exact:true})).toBeEnabled();
 expect((await state(page)).mixed.fleet.trains.at(-1).cars.every((c:any)=>c.state.kind==='inside')).toBe(true);
 const box=await page.locator('.deployment-controls').boundingBox();expect(box!.x).toBeGreaterThanOrEqual(0);expect(box!.x+box!.width).toBeLessThanOrEqual(390);
 mkdirSync(evidence,{recursive:true});await page.screenshot({path:`${evidence}/deployment-ja-narrow.png`});
 const placed=await save(page);
 const context=await browser.newContext({baseURL}),observer=await context.newPage();
 try{
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);await observer.goto('/');await ready(observer);await owned(observer,en);
  for(const name of [en.deploymentWithdraw,en.fleetReverse])await expect(observer.getByRole('button',{name,exact:true})).toBeDisabled();
  await expect(observer.getByRole('button',{name:en.trainMove,exact:true})).toBeEnabled();
  await expect(observer.locator('.deployment-controls').getByLabel('X',{exact:true})).toBeDisabled();
  await assertExact(await save(page),placed,"await save(page)");
 }finally{await context.close();}
});

for(const locale of ['en','ja'] as const)test(`P5-15 ${locale} equal-minute traffic and inspector operations stay coherent with a peer`,async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(90000);const input=browserFixture('operations');
 const text=locale==='ja'?ja:en,initial=await state(page),data=readFileSync(input!);
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data})).ok()).toBe(true);
 const context=await browser.newContext({baseURL,locale:locale==='en'?'ja-JP':'en-US'}),peer=await context.newPage();
 const errors:string[]=[],observed: ObservedSession[]=[];
 for(const [i,p] of [page,peer].entries()){
  p.on('pageerror',e=>errors.push(String(e)));
  observed[i]=await sessions.observe(p,i===0?'owner':'peer');
 }
 const latest=(i:number)=>observed[i].latest();
 try{
  await page.goto('/');await ready(page);await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption(locale);await closePanel(page);
  await peer.goto('/');await ready(peer,locale==='en'?'ja':'en');await owned(page,text);
  const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.dataset.instance='operations-preserved');
  async function step(){return test.step("Advance one simulation minute",async()=>{const tick=BigInt((await state(page)).tick)+1n;await stepClock(peer);for(const i of [0,1])await expect.poll(()=>latest(i)?.tick).toBe(String(tick));});}
  await step();await step();let s=await state(page);
  await assertExact(s.mixed.fleet.trains.map((t:any)=>t.moveCount),[0,1],"s.mixed.fleet.trains.map((t:any)=>t.moveCount)");
  await assertExact(s.mixed.fleet.trains.map((t:any)=>t.cars[0].state.location.x),[20,22],"s.mixed.fleet.trains.map((t:any)=>t.cars[0].state.location.x)");
  expect(s.mixed.fleet.trains[0].state).toBe('emergencystopping');
  // The head cell has just been vacated; feedback describes the current snapshot.
  await expect(page.getByTestId('fleet-recovery-reason')).toContainText(text.fleetRetry);
  for(const i of [0,1])await assertExact(requireMixedState(latest(i)).mixed,s.mixed,"requireMixedState(latest(i)).mixed");
  await step();await step();s=await state(page);
  await assertExact(s.mixed.fleet.trains.map((t:any)=>t.moveCount),[1,2],"s.mixed.fleet.trains.map((t:any)=>t.moveCount)");
  await assertExact(s.mixed.fleet.trains.map((t:any)=>t.cars[0].state.location.x),[21,23],"s.mixed.fleet.trains.map((t:any)=>t.cars[0].state.location.x)");
  // P8-14: the stock market's two registrations on the first minute precede the trains' (+2).
  await assertExact(withoutStocks(s.mixed.queue.pending).map((a:any)=>a.order),['6','7'],"withoutStocks(s.mixed.queue.pending).map((a:any)=>a.order)");
  await expect(page.getByTestId('fleet-recovery-reason')).toHaveCount(0);
  await closePanel(page);await pickRecoveryCar(page,s);await expect(page.getByTestId('information-state')).toContainText(text.moving);
  await expect(page.locator('.train-information')).toHaveAttribute('data-car-id',s.mixed.fleet.trains[0].cars[0].id);
  await step();s=await state(page);await page.getByRole('button',{name:text.fleetReverse,exact:true}).click();
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].isReversed).toBe(true);
  let current=await state(page);await assertExact(current.mixed.queue,s.mixed.queue,"current.mixed.queue");await assertExact(current.mixed.journalCursor,s.mixed.journalCursor,"current.mixed.journalCursor");
  await step();current=await state(page);
  await assertExact(current.mixed.fleet.trains.map((t:any)=>t.cars[0].state.location.x),[20,24],"current.mixed.fleet.trains.map((t:any)=>t.cars[0].state.location.x)");
  await assertExact(current.mixed.fleet.trains.map((t:any)=>t.moveCount),[2,3],"current.mixed.fleet.trains.map((t:any)=>t.moveCount)");
  for(const i of [0,1])await assertExact(requireMixedState(latest(i)).mixed,current.mixed,"requireMixedState(latest(i)).mixed");
  if(locale==='ja'){
   await page.setViewportSize({width:390,height:844});await page.locator('.primary-panel .sheet-toggle').click();
   await page.locator('html').evaluate(el=>el.style.fontSize='200%');
   await page.getByRole('button',{name:text.withdrawTrain,exact:true}).scrollIntoViewIfNeeded();
   expect(await page.locator('.primary-panel').evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBe(true);
  }
  const neighbor=current.mixed.queue.pending.find((a:any)=>a.handlerId.endsWith('/'+current.mixed.fleet.trains[1].id));
  await page.getByRole('button',{name:text.withdrawTrain,exact:true}).click();
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains[0].state).toBe('unplaced');current=await state(page);
  await assertExact(withoutStocks(current.mixed.queue.pending),[neighbor],"current.mixed.queue.pending");await assertExact(current.mixed.journalCursor,s.mixed.journalCursor,"current.mixed.journalCursor");
  expect(current.mixed.voxels.filter((v:any)=>v.traffic?.car)).toHaveLength(1);
  const saved=await save(page);await peer.reload();await ready(peer,locale==='en'?'ja':'en');
  await assertExact((await state(peer)).mixed,current.mixed,"(await state(peer)).mixed");await expect(canvas).toHaveAttribute('data-instance','operations-preserved');
  await restartWorldServer(worldServer);for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);
  await page.reload();await ready(page,locale);await assertExact(await save(page),saved,"await save(page)");
  // Independent source return input: the first connected return is occupied,
  // with a free alternate. Feedback must retain that source precedence.
  current=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:readFileSync(input!+'.return')})).ok()).toBe(true);
  await owned(page,text);
  await expect(page.getByTestId('fleet-recovery-reason')).toContainText(text.fleetOccupiedReturn);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.reload();await ready(peer,locale==='en'?'ja':'en');const peerText=locale==='en'?ja:en;
  current=await state(peer);const selected=structuredClone(current);selected.mixed.fleet.trains=[current.mixed.fleet.trains[1]];
  await pickRecoveryCar(peer,selected);
  await expect(peer.getByRole('button',{name:peerText.fleetReverse,exact:true})).toBeDisabled();
  await expect(peer.getByRole('button',{name:peerText.withdrawTrain,exact:true})).toBeDisabled();expect(errors).toEqual([]);
 }finally{await context.close();}
});

// The coordinates are a developer aid (src/lib/dev-mode.ts); players click the map.
test.describe('player view',()=>{
 test.use({coordinateFields:false});
 test('the Owned trains page hides the coordinates and still acts on map clicks',async({page})=>{
  const initial=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:readFileSync('../protocol/saves/fleet-v16.json')})).ok()).toBe(true);
  await page.goto('/');await ready(page);await owned(page,en);const controls=page.locator('.deployment-controls');
  await page.locator('.catalog-item-main').last().click();
  await expect(controls.locator('input')).toHaveCount(0);await expect(page.getByRole('button',{name:en.deploymentApply,exact:true})).toHaveCount(0);
  await clickCell(page,3,2,2);
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains.at(-1).state).not.toBe('unplaced');
 });
});
