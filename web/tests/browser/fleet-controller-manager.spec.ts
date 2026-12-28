import { bundledCatalog } from '../helpers/prepared-content.ts';
import { restartWorldServer } from './session.ts';
import { assertExact } from './assertions.ts';
import {browserFixture} from './generated-fixtures.ts';
import {panMapBy,projectMapPoint,renderedCamera,waitForMapDraw} from './map-picking.ts';
import {test,expect,type Page,type WebSocketRoute} from './fixtures.ts';
import {chooseController,closeDiagramMap,openDiagramLocations,canonicalState as state,openPanel,closePanel,ready,stepClock} from './browser-helpers.ts';
import {readFileSync,mkdirSync} from 'node:fs';
const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const evidence=process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!;
async function setup(page:Page,locale='en'){
 const initial=await state(page);
 const input=readFileSync(browserFixture('controllers'));
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:input})).ok()).toBe(true);
 await page.goto('/');await ready(page);
 if(locale==='ja'){await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await closePanel(page);}
}
async function manager(page:Page,text= en,locale='en'){
 await openPanel(page,'fleet',locale);await page.getByRole('button',{name:text.controllerManager,exact:true}).click();
 return page.locator('.fleet-controller-manager');
}
async function owned(page:Page,text=en){
 await page.getByRole('button',{name:new RegExp(`^${text.ownedStock}`)}).click();return page.locator('.fleet-details');
}
for(const [locale,coarse] of [['en',false],['ja',false],['en',true],['ja',true]] as const)test.describe(`${locale} ${coarse?'coarse':'desktop'}`,
 {tag: (locale==='ja')===coarse ? [] : ['@extended']},()=>{
 test.use({hasTouch:coarse});
 test(`${locale} shared controller management, copy isolation, assignments and reopen`,async({page,browser,baseURL,worldServer})=>{
 test.setTimeout(90000);const text=locale==='ja'?ja:en,errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await setup(page,locale);const initial=await state(page);
 if(coarse){await page.setViewportSize({width:390,height:844});await page.evaluate(()=>document.documentElement.style.fontSize='200%');}
 let controls=await manager(page,text,locale);
 await controls.getByRole('button',{name:text.diagramNew,exact:true}).click();
 let dialog=page.getByRole('dialog',{name:text.controllerCreate,exact:true});
 await dialog.getByLabel(text.controllerName,{exact:true}).fill('共有・Shared');await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();
 await expect(dialog).toHaveCount(0);
 let f=(await state(page)).mixed.fleet,source=f.controllers.find((c:any)=>c.name==='共有・Shared');expect(source).toBeDefined();
 // The new controller's row is selected; a double click on a row configures it, as in ExAV.
 const row=controls.locator(`tr[data-controller-id="${source.id}"]`);await expect(row.getByRole('button')).toHaveAttribute('aria-pressed','true');
 await row.dblclick();await expect(controls.getByRole('heading',{name:'共有・Shared'})).toBeFocused();
 await controls.getByRole('button',{name:text.diagramLocations,exact:true}).click();dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
 for(const [axis,value] of [['X','22'],['Y','20'],['Z','2']])await dialog.getByLabel(axis,{exact:true}).fill(value);
 await dialog.getByRole('button',{name:text.controllerLocation,exact:true}).click();
 mkdirSync(evidence+'/controller-manager',{recursive:true});await page.screenshot({path:evidence+`/controller-manager/${locale}-${coarse?'coarse':'desktop'}-configure.png`});
 await dialog.getByLabel(text.controllerMinutes,{exact:true}).fill('17');await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 await closeDiagramMap(controls);await controls.getByRole('combobox',{name:text.sharedController,exact:true}).selectOption(source.id);
 await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
 const details=await owned(page,text);await page.locator('.fleet-owned .catalog-item-main').first().click();
 const delegation=f.controllers.find((c:any)=>c.kind==='delegation');
 await details.getByRole('combobox',{name:text.sharedController,exact:true}).selectOption(delegation.id);
 await expect(details.getByTestId('effective-controller')).toContainText('共有・Shared');
 await page.locator('.fleet-owned .catalog-item-main').nth(1).click();
 await details.getByRole('combobox',{name:text.sharedController,exact:true}).selectOption(source.id);
 // A train with its own controller needs no second line naming it.
 await expect(details.getByTestId('effective-controller')).toHaveCount(0);
 controls=await manager(page,text,locale);await chooseController(controls,source.id);
 await expect(controls.locator(`tr[data-controller-id="${source.id}"]`).getByTestId('controller-reference-count')).toHaveText('2');
 await controls.getByRole('button',{name:text.diagramCopy,exact:true}).click();dialog=page.getByRole('dialog',{name:text.controllerCopy,exact:true});
 await expect(dialog).toContainText('共有・Shared 1');await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 f=(await state(page)).mixed.fleet;const copy=f.controllers.find((c:any)=>c.name==='共有・Shared 1');expect(copy.harbors).toEqual(f.controllers.find((c:any)=>c.id===source.id).harbors);
 await chooseController(controls,copy.id);
 await openDiagramLocations(controls,text);dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
 await dialog.getByLabel(text.controllerMinutes,{exact:true}).fill('31');await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 f=(await state(page)).mixed.fleet;expect(f.controllers.find((c:any)=>c.id===source.id).harbors[0].minutes).toBe(17);expect(f.controllers.find((c:any)=>c.id===copy.id).harbors[0].minutes).toBe(31);
 await chooseController(controls,source.id);
 await controls.getByRole('button',{name:text.diagramDelete,exact:true}).click();dialog=page.getByRole('dialog',{name:text.controllerDelete,exact:true});
 await expect(dialog).toContainText(text.controllerReferenced);await expect(dialog.getByRole('button',{name:text.controllerDelete,exact:true})).toBeDisabled();
 await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
 await controls.getByRole('button',{name:text.diagramRename,exact:true}).click();dialog=page.getByRole('dialog',{name:text.controllerRename,exact:true});
 await dialog.getByLabel(text.controllerName,{exact:true}).fill('変更・Renamed');await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 const before=await(await page.request.get('/api/saves/download')).body();
 await openDiagramLocations(controls,text);dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
 await dialog.getByLabel(text.controllerMinutes,{exact:true}).fill('59');await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
 await assertExact(await(await page.request.get('/api/saves/download')).body(),before,"await(await page.request.get('/api/saves/download')).body()");
 await chooseController(controls,copy.id);
 await controls.getByRole('button',{name:text.diagramDelete,exact:true}).click();dialog=page.getByRole('dialog',{name:text.controllerDelete,exact:true});
 await dialog.getByRole('button',{name:text.controllerDelete,exact:true}).click();await expect(dialog).toHaveCount(0);
 const downloaded=await(await page.request.get('/api/saves/download')).body(),epoch=(await state(page)).worldEpoch;
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+epoch,{data:downloaded})).ok()).toBe(true);
 await page.goto('/');await ready(page,locale);const current=await state(page);
 expect(current.mixed.fleet.controllers.find((c:any)=>c.id===source.id).name).toBe('変更・Renamed');
 expect(current.mixed.fleet.trains[0].controllerId).toBe(delegation.id);expect(current.mixed.fleet.trains[1].controllerId).toBe(source.id);
 expect(current.tick).toBe(initial.tick);expect(current.cash).toBe(initial.cash);await assertExact(current.mixed.queue,initial.mixed.queue,"current.mixed.queue");
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);await peer.goto('/');await ready(peer);
  const observer=await manager(peer);await expect(observer.getByRole('button',{name:en.diagramNew,exact:true})).toBeDisabled();
  await chooseController(observer,source.id);
  await openDiagramLocations(observer,en);
  await expect(peer.getByRole('dialog').getByRole('button',{name:en.controllerApply,exact:true})).toBeDisabled();
 }finally{await context.close();}
 controls=await manager(page,text,locale);await chooseController(controls,source.id);
 mkdirSync(evidence+'/controller-manager',{recursive:true});await page.screenshot({path:evidence+`/controller-manager/${locale}-${coarse?'coarse':'desktop'}.png`});
 expect(errors).toEqual([]);
 await closePanel(page);await restartWorldServer(worldServer);expect((await page.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);await page.reload();await ready(page,locale);
 expect((await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===source.id).harbors[0].minutes).toBe(17);
});
});
test('controller drafts detect peer revision changes and identical command receipts do not create twice',async({page,browser,baseURL})=>{
 await setup(page);let transport:WebSocketRoute|undefined;const commands:any[]=[],replies:any[]=[];
 // transport-test: Replay exact controller requests and count disabled writes.
 await page.routeWebSocket('**/api/session?*',route=>{transport=route.connectToServer();route.onMessage(m=>{const d=JSON.parse(String(m));if(d.payload?.kind==='manageFleetController')commands.push(d);transport!.send(m);});transport.onMessage(m=>{const d=JSON.parse(String(m));if(d.type==='accepted'||d.type==='rejected')replies.push(d);route.send(m);});});
 await page.reload();await ready(page);const controls=await manager(page);
 await controls.getByRole('button',{name:en.diagramNew,exact:true}).click();let dialog=page.getByRole('dialog',{name:en.controllerCreate,exact:true});
 await dialog.getByLabel(en.controllerName,{exact:true}).fill('Shared timetable');await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 const request=commands.at(-1),before=await(await page.request.get('/api/saves/download')).body();transport!.send(JSON.stringify(request));
 await expect.poll(()=>replies.filter(r=>r.requestId===request.requestId).length).toBe(2);
 await assertExact(await(await page.request.get('/api/saves/download')).body(),before,"await(await page.request.get('/api/saves/download')).body()");
 const f=(await state(page)).mixed.fleet,c=f.controllers.find((c:any)=>c.name==='Shared timetable');
 await chooseController(controls,c.id);
 await controls.getByRole('button',{name:en.diagramRename,exact:true}).click();dialog=page.getByRole('dialog',{name:en.controllerRename,exact:true});await dialog.getByLabel(en.controllerName,{exact:true}).fill('Local draft');
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  expect((await peer.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);await peer.goto('/');await ready(peer);const remote=await manager(peer);
  await chooseController(remote,c.id);await remote.getByRole('button',{name:en.diagramRename,exact:true}).click();
  await peer.getByRole('dialog').getByLabel(en.controllerName,{exact:true}).fill('Peer name');await peer.getByRole('dialog').getByRole('button',{name:en.controllerApply,exact:true}).click();
  await expect(dialog).toContainText(en.controllerConflict);await expect(dialog.getByRole('button',{name:en.controllerApply,exact:true})).toBeDisabled();
  await dialog.getByRole('button',{name:en.cancel,exact:true}).click();
 }finally{await context.close();}
});
test('signal inspector edits a selected shared controller at its location without assigning the signal',async({page})=>{
 await setup(page);const controls=await manager(page);
 await controls.getByRole('button',{name:en.diagramNew,exact:true}).click();let dialog=page.getByRole('dialog',{name:en.controllerCreate,exact:true});
 await dialog.getByLabel(en.controllerName,{exact:true}).fill('Signal settings');await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 const read=await state(page),c=read.mixed.fleet.controllers.find((c:any)=>c.name==='Signal settings');
 const voxel=read.mixed.voxels.find((v:any)=>v.traffic?.rail?.definition.contributionId==='{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}');
 const catalog=bundledCatalog();
 const frame=catalog.renderRecipes.find((r:any)=>r.id===voxel.traffic.rail.definition.recipeId).frames.find((f:any)=>f.status==='ready'&&f.selector.direction===voxel.traffic.rail.direction);
 const mask=catalog.masks[frame.masks['spring/day']],row=mask.findIndex((r:string)=>r.includes('1')),column=mask[row].indexOf('1');
 const p=voxel.position,center=Math.trunc((read.map.height-1)/2),q={x:16*(p.x-center+p.y)-frame.anchor[0]+column+.5,y:8*(-p.x+center+p.y)-16*p.z-frame.anchor[1]+row+.5};
 await closePanel(page);const canvas=page.locator('canvas.world-canvas');
 await canvas.dispatchEvent('wheel',await canvas.evaluate((el,q)=>{const [x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return{deltaX:(q.x-x)*z,deltaY:(q.y-y)*z,deltaMode:0};},q));
 await expect(canvas).toHaveAttribute('data-camera',`${q.x.toFixed(1)},${q.y.toFixed(1)}`);
 await expect(canvas).toHaveAttribute('data-presentation','ready');
 const click=await canvas.evaluate((el,q)=>{const r=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return{x:r.x+r.width/2+(q.x-x)*z,y:r.y+r.height/2+(q.y-y)*z};},q);await page.mouse.click(click.x,click.y);
 const inspector=page.locator('.primary-panel');await expect(inspector).toContainText(en.controllerSharedHelp);
 await inspector.getByRole('combobox',{name:en.controllerManager,exact:true}).selectOption(c.id);
 const before=await(await page.request.get('/api/saves/download')).body();
 await inspector.getByRole('button',{name:en.controllerConfigure,exact:true}).click();dialog=page.getByRole('dialog',{name:en.controllerConfigure,exact:true});
 await expect(dialog.getByLabel('X',{exact:true})).toHaveValue(String(p.x));await expect(dialog.getByLabel('Y',{exact:true})).toHaveValue(String(p.y));
 await assertExact(await(await page.request.get('/api/saves/download')).body(),before,"await(await page.request.get('/api/saves/download')).body()");
 await dialog.getByRole('button',{name:en.controllerLocation,exact:true}).click();await dialog.getByLabel(en.controllerStop,{exact:true}).selectOption('pass');
 await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 const after=await state(page);await assertExact(after.mixed.fleet.controllers.find((r:any)=>r.id===c.id).harbors,[{location:p,kind:'pass',minutes:0,reverse:false}],"after.mixed.fleet.controllers.find((r:any)=>r.id===c.id).harbors");
 await assertExact(after.mixed.fleet.trains,read.mixed.fleet.trains,"after.mixed.fleet.trains");await assertExact(after.mixed.voxels,read.mixed.voxels,"after.mixed.voxels");expect(voxel.traffic.rail.controllerId).toBeNull();
 await inspector.getByRole('button',{name:en.controllerConfigure,exact:true}).click();dialog=page.getByRole('dialog',{name:en.controllerConfigure,exact:true});
 await dialog.getByRole('button',{name:en.controllerRemoveLocation,exact:true}).click();await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 await assertExact((await state(page)).mixed.fleet.controllers.find((r:any)=>r.id===c.id).harbors,[],"(await state(page)).mixed.fleet.controllers.find((r:any)=>r.id===c.id).harbors");
});
test('named controllers can be created and configured before buying a train',async({page})=>{
 await page.goto('/');await ready(page);const initial=await state(page);expect(initial.mixed?.fleet).toBeUndefined();
 const controls=await manager(page);await controls.getByRole('button',{name:en.diagramNew,exact:true}).click();
 let dialog=page.getByRole('dialog',{name:en.controllerCreate,exact:true});await dialog.getByLabel(en.controllerName,{exact:true}).fill('Before trains');
 await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 const after=await state(page);await assertExact(after.mixed.fleet.trains,[],"after.mixed.fleet.trains");await assertExact(after.mixed.journalCursor,'0',"after.mixed.accounts.transactions");expect(after.tick).toBe(initial.tick);
 const controller=after.mixed.fleet.controllers.find((c:any)=>c.name==='Before trains');expect(controller.kind).toBe('timetable');
 await chooseController(controls,controller.id);
 const before=await(await page.request.get('/api/saves/download')).body();
 await openDiagramLocations(controls,en);dialog=page.getByRole('dialog',{name:en.controllerConfigure,exact:true});
 await expect(dialog.getByRole('button',{name:en.controllerLocation,exact:true})).toBeEnabled();
 await dialog.getByRole('button',{name:en.cancel,exact:true}).click();await assertExact(await(await page.request.get('/api/saves/download')).body(),before,"await(await page.request.get('/api/saves/download')).body()");
});
for(const locale of ['en','ja'] as const)test(`${locale} basic TAT junction and daily drafts synchronize, cancel and reopen`,async({page,browser,baseURL,worldServer})=>{
 test.setTimeout(90000);const text=locale==='ja'?ja:en;
 const initial=await state(page),input=readFileSync(browserFixture('tat'));
 const upload=await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:input});expect(upload.ok(),await upload.text()).toBe(true);
 await page.goto('/');await ready(page);
 if(locale==='ja'){await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await closePanel(page);await page.setViewportSize({width:390,height:844});await page.evaluate(()=>document.documentElement.style.fontSize='150%');}
 const source=(await state(page)).mixed.fleet.controllers.find((c:any)=>c.name==='Shared TAT');
 const controls=await manager(page,text,locale);await chooseController(controls,source.id);
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  await peer.goto('/');await ready(peer);
  const peers=await manager(peer);await chooseController(peers,source.id);
  await openDiagramLocations(peers,en);
  async function editJunction(){
   await openDiagramLocations(controls,text);
   const dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
   await dialog.getByLabel(text.controllerSettingType,{exact:true}).selectOption('junction');
   await dialog.getByLabel(text.position,{exact:true}).selectOption('0');return dialog;
  }
  let dialog=await editJunction();await dialog.getByLabel(text.controllerDefaultRoute,{exact:true}).selectOption('straight');
  const before=await(await page.request.get('/api/saves/download')).body();await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
  await assertExact(await(await page.request.get('/api/saves/download')).body(),before,"await(await page.request.get('/api/saves/download')).body()");
  dialog=await editJunction();await expect(dialog.getByLabel(text.controllerDefaultRoute,{exact:true})).toHaveValue('curve');
  await dialog.getByLabel(text.controllerDefaultRoute,{exact:true}).selectOption('straight');
  mkdirSync(evidence+'/tat',{recursive:true});await page.screenshot({path:evidence+`/tat/${locale}-junction.png`});
  await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
  await expect(peer.getByRole('dialog',{name:en.controllerConfigure,exact:true})).toContainText(en.controllerConflict);await peer.getByRole('dialog',{name:en.controllerConfigure,exact:true}).getByRole('button',{name:en.cancel,exact:true}).click();
  await expect.poll(async()=>((await state(peer)).mixed.fleet.controllers.find((c:any)=>c.id===source.id).junctions[0].defaultRoute)).toBe('straight');
  await openDiagramLocations(controls,text);dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
  await dialog.getByLabel(text.controllerStop,{exact:true}).selectOption('daily');await dialog.getByLabel(text.controllerDepartureHour,{exact:true}).fill('8');await dialog.getByLabel(text.controllerDepartureMinute,{exact:true}).fill('0');await dialog.getByLabel(text.controllerReverse,{exact:true}).check();
  await page.screenshot({path:evidence+`/tat/${locale}-daily.png`});await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
  const bytes=await(await page.request.get('/api/saves/download')).body(),epoch=(await state(page)).worldEpoch;
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+epoch,{data:bytes})).ok()).toBe(true);await page.goto('/');await ready(page,locale);
  const c=(await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===source.id);
  expect(c.junctions).toEqual([{location:{x:22,y:20,z:2},defaultRoute:'straight'}]);expect(c.harbors).toEqual([{location:{x:100,y:100,z:2},kind:'daily',minutes:480,reverse:true}]);
  const reopenedControls=await manager(page,text,locale),copy=(await state(page)).mixed.fleet.controllers.find((row:any)=>row.name==='Shared TAT 1');
  await chooseController(reopenedControls,copy.id);
  await reopenedControls.getByRole('button',{name:new RegExp('^'+text.controllerCleanJunctions)}).click();
  dialog=page.getByRole('dialog',{name:text.controllerCleanJunctions,exact:true});await expect(dialog).toContainText('100, 100, 2');
  const beforeCleanup=await(await page.request.get('/api/saves/download')).body();await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
  await assertExact(await(await page.request.get('/api/saves/download')).body(),beforeCleanup,"await(await page.request.get('/api/saves/download')).body()");
  await reopenedControls.getByRole('button',{name:new RegExp('^'+text.controllerCleanJunctions)}).click();dialog=page.getByRole('dialog',{name:text.controllerCleanJunctions,exact:true});
  await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
  const cleaned=(await state(page)).mixed.fleet.controllers.find((row:any)=>row.id===copy.id);expect(cleaned.junctions).toHaveLength(1);expect(cleaned.harbors).toHaveLength(1);
  await closePanel(page);await restartWorldServer(worldServer);expect((await page.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);await page.reload();await ready(page,locale);
  expect((await state(page)).mixed.fleet.controllers.find((row:any)=>row.id===source.id).harbors[0].minutes).toBe(480);
 }finally{await context.close();}
});
for(const locale of ['en','ja'] as const)test(`${locale} advanced ordered rules edit masks, copies, order, peer conflicts and confirmed clear`,async({page,browser,baseURL,worldServer})=>{
 test.setTimeout(120000);const text=locale==='ja'?ja:en,errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const initial=await state(page),input=readFileSync(browserFixture('tat'));
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:input})).ok()).toBe(true);
 await page.goto('/');await ready(page);
 if(locale==='ja'){await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await closePanel(page);await page.setViewportSize({width:390,height:844});await page.evaluate(()=>document.documentElement.style.fontSize='150%');}
 const baseline=await state(page),source=baseline.mixed.fleet.controllers.find((c:any)=>c.name==='Shared TAT');
 const controls=await manager(page,text,locale);await chooseController(controls,source.id);
 await openDiagramLocations(controls,text);let dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
 await dialog.getByLabel(text.controllerStop,{exact:true}).selectOption('advanced');await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
 async function openRules(kind='harbor'){
  await openDiagramLocations(controls,text);const config=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
  if(kind==='junction'){await config.getByLabel(text.controllerSettingType,{exact:true}).selectOption('junction');await config.getByLabel(text.position,{exact:true}).selectOption('0');}
  await config.getByRole('button',{name:text.controllerRules,exact:true}).click();return page.getByRole('dialog',{name:text.controllerRules,exact:true});
 }
 async function apply(rules=dialog){await rules.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(rules.getByRole('button',{name:text.controllerApply,exact:true})).toHaveCount(0);}
 const data=async()=>((await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===source.id));
 dialog=await openRules();const before=await(await page.request.get('/api/saves/download')).body();
 await dialog.getByRole('button',{name:text.ruleAdd,exact:true}).click();
 await expect(dialog.getByLabel(text.ruleAction,{exact:true})).toHaveValue('pass');
 for(const [label,value] of [[text.ruleMonth,'4'],[text.ruleDay,'23'],[text.ruleWeekday,'5'],[text.ruleHour,'8'],[text.ruleMinute,'0']])await dialog.getByLabel(label,{exact:true}).selectOption(value);
 await dialog.getByLabel(text.ruleAction,{exact:true}).selectOption('pass');
 await dialog.getByRole('button',{name:text.cancel,exact:true}).click();await assertExact(await(await page.request.get('/api/saves/download')).body(),before,"await(await page.request.get('/api/saves/download')).body()");
 await dialog.getByRole('button',{name:text.ruleAdd,exact:true}).click();
 for(const [label,value] of [[text.ruleMonth,'4'],[text.ruleDay,'23'],[text.ruleWeekday,'5'],[text.ruleHour,'8'],[text.ruleMinute,'0']])await dialog.getByLabel(label,{exact:true}).selectOption(value);
 await dialog.getByLabel(text.ruleAction,{exact:true}).selectOption('pass');await apply();
 await expect.poll(async()=>(await data()).harbors[0].rules.length).toBe(1);
 await dialog.getByRole('button',{name:text.ruleAdd,exact:true}).click();
 await expect(dialog.getByLabel(text.ruleMonth,{exact:true})).toHaveValue('4');await expect(dialog.getByLabel(text.ruleDay,{exact:true})).toHaveValue('23');
 for(const [label,value] of [[text.ruleMonth,'4'],[text.ruleDay,'23'],[text.ruleWeekday,'5'],[text.ruleHour,'8'],[text.ruleMinute,'0']])await dialog.getByLabel(label,{exact:true}).selectOption(value);
 await expect(dialog).toContainText(text.ruleDuplicate);await expect(dialog.getByRole('button',{name:text.controllerApply,exact:true})).toBeDisabled();
 await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
 await dialog.getByLabel(text.controllerRules,{exact:true}).selectOption('0');await dialog.getByRole('button',{name:text.ruleEdit,exact:true}).click();
 await expect(dialog.getByLabel(text.ruleDay,{exact:true})).toHaveValue('23');await dialog.getByLabel(text.ruleAction,{exact:true}).selectOption('go');await apply();
 await dialog.getByRole('button',{name:text.ruleCopy,exact:true}).click();await apply();
 await dialog.getByLabel(text.controllerRules,{exact:true}).selectOption('1');await dialog.getByRole('button',{name:text.ruleEdit,exact:true}).click();
 await dialog.getByLabel(text.ruleAction,{exact:true}).selectOption('stop');await apply();
 await dialog.getByRole('button',{name:text.ruleUp,exact:true}).click();await apply();
 expect((await data()).harbors[0].rules.map((r:any)=>r.action)).toEqual(['stop','go']);
 mkdirSync(evidence+'/advanced-tat',{recursive:true});await page.screenshot({path:evidence+`/advanced-tat/${locale}-ordered.png`});
 await dialog.getByRole('button',{name:text.close,exact:true}).click();
 dialog=await openRules('junction');await dialog.getByRole('button',{name:text.ruleAdd,exact:true}).click();
 await expect(dialog.getByLabel(text.ruleMinute,{exact:true})).toHaveCount(0);
 await dialog.getByLabel(text.ruleMonth,{exact:true}).selectOption('12');await dialog.getByLabel(text.ruleDay,{exact:true}).selectOption('31');
 await dialog.getByLabel(text.ruleAction,{exact:true}).selectOption('curve');await apply();
 await dialog.getByLabel(text.controllerRules,{exact:true}).selectOption('0');await dialog.getByRole('button',{name:text.ruleEdit,exact:true}).click();
 await expect(dialog.getByLabel(text.ruleDay,{exact:true})).toHaveValue('31');
 await page.screenshot({path:evidence+`/advanced-tat/${locale}-junction.png`});await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
 await dialog.getByRole('button',{name:text.close,exact:true}).click();
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  await peer.goto('/');await ready(peer);const remote=await manager(peer);await chooseController(remote,source.id);
  dialog=await openRules();await dialog.getByRole('button',{name:text.ruleAdd,exact:true}).click();
  await remote.getByRole('button',{name:en.diagramRename,exact:true}).click();let peerDialog=peer.getByRole('dialog');await peerDialog.getByLabel(en.controllerName,{exact:true}).fill('Peer ordered TAT');
  await peerDialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toContainText(text.controllerConflict);await expect(dialog.getByRole('button',{name:text.controllerApply,exact:true})).toBeDisabled();
  await dialog.getByRole('button',{name:text.cancel,exact:true}).click();await dialog.getByRole('button',{name:text.close,exact:true}).click();
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);await peer.goto('/');await ready(peer);
  const observer=await manager(peer);await chooseController(observer,source.id);
  await openDiagramLocations(observer,en);await peer.getByRole('dialog').getByRole('button',{name:en.controllerRules,exact:true}).click();
  const inspected=peer.getByRole('dialog',{name:en.controllerRules,exact:true});await expect(inspected.getByLabel(en.controllerRules,{exact:true}).locator('option')).toHaveCount(2);
  await expect(inspected.getByRole('button',{name:en.ruleAdd,exact:true})).toBeDisabled();await expect(inspected.getByRole('button',{name:en.ruleClear,exact:true})).toBeDisabled();
 }finally{await context.close();}
 dialog=await openRules();await dialog.getByRole('button',{name:text.ruleClear,exact:true}).click();await expect(dialog).toContainText(text.ruleClearHelp);
 const prior=await(await page.request.get('/api/saves/download')).body();await dialog.getByRole('button',{name:text.cancel,exact:true}).click();await assertExact(await(await page.request.get('/api/saves/download')).body(),prior,"await(await page.request.get('/api/saves/download')).body()");
 await dialog.getByRole('button',{name:text.close,exact:true}).click();
 await closeDiagramMap(controls);await controls.getByRole('button',{name:text.diagramCopy,exact:true}).click();let copyDialog=page.getByRole('dialog',{name:text.controllerCopy,exact:true});await copyDialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(copyDialog).toHaveCount(0);
 const copy=(await state(page)).mixed.fleet.controllers.find((c:any)=>c.name==='Peer ordered TAT 1');expect(copy.harbors).toEqual((await data()).harbors);expect(copy.junctions).toEqual((await data()).junctions);
 dialog=await openRules();await dialog.getByRole('button',{name:text.ruleClear,exact:true}).click();await apply();expect((await data()).harbors[0].rules).toBeUndefined();
 await dialog.getByRole('button',{name:text.close,exact:true}).click();
 const after=await state(page);expect(after.tick).toBe(baseline.tick);expect(after.cash).toBe(baseline.cash);await assertExact(after.mixed.queue,baseline.mixed.queue,"after.mixed.queue");await assertExact(after.mixed.fleet.trains,baseline.mixed.fleet.trains,"after.mixed.fleet.trains");
 const bytes=await(await page.request.get('/api/saves/download')).body();dialog=await openRules();
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+after.worldEpoch,{data:bytes})).ok()).toBe(true);
 await expect(dialog).toHaveCount(0);await page.goto('/');await ready(page,locale);
 const reopened=(await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===copy.id);expect(reopened.harbors[0].rules.map((r:any)=>r.action)).toEqual(['stop','go']);expect(reopened.junctions[0].rules[0].minutes).toBe(-1);
 await closePanel(page);await restartWorldServer(worldServer);expect((await page.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);await page.reload();await ready(page,locale);
 await assertExact((await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===copy.id).harbors,reopened.harbors,"(await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===copy.id).harbors");expect(errors).toEqual([]);
});

