// Retired into core from ExAV 2.1.1.12 plugin jp.co.tripod.chiname.lib ("Pedestrian Crossings" / 横断歩道)
// by C477@2両目 (RoadAccessory: RoadAccessoryContribution, ControllerForm, ControllerImpl), LGPL-2.1-or-later.
import type { RailwayPreview } from '../generated/contracts.ts';
import { catalogContribution } from './catalog-index.ts';
import { contentText } from './content-localization.ts';
import { bundledProfiles, type RoadAccessoryData } from './content-profiles.ts';
import { instantiate, traversal, type Layer, type RenderCatalog } from './content-recipes.ts';
import type { Locale } from './localization.ts';
import { roadCarAxis } from './road-cars.ts';
import type { ReadState } from './session-client.ts';

/** Every road accessory of the enabled packs. The bundled plugins declare none. */
export const roadAccessories: readonly RoadAccessoryData[] = bundledProfiles.roadAccessories;
export const roadAccessory = (id: string | undefined) => roadAccessories.find(a => a.reference.contributionId === id);
export function roadAccessoryTitle(accessory: RoadAccessoryData, locale: Locale, catalog?: RenderCatalog): string {
  const contribution = catalog && catalogContribution(catalog, accessory.reference.contributionId);
  return (contribution ? contentText(catalog, contribution, 'name', accessory.name, locale) : accessory.name) || accessory.reference.contributionId;
}

// RoadAccessoryContribution.create: sprite 1 (N–S) for a road with a north edge, else 0
// (E–W): the reverse of DummyCar's numbering. Mirrors RoadAccessoryConstruction.Axis.
export const roadAccessoryAxis = (edges: number): 0 | 1 => roadCarAxis(edges) === 0 ? 1 : 0;

/** ControllerImpl.drawVoxel: both sprites, translucent, where a placement quote is legal. */
export function roadAccessoryPreviewLayers(catalog: RenderCatalog, preview: RailwayPreview, read: ReadState, centerX: number, cut: number): Layer[] {
  if (!preview.legal || preview.query.infrastructure !== 'accessory' || preview.query.action !== 'lay') return [];
  const { x, y, z } = preview.query.from;
  if (z > cut) return [];
  const recipe = catalog.renderRecipes.find(r => r.id === preview.query.accessoryType && r.handler === 'road-accessory');
  const road = read.mixed?.voxels.find(v => v.position.x === x && v.position.y === y && v.position.z === z)?.traffic?.road;
  if (!recipe || !road) return [];
  return traversal(instantiate(recipe, 'road-accessory-preview', [x - centerX, y, z], { selectors: { axis: roadAccessoryAxis(road.edges) } }));
}
