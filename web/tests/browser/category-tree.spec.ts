// P9-11: CategoryTreeWnd (建物類別一覧) is the catalog's category tree
// (OWNER-CATEGORY-TREE-2026-12-08): menu groups, the catalog categories in source
// order, and City buildings' / ground cover's source groups. Keyboard tree
// navigation with selection following focus, deep selection, search with Show all
// (全表示), the current-choice marker, reveal from a task, EN/JA, narrow touch and
// an Observer, all without changing the save.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState, catalogNode, chooseCatalogNode, expectCatalogNode, openPanel, openTask, ready } from './browser-helpers.ts';

const texts = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8')));
test.use({ hasTouch: true, actionTimeout: 10_000 });
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
async function empty(p: Page) {
  const s = await canonicalState(p), r = await p.request.post('/api/worlds/empty/preview', { data: { name: 'Category tree', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, epoch: s.worldEpoch, revision: s.revision } });
  expect(r.ok()).toBe(true); const c = await r.json();
  expect((await p.request.post('/api/worlds/empty/commit', { data: { id: c.id, requestHash: c.requestHash, candidateHash: c.candidateHash, epoch: s.worldEpoch, revision: s.revision } })).ok()).toBe(true);
}
const half = catalogNode('city', 'Half-voxel buildings');
const oldHouses = catalogNode('city', 'Half-voxel buildings', 'Old houses');
const farmland = catalogNode('ground', 'farmland'), rice = catalogNode('ground', 'rice');
const farmlandCard = '{168C94A9-1D5B-4160-BBD8-21C830DCB752}-0,0';

