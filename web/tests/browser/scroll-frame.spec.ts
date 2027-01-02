import {readFileSync} from 'node:fs';
import {test,expect,type Locator,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,evidenceDirectory,openPanel,ready} from './browser-helpers.ts';
// The shared scroll bar (ScrollFrame.svelte) on a panel list, the building catalog, its tree and the news log.
test.use({newsTicker:true});
const frameOf=(list:Locator)=>list.locator('xpath=..'),barOf=(list:Locator)=>frameOf(list).locator('> .scroll-bar');
const top=(list:Locator)=>list.evaluate(e=>e.scrollTop),range=(list:Locator)=>list.evaluate(e=>e.scrollHeight-e.clientHeight);
/** A bar beside the frame, as tall as it, exactly while there is more to scroll. */
async function barFits(list:Locator){
 await expect.poll(async()=>await range(list)>1===(await barOf(list).count()>0)).toBe(true);
 if(await range(list)<=1)return false;
 const [a,b]=await Promise.all([list,barOf(list)].map(async l=>(await l.boundingBox())!));
 expect(b.width).toBe(14);expect(b.x).toBeGreaterThanOrEqual(a.x+a.width-1);expect(Math.abs(b.height-a.height)).toBeLessThanOrEqual(1);
 return true;
}
async function thumbEnds(list:Locator){
 const bar=(await barOf(list).boundingBox())!,thumb=barOf(list).locator('.scroll-thumb');
 await list.evaluate(e=>{e.scrollTop=0;});await expect.poll(async()=>Math.abs((await thumb.boundingBox())!.y-bar.y)<=2).toBe(true);
 await list.evaluate(e=>{e.scrollTop=e.scrollHeight;});await expect.poll(async()=>{const t=(await thumb.boundingBox())!;return Math.abs(t.y+t.height-bar.y-bar.height)<=2;}).toBe(true);
 await list.evaluate(e=>{e.scrollTop=0;});
}
async function market(page:Page){
 const before=await state(page),response=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:readFileSync('tests/fixtures/stock-market-v16.json')});
 expect(response.ok(),await response.text()).toBe(true);
}

test('shared scroll bar EN desktop: visible while there is more, wheel, drag, track and thumb ends',async({page})=>{
 test.setTimeout(90000);
 const evidence=await evidenceDirectory('scroll-frame'),errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await page.setViewportSize({width:1280,height:900});await page.goto('/');await ready(page);await market(page);await ready(page);
 await openPanel(page,'shares');
 const shares=page.locator('.shares-list');expect(await barFits(shares)).toBe(true);await thumbEnds(shares);
 await page.screenshot({path:`${evidence}/shares.png`});
 // The wheel over the list and over the bar.
 const bar=barOf(shares),thumb=bar.locator('.scroll-thumb');
 await shares.hover();await page.mouse.wheel(0,60);await expect.poll(()=>top(shares)).toBeGreaterThan(0);
 const over=await top(shares);await bar.hover();await page.mouse.wheel(0,60);await expect.poll(()=>top(shares)).toBeGreaterThan(over);
 // Dragging the thumb to the end shows the last row, and leaves focus alone.
 const focus=await page.evaluate(()=>document.activeElement?.tagName),t=(await thumb.boundingBox())!,b=(await bar.boundingBox())!;
 await page.mouse.move(t.x+7,t.y+t.height/2);await page.mouse.down();await page.mouse.move(t.x+40,b.y+b.height+50,{steps:6});await page.mouse.up();
 expect(Math.abs(await top(shares)-await range(shares))).toBeLessThanOrEqual(1);
 await expect(shares.locator('tbody tr').last()).toBeInViewport();expect(await page.evaluate(()=>document.activeElement?.tagName)).toBe(focus);
 // A click on the track above the thumb goes a page back.
 const end=await top(shares);await page.mouse.click(b.x+7,b.y+4);await expect.poll(()=>top(shares)).toBeLessThan(end);
 await closePanel(page);

 // The catalog and its tree; a search that fits the frame takes the bar away.
 await openPanel(page,'catalog');const catalog=page.locator('.catalog-content');
 expect(await barFits(catalog)).toBe(true);
 const tree=page.locator('.catalog-tree-region');if(!await tree.count())await page.locator('.catalog-tree-toggle').click();
 expect(await barFits(tree)).toBe(true);await page.screenshot({path:`${evidence}/catalog.png`});
 await page.locator('#building-catalog input[type="search"]').fill('no such building');await expect(barOf(catalog)).toHaveCount(0);
 await page.keyboard.press('Escape');

 // The news log is a textarea, whose text changes no element's size.
 await page.getByTestId('news-ticker-latest').click();const log=page.getByTestId('news-ticker-log');await expect(log).toBeVisible();
 await barFits(log);
 await log.evaluate(e=>{(e as HTMLElement).style.height='30px';(e as HTMLElement).style.minHeight='0';});
 await barFits(log);
 expect(errors).toEqual([]);
});

