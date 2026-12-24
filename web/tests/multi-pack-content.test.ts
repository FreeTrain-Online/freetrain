// Multi-pack gameplay content in the browser (P12-02/P12-04 design §4): GenericStructure child
// expansion from selector rows, browse-document composition, on-demand recipe shards and the
// GenericStructure catalog card helpers.
import { expandGenericStructures, genericChildId, type BundledProfilesBundle, type GenericStructureData } from '../src/lib/content-profiles.ts';
import { composeBrowse, recipeOwner, referencedRecipes, withRecipes, type BrowseDocument } from '../src/lib/pack-catalogs.ts';
import { missingArtRecipes, sha256, type RenderCatalog } from '../src/lib/content-recipes.ts';
import { catalogContribution, catalogHasPack, genericParentOf } from '../src/lib/catalog-index.ts';
import { catalogItems, cityDesigns, genericVariant, groundGroup, poleTitle, signalTitle, type CatalogItem } from '../src/lib/building-catalog.ts';
import { fenceLabel } from '../src/lib/fence-edit.ts';
import { roadGroupText, roadTitle } from '../src/lib/road-art.ts';
import { messages } from '../src/lib/localization.ts';
import { CityRenderPlan } from '../src/lib/city-renderer.ts';
import { bundledProfiles } from '../src/lib/content-profiles.ts';
import type { ReadState } from '../src/lib/session-client.ts';
import { localizedPluginField } from '../src/lib/content-localization.ts';
import { bundledMusic, catalogMusic } from '../src/lib/bgm.ts';
import { fixedCityCatalog, fixedCityDefinitions } from '../src/lib/fixed-city-edit.ts';
import { uncomposedCatalog } from '../src/lib/pack-catalogs.ts';
import { bundledPackId } from '../src/lib/object-provenance.ts';
import { bundledCatalog } from './helpers/prepared-content.ts';
function assert(value: unknown, message = 'Assertion failed'): asserts value { if (!value) throw new Error(message); }

const pack = 'exav-additional-v2-nonfree';
const key = 'c'.repeat(64);
const selector: GenericStructureData = {
  reference: { packId: pack, contributionId: '{GS}', recipeId: '{GS}' }, pluginId: 'plugin.a', name: 'Office', design: 'A', kind: 'fixed',
  colors: 2, sprites: 2, directions: [0, 0, 0, 0, 1, 0, 0, 0], opposite: [false, true],
  sizeX: 2, sizeY: 1, minimumHeight: 3, maximumHeight: 3, unitPrice: '500', population: null, computerCannotBuild: false, playerCannotBuild: false,
};

Deno.test('GenericStructure children expand from selector rows like the server prepares them', () => {
  const bundle = { cityProfile: { structures: [] }, genericStructures: [selector] } as unknown as BundledProfilesBundle;
  const structures = expandGenericStructures(bundle).cityProfile.structures;
  assert(structures.map(s => s.reference.contributionId).join() === ['{GS}-0:0', '{GS}-0:1', '{GS}-1:0', '{GS}-1:1'].join());
  const opposite = structures.find(s => s.reference.contributionId === genericChildId('{GS}', 1, 1))!;
  assert(opposite.sizeX === 1 && opposite.sizeY === 2 && opposite.generatedFrom === '{GS}' && opposite.color === 1 && opposite.sprite === 1);
  assert(opposite.reference.packId === pack && opposite.reference.recipeId === opposite.reference.contributionId);
  // Idempotent: a reload of the same bundle adds nothing.
  assert(expandGenericStructures(bundle).cityProfile.structures.length === 4);
  assert(genericParentOf('{GS}-1:0') === '{GS}' && genericParentOf('{GS}') === undefined);
});

