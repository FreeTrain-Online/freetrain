import { bundledCatalog } from './helpers/prepared-content.ts';
// P9-06 map view options: replays the P9-02 heightCut, pan and option fixtures through production code,
// and the rendering/picking galleries for the cut boundary and hidden trees.
import assert from 'node:assert/strict';
import {
  defaultMapViewOptions, formatHeightCut, heightCutLabel, heightCutLabels, heightCutWheelStep, loadMapViewOptions, mapStepKey,
  mapViewOptionsKey, panAccel, panStep, resolveMapViewOptions, saveMapViewOptions, stepHeightCut,
} from '../src/lib/map-view-options.ts';
import { createWheelClassifier } from '../src/lib/map-input.ts';
import { FrameMeter } from '../src/lib/frame-meter.ts';
import { TerrainScene } from '../src/lib/terrain-renderer.ts';
import { RecipeImageCache, type RenderCatalog, type Variant } from '../src/lib/content-recipes.ts';
import { landPropertyArt } from '../src/lib/land-property-art.ts';
import { WorldSpace } from '../src/lib/map-geometry.ts';
import { immutable, parseMessageValue } from '../src/lib/protocol.ts';
import { validSnapshot } from '../src/lib/world-identity.ts';
import type { Snapshot } from '../src/generated/contracts.ts';

type Case = { id: string; classification: string; input: Record<string, any>; expected: { source: any; adapted?: any }; decisions?: string[] };
const fixtures = JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/workflow-fixtures.json', import.meta.url)));
const group = (name: string) => fixtures.groups[name].cases as Case[];
const ja = JSON.parse(await Deno.readTextFile(new URL('../src/locales/ja/app.json', import.meta.url)));
const en = JSON.parse(await Deno.readTextFile(new URL('../src/locales/en/app.json', import.meta.url)));

Deno.test('height-cut labels, initial cut and step bounds match every P9-02 label case', () => {
  const cases = group('heightCut');
  for (const c of cases.filter(c => c.input.kind === 'labels')) {
    const port = heightCutLabels(c.input.z, c.input.water).map(({ height, label }) => ({ height, text: formatHeightCut(label, ja) }));
    assert.deepEqual(port, c.expected.source.labels, c.id);
  }
  const initial = cases.find(c => c.id === 'initial-cut')!;
  assert.equal(initial.input.z - 1, initial.expected.source.cut); // MapView resets the cut to levels-1 per world epoch
  assert.equal(formatHeightCut(heightCutLabel(initial.expected.source.cut, initial.input.z, initial.input.water), ja), initial.expected.source.label);
  assert.equal(formatHeightCut(heightCutLabel(11, 12, 2), en), 'None');
  assert.equal(formatHeightCut(heightCutLabel(2, 12, 2), en), 'Surface');
  assert.equal(formatHeightCut(heightCutLabel(0, 12, 2), en), '-2');
  const slider = cases.find(c => c.id === 'slider')!;
  assert.deepEqual([stepHeightCut(0, -1, slider.input.z), stepHeightCut(slider.input.z - 1, 1, slider.input.z)], [slider.expected.source.minimum, slider.expected.source.maximum]);
});

