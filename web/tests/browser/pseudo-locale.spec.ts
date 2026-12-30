// STRETCH-LOCALES: the game in the generated test language (src/lib/pseudo-locale.ts), whose wording is accented and
// about 40% longer than English. On a city world with stations, trains to buy and the economy, every menu, every menu
// item's panel, dialog or construction task, every page of a tabbed panel and every tool strip item opens at 1280 and
// 360 px. Text that is not accented did not come from the locale catalogs: only names from content packs and the
// world, listed invariants and technical identifiers may show so. No Japanese may show, as a language other than
// Japanese falls back to English. The longer wording must also fit, as in localization-closure.spec.ts.
import { readFileSync } from 'node:fs';
import { expect, test, type Locator, type Page } from './fixtures.ts';
import { canonicalState as state, closeMenus, closePanel, fleetButton, localManual, openMenu, showTaskOptions, toolFlyout } from './browser-helpers.ts';
import { overflow } from './layout-checks.ts';
import { pseudoLocale, pseudoText } from '../../src/lib/pseudo-locale.ts';
import { menuGroups, toolStrip } from '../../src/lib/game-ui.ts';

test.describe.configure({ mode: 'parallel' });
test.use({ actionTimeout: 15_000 });

const messages = JSON.parse(readFileSync('src/locales/en/app.json', 'utf8')) as Record<string, string>;
// FREETRAIN_TEST_LOCALE=sv runs the same tour in a registered language, for its layouts and leftover Japanese.
const tag = process.env.FREETRAIN_TEST_LOCALE ?? pseudoLocale, generated = tag === pseudoLocale;
const translated = generated ? undefined : JSON.parse(readFileSync(`src/locales/${tag}/app.json`, 'utf8')) as Record<string, string>;
const wording = (key: string) => translated?.[key] ?? pseudoText(messages[key]);
const evidence = (name: string) => `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}`;
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();

// Names that content packs, companies and the world supply. Enum values and ids start in lower case, so a raw
// protocol word on screen is not excused by being in a response.
function collect(value: unknown, into: Set<string>) {
  // An author may write their name in lower case.
  if (value && typeof value === 'object' && 'author' in value && typeof value.author === 'string' && value.author.length > 2) into.add(value.author);
  if (typeof value === 'string') { if (/^[^a-z]/.test(value) && /\p{L}/u.test(value) && value.length < 400) into.add(value.trim()); }
  else if (value && typeof value === 'object') for (const v of Object.values(value)) collect(v, into);
}
// Text that is the same in every language: license texts, contributors' names, the lineage's copyright lines and
// addresses, and key names.
const VERBATIM = 'script, style, .license-text, [data-testid="credits-roll"] li, [data-testid="about-lineage"] p, kbd';
// Contribution ids, addresses and versions: a run holding a dot, slash, at sign, underscore, digit or hyphen.
const IDENTIFIER = /[^\s⟦⟧]*[A-Za-z0-9][./@_\d:-]+[A-Za-z0-9][^\s⟦⟧]*/g;
// The visible text and the names and tooltips of everything in the document.
const visibleText = (page: Page) => page.evaluate(verbatim => {
  const out: [string, string][] = [];
  const where = (el: Element) => `${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''}.${String(el.getAttribute('class') ?? '').split(' ')[0]}`;
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let n = walker.nextNode(); n; n = walker.nextNode()) {
    const el = n.parentElement!;
    if (n.textContent?.trim() && !el.closest(verbatim) && el.checkVisibility()) out.push([where(el), n.textContent]);
  }
  for (const el of document.querySelectorAll('[aria-label], [title], [placeholder], [alt], [aria-valuetext]')) if (!el.closest(verbatim) && el.checkVisibility())
    for (const a of ['aria-label', 'title', 'placeholder', 'alt', 'aria-valuetext']) { const v = el.getAttribute(a); if (v?.trim()) out.push([`${where(el)}[${a}]`, v]); }
  return out;
}, VERBATIM);

