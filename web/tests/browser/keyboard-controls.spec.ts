import { expect,test } from './fixtures.ts';
import { toolFlyout, openPanel,ready } from './browser-helpers.ts';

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
  await page.keyboard.press('ArrowDown'); await expect(page.getByRole('button',{name:'Track',exact:true})).toBeFocused();
  // Track opens its toolbar; choosing the task there moves to the map.
  await page.keyboard.press('Enter'); await expect(toolFlyout(page).locator('[data-strip-item="build"]')).toBeFocused();
  await page.keyboard.press('Enter'); await expect(page.locator('canvas.world-canvas')).toBeFocused();
  await expect(page.getByTestId('map-selection')).toContainText('Build track');
  await page.keyboard.press('Escape'); await expect(inspect).toHaveAttribute('aria-pressed','true');
  await openPanel(page,'settings');
  const scheme = page.getByLabel('UI color scheme',{exact:true}); await scheme.focus();
  await page.keyboard.press('p'); await page.keyboard.press('Enter'); await expect(scheme).toHaveValue('plum');
});
