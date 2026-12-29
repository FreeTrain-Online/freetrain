// The translucent sprites under the outlines of rail, slope, land and train placement.
import assert from 'node:assert/strict';
import type { FleetDeploymentPreview, LandPreview, Position, RailwayPreview, RailwayQuery, SlopePreview } from '../src/generated/contracts.ts';
import type { Layer } from '../src/lib/content-recipes.ts';
import { poleTypes, signalTypes, specialRails } from '../src/lib/building-catalog.ts';
import { bundledProfiles } from '../src/lib/content-profiles.ts';
import { coverPreviewLayers, groundCatalogDefinitions } from '../src/lib/land-edit.ts';
import { landPropertyRecipe } from '../src/lib/land-property-art.ts';
import { MapGhost, previewId } from '../src/lib/map-ghost.ts';
import { railPreviewLayers, slopePreviewLayers, trainPreviewLayers } from '../src/lib/rail-ghost.ts';
import { bundledCatalog } from './helpers/prepared-content.ts';
import { stationScene } from './helpers/station-scene.ts';

const catalog = bundledCatalog();
const fence = { expectedWorldEpoch: '1', expectedGeometryRevision: '2', expectedMinute: '0', expectedContentVersion: 'mixed-railway-content-1' } as const;
const at = (x: number, y = 0, z = 3): Position => ({ x, y, z });
const special = (tool: string) => specialRails.find(r => r.tool === tool)!.id;
const sprites = (layers: Layer[]) => layers.map(l => [l.position.join(), l.recipeId, l.frame.key]).sort();
type Cell = Partial<RailwayPreview['cells'][number]> & { position: Position };
function rail(infrastructure: RailwayQuery['infrastructure'], cells: Cell[], query: Partial<RailwayQuery> = {}, rest: Partial<RailwayPreview> = {}): RailwayPreview {
  return { query: { ...fence, action: 'lay', routing: 'closest', infrastructure, from: cells[0].position, to: cells.at(-1)!.position, ...query },
    legal: true, reason: null, cost: '0', reverseBend: false, addedPiers: [], losses: [],
    cells: cells.map(c => ({ beforePattern: null, afterPattern: null, protectedByCar: false, ...c })), ...rest };
}
const draw = (preview: RailwayPreview, cut = 31, water = 0) => railPreviewLayers(catalog, preview, 0, cut, water);

Deno.test('a slope ghost has its rails, supports and piers, and nothing for its invisible fillers', () => {
  const step = { 0: [0, -1], 2: [1, 0], 4: [0, 1], 6: [-1, 0] } as const;
  for (const climb of [0, 2, 4, 6] as const) for (const underground of [false, true]) {
    const p = (i: number, z: number) => at(step[climb][0] * i, step[climb][1] * i, z);
    const first = (underground ? 44 : 28) + climb * 2;
    const preview: SlopePreview = { query: { ...fence, action: 'lay', position: p(0, 3), climb }, legal: true, reason: null, cost: '0', base: p(0, 3), climb, rails: [], losses: [], addedPiers: [p(1, 2)],
      members: [0, 1, 2, 3].flatMap(i => [
        { position: p(i, i < 2 ? 3 : 4), kind: 'traffic', pattern: first + i, drawGroundBelow: true, drawGroundAbove: true },
        { position: p(i, i < 2 ? 4 : 3), kind: i < 2 ? 'slopefiller' : underground ? 'slopewall' : 'slopesupport', pattern: null, drawGroundBelow: true, drawGroundAbove: true },
      ]) as SlopePreview['members'] };
    const support = `system:pattern/${underground ? 'underground-' : ''}slope-support-`;
    const layers = slopePreviewLayers(catalog, preview, 0, 31, 0);
    assert.deepEqual(layers.map(l => `${l.position.join()} ${l.recipeId}`).sort(), [
      ...[0, 1, 2, 3].map(i => `${Object.values(p(i, i < 2 ? 3 : 4)).join()} system:pattern/${first + i}`),
      ...[2, 3].map(i => `${Object.values(p(i, 3)).join()} ${support}${climb * 2 + i}`),
      `${Object.values(p(1, 2)).join()} system:pier${climb < 4 ? '' : '/slopeNE'}`,
    ].sort());
    // These are the definitions the host stores, so the ghost is the ramp a click builds.
    for (const { recipeId } of layers) assert(bundledProfiles.railwayProfile.bindings.some(b => b.reference.recipeId === recipeId), recipeId);
    assert(slopePreviewLayers(catalog, preview, 0, 3, 0).every(l => l.position[2] <= 3));
    assert.deepEqual(slopePreviewLayers(catalog, { ...preview, legal: false }, 0, 31, 0), []);
    assert.deepEqual(slopePreviewLayers(catalog, { ...preview, query: { ...preview.query, action: 'remove' } }, 0, 31, 0), []);
  }
});

