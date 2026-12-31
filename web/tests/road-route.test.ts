import assert from 'node:assert/strict';
import { snapRoad, type RoadNode } from '../src/lib/road-route.ts';
import table from '../../tests/fixtures/road-legs.json' with { type: 'json' };

const rows = table as unknown as { points: [number, number][]; nodes: [number, number][]; reason?: string }[];
const at = ([x, y]: [number, number]): RoadNode => ({ x, y });

Deno.test('diagonal road nodes snap as in the table shared with the server', () => {
  assert(rows.length >= 100 && rows.some(r => r.reason) && rows.some(r => !r.reason));
  for (const { points, nodes } of rows) {
    const route: RoadNode[] = [{ x: 0, y: 0 }];
    nodes.forEach((node, i) => {
      const snapped = snapRoad(route, at(points[i]));
      assert.deepEqual(snapped, at(node), JSON.stringify(points));
      assert.deepEqual(snapRoad(route, snapped), snapped);
      route.push(snapped);
    });
  }
});

Deno.test('a leg near an axis stays on it, and an exact reversal is left for the server to refuse', () => {
  const start = { x: 0, y: 0 };
  assert.deepEqual(snapRoad([start], { x: 5, y: 2, z: 2 }), { x: 5, y: 0, z: 2 });
  assert.deepEqual(snapRoad([start], { x: 1, y: 4 }), { x: 0, y: 4 });
  assert.deepEqual(snapRoad([start], { x: 4, y: 3 }), { x: 4, y: 4 });
  assert.deepEqual(snapRoad([start, { x: 4, y: 0 }], { x: 2, y: 0 }), { x: 2, y: 0 });
});