Deno.test('Shift+wheel and Alt/Option step keys replay the P9-D008 wheel and key cases', () => {
  for (const c of group('heightCut').filter(c => c.input.kind === 'wheel')) {
    let cut = c.input.start, zoom = 0;
    const cuts: number[] = [], classify = createWheelClassifier();
    c.input.events.forEach((e: { wheelDelta: number; shift: boolean }, i: number) => {
      // Win32 Delta>0 (away from the user) is DOM deltaY<0.
      const event = { deltaX: 0, deltaY: -e.wheelDelta, deltaMode: 0, shiftKey: e.shift, ctrlKey: false, metaKey: false, altKey: false };
      const step = heightCutWheelStep(event);
      if (step !== undefined) cut = stepHeightCut(cut, step, c.input.z);
      else if (event.deltaY && classify(event, i * 1000) === 'zoom') zoom++;
      cuts.push(cut);
    });
    assert.deepEqual({ cuts, mapZoomSteps: zoom }, c.expected.adapted, c.id);
  }
  // Chromium/WebKit report Shift+wheel on a mouse as horizontal scrolling.
  assert.equal(heightCutWheelStep({ deltaX: 120, deltaY: 0, shiftKey: true, ctrlKey: false, metaKey: false, altKey: false }), 1);
  assert.equal(heightCutWheelStep({ deltaX: 0, deltaY: -4, shiftKey: true, ctrlKey: true, metaKey: false, altKey: false }), undefined);
  const parse = (k: string) => {
    const parts = k.split('+'), key = k.endsWith('++') ? '+' : parts.at(-1)!, mods = k.endsWith('++') ? parts.slice(0, -2) : parts.slice(0, -1);
    return { key, code: key === '-' ? 'Minus' : 'Equal', altKey: mods.includes('Alt'), ctrlKey: mods.includes('Ctrl'), metaKey: false };
  };
  for (const c of group('heightCut').filter(c => c.input.kind === 'keys')) {
    let cut = c.input.start, zoom = 0, browser = 0;
    const cuts: number[] = [];
    for (const k of c.input.keys) {
      const action = mapStepKey(parse(k));
      if (action === 'cutUp' || action === 'cutDown') cut = stepHeightCut(cut, action === 'cutUp' ? 1 : -1, c.input.z);
      else if (action) zoom++;
      else browser++;
      cuts.push(cut);
    }
    assert.deepEqual({ cuts, mapZoomSteps: zoom, browserZoomSteps: browser }, c.expected.adapted, c.id);
  }
  // macOS Option changes the typed character; the physical key still steps.
  assert.equal(mapStepKey({ key: '–', code: 'Minus', altKey: true, ctrlKey: false, metaKey: false }), 'cutDown');
  assert.equal(mapStepKey({ key: '≠', code: 'Equal', altKey: true, ctrlKey: false, metaKey: false }), 'cutUp');
  assert.equal(mapStepKey({ key: '-', code: 'Minus', altKey: false, ctrlKey: false, metaKey: true }), undefined);
});

Deno.test('drag pan replays every P9-02 pan case with the P9-F008 correction', () => {
  for (const c of group('pan')) {
    const start = { x: 0, y: 0 }, accel = panAccel({ ctrlKey: c.input.ctrl, shiftKey: c.input.shift });
    let scroll = c.input.scroll as [number, number];
    const moves = (c.input.moves as [number, number][]).map(([x, y]) => {
      const step = panStep(start, { x, y }, accel);
      // MapView: camera = press camera - offset / zoom; back within 5 px the view stays put.
      if (step.panned) scroll = [c.input.scroll[0] - step.dx, c.input.scroll[1] - step.dy];
      return { panned: step.panned, scroll: [...scroll] };
    });
    const release = panStep(start, { x: c.input.release[0], y: c.input.release[1] }, accel);
    const expected = c.expected.adapted ?? c.expected.source;
    if (c.id === 'pan-clamp-high') {
      // P9-06-A05: the port camera is not clamped to the AutoScroll range (free camera since P3-05).
      assert.deepEqual(moves, [{ panned: true, scroll: [4000, 805] }]);
      assert.deepEqual(expected.moves, [{ panned: true, scroll: [4000, 800] }]);
    } else assert.deepEqual(moves, expected.moves, c.id);
    assert.equal(release.panned, expected.release.panned, c.id);
    // A release that pans suppresses the click; otherwise the button clicks.
    assert.equal(expected.release.click === null, release.panned, c.id);
  }
});

