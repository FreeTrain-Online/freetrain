import { appName } from '../../src/lib/app-identity.ts';
import { expect,test } from './fixtures.ts';
import { openTask, openPanel,ready } from './browser-helpers.ts';

test('offline demo gate is local, inert, bounded and traps focus without a service', async ({ page }) => {
  const requests: string[] = [];
  await page.route('**/api/bootstrap?*', route => { requests.push(route.request().url()); return route.fulfill({ status: 503 }); });
  await page.goto('/');
  await expect(page.getByRole('button', { name: 'Retry now', exact: true })).toBeVisible({ timeout: 15_000 });
  await expect(page.getByRole('dialog', { name: appName, exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Cannot reach game', exact: true })).toHaveCount(0);
  await expect(page.getByTestId('connection')).toHaveCount(0);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'demo');
  await expect(page.locator('.command-bar')).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Connect', exact: true })).toBeDisabled();
  const dialog = page.getByRole('dialog');
  await page.keyboard.press('Escape'); await page.mouse.click(4, 4); await expect(dialog).toBeVisible();
  await page.locator('canvas.world-canvas').evaluate(el => (el as HTMLElement).focus());
  expect(await dialog.evaluate(el => el.contains(document.activeElement))).toBe(true);
  await page.keyboard.press('Shift+Tab'); expect(await dialog.evaluate(el => el.contains(document.activeElement))).toBe(true);
  await page.keyboard.press('Tab'); expect(await dialog.evaluate(el => el.contains(document.activeElement))).toBe(true);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-assets', 'ready', { timeout: 15_000 });
  const demo = await page.locator('canvas.world-canvas').getAttribute('data-camera');
  await page.mouse.move(40, 40); await page.mouse.wheel(0, -300); await page.keyboard.press('ArrowUp');
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-camera', demo!);

  expect(requests.length).toBeGreaterThan(0); expect(requests.every(url => url.includes('/api/bootstrap?'))).toBe(true);
});

test('slow join never reveals gameplay before a first live draw', async ({ page }) => {
  let releaseJoin!: () => void;
  const join = new Promise<void>(resolve => { releaseJoin = resolve; });
  // transport-test: Exercise slow joins, disconnects and revoked access.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer(); server.onMessage(async message => { await join; route.send(message); });
  });
  await page.goto('/', { waitUntil: 'domcontentloaded' }); await expect(page.getByRole('heading', { name: 'Loading game…', exact: true })).toBeVisible();
  await expect(page.locator('.command-bar')).toHaveCount(0);
  releaseJoin(); await ready(page); await expect(page.getByRole('dialog')).toHaveCount(0);
});

test('disconnect clears targeting, blocks shortcuts and restores same-world camera without replay', { tag: '@smoke' }, async ({ page }) => {
  let drop!: () => void, offline = false, commandCount = 0;
  await page.route('**/api/bootstrap?*', route => offline ? route.fulfill({ status: 503 }) : route.continue());
  // transport-test: Exercise incompatible joins, disconnects and revoked access.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer(); drop = () => { offline = true; server.close(); route.close(); };
    route.onMessage(message => { if (JSON.parse(String(message)).type === 'command') commandCount++; server.send(message); });
  });
  await page.goto('/'); await ready(page);
  const initialZoom = await page.locator('canvas.world-canvas').getAttribute('data-zoom');
  await page.getByRole('button', { name: 'Zoom in', exact: true }).click();
  await expect(page.locator('canvas.world-canvas')).not.toHaveAttribute('data-zoom', initialZoom!);
  const camera = await page.locator('canvas.world-canvas').getAttribute('data-camera'), zoom = await page.locator('canvas.world-canvas').getAttribute('data-zoom');
  await openTask(page,'build');
  drop(); await expect(page.getByRole('dialog')).toBeVisible(); await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'demo');
  await page.keyboard.press('Escape'); await page.keyboard.press('ArrowUp');
  await expect(page.locator('.tool-card')).toHaveCount(0); await expect(page.locator('.tool-strip')).toHaveCount(0);

  offline = false; await ready(page);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-camera', camera!); await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-zoom', zoom!);
  await expect(page.getByRole('button', { name: 'Inspect', exact: true })).toHaveAttribute('aria-pressed', 'true'); expect(commandCount).toBe(0);
});

