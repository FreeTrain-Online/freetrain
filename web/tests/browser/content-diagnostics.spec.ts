// P9-13: content diagnostics, About and support. File → プラグイン一覧 (PluginListDialog) is Installed plugins: the
// selected content sets with their identity and notices, then every plugin with ExAV's columns and the source's
// column-click sorting. Help → FreeTrain Ex Avについて (AboutDialog) is About FreeTrain Online: build, protocol, save
// format and content identity instead of DirectDraw VRAM (P9-D006), with about.html's lineage. A rejected upload is
// explained against the installed content before anything is replaced (MAN-A21/O10). EN desktop mouse/keyboard
// Owner on the base-only server and a JA 430 px touch Observer; the save never changes.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, openMenu, openPanel, ready } from './browser-helpers.ts';

const [en, ja] = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8')));
const catalog = JSON.parse(readFileSync('../src/FreeTrain.Online.Content/bundled-v2.json', 'utf8'));
const bundledHash = JSON.parse(readFileSync('src/generated/terrain-profile.json', 'utf8')).requiredPacks[0].catalogHash;
const evidence = (name: string) => `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}`;
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
const column = (dialog: import('@playwright/test').Locator, name: string) => dialog.locator(`tbody [data-column="${name}"]`).allInnerTexts();
test.use({ actionTimeout: 15_000 });

