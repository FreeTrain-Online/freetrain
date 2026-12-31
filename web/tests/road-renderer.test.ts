import { bundledCatalog } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import type { Definition, RailwayPreview } from '../src/generated/contracts.ts';
import { catalogPreviewLayers } from '../src/lib/catalog-preview.ts';
import { taskScene } from '../src/lib/task-preview.ts';
import { RecipeImageCache, variantKey, type RenderCatalog, type Variant } from '../src/lib/content-recipes.ts';
import { crossingCatalog, crossingId } from '../src/lib/crossing-art.ts';
import { RailwayRenderPlan } from '../src/lib/railway-renderer.ts';
import { roadDiagonalTile, roadMask, roadPreviewLayers, roadStyleMetadata, roadStyles } from '../src/lib/road-art.ts';
import { roadExtensions } from '../src/lib/road-extensions.ts';
import { clampRoadCarColor, roadCarAxis, roadCarCardColor, roadCarColorLabel, roadCarModel, roadCarPreviewLayers, roadCarTitle, roadCars } from '../src/lib/road-cars.ts';
import { messages } from '../src/lib/localization.ts';
import { TerrainScene } from '../src/lib/terrain-renderer.ts';
import { validSnapshot } from '../src/lib/world-identity.ts';
import { cityScene } from './helpers/city-scene.ts';
import { WorldSpace } from '../src/lib/map-geometry.ts';
import { addRail } from './helpers/station-scene.ts';

const catalog = bundledCatalog() as RenderCatalog;
const fixtures = JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/city-fixtures.json', import.meta.url)));
const media = new Map(Object.values(catalog.surfaceSets).flatMap(Object.values).map(b => [b.image.url, b]));
const images = new RecipeImageCache(async image => {
  const binding = media.get(image.url)!;
  return { image: {} as CanvasImageSource, width: binding.width, height: binding.height };
});
const [dh, diagonal, syosei, diagonalOneLane, a3] = roadStyles.map(s => s.definition);
const definitions = { dh, pc9801: a3, syosei };
const day: Variant = { season: 'spring', night: false };
const view = { x: 0, y: 0, zoom: 1 };
const roadOperations = (scene: TerrainScene) => scene.operations.filter(op => op.target.kind === 'railway' && op.target.component === 'road');

Deno.test('all 45 source road masks bind the exact saved style and crop in every seasonal light variant', () => {
  assert.equal(catalog.contributions!.filter(d => d.type === 'road').length, 5);
  assert.deepEqual(roadStyles.map(s => roadStyleMetadata(catalog, s.definition).lanes), [2, 2, 1, 1, 2]);
  // Only the port's own styles have a sheet for diagonal roads (STRETCH-DIAGONAL-ROADS). Their ordinary tiles are dh's and Syosei's.
  assert.equal(diagonal.contributionId, '{7685544B-1E5D-4434-8967-5FB5E6EFEE17}');
  assert.equal(diagonalOneLane.contributionId, '{FCD3E3F4-E7D2-4B91-9A80-D2E57BF8E98B}');
  assert.deepEqual(roadStyles.map(s => roadStyleMetadata(catalog, s.definition).diagonal), [false, true, false, true, false]);
  assert.equal(fixtures.groups.roads.cases.length, 45);
  const world = cityScene(1, 1);
  const owner = addRail(world, 0, 0);
  const voxel = world.mixed!.voxels[0];
  voxel.traffic!.rail = null;
  for (const { id, input, expected } of fixtures.groups.roads.cases) {
    const definition = definitions[id.split('-')[1] as keyof typeof definitions];
    const edges = expected.directions.reduce((bits: number, direction: number) => bits | (1 << direction), 0);
    assert.equal(roadMask(edges), input.mask);
    voxel.traffic!.road = { definition, edges };
    for (const season of ['spring', 'summer', 'autumn', 'winter'] as const) for (const night of [false, true]) {
      const variant = { season, night };
      const [op] = new RailwayRenderPlan(world, catalog, variant).operations(0, 31, 0, true, 2);
      assert('layer' in op);
      assert.deepEqual(op.target, { kind: 'railway', component: 'road', id: owner, position: voxel.position, definition });
      const { frame } = op.layer;
      assert.deepEqual(frame.rectangle, expected.crop, id);
      assert.deepEqual(frame.anchor, expected.anchor, id);
      const key = variantKey(variant);
      const rows = catalog.masks[frame.masks![key]];
      assert(rows.some(row => row.includes('1')) && rows.some(row => row.includes('0')), id);
      const source = catalog.surfaceSets[frame.surfaceSet!][key];
      assert.equal(source.image.sha256, catalog.surfaceSets[frame.surfaceSet!][variantKey({ season: 'spring', night })].image.sha256);
      assert.equal(source.sourcePath.split('/').at(-1), definition === dh ? 'road-2-15.png' :
        definition === syosei ? 'roads.png' : night ? 'a3road_n.png' : 'a3road_d.png');
    }
  }
});

