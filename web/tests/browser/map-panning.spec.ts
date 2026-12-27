import { localManual,openMenu,ready } from './browser-helpers.ts';
import { expect,test } from './fixtures.ts';
import { renderedCamera,waitForMapDraw } from './map-picking.ts';

test('owner and observer inspect drags survive running world updates', async ({ page, browser }) => {
  test.setTimeout(60000);
  await page.goto('/'); await ready(page);
  await page.getByRole('button', { name: 'Run', exact: false }).click();
  const observer = await browser.newContext();
  try {
    const watcher = await observer.newPage();
    await watcher.request.post('/api/access', { data: { secret: 'observer-test' } });
    await watcher.goto('/'); await ready(watcher);
    await expect(watcher.getByTestId('participant-role')).toHaveText('Observer');
    for (const [role, target] of [['owner', page], ['observer', watcher]] as const) {
      const canvas = target.locator('canvas.world-canvas'), box = (await canvas.boundingBox())!;
      for (const button of ['left', 'middle'] as const) {
        await test.step(`${role}: ${button} drag`, async () => {
          const initial = await canvas.getAttribute('data-camera');
          await target.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
          await target.mouse.down({ button });
          await target.mouse.move(box.x + box.width / 2 + 30, box.y + box.height / 2 + 10);
          await expect(canvas).not.toHaveAttribute('data-camera', initial!);
          // Keep the button held across at least one authoritative update.
          const tick = await target.getByTestId('game-time').textContent();
          await expect(target.getByTestId('game-time')).not.toHaveText(tick!);
          const before = await canvas.getAttribute('data-camera');
          await target.mouse.move(box.x + box.width / 2 + 90, box.y + box.height / 2 + 30);
          await target.mouse.up({ button });
          await expect.poll(() => canvas.getAttribute('data-camera')).not.toBe(before);
          await expect(target.getByRole('button', { name: 'Inspect', exact: true })).toHaveAttribute('aria-pressed', 'true');
        });
      }
    }
  } finally {
    await page.getByRole('button', { name: 'Pause', exact: false }).click();
    await expect(page.getByTestId('clock-state')).toHaveText('Paused');
    await observer.close();
  }
});

test('trackpad pans, wheel and keyboard zoom, and tool shortcuts select without toggling', { tag: '@smoke' }, async ({ page }) => {
  await page.goto('/'); await ready(page);
  const canvas = page.locator('canvas.world-canvas');
  await canvas.focus();
  const initialCamera = await canvas.getAttribute('data-camera');
  const initialZoom = await canvas.getAttribute('data-zoom');
  await canvas.dispatchEvent('wheel', { deltaX: 24, deltaY: 12, deltaMode: 0 });
  await expect(canvas).not.toHaveAttribute('data-camera', initialCamera!);
  await expect(canvas).toHaveAttribute('data-zoom', initialZoom!);
  await canvas.dispatchEvent('wheel', { deltaY: -3, deltaMode: 1 });
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBeGreaterThan(Number(initialZoom));
  await canvas.dispatchEvent('wheel', { deltaY: 3, deltaMode: 1 });
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBeCloseTo(Number(initialZoom));
  await page.keyboard.press('+');
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBeCloseTo(Number(initialZoom) + .25);
  await page.keyboard.press('=');
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBeCloseTo(Number(initialZoom) + .5);
  await canvas.dispatchEvent('keydown', { key: '+', repeat: true });
  await page.keyboard.press('-');
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBeCloseTo(Number(initialZoom) + .25);
  await page.keyboard.press('-');
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBeCloseTo(Number(initialZoom));
  for (let i = 0; i < 20; i++) await page.keyboard.press('+');
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBe(4);
  for (let i = 0; i < 20; i++) await page.keyboard.press('-');
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom'))).toBe(.5);
  for (const [key, label] of [['t', 'Track'], ['t', 'Track'], ['r', 'Remove'], ['i', 'Inspect']]) {
    await page.keyboard.press(key);
    await expect(page.getByRole('button', { name: label, exact: true })).toHaveAttribute('aria-pressed', 'true');
  }
  await canvas.dispatchEvent('keydown', { key: 't', ctrlKey: true });
  await expect(page.getByRole('button', { name: 'Inspect', exact: true })).toHaveAttribute('aria-pressed', 'true');
  await localManual(page);
  await openMenu(page, 'help');
  await page.locator('#game-menu [data-menu-source~="menuItem_onlineHelp"]').click();
  await expect(page.locator('iframe[title="Manual"]')).toHaveAttribute('src', /\/en\/interface\.html$/);
  const controls = page.frameLocator('iframe[title="Manual"]').locator('main');
  await expect(controls).toContainText('scroll with two fingers on a trackpad');
  await expect(controls).toContainText('I Inspect');
  await expect(controls).not.toContainText('Diagnostics');
  await expect(controls).not.toContainText('Network');
});

