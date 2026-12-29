import { assertExact } from './assertions.ts';
import { expect,extended,test,type Page } from './fixtures.ts';
import { openTask, canonicalState,chooseCatalogNode,closePanel,expectCatalogNode,openPanel,ready,expectTask,catalogCard,catalogVariantIds,chooseCatalogVariant } from './browser-helpers.ts';
import type { TestObservationWindow } from '../../src/lib/test-observation.ts';

test.use({ actionTimeout: 10_000 });
const brickPier = '{98619BD4-46C3-4B91-85FE-11147914F2A5}-B';
const map = (page: Page) => page.locator('canvas.world-canvas');
async function save(page: Page) { return (await page.request.get('/api/saves/download')).body(); }
async function empty(page: Page) {
  const state = await canonicalState(page);
  const response = await page.request.post('/api/worlds/empty/preview', { data: {
    name: 'Catalog workflow', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, epoch: state.worldEpoch, revision: state.revision,
  } });
  expect(response.ok()).toBe(true);
  const candidate = await response.json();
  expect((await page.request.post('/api/worlds/empty/commit', { data: {
    id: candidate.id, requestHash: candidate.requestHash, candidateHash: candidate.candidateHash, epoch: state.worldEpoch, revision: state.revision,
  } })).ok()).toBe(true);
  await expect(map(page)).toHaveAttribute('data-ruleset', 'terrain-state-1'); await ready(page);
}
async function restore(page: Page, bytes: Buffer) {
  const state = await canonicalState(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + state.worldEpoch, { data: bytes })).ok()).toBe(true);
}

test('plugin attribution stays in the placement dialog and follows language changes while the catalog stays open', async ({ page }) => {
  await page.goto('/'); await ready(page);
  await openPanel(page, 'catalog');
  const catalog = page.locator('#building-catalog'), task = page.locator('.track-task');
  await catalog.getByRole('button', { name: 'Three-aspect signal', exact: true }).click(); await expectTask(page, 'signal');
  // Cards list the object only; author and plugin belong to the placement dialog.
  await expect(catalog.getByTestId('object-author')).toHaveCount(0); await expect(catalog.getByTestId('object-plugin')).toHaveCount(0);
  await expect(task.getByTestId('object-author')).toHaveText('Author: Kohsuke Kawaguchi');
  await expect(task.getByTestId('object-plugin')).toHaveText('Plugin: Rail Signals');
  const camera = await map(page).getAttribute('data-camera');
  for (const locale of ['ja', 'en']) {
    await openPanel(page, 'settings', locale === 'ja' ? 'en' : 'ja');
    await page.getByLabel(locale === 'ja' ? 'Language' : '言語', { exact: true }).selectOption(locale);
    await closePanel(page);
    await expect(task.getByTestId('object-author')).toHaveText(locale === 'ja' ? '作者: 川口耕介' : 'Author: Kohsuke Kawaguchi');
    await expect(task.getByTestId('object-plugin')).toHaveText(locale === 'ja' ? 'プラグイン: 鉄道用信号機' : 'Plugin: Rail Signals');
    expect(await map(page).getAttribute('data-camera')).toBe(camera);
  }
});