Deno.test('road operations follow ground, precede Traffic overlays and share cut and alpha hit testing', async () => {
  const world = cityScene(1, 1), owner = addRail(world, 0, 0);
  const voxel = world.mixed!.voxels[0];
  voxel.traffic!.road = { definition: a3, edges: 16 };
  const poleId = '{DDF7F835-8100-45fd-8AE7-EC498796D387}';
  voxel.traffic!.accessory = { definition: { ...a3, contributionId: poleId, recipeId: poleId }, direction: 0 };
  const plan = new RailwayRenderPlan(world, catalog, day);
  assert.deepEqual(plan.operations(0, 31, 0, true, 2).map(op => op.target.kind === 'railway' && op.target.component),
    ['road', 'accessory', 'rail', 'accessory']);
  voxel.traffic!.accessory = null;
  voxel.traffic!.rail = null;
  assert(validSnapshot(world));
  const full = await TerrainScene.prepare(world, catalog, images, day, 31);
  const [op] = roadOperations(full);
  assert('layer' in op);
  assert.equal(full.operations.at(-1), op);
  const { frame } = op.layer, mask = catalog.masks[frame.masks!['spring/day']];
  for (const [dy, row] of mask.entries()) for (const [dx, opacity] of Array.from(row).entries()) {
    const point = { x: dx + .5, y: -32 - frame.anchor![1] + dy + .5 };
    assert.equal(full.pick(point, view)?.id === owner, opacity === '1');
  }
  assert.equal(roadOperations(await TerrainScene.prepare(world, catalog, images, day, 1)).length, 0);
  const flooded = structuredClone(world);
  flooded.terrain!.waterLevel = 3;
  assert.equal(roadOperations(await TerrainScene.prepare(flooded, catalog, images, day, 31)).length, 0);
  assert.equal(roadOperations(await TerrainScene.prepare(flooded, catalog, images, day, 2)).length, 1);
  const changed = structuredClone(world);
  changed.mixed!.voxels[0].traffic!.road!.edges = 17;
  const next = await TerrainScene.prepare(changed, catalog, images, day, 31, full);
  assert.deepEqual(next.changedColumns(full), [0]);
  const [updated] = roadOperations(next);
  assert('layer' in updated);
  assert.equal(updated.layer.frame.selector.connections, 5);
});

