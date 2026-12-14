import { expect,test } from './fixtures.ts';
import { clickSprite,clickTile,closePanel,openPanel,ready,selectStation } from './browser-helpers.ts';

test('panel/menu gestures isolate the world, return focus and invalidate geometry', async ({ page }) => {
  await page.goto('/'); await ready(page);
  if (await page.getByTestId('clock-state').textContent() === 'Running') await page.getByRole('button', { name: 'Pause', exact: false }).click();
  await page.getByRole('button', { name: 'Build track', exact: true }).click(); await clickTile(page, { x: 37, y: 16, z: 1 });
  await expect(page.getByTestId('preview-position')).toHaveText('37, 16, 1');
  await openPanel(page, 'catalog');
  await expect(page.getByRole('button', { name: 'Build track', exact: true })).toHaveAttribute('aria-pressed', 'true');
  const canvas = page.locator('canvas'), zoom = await canvas.getAttribute('data-zoom');
  const catalog = page.locator('.catalog'); const box = (await catalog.boundingBox())!;
  await page.mouse.move(box.x + 20, box.y + 40); await page.mouse.wheel(0, -300);
  await expect(canvas).toHaveAttribute('data-zoom', zoom!);
  await catalog.getByRole('button').last().click();
  await closePanel(page); await expect(page.getByTestId('preview-position')).toHaveText('Select a tile on the map');
  // P9-16: closing returns focus to the persistent launcher, not the map.
  await expect(page.locator('.menu-bar [data-menu-launcher="view"]')).toBeFocused();
  await page.getByRole('button', { name: 'Game ▾', exact: true }).click();
  await page.mouse.click(600, 400); await expect(page.locator('#game-menu')).toHaveCount(0);
  await expect(page.getByTestId('preview-position')).toHaveText('Select a tile on the map');
  await expect(page.getByRole('button', { name: 'Game ▾', exact: true })).toBeFocused();
  await openPanel(page, 'catalog'); await expect(page.getByTestId('building-name')).toHaveText('Condominium 1');
  await closePanel(page); await page.getByRole('button', { name: 'Inspect', exact: true }).click();
  await clickSprite(page, { x: 16, y: 16, z: 0 }, 'pier');
  await openPanel(page, 'catalog'); await expect(page.getByTestId('building-name')).toHaveText('Condominium 1');
});

test('keyboard toolbars, native editing, Escape layers and deliberate map focus', { tag: '@smoke' }, async ({ page }) => {
  await page.goto('/'); await ready(page);
  const game = page.getByRole('button',{name:'Game ▾',exact:true}); await game.focus();
  await page.keyboard.press('End'); await expect(page.getByRole('button',{name:/^Session: \d+ connected$/})).toBeFocused();
  await page.keyboard.press('Home'); await expect(game).toBeFocused();
  await page.keyboard.press('Enter'); await page.keyboard.press('End');
  await expect(page.locator('#game-menu button').last()).toBeFocused();
  await page.keyboard.press('Escape'); await expect(game).toBeFocused();
  const inspect = page.getByRole('button',{name:'Inspect',exact:true}); await inspect.focus();
  for(const name of ['Train placement','Train trading','Diagram settings']){await page.keyboard.press('ArrowDown'); await expect(page.getByRole('button',{name,exact:true})).toBeFocused();}
  await page.keyboard.press('ArrowDown'); await expect(page.getByRole('button',{name:'Build track',exact:true})).toBeFocused();
  await page.keyboard.press('Enter'); await expect(page.locator('canvas')).toBeFocused();
  await expect(page.getByTestId('map-selection')).toContainText('Build track');
  await page.keyboard.press('Escape'); await expect(inspect).toHaveAttribute('aria-pressed','true');
  await selectStation(page); const input = page.getByLabel('Station name',{exact:true}); await input.fill('Editing');
  await input.press('Home'); await input.press('Shift+End');
  expect(await input.evaluate(el => (el as HTMLInputElement).selectionEnd)).toBe(7);
  // P9-16: Escape from a field reaches the panel layer, so a dirty draft asks before closing.
  await input.press('Escape'); await expect(page.locator('.decision-dialog')).toBeVisible(); await page.keyboard.press('Escape');
  await expect(page.locator('.decision-dialog')).toHaveCount(0);
  await page.getByRole('button',{name:'Close panel',exact:true}).focus(); await page.keyboard.press('Escape');
  await expect(page.locator('.decision-dialog')).toBeVisible(); await page.keyboard.press('Escape');
  await expect(input).toHaveValue('Editing'); await expect(page.locator('.primary-panel')).toBeVisible();
  await page.getByRole('button',{name:'Reset draft',exact:true}).click();
  await openPanel(page,'settings');
  const scheme = page.getByLabel('UI color scheme',{exact:true}); await scheme.focus();
  await page.keyboard.press('p'); await page.keyboard.press('Enter'); await expect(scheme).toHaveValue('plum');
});

// P9-08 (P9-D005, OWNER-MESSAGE-TICKER-2026-12-08): a success posts no message; a rejection is announced by the
// hidden live region and never expires, and stays beside the tool edit (and in the news ticker's history).
test('success is silent, rejection is announced without expiry, the tool keeps the rejection and Escape cancels before exit', async ({ page }) => {
  await page.clock.install();
  await page.goto('/'); await ready(page);
  if(await page.getByTestId('clock-state').textContent()==='Running') await page.getByRole('button',{name:'Pause',exact:false}).click();
  await page.getByRole('button',{name:'Single step',exact:false}).click(); await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  await expect(page.getByRole('status')).toHaveText('');
  await page.getByRole('button',{name:'Build track',exact:true}).click();
  await clickTile(page,{x:23,y:16,z:1});
  await page.getByRole('button',{name:'Confirm track change',exact:true}).click(); await expect(page.getByRole('status')).toHaveText('Track cannot be placed here.');
  await page.clock.fastForward(2500); await expect(page.getByRole('status')).toHaveText('Track cannot be placed here.');
  await expect(page.locator('.command-feedback')).toHaveClass(/\berror\b/);
  await page.clock.fastForward(1600); await expect(page.getByRole('status')).toHaveText('Track cannot be placed here.');
  await expect(page.locator('.tool-card')).toContainText('Track cannot be placed here.');
  await page.locator('canvas').focus(); await page.keyboard.press('Escape'); await expect(page.getByRole('button',{name:'Build track',exact:true})).toHaveAttribute('aria-pressed','true');
  await page.keyboard.press('Escape'); await expect(page.getByRole('button',{name:'Inspect',exact:true})).toHaveAttribute('aria-pressed','true');
});

// The remaining Japanese layout/DPR checks live in map and responsive-layout.
test('Japanese station name Tab navigation reaches Apply on a narrow display', async ({ browser }) => {
  const context = await browser.newContext({ viewport: { width: 360, height: 900 }, deviceScaleFactor: 2, locale: 'ja-JP' });
  try {
    const page = await context.newPage(); await page.goto('/'); await ready(page, 'ja');
    await selectStation(page);
    await page.getByLabel('駅名', { exact: true }).focus(); await page.keyboard.press('Tab');
    await expect(page.getByRole('button', { name: '駅名を適用', exact: true })).toBeFocused();
  } finally { await context.close(); }
});
