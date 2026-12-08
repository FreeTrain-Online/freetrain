import { assertExact } from './assertions.ts';
import { bootstrap,clickTile,closePanel,openPanel,ready,selectStation,selectTrain } from './browser-helpers.ts';
import { expect,test,type Page } from './fixtures.ts';
import { percentiles } from './publication-statistics.ts';

const step = (page: Page) => page.getByRole('button', { name: 'Single step', exact: false });

test('real game runs, steps, renames Japanese station and recovers on refresh', { tag: '@smoke' }, async ({ page }) => {
  const errors: string[] = []; page.on('pageerror', error => errors.push(error.message));
  await page.goto('/'); await ready(page);
  await selectTrain(page);
  const initial = await page.getByTestId('tick').textContent();
  const initialPosition = await page.getByTestId('train-position').textContent();
  await step(page).click();
  await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  await expect(page.getByTestId('tick')).not.toHaveText(initial!);
  await page.getByRole('button', { name: 'Run', exact: false }).click();
  await expect(page.getByTestId('clock-state')).toHaveText('Running');
  await expect(page.getByTestId('train-position')).not.toHaveText(initialPosition!);
  await page.getByRole('button', { name: 'Pause', exact: false }).click();
  await expect(page.getByTestId('clock-state')).toHaveText('Paused');
  await selectStation(page);
  await page.getByLabel('Station name', { exact: true }).fill('新宿駅');
  await page.getByRole('button', { name: 'Apply name', exact: true }).click();
  await expect(page.getByTestId('confirmed-name')).toHaveText('新宿駅');
  const tick = await page.getByTestId('tick').textContent();
  await openPanel(page, 'session');
  await page.getByRole('button', { name: 'Reconnect', exact: true }).click();
  await ready(page); await expect(page.getByTestId('tick')).toHaveText(tick!);
  await selectStation(page);
  await expect(page.getByTestId('confirmed-name')).toHaveText('新宿駅');
  await openPanel(page, 'settings');
  await page.getByLabel('Language').selectOption('ja');
  await expect(page.getByRole('heading', { name: '設定', exact: true })).toBeVisible();

  await page.reload();
  await expect(page.getByTestId('connection')).toHaveText('ゲームに接続済み');
  await selectStation(page);
  await expect(page.getByLabel('駅名', { exact: true })).toHaveValue('新宿駅');
  await openPanel(page, 'settings', 'ja');
  await page.getByLabel('言語').selectOption('en');

  expect(errors).toEqual([]);
});

test('delayed real result preserves drafts, composition, focus and catalog scroll', async ({ page }) => {
  const timers: ReturnType<typeof setTimeout>[] = [];
 // transport-test: Inject receipt/connection faults and measure update traffic.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer();
    server.onMessage(message => {
      const data = JSON.parse(String(message));
      if (data.type === 'delta' || data.type === 'accepted') timers.push(setTimeout(() => route.send(message), 700));
      else route.send(message);
    });
  });
  try {
    await page.goto('/'); await ready(page);
    const before = await page.getByTestId('tick').textContent();
    await openPanel(page, 'catalog');
    const catalog = page.getByRole('list', { name: 'Building catalog' });
    await expect(catalog.getByRole('button')).toHaveCount(5);
    await catalog.getByRole('button').last().focus(); await page.keyboard.press('Enter');
    const scroll = await catalog.evaluate(el => el.scrollTop);
    await step(page).click();
    await expect(page.getByTestId('tick')).not.toHaveText(before!);
    expect(await catalog.evaluate(el => el.scrollTop)).toBe(scroll);
    await selectStation(page);
    const renameTick = await page.getByTestId('tick').textContent();
    await step(page).click();
    await expect(page.getByRole('status')).toHaveText('Waiting for server confirmation…');
    await expect(page.getByTestId('tick')).toHaveText(renameTick!);
    const draft = page.getByLabel('Station name', { exact: true }); await draft.fill('東京駅'); await draft.focus();
    await draft.evaluate((el: HTMLInputElement) => { el.setSelectionRange(1, 2); el.dispatchEvent(new CompositionEvent('compositionstart', { bubbles: true })); });
    const prevented = await draft.evaluate(el => !el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', isComposing: true, bubbles: true, cancelable: true })));
    expect(prevented).toBe(true);
    await expect(page.getByTestId('tick')).not.toHaveText(before!);
    await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
    await expect(draft).toBeFocused(); await expect(draft).toHaveValue('東京駅');
    expect(await draft.evaluate((el: HTMLInputElement) => [el.selectionStart, el.selectionEnd])).toEqual([1, 2]);
    await expect(page.getByRole('button', { name: 'Apply name', exact: true })).toBeDisabled();
    await draft.dispatchEvent('compositionend');
    await page.keyboard.press('Enter'); await expect(page.getByTestId('confirmed-name')).toHaveText('東京駅');
  } finally { for (const timer of timers) clearTimeout(timer); }
});