Deno.test('the catalog network and authority previews use the same per-style road sprites', () => {
  for (const { definition } of roadStyles) {
    const sample = catalogPreviewLayers(catalog, definition.recipeId);
    assert.equal(sample.length, 22);
    assert(sample.every(l => l.recipeId === definition.recipeId && l.frame.selector.connections > 0));
    assert.deepEqual(sample.filter(l => l.frame.selector.connections === 15).map(l => l.position), [[3, 0, 0]]);
  }
  const position = (x: number) => ({ x, y: 0, z: 2 });
  const at = (mask: number, definition: Definition) => ({ mask, definition });
  const cell = (x: number) => ({ position: position(x), roadCost: '0', createsCrossing: false,
    protectedByCar: false, beforePattern: null, afterPattern: null });
  const quote: RailwayPreview = {
    query: { expectedWorldEpoch: '1', expectedGeometryRevision: '2', expectedMinute: '0', expectedContentVersion: 'mixed-railway-content-1',
      action: 'lay', routing: 'source', infrastructure: 'road', from: position(0), to: position(3), roadDefinition: a3 },
    legal: true, reason: null, cost: '0', reverseBend: false, losses: [], addedPiers: [],
    cells: [
      { ...cell(0), beforeRoad: at(1, dh), afterRoad: at(3, dh) },
      { ...cell(1), afterRoad: at(10, a3) },
      { ...cell(2), beforeRoad: at(10, syosei), afterRoad: at(10, syosei) },
      { ...cell(3), beforeRoad: at(8, dh), afterRoad: at(8, dh) },
    ],
  };
  assert.deepEqual(roadPreviewLayers(catalog, quote, cityScene(1, 1), 0, 2, 0).map(l => [l.recipeId, l.frame.selector.connections]), [[a3.recipeId, 10], [dh.recipeId, 3]]);
  assert.equal(roadPreviewLayers(catalog, quote, cityScene(1, 1), 0, 1, 0).length, 0);
  assert.equal(roadPreviewLayers(catalog, quote, cityScene(1, 1), 0, 31, 3).length, 0);
  const removal: RailwayPreview = {
    ...quote, query: { ...quote.query, action: 'remove', roadDefinition: undefined },
    cells: [{ ...cell(0), beforeRoad: at(3, dh), afterRoad: at(1, dh) }, { ...cell(1), beforeRoad: at(10, a3) }],
  };
  assert.deepEqual(roadPreviewLayers(catalog, removal, cityScene(1, 1), 0, 2, 0).map(l => [l.recipeId, l.frame.selector.connections]), [[dh.recipeId, 1]]);
});

/** The masks of a road through these points: along an axis, or a staircase that starts along X. */
function network(...routes: [number, number][][]) {
  const masks = new Map<string, number>();
  const add = (x: number, y: number, bit: number) => masks.set(`${x},${y}`, (masks.get(`${x},${y}`) ?? 0) | bit);
  for (const route of routes) for (let i = 1; i < route.length; i++) {
    let [x, y] = route[i - 1];
    const [tx, ty] = route[i];
    let alongX = true;
    while (x !== tx || y !== ty) {
      const dx = alongX && x !== tx || y === ty ? Math.sign(tx - x) : 0, dy = dx ? 0 : Math.sign(ty - y);
      const bit = dx ? dx > 0 ? 2 : 8 : dy > 0 ? 4 : 1;
      add(x, y, bit); x += dx; y += dy; add(x, y, bit < 4 ? bit << 2 : bit >> 2);
      alongX = !alongX;
    }
  }
  return masks;
}
const tiles = (masks: Map<string, number>) => new Map([...masks].map(([k, mask]) => {
  const [x, y] = k.split(',').map(Number);
  return [k, `${mask}/${roadDiagonalTile(mask, (dx, dy) => masks.get(`${x + dx},${y + dy}`) ?? 0)}`];
}));

