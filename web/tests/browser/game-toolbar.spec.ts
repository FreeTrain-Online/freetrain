import { readFileSync, writeFileSync } from 'node:fs';
import { wideMovingFleetSave } from '../helpers/moving-fleet-save.ts';
import { test, expect } from './fixtures.ts';
import { canonicalState, chooseClock, closeMenus, expectTask, fleetButton, openMenu, openPanel, openTask, ready, setGameSpeed, stripButton, stepClock, toolFlyout } from './browser-helpers.ts';
import { fit } from './layout-helpers.ts';

// P9-03-A12: ExAV's three train buttons (車両設置, 車両売買, ダイアグラム設定) open Trains on the
// page of their Rail menu items. Owner direction 30 December 2026: they are the toolbar of one Trains button.
test('the Trains button opens a toolbar of its pages in English and Japanese and returns focus on close', { tag: '@smoke' }, async ({ page }, testInfo) => {
  await page.goto('/'); await ready(page);
  const pages = { owned: ['Owned trains', '保有車両'], purchase: ['Buy trains', '車両購入'], controllers: ['Diagrams', 'ダイヤグラム管理'] } as const;
  const trains = fleetButton(page), flyout = toolFlyout(page), panel = page.locator('.primary-panel'), pressed = flyout.locator('button[aria-pressed="true"]');
  for (const locale of ['en', 'ja'] as const) {
    if (locale === 'ja') {
      await openPanel(page, 'settings');
      await page.getByLabel('Language', { exact: true }).selectOption('ja');
      await panel.locator('.panel-title button:last-child').click();
    }
    const i = locale === 'ja' ? 1 : 0, title = locale === 'ja' ? '列車' : 'Trains';
    const names = locale === 'ja' ? ['車両設置', '車両売買', 'ダイアグラム設定'] : ['Train placement', 'Train trading', 'Diagram settings'];
    await expect(trains).toHaveAccessibleName(title); await expect(trains).toHaveAttribute('title', title);
    const openPage = page.locator('.fleet-tabs button[aria-pressed="true"]');
    for (const width of [1280, 390]) {
      await page.setViewportSize({ width, height: 900 });
      await expect(trains).toHaveAttribute('aria-expanded', 'false'); await expect(trains).toHaveAttribute('aria-pressed', 'false');
      // The button opens the first page and the toolbar, in line with the button and on screen.
      await trains.click();
      await expect(panel.locator('h2')).toHaveText(title); await expect(openPage).toContainText(pages.owned[i]);
      await expect(trains).toHaveAttribute('aria-expanded', 'true'); await expect(trains).toHaveAttribute('aria-pressed', 'true');
      expect(await flyout.getByRole('button').evaluateAll(b => b.map(e => e.getAttribute('aria-label')))).toEqual(names);
      await expect(pressed).toHaveAttribute('data-fleet-tab', 'owned');
      const box = (await flyout.boundingBox())!, first = (await pressed.boundingBox())!, origin = (await trains.boundingBox())!;
      expect(box.x).toBeGreaterThanOrEqual(0); expect(box.x + box.width).toBeLessThanOrEqual(width);
      expect(Math.abs(width === 1280 ? first.y - origin.y : first.x - origin.x)).toBeLessThanOrEqual(1);
      await page.screenshot({ path: testInfo.outputPath(`trains-toolbar-${locale}-${width}.png`) });
      // A choice closes the toolbar and opens its page; the button brings the toolbar back over the panel.
      for (const [tab, name] of [['purchase', names[1]], ['controllers', names[2]], ['owned', names[0]]] as const) {
        await flyout.getByRole('button', { name, exact: true }).click();
        await expect(flyout).toHaveCount(0); await expect(openPage).toContainText(pages[tab][i]);
        await trains.click();
        await expect(pressed).toHaveAttribute('data-fleet-tab', tab); await expect(openPage).toContainText(pages[tab][i]);
      }
      // With the toolbar open the button closes the panel.
      await trains.click();
      await expect(panel).toHaveCount(0); await expect(flyout).toHaveCount(0);
      await expect(trains).toBeFocused(); await expect(trains).toHaveAttribute('aria-pressed', 'false');
      // A press in the panel closes the toolbar and still reaches the panel.
      await trains.click(); await page.locator('.fleet-tabs button').last().click();
      await expect(flyout).toHaveCount(0); await expect(openPage).toContainText(pages.controllers[i]);
      // Escape closes the toolbar, then the panel.
      await trains.click(); await expect(pressed).toHaveAttribute('data-fleet-tab', 'controllers');
      await page.keyboard.press('Escape'); await expect(flyout).toHaveCount(0); await expect(panel).toBeVisible();
      await page.keyboard.press('Escape'); await expect(panel).toHaveCount(0);
    }
    // Railway's train items are named for their source pages, never "Trains".
    await openMenu(page, 'rail');
    await expect(page.locator('#game-menu').getByRole('button', { name: title, exact: true })).toHaveCount(0);
    await closeMenus(page);
  }
});

