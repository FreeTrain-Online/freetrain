// The task cards' pictures (owner direction 29 December 2026), after ExAV's construction windows.
import assert from 'node:assert/strict';
import { bundledCatalog } from './helpers/prepared-content.ts';
import { stadiumDefinition } from '../src/lib/stadium-edit.ts';
import { initialCatalogSelection, passageMaterials, platformStyles, poleTypes, signalTypes, specialRails } from '../src/lib/building-catalog.ts';
import type { Layer } from '../src/lib/content-recipes.ts';
import { groundCatalogDefinitions } from '../src/lib/land-edit.ts';
import { landPropertyArt } from '../src/lib/land-property-art.ts';
import { roadCars } from '../src/lib/road-cars.ts';
import { roadStyles } from '../src/lib/road-art.ts';
import { speedLimitCatalog } from '../src/lib/speed-limit-display.ts';
import { cityCatalogChoice, fixedCityDefinitions } from '../src/lib/fixed-city-edit.ts';
import { tallestPicture, taskFrame, taskScene, taskZoom, type TaskSubject } from '../src/lib/task-preview.ts';

const catalog = speedLimitCatalog(landPropertyArt(bundledCatalog()));
const directions = [0, 2, 4, 6] as const;
const subjects: TaskSubject[] = [
  { kind: 'terrain' }, { kind: 'track' }, { kind: 'speed', speed: 'low' }, { kind: 'speed', speed: 'fast' }, { kind: 'landTrade' }, { kind: 'remove' },
  ...specialRails.map(({ tool }): TaskSubject => ({ kind: 'specialRail', tool })),
  ...directions.flatMap((d): TaskSubject[] => [{ kind: 'slope', climb: d }, { kind: 'slope', climb: d, speed: 'medium' },
    ...signalTypes.map(({ id }): TaskSubject => ({ kind: 'signal', id, direction: d })),
    ...platformStyles.map(({ id }): TaskSubject => ({ kind: 'platform', style: id, direction: d }))]),
  ...poleTypes.map(({ id }): TaskSubject => ({ kind: 'pole', id })),
  ...passageMaterials.flatMap(({ id }): TaskSubject[] => [{ kind: 'passage', material: id, part: 'passage' }, { kind: 'passage', material: id, part: 'stairs' }]),
  ...roadStyles.map(({ definition }): TaskSubject => ({ kind: 'road', id: definition.recipeId })),
  ...roadCars.map(({ reference }): TaskSubject => ({ kind: 'car', id: reference.recipeId, color: 0 })),
  ...groundCatalogDefinitions.map(({ reference }): TaskSubject => ({ kind: 'cover', id: reference.recipeId })),
  ...[initialCatalogSelection.station, initialCatalogSelection.city, initialCatalogSelection.stationary, initialCatalogSelection.fence, stadiumDefinition.reference.recipeId].map((id): TaskSubject => ({ kind: 'design', id })),
];
const project = ([x, y, z]: readonly number[]) => ({ x: 16 * (x + y), y: 8 * (y - x) - 16 * z });

Deno.test('every task picture draws ready source art and frames its subject', () => {
  for (const subject of subjects) {
    const scene = taskScene(catalog, subject), name = JSON.stringify(subject);
    assert(scene.layers.length || scene.picture || scene.slopes, name);
    assert(scene.layers.every(l => l.frame.status === 'ready'), name);
    // One zoom for every picture; a tall subject makes its picture taller instead.
    const view = taskFrame(scene, { width: 800, height: 128 });
    assert.equal(view.zoom, taskZoom, name); assert(view.height >= 128, name);
    // Every road style has a picture as tall as the tunnel's, though its pattern is larger.
    if (subject.kind === 'road') assert.equal(view.height, 136, name);
    for (const p of scene.focus) {
      const top = view.y + project(p).y * view.zoom;
      assert(top >= 0 && top + 16 * view.zoom <= view.height, name);
    }
    const tile = taskFrame(scene, { width: 480, height: 104, fixed: true });
    assert.deepEqual([tile.zoom, tile.height], [taskZoom, 104], name);
  }
});