Deno.test('the hide-trees option is local, default off and falls back per field; drawing ranges are not ported', () => {
  const options = group('options');
  const trees = options.find(c => c.id === 'opt-hide-trees')!;
  assert.equal(trees.expected.source.default, false);
  assert.equal(trees.expected.adapted.scope, 'local');
  assert.equal(defaultMapViewOptions[trees.expected.adapted.preference as keyof typeof defaultMapViewOptions], trees.expected.adapted.default);
  // P9-06-A07: the source drawBoundingBox case stays in the P9-02 record; the port has no such preference.
  assert.equal(options.find(c => c.id === 'opt-draw-bounding-box')!.expected.source.default, false);
  assert(!('boundingBoxes' in defaultMapViewOptions));
  const store = new Map<string, string>(), storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => void store.set(k, v) };
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'changing' });
  assert(saveMapViewOptions({ hideTrees: true, showPassengers: false, frameRate: true, weatherEffects: 'alwaysSunny' }, storage));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: true, showPassengers: false, frameRate: true, weatherEffects: 'alwaysSunny' });
  assert(saveMapViewOptions({ hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'alwaysRainy' }, storage));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'alwaysRainy' });
  assert(saveMapViewOptions({ hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'alwaysSnowy' }, storage));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'alwaysSnowy' });
  // A preference stored by an earlier version keeps its fields; the retired boundingBoxes field is dropped,
  // legacy boolean weatherEffects maps false -> alwaysSunny and true/missing -> changing.
  store.set(mapViewOptionsKey, JSON.stringify({ boundingBoxes: true, hideTrees: true }));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: true, showPassengers: true, frameRate: false, weatherEffects: 'changing' });
  store.set(mapViewOptionsKey, JSON.stringify({ hideTrees: false, frameRate: false, weatherEffects: false }));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'alwaysSunny' });
  store.set(mapViewOptionsKey, JSON.stringify({ hideTrees: false, frameRate: false, weatherEffects: true }));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'changing' });
  store.set(mapViewOptionsKey, JSON.stringify({ hideTrees: false, frameRate: false, weatherEffects: 'fog' }));
  assert.deepEqual(loadMapViewOptions(storage), { hideTrees: false, showPassengers: true, frameRate: false, weatherEffects: 'changing' });
  // Passengers are on unless switched off here.
  store.set(mapViewOptionsKey, JSON.stringify({ showPassengers: false }));
  assert.deepEqual(loadMapViewOptions(storage), { ...defaultMapViewOptions, showPassengers: false });
  store.set(mapViewOptionsKey, JSON.stringify({ showPassengers: 'no' }));
  assert.deepEqual(loadMapViewOptions(storage), defaultMapViewOptions);
  store.set(mapViewOptionsKey, '{corrupt');
  assert.deepEqual(loadMapViewOptions(storage), defaultMapViewOptions);
  assert.deepEqual(resolveMapViewOptions(null), defaultMapViewOptions);
  assert.equal(saveMapViewOptions(defaultMapViewOptions, { setItem: () => { throw new Error('quota'); } }), false);
});

// ---- Rendering and picking galleries --------------------------------------------------------

const cityCatalog = bundledCatalog() as RenderCatalog;
const catalog = landPropertyArt(cityCatalog);
const cache = () => new RecipeImageCache(async media => { const b = Object.values(cityCatalog.surfaceSets).flatMap(Object.values).find(b => b.image.url === media.url)!; return { image: {} as CanvasImageSource, width: b.width, height: b.height }; });
const day: Variant = { season: 'spring', night: false };
const view = { x: 0, y: 0, zoom: 1 };
const terrainFixture = JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-terrain.json', import.meta.url))) as Snapshot;
function column(levels: number, water: number, ground: number): Snapshot {
  const s = structuredClone(terrainFixture);
  s.map.width = 1; s.map.height = 1; s.map.levels = levels; s.entities = []; s.terrain!.occupants = []; s.terrain!.waterLevel = water;
  s.terrain!.cells = [{ ground, surface: 'cut' }];
  const request = JSON.parse(s.terrain!.provenance.requestJson); request.Dimensions = { H: 1, V: 1, Z: levels }; request.WaterLevel = water;
  s.terrain!.provenance.requestJson = JSON.stringify(request); return s;
}

Deno.test('the frame meter reports repaints per second, mean paint cost and the longest frame gap', () => {
  const meter = new FrameMeter(500);
  assert.equal(meter.frame(0), undefined);
  // Thirty 16 ms frames, a repaint in every other one, then one 120 ms stall.
  let now = 0;
  for (let i = 1; i <= 30; i++) { now = i * 16; assert.equal(meter.frame(now), undefined); if (i % 2) meter.draw(4); }
  now += 120;
  const stats = meter.frame(now)!;
  assert.deepEqual(stats, { fps: 15 * 1000 / 600, paintMs: 4, worstMs: 120 });
  // An idle window reports no repaints rather than the display rate.
  for (let i = 1; i <= 32; i++) { const s = meter.frame(now + i * 16); if (s) { assert.deepEqual(s, { fps: 0, paintMs: 0, worstMs: 16 }); break; } }
  // After a reset (hidden page), the gap across the pause is not reported as a stall.
  meter.reset(); meter.frame(10_000);
  for (let i = 1; i <= 40; i++) { const s = meter.frame(10_000 + i * 16); if (s) { assert.equal(s.worstMs, 16); break; } }
});
Deno.test('the inclusive 0..cut boundary and the underground chip replay the P9-02 draw cases', async () => {
  for (const c of group('heightCut').filter(c => c.input.kind === 'draw')) {
    const read = column(c.input.z, c.input.water, c.input.ground);
    assert(validSnapshot(read), c.id);
    const scene = await TerrainScene.prepare(read, catalog, cache(), day, c.input.cut);
    const terrain = scene.operations.filter(op => op.target.kind === 'terrain');
    const [low, high] = c.expected.source.levels as [number, number];
    assert(terrain.length > 0, c.id);
    // Nothing above the cut and nothing below the source's first drawn level.
    assert(terrain.every(op => op.target.position.z >= low && op.target.position.z <= high), c.id);
    const chip = terrain.filter(op => op.target.kind === 'terrain' && op.target.surface === 'underground');
    assert.deepEqual([...new Set(chip.map(op => op.target.position.z))], c.expected.source.underGroundChipAt === null ? [] : [c.expected.source.underGroundChipAt], c.id);
    if (chip.length) assert.equal(scene.pick({ x: 16, y: 8 - 16 * c.input.cut }, view)?.kind === 'terrain' && scene.pick({ x: 16, y: 8 - 16 * c.input.cut }, view)?.surface, 'underground', c.id);
    // The chip is a fill over its outline.
    if (chip.length) assert.deepEqual(chip.map(op => 'color' in op && op.color), ['#808080', '#878fa3'], c.id);
    // The ground at exactly the cut is drawn (inclusive), never the underground chip.
    if (c.input.cut === c.input.ground) assert(terrain.some(op => op.target.position.z === c.input.ground && op.target.kind === 'terrain' && op.target.surface !== 'underground'), c.id);
  }
});

