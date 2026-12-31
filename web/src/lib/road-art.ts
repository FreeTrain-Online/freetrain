import type { Definition, RailwayPreview } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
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

/** Diagonal roads look straight in this style: its corner tiles are cut straight across, or a second sheet has such tiles. */
export function roadDiagonal(catalog: RenderCatalog | undefined, definition: Definition): boolean {
  const contribution = catalog && catalogContribution(catalog, definition.contributionId);
  return contribution?.corners === 'straight' || contribution?.diagonal === true;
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
  return { lanes: lanes!, style: styleName, sidewalk, diagonal: roadDiagonal(catalog, definition) };
}

// Traffic stores eight heading bits; RoadPattern's sprite index packs the four cardinal bits.
export function roadMask(edges: number): number {
  return (edges & 1) | (edges & 4) >> 1 | (edges & 16) >> 2 | (edges & 64) >> 3;
}

/** The connections of the road a few voxels away, or 0 where no road of the same style is. */
export type RoadNeighbour = (dx: number, dy: number) => number;
const steps = { 1: [0, -1], 2: [1, 0], 4: [0, 1], 8: [-1, 0] } as const;
type Side = keyof typeof steps;
const sides = [1, 2, 4, 8] as const;
const opposite = (side: number) => (side < 4 ? side << 2 : side >> 2) as Side;
const isStreet = (mask: number) => mask === 5 || mask === 10;
const isCorner = (mask: number) => mask === 3 || mask === 6 || mask === 9 || mask === 12;

/** The tile of a style's diagonal sheet, numbered as in RenderRecipeCompiler.cs, or 0 for its ordinary tile.
 * A diagonal road is a staircase: each corner is followed by the corner that turns back.
 * For a dead end or junction the number is the sides where a diagonal leaves, as connection bits. */
export function roadDiagonalTile(mask: number, at: RoadNeighbour): number {
  const beyond = (side: Side, dx = 0, dy = 0) => at(dx + steps[side][0], dy + steps[side][1]);
  const stairs = (corner: number, dx = 0, dy = 0) => sides.filter(side => corner & side && beyond(side, dx, dy) === (15 & ~corner));
  if (isCorner(mask)) {
    const found = stairs(mask);
    if (!found.length) return 0;
    // A curve needs the street tile beyond the other side; anything else there meets a plain cut.
    if (found.length === 2 || !isStreet(beyond((mask & ~found[0]) as Side))) return 1;
    return found[0] & 5 ? 2 : 3;
  }
  const turn = (end: Side) => {
    const corner = beyond(end);
    if (!isCorner(corner)) return 0;
    const away = corner & ~opposite(end), found = stairs(corner, ...steps[end]);
    return found.length === 1 && found[0] === away ? (away & 9 ? 1 : 2) : 0;
  };
  if (!isStreet(mask)) return sides.reduce<number>((leaving, side) => mask & side && turn(side) ? leaving | side : leaving, 0);
  return mask === 5 ? turn(1) + 3 * turn(4) : turn(8) + 3 * turn(2);
}

export function roadLayer(recipe: Recipe | undefined, id: string, position: Vec3, mask: number, at?: RoadNeighbour): Layer {
  const diagonal = at && recipe?.frames.some(f => f.selector.diagonal) ? roadDiagonalTile(mask, at) : 0;
  // A sheet without shaped junctions leaves those to the ordinary tiles.
  const find = (variant: number) => recipe?.frames.find(f => f.selector.connections === mask && (f.selector.diagonal ?? 0) === variant);
  const frame = find(diagonal) ?? find(0);
  if (recipe?.handler !== 'road' || frame?.status !== 'ready') throw new Error('Road frame unavailable: ' + id + '/' + mask);
  return { entityId: id, recipeId: recipe.id, position, frame };
}

// The first of RoadContribution's three previewPattern networks, with empty trailing rows and
// cells omitted. ExAV steps through all three; one picture shows every kind of road piece.
const previewPattern = [
  [0,0,0,10], [0,0,0,10], [0,0,0,10,0,8], [0,0,0,6,5,11], [0,0,0,0,0,10,0,0,12,3],
  [0,0,0,0,0,10,0,12,3], [5,5,5,5,5,15,5,3], [0,0,0,0,0,2],
] as const;

export function roadCatalogLayers(recipe: Recipe): Layer[] {
  // The pattern's rows run against X.
  return traversal(previewPattern.flatMap((row, x) => Array.from(row).flatMap((mask, y) =>
    mask ? [roadLayer(recipe, recipe.id, [9 - x, y - 5, 0], mask, (dx, dy) => (previewPattern[x - dx] as readonly number[] | undefined)?.[y + dy] ?? 0)] : [])));
}

export function roadPreviewLayers(catalog: RenderCatalog, preview: RailwayPreview, read: ReadState, centerX: number, cut: number, water: number): Layer[] {
  if (!preview.legal || preview.query.infrastructure !== 'road') return [];
  const recipes = new Map(catalog.renderRecipes.filter(r => r.handler === 'road').map(r => [r.id, r]));
  const at = (x: number, y: number, z: number) => `${x},${y},${z}`;
  // The roads after the edit: the untouched ones of the world, then the cells of the preview.
  const roads = new Map<string, { mask: number; recipeId: string }>();
  for (const { position: p, traffic } of read.mixed?.voxels ?? [])
    if (traffic?.road) roads.set(at(p.x, p.y, p.z), { mask: roadMask(traffic.road.edges), recipeId: traffic.road.definition.recipeId });
  for (const { position: p, afterRoad } of preview.cells) {
    if (afterRoad) roads.set(at(p.x, p.y, p.z), { mask: afterRoad.mask, recipeId: afterRoad.definition.recipeId });
    else roads.delete(at(p.x, p.y, p.z));
  }
  return traversal(preview.cells.flatMap(({ position: { x, y, z }, beforeRoad, afterRoad }) => {
    if (!afterRoad || beforeRoad?.mask === afterRoad.mask || z < water || z > cut) return [];
    const definition = afterRoad.definition;
    if (!catalogHasPack(catalog, definition.packId) || !roadStyle(definition)) throw new Error('Road preview binding unavailable');
    return [roadLayer(recipes.get(definition.recipeId), 'road-preview', [x - centerX, y, z], afterRoad.mask, (dx, dy) => {
      const road = roads.get(at(x + dx, y + dy, z));
      return road?.recipeId === definition.recipeId ? road.mask : 0;
    })];
  }));
}