Deno.test('a track ghost shows new and changed track once, with its piers', () => {
  const preview = rail('normal', [
    { position: at(0), afterPattern: 4 }, { position: at(1), beforePattern: 4, afterPattern: 4 },
    { position: at(2), beforePattern: 10, afterPattern: 12 }, { position: at(0), beforePattern: 4, afterPattern: 13 },
  ], {}, { addedPiers: [at(0, 0, 2)] });
  assert.deepEqual(sprites(draw(preview)).map(([p, id]) => [p, id]), [['0,0,2', 'system:pier'], ['0,0,3', 'system:pattern/13'], ['2,0,3', 'system:pattern/12']]);
  assert.equal(draw(preview, 2).length, 1);
  assert.equal(draw(preview, 31, 3).length, 2);
  assert.deepEqual(draw({ ...preview, legal: false }), []);
  assert.deepEqual(draw({ ...preview, query: { ...preview.query, action: 'remove' } }), []);
});

Deno.test('bridge ghosts start and end every run of new track, for all four directions', () => {
  const indices = (dx: number, dy: number, existing: number[] = []) => {
    const layers = draw(rail('bridge', [0, 1, 2, 3, 4].map(i => ({ position: at(dx * i, dy * i), ...(existing.includes(i) ? { beforePattern: 4, afterPattern: 4 } : {}) })), {}, { addedPiers: [at(0, 0, 2), at(0, 0, 1)] }));
    const index = (i: number) => layers.find(l => l.position.join() === `${dx * i},${dy * i},3`)?.frame.selector.index;
    const piers = layers.filter(l => l.position[2] < 3).sort((a, b) => b.position[2] - a.position[2]).map(l => l.frame.key);
    return [[0, 1, 2, 3, 4].map(index), piers];
  };
  assert.deepEqual(indices(0, -1), [[3, 4, 4, 4, 5], ['pier/0/1', 'pier/1/1']]);
  assert.deepEqual(indices(1, 0), [[2, 1, 1, 1, 0], ['pier/0/0', 'pier/1/0']]);
  assert.deepEqual(indices(0, 1), [[5, 4, 4, 4, 3], ['pier/0/1', 'pier/1/1']]);
  assert.deepEqual(indices(-1, 0), [[0, 1, 1, 1, 2], ['pier/0/0', 'pier/1/0']]);
  assert.deepEqual(indices(1, 0, [2])[0], [2, 0, undefined, 2, 0]);
});

