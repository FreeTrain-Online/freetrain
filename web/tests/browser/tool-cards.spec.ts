import { readFileSync } from 'node:fs';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, openTask, ready, toolFlyout } from './browser-helpers.ts';
import { waitForMapDraw } from './map-picking.ts';
import type { Tool } from '../../src/lib/game-ui.ts';

const save = async (page: Page) => (await page.request.get('/api/saves/download')).body();
async function replace(page: Page, bytes: Buffer) {
  const s = await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch=' + s.worldEpoch, { data: bytes })).ok()).toBe(true);
}
async function empty(page: Page) {
  const s = await state(page), fence = { epoch: s.worldEpoch, revision: s.revision };
  const preview = await page.request.post('/api/worlds/empty/preview', { data: { name: 'Tool cards', dimensions: { h: 30, v: 42, z: 6 }, waterLevel: 1, ...fence } });
  expect(preview.ok()).toBe(true); const c = await preview.json();
  expect((await page.request.post('/api/worlds/empty/commit', { data: { id: c.id, requestHash: c.requestHash, candidateHash: c.candidateHash, ...fence } })).ok()).toBe(true);
}
async function point(page: Page, x: number, y: number, z = 1) {
  return page.locator('canvas.world-canvas').evaluate((el, a) => {
    const c = el as HTMLCanvasElement, r = c.getBoundingClientRect(), [cx, cy] = c.dataset.camera!.split(',').map(Number), zoom = Number(c.dataset.zoom);
    return { x: r.x + r.width / 2 + (16 * (a.x + a.y - 20) + 16 - cx) * zoom, y: r.y + r.height / 2 + (8 * (-a.x + a.y + 20) - 16 * a.z + 8 - cy) * zoom };
  }, { x, y, z });
}
/** Records every size the open card takes, and what its review box says, until read. */
async function watch(page: Page) {
  const card = page.locator('.tool-card');
  await expect(card).toHaveCount(1);
  // Pictures of the task load once; the pointer has nothing to do with them.
  await expect(card.locator('.task-preview:not([data-variant])')).toHaveCount(0);
  await card.evaluate(el => {
    const seen = { sizes: [] as string[], problems: [] as string[], reviews: [] as string[], cut: [] as string[] };
    const note = () => {
      const add = (list: string[], value: string) => { if (value && !list.includes(value)) list.push(value); };
      add(seen.sizes, `${el.clientWidth}x${el.clientHeight} of ${el.scrollHeight}`);
      const box = el.querySelector('.task-review')!; add(seen.reviews, box.textContent!.trim());
      for (const p of box.querySelectorAll('.problem')) add(seen.problems, p.textContent!.trim());
      if (box.scrollHeight > box.clientHeight) add(seen.cut, box.textContent!.trim());
    };
    note(); new MutationObserver(note).observe(el, { childList: true, subtree: true, characterData: true, attributes: true });
    (window as unknown as { toolCard: typeof seen }).toolCard = seen;
  });
}
const seen = (page: Page) => page.evaluate(() => (window as unknown as { toolCard: { sizes: string[]; problems: string[]; reviews: string[]; cut: string[] } }).toolCard);

// As players see it: only refusals and errors, in a card that stays the same size.
test.use({ coordinateFields: false });
const pages: [Tool, string?][] = [['build'], ['slope'], ['bridge'], ['girder'], ['tunnel'], ['garage'], ['stationary'], ['signal'], ['speed'], ['pole'],
  ['road'], ['car'], ['station'], ['station', 'platform'], ['station', 'passage'], ['land'], ['land', 'cover'], ['land', 'fence'], ['city'], ['terrain', 'rectangle'], ['remove']];
for (const group of [0, 4, 8, 12, 15, 18].map((from, i, all) => pages.slice(from, all[i + 1]))) test(`construction cards keep one size while the pointer previews, refuses and builds: ${group[0][0]} to ${group.at(-1)![0]}`, async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto('/'); await ready(page); const original = await save(page);
  try {
    await empty(page); await ready(page);
    for (const [tool, item] of group) await test.step(item ?? tool, async () => {
      await openTask(page, tool);
      if (item) {
        if (tool === 'station') await page.locator('.station-task [role="tab"]').nth(item === 'platform' ? 1 : 2).click();
        else if (tool === 'terrain') await page.locator('.terrain-scope select').selectOption(item); // Painting by hand has no preview.
        else await page.locator('.land-task select').first().selectOption(item);
      }
      const catalog = page.locator('#building-catalog');
      if (await catalog.isVisible()) await catalog.locator('.panel-actions > button:not(.sheet-toggle)').click();
      await expect(toolFlyout(page)).toHaveCount(0);
      await waitForMapDraw(page); await watch(page);
      // Nothing is previewed yet: how to use the tool. Prompts and progress are for developers.
      await expect(page.getByTestId('task-help')).toBeVisible();
      await expect(page.locator('.tool-card .task-review > [role="status"]').first()).toHaveText('');
      const visit = async (x: number, y: number) => { const p = await point(page, x, y); await page.mouse.move(p.x, p.y); await page.waitForTimeout(130); return p; };
      await visit(28, 24);
      const start = await visit(30, 24); await page.mouse.click(start.x, start.y); await page.waitForTimeout(250);
      // The same spot again, a bend, a long way off, and off the map.
      for (const [x, y] of [[30, 24], [31, 24], [33, 27], [30, 30], [22, 24], [30, 24], [60, 24]]) await visit(x, y);
      const result = await seen(page);
      expect.soft(result.sizes, JSON.stringify(result)).toHaveLength(1);
      expect.soft(result.cut).toEqual([]);
      expect.soft(result.reviews.join('\n')).not.toMatch(/\d+, \d+/); // No coordinates.
      // The box did change what it says, or the size check proves nothing.
      expect.soft(result.reviews.length, `${tool} ${item ?? ''} showed no result`).toBeGreaterThan(1);
      expect.soft(result.reviews.join('\n')).not.toMatch(/Checking target|is legal|Pick (start|end) on map|ready to confirm|can be built here|footprint is available/i);
      await test.info().attach(`${item ?? tool}-card`, { body: await page.locator('.tool-card').screenshot(), contentType: 'image/png' });
      await test.info().attach(`${item ?? tool}-messages`, { body: JSON.stringify(result, null, 1), contentType: 'application/json' });
      await page.keyboard.press('Escape');
    });
  } finally { await replace(page, original); }
});