test('lost acknowledgement retries same request once and a missing delta base resyncs', async ({ page }) => {
  let dropped = false; let resynced = false; let corrupted = false;
  const ids: string[] = [];
 // transport-test: Inject receipt/connection faults and measure update traffic.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer();
    route.onMessage(message => {
      const data = JSON.parse(String(message));
      if (data.type === 'command') ids.push(data.requestId);
      if (data.type === 'resync') resynced = true;
      server.send(message);
    });
    server.onMessage(message => {
      const data = JSON.parse(String(message));
      if (data.type === 'accepted' && !dropped) { dropped = true; return; }
      if (data.type === 'delta' && !corrupted) { corrupted = true; route.send(JSON.stringify({ ...data, baseRevision: '9223372036854775807' })); return; }
      route.send(message);
    });
  });
  await page.goto('/'); await ready(page);
  const before = BigInt((await page.getByTestId('tick').textContent())!.replaceAll(',', ''));
  await step(page).click();
  await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted', { timeout: 7000 });
  expect(dropped && corrupted && resynced).toBe(true);
  expect(ids).toHaveLength(2); expect(ids[0]).toBe(ids[1]);
  await expect(page.getByTestId('tick')).toHaveText(new Intl.NumberFormat('en').format(before + 1n));
});

test('dropped connection recovers confirmed state and reports ambiguous command without replay', async ({ page }) => {
  let dropped = false; let commandCount = 0;
 // transport-test: Inject receipt/connection faults and measure update traffic.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer();
    route.onMessage(message => { if (JSON.parse(String(message)).type === 'command') commandCount++; server.send(message); });
    server.onMessage(message => {
      if (JSON.parse(String(message)).type === 'accepted' && !dropped) {
        dropped = true; server.close(); route.close(); return;
      }
      route.send(message);
    });
  });
  await page.goto('/'); await ready(page);
  const before = BigInt((await page.getByTestId('tick').textContent())!.replaceAll(',', ''));
  await step(page).click();
  await expect(page.getByRole('status')).toContainText('unresolved');
  await ready(page);
  await expect(page.getByTestId('tick')).toHaveText(new Intl.NumberFormat('en').format(before + 1n));
  expect(commandCount).toBe(1);
});

test('second tab sharing one participant waits until its first socket disconnects', async ({ page, context }) => {
  await page.goto('/'); await ready(page);
  const competing = await context.newPage(); await competing.goto('/');
  await expect(competing.getByTestId('connection')).not.toHaveText('Connected to game');
  await expect(competing.getByRole('dialog')).toBeVisible();
  await expect(step(competing)).toHaveCount(0);
  await page.close();
  await ready(competing); await expect(step(competing)).toBeEnabled();
});

