import {readFileSync} from 'node:fs';
import {assertCanonicalState,assertSaveBytes} from './assertions.ts';
import {openTask,closePanel,exposeMapPoint,openPanel,ready,savedMixed,chooseCatalog,setHeightCut} from './browser-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {browserFixture} from './generated-fixtures.ts';
import {projectMapPoint,renderedTool,waitForMapDraw} from './map-picking.ts';

const strings=(locale:string)=>JSON.parse(readFileSync(`src/locales/${locale}/app.json`,'utf8'));
const bytes=async(page:Page)=>(await page.request.get('/api/saves/download')).body();
const button=(page:Page,name:string)=>page.getByRole('button',{name,exact:true});
const field=(page:Page,name:string)=>page.getByLabel(name,{exact:true});
const canvas=(page:Page)=>page.locator('canvas.world-canvas');
const dh='{7254CD19-38B1-42DB-84E3-88F9A5C88E42}';
const diagonalStyle='{7685544B-1E5D-4434-8967-5FB5E6EFEE17}',diagonalOneLane='{FCD3E3F4-E7D2-4B91-9A80-D2E57BF8E98B}';
const diagonalNames={en:['Two-lane road (diagonal)','One-lane road (diagonal)'],ja:['二車線道路(斜め対応)','一車線道路(斜め対応)']} as const;
const a3='{8DB8AF0F-B615-4BC1-8160-9706FDF6FB6B}';
const syosei='{FAF0E7F9-3BCA-49B4-9F80-D0216B2D136A}';
const styles = [
 { id: dh, name: 'roadDh', lanes: 2, day: [228,228,220,255], night: [57,57,55,255] },
 { id: a3, name: 'roadA3', lanes: 2, day: [192,192,192,255], night: [96,96,96,255] },
 { id: syosei, name: 'roadSyosei', lanes: 1, day: [106,124,142,255], night: [26,31,35,255] },
] as const;
const styleLine=(t:Record<string,string>,style:typeof styles[number])=>t.roadStreetShoulder.replace('{count}',String(style.lanes));
const worldPoint=(x:number,y:number,dx=16.5,dy=8.5)=>({x:16*(x-15+y)+dx,y:8*(y-x+15)-32+dy});
const center=worldPoint(15,12);

async function roadPixel(page:Page,world=center) {
 await waitForMapDraw(page);
 return await canvas(page).evaluate((node,p)=>{
  const el=node as HTMLCanvasElement;
  const {x,y,zoom}=JSON.parse(el.dataset.cameraState!);
  const px=Math.floor((el.clientWidth/2+(p.x-x)*zoom)*el.width/el.clientWidth);
  const py=Math.floor((el.clientHeight/2+(p.y-y)*zoom)*el.height/el.clientHeight);
  if(px<0||py<0||px>=el.width||py>=el.height)throw new Error('Road pixel is outside the rendered map');
  return [...el.getContext('2d')!.getImageData(px,py,1,1).data];
 },world);
}
// Touch keeps tap, review and Confirm; with a mouse the B click builds at once (AbstractLineController).
test.use({hasTouch:true});
async function mapPick(page:Page,world:ReturnType<typeof worldPoint>,mode:'click'|'shift'|'hover'|'tap'='click') {
 await waitForMapDraw(page);
 const {point}=await projectMapPoint(page,world);
 const p=await exposeMapPoint(page,point);
 if(mode==='hover'){await page.mouse.move(p.x,p.y);return;}
 if(mode==='tap'){await page.touchscreen.tap(p.x,p.y);return;}
 if(mode==='shift')await page.keyboard.down('Shift');
 await page.mouse.click(p.x,p.y);
 if(mode==='shift')await page.keyboard.up('Shift');
}
async function coordinateQuote(page:Page,t:Record<string,string>,ax:number,ay:number,bx:number,by:number) {
 for(const [label,v] of [[t.railFromX,ax],[t.railFromY,ay],[t.railToX,bx],[t.railToY,by],[t.roadLevel,2]] as const)
  await field(page,label).fill(String(v));
 await button(page,t.railCheck).click();
}

