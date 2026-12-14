import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,openPanel,ready,setGameSpeed} from './browser-helpers.ts';
// P9-05 (P9-D003, P9-D016; MAN-E01, MAN-O12, DEV-A04): ExAV's 昼と夜/常に昼/常に夜 toolbar
// modes and a port season override as local Display panel choices. Follow clock switches at
// exactly 18:00 and 06:00 (Time.dayOrNight); Follow calendar shows a new season from the
// 06:00 repaint of its first day (PictureManager.reset), while joining or reloading repaints
// at once (World.onNewWorld). Choices are per browser (localStorage), all roles, never world
// state, fall back to Follow on an invalid value, and tool previews redraw with the map.
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const months=[31,28,31,30,31,30,31,31,30,31,30,31];
const minute=(at:string)=>{const [y,m,d,h,mm]=at.slice(1).split(/[- :]/).map(Number);return (y-1)*525600+(months.slice(0,m-1).reduce((a,b)=>a+b,0)+d-1)*1440+h*60+mm;};
// The committed mixed world (Save 14), paused at a chosen minute.
function world(at:string){
 const save=JSON.parse(readFileSync('../prototype/protocol/saves/mixed-v14.json','utf8'));
 save.clock={absoluteMinute:String(minute(at)),nextOrder:'0',pending:[]};save.paused=true;
 return Buffer.from(JSON.stringify(save));
}
const canvas=(p:Page)=>p.locator('canvas.world-canvas');
const shows=async(p:Page,variant:string)=>{await expect(canvas(p)).toHaveAttribute('data-terrain-variant',variant);await expect(canvas(p)).toHaveAttribute('data-presentation','ready');};
const dayNight=(p:Page,l=en)=>p.getByLabel(l.dayNight,{exact:true}), season=(p:Page,l=en)=>p.getByLabel(l.season,{exact:true});
const stored=(p:Page)=>p.evaluate(()=>localStorage.getItem('freetrain-online.appearance.v1'));

test('P9-05 appearance: Follow switches at 18:00 and at 06:00 of a new season, local choices per browser and role, reload fallback and preview redraw',
 async({page,browser,baseURL,sessions},testInfo)=>{
 test.setTimeout(180000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.setViewportSize({width:1280,height:900});
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,world('Y1-05-31 17:58'),'P9-05 May 31 17:58');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  const step=()=>page.locator('.transport .step').click();

  // 1. Defaults: Follow clock and Follow calendar, EN source order; May 31 17:58 is spring day.
  await openPanel(page,'view');
  await expect(dayNight(page)).toHaveValue('followClock');await expect(season(page)).toHaveValue('followCalendar');
  await expect(dayNight(page).locator('option')).toHaveText([en.dayNightFollowClock,en.dayNightAlwaysDay,en.dayNightAlwaysNight]);
  await expect(season(page).locator('option')).toHaveText([en.seasonFollowCalendar,en.seasonSpring,en.seasonSummer,en.seasonAutumn,en.seasonWinter]);
  await page.screenshot({path:testInfo.outputPath('appearance-en-view-follow.png')});
  await closePanel(page);
  for(const p of [page,peer])await shows(p,'spring/day');
  expect(JSON.parse((await stored(peer))!)).toEqual({dayNight:'followClock',season:'followCalendar'});

  // 2. Follow clock: still day at 17:59, night at exactly 18:00 for every Follow browser.
  await sessions.minute(owner,step,'17:59');for(const p of [page,peer])await shows(p,'spring/day');
  await sessions.minute(owner,step,'18:00');for(const p of [page,peer])await shows(p,'spring/night');

  // 3. Owner forces Always day + Always summer: only this browser redraws; the world, the
  // clock and the Observer's view are unchanged; the choice is stored locally.
  const before=await state(page);
  await openPanel(page,'view');
  await dayNight(page).selectOption({label:en.dayNightAlwaysDay});await season(page).selectOption({label:en.seasonSummer});
  await closePanel(page);await shows(page,'summer/day');await shows(peer,'spring/night');
  expect(JSON.parse((await stored(page))!)).toEqual({dayNight:'alwaysDay',season:'summer'});
  const after=await state(page);expect([after.revision,after.tick,after.paused]).toEqual([before.revision,before.tick,before.paused]);

  // 4. JA narrow touch Observer: the source labels, its own choice, no effect on the Owner.
  await openPanel(peer,'view','ja');
  await expect(dayNight(peer,ja).locator('option')).toHaveText(['昼と夜','常に昼','常に夜']);
  await season(peer,ja).selectOption({label:ja.seasonWinter});await expect(season(peer,ja)).toBeVisible();
  await peer.screenshot({path:testInfo.outputPath('appearance-ja-narrow-observer.png')});
  await closePanel(peer);await shows(peer,'winter/night');await shows(page,'summer/day');

  // 5. A reload keeps the choices; an invalid stored value falls back to Follow per field.
  await page.reload();await ready(page);await shows(page,'summer/day');
  await openPanel(page,'view');await expect(dayNight(page)).toHaveValue('alwaysDay');await expect(season(page)).toHaveValue('summer');await closePanel(page);
  await page.evaluate(()=>localStorage.setItem('freetrain-online.appearance.v1','{"dayNight":"dusk","season":"autumn"}'));
  await page.reload();await ready(page);await shows(page,'autumn/night');
  await page.evaluate(()=>localStorage.setItem('freetrain-online.appearance.v1','not json'));
  await page.reload();await ready(page);await shows(page,'spring/night');
  await openPanel(page,'view');await expect(dayNight(page)).toHaveValue('followClock');await expect(season(page)).toHaveValue('followCalendar');await closePanel(page);
  await openPanel(peer,'view','ja');await season(peer,ja).selectOption({label:ja.seasonFollowCalendar});await closePanel(peer);await shows(peer,'spring/night');

  // 6. Follow calendar (P9-D016): June 1 00:00 still shows spring art until the 06:00 repaint.
  await sessions.replaceSave(owner,world('Y1-05-31 23:59'),'P9-05 May 31 23:59');
  for(const p of [page,peer])await shows(p,'spring/night');
  await sessions.minute(owner,step,'June 1 00:00');for(const p of [page,peer])await shows(p,'spring/night');
  await setGameSpeed(page,2);
  await expect.poll(async()=>Number((await state(page)).tick),{intervals:[100],timeout:30000}).toBeGreaterThanOrEqual(minute('Y1-06-01 05:30'));
  await page.locator('.command-bar .clock-toggle').click();await expect.poll(async()=>(await state(page)).paused).toBe(true);
  let tick=Number((await state(page)).tick);expect(tick).toBeLessThan(minute('Y1-06-01 05:59'));
  await shows(page,'spring/night');await page.screenshot({path:testInfo.outputPath('appearance-en-june-0540-spring-art.png')});
  // Reloading is a world load: it repaints with the calendar season at once.
  await peer.reload();await ready(peer,'ja');await shows(peer,'summer/night');
  // The building catalog stays open across the repaint and its previews redraw (updatePreview).
  await openPanel(page,'catalog');
  const preview=page.locator('#building-catalog .catalog-preview').first();
  await expect(preview).toHaveAttribute('data-variant','spring/night');
  for(;tick<minute('Y1-06-01 05:59');tick++)await sessions.minute(owner,step,'before 06:00');
  await shows(page,'spring/night');await expect(preview).toHaveAttribute('data-variant','spring/night');
  await sessions.minute(owner,step,'June 1 06:00');
  for(const p of [page,peer])await shows(p,'summer/day');
  await page.screenshot({path:testInfo.outputPath('appearance-en-june-0600.png')});
  await expect(preview).toHaveAttribute('data-variant','summer/day');
  expect(errors).toEqual([]);
 }finally{await context.close();}
});