for (const width of [1280, 360]) {
  test(`every surface takes its wording from the locale catalogs and fits longer text at ${width} px`, async ({ page }) => {
    test.setTimeout(600_000);
    const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
    // The product, and the one plugin id that is a plain word.
    const names = new Set(['FreeTrain Online', 'system']); const responses: Promise<unknown>[] = [];
    // The stock market's and stadium's English names, which the client holds itself.
    collect(JSON.parse(readFileSync('src/locales/en/names.json', 'utf8')), names);
    page.on('response', r => { if (r.headers()['content-type']?.includes('json')) responses.push(r.json().then(v => collect(v, names), () => undefined)); });
    await page.addInitScript(() => localStorage.setItem('freetrain-online.dev.v1', '{"coordinateFields":true,"pseudoLocale":true}'));
    await localManual(page);
    await page.setViewportSize({ width, height: width === 360 ? 780 : 900 });
    const ready = async (connected = wording('ready')) => {
      await expect(page.locator('.command-bar')).toBeVisible({ timeout: 15_000 });
      await expect(page.getByTestId('connection')).toHaveText(connected);
      await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'live');
    };
    // A registered language needs nothing more to be offered, applied at once and kept for the next visit.
    await page.goto('/'); await ready(messages.ready);
    await openMenu(page, 'settings'); await page.locator('#game-menu button[data-menu-source~="menuItem_option"]').click();
    await page.locator('#primary-panel').getByLabel(messages.language, { exact: true }).selectOption(tag);
    await expect(page.locator('html')).toHaveAttribute('lang', tag);
    await expect(page.locator('#primary-panel h2')).toHaveText(wording('gameOptions'));
    const { worldEpoch } = await state(page);
    expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + worldEpoch, { data: readFileSync('tests/fixtures/city-v16.json') })).ok()).toBe(true);
    await page.reload(); await ready();
    await expect(page.locator('html')).toHaveAttribute('lang', tag);
    const initial = await save(page);
    collect(await state(page), names);
    collect(JSON.parse(initial.toString()), names);

    const issues = new Set<string>();
    let known: RegExp | undefined, size = -1;
    const check = async (surface: Locator, name: string) => {
      await expect(surface).toBeVisible();
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      await Promise.all(responses);
      if (names.size !== size) {
        size = names.size;
        known = new RegExp(`(?<![\\p{L}.:/@])(?:${[...names].sort((a, b) => b.length - a.length).map(n => n.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|')})(?!\\p{L})`, 'gu');
      }
      for (const problem of await overflow(surface)) issues.add(`${name}: ${problem}`);
      for (const [where, text] of await visibleText(page)) {
        const rest = text.replace(known!, ' ').replace(IDENTIFIER, ' ');
        if (/[\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Han}]/u.test(rest)) issues.add(`Japanese: ${where} "${text.trim().slice(0, 90)}"`);
        const plain = generated && rest.match(/(?<![\p{L}\p{N}])[A-Za-z]{3,}(?![\p{L}\p{N}])/gu)?.filter(w => /[ac-eg-lnorstuwyzAC-EGHIJKLNORSTUWYZ]/.test(w));
        if (plain && plain.length) issues.add(`not from the catalogs: ${where} "${text.trim().slice(0, 90)}" (${[...new Set(plain)].join(', ')})`);
      }
      await page.screenshot({ path: evidence(`locale-${tag}-${width}-${name.replace(/[^a-zA-Z0-9]+/g, '-')}.png`) });
    };
    const canvas = page.locator('canvas.world-canvas'), dialog = page.locator('dialog.decision-dialog[open]'), catalog = page.locator('#building-catalog');
    const closeCatalog = async () => {
      if (!await catalog.isVisible()) return;
      await catalog.getByRole('button', { name: wording('closeCatalog'), exact: true }).click(); await expect(catalog).toBeHidden();
    };
    // Every page of a tabbed surface, then its closed disclosures.
    const checkPages = async (surface: Locator, name: string) => {
      await check(surface, name);
      // The catalog that a task opens may cover its card on a narrow screen.
      if (await catalog.isVisible()) await check(catalog, `${name} catalog`);
      await closeCatalog();
      const tabs = surface.getByRole('tab');
      for (let i = 0; i < await tabs.count(); i++) if (await tabs.nth(i).isEnabled() && await tabs.nth(i).isVisible()) { await tabs.nth(i).click(); await closeCatalog(); await check(surface, `${name} tab ${i + 1}`); }
      const closed = surface.locator('details:not([open]) > summary:visible');
      for (let i = 0; i < 12 && await closed.count(); i++) await closed.first().click();
      await check(surface, `${name} opened`);
    };

    for (const group of menuGroups) {
      await openMenu(page, group.id); await check(page.locator('#game-menu'), `menu ${group.id}`); await closeMenus(page);
      for (const item of group.items) {
        const { target } = item, name = `${group.id} ${item.labelKey}`;
        if (target.kind === 'leave' || target.kind === 'download-map') continue;
        await closePanel(page);
        await openMenu(page, group.id);
        const button = page.locator(`#game-menu button[data-menu-source~="${item.sources[0]}"]`);
        if (!await button.count() || await button.isDisabled()) { await closeMenus(page); continue; }
        await button.click();
        if (target.kind === 'tool') {
          await expect(canvas).toHaveAttribute('data-tool', target.tool); await showTaskOptions(page);
          await checkPages(page.locator('.map-stage .tool-card').first(), name);
          await closeCatalog();
        } else if (target.kind === 'panel' && target.panel === 'catalog') { await check(catalog, name); await closeCatalog(); }
        else if (target.kind === 'panel' && target.panel !== 'help') await checkPages(page.locator('#primary-panel'), name);
        else {
          await expect(dialog.first()).toBeVisible();
          if (target.kind === 'panel') await expect(page.frameLocator('dialog.decision-dialog iframe').locator('h1')).toBeVisible();
          await check(dialog.last(), name);
          if (target.kind === 'about') for (const key of ['credits', 'license'] as const) {
            await dialog.first().getByRole('button', { name: wording(key), exact: true }).click();
            await expect(dialog).toHaveCount(2); await check(dialog.last(), `${name} ${key}`);
            await page.keyboard.press('Escape'); await expect(dialog).toHaveCount(1);
          }
          await page.keyboard.press('Escape'); await expect(dialog).toHaveCount(0);
        }
      }
    }
    await closePanel(page);
    // The selected station's inspector.
    await openMenu(page, 'view'); await page.locator('#game-menu button[data-menu-source~="port:stations"]').click();
    const panel = page.locator('#primary-panel');
    await panel.getByLabel(wording('stationSelect'), { exact: true }).selectOption({ index: 0 });
    await panel.getByRole('button', { name: wording('stationProperties'), exact: true }).click();
    await expect(panel.locator('h2')).toHaveText(wording('selectionInspector'));
    await checkPages(panel, 'station inspector');
    await closePanel(page);
    // The tool strip's groups and the pages they open.
    await fleetButton(page).click(); await check(toolFlyout(page), 'strip fleet'); await fleetButton(page).click();
    for (const button of toolStrip) {
      const target = page.locator(`.tool-strip button[data-tools~="${button.members[0]}"]`);
      if (!await target.count()) continue;
      for (const item of button.items) {
        await target.click();
        if (button.items.length > 1) {
          if (!await toolFlyout(page).isVisible()) await target.click();
          await check(toolFlyout(page), `strip ${button.id}`);
          const choice = toolFlyout(page).locator(`button[data-strip-item="${item.id}"]`);
          if (!await choice.count()) break;
          await choice.click();
        }
        await expect(canvas).toHaveAttribute('data-tool', item.tool);
        if (item.tool !== 'inspect') { await showTaskOptions(page); await check(page.locator('.map-stage .tool-card').first(), `strip ${item.id}`); }
        await closeCatalog();
      }
    }
    expect([...issues].join('\n')).toBe('');
    expect(Buffer.compare(await save(page), initial)).toBe(0);
    expect(errors).toEqual([]);
  });
}
