import { readFileSync } from 'node:fs';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, catalogCard, evidenceDirectory, openPanel, openTask, ready } from './browser-helpers.ts';
import { waitForMapDraw } from './map-picking.ts';
import { bundledProfilesData } from '../helpers/prepared-content.ts';

// On a phone, an object picked for placement leaves only a review line, Confirm and Cancel over the map.
const [en, ja] = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8'))) as Record<string, string>[];
const catalog = (page: Page) => page.locator('#building-catalog'), card = (page: Page) => page.locator('.tool-card');
const canvas = (page: Page) => page.locator('canvas.world-canvas');
const button = (page: Page, name: string) => card(page).getByRole('button', { name, exact: true });
async function empty(page: Page) {
  const s = await state(page), fence = { epoch: s.worldEpoch, revision: s.revision };
  const preview = await page.request.post('/api/worlds/empty/preview', { data: { name: 'Compact placement', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, ...fence } });
  expect(preview.ok()).toBe(true); const c = await preview.json();
  expect((await page.request.post('/api/worlds/empty/commit', { data: { id: c.id, requestHash: c.requestHash, candidateHash: c.candidateHash, ...fence } })).ok()).toBe(true);
}
/** The part of the map no panel, bar or toolbar covers, over the whole screen. */
const clear = (page: Page) => canvas(page).evaluate(el => {
  const r = el.getBoundingClientRect(); let open = 0, all = 0;
  for (let y = 4; y < innerHeight; y += 8) for (let x = 4; x < innerWidth; x += 8) { all++; if (y >= r.top && document.elementFromPoint(x, y) === el) open++; }
  return open / all;
});
async function tapMap(page: Page, dx = 0, dy = 0) {
  await waitForMapDraw(page);
  const b = (await canvas(page).boundingBox())!; await page.touchscreen.tap(b.x + b.width / 2 + dx, b.y + b.height * .45 + dy);
}
const structures = bundledProfilesData().cityProfile.structures as { kind: string; sizeX: number; sizeY: number; reference: { recipeId: string } }[];

test.use({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, coordinateFields: false });

test('compact placement: a chosen building leaves the map clear, builds repeatedly, and Cancel brings the panels back', async ({ page }) => {
  test.setTimeout(120_000);
  const evidence = await evidenceDirectory('compact-placement');
  await page.goto('/'); await ready(page); await empty(page); await ready(page);
  await openTask(page, 'city', true);
  await expect(catalog(page)).toBeVisible(); await expect(card(page)).toBeVisible();
  const before = await clear(page); await page.screenshot({ path: `${evidence}/1-panels.png` });

  const search = catalog(page).getByRole('searchbox');
  await search.fill('');
  // A design with nothing left to choose goes straight to the map.
  const plain = await catalog(page).locator('.catalog-item').evaluateAll((cards, ids) =>
    cards.map(c => (c as HTMLElement).dataset.variants!).find(v => ids.includes(v)), structures.filter(d => d.kind === 'fixed').map(d => d.reference.recipeId));
  expect(plain).toBeTruthy();
  await catalogCard(catalog(page), plain!).locator('.catalog-item-main').tap();
  await expect(catalog(page)).toBeHidden(); await expect(card(page).locator('form')).toBeHidden();
  await expect(card(page).getByTestId('task-help')).toHaveText(en.taskHelpCity);
  await expect(card(page).locator('button:visible')).toHaveText([en.cityConfirm, en.cancel]);
  const after = await clear(page); expect(after).toBeGreaterThan(.65); expect(after).toBeGreaterThan(before * 2);
  await page.screenshot({ path: `${evidence}/2-picked.png` });

  const camera = await canvas(page).getAttribute('data-camera'), bar = await card(page).boundingBox();
  for (const [i, dx] of [0, 96].entries()) {
    await tapMap(page, dx); await expect(button(page, en.cityConfirm)).toBeEnabled();
    expect(await card(page).boundingBox()).toEqual(bar);
    if (!i) await page.screenshot({ path: `${evidence}/3-quoted.png` });
    await button(page, en.cityConfirm).tap();
    await expect.poll(async () => (await state(page)).mixed?.city?.structures.length ?? 0).toBe(i + 1);
    await expect(catalog(page)).toBeHidden();
  }
  expect(await canvas(page).getAttribute('data-camera')).toBe(camera);
  // Cancel drops the target first, then returns to the panels.
  await tapMap(page, -96); await expect(button(page, en.cityConfirm)).toBeEnabled();
  await button(page, en.cancelPreview).tap(); await expect(button(page, en.cityConfirm)).toBeDisabled(); await expect(catalog(page)).toBeHidden();
  await button(page, en.cancel).tap(); await expect(catalog(page)).toBeVisible(); await expect(card(page).locator('form')).toBeVisible();
  // View → Building catalog also brings them back rather than closing the hidden catalog.
  await catalogCard(catalog(page), plain!).locator('.catalog-item-main').tap(); await expect(catalog(page)).toBeHidden();
  await openPanel(page, 'catalog'); await expect(catalog(page)).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
});

test('compact placement JA: a design with options waits, and a tool without a catalog collapses on the first tap', async ({ page }) => {
  test.setTimeout(120_000);
  const evidence = await evidenceDirectory('compact-placement');
  await page.goto('/'); await ready(page); await empty(page);
  await openPanel(page, 'settings'); await page.getByLabel(en.language, { exact: true }).selectOption('ja'); await page.keyboard.press('Escape'); await ready(page, 'ja');
  await openTask(page, 'signal', true);
  await catalog(page).locator('.catalog-item-main').first().tap(); await expect(catalog(page)).toBeVisible();
  const place = catalog(page).getByRole('button', { name: ja.placeOnMap, exact: true }); await place.scrollIntoViewIfNeeded();
  await page.screenshot({ path: `${evidence}/4-options-ja.png` });
  await place.tap(); await expect(catalog(page)).toBeHidden(); await expect(button(page, ja.cancel)).toBeVisible();
  await page.screenshot({ path: `${evidence}/5-signal-ja.png` });

  await openTask(page, 'build', true); await expect(card(page).locator('form')).toBeVisible();
  const b = (await canvas(page).boundingBox())!; await waitForMapDraw(page); await page.touchscreen.tap(b.x + b.width / 2, b.y + 300);
  await expect(card(page).locator('form')).toBeHidden(); await expect(button(page, ja.cancelPreview)).toBeEnabled();
  await page.screenshot({ path: `${evidence}/6-track-ja.png` });
  // Removal keeps its card.
  await openTask(page, 'remove', true); await page.touchscreen.tap(b.x + b.width / 2, b.y + 300);
  await expect(card(page).locator('h2')).toBeVisible();
});

test('compact placement: a wide window keeps its panels', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ baseURL, viewport: { width: 1280, height: 580 }, isMobile: false, hasTouch: false }), page = await context.newPage();
  try {
    await page.goto('/'); await ready(page); await empty(page); await ready(page);
    await openTask(page, 'city'); await catalog(page).locator('.catalog-item-main').first().click();
    await expect(catalog(page)).toBeVisible(); await expect(card(page).locator('form')).toBeVisible();
    await expect(page.getByRole('button', { name: en.placeOnMap, exact: true })).toHaveCount(0);
  } finally { await context.close(); }
});
