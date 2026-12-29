// ExAV RoadAccessory in the browser. The bundled plugins declare none, so this file adds one of an
// optional pack to the loaded profiles before it imports the modules that read them.
import assert from 'node:assert/strict';
import { bundledProfiles } from '../src/lib/content-profiles.ts';
import type { RailwayPreview, RailwayQuery } from '../src/generated/contracts.ts';
import { bundledCatalog } from './helpers/prepared-content.ts';

const pack = bundledProfiles.roadCars[0].reference.packId, id = '{TEST-BUS-STOP}';
const reference = { packId: pack, contributionId: id, recipeId: id };
bundledProfiles.roadAccessories.push({ reference, pluginId: 'plugin.a', name: 'Bus stop' });
bundledProfiles.railwayProfile.bindings.push({ reference, handler: 'roadaccessory', variant: -1 });
bundledProfiles.cityProfile.roadExtensions.find(e => e.sourceType === 'roadAccessory')!.definitions.push(reference);

const { roadAccessories, roadAccessoryAxis, roadAccessoryPreviewLayers, roadAccessoryTitle } = await import('../src/lib/road-accessories.ts');
const { roadExtensions } = await import('../src/lib/road-extensions.ts');
const { catalogItems, catalogTool, initialCatalogSelection, isCatalogItem } = await import('../src/lib/building-catalog.ts');
const { catalogPreviewLayers } = await import('../src/lib/catalog-preview.ts');
const { taskScene } = await import('../src/lib/task-preview.ts');
const { parseRailwayPreview } = await import('../src/lib/protocol.ts');
const { validSnapshot } = await import('../src/lib/world-identity.ts');
const { RailwayRenderPlan } = await import('../src/lib/railway-renderer.ts');
const { railwayReasons } = await import('../src/lib/railway-edit.ts');
const { roadStyles } = await import('../src/lib/road-art.ts');
const { cityScene } = await import('./helpers/city-scene.ts');
const { addRail } = await import('./helpers/station-scene.ts');

// The pole's four frames have the grammar of an accessory's: [axis] before and after the train.
const bundled = bundledCatalog();
const pole = bundled.renderRecipes.find(r => r.handler === 'electric-pole')!;
const frames = [0, 1].flatMap(axis => [false, true].map(foreground => ({ ...pole.frames.find(f => f.selector.axis === axis)!, key: `${axis}/${foreground ? 1 : 0}`, selector: { axis, foreground }, stage: foreground ? 40 : 10 })));
const catalog = { ...bundled, renderRecipes: [...bundled.renderRecipes, { ...pole, id, pluginId: 'plugin.a', handler: 'road-accessory', fields: {}, frames }],
  contributions: [...bundled.contributions!, { id, pluginId: 'plugin.a', type: 'roadAccessory', sourcePath: 'x', name: 'Bus stop', categories: [{ byid: '81', hide: false }] }],
  localizations: { ...bundled.localizations, 'plugin.a': { packId: pack, sourceRevision: bundled.source.revision, sourceLocale: 'en', locales: { ja: { [`${id}/name`]: { source: 'Bus stop', text: 'バス停' } } } } } };

Deno.test('an enabled pack lists its road accessories in the catalog, by their translated name', () => {
  assert.deepEqual(roadExtensions[0], { sourceType: 'roadAccessory', count: 1, label: 'roadAccessories' });
  assert.equal(initialCatalogSelection.accessory, id);
  assert(isCatalogItem('accessory', id) && !isCatalogItem('car', id));
  assert.deepEqual(catalogTool('accessory', id), { tool: 'accessory' });
  const [card, ...others] = catalogItems('accessory', 'ja', catalog);
  assert.equal(others.length, 0);
  assert.deepEqual([card.title, card.variants[0].price, card.variants[0].categoryIds], ['バス停', 0, ['81']]);
  assert.deepEqual([roadAccessoryTitle(roadAccessories[0], 'en', catalog), roadAccessoryTitle(roadAccessories[0], 'ja')], ['Bus stop', 'Bus stop']);
});

