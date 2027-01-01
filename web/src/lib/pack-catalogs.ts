/**
 * Optional-pack content in the browser (multi-pack design §1.4 and §4, C1). The bundled catalog stays
 * one verified file. Each enabled optional pack adds:
 * - browse.json: plugins, contribution summaries with categories, localizations and recipe shard
 *   descriptors. Merged into the base catalog so names, categories and provenance resolve for any pack.
 * - recipes/*.json: one plugin's recipes with the pictures, surface sets and masks they use, loaded on
 *   first use (map visibility or a catalog preview) and merged into a new catalog object.
 * Contribution and recipe IDs are unique across the enabled set (the server rejects collisions), so a
 * recipe is keyed by its ID alone. A shard that fails to load leaves its recipes as missing art.
 */
import { missingArtRecipes, PluginContentError, sha256, validateCatalog, type RenderCatalog } from './content-recipes.ts';
import { failureReason, MediaLoadError, missingAssets } from './missing-assets.ts';
import {isImmutable} from './immutable-sharing.ts';

export interface ShardDescriptor { pluginId: string; url: string; sha256: string; bytes: number }
export interface BrowseDocument {
  schemaVersion: 1; packId: string; version: string; contentKey: string;
  source: { revision: string };
  pluginOrder: string[];
  plugins: NonNullable<RenderCatalog['plugins']>;
  contributions: NonNullable<RenderCatalog['contributions']>;
  localizations: NonNullable<RenderCatalog['localizations']>;
  notices: { path: string; url: string; sha256: string }[];
  musicTracks: NonNullable<RenderCatalog['musicTracks']>;
  /** Departure bell recordings (MelodySet). */
  assets?: NonNullable<RenderCatalog['assets']>;
  shards: ShardDescriptor[];
}
export interface PackDescriptor { id: string; version: string; browseUrl?: string | null; browseHash?: string | null }
interface Shard {
  packId: string; pluginId: string;
  renderRecipes: RenderCatalog['renderRecipes'];
  pictures: NonNullable<RenderCatalog['pictures']>;
  surfaceSets: RenderCatalog['surfaceSets'];
  masks: RenderCatalog['masks'];
}

