import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {closeMenus,closePanel,openMenu,openPanel,ready,setHeightCut} from './browser-helpers.ts';
import {menuBar,menuBarOf} from '../../src/lib/game-ui.ts';
// P9-03 (MAN-A01): ExAV's seven menus in source order under four launchers (command-bar
// buttons where they fit, Menu ▾ listing them on narrow layouts); every tool
// strip task opens the same task and options from it; Ctrl+Q/Ctrl+M are the only
// shortcuts. Uses the committed P8-12 bank world (a mixed railway world with bank,
// shares and trains) so every railway, city and economy destination is live.
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const delivery=JSON.parse(readFileSync('../doc/parity/workflow-delivery.json','utf8')).slices['P9-03'];
const save=readFileSync('tests/fixtures/bank-v16.json');
const groups=['file','view','rail','road','construction','settings','help'];
const headings=['menuFile','view','menuRail','menuRoad','menuConstruction','settings','help'];
const heading=(group:string)=>headings[groups.indexOf(group)];
const launchers=menuBar.map(b=>b.labelKey as string);
// Recorded production order per group (optional-set credits expand per enabled pack).
const recorded=(group:string)=>delivery.menu.find((g:{group:string})=>g.group===group).sources.map((s:{source:string})=>s.source) as string[];

const menu=(p:Page)=>p.locator('#game-menu');
const item=(p:Page,source:string)=>menu(p).locator(`button[data-menu-source~="${source}"]`);
const groupOf=(source:string)=>delivery.menu.find((g:{sources:{source:string}[]})=>g.sources.some(s=>s.source===source)).group;
async function choose(p:Page,_t:Record<string,string>,source:string,tap=false){
 await openMenu(p,groupOf(source),tap);
 const button=item(p,source);await button.scrollIntoViewIfNeeded();
 if(tap)await button.tap();else await button.click();
 await expect(menu(p)).toHaveCount(0);
}
const pressed=(p:Page)=>p.locator('.tool-strip button[aria-pressed="true"]');
async function closeCard(p:Page){
 // Escape from the canvas returns any task to Inspect; then close panels/catalog.
 for(let i=0;i<3;i++){await p.locator('canvas.world-canvas').focus();await p.keyboard.press('Escape');}
 await expect(pressed(p)).toHaveAttribute('aria-label',texts[0].referenceInspect);
}

test('Save image of entire map exports the full map at native scale and full height', async ({page,sessions},testInfo) => {
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);
 await sessions.replaceSave(owner,save,'Map export world');
 const canvas=page.locator('canvas.world-canvas');
 await expect(canvas).toHaveAttribute('data-terrain-cut','63');

 async function downloadMap(filename:string) {
  await openMenu(page,'file');
  const command=item(page,'port:download-map');
  await expect(command).toHaveAccessibleName('Save image of entire map');
  const download=page.waitForEvent('download');
  await command.click();
  const png=await download;
  expect(png.suggestedFilename()).toMatch(/^City state_\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}Z\.png$/);
  const path=testInfo.outputPath(filename);
  await png.saveAs(path);
  return readFileSync(path);
 }

 const full=await downloadMap('full-map.png');
 expect([...full.subarray(0,8)]).toEqual([137,80,78,71,13,10,26,10]);
 expect(full.readUInt32BE(16)).toBeGreaterThanOrEqual(80*32);
 const zoom=await canvas.getAttribute('data-zoom');
 await page.getByRole('button',{name:texts[0].zoomIn,exact:true}).click();
 await expect(canvas).not.toHaveAttribute('data-zoom',zoom!);
 await setHeightCut(page,0);
 await expect(canvas).toHaveAttribute('data-terrain-cut','0');
 const cut=await downloadMap('full-map-with-height-cut.png');
 expect(cut.equals(full)).toBe(true);
 await expect(canvas).toHaveAttribute('data-terrain-cut','0');
});

