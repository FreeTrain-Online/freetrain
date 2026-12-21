import type { Definition, RailwayPreview } from '../generated/contracts.ts';
import { cityProfile } from './city-state.ts';
import { traversal, type Layer, type Recipe, type RenderCatalog, type Vec3 } from './content-recipes.ts';
import { catalogContribution, catalogHasPack } from './catalog-index.ts';
import { contentText } from './content-localization.ts';
import { messages, type Locale } from './localization.ts';

const roadLabels = {
  '{7254CD19-38B1-42DB-84E3-88F9A5C88E42}': { label: 'roadDh', description: 'roadDhDescription', group: 'roadTwoLanes' },
  '{8DB8AF0F-B615-4BC1-8160-9706FDF6FB6B}': { label: 'roadA3', description: 'roadA3Description', group: 'roadTwoLanes' },
  '{FAF0E7F9-3BCA-49B4-9F80-D0216B2D136A}': { label: 'roadSyosei', description: 'roadSyoseiDescription', group: 'roadOneLane' },
} as const;
export type RoadLabelKey = (typeof roadLabels)[keyof typeof roadLabels]['label'];
export interface RoadStyleEntry {
  definition: Definition;
  label?: (typeof roadLabels)[keyof typeof roadLabels]['label'];
  description?: (typeof roadLabels)[keyof typeof roadLabels]['description'];
  group?: (typeof roadLabels)[keyof typeof roadLabels]['group'];
}
export const roadStyles: RoadStyleEntry[] = cityProfile.roads.map(definition => ({
  definition, ...(roadLabels[definition.contributionId as keyof typeof roadLabels] ?? {}),
}));
export const roadGroups = ['roadTwoLanes', 'roadOneLane'] as const;
export const roadDirections = ['signalNorth', 'signalEast', 'signalSouth', 'signalWest'] as const;
// Traffic draws roads before accessory and rail, after the rear fence pass.
export const roadDrawOrder = 8;

export function roadStyle(definition: Definition) {
  return roadStyles.find(s => s.definition.packId === definition.packId &&
    s.definition.contributionId === definition.contributionId && s.definition.recipeId === definition.recipeId);
}

export function roadTitle(style: RoadStyleEntry, locale: Locale, catalog?: RenderCatalog): string {
  if (style.label) return messages[locale][style.label];
  const contrib = catalog && catalogContribution(catalog, style.definition.contributionId);
  if (contrib) return contentText(catalog, contrib, 'name', contrib.name ?? '', locale) || style.definition.contributionId;
  return style.definition.contributionId;
}

export function roadDescription(style: RoadStyleEntry, locale: Locale, catalog?: RenderCatalog): string {
  if (style.description) return messages[locale][style.description];
  const contrib = catalog && catalogContribution(catalog, style.definition.contributionId);
  if (contrib) return contentText(catalog, contrib, 'description', contrib.description ?? '', locale);
  return '';
}

export function roadGroupText(style: RoadStyleEntry, locale: Locale, catalog?: RenderCatalog): string {
  if (style.group) return messages[locale][style.group];
  const contrib = catalog && catalogContribution(catalog, style.definition.contributionId);
  const lanes = contrib?.lanes;
  if (lanes === 1) return messages[locale].roadOneLane;
  if (lanes === 2) return messages[locale].roadTwoLanes;
  return contrib?.style ?? '';
}

export function roadStyleMetadata(catalog: RenderCatalog, definition: Definition) {
  const declaration = catalogContribution(catalog, definition.contributionId);
  const styleAttr = declaration?.declaration?.children.find(child => child.tag === 'style')?.attributes;
  const styleName = declaration?.style ?? styleAttr?.name;
  const sidewalk = declaration?.sidewalk ?? styleAttr?.sidewalk;
  const lanes = declaration?.lanes ?? (styleAttr?.lanes !== undefined ? Number(styleAttr.lanes) : undefined);
  if (!catalogHasPack(catalog, definition.packId) || !roadStyle(definition) || declaration?.type !== 'road' ||
      !styleName || !sidewalk || !Number.isInteger(lanes) || lanes! < 0 || lanes! > 32)
    throw new Error('Road style metadata unavailable');
  return { lanes: lanes!, style: styleName, sidewalk };
}

// Traffic stores eight heading bits; RoadPattern's sprite index packs the four cardinal bits.
export function roadMask(edges: number): number {
  return (edges & 1) | (edges & 4) >> 1 | (edges & 16) >> 2 | (edges & 64) >> 3;
}

export function roadLayer(recipe: Recipe | undefined, id: string, position: Vec3, mask: number): Layer {
  const frame = recipe?.frames.find(f => f.selector.connections === mask);
  if (recipe?.handler !== 'road' || frame?.status !== 'ready') throw new Error('Road frame unavailable: ' + id + '/' + mask);
  return { entityId: id, recipeId: recipe.id, position, frame };
}

// RoadContribution.previewPattern, with empty trailing rows and cells omitted.
const previewPatterns = [
  [[0,0,0,10], [0,0,0,10], [0,0,0,10,0,8], [0,0,0,6,5,11], [0,0,0,0,0,10,0,0,12,3],
    [0,0,0,0,0,10,0,12,3], [5,5,5,5,5,15,5,3], [0,0,0,0,0,2]],
  [[], [], [0,5,5,5,5,13,5,5,5,5], [0,0,0,0,0,10], [0,0,0,0,12,15,13,1], [0,0,0,0,14,15,11], [0,0,0,0,6,7,3]],
  [[], [], [], [0,0,0,0,0,0,8], [0,0,0,0,0,0,10], [0,0,0,4,5,1,10], [0,0,0,0,0,0,10], [0,0,0,0,0,0,2]],
] as const;
export const roadPreviewCount = previewPatterns.length;

export function roadCatalogLayers(recipe: Recipe, pattern: number): Layer[] {
  const rows = previewPatterns[pattern];
  if (!rows) throw new Error('Road preview pattern unavailable');
  return traversal(rows.flatMap((row, x) => Array.from(row).flatMap((mask, y) =>
    mask ? [roadLayer(recipe, recipe.id, [9 - x, y - 5, 0], mask)] : [])));
}

export function roadPreviewLayers(catalog: RenderCatalog, preview: RailwayPreview, centerX: number, cut: number, water: number): Layer[] {
  if (!preview.legal || preview.query.infrastructure !== 'road') return [];
  const recipes = new Map(catalog.renderRecipes.filter(r => r.handler === 'road').map(r => [r.id, r]));
  return traversal(preview.cells.flatMap(({ position: { x, y, z }, beforeRoad, afterRoad }) => {
    if (!afterRoad || beforeRoad?.mask === afterRoad.mask || z < water || z > cut) return [];
    const definition = afterRoad.definition;
    if (!catalogHasPack(catalog, definition.packId) || !roadStyle(definition)) throw new Error('Road preview binding unavailable');
    return [roadLayer(recipes.get(definition.recipeId), 'road-preview', [x - centerX, y, z], afterRoad.mask)];
  }));
}
