import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {actOnTrainAt,canonicalState as state,closePanel,evidenceDirectory,openPanel,ready,sellTrain,withdrawTrain} from './browser-helpers.ts';
// STRETCH-TRAIN-STRIP: the train control strip above the minimap, on the P9-07 fleet world
// (train 15 unplaced; 17 and 19 placed and moving) and on the same world with 40 more trains in two groups.
test.use({minimap:true});
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const map=(p:Page)=>p.locator('canvas.world-canvas');
const strip=(p:Page)=>p.getByTestId('train-strip'),caption=(p:Page)=>p.getByTestId('train-strip-caption'),marker=(p:Page)=>p.getByTestId('minimap-train');
const cell=(p:Page,id:string)=>strip(p).locator(`button[data-train="${id}"]`);
const fixture=()=>JSON.parse(readFileSync('tests/fixtures/fleet-information-v16.json','utf8'));
function largeFleet(){
 const save=fixture(),fleet=save.mixed.fleet,template=fleet.trains[0];let id=Number(save.mixed.nextEntityId);
 const groups=['Express','Local services of the northern branch'].map(name=>({id:String(id++),revision:'0',name,parentId:fleet.rootGroupId,controllerId:'1',members:[] as string[]}));
 for(let i=0;i<40;i++){
  const t=structuredClone(template),g=groups[i%2];t.id=String(id++);t.name=`TR${t.id}`;t.groupId=g.id;for(const c of t.cars)c.id=String(id++);
  g.members.push(t.id);fleet.trains.push(t);
 }
 fleet.groups[0].members.push(...groups.map(g=>g.id));fleet.groups.push(...groups);
 save.mixed.nextEntityId=save.spatial.nextEntityId=String(id);
 // Train 19 in an emergency stop, for its mark.
 fleet.trains.find((t:{id:string})=>t.id==='19').state='emergencystopping';
 return save;
}
async function upload(page:Page,save:unknown){
 const before=await state(page),response=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:save as object});
 expect(response.ok(),await response.text()).toBe(true);
}