Deno.test('diagonal roads choose cut corners, soft joins with streets and shaped street ends', () => {
  // A single bend, a U-turn, a junction and a lone street keep the ordinary tiles.
  for (const masks of [network([[0, 0], [3, 0], [3, 3]]), network([[0, 0], [2, 0], [2, 1], [0, 1]]), network([[0, 0], [6, 0]], [[3, 0], [3, 3]])])
    assert([...tiles(masks).values()].every(t => t.endsWith('/0')));
  // Down-right on the map: street E-W, then the staircase, then street E-W again.
  const single = tiles(network([[0, 0], [3, 0], [6, 3], [9, 3]]));
  assert.deepEqual(['1,0', '2,0', '3,0', '4,0', '4,1', '5,1', '5,2', '6,2', '6,3', '7,3'].map(k => single.get(k)),
    ['10/0', '10/0', '10/6', '12/2', '3/1', '12/1', '3/1', '12/1', '3/2', '10/1']);
  // The staircase leaves the N and S sides of streets N-S just the same.
  const upright = tiles(network([[0, 0], [0, 3], [3, 6], [3, 9]]));
  assert.deepEqual(['0,1', '0,2', '0,3', '1,3', '3,5', '3,6', '3,7'].map(k => upright.get(k)), ['5/0', '5/6', '3/3', '12/1', '12/3', '5/1', '5/0']);
  // Where the staircase meets a dead end, a bend or a junction there is no street tile to shape: a plain cut.
  const cut = tiles(network([[0, 0], [3, 3]]));
  assert.equal(cut.get('1,0'), '12/1');
  assert([...cut].every(([k, t]) => k === '0,0' || k === '3,3' || !/\/[2-8]$/.test(t)));
  // Dead ends and junctions are numbered by the sides where a diagonal leaves; a street or single bend there is none.
  assert.deepEqual(['0,0', '3,3'].map(k => cut.get(k)), ['2/2', '1/1']);
  const junctions = tiles(network([[0, 0], [3, 3], [6, 0]], [[3, 3], [0, 3]], [[9, 0], [9, 9]], [[9, 4], [12, 4], [12, 6]]));
  assert.deepEqual(['3,3', '9,4', '9,0'].map(k => junctions.get(k)), ['11/3', '7/0', '4/0']);
});

Deno.test('every diagonal tile exists, follows its neighbours and is redrawn when only they change', async () => {
  for (const [style, source] of [[diagonal, dh], [diagonalOneLane, syosei]]) {
    const recipe = catalog.renderRecipes.find(r => r.id === style.recipeId)!;
    assert.deepEqual(recipe.frames.filter(f => f.selector.diagonal).map(f => `${f.selector.connections}/${f.selector.diagonal}`).sort(),
      [...(style === diagonalOneLane ? [1, 2, 4, 8, 7, 11, 13, 14, 15].flatMap(m => [...Array(16).keys()].filter(n => n && !(n & ~m)).map(n => `${m}/${n}`)) : []), ...[3, 6, 9, 12].flatMap(m => [1, 2, 3].map(n => `${m}/${n}`)), ...[5, 10].flatMap(m => [1, 2, 3, 4, 5, 6, 7, 8].map(n => `${m}/${n}`))].sort());
    const original = catalog.renderRecipes.find(r => r.id === source.recipeId)!;
    assert.deepEqual(recipe.frames.slice(0, 15).map(f => [f.key, f.rectangle, f.surfaceSet]), original.frames.map(f => [f.key, f.rectangle, f.surfaceSet]));
  }
  const edges = (mask: number) => (mask & 1) | (mask & 2) << 1 | (mask & 4) << 2 | (mask & 8) << 3;
  const space = new WorldSpace(24, 40, 32);
  const build = (masks: Map<string, number>, style: (key: string) => Definition = () => diagonal) => {
    const world = cityScene(24, 40);
    for (const [k, mask] of masks) {
      const [x, y] = k.split(',').map(Number);
      const { h, v } = space.storage({ x: x + 10, y: y + 10, z: 2 }), owner = addRail(world, h, v);
      const traffic = world.mixed!.voxels.find(v => v.ownerId === owner)!.traffic!;
      traffic.rail = null;
      traffic.road = { definition: style(k), edges: edges(mask) };
    }
    return world;
  };
  const frames = (world: ReturnType<typeof cityScene>, plan: RailwayRenderPlan) => new Map(world.mixed!.voxels.map((v, i) => [v.ownerId, plan.layers[i].frame.key]));
  const route = network([[0, 0], [3, 0], [6, 3], [8, 3]]), world = build(route);
  const plan = new RailwayRenderPlan(world, catalog, day), drawn = [...frames(world, plan).values()];
  assert.deepEqual(drawn, [...tiles(route).values()].map(t => t.endsWith('/0') ? t.slice(0, -2) : t.replace('/', '/diagonal/')));
  assert(drawn.filter(k => k.includes('diagonal')).length > 6);
  // Another style next to the staircase does not take part.
  const mixed = build(route, k => k === '4,1' ? a3 : diagonal);
  const apart = [...frames(mixed, new RailwayRenderPlan(mixed, catalog, day)).values()], keys = [...route.keys()];
  assert.deepEqual(['3,0', '4,0', '5,1'].map(k => apart[keys.indexOf(k)]), ['10', '12', '12/diagonal/1']);
  // Only a sheet with shaped junctions has a tile for the dead end of a diagonal.
  const stub = network([[0, 0], [3, 3]]);
  for (const [style, key] of [[diagonal, '2'], [diagonalOneLane, '2/diagonal/2']] as const) {
    const end = build(stub, () => style);
    assert.equal(new RailwayRenderPlan(end, catalog, day).layers[[...stub.keys()].indexOf('0,0')].frame.key, key);
  }
  // Removing one stair changes the columns of voxels that were not edited.
  const next = structuredClone(world);
  next.mixed!.voxels[keys.indexOf('4,1')].traffic!.road!.edges = edges(1);
  const after = new RailwayRenderPlan(next, catalog, day, plan);
  assert.equal(after.layers[keys.indexOf('4,0')].frame.key, '12');
  assert.equal(after.layers[keys.indexOf('3,0')].frame.key, '10');
  const columns = after.changedColumns(plan), column = (k: string) => {
    const s = space.storage(next.mixed!.voxels[keys.indexOf(k)].position);
    return s.v * space.horizontalSize + s.h;
  };
  assert.deepEqual(['3,0', '4,0', '4,1', '5,1'].map(k => columns.includes(column(k))), [true, true, true, false]);
  assert(!columns.includes(column('8,3')));
  // The ghost of the missing stair joins the roads that are already there.
  const position = next.mixed!.voxels[keys.indexOf('4,1')].position;
  const quote = { query: { action: 'lay', infrastructure: 'road' }, legal: true,
    cells: [{ position, beforeRoad: { mask: 1, definition: diagonal }, afterRoad: { mask: 3, definition: diagonal } }] } as unknown as RailwayPreview;
  assert.deepEqual(roadPreviewLayers(catalog, quote, next, 0, 31, 0).map(l => l.frame.key), ['3/diagonal/1']);
});

