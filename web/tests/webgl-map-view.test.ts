import { bundledCatalog } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import { TerrainScene, type TerrainOperation } from '../src/lib/terrain-renderer.ts';
import { composeTrain, RecipeImageCache, type RenderCatalog, type Variant, type View } from '../src/lib/content-recipes.ts';
import { TerrainOperationIndex } from '../src/lib/terrain-operation-index.ts';
import { WebGLMapView, type CarLayer } from '../src/lib/webgl-map-view.ts';
import { colorBytes, colorWord, instanceKind, instanceWords, noMask, slotWords, SpriteAtlas } from '../src/lib/webgl-sprites.ts';
import { immutable } from '../src/lib/protocol.ts';
import { shareSnapshotValidation } from '../src/lib/world-identity.ts';
import { shareTerrainValidation } from '../src/lib/terrain-state.ts';
import { trainSceneFixture } from './helpers/train-scene.ts';
import { addCity, cityScene, fixedDefinitions } from './helpers/city-scene.ts';
import type { Snapshot } from '../src/generated/contracts.ts';

const catalog = bundledCatalog() as RenderCatalog;
const fleet = JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-fleet.json', import.meta.url))) as Snapshot;
const day: Variant = { season: 'spring', night: false };
const images = () => new RecipeImageCache(async media => {
  const b = Object.values(catalog.surfaceSets).flatMap(Object.values).find(b => b.image.url === media.url)!;
  return { image: { url: media.url } as unknown as CanvasImageSource, width: b.width, height: b.height };
});

type Draw = { target: 'screen' | 'slots'; words: Uint32Array; stride: number };
type Placed = { layer: number; u: number; v: number; width: number; height: number; pixels: unknown };
/** A WebGL2 context that keeps what buffers and textures hold and what each draw reads. */
function recorder() {
  const buffers = new Map<object, Uint32Array>(), textures = new Map<object, Placed[]>(), draws: Draw[] = [];
  let buffer: object | null = null, layers: object | null = null, frame: object | null = null, stride = 0, offset = 0;
  const calls: Record<string, unknown> = {
    createBuffer: () => ({}), createTexture: () => ({}), createFramebuffer: () => ({}), createVertexArray: () => ({}), createProgram: () => ({}), createShader: () => ({}),
    getProgramParameter: () => true, isContextLost: () => false, getUniformLocation: () => ({}),
    bindBuffer: (_: number, b: object) => { buffer = b; },
    bufferData: (_: number, bytes: number) => { buffers.set(buffer!, new Uint32Array(bytes / 4)); },
    bufferSubData: (_: number, at: number, data: Uint32Array, first: number, length: number) => {
      const held = buffers.get(buffer!)!; assert(at / 4 + length <= held.length, 'an update must fit its buffer');
      held.set(data.subarray(first, first + length), at / 4);
    },
    bindTexture: (kind: string, t: object | null) => { if (kind === 'TEXTURE_2D_ARRAY') layers = t; },
    deleteTexture: (t: object) => { textures.delete(t); }, deleteBuffer: (b: object) => { buffers.delete(b); },
    bindFramebuffer: (_: number, f: object | null) => { frame = f; },
    texStorage3D: () => { textures.set(layers!, []); },
    texSubImage3D: (_t: number, _l: number, u: number, v: number, layer: number, width: number, height: number, _d: number, _f: number, _k: number, pixels: unknown) => {
      textures.get(layers!)!.push({ layer, u, v, width, height, pixels });
    },
    vertexAttribPointer: (i: number, _s: number, _t: number, _n: boolean, s: number, at: number) => { if (i === 0) { stride = s / 4; offset = at / 4; } },
    drawArraysInstanced: (_m: number, _f: number, _c: number, count: number) => {
      draws.push({ target: frame ? 'slots' : 'screen', stride, words: buffers.get(buffer!)!.slice(offset, offset + count * stride) });
    },
  };
  const gl = new Proxy(calls, { get: (t, k) => k in t ? t[k as string] : /^[A-Z0-9_]+$/.test(String(k)) ? k : () => {} });
  const canvas = { width: 0, height: 0, getContext: () => gl } as unknown as HTMLCanvasElement;
  const placed = (layer: number, u: number, v: number) => {
    const at = textures.get(layers!)!.find(p => p.layer === layer && u >= p.u && u < p.u + p.width && v >= p.v && v < p.v + p.height);
    assert(at, 'an instance must point at placed pixels'); return at;
  };
  /** The instances as what they show, wherever the atlas holds their pixels. */
  const read = ({ words, stride }: Draw) => Array.from({ length: words.length / stride }, (_, i) => {
    const w = words.subarray(i * stride), f = new Float32Array(words.buffer, words.byteOffset + i * stride * 4, 2), kind = w[4] >> 8 & 255;
    const bytes = new Uint8Array(words.buffer, words.byteOffset + i * stride * 4 + 8, 8);
    const box = kind === instanceKind.polygon
      ? [Math.max(...bytes.filter((_, n) => n % 2 === 0)), Math.max(...bytes.filter((_, n) => n % 2 === 1))] : [w[2] & 0xffff, w[2] >>> 16];
    let art = '', mask = '';
    if (kind === instanceKind.sprite && w[2]) {
      const u = w[3] & 0xffff, v = w[3] >>> 16, at = placed(w[4] & 255, u, v);
      art = `${(at.pixels as { url: string }).url}@${u - at.u},${v - at.v}`;
    } else if (kind === instanceKind.polygon) art = [w[2], w[3], w[4] >> 16, w[6], w[7]].join();
    if (w[5] !== noMask && w[2]) {
      const at = placed((w[5] & 0xffff) >> 11, w[5] & 2047, w[5] >>> 16);
      // The shader reads a polygon's mask from two pixels outside its corners.
      if (kind === instanceKind.polygon) assert.deepEqual([at.width, at.height], [box[0] + 4, box[1] + 4]);
      mask = `${at.width},${at.height}:${(at.pixels as Uint8Array).filter((_, n) => n % 4 === 3).join('')}`;
    }
    return { x: f[0], y: f[1], width: box[0], height: box[1], kind, art, mask };
  });
  return { canvas, draws, read, placed, live: () => ({ buffers: buffers.size, textures: textures.size }) };
}
const none: ReadonlySet<string> = new Set();
type Recorder = ReturnType<typeof recorder>;
const size = { width: 640, height: 400 };
function settle(map: WebGLMapView, view: View) {
  for (let n = 0; n < 5000; n++) if (map.prepare(view, size.width, size.height).settled && !map.prepare(view, size.width, size.height).pending) return;
  throw new Error('The map never settled');
}
/** What a frame shows within the view, in paint order. */
function shown(r: Recorder, map: WebGLMapView, view: View, hidden = none, cars: CarLayer[] = []) {
  r.draws.length = 0; map.paint(view, size.width, size.height, 1, hidden, cars);
  const [scene] = r.draws.filter(d => d.target === 'screen');
  return scene ? r.read(scene).filter(i => i.width && i.height &&
    view.x + (i.x + i.width) * view.zoom > 0 && view.y + (i.y + i.height) * view.zoom > 0 && view.x + i.x * view.zoom < size.width && view.y + i.y * view.zoom < size.height) : undefined;
}

