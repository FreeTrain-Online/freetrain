// P9-07 embedded minimap (P9-D002): plan geometry, content, camera mapping, keys and the local switch.
import assert from 'node:assert/strict';
const assertEquals = (a: unknown, b: unknown) => assert.deepEqual(a, b);
import type { Snapshot } from '../src/generated/contracts.ts';
import { WorldSpace } from '../src/lib/map-geometry.ts';
import { mapSpace } from '../src/lib/map-space.ts';
import {
  centreOn, defaultOverviewPreference, fromOverview, loadOverviewPreference, overviewCell, overviewFeatures, overviewImage, overviewKey,
  overviewKeyStep, overviewKindAt, overviewPercent, overviewPlan, overviewPreferenceKey, overviewSize, overviewViewport, resolveOverviewPreference,
  saveOverviewPreference, toOverview,
} from '../src/lib/map-overview.ts';

const load = async (path: string) => JSON.parse(await Deno.readTextFile(new URL(path, import.meta.url))) as Snapshot;
const city = await load('../../protocol/fixtures/snapshot-city.json');
const passengers = await load('./fixtures/passenger-feedback.snapshot.json');
const heat = await load('./fixtures/city-heat-v16.json.snapshot.json');
const canonical = await load('../../protocol/fixtures/snapshot-canonical.json');
const boundary = await load('../../protocol/fixtures/snapshot-numeric-boundary.json');
const close = (a: number, b: number, label: string) => assert(Math.abs(a - b) < 1e-9, `${label}: ${a} != ${b}`);

Deno.test('the plan lays every H/V cell out as the quarter view does, two columns by one row, edges trimmed', () => {
  for (const read of [city, passengers, heat]) {
    const plan = overviewPlan(read), space = new WorldSpace(read.map.width, read.map.height, read.map.levels);
    assertEquals([plan.columns, plan.rows], [2 * read.map.width - 1, read.map.height]);
    assertEquals(plan.referenceZ, read.terrain?.waterLevel ?? 0);
    for (let v = 0; v < read.map.height; v++) for (let h = 0; h < read.map.width; h++) {
      assertEquals(overviewCell(plan, read, space.location({ h, v, z: 0 })), { column: 2 * h + (v & 1) - 1, row: v });
    }
  }
});

Deno.test('the camera maps onto the plan at the reference level, and back', () => {
  for (const read of [passengers, heat, boundary]) {
    const plan = overviewPlan(read), space = mapSpace(read.map);
    for (const p of [...space.ground()].filter((_, i) => i % 97 === 0)) {
      // A camera centred on the cell's ground at the reference level sits in the middle of its painted row.
      const c = space.center({ ...p, z: plan.referenceZ }), cell = overviewCell(plan, read, p), at = toOverview(plan, c);
      if (read.map.coordinateSystem === 'hv') { close(at.u, cell.column + 1, 'u'); close(at.v, cell.row + .5, 'v'); }
      // Every plan pixel of an H/V world is drawn: no ragged edge columns.
      const back = fromOverview(plan, at); close(back.x, c.x, 'x'); close(back.y, c.y, 'y');
    }
  }
});

Deno.test('the viewport rectangle and click-to-centre agree, including beside a panel', () => {
  const plan = overviewPlan(passengers);
  for (const zoom of [.5, 1, 1.5, 4]) for (const point of [{ u: 0, v: 0 }, { u: 40.5, v: 17.25 }, { u: plan.columns, v: plan.rows }]) {
    const camera = centreOn(plan, point, { x: 123, y: -45, zoom }, 1000, 600), rect = overviewViewport(plan, camera, 1000, 600);
    close(rect.u + rect.width / 2, point.u, 'centre u'); close(rect.v + rect.height / 2, point.v, 'centre v');
    close(rect.width, 1000 / zoom / 16, 'width'); close(rect.height, 600 / zoom / 8, 'height');
    assertEquals(camera.zoom, zoom);
    // Beside a panel the point goes to the unobscured centre, as Move does.
    const beside = centreOn(plan, point, camera, 1000, 600, { x: 300, y: 300 });
    const shown = toOverview(plan, { x: beside.x + (300 - 500) / zoom, y: beside.y });
    close(shown.u, point.u, 'beside u'); close(shown.v, point.v, 'beside v');
  }
});