Deno.test('crossing art maps both source axes to rear and front Traffic passes', async () => {
  const prepared = crossingCatalog(catalog);
  assert.equal(prepared.renderRecipes.find(r => r.id === crossingId)!.frames.length, 16);
  for (const [pattern, edges, axis] of [[10, 68, 0], [4, 17, 1]]) {
    const world = cityScene(1, 1);
    const owner = addRail(world, 0, 0);
    const voxel = world.mixed!.voxels[0], traffic = voxel.traffic!;
    traffic.rail = { ...traffic.rail!, pattern, definition: { ...dh, contributionId: `system:pattern/${pattern}`, recipeId: `system:pattern/${pattern}` } };
    traffic.road = { definition: dh, edges };
    traffic.accessory = { definition: { ...dh, contributionId: crossingId, recipeId: crossingId }, direction: 0 };
    assert(validSnapshot(world));
    const assets = new RecipeImageCache(async image => image.url.includes('crossing.bmp')
      ? { image: {} as CanvasImageSource, width: 128, height: 104 }
      : { image: {} as CanvasImageSource, width: media.get(image.url)!.width, height: media.get(image.url)!.height });
    const scene = await TerrainScene.prepare(world, catalog, assets, day, 31);
    const ordered = scene.operations.filter(op => op.target.id === owner);
    assert.deepEqual(ordered.map(op => op.target.kind === 'railway' && op.target.component), ['road', 'accessory', 'rail', 'accessory']);
    for (const [index, x, stage] of [[1, axis === 0 ? 96 : 32, 10], [3, axis === 0 ? 64 : 0, 50]]) {
      const op = ordered[index];
      assert('layer' in op);
      assert.deepEqual(op.layer.frame.rectangle, [x, 0, 32, 32]);
      assert.deepEqual(op.layer.frame.anchor, [0, 16]);
      assert.equal(op.layer.frame.stage, stage);
    }
  }
});