test('P9-11 category tree EN keyboard navigation, deep selection, search, Show all and reveal', async ({ page }) => {
  test.setTimeout(120000);
  const t = texts[0], errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page); await empty(page); await ready(page);
  const initial = await save(page), cat = page.locator('#building-catalog'), cards = cat.locator('.catalog-item');
  const node = (id: string) => cat.locator(`[role="treeitem"][data-catalog-node='${id}']`);
  const path = cat.getByTestId('catalog-tree-path');

  // View → Building catalog is the docking content's menu item: the tree is shown and its selected node focused.
  await openPanel(page, 'catalog'); await expect(cat).toBeVisible();
  await expect(cat.locator('.catalog-tree-toggle')).toHaveAttribute('aria-expanded', 'true');
  await expect(cat.getByRole('tree', { name: t.catalogCategory, exact: true })).toBeVisible();
  await expect(node('signal')).toBeFocused(); await expect(node('signal')).toHaveAttribute('aria-selected', 'true');
  await expect(path).toHaveText(`${t.menuRail} › ${t.signalTask}`);
  // Source order: the menu bar, then each menu's categories.
  await expect(cat.locator('.catalog-tree > [role="treeitem"]')).toHaveCount(3);
  await expect(node('menu:rail').locator(':scope > [role="group"] > [role="treeitem"]')).toHaveCount(8);
  expect(await node('menu:rail').locator(':scope > [role="group"] > [role="treeitem"]').evaluateAll(n => n.map(e => e.getAttribute('data-catalog-node'))))
    .toEqual(['station', 'platform', 'passage', 'stationary', 'signal', 'speed', 'pole', 'specialRail']);

  // A TreeView selects on arrow keys: selection follows focus.
  await page.keyboard.press('ArrowDown'); await expect(node('speed')).toBeFocused(); await expectCatalogNode(cat, 'speed'); await expect(cards).toHaveCount(3);
  await page.keyboard.press('Home'); await expect(node('menu:rail')).toBeFocused(); await expectCatalogNode(cat, 'speed');
  await page.keyboard.press('ArrowLeft'); await expect(node('menu:rail')).toHaveAttribute('aria-expanded', 'false');
  await page.keyboard.press('ArrowRight'); await expect(node('menu:rail')).toHaveAttribute('aria-expanded', 'true');
  await page.keyboard.press('End'); await expect(node('menu:construction')).toBeFocused();
  await page.keyboard.press('ArrowRight'); await page.keyboard.press('ArrowRight');
  await expect(node('city')).toBeFocused(); await expectCatalogNode(cat, 'city'); await expect(cat.locator('[data-catalog-variant]')).toHaveCount(129);
  // Deep selection by keyboard: City buildings › Half-voxel buildings › Old houses.
  await page.keyboard.press('ArrowRight'); await expect(node('city')).toHaveAttribute('aria-expanded', 'true');
  for (let n = 0; n < 30 && !await node(half).evaluate(e => e === document.activeElement); n++) await page.keyboard.press('ArrowDown');
  await expect(node(half)).toBeFocused(); await expectCatalogNode(cat, half); await expect(cards).toHaveCount(8);
  await page.keyboard.press('ArrowRight'); await page.keyboard.press('ArrowRight');
  await expect(node(oldHouses)).toBeFocused(); await expectCatalogNode(cat, oldHouses); await expect(cards).toHaveCount(8);
  await expect(path).toHaveText(`${t.menuConstruction} › ${t.cityTask} › Half-voxel buildings › Old houses`);
  await expect(node(oldHouses)).toHaveAttribute('aria-level', '4');
  await page.keyboard.press('ArrowLeft'); await expect(node(half)).toBeFocused(); await expectCatalogNode(cat, half);
  await page.keyboard.press('ArrowRight'); await page.keyboard.press('Enter'); await expectCatalogNode(cat, oldHouses);

  // The node holding the current choice is marked.
  await cat.locator('[data-catalog-variant]').first().click();
  await expect(node(oldHouses).locator(':scope > .catalog-tree-row .catalog-tree-current')).toBeVisible();
  await expect(cat.locator('.catalog-tree-current')).toHaveCount(1);

  // Search filters the cards and the counts; Show all (全表示) off hides nodes without matches.
  await chooseCatalogNode(cat, 'city');
  const search = cat.getByLabel(t.catalogSearch, { exact: true }); await search.fill('Warehouse');
  await expect(node('city')).toHaveAttribute('data-count', String(await cards.count()));
  const warehouse = catalogNode('city', 'Warehouse'), store = catalogNode('city', 'Convenience store');
  await expect(node(store)).toHaveAttribute('data-count', '0'); await expect(node(warehouse)).not.toHaveAttribute('data-count', '0');
  const showAll = cat.getByLabel(t.catalogShowAll, { exact: true }); await expect(showAll).toBeChecked();
  await showAll.uncheck(); await expect(node(store)).toHaveCount(0); await expect(node(warehouse)).toBeVisible();
  await expect(node('signal')).toBeVisible(); await expect(node('city')).toBeVisible();
  await search.fill('zz-none'); await expect(node(warehouse)).toHaveCount(0); await expect(node('city')).toBeVisible();
  await search.fill(''); await showAll.check(); await expect(node(store)).toBeVisible();

  // A task opening its category reveals its current choice: a group that hides it widens to the category.
  await chooseCatalogNode(cat, farmland); await cat.locator(`[data-catalog-variant="${farmlandCard}"]`).click();
  await expect(node(farmland).locator('.catalog-tree-current')).toBeVisible();
  await chooseCatalogNode(cat, rice); await expect(cat.locator(`[data-catalog-variant="${farmlandCard}"]`)).toHaveCount(0);
  await cat.getByRole('button', { name: t.closeCatalog, exact: true }).click(); await expect(cat).toBeHidden();
  await openTask(page, 'land');
  await page.locator('.map-stage .tool-card').getByRole('button', { name: t.chooseFromCatalog, exact: true }).first().click();
  await expect(cat).toBeVisible(); await expectCatalogNode(cat, 'ground');
  await expect(cat.locator(`li[data-variant="${farmlandCard}"]`)).toHaveClass(/catalog-active/);
  // Choosing a node never touches the task's choice; Escape closes the catalog.
  await chooseCatalogNode(cat, 'fence'); await expect(cat.locator('.catalog-active')).toHaveCount(1);
  await node('fence').focus(); await page.keyboard.press('Escape'); await expect(cat).toBeHidden();
  await assertExact(await save(page), initial, 'browsing the category tree preserves the save');
  expect(errors).toEqual([]);
});

