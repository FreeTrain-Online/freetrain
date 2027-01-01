import { bundledCatalog, bundledProfilesData } from '../helpers/prepared-content.ts';
// P9-13: content diagnostics, About and support. File → プラグイン一覧 (PluginListDialog) is Help → Plugin list
// (owner direction 9 December): the selected content set titles, then every plugin with ExAV's columns and the source's
// column-click sorting. Help → FreeTrain Ex Avについて (AboutDialog) is About FreeTrain Online: build, protocol, save
// format and world rules instead of DirectDraw VRAM (P9-D006), with about.html's lineage. A rejected upload is
// explained against the installed content before anything is replaced (MAN-A21/O10). EN desktop mouse/keyboard
// Owner on the base-only server and a JA 430 px touch Observer; the save never changes.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, dismissSaveError, openMenu, openPanel, ready } from './browser-helpers.ts';
import { panMapBy } from './map-picking.ts';
import { browserFixture } from './generated-fixtures.ts';

const [en, ja] = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8')));
const catalog = bundledCatalog();
const bundledPack = bundledProfilesData().terrainProfile.requiredPacks[0];
const evidence = (name: string) => `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}`;
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
const column = (dialog: import('@playwright/test').Locator, name: string) => dialog.locator(`tbody [data-column="${name}"]`).allInnerTexts();
test.use({ actionTimeout: 15_000 });

