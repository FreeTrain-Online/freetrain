import { opaqueAt, tileAt as pickTile, toScreen as screen, visible, zoomAt } from '../src/lib/map-display.ts';
import { WorldSpace } from '../src/lib/map-geometry.ts';
const space = new WorldSpace(32, 64, 8);
const tileAt = (p: { x: number; y: number }, z: number, c: { x: number; y: number; zoom: number }, w: number, h: number) => pickTile(p, z, c, w, h, space);
const toScreen = (p: { x: number; y: number; z: number }, c: { x: number; y: number; zoom: number }, w: number, h: number) => screen(p, c, w, h, space);
function assert(value: unknown, message = 'Assertion failed'): asserts value { if (!value) throw new Error(message); }

Deno.test('H/V projection and inverse preserve elevation and negative coordinates', () => {
  const camera = { x: 600, y: -50, zoom: 1.7 };
  for (const position of [{ x: 37, y: 16, z: 1 }, { x: -3, y: 7, z: 0 }, { x: 34, y: 22, z: 2 }]) {
    assert(JSON.stringify(tileAt(toScreen(position, camera, 1000, 600), position.z, camera, 1000, 600)) === JSON.stringify(position));
  }
});

Deno.test('cursor anchored zoom preserves the world point; camera bounds clamp zoom', () => {
  const camera = { x: 800, y: 0, zoom: 1 }; const pointer = { x: 193, y: 472 };
  const before = tileAt(pointer, 1, camera, 900, 600), next = zoomAt(camera, 1.25, pointer, 900, 600);
  assert(JSON.stringify(before) === JSON.stringify(tileAt(pointer, 1, next, 900, 600)));
  assert(zoomAt(camera, 100, pointer, 900, 600).zoom === 4);
  assert(zoomAt(camera, .001, pointer, 900, 600).zoom === .5);
});

Deno.test('alpha mask helper and viewport culling reject out-of-bounds pixels', () => {
  const sprite = { width: 4, height: 2, mask: ['0110', '1100'] };
  assert(!opaqueAt(sprite, -1, 0) && !opaqueAt(sprite, 4, 0));
  assert(!opaqueAt(sprite, 0.2, 0.2) && opaqueAt(sprite, 1.5, 0.5) && opaqueAt(sprite, 0.2, 1.2));
  assert(!visible(-50, 0, 32, 16, 800, 600) && visible(-20, 0, 32, 16, 800, 600));
});