for(const locale of ['en','ja'] as const)test(`${locale} TURNING actions edit, depart with exact car identities and survive checkpoint restart`,async({page,worldServer})=>{
 test.setTimeout(90000);const text=locale==='ja'?ja:en,errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const initial=await state(page),input=readFileSync(browserFixture('turning'));
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:input})).ok()).toBe(true);
 await page.goto('/');await ready(page);
 if(locale==='ja'){await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await closePanel(page);await page.setViewportSize({width:390,height:844});await page.evaluate(()=>document.documentElement.style.fontSize='150%');}
 const baseline=await state(page),source=baseline.mixed.fleet.controllers.find((c:any)=>c.name==='Shared TAT'),train=baseline.mixed.fleet.trains[0];
 const controls=await manager(page,text,locale);await chooseController(controls,source.id);
 async function openRules(){
  await openDiagramLocations(controls,text);
  await page.getByRole('dialog',{name:text.controllerConfigure,exact:true}).getByRole('button',{name:text.controllerRules,exact:true}).click();
  return page.getByRole('dialog',{name:text.controllerRules,exact:true});
 }
 let dialog=await openRules();await dialog.getByLabel(text.controllerRules,{exact:true}).selectOption('0');
 await dialog.getByRole('button',{name:text.ruleEdit,exact:true}).click();
 const action=dialog.getByLabel(text.ruleAction,{exact:true});await expect(action).toHaveValue('reverse2');
 await expect(action.locator('option[value="reverse2"]')).toHaveText(text.ruleTurningReverse);
 await expect(action.locator('option[value="rforwarding2"]')).toHaveText(text.ruleTurningForwarding);
 await action.selectOption('rforwarding2');
 await action.scrollIntoViewIfNeeded();
 mkdirSync(evidence+'/turning',{recursive:true});await page.screenshot({path:evidence+`/turning/${locale}-editor.png`});
 await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
 expect((await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===source.id).harbors[0].rules[0].action).toBe('reverse2');
 await dialog.getByRole('button',{name:text.ruleEdit,exact:true}).click();await action.selectOption(locale==='en'?'reverse2':'rforwarding2');
 await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog.getByRole('button',{name:text.controllerApply,exact:true})).toHaveCount(0);
 await dialog.getByRole('button',{name:text.close,exact:true}).click();await closePanel(page);
 const bytes=await(await page.request.get('/api/saves/download')).body();
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+(await state(page)).worldEpoch,{data:bytes})).ok()).toBe(true);
 await page.goto('/');await ready(page,locale);
 const canvas=page.locator('canvas.world-canvas');
 for(let n=0;n<10;n++){
  await expect(page.getByTestId('clock-state')).toHaveText(text.paused);
  const before=await state(page);await stepClock(page);
  await expect.poll(async()=>Number((await state(page)).tick)).toBe(Number(before.tick)+1);
 }
 const current=await state(page),after=current.mixed.fleet.trains.find((t:any)=>t.id===train.id);
 await assertExact(after.cars.map((c:any)=>c.id),train.cars.map((c:any)=>c.id),"after.cars.map((c:any)=>c.id)");
 await assertExact(after.cars.map((c:any)=>c.state.location.x),[17,18,19],"after.cars.map((c:any)=>c.state.location.x)");
 await assertExact(after.cars.map((c:any)=>c.state.heading),[6,6,6],"after.cars.map((c:any)=>c.state.heading)");
 expect(after.isReversed).toBe(false);expect(after.forwarding).toBe(locale==='ja');expect(after.moveCount).toBe(1);expect(after.stopCallCount).toBe(0);
 expect(current.mixed.queue.pending.filter((a:any)=>a.handlerId==='train/'+train.id)).toHaveLength(1);
 expect(current.mixed.queue.pending.find((a:any)=>a.handlerId==='train/'+train.id).dueMinute).toBe('214');
 await page.screenshot({path:evidence+`/turning/${locale}-departed.png`});
 await restartWorldServer(worldServer);expect((await page.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);await page.reload();await ready(page,locale);
 await assertExact((await state(page)).mixed.fleet.trains.find((t:any)=>t.id===train.id),after,"(await state(page)).mixed.fleet.trains.find((t:any)=>t.id===train.id)");expect(errors).toEqual([]);
});

