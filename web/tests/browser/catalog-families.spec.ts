import { bundledProfilesData } from '../helpers/prepared-content.ts';
// P9-10: every remaining selector family browses and selects through the shared
// catalog in EN/JA, opens its own task and page, keeps its choice locally, and
// invalidates a quote without changing the save, with keyboard, narrow-touch and
// Observer coverage.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState, chooseCatalog, chooseCatalogNode, openPanel, ready, openTask, expectTask, catalogVariantIds, chooseCatalogVariant } from './browser-helpers.ts';

const texts = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8')));
test.use({ hasTouch: true, actionTimeout: 10_000 });
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
async function empty(p: Page) {
  const s = await canonicalState(p), r = await p.request.post('/api/worlds/empty/preview', { data: { name: 'Catalog families', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, epoch: s.worldEpoch, revision: s.revision } });
  expect(r.ok()).toBe(true); const c = await r.json();
  expect((await p.request.post('/api/worlds/empty/commit', { data: { id: c.id, requestHash: c.requestHash, candidateHash: c.candidateHash, epoch: s.worldEpoch, revision: s.revision } })).ok()).toBe(true);
}
const ids = {
  tunnel: '{3E66FC7A-2B58-4182-8A8E-2D5A01BE78E5}', single2: '{FD1635C1-05BF-41af-9185-4891B983E2A4}', syosei: '{FAF0E7F9-3BCA-49B4-9F80-D0216B2D136A}',
  hedge: '{3C004934-9F91-46C1-C477-CA3AD090FC3A}-4', farmland: '{168C94A9-1D5B-4160-BBD8-21C830DCB752}-0,0', farmland2: '{168C94A9-1D5B-4160-BBD8-21C830DCB752}-1,0',
  stadium: '{458C17B4-9426-4060-97B5-9A7090664175}', terrace: '{28AF2E4F-AAF2-4007-84B8-5CCBD1DB10B0}',
};
// Category, its number of exact choices, the number of cards that carry art, and one localized title.
const families = [
  { id: 'pole', choices: 4, art: 4, title: 'poleSingle2' },
  { id: 'specialRail', choices: 4, art: 4, title: 'tunnelTask' },
  { id: 'road', choices: 3, art: 3, title: 'roadSyosei' },
  { id: 'ground', choices: 48, art: 8, title: 'groundRicefield' },
  { id: 'fence', choices: 17, art: 17, title: 'fenceHighHedge' },
  { id: 'structure', choices: 2, art: 2, title: 'terraceTool' },
] as const;