test('the keyboard moves through the Trains toolbar into the panel and back', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const trains = fleetButton(page), flyout = toolFlyout(page), panel = page.locator('.primary-panel');
  await trains.focus(); await page.keyboard.press('Enter');
  await expect(panel.locator('h2')).toHaveText('Trains');
  await expect(flyout.getByRole('button', { name: 'Train placement', exact: true })).toBeFocused();
  await page.keyboard.press('ArrowRight'); await expect(flyout.getByRole('button', { name: 'Train trading', exact: true })).toBeFocused();
  // Escape returns to the button and keeps the panel.
  await page.keyboard.press('Escape'); await expect(flyout).toHaveCount(0); await expect(trains).toBeFocused(); await expect(panel).toBeVisible();
  await page.keyboard.press('Enter'); await page.keyboard.press('End'); await page.keyboard.press('Enter');
  await expect(flyout).toHaveCount(0); await expect(panel.locator('h2')).toBeFocused();
  await expect(page.locator('.fleet-tabs button[aria-pressed="true"]')).toContainText('Diagrams');
  await page.keyboard.press('Escape'); await expect(panel).toHaveCount(0); await expect(trains).toBeFocused();
  // A task's group takes over from the Trains toolbar.
  await trains.click(); await stripButton(page, 'build').click();
  await expect(panel).toHaveCount(0); await expect(flyout.getByRole('button', { name: 'Slope', exact: true })).toBeVisible();
  await trains.click(); await expect(flyout.getByRole('button', { name: 'Train trading', exact: true })).toBeVisible();
});

