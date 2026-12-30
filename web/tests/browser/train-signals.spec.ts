// STRETCH-TRAIN-SIGNALS: the signals that hold a train. One train waits at a single-track signal for
// the train that has the track, one at a pass-monitor signal whose linked point is empty.
import { mkdirSync, readFileSync } from 'node:fs';
import { bundledCatalog } from '../helpers/prepared-content.ts';
import { compatibilityURL } from './transport-helpers.ts';
import { browserFixture } from './generated-fixtures.ts';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { sourcePixelCounts } from './pixel-helpers.ts';
import { panMapBy, projectMapPoint, renderedCamera, renderedTool, waitForMapDraw } from './map-picking.ts';
import { canonicalState as state, chooseCatalog, exposeMapPoint, openTask, ready, savedMixed, showTaskOptions, stepClock } from './browser-helpers.ts';

const words = (locale: string) => JSON.parse(readFileSync(`src/locales/${locale}/app.json`, 'utf8'));
const evidence = process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!;
const single = '{6631E528-7B3B-4839-91BB-A0676EFD812B}', monitor = '{39356D8C-87AB-479B-AD30-4F46892D6DFE}', point = '{6295C4D1-899D-4CB4-BCF6-BE9DFCA840BC}';
type P = { x: number; y: number; z: number };
const at = (x: number, y: number): P => ({ x, y, z: 2 });
// TrainSignalTests.Signal_browser_input_has_a_train_waiting_at_both_kinds_of_signal.
const waitingAt = at(46, 68), monitorAt = at(34, 74), underTrain = at(33, 74), ahead = at(40, 74);
const save = async (page: Page) => (await page.request.get('/api/saves/download')).body();
const ground = (p: P) => {
  const center = Math.trunc((128 - 1) / 2);
  return { x: 16 * (p.x - center + p.y) + 16, y: 8 * (-p.x + center + p.y) - 16 * p.z + 8 };
};
async function pick(page: Page, p: P, touch: boolean) {
  const target = ground(p), camera = await renderedCamera(page);
  const moved = await panMapBy(page, { x: (target.x - camera.x) * camera.zoom, y: (target.y - camera.y) * camera.zoom });
  const { point: shown } = await projectMapPoint(page, target, moved), clear = await exposeMapPoint(page, shown);
  if (touch) await page.touchscreen.tap(clear.x, clear.y); else await page.mouse.click(clear.x, clear.y);
}

