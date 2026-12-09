// P9-15: English/Japanese localization closure. On a city world with stations and the economy, every panel family
// (each menu panel, the selected-object inspector, every construction task's card and the About, Credits, License
// and Installed plugins dialogs) opens in English and in Japanese at 1280 and 360 px. Its text must fit: nothing may
// spill past the panel or the viewport or be clipped by its own box (accepted horizontal scrollers such as wide
// tables excepted), no Latin word or number may break across lines, no message key or "undefined" may show, and the
// document language follows the choice. Each
// surface is captured at 360 px in both languages. The world never changes.
import { readFileSync } from 'node:fs';
import { expect, test, type Locator, type Page } from './fixtures.ts';
import { canonicalState as state, closeMenus, closePanel, openMenu, openPanel, openTask, ready } from './browser-helpers.ts';
import type { Tool } from '../../src/lib/game-ui.ts';

type Locale = 'en' | 'ja';
const messages = Object.fromEntries((['en', 'ja'] as const).map(l => [l, JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8'))])) as
  Record<Locale, Record<string, string>>;
const keys = new Set(Object.keys(messages.en));
const evidence = (name: string) => `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}`;
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
// Every menu panel (the inspector and the building catalog are checked below, as players reach them).
const PANELS = ['newWorld', 'saves', 'session', 'view', 'settings', 'development', 'help', 'stations', 'landValue', 'fleet', 'accounts',
  'balance', 'market', 'bank', 'bankbook', 'shares', 'holdings'] as const;
// Every construction task (Inspect has no card).
const TASKS: Tool[] = ['build', 'slope', 'bridge', 'girder', 'tunnel', 'garage', 'signal', 'pole', 'speed', 'station', 'stationary', 'road',
  'terrain', 'land', 'city', 'stadium', 'remove'];
test.use({ actionTimeout: 15_000 });

// Elements that spill past the surface or the viewport, or whose own box clips their text. Descendants of a
// horizontal scroller inside the surface (a wide table) may extend it; visually hidden text is ignored.
async function overflow(surface: Locator) {
  return surface.evaluate((root: Element) => {
    const out: string[] = [];
    const box = root.getBoundingClientRect(), right = Math.min(box.right, document.documentElement.clientWidth), left = Math.max(box.left, 0);
    const scroller = (el: Element) => {
      for (let p = el.parentElement; p && p !== root; p = p.parentElement) if (['auto', 'scroll'].includes(getComputedStyle(p).overflowX)) return true;
      return false;
    };
    const name = (el: Element) => `${el.tagName.toLowerCase()}${el.className && typeof el.className === 'string' ? '.' + el.className.split(' ')[0] : ''} "${(el.textContent ?? '').trim().slice(0, 40)}"`;
    for (const el of root.querySelectorAll<HTMLElement>('*')) {
      const s = getComputedStyle(el), b = el.getBoundingClientRect();
      if (!b.width || !b.height || s.visibility === 'hidden' || s.display === 'contents' || el.closest('[hidden], [aria-hidden="true"]')) continue;
      if (s.position === 'absolute' && b.width <= 1 && b.height <= 1) continue; // visually hidden text
      if (scroller(el)) continue;
      if (b.right > right + 1 || b.left < left - 1) out.push(`spills: ${name(el)} [${Math.round(b.left)}, ${Math.round(b.right)}] outside [${Math.round(left)}, ${Math.round(right)}]`);
      if (['hidden', 'clip'].includes(s.overflowX) && el.scrollWidth > el.clientWidth + 1 && s.textOverflow !== 'ellipsis' && el.children.length === 0)
        out.push(`clipped: ${name(el)} ${el.scrollWidth} > ${el.clientWidth}`);
    }
    // A Latin word or number broken across lines (a squeezed flex item or overflow-wrap: anywhere). Japanese may
    // break between any two characters; a run of Latin letters, digits and % may not.
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const parent = node.parentElement;
      if (!parent || !parent.getClientRects().length || parent.closest('[hidden], [aria-hidden="true"]') || getComputedStyle(parent).visibility === 'hidden') continue;
      const text = node.textContent ?? '';
      for (const m of text.matchAll(/[A-Za-z0-9]{2,}%?|[0-9]%/g)) {
        // Hashes and paths/URLs are meant to break anywhere.
        const chunk = text.slice(text.lastIndexOf(' ', m.index) + 1).split(/\s/)[0];
        if (/^[0-9a-f]{24,}$/i.test(m[0]) || /[/:@]/.test(chunk)) continue;
        const range = document.createRange(); range.setStart(node, m.index); range.setEnd(node, m.index + m[0].length);
        const tops = new Set([...range.getClientRects()].filter(r => r.width > 0).map(r => Math.round(r.top)));
        if (tops.size > 1) out.push(`split word: "${m[0]}" in ${name(parent)}`);
      }
    }
    if (!['auto', 'scroll'].includes(getComputedStyle(root).overflowX) && root.scrollWidth > root.clientWidth + 1) out.push(`surface scrolls: ${root.scrollWidth} > ${root.clientWidth}`);
    if (document.documentElement.scrollWidth > innerWidth) out.push(`page scrolls: ${document.documentElement.scrollWidth} > ${innerWidth}`);
    return out;
  });
}
// No unresolved message: a raw key or "undefined" where wording belongs.
async function unresolved(surface: Locator) {
  const text = await surface.evaluate((el: HTMLElement) => [el.innerText, ...[...el.querySelectorAll('[aria-label], [title], [placeholder]')]
    .flatMap(e => ['aria-label', 'title', 'placeholder'].map(a => e.getAttribute(a) ?? ''))].join('\n'));
  return [...(text.match(/\bundefined\b/g) ?? []), ...text.split(/[\s:·,()]+/).filter(w => keys.has(w) && /[a-z][A-Z]/.test(w))];
}
async function check(page: Page, surface: Locator, locale: Locale, width: number, family: string, issues: string[]) {
  await expect(surface).toBeVisible();
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
  for (const problem of [...await overflow(surface), ...(await unresolved(surface)).map(w => `unresolved: ${w}`)])
    issues.push(`${locale} ${width} ${family}: ${problem}`);
  if (width === 360) await page.screenshot({ path: evidence(`localization-${locale}-${family}.png`) });
}
const panel = (p: Page) => p.locator('#primary-panel');

for (const locale of ['en', 'ja'] as const) {
  test(`P9-15 ${locale.toUpperCase()} panel families fit at 1280 and 360 px with resolved wording`, async ({ page }) => {
    test.setTimeout(600000);
    const t = messages[locale];
    const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
    if (locale === 'ja') await page.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja'));
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto('/'); await ready(page, locale);
    const s = await state(page);
    expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + s.worldEpoch, { data: readFileSync('tests/fixtures/city-v14.json') })).ok()).toBe(true);
    await ready(page, locale);
    await expect(page.locator('html')).toHaveAttribute('lang', locale);
    const initial = await save(page);
    const issues: string[] = [];
    for (const width of [1280, 360]) {
      await page.setViewportSize({ width, height: width === 360 ? 780 : 900 });
      for (const id of PANELS) {
        await openPanel(page, id, locale);
        await expect(panel(page).locator('h2')).toHaveText(t[{ newWorld: 'newWorld', saves: 'saves', session: 'session', view: 'view', settings: 'settings',
          development: 'developmentSettings', help: 'help', stations: 'stationList', landValue: 'menuLandValue', fleet: 'fleet', accounts: 'accountSummary',
          balance: 'balanceSheet', market: 'subsidiaryMarket', bank: 'bankCounter', bankbook: 'bankbook', shares: 'sharesMarket', holdings: 'sharesHoldings' }[id]]);
        await check(page, panel(page), locale, width, `panel-${id}`, issues);
      }
      // The selected-object inspector: Station list → the first station → Station properties.
      await openPanel(page, 'stations', locale);
      const stations = panel(page).getByLabel(t.stationSelect, { exact: true });
      await stations.selectOption({ index: 0 });
      await panel(page).getByRole('button', { name: t.stationProperties, exact: true }).click();
      await expect(panel(page).locator('h2')).toHaveText(t.selectionInspector);
      await check(page, panel(page), locale, width, 'panel-inspector', issues);
      await closePanel(page);
      for (const tool of TASKS) {
        // A catalog left open by an earlier task stays beside the map; close it so each card is captured alone.
        const open = page.locator('#building-catalog');
        if (await open.isVisible()) { await open.getByRole('button', { name: t.closeCatalog, exact: true }).click(); await expect(open).toBeHidden(); }
        await openTask(page, tool);
        const card = page.locator('.map-stage .tool-card').first();
        await check(page, card, locale, width, `task-${tool}`, issues);
        // The building catalog opens beside the map with the Signals task (its own surface, not a panel).
        if (tool === 'signal') {
          const catalog = page.locator('#building-catalog');
          await check(page, catalog, locale, width, 'catalog', issues);
          await catalog.getByRole('button', { name: t.closeCatalog, exact: true }).click(); await expect(catalog).toBeHidden();
        }
      }
      await openTask(page, 'inspect');
      // Help → About, its Credits and License, and Help → Installed plugins.
      await openMenu(page, 'help');
      await page.locator('#game-menu button[data-menu-source~="menuItem_About"]').click();
      const about = page.getByRole('dialog', { name: t.menuAbout });
      await check(page, about, locale, width, 'dialog-about', issues);
      for (const [key, family] of [['credits', 'dialog-credits'], ['license', 'dialog-license']] as const) {
        await about.getByRole('button', { name: t[key], exact: true }).click();
        const nested = page.getByRole('dialog', { name: t[key], exact: true });
        await check(page, nested, locale, width, family, issues);
        await page.keyboard.press('Escape'); await expect(nested).toBeHidden();
      }
      await about.getByRole('button', { name: t.messageOk }).click(); await expect(about).toBeHidden();
      await openMenu(page, 'help');
      await page.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]').click();
      const plugins = page.getByRole('dialog', { name: t.installedPluginsTitle });
      await check(page, plugins, locale, width, 'dialog-plugins', issues);
      await plugins.getByRole('button', { name: t.messageOk }).click(); await expect(plugins).toBeHidden();
      await closeMenus(page);
    }
    expect(issues).toEqual([]);
    expect(Buffer.compare(await save(page), initial)).toBe(0);
    expect(errors).toEqual([]);
  });
}