// Owner direction 29 December 2026: strip buttons hold groups of tasks. A group opens its first
// task with a horizontal toolbar; choosing a task there closes the toolbar.
test('a strip group opens its first task and a toolbar of its tasks, which closes on a choice', { tag: '@smoke' }, async ({ page }, testInfo) => {
  await page.goto('/'); await ready(page);
  const map = page.locator('canvas.world-canvas'), flyout = toolFlyout(page), heading = page.locator('.tool-card h2');
  expect(await page.locator('.tool-strip button').evaluateAll(b => b.map(e => e.getAttribute('data-strip')))).toEqual(
    ['inspect', 'fleet', 'build', 'stationary', 'road', 'station', 'land', 'city', 'terrain', 'remove']);
  const track = stripButton(page, 'build'), accessories = stripButton(page, 'stationary'), pressed = flyout.locator('button[aria-pressed="true"]');
  await expect(track).toHaveAttribute('aria-expanded', 'false');
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 844 });
    await track.click(); await expectTask(page, 'build');
    await expect(track).toHaveAttribute('aria-expanded', 'true'); await expect(pressed).toHaveAccessibleName('Track');
    // Icons only: the names are for tooltips and assistive technology.
    expect(await flyout.getByRole('button').allInnerTexts()).toEqual(Array(6).fill(''));
    expect(await flyout.getByRole('button').evaluateAll(b => b.map(e => e.getAttribute('aria-label')))).toEqual(['Track', 'Slope', 'Bridge', 'Girder viaduct', 'Tunnel', 'Train garage']);
    // Every choice is on screen, and the toolbar lines up with its button.
    const box = (await flyout.boundingBox())!, first = (await pressed.boundingBox())!, origin = (await track.boundingBox())!;
    expect(box.x).toBeGreaterThanOrEqual(0); expect(box.x + box.width).toBeLessThanOrEqual(width);
    if (width === 1280) expect(Math.abs(first.y - origin.y)).toBeLessThanOrEqual(1);
    await page.screenshot({ path: testInfo.outputPath(`track-group-${width}.png`) });
    await flyout.getByRole('button', { name: 'Tunnel', exact: true }).click();
    await expect(flyout).toHaveCount(0); await expectTask(page, 'tunnel'); await expect(heading).toHaveText('Tunnel');
    // Railway accessories is a group of its own.
    await accessories.click(); await expectTask(page, 'stationary'); await expect(pressed).toHaveAccessibleName('Railway accessories');
    await expect(track).toHaveAttribute('aria-pressed', 'false');
    expect(await flyout.getByRole('button').evaluateAll(b => b.map(e => e.getAttribute('aria-label')))).toEqual(['Railway accessories', 'Signals', 'Speed limits', 'Electric poles']);
    await page.screenshot({ path: testInfo.outputPath(`accessory-group-${width}.png`) });
    await flyout.getByRole('button', { name: 'Speed limits', exact: true }).click();
    await expect(flyout).toHaveCount(0); await expectTask(page, 'speed'); await expect(heading).toHaveText('Speed limits');
    if (width === 1280) await expect(page.locator('.tool-card [data-task-preview="speed"] img')).toBeVisible();
    else await expect(page.locator('.tool-card .task-preview')).toHaveCount(0);
    // The group's button reopens the toolbar and keeps the task; pressed again it closes both.
    await accessories.click(); await expectTask(page, 'speed'); await expect(pressed).toHaveAccessibleName('Speed limits');
    await accessories.click(); await expect(flyout).toHaveCount(0); await expectTask(page, 'inspect');
  }
  // On a narrow screen the toolbar hangs below its button.
  await stripButton(page, 'road').click();
  expect(Math.abs((await pressed.boundingBox())!.x - (await stripButton(page, 'road').boundingBox())!.x)).toBeLessThanOrEqual(1);
  await stripButton(page, 'road').click();
  await page.setViewportSize({ width: 1280, height: 844 });
  for (const id of ['stationary', 'road', 'station', 'land'] as const) {
    await stripButton(page, id).click();
    expect(Math.abs((await pressed.boundingBox())!.y - (await stripButton(page, id).boundingBox())!.y)).toBeLessThanOrEqual(1);
    await stripButton(page, id).click(); await expect(flyout).toHaveCount(0);
  }
  // Pages of one task are choices too.
  await stripButton(page, 'land').click(); await expect(heading).toHaveText('Ground cover');
  await expect(stripButton(page, 'land').locator('svg')).toHaveAttribute('data-icon', 'land');
  expect(await flyout.getByRole('button').evaluateAll(b => b.map(e => e.getAttribute('aria-label')))).toEqual(['Ground cover', 'Fences', 'Buy/sell land']);
  for (const name of ['Fences', 'Buy/sell land', 'Ground cover']) {
    await flyout.getByRole('button', { name, exact: true }).click(); await expect(heading).toHaveText(name);
    await stripButton(page, 'land').click(); await expect(pressed).toHaveAccessibleName(name);
  }
  await stripButton(page, 'station').click(); await flyout.getByRole('button', { name: 'Platforms', exact: true }).click();
  await expect(page.getByRole('tab', { name: 'Platforms', exact: true })).toHaveAttribute('aria-selected', 'true');
  await expect(page.locator('#building-catalog')).toHaveCount(0);
  await stripButton(page, 'station').click(); await expect(pressed).toHaveAccessibleName('Platforms');
  // A click elsewhere, a letter and Escape each close the toolbar; Escape keeps the task.
  await page.keyboard.press('Escape'); await expect(flyout).toHaveCount(0); await expectTask(page, 'station');
  await track.click(); await map.press('s'); await expect(flyout).toHaveCount(0); await expectTask(page, 'slope');
  await track.click(); await page.getByRole('button', { name: 'Zoom in', exact: true }).click(); await expect(flyout).toHaveCount(0); await expectTask(page, 'slope');
  // A press in the task card closes the toolbar and still reaches the card.
  await stripButton(page, 'road').click(); await page.locator('.tool-card').getByRole('button', { name: 'Choose from catalog', exact: true }).click();
  await expect(page.locator('#building-catalog')).toBeVisible(); await expect(flyout).toHaveCount(0);
  // An open catalog follows the task, and closes for one without designs.
  await openTask(page, 'signal'); await expect(page.locator('#building-catalog .catalog-active')).toContainText('Three-aspect signal');
  await openTask(page, 'pole'); await expect(page.locator('#building-catalog .catalog-active')).toContainText('Double pole');
  await openTask(page, 'speed'); await expect(page.locator('#building-catalog')).toHaveCount(0);
});

test('the keyboard moves through a strip group and back to its button', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const track = stripButton(page, 'build'), flyout = toolFlyout(page);
  await track.focus(); await page.keyboard.press('Enter');
  await expect(flyout.getByRole('button', { name: 'Track', exact: true })).toBeFocused();
  await page.keyboard.press('ArrowRight'); await expect(flyout.getByRole('button', { name: 'Slope', exact: true })).toBeFocused();
  await page.keyboard.press('Escape'); await expect(flyout).toHaveCount(0); await expect(track).toBeFocused(); await expectTask(page, 'build');
  await page.keyboard.press('Enter'); await page.keyboard.press('End'); await page.keyboard.press('Enter');
  await expect(flyout).toHaveCount(0); await expectTask(page, 'garage');
  // Every letter opens exactly its own task, without the toolbar.
  for (const [letter, tool] of [['f', 'signal'], ['e', 'pole'], ['l', 'speed'], ['h', 'garage'], ['p', 'car']] as const) {
    await page.locator('canvas.world-canvas').press(letter);
    await expectTask(page, tool); await expect(flyout).toHaveCount(0);
  }
});

