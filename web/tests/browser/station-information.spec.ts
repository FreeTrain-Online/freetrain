import { bundledCatalog } from '../helpers/prepared-content.ts';
import { waitForMapDraw } from './map-picking.ts';
import { requireMixedState, required } from './session.ts';
import { assertExact } from './assertions.ts';
import {readFileSync,writeFileSync} from 'node:fs';
import { test, expect, type Page } from './fixtures.ts';
import {canonicalState as state,ready,closePanel,openPanel,exposeMapPoint,chooseCatalogVariant} from './browser-helpers.ts';
import {fit} from './layout-helpers.ts';
const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const catalog=bundledCatalog();
const compat='protocolVersion=20&contentVersion=mixed-railway-content-1';
const bytes=async(p:Page)=>(await p.request.get('/api/saves/download')).body();
test.use({hasTouch:true,actionTimeout:15000});
async function pick(page:Page,object:any,text:typeof en,touch:boolean,hasController=false){return test.step("Pick the intended station or platform",async()=>{
 await closePanel(page);await page.getByRole('button',{name:text.referenceInspect,exact:true}).click();
 const canvas=page.locator('canvas.world-canvas');await expect(canvas).toHaveAttribute('data-presentation','ready');
 const recipe=object.kind?`system:thin-${object.direction}`:object.definition.recipeId;
 const frame=catalog.renderRecipes.find((r:any)=>r.id===recipe).frames.find((f:any)=>f.status==='ready');
 const mask=catalog.masks[frame.masks['spring/day']];let sample:any;
 for(let y=1;y<mask.length-1&&!sample;y++)for(let x=1;x<mask[y].length-1&&!sample;x++)
  if(mask.slice(y-1,y+2).every((r:string)=>r.slice(x-1,x+2)==='111'))sample={x:x+.5,y:y+.5};
 expect(sample).toBeTruthy();const center=Math.floor(((await state(page)).map.height-1)/2);
 const location=object.kind?{...object.location,x:object.location.x+object.length-1}:object.location;
 const q={x:16*(location.x+frame.cell[0]-center+location.y+frame.cell[1])-frame.anchor[0]+sample.x,
  y:8*(location.y+frame.cell[1]-location.x-frame.cell[0]+center)-16*(object.location.z+frame.cell[2])-frame.anchor[1]+sample.y};
 // Bring the exact painted opaque sample into view, then clear the narrow sheet.
 await canvas.dispatchEvent('wheel',await canvas.evaluate((el,q)=>{const [x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return {deltaX:(q.x-x)*z,deltaY:(q.y-y)*z,deltaMode:0};},q));
 await waitForMapDraw(page);
 const point=await canvas.evaluate((el,q)=>{const r=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return {x:r.x+r.width/2+(q.x-x)*z,y:r.y+r.height/2+(q.y-y)*z};},q);
 const p=await exposeMapPoint(page,point);
 await waitForMapDraw(page);
 await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/pick-${object.id}.png`});
 writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/pick-${object.id}.json`,JSON.stringify({object,q,p,camera:await canvas.getAttribute('data-camera')}));
 if(touch)await page.touchscreen.tap(p.x,p.y);else await page.mouse.click(p.x,p.y);
 if(hasController)await expect(page.locator('.primary-panel .fleet-controller-manager')).toBeVisible();
});}

