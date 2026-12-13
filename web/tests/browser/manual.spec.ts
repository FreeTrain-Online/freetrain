import { existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState, closePanel, openMenu, openPanel, ready } from './browser-helpers.ts';
import { renderedCamera } from './map-picking.ts';
import { assertExact } from './assertions.ts';

const root = resolve('manual/dist');
const chapters = ['interface', 'worlds', 'railway', 'stations', 'trains', 'city', 'saves', 'troubleshooting'];

async function localManual(page: Page) {
  await page.route('https://freetrain-online.github.io/freetrain/**', async route => {
    const path = new URL(route.request().url()).pathname.replace(/^\/freetrain\//, '');
    const file = resolve(root, path || 'index.html');
    if (!file.startsWith(`${root}/`) || !existsSync(file)) throw new Error(`Manual asset missing: ${path}`);
    await route.fulfill({ path: file });
  });
}

test('P9-HELP stand-alone chapters and in-game Help preserve the world', async ({ page, browser, baseURL }) => {
  test.setTimeout(120_000);
  const errors: string[] = [];
  page.on('pageerror', error => errors.push(String(error)));
  await localManual(page);
  await page.goto('/'); await ready(page);
  if (!await (await canonicalState(page)).paused) await page.locator('.clock-toggle').click();
  const stateBefore = await canonicalState(page), cameraBefore = await renderedCamera(page);
  await openMenu(page, 'help');
  const launcher = page.locator('.menu-bar [data-menu-launcher="game"]');
  await page.locator('#game-menu [data-menu-source~="menuItem_onlineHelp"]').click();
  const dialog = page.locator('dialog.decision-dialog');
  await expect(dialog).toBeVisible();
  await expect(dialog).toHaveAttribute('aria-label', 'Manual');
  const frame = page.frameLocator('iframe[title="Manual"]');
  await expect(frame.getByRole('heading', { name: 'Interface and controls' })).toBeVisible();
  await frame.getByRole('link', { name: 'Stations and passengers' }).first().click();
  await expect(frame.getByRole('heading', { name: 'Stations and passengers' })).toBeVisible();
  await expect(dialog.getByRole('link', { name: 'Open in new tab' })).toHaveAttribute('href', /\/en\/stations\.html$/);
  await frame.locator('body').press('Escape');
  await expect(dialog).toHaveCount(0);
  await expect(launcher).toBeFocused();
  await openPanel(page, 'newWorld');
  await openMenu(page, 'help');
  await page.locator('#game-menu [data-menu-source~="menuItem_onlineHelp"]').click();
  await expect(page.locator('iframe[title="Manual"]')).toHaveAttribute('src', /\/en\/worlds\.html#create$/);
  await expect(page.frameLocator('iframe[title="Manual"]').getByRole('heading', { name: 'Worlds and terrain' })).toBeVisible();
  await page.locator('dialog.decision-dialog').getByRole('button', { name: 'Close' }).click();
  await expect(page.locator('#primary-panel')).toBeVisible();
  await closePanel(page);
  expect(await renderedCamera(page)).toEqual(cameraBefore);
  await assertExact(await canonicalState(page), stateBefore, 'manual dialog leaves shared state unchanged');

  const context = await browser.newContext({ baseURL, viewport: { width: 360, height: 780 }, isMobile: true, hasTouch: true });
  try {
    await context.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja'));
    const narrow = await context.newPage();
    narrow.on('pageerror', error => errors.push(String(error)));
    await localManual(narrow);
    expect((await narrow.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await narrow.goto('/'); await ready(narrow, 'ja');
    const narrowCamera = await renderedCamera(narrow);
    await openMenu(narrow, 'help', true);
    await narrow.locator('#game-menu [data-menu-source~="menuItem_onlineHelp"]').tap();
    const jaDialog = narrow.locator('dialog.decision-dialog');
    await expect(jaDialog).toBeVisible();
    const jaFrame = narrow.frameLocator('iframe[title="マニュアル"]');
    await expect(jaFrame.getByRole('heading', { name: '画面と操作' })).toBeVisible();
    for (const id of chapters) {
      await jaFrame.locator(`.chapters a[href$="/${id}.html"]`).click();
      await expect(jaFrame.locator('main h1')).toBeVisible();
      expect(await jaFrame.locator('body').evaluate(body => body.scrollWidth)).toBeLessThanOrEqual(360);
    }
    await jaDialog.getByRole('button', { name: '閉じる' }).click();
    await expect(jaDialog).toHaveCount(0);
    await expect(narrow.locator('.game-launcher')).toBeFocused();
    expect(await renderedCamera(narrow)).toEqual(narrowCamera);
  } finally { await context.close(); }
  expect(errors).toEqual([]);
});