test('shared speed confirms across peers, survives reconnect, and keeps pause and step authoritative', { tag: '@smoke' }, async ({ page, browser, baseURL }) => {
  const before = await canonicalState(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + before.worldEpoch,
    { data: readFileSync('../protocol/saves/mixed-v16.json') })).ok()).toBe(true);
  const context = await browser.newContext({ baseURL });
  const peer = await context.newPage();
  try {
    await page.goto('/'); await ready(page); await peer.goto('/'); await ready(peer);
    const speed = page.locator('.command-bar .game-speed');
    await expect(page.getByTestId('current-funds')).toHaveText('¥7,000,000,000');
    await expect(speed).toHaveAttribute('data-rate', '1');
    const paused = await canonicalState(page);
    expect(paused.paused).toBe(true);
    // P9-04: a speed item sets the shared rate and, like ExAV's timer.Start(), runs the clock.
    await setGameSpeed(page, 0.125);
    await expect(speed).toBeEnabled();
    await expect(peer.locator('.command-bar .game-speed')).toHaveAttribute('data-rate', '0.125');
    await expect(peer.getByTestId('clock-state')).toHaveText('Running');
    await expect.poll(async () => BigInt((await canonicalState(page)).tick) > BigInt(paused.tick)).toBe(true);
    await page.reload(); await ready(page); await expect(speed).toHaveAttribute('data-rate', '0.125');
    await chooseClock(page, 'menuItem_ClockStop');
    await expect(peer.getByTestId('clock-state')).toHaveText('Paused');
    const stopped = await canonicalState(page);
    await stepClock(page);
    await expect.poll(async () => (await canonicalState(page)).tick).toBe(String(BigInt(stopped.tick) + 1n));
    await expect(page.getByTestId('clock-state')).toHaveText('Paused');
    await setGameSpeed(page, 2);
    await expect(peer.locator('.command-bar .game-speed')).toHaveAttribute('data-rate', '2');
    await page.locator('.command-bar .clock-toggle').click();
    await expect(peer.getByTestId('clock-state')).toHaveText('Paused');
    await expect(peer.locator('.command-bar .game-speed')).toHaveAttribute('data-rate', '2');
  } finally { await context.close(); }
});

test('speed and funds stay reachable in English and Japanese at narrow widths, with role restrictions', async ({ page }, testInfo) => {
  const before = await canonicalState(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + before.worldEpoch,
    { data: readFileSync('../protocol/saves/mixed-v16.json') })).ok()).toBe(true);
  await page.goto('/'); await ready(page);
  for (const locale of ['en', 'ja'] as const) {
    if (locale === 'ja') {
      await openPanel(page, 'settings');
      await page.getByLabel('Language', { exact: true }).selectOption('ja');
    }
    const speed = page.locator('.command-bar .game-speed');
    await expect(speed).toHaveAccessibleName(locale === 'ja' ? 'ゲーム速度: 普通' : 'Game speed: Normal');
    for (const width of [320, 390, 768, 1280]) {
      await page.setViewportSize({ width, height: 800 });
      await expect(speed).toBeVisible(); await expect(page.getByTestId('current-funds')).toBeVisible();
      await expect(page.getByTestId('current-funds')).toHaveText('¥7,000,000,000');
      expect(await page.getByTestId('current-funds').evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true);
      const bounds = await fit(page);
      for (const element of [speed, page.getByTestId('current-funds')]) {
        const rect = await element.boundingBox(); expect(rect).not.toBeNull();
        expect(rect!.x).toBeGreaterThanOrEqual(0); expect(rect!.x + rect!.width).toBeLessThanOrEqual(bounds.width);
      }
      if (width === 320) await page.screenshot({ path: testInfo.outputPath(`toolbar-${locale}-320.png`) });
    }
  }
  await openPanel(page, 'session', 'ja');
  await page.getByRole('button', { name: 'ゲームから退出', exact: true }).click();
  await page.getByLabel('アクセスキーを入力してゲームに参加', { exact: true }).fill('operator-test');
  await page.getByRole('button', { name: '接続', exact: true }).click(); await ready(page, 'ja');
  // Operators pause and resume at the confirmed rate; only the Owner chooses another rate.
  await page.locator('.command-bar .game-speed').click();
  const items = page.locator('#game-menu [data-clock-source]');
  await expect(items).toHaveCount(7);
  for (const source of ['menuItem_ClockStop', 'menuItem_ClockGo2']) await expect(page.locator(`#game-menu [data-clock-source="${source}"]`)).toBeEnabled();
  for (const source of ['port:viewing-slowest', 'port:viewing-slower', 'menuItem_ClockGo1', 'menuItem_ClockGo3', 'menuItem_ClockGo4'])
    await expect(page.locator(`#game-menu [data-clock-source="${source}"]`)).toBeDisabled();
  await page.keyboard.press('Escape');
  await expect(page.locator('#game-menu')).toBeHidden();
  await expect(page.locator('.command-bar .game-speed')).toBeFocused();
});