for (const locale of ['en', 'ja'] as const) test.describe(locale, () => {
  const touch = locale === 'ja';
  test.use({ hasTouch: touch, viewport: touch ? { width: 390, height: 844 } : { width: 1280, height: 900 } });
  test(`${locale} signal cards, links, reserved track, peer and reopen`, async ({ page, browser, baseURL, sessions }) => {
    test.setTimeout(120_000);
    const text = words(locale), folder = `${evidence}/train-signals`; mkdirSync(folder, { recursive: true });
    await page.addInitScript(l => localStorage.setItem('freetrain-online.locale', l), locale);
    const upload = await page.request.post('/api/saves/upload?expectedWorldEpoch=' + (await state(page)).worldEpoch, { data: readFileSync(browserFixture('trainSignals')) });
    expect(upload.ok(), await upload.text()).toBe(true);
    const context = await browser.newContext({ baseURL }), peer = await context.newPage();
    try {
      expect((await peer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
      const watched = await sessions.observe(peer, 'peer'), live = () => watched.latest()!.mixed as any;
      await peer.goto('/'); await ready(peer); await page.goto('/'); await ready(page, locale);
      const { worldEpoch } = await state(page), mixed = await savedMixed(page) as any, canvas = page.locator('canvas.world-canvas'), card = page.getByTestId('signal-information');
      const name = (id: string) => mixed.fleet.trains.find((t: any) => t.id === id).name;
      const holder = mixed.routeReservations[0], waiting = mixed.fleet.trains[1];
      expect(mixed.routeReservations).toHaveLength(1); expect(waiting.state).toBe('stoppingatsignal');
      await assertExact(mixed.signalLinks, [{ signal: monitorAt, point: ahead }], 'mixed.signalLinks');

      // The Signals task shows every link and all reserved track.
      await openTask(page, 'signal', touch); await renderedTool(page, 'signal');
      await expect(canvas).toHaveAttribute('data-reserved-cells', String(holder.voxels.length));
      await expect(canvas).toHaveAttribute('data-signal-links', '34,74,2>40,74,2');
      await page.screenshot({ path: `${folder}/${locale}-task.png` });
      await page.keyboard.press('Escape'); await expect(canvas).not.toHaveAttribute('data-tool', 'signal'); await waitForMapDraw(page);
      await expect(canvas).toHaveAttribute('data-signal-links', '');

      // A free signal shows what fits behind it and the reserved track.
      const free = mixed.voxels.find((v: any) => v.traffic?.rail?.definition.contributionId === single && !v.traffic.car && !(v.position.x === waitingAt.x && v.position.y === waitingAt.y));
      await pick(page, free.position, touch);
      await expect(card).toHaveAttribute('data-rule', 'singletracksignal');
      await expect(page.getByTestId('railway-component')).toHaveText(text.signalSingleTrack);
      await expect(page.getByTestId('signal-state')).toHaveText(text.signalNoTrain); await expect(page.getByTestId('signal-cars')).toHaveText('6');
      await expect(canvas).toHaveAttribute('data-reserved-cells', String(holder.voxels.length));
      await page.screenshot({ path: `${folder}/${locale}-single.png` });
      // The same question for the signal under the waiting train.
      const status = await page.request.post(compatibilityURL('/api/railway/signal', ['terrain-content-1', 'mixed-railway-content-1']), { data: { expectedWorldEpoch: worldEpoch, signal: waitingAt } });
      expect(status.ok()).toBe(true); const answer = await status.json();
      await assertExact([answer.trainId, answer.waitingFor], [waiting.id, [holder.trainId]], 'signal status'); expect(name(holder.trainId)).not.toBe(name(waiting.id));

      // The empty point ahead names its signal.
      await pick(page, ahead, touch); await expect(card).toHaveAttribute('data-rule', 'monitoringpoint');
      await expect(page.getByTestId('signal-watchers')).toHaveText('1');
      await expect(canvas).toHaveAttribute('data-signal-links', '34,74,2>40,74,2');
      await page.screenshot({ path: `${folder}/${locale}-point.png` });

      // Linking starts at the signal; a cancelled draft changes nothing.
      const before = await save(page), count = page.getByTestId('signal-link-count'), confirm = page.getByRole('button', { name: text.confirmSignalLink, exact: true });
      await openTask(page, 'signal', touch); await showTaskOptions(page);
      await page.getByLabel(text.railAction, { exact: true }).selectOption('link'); await renderedTool(page, 'signal');
      await pick(page, underTrain, touch); await expect(page.getByTestId('signal-link-status')).toContainText(text.signalLinkPickSignal);
      await pick(page, monitorAt, touch); await expect(count).toContainText('1'); await expect(confirm).toBeDisabled();
      await pick(page, underTrain, touch); await expect(count).toContainText('2'); await expect(confirm).toBeEnabled();
      await expect(canvas).toHaveAttribute('data-signal-links', '34,74,2>40,74,2 34,74,2>33,74,2');
      await page.screenshot({ path: `${folder}/${locale}-link.png` });
      await page.keyboard.press('Escape'); await expect(count).toHaveCount(0);
      await expect(canvas).toHaveAttribute('data-signal-links', '34,74,2>40,74,2'); await assertExact(await save(page), before, 'save after cancel');

      // Watching the point under the waiting train's own second car lets it go.
      await pick(page, monitorAt, touch); await pick(page, underTrain, touch); await pick(page, ahead, touch); await expect(count).toContainText('1');
      await expect(confirm).toBeInViewport(); await confirm.click(); await expect(count).toHaveCount(0);
      await expect.poll(() => live().signalLinks[0].point.x).toBe(underTrain.x);
      await assertExact(live().signalLinks, [{ signal: monitorAt, point: underTrain }], 'peer links');
      await stepClock(page);
      await expect.poll(() => live().fleet.trains[2].state).toBe('moving');
      await assertExact((await savedMixed(page) as any).fleet.trains[1].state, 'stoppingatsignal', 'the other train still waits');

      // The points, without the train, can be inspected again and the save reopens exactly.
      const bytes = await save(page), epoch = (await state(page)).worldEpoch;
      expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + epoch, { data: bytes })).ok()).toBe(true);
      await ready(page, locale); await assertExact(await save(page), bytes, 'reopened save');
    } finally { await context.close(); }
  });
});

test('the new signal types are placed from the catalog with their own pictures', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const s = await state(page), preview = await page.request.post('/api/worlds/empty/preview', { data: { name: 'Signal types', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, epoch: s.worldEpoch, revision: s.revision } });
  const c = await preview.json(); expect((await page.request.post('/api/worlds/empty/commit', { data: { id: c.id, requestHash: c.requestHash, candidateHash: c.candidateHash, epoch: s.worldEpoch, revision: s.revision } })).ok()).toBe(true);
  await ready(page); await openTask(page, 'signal'); const catalog = bundledCatalog();
  for (const [n, type] of [single, monitor, point].entries()) {
    await chooseCatalog(page, type, { direction: 2, art: true }); await showTaskOptions(page);
    for (const [label, value] of [['Start X', 26 + 2 * n], ['Start Y', 27], ['Track level', 1]] as const) await page.getByLabel(label, { exact: true }).fill(String(value));
    await page.getByRole('button', { name: 'Preview route', exact: true }).click();
    await page.getByRole('button', { name: 'Confirm signal change', exact: true }).click();
    await expect.poll(async () => (await state(page)).mixed?.voxels.length ?? 0).toBe(n + 1);
    const voxel = (await state(page)).mixed.voxels.find((v: any) => v.position.x === 26 + 2 * n);
    expect(voxel.traffic.rail.definition.contributionId).toBe(type); expect(voxel.traffic.rail.direction).toBe(2);
    await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-presentation', 'ready');
    expect((await sourcePixelCounts(page, catalog, [voxel], 'signal'))[0]).toBeGreaterThan(3);
  }
  mkdirSync(`${evidence}/train-signals`, { recursive: true }); await page.screenshot({ path: `${evidence}/train-signals/types.png` });
});
