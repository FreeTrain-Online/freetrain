import { bundledCatalog } from '../helpers/prepared-content.ts';
import { readFileSync } from 'node:fs';
import type { Position, RailwayPreview, Snapshot } from '../../src/generated/contracts.ts';
import { assertSaveBytes } from './assertions.ts';
import { closePanel, exposeMapPoint, openPanel, ready, savedMixed, chooseTrainLength } from './browser-helpers.ts';
import { test, expect, type Page } from './fixtures.ts';
import { projectMapPoint, renderedTool, waitForMapDraw } from './map-picking.ts';
import { renderingHarness } from './rendering-harnesses.ts';

const strings = (locale: string) => JSON.parse(readFileSync(`src/locales/${locale}/app.json`, 'utf8')) as Record<string, string>;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const field = (page: Page, name: string) => page.getByLabel(name, { exact: true });
const canvas = (page: Page) => page.locator('canvas.world-canvas');
const save = async (page: Page) => (await page.request.get('/api/saves/download')).body();
const crossingId = '{F4380415-A2F2-41d8-8FCD-ED25A470A84D}';
const dimensions = { h: 40, v: 48, z: 6 }, centerX = Math.floor((dimensions.v - 1) / 2);
const at = (x: number, y: number): Position => ({ x, y, z: 2 });
const same = (a: Position, b: Position) => a.x === b.x && a.y === b.y && a.z === b.z;
const voxel = (state: Snapshot, p: Position) => state.mixed!.voxels.find(v => same(v.position, p))!;
const worldPoint = (p: Position, [x, y]: readonly [number, number]) =>
  ({ x: 16 * (p.x + p.y - centerX) + x + .5, y: 8 * (p.y - p.x + centerX) - 16 * p.z + y + .5 });

async function quote(page: Page, t: Record<string, string>, road: boolean, from: Position, to: Position, remove = false) {
  const tool = button(page, t[road ? 'roadTask' : 'trackTask']);
  if (await tool.getAttribute('aria-pressed') !== 'true') await tool.click();
  await field(page, t[road ? 'roadAction' : 'railAction']).selectOption(remove ? 'remove' : 'lay');
  for (const [label, value] of [[t.railFromX, from.x], [t.railFromY, from.y], [t.railToX, to.x],
    [t.railToY, to.y], [t[road ? 'roadLevel' : 'buildLevel'], from.z]] as const)
    await field(page, label).fill(String(value));
  const [response] = await Promise.all([
    page.waitForResponse(r => r.url().includes('/api/railway/preview'), { timeout: 15_000 }),
    button(page, t.railCheck).click(),
  ]);
  const preview = await response.json() as RailwayPreview;
  expect(preview.query).toMatchObject({ from, to, action: remove ? 'remove' : 'lay' });
  return preview;
}

async function mapPixel(page: Page, world: { x: number; y: number }) {
  return await canvas(page).evaluate((node, p) => {
    const el = node as HTMLCanvasElement;
    const { x, y, zoom } = JSON.parse(el.dataset.cameraState!);
    const px = Math.floor((el.clientWidth / 2 + (p.x - x) * zoom) * el.width / el.clientWidth);
    const py = Math.floor((el.clientHeight / 2 + (p.y - y) * zoom) * el.height / el.clientHeight);
    if (px < 0 || py < 0 || px >= el.width || py >= el.height) throw new Error('Crossing probe is outside the map');
    return [...el.getContext('2d')!.getImageData(px, py, 1, 1).data];
  }, world);
}

async function frameCrossing(page: Page, t: Record<string, string>, world: ReturnType<typeof worldPoint>) {
  await button(page, t.homeMap).click();
  for (let i = 0; i < 2; i++) await button(page, t.zoomIn).click();
  await waitForMapDraw(page);
  return exposeMapPoint(page, (await projectMapPoint(page, world)).point);
}