test('P9-16 panel and catalog focus returns from fields and dialogs in EN/JA', async ({page,browser,baseURL,sessions}) => {
 test.setTimeout(120000);
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);
 await sessions.replaceSave(owner,save,'P9-16 focus world');
 for(const [width,height,t] of [[1280,900,texts[0]],[360,780,texts[0]]] as const){
  await page.setViewportSize({width,height});
  await openPanel(page,'view');
  await expect(page.locator('#primary-panel h2')).toBeFocused();
  await page.getByLabel(t.showTrees,{exact:true}).focus();
  await page.keyboard.press('Escape');
  await expect(page.locator('#primary-panel')).toHaveCount(0);
  await expect(width===360?page.locator('.game-launcher'):page.locator('.menu-bar [data-menu-launcher="game"]')).toBeFocused();
  await openMenu(page,'view');
  await menu(page).getByRole('button',{name:t.buildings,exact:true}).click();
  const catalog=page.locator('#building-catalog');
  await expect(catalog).toBeVisible();
  await catalog.locator('input[type="search"]').focus();
  await page.keyboard.press('Escape');
  await expect(catalog).toHaveCount(0);
  await expect(width===360?page.locator('.game-launcher'):page.locator('.menu-bar [data-menu-launcher="view"]')).toBeFocused();
  await openMenu(page,'help');
  await menu(page).getByRole('button',{name:t.menuAbout,exact:true}).click();
  const about=page.locator('dialog.decision-dialog');
  await expect(about).toBeVisible();
  await expect(about).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(about).toHaveCount(0);
  await expect(width===360?page.locator('.game-launcher'):page.locator(`.menu-bar [data-menu-launcher="${menuBarOf('help').id}"]`)).toBeFocused();
 }
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:360,height:780},isMobile:true,hasTouch:true});
 try {
  const jaPage=await context.newPage();
  await jaPage.goto('/');await ready(jaPage,'ja');
  await openPanel(jaPage,'view','ja');
  await expect(jaPage.locator('#primary-panel h2')).toBeFocused();
  await jaPage.getByLabel(texts[1].showTrees,{exact:true}).focus();
  await jaPage.keyboard.press('Escape');
  await expect(jaPage.locator('#primary-panel')).toHaveCount(0);
  await expect(jaPage.locator('.game-launcher')).toBeFocused();
 } finally {await context.close();}
});