Deno.test('a road accessory faces along its road, the reverse of the car numbering', () => {
  const cases: [number, 0 | 1][] = [[1, 1], [16, 1], [17, 1], [4, 0], [64, 0], [68, 0], [1 | 4 | 64, 1], [4 | 16 | 64, 0], [85, 1], [1 | 4, 1], [16 | 4, 0]];
  for (const [edges, axis] of cases) assert.equal(roadAccessoryAxis(edges), axis, String(edges));
});

const road = (edges: number) => {
  const world = cityScene(1, 1);
  addRail(world, 0, 0);
  const voxel = world.mixed!.voxels[0];
  voxel.traffic!.rail = null;
  voxel.traffic!.road = { definition: roadStyles[0].definition, edges };
  return { world, voxel };
};

Deno.test('a road accessory draws behind and in front of traffic, and needs a road and no colour', () => {
  const { world, voxel } = road(1 | 16);
  voxel.traffic!.accessory = { definition: reference, direction: 1 };
  assert(validSnapshot(world));
  const ops = new RailwayRenderPlan(world, catalog, { season: 'spring', night: false }).operations(0, 31, 0, true, 2);
  assert.deepEqual(ops.map(op => op.target.kind === 'railway' && op.target.component), ['road', 'accessory', 'accessory']);
  assert.deepEqual(ops.slice(1).map(op => 'layer' in op && [op.layer.frame.selector, op.layer.frame.stage]),
    [[{ axis: 1, foreground: false }, 10], [{ axis: 1, foreground: true }, 40]]);
  const invalid = (change: (v: typeof voxel) => void) => { const copy = structuredClone(world); change(copy.mixed!.voxels[0]); return !validSnapshot(copy); };
  assert(invalid(v => { v.traffic!.accessory!.color = 0; }));
  assert(invalid(v => { v.traffic!.accessory!.direction = 2; }));
  assert(invalid(v => { v.traffic!.road = null; }));
});

Deno.test('the ghost, the catalog card and the task picture draw both sprites', () => {
  const { world, voxel } = road(4 | 64);
  const query = { expectedWorldEpoch: world.worldEpoch, expectedGeometryRevision: '1', expectedContentVersion: 'mixed-railway-content-1', from: voxel.position, to: voxel.position,
    routing: 'closest', infrastructure: 'accessory', action: 'lay', accessoryType: id } as unknown as RailwayQuery;
  const cell = { position: voxel.position, beforePattern: null, afterPattern: null, protectedByCar: false };
  const preview = { query, legal: true, reason: null, cost: '0', reverseBend: false, cells: [cell], addedPiers: [], losses: [] } as unknown as RailwayPreview;
  const sprites = [{ axis: 0, foreground: false }, { axis: 0, foreground: true }];
  const ghost = (p: RailwayPreview, cut = 31) => roadAccessoryPreviewLayers(catalog, p, world, 0, cut).map(l => l.frame.selector);
  assert.deepEqual(ghost(preview), sprites);
  assert.deepEqual(ghost({ ...preview, legal: false }), []);
  assert.deepEqual(ghost({ ...preview, query: { ...query, action: 'remove' } }), []);
  assert.deepEqual(ghost(preview, voxel.position.z - 1), []);
  assert.deepEqual(catalogPreviewLayers(catalog, id).map(l => l.frame.selector), sprites);
  const { layers } = taskScene(catalog, { kind: 'accessory', id });
  assert.deepEqual(layers.filter(l => l.recipeId === id).map(l => l.frame.selector), sprites);
  assert(layers.some(l => l.recipeId === roadStyles[0].definition.recipeId && l.frame.selector.connections === 10), 'on an east–west road');

  // The quote names an accessory exactly when it places one, and it is free.
  assert.equal(parseRailwayPreview(preview).query.accessoryType, id);
  assert.throws(() => parseRailwayPreview({ ...preview, cost: '1' }), /road accessory/);
  const { accessoryType: _, ...removal } = { ...query, action: 'remove' };
  parseRailwayPreview({ ...preview, query: removal });
  assert.throws(() => parseRailwayPreview({ ...preview, query: { ...query, action: 'remove' } }), /road accessory/);
  for (const reason of ['roadAccessoryTarget', 'roadAccessoryNotFound', 'roadAccessoryCrossing', 'accessoryOccupied'] as const) assert(railwayReasons[reason]);
});