Deno.test('content: water and graded land, roads, rails, buildings and stations in flat colours', () => {
  const { plan, pixels } = overviewImage(passengers);
  const kinds = new Set<string>();
  for (let row = 0; row < plan.rows; row++) for (let column = 0; column < plan.columns; column++) kinds.add(overviewKindAt(pixels, plan, column, row));
  for (const kind of ['land', 'rail', 'building', 'station']) assert(kinds.has(kind), kind);
  // Every feature cell shows its kind or a later one (stations over buildings over rails over roads).
  const order = ['road', 'rail', 'building', 'station'];
  for (const { kind, cells } of overviewFeatures(passengers)) for (const p of cells) {
    // A cell on the trimmed edge keeps only its inner column.
    const c = overviewCell(plan, passengers, p), shown = overviewKindAt(pixels, plan, Math.max(0, c.column), c.row);
    assert(order.indexOf(shown) >= order.indexOf(kind), `${kind} at ${JSON.stringify(p)} shows ${shown}`);
  }
  const features = Object.fromEntries(overviewFeatures(passengers).map(f => [f.kind, f.cells.length]));
  // Platform voxels are part of their station; the other 21 of the 29 rail voxels stay rail.
  assert(features.rail === 21 && features.station >= 10 && features.building >= 1, JSON.stringify(features));
  // Water below the water level; land above it, darker and browner with height.
  const w = heat.map.width, water = heat.terrain!.cells.findIndex(c => c.ground < heat.terrain!.waterLevel);
  const heatImage = overviewImage(heat);
  if (water >= 0) assertEquals(overviewKindAt(heatImage.pixels, heatImage.plan, Math.max(0, 2 * (water % w) + (Math.floor(water / w) & 1) - 1), Math.floor(water / w)), 'water');
  for (let row = 0; row < heatImage.plan.rows; row++) for (let column = 0; column < heatImage.plan.columns; column++) assert(overviewKindAt(heatImage.pixels, heatImage.plan, column, row) !== 'empty');
  const dry = heat.terrain!.cells.findIndex(c => c.ground >= heat.terrain!.waterLevel);
  assertEquals(overviewKindAt(heatImage.pixels, heatImage.plan, Math.max(0, 2 * (dry % w) + (Math.floor(dry / w) & 1) - 1), Math.floor(dry / w)), 'land');
});

Deno.test('reference worlds draw their tracks', () => {
  for (const read of [canonical, boundary]) {
    const { plan, pixels } = overviewImage(read);
    assert(read.tracks.length > 0);
    for (const t of read.tracks) {
      const c = overviewCell(plan, read, t.position), kind = overviewKindAt(pixels, plan, Math.max(0, c.column), c.row);
      assert(kind === 'rail' || kind === 'building' || kind === 'station', `${JSON.stringify(t.position)}: ${kind}`);
    }
  }
  const plan = overviewPlan(boundary);
  assert(Number.isInteger(plan.columns) && Number.isInteger(plan.rows) && plan.columns > 0 && plan.rows > 0);
});