test('train strip EN desktop: states, choice, marker, follow, information, keys, switch and world replacement',async({page})=>{
 test.setTimeout(120000);
 const evidence=await evidenceDirectory('train-strip'),errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await page.setViewportSize({width:1280,height:900});
 await upload(page,fixture());await page.goto('/');await ready(page);

 // One button per train in selector order, its state in the name and not in colour alone.
 await expect(strip(page).getByRole('button')).toHaveCount(3);
 await expect(cell(page,'15')).toHaveAccessibleName(`1. TR15 · ${en.stockUnplaced}`);await expect(cell(page,'17')).toHaveAccessibleName(`2. TR17 · ${en.moving}`);
 await expect(caption(page)).toContainText(`${en.moving}: 2`);await expect(marker(page)).toHaveCount(0);
 // Every state is counted, also at 0, on one line that fits the strip.
 await expect(caption(page).locator('.train-strip-count')).toHaveCount(5);await expect(caption(page)).toContainText(`${en.fleetSignalWaiting}: 0`);
 expect(await caption(page).evaluate(e=>e.scrollWidth<=e.clientWidth)).toBe(true);
 const bar=page.locator('#map-overview').getByTestId('scroll-bar');await expect(bar).toHaveCount(0);
 // Buttons, then the line, then the minimap, all of the minimap's width.
 const [sb,cb,mb]=await Promise.all([strip(page),caption(page),page.getByTestId('minimap')].map(async l=>(await l.boundingBox())!));
 expect(sb.y+sb.height).toBeLessThanOrEqual(cb.y+1);expect(cb.y+cb.height).toBeLessThanOrEqual(mb.y+1);expect([sb.width,cb.width]).toEqual([mb.width,mb.width]);
 await page.screenshot({path:`${evidence}/small-fleet.png`});

 // Choosing rings the train on the minimap without moving the map or the buttons.
 const camera=await map(page).getAttribute('data-camera-state'),box=await cell(page,'17').boundingBox();
 await cell(page,'17').click();await expect(cell(page,'17')).toHaveAttribute('aria-pressed','true');
 await expect(marker(page)).toBeVisible();await expect(caption(page)).toContainText('TR17');
 expect(await cell(page,'17').boundingBox()).toEqual(box);expect(await map(page).getAttribute('data-camera-state')).toBe(camera);
 // The ring follows the train as the clock runs (it does not move on every tick).
 const placed=await marker(page).getAttribute('style');
 for(let i=0;i<4;i++){const tick=(await state(page)).tick;await map(page).focus();await page.keyboard.press('n');await expect.poll(async()=>(await state(page)).tick).toBe(String(BigInt(tick)+1n));}
 await expect.poll(()=>marker(page).getAttribute('style')).not.toBe(placed);

 await caption(page).getByRole('button',{name:en.trainFollow,exact:true}).click();
 await expect(map(page)).toHaveAttribute('data-following-train','17');
 await page.screenshot({path:`${evidence}/following.png`});
 await caption(page).getByRole('button',{name:en.trainStopFollowing,exact:true}).click();await expect(map(page)).toHaveAttribute('data-following-train','');
 // A double click follows at once, whether or not the train is chosen; an unplaced train is only chosen.
 for(const id of ['17','19']){
  await cell(page,id).dblclick();await expect(map(page)).toHaveAttribute('data-following-train',id);await expect(cell(page,id)).toHaveAttribute('aria-pressed','true');
 }
 await cell(page,'19').dblclick();await expect(map(page)).toHaveAttribute('data-following-train','19');await expect(cell(page,'19')).toHaveAttribute('aria-pressed','true');
 await caption(page).getByRole('button',{name:en.trainStopFollowing,exact:true}).click();
 await cell(page,'15').dblclick();await expect(cell(page,'15')).toHaveAttribute('aria-pressed','true');await expect(map(page)).toHaveAttribute('data-following-train','');
 await cell(page,'17').click();
 await caption(page).getByRole('button',{name:en.trainInformation,exact:true}).click();
 await expect(page.locator('#primary-panel .train-information select')).toHaveValue('17');
 await page.keyboard.press('Escape');await expect(page.locator('#primary-panel')).toHaveCount(0);

 // Keyboard: one tab stop, arrows between trains, Enter to choose and Escape to clear.
 await expect(strip(page).locator('button[tabindex="0"]')).toHaveCount(1);
 await cell(page,'17').focus();await page.keyboard.press('Home');await expect(cell(page,'15')).toBeFocused();
 await page.keyboard.press('Enter');await expect(caption(page)).toContainText(en.stockUnplaced);await expect(marker(page)).toHaveCount(0);
 await expect(caption(page).getByRole('button',{name:en.trainFollow,exact:true})).toBeDisabled();
 await page.keyboard.press('Escape');await expect(cell(page,'15')).toHaveAttribute('aria-pressed','false');

 // Another world with the same train IDs keeps no choice; its fleet overflows into a scrolling strip with group names.
 await cell(page,'17').click();const mini=(await page.getByTestId('minimap').boundingBox())!;
 await upload(page,largeFleet());await expect(strip(page).getByRole('button')).toHaveCount(43);
 await expect(marker(page)).toHaveCount(0);await expect(strip(page).locator('button[aria-pressed="true"]')).toHaveCount(0);
 await expect(cell(page,'19')).toHaveAttribute('data-state','emergency');await expect(caption(page)).toContainText(`${en.fleetEmergency}: 1`);
 expect(await strip(page).evaluate(e=>e.scrollHeight>e.clientHeight&&e.scrollWidth<=e.clientWidth)).toBe(true);
 expect(await page.getByTestId('minimap').boundingBox()).toEqual(mini);await expect(bar).toBeVisible();
 await page.screenshot({path:`${evidence}/large-fleet.png`});
 await cell(page,'15').focus();await page.keyboard.press('End');
 await expect(strip(page).getByRole('button').last()).toBeFocused();await expect(strip(page).getByRole('button').last()).toBeInViewport();
 await page.keyboard.press('Enter');await page.screenshot({path:`${evidence}/large-fleet-end.png`});

 // The View switch is local; the minimap stays.
 await openPanel(page,'view');const sub=page.getByLabel(en.showTrainStrip,{exact:true}),parent=page.getByLabel(en.showMinimap,{exact:true});
 expect((await sub.boundingBox())!.x).toBeGreaterThan((await parent.boundingBox())!.x);expect((await sub.boundingBox())!.y).toBeGreaterThan((await parent.boundingBox())!.y);
 await page.screenshot({path:`${evidence}/display-option.png`});
 await parent.uncheck();await expect(sub).toBeDisabled();await expect(sub).toBeChecked();await parent.check();await expect(strip(page)).toBeVisible();
 await sub.uncheck();
 await expect(strip(page)).toHaveCount(0);expect(await page.getByTestId('minimap').boundingBox()).toEqual(mini);
 await page.reload();await ready(page);await expect(page.getByTestId('minimap')).toBeVisible();await expect(strip(page)).toHaveCount(0);
 expect(errors).toEqual([]);
});