Deno.test('bundled Osaka Castle has one localized catalog card with both facings', () => {
  const parent = '{12CA8CE9-7D92-44CA-BB96-47C4A60A8316}';
  const cards = catalogItems('city', 'ja', bundledCatalog()).filter(card =>
    card.variants.some(variant => variant.generic?.parent === parent));
  assert(cards.length === 1 && cards[0].title === '大阪城 · 天守閣');
  const variants = cards[0].variants;
  assert(variants.length === 2);
  assert(variants.every((variant, sprite) =>
    variant.id === genericChildId(parent, 0, sprite) && variant.categoryIds?.join() === '590111'));
});

const base: RenderCatalog = {
  schemaVersion: 2, packId: 'fto-bundled', version: '2', source: { revision: 'rev' }, renderRecipes: [], surfaceSets: {}, masks: {},
  contributions: [{ id: 'bundled-shop', pluginId: 'bundled.plugin', type: 'commercial', sourcePath: 'x' }], plugins: [{ id: 'bundled.plugin', author: 'A' }],
};
function browse(shardUrl: string, shardHash: string): BrowseDocument {
  return {
    schemaVersion: 1, packId: pack, version: '1', contentKey: key, source: { revision: 'rev' }, pluginOrder: ['plugin.a'],
    plugins: [{ id: 'plugin.a', title: 'Plugin A', author: 'B' }],
    contributions: [{ id: '{GS}', pluginId: 'plugin.a', type: 'GenericStructure', sourcePath: 'y', name: 'Office', categories: [{ byid: '1101', hide: false }] }],
    localizations: { 'plugin.a': { packId: pack, sourceRevision: 'rev', sourceLocale: 'en', locales: { ja: { '{GS}/name': { source: 'Office', text: 'オフィス' } } } } },
    notices: [], musicTracks: [], shards: [{ pluginId: 'plugin.a', url: shardUrl, sha256: shardHash, bytes: 1 }],
  };
}

Deno.test('browse documents compose names, categories and localizations; children resolve through their parent', () => {
  const catalog = composeBrowse(base, [browse(`/api/content/${pack}/${key}/recipes/a.json`, 'd'.repeat(64))]);
  assert(catalogHasPack(catalog, pack) && catalogHasPack(catalog, 'fto-bundled') && !catalogHasPack(catalog, 'other'));
  assert(catalogContribution(catalog, '{GS}-1:0')?.id === '{GS}');
  assert(catalogContribution(catalog, 'bundled-shop')?.pluginId === 'bundled.plugin');
  assert(recipeOwner(catalog, '{GS}-0:1')?.pluginId === 'plugin.a' && recipeOwner(catalog, 'bundled-shop') === undefined);
  assert(localizedPluginField(catalog, 'plugin.a', '{GS}/name', 'Office', 'ja') === 'オフィス');
  // The base catalog is unchanged.
  assert(base.contributions!.length === 1 && base.packIds === undefined);
});

