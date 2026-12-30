import { readFileSync } from 'node:fs';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, catalogCard, evidenceDirectory, openPanel, openTask, ready, stripButton } from './browser-helpers.ts';
import { waitForMapDraw } from './map-picking.ts';
import { bundledProfilesData } from '../helpers/prepared-content.ts';

// On a phone the catalog opens over the whole map. An object picked for placement shrinks it to a strip above a review line,
// Confirm and Cancel.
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

const strip = (page: Page) => page.locator('.catalog-strip'), openStrip = (page: Page) => strip(page).locator('.catalog-strip-open');
/** The catalog covers everything below the tool strip. */
const covers = (page: Page) => expect.poll(async () => { const c = await catalog(page).boundingBox(), m = await canvas(page).boundingBox(); return JSON.stringify(c) === JSON.stringify(m); }).toBe(true);
const plainDesign = (page: Page) => catalog(page).locator('.catalog-item').evaluateAll((cards, ids) =>
  cards.map(c => (c as HTMLElement).dataset.variants!).filter(v => ids.includes(v)), structures.filter(d => d.kind === 'fixed').map(d => d.reference.recipeId));

test('compact placement: the catalog covers the map, a building shrinks it to a strip, and the strip opens it again', async ({ page }) => {
  test.setTimeout(120_000);
  const evidence = await evidenceDirectory('compact-placement');
  await page.goto('/'); await ready(page); await empty(page); await ready(page);
  await openTask(page, 'city', true);
  await expect(catalog(page)).toBeVisible(); await covers(page); await expect(card(page)).toBeHidden(); await expect(strip(page)).toHaveCount(0);
  await page.screenshot({ path: `${evidence}/1-catalog.png` });

  const [first, second] = await plainDesign(page); expect(second).toBeTruthy();
  const main = (id: string) => catalogCard(catalog(page), id).locator('.catalog-item-main');
  const name = await main(first).locator('strong').innerText(), other = await main(second).locator('strong').innerText();
  await main(first).tap();
  await expect(catalog(page)).toBeHidden(); await expect(card(page).locator('form')).toBeHidden();
  await expect(openStrip(page)).toContainText(name);
  await expect(card(page).getByTestId('task-help')).toHaveText(en.taskHelpCity);
  await expect(card(page).locator('button:visible')).toHaveText([en.cityConfirm, en.cancel]);
  expect(await clear(page)).toBeGreaterThan(.6);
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
  // Another building: the catalog returns where it was, with the chosen card in view.
  await openStrip(page).tap(); await covers(page); await expect(strip(page)).toHaveCount(0); await expect(main(first)).toBeInViewport();
  await main(second).tap(); await expect(catalog(page)).toBeHidden(); await expect(openStrip(page)).toContainText(other);
  // Reduce goes back to the map without choosing.
  await openStrip(page).tap(); await catalog(page).getByRole('button', { name: en.collapsePanel, exact: true }).tap();
  await expect(catalog(page)).toBeHidden(); await expect(openStrip(page)).toContainText(other); await expect(button(page, en.cancel)).toBeVisible();
  // Options shows the whole task card over the map; a tap on the map folds it.
  const options = strip(page).getByRole('button', { name: en.options, exact: true });
  await options.tap(); await expect(card(page).locator('form')).toBeVisible(); await expect(catalog(page)).toBeHidden();
  await page.screenshot({ path: `${evidence}/4-options.png` });
  await options.tap(); await expect(card(page).locator('form')).toBeHidden();
  expect(await canvas(page).getAttribute('data-camera')).toBe(camera);
  // Cancel drops the target first, then returns to the catalog.
  await tapMap(page, -96); await expect(button(page, en.cityConfirm)).toBeEnabled();
  await button(page, en.cancelPreview).tap(); await expect(button(page, en.cityConfirm)).toBeDisabled(); await expect(catalog(page)).toBeHidden();
  await button(page, en.cancel).tap(); await covers(page);
  // View → Building catalog also opens it from the strip rather than closing it.
  await main(first).tap(); await expect(catalog(page)).toBeHidden();
  await openPanel(page, 'catalog'); await covers(page);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  // Leaving the task closes the catalog and its strip.
  await main(first).tap(); await expect(strip(page)).toBeVisible();
  await stripButton(page, 'city').tap(); await expect(strip(page)).toHaveCount(0); await expect(catalog(page)).toHaveCount(0); await expect(card(page)).toHaveCount(0);
});

