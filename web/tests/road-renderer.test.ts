import assert from 'node:assert/strict';
import type { Definition, RailwayPreview } from '../src/generated/contracts.ts';
import { catalogPreviewLayers } from '../src/lib/catalog-preview.ts';
import { RecipeImageCache, variantKey, type RenderCatalog, type Variant } from '../src/lib/content-recipes.ts';
import { crossingCatalog, crossingId } from '../src/lib/crossing-art.ts';
import { RailwayRenderPlan } from '../src/lib/railway-renderer.ts';
import { roadMask, roadPreviewLayers, roadStyleMetadata, roadStyles } from '../src/lib/road-art.ts';
import { roadExtensions } from '../src/lib/road-extensions.ts';
import { clampRoadCarColor, roadCarAxis, roadCarCardColor, roadCarColorLabel, roadCarModel, roadCarPreviewLayers, roadCarTitle, roadCars } from '../src/lib/road-cars.ts';
import { messages } from '../src/lib/localization.ts';
import { TerrainScene } from '../src/lib/terrain-renderer.ts';
import { validSnapshot } from '../src/lib/world-identity.ts';
import { cityScene } from './helpers/city-scene.ts';
import { addRail } from './helpers/station-scene.ts';

const catalog = JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json', import.meta.url))) as RenderCatalog;
const fixtures = JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/city-fixtures.json', import.meta.url)));
const media = new Map(Object.values(catalog.surfaceSets).flatMap(Object.values).map(b => [b.image.url, b]));
const images = new RecipeImageCache(async image => {
  const binding = media.get(image.url)!;
  return { image: {} as CanvasImageSource, width: binding.width, height: binding.height };
});
const [dh, a3, syosei] = roadStyles.map(s => s.definition);
const definitions = { dh, pc9801: a3, syosei };
const day: Variant = { season: 'spring', night: false };
const view = { x: 0, y: 0, zoom: 1 };
const roadOperations = (scene: TerrainScene) => scene.operations.filter(op => op.target.kind === 'railway' && op.target.component === 'road');

Deno.test('all 45 source road masks bind the exact saved style and crop in every seasonal light variant', () => {
  assert.equal(catalog.contributions!.filter(d => d.type === 'road').length, 3);
  assert.deepEqual(roadStyles.map(s => roadStyleMetadata(catalog, s.definition).lanes), [2, 2, 1]);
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
      assert.equal(source.sourcePath.split('/').at(-1), definition === dh ? 'road-2-15.bmp' :
        definition === syosei ? 'roads.bmp' : night ? 'a3road_n.bmp' : 'a3road_d.bmp');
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

Deno.test('catalog pattern cycling and authority previews use the same per-style road sprites', () => {
  const junctions = [[[3, 0, 0]], [[5, 0, 0], [4, 0, 0]], []];
  for (const { definition } of roadStyles) for (const [pattern, count] of [22, 20, 8].entries()) {
    const sample = catalogPreviewLayers(catalog, definition.recipeId, undefined, undefined, pattern);
    assert.equal(sample.length, count);
    assert(sample.every(l => l.recipeId === definition.recipeId && l.frame.selector.connections > 0));
    assert.deepEqual(sample.filter(l => l.frame.selector.connections === 15).map(l => l.position), junctions[pattern]);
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
  assert.deepEqual(roadPreviewLayers(catalog, quote, 0, 2, 0).map(l => [l.recipeId, l.frame.selector.connections]), [[a3.recipeId, 10], [dh.recipeId, 3]]);
  assert.equal(roadPreviewLayers(catalog, quote, 0, 1, 0).length, 0);
  assert.equal(roadPreviewLayers(catalog, quote, 0, 31, 3).length, 0);
  const removal: RailwayPreview = {
    ...quote, query: { ...quote.query, action: 'remove', roadDefinition: undefined },
    cells: [{ ...cell(0), beforeRoad: at(3, dh), afterRoad: at(1, dh) }, { ...cell(1), beforeRoad: at(10, a3) }],
  };
  assert.deepEqual(roadPreviewLayers(catalog, removal, 0, 2, 0).map(l => [l.recipeId, l.frame.selector.connections]), [[dh.recipeId, 1]]);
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

Deno.test('P7-24 road accessories stay empty; STRETCH-ROAD-CARS binds the original car set', () => {
  assert.deepEqual(roadExtensions, [
    { sourceType: 'roadAccessory', count: 0, label: 'roadAccessories' },
    { sourceType: 'DummyCar', count: 28, label: 'roadCars' },
  ]);
  const declared = (catalog.contributions ?? []).filter(c => c.type === 'roadAccessory' || c.type === 'DummyCar');
  assert.equal(declared.length, 28);
  assert(declared.every(c => c.type === 'DummyCar' && c.pluginId === 'freetrain.online.road.cars'));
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
    for (const key of ['roadExtensions', 'roadAccessories', 'roadCars', 'roadExtensionNone', 'roadExtensionHelp', 'roadCarTask', 'roadCarHelp'] as const)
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
  const layers = catalogPreviewLayers(catalog, car.reference.contributionId, undefined, undefined, undefined, 6);
  assert.deepEqual(layers.map(l => l.frame.selector), [{ color: 6, axis: 0 }]);
});

Deno.test('catalog cards draw the original cars in silver, where the tail lights show; the chosen colour still wins', () => {
  for (const car of roadCars) {
    const id = car.reference.contributionId;
    assert.equal(roadCarCardColor(id), 2, car.name);
    assert.deepEqual(car.swatches[2], [134, 136, 142], car.name);
    assert.deepEqual(catalogPreviewLayers(catalog, id).map(l => l.frame.selector), [{ color: 2, axis: 0 }]);
    assert.deepEqual(catalogPreviewLayers(catalog, id, undefined, undefined, undefined, 0).map(l => l.frame.selector), [{ color: 0, axis: 0 }]);
  }
  assert.equal(roadCarCardColor('{00000000-0000-0000-0000-000000000000}'), 0);
});
