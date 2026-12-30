import { expect, test } from './fixtures.ts';
import { canonicalState, closePanel, localManual, openMenu, openPanel, ready } from './browser-helpers.ts';
import { renderedCamera } from './map-picking.ts';
import { assertExact } from './assertions.ts';

const manual = 'https://freetrain-online.github.io/freetrain/';
const chapters = {
  interface: ['map', 'controls', 'tasks', 'time'],
  worlds: ['create', 'terrain', 'land'],
  railway: ['track', 'limits', 'equipment', 'signals', 'roads'],
  stations: ['build', 'service', 'diagnose'],
  trains: ['buy', 'rules', 'turning', 'groups'],
  city: ['buildings', 'development', 'reports', 'stadium'],
  saves: ['save', 'import', 'recovery', 'roles', 'reconnect'],
  troubleshooting: ['problems', 'media', 'graphics', 'report', 'terms'],
};
const locales = ['en', 'ja'] as const;
const widths = [1280, 360];

test('P10-14 stand-alone manual chapters and links work at desktop and phone widths', async ({ browser }) => {
  test.setTimeout(120_000);
  for (const width of widths) {
    const page = await browser.newPage({ viewport: { width, height: 800 } });
    const errors: string[] = [];
    page.on('pageerror', error => errors.push(String(error)));
    await localManual(page);
    try {
      for (const locale of locales) {
        for (const [chapter, sections] of Object.entries(chapters)) {
          const response = await page.goto(`${manual}${locale}/${chapter}.html`);
          expect(response?.ok()).toBe(true);
          await expect(page.locator('html')).toHaveAttribute('lang', locale);
          await expect(page.locator('main h1')).toBeVisible();
          expect(await page.locator('main section').evaluateAll(nodes => nodes.map(node => node.id))).toEqual(sections);
          expect(await page.locator('body').evaluate(body => body.scrollWidth)).toBeLessThanOrEqual(width);
          const links = await page.locator('a[href]').evaluateAll(nodes => nodes.map(node => (node as HTMLAnchorElement).href));
          for (const link of links.filter(value => value.startsWith(manual))) {
            const url = new URL(link);
            const target = url.pathname.split('/').at(-1)?.replace(/\.html$/, '') as keyof typeof chapters;
            expect(chapters[target], link).toBeDefined();
            if (url.hash) expect(['#content', ...chapters[target].map(id => `#${id}`)], link).toContain(url.hash);
          }
          if (chapter === 'interface' && locale === 'en') {
            await expect(page.locator('#controls')).toContainText('N advances one step (one minute of game time) while paused');
          }
          if (chapter === 'saves') {
            await expect(page.locator('#save')).toContainText('256 MiB');
            await expect(page.locator('#import')).toContainText(locale === 'en' ? 'Put a larger save in a .zip archive' : 'ファイルの上限は 256 MiB です');
            await expect(page.locator('#import')).toContainText(locale === 'en' ? 'Import report' : '取込レポート');
            await page.keyboard.press('Tab');
            const skip = page.locator('.skip');
            await expect(skip).toBeFocused();
            await skip.press('Enter');
            await expect(page.locator('main')).toBeFocused();
            await page.locator('.sections a[href="#import"]').press('Enter');
            await expect(page).toHaveURL(/\/saves\.html#import$/);
            await expect(page.locator('#import')).toBeInViewport();
            const other = locale === 'en' ? 'ja' : 'en';
            await page.locator(`.language a[lang="${other}"]`).press('Enter');
            await expect(page).toHaveURL(`${manual}${other}/saves.html#import`);
            await expect(page.locator('#import')).toBeInViewport();
          }
        }
      }
      expect(errors).toEqual([]);
    } finally { await page.close(); }
  }
});

for (const locale of locales) {
  for (const width of widths) {
    test(`P10-14 ${locale} manual iframe preserves the map and session at ${width}px`, async ({ page, browser, baseURL }) => {
      test.setTimeout(90_000);
      const narrow = width === 360;
      await page.goto('/');
      await ready(page);
      if (!await (await canonicalState(page)).paused) await page.locator('.clock-toggle').click();
      const context = await browser.newContext({ baseURL, viewport: { width, height: 800 }, isMobile: narrow, hasTouch: narrow });
      try {
        await context.addInitScript(language => localStorage.setItem('freetrain-online.locale', language), locale);
        const game = await context.newPage();
        const errors: string[] = [];
        game.on('pageerror', error => errors.push(String(error)));
        await localManual(game);
        if (narrow) expect((await game.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
        await game.goto('/');
        await ready(game, locale);
        const stateBefore = await canonicalState(game), cameraBefore = await renderedCamera(game);
        const launcher = game.locator(narrow ? '.game-launcher' : '.menu-bar [data-menu-launcher="game"]');
        const dialog = game.locator('dialog.decision-dialog');
        const title = locale === 'en' ? 'Manual' : 'マニュアル';
        const iframe = game.locator(`iframe[title="${title}"]`);
        const frame = iframe.contentFrame();
        const openHelp = async () => {
          await openMenu(game, 'help', narrow);
          await game.locator('#game-menu [data-menu-source~="menuItem_onlineHelp"]').click();
          await expect(dialog).toHaveAttribute('aria-label', title);
        };

        await openHelp();
        for (const id of Object.keys(chapters)) {
          const chapterLink = frame.locator(`.chapters a[href$="/${id}.html"]`);
          await chapterLink.click();
          await expect(chapterLink).toHaveAttribute('aria-current', 'page');
          await expect(frame.locator('main h1')).toBeVisible();
          expect(await frame.locator('body').evaluate(body => body.scrollWidth <= innerWidth)).toBe(true);
        }
        await frame.locator('.chapters a[href$="/saves.html"]').click();
        await frame.locator('.sections a[href="#recovery"]').press('Enter');
        await expect(frame.locator('#recovery')).toBeInViewport();
        await expect(dialog.locator('a[target="_blank"]')).toHaveAttribute('href', `${manual}${locale}/saves.html#recovery`);
        await frame.locator('body').press('Escape');
        await expect(dialog).toHaveCount(0);
        await expect(launcher).toBeFocused();

        await openPanel(game, narrow ? 'saves' : 'newWorld', locale);
        await openHelp();
        const destination = narrow ? 'saves.html#save' : 'worlds.html#create';
        await expect(iframe).toHaveAttribute('src', `${manual}${locale}/${destination}`);
        await expect(frame.locator('main h1')).toBeVisible();
        await dialog.getByRole('button', { name: locale === 'en' ? 'Close' : '閉じる' }).click();
        await expect(dialog).toHaveCount(0);
        await expect(game.locator('#primary-panel')).toBeVisible();
        await expect(launcher).toBeFocused();
        await closePanel(game);
        expect(await renderedCamera(game)).toEqual(cameraBefore);
        await assertExact(await canonicalState(game), stateBefore, 'manual dialog leaves shared state unchanged');
        expect(errors).toEqual([]);
      } finally { await context.close(); }
    });
  }
}