test('real stale station edit is rejected without losing the Japanese draft', async ({ page }) => {
  let stale = true;
 // transport-test: Inject receipt/connection faults and measure update traffic.
  await page.routeWebSocket('**/api/session?*', route => {
    const server = route.connectToServer();
    route.onMessage(message => {
      const data = JSON.parse(String(message));
      if (stale && data.type === 'command' && data.payload.kind === 'renameStation') {
        stale = false; data.payload.expectedRevision = '9223372036854775807'; server.send(JSON.stringify(data));
      } else server.send(message);
    });
  });
  await page.goto('/'); await ready(page);
  await selectStation(page);
  const confirmed = await page.getByTestId('confirmed-name').textContent();
  const draft = page.getByLabel('Station name', { exact: true }); await draft.fill('下書きの駅');
  await page.getByRole('button', { name: 'Apply name', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('The item changed');
  await expect(page.getByTestId('confirmed-name')).toHaveText(confirmed!);
  await expect(draft).toHaveValue('下書きの駅');
  await page.getByRole('button', { name: 'Apply name', exact: true }).click();
  await expect(page.getByTestId('confirmed-name')).toHaveText('下書きの駅');
});

test('measure live running publication rate and JSON payload volume',{tag:'@performance'}, async ({ page, browser }, testInfo) => {
  const frames: { at: number; bytes: number }[] = []; let sampling = false;
  page.on('websocket', socket => socket.on('framereceived', frame => {
    const text = String(frame.payload);
    if (sampling && JSON.parse(text).type === 'delta') frames.push({ at: performance.now(), bytes: new TextEncoder().encode(text).length });
  }));
  await page.goto('/'); await ready(page);
  await page.getByRole('button', { name: 'Run', exact: false }).click();
  await expect(page.getByTestId('clock-state')).toHaveText('Running');
  const start = performance.now(); sampling = true;
  await page.waitForTimeout(2000); // Defined measurement interval, not a synchronization delay.
  sampling = false; const durationMs = performance.now() - start;
  await page.getByRole('button', { name: 'Pause', exact: false }).click();
  await expect(page.getByTestId('clock-state')).toHaveText('Paused');
  expect(frames.length).toBeGreaterThanOrEqual(8);
  const intervalMs = percentiles(frames.slice(1).map((frame, index) => frame.at - frames[index].at));
  const measurement = { browser: browser.version(), durationMs, deltas: frames.length,
    publicationsPerSecond: frames.length * 1000 / durationMs,
    jsonBytes: frames.reduce((n, frame) => n + frame.bytes, 0),
    jsonBytesPerSecond: frames.reduce((n, frame) => n + frame.bytes, 0) * 1000 / durationMs,
    p95IntervalMs: intervalMs.p95, intervalMs,
    scope: '64x64 reference scene; loopback HTTP/WS through Vite release preview; payload bytes exclude transport overhead; not a capacity benchmark',
  };
  const body = JSON.stringify(measurement, null, 2);
  await testInfo.attach('network-publication-measurement', { body, contentType: 'application/json' });
  const { writeFile } = await import('node:fs/promises');
  const { resolve } = await import('node:path');
  await writeFile(resolve(process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!, 'network-publication-measurement.json'), body + '\n');
});

test('selected inspectors, clock and explicit rail confirm/cancel remain playable', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.goto('/'); await ready(page);
  if (await page.getByTestId('clock-state').textContent() === 'Running') await page.getByRole('button', { name: 'Ⅱ Pause', exact: true }).click();
  await selectTrain(page); await expect(page.getByTestId('train-position')).toBeVisible();

  await selectStation(page); const old = (await bootstrap(page)).stations[0].name;
  await page.getByLabel('Station name', { exact: true }).fill('UX1 検証駅'); await page.getByRole('button', { name: 'Apply name', exact: true }).click();
  await expect(page.getByTestId('confirmed-name')).toHaveText('UX1 検証駅');
  await page.getByLabel('Station name', { exact: true }).fill(old); await page.getByRole('button', { name: 'Apply name', exact: true }).click();
  await expect(page.getByTestId('confirmed-name')).toHaveText(old); await closePanel(page);
  await page.getByRole('button', { name: 'Run', exact: false }).click(); await expect(page.getByTestId('clock-state')).toHaveText('Running');
  await page.getByRole('button', { name: 'Build track', exact: true }).click(); await expect(page.getByTestId('clock-state')).toHaveText('Running');
  await page.getByRole('button', { name: 'Pause', exact: false }).click(); await expect(page.getByTestId('clock-state')).toHaveText('Paused');
  const before = await bootstrap(page);
  await clickTile(page, { x: 37, y: 16, z: 1 }); await expect(page.getByTestId('preview-position')).toHaveText('37, 16, 1');

  await page.getByRole('button', { name: 'Cancel preview', exact: true }).click();
  await assertExact(await bootstrap(page),before,"await bootstrap(page)");
  await clickTile(page, { x: 37, y: 16, z: 1 });
  await page.getByRole('button', { name: 'Confirm track change', exact: true }).dblclick(); await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
  await expect(page.getByRole('button', { name: 'Confirm track change', exact: true })).toBeDisabled();
  expect(BigInt(before.cash) - BigInt((await bootstrap(page)).cash)).toBe(before.tracks.find((track:any)=>track.position.x===36&&track.position.y===16&&track.position.z===1)?.shape==='buffer'?200n:100n);
  await page.getByRole('button', { name: 'Remove', exact: true }).click(); await clickTile(page, { x: 37, y: 16, z: 1 });
  await page.getByRole('button', { name: 'Confirm track change', exact: true }).click(); await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
});
