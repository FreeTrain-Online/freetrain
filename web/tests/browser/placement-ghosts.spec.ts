import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, evidenceDirectory, openTask, ready } from './browser-helpers.ts';
import type { Tool } from '../../src/lib/game-ui.ts';

async function pixel(page: Page, x: number, y: number, z: number) {
  return page.locator('canvas.world-canvas').evaluate((el, p) => {
    const c = el as HTMLCanvasElement, r = c.getBoundingClientRect(), [cx, cy] = c.dataset.camera!.split(',').map(Number), zoom = Number(c.dataset.zoom);
    return { x: r.x + r.width / 2 + (16 * (p.x + p.y - 20) + 16 - cx) * zoom, y: r.y + r.height / 2 + (8 * (-p.x + p.y + 20) - 16 * p.z + 8 - cy) * zoom };
  }, { x, y, z });
}
type Point = [x: number, y: number, z: number];

// Every tool that quotes the pointed place shows the art a click would build, as ExAV's drawAlpha
// does, and not its outline alone. The ghost leaves with the pointer and after the click.
test('rail, slope and land tools show translucent art under the pointer before they build', async ({ page }) => {
  test.setTimeout(60000);
  const evidence = await evidenceDirectory('placement-ghosts'), canvas = page.locator('canvas.world-canvas');
  await page.goto('/'); await ready(page);
  const s = await state(page), preview = await page.request.post('/api/worlds/empty/preview', { data: { name: 'Ghosts', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, epoch: s.worldEpoch, revision: s.revision } });
  expect(preview.ok()).toBe(true);
  const c = await preview.json();
  expect((await page.request.post('/api/worlds/empty/commit', { data: { id: c.id, requestHash: c.requestHash, candidateHash: c.candidateHash, epoch: s.worldEpoch, revision: s.revision } })).ok()).toBe(true);
  await expect(canvas).toHaveAttribute('data-ruleset', 'terrain-state-1'); await ready(page);
  const move = async (p: Point) => { const q = await pixel(page, ...p); await page.mouse.move(q.x, q.y); };
  const click = async (p: Point) => { const q = await pixel(page, ...p); await page.mouse.click(q.x, q.y); };
  /** Pixels in the colours of the outlines that a ghost replaces. */
  const outlined = (clip: { x: number; y: number; width: number; height: number }) => canvas.evaluate((el, clip) => {
    const c = el as HTMLCanvasElement, r = c.getBoundingClientRect(), dpr = c.width / r.width;
    const { data } = c.getContext('2d')!.getImageData((clip.x - r.x) * dpr, (clip.y - r.y) * dpr, clip.width * dpr, clip.height * dpr);
    let found = 0;
    for (let i = 0; i < data.length; i += 4) if ([[8, 126, 99], [18, 110, 121]].some(color => color.every((v, j) => data[i + j] === v))) found++;
    return found;
  }, clip);
  /** Hovers, checks the ghost, then builds it and checks that it has gone. */
  async function use(name: string, tool: Tool, points: Point[], attribute: string, sprites: number | RegExp, prepare?: () => Promise<void>) {
    await openTask(page, tool); await prepare?.();
    for (const p of points.slice(0, -1)) await click(p);
    await move(points.at(-1)!);
    await expect(canvas, name).toHaveAttribute(attribute, sprites instanceof RegExp ? sprites : String(sprites));
    const q = await pixel(page, ...points[0]), clip = { x: q.x - 140, y: q.y - 110, width: 320, height: 200 };
    await page.screenshot({ path: `${evidence}/${name}-ghost.png`, clip });
    await expect(canvas, name).toHaveAttribute('data-rail-points', '');
    // Bought land keeps its tint, because its art can look like the ground around it.
    if (name === 'land') expect(await outlined(clip), name).toBeGreaterThan(0);
    else expect(await outlined(clip), name).toBe(0);
    const before = (await state(page)).revision;
    await click(points.at(-1)!);
    await expect.poll(async () => (await state(page)).revision, name).not.toBe(before);
    await page.mouse.move(0, 0);
    await expect(canvas, name).toHaveAttribute(attribute, '0');
    await expect(canvas).toHaveAttribute('data-presentation', 'ready');
    await page.screenshot({ path: `${evidence}/${name}-built.png`, clip });
  }
  const rail = 'data-rail-ghost-sprites', some = /^[1-9]\d*$/;
  await use('slope', 'slope', [[30, 27, 1]], 'data-slope-ghost-sprites', 6);
  await openTask(page, 'build');
  await click([24, 30, 1]);
  await expect(canvas, 'a picked start shows until the pointer moves').toHaveAttribute('data-rail-points', '24,30,1');
  await page.keyboard.down('Shift'); await click([27, 30, 1]); await page.keyboard.up('Shift');
  await move([29, 30, 1]);
  await expect(canvas).toHaveAttribute(rail, '6');
  await expect(canvas, 'a bend stays marked: Shift-click takes it out').toHaveAttribute('data-rail-points', '27,30,1');
  await page.keyboard.press('Escape');
  await expect(canvas).toHaveAttribute('data-rail-points', '');
  await use('track', 'build', [[24, 30, 1], [29, 30, 1]], rail, 6);
  await use('garage', 'garage', [[24, 33, 1], [27, 33, 1]], rail, 8);
  await use('signal', 'signal', [[27, 30, 1]], rail, 2);
  await use('pole', 'pole', [[25, 30, 1]], rail, 2);
  await use('speed', 'speed', [[28, 30, 1], [29, 30, 1]], rail, 2);
  await use('stationary', 'stationary', [[24, 24, 1]], rail, some);
  const level = (label: string, z: number) => async () => { await page.getByLabel(label, { exact: true }).fill(String(z)); };
  await use('bridge', 'bridge', [[24, 21, 2], [28, 21, 2]], rail, some, level('Track level', 2));
  const land = async (action: string) => { await page.getByLabel('Land action', { exact: true }).selectOption(action, { timeout: 5000 }); };
  await use('land', 'land', [[30, 21, 1], [32, 22, 1]], 'data-cover-ghost-sprites', 6, () => land('buy'));
  await use('cover', 'land', [[30, 33, 1], [32, 34, 1]], 'data-cover-ghost-sprites', some, () => land('cover'));
});