Deno.test('top-down picking probes (x-z, y+z, z) from the cut, as the P9-02 pick-order case', () => {
  const c = group('heightCut').find(c => c.id === 'pick-order')!;
  const space = new WorldSpace(200, 200, 16), base = { x: c.input.x, y: c.input.y, z: 0 }, point = space.center(base);
  const probes: number[][] = [];
  for (let z = c.input.cut; z >= 0; z--) { const p = space.pick(point, z); probes.push([p.x, p.y, p.z]); }
  assert.deepEqual(probes, c.expected.source.probes);
});

const forestBefore = immutable(parseMessageValue(JSON.parse(await Deno.readTextFile(new URL('./fixtures/forest.snapshot.json', import.meta.url)))) as Snapshot);

Deno.test('hidden trees remove only tree sprites and pick exactly like a world without trees', async () => {
  const read = structuredClone(forestBefore) as Snapshot, bare = structuredClone(forestBefore) as Snapshot;
  for (const o of bare.terrain!.occupants) if (o.forest) o.forest.trees = [];
  const forested = read.terrain!.occupants.filter(o => o.forest && o.forest.trees.length);
  assert(forested.length > 0);
  for (const season of ['spring', 'winter'] as const) for (const night of [false, true]) {
    const shown = await TerrainScene.prepare(read, catalog, cache(), { season, night }, 15);
    const hidden = await TerrainScene.prepare(read, catalog, cache(), { season, night, hideTrees: true }, 15);
    const without = await TerrainScene.prepare(bare, catalog, cache(), { season, night }, 15);
    const trees = (s: TerrainScene) => s.operations.filter(op => 'layer' in op && op.layer.frame.key.startsWith('tree/'));
    assert(trees(shown).length > 0);
    assert.equal(trees(hidden).length, 0);
    // Ground frames and everything else stay (MountainVoxel.drawGround still runs).
    assert.deepEqual(hidden.operations.map(op => JSON.stringify(op.target)), without.operations.map(op => JSON.stringify(op.target)));
    let differs = false;
    for (const op of trees(shown)) {
      if (!('layer' in op)) continue;
      const l = op.layer, [x, y, z] = l.position, [ax, ay] = l.frame.anchor!, mask = catalog.masks[l.frame.masks![`${season}/${night ? 'night' : 'day'}`]];
      for (let row = 0; row < mask.length; row += 2) for (let col = 0; col < mask[row].length; col += 2) {
        const p = { x: 16 * (x + y) - ax + col + .5, y: 8 * (y - x) - 16 * z - ay + row + .5 };
        assert.deepEqual(hidden.pick(p, view), without.pick(p, view));
        if (mask[row][col] === '1' && JSON.stringify(shown.pick(p, view)) !== JSON.stringify(hidden.pick(p, view))) differs = true;
      }
    }
    assert(differs, 'a visible tree pixel picks the tree only while trees are shown');
  }
  // Hidden trees change the scene identity, so the map re-prepares instead of reusing shown-tree columns.
  const a = await TerrainScene.prepare(read, catalog, cache(), day, 15), b = await TerrainScene.prepare(read, catalog, cache(), { ...day, hideTrees: true }, 15, a);
  assert.notEqual(a.cacheIdentity, b.cacheIdentity);
});

