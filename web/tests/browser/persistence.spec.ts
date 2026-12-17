import { assertExact } from './assertions.ts';
import { openPanel,ready,setSoundEffects } from './browser-helpers.ts';
import { mkdtempSync,readFileSync,rmSync,truncateSync,writeFileSync } from 'node:fs';
import { readFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { expect,test } from './fixtures.ts';

const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const bootstrap = async (page:any) => (await (await page.request.get('/api/bootstrap?protocolVersion=19&contentVersion=prototype-content-1')).json()).snapshot;
const pause = async(page:any)=>{if(!(await bootstrap(page)).paused)await page.getByRole('button',{name:'Pause',exact:false}).click();};

test('prototype and relabelled saves are rejected; writing is unavailable and world stays intact',async({page})=>{
  await page.goto('/');await ready(page);await pause(page);const before=await bootstrap(page);
  await openPanel(page,'session');await expect(page.getByTestId('compatibility-mode')).toHaveText('Temporary reference world');
  await openPanel(page,'saves');
  await expect(page.getByTestId('saving-unavailable')).toHaveText('Saving is unavailable for this reference world.');
  await expect(page.getByRole('button',{name:'Save slot',exact:true})).toBeDisabled();
  await expect(page.getByRole('button',{name:'Download save',exact:true})).toBeDisabled();
  const fixture=JSON.parse(await readFile('../prototype/protocol/historical/save-v1/save-reference.json','utf8'));
  const lastRetired=await readFile('../prototype/protocol/historical/save-v14/reference-v14.json');
  for(const buffer of [lastRetired,...[1,2,999].map(version=>Buffer.from(JSON.stringify({...fixture,saveVersion:version})))]){
    await expect(page.getByLabel('Upload save',{exact:true})).toBeEnabled();
    await page.getByLabel('Upload save',{exact:true}).setInputFiles({name:'unsupported.json',mimeType:'application/json',buffer});
    await expect(page.getByTestId('save-feedback')).toContainText('Prototype saves cannot be loaded');
    await expect(page.locator('.decision-dialog')).toHaveCount(0);
    await assertExact(await bootstrap(page),before,"await bootstrap(page)");
  }
});

test('malformed and oversized data report errors without replacing the live world',async({page})=>{
  await page.goto('/');await ready(page);await pause(page);const before=await bootstrap(page);await openPanel(page,'saves');
  for(const [buffer,message] of [[Buffer.from('{broken'),'Invalid save data']] as const){
    await expect(page.getByLabel('Upload save',{exact:true})).toBeEnabled();
    await page.getByLabel('Upload save',{exact:true}).setInputFiles({name:'bad.json',mimeType:'application/json',buffer});
    await expect(page.getByTestId('save-feedback')).toContainText(message);await assertExact(await bootstrap(page),before,"await bootstrap(page)");
  }
  const directory=mkdtempSync(join(tmpdir(),'freetrain-oversized-'));
  try{
    for (const [name, limit] of [['large.json', 256], ['large.ftgd', 64]] as const) {
      const path = join(directory, name);
      writeFileSync(path, 'x');
      truncateSync(path, limit * 1024 * 1024 + 1);
      await page.getByLabel('Upload save', { exact: true }).setInputFiles(path);
      await expect(page.getByTestId('save-feedback')).toContainText(`${limit} MiB`);
      await assertExact(await bootstrap(page), before, `live world after rejecting oversized ${name}`);
    }
  }finally{rmSync(directory,{recursive:true,force:true});}
});

test('ignored checkpoint diagnostic has a readable Japanese error and disables writing',async({browser})=>{
  const context=await browser.newContext({locale:'ja-JP',viewport:{width:640,height:1000},deviceScaleFactor:2});
  try {
    const page=await context.newPage();
    await page.route('**/api/saves/status',route=>route.fulfill({json:{savingAvailable:false,loadingAvailable:false,startupError:'incompatibleSave'}}));
    await page.goto('/');await ready(page,'ja');await openPanel(page,'saves','ja');
    await expect(page.getByTestId('startup-save-error')).toContainText(ja.incompatibleSave);
    await expect(page.getByTestId('saving-unavailable')).toHaveText(ja.savingUnavailable);
    await expect(page.getByText(ja.uploadSaveFormats,{exact:true})).toBeVisible();
    expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);

  } finally {await context.close();}
});