Deno.test('girder, tunnel and garage ghosts use the pieces the host builds', () => {
  const index = (preview: RailwayPreview, id: string) => [...new Set(draw(preview).filter(l => l.recipeId === id).map(l => l.frame.selector.index))];
  const line = (dx: number, dy: number, cell = {}) => [0, 1].map(i => ({ position: at(dx * i, dy * i), ...cell }));
  assert.deepEqual([[0, -1], [1, -1], [1, 0], [1, 1], [0, 1]].map(([dx, dy]) => index(rail('girder', line(dx, dy)), special('girder'))), [[3], [1], [0], [2], [3]]);
  for (const tool of ['garage', 'tunnel'] as const) assert.deepEqual([[1, 0], [0, 1]].map(([dx, dy]) =>
    index(rail(tool, line(dx, dy, { afterPattern: 4 }), {}, { losses: [{ kind: 'reclamation', position: at(0), ownerId: '1', supportedOwnerId: null }] }), special(tool))), [[0], [1]]);
  // Outside the mountain a tunnel is open track.
  const tunnel = draw(rail('tunnel', line(1, 0, { afterPattern: 4 }), {}, { losses: [{ kind: 'reclamation', position: at(1), ownerId: '1', supportedOwnerId: null }] }));
  assert.deepEqual([...new Set(tunnel.map(l => `${l.position[0]} ${l.recipeId}`))].sort(), ['0 system:pattern/4', `1 ${special('tunnel')}`]);
});

Deno.test('signals, poles, speed limits and railside objects have ghosts', () => {
  const signalType = signalTypes[0].id, poleType = poleTypes[0].id, stationaryType = bundledProfiles.stationaryTypes[0].id;
  assert.deepEqual(draw(rail('signal', [{ position: at(0), afterPattern: 4 }], { signalType, signalDirection: 2 })).map(l => [l.recipeId, l.frame.selector.direction]).sort(),
    [['system:pattern/4', undefined], [signalType, 2]].sort());
  assert.deepEqual([4, 10].map(beforePattern => draw(rail('pole', [{ position: at(0), beforePattern }], { poleType })).map(l => l.frame.selector)),
    [0, 1].map(axis => [{ axis, foreground: false }, { axis, foreground: true }]));
  assert.deepEqual(draw(rail('speed', [{ position: at(0) }, { position: at(1) }], { speed: 'fast' })).map(l => l.recipeId), ['speed-limit/fast', 'speed-limit/fast']);
  const objects = draw(rail('stationary', [{ position: at(0) }], { stationaryType }));
  assert(objects.length && objects.every(l => l.recipeId === stationaryType && l.frame.status === 'ready'));
});

Deno.test('land and ground cover ghosts fill the eligible voxels with the pieces the host places', () => {
  const quote = (handler: string, status: LandPreview['cells'][number]['status'] = 'placeable', axis?: string): LandPreview => {
    const definition = groundCatalogDefinitions.find(d => d.handler === handler && (!axis || catalog.renderRecipes.find(r => r.id === d.reference.recipeId)!.fields.axis === axis))!.reference;
    // Dragged from the far corner: the pieces follow the area, not the anchor.
    const cells = [0, 1, 2].flatMap(x => [0, 1, 2].map(y => ({ position: at(x, y), status: x === 1 && y === 1 ? 'protected' as const : status, value: '0', ownerId: null, definition })));
    return { query: { ...fence, action: status === 'buyable' ? 'buy' : 'cover', anchor: at(2, 2), end: at(0, 0), definition }, legal: true, reason: null, amount: '0', cells, reclaimed: [], positions: [] };
  };
  const ghost = (preview: LandPreview, cut = 31, water = 0) => coverPreviewLayers(catalog, preview, 0, cut, water);
  const rice = ghost(quote('rice'));
  assert.equal(rice.length, 8);
  assert(rice.every(l => l.frame.selector.x === l.position[0] && l.frame.selector.y === l.position[1]));
  assert(ghost(quote('vinyl', 'placeable', 'x')).every(l => l.frame.selector.index === 2 - l.position[0]));
  assert(ghost(quote('vinyl', 'placeable', 'y')).every(l => l.frame.selector.index === [0, 1, 2][l.position[1]]));
  assert.equal(ghost(quote('land-0d')).length, 8);
  // A cover ends at its own voxel, although its source rectangle can hold part of the next sprite.
  for (const handler of ['land-0d', 'rice', 'vinyl']) assert(ghost(quote(handler)).every(l => l.frame.rectangle![3] - l.frame.anchor![1] <= 16), handler);
  assert.deepEqual([...new Set(ghost(quote('forest')).map(l => l.position.join()))].length, 8);
  assert.deepEqual(ghost(quote('rice', 'buyable')).map(l => l.recipeId), Array(8).fill(landPropertyRecipe));
  assert.deepEqual(ghost(quote('creek')), []);
  assert.deepEqual([ghost({ ...quote('rice'), legal: false }), ghost(quote('rice'), 2), ghost(quote('rice'), 31, 4)], [[], [], []]);
});