// CategoryTreeWnd's ImageList: every row shows its own 16×15 icon from the generic plugin's
// icons.bmp / icons_sp.bmp strips, white transparent, or inherits its parent's.
test('P9-11 category tree node icons', async ({ page }) => {
  test.setTimeout(60000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page);
  const cat = page.locator('#building-catalog');
  await openPanel(page, 'catalog'); await expect(cat).toBeVisible();
  const icon = (id: string) => cat.locator(`[role="treeitem"][data-catalog-node='${id}'] > .catalog-tree-row > .catalog-tree-icon`);
  const factory = catalogNode('city', 'Factory'), creek = catalogNode('ground', 'creek'), forest = catalogNode('ground', 'forest/forestGrass');
  await chooseCatalogNode(cat, factory); await chooseCatalogNode(cat, forest);
  for (const [id, expected] of [['menu:rail', 'icons:14'], ['signal', 'icons:14'], ['menu:construction', 'icons:15'], ['city', 'icons_sp:1'],
    [factory, 'icons:5'], [creek, 'icons_sp:21'], [forest, 'icons_sp:13']] as const)
    await expect(icon(id), id).toHaveAttribute('data-icon', expected);
  await expect.poll(() => icon(factory).evaluate(e => getComputedStyle(e).backgroundImage)).toMatch(/^url\("data:image\/png/);
  expect(await icon(factory).evaluate(e => getComputedStyle(e).backgroundPosition)).toBe('-80px 0px');
  const box = await icon(factory).boundingBox(); expect([box?.width, box?.height]).toEqual([16, 15]);
  await cat.locator(`[data-catalog-node='city']`).evaluate(e => e.scrollIntoView({ block: 'start' }));
  await cat.locator('#catalog-tree').screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/category-tree-icons-en.png` });
  expect(errors).toEqual([]);
});

test('P9-11 category tree JA narrow touch and Observer', async ({ page, browser, baseURL }) => {
  test.setTimeout(120000);
  const t = texts[1], errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.setViewportSize({ width: 430, height: 860 });
  await page.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja'));
  await page.goto('/'); await ready(page, 'ja'); await empty(page); await ready(page, 'ja');
  const initial = await save(page), cat = page.locator('#building-catalog');
  await openPanel(page, 'catalog', 'ja'); await expect(cat).toBeVisible();
  await expect(cat.getByRole('tree', { name: t.catalogCategory, exact: true })).toBeVisible();
  // The open tree expands the sheet; tapping a leaf closes it so the node's cards show.
  const sheet = cat.getByRole('button', { name: t.collapsePanel, exact: true }); await expect(sheet).toHaveAttribute('aria-expanded', 'true');
  await chooseCatalogNode(cat, oldHouses, true);
  await expect(cat.getByRole('tree')).toHaveCount(0); await expect(cat.locator('.catalog-tree-toggle')).toBeFocused();
  await expect(cat.locator('.catalog-item')).toHaveCount(8); await expect(cat.locator('.catalog-item').first()).toBeInViewport();
  await expect(cat.getByTestId('catalog-tree-path')).toHaveText(`${t.menuConstruction} › ${t.cityTask} › 半ボクセル建築 › 古い民家`);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/category-tree-ja-cards.png` });
  // Reopening shows the selected node; Show all (全表示) is a touch target too.
  await cat.locator('.catalog-tree-toggle').tap();
  await expect(cat.locator(`[role="treeitem"][data-catalog-node='${oldHouses}']`)).toBeInViewport();
  const showAll = cat.getByLabel(t.catalogShowAll, { exact: true });
  await showAll.tap(); await expect(showAll).not.toBeChecked(); await showAll.tap(); await expect(showAll).toBeChecked();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/category-tree-ja.png` });

  // Observers browse the tree and choose cards while staying in Inspect.
  const context = await browser.newContext({ baseURL, hasTouch: true }), peer = await context.newPage();
  try {
    expect((await peer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await peer.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja')); await peer.goto('/'); await ready(peer, 'ja');
    await openPanel(peer, 'catalog', 'ja'); const viewer = peer.locator('#building-catalog');
    await chooseCatalogNode(viewer, rice);
    await expect(viewer.locator('.catalog-item')).toHaveCount(1);
    await viewer.locator('[data-catalog-variant]').first().click();
    await expect(viewer.locator('.catalog-active')).toHaveCount(1);
    await expect(peer.locator('.tool-strip button').first()).toHaveAttribute('aria-pressed', 'true');
    await assertExact(await save(page), initial, 'observer tree browsing preserves the save');
    expect(errors).toEqual([]);
  } finally { await context.close(); }
});