for (const ja of [false, true]) test(`independent catalog, category browsing and synchronized construction ${ja ? 'JA' : 'EN'}`, { tag: ja ? [] : ['@smoke'] }, async ({ page }) => {
  test.setTimeout(90_000);
  await page.goto('/'); await ready(page); const original = await save(page);
  try {
    await empty(page);
    if (ja) { await openPanel(page, 'settings'); await page.getByLabel('Language', { exact: true }).selectOption('ja'); await closePanel(page); }
    if(ja&&!extended())await page.setViewportSize({width:430,height:850});
    const lang = ja ? 'ja' : 'en', catalog = page.locator('#building-catalog');
    const search = catalog.getByLabel(ja ? '一覧を検索' : 'Search catalog', { exact: true });
    const inspect = page.getByRole('button', { name: ja ? '確認' : 'Inspect', exact: true });
    const camera = await map(page).getAttribute('data-camera'), before = await save(page);
    const canvasBounds = await map(page).boundingBox();
    await openPanel(page, 'catalog', lang); await expect(catalog).toBeVisible();
    await expect.poll(() => map(page).boundingBox()).toEqual(canvasBounds);
    await chooseCatalogNode(catalog, 'signal');
    const signalCard = catalog.getByRole('button', { name: ja ? '三灯式' : 'Three-aspect signal', exact: true });
    await expect(signalCard.locator('img')).toBeVisible(); await expect(catalog.getByTestId('object-author')).toHaveCount(0);
    await expect(inspect).toHaveAttribute('aria-pressed', 'true');
    await chooseCatalogNode(catalog, 'stationary');
    const pierName = ja ? 'レンガ橋脚' : 'Brick pier';
    const second = catalog.getByRole('button', { name: `${pierName} · 2`, exact: true });
    const fifth = catalog.getByRole('button', { name: `${pierName} · 5`, exact: true });
    // Only the selected card shows its options: another card's appear once it is clicked, and replace this card's.
    await expect(catalog.locator('.catalog-options')).toHaveCount(1);
    await expect(catalog.locator('.catalog-active .catalog-options')).toHaveCount(1);
    const pier = catalogCard(catalog, brickPier).locator('.catalog-item-main');
    const pierPreview = pier.locator('img');
    await expect(pierPreview).toBeVisible();
    await expect(catalog.getByTestId('object-author')).toHaveCount(0); await expect(catalog.getByTestId('object-plugin')).toHaveCount(0);
    expect(await pierPreview.evaluate(async image => {
      await (image as HTMLImageElement).decode();
      const canvas = document.createElement('canvas'); canvas.width = 96; canvas.height = 80;
      const ctx = canvas.getContext('2d')!; ctx.drawImage(image as HTMLImageElement, 0, 0);
      return ctx.getImageData(0, 0, 96, 80).data.some((value, index) => index % 4 === 3 && value > 0);
    })).toBe(true);

    await search.fill('no such item'); await expect(catalog.locator('.catalog-item')).toHaveCount(0);
    // Each category keeps its own search. '1' matches both, so the tree still offers the other one.
    await search.fill('1');
    await chooseCatalogNode(catalog, 'station'); await expect(search).toHaveValue('');
    await chooseCatalogNode(catalog, 'stationary'); await expect(search).toHaveValue('1'); await search.fill('');
    await expect(inspect).toHaveAttribute('aria-pressed', 'true');
    expect(await map(page).getAttribute('data-camera')).toBe(camera); await assertExact(await save(page),before,"await save(page)");
    await chooseCatalogNode(catalog, 'signal');
    const shuntingDirection = catalog.getByRole('group', { name: `${ja ? '入替信号' : 'Shunting signal'} · ${ja ? '信号の向き' : 'Signal direction'}`, exact: true });
    const aspectDirection = catalog.getByRole('group', { name: `${ja ? '三灯式' : 'Three-aspect signal'} · ${ja ? '信号の向き' : 'Signal direction'}`, exact: true });
    await expect(aspectDirection).toBeVisible(); await expect(shuntingDirection).toHaveCount(0);
    await catalog.getByRole('button', { name: ja ? '入替信号' : 'Shunting signal', exact: true }).click();
    await expect(shuntingDirection).toBeVisible(); await expect(aspectDirection).toHaveCount(0);
    await expectTask(page,'signal');
    await expect(page.getByTestId('catalog-selection')).toContainText(ja ? '入替信号' : 'Shunting signal');
    await expect(page.locator('.track-task').getByTestId('object-plugin')).toHaveText(ja ? 'プラグイン: 鉄道用信号機' : 'Plugin: Rail Signals');
    await shuntingDirection.getByRole('button', { name: ja ? '南 (4)' : 'South (4)', exact: true }).click();
    for (const [label, value] of [[ja ? '始点 X' : 'Start X', '30'], [ja ? '始点 Y' : 'Start Y', '27'], [ja ? '線路の高さ' : 'Track level', '1']]) await page.getByLabel(label, { exact: true }).fill(value);
    await page.getByRole('button', { name: ja ? '経路をプレビュー' : 'Preview route', exact: true }).click();
    const confirm = page.getByRole('button', { name: ja ? '信号の変更を確定' : 'Confirm signal change', exact: true }); await expect(confirm).toBeEnabled();
    if(ja&&!extended()){
      await expect(confirm).toBeInViewport();await confirm.focus();await page.keyboard.press('Enter');await expect(page.getByTestId('rail-route')).toHaveCount(0);
      const built=await canonicalState(page);expect(built.mixed.voxels[0].traffic.rail.direction).toBe(4);expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);return;
    }
    await chooseCatalogNode(catalog, 'stationary'); await expect(confirm).toBeEnabled();
    await chooseCatalogNode(catalog, 'signal');
    await catalog.getByRole('button', { name: ja ? '三灯式' : 'Three-aspect signal', exact: true }).click();
    await expect(confirm).toBeDisabled(); await expect(page.locator('.tool-card').getByRole('group', { name: ja ? '信号の向き' : 'Signal direction', exact: true }).locator('button[aria-pressed="true"]')).toHaveAccessibleName(ja ? '南 (4)' : 'South (4)');
    await expect(page.getByLabel(ja ? '始点 X' : 'Start X', { exact: true })).toHaveValue('30');
    await page.getByRole('button', { name: ja ? '経路をプレビュー' : 'Preview route', exact: true }).click(); await expect(confirm).toBeEnabled();
    const north = aspectDirection.getByRole('button', { name: ja ? '北 (0)' : 'North (0)', exact: true });
    await north.click(); await expect(confirm).toBeDisabled();
    await expect(page.getByLabel(ja ? '始点 X' : 'Start X', { exact: true })).toHaveValue('30');
    await expect(catalog.locator('.catalog-active .catalog-preview')).toHaveAttribute('data-direction', '0');
    await page.getByRole('button', { name: ja ? '経路をプレビュー' : 'Preview route', exact: true }).click(); await expect(confirm).toBeEnabled();

    await catalog.getByRole('button', { name: ja ? '建物類別一覧を閉じる' : 'Close building catalog', exact: true }).click();
    await expect(catalog).toHaveCount(0); await expect(confirm).toBeEnabled();
    await page.getByRole('button', { name: ja ? '一覧から選択' : 'Choose from catalog', exact: true }).click();
    await expectCatalogNode(catalog, 'signal'); await expect(confirm).toBeEnabled();
    await catalog.getByRole('button', { name: ja ? '三灯式' : 'Three-aspect signal', exact: true }).focus(); await page.keyboard.press('Escape');
    await expect(catalog).toHaveCount(0); await expect(confirm).toBeEnabled();
    await assertExact(await save(page),before,"await save(page)");
    await openTask(page, 'stationary');
    await expectCatalogNode(catalog, 'stationary');
    await pier.click(); await second.click(); await expect(second).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByTestId('catalog-selection')).toContainText(`${pierName} · 2`);
    await expect(page.locator('.track-task').getByTestId('object-author')).toBeVisible(); await expect(page.locator('.track-task').getByTestId('object-plugin')).toBeVisible();
    for (const [label, value] of [[ja ? '始点 X' : 'Start X', '30'], [ja ? '始点 Y' : 'Start Y', '27'], [ja ? '線路の高さ' : 'Track level', '1']]) await page.getByLabel(label, { exact: true }).fill(value);
    await page.getByRole('button', { name: ja ? '経路をプレビュー' : 'Preview route', exact: true }).click();
    const accessoryConfirm = page.getByRole('button', { name: ja ? 'アクセサリの操作を確定' : 'Confirm accessory action', exact: true }); await expect(accessoryConfirm).toBeEnabled();
    await fifth.click();
    await expect(accessoryConfirm).toBeDisabled();
    await expect(page.getByLabel(ja ? '始点 X' : 'Start X', { exact: true })).toHaveValue('30');
    const family = catalog.locator('.catalog-active');
    await family.locator('.catalog-item-main').click(); await expect(fifth).toHaveAttribute('aria-pressed', 'true');
    await expect(family).toHaveAttribute('data-variant', '{{98619BD4-46C3-4B91-85FE-11147914F2A5}-E');

    await assertExact(await save(page),before,"await save(page)");
  } finally { await restore(page, original); }
});

