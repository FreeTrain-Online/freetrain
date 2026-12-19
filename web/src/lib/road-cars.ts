// Retired into core from ExAV 2.1.1.12 plugin jp.co.tripod.chiname.lib ("Pedestrian Crossings" / 横断歩道)
// by C477@2両目 (DummyCars: DummyCarContribution, ControllerForm, ControllerImpl), LGPL-2.1-or-later. STRETCH-ROAD-CARS.
import type { Definition, RailwayPreview, RailwayQuery } from '../generated/contracts.ts';
import { instantiate, traversal, type Layer, type RenderCatalog } from './content-recipes.ts';
import type { ReadState } from './session-client.ts';
import { bundledProfiles } from './content-profiles.ts';
const cars = bundledProfiles.roadCars;
import { messages, type Locale } from './localization.ts';

export interface RoadCar { reference: Definition; pluginId: string; original: boolean; name: string; colors: number; swatches: (number[] | null)[] }
export const roadCars: readonly RoadCar[] = cars;
export const roadCar = (id: string | undefined) => roadCars.find(c => c.reference.contributionId === id);

// The bundled set uses English source names; its Japanese display names are
// declared in the plugin's localization block. Optional sets keep their names.
const models = {
  Sedan: 'roadCarSedan', 'Kei car': 'roadCarKei', 'Station wagon': 'roadCarWagon', Minivan: 'roadCarMinivan',
  'Pickup truck': 'roadCarPickup', 'Box truck': 'roadCarTruck', 'City bus': 'roadCarBus',
} as const;
function parts(car: RoadCar) {
  if (car.original) {
    const m = /^(.*) \(facing (right|left)(, other lane)?\)$/.exec(car.name);
    return m ? { model: m[1], front: m[2] === 'right', otherLane: !!m[3] } : undefined;
  }
  const m = /^(.*)\((前|後)\)(\*?)$/u.exec(car.name);
  return m ? { model: m[1], front: m[2] === '前', otherLane: m[3] === '*' } : undefined;
}
/** The source vehicle name a declared type belongs to. */
export const roadCarSourceModel = (car: RoadCar) => parts(car)?.model ?? car.name;
/** The catalog group (vehicle) of a declared type. */
export function roadCarModel(car: RoadCar, locale: Locale): string {
  const p = parts(car), key = p && car.original ? models[p.model as keyof typeof models] : undefined;
  return key ? messages[locale][key] : p?.model ?? car.name;
}
/** The type's own name in the requested language. */
export function roadCarTitle(car: RoadCar, locale: Locale): string {
  const p = parts(car);
  if (locale !== 'ja' || !p || !car.original) return car.name;
  return `${roadCarModel(car, locale)}(${p.front ? '前' : '後'})${p.otherLane ? '*' : ''}`;
}
export const roadCarColorLabel = (color: number, locale: Locale) =>
  messages[locale].roadCarColor.replace('{index}', (color + 1).toLocaleString(locale));
/** Colour a catalog card draws a type in. Cards show the bundled original set in
 * silver, its third variation (COLOURS in scripts/road-cars-art.py), where the
 * red tail lights stand out; the authored red hides them. Other sets keep colour 0.
 * The Cars panel's own preview still draws the chosen colour, as ExAV's
 * DummyCarContribution.createPreview draws currentColor. */
export const ORIGINAL_CARD_COLOR = 2;
export function roadCarCardColor(id: string): number {
  const car = roadCar(id);
  return car?.original && car.colors > ORIGINAL_CARD_COLOR ? ORIGINAL_CARD_COLOR : 0;
}
export const swatchCss = (rgb: number[] | null) => rgb ? `rgb(${rgb.join(' ')})` : 'transparent';

// DummyCarContribution.create: sprite 0 for a road with a north edge, else 1.
// Adaptation (STRETCH-ROAD-CARS): straight roads and dead ends use their own
// axis; junctions keep the north-bit rule. Mirrors DummyCarConstruction.Axis.
export function roadCarAxis(edges: number): 0 | 1 {
  const north = (edges & 1) !== 0, east = (edges & 4) !== 0, south = (edges & 16) !== 0, west = (edges & 64) !== 0;
  if ((north || south) && !east && !west) return 0;
  if ((east || west) && !north && !south) return 1;
  return north ? 0 : 1;
}

/** ControllerForm's colour index after a type change, clamped to that type.
 * Adaptation: ExAV sets currentColor = colorVariations and getSprites wraps it
 * to 0, so a type change placed colour 0 while the selector kept its index. */
export const clampRoadCarColor = (car: RoadCar | undefined, color: number) =>
  car && color >= 0 && color < car.colors ? color : 0;

export const roadCarQuery = (car: RoadCar, color: number): Pick<RailwayQuery, 'carType' | 'carColor'> =>
  ({ carType: car.reference.contributionId, carColor: clampRoadCarColor(car, color) });

/** ControllerImpl.drawVoxel: the chosen sprite, translucent, where a placement quote is legal. */
export function roadCarPreviewLayers(catalog: RenderCatalog, preview: RailwayPreview, read: ReadState, centerX: number, cut: number): Layer[] {
  if (!preview.legal || preview.query.infrastructure !== 'car' || preview.query.action !== 'lay') return [];
  const { x, y, z } = preview.query.from;
  if (z > cut) return [];
  const recipe = catalog.renderRecipes.find(r => r.id === preview.query.carType && r.handler === 'dummy-car');
  const road = read.mixed?.voxels.find(v => v.position.x === x && v.position.y === y && v.position.z === z)?.traffic?.road;
  if (!recipe || !road) return [];
  return traversal(instantiate(recipe, 'road-car-preview', [x - centerX, y, z],
    { selectors: { color: preview.query.carColor ?? 0, axis: roadCarAxis(road.edges) } }));
}
