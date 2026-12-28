import {readFileSync} from 'node:fs';
import {assertCanonicalState,assertSaveBytes} from './assertions.ts';
import {closePanel,exposeMapPoint,ready,chooseCatalog} from './browser-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {browserFixture} from './generated-fixtures.ts';

const creekId='{25AA2C3E-2014-4134-A4FB-DAD90FDBC758}';
const bytes=async(page:Page)=>(await page.request.get('/api/saves/download')).body();

async function coordinates(page:Page, fields:[string,number][]){
  for(const [label,value] of fields)await page.getByLabel(label,{exact:true}).fill(String(value));
}

test.use({hasTouch:true});
for(const locale of ['en','ja'])test(`P7-19 decorative creek ${locale} generated route, owned crossing, removal and restart`,async({page,worldServer,sessions})=>{
  test.setTimeout(120000);
  const t=JSON.parse(readFileSync(`src/locales/${locale}/app.json`,'utf8'));
  if(locale==='ja')await page.setViewportSize({width:430,height:860});
  await page.addInitScript(l=>localStorage.setItem('freetrain-online.locale',l),locale);
  const owner=await sessions.observe(page,'owner');
  const button=(label:string)=>page.getByRole('button',{name:label,exact:true});
  const select=(label:string)=>page.getByLabel(label,{exact:true});
  await page.goto('/');await ready(page,locale);await owner.ready();
  await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat land seed');
  await ready(page,locale);
  const initial=await sessions.checkpoint(owner,'initial');
  await button(t.terrainTool).click();
  await button(t.enterAuthoring).click();
  expect((await owner.actionReceipt(()=>button(t.confirmAuthoringMode).click())).type).toBe('accepted');
  await select(t.terrainScope).selectOption('authoring');
  await select(t.cornerAction).selectOption('placeCreek');
  await coordinates(page,[[t.cornerX,14],[t.cornerY,12],[t.cornerZ,2],[t.rectangleEndX,16],[t.rectangleEndY,12]]);
  await button(t.previewDecorations).click();
  await expect(page.getByTestId('authoring-result')).toContainText(`${t.authoringCells}: 3`);
  expect((await owner.actionReceipt(()=>button(t.confirmTerrain).click())).type).toBe('accepted');
  const seeded=await sessions.checkpoint(owner,'unowned source route');
  await assertCanonicalState(seeded.terrain!.occupants.map(o=>o.creekConnections),[4,5,1],{phase:'source route bits',peer:'owner'});
  await assertCanonicalState(seeded.entities!.filter(e=>seeded.terrain!.occupants.some(o=>o.entityId===e.id)).map(e=>e.owned),[false,false,false],{phase:'unowned fixtures',peer:'owner'});
  expect(seeded.cash).toBe(initial.cash);
  await button(t.exitAuthoring).click();
  expect((await owner.actionReceipt(()=>button(t.confirmAuthoringMode).click())).type).toBe('accepted');

  await button(t.landTask).click();
  await select(t.landAction).selectOption('cover');
  await chooseCatalog(page,creekId,{art:true});
  const check=async(x:number,y:number,ex:number,ey:number)=>{
    await coordinates(page,[[t.landAnchorX,x],[t.landAnchorY,y],[t.landEndX,ex],[t.landEndY,ey]]);
    await page.locator('.land-task form').getByRole('button',{name:t.groundCheck,exact:true}).click();
    await expect(button(t.groundConfirm)).toBeEnabled();
  };
  const junctionPoint=()=>page.locator('canvas.world-canvas').evaluate(el=>{
    const rect=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),zoom=Number(el.dataset.zoom);
    return {x:rect.x+rect.width/2+(208-x)*zoom,y:rect.y+rect.height/2+(72-y)*zoom};
  });
  const before=await bytes(page);
  await check(15,13,15,11);
  await expect(page.getByTestId('land-amount')).toContainText('1,200,000');
  await button(t.cancelPreview).click();
  await assertSaveBytes(await bytes(page),before,{phase:'cancelled creek review',peer:'owner'});
  await exposeMapPoint(page,await junctionPoint());
  await check(15,13,15,11);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-creek-ghost-cells','3');
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/creek-${locale}-review.png`});
  const confirm=async()=>{
    if(locale==='ja')return owner.actionReceipt(()=>button(t.groundConfirm).tap());
    await page.locator('canvas.world-canvas').focus();
    return owner.actionReceipt(()=>page.keyboard.press('Enter'));
  };
  expect((await confirm()).type).toBe('accepted');
  const crossing=await sessions.checkpoint(owner,'owned crossing');
  const junction=crossing.terrain!.occupants.find(o=>o.creekConnections===15)!;
  expect(junction.kind).toBe('creek');
  expect(crossing.entities!.find(e=>e.id===junction.entityId)?.owned).toBe(true);
  await assertCanonicalState(crossing.terrain!.occupants.map(o=>o.creekConnections).sort((a,b)=>a-b),[1,2,4,8,15],{phase:'crossing bits',peer:'owner'});
  expect(crossing.terrain!.waterLevel).toBe(initial.terrain!.waterLevel);
  const saved=await bytes(page);
  await sessions.replaceSave(owner,saved,'reopen creek junction');
  await ready(page,locale);
  await sessions.restartCheckpoint(worldServer,[{session:owner}],'creek checkpoint restart');
  await ready(page,locale);
  await assertSaveBytes(await bytes(page),saved,{phase:'creek junction restart',peer:'owner'});

  await button(t.referenceInspect).click();
  const at=await exposeMapPoint(page,await junctionPoint());
  if(locale==='ja')await page.touchscreen.tap(at.x,at.y);else await page.mouse.click(at.x,at.y);
  await expect(page.getByTestId('terrain-surface')).toHaveText(t.terrainGround);await expect(page.getByTestId('ground-cover')).toHaveText(t.groundCreek);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/creek-${locale}-placed.png`});
  await closePanel(page);

  await button(t.landTask).click();
  await select(t.landAction).selectOption(locale==='en'?'removeCover':'bulldoze');
  await check(15,12,15,12);
  await expect(page.getByTestId('land-amount')).toContainText(locale==='en'?'¥0':'5,000,000');
  expect((await confirm()).type).toBe('accepted');
  const edited=await sessions.checkpoint(owner,'junction removed');
  await assertCanonicalState(edited.terrain!.occupants.map(o=>o.creekConnections).sort((a,b)=>a-b),[1,2,4,8],{phase:'edited bits',peer:'owner'});
});
