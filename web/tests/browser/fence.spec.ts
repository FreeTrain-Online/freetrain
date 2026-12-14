import {readFileSync} from 'node:fs';
import {assertCanonicalState,assertSaveBytes} from './assertions.ts';
import {closePanel,exposeMapPoint,openPanel,ready,savedMixed,chooseCatalog} from './browser-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {browserFixture} from './generated-fixtures.ts';
import {projectMapPoint,renderedTool,waitForMapDraw} from './map-picking.ts';

const hedge='{3C004934-9F91-46C1-C477-CA3AD090FC3A}-4';
const white='{3C004934-9F91-46C1-C477-CA3AD090FC3A}-1a';
const remover='{1CEA6341-70DA-4C06-C477-D67403CBD03E}';
const strings=(locale:string)=>JSON.parse(readFileSync(`src/locales/${locale}/app.json`,'utf8'));
const bytes=async(page:Page)=>(await page.request.get('/api/saves/download')).body();
const button=(page:Page,name:string)=>page.getByRole('button',{name,exact:true});
const field=(page:Page,name:string)=>page.getByLabel(name,{exact:true});
const canvas=(page:Page)=>page.locator('canvas.world-canvas');
type Labels=Record<string,string>;

async function enterFence(page:Page,t:Labels,style:string,layout:'line'|'rectangle'){
 if(await button(page,t.landTask).getAttribute('aria-pressed')!=='true')await button(page,t.landTask).click();
 await field(page,t.landAction).selectOption('fence');
 await chooseCatalog(page,style);
 await field(page,t.fenceShape).selectOption(layout);
}

async function coordinates(page:Page,t:Labels,ax:number,ay:number,ex:number,ey:number){
 for(const [label,value] of [[t.landAnchorX,ax],[t.landAnchorY,ay],[t.landEndX,ex],[t.landEndY,ey]] as const)
  await field(page,label).fill(String(value));
 await page.locator('.land-task form').getByRole('button',{name:t.fenceReview,exact:true}).click();
}

async function point(page:Page,x:number,y:number,offsetX:number,offsetY:number){
 await waitForMapDraw(page);
 const {point}=await projectMapPoint(page,{x:16*(x-15+y)+offsetX,y:8*(y-x+15)-32+offsetY});
 return exposeMapPoint(page,point);
}