test('shared scroll bar JA 390 px touch: the bar shows without scrolling and a drag on it scrolls',async({page,browser,baseURL})=>{
 test.setTimeout(60000);
 const evidence=await evidenceDirectory('scroll-frame');await page.goto('/');await ready(page);await market(page);
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true}),peer=await context.newPage();
 try{
  await peer.goto('/');await ready(peer,'ja');await openPanel(peer,'shares','ja');
  const shares=peer.locator('.shares-list');expect(await barFits(shares)).toBe(true);
  expect(await peer.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);
  await barOf(shares).scrollIntoViewIfNeeded();const b=(await barOf(shares).boundingBox())!;
  await peer.touchscreen.tap(b.x+7,b.y+b.height-6);await expect.poll(()=>top(shares)).toBeGreaterThan(0);
  await peer.screenshot({path:`${evidence}/shares-ja-narrow.png`});
 }finally{await context.close();}
});

test('subsidiary trading keeps the timestamp and actions in view while the company list scrolls',async({page,sessions})=>{
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);
 await sessions.replaceSave(owner,readFileSync('tests/fixtures/subsidiary-market-v16.json'),'subsidiary market');
 await openPanel(page,'market');
 const market=page.getByTestId('subsidiary-market'),list=market.locator('.table-scroll');
 await expect(list.locator('tbody tr')).toHaveCount(2);
 await expect(barOf(list)).toHaveCount(0);
 const evidence=await evidenceDirectory('scroll-frame');
 for(const viewport of [{width:1280,height:320},{width:390,height:650}]){
  await page.setViewportSize(viewport);
  await expect(barOf(list)).toBeVisible();
  expect(await barFits(list)).toBe(true);
  const footer=market.locator('footer'),before=await footer.boundingBox();
  await list.evaluate(e=>{e.scrollTop=e.scrollHeight;});
  expect(await top(list)).toBeGreaterThan(0);
  await expect(list.locator('tbody tr').last()).toBeInViewport();
  expect(await footer.boundingBox()).toEqual(before);
  for(const id of ['market-observed','market-go','market-inspect','market-trade']){
   await expect(page.getByTestId(id)).toBeInViewport({ratio:1});
  }
  await market.screenshot({path:`${evidence}/market-${viewport.width}.png`});
  await list.getByRole('radio').last().check();
  await page.getByTestId('market-trade').click();
  await expect(page.getByTestId('market-confirm')).toBeInViewport({ratio:1});
  await expect(footer).toBeInViewport({ratio:1});
  await market.screenshot({path:`${evidence}/market-review-${viewport.width}.png`});
  await page.getByTestId('market-cancel').click();
  await list.evaluate(e=>{e.scrollTop=0;});
 }
});

test('train description: a bar for a long text, none for a short one, as the selected train changes',async({page})=>{
 test.setTimeout(60000);
 const evidence=await evidenceDirectory('scroll-frame');await page.setViewportSize({width:1280,height:900});await page.goto('/');await ready(page);
 await openPanel(page,'fleet');
 const text=page.locator('.stock-description'),choose=async(name:string)=>{await page.locator('.fleet-catalog .catalog-item-main').filter({hasText:name}).click();};
 await choose('Raicho');await expect(text).toContainText('Japanese National Railways');await barFits(text);await page.screenshot({path:`${evidence}/description-raicho.png`});
 await choose('Komachi');await expect(text).toContainText('Akita Shinkansen');await barFits(text);await page.screenshot({path:`${evidence}/description-komachi.png`});
 await choose('FT1');expect(await barFits(text)).toBe(false);
 // Optional sets have longer descriptions than the bundled ones. A long text at the real size:
 await text.evaluate(e=>{(e.firstChild as Text).data='A limited express with a long history on the main lines. '.repeat(12);});
 await expect(barOf(text)).toBeVisible();expect(await barFits(text)).toBe(true);await thumbEnds(text);
 await page.screenshot({path:`${evidence}/description.png`});
 // In a frame of one short line, whose size stays the same, the bar follows the selected train's text.
 await page.addStyleTag({content:'.scroll-frame:has(> .stock-description){width:170px}.scroll-frame > .stock-description{height:1.5em}'});
 for(let i=0;i<2;i++){
  await choose('Test train');await expect(barOf(text)).toBeVisible();
  await choose('FT1');await expect(text).toHaveText('This is a fictional train');await expect(barOf(text)).toHaveCount(0);
 }
});