for (const ja of [false, true]) test(`P9-10 catalog families ${ja ? 'JA narrow touch' : 'EN keyboard'} browse select open tasks retain invalidate and observe`, async ({ page, browser, baseURL }) => {
  test.setTimeout(180000);
  const t = texts[ja ? 1 : 0], locale = ja ? 'ja' : 'en';
  if (ja) await page.setViewportSize({ width: 430, height: 860 });
  await page.addInitScript(l => localStorage.setItem('freetrain-online.locale', l), locale);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  const context = await browser.newContext({ baseURL }), peer = await context.newPage();
  const press = async (target: ReturnType<Page['locator']>) => { if (ja) await target.tap(); else await target.click(); };
  const tool = (name: string) => page.locator('.tool-strip').getByRole('button', { name, exact: true });
  try {
    await page.goto('/'); await ready(page, locale); await empty(page); await ready(page, locale);
    const cat = page.locator('#building-catalog');
    const camera = await page.locator('canvas.world-canvas').getAttribute('data-camera'), initial = await save(page);

    // Browsing: every family lists its exact choices, localized titles and source art.
    await openPanel(page, 'catalog', locale); await expect(cat).toBeVisible();
    for (const family of families) {
      await chooseCatalogNode(cat, family.id, ja);
      await expect.poll(async () => (await catalogVariantIds(cat)).length).toBe(family.choices);
      await expect(cat.locator('.catalog-item-main strong', { hasText: t[family.title] }).first()).toBeVisible();
      // A card draws its picture only near the visible part of the list.
      for (const preview of await cat.locator('.catalog-preview').all()) await preview.scrollIntoViewIfNeeded();
      await expect(cat.locator('.catalog-preview img')).toHaveCount(family.art);
      for (const image of await cat.locator('.catalog-preview img').all()) expect(await image.evaluate(el => (el as HTMLImageElement).decode().then(() => (el as HTMLImageElement).naturalWidth))).toBeGreaterThan(0);
      // Author and plugin are shown in the placement dialog, not on the cards.
      await expect(cat.getByTestId('object-plugin')).toHaveCount(0);
    }
    // Merely browsing changes neither the save nor the camera.
    await assertExact(await save(page), initial, 'browsing preserves the save');
    expect(await page.locator('canvas.world-canvas').getAttribute('data-camera')).toBe(camera);

    // Selecting opens the card's own task and page; the tool command stays the tool's own.
    const choose = async (family: string, id: string, direction?: number) => {
      await chooseCatalogNode(cat, family, ja);
      await chooseCatalogVariant(cat, id, async target => { if (!ja) { await target.focus(); await page.keyboard.press('Enter'); } else await target.tap(); });
      const item = cat.locator(`li[data-variant="${id}"]`); await expect(item).toHaveClass(/catalog-active/);
      if (direction !== undefined) await press(item.locator('.catalog-options').last().getByRole('button').nth(direction / 2));
    };
    await choose('specialRail', ids.tunnel); await expectTask(page, 'tunnel');
    await choose('pole', ids.single2); await expectTask(page, 'pole');
    await expect(page.getByTestId('catalog-selection')).toHaveText(`${t.poleType}: ${t.poleSingle2}`);
    await choose('road', ids.syosei); await expect(tool(t.roadTask)).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByTestId('catalog-selection')).toHaveText(`${t.roadStyle}: ${t.roadSyosei}`);
    await choose('structure', ids.terrace); await expect(tool(t.terrainTool)).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByLabel(t.terrainScope, { exact: true })).toHaveValue('terrace');
    await choose('structure', ids.stadium); await expectTask(page, 'stadium');
    await choose('fence', ids.hedge); await expect(page.getByLabel(t.landAction, { exact: true })).toHaveValue('fence');
    await expect(page.getByTestId('catalog-selection')).toHaveText(`${t.fenceType}: ${t.fenceLowHedge}`);
    await choose('ground', ids.farmland); await expect(page.getByLabel(t.landAction, { exact: true })).toHaveValue('cover');
    await assertExact(await save(page), initial, 'selection preserves the save');

    // A different choice invalidates the quote; the coordinates stay for the next preview.
    await press(cat.getByRole('button', { name: t.closeCatalog, exact: true }));
    for (const [label, value] of [[t.landAnchorX, 14], [t.landAnchorY, 12], [t.landEndX, 15], [t.landEndY, 13]] as const) await page.getByLabel(label, { exact: true }).fill(String(value));
    const confirm = page.getByRole('button', { name: t.groundConfirm, exact: true });
    await page.locator('.land-task form').getByRole('button', { name: t.groundCheck, exact: true }).click(); await expect(confirm).toBeEnabled();
    await chooseCatalog(page, ids.farmland2, { tap: ja }); await expect(confirm).toBeDisabled();
    await expect(page.getByLabel(t.landAnchorX, { exact: true })).toHaveValue('14');
    await assertExact(await save(page), initial, 'invalidation preserves the save');

    // Retention: each family keeps its choice across tool switches; search is per category.
    // The strip's first button is Inspect (its label follows the world kind).
    await press(page.locator('.tool-strip button').first()); await openTask(page, 'pole', ja);
    await expect(page.getByTestId('catalog-selection')).toHaveText(`${t.poleType}: ${t.poleSingle2}`);
    await chooseCatalog(page, ids.single2, { keepOpen: true, tap: ja }); await cat.getByLabel(t.catalogSearch, { exact: true }).fill('zz-none');
    await expect(cat.getByText(t.catalogNoResults)).toBeVisible();
    // '1' matches poles and stations, so the tree still offers both.
    await cat.getByLabel(t.catalogSearch, { exact: true }).fill('1');
    await chooseCatalogNode(cat, 'station', ja); await expect(cat.getByLabel(t.catalogSearch, { exact: true })).toHaveValue('');
    await chooseCatalogNode(cat, 'pole', ja); await expect(cat.getByLabel(t.catalogSearch, { exact: true })).toHaveValue('1');
    await cat.getByLabel(t.catalogSearch, { exact: true }).fill('');
    if (ja) expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/catalog-families-${locale}.png` });

    // Observers browse and select without entering construction.
    expect((await peer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await peer.addInitScript(l => localStorage.setItem('freetrain-online.locale', l), locale); await peer.goto('/'); await ready(peer, locale);
    await openPanel(peer, 'catalog', locale); const viewer = peer.locator('#building-catalog');
    await chooseCatalogNode(viewer, 'specialRail');
    await chooseCatalogVariant(viewer,ids.tunnel);
    await expect(viewer.locator(`li[data-variant="${ids.tunnel}"]`)).toHaveClass(/catalog-active/);
    await expect(peer.locator('.tool-strip button').first()).toHaveAttribute('aria-pressed', 'true');
    await assertExact(await save(page), initial, 'observer browsing preserves the save');
    expect(errors).toEqual([]);
  } finally { await context.close(); }
});

test('built in platform, passage and speed choices live in their task controls',async({page})=>{
  await page.goto('/');await ready(page);
  const t=texts[0];
  await openTask(page,'speed');
  await page.getByLabel(t.speedValue,{exact:true}).selectOption({label:t.speedFast});
  await expect(page.getByLabel(t.speedValue,{exact:true})).toHaveValue(bundledProfilesData().speedLimitIcons.fast.id);
  await openTask(page,'station');
  await page.getByRole('tab',{name:t.platformTab,exact:true}).click();
  await page.getByLabel(t.platformStyle,{exact:true}).selectOption('wide');
  await page.getByLabel(t.platformDirection,{exact:true}).selectOption('6');
  await expect(page.getByLabel(t.platformStyle,{exact:true})).toHaveValue('wide');
  await page.getByRole('tab',{name:t.passageTab,exact:true}).click();
  await page.getByLabel(t.passageMaterial,{exact:true}).selectOption('green');
  await expect(page.getByLabel(t.passageMaterial,{exact:true})).toHaveValue('green');
});