Deno.test('the bundled plugins declare no road accessory; STRETCH-ROAD-CARS binds the original car set', () => {
  assert.deepEqual(roadExtensions, [
    { sourceType: 'roadAccessory', count: 0, label: 'roadAccessories' },
    { sourceType: 'DummyCar', count: 28, label: 'roadCars' },
  ]);
  const declared = (catalog.contributions ?? []).filter(c => c.type === 'roadAccessory' || c.type === 'DummyCar');
  assert.equal(declared.length, 28);
  assert(declared.every(c => c.type === 'DummyCar' && c.pluginId === 'online.freetrain.road.cars'));
  const recipes = catalog.renderRecipes.filter(r => r.handler === 'dummy-car');
  assert.equal(recipes.length, 28);
  assert(!catalog.renderRecipes.some(r => /accessory/i.test(r.handler)));
  assert.deepEqual(roadCars.map(c => c.reference.contributionId), declared.map(c => c.id));
  for (const car of roadCars) {
    assert.equal(car.colors, 8);
    assert(car.original);
    assert.deepEqual(car.swatches[0], [255, 0, 0]);
  }
  for (const locale of ['en', 'ja'] as const)
    for (const key of ['roadExtensions', 'roadAccessories', 'roadCars', 'roadExtensionNone', 'roadCarTask', 'roadCarRemovalHelp'] as const)
      assert.ok(messages[locale][key].trim());
});

Deno.test('road car axis follows straight roads and dead ends, else the source north bit', () => {
  // Independent table of DummyCarContribution.create with the dead-end adaptation.
  const cases: [number, 0 | 1][] = [[1, 0], [16, 0], [17, 0], [4, 1], [64, 1], [68, 1], [1 | 4 | 64, 0], [4 | 16 | 64, 1], [85, 0], [1 | 4, 0], [16 | 4, 1]];
  for (const [edges, axis] of cases) assert.equal(roadCarAxis(edges), axis, String(edges));
});

Deno.test('road cars name the source type, translate the original set and clamp colours per type', () => {
  const [front, back, frontOther, backOther] = roadCars;
  assert.deepEqual([front, back, frontOther, backOther].map(c => roadCarTitle(c, 'ja')), ['セダン(前)', 'セダン(後)', 'セダン(前)*', 'セダン(後)*']);
  assert.deepEqual([front, back, frontOther, backOther].map(c => roadCarTitle(c, 'en')),
    ['Sedan (facing right)', 'Sedan (facing left)', 'Sedan (facing right, other lane)', 'Sedan (facing left, other lane)']);
  assert.equal(roadCarModel(roadCars.at(-1)!, 'en'), 'City bus');
  assert.equal(roadCarColorLabel(7, 'en'), 'Colour 8');
  assert.equal(clampRoadCarColor(front, 7), 7);
  assert.equal(clampRoadCarColor({ ...front, colors: 4 }, 7), 0);
  assert.equal(clampRoadCarColor(undefined, 3), 0);
  const optional = { ...front, original: false, name: 'ワゴン車*(前)' };
  assert.equal(roadCarTitle(optional, 'en'), 'ワゴン車*(前)');
});