Deno.test('a WebGL map patched by edits and pans holds exactly what a fresh one holds', async () => {
  for (const [width, height] of [[200, 100], [64, 72]]) {
    const cache = images(), world = cityScene(width, height);
    const building = (n: number) => fixedDefinitions.filter(d => d.sizeX === n && d.sizeY === n).sort((a, b) => b.minimumHeight - a.minimumHeight)[0];
    for (let v = 12, n = 0; v < height - 8; v += 12) for (let h = 6; h < width - 6; h += 9, n++) addCity(world, building(1 + n % 2), h, v, n % 5 === 4 ? 0 : undefined);
    let read = immutable(world), scene = await TerrainScene.prepare(read, catalog, cache, day, 31), local = 0;
    assert.equal(scene.boundedCells, width === 200);
    const r = recorder(), map = new WebGLMapView(r.canvas, scene, read.map), view = { x: -700, y: -60, zoom: 1 };
    const check = () => {
      const f = recorder(), fresh = new WebGLMapView(f.canvas, scene, read.map); settle(fresh, view);
      const expected = shown(f, fresh, view)!; assert(expected.length > 100);
      view.x -= 1; shown(r, map, view); view.x += 1;
      assert.deepEqual(shown(r, map, view), expected);
      const { operations, index, scene: current } = map.presentation!;
      assert.equal(current, scene); assert.deepEqual(index.operations, operations);
      operations.forEach((op, i) => { if (i % 37 === 0) assert.equal(index.position(op), i); });
    };
    settle(map, view); check();
    // The server advances both revisions with any change of the ground.
    const terrain = (next: Partial<NonNullable<Snapshot['terrain']>>) => { const geometryRevision = String(BigInt(read.revision) + 1n);
      return { terrain: { ...read.terrain!, ...next, geometryRevision }, mixed: { ...read.mixed!, geometryRevision } }; };
    const demolish = (id: string) => { const city = read.mixed!.city!; return { entities: read.entities!.filter(e => e.id !== id),
      mixed: { ...read.mixed!, city: { ...city, structures: city.structures.filter(b => b.id !== id), producers: city.producers.filter(p => p.ownerId !== id) } } }; };
    const seen = () => map.presentation!.operations.filter(op => op.target.kind !== 'terrain' && 'layer' in op).map(op => op.target.id!)
      .filter(id => read.mixed!.city!.structures.some(b => b.id === id && !b.construction.length));
    const whole = read;
    const edits: (() => object)[] = [
      () => { const op = map.presentation!.operations[map.presentation!.operations.length >> 1], at = scene.columnIndex(op); return terrain({ cells: read.terrain!.cells.map((c, i) => i === at ? { ...c, ground: 3 } : c) }); },
      () => demolish(seen()[seen().length >> 1]), () => demolish(seen()[0]),
      () => ({ entities: whole.entities, mixed: { ...whole.mixed!, geometryRevision: read.mixed!.geometryRevision } }),
      () => terrain({ cells: read.terrain!.cells.map((c, i) => i % 7 ? c : { ...c, ground: c.ground === 1 ? 0 : 1 }) }),
      () => ({}),
    ];
    for (const [n, edit] of edits.entries()) {
      const before = read; read = immutable({ ...read, revision: String(BigInt(read.revision) + 1n), ...edit() } as Snapshot);
      if (read.terrain === before.terrain) { shareTerrainValidation(before, read); shareSnapshotValidation(before, read); }
      const next = await TerrainScene.prepare(read, catalog, cache, day, 31, scene);
      // Half of the edits arrive while a pan is still being filled.
      if (n % 2) { view.x -= 420; view.y -= 40; map.prepare(view, size.width, size.height); }
      scene = next; map.setScene(scene);
      if (map.presentation!.scene === scene) local++;
      settle(map, view); check();
    }
    assert(local > 2, 'small edits must patch the map in place');
    // Another variant rebuilds everything, and nothing of the old maps stays behind.
    scene = await TerrainScene.prepare(read, catalog, cache, { season: 'winter', night: true }, 31, scene);
    map.setScene(scene); settle(map, view); check();
    assert(r.live().buffers <= 4 && r.live().textures <= 2, JSON.stringify(r.live()));
    map.dispose(); assert.deepEqual(r.live(), { buffers: 0, textures: 0 });
  }
});