Deno.test('recipe shards load once on first use; a failed shard leaves its recipes as missing art', async () => {
  const shard = { packId: pack, pluginId: 'plugin.a', pictures: [], surfaceSets: {}, masks: {},
    renderRecipes: [{ id: '{GS}-0:0', pluginId: 'plugin.a', handler: 'fixed-3d', fields: {}, frames: [], status: 'ready' }] };
  const bytes = new TextEncoder().encode(JSON.stringify(shard));
  const url = `/api/content/${pack}/${key}/recipes/a.json`;
  const original = globalThis.fetch;
  let calls = 0, fail = false;
  globalThis.fetch = async input => { calls++; return String(input) === url && !fail ? new Response(bytes) : new Response('', { status: 404 }); };
  try {
    const catalog = composeBrowse(base, [browse(url, await sha256(bytes))]);
    assert(await withRecipes(catalog, ['bundled-shop']) === catalog, 'no optional recipe, no shard');
    const loaded = await withRecipes(catalog, ['{GS}-0:0']);
    assert(loaded.renderRecipes.some(r => r.id === '{GS}-0:0') && calls === 1);
    // The same object while nothing new is needed, so renderer caches stay valid.
    assert(await withRecipes(loaded, ['{GS}-0:0', '{GS}-1:1']) === loaded && calls === 1);
    assert(referencedRecipes({ city: { structures: [{ definition: { packId: pack, contributionId: '{GS}-0:0', recipeId: '{GS}-0:0' } },
      { definition: { packId: 'fto-bundled', contributionId: 'x', recipeId: 'x' } }] } }, 'fto-bundled').has('{GS}-0:0'));
    // With the previous read only replaced rows are walked; the result is the same.
    const named = (recipeId: string) => Object.freeze({ definition: Object.freeze({ packId: pack, contributionId: recipeId, recipeId }) });
    const first = named('a'), read = Object.freeze({ rows: Object.freeze([first, named('b')]) });
    const known = { state: read, ids: referencedRecipes(read, 'fto-bundled') };
    assert([...known.ids].join() === 'a,b');
    assert([...referencedRecipes({ rows: [named('c'), first] }, 'fto-bundled', known)].sort().join() === 'a,b,c');
    assert([...known.ids].join() === 'a,b', 'the previous result is not changed');
    // Rows that can still change are walked again.
    const open = { rows: [{ definition: { packId: pack, recipeId: 'a' } }] }, before = { state: open, ids: referencedRecipes(open, 'fto-bundled') };
    open.rows[0].definition.recipeId = 'd';
    assert(referencedRecipes(open, 'fto-bundled', before).has('d'));

    fail = true;
    const other = composeBrowse(base, [browse(url, await sha256(bytes))]);
    const missing = await withRecipes(other, ['{GS}-1:0']);
    assert(missing[missingArtRecipes]?.has('{GS}-1:0'), 'failed shard recipes are drawn as placeholders');
  } finally { globalThis.fetch = original; }
});

Deno.test('a GenericStructure design is shown in the selected language', () => {
  const document = browse(`/api/content/${pack}/${key}/recipes/a.json`, 'd'.repeat(64));
  Object.assign(document.contributions[0], { design: 'Type A' });
  document.localizations['plugin.a'].locales.ja['{GS}/design'] = { source: 'Type A', text: 'タイプA' };
  const catalog = composeBrowse(base, [document]);
  const id = genericChildId('{GS}', 0, 0);
  fixedCityDefinitions.push({ ...fixedCityDefinitions[0], reference: { packId: pack, contributionId: id, recipeId: id }, generatedFrom: '{GS}', color: 0, sprite: 0 });
  try {
    const design = (locale: string) => fixedCityCatalog(catalog, locale).find(d => d.reference.contributionId === id)?.orientation;
    assert(design('en') === 'Type A' && design('ja') === 'タイプA');
  } finally { fixedCityDefinitions.pop(); }
});

Deno.test('a GenericStructure card picks children by color and facing; random design keeps the facing', () => {
  const variant = (color: number, sprite: number) => ({ id: genericChildId('{GS}', color, sprite), title: '', label: '', detail: '',
    generic: { parent: '{GS}', color, sprite, colors: 2, sprites: 2 } });
  const item: CatalogItem = { id: 'card', title: 'Office', variants: [variant(0, 0), variant(0, 1), variant(1, 0), variant(1, 1)] };
  assert(genericVariant(item, item.variants[1], { color: 1 }) === '{GS}-1:1');
  assert(genericVariant(item, item.variants[1], { sprite: 0 }) === '{GS}-0:0');
  assert(cityDesigns(item, '{GS}-0:1').join() === ['{GS}-0:1', '{GS}-1:1'].join());
  const plain: CatalogItem = { id: 'plain', title: 'Shop', variants: [{ id: 'a', title: '', label: '1', detail: '' }, { id: 'b', title: '', label: '2', detail: '' }] };
  assert(cityDesigns(plain, 'a').join() === 'a,b');
});