for (const locale of ['en', 'ja'] as const) test(`P7-23 ${locale} constructs and operates a crossing, continues from save and removes one component`, async ({
  page, browser, baseURL, sessions, worldServer,
}) => {
  test.setTimeout(120_000);
  const en = strings('en'), t = strings(locale), roadFirst = locale === 'en';
  const p = roadFirst ? at(23, 12) : at(25, 12);
  const track = roadFirst ? [at(23, 5), at(23, 19)] as const : [at(21, 12), at(31, 12)] as const;
  const road = roadFirst ? [at(22, 12), at(24, 12)] as const : [at(25, 11), at(25, 13)] as const;
  const localTrack = [at(p.x - 1, p.y), at(p.x + 1, p.y)] as const;
  const tail = roadFirst ? at(23, 10) : at(21, 12);
  // Opaque samples from the pinned bitmap, relative to each voxel origin.
  const open = worldPoint(p, roadFirst ? [4, -8] : [17, -13]);
  const halfSamples: readonly (readonly [number, number])[] = roadFirst
    ? [[13, -1], [9, 1], [21, -6], [26, 4]]
    : [[22, -3], [20, 1], [18, 5], [5, -6], [9, -4], [13, -2]];
  const light = worldPoint(p, roadFirst ? [1, 5] : [15, 13]);
  const yellow = [202, 202, 79, 255];
  const owner = await sessions.observe(page, 'owner');
  if (!roadFirst) await page.setViewportSize({ width: 430, height: 860 });
  await page.addInitScript(l => localStorage.setItem('freetrain-online.locale', l), locale);
  await page.goto('/');
  await ready(page, locale);
  const original = await owner.ready();
  const request = { name: 'Crossing approaches', dimensions, waterLevel: 2, epoch: original.worldEpoch, revision: original.revision };
  const worldReview = await page.request.post('/api/worlds/empty/preview', { data: request });
  expect(worldReview.ok(), await worldReview.text()).toBe(true);
  const { id: reviewId, requestHash, candidateHash } = await worldReview.json();
  const created = await page.request.post('/api/worlds/empty/commit', {
    data: { id: reviewId, requestHash, candidateHash, epoch: original.worldEpoch, revision: original.revision },
  });
  expect(created.ok(), await created.text()).toBe(true);
  await owner.publication({ worldEpoch: String(BigInt(original.worldEpoch) + 1n), revision: '0', tick: '0' });
  await ready(page, locale);
  const peer = await browser.newPage({ baseURL });
  try {
    const operator = await sessions.observe(peer, 'operator');
    expect((await peer.request.post('/api/access', { data: { secret: 'operator-test' } })).ok()).toBe(true);
    await peer.goto('/');
    await ready(peer);
    await operator.ready();
    for (const [actor, text, session, layRoad] of [[page, t, owner, roadFirst], [peer, en, operator, !roadFirst]] as const) {
      const preview = await quote(actor, text, layRoad, ...(layRoad ? road : track));
      expect(preview.legal, preview.reason ?? '').toBe(true);
      if (layRoad && !roadFirst) expect(preview.cells.filter(c => c.createsCrossing).map(c => c.position)).toEqual([p]);
      await session.acceptedAction(() => button(actor, text[layRoad ? 'confirmRoad' : 'confirmTrack']).click());
      const built = await sessions.checkpoint(owner, layRoad ? 'placed road' : 'placed rail');
      if (actor === page) expect(voxel(built, p).traffic!.accessory).toBeNull();
    }
    let state = await sessions.checkpoint(owner, 'shared crossing');
    const id = voxel(state, p).ownerId;
    expect(voxel(state, p).traffic!.accessory?.definition.recipeId).toBe(crossingId);
    const h = Math.floor((p.x - centerX + p.y) / 2), v = p.y - p.x + centerX, rhoIndex = h * (dimensions.v + 2) + v;
    expect((await savedMixed(page)).city!.heat.rho[rhoIndex]).toBeCloseTo(.8995, 6);

    await button(page, t.referenceInspect).click();
    await renderedTool(page, 'inspect');
    const picked = await frameCrossing(page, t, open);
    expect(await mapPixel(page, open)).toEqual(yellow);
    await page.mouse.click(picked.x, picked.y);
    await expect(page.getByTestId('railway-component')).toHaveText(t.railwayCrossing);
    await closePanel(page);

    await openPanel(page, 'fleet', locale);
    await chooseTrainLength(page, 3);
    await button(page, t.stockQuote).click();
    await owner.acceptedAction(() => button(page, t.stockConfirmBuy).click());
    await page.getByRole('button', { name: new RegExp('^' + t.ownedStock) }).click();
    await page.locator('.catalog-item-main').first().click();
    const controls = page.locator('.deployment-controls');
    for (const [label, value] of [['X', tail.x], ['Y', tail.y], ['Z', tail.z]] as const)
      await controls.getByLabel(label, { exact: true }).fill(String(value));
    await controls.getByLabel('Z', { exact: true }).press('Enter');
    const cars = page.getByTestId('deployment-car');
    await expect(cars).toHaveCount(3);
    const heading = t[roadFirst ? 'headingSouth' : 'headingEast'];
    if (!(await cars.first().textContent())!.includes(heading)) await field(page, t.deploymentReverse).check();
    await expect(cars.first()).toContainText(heading);
    await owner.acceptedAction(() => button(page, t.deploymentConfirm).click());
    await closePanel(page);
    const minute = (label: string) => sessions.minute(operator, () =>
      peer.locator('.transport').getByRole('button', { name: en.step }).click(), label);
    let approached = false, reopened = false, cleared = false;
    const flashes = new Set<number>();
    for (let i = 0; i < 45; i++) {
      state = await minute('advance train through crossing');
      const occupancy = state.mixed!.fleet!.trains[0].cars.filter(c => c.state.kind === 'inside').map(c => c.state.location!);
      const over = occupancy.some(q => same(p, q));
      const near = occupancy.some(q => Math.abs(p.x - q.x) + Math.abs(p.y - q.y) === 1);
      await expect(canvas(page)).toHaveAttribute('data-render-revision', state.revision);
      if (!over && near && !approached) {
        // A nearer train can cover part of the half-closed sprite in the
        // adjacent column. Probe exposed texels from both gate passes.
        await expect.poll(async () => {
          const pixels = await Promise.all(halfSamples.map(sample => mapPixel(page, worldPoint(p, sample))));
          return pixels.some(pixel => pixel.join(',') === yellow.join(','));
        }).toBe(true);
        approached = true;
      }
      if (over) {
        const red = BigInt(state.tick) / 3n % 2n === 0n ? 255 : 8;
        await expect.poll(() => mapPixel(page, light)).toEqual([red, 0, 0, 255]);
        flashes.add(red);
        if (!reopened) {
          const before = await save(page);
          expect((await quote(page, t, true, ...road)).reason).toBe('carOccupied');
          await expect(page.getByTestId('rail-status')).toHaveText(t.railCar);
          const protectedQuote = await quote(page, t, true, ...road, true);
          expect(protectedQuote.cells.filter(c => c.protectedByCar).map(c => [c.position, c.roadCost])).toEqual([[p, '0']]);
          await expect(page.getByText(t.roadProtected, { exact: true })).toBeVisible();
          if (!roadFirst) {
            const protectedTrack = await quote(page, t, false, ...localTrack, true);
            expect(protectedTrack.cells.find(c => same(c.position, p))).toMatchObject({
              protectedByCar: true, beforePattern: 4, afterPattern: 4,
            });
            await expect(page.getByText(t.railProtected, { exact: true })).toBeVisible();
          }
          await assertSaveBytes(await save(page), before, { phase: 'occupied crossing review', peer: 'owner' });
          await sessions.replaceSave(owner, before, 'reopen occupied crossing');
          await assertSaveBytes(await save(page), before, { phase: 'reopen occupied crossing', peer: 'owner' });
          if (roadFirst) {
            await sessions.restartCheckpoint(worldServer, [{ session: owner }, { session: operator, secret: 'operator-test' }], 'restart at occupied crossing');
            await assertSaveBytes(await save(page), before, { phase: 'restart occupied crossing', peer: 'owner' });
          }
          await ready(page, locale);
          await frameCrossing(page, t, light);
          await expect.poll(() => mapPixel(page, light)).toEqual([red, 0, 0, 255]);
          reopened = true;
        }
      }
      if (reopened && !near && !over) {
        await expect.poll(() => mapPixel(page, open)).toEqual(yellow);
        cleared = true;
        break;
      }
    }
    expect({ approached, reopened, cleared }).toEqual({ approached: true, reopened: true, cleared: true });
    expect([...flashes].sort((a, b) => a - b)).toEqual([8, 255]);
    await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/crossing-${locale}.png` });

    const removal = await quote(page, t, roadFirst, ...(roadFirst ? road : localTrack), true);
    expect(removal.losses).toContainEqual(expect.objectContaining({ kind: 'accessory', position: p }));
    await owner.acceptedAction(() => button(page, t[roadFirst ? 'confirmRoad' : 'confirmTrack']).click());
    state = await sessions.checkpoint(owner, 'remove one component from the crossing');
    const remaining = voxel(state, p);
    expect(remaining.ownerId).toBe(id);
    expect(remaining.traffic!.accessory).toBeNull();
    expect(!!remaining.traffic!.rail).toBe(roadFirst);
    expect(!!remaining.traffic!.road).toBe(!roadFirst);
    expect((await savedMixed(page)).city!.heat.rho[rhoIndex]).toBeCloseTo(.8995, 6);
  } finally {
    await peer.close();
  }
});

test('P7-23 the front and rear gates preserve fractional train pixels and picks', async ({ page }) => {
  const harness = renderingHarness('train');
  await page.route('**/__tests/train-rendering.js', route => route.fulfill({ contentType: 'text/javascript', body: harness }));
  await page.goto('/');
  await ready(page);
  const catalog = bundledCatalog();
  const { foreground, background } = await page.evaluate(async catalog => {
    const { crossingPassPixels } = await import('/__tests/train-rendering.js');
    return crossingPassPixels(catalog);
  }, catalog);
  expect(foreground).toBeGreaterThan(0);
  expect(background).toBeGreaterThan(0);
});