Deno.test('a building of variable height keeps one frame, which holds it at every height', () => {
  const zooms = new Set<number>();
  for (const d of fixedCityDefinitions.filter(d => d.kind === 'variable')) {
    const id = d.reference.recipeId, size = { width: 800, height: 128 };
    const scene = (height: number) => taskScene(catalog, { kind: 'design', id, choice: { ...cityCatalogChoice(id), height } });
    const frame = taskFrame(scene(d.maximumHeight), size); zooms.add(frame.zoom);
    assert(frame.height <= tallestPicture, `${id}: ${frame.height}`);
    assert.deepEqual(taskFrame(taskScene(catalog, { kind: 'design', id }), size), frame);
    for (let height = d.minimumHeight; height <= d.maximumHeight; height++) {
      const { layers } = scene(height); assert.deepEqual(taskFrame(scene(height), size), frame, `${id}/${height}`);
      for (const l of layers) {
        const top = frame.y + (project(l.position).y - l.frame.anchor![1]) * frame.zoom;
        assert(top >= 0 && top + l.frame.rectangle![3] * frame.zoom <= frame.height, `${id}/${height}`);
      }
    }
  }
  assert.deepEqual([...zooms].sort(), [1, taskZoom]); // Low buildings keep the common zoom.
});

Deno.test('slope and signal pictures show the chosen direction, and a scene never changes by itself', () => {
  const top = (layers: Layer[]) => layers.filter(l => l.recipeId.includes('slope-support')).map(l => l.position.slice(0, 2));
  // The climb rises away from its base, one level over four voxels.
  assert.deepEqual(directions.map(climb => top(taskScene(catalog, { kind: 'slope', climb }).layers)),
    [[[0, -2], [0, -3]], [[2, 0], [3, 0]], [[0, 2], [0, 3]], [[-2, 0], [-3, 0]]]);
  const id = initialCatalogSelection.signal;
  for (const direction of directions) {
    const scene = taskScene(catalog, { kind: 'signal', id, direction });
    assert.equal(scene.arrow!.heading, direction);
    assert.deepEqual(scene.layers.filter(l => l.recipeId === id).map(l => l.frame.selector), [{ direction }]);
  }
  for (const subject of subjects) assert.deepEqual(taskScene(catalog, subject), taskScene(catalog, subject));
});

Deno.test('the terrain picture is a hill the tool can make', () => {
  const { slopes = [], strokes } = taskScene(catalog, { kind: 'terrain' });
  const corners = new Map<string, number>();
  for (const { position: [x, y, z], ne, se, sw, nw } of slopes) {
    // A slope voxel has corners within its own level, and is neither flat nor full.
    const own = [ne, se, sw, nw]; assert(own.every(h => h >= 0 && h <= 4) && new Set(own).size > 1, `${x},${y}`);
    // Neighbors agree on the corners they share.
    for (const [i, j, h] of [[x + 1, y - 1, ne], [x + 1, y, se], [x, y, sw], [x, y - 1, nw]] as const) {
      const key = `${i},${j}`, height = 4 * z + h; assert.equal(corners.get(key) ?? height, height, key); corners.set(key, height);
    }
  }
  assert.equal(corners.get('0,0'), 0); assert.equal(strokes!.length, 3);
});

Deno.test('the bridge picture joins whole trusses over piers, as BridgePreview.bmp does', () => {
  const { layers } = taskScene(catalog, { kind: 'specialRail', tool: 'bridge' });
  // BridgeRail.bmp from the north end to the south end of each truss: back and front halves.
  const column = (y: number) => layers.filter(l => l.position.join() === `0,${y},1`).map(l => l.frame.rectangle);
  for (const y of [-3, 0, 3]) assert.deepEqual([0, 1, 2].map(i => column(y + i)),
    [160, 128, 96].map(x => [[x, 0, 32, 32], [x, 32, 32, 32]]));
  const piers = layers.filter(l => l.frame.pictureId!.endsWith(':BridgePier.bmp'));
  assert.deepEqual(piers.map(l => l.position), [-12, -9, -6, -3, 0, 3, 6, 9].map(y => [0, y, 0]));
  assert(piers.every(l => l.frame.rectangle!.join() === '0,32,32,32'));
});