Deno.test('moving cars leave the packed map, return to it, and are cut only where something covers them', async () => {
  const world = trainSceneFixture(fleet, catalog, catalog.renderRecipes.find(r => r.handler === 'train-composition' && new Set(composeTrain(catalog, r.id, 3)).size === 3)!), cache = images();
  const scene = await TerrainScene.prepare(world, catalog, cache, day, 5), r = recorder(), map = new WebGLMapView(r.canvas, scene, world.map);
  const cars = scene.operations.filter(op => op.target.kind === 'train'), b = scene.boundsFor(cars[1]), view = { x: 320 - b.left, y: 200 - b.top, zoom: 1 };
  settle(map, view);
  const all = shown(r, map, view)!, ids = cars.map(c => c.target.carId!);
  assert.equal(new Set(ids).size, 3);
  // Nothing changed: the browser keeps the last frame.
  assert.equal(shown(r, map, view), undefined);
  const without = shown(r, map, view, new Set(ids))!; assert.equal(without.length, all.length - 3);
  assert.equal(shown(r, map, view, new Set([ids[0]]))!.length, all.length - 1);
  // A publication while a car is away must not bring its sprite back, nor lose it.
  const next = await TerrainScene.prepare(immutable({ ...world, revision: '99' }), catalog, cache, day, 5, scene); map.setScene(next); settle(map, view);
  assert.deepEqual(shown(r, map, view, new Set(ids)), without);
  // Patched in place, though live ground edits rebuild: the columns that differ are named here.
  let latest = next, revision = 99;
  const publish = async (change: (s: Snapshot) => void, away = new Set(ids)) => {
    shown(r, map, view, away);
    const read = structuredClone(world), last = latest; read.revision = read.mixed!.geometryRevision = read.terrain!.geometryRevision = String(++revision); change(read);
    latest = await TerrainScene.prepare(immutable(read), catalog, cache, day, 5);
    const columns = Array.from({ length: 16 * 32 }, (_, i) => i).filter(i => JSON.stringify(latest.columnOperations(i)) !== JSON.stringify(last.columnOperations(i)));
    assert(columns.length > 0 && columns.length < 32); latest.changedColumns = () => columns;
    map.setScene(latest); assert.equal(map.presentation!.scene, latest, 'patched at once');
    const f = recorder(), fresh = new WebGLMapView(f.canvas, latest, world.map); settle(fresh, view);
    // The cars that were away are still away, and return where they now belong.
    assert.deepEqual(shown(r, map, view, away), shown(f, fresh, view, away)); assert.deepEqual(shown(r, map, view, new Set([ids[1]])), shown(f, fresh, view, new Set([ids[1]])));
    if (away.size) assert.deepEqual(shown(r, map, view), shown(f, fresh, view));
  };
  const before = scene.columnIndex(cars[0]) - 4 * 16, count = () => map.presentation!.operations.length, start = count();
  await publish(s => { s.terrain!.cells[before].ground = 3; }); assert.notEqual(count(), start);
  await publish(() => {}); assert.equal(count(), start);
  // Another art in the same place.
  await publish(s => { s.mixed!.fleet!.trains[0].cars[0].state.heading = 4; }); assert.equal(count(), start);
  await publish(() => {}, new Set()); assert.equal(count(), start);
  const present = map.presentation!, ground = present.operations.find(op => op.target.kind === 'terrain')!;
  const own = present.operations.filter((op): op is TerrainOperation => op.target.kind === 'train');
  assert.equal(shown(r, map, view, new Set(ids), [{ op: own[0], covers: [] }, { op: own[1], covers: [ground, ground] }, { op: { ...own[2] }, covers: [] }])!.length, without.length);
  assert.deepEqual(r.draws.map(d => [d.target, d.words.length / d.stride]), [['slots', 1], ['slots', 2], ['screen', r.draws[2].words.length / instanceWords], ['screen', 3]]);
  assert.equal(r.draws[0].stride, slotWords);
  assert.deepEqual(r.read(r.draws[3]).map(i => i.kind), [instanceKind.sprite, instanceKind.slot, instanceKind.sprite]);
  assert.deepEqual(shown(r, map, view), all);
});

