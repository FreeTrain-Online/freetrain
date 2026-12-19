// Stable ExAV 2.1.1.12, RRCrossing.cs. Original authors, LGPL-2.1-or-later.
import type { Definition } from '../generated/contracts.ts';
import { bundledProfiles } from './content-profiles.ts';
const art = bundledProfiles.crossingArt;
import type { Frame, RenderCatalog } from './content-recipes.ts';

export const crossingId = art.frames[0].pictureId;
export const isCrossing = (definition: Definition) =>
  definition.packId === 'exav-stable-bundled' &&
  definition.contributionId === crossingId && definition.recipeId === crossingId;

// The source alternates the two closed pictures every three game minutes.
export const crossingFlash = (tick: string) => Number(BigInt(tick) / 3n % 2n);

const catalogs = new WeakMap<RenderCatalog, RenderCatalog>();
export function crossingCatalog(catalog: RenderCatalog): RenderCatalog {
  const cached = catalogs.get(catalog);
  if (cached) return cached;
  const recipe = catalog.renderRecipes.find(r => r.id === crossingId);
  if (catalog.packId !== 'exav-stable-bundled' ||
      catalog.source.revision !== art.sourceRevision || recipe?.handler !== 'metadata') return catalog;

  const frames = art.frames.map(({ rectangle: [x, y, width, height], anchor: [ax, ay], ...frame }): Frame =>
    ({ ...frame, rectangle: [x, y, width, height], anchor: [ax, ay], cell: [0, 0, 0], status: 'ready' }));
  const result = {
    ...catalog,
    renderRecipes: catalog.renderRecipes.map(r => r === recipe
      ? { ...r, handler: 'source-geometry', frames } : r),
    surfaceSets: { ...catalog.surfaceSets, [crossingId]: art.sets },
    masks: { ...catalog.masks, ...art.masks },
  };
  catalogs.set(catalog, result);
  catalogs.set(result, result);
  return result;
}