// Generated by FleetMovementTests' gameplay-built ring, including its junction.
// An optional save allows the same regression to run against a larger local world.
test('Normal and Fast keep moving trains responsive without resync or disabled-button flicker', async ({page}, testInfo) => {
  const input=process.env.FREETRAIN_CLOCK_REGRESSION_WORLD ?? 'tests/helpers/moving-fleet-v16.json';
  const checkpoint=readFileSync(input);
  const firstTrain=JSON.parse(checkpoint.toString()).mixed.fleet.trains[0].id;
  const before=await canonicalState(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:checkpoint})).ok()).toBe(true);
  const messages:Record<string,number>={},sent:Record<string,number>={};
  let lastMoves=0,received=0,largest=0;
 // transport-test: Count outgoing commands across shortcut and disabled-control actions.
  await page.routeWebSocket('**/api/session?*',route=>{
    const server=route.connectToServer();
    server.onMessage(message=>{
      const raw=JSON.parse(String(message));messages[raw.type]=(messages[raw.type]??0)+1;
      const size=String(message).length;received+=size;if(raw.type==='delta')largest=Math.max(largest,size);
      if(raw.type==='delta'){
        const changed=raw.mixedPatch?.fleet?.changes?.moves?.find((train:{id:string})=>train.id===firstTrain);
        if(changed?.moveCount!==undefined)lastMoves=changed.moveCount;
      }
      route.send(message);
    });
    route.onMessage(message=>{const raw=JSON.parse(String(message));sent[raw.type]=(sent[raw.type]??0)+1;server.send(message);});
  });
  await page.goto('/');await ready(page);
  const speed=page.locator('.command-bar .game-speed');
  const pause=page.locator('.command-bar .clock-toggle');
  await page.getByRole('button',{name:'Run',exact:false}).first().click();
  await expect(pause).toHaveText(/Pause/);await expect(speed).toBeEnabled();
  const initialTransfers=(messages.stateChunk??0)+(messages.snapshot??0);
  const samples=[];
  // P9-04 adds Fastest (8×, P9-D004): the same responsiveness gate applies.
  for(const rate of ['1','2','8']) {
    if(rate!=='1'){await setGameSpeed(page,Number(rate));await expect(speed).toBeEnabled();await expect(speed).toHaveAttribute('data-rate',rate);}
    const moves=lastMoves,publications=messages.delta??0,bytes=received,tick=BigInt((await canonicalState(page)).tick),started=Date.now();largest=0;
    await page.evaluate(()=>{
      const w=window as any;w.clockDelays=[];w.clockDisabled=0;let last=performance.now();
      w.clockTimer=setInterval(()=>{const now=performance.now();w.clockDelays.push(now-last);last=now;},50);
      w.clockObserver=new MutationObserver(records=>{for(const r of records)if((r.target as HTMLButtonElement).disabled)w.clockDisabled++;});
      for(const el of document.querySelectorAll('.game-speed,.transport button:first-child'))w.clockObserver.observe(el,{attributes:true,attributeFilter:['disabled']});
    });
    // Menus must respond while movement publications keep arriving.
    await openPanel(page,'settings');await expect(page.getByRole('heading',{name:'Options',exact:true})).toBeVisible();
    await page.evaluate(()=>new Promise(resolve=>setTimeout(resolve,3000)));
    const sample=await page.evaluate(()=>{
      const w=window as any;clearInterval(w.clockTimer);w.clockObserver.disconnect();
      const a=w.clockDelays.sort((a:number,b:number)=>a-b);
      return {p95:a[Math.floor(a.length*.95)],max:a.at(-1),disabled:w.clockDisabled,samples:a.length};
    });
    const elapsed=(Date.now()-started)/1000,minutes=Number(BigInt((await canonicalState(page)).tick)-tick);
    samples.push({rate,...sample,minutesPerSecond:minutes/elapsed,achievedRate:minutes/elapsed/20,receivedBytesPerSecond:Math.round((received-bytes)/elapsed),largestDelta:largest});
    expect(sample.disabled).toBe(0);expect(sample.samples).toBeGreaterThan(15);
    expect(sample.p95).toBeLessThan(200);
    // Simulated time follows the shared rate (20 minutes per second at 1×), within pacing slack.
    expect(minutes/elapsed/20).toBeGreaterThan(Number(rate)*.8);
    expect(lastMoves).toBeGreaterThan(moves);expect((messages.delta??0)-publications).toBeGreaterThan(10);
    expect(sent.resync??0).toBe(0);
    expect((messages.stateChunk??0)+(messages.snapshot??0)).toBe(initialTransfers);
  }
  await pause.click();await expect(page.getByTestId('clock-state')).toHaveText('Paused');
  await testInfo.attach('running-clock-responsiveness.json',{body:JSON.stringify({samples,messages,sent},null,2),contentType:'application/json'});
});

