// P9-17: one paused world exercises the workflow boundaries with three real roles.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState, closePanel, openPanel, ready, setGameSpeed, setSoundEffects } from './browser-helpers.ts';

const en = JSON.parse(readFileSync('src/locales/en/app.json', 'utf8'));
const ja = JSON.parse(readFileSync('src/locales/ja/app.json', 'utf8'));
const fixture = readFileSync('tests/fixtures/fleet-information-v14.json');
const save = async (page: Page) => (await page.request.get('/api/saves/download')).body();
const preference = (page: Page, key: string) => page.evaluate(k => localStorage.getItem(k), key);

test('P9-17 EN/JA Owner, Operator and Observer retain local workflows across replacement, rejoin and restart', async ({ page, browser, baseURL, worldServer, sessions }) => {
  test.setTimeout(180_000);
  const errors: string[] = [];
  const contexts = await Promise.all(['operator-test', 'observer-test'].map(async secret => {
    const context = await browser.newContext({ baseURL, viewport: { width: 430, height: 860 }, isMobile: true, hasTouch: true });
    await context.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja'));
    const peer = await context.newPage();
    expect((await peer.request.post('/api/access', { data: { secret } })).ok()).toBe(true);
    return { context, peer, secret };
  }));
  const [operator, observer] = contexts;
  for (const p of [page, operator.peer, observer.peer]) p.on('pageerror', e => errors.push(String(e)));
  const ownerSession = await sessions.observe(page, 'owner');
  try {
    await page.goto('/'); await ready(page);
    await sessions.replaceSave(ownerSession, fixture, 'P9-17 moving fleet world');
    const operatorSession = await sessions.observe(operator.peer, 'operator');
    const observerSession = await sessions.observe(observer.peer, 'observer');
    for (const { peer } of contexts) { await peer.goto('/'); await ready(peer, 'ja'); }
    const initial = await sessions.checkpoint(ownerSession, 'three peers joined');
    expect(initial.paused).toBe(true);
    await expect(page.getByTestId('participant-role')).toHaveText('Owner');
    await expect(operator.peer.getByTestId('participant-role')).toHaveText(ja.operator);
    await expect(observer.peer.getByTestId('participant-role')).toHaveText(ja.observer);

    // The Owner's speed is shared, but presentation and sound choices belong to each browser.
    await setGameSpeed(page, 2);
    await expect(operator.peer.locator('.game-speed')).toHaveAttribute('data-rate', '2');
    await expect(observer.peer.locator('.game-speed')).toHaveAttribute('data-rate', '2');
    await operator.peer.locator('.clock-toggle').tap();
    await expect.poll(async () => (await canonicalState(page)).paused).toBe(true);
    const pausedSave = await save(page);
    await expect(operator.peer.locator('.game-speed')).toBeEnabled();
    await expect(observer.peer.locator('.game-speed')).toBeDisabled();
    await openPanel(page, 'view');
    await page.getByLabel(en.dayNight, { exact: true }).selectOption('alwaysDay');
    await page.getByLabel(en.season, { exact: true }).selectOption('summer');
    await page.getByLabel(en.trainNamesVisible, { exact: true }).check();
    await closePanel(page);
    await openPanel(observer.peer, 'view', 'ja');
    await observer.peer.getByLabel(ja.dayNight, { exact: true }).selectOption('alwaysNight');
    await observer.peer.getByLabel(ja.season, { exact: true }).selectOption('winter');
    await closePanel(observer.peer);
    await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'summer/day');
    await expect(observer.peer.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'winter/night');
    await setSoundEffects(operator.peer, true);
    await expect.poll(() => preference(operator.peer, 'freetrain-online.sound.v1')).toBe('{"effects":true,"volume":1}');
    expect(await preference(page, 'freetrain-online.sound.v1')).toBe('{"effects":false,"volume":1}');
    await openPanel(page, 'settings');
    await page.getByLabel(en.messageStyle, { exact: true }).selectOption('box');
    await page.getByLabel(en.language, { exact: true }).selectOption('ja');
    await expect(page.getByLabel(ja.messageStyle, { exact: true })).toHaveValue('box');
    await page.getByLabel(ja.language, { exact: true }).selectOption('en');
    await expect(page.getByLabel(en.messageStyle, { exact: true })).toHaveValue('box');
    await closePanel(page);

    // Browsing a train and catalog does not book a world edit. A local color draft is
    // discarded when the world identity changes; the browser preferences remain.
    await openPanel(page, 'trains');
    await page.locator('.train-information').getByLabel(en.trainSelect, { exact: true }).selectOption('17');
    await page.locator('.train-information').getByRole('button', { name: en.trainFollow, exact: true }).click();
    await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-following-train', '17');
    await openPanel(observer.peer, 'catalog', 'ja');
    await expect(observer.peer.locator('#building-catalog')).toBeVisible();
    await closePanel(observer.peer);
    await openPanel(page, 'settings');
    const draft = page.locator('.train-color-controls').getByLabel(en.trainColorBody, { exact: true });
    const originalColor = await draft.inputValue();
    await draft.fill('#a1b2c3');
    await assertExact(await save(page), pausedSave, 'local workflow does not change the save');
    await sessions.replaceSave(ownerSession, pausedSave, 'P9-17 replacement fences draft');
    await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-following-train', '');
    await openPanel(page, 'settings');
    await expect(page.locator('.train-color-controls').getByLabel(en.trainColorBody, { exact: true })).toHaveValue(originalColor);
    await closePanel(page);
    await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'summer/day');
    await expect(observer.peer.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'winter/night');
    await expect(page.locator('.game-speed')).toHaveAttribute('data-rate', '1');

    // Cold rejoin and managed checkpoint restart preserve the same world and each
    // browser's preferences, while the shared rate returns to its default.
    await operatorSession.rejoin(() => operator.peer.reload()); await ready(operator.peer, 'ja');
    await sessions.checkpoint(ownerSession, 'operator cold rejoin');
    await sessions.restartCheckpoint(worldServer, [
      { session: ownerSession }, { session: operatorSession, secret: operator.secret },
      { session: observerSession, secret: observer.secret },
    ], 'P9-17 checkpoint restart');
    for (const { peer } of contexts) await ready(peer, 'ja');
    await assertExact(await save(page), pausedSave, 'checkpoint restart keeps world state');
    await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'summer/day');
    await expect(observer.peer.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'winter/night');
    await openPanel(page, 'view'); await expect(page.getByLabel(en.trainNamesVisible, { exact: true })).toBeChecked(); await closePanel(page);
    await openPanel(page, 'settings'); await expect(page.getByLabel(en.messageStyle, { exact: true })).toHaveValue('box'); await closePanel(page);
    expect(await preference(operator.peer, 'freetrain-online.sound.v1')).toBe('{"effects":true,"volume":1}');
    expect(errors).toEqual([]);
  } finally { await Promise.all(contexts.map(({ context }) => context.close())); }
});