test('compact placement JA: the strip holds the design\'s options, and a tool without a catalog collapses on the first tap', async ({ page }) => {
  test.setTimeout(120_000);
  const evidence = await evidenceDirectory('compact-placement');
  await page.goto('/'); await ready(page); await empty(page);
  await openPanel(page, 'settings'); await page.getByLabel(en.language, { exact: true }).selectOption('ja'); await page.keyboard.press('Escape'); await ready(page, 'ja');
  await openTask(page, 'signal', true); await covers(page);
  await catalog(page).locator('.catalog-item-main').first().tap(); await expect(catalog(page)).toBeHidden(); await expect(button(page, ja.cancel)).toBeVisible();
  const south = strip(page).locator('.catalog-strip-options button').nth(2);
  await south.tap(); await expect(south).toHaveAttribute('aria-pressed', 'true'); await expect(catalog(page)).toBeHidden();
  await page.screenshot({ path: `${evidence}/5-signal-ja.png` });
  // Back in the catalog, the chosen card keeps the option; changing it there waits for Place on map.
  await openStrip(page).tap();
  const active = catalog(page).locator('.catalog-active'), place = catalog(page).getByRole('button', { name: ja.placeOnMap, exact: true });
  await expect(active.locator('.catalog-options button').nth(2)).toHaveAttribute('aria-pressed', 'true');
  await active.locator('.catalog-options button').nth(1).tap(); await expect(catalog(page)).toBeVisible();
  await place.tap(); await expect(catalog(page)).toBeHidden();
  await expect(strip(page).locator('.catalog-strip-options button').nth(1)).toHaveAttribute('aria-pressed', 'true');

  await openTask(page, 'build', true); await expect(card(page).locator('form')).toBeVisible(); await expect(strip(page)).toHaveCount(0);
  const b = (await canvas(page).boundingBox())!; await waitForMapDraw(page); await page.touchscreen.tap(b.x + b.width / 2, b.y + 300);
  await expect(card(page).locator('form')).toBeHidden(); await expect(button(page, ja.cancelPreview)).toBeEnabled();
  await page.screenshot({ path: `${evidence}/6-track-ja.png` });
  // Removal keeps its card.
  await openTask(page, 'remove', true); await page.touchscreen.tap(b.x + b.width / 2, b.y + 300);
  await expect(card(page).locator('h2')).toBeVisible();
});

test('compact placement: a phone held sideways puts the strip beside the bar', async ({ page }) => {
  const evidence = await evidenceDirectory('compact-placement');
  await page.setViewportSize({ width: 844, height: 390 });
  await page.goto('/'); await ready(page); await empty(page); await ready(page);
  await openTask(page, 'city', true); await covers(page);
  await page.screenshot({ path: `${evidence}/7-sideways-catalog.png` });
  await catalog(page).locator('.catalog-item-main').first().tap(); await expect(catalog(page)).toBeHidden();
  const s = (await strip(page).boundingBox())!, c = (await card(page).boundingBox())!;
  expect(s.y).toBe(c.y); expect(s.x + s.width).toBeLessThanOrEqual(c.x + 1); expect(await clear(page)).toBeGreaterThan(.4);
  await page.screenshot({ path: `${evidence}/8-sideways-picked.png` });
});

test('compact placement: a wide window keeps its panels', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ baseURL, viewport: { width: 1280, height: 580 }, isMobile: false, hasTouch: false }), page = await context.newPage();
  try {
    await page.goto('/'); await ready(page); await empty(page); await ready(page);
    await openTask(page, 'city'); await catalog(page).locator('.catalog-item-main').first().click();
    await expect(catalog(page)).toBeVisible(); await expect(card(page).locator('form')).toBeVisible();
    await expect(page.getByRole('button', { name: en.placeOnMap, exact: true })).toHaveCount(0); await expect(strip(page)).toHaveCount(0);
  } finally { await context.close(); }
});
