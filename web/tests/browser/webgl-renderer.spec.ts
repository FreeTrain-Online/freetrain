import type { Page } from '@playwright/test';
import { expect, test } from './fixtures.ts';
import { ready } from './browser-helpers.ts';

/** How many pixels of two screenshots clearly differ. */
const difference = (page: Page, shots: Buffer[]) => page.evaluate(async images => {
  const [a, b] = await Promise.all(images.map(async data => {
    const image = await createImageBitmap(await (await fetch(`data:image/png;base64,${data}`)).blob());
    const canvas = new OffscreenCanvas(image.width, image.height), ctx = canvas.getContext('2d')!;
    ctx.drawImage(image, 0, 0); return ctx.getImageData(0, 0, image.width, image.height).data;
  }));
  const colors = new Set<number>(); let different = 0;
  for (let i = 0; i < a.length; i += 4) {
    colors.add(a[i] << 16 | a[i + 1] << 8 | a[i + 2]);
    if (Math.max(...[0, 1, 2].map(c => Math.abs(a[i + c] - b[i + c]))) > 48) different++;
  }
  return { same: a.length === b.length, different, colors: colors.size };
}, shots.map(s => s.toString('base64')));

test.use({ renderer: 'webgl2' });

test('the WebGL2 map shows the Canvas 2D picture, hands over when its context is lost, and takes over again', async ({ page }) => {
  const canvas = page.locator('canvas.world-canvas');
  const shot = async (renderer: string) => {
    await expect(canvas).toHaveAttribute('data-renderer', renderer);
    await expect(canvas).toHaveAttribute('data-assets', 'ready'); await expect(canvas).toHaveAttribute('data-presentation', 'ready');
    return await page.screenshot({ animations: 'disabled' });
  };
  await page.goto('/');
  for (const look of ['{"dayNight":"alwaysDay","season":"spring"}', '{"dayNight":"alwaysNight","season":"winter"}']) {
    await page.evaluate(value => localStorage.setItem('freetrain-online.appearance.v1', value), look);
    await page.goto('/'); await ready(page);
    const painted = await shot('webgl2');
    await page.evaluate(() => {
      const gl = document.querySelector<HTMLCanvasElement>('.world-canvas-gl')!.getContext('webgl2')!;
      const context = gl.getExtension('WEBGL_lose_context')!;
      addEventListener('restore-map', () => context.restoreContext(), { once: true }); context.loseContext();
    });
    const fallback = await shot('canvas2d');
    const lost = await difference(page, [painted, fallback]);
    expect(lost.same).toBe(true); expect(lost.colors).toBeGreaterThan(20); expect(lost.different).toBeLessThan(50);
    await page.evaluate(() => { dispatchEvent(new Event('restore-map')); });
    expect(await difference(page, [painted, await shot('webgl2')])).toMatchObject({ same: true, different: 0 });
  }
});

test('?renderer=canvas2d keeps the map on Canvas 2D', async ({ page }) => {
  await page.goto('/?renderer=canvas2d'); await ready(page);
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-renderer', 'canvas2d');
  await expect(page.locator('canvas.world-canvas-gl')).toHaveCount(0);
});

test.describe('without WebGL2', () => {
  test.use({ renderer: 'canvas2d' });
  test('the map falls back to Canvas 2D', async ({ page }) => {
    await page.goto('/'); await ready(page);
    const canvas = page.locator('canvas.world-canvas');
    await expect(canvas).toHaveAttribute('data-renderer', 'canvas2d'); await expect(canvas).toHaveAttribute('data-presentation', 'ready');
    const fallback = await page.screenshot({ animations: 'disabled' });
    await page.goto('/?renderer=canvas2d'); await ready(page);
    await expect(canvas).toHaveAttribute('data-presentation', 'ready');
    const picture = await difference(page, [fallback, await page.screenshot({ animations: 'disabled' })]);
    expect(picture).toMatchObject({ same: true, different: 0 }); expect(picture.colors).toBeGreaterThan(20);
  });
});
