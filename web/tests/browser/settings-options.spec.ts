// P9-14: ExAV ConfigDialog (ツール → オプション) closure. Game → Settings opens Settings (game messages, bankruptcy);
// View holds the 全般 drawing options and the フォント tab: poles, then Station names and Train names, each with a
// family, a size in points (FontDialog 8–16) and a colour, and the black sample. Every option is local to the browser with
// the GlobalOptions default, applies at once (no OK/Cancel) and survives a reload; a browser that refuses storage keeps the
// choice for the page and says so in the panel. EN desktop Owner, then a JA 430 px touch Observer with storage refused;
// the save never changes.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { closePanel, openMenu, openPanel, ready } from './browser-helpers.ts';

const [en, ja] = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8'))) as Record<string, string>[];
const evidence = (name: string) => `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}`;
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
const stored = (p: Page, key: string) => p.evaluate(k => JSON.parse(localStorage.getItem(k) ?? 'null'), key);
const sample = (p: Page, id: string) => p.getByTestId(id).evaluate(e => {
  const s = getComputedStyle(e); return { size: s.fontSize, family: s.fontFamily, color: s.color, background: s.backgroundColor };
});
test.use({ actionTimeout: 15_000 });

test('P9-14 EN desktop Owner: ConfigDialog options in Settings and View with the source defaults, kept per browser', async ({ page }) => {
  test.setTimeout(120000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto('/'); await ready(page);
  const initial = await save(page);

  // ツール → オプション is Game → Settings → Options.
  await openMenu(page, 'settings');
  const item = page.locator('#game-menu button[data-menu-source~="menuItem_option"]');
  await expect(item).toHaveText(en.gameOptions);
  await item.click();
  await expect(page.locator('.primary-panel h2')).toHaveText(en.gameOptions);
  await expect(page.getByTestId('message-settings')).toBeVisible();
  await expect(page.getByTestId('bankruptcy-settings')).toBeVisible();
  await expect(page.getByTestId('bankruptcy-owner-only')).toHaveCount(0);
  const smooth = page.getByLabel(en.smoothTrains, { exact: true });
  await expect(smooth).toBeChecked(); await expect(smooth).toBeEnabled();
  await smooth.uncheck();
  await expect.poll(() => stored(page, 'freetrain-online.smooth-trains.v1')).toEqual({ enabled: false });
  await expect(page.getByTestId('preferences-save-failed')).toHaveCount(0);
  await closePanel(page);

  // View: the GlobalOptions defaults.
  await openPanel(page, 'view');
  const poles = page.getByLabel(en.showPoles, { exact: true }), speed = page.getByLabel(en.showSpeedLimits, { exact: true });
  await expect(poles).toBeChecked(); await expect(speed).toBeChecked();
  const station = page.getByTestId('station-name-options'), train = page.getByTestId('train-name-options');
  await expect(station.locator('legend')).toHaveText(en.stationNames); await expect(train.locator('legend')).toHaveText(en.trainNames);
  await expect(page.getByLabel(en.stationNamesVisible, { exact: true })).toBeChecked();
  await expect(page.getByLabel(en.trainNamesVisible, { exact: true })).not.toBeChecked();
  const stationSize = page.getByLabel(en.stationNameSize, { exact: true }), trainSize = page.getByLabel(en.trainNameSize, { exact: true });
  await expect(stationSize).toHaveValue('10'); await expect(trainSize).toHaveValue('8');
  await expect(stationSize).toHaveAttribute('min', '8'); await expect(stationSize).toHaveAttribute('max', '16');
  await expect(page.getByLabel(en.stationNameFont, { exact: true })).toHaveValue('sans-serif');
  await expect(page.getByLabel(en.stationNameColor, { exact: true })).toHaveValue('#ffffff');
  await expect(page.getByLabel(en.trainNameColor, { exact: true })).toHaveValue('#ffff00');
  // The フォント tab's black samples, in points: 10 pt = 13.333 px, 8 pt = 10.667 px; opaque white and yellow (P9-14-F001).
  await expect(page.getByTestId('station-name-sample')).toHaveText(en.stationNameSample);
  expect(await sample(page, 'station-name-sample')).toMatchObject({ color: 'rgb(255, 255, 255)', background: 'rgb(0, 0, 0)', family: 'sans-serif' });
  expect(parseFloat((await sample(page, 'station-name-sample')).size)).toBeCloseTo(40 / 3, 2);
  expect(await sample(page, 'train-name-sample')).toMatchObject({ color: 'rgb(255, 255, 0)', background: 'rgb(0, 0, 0)' });
  expect(parseFloat((await sample(page, 'train-name-sample')).size)).toBeCloseTo(32 / 3, 2);

  // Each choice applies at once; a size outside the FontDialog range is refused.
  await poles.uncheck(); await speed.uncheck();
  await stationSize.fill('14'); await stationSize.press('Tab');
  await stationSize.fill('20'); await stationSize.press('Tab'); await expect(stationSize).toHaveValue('14');
  await page.getByLabel(en.stationNameFont, { exact: true }).selectOption('serif');
  await page.getByLabel(en.trainNamesVisible, { exact: true }).check();
  await page.getByLabel(en.trainNameColor, { exact: true }).fill('#00ccff');
  expect(parseFloat((await sample(page, 'station-name-sample')).size)).toBeCloseTo(56 / 3, 2);
  expect(await sample(page, 'station-name-sample')).toMatchObject({ family: 'serif' });
  expect(await sample(page, 'train-name-sample')).toMatchObject({ color: 'rgb(0, 204, 255)' });
  await expect.poll(() => stored(page, 'freetrain-online.railway-display.v1')).toEqual({ poles: false, speedLimits: false });
  await expect.poll(() => stored(page, 'freetrain-online.station-labels.v2')).toEqual({ visible: true, font: 'serif', size: 14, color: '#ffffff' });
  await expect.poll(() => stored(page, 'freetrain-online.train-labels.v2')).toEqual({ visible: true, font: 'sans-serif', size: 8, color: '#00ccff' });
  await expect(page.getByTestId('preferences-save-failed')).toHaveCount(0);
  await page.screenshot({ path: evidence('settings-options-en-view.png') });

  // Kept across a reload.
  await page.reload(); await ready(page);
  await openPanel(page, 'view');
  await expect(page.getByLabel(en.showPoles, { exact: true })).not.toBeChecked();
  await expect(page.getByLabel(en.showSpeedLimits, { exact: true })).not.toBeChecked();
  await expect(page.getByLabel(en.stationNameSize, { exact: true })).toHaveValue('14');
  await expect(page.getByLabel(en.trainNamesVisible, { exact: true })).toBeChecked();
  await expect(page.getByLabel(en.trainNameColor, { exact: true })).toHaveValue('#00ccff');
  // Close and Escape leave the panel; there is no Cancel to undo a choice.
  await page.keyboard.press('Escape'); await expect(page.locator('.primary-panel')).toHaveCount(0);
  await assertExact(await save(page), initial, 'local options never change the save');
  expect(errors).toEqual([]);
});

test('P9-14 JA 430 px touch Observer: options for every role, storage refused keeps the choice for the page', async ({ page, browser, baseURL }) => {
  test.setTimeout(120000);
  const errors: string[] = [];
  await page.goto('/'); await ready(page);
  const initial = await save(page);
  const context = await browser.newContext({ baseURL, viewport: { width: 430, height: 860 }, isMobile: true, hasTouch: true }), peer = await context.newPage();
  peer.on('pageerror', e => errors.push(String(e)));
  try {
    await peer.addInitScript(() => {
      localStorage.setItem('freetrain-online.locale', 'ja');
      localStorage.setItem('freetrain-online.smooth-trains.v1', '{"enabled":false}');
      Storage.prototype.setItem = () => { throw new DOMException('refused', 'QuotaExceededError'); };
    });
    expect((await peer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await peer.goto('/'); await ready(peer, 'ja');

    await openPanel(peer, 'view', 'ja');
    const failed = peer.getByTestId('preferences-save-failed');
    await expect(failed).toHaveText(ja.preferencesSaveFailed); await expect(failed).toHaveAttribute('role', 'alert');
    const poles = peer.getByLabel(ja.showPoles, { exact: true });
    await expect(poles).toBeChecked(); await poles.tap(); await expect(poles).not.toBeChecked();
    await expect(peer.getByTestId('station-name-sample')).toHaveText('駅名サンプル');
    await expect(peer.getByTestId('train-name-sample')).toHaveText('列車名サンプル');
    await expect(peer.getByLabel(ja.trainNameSize, { exact: true })).toHaveValue('8');
    await peer.getByLabel(ja.trainNamesVisible, { exact: true }).tap();
    await expect(peer.getByLabel(ja.trainNamesVisible, { exact: true })).toBeChecked();
    expect(await peer.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await peer.screenshot({ path: evidence('settings-options-ja-view.png') });
    await closePanel(peer);

    // Settings: the local message choice works for an Observer; the bankruptcy rule stays the Owner's.
    await openPanel(peer, 'settings', 'ja');
    await expect(peer.getByTestId('preferences-save-failed')).toHaveText(ja.preferencesSaveFailed);
    await expect(peer.getByLabel(ja.messageStyle, { exact: true })).toBeEnabled();
    await peer.getByLabel(ja.messageStyle, { exact: true }).selectOption('box');
    await expect(peer.getByLabel(ja.messageStyle, { exact: true })).toHaveValue('box');
    // Smooth trains is local, so an Observer's stored choice applies and can be changed.
    const smooth = peer.getByLabel(ja.smoothTrains, { exact: true });
    await expect(smooth).toBeEnabled(); await expect(smooth).not.toBeChecked();
    await smooth.tap(); await expect(smooth).toBeChecked();
    await expect(peer.getByTestId('bankruptcy-owner-only').or(peer.getByTestId('bankruptcy-unavailable'))).toBeVisible();
    expect(await peer.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await peer.screenshot({ path: evidence('settings-options-ja-settings.png') });
    await closePanel(peer);

    // Nothing was kept: after a reload the source defaults are back.
    await peer.reload(); await ready(peer, 'ja');
    await openPanel(peer, 'view', 'ja');
    await expect(peer.getByLabel(ja.showPoles, { exact: true })).toBeChecked();
    await expect(peer.getByLabel(ja.trainNamesVisible, { exact: true })).not.toBeChecked();
  } finally { await context.close(); }
  await assertExact(await save(page), initial, 'an Observer\'s options never change the save');
  expect(errors).toEqual([]);
});