test('P9-03 menus: source menu bar order, toolbar/menu equivalence with modes, icons, Ctrl+Q/Ctrl+M, narrow JA touch Observer',
 async({page,browser,baseURL,sessions},testInfo)=>{
 test.setTimeout(240000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.setViewportSize({width:1280,height:900});
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,save,'P9-03 bank world');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');

  // 1. Four launchers over the seven source menus in ExAV merge order; each opens only
  // its own menus, each under its source heading when it holds more than one, items in
  // the recorded order. The bar fits in EN and JA down to the 1100 px breakpoint.
  const bar=page.locator('.menu-bar button');
  await expect(page.locator('.command-bar .game-launcher')).toBeHidden();
  await expect(bar).toHaveText(launchers.map(k=>`${en[k]} ▾`));
  for(const entry of menuBar){
   const launcher=page.locator(`.menu-bar [data-menu-launcher="${entry.id}"]`);
   await launcher.click();
   await expect(menu(page)).toHaveAttribute('aria-label',en[entry.labelKey]);
   await expect(launcher).toHaveAttribute('aria-expanded','true');
   await expect(menu(page).locator('[data-menu-group]')).toHaveCount(entry.groups.length);
   await expect(menu(page).locator('h3')).toHaveText(entry.groups.length>1?entry.groups.filter(g=>g!=='file').map(g=>en[heading(g)]):[]);
   for(const group of entry.groups){
    const section=menu(page).locator(`[data-menu-group="${group}"]`);
    await expect(section).toHaveAccessibleName(en[heading(group)]);
    const shown=await section.locator('button').evaluateAll(b=>b.map(e=>e.getAttribute('data-menu-source')!.split(' ')));
    expect(shown.flat(),group).toEqual(recorded(group));
   }
   // A menu fits without scrolling on a desktop window and stays inside the stage.
   expect(await menu(page).evaluate(e=>e.scrollHeight<=e.clientHeight),entry.id).toBe(true);
   const box=(await menu(page).boundingBox())!;expect(box.x+box.width).toBeLessThanOrEqual(1280);
   await page.keyboard.press('Escape');await expect(menu(page)).toHaveCount(0);
   await expect(launcher).toBeFocused();
  }
  // Shortcuts are announced, not part of the item name.
  await openMenu(page,'file');
  await expect(item(page,'menuQuit')).toHaveAttribute('aria-keyshortcuts','Control+Q');
  await expect(item(page,'menuQuit')).toHaveAccessibleName(en.leaveGame);
  // Ctrl+M has no item since View → Map went (P9-03-A14).
  await openMenu(page,'view');
  await expect(menu(page).locator('button[aria-keyshortcuts]')).toHaveCount(0);
  // The Station list icon loads after its label.
  // Trailing, so every label keeps the same start edge.
  for(const [source,width,height] of [
   ['port:stations',32,24],
  ] as const){
   const icon=item(page,source).locator('img.menu-icon');
   await expect(icon).toHaveAttribute('alt','');
   expect(await icon.evaluate(i=>(i as HTMLImageElement).complete&&(i as HTMLImageElement).naturalWidth)).toBe(width);
   const box=(await icon.boundingBox())!,label=(await item(page,source).locator('.menu-label').boundingBox())!;
   expect(box.height).toBe(height);expect(box.x).toBeGreaterThan(label.x);
   expect(label.x).toBe((await item(page,'menuItem_balanceSheet').locator('.menu-label').boundingBox())!.x);
  }
  // The bank's and the securities company's logos are in their windows.
  for(const source of ['plugins/jp.co.tripod.chiname.financial.bank/BankPlugIn.cs','plugins/jp.co.tripod.chiname.financial.stockmarket/StockMarketPlugIn.cs'])
   await expect(item(page,source).locator('img')).toHaveCount(0);
  await page.screenshot({path:testInfo.outputPath('menu-en-desktop.png'),clip:{x:0,y:0,width:1280,height:720}});
  await closeMenus(page);
  for(const [width,t] of [[1280,en],[1100,en],[1100,ja]] as const){
   await page.setViewportSize({width,height:900});
   if(t===ja){await openPanel(page,'settings');await page.getByLabel(en.language,{exact:true}).selectOption('ja');await closePanel(page);}
   await expect(page.locator('.menu-bar button')).toHaveText(launchers.map(k=>`${t[k]} ▾`));
   expect(await page.locator('.command-bar').evaluate(e=>e.scrollWidth<=e.clientWidth),`${width} ${t===ja?'ja':'en'}`).toBe(true);
  }
  await openPanel(page,'settings','ja');await page.getByLabel(ja.language,{exact:true}).selectOption('en');await closePanel(page);
  await page.setViewportSize({width:1280,height:900});

  // 2. Every tool strip task and its menu item open the same task (same pressed button).
  const strip=await page.locator('.tool-strip button[aria-pressed]').evaluateAll(b=>b.map(e=>e.getAttribute('aria-label')!));
  for(const pair of delivery.toolbar.filter((p:{menu:string|null;port:string})=>p.menu&&p.port!=='fleet') as {toolbar:string;port:string;menu:string}[]){
   await choose(page,en,pair.menu);
   const viaMenu=await pressed(page).getAttribute('aria-label');
   expect(strip,pair.toolbar).toContain(viaMenu);
   await closeCard(page);
   await page.locator('.tool-strip').getByRole('button',{name:viaMenu!,exact:true}).click();
   await expect(pressed(page),pair.toolbar).toHaveAttribute('aria-label',viaMenu!);
   // A menu item opens (never toggles off) a task that is already active.
   await choose(page,en,pair.menu);await expect(pressed(page)).toHaveAttribute('aria-label',viaMenu!);
   await closeCard(page);
  }

  // 3. Folded items (P9-03-A14): one item opens the task as it is, and the task offers the source modes.
  await choose(page,en,'menuItem_stationPassageway');
  await expect(page.getByRole('tab',{name:en.passageTab,exact:true})).toBeVisible();
  await closeCard(page);
  await choose(page,en,'menuItem_landProperty');
  await expect(page.getByLabel(en.landAction,{exact:true}).locator('option[value="cover"]')).toHaveCount(1);
  await closeCard(page);
  await choose(page,en,'plugins/org.kohsuke.freetrain.terrain.terrace/src/TerraceContributionImpl.cs');
  await expect(page.getByLabel(en.terrainScope,{exact:true}).locator('option[value="terrace"]')).toHaveCount(1);
  await closeCard(page);
  await choose(page,en,'plugins/SpeedLimit/MenuContributionImpl.cs#2');
  await expect(page.getByLabel(en.speedSection,{exact:true})).toBeVisible();await expect(page.getByLabel(en.railAction,{exact:true})).toBeVisible();
  await closeCard(page);
  await choose(page,en,'plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs');
  await expect(page.getByRole('region',{name:en.roadCarTask})).toBeVisible();
  await closeCard(page);
  await choose(page,en,'plugins/org.kohsuke.freetrain.soccerStadium/src/ContributionImpl.cs');
  await expect(pressed(page)).toHaveAttribute('data-tools','city stadium');
  await closeCard(page);
  for(const [source,tab] of [['menuItem_TrainPlacement',en.ownedStock],['{CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}',en.controllerManager],['menuItem_TrainTrading',en.stockPurchase]] as const){
   await choose(page,en,source);
   await expect(page.locator('#primary-panel h2')).toHaveText(en.fleet);
   await expect(page.locator('#primary-panel').getByRole('button',{name:new RegExp('^'+tab.replace(/[()]/g,'\\$&'))})).toHaveAttribute('aria-pressed','true');
  }
  // P9-03-A12: each train tool strip button opens the page its Railway item opens.
  await page.locator('#primary-panel .panel-title button:last-child').click();
  for(const [label,tab] of [[en.trainPlacementTool,en.ownedStock],[en.trainTradingTool,en.stockPurchase],[en.trainDiagramTool,en.controllerManager]] as const){
   await page.locator('.tool-strip').getByRole('button',{name:label,exact:true}).click();
   await expect(page.locator('#primary-panel').getByRole('button',{name:new RegExp('^'+tab)})).toHaveAttribute('aria-pressed','true');
  }
  await page.locator('#primary-panel .panel-title button:last-child').click();

  // 4. Panel items: the panel named by the item toggles; other items open it.
  for(const [source,heading] of [['menuItem_balanceSheet',en.balanceSheet],['plugins/jp.co.tripod.chiname.financial.bank/BankPlugIn.cs',en.bankCounter],
   ['plugins/jp.co.tripod.chiname.financial.stockmarket/StockMarketPlugIn.cs',en.sharesMarket],['menuItem_trainTracking',en.trainInformation],['menuItem_option',en.gameOptions]] as const){
   await choose(page,en,source);await expect(page.locator('#primary-panel h2')).toHaveText(heading);
  }
  // The Train information panel replaces the Display panel's train section (P9-03-A14).
  await choose(page,en,'menuItem_trainTracking');await expect(page.locator('#primary-panel').getByLabel(en.trainSelect,{exact:true})).toBeVisible();
  await choose(page,en,'plugins/org.kohsuke.freetrain.rail.electricPole/src/MenuContributionImpl.cs#hide');await expect(page.locator('#primary-panel h2')).toHaveText(en.display);
  await expect(page.locator('#primary-panel .train-information')).toHaveCount(0);
  await expect(page.getByLabel(en.showPoles,{exact:true})).toBeVisible();

  // 5. Ctrl+M focuses the one map view from a panel field (modifiers: menu-registry.test.ts).
  await page.getByLabel(en.showPoles,{exact:true}).focus();
  await page.keyboard.press('Control+m');await expect(page.locator('canvas.world-canvas')).toBeFocused();
  await expect(page.locator('#primary-panel h2')).toHaveText(en.display);
  // Keyboard: Enter opens a launcher's menu; arrows, Home and End move inside it;
  // Left/Right move to the neighbouring menu; Escape returns to its launcher.
  const file=page.locator('.menu-bar [data-menu-launcher="game"]');
  await file.focus();await page.keyboard.press('Enter');
  await expect(item(page,'menuItem_File_New')).toBeFocused();
  await page.keyboard.press('End');await expect(menu(page).locator('button').last()).toBeFocused();
  await page.keyboard.press('Home');await expect(item(page,'menuItem_File_New')).toBeFocused();
  await page.keyboard.press('ArrowRight');await expect(item(page,'menuItem_balanceSheet')).toBeFocused();
  await page.keyboard.press('ArrowLeft');await page.keyboard.press('ArrowLeft');
  await expect(menu(page)).toHaveAttribute('aria-label',en.menuConstruction);
  await page.keyboard.press('Escape');await expect(page.locator('.menu-bar [data-menu-launcher="construction"]')).toBeFocused();
  // Pressing an open menu's launcher closes it.
  await file.click();await expect(menu(page)).toBeVisible();await file.click();await expect(menu(page)).toHaveCount(0);

  // 6. JA narrow touch Observer: Menu ▾ lists the four launchers; each opens with Back
  // and its source headings, every item reachable at 44 px, tasks disabled.
  await expect(peer.locator('.menu-bar')).toBeHidden();
  const game=peer.locator('.command-bar .game-launcher');
  await game.tap();
  await expect(menu(peer).locator('[data-menu-open]')).toHaveText(launchers.map(k=>`${ja[k]}▸`));
  await menu(peer).screenshot({path:testInfo.outputPath('menu-ja-narrow-list.png')});
  const viewport=peer.viewportSize()!;
  for(const entry of menuBar){
   await menu(peer).locator(`[data-menu-open="${entry.id}"]`).tap();
   await expect(menu(peer)).toHaveAttribute('aria-label',ja[entry.labelKey]);
   await expect(menu(peer).locator('h3')).toHaveText(entry.groups.filter(g=>g!=='file').map(g=>ja[heading(g)]));
   const menuBox=(await menu(peer).boundingBox())!;
   expect(menuBox.x+menuBox.width).toBeLessThanOrEqual(viewport.width);
   for(const button of await menu(peer).locator('.menu-group button').all()){
    await button.scrollIntoViewIfNeeded();
    const box=(await button.boundingBox())!;
    expect(box.y).toBeGreaterThanOrEqual(menuBox.y-1);expect(box.y+box.height).toBeLessThanOrEqual(menuBox.y+menuBox.height+1);
    expect(box.height).toBeGreaterThanOrEqual(44);expect(box.x+box.width).toBeLessThanOrEqual(viewport.width);
   }
   if(entry.id==='construction')await menu(peer).screenshot({path:testInfo.outputPath('menu-ja-narrow-observer.png')});
   await menu(peer).locator('.menu-back').tap();
   await expect(menu(peer).locator(`[data-menu-open="${entry.id}"]`)).toBeVisible();
  }
  // Escape from a submenu returns to the list, then closes to Menu ▾.
  await menu(peer).locator('[data-menu-open="view"]').tap();
  await peer.keyboard.press('Escape');await expect(menu(peer).locator('[data-menu-open="view"]')).toBeFocused();
  await peer.keyboard.press('Escape');await expect(menu(peer)).toHaveCount(0);await expect(game).toBeFocused();
  for(const pair of delivery.toolbar.filter((p:{menu:string|null;port:string})=>p.menu&&p.port!=='fleet') as {menu:string}[]){
   await openMenu(peer,groupOf(pair.menu),true);await expect(item(peer,pair.menu)).toBeDisabled();
  }
  await openMenu(peer,'view',true);
  await expect(item(peer,'core/world/development/LandValueInspectorPlugin.cs')).toBeEnabled();
  await item(peer,'plugins/jp.co.tripod.chiname.financial.bank/BankPlugIn.cs').tap();
  await expect(peer.locator('#primary-panel h2')).toHaveText(ja.bankCounter);
  await choose(peer,ja,'menuItem_TrainTrading',true);
  await expect(peer.locator('#primary-panel h2')).toHaveText(ja.fleet);
  await expect(peer.locator('#primary-panel').getByRole('button',{name:ja.stockPurchase,exact:true})).toHaveAttribute('aria-pressed','true');

  // 7. Ctrl+Q leaves the game (File → 終了): the peer is signed out, the Owner stays.
  await peer.locator('canvas.world-canvas').focus();await peer.keyboard.press('Control+q');
  await expect(peer.getByLabel(ja.operatorSecret,{exact:true})).toBeVisible();
  await expect(peer.locator('.command-bar')).toHaveCount(0);
  await expect(page.getByTestId('connection')).toHaveText(en.ready);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