test('task illustrations leave small screens, where the direction buttons keep their names', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto('/'); await ready(page);
  const card = page.locator('.tool-card'), pictures = card.locator('.task-preview img'), directions = card.locator('.direction-pictures button');
  await openTask(page, 'slope'); await expect(pictures).toHaveCount(4);
  await directions.nth(1).click();
  // A narrow and a short screen; the open card follows the window both ways.
  for (const [name, width, height] of [['portrait', 390, 844], ['landscape', 844, 390]] as const) {
    await page.setViewportSize({ width, height });
    await expect(card.locator('.task-preview')).toHaveCount(0);
    await expect(directions).toHaveCount(4); await expect(directions.nth(1)).toHaveAttribute('aria-pressed', 'true');
    for (const direction of await directions.all()) {
      await expect(direction.locator('.caption')).toBeVisible();
      const box = (await direction.boundingBox())!; expect(box.height).toBeGreaterThanOrEqual(name === 'portrait' ? 44 : 32); expect(box.height).toBeLessThan(60);
    }
    await test.info().attach(`slope-${name}`, { body: await page.screenshot(), contentType: 'image/png' });
    await page.setViewportSize({ width: 1280, height: 900 }); await expect(pictures).toHaveCount(4);
  }
  await openTask(page, 'remove'); await expect(pictures).toHaveCount(1);
  await page.setViewportSize({ width: 390, height: 844 }); await expect(card.locator('.task-preview')).toHaveCount(0);
  await test.info().attach('remove-portrait', { body: await page.screenshot(), contentType: 'image/png' });
});

/** The message keys of a reason table; its module's JSON imports do not load in a spec. */
function reasonKeys(module: string, table: string): string[] {
  const body = readFileSync(`src/lib/${module}.ts`, 'utf8').split(`export const ${table} = {`)[1].split('}')[0];
  const keys = [...body.matchAll(/:\s*'(\w+)'/g)].map(match => match[1]); expect(keys.length).toBeGreaterThan(5); return keys;
}
for (const locale of ['en', 'ja'] as const) test(`every refusal and instruction fits the two lines of the review, ${locale}`, async ({ browser }) => {
  const context = await browser.newContext({ locale: locale === 'ja' ? 'ja-JP' : 'en-US' }), page = await context.newPage();
  await page.goto('/'); await ready(page, locale); await openTask(page, 'build');
  const text: Record<string, string> = JSON.parse(readFileSync(`src/locales/${locale}/app.json`, 'utf8'));
  const refusals = [...reasonKeys('railway-edit', 'railwayReasons'), ...reasonKeys('terrain-edit', 'terrainReasons'), 'geometryFailed', 'railStale', 'cornerStale', 'removeStale', 'removeTerrainHelp', 'removeNoRailway',
    'removeNothing', 'removeUnavailable', 'railPreviewRequestRejected', 'terraceBatchInvalid', 'authoringInvalid', 'rectangleInvalid', 'cityMissing', 'cityInvalid',
    'platformNotFound', 'platformGeometry', 'platformRail', 'stationNotFound', 'stationGround', 'trainOutside', 'stairTarget', 'stairNeighbor', 'passageTarget', 'passageGeometry', 'landNoCells',
    'roadAccessoryOccupied', 'cornerAdjustBlocked', 'forestUnavailable', 'moneyLimit', 'worldObjectLimit'];
  const helps = [...Object.keys(text).filter(key => key.startsWith('taskHelp')), 'removePick', 'paintReady'];
  const long = await page.getByTestId('task-review').evaluate((box, lines) => {
    box.querySelector('.help')!.remove(); const p = box.querySelector('p')!;
    return lines.filter(({ line, refusal }) => { p.classList.toggle('problem', refusal); p.style.fontWeight = refusal ? '600' : ''; p.textContent = line; return box.scrollHeight > box.clientHeight; }).map(l => l.line);
  }, [...new Set(refusals)].map(key => ({ line: text[key], refusal: true })).concat(helps.map(key => ({ line: text[key], refusal: false }))));
  expect(long).toEqual([]);
  await context.close();
});