Deno.test('operation indexes give the place of every operation, and map colors become bytes', async () => {
  const scene = await TerrainScene.prepare(cityScene(), catalog, images(), day, 31), index = new TerrainOperationIndex(scene, scene.operations);
  for (const column of [0, 7, 1200, 2399]) {
    const [start, end] = index.range(column); assert(end > start);
    assert.deepEqual(scene.operations.slice(start, end), scene.columnOperations(column));
    assert.equal(index.position(scene.operations[end - 1]), end - 1);
  }
  assert.deepEqual(colorBytes('#0f1807'), [15, 24, 7, 255]); assert.deepEqual(colorBytes('rgba(1, 2, 3, .5)'), [1, 2, 3, 128]);
  assert.deepEqual(colorBytes('transparent'), [0, 0, 0, 0]); assert.equal(colorWord('#ff0000'), 0xff0000ff);
  assert.throws(() => colorBytes('tomato'), /Unsupported map color/);
});

Deno.test('a full atlas grows without losing a sheet, and asks for a fresh start once crowded', () => {
  const r = recorder(), gl = r.canvas.getContext('webgl2')!, atlas = new SpriteAtlas(gl), sheets = Array.from({ length: 9 }, (_, i) => ({ url: `sheet ${i}` }));
  const places = sheets.map(sheet => atlas.place(sheet, 1500, 1000 + 1, () => sheet as unknown as TexImageSource));
  assert(atlas.crowded); assert.equal(new Set(places.map(p => [p.layer, p.u, p.v].join())).size, 9); assert.equal(r.live().textures, 1);
  places.forEach((p, i) => assert.equal(r.placed(p.layer, p.u + 1499, p.v + 1000).pixels, sheets[i]));
  assert.equal(atlas.place(sheets[3], 1500, 1001, () => { throw new Error('placed twice'); }), places[3]);
  assert.throws(() => atlas.place({}, 2049, 1, () => new Uint8Array()), /too large/);
});

Deno.test('WebGL2 that runs on the CPU is refused, so that the map stays on Canvas 2D', () => {
  const open = (renderer: string) => {
    const { canvas } = recorder(), gl = canvas.getContext('webgl2')!;
    const named = new Proxy(gl, { get: (t, k) => k === 'getParameter' ? (name: string) => name === 'RENDERER' ? renderer : undefined : t[k as keyof typeof t] });
    return () => new WebGLMapView({ width: 0, height: 0, getContext: () => named } as unknown as HTMLCanvasElement, {} as TerrainScene, { width: 1, height: 1 });
  };
  for (const name of ['ANGLE (Google, Vulkan 1.3.0 (SwiftShader Device (LLVM 10.0.0)), SwiftShader driver)', 'llvmpipe, or similar', 'ANGLE (Microsoft, Microsoft Basic Render Driver Direct3D11)', 'Apple Software Renderer'])
    assert.throws(open(name), /without a GPU/);
  for (const name of ['Apple GPU', 'WebKit WebGL', 'ANGLE (Apple, ANGLE Metal Renderer: Apple M1 Max)', 'Mesa Intel(R) UHD Graphics 620']) open(name)();
});
