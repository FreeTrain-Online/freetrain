import assert from 'node:assert/strict';
import { chipPixels, groundChip, type GroundKind, type TerrainMask } from '../src/lib/ground-chip.ts';
import { WorldSpace } from '../src/lib/map-geometry.ts';

const origin = { x: 0, y: 0 };
const hole = (masks: readonly TerrainMask[], x: number, y: number) => masks.some(m => m.rows[y - m.top]?.[x - m.left] === '1');
/** The colors a chip leaves on whole pixels. */
function pixels(kind: GroundKind, night = false) {
  const drawn = new Map<string, string>();
  for (const shape of groundChip(kind, night, origin)) {
    const xs = shape.points.map(p => p.x), ys = shape.points.map(p => p.y);
    const cx = (Math.min(...xs) + Math.max(...xs)) / 2, w = (Math.max(...xs) - Math.min(...xs)) / 2;
    const [top, side, bottom] = shape.points;
    for (let y = top.y; y < bottom.y; y++) for (let x = Math.min(...xs); x < Math.max(...xs); x++) {
      if (hole(shape.terrainMasks, x, y)) continue;
      // Every kept pixel lies inside the fill with half a pixel to spare, so none is blended.
      for (const dx of [-.5, 1.5]) for (const dy of [-.5, 1.5]) {
        const v = y + dy, h = v < side.y ? side.y - top.y : bottom.y - side.y;
        assert(Math.abs(x + dx - cx) / w + Math.abs(v - side.y) / h <= 1, `${x},${y}`);
      }
      drawn.set(`${x},${y}`, shape.color);
    }
  }
  return drawn;
}

Deno.test('a ground chip fills the 15 rows of the ExAV bitmap and outlines only submerged and underground tiles', () => {
  for (const kind of ['spring', 'winter', 'water', 'surface', 'underground'] as const) for (const night of [false, true]) {
    const drawn = pixels(kind, night), shapes = groundChip(kind, night, origin);
    assert.equal(shapes.length, kind === 'spring' || kind === 'winter' || kind === 'surface' ? 1 : 2);
    for (let y = -4; y < 21; y++) for (let x = -6; x < 38; x++) {
      const start = 2 * Math.abs(y - 8), inside = x >= start && x < 32 - start;
      const expected = !inside ? undefined : x === start || x === 31 - start ? shapes[0].color : shapes.at(-1)!.color;
      assert.equal(drawn.get(`${x},${y}`), expected, `${kind}/${x},${y}`);
      assert.equal(hole([chipPixels(origin)], x, y), inside);
    }
  }
});

Deno.test('neighboring ground chips share no pixel and leave none uncovered', () => {
  const space = new WorldSpace(6, 12, 4), drawn = [...pixels('spring').keys()].map(k => k.split(',').map(Number));
  const count = new Map<string, number>();
  for (let v = 0; v < 12; v++) for (let h = 0; h < 6; h++) {
    const q = space.project(space.location({ h, v, z: 0 }));
    for (const [x, y] of drawn) { const k = `${q.x + x},${q.y + y}`; count.set(k, (count.get(k) ?? 0) + 1); }
  }
  assert([...count.values()].every(n => n === 1));
  const q = space.project(space.location({ h: 3, v: 6, z: 0 }));
  for (let y = 0; y < 16; y++) for (let x = 0; x < 32; x++) assert.equal(count.get(`${q.x + x},${q.y + y}`), 1);
});

Deno.test('a ground chip keeps the masks of neighboring rails', () => {
  const rail: TerrainMask = { left: 3, top: 4, rows: ['1'], key: 'rail' };
  for (const shape of groundChip('water', false, { x: 64, y: 32 }, [rail])) {
    assert.equal(shape.terrainMasks.at(-1), rail);
    assert.deepEqual([shape.terrainMasks[0].left, shape.terrainMasks[0].top], [59, 29]);
  }
});