for(const [locale,style] of [['en',styles[0]],['en',styles[1]],['ja',styles[1]],['ja',styles[2]]] as const)
test(`P7-22 ${style.name} ${locale} reviews, draws source pixels, inspects, reopens and removes`,async({page,browser,baseURL,sessions})=>{
 test.setTimeout(120000);
 const t=strings(locale), keyboard=locale==='ja';
 if(keyboard)await page.setViewportSize({width:430,height:860});
 await page.addInitScript(l=>localStorage.setItem('freetrain-online.locale',l),locale);
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page,locale);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat road seed');
 await ready(page,locale);
 const initial=await bytes(page), journal=(await savedMixed(page)).accounts.transactions.length;
 const peer=await browser.newPage({baseURL});
 try{
  const operator=await sessions.observe(peer,'operator');
  await peer.goto('/');await ready(peer);await operator.ready();
  const selectRoad=async()=>{
   if(keyboard){await canvas(page).focus();await page.keyboard.press('d');}
   else await openTask(page,'road');
   await expect(page.getByRole('region',{name:t.roadTask})).toBeVisible();
  };
  const confirm=button(page,t.confirmRoad);
  await selectRoad();
  // P9-10: the style is a catalog card; its picture shows one road network.
  await chooseCatalog(page,style.id,{keepOpen:true});
  const roadCatalog=page.locator('#building-catalog');
  await expect(roadCatalog.locator('.catalog-item-main strong')).toHaveText([t.roadDh,diagonalNames[locale][0],t.roadSyosei,diagonalNames[locale][1],t.roadA3]);
  const thumbnail=roadCatalog.locator('.catalog-active .catalog-preview');
  await expect(thumbnail).toHaveAttribute('data-preview-id',style.id);
  await expect(page.getByTestId('road-style-metadata')).toHaveText(styleLine(t,style));
  await expect(thumbnail.locator('img')).toBeVisible();
  // The keyboard case has a phone's width, where task cards leave their illustration out.
  if(keyboard)await expect(page.locator('.tool-card .task-preview')).toHaveCount(0);else await expect(page.locator('.tool-card [data-task-preview="road"] img')).toBeVisible();
  await roadCatalog.getByRole('button',{name:t.closeCatalog,exact:true}).click();
  if(keyboard)await coordinateQuote(page,t,14,12,16,12);
  else {
   await mapPick(page,worldPoint(14,12),'tap');
   await mapPick(page,worldPoint(16,12),'tap');
  }
  await expect(confirm).toBeEnabled();
  await expect(page.getByTestId('rail-route')).toHaveText('14, 12, 2 → 16, 12, 2');
  await expect(page.getByTestId('rail-cost')).toContainText('900,000');
  await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','3');
  if(style.id===dh||style.id===syosei){
   await page.getByTestId('catalog-selection').scrollIntoViewIfNeeded();
   await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/road-${locale}-review.png`});
  }
  await assertSaveBytes(await bytes(page),initial,{phase:'road review',peer:'owner'});
  await chooseCatalog(page,style.id===dh?a3:dh);
  await expect(confirm).toBeDisabled();
  await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','0');
  await expect(field(page,t.railToX)).toHaveValue('16');
  await chooseCatalog(page,style.id);
  await button(page,t.railCheck).click();
  await expect(confirm).toBeEnabled();
  await canvas(page).focus();
  await page.keyboard.press('Escape');
  await expect(confirm).toBeDisabled();
  await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','0');
  await coordinateQuote(page,t,14,12,16,12);
  await expect(confirm).toBeEnabled();
  await canvas(page).focus();
  expect((await owner.actionReceipt(()=>page.keyboard.press('Enter'))).type).toBe('accepted');
  const built=await sessions.checkpoint(owner,'road built');
  const roads=built.mixed!.voxels.filter(v=>v.traffic?.road);
  await assertCanonicalState(roads.map(v=>[v.position.x,v.position.y,v.traffic!.road!.edges,v.traffic!.road!.definition.recipeId]),
   [[14,12,4,style.id],[15,12,68,style.id],[16,12,64,style.id]],{phase:'saved road masks',peer:'owner'});
  await expect(canvas(peer)).toHaveAttribute('data-render-revision',built.revision);
  await expect(canvas(peer)).toHaveAttribute('data-presentation','ready');
  // Interior E-W texel (16,8) from the pinned Standard sheets, or (16,24)
  // from A3. The expected colors include generated Standard night and authored A3 night.
  const en=strings('en');
  await button(peer,en.homeMap).click();
  for(let i=0;i<2;i++)await button(peer,en.zoomIn).click();
  await waitForMapDraw(peer);
  await exposeMapPoint(peer,(await projectMapPoint(peer,center)).point);
  expect(await roadPixel(peer)).toEqual(style.day);
  await openPanel(peer,'view');
  await field(peer,en.dayNight).selectOption({label:en.dayNightAlwaysNight});
  await field(peer,en.season).selectOption({label:en.seasonWinter});
  await expect(canvas(peer)).toHaveAttribute('data-terrain-variant','winter/night');
  await expect(canvas(peer)).toHaveAttribute('data-presentation','ready');
  expect(await roadPixel(peer)).toEqual(style.night);
  await closePanel(peer);await setHeightCut(peer,1);
  await expect(canvas(peer)).toHaveAttribute('data-terrain-cut','1');
  await expect(canvas(peer)).toHaveAttribute('data-presentation','ready');
  expect(await roadPixel(peer)).not.toEqual(style.night);
  const save=await bytes(page);
  await sessions.replaceSave(owner,save,'road reopened');await ready(page,locale);
  await assertSaveBytes(await bytes(page),save,{phase:'road reopen',peer:'owner'});
  await renderedTool(page,'inspect');
  await button(page,t.homeMap).click();
  for(let i=0;i<2;i++)await button(page,t.zoomIn).click();
  await waitForMapDraw(page);
  await exposeMapPoint(page,(await projectMapPoint(page,center)).point);
  expect(await roadPixel(page)).toEqual(style.day);
  await mapPick(page,center);
  await expect(page.getByTestId('road-selection')).toHaveText(t[style.name]);
  await expect(page.getByTestId('road-connections')).toHaveText(`${t.signalEast} · ${t.signalWest}`);
  await expect(page.getByTestId('road-style-metadata')).toHaveText(styleLine(t,style));
  await expect(page.locator('.primary-panel')).not.toContainText('fto-bundled');
  await closePanel(page);
  await selectRoad();
  await field(page,t.roadAction).selectOption('remove');
  await coordinateQuote(page,t,16,12,14,12);
  await expect(page.getByTestId('rail-cost')).toContainText('900,000');
  expect((await owner.actionReceipt(()=>confirm.click())).type).toBe('accepted');
  const removed=await sessions.checkpoint(owner,'road removed');
  expect(removed.mixed!.voxels.filter(v=>v.traffic?.road)).toHaveLength(0);
  await expect(canvas(peer)).toHaveAttribute('data-render-revision',removed.revision);
  await assertCanonicalState((await savedMixed(page)).accounts.transactions.slice(journal).map(a=>a.expenditure),
   ['900000','900000'],{phase:'one charge per road command',peer:'owner'});
 }finally{await peer.close();}
});

test('a peer branch retains the existing road style and redraws partial removal from the reviewed masks',async({page,browser,baseURL,sessions})=>{
 const t=strings('en'),peer=await browser.newPage({baseURL});
 try {
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);await owner.ready();
  await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat road branch seed');
  await ready(page);
  const operator=await sessions.observe(peer,'operator');
  await peer.goto('/');await ready(peer);await operator.ready();
  await openTask(page,'road');
  await coordinateQuote(page,t,14,12,16,12);
  const commit=button(page,t.confirmRoad);
  await expect(commit).toBeEnabled();
  expect((await owner.actionReceipt(()=>commit.click())).type).toBe('accepted');
  await button(page,t.referenceInspect).click();
  await renderedTool(page,'inspect');
  await button(page,t.homeMap).click();
  for(let i=0;i<2;i++)await button(page,t.zoomIn).click();
  await mapPick(page,center);
  const junctionTexel=worldPoint(15,12,21.5,11.5);
  expect(await roadPixel(page,junctionTexel)).toEqual([224,220,216,255]);
  await expect(page.getByTestId('road-selection')).toHaveText(t.roadDh);
  await expect(page.getByTestId('road-connections')).toHaveText(`${t.signalEast} · ${t.signalWest}`);

  await openTask(peer,'road');
  await chooseCatalog(peer,syosei);
  await coordinateQuote(peer,t,15,12,15,14);
  await expect(canvas(peer)).toHaveAttribute('data-road-ghost-cells','3');
  await expect(peer.getByTestId('rail-cost')).toContainText('600,000');
  const peerCommit=button(peer,t.confirmRoad);
  await expect(peerCommit).toBeEnabled();
  expect((await operator.actionReceipt(()=>peerCommit.click())).type).toBe('accepted');
  const branched=await sessions.checkpoint(owner,'different style branch');
  await expect(canvas(page)).toHaveAttribute('data-render-revision',branched.revision);
  await expect(page.getByTestId('road-selection')).toHaveText(t.roadDh);
  await expect(page.getByTestId('road-connections')).toHaveText(`${t.signalEast} · ${t.signalSouth} · ${t.signalWest}`);
  expect(await roadPixel(page,junctionTexel)).toEqual([105,105,105,255]);

  await closePanel(page);
  await openTask(peer,'land');
  await field(peer,t.landAction).selectOption('fence');
  await chooseCatalog(peer,'{3C004934-9F91-46C1-C477-CA3AD090FC3A}-4');
  for(const [label,value] of [[t.landAnchorX,14],[t.landAnchorY,12],[t.landEndX,14],[t.landEndY,12]] as const)
   await field(peer,label).fill(String(value));
  await button(peer,t.fenceReview).click();
  const fenceCommit=button(peer,t.fenceConfirm);
  await expect(fenceCommit).toBeEnabled();
  expect((await operator.actionReceipt(()=>fenceCommit.click())).type).toBe('accepted');
  const fenced=await sessions.checkpoint(owner,'fence attached to road endpoint');
  expect(fenced.mixed!.city!.fences).toHaveLength(1);
  await openTask(page,'road');
  await field(page,t.roadAction).selectOption('remove');
  await coordinateQuote(page,t,14,12,16,12);
  await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','1');
  await expect(page.getByTestId('rail-cost')).toContainText('900,000');
  await expect(page.locator('.rail-losses')).toContainText(t.roadFenceLoss);
  await expect(page.locator('.rail-losses')).toContainText('14, 12, 2');
  expect((await owner.actionReceipt(()=>commit.click())).type).toBe('accepted');
  const removed=await sessions.checkpoint(operator,'original axis removed');
  expect(removed.mixed!.city!.fences).toHaveLength(0);
  const roads=removed.mixed!.voxels.filter(v=>v.traffic?.road).map(v=>[v.position.x,v.position.y,v.traffic!.road!.edges,v.traffic!.road!.definition.recipeId]);
  await assertCanonicalState(roads,[[15,12,16,dh],[15,13,17,syosei],[15,14,1,syosei]],{phase:'partial removal retained style',peer:'operator'});
  await expect(canvas(peer)).toHaveAttribute('data-render-revision',removed.revision);
  await button(peer,t.referenceInspect).click();
  await renderedTool(peer,'inspect');
  await mapPick(peer,worldPoint(15,13));
  await expect(peer.getByTestId('road-selection')).toHaveText(t.roadSyosei);
  await expect(peer.getByTestId('road-connections')).toHaveText(`${t.signalNorth} · ${t.signalSouth}`);
 }finally{await peer.close();}
});

for(const locale of ['en','ja'] as const)
test(`P7-24 ${locale} road accessories stay empty and list the installed cars`,async({page,sessions})=>{
 const t=strings(locale), keyboard=locale==='ja';
 if(keyboard)await page.setViewportSize({width:430,height:860});
 await page.addInitScript(l=>localStorage.setItem('freetrain-online.locale',l),locale);
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page,locale);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat road seed');
 await ready(page,locale);
 const initial=await bytes(page);
 if(keyboard){await canvas(page).focus();await page.keyboard.press('d');}
 else await openTask(page,'road');
 const card=page.getByRole('region',{name:t.roadTask});
 await expect(card).toBeVisible();
 const extensions=card.getByTestId('road-extensions');
 if(keyboard){await extensions.locator('summary').focus();await page.keyboard.press('Enter');}
 else await extensions.locator('summary').click();
 await expect(extensions).toHaveAttribute('open','');
 await expect(extensions.locator('dt')).toHaveText([t.roadAccessories,t.roadCars]);
 await expect(extensions.getByTestId('road-extension-roadAccessory')).toHaveText(t.roadExtensionNone);
 await expect(extensions.getByTestId('road-extension-DummyCar')).toHaveText('28');
 await expect(extensions.locator('button,select,input,a,[tabindex]')).toHaveCount(0);
 await assertSaveBytes(await bytes(page),initial,{phase:'road extension disclosure',peer:'owner'});
});

// STRETCH-ROAD-CARS: DummyCars' 自動車 form with the owner-approved adaptations.
test('cars place with their colour on a road, ghost on hover, refuse a crossing and remove',async({page,sessions})=>{
 test.setTimeout(120000);
 const t=strings('en');
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat car seed');
 await ready(page);
 // An east-west road from (14,12) to (17,12).
 await openTask(page,'road');
 await mapPick(page,worldPoint(14,12),'tap');await mapPick(page,worldPoint(17,12),'tap');
 await expect(button(page,t.confirmRoad)).toBeEnabled();
 expect((await owner.actionReceipt(()=>button(page,t.confirmRoad).click())).type).toBe('accepted');
 // Road → Cars opens the Cars task; the shortcut is P.
 await canvas(page).focus();await page.keyboard.press('p');
 const card=page.getByRole('region',{name:t.roadCarTask});
 await expect(card).toBeVisible();
 await expect(card.getByTestId('catalog-selection')).toHaveText(`${t.roadCarType}: Sedan (facing right)`);
 const colours=card.getByTestId('road-car-color');
 await expect(colours).toHaveCount(8);
 await colours.nth(4).click();
 await expect(colours.nth(4)).toHaveAttribute('aria-pressed','true');
 await expect(card.locator('[data-task-preview="car"] img')).toBeVisible();
 // A hover off the road is refused and draws no ghost; on the road the car follows the pointer.
 await mapPick(page,worldPoint(15,14),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.roadCarTarget);
 await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','0');
 const before=await bytes(page);
 await mapPick(page,worldPoint(15,12),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.railLegal);
 await expect(page.getByTestId('rail-cost')).toContainText(`${t.cornerCost}: 0`);
 await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','1');
 await assertSaveBytes(await bytes(page),before,{phase:'car hover',peer:'owner'});
 expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(15,12)))).type).toBe('accepted');
 const placed=await sessions.checkpoint(owner,'car placed');
 const voxel=placed.mixed!.voxels.find(v=>v.position.x===15&&v.position.y===12)!;
 await assertCanonicalState([voxel.traffic!.accessory!.direction,voxel.traffic!.accessory!.color],[1,4],{phase:'car accessory',peer:'owner'});
 // The inspector names the type and colour.
 await button(page,t.inspectTool).click();
 await mapPick(page,worldPoint(15,12,16.5,2.5));
 await expect(page.getByTestId('railway-component')).toHaveText(`${t.roadCarTask}: Sedan (facing right) · Colour 5`);
 // Track across the road under the car would make a crossing: refused.
 await closePanel(page);await canvas(page).focus();await page.keyboard.press('t');
 await mapPick(page,worldPoint(15,10),'tap');await mapPick(page,worldPoint(15,14),'tap');
 await expect(page.getByTestId('rail-status')).toHaveText(t.roadCarCrossing);
 await page.keyboard.press('Escape');
 // Remove takes the car only.
 await canvas(page).focus();await page.keyboard.press('p');
 await page.getByLabel(t.roadAction,{exact:true}).selectOption('remove');
 await mapPick(page,worldPoint(15,12),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.railLegal);
 expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(15,12)))).type).toBe('accepted');
 const removed=await sessions.checkpoint(owner,'car removed');
 const after=removed.mixed!.voxels.find(v=>v.position.x===15&&v.position.y===12)!;
 await assertCanonicalState([after.traffic!.accessory,after.traffic!.road!.edges],[null,voxel.traffic!.road!.edges],{phase:'car removed',peer:'owner'});
 await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/road-cars-en.png`});
});