test('P9-13 EN desktop Owner: installed plugins, About and a rejected save explained', async ({ page }) => {
  test.setTimeout(120000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page);
  const initial = await save(page), s = await state(page);

  // File → Installed plugins, after Save and restore as プラグイン一覧 follows 保存.
  await openMenu(page, 'file');
  const item = page.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]');
  await expect(item).toHaveText(en.menuInstalledPlugins); await expect(item).toHaveAttribute('aria-haspopup', 'dialog');
  await item.click();
  const plugins = page.getByRole('dialog', { name: en.installedPluginsTitle });
  await expect(plugins).toBeVisible();
  const bundled = plugins.getByTestId('content-set-bundled');
  await expect(bundled).toContainText('exav-stable-bundled 2'); await expect(bundled).toContainText(bundledHash);
  await expect(bundled).toContainText('ExAV 2.1.1.12 · 883cf7d81cf49db25ff38cd3a25d0f140afe31a0');
  await expect(bundled.getByRole('link')).toHaveCount(catalog.notices.length);
  for (const link of await bundled.getByRole('link').all()) {
    await expect(link).toHaveAttribute('target', '_blank'); await expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    expect((await page.request.get((await link.getAttribute('href'))!)).status()).toBe(200);
  }
  await expect(plugins.getByTestId('content-base-only')).toHaveText(en.pluginsBaseOnly);
  const table = plugins.getByTestId('plugin-list');
  await expect(table.locator('tbody tr')).toHaveCount(54);
  await expect(plugins.locator('#plugin-list-title')).toHaveText(en.pluginsListHeading.replace('{count}', '54'));
  // At open, column 0 ascending (ListViewItemComparer installed by the constructor).
  const collate = new Intl.Collator('en').compare;
  const titles = await column(plugins, 'title');
  expect(titles).toEqual([...titles].sort(collate));
  await expect(table.locator('thead th[data-column="title"]')).toHaveAttribute('aria-sort', 'ascending');
  const speed = table.locator('tr[data-plugin="SpeedLimit"]');
  await expect(speed.locator('[data-column="title"]')).toHaveText('Speed Limit Module');
  await expect(speed.locator('[data-column="set"]')).toHaveText('exav-stable-bundled');
  await expect(speed.locator('[data-column="dependencies"]')).toHaveText('system');
  await expect(table.locator('tr[data-plugin="jp.sourceforge.freetrain-exav.plugin.tools.stationlist"] [data-column="version"]')).toHaveText('1.0.0.0');
  await expect(table.locator('tr[data-plugin="org.kohsuke.freetrain.road.dh"] [data-column="homepage"]')).toHaveText('通信圏外');
  // The same column again reverses; another column sorts ascending.
  await table.locator('thead th[data-column="title"] button').click();
  await expect(table.locator('thead th[data-column="title"]')).toHaveAttribute('aria-sort', 'descending');
  expect(await column(plugins, 'title')).toEqual([...titles].sort(collate).reverse());
  await table.locator('thead th[data-column="author"] button').focus(); await page.keyboard.press('Enter');
  await expect(table.locator('thead th[data-column="author"]')).toHaveAttribute('aria-sort', 'ascending');
  await expect(table.locator('thead th[data-column="title"]')).toHaveAttribute('aria-sort', 'none');
  const authors = await column(plugins, 'author'); expect(authors).toEqual([...authors].sort(collate));
  await expect(plugins.getByTestId('plugins-excluded')).toContainText('org.kohsuke.freetrain.tools.dbgwnd');
  await expect(plugins.getByTestId('plugins-excluded')).toContainText('org.kohsuke.freetrain.music.a4mem');
  await page.screenshot({ path: evidence('content-diagnostics-en-plugins.png') });
  await page.keyboard.press('Escape'); await expect(plugins).toBeHidden();
  await expect(page.locator('.menu-bar [data-menu-launcher="game"]')).toBeFocused();

  // Help → About FreeTrain Online: identity instead of video memory, about.html's lineage, the license notice, Credits and License.
  await openMenu(page, 'help');
  await page.locator('#game-menu button[data-menu-source~="menuItem_About"]').click();
  const about = page.getByRole('dialog', { name: en.menuAbout });
  const identity = about.getByTestId('about-identity');
  const line = (label: string) => identity.locator('div', { has: page.locator('dt', { hasText: new RegExp(`^${label}$`) }) }).locator('dd');
  await expect(line(en.aboutProtocol)).toHaveText('18');
  await expect(line(en.aboutSaveFormat)).toHaveText('14');
  await expect(line(en.aboutWorldRules)).toHaveText(`${s.ruleset} · ${s.contentVersion}`);
  for (const pack of s.requiredPacks) await expect(line(en.aboutRequiredContent)).toContainText(`${pack.id} ${pack.version} (${pack.catalogHash})`);
  await expect(line(en.aboutBundledContent)).toContainText(bundledHash);
  await expect(line(en.aboutOptionalContent)).toHaveText(en.aboutNone);
  // Base-only servers still pin a content set: the empty selection's hash, as the bootstrap names it.
  const content = await (await page.request.get('/api/content')).json();
  expect(content.packs).toEqual([]);
  await expect(line(en.aboutContentSet)).toHaveText(content.setHash);
  await expect(about).not.toContainText(/VRAM|video memory/i);
  const lineage = about.getByTestId('about-lineage');
  for (const [product, url] of [['FreeTrain', 'http://www.kohsuke.org/freetrain/'], ['FreeTrain Online', 'https://github.com/FreeTrain-Online/freetrain']]) {
    const link = lineage.locator(`p[data-product="${product}"] a`);
    await expect(link).toHaveAttribute('href', url); await expect(link).toHaveAttribute('rel', 'noopener noreferrer');
  }
  // The FreeTrainEx and FreeTrainEx-Av homepages no longer resolve and are not linked.
  for (const product of ['FreeTrainEx', 'FreeTrainEx-Av']) await expect(lineage.locator(`p[data-product="${product}"] a`)).toHaveCount(0);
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
    await expect(nested.locator('a[href*="github.com"]')).toHaveCount(0);
    await page.keyboard.press('Escape'); await expect(nested).toBeHidden();
    await expect(about).toBeVisible(); await expect(opener).toBeFocused();
  }
  await expect(page.getByRole('dialog', { name: en.license, exact: true })).toHaveCount(0);
  await page.screenshot({ path: evidence('content-diagnostics-en-about.png') });
  await about.getByRole('button', { name: en.messageOk }).click(); await expect(about).toBeHidden();

  // A save needing content this server lacks: explained against the installed content, nothing replaced.
  await openPanel(page, 'saves');
  const city = JSON.parse(readFileSync('tests/fixtures/city-v14.json', 'utf8'));
  const missing = { ...city, requiredPacks: [...city.requiredPacks, { id: 'fixture-x', version: '3', catalogHash: 'a'.repeat(64) }] };
  const input = page.locator('.save-controls input[type="file"]');
  // Disabled until the panel knows whether loading is available.
  await expect(input).toBeEnabled();
  await input.setInputFiles({ name: 'needs-fixture-x.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(missing)) });
  await expect(page.getByTestId('save-feedback')).toHaveText(en.incompatibleSave);
  const diagnosis = page.getByTestId('save-diagnosis');
  await expect(diagnosis).toHaveAttribute('data-verdict', 'content');
  await expect(diagnosis.locator('li[data-pack="fixture-x"]')).toHaveAttribute('data-status', 'missing');
  await expect(diagnosis.locator('li[data-pack="fixture-x"]')).toContainText(en.saveDiagnosisPackMissing);
  await expect(diagnosis.locator('li[data-pack="exav-stable-bundled"]')).toHaveAttribute('data-status', 'installed');
  await expect(diagnosis.getByTestId('save-diagnosis-verdict')).toHaveText(en.saveDiagnosisContent);
  await expect(page.locator('dialog.decision-dialog')).toHaveCount(0);
  await page.screenshot({ path: evidence('content-diagnostics-en-save.png') });
  // An older save format: the format, not the content, is the reason.
  await expect(input).toBeEnabled();
  await input.setInputFiles({ name: 'older.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify({ ...city, saveVersion: 12 })) });
  await expect(diagnosis).toHaveAttribute('data-verdict', 'format');
  await expect(diagnosis.getByTestId('save-diagnosis-verdict')).toHaveText(en.saveDiagnosisFormatOlder.replace('{save}', '12').replace('{current}', '14'));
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
    await openMenu(peer, 'file', true);
    await expect(peer.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]')).toHaveText(ja.menuInstalledPlugins);
    await peer.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]').tap();
    const plugins = peer.getByRole('dialog', { name: ja.installedPluginsTitle });
    await expect(plugins.locator('tbody tr')).toHaveCount(54);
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
    await plugins.getByRole('button', { name: ja.messageOk }).tap(); await expect(plugins).toBeHidden();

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
