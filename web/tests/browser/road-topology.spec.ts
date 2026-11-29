import {readFileSync} from 'node:fs';
import {assertCanonicalState,assertSaveBytes} from './assertions.ts';
import {exposeMapPoint,ready,savedMixed} from './browser-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {browserFixture} from './generated-fixtures.ts';
import {projectMapPoint,waitForMapDraw} from './map-picking.ts';

const strings=(locale:string)=>JSON.parse(readFileSync(`src/locales/${locale}/app.json`,'utf8'));
const bytes=async(page:Page)=>(await page.request.get('/api/saves/download')).body();
const button=(page:Page,name:string)=>page.getByRole('button',{name,exact:true});
const field=(page:Page,name:string)=>page.getByLabel(name,{exact:true});
const canvas=(page:Page)=>page.locator('canvas.world-canvas');
const a3='{8DB8AF0F-B615-4BC1-8160-9706FDF6FB6B}';

for(const locale of ['en','ja'])test(`P7-21 road route ${locale} reviews, commits, removes and reopens`,async({page,browser,baseURL,sessions})=>{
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
   else await button(page,t.roadTask).click();
   await expect(page.getByRole('region',{name:t.roadTask})).toBeVisible();
  };
  const mapPick=async(x:number,y:number)=>{
   await waitForMapDraw(page);
   const {point}=await projectMapPoint(page,{x:16*(x-15+y)+16,y:8*(y-x+15)-32+8});
   const p=await exposeMapPoint(page,point);
   await page.mouse.click(p.x,p.y);
  };
  const coordinateQuote=async(ax:number,ay:number,bx:number,by:number)=>{
   for(const [label,v] of [[t.railFromX,ax],[t.railFromY,ay],[t.railToX,bx],[t.railToY,by],[t.buildLevel,2]] as const)
    await field(page,label).fill(String(v));
   await button(page,t.railCheck).click();
  };
  const confirm=button(page,t.confirmRoad);
  await selectRoad();
  await expect(field(page,t.roadStyle).locator('option')).toHaveCount(3);
  await field(page,t.roadStyle).selectOption(a3);
  if(keyboard)await coordinateQuote(14,12,16,14);
  else {
   await mapPick(14,12);
   await mapPick(16,14);
  }
  await expect(confirm).toBeEnabled();
  await expect(page.getByTestId('rail-route')).toHaveText('14, 12, 2 → 16, 12, 2');
  await expect(page.getByTestId('rail-cost')).toContainText('900,000');
  await assertSaveBytes(await bytes(page),initial,{phase:'road review',peer:'owner'});
  await canvas(page).focus();
  await page.keyboard.press('Escape');
  await expect(confirm).toBeDisabled();
  await coordinateQuote(14,12,16,14);
  await expect(confirm).toBeEnabled();
  await canvas(page).focus();
  expect((await owner.actionReceipt(()=>page.keyboard.press('Enter'))).type).toBe('accepted');
  const built=await sessions.checkpoint(owner,'road built');
  const roads=built.mixed!.voxels.filter(v=>v.traffic?.road);
  await assertCanonicalState(roads.map(v=>[v.position.x,v.position.y,v.traffic!.road!.edges,v.traffic!.road!.definition.recipeId]),
   [[14,12,4,a3],[15,12,68,a3],[16,12,64,a3]],{phase:'saved road masks',peer:'owner'});
  await expect(canvas(peer)).toHaveAttribute('data-render-revision',built.revision);
  await expect(canvas(peer)).toHaveAttribute('data-presentation','ready');
  const save=await bytes(page);
  await sessions.replaceSave(owner,save,'road reopened');await ready(page,locale);
  await assertSaveBytes(await bytes(page),save,{phase:'road reopen',peer:'owner'});
  await selectRoad();
  await field(page,t.roadAction).selectOption('remove');
  await coordinateQuote(16,12,14,12);
  await expect(page.getByTestId('rail-cost')).toContainText('900,000');
  expect((await owner.actionReceipt(()=>confirm.click())).type).toBe('accepted');
  const removed=await sessions.checkpoint(owner,'road removed');
  expect(removed.mixed!.voxels.filter(v=>v.traffic?.road)).toHaveLength(0);
  await expect(canvas(peer)).toHaveAttribute('data-render-revision',removed.revision);
  await assertCanonicalState((await savedMixed(page)).accounts.transactions.slice(journal).map(a=>a.expenditure),
   ['900000','900000'],{phase:'one charge per road command',peer:'owner'});
 }finally{await peer.close();}
});