test('canonical train panels expose automatic controllers without driving controls or key input',async({page})=>{
 await setup(page);const commands:string[]=[];
 // transport-test: Replay exact controller requests and count disabled writes.
 await page.routeWebSocket('**/api/session?*',route=>{const server=route.connectToServer();route.onMessage(message=>{
  const data=JSON.parse(String(message));if(data.type==='command')commands.push(data.payload.kind);server.send(message);
 });});
 await page.reload();await ready(page);const controls=await manager(page);
 await controls.getByRole('button',{name:en.diagramNew,exact:true}).click();
 const dialog=page.getByRole('dialog',{name:en.controllerCreate,exact:true});
 // TAT is the only controller type, so there is none to choose.
 await expect(dialog.getByLabel(en.controllerType,{exact:true})).toHaveCount(0);
 await dialog.getByRole('button',{name:en.cancel,exact:true}).click();
 const details=await owned(page);await page.locator('.fleet-owned .catalog-item-main').first().click();
 await expect(details.getByRole('combobox',{name:en.sharedController,exact:true})).toBeVisible();
 await expect(page.locator('.fleet-manual')).toHaveCount(0);
 for(const name of ['Take control','Release control'])await expect(page.getByRole('button',{name,exact:true})).toHaveCount(0);
 await closePanel(page);const canvas=page.locator('canvas.world-canvas');await canvas.focus();
 for(const key of ['ArrowUp','ArrowDown','ArrowLeft','ArrowRight','Shift'])await canvas.press(key);
 // Intentional bounded absence window: verify no delayed writes/repeats after the observed cancellation or stop.
 await page.waitForTimeout(1200);
 expect(commands.filter(kind=>['acquireControl','releaseControl','setController','controllerInput'].includes(kind))).toEqual([]);
});