test('P9-13 EN desktop Owner: installed plugins, About and a rejected save explained', async ({ page }) => {
  test.setTimeout(120000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page);
  const initial = await save(page), s = await state(page);
  const currentSaveFormat = String(JSON.parse(initial.toString('utf8')).saveVersion);

  // Help → Plugin list, between Help and About (owner direction 9 December).
  await openMenu(page, 'help');
  const item = page.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]');
  await expect(item).toHaveText(en.menuInstalledPlugins); await expect(item).toHaveAttribute('aria-haspopup', 'dialog');
  await item.click();
  const plugins = page.getByRole('dialog', { name: en.installedPluginsTitle });
  await expect(plugins).toBeVisible();
  const contentSets = plugins.getByTestId('content-sets');
  await expect(contentSets.getByTestId('content-set-titles')).toHaveText('FreeTrain Online bundled plugin set');
  await expect(contentSets.getByRole('button')).toHaveCount(0);
  await expect(contentSets.getByRole('link')).toHaveCount(0);
  const table = plugins.getByTestId('plugin-list');
  await expect(table.locator('tbody tr')).toHaveCount(catalog.plugins!.length);
  await expect(table.locator('thead th').first()).toHaveAttribute('data-column', 'id');
  await expect(plugins.locator('#plugin-list-title')).toHaveText(en.pluginsListHeading.replace('{count}', String(catalog.plugins!.length)));
  const collate = new Intl.Collator('en').compare;
  const ids = await column(plugins, 'id');
  expect(ids).toEqual([...ids].sort(collate));
  const pluginHeading = table.locator('thead th[data-column="id"]');
  await expect(pluginHeading).toHaveAttribute('aria-sort', 'ascending');
  const speed = table.locator('tr[data-plugin="SpeedLimit"]');
  await expect(speed.locator('[data-column="title"]')).toHaveText('Speed Limit Module');
  await expect(speed.locator('[data-column="set"]')).toHaveText('fto-bundled');
  await expect(speed.locator('[data-column="dependencies"]')).toHaveText(
    catalog.plugins?.find(plugin => plugin.id === 'SpeedLimit')?.dependencies?.join(', ') ?? '',
  );
  await expect(table.locator('[data-column="version"]')).toHaveCount(0);
  const roadId = 'org.kohsuke.freetrain.road.dh';
  const road = table.locator(`tr[data-plugin="${roadId}"]`);
  const pluginId = road.locator(':scope > :first-child');
  await expect(pluginId).toHaveAttribute('data-column', 'id');
  await expect(pluginId).toHaveText(roadId);
  await expect(pluginId).toHaveAttribute('title', roadId);
  await expect(pluginId).toHaveCSS('overflow-x', 'hidden');
  await expect(pluginId).toHaveCSS('text-overflow', 'ellipsis');
  expect(await pluginId.evaluate(cell => cell.scrollWidth <= cell.clientWidth)).toBe(true);
  // The same column again reverses; another column sorts ascending.
  await pluginHeading.getByRole('button').click();
  await expect(pluginHeading).toHaveAttribute('aria-sort', 'descending');
  expect(await column(plugins, 'id')).toEqual([...ids].sort(collate).reverse());
  await table.locator('thead th[data-column="author"] button').focus(); await page.keyboard.press('Enter');
  await expect(table.locator('thead th[data-column="author"]')).toHaveAttribute('aria-sort', 'ascending');
  await expect(pluginHeading).toHaveAttribute('aria-sort', 'none');
  const authors = await column(plugins, 'author'); expect(authors).toEqual([...authors].sort(collate));
  await page.screenshot({ path: evidence('content-diagnostics-en-plugins.png') });
  await page.keyboard.press('Escape'); await expect(plugins).toBeHidden();
  await expect(page.locator('.menu-bar [data-menu-launcher="game"]')).toBeFocused();

  // Help → About FreeTrain Online: identity instead of video memory, about.html's lineage, the license notice, Credits and License.
  await openMenu(page, 'help');
  await page.locator('#game-menu button[data-menu-source~="menuItem_About"]').click();
  const about = page.getByRole('dialog', { name: en.menuAbout });
  const identity = about.getByTestId('about-identity');
  const line = (label: string) => identity.locator('div', { has: page.locator('dt', { hasText: new RegExp(`^${label}$`) }) }).locator('dd');
  await expect(line(en.aboutProtocol)).toHaveText('20');
  await expect(line(en.aboutSaveFormat)).toHaveText(currentSaveFormat);
  await expect(line(en.aboutWorldRules)).toHaveText(`${s.ruleset} · ${s.contentVersion}`);
  // Plugin sets are listed in Plugin list, not in About.
  await expect(identity.locator('dt')).toHaveText([en.aboutBuild, en.aboutProtocol, en.aboutSaveFormat, en.aboutWorldRules]);
  await expect(identity).not.toContainText(bundledPack.id);
  await expect(about).not.toContainText(/VRAM|video memory/i);
  const lineage = about.getByTestId('about-lineage');
  for (const [product, url] of [['FreeTrain', 'http://www.kohsuke.org/freetrain/'], ['FreeTrain Online', 'https://github.com/FreeTrain-Online/freetrain']]) {
    const link = lineage.locator(`p[data-product="${product}"] a`);
    await expect(link).toHaveAttribute('href', url); await expect(link).toHaveAttribute('rel', 'noopener noreferrer');
  }
  // The FreeTrainEx and FreeTrainEx-Av homepages no longer resolve: shown as plain text, not linked.
  for (const [product, url] of [['FreeTrainEx', 'http://sourceforge.jp/projects/freetrain/'], ['FreeTrainEx-Av', 'http://sourceforge.jp/projects/freetrain-exav/']]) {
    await expect(lineage.locator(`p[data-product="${product}"] a`)).toHaveCount(0);
    await expect(lineage.locator(`p[data-product="${product}"]`)).toContainText(url);
  }
  await expect(lineage.locator('a[href^="mailto:"]')).toHaveCount(0);
  await expect(lineage).toContainText('© Copyright by Kohsuke Kawaguchi et al, 2002-');
  // The readme's preamble precedes the copyright lines, then the LGPL notice; each copyright line appears once.
  await expect(about.getByTestId('about-license-preamble')).toHaveText(en.licensePreamble);
  await expect(about.getByTestId('about-license')).toContainText(en.licenseWarranty);
  await expect(about).not.toContainText('Copyright (C)');
  await expect(about).not.toContainText('59 Temple Place');
  expect(await about.evaluate(el => {
    const [preamble, lineage, notice] = ['about-license-preamble', 'about-lineage', 'about-license'].map(id => el.querySelector(`[data-testid="${id}"]`)!);
    return !!(preamble.compareDocumentPosition(lineage) & Node.DOCUMENT_POSITION_FOLLOWING) && !!(lineage.compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_FOLLOWING);
  })).toBe(true);
  await expect(about.getByRole('button', { name: en.errorReportCopy })).toHaveCount(0);
  // Credits and License open over About; closing them returns to About.
  for (const label of [en.credits, en.license]) {
    const opener = about.getByRole('button', { name: label, exact: true });
    await opener.click();
    const nested = page.getByRole('dialog', { name: label, exact: true });
    await expect(nested).toBeFocused();
    // The project's own repository is linked from About's lineage only; third-party notices may link theirs.
    await expect(nested.locator('a[href*="github.com/FreeTrain-Online"]')).toHaveCount(0);
    if (label === en.credits) {
      // The names roll by themselves, one per line, over the original splash; scrolling by hand takes over.
      const roll = nested.getByTestId('credits-roll'), top = () => roll.evaluate(el => el.scrollTop);
      await expect(roll.locator('li').first()).toHaveText('川口耕介 / Kohsuke Kawaguchi');
      await expect(nested.getByTestId('credits-thanks').locator('h3, p'))
        .toHaveText([en.specialThanks, en.thanksATrainThread, en.thanksDevelopmentThread, en.thanksEverybody]);
      await expect.poll(top).toBeGreaterThan(20);
      await roll.evaluate(el => { el.scrollTop = 600; });
      await page.screenshot({ path: evidence('content-diagnostics-en-credits.png') });
      expect(await top()).toBe(600);
      // Three idle seconds later the roll goes on by itself, even with fingers resting on the trackpad.
      await roll.hover();
      await expect.poll(async () => { await page.mouse.wheel(1, 0); return top(); }, { timeout: 8000, intervals: [100] }).toBeGreaterThan(620);
      await page.emulateMedia({ reducedMotion: 'reduce' });
      await roll.evaluate(el => { el.scrollTop = 0; });
      await expect(roll.locator('li').first()).toBeInViewport();
      await page.emulateMedia({ reducedMotion: null });
    }
    await page.keyboard.press('Escape'); await expect(nested).toBeHidden();
    await expect(about).toBeVisible(); await expect(opener).toBeFocused();
  }
  await expect(page.getByRole('dialog', { name: en.license, exact: true })).toHaveCount(0);
  await page.screenshot({ path: evidence('content-diagnostics-en-about.png') });
  await about.getByRole('button', { name: en.closeDialog, exact: true }).click(); await expect(about).toBeHidden();

  // A save needing content this server lacks. Since P10-09 (D4) a content mismatch is analysed by ID against the
  // installed content before anything is replaced. One object comes from the absent pack, so loading is blocked.
  await openPanel(page, 'saves');
  const city = JSON.parse(readFileSync('tests/fixtures/city-v16.json', 'utf8'));
  const missing = structuredClone(city);
  missing.requiredPacks.push({ id: 'fixture-x', version: '3' });
  missing.spatial.entities[0].definition.packId = 'fixture-x';
  const input = page.locator('.save-controls input[type="file"]');
  // Disabled until the panel knows whether loading is available.
  await expect(input).toBeEnabled();
  await input.setInputFiles({ name: 'needs-fixture-x.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(missing)) });
  const changed = page.getByRole('dialog', { name: en.changedContentTitle });
  await expect(changed).toContainText('needs-fixture-x.json');
  await expect(changed.getByRole('alert')).toHaveText(en.changedContentBlocked);
  await expect(changed.getByRole('button', { name: en.confirmLoad, exact: true })).toHaveCount(0);
  await page.screenshot({ path: evidence('content-diagnostics-en-save.png') });
  // The report names the missing contribution and its pack.
  await changed.getByRole('button', { name: en.legacyReportTitle, exact: true }).click();
  const report = page.getByRole('dialog', { name: en.legacyReportTitle });
  await expect(report.getByRole('textbox', { name: en.legacyReportTitle })).toHaveValue(/fixture-x[\s\S]*\{E1C41DF8-6C9B-465d-A798-2624551AC4FD\}/);
  await page.keyboard.press('Escape'); await expect(report).toBeHidden();
  await expect(page.getByTestId('save-feedback')).toHaveText('');
  // An older save format: the format, not the content, is the reason; the save diagnosis explains it.
  await expect(input).toBeEnabled();
  const diagnosis = page.getByTestId('save-diagnosis');
  await input.setInputFiles({ name: 'older.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify({ ...city, saveVersion: 12 })) });
  await expect(diagnosis).toHaveAttribute('data-verdict', 'format');
  await expect(diagnosis.getByTestId('save-diagnosis-verdict')).toHaveText(en.saveDiagnosisFormatOlder.replace('{save}', '12').replace('{current}', currentSaveFormat));
  await page.screenshot({ path: evidence('content-diagnostics-en-format.png') });
  await dismissSaveError(page, en.incompatibleSave); await expect(diagnosis).toHaveCount(0);
  await assertExact(await save(page), initial, 'diagnostics never change the save');
  expect(errors).toEqual([]);
});

test('P9-13 JA 430 px touch Observer: installed plugins and About in Japanese without page overflow', async ({ page, browser, baseURL }) => {
  test.setTimeout(120000);
  const errors: string[] = [];
  await page.goto('/'); await ready(page);
  const initial = await save(page);
  const context = await browser.newContext({ baseURL, viewport: { width: 430, height: 860 }, isMobile: true, hasTouch: true }), peer = await context.newPage();
  peer.on('pageerror', e => errors.push(String(e)));
  try {
    await peer.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja'));
    expect((await peer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await peer.goto('/'); await ready(peer, 'ja');
    await openMenu(peer, 'help', true);
    await expect(peer.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]')).toHaveText(ja.menuInstalledPlugins);
    await peer.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]').tap();
    const plugins = peer.getByRole('dialog', { name: ja.installedPluginsTitle });
    await expect(plugins.getByTestId('content-set-titles')).toHaveText('FreeTrain Online 標準プラグインセット');
    await expect(plugins.locator('tbody tr')).toHaveCount(catalog.plugins!.length);
    await expect(plugins.locator('thead th[data-column="id"]')).toHaveAttribute('aria-sort', 'ascending');
    await expect(plugins.locator('thead th[data-column="title"]')).toHaveText(/名前/);
    await expect(plugins.locator('tr[data-plugin="SpeedLimit"] [data-column="title"]')).toHaveText('速度制限モジュール');
    await plugins.locator('thead th[data-column="author"] button').tap();
    await expect(plugins.locator('thead th[data-column="author"]')).toHaveAttribute('aria-sort', 'ascending');
    // The wide table scrolls inside the dialog; the page itself never scrolls sideways.
    const scroller = plugins.locator('.table-scroll');
    expect(await scroller.evaluate(e => e.scrollWidth > e.clientWidth)).toBe(true);
    expect(await peer.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await expect(plugins).toBeInViewport();
    await peer.screenshot({ path: evidence('content-diagnostics-ja-plugins.png') });
    await plugins.getByRole('button', { name: ja.closeDialog }).tap(); await expect(plugins).toBeHidden();

    await openMenu(peer, 'help', true);
    await peer.locator('#game-menu button[data-menu-source~="menuItem_About"]').tap();
    const about = peer.getByRole('dialog', { name: ja.menuAbout });
    await expect(about.getByTestId('about-identity')).toContainText(ja.aboutSaveFormat);
    await expect(about.getByTestId('about-identity')).toContainText(ja.aboutWorldRules);
    // The readme's preamble is Japanese; the LGPL notice stays in English, as the license itself.
    await expect(about.getByTestId('about-license-preamble')).toHaveText(ja.licensePreamble);
    await expect(about.getByTestId('about-license')).toContainText(en.licenseWarranty);
    expect(await peer.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await peer.screenshot({ path: evidence('content-diagnostics-ja-about.png') });
    await peer.keyboard.press('Escape'); await expect(about).toBeHidden();
  } finally { await context.close(); }
  await assertExact(await save(page), initial, 'an Observer\'s diagnostics never change the save');
  expect(errors).toEqual([]);
});

// P10-10 (owner direction 17 December): when this browser lacks a picture for an object the server has a plugin
// for, the object draws as a red X across each of its voxels; the map still loads and Plugin list lists the
// failure. The forest fixture's planted world shows a cedar forest; failing the forest plugin's media affects only it.
const redPixels = (p: Page) => p.locator('canvas.world-canvas').evaluate((canvas: HTMLCanvasElement) => {
  const data = canvas.getContext('2d')!.getImageData(0, 0, canvas.width, canvas.height).data;
  let count = 0; for (let i = 0; i < data.length; i += 4) if (data[i] > 200 && data[i + 1] < 40 && data[i + 2] < 40) count++;
  return count;
});
test('P10-10 EN: a missing forest picture draws red X placeholders, keeps the map and is listed in Plugin list', async ({ page }) => {
  test.setTimeout(120000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page);
  const { worldEpoch } = await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + worldEpoch, { data: readFileSync(browserFixture('forest') + '.planted') })).ok()).toBe(true);
  const planted = (await state(page)).terrain.occupants.map((o: any) => o.forest?.definition.recipeId).filter(Boolean);
  expect(planted.length).toBeGreaterThan(0);
  await page.route('**/media/plugins/org.kohsuke.freetrain.land.forest/**', route => route.fulfill({ status: 404, body: '' }));
  await page.reload(); await ready(page);
  const canvas = page.locator('canvas.world-canvas');
  await expect(canvas).toHaveAttribute('data-assets', 'ready');
  // Centre the planted forest (cells 14–15, 12–13; this map's centre column is 15).
  const forestPoint = await canvas.evaluate((el, w) => { const r = el.getBoundingClientRect(), [x, y] = el.dataset.camera!.split(',').map(Number), z = Number(el.dataset.zoom);
    return { x: r.x + r.width / 2 + (w.x - x) * z, y: r.y + r.height / 2 + (w.y - y) * z, cx: r.x + r.width / 2, cy: r.y + r.height / 2 }; }, { x: 16 * (15 - 15 + 13), y: 8 * (13 - 0) - 16 });
  await panMapBy(page, { x: forestPoint.x - forestPoint.cx, y: forestPoint.y - forestPoint.cy });
  await expect.poll(() => redPixels(page), { message: 'red X placeholders are drawn' }).toBeGreaterThan(100);
  await page.screenshot({ path: evidence('missing-assets-en-placeholders.png') });
  const initial = await save(page);
  await openMenu(page, 'help');
  await page.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]').click();
  const plugins = page.getByRole('dialog', { name: en.installedPluginsTitle });
  const missing = plugins.getByTestId('missing-assets');
  await expect(missing).toBeVisible();
  await expect(missing).toContainText(en.pluginsMissingHint);
  const rows = missing.locator('tbody tr');
  // The planted forest is listed; other rows are forest-plugin art the page also tried (tool and catalog thumbnails).
  const listed = await rows.evaluateAll(r => r.map(e => [e.getAttribute('data-missing'), e.getAttribute('data-plugin')]));
  expect(listed.map(([id]) => id)).toEqual(expect.arrayContaining([...new Set(planted)]));
  expect(new Set(listed.map(([, plugin]) => plugin))).toEqual(new Set(['org.kohsuke.freetrain.land.forest']));
  for (const row of await rows.all()) {
    await expect(row).toHaveAttribute('data-kind', 'picture'); await expect(row).toHaveAttribute('data-reason', 'unavailable');
    await expect(row).toContainText(en.pluginsMissingPicture); await expect(row).toContainText('fto-bundled');
    await expect(row).toContainText(en.pluginsMissing_unavailable); await expect(row).toContainText(/\.png\.day\.[0-9a-f]{16}\.png/);
  }
  await page.screenshot({ path: evidence('missing-assets-en-plugins.png') });
  await page.keyboard.press('Escape'); await expect(plugins).toBeHidden();
  // The world is untouched: the forest stays in the save for other browsers and later reloads.
  await assertExact(await save(page), initial, 'a missing picture never changes the save');
  // Once the file is served again, a reload draws the real trees and no placeholder.
  await page.unrouteAll(); await page.reload(); await ready(page);
  await expect(canvas).toHaveAttribute('data-assets', 'ready');
  await expect.poll(() => redPixels(page)).toBe(0);
  expect(errors).toEqual([]);
});