Deno.test('bundledMusic reads only the base pack when optional packs add their own BGM contributions', () => {
  const baseKey = 'a'.repeat(64);
  const baseTrack = { id: 'base-bgm', pluginId: 'bundled.music', url: `/api/content/${bundledPackId}/${baseKey}/media/base.opus`, sha256: 'b'.repeat(64), bytes: 1234, periodFrames: 48000, marginFrames: 4800 };
  const baseWithBgm: RenderCatalog = {
    ...base,
    contentKey: baseKey,
    contributions: [...base.contributions!, { id: 'base-bgm', pluginId: 'bundled.music', type: 'bgm', sourcePath: 'plugins/bundled.music/plugin.xml', name: 'Base Song', author: 'A', href: 'base.opus' }],
    assets: [{ path: 'plugins/bundled.music/base.opus', author: 'A', credits: null, notices: null, mediaType: 'opus', native: { url: baseTrack.url, sha256: baseTrack.sha256, bytes: baseTrack.bytes } }],
    musicTracks: [baseTrack],
  };
  const optTrack = { id: 'opt-bgm', pluginId: 'plugin.a', url: `/api/content/${pack}/${key}/media/opt.opus`, sha256: 'e'.repeat(64), bytes: 2345, periodFrames: 96000, marginFrames: 4800 };
  const optBrowse: BrowseDocument = {
    ...browse(`/api/content/${pack}/${key}/recipes/a.json`, 'd'.repeat(64)),
    contributions: [
      ...browse(`/api/content/${pack}/${key}/recipes/a.json`, 'd'.repeat(64)).contributions,
      { id: 'opt-bgm', pluginId: 'plugin.a', type: 'bgm', sourcePath: 'plugins/plugin.a/plugin.xml', name: 'Optional Song', author: 'B', href: 'opt.opus' },
    ],
    assets: [{ path: 'plugins/plugin.a/opt.opus', author: 'B', credits: null, notices: null, mediaType: 'opus', native: { url: optTrack.url, sha256: optTrack.sha256, bytes: optTrack.bytes } }],
    musicTracks: [optTrack],
  };
  const composed = composeBrowse(baseWithBgm, [optBrowse]);
  assert(uncomposedCatalog(composed) === baseWithBgm);
  const baseEntries = bundledMusic(composed);
  assert(baseEntries.length === 1 && baseEntries[0].id === 'base-bgm');
  const optEntries = catalogMusic(optBrowse as unknown as RenderCatalog, `/api/content/${pack}/${key}/`);
  assert(optEntries.length === 1 && optEntries[0].id === 'opt-bgm');
});