test('catalog keyboard selection, narrow layout and observer browsing', async ({ page, browser }) => {
  test.setTimeout(90_000);
  await page.goto('/'); await ready(page); const original = await save(page), viewer = await browser.newPage();
  try {
    await empty(page); await page.setViewportSize({ width: 430, height: 850 });
    await map(page).focus(); await page.keyboard.press('f');
    const catalog = page.locator('#building-catalog'); await expect(catalog).toBeVisible();
    await catalog.getByRole('button', { name: 'Expand panel', exact: true }).click();
    const shunting = catalog.getByRole('button', { name: 'Shunting signal', exact: true });
    await shunting.focus(); await page.keyboard.press('Enter'); await expect(shunting).toHaveAttribute('aria-pressed', 'true');
    await catalog.getByRole('button', { name: 'Reduce panel', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Confirm signal change', exact: true })).toBeInViewport();

    expect(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth)).toBe(false);
    expect((await viewer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await viewer.goto('/'); await ready(viewer); await openPanel(viewer, 'catalog');
    await viewer.locator('#building-catalog').getByRole('button', { name: 'Shunting signal', exact: true }).click();
    await expect(viewer.getByRole('button', { name: 'Inspect', exact: true })).toHaveAttribute('aria-pressed', 'true');
    await expect(viewer.locator('.track-task')).toHaveCount(0);
    const viewerCatalog = viewer.locator('#building-catalog');
    await chooseCatalogNode(viewerCatalog, 'stationary');
    await catalogCard(viewerCatalog, brickPier).locator('.catalog-item-main').click();
    for (const name of ['Brick pier · 2', 'Brick pier · 5']) {
      const button = viewerCatalog.getByRole('button', { name, exact: true });
      const id = await button.getAttribute('data-catalog-variant'); await button.click();
      await expect(viewerCatalog.locator('.catalog-active .catalog-preview')).toHaveAttribute('data-preview-id', id!);
      await expect.poll(() => viewerCatalog.locator('.catalog-active img').count()).toBe(1);
      expect(await viewerCatalog.locator('.catalog-active img').evaluate(async image => {
        await (image as HTMLImageElement).decode();
        const canvas = document.createElement('canvas'); canvas.width = 96; canvas.height = 80;
        const ctx = canvas.getContext('2d')!; ctx.drawImage(image as HTMLImageElement, 0, 0);
        return ctx.getImageData(0, 0, 96, 80).data.some((value, index) => index % 4 === 3 && value > 0);
      })).toBe(true);
    }
    await chooseCatalogNode(viewerCatalog, 'station');
    await viewerCatalog.locator('.catalog-item-main').first().click();
    await expect(viewer.locator('.station-task')).toHaveCount(0);
    await expect(viewer.getByRole('button', { name: 'Inspect', exact: true })).toHaveAttribute('aria-pressed', 'true');
  } finally { await viewer.close(); await restore(page, original); }
});

for (const ja of [false, true]) test(`station catalog variants, quotes and platform switching ${ja ? 'JA' : 'EN'}`, async ({ page }) => {
  test.setTimeout(90_000);
  await page.goto('/'); await ready(page); await empty(page);
  if (ja) { await openPanel(page, 'settings'); await page.getByLabel('Language', { exact: true }).selectOption('ja'); await closePanel(page); }
  const before = await save(page), catalog = page.locator('#building-catalog');
  await openTask(page, 'station');
  await expectCatalogNode(catalog, 'station');
  const cards = catalog.locator('.catalog-item');
  await expect(cards.nth(1)).toBeVisible();
  await expect(catalog.locator('img').first()).toBeVisible();
  await expect.poll(() => catalog.locator('img').evaluateAll(images => images.every(image => (image as HTMLImageElement).complete))).toBe(true);
  expect(await catalog.locator('img').evaluateAll(images => images.every(image => {
    const canvas = document.createElement('canvas'); canvas.width = 96; canvas.height = 80;
    const ctx = canvas.getContext('2d')!; ctx.drawImage(image as HTMLImageElement, 0, 0);
    return ctx.getImageData(0, 0, 96, 80).data.some((value, index) => index % 4 === 3 && value > 0);
  }))).toBe(true);
  const ids = await catalogVariantIds(catalog);
  for (const id of ids) {
    await chooseCatalogVariant(catalog,id);
    await expect(catalog.locator('.catalog-active')).toHaveAttribute('data-variant', id);
    await expect(catalog.locator('.catalog-active .catalog-preview')).toHaveAttribute('data-preview-id', id);
    await expect(catalog.locator(`[data-catalog-variant="${id}"]`)).toHaveAttribute('aria-pressed', 'true');
    await catalog.locator('.catalog-active .catalog-preview').scrollIntoViewIfNeeded(); // a picture is drawn once it is on screen
    const image = catalog.locator('.catalog-active img'); await expect(image).toHaveCount(1);
    await image.evaluate(image => (image as HTMLImageElement).decode());
  }
  await chooseCatalogVariant(catalog, ids[0]);
  await page.getByLabel(ja ? '駅舎 X' : 'Station X', { exact: true }).fill('30');
  await page.getByLabel(ja ? '駅舎 Y' : 'Station Y', { exact: true }).fill('27');
  const check = page.locator('.station-task form').getByRole('button', { name: ja ? '配置を確認' : 'Check placement', exact: true });
  const confirm = page.getByRole('button', { name: ja ? '駅舎の建設を確定' : 'Confirm station building', exact: true });
  await check.click(); await expect(confirm).toBeEnabled();
  await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/station-catalog-${ja ? 'ja' : 'en'}.png` });
  await chooseCatalogNode(catalog, 'stationary'); await expect(confirm).toBeEnabled();
  await chooseCatalogNode(catalog, 'station'); await chooseCatalogVariant(catalog, ids[1]); await expect(confirm).toBeDisabled();
  await catalog.locator('.catalog-active .catalog-item-main').click();
  await expect(catalog.locator('.catalog-active')).toHaveAttribute('data-variant', ids[1]);
  await expect(page.getByLabel(ja ? '駅舎 X' : 'Station X', { exact: true })).toHaveValue('30');
  await check.click(); await expect(confirm).toBeEnabled();
  await catalog.getByRole('button', { name: ja ? '建物類別一覧を閉じる' : 'Close building catalog', exact: true }).click();
  await page.getByRole('button', { name: ja ? '一覧から選択' : 'Choose from catalog', exact: true }).click();
  await expect(confirm).toBeEnabled();
  const tabs = page.locator('.station-task [role=tab]');
  await tabs.nth(1).click(); await expect(tabs.nth(1)).toHaveAttribute('aria-selected', 'true');
  await chooseCatalogVariant(catalog, ids[0]); await expect(tabs.first()).toHaveAttribute('aria-selected', 'true');
  const search = catalog.getByLabel(ja ? '一覧を検索' : 'Search catalog', { exact: true });
  await search.fill('no such station'); await expect(cards).toHaveCount(0);
  await search.fill('1');
  await chooseCatalogNode(catalog, 'stationary'); await expect(search).toHaveValue('');
  await chooseCatalogNode(catalog, 'station'); await expect(search).toHaveValue('1');
  await assertExact(await save(page),before,"await save(page)");
});

test('an open catalog is not rebuilt by publications that leave it unchanged', async ({ page }) => {
  // The shell replaces its whole view on every publication. With thousands of optional-pack cards,
  // rebuilding the lists each time stalls the client until the server drops it (outputLag).
  await page.addInitScript(() => {
    const w = window as Window & TestObservationWindow & { __lowerCased?: number };
    w.__freetrainObserveApplied = true; w.__lowerCased = 0;
    // Every pass over the cards normalizes the search text.
    const original = String.prototype.toLocaleLowerCase;
    String.prototype.toLocaleLowerCase = function (...args: Parameters<typeof original>) { w.__lowerCased!++; return original.apply(this, args); };
  });
  await page.goto('/'); await ready(page);
  await openPanel(page, 'catalog');
  const catalog = page.locator('#building-catalog');
  await chooseCatalogNode(catalog, 'tools');
  await expect(catalog.locator('.catalog-item').first()).toBeVisible();
  const passes = () => page.evaluate(() => (window as Window & { __lowerCased?: number }).__lowerCased!);
  const revision = () => page.evaluate(() => (window as Window & TestObservationWindow).__freetrainAppliedSession!().state!.revision);
  await page.getByRole('button', { name: 'Run', exact: false }).first().click();
  await expect(page.getByTestId('clock-state')).toHaveText('Running');
  const before = await passes();
  for (let i = 0, last = await revision(); i < 5; i++) {
    await expect.poll(revision).not.toBe(last); last = await revision();
  }
  expect(await passes()).toBe(before);
  // A changed input still rebuilds the lists, so the count above observes them.
  await catalog.getByLabel('Search catalog', { exact: true }).fill('pier');
  await expect(catalogCard(catalog, brickPier)).toBeVisible();
  expect(await passes()).toBeGreaterThan(before);
});

test('a long card list renders in pages while scrolling and restarts for another list', async ({ page }) => {
  await page.goto('/'); await ready(page); await openPanel(page, 'catalog');
  const catalog = page.locator('#building-catalog'), cards = catalog.locator('.catalog-item'), content = catalog.locator('.catalog-content');
  await chooseCatalogNode(catalog, 'tools');
  const count = Number(await catalog.locator(`[data-catalog-node="tools"]`).getAttribute('data-count'));
  expect(count).toBeGreaterThan(120);
  await expect(cards).toHaveCount(60);
  await expect(catalog.locator('.catalog-count')).toBeEmpty();
  await expect.poll(async () => {
    await content.evaluate(element => { element.scrollTop = element.scrollHeight; });
    return cards.count();
  }).toBe(count);
  // The search covers cards that are not rendered yet, and a new list starts at its top.
  const search = catalog.getByLabel('Search catalog', { exact: true });
  await expect(search).toHaveAttribute('title', 'Search catalog');
  // The help text inside the field shows only while the field is empty and not focused.
  const helpColor = () => search.evaluate(element => getComputedStyle(element, '::placeholder').color);
  await expect(search).toHaveAttribute('placeholder', 'Search');
  expect(await helpColor()).not.toBe('rgba(0, 0, 0, 0)');
  await search.focus(); expect(await helpColor()).toBe('rgba(0, 0, 0, 0)');
  await search.fill('Soccer'); await expect(cards.first()).toContainText('Soccer');
  await expect(catalog.locator('.catalog-count')).toHaveText(new RegExp(`^\\d+ of ${count.toLocaleString('en')} items$`));
  await search.fill(''); await expect(cards).toHaveCount(60);
  await expect(catalog.locator('.catalog-count')).toBeEmpty();
  expect(await content.evaluate(element => element.scrollTop)).toBe(0);
});