for(const locale of ['en','ja'] as const)test(`P6-23 ${locale} station information, sorted identity list, labels, peer drafts and midnight reopen`,async({page,browser,baseURL,sessions})=>{
 test.setTimeout(180000);const text=locale==='ja'?ja:en,touch=locale==='ja';
 if(touch)await page.setViewportSize({width:430,height:860});
 await page.addInitScript(l=>localStorage.setItem('freetrain-online.locale',l),locale);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 let serial=0;
 const observedSession=await sessions.observe(peer,'operator');
 const owner=await sessions.observe(page,'owner');
 async function command(payload:any){return test.step("Send a correlated domain command",async()=>{const requestId='info-'+(++serial),s=await state(page);expect((await observedSession.command({type:'command',requestId,expectedWorldEpoch:s.worldEpoch,payload})).type).toBe('accepted');});}
 async function consistent(){return test.step("Converge on one paused peer checkpoint",async()=>{return requireMixedState(await sessions.checkpoint(owner,'station information peers'),'fleet','queue','stationGraph');});}
 async function upload(data:Buffer){await sessions.replaceSave(owner,data,'station information replacement');await ready(page,locale);await ready(peer);}
 async function list(id?:string){await openPanel(page,'stations',locale);if(id)await page.getByLabel(text.stationSelect,{exact:true}).selectOption(id);}
 async function step(){return requireMixedState(await sessions.minute(owner,async()=>{const canvas=page.locator('canvas.world-canvas');await canvas.focus();await canvas.press('n');},'station information single minute'),'fleet','queue','stationGraph');}

 try{
  await page.goto('/');await ready(page,locale);await list();await expect(page.getByText(text.stationListEmpty,{exact:true})).toBeVisible();await expect(page.getByRole('button',{name:text.stationMove,exact:true})).toBeDisabled();
  expect((await peer.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);await peer.goto('/');await ready(peer);
  await upload(readFileSync('tests/fixtures/station-controller-v16.json'));
  let s=await consistent();const a=required(s.mixed.stationGraph.buildings.find((b:any)=>b.id===s.mixed.stationGraph.platforms[0].hostId),'host station'),b=required(s.mixed.stationGraph.buildings.find((b:any)=>b.id!==a.id),'other station'),train=s.mixed.fleet.trains[0];
  const q={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,stationId:a.id,platformId:s.mixed.stationGraph.platforms[0].id,trainId:train.id};
  const viewer=await browser.newContext({baseURL});
  try{
   const path='/api/station/information?'+compat,before=await bytes(page);
   expect((await viewer.request.post(path,{data:q})).status()).toBe(401);
   expect((await viewer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
   const r=await viewer.request.post(path,{data:q});expect(r.ok()).toBe(true);expect((await r.json()).reason).toBe('wait');
   expect((await viewer.request.post(path,{data:{...q,expectedRevision:String(BigInt(q.expectedRevision)+1n)}})).status()).toBe(409);
   expect((await viewer.request.post(path,{data:{...q,expectedWorldEpoch:String(BigInt(q.expectedWorldEpoch)+1n)}})).status()).toBe(409);
   expect((await viewer.request.post(path,{data:{...q,trainId:'-1'}})).status()).toBe(400);
   expect((await viewer.request.post(path.replace('protocolVersion=20','protocolVersion=8'),{data:q})).status()).toBe(426);
   await assertExact(await bytes(page),before,"await bytes(page)");
  }finally{await viewer.close();}
  // Empty and duplicate names are rendered by ID; native list selection supports keys.
  await list(a.id);await expect(page.getByTestId('station-waiting')).toHaveText('5,000');await expect(page.getByTestId('station-demand')).toHaveText('5,000');
  await expect(page.getByTestId('station-boarded-today')).toHaveText('0');await expect(page.getByTestId('station-average-boarded')).toHaveText('0');
  const selector=page.getByLabel(text.stationSelect,{exact:true});const ids=await selector.locator('option').evaluateAll(options=>options.map(o=>(o as HTMLOptionElement).value));await selector.focus();await selector.press('End');await expect(selector).toHaveValue(ids.at(-1)!);await selector.press('Home');await expect(selector).toHaveValue(ids[0]);await selector.selectOption(a.id);
  await selector.selectOption(b.id);await expect(page.getByTestId('station-demand')).toHaveText('5,000');
  // The stop check belongs to a platform; a station shows only its own figures.
  await expect(page.getByTestId('station-diagnosis')).toHaveCount(0);
  const checkPlatform=async(index:number)=>{await pick(page,s.mixed.stationGraph.platforms[index],text,touch);await page.getByLabel(text.stationDiagnosisTrain,{exact:true}).selectOption(train.id);};
  await checkPlatform(1);await expect(page.getByTestId('station-diagnosis')).toHaveText(text.stationDiagnosisAway);await expect(page.getByTestId('station-zero-supply')).toHaveCount(0);
  // A platform shows the waiting, demand and averages of its station; the connection alone names the station.
  await expect(page.getByTestId('station-demand')).toHaveText('5,000');await expect(page.getByTestId('station-average-alighted')).toBeVisible();
  await expect(page.locator('.station-logs')).toHaveCount(0);await expect(page.getByTestId('station-information-name')).toHaveCount(0);await expect(page.locator('.primary-panel').getByRole('button',{name:text.stationMove,exact:true})).toHaveCount(0);
  await checkPlatform(0);await expect(page.getByTestId('station-diagnosis')).toHaveText(text.stationDiagnosisWait);await expect(page.getByTestId('station-stop-index')).toContainText('2 / 2');
  // The read-only check uses actual shared TAT settings and call counts.
  const configure=async(kind:string)=>{
   const f=(await state(page)).mixed.fleet,c=f.controllers.find((c:any)=>c.kind==='timetable');
   await command({kind:'manageFleetController',action:'configure',controllerId:c.id,expectedRevision:c.revision,name:'',provider:null,
    harbors:[{location:a.location,kind,minutes:0,reverse:false}],location:a.location});
  };
  await configure('pass');await expect(page.getByTestId('station-diagnosis')).toHaveText(text.stationDiagnosisPass);
  await configure('advanced');let c=(await state(page)).mixed.fleet.controllers.find((c:any)=>c.kind==='timetable');
  await command({kind:'editFleetRule',controllerId:c.id,expectedRevision:c.revision,location:a.location,settingKind:'harbor',operation:'add',index:-1,offset:0,
   rule:{month:-1,day:-1,dayOfWeek:-1,hour:-1,minutes:-1,action:'forwarding'},expectedGeometryRevision:null});
  await expect(page.getByTestId('station-diagnosis')).toHaveText(text.stationDiagnosisWait);
  let active=await state(page);for(let n=0;active.mixed.fleet.trains[0].stopCallCount===0&&n<4;n++)active=await step();
  expect(active.mixed.fleet.trains[0].stopCallCount).toBe(1);await expect(page.getByTestId('station-diagnosis')).toHaveText(text.stationDiagnosisForwarding);
  expect(active.mixed.stationGraph.buildings.find((x:any)=>x.id===a.id)!.exports.today).toBe(0);
  await upload(readFileSync('tests/fixtures/station-controller-v16.json'));await list(a.id);
  // Move changes only the local camera; it leaves time, save and canvas intact.
  const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.setAttribute('data-instance','station-information'));
  const beforeMove=await bytes(page);await canvas.dispatchEvent('wheel',{deltaX:150,deltaY:80,deltaMode:0});const camera=await canvas.getAttribute('data-camera');
  await page.getByRole('button',{name:text.stationMove,exact:true}).first().click();await expect(canvas).not.toHaveAttribute('data-camera',camera!);await assertExact(await bytes(page),beforeMove,"await bytes(page)");await expect(canvas).toHaveAttribute('data-instance','station-information');
  // A peer's rename updates the information without touching the name being typed.
  await page.getByRole('button',{name:text.stationProperties,exact:true}).click();
  await expect(page.getByTestId('station-information-name')).toContainText(a.name);
  await page.getByLabel(text.stationName,{exact:true}).fill('Local draft / 下書き');
  await command({kind:'renameStation',stationId:a.id,expectedRevision:a.revision,name:'Peer station / 相手駅'});
  await expect(page.getByTestId('station-information-name')).toContainText('Peer station / 相手駅');await expect(page.getByLabel(text.stationName,{exact:true})).toHaveValue('Local draft / 下書き');
  // Leaving the field does not overwrite the peer's name; a new edit applies on leaving.
  await page.getByLabel(text.stationName,{exact:true}).press('Tab');await expect(page.getByLabel(text.stationName,{exact:true})).toHaveValue('Peer station / 相手駅');
  await expect(page.locator('.primary-panel').getByRole('button',{name:text.stationMove,exact:true})).toHaveCount(0);await expect(page.getByTestId('station-diagnosis')).toHaveCount(0);
  await page.getByLabel(text.stationName,{exact:true}).fill('Same / 同名');await page.getByLabel(text.stationName,{exact:true}).press('Enter');
  await expect(page.getByTestId('station-information-name')).toContainText('Same / 同名');await consistent();
  await list(a.id);s=await state(page);const other=required(s.mixed.stationGraph.buildings.find((x:any)=>x.id===b.id),'renamed peer station');
  await command({kind:'renameStation',stationId:other.id,expectedRevision:other.revision,name:'Same / 同名'});
  await expect(selector).toHaveValue(a.id);await expect(selector.locator('option')).toHaveText([a.id,b.id].sort((a,b)=>Number(BigInt(a)-BigInt(b))).map(id=>`Same / 同名 · #${id}`));
  await fit(page);await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/station-list-${locale}.png`});
  // Label controls remain local and survive reload. They cannot rename shared data.
  const beforeLabels=await bytes(page);await openPanel(page,'view',locale);await page.getByLabel(text.stationNamesVisible,{exact:true}).uncheck();await page.getByLabel(text.stationNameFont,{exact:true}).selectOption('serif');await page.getByLabel(text.stationNameSize,{exact:true}).fill('14');await page.getByLabel(text.stationNameSize,{exact:true}).press('Tab');await page.getByLabel(text.stationNameColor,{exact:true}).fill('#12abcd');
  await assertExact(await bytes(page),beforeLabels,"await bytes(page)");await page.reload();await ready(page,locale);await openPanel(page,'view',locale);await expect(page.getByLabel(text.stationNamesVisible,{exact:true})).not.toBeChecked();await expect(page.getByLabel(text.stationNameFont,{exact:true})).toHaveValue('serif');await expect(page.getByLabel(text.stationNameSize,{exact:true})).toHaveValue('14');await expect(page.getByLabel(text.stationNameColor,{exact:true})).toHaveValue('#12abcd');
  // A response delayed beyond several simulation minutes still updates during Run.
  await pick(page,(await state(page)).mixed.stationGraph.platforms[0],text,touch);const information=page.locator('.primary-panel .station-information');await expect(information).toHaveAttribute('data-observed-minute',/./);
  const observed=(await information.getAttribute('data-observed-minute'))!;let delayed=0,hostReads=0;page.on('request',r=>{if(r.url().includes('/api/station/platform/properties'))hostReads++;});
  await page.route('**/api/station/information?*',async route=>{const response=await route.fetch();delayed++;await new Promise(r=>setTimeout(r,150));await route.fulfill({response});});
  await page.locator('.transport button').first().click();await expect.poll(async()=>(await state(page)).paused).toBe(false);
  // Running trains and the clock leave the rest of the panel alone: no new reads, no disabling, no moved lines.
  await expect(page.getByLabel(text.platformHost,{exact:true})).toBeEnabled();const readsBefore=hostReads;
  await page.locator('#panel-content').evaluate(el=>{const seen:string[]=(window as any).platformChanges=[];new MutationObserver(all=>{for(const m of all)if(!(m.target as Element).closest('.station-information')&&!(m.type==='attributes'&&m.oldValue===(m.target as Element).getAttribute(m.attributeName!)))seen.push(`${m.type} ${m.attributeName??''} ${m.target.nodeName}`);}).observe(el,{subtree:true,childList:true,attributes:true,attributeOldValue:true});});
  const minute=BigInt((await state(page)).tick);await expect.poll(async()=>BigInt((await state(page)).tick)-minute>20n).toBe(true);
  expect(await page.evaluate(()=>(window as any).platformChanges)).toEqual([]);expect(hostReads).toBe(readsBefore);
  await expect(information).not.toHaveAttribute('data-observed-minute',observed);await expect(page.getByTestId('station-waiting')).not.toHaveText('—');expect(delayed).toBeGreaterThan(0);
  await page.locator('.transport button').first().click();await expect.poll(async()=>(await state(page)).paused).toBe(true);await page.unrouteAll({behavior:'wait'});
  // Construct a real station outside the controlled provider's advertised cube.
  await closePanel(page);await page.getByRole('button',{name:text.stationTask,exact:true}).click();
  if(!await page.locator('#building-catalog').count())await page.getByRole('button',{name:text.chooseFromCatalog,exact:true}).click();
  await chooseCatalogVariant(page.locator('#building-catalog'),a.definition.recipeId);await page.getByRole('button',{name:text.closeCatalog,exact:true}).click();
  for(const [label,value] of [[text.stationX,43],[text.stationY,13],[text.stationLevel,2]] as const)await page.getByLabel(label,{exact:true}).fill(String(value));
  await page.locator('.station-task form').getByRole('button',{name:text.stationCheck,exact:true}).click();await page.getByRole('button',{name:text.stationConfirm,exact:true}).click();
  await expect.poll(async()=>(await state(page)).mixed.stationGraph.buildings.length).toBe(3);
  const zero=(await state(page)).mixed.stationGraph.buildings.find((b:any)=>b.location.x===43);await list(zero.id);
  await expect(page.getByTestId('station-demand')).toHaveText('0');await expect(page.getByTestId('station-waiting')).toHaveText('0');
  // This committed scene reaches 23:59 through production train/hour callbacks.
  await upload(readFileSync('tests/fixtures/station-information-midnight-v16.json'));s=await state(page);const midnight=s.mixed.stationGraph.buildings[0],platform=s.mixed.stationGraph.platforms[0];expect(midnight.exports.today).toBeGreaterThan(0);
  await list(midnight.id);await expect(page.getByTestId('station-boarded-today')).toHaveText(midnight.exports.today.toLocaleString(locale));
  await expect(page.getByTestId('station-average-boarded')).toHaveText('34');await expect(page.getByTestId('station-average-alighted')).toHaveText('18');
  const before=await bytes(page);s=await step();expect(BigInt(s.tick)%1440n).toBe(0n);
  await expect(page.getByTestId('station-boarded-today')).toHaveText('0');await expect(page.getByTestId('station-boarded-yesterday')).toHaveText(midnight.exports.today.toLocaleString(locale));await expect(page.getByTestId('station-calls-yesterday')).toHaveText(midnight.trains.today.toLocaleString(locale));
  await expect(page.getByTestId('station-alighted-today')).toHaveText('0');await expect(page.getByTestId('station-alighted-yesterday')).toHaveText('1,982');await expect(page.getByTestId('station-waiting')).toHaveText('8,996');await expect(page.getByTestId('station-average-boarded')).toHaveText('34');await expect(page.getByTestId('station-average-alighted')).toHaveText('18');
  const after=await bytes(page);await upload(before);await list(midnight.id);await step();await assertExact(await bytes(page),after,"await bytes(page)");
  await upload(after);await assertExact(await bytes(page),after,"await bytes(page)");await list(midnight.id);await expect(page.getByTestId('station-boarded-yesterday')).toHaveText(midnight.exports.today.toLocaleString(locale));await expect(page.getByTestId('station-waiting')).not.toHaveText('—');
  await page.getByRole('button',{name:text.stationMove,exact:true}).click();await page.locator('.station-logs').scrollIntoViewIfNeeded();await expect(page.getByTestId('station-calls-yesterday')).toBeVisible();
  await fit(page);await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/station-midnight-${locale}.png`});
  // A selected station disappearing clears selection and disables Move.
  await pick(peer,midnight,en,false);await peer.getByRole('button',{name:en.stationRemove,exact:true}).click();await peer.getByRole('button',{name:en.confirmRemoval,exact:true}).click();
  await expect(page.getByText(text.stationListEmpty,{exact:true})).toBeVisible();await expect(page.getByRole('button',{name:text.stationMove,exact:true})).toBeDisabled();await expect(page.getByTestId('station-information-name')).toHaveCount(0);
  await pick(page,platform,text,touch);await expect(page.getByTestId('station-diagnosis')).toHaveText(text.stationDiagnosisDisconnected);await expect(page.getByTestId('station-zero-supply')).toHaveCount(0);
  writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/station-information-${locale}.json`,JSON.stringify({beforeMidnight:JSON.parse(before.toString()),afterMidnight:JSON.parse(after.toString()),removed:await consistent()},null,2));
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