test('failed leave latches until revocation, then requires explicit empty-key rejoin', async ({ page }) => {
  await page.goto('/'); await ready(page);
  let attempts = 0, bootstraps = 0;
  await page.route('**/api/leave', route => ++attempts === 1 ? route.fulfill({ status: 503 }) : route.continue());
  page.on('request', request => { if (request.url().includes('/api/bootstrap')) bootstraps++; });
  await openPanel(page, 'session'); await page.getByRole('button', { name: 'Leave game', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Leave not confirmed', exact: true })).toBeVisible();
  await expect(page.getByRole('status')).toHaveText('Leaving could not be confirmed. Retry Leave game to sign out.');
  await expect(page.getByRole('button', { name: 'Retry now', exact: true })).toHaveCount(0); await expect(page.getByRole('button', { name: 'Connect', exact: true })).toHaveCount(0);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'demo');
  // Intentional bounded absence window: verify no delayed writes/repeats after the observed cancellation or stop.
  const count = bootstraps; await page.waitForTimeout(600); expect(bootstraps).toBe(count);
  await page.getByRole('button', { name: 'Retry leave', exact: true }).click();
  await expect(page.getByLabel('Enter access key to join game', { exact: true })).toBeVisible(); await expect(page.locator('.command-bar')).toHaveCount(0);

  await page.getByRole('button', { name: 'Connect', exact: true }).click(); await ready(page); expect(attempts).toBe(2);
});

test('rejected sign-in stays inline and version mismatch offers reload', async ({ page }) => {
  let incompatible = false, attempts = 0;
  await page.route('**/api/bootstrap?*', route => route.fulfill({ status: incompatible ? 426 : 401, json: { anonymousAccess: false } }));
  await page.route('**/api/access', route => { attempts++; return route.fulfill({ status: 401 }); });
  await page.goto('/'); await expect(page.getByLabel('Enter access key to join game', { exact: true })).toBeVisible();
  await expect(page.getByRole('dialog', { name: appName, exact: true })).toBeVisible();
  await expect(page.getByRole('dialog').getByRole('heading')).toHaveCount(0);
  await expect(page.getByText('Operator access required', { exact: true })).toHaveCount(0);
  await expect(page.getByText('Ready', { exact: true })).toBeHidden();
  await page.getByLabel('Enter access key to join game', { exact: true }).fill('invalid-test-key');
  await page.getByRole('button', { name: 'Connect', exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('Access failed. Check the key and try again.');
  await expect(page.getByLabel('Enter access key to join game', { exact: true })).toHaveValue(''); expect(attempts).toBe(1);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'demo');
  incompatible = true; await page.reload();
  await expect(page.getByRole('heading', { name: 'Update required', exact: true })).toBeVisible();
  await expect(page.getByText('Client and server versions differ. Reload after updating.', { exact: true })).toHaveCount(1);
  await expect(page.getByRole('button', { name: 'Reload', exact: true })).toBeEnabled();
  await expect(page.getByRole('button', { name: 'Log out', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Retry now', exact: true })).toHaveCount(0);
});

test('lost authentication clears live identity and requires sign-in again', async ({ page }) => {
  let drop!: () => void, revoked = false;
  await page.route('**/api/bootstrap?*', route => revoked ? route.fulfill({ status: 401, json: { anonymousAccess: false } }) : route.continue());
  // transport-test: Exercise incompatible joins, disconnects and revoked access.
  await page.routeWebSocket('**/api/session?*', route => { const server = route.connectToServer(); drop = () => { revoked = true; server.close(); route.close(); }; });
  await page.goto('/'); await ready(page);
  drop();
  await expect(page.getByRole('heading', { name: 'Sign in again', exact: true })).toBeVisible();
  await expect(page.getByTestId('participant-role')).toHaveCount(0); await expect(page.getByTestId('selected-object')).toHaveCount(0);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'demo');
  await expect(page.getByLabel('Enter access key to join game', { exact: true })).toBeEditable();
  await page.getByLabel('Language', { exact: true }).selectOption('ja');
  await page.setViewportSize({ width: 360, height: 800 });
});

test('a second tab of a connected player says so and joins once the first one leaves', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const second = await page.context().newPage(); await second.goto('/');
  await expect(second.getByRole('heading', { name: 'Already connected elsewhere', exact: true })).toBeVisible();
  await expect(second.getByRole('alert')).toContainText('Each access key allows one connection at a time.');
  await expect(second.getByRole('button', { name: 'Retry now', exact: true })).toBeVisible();
  await second.getByLabel('Language', { exact: true }).selectOption('ja');
  await expect(second.getByRole('alert')).toContainText('同じアクセスキーで同時に接続できるのは1か所のみ。');
  await second.getByLabel('言語', { exact: true }).selectOption('en');
  await ready(page); await page.close();
  await ready(second); await expect(second.getByRole('dialog')).toHaveCount(0);
});

test('a refused player can log out and join as someone else', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const second = await page.context().newPage(); await second.goto('/');
  await expect(second.getByRole('heading', { name: 'Already connected elsewhere', exact: true })).toBeVisible();
  await expect(second.getByRole('button', { name: 'Leave game', exact: true })).toHaveCount(0);
  await second.getByRole('button', { name: 'Log out', exact: true }).click();
  await expect(second.getByLabel('Enter access key to join game', { exact: true })).toBeEditable();
  await expect(second.getByRole('alert')).toHaveCount(0);
  await expect(second.getByRole('button', { name: 'Log out', exact: true })).toHaveCount(0);
  await second.getByRole('button', { name: 'Connect', exact: true }).click();
  await ready(second); await expect(second.getByRole('dialog')).toHaveCount(0);
});

test('an unreachable game offers log out before the first join', async ({ page }) => {
  let down = true;
  await page.route('**/api/bootstrap?*', route => down ? route.fulfill({ status: 503 }) : route.continue());
  await page.route('**/api/leave', route => { down = false; return route.continue(); });
  await page.goto('/');
  await expect(page.getByText('Could not connect to the game server. Retrying automatically.', { exact: true })).toBeVisible({ timeout: 15_000 });
  const logOut = page.getByRole('button', { name: 'Log out', exact: true });
  await logOut.click();
  await expect(page.getByLabel('Enter access key to join game', { exact: true })).toBeEditable();
  await expect(logOut).toHaveCount(0);
});