test('bundled WAV and a transport sound fixture play once; reconnect never replays it', async ({ page }) => {
  let pushSound:((epoch:string)=>void)|undefined;
 // transport-test: Inject a sound event to test gesture gating and reconnect deduplication.
  await page.routeWebSocket('**/api/session?*',route=>{route.connectToServer();pushSound=epoch=>route.send(JSON.stringify({type:'soundEvent',eventId:'audio-fixture-once',worldEpoch:epoch,kind:'stationArrived'}));});
  await page.addInitScript(() => {
    (window as unknown as { soundPlays: number }).soundPlays = 0;
    const original = HTMLMediaElement.prototype.play;
    HTMLMediaElement.prototype.play = function () {
      (window as unknown as { soundPlays: number }).soundPlays++;
      this.addEventListener('loadedmetadata', () => { (window as unknown as { wavDuration: number }).wavDuration = this.duration; }, { once: true });
      return original.call(this);
    };
  });
  await page.goto('/'); await ready(page);
  expect(await page.evaluate(() => (window as unknown as { soundPlays: number }).soundPlays)).toBe(0);
  // P9-09: the Music & sound panel's sound-effect switch (off in test contexts, fixtures.ts) is the gesture; it unlocks the WAV muted.
  await setSoundEffects(page, true);
  await expect.poll(() => page.evaluate(() => (window as unknown as { wavDuration: number }).wavDuration)).toBeGreaterThan(0);
  const count = await page.evaluate(() => (window as unknown as { soundPlays: number }).soundPlays);
  await openPanel(page, 'session');
  await page.getByRole('button', { name: 'Reconnect', exact: true }).click(); await ready(page);
  expect(await page.evaluate(() => (window as unknown as { soundPlays: number }).soundPlays)).toBe(count);
  const epoch=(await bootstrap(page)).worldEpoch;
  pushSound!(epoch);
  await expect.poll(() => page.evaluate(() => (window as unknown as { soundPlays: number }).soundPlays)).toBe(count + 1);
  await openPanel(page, 'session');
  await page.getByRole('button', { name: 'Reconnect', exact: true }).click(); await ready(page);
  expect(await page.evaluate(() => (window as unknown as { soundPlays: number }).soundPlays)).toBe(count + 1);
  await setSoundEffects(page, false);
});

test('replacement modal blocks the game, cancels without changes and preserves safe slot choice', async ({ page }) => {
  await page.goto('/'); await ready(page);
  if (await page.getByTestId('clock-state').textContent() === 'Running') await page.getByRole('button', { name: 'Pause', exact: false }).click();
  await openPanel(page, 'saves');
  await page.getByLabel('Slot', { exact: true }).selectOption('slot2');
  await expect(page.getByRole('button', { name: 'Save slot', exact: true })).toBeDisabled();
  await page.route('**/api/saves', route => route.fulfill({ json: [
    { id: 'slot1', exists: false },
    { id: 'slot2', exists: true, updatedAt: '2026-12-17T10:00:00Z', preview: {
      name: 'Harbour Junction', width: 128, height: 96, levels: 16, cash: '456789',
      absoluteMinute: '600', trains: 4, stations: 2, thumbnail: { width: 2, height: 1, pixels: 'AAQ=' },
    } },
  ] }));
  await page.route('**/api/saves/status',route=>route.fulfill({json:{savingAvailable:false,loadingAvailable:true,startupError:null}}));
  await openPanel(page, 'settings'); await openPanel(page, 'saves');
  const slot = page.getByLabel('Slot', { exact: true });
  await expect(slot).toHaveValue('slot2');
  await expect(slot.locator('option:checked')).toHaveText('Harbour Junction');
  const details = page.getByTestId('save-details');
  await expect(details).toContainText('128 × 96 × 16');
  await expect(details).toContainText('456,789');
  await expect(details.getByRole('img', { name: 'Saved world minimap' })).toBeVisible();
  for (const name of ['Save slot', 'Load slot', 'Download save']) {
    const bounds = (await page.getByRole('button', { name, exact: true }).boundingBox())!;
    const selectBounds = (await slot.boundingBox())!;
    expect(bounds.y + bounds.height / 2).toBeCloseTo(selectBounds.y + selectBounds.height / 2, 0);
  }
  await slot.selectOption('slot1');
  await expect(details).toContainText('This slot is empty.');
  await expect(details.getByRole('img')).toHaveCount(0);
  await slot.selectOption('slot2');
  const before = await bootstrap(page), camera = await page.locator('canvas').getAttribute('data-camera');
  await page.getByRole('button', { name: 'Load slot', exact: true }).click();
  const dialog = page.locator('.decision-dialog'); await expect(dialog).toContainText('every participant');

  await page.mouse.click(600, 450); await page.mouse.wheel(0, -250); await page.keyboard.press('ArrowUp');
  await expect(dialog).toBeVisible(); await expect(page.locator('canvas')).toHaveAttribute('data-camera', camera!);
  await page.keyboard.press('Escape'); await expect(dialog).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Load slot', exact: true })).toBeFocused();
  await assertExact(await bootstrap(page),before,"await bootstrap(page)");
});