// P9-05-A07 (owner direction 8 December): the game time opens ExAV's toolBar2 (昼と夜, 常に昼,
// 常に夜) as a sub-panel with one pressed button. It shares the stored choice with the View
// panel select, stays open to show it, and closes with Escape back to the game time.
test('P9-05-A07 day/night sub-panel under the game time shares the Display panel choice',async({page,sessions},testInfo)=>{
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const owner=await sessions.observe(page,'owner');
 await page.setViewportSize({width:1280,height:900});
 await page.goto('/');await ready(page);
 await sessions.replaceSave(owner,world('Y1-05-31 18:00'),'P9-05-A07 May 31 18:00');
 await shows(page,'spring/night');
 const time=page.locator('.command-bar button.clock-summary'),panel=page.locator('#game-menu.day-night-menu');
 const choice=(id:string)=>panel.locator(`button[data-day-night="${id}"]`);
 await expect(time.getByTestId('game-time')).toHaveText(/^Year 1 · 5\/31 \(\w{3}\) 18:00$/);
 await expect(time).toHaveAttribute('title',`${en.dayNight}: ${en.dayNightFollowClock}`);
 await expect(time.locator('svg')).toHaveAttribute('data-icon','followClock');
 await time.click();
 await expect(time).toHaveAttribute('aria-expanded','true');await expect(panel).toHaveAttribute('aria-label',en.dayNight);
 await expect(panel.locator('button')).toHaveText([en.dayNightFollowClock,en.dayNightAlwaysDay,en.dayNightAlwaysNight]);
 await expect(panel.locator('button[aria-pressed="true"]')).toHaveAttribute('data-day-night','followClock');
 await expect(choice('followClock')).toBeFocused();
 await panel.evaluate(e=>Promise.all(e.getAnimations().map(a=>a.finished))); // the slide-out
 await page.screenshot({path:testInfo.outputPath('appearance-day-night-subpanel.png')});
 // Always day redraws at once, is stored, and leaves the sub-panel open with it pressed.
 const before=await state(page);
 await choice('alwaysDay').click();await shows(page,'spring/day');
 await expect(panel.locator('button[aria-pressed="true"]')).toHaveAttribute('data-day-night','alwaysDay');
 expect(JSON.parse((await stored(page))!)).toEqual({dayNight:'alwaysDay',season:'followCalendar'});
 await expect(time.locator('svg')).toHaveAttribute('data-icon','alwaysDay');
 // Arrow keys move between the three buttons; Escape closes back to the game time.
 await page.keyboard.press('ArrowDown');await expect(choice('alwaysNight')).toBeFocused();
 await page.keyboard.press('Enter');await shows(page,'spring/night');
 await page.keyboard.press('Escape');await expect(panel).toHaveCount(0);await expect(time).toBeFocused();
 await expect(time).toHaveAttribute('aria-expanded','false');
 const after=await state(page);expect([after.revision,after.tick,after.paused]).toEqual([before.revision,before.tick,before.paused]);
 // The Display panel select shows the same choice, and a change there shows on the game time.
 await openPanel(page,'view');await expect(dayNight(page)).toHaveValue('alwaysNight');
 await dayNight(page).selectOption({label:en.dayNightFollowClock});await closePanel(page);
 await expect(time.locator('svg')).toHaveAttribute('data-icon','followClock');
 await time.click();await expect(panel.locator('button[aria-pressed="true"]')).toHaveAttribute('data-day-night','followClock');
 await time.click();await expect(panel).toHaveCount(0);
 expect(errors).toEqual([]);
});