Deno.test('optional pack labels resolve from catalog metadata without hardcoded bundled lookup tables', () => {
  const optBrowse: BrowseDocument = {
    ...browse(`/api/content/${pack}/${key}/recipes/a.json`, 'd'.repeat(64)),
    contributions: [
      { id: '{OPT-SIG}', pluginId: 'plugin.a', type: 'railSignal', sourcePath: 'y', name: 'LED Signal' },
      { id: '{OPT-POLE}', pluginId: 'plugin.a', type: 'electricPole', sourcePath: 'y', name: 'Steel Pole' },
      { id: '{OPT-FENCE}', pluginId: 'plugin.a', type: 'land', sourcePath: 'y', name: 'Stone Wall', group: 'Walls' },
      { id: '{OPT-ROAD}', pluginId: 'plugin.a', type: 'road', sourcePath: 'y', name: 'Highway 3', style: 'highway', sidewalk: 'none', lanes: 3 },
      { id: '{OPT-FOREST}', pluginId: 'plugin.a', type: 'land', sourcePath: 'y', name: 'Bamboo Grove', group: 'Bamboo' },
    ],
    localizations: {
      'plugin.a': {
        packId: pack, sourceRevision: 'rev', sourceLocale: 'en',
        locales: {
          ja: {
            '{OPT-SIG}/name': { source: 'LED Signal', text: 'LED信号機' },
            '{OPT-POLE}/name': { source: 'Steel Pole', text: '鋼製架線柱' },
            '{OPT-FENCE}/name': { source: 'Stone Wall', text: '石垣' },
            '{OPT-ROAD}/name': { source: 'Highway 3', text: '高速道路3' },
            '{OPT-FOREST}/name': { source: 'Bamboo Grove', text: '竹林' },
            '{OPT-FOREST}/group': { source: 'Bamboo', text: '竹' },
          },
        },
      },
    },
  };
  const composed = composeBrowse(base, [optBrowse]);
  assert(signalTitle('{OPT-SIG}', 'en', composed) === 'LED Signal');
  assert(signalTitle('{OPT-SIG}', 'ja', composed) === 'LED信号機');
  assert(poleTitle('{OPT-POLE}', 'en', composed) === 'Steel Pole');
  assert(poleTitle('{OPT-POLE}', 'ja', composed) === '鋼製架線柱');
  assert(fenceLabel('{OPT-FENCE}', 'en', composed) === 'Stone Wall');
  assert(fenceLabel('{OPT-FENCE}', 'ja', composed) === '石垣');
  const roadEntry = { definition: { packId: pack, contributionId: '{OPT-ROAD}', recipeId: '{OPT-ROAD}' } };
  assert(roadTitle(roadEntry, 'en', composed) === 'Highway 3');
  assert(roadTitle(roadEntry, 'ja', composed) === '高速道路3');
  assert(roadGroupText(roadEntry, 'en', composed) === 'highway');
  const forestDef = {
    reference: { packId: pack, contributionId: '{OPT-FOREST}', recipeId: '{OPT-FOREST}' },
    handler: 'forest', selections: [], price: '10', gridX: 1, gridY: 1, population: null, computerCannotBuild: false, remover: false,
  };
  assert(groundGroup(forestDef, messages.en, 'en', composed).title === 'Bamboo');
  assert(groundGroup(forestDef, messages.ja, 'ja', composed).label === '竹林');
});

Deno.test('CityRenderPlan draws placeholders for optional source-diagnostic and missing-shard buildings without failing', () => {
  const fixed = bundledProfiles.cityProfile.structures.filter(s => s.kind === 'fixed' && s.sizeX === 1 && s.sizeY === 1 && s.minimumHeight === 1);
  assert(fixed.length >= 2);
  const [diagStruct, missStruct] = fixed;
  // Use a different base packId on the catalog so both definitions behave as optional-pack entries.
  const diagCatalog: RenderCatalog = {
    ...base,
    packId: 'synthetic-base-pack',
    packIds: ['synthetic-base-pack', diagStruct.reference.packId],
    renderRecipes: [{
      id: diagStruct.reference.recipeId, pluginId: 'plugin.a', handler: 'fixed-3d', fields: {}, status: 'source-diagnostic',
      frames: [{ key: '0/0/0', cell: [0, 0, 0], status: 'invalid-source-crop', selector: {} }],
    }],
    [missingArtRecipes]: new Set([missStruct.reference.recipeId]),
  };
  const read = {
    map: { width: 8, height: 8, levels: 8 },
    terrain: { cells: Array.from({ length: 64 }, () => ({ ground: 2 })) },
    mixed: {
      city: {
        structures: [
          { id: 'b1', definition: diagStruct.reference, location: { x: 2, y: 2, z: 2 }, height: 1, construction: [], halves: [] },
          { id: 'b2', definition: missStruct.reference, location: { x: 4, y: 2, z: 2 }, height: 1, construction: [], halves: [] },
        ],
        ground: [], properties: [], fences: [],
      },
    },
  } as unknown as ReadState;
  const plan = new CityRenderPlan(read, diagCatalog, { season: 'spring', night: false });
  assert(plan.layers.length === 2);
  assert(plan.layers.every(l => l.frame.status === 'invalid-source-crop'));
});