test.describe('setting up a diagram on the map',()=>{
 test.use({coordinateFields:false}); // As players see it: they pick on the map.
 /** Clicks the middle of a voxel, in the part of the map that the panel leaves clear. */
 async function clickVoxel(page:Page,p:{x:number;y:number;z:number}){
  const c=Math.trunc(((await state(page)).map.height-1)/2),q={x:16*(p.x-c+p.y)+16,y:8*(c-p.x+p.y)-16*p.z+8};
  const before=await renderedCamera(page),{width}=page.viewportSize()!;
  // Beside the panel on a wide screen, above it on a narrow one.
  const shift=width>=768?{x:-width/4,y:0}:{x:0,y:200};
  const camera=await panMapBy(page,{x:(q.x-before.x)*before.zoom+shift.x,y:(q.y-before.y)*before.zoom+shift.y});
  await waitForMapDraw(page);const {point}=await projectMapPoint(page,q,camera);await page.mouse.click(point.x,point.y);
 }
 for(const locale of ['en','ja'] as const)test(`${locale} basic TAT map clicks open a junction, show its route and come back for the next`,async({page})=>{
  const text=locale==='ja'?ja:en,initial=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:readFileSync(browserFixture('tat'))})).ok()).toBe(true);
  await page.goto('/');await ready(page);
  if(locale==='ja'){await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');await closePanel(page);await page.setViewportSize({width:390,height:844});}
  const canvas=page.locator('canvas.world-canvas'),source=(await state(page)).mixed.fleet.controllers.find((c:any)=>c.name==='Shared TAT'),junction={x:22,y:20,z:2};
  const saved=async()=>(await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===source.id);
  const controls=await manager(page,text,locale);await chooseController(controls,source.id);
  await expect(canvas).toHaveAttribute('data-junction-arrows','');
  await controls.getByRole('button',{name:text.diagramConfigure,exact:true}).click();
  await expect(controls).toContainText(text.diagramMapHint);
  await clickVoxel(page,junction);
  let dialog=page.getByRole('dialog',{name:text.controllerConfigure,exact:true});
  await expect(dialog.getByTestId('diagram-target')).toHaveText(`${text.controllerJunction} · 22, 20, 2`);
  await expect(dialog.getByLabel('X',{exact:true})).toHaveCount(0);
  await expect(dialog.getByLabel(text.controllerDefaultRoute,{exact:true})).toHaveValue('curve');
  const curve=await canvas.getAttribute('data-junction-arrows');expect(curve).toMatch(/^22,20,2:[0-7]$/);
  mkdirSync(evidence+'/diagram-map',{recursive:true});await page.screenshot({path:evidence+`/diagram-map/${locale}-junction.png`});
  await dialog.getByLabel(text.controllerDefaultRoute,{exact:true}).selectOption('straight');
  await dialog.getByRole('button',{name:text.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
  expect((await saved()).junctions.find((j:any)=>j.location.x===22).defaultRoute).toBe('straight');
  // Still on the map step, now with the arrow turned.
  await expect(controls).toContainText(text.diagramMapHint);
  await expect(canvas).toHaveAttribute('data-junction-arrows',/^22,20,2:[0-7]$/);await expect(canvas).not.toHaveAttribute('data-junction-arrows',curve!);
  await page.screenshot({path:evidence+`/diagram-map/${locale}-map.png`});
  // Plain ground has nothing to set, and selects nothing.
  const before=await saved();await clickVoxel(page,{x:26,y:28,z:2});await expect(dialog).toHaveCount(0);await expect(controls).toBeVisible();
  // A setting whose place is gone is still reachable from the list.
  await controls.getByRole('button',{name:text.diagramLocations,exact:true}).click();
  await expect(dialog.getByLabel(text.position,{exact:true}).locator('option')).toHaveText(['100, 100, 2']);
  await dialog.getByRole('button',{name:text.cancel,exact:true}).click();
  await controls.getByRole('button',{name:text.close,exact:true}).click();
  await expect(controls.getByRole('button',{name:text.diagramConfigure,exact:true})).toBeFocused();
  await expect(canvas).toHaveAttribute('data-junction-arrows','');await assertExact(await saved(),before,'diagram after looking around');
 });
 test('map clicks on a platform set up its station, and an observer can only look',async({page,browser,baseURL})=>{
  const initial=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:readFileSync('tests/fixtures/station-controller-v16.json')})).ok()).toBe(true);
  await page.goto('/');await ready(page);
  const controls=await manager(page);await controls.getByRole('button',{name:en.diagramNew,exact:true}).click();
  let dialog=page.getByRole('dialog',{name:en.controllerCreate,exact:true});await dialog.getByLabel(en.controllerName,{exact:true}).fill('Map');
  await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
  const read=await state(page),graph=read.mixed.stationGraph,platform=graph.platforms.find((p:any)=>p.hostId&&p.yards.length),station=graph.buildings.find((b:any)=>b.id===platform.hostId);
  const diagram=read.mixed.fleet.controllers.find((c:any)=>c.name==='Map');
  await controls.getByRole('button',{name:en.diagramConfigure,exact:true}).click();
  await expect(controls.getByRole('button',{name:en.diagramLocations,exact:true})).toBeDisabled();
  await clickVoxel(page,platform.yards.at(-1).location);
  dialog=page.getByRole('dialog',{name:en.controllerConfigure,exact:true});
  await expect(dialog.getByTestId('diagram-target')).toHaveText(`${station.name} · ${station.location.x}, ${station.location.y}, ${station.location.z}`);
  mkdirSync(evidence+'/diagram-map',{recursive:true});await page.screenshot({path:evidence+'/diagram-map/en-station.png'});
  await dialog.getByLabel(en.controllerStop,{exact:true}).selectOption('pass');await dialog.getByRole('button',{name:en.controllerApply,exact:true}).click();await expect(dialog).toHaveCount(0);
  const harbors=async()=>(await state(page)).mixed.fleet.controllers.find((c:any)=>c.id===diagram.id).harbors;
  expect(await harbors()).toEqual([{location:station.location,kind:'pass',minutes:0,reverse:false}]);
  const context=await browser.newContext({baseURL}),peer=await context.newPage();
  try{
   expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);await peer.goto('/');await ready(peer);
   const observer=await manager(peer);await chooseController(observer,diagram.id);await observer.getByRole('button',{name:en.diagramConfigure,exact:true}).click();
   await clickVoxel(peer,platform.yards.at(-1).location);
   const look=peer.getByRole('dialog',{name:en.controllerConfigure,exact:true});await expect(look.getByLabel(en.controllerStop,{exact:true})).toHaveValue('pass');
   await expect(look.getByLabel(en.controllerStop,{exact:true})).toBeDisabled();await expect(look.getByRole('button',{name:en.controllerApply,exact:true})).toBeDisabled();
  }finally{await context.close();}
 });
});