test.use({hasTouch:true});
for(const locale of ['en','ja'])test(`P7-20 fences ${locale} perimeter, shared edge, alpha pick and exact checkpoint`,
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(120000);
 const t=strings(locale),en=strings('en'),ja=locale==='ja';
 if(ja)await page.setViewportSize({width:430,height:860});
 await page.addInitScript(l=>localStorage.setItem('freetrain-online.locale',l),locale);
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page,locale);await owner.ready();
 await sessions.replaceSave(owner,readFileSync(browserFixture('ricefield')),'flat fence seed');await ready(page,locale);
 const peer=await browser.newPage({baseURL});
 try{
  const operator=await sessions.observe(peer,'operator');await peer.goto('/');await ready(peer);await operator.ready();
  const initial=await bytes(page),initialJournal=(await savedMixed(page)).accounts.transactions.length;
  const confirm=button(page,t.fenceConfirm);
  // hover: a mouse only points at the far end, whose quote follows it (a click would build).
  const selectPoint=async(x:number,y:number,offsetX:number,offsetY:number,hover=false)=>{
   const p=await point(page,x,y,offsetX,offsetY);
   if(ja)await page.touchscreen.tap(p.x,p.y);else if(hover)await page.mouse.move(p.x,p.y);else await page.mouse.click(p.x,p.y);
  };
  const confirmByInput=async()=>{
   if(ja)return owner.actionReceipt(()=>confirm.tap());
   await canvas(page).focus();
   return owner.actionReceipt(()=>page.keyboard.press('Enter'));
  };
  await enterFence(page,t,hedge,'rectangle');
  await chooseCatalog(page,hedge,{count:17,art:true});
  await coordinates(page,t,16,14,14,12);
  await expect(canvas(page)).toHaveAttribute('data-fence-ghost-edges','12');
  await expect(page.getByTestId('land-amount')).toContainText('¥9');
  if(ja)await button(page,t.cancelPreview).tap();
  else {await canvas(page).focus();await page.keyboard.press('Escape');}
  await expect(confirm).toBeDisabled();
  await assertSaveBytes(await bytes(page),initial,{phase:'cancelled fence review',peer:'owner'});
  if(!ja){
   await coordinates(page,t,16,14,14,12);
   await expect(confirm).toBeEnabled();
   await openPanel(page,'settings');
   await field(page,en.language).selectOption('ja');
   const japanese=strings('ja');
   await expect(field(page,japanese.language)).toHaveValue('ja');
   await field(page,japanese.language).selectOption('en');
   await closePanel(page);
   await enterFence(page,t,hedge,'rectangle');
   await expect(confirm).toBeDisabled();
   await assertSaveBytes(await bytes(page),initial,{phase:'locale switch clears existing map draft',peer:'owner'});
  }
  await coordinates(page,t,16,14,14,12);
  await expect(canvas(page)).toHaveAttribute('data-fence-ghost-edges','12');
  await point(page,15,13,16,8);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/fence-${locale}-review.png`});
  expect((await confirmByInput()).type).toBe('accepted');
  let state=await sessions.checkpoint(owner,'perimeter committed');
  expect(state.mixed!.city!.fences).toHaveLength(12);
  await assertCanonicalState(state.mixed!.city!.fences.filter(f=>f.location.x===14&&f.location.y===12).map(f=>f.side).sort(),
   [0,3],{phase:'independent corner slots',peer:'owner'});

  await button(page,t.referenceInspect).click();
  await renderedTool(page,'inspect');
  // Zoom before targeting a specific opaque fence pixel with the touch input.
  if(ja)for(let i=0;i<3;i++)await button(page,t.zoomIn).tap();
  await expect(canvas(page)).toHaveAttribute('data-render-revision',state.revision);
  await expect(canvas(page)).toHaveAttribute('data-presentation','ready');
  await selectPoint(15,14,24.5,10.5);
  await expect(page.getByTestId('fence-selection')).toHaveText(`${t.fenceLowHedge} · ${t.signalSouth}`);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/fence-${locale}-placed.png`});
  await closePanel(page);

  await enterFence(peer,en,white,'line');
  await field(peer,en.fenceSide).selectOption({label:en.signalSouth});
  await coordinates(peer,en,14,11,16,11);
  await expect(peer.getByTestId('land-amount')).toContainText('¥0');
  expect((await operator.actionReceipt(()=>button(peer,en.fenceConfirm).click())).type).toBe('accepted');
  state=await sessions.checkpoint(owner,'opposite half of shared boundary');
  expect(state.mixed!.city!.fences).toHaveLength(15);
  await expect(canvas(page)).toHaveAttribute('data-render-revision',state.revision);

  await enterFence(page,t,remover,'line');
  await button(page,t.fencePick).click();
  await selectPoint(14,12,16,6);
  await selectPoint(16,12,16,6,true);
  await expect(canvas(page)).toHaveAttribute('data-fence-ghost-edges','3');
  await expect(page.getByTestId('land-amount')).toContainText('¥0');
  expect((await confirmByInput()).type).toBe('accepted');
  state=await sessions.checkpoint(owner,'same-side removal');
  const edges=state.mixed!.city!.fences;
  expect(edges).toHaveLength(12);
  expect(edges.filter(f=>f.side===2&&f.location.y===11&&f.definition.recipeId===white)).toHaveLength(3);
  expect(edges.filter(f=>f.side===0&&f.location.y===12)).toHaveLength(0);
  await expect(canvas(peer)).toHaveAttribute('data-render-revision',state.revision);
  await assertCanonicalState((await savedMixed(page)).accounts.transactions.slice(initialJournal).map(r=>r.expenditure),
   ['9'],{phase:'one perimeter charge',peer:'owner'});

  const saved=await bytes(page);
  await sessions.replaceSave(owner,saved,'fence save reopen');await ready(page,locale);
  await assertSaveBytes(await bytes(page),saved,{phase:'fence reopen',peer:'owner'});
  await sessions.restartCheckpoint(worldServer,[{session:owner},{session:operator}],'fence checkpoint restart');
  await ready(page,locale);await ready(peer);
  await assertSaveBytes(await bytes(page),saved,{phase:'fence restart',peer:'owner'});
  if(!ja){
   const observer=await browser.newPage({baseURL});
   try{
    expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
    await observer.goto('/');await ready(observer);
    await expect(button(observer,en.landTask)).toBeDisabled();
   }finally{await observer.close();}
  }
 }finally{await peer.close();}
});