Deno.test('a train ghost stands on its quoted track', () => {
  const read = stationScene(), definition = catalog.renderRecipes.find(r => r.handler === 'train-car')!.id;
  const reference = { packId: catalog.packId, contributionId: definition, recipeId: definition };
  const track = (x: number) => ({ position: at(x), ownerId: String(x), kind: 'traffic', traffic: { rail: { definition: { packId: catalog.packId, contributionId: 'system:pattern/4', recipeId: 'system:pattern/4' }, pattern: 4, variant: 0, direction: 0 } } });
  read.mixed!.voxels = [0, 1].map(track) as unknown as typeof read.mixed.voxels;
  const car = (id: string) => ({ id, definition: reference, state: { kind: 'unplaced', location: null, heading: null, countdown: null } });
  read.mixed!.fleet = { trains: [{ id: '9', isReversed: false, cars: [car('10'), car('11')] }] } as unknown as typeof read.mixed.fleet;
  const quote: Pick<FleetDeploymentPreview, 'query' | 'isReversed' | 'cars'> = { isReversed: false, cars: [{ carId: '10', location: at(1), heading: 2 }, { carId: '11', location: at(0), heading: 2 }],
    query: { trainId: '9', action: 'place', tail: at(0), reverse: false } as FleetDeploymentPreview['query'] };
  const variant = { season: 'spring', night: false } as const;
  assert.deepEqual(trainPreviewLayers(catalog, read, quote, variant, 0, 31).map(l => [l.entityId, l.position]).sort(), [['10', [1, 0, 3]], ['11', [0, 0, 3]]]);
  assert.deepEqual(trainPreviewLayers(catalog, read, quote, variant, 0, 2), []);
});

Deno.test('a ghost keeps its scene while its quote stands and drops late art', async () => {
  let frames = 0;
  const ghost = new MapGhost(() => { frames++; }), scene = (n: number) => ({ layers: Array(n).fill({}) }) as never;
  const quote = {};
  assert.equal(previewId(quote), previewId(quote));
  assert.notEqual(previewId(quote), previewId({}));
  let finish!: (value: never) => void;
  ghost.update('a', () => new Promise(resolve => { finish = resolve; }));
  ghost.update('b', () => Promise.resolve(scene(2)));
  finish(scene(1));
  await new Promise(resolve => setTimeout(resolve));
  assert.deepEqual([ghost.size, frames], [2, 1]);
  ghost.update('b', () => assert.fail('prepared again'));
  ghost.update('c', () => Promise.reject(new Error('art')));
  await new Promise(resolve => setTimeout(resolve));
  assert.deepEqual([ghost.size, frames], [0, 2]);
  ghost.update('', () => assert.fail('nothing to prepare'));
});

Deno.test('a ghost covers the outline while it loads and once it shows, not when it cannot be prepared', async () => {
  const { MapGhost } = await import('../src/lib/map-ghost.ts');
  const ghost = new MapGhost(() => {}), settled = () => new Promise(resolve => setTimeout(resolve, 0));
  if (ghost.covers) throw new Error('nothing to show');
  // deno-lint-ignore no-explicit-any
  ghost.update('a', () => Promise.resolve({ layers: [{}] } as any));
  if (!ghost.covers || ghost.ready) throw new Error('loading');
  await settled();
  if (!ghost.covers || !ghost.ready) throw new Error('shown');
  ghost.update('b', () => Promise.reject(new Error('no art')));
  await settled();
  if (ghost.covers || ghost.ready) throw new Error('failed art');
  ghost.update('', () => Promise.reject(new Error('not called')));
  if (ghost.covers) throw new Error('cleared');
});