Deno.test('the cache key follows world, terrain geometry and drawn structures, not clock ticks or train movement', () => {
  const key = overviewKey(passengers);
  // Clock ticks and session revision advances alone never rebuild the minimap.
  assertEquals(overviewKey({ ...passengers, tick: String(BigInt(passengers.tick) + 1n), revision: String(BigInt(passengers.revision) + 1n) }), key);
  // Train moves bump mixed.geometryRevision and move traffic.car between rail voxels without changing drawn features.
  const voxels = passengers.mixed!.voxels;
  const movedVoxels = voxels.map(v => v.traffic?.rail ? { ...v, traffic: { ...v.traffic, car: v.traffic.car ? null : { definition: v.traffic.rail.definition, trainId: '1', carId: '2' } } } : v);
  assertEquals(overviewKey({
    ...passengers,
    revision: String(BigInt(passengers.revision) + 5n),
    mixed: { ...passengers.mixed!, geometryRevision: String(BigInt(passengers.mixed!.geometryRevision) + 5n), voxels: movedVoxels },
  }), key);
  // World replacement, terrain edits, and structural edits (rails/buildings/stations) invalidate the key.
  assert(overviewKey({ ...passengers, worldEpoch: passengers.worldEpoch + '0' }) !== key);
  assert(overviewKey({ ...passengers, terrain: { ...passengers.terrain!, geometryRevision: String(BigInt(passengers.terrain!.geometryRevision) + 1n) } }) !== key);
  assert(overviewKey({ ...passengers, mixed: { ...passengers.mixed!, voxels: voxels.slice(0, -1) } }) !== key);
  assert(overviewKey({ ...passengers, mixed: { ...passengers.mixed!, city: { ...passengers.mixed!.city!, structures: passengers.mixed!.city!.structures.slice(0, -1) } } }) !== key);
  assert(overviewKey({ ...passengers, mixed: { ...passengers.mixed!, stationGraph: { ...passengers.mixed!.stationGraph!, buildings: passengers.mixed!.stationGraph!.buildings.slice(0, -1) } } }) !== key);
  // Reference worlds ignore clock/revision-only ticks but invalidate when tracks change.
  const refKey = overviewKey(canonical);
  assertEquals(overviewKey({ ...canonical, tick: String(BigInt(canonical.tick) + 1n), revision: String(BigInt(canonical.revision) + 1n) }), refKey);
  assert(overviewKey({ ...canonical, tracks: canonical.tracks.slice(0, -1) }) !== refKey);
});

Deno.test('keyboard: arrows move a sixteenth, Shift a quarter, Home the middle; clamped to the plan', () => {
  const plan = overviewPlan(passengers), at = { u: 60, v: 30 };
  assertEquals(overviewKeyStep(plan, 'ArrowRight', false, at), { u: 60 + plan.columns / 16, v: 30 });
  assertEquals(overviewKeyStep(plan, 'ArrowUp', false, at), { u: 60, v: 30 - plan.rows / 16 });
  assertEquals(overviewKeyStep(plan, 'ArrowLeft', true, at), { u: 60 - plan.columns / 4, v: 30 });
  assertEquals(overviewKeyStep(plan, 'ArrowDown', true, at), { u: 60, v: 30 + plan.rows / 4 });
  assertEquals(overviewKeyStep(plan, 'Home', false, at), { u: plan.columns / 2, v: plan.rows / 2 });
  assertEquals(overviewKeyStep(plan, 'ArrowLeft', true, { u: 1, v: 1 }), { u: 0, v: 1 });
  assertEquals(overviewKeyStep(plan, 'ArrowDown', true, { u: 1, v: plan.rows - 1 }), { u: 1, v: plan.rows });
  assertEquals(overviewKeyStep(plan, 'Enter', false, at), undefined);
  assertEquals(overviewPercent(plan, { u: plan.columns / 2, v: plan.rows / 4 }), { x: 50, y: 25 });
  assertEquals(overviewPercent(plan, { u: -5, v: plan.rows * 2 }), { x: 0, y: 100 });
});

Deno.test('the minimap keeps the world aspect inside its box', () => {
  const plan = overviewPlan(passengers), size = overviewSize(plan, 240, 160);
  assert(size.width <= 240 && size.height <= 160 && (size.width === 240 || size.height === 160));
  close(Math.round(size.width / size.height * 10), Math.round(plan.columns * 16 / (plan.rows * 8) * 10), 'aspect');
  assertEquals(overviewSize({ ...plan, columns: 2001, rows: 4 }, 240, 160).height, 24);
});

Deno.test('Show minimap is local, default on and falls back on its own', () => {
  const store = new Map<string, string>(), storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assertEquals(defaultOverviewPreference, { visible: true });
  assertEquals(loadOverviewPreference(storage), { visible: true });
  assert(saveOverviewPreference({ visible: false }, storage));
  assertEquals(JSON.parse(store.get(overviewPreferenceKey)!), { visible: false });
  assertEquals(loadOverviewPreference(storage), { visible: false });
  store.set(overviewPreferenceKey, JSON.stringify({ visible: 'no' }));
  assertEquals(loadOverviewPreference(storage), { visible: true });
  store.set(overviewPreferenceKey, '{corrupt');
  assertEquals(loadOverviewPreference(storage), { visible: true });
  assertEquals(resolveOverviewPreference(null), { visible: true });
  assertEquals(saveOverviewPreference({ visible: true }, { setItem: () => { throw new Error('quota'); } }), false);
});