test('Shift-click road nodes snap each leg, turn 90 degrees and a plain click builds one road',async({page,sessions})=>{
 const t=strings('en');
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat road node seed');
 await ready(page);
 const initial=await bytes(page);
 await openTask(page,'road');
 await expect(page.getByTestId('rail-nodes')).toContainText('0/10');
 await mapPick(page,worldPoint(14,12));
 // (17,13) snaps east of the start, so the node is (17,12).
 await mapPick(page,worldPoint(17,13),'shift');
 await expect(page.getByTestId('rail-nodes')).toContainText('2/10');
 // A hover back west of the node would reverse the road; the preview refuses it.
 await mapPick(page,worldPoint(15,12),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.roadReversal);
 await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','0');
 // Straight down the screen from the node is a diagonal; its staircase begins south instead of reversing.
 await mapPick(page,worldPoint(15,14),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.railLegal);
 await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','8');
 await assertSaveBytes(await bytes(page),initial,{phase:'road node review',peer:'owner'});
 const response=page.waitForResponse(r=>r.url().includes('/api/railway/preview')&&r.request().postDataJSON().to.y===15);
 // (16,15) snaps south of the node to (17,15). A plain click after Shift-clicked
 // nodes builds the reviewed route at once, without the Confirm step.
 expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(16,15)))).type).toBe('accepted');
 const preview=await (await response).json();
 expect(preview.query.via).toEqual([{x:17,y:12,z:2}]);
 expect(preview.query.to).toEqual({x:17,y:15,z:2});
 expect(preview.cells.map((c:any)=>[c.position.x,c.position.y])).toEqual([[14,12],[15,12],[16,12],[17,12],[17,13],[17,14],[17,15]]);
 const built=await sessions.checkpoint(owner,'road with corner built');
 await assertCanonicalState(built.mixed!.voxels.filter(v=>v.traffic?.road).map(v=>[v.position.x,v.position.y]).sort(),
  [[14,12],[15,12],[16,12],[17,12],[17,13],[17,14],[17,15]],{phase:'road node voxels',peer:'owner'});
 await expect(page.getByTestId('rail-nodes')).toContainText('0/10');
});