const safeUrl = (url: string, pack: string) =>
  new RegExp(`^/api/content/${pack.replaceAll('.', '\\.')}/[0-9a-f]{64}/`).test(url) && !/[?#%\\]|(^|\/)\.\.?($|\/)/.test(url);

async function fetchVerified(url: string, hash: string, signal?: AbortSignal): Promise<unknown> {
  const response = await fetch(url, { signal, credentials: 'same-origin' });
  if (!response.ok) throw new MediaLoadError('unavailable', `Pack content unavailable (${response.status})`);
  const bytes = new Uint8Array(await response.arrayBuffer());
  if (await sha256(bytes) !== hash) throw new MediaLoadError('mismatch', 'Pack content hash mismatch');
  return JSON.parse(new TextDecoder().decode(bytes));
}

const browseCache = new Map<string, Promise<BrowseDocument>>();
const browseKey = (pack: PackDescriptor) => `${pack.id}#${pack.browseUrl ?? ''}#${pack.browseHash ?? ''}`;

/** Shares an already hash-verified browse document with bundledCatalog() so startup never decodes it twice. */
export function rememberBrowse(pack: PackDescriptor, candidate: unknown): void {
  if (!pack.browseUrl || !pack.browseHash || !safeUrl(pack.browseUrl, pack.id) || !/^[0-9a-f]{64}$/.test(pack.browseHash)) return;
  const browse = candidate as Partial<BrowseDocument> | null;
  if (!browse || browse.schemaVersion !== 1 || browse.packId !== pack.id || browse.version !== pack.version || !Array.isArray(browse.shards) ||
      browse.shards.some(s => !safeUrl(s.url, pack.id) || !/^[0-9a-f]{64}$/.test(s.sha256))) return;
  browseCache.set(browseKey(pack), Promise.resolve(browse as BrowseDocument));
}

/** One pack's verified browse document. */
export async function loadBrowse(pack: PackDescriptor, signal?: AbortSignal): Promise<BrowseDocument> {
  if (!pack.browseUrl || !pack.browseHash || !safeUrl(pack.browseUrl, pack.id) || !/^[0-9a-f]{64}$/.test(pack.browseHash))
    throw new Error('Invalid browse descriptor');
  const key = browseKey(pack);
  const existing = browseCache.get(key);
  if (existing) return existing;
  const pending = (async () => {
    const browse = await fetchVerified(pack.browseUrl!, pack.browseHash!, signal) as BrowseDocument;
    if (browse.schemaVersion !== 1 || browse.packId !== pack.id || browse.version !== pack.version || !Array.isArray(browse.shards) ||
        browse.shards.some(s => !safeUrl(s.url, pack.id) || !/^[0-9a-f]{64}$/.test(s.sha256)))
      throw new PluginContentError('Invalid browse document');
    return browse;
  })().catch(error => { browseCache.delete(key); throw error; });
  browseCache.set(key, pending);
  return pending;
}

/** Composition state shared by every catalog derived from one base. */
interface Composition {
  /** The uncomposed base catalog (bundled pack alone, before optional browse documents are merged). */
  rawBase: RenderCatalog;
  base: RenderCatalog;
  browse: readonly BrowseDocument[];
  /** Recipe (contribution) ID to its pack and plugin; GenericStructure children resolve through their parent. */
  owners: Map<string, { pack: BrowseDocument; pluginId: string }>;
  shards: Map<string, Promise<Shard | undefined>>;
  loaded: Map<string, Shard>;
  failed: Set<string>;
  merged?: { key: string; catalog: RenderCatalog };
}
const compositions = new WeakMap<RenderCatalog, Composition>();
const childPattern = /^(.*)-\d+:\d+$/;

/** The base catalog with every browse document's contributions, plugins and localizations. */
export function composeBrowse(base: RenderCatalog, browse: readonly BrowseDocument[]): RenderCatalog {
  if (!browse.length) return base;
  const catalog: RenderCatalog = {
    ...base,
    packIds: [base.packId, ...browse.map(b => b.packId)],
    plugins: [...(base.plugins ?? []), ...browse.flatMap(b => b.plugins)],
    contributions: [...(base.contributions ?? []), ...browse.flatMap(b => b.contributions)],
    localizations: Object.assign({}, base.localizations, ...browse.map(b => b.localizations)),
    assets: [...(base.assets ?? []), ...browse.flatMap(b => b.assets ?? [])],
  };
  const owners = new Map<string, { pack: BrowseDocument; pluginId: string }>();
  for (const pack of browse) for (const c of pack.contributions) owners.set(c.id, { pack, pluginId: c.pluginId });
  compositions.set(catalog, { rawBase: base, base: catalog, browse, owners, shards: new Map(), loaded: new Map(), failed: new Set() });
  return catalog;
}

/** The uncomposed base pack catalog behind a composed catalog, or the catalog itself when uncomposed. */
export function uncomposedCatalog(catalog: RenderCatalog): RenderCatalog {
  return compositions.get(baseOf(catalog))?.rawBase ?? catalog;
}

/** The optional pack and plugin that own a recipe, when an optional pack does. */
export function recipeOwner(catalog: RenderCatalog, recipeId: string): { packId: string; pluginId: string } | undefined {
  const c = compositions.get(baseOf(catalog));
  const owner = c?.owners.get(recipeId) ?? c?.owners.get(childPattern.exec(recipeId)?.[1] ?? '');
  return owner && { packId: owner.pack.packId, pluginId: owner.pluginId };
}

const bases = new WeakMap<RenderCatalog, RenderCatalog>();
const baseOf = (catalog: RenderCatalog) => bases.get(catalog) ?? catalog;

function loadShard(c: Composition, pack: BrowseDocument, descriptor: ShardDescriptor): Promise<Shard | undefined> {
  let pending = c.shards.get(descriptor.url);
  if (!pending) {
    pending = fetchVerified(descriptor.url, descriptor.sha256).then(value => {
      const shard = value as Shard;
      if (shard.packId !== pack.packId || shard.pluginId !== descriptor.pluginId) throw new PluginContentError('Shard identity mismatch', descriptor.pluginId);
      // The same frame, surface and mask checks as a whole catalog.
      validateCatalog({ schemaVersion: 2, packId: pack.packId, version: pack.version, source: pack.source, renderRecipes: shard.renderRecipes,
        surfaceSets: shard.surfaceSets, masks: shard.masks, plugins: pack.plugins }, { id: pack.packId, version: pack.version,
        catalogUrl: descriptor.url.slice(0, descriptor.url.indexOf('/recipes/') + 1) + 'catalog.json' });
      c.loaded.set(descriptor.url, shard);
      return shard;
    }).catch(error => {
      c.failed.add(descriptor.url);
      // Listed once per plugin: the shard carries the plugin's recipes and their surfaces.
      missingAssets.report({ kind: 'picture', packId: pack.packId, pluginId: descriptor.pluginId, contributionId: descriptor.pluginId,
        url: descriptor.url, reason: error instanceof PluginContentError ? 'mismatch' : failureReason(error) });
      return undefined;
    });
    c.shards.set(descriptor.url, pending);
  }
  return pending;
}

/**
 * A catalog able to draw <paramref name="recipeIds"/>: the composed base plus every shard loaded so far.
 * The same object is returned while no new shard is needed, so renderers keep their caches. Recipes whose
 * shard failed are listed as missing art.
 */
export async function withRecipes(catalog: RenderCatalog, recipeIds: Iterable<string>): Promise<RenderCatalog> {
  const base = baseOf(catalog), c = compositions.get(base);
  if (!c) return catalog;
  const wanted = new Map<string, { pack: BrowseDocument; shard: ShardDescriptor }>();
  const shardOf = new Map<string, string>();
  const missing = new Set<string>();
  for (const id of recipeIds) {
    const owner = c.owners.get(id) ?? c.owners.get(childPattern.exec(id)?.[1] ?? '');
    if (!owner) continue;
    const shard = owner.pack.shards.find(s => s.pluginId === owner.pluginId);
    if (!shard) { missing.add(id); continue; }
    wanted.set(shard.url, { pack: owner.pack, shard });
    shardOf.set(id, shard.url);
  }
  await Promise.all([...wanted.values()].filter(w => !c.loaded.has(w.shard.url) && !c.failed.has(w.shard.url))
    .map(w => loadShard(c, w.pack, w.shard)));
  for (const [id, url] of shardOf) if (c.failed.has(url)) missing.add(id);
  // Nothing loaded or failed yet: the composed base draws everything asked for.
  if (!c.loaded.size && !c.failed.size && !missing.size) return base;
  const key = [...c.loaded.keys()].sort().join('\n') + '\n' + [...c.failed].sort().join('\n');
  if (c.merged?.key === key && missing.size === 0) return c.merged.catalog;
  if (c.merged?.key !== key) {
    const shards = [...c.loaded.values()];
    const merged: RenderCatalog = {
      ...base,
      renderRecipes: [...base.renderRecipes, ...shards.flatMap(s => s.renderRecipes)],
      pictures: [...(base.pictures ?? []), ...shards.flatMap(s => s.pictures)],
      surfaceSets: Object.assign({}, base.surfaceSets, ...shards.map(s => s.surfaceSets)),
      masks: Object.assign({}, base.masks, ...shards.map(s => s.masks)),
      [missingArtRecipes]: new Set([...(base[missingArtRecipes] ?? [])]),
    };
    bases.set(merged, base);
    c.merged = { key, catalog: merged };
  }
  if (missing.size) {
    const known = c.merged!.catalog[missingArtRecipes] as Set<string>;
    for (const id of missing) known.add(id);
  }
  return c.merged!.catalog;
}

/** Every definition a read references outside the base pack: their recipes are the ones a scene draws.
 * With the previous read and its result, only replaced rows are walked. The result then also keeps
 * recipes no longer referenced, which are loaded already. */
export function referencedRecipes(state: unknown, basePack: string, previous?: { state: unknown; ids: ReadonlySet<string> }): Set<string> {
  const ids = new Set<string>(previous?.ids);
  const visit = (node: unknown, before: unknown, depth: number) => {
    if (depth > 12 || node === null || typeof node !== 'object') return;
    // Live reads are deeply frozen: the same row has the same contents.
    if (node === before && isImmutable(node)) return;
    if (Array.isArray(node)) {
      const old: unknown[] = Array.isArray(before) ? before : [];
      if (node.length && typeof node[0] === 'object') node.forEach((v, i) => visit(v, old[i], depth + 1));
      return;
    }
    const o = node as Record<string, unknown>, old = (before && typeof before === 'object' ? before : {}) as Record<string, unknown>;
    if (typeof o.packId === 'string' && typeof o.recipeId === 'string' && o.packId !== basePack) ids.add(o.recipeId);
    for (const [key, v] of Object.entries(o)) if (v !== null && typeof v === 'object') visit(v, old[key], depth + 1);
  };
  visit(state, previous?.state, 0);
  return ids;
}
