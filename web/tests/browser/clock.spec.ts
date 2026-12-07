import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,chooseClock,ready,setGameSpeed} from './browser-helpers.ts';
import {clockMenu} from '../../src/lib/clock.ts';
// P9-04 (MAN-T01/MAN-O01): ExAV's Time button toggles the shared clock and its drop-down
// chooses 一時停止/ゆっくり/普通/高速/最高速, with the two viewing presets. Exactly one item is
// checked (clockMenuUpdater), a speed resumes a paused clock (timer.Start()), the rate
// survives pause and resume (P9-F006 corrected), Fastest is the 8× preset (P9-D004), only
// the Owner changes the rate, and the Japanese status clock is Time.displayString.
// Uses the gameplay-built moving ring so time, trains and the calendar all advance.
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const ring=readFileSync('tests/helpers/moving-fleet-v14.json');
const sources=clockMenu.map(i=>i.source);
// Time.displayString, derived here from the source format: "{0}年{1}月{2}日({3}) {4,2:d}時{5,1:d}0分".
const weekdays=JSON.parse(readFileSync('src/locales/ja/formats.json','utf8')).weekdays as string[];
function displayString(tick:string){
 const m=BigInt(tick),months=[31,28,31,30,31,30,31,31,30,31,30,31];let day=Number(m/1440n%365n),month=0;
 while(day>=months[month]){day-=months[month];month++;}
 const hour=Number(m/60n%24n),minute=Number(m%60n);
 return `${Number(m/525600n)+1}年${month+1}月${day+1}日(${weekdays[Number(m/1440n%7n)]}) ${String(hour).padStart(2,' ')}時${Math.floor(minute/10)}0分`;
}
const launcher=(p:Page)=>p.locator('.command-bar .game-speed');
const toggle=(p:Page)=>p.locator('.command-bar .clock-toggle');
const items=(p:Page)=>p.locator('#game-menu [data-clock-source]');
const checked=async(p:Page)=>(await items(p).evaluateAll(b=>b.filter(e=>e.getAttribute('aria-pressed')==='true').map(e=>e.getAttribute('data-clock-source'))));
async function openClock(p:Page,tap=false){
 if(tap)await launcher(p).tap();else await launcher(p).click();
 await expect(p.locator('#game-menu.clock-menu')).toBeVisible();
}
async function minutesPerSecond(p:Page,ms=2000){
 const a=BigInt((await state(p)).tick),t=Date.now();
 await p.waitForTimeout(ms);
 return Number(BigInt((await state(p)).tick)-a)/((Date.now()-t)/1000);
}