test('A plain click on the start closes and builds a road loop after Shift-clicked nodes',async({page,sessions})=>{
 const t=strings('en');
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat road loop seed');
 await ready(page);
 await openTask(page,'road');
 await mapPick(page,worldPoint(14,12));
 for(const [x,y] of [[17,12],[17,14],[14,14]])await mapPick(page,worldPoint(x,y),'shift');
 await expect(page.getByTestId('rail-nodes')).toContainText('4/10');
 expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(14,12)))).type).toBe('accepted');
 const built=await sessions.checkpoint(owner,'road loop built');
 const loop=[[14,12],[14,13],[14,14],[15,12],[15,14],[16,12],[16,14],[17,12],[17,13],[17,14]];
 await assertCanonicalState(built.mixed!.voxels.filter(v=>v.traffic?.road).map(v=>[v.position.x,v.position.y]).sort(),loop,{phase:'road loop voxels',peer:'owner'});
 // Every loop cell joins exactly two neighbours: the start is a corner, not a dead end.
 for(const v of built.mixed!.voxels.filter(v=>v.traffic?.road))expect(v.traffic!.road!.edges.toString(2).replaceAll('0','').length,`${v.position.x},${v.position.y}`).toBe(2);
 await expect(page.getByTestId('rail-nodes')).toContainText('0/10');
});

