import type { RenderCatalog } from './content-recipes.ts';

type Contribution = NonNullable<RenderCatalog['contributions']>[number];
type Plugin = NonNullable<RenderCatalog['plugins']>[number];
// Keyed by the arrays, which derived catalogs (shards, colors, art overlays) share by reference.
const contributionIndex = new WeakMap<object, Map<string, Contribution>>();
const pluginIndex = new WeakMap<object, Map<string, Plugin>>();

/** A GenericStructure child's parent ID ({parent}-{color}:{sprite}). */
export const genericParentOf = (id: string) => /^(.*)-\d+:\d+$/.exec(id)?.[1];

/** A contribution by ID, using the parent for a GenericStructure child's catalog metadata. */
export function catalogContribution(catalog: Pick<RenderCatalog, 'contributions'>, id: string): Contribution | undefined {
  const rows = catalog.contributions;
  if (!rows) return;
  let index = contributionIndex.get(rows);
  if (!index) { index = new Map(rows.map(c => [c.id, c])); contributionIndex.set(rows, index); }
  const entry = index.get(id);
  const parent = entry ? entry.generatedFrom : genericParentOf(id);
  return (parent === undefined ? undefined : index.get(parent)) ?? entry;
}

export function catalogPlugin(catalog: Pick<RenderCatalog, 'plugins'>, id: string): Plugin | undefined {
  const rows = catalog.plugins;
  if (!rows) return;
  let index = pluginIndex.get(rows);
  if (!index) { index = new Map(rows.map(p => [p.id, p])); pluginIndex.set(rows, index); }
  return index.get(id);
}

/** Whether a catalog (composed or not) carries a pack's text. */
export const catalogHasPack = (catalog: Pick<RenderCatalog, 'packId' | 'packIds'>, packId: string) =>
  catalog.packId === packId || !!catalog.packIds?.includes(packId);