test('middle and Space pan never pick or target, including Space released before pointer-up', async ({ page }) => {
  await page.goto('/'); await ready(page);
  if (await page.getByTestId('clock-state').textContent() === 'Running') await page.getByRole('button', { name: 'Pause', exact: false }).click();
  const canvas = page.locator('canvas.world-canvas'), box = (await canvas.boundingBox())!;
  const p = { x: box.x + box.width / 2, y: box.y + box.height / 2 };
  await page.getByRole('button', { name: 'Track', exact: true }).click();
  const camera = await canvas.getAttribute('data-camera');
  await page.mouse.move(p.x, p.y); await page.mouse.down({ button: 'middle' }); await page.mouse.move(p.x + 60, p.y + 20); await page.mouse.up({ button: 'middle' });
  await expect(canvas).not.toHaveAttribute('data-camera', camera!);
  await canvas.focus(); await page.keyboard.down('Space'); await page.mouse.down(); await page.keyboard.up('Space'); await page.mouse.up();
  await page.keyboard.down('Space'); await page.mouse.down(); await page.mouse.move(p.x + 100, p.y + 50); await page.keyboard.up('Space'); await page.mouse.up();
  await expect(page.getByRole('button', { name: 'Track', exact: true })).toHaveAttribute('aria-pressed', 'true');
  await canvas.focus(); await page.keyboard.press('Escape');
  await expect(page.getByRole('button', { name: 'Inspect', exact: true })).toHaveAttribute('aria-pressed', 'true');
});

test('two fingers pinch-zoom the map in any tool without clicking, then one finger pans on', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ baseURL, viewport: { width: 430, height: 860 }, isMobile: true, hasTouch: true });
  try {
    const page = await context.newPage(); await page.goto('/'); await ready(page);
    const canvas = page.locator('canvas.world-canvas'), box = (await canvas.boundingBox())!;
    const state = () => renderedCamera(page);
    const cdp = await context.newCDPSession(page), x = box.x + box.width / 2, y = box.y + 130;
    // The narrow Track sheet covers the middle of the map, so pinch above it.
    const above = box.y + box.height / 2 - y, anchor = (c: { y: number; zoom: number }) => c.y - above / c.zoom;
    const touch = (type: 'touchStart' | 'touchMove' | 'touchEnd', ...points: [id: number, x: number, y: number][]) =>
      cdp.send('Input.dispatchTouchEvent', { type, touchPoints: points.map(([id, x, y]) => ({ id, x, y })) });
    for (const tool of ['Track', 'Inspect']) {
      await page.getByRole('button', { name: tool, exact: true }).click();
      // Opening Track on a narrow screen shifts the map clear of its sheet; start from that drawn camera.
      await waitForMapDraw(page);
      const start = await state(), picked = page.locator('.tool-card input[type=number]');
      const targets = await picked.evaluateAll(all => all.map(e => (e as HTMLInputElement).value));
      await touch('touchStart', [0, x - 40, y]);
      await touch('touchStart', [0, x - 40, y], [1, x + 40, y]);
      await touch('touchMove', [0, x - 60, y], [1, x + 60, y]);
      await expect.poll(async () => (await state()).zoom).toBeCloseTo(start.zoom * 1.5);
      const zoomed = await state();
      expect(zoomed.x).toBeCloseTo(start.x, 1); expect(anchor(zoomed)).toBeCloseTo(anchor(start), 1);
      // Lift the second finger (CDP ends the listed points): the first still pans, at the same zoom.
      await touch('touchEnd', [1, x + 60, y]);
      await touch('touchMove', [0, x - 60, y - 60]);
      await expect.poll(async () => (await state()).y).toBeCloseTo(zoomed.y + 60 / zoomed.zoom, 1);
      expect((await state()).zoom).toBe(zoomed.zoom);
      await touch('touchEnd');
      // Pinch back without a pan. Neither release may pick or target anything.
      await touch('touchStart', [0, x - 60, y], [1, x + 60, y]);
      await touch('touchMove', [0, x - 40, y], [1, x + 40, y]);
      await expect.poll(async () => (await state()).zoom).toBeCloseTo(start.zoom);
      await touch('touchEnd');
      expect(await picked.evaluateAll(all => all.map(e => (e as HTMLInputElement).value))).toEqual(targets);
      await expect(page.getByRole('button', { name: tool, exact: true })).toHaveAttribute('aria-pressed', 'true');
      expect(await page.evaluate(() => window.visualViewport!.scale)).toBe(1);
    }
  } finally { await context.close(); }
});

test('Safari trackpad gesture events zoom the map around the pointer', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const canvas = page.locator('canvas.world-canvas'), zoom = async () => Number(await canvas.getAttribute('data-zoom')), before = await zoom();
  const prevented = await canvas.evaluate(el => {
    const r = el.getBoundingClientRect();
    return ([['gesturestart', 1], ['gesturechange', 1.2], ['gesturechange', 1.5], ['gestureend', 1.5]] as const).map(([type, scale]) =>
      !el.dispatchEvent(Object.assign(new MouseEvent(type, { bubbles: true, cancelable: true, clientX: r.x + 100, clientY: r.y + 100 }), { scale })));
  });
  expect(prevented).toEqual([true, true, true, false]);
  await expect.poll(zoom).toBeCloseTo(before * 1.5);
});
