import { loadRenderCatalog } from './content-recipes.ts';
import { getEnabledPacks, type BundledPackInfo } from './content-profiles.ts';
import { composeBrowse, loadBrowse } from './pack-catalogs.ts';

let basePending: ReturnType<typeof loadRenderCatalog> | undefined;
let pending: ReturnType<typeof loadRenderCatalog> | undefined;

/** The verified bundled pack's own catalog, shared by bundledCatalog() and bundled-only readers (such as BGM). */
export function baseCatalog(bundled?: BundledPackInfo): ReturnType<typeof loadRenderCatalog> {
  return basePending ??= loadRenderCatalog(undefined, undefined, bundled).catch(error => { basePending = undefined; throw error; });
}

// Catalog previews and source attribution share the same verified base catalog: the bundled
// catalog with every enabled optional pack's browse document (names, categories, localizations).
// Recipes of optional packs load on demand (pack-catalogs.ts withRecipes).
export function bundledCatalog(): ReturnType<typeof loadRenderCatalog> {
  return pending ??= (async () => {
    const packs = getEnabledPacks().filter(p => p.browseUrl);
    const [base, ...browse] = await Promise.all([baseCatalog(), ...packs.map(p => loadBrowse(p))]);
    return composeBrowse(base, browse);
  })().catch(error => { pending = undefined; throw error; });
}