test('A diagonal road is built and removed with two clicks',async({page,sessions})=>{
 const t=strings('en');
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat diagonal road seed');
 await ready(page);
 await openTask(page,'road');
 await chooseCatalog(page,diagonalStyle,{keepOpen:true});
 const catalog=page.locator('#building-catalog');
 await expect(catalog.locator('.catalog-tag')).toHaveText([t.roadDiagonalTag,t.roadDiagonalTag]);
 await catalog.getByRole('searchbox').fill('diagonal');
 await expect(catalog.locator('.catalog-item-main strong')).toHaveText([...diagonalNames.en]);
 await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/road-diagonal-catalog.png`});
 await catalog.getByRole('searchbox').fill('');
 await catalog.getByRole('button',{name:t.closeCatalog,exact:true}).click();
 // Every style runs diagonally; the tag tells which ones have pictures for it.
 await chooseCatalog(page,a3);
 await mapPick(page,worldPoint(14,11));
 await mapPick(page,worldPoint(17,13),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.railLegal);
 await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','7');
 await page.keyboard.press('Escape');
 await chooseCatalog(page,diagonalStyle);

 // (17,13) is nearest to the diagonal through (17,14).
 await mapPick(page,worldPoint(14,11));
 await mapPick(page,worldPoint(17,13),'hover');
 await expect(page.getByTestId('rail-status')).toHaveText(t.railLegal);
 await expect(canvas(page)).toHaveAttribute('data-road-ghost-cells','7');
 expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(17,13)))).type).toBe('accepted');
 const built=await sessions.checkpoint(owner,'diagonal road built');
 await assertCanonicalState(built.mixed!.voxels.filter(v=>v.traffic?.road).map(v=>[v.position.x,v.position.y,v.traffic!.road!.edges]).sort(),
  [[14,11,4],[15,11,80],[15,12,5],[16,12,80],[16,13,5],[17,13,80],[17,14,1]],{phase:'diagonal road voxels',peer:'owner'});
 await waitForMapDraw(page);
 await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/road-diagonal-built.png`});

 await field(page,t.roadAction).selectOption('remove');
 await mapPick(page,worldPoint(17,14));
 expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(14,11)))).type).toBe('accepted');
 const removed=await sessions.checkpoint(owner,'diagonal road removed');
 expect(removed.mixed!.voxels.filter(v=>v.traffic?.road)).toHaveLength(0);

 // Streets on both sides of a diagonal: the picture shows the joins, and the ordinary tiles elsewhere.
 await field(page,t.roadAction).selectOption('lay');
 for(const [style,x,name] of [[diagonalStyle,12,'joined'],[diagonalOneLane,16,'joined-onelane']] as const){
  await chooseCatalog(page,style);
  await mapPick(page,worldPoint(x,11));
  for(const [dx,y] of [[2,11],[5,14]])await mapPick(page,worldPoint(x+dx,y),'shift');
  expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(x+5,16)))).type).toBe('accepted');
  const joined=await sessions.checkpoint(owner,`streets joined by a diagonal road ${name}`);
  expect(joined.mixed!.voxels.filter(v=>v.traffic?.road?.definition.contributionId===style)).toHaveLength(11);
  // A branch makes the end of the diagonal a junction.
  await mapPick(page,worldPoint(x+5,14));
  expect((await owner.actionReceipt(()=>mapPick(page,worldPoint(x+7,14)))).type).toBe('accepted');
  await waitForMapDraw(page);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/road-diagonal-${name}.png`});
 }
});