Deno.test('a road car draws its colour and axis after the rail pass and picks by its own alpha', async () => {
  const world = cityScene(1, 1), owner = addRail(world, 0, 0);
  const voxel = world.mixed!.voxels[0];
  voxel.traffic!.rail = null;
  voxel.traffic!.road = { definition: a3, edges: 4 | 64 };
  const car = roadCars[6];
  voxel.traffic!.accessory = { definition: car.reference, direction: roadCarAxis(4 | 64), color: 5 };
  assert(validSnapshot(world));
  const plan = new RailwayRenderPlan(world, catalog, day);
  const ops = plan.operations(0, 31, 0, true, 2);
  assert.deepEqual(ops.map(op => op.target.kind === 'railway' && op.target.component), ['road', 'accessory']);
  const op = ops[1];
  assert('layer' in op);
  assert.deepEqual(op.layer.frame.selector, { color: 5, axis: 1 });
  assert.equal(op.layer.frame.stage, 40);
  assert.equal(op.layer.frame.effect?.kind, 'color-map');
  // A colour past the type's variations, a car without a road or a pole colour is invalid.
  voxel.traffic!.accessory = { definition: car.reference, direction: 1, color: 8 };
  assert(!validSnapshot(structuredClone(world)));
  const bare = structuredClone(world);
  bare.mixed!.voxels[0].traffic!.accessory = { definition: car.reference, direction: 1 };
  assert(!validSnapshot(bare));
  voxel.traffic!.accessory = { definition: car.reference, direction: 1, color: 2 };
  const full = await TerrainScene.prepare(world, catalog, images, day, 31);
  const drawn = full.operations.find(o => o.target.kind === 'railway' && o.target.component === 'accessory');
  assert(drawn && 'layer' in drawn);
  const { frame } = drawn.layer, mask = catalog.masks[frame.masks!['spring/day']];
  let hits = 0;
  for (const [dy, row] of mask.entries()) for (const [dx, opacity] of Array.from(row).entries()) {
    if (opacity !== '1') continue;
    const point = { x: dx + .5, y: -32 - frame.anchor![1] + dy + .5 };
    const picked = full.pick(point, view);
    assert.equal(picked?.id, owner);
    if (picked?.kind === 'railway' && picked.component === 'accessory') hits++;
  }
  assert(hits > 0);
});

Deno.test('the car ghost uses the quoted type, colour and road axis; removal and illegal quotes draw none', () => {
  const world = cityScene(1, 1);
  addRail(world, 0, 0);
  const voxel = world.mixed!.voxels[0];
  voxel.traffic!.rail = null;
  voxel.traffic!.road = { definition: a3, edges: 1 | 16 };
  const car = roadCars[3];
  const query = { expectedWorldEpoch: world.worldEpoch, expectedGeometryRevision: '1', expectedContentVersion: 'mixed-railway-content-1', from: voxel.position, to: voxel.position,
    routing: 'source', infrastructure: 'car', action: 'lay', carType: car.reference.contributionId, carColor: 4 } as unknown as RailwayPreview['query'];
  const preview = { query, legal: true, reason: null, cost: '0', reverseBend: false, cells: [], addedPiers: [], losses: [] } as unknown as RailwayPreview;
  const [layer] = roadCarPreviewLayers(catalog, preview, world, Math.trunc((world.map.height - 1) / 2), 31);
  assert.deepEqual(layer.frame.selector, { color: 4, axis: 0 });
  assert.deepEqual(roadCarPreviewLayers(catalog, { ...preview, legal: false }, world, 0, 31), []);
  assert.deepEqual(roadCarPreviewLayers(catalog, { ...preview, query: { ...query, action: 'remove' } }, world, 0, 31), []);
  assert.deepEqual(roadCarPreviewLayers(catalog, preview, world, 0, voxel.position.z - 1), []);
  // The task card's picture shows the chosen colour, on a road.
  const { layers } = taskScene(catalog, { kind: 'car', id: car.reference.recipeId, color: 6 });
  assert.deepEqual(layers.filter(l => l.recipeId === car.reference.recipeId).map(l => l.frame.selector), [{ color: 6, axis: 0 }]);
});

Deno.test('catalog cards draw the original cars in silver, where the tail lights show', () => {
  for (const car of roadCars) {
    const id = car.reference.contributionId;
    assert.equal(roadCarCardColor(id), 2, car.name);
    assert.deepEqual(car.swatches[2], [134, 136, 142], car.name);
    assert.deepEqual(catalogPreviewLayers(catalog, id).map(l => l.frame.selector), [{ color: 2, axis: 0 }]);
  }
  assert.equal(roadCarCardColor('{00000000-0000-0000-0000-000000000000}'), 0);
});