test('P9-04 clock: Time toggle and drop-down, source checked state, Fastest, roles, JA status clock and narrow touch',
 async({page,browser,baseURL,sessions},testInfo)=>{
 test.setTimeout(180000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.setViewportSize({width:1280,height:900});
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,ring,'P9-04 moving ring');
  expect((await peer.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  expect((await state(page)).paused).toBe(true);

  // 1. EN desktop Owner: the drop-down lists the source items in order with the viewing
  // presets by rate; 一時停止 alone is checked while paused; the launcher names the rate.
  await expect(launcher(page)).toHaveAccessibleName('Game speed: Normal');
  await expect(launcher(page)).toHaveText(`${en.gameSpeedNormal} ▾`);
  await openClock(page);
  await expect(page.locator('#game-menu')).toHaveAttribute('aria-label',en.gameSpeed);
  await expect(items(page)).toHaveCount(7);
  expect(await items(page).evaluateAll(b=>b.map(e=>e.getAttribute('data-clock-source')))).toEqual(sources);
  await expect(items(page).locator('.menu-label')).toHaveText(clockMenu.map(i=>en[i.labelKey]));
  expect(await checked(page)).toEqual(['menuItem_ClockStop']);
  await page.screenshot({path:testInfo.outputPath('clock-menu-en-desktop.png')});
  // Keyboard: arrows move, Escape closes and returns focus to the launcher.
  await expect(items(page).first()).toBeFocused();
  await page.keyboard.press('ArrowDown');await expect(items(page).nth(1)).toBeFocused();
  await page.keyboard.press('End');await expect(items(page).last()).toBeFocused();
  await page.keyboard.press('Escape');await expect(page.locator('#game-menu')).toHaveCount(0);
  await expect(launcher(page)).toBeFocused();

  // 2. Fastest from the keyboard: sets 8× and resumes the clock (timer.Start()); peers
  // see the confirmed rate; simulated time runs at about 160 minutes per second.
  await page.keyboard.press('Enter');await expect(items(page).first()).toBeFocused();
  await page.keyboard.press('End');await page.keyboard.press('Enter');
  await expect(launcher(page)).toHaveAttribute('data-rate','8');
  await expect(launcher(page)).toHaveText(`${en.gameSpeedFastest} ▾`);
  await expect(toggle(page)).toHaveText(`Ⅱ ${en.pause}`);
  await expect(launcher(peer)).toHaveAttribute('data-rate','8');
  await expect(launcher(peer)).toHaveText(`${ja.gameSpeedFastest} ▾`);
  await expect(peer.getByTestId('clock-state')).toBeHidden(); // narrow bar hides it; the toggle shows the state
  await expect(toggle(peer)).toHaveText(`Ⅱ ${ja.pause}`);
  const fastest=await minutesPerSecond(page);
  expect(fastest).toBeGreaterThan(160*.75);
  await openClock(page);expect(await checked(page)).toEqual(['menuItem_ClockGo4']);await page.keyboard.press('Escape');

  // 3. The Time button toggles; the rate survives pause and resume (P9-F006 corrected).
  await toggle(page).click();
  await expect(page.getByTestId('clock-state')).toHaveText(en.paused);
  await expect(launcher(page)).toHaveAttribute('data-rate','8');
  const stopped=await state(page);
  // The Japanese status clock is ExAV's displayString for the confirmed minute.
  await expect(peer.locator('.command-bar .game-speed')).toHaveAttribute('data-rate','8');
  await peer.locator('.command-bar .game-launcher').tap();
  await expect(peer.getByTestId('menu-game-time')).toHaveText(displayString(stopped.tick));
  expect(await peer.getByTestId('menu-game-time').textContent()).toBe(displayString(stopped.tick)); // keeps the padding space
  expect(displayString(stopped.tick)).toMatch(/^\d+年\d+月\d+日\(.\) [ \d]\d時\d0分$/);
  await peer.locator('.command-bar .game-launcher').tap();await expect(peer.locator('#game-menu')).toHaveCount(0);
  await expect(page.getByTestId('game-time')).toHaveText(/^Year \d+ · \d+\/\d+ \(\w{3}\) \d\d:\d0$/);
  await toggle(page).click();
  await expect(page.getByTestId('clock-state')).toHaveText(en.running);
  await expect(launcher(page)).toHaveAttribute('data-rate','8');

  // 4. Slow, Normal and Fast are 0.5×/1×/2×; choosing the running speed changes nothing.
  for(const rate of [0.5,1,2]){
   await setGameSpeed(page,rate);
   const measured=await minutesPerSecond(page,2500);
   expect(measured).toBeGreaterThan(20*rate*.75);expect(measured).toBeLessThan(20*rate*1.25);
  }
  await chooseClock(page,'menuItem_ClockGo3');
  expect((await state(page)).playbackRate).toBe(2);expect((await state(page)).paused).toBe(false);

  // 5. JA 390 px touch Operator: may pause and resume at the confirmed rate only.
  await openClock(peer,true);
  await expect(items(peer)).toHaveCount(7);
  await expect(items(peer).locator('.menu-label')).toHaveText(clockMenu.map(i=>ja[i.labelKey]));
  for(const [i,source] of sources.entries())
   await (source==='menuItem_ClockStop'||source==='menuItem_ClockGo3'?expect(items(peer).nth(i)).toBeEnabled():expect(items(peer).nth(i)).toBeDisabled());
  for(const box of await items(peer).evaluateAll(b=>b.map(e=>e.getBoundingClientRect().height)))expect(box).toBeGreaterThanOrEqual(44);
  const menuBox=(await peer.locator('#game-menu').boundingBox())!;expect(menuBox.x+menuBox.width).toBeLessThanOrEqual(390);
  expect(await checked(peer)).toEqual(['menuItem_ClockGo3']);
  await peer.screenshot({path:testInfo.outputPath('clock-menu-ja-narrow-operator.png')});
  await items(peer).first().tap();
  await expect(toggle(page)).toHaveText(`▶ ${en.run}`);
  await openClock(peer,true);expect(await checked(peer)).toEqual(['menuItem_ClockStop']);
  await items(peer).nth(sources.indexOf('menuItem_ClockGo3')).tap();
  await expect(toggle(page)).toHaveText(`Ⅱ ${en.pause}`);
  await expect(launcher(page)).toHaveAttribute('data-rate','2');
  expect((await state(page)).playbackRate).toBe(2); // Server refusal of Operator rates: PlaybackRateTests.

  // 6. Observer: the Time controls are disabled.
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.reload();await ready(peer,'ja');
  await expect(toggle(peer)).toBeDisabled();await expect(launcher(peer)).toBeDisabled();

  // 7. The rate is session state, not world state: replacing the world starts at Normal,
  // as ExAV's OnLoad starts the 100 ms timer.
  await toggle(page).click();await expect(page.getByTestId('clock-state')).toHaveText(en.paused);
  await sessions.replaceSave(owner,ring,'P9-04 reload');
  await expect(launcher(page)).toHaveAttribute('data-rate','1');
  await expect(launcher(peer)).toHaveAttribute('data-rate','1');
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