test('running trains allow zoom refinement to finish and keep the 50 percent viewport responsive',async({page},testInfo)=>{
 test.setTimeout(90_000);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page),save=wideMovingFleetSave();
 const uploaded=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(uploaded.ok(),await uploaded.text()).toBe(true);
 await page.goto('/');await ready(page);
 const canvas=page.locator('.world-canvas'),speed=page.locator('.command-bar .game-speed');
 await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:15_000});
 const report=[];
 for(const rate of ['1','2']) {
  await setGameSpeed(page,Number(rate));await expect(speed).toBeEnabled();
  await expect(canvas).toHaveAttribute('data-train-motion',rate==='1'?'smooth':'discrete');
  for(const zoom of [2,.5,1.5]) {
   await canvas.focus();
   const current=Number(await canvas.getAttribute('data-zoom'));
   for(let n=0;n<Math.round(Math.abs(zoom-current)/.25);n++)await page.keyboard.press(zoom>current?'+':'-');
   await expect(canvas).toHaveAttribute('data-zoom',zoom.toFixed(3));
   await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:15_000});
   await expect(canvas).toHaveAttribute('data-render-zoom',String(zoom));
   if(zoom!==.5)continue;
   const sample=await canvas.evaluate(el=>new Promise<{frames:number;p95Frame:number;p95Paint:number}>(resolve=>{
    const intervals:number[]=[],paints:number[]=[],start=performance.now();let last=start;
    const frame=(now:number)=>{
     intervals.push(now-last);last=now;paints.push(Number((el as HTMLCanvasElement).dataset.paintMs));
     if(now-start<3000)requestAnimationFrame(frame);
     else {const p95=(a:number[])=>a.sort((x,y)=>x-y)[Math.floor(a.length*.95)];resolve({frames:intervals.length,p95Frame:p95(intervals),p95Paint:p95(paints)});}
    };requestAnimationFrame(frame);
   }));
   report.push({rate,...sample});
   await testInfo.attach(`running-train-zoom-${rate}.json`,{body:JSON.stringify({rate,...sample},null,2),contentType:'application/json'});
   // Include the 50 ms budget boundary (three frames on a 60 Hz display).
   expect(sample.frames).toBeGreaterThan(60);expect(sample.p95Frame).toBeLessThanOrEqual(50);expect(sample.p95Paint).toBeLessThan(30);
  }
  await page.getByRole('button',{name:'Pause',exact:false}).first().click();
 }
 const evidence=JSON.stringify(report,null,2);
 writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/running-train-zoom.json`,evidence);
 await testInfo.attach('running-train-zoom.json',{body:evidence,contentType:'application/json'});
});

test('two running trains retain bounded memory and frame times through a minute of zoom changes @performance',async({page},testInfo)=>{
 test.setTimeout(180_000);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page),save=wideMovingFleetSave(true);
 const uploaded=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(uploaded.ok(),await uploaded.text()).toBe(true);
 await page.goto('/');await ready(page);
 const canvas=page.locator('.world-canvas'),speed=page.locator('.command-bar .game-speed');
 await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:15_000});
 await setGameSpeed(page,1);await expect(speed).toBeEnabled();
 const zoomTo=async(zoom:number)=>{
  await canvas.focus();const current=Number(await canvas.getAttribute('data-zoom'));
  for(let n=0;n<Math.round(Math.abs(zoom-current)/.25);n++)await page.keyboard.press(zoom>current?'+':'-');
  await expect(canvas).toHaveAttribute('data-zoom',zoom.toFixed(3));
  await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:15_000});
 };
 // Warm both raster scales before measuring retained memory.
 for(const zoom of [.5,2,.5])await zoomTo(zoom);
 const cdp=await page.context().newCDPSession(page);
 const memory=async(collect=false)=>{if(collect)await cdp.send('HeapProfiler.collectGarbage');return await cdp.send('Runtime.getHeapUsage');};
 const baseline=await memory(true),samples=[];
 for(const zoom of [.5,2,.5,2,.5,2]) {
  await zoomTo(zoom);
  const timing=await canvas.evaluate(el=>new Promise<{frames:number;p95Frame:number;p95Paint:number}>(resolve=>{
   const intervals:number[]=[],paints:number[]=[],start=performance.now();let last=start;
   const frame=(now:number)=>{
    intervals.push(now-last);last=now;paints.push(Number((el as HTMLCanvasElement).dataset.paintMs));
    if(now-start<10_000)requestAnimationFrame(frame);
    else {const p95=(a:number[])=>a.sort((x,y)=>x-y)[Math.floor(a.length*.95)];resolve({frames:intervals.length,p95Frame:p95(intervals),p95Paint:p95(paints)});}
   };requestAnimationFrame(frame);
  }));
  const heap=await memory();samples.push({zoom,...timing,heap});
  writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/two-train-memory.json`,JSON.stringify({baseline,samples},null,2));
  expect(timing.frames).toBeGreaterThan(300);expect(timing.p95Frame).toBeLessThan(50);expect(timing.p95Paint).toBeLessThan(40);
 }
 // Let normal browser GC manage the full minute; force collection only at the
 // endpoints to distinguish retained scenes from temporary allocation churn.
 const retained=await memory(true);
 expect(retained.usedSize).toBeLessThan(baseline.usedSize+32*1024*1024);
 await page.getByRole('button',{name:'Pause',exact:false}).first().click();
 const final=await(await page.request.get('/api/saves/download')).json();
 expect(final.mixed.fleet.trains).toHaveLength(2);
 for(const train of final.mixed.fleet.trains)expect(train.moveCount).toBeGreaterThan(50);
 const evidence=JSON.stringify({baseline,samples,retained},null,2);
 writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/two-train-memory.json`,evidence);
 await testInfo.attach('two-train-memory.json',{body:evidence,contentType:'application/json'});
});

test('confirmed trains animate through Normal across peers, use discrete Fast and settle on pause, Step, reduced motion and reconnect',async({page,browser,baseURL},testInfo)=>{
 test.setTimeout(90_000);
 const before=await canonicalState(page);
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:readFileSync('tests/helpers/moving-fleet-v16.json')})).ok()).toBe(true);
 const context=await browser.newContext({baseURL}),peer=await context.newPage();
 let resyncs=0,messages=0,lastDelivery=0;
 // transport-test: Count outgoing commands across shortcut and disabled-control actions.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();let delivery=Promise.resolve();
  server.onMessage(message=>{
   // Preserve stream order with 100ms delivery plus bounded jitter.
   lastDelivery=Math.max(lastDelivery,Date.now()+100+(messages++%3)*20);
   const target=lastDelivery;
   delivery=delivery.then(async()=>{
    const delay=Math.max(0,target-Date.now());if(delay)await new Promise(resolve=>setTimeout(resolve,delay));
    route.send(message);
   });
  });
  route.onMessage(message=>{if(JSON.parse(String(message)).type==='resync')resyncs++;server.send(message);});
 });
 try {
  await page.goto('/');await ready(page);await peer.goto('/');await ready(peer);
  const canvas=page.locator('.world-canvas'),peerCanvas=peer.locator('.world-canvas'),speed=page.locator('.command-bar .game-speed');
  // Put the actual ring on screen; fractional metadata alone cannot prove
  // visible gameplay animation when the initial camera faces empty terrain.
  const scene=await canonicalState(page),centerX=Math.trunc((scene.map.height-1)/2);
  const frameTrain=async(client:typeof page)=>{
   const state=await canonicalState(client),head=state.mixed.fleet.trains[0].cars[0].state.location;
   const target={x:16*(head.x-centerX+head.y)+16,y:8*(head.y-head.x+centerX)-16*head.z+8};
   const c=client.locator('.world-canvas'),box=(await c.boundingBox())!;
   const camera=(await c.getAttribute('data-camera'))!.split(',').map(Number),zoom=Number(await c.getAttribute('data-zoom'));
   const dx=(camera[0]-target.x)*zoom,dy=(camera[1]-target.y)*zoom,parts=Math.ceil(Math.max(Math.abs(dx),Math.abs(dy))/300);
   for(let n=0;n<parts;n++){
    const x=box.x+box.width/2,y=box.y+box.height/2;
    await client.mouse.move(x,y);await client.mouse.down({button:'middle'});await client.mouse.move(x+dx/parts,y+dy/parts,{steps:4});await client.mouse.up({button:'middle'});
   }
  };
  for(const client of [page,peer])await frameTrain(client);

  const report=[];
  for(const rate of ['0.125','0.25','0.5','1']) {
   await setGameSpeed(page,Number(rate));await expect(speed).toBeEnabled();
   await expect(canvas).toHaveAttribute('data-train-motion','smooth');await expect(peerCanvas).toHaveAttribute('data-train-motion','smooth');
   await expect(canvas).toHaveAttribute('data-train-motion-phase','playing');await expect(peerCanvas).toHaveAttribute('data-train-motion-phase','playing');
   const sample=await canvas.evaluate((el,centerX)=>new Promise<{frames:number;poses:number;fractional:number;visible:number;maxOperations:number;maxHold:number;missing:number}>(resolve=>{
    const poses=new Set<string>();let frames=0,fractional=0,visible=0,maxOperations=0,maxHold=0,missing=0;
    const started=performance.now(),until=started+3400;let lastPose='',lastMoved=started;
    const frame=()=>{
     const c=el as HTMLCanvasElement,pose=c.dataset.trainMotionPose;
     const now=performance.now();
     if(now-started<300){lastMoved=now;lastPose=pose??'';}
     else if(!pose){missing++;lastMoved=now;lastPose='';}
     else if(pose!==lastPose){lastMoved=now;lastPose=pose;}
     else maxHold=Math.max(maxHold,now-lastMoved);

     if(pose){
      poses.add(pose);const p=JSON.parse(pose);if(!Number.isInteger(p.x)||!Number.isInteger(p.y))fractional++;
      const [cx,cy]=c.dataset.camera!.split(',').map(Number),z=Number(c.dataset.zoom),b=c.getBoundingClientRect();
      const x=b.width/2+(16*(p.x-centerX+p.y)+16-cx)*z,y=b.height/2+(8*(p.y-p.x+centerX)-16*p.z+8-cy)*z;
      if(x>0&&y>0&&x<b.width&&y<b.height)visible++;
     }
     frames++;maxOperations=Math.max(maxOperations,Number(c.dataset.motionOperations??0));
     if(performance.now()<until)requestAnimationFrame(frame);else resolve({frames,poses:poses.size,fractional,visible,maxOperations,maxHold,missing});
    };requestAnimationFrame(frame);
   }),centerX);
   expect(sample.poses).toBeGreaterThan(8);expect(sample.fractional).toBeGreaterThan(8);expect(sample.visible).toBeGreaterThan(8);expect(sample.maxOperations).toBeLessThan(1000);expect(sample.maxHold).toBeLessThan(75);expect(sample.missing).toBe(0);report.push({rate,...sample});
   await page.screenshot({path:testInfo.outputPath(`smooth-train-${rate}.png`)});
   await page.getByRole('button',{name:'Pause',exact:false}).first().click();
   await expect(canvas).toHaveAttribute('data-train-motion','discrete');await expect(peerCanvas).toHaveAttribute('data-train-motion','discrete');
   const paused=await canonicalState(page);await stepClock(page);
   await expect.poll(async()=>(await canonicalState(page)).tick).toBe(String(BigInt(paused.tick)+1n));
   await expect(canvas).toHaveAttribute('data-train-motion','discrete');
  }
  await page.getByRole('button',{name:'Run',exact:false}).first().click();
  await expect(canvas).toHaveAttribute('data-train-motion','smooth');
  await setGameSpeed(page,2);await expect(speed).toBeEnabled();
  await expect(canvas).toHaveAttribute('data-train-motion','discrete');await expect(peerCanvas).toHaveAttribute('data-train-motion','discrete');
  await expect(canvas).toHaveAttribute('data-moving-cars','0');
  // P9-04: Fastest (8×) also draws committed poses only, like Fast.
  await setGameSpeed(page,8);
  await expect(canvas).toHaveAttribute('data-train-motion','discrete');await expect(peerCanvas).toHaveAttribute('data-train-motion','discrete');
  await expect(canvas).toHaveAttribute('data-moving-cars','0');
  await setGameSpeed(page,1);await expect(speed).toBeEnabled();
  await expect(canvas).toHaveAttribute('data-train-motion','smooth');await expect(peerCanvas).toHaveAttribute('data-train-motion','smooth');
  await page.getByRole('button',{name:'Pause',exact:false}).first().click();
  await page.emulateMedia({reducedMotion:'reduce'});await setGameSpeed(page,0.125);await expect(speed).toBeEnabled();
  await page.evaluate(()=>new Promise(r=>setTimeout(r,1000)));await expect(canvas).toHaveAttribute('data-train-motion','discrete');
  await page.emulateMedia({reducedMotion:'no-preference'});await expect(canvas).toHaveAttribute('data-train-motion','smooth');
  await page.reload();await ready(page);await frameTrain(page);await expect(canvas).toHaveAttribute('data-train-motion','smooth');
  await page.getByRole('button',{name:'Pause',exact:false}).first().click();await expect(canvas).toHaveAttribute('data-train-motion','discrete');
  // Options → Smooth train movement: applies at once to this browser's map only, and survives a reload.
  await page.getByRole('button',{name:'Run',exact:false}).first().click();await expect(canvas).toHaveAttribute('data-train-motion','smooth');
  await openPanel(page,'settings');const smooth=page.getByTestId('smooth-train-settings').getByRole('checkbox');
  await expect(smooth).toBeChecked();await smooth.uncheck();await expect(canvas).toHaveAttribute('data-train-motion','discrete');
  await expect(peerCanvas).toHaveAttribute('data-train-motion','smooth');
  await page.reload();await ready(page);
  await page.evaluate(()=>new Promise(r=>setTimeout(r,1000)));await expect(canvas).toHaveAttribute('data-train-motion','discrete');
  await openPanel(page,'settings');await expect(smooth).not.toBeChecked();await smooth.check();await expect(canvas).toHaveAttribute('data-train-motion','smooth');
  expect(resyncs).toBe(0);
  await testInfo.attach('smooth-train-frames.json',{body:JSON.stringify({report,resyncs,messages},null,2),contentType:'application/json'});
 } finally {await context.close();}
});