test('train strip JA 390 px touch Observer: above the minimap, 44 px targets, tap to choose and follow',async({page,browser,baseURL})=>{
 test.setTimeout(90000);
 const evidence=await evidenceDirectory('train-strip');await upload(page,largeFleet());
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const peer=await context.newPage();
 try{
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');await expect(strip(peer)).toHaveCount(0);
  await peer.locator('.map-navigation').getByRole('button',{name:ja.minimap,exact:true}).tap();
  const s=(await strip(peer).boundingBox())!,m=(await peer.getByTestId('minimap').boundingBox())!,c=(await cell(peer,'17').boundingBox())!;
  expect(s.y+s.height).toBeLessThanOrEqual(m.y+1);expect(c.width).toBeGreaterThanOrEqual(44);expect(c.height).toBeGreaterThanOrEqual(44);
  // Three to a row beside the scroll bar: the first three of the second group share their top edge.
  expect(await strip(peer).getByRole('button').evaluateAll(b=>new Set(b.slice(3,6).map(e=>(e as HTMLElement).offsetTop)).size)).toBe(1);
  await cell(peer,'17').tap();await expect(marker(peer)).toBeVisible();await expect(caption(peer)).toContainText(ja.moving);
  await peer.screenshot({path:`${evidence}/narrow-ja.png`});
  await caption(peer).getByRole('button',{name:ja.trainFollow,exact:true}).tap();await expect(map(peer)).toHaveAttribute('data-following-train','17');
  // A double tap follows too.
  await caption(peer).getByRole('button',{name:ja.trainStopFollowing,exact:true}).tap();await expect(map(peer)).toHaveAttribute('data-following-train','');
  await cell(peer,'17').tap();await cell(peer,'17').tap();await expect(map(peer)).toHaveAttribute('data-following-train','17');
 }finally{await context.close();}
});

test('train strip follows purchase, placement, withdrawal and sale on two peers with no stale entry',async({page,browser,baseURL})=>{
 test.setTimeout(90000);
 await page.setViewportSize({width:1280,height:900});await upload(page,fixture());await page.goto('/');await ready(page);
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 try{
  await peer.goto('/');await ready(peer);
  const ids=(p:Page)=>strip(p).getByRole('button').evaluateAll(b=>b.map(e=>`${e.querySelector('span')!.textContent}:${(e as HTMLElement).dataset.train}:${(e as HTMLElement).dataset.state}`));
  const both=async(want:string[])=>{for(const p of [page,peer])await expect.poll(()=>ids(p)).toEqual(want);};
  await both(['1:15:unplaced','2:17:moving','3:19:moving']);
  for(const p of [page,peer])await cell(p,'15').click();
  // Purchase appends a train without changing the choice.
  await openPanel(page,'fleet');await page.getByRole('button',{name:en.stockBuy,exact:true}).click();
  await expect.poll(async()=>(await state(page)).mixed.fleet.trains.length).toBe(4);
  const bought=(await state(page)).mixed.fleet.trains.map((t:any)=>t.id).find((id:string)=>!['15','17','19'].includes(id));
  await both(['1:15:unplaced','2:17:moving','3:19:moving',`4:${bought}:unplaced`]);
  // Placement and withdrawal change the state and the ring of the chosen train.
  await page.getByRole('button',{name:new RegExp('^'+en.ownedStock)}).click();
  await page.locator('.fleet-owned .catalog-item-main').filter({hasText:'#15'}).click();
  await actOnTrainAt(page,[23,20,2]);
  await both(['1:15:moving','2:17:moving','3:19:moving',`4:${bought}:unplaced`]);
  for(const p of [page,peer])await expect(marker(p)).toHaveCount(1);
  await cell(peer,'15').dblclick();await expect(map(peer)).toHaveAttribute('data-following-train','15');
  await withdrawTrain(page,en,'15');
  await both(['1:15:unplaced','2:17:moving','3:19:moving',`4:${bought}:unplaced`]);
  for(const p of [page,peer]){await expect(marker(p)).toHaveCount(0);await expect(cell(p,'15')).toHaveAttribute('aria-pressed','true');}
  // A sale removes the entry and the choice, and the rest move up.
  await sellTrain(page,en);
  await both(['1:17:moving','2:19:moving',`3:${bought}:unplaced`]);
  for(const p of [page,peer]){await expect(strip(p).locator('button[aria-pressed="true"]')).toHaveCount(0);await expect(caption(p)).toContainText(`${en.moving}: 2`);}
  await closePanel(page);
 }finally{await context.close();}
});

test('train strip leaves with the connection and returns with the same choice and followed train',async({page})=>{
 test.setTimeout(90000);
 let drop!:()=>void,offline=false;
 await page.route('**/api/bootstrap?*',route=>offline?route.fulfill({status:503}):route.continue());
 // transport-test: Drop the session socket to exercise the reconnect path.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();drop=()=>{offline=true;server.close();route.close();};
  route.onMessage(message=>server.send(message));
 });
 await page.setViewportSize({width:1280,height:900});await upload(page,fixture());await page.goto('/');await ready(page);
 await cell(page,'17').dblclick();await expect(map(page)).toHaveAttribute('data-following-train','17');
 drop();await expect(page.getByRole('dialog')).toBeVisible();await expect(strip(page)).toHaveCount(0);
 offline=false;await ready(page);
 await expect(strip(page).getByRole('button')).toHaveCount(3);await expect(cell(page,'17')).toHaveAttribute('aria-pressed','true');
 await expect(marker(page)).toBeVisible();await expect(map(page)).toHaveAttribute('data-following-train','17');
});