test('P9-17 reconnect backoff keeps a local view choice and the shared paused world', async ({ page }) => {
  test.setTimeout(60_000);
  let drop: (() => void) | undefined, failures = 0;
  const attempts: number[] = [];
  await page.route('**/api/bootstrap?*', route => {
    if (failures > 0) { failures--; attempts.push(performance.now()); return route.fulfill({ status: 503 }); }
    if (drop) attempts.push(performance.now());
    return route.continue();
  });
  // transport-test: Interrupt the session and fail two discovery attempts to
  // exercise the real retry scheduler before the same-world socket rejoins.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer();
    drop = () => { failures = 2; server.close(); route.close(); };
  });
  await page.goto('/'); await ready(page);
  await openPanel(page, 'view');
  await page.getByLabel(en.dayNight, { exact: true }).selectOption('alwaysNight');
  await closePanel(page);
  const before = await canonicalState(page);
  drop!();
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'demo');
  await ready(page);
  expect(attempts.length).toBeGreaterThanOrEqual(3);
  expect(attempts[1] - attempts[0]).toBeGreaterThanOrEqual(200);
  expect(attempts[2] - attempts[1]).toBeGreaterThanOrEqual(400);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-terrain-variant', 'spring/night');
  const after = await canonicalState(page);
  expect([after.worldEpoch, after.tick, after.paused]).toEqual([before.worldEpoch, before.tick, before.paused]);
});
