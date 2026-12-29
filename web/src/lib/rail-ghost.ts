// The translucent sprites of rail tools and train placement: the art a click would build, from the
// server's quote. ExAV 2.1.1.12 RailRoadController, SlopeRailRoadController, SignalRailController,
// SpeedLimitRailRoadController and electricPole BuilderImpl draw theirs with drawAlpha.
// Original authors; LGPL-2.1-or-later.
// Adaptation: SpecialPurposeRailController draws plain track for bridges, girders, tunnels and garages;
// the port draws the pieces that are built. The variants mirror Elevated-, Tunnel- and
// GarageRailwayConstruction. Track that is already there stays as it is, so it has no ghost.
import type { FleetDeploymentPreview, Position, RailwayPreview, SlopePreview } from '../generated/contracts.ts';
import { specialRails } from './building-catalog.ts';
import { instantiate, traversal, type Layer, type RenderCatalog, type Variant } from './content-recipes.ts';
import { directionTo } from './map-geometry.ts';
import { railwayProfile } from './mixed-state.ts';
import type { ReadState } from './session-client.ts';
import { speedLimitFrame } from './speed-limit-display.ts';
import { prepareCar } from './train-renderer.ts';

const key = (p: Position) => `${p.x},${p.y},${p.z}`;
type Selectors = Record<string, number | boolean>;

function painter(catalog: RenderCatalog, centerX: number) {
  const recipes = new Map(catalog.renderRecipes.map(r => [r.id, r]));
  const at = (p: Position): [number, number, number] => [p.x - centerX, p.y, p.z];
  const recipe = (id: string) => {
    const found = recipes.get(id);
    if (!found) throw new Error('Preview recipe unavailable: ' + id);
    return found;
  };
  return {
    at, recipe,
    place: (id: string, p: Position, selectors?: Selectors): Layer[] => instantiate(recipe(id), 'rail-preview', at(p), selectors ? { selectors } : {}),
  };
}
/** Layers the map shows at this height cut, in drawing order. */
const shown = (layers: Layer[], cut: number, water: number) => traversal(layers.filter(l => l.position[2] >= water), cut);

/** All eight members of a ramp and its new piers, as SlopeRailwayConstruction binds them. */
export function slopePreviewLayers(catalog: RenderCatalog, preview: SlopePreview, centerX: number, cut: number, water: number): Layer[] {
  if (!preview.legal || preview.query.action !== 'lay') return [];
  const { place } = painter(catalog, centerX), { climb, base } = preview;
  return shown([
    ...preview.addedPiers.flatMap(p => place(climb < 4 ? 'system:pier' : 'system:pier/slopeNE', p)),
    ...preview.members.flatMap(({ position: p, kind, pattern }) => {
      if (kind === 'slopefiller') return [];
      if (kind === 'traffic') return place(`system:pattern/${pattern}`, p);
      const column = Math.max(Math.abs(p.x - base.x), Math.abs(p.y - base.y));
      return place(`system:pattern/${kind === 'slopewall' ? 'underground-slope-support' : 'slope-support'}-${climb * 2 + column}`, p);
    }),
  ], cut, water);
}

/** Recipes a rail quote's ghost may need from an optional pack. */
export const railPreviewRecipes = ({ query }: RailwayPreview): string[] =>
  [query.stationaryType, query.signalType, query.poleType].filter(id => id !== undefined);

export function railPreviewLayers(catalog: RenderCatalog, preview: RailwayPreview, centerX: number, cut: number, water: number): Layer[] {
  const { query, cells, addedPiers } = preview;
  if (!preview.legal || query.action !== 'lay' || !cells.length) return [];
  const { at, place } = painter(catalog, centerX), infrastructure = query.infrastructure ?? 'normal';
  const special = specialRails.find(r => r.tool === infrastructure)?.id;
  const direction = cells.length > 1 ? directionTo(cells[0].position, cells[1].position) : 0;
  const eastWest = direction === 2 || direction === 6;
  const layers = (): Layer[] => {
    switch (infrastructure) {
      case 'normal': {
        // A route may cross itself: each voxel shows its last pattern once.
        const built = new Map<string, { position: Position; before: number | null; after: number | null }>();
        for (const { position, beforePattern, afterPattern } of cells)
          built.set(key(position), { position, before: built.has(key(position)) ? built.get(key(position))!.before : beforePattern, after: afterPattern });
        return [...addedPiers.flatMap(p => place('system:pier', p)),
          ...[...built.values()].flatMap(c => c.after === null || c.after === c.before ? [] : place(`system:pattern/${c.after}`, c.position))];
      }
      case 'bridge': {
        // Each run of new track has a start, middles and an end; piers have a top under the track.
        let building = false;
        const top = query.from.z - 1, pier = catalog.renderRecipes.find(r => r.id === special)!.frames;
        return [...addedPiers.map((p): Layer => {
          const frame = pier.find(f => f.key === `pier/${p.z === top ? 0 : 1}/${eastWest ? 0 : 1}`);
          if (!frame) throw new Error('Preview frame unavailable: ' + special);
          return { entityId: 'rail-preview', recipeId: special!, position: at(p), frame: { ...frame, cell: [0, 0, 0] } };
        }), ...cells.flatMap((c, i) => {
          if (c.beforePattern !== null) { building = false; return []; }
          const mode = !building ? 0 : i === cells.length - 1 || cells[i + 1].beforePattern !== null ? 2 : 1;
          building = true;
          return place(special!, c.position, { index: direction === 0 ? 3 + mode : direction === 2 ? 2 - mode : direction === 4 ? 5 - mode : mode });
        })];
      }
      case 'girder':
        return [...addedPiers.flatMap(p => place('system:pier', p)),
          ...cells.flatMap(c => c.beforePattern === null ? place(special!, c.position, { index: [3, 1, 0, 2][direction % 4] }) : [])];
      case 'tunnel': {
        // Only the voxels cut from a mountain become tunnel; the rest is open track.
        const cutOut = new Set(preview.losses.filter(l => l.kind === 'reclamation').map(l => key(l.position)));
        return cells.flatMap(c => c.beforePattern !== null ? [] : cutOut.has(key(c.position))
          ? place(special!, c.position, { index: eastWest ? 0 : 1 }) : place(`system:pattern/${c.afterPattern}`, c.position));
      }
      case 'garage':
        return cells.flatMap(c => place(special!, c.position, { index: eastWest ? 0 : 1 }));
      case 'signal':
        return [...place(`system:pattern/${cells[0].afterPattern}`, query.from),
          // The live map's drawing order for signals (GEO-007, railway-renderer.ts).
          ...place(query.signalType!, query.from, { direction: query.signalDirection ?? 0 }).map(l => ({ ...l, frame: { ...l.frame, stage: l.frame.stage === 40 ? 10 : 40 } }))];
      case 'pole':
        return place(query.poleType!, query.from, { axis: cells[0].beforePattern === 10 ? 1 : 0 });
      case 'stationary':
        return place(query.stationaryType!, query.from);
      case 'speed':
        return cells.map(({ position }): Layer => ({ entityId: 'rail-preview', recipeId: `speed-limit/${query.speed}`, position: at(position), frame: speedLimitFrame(query.speed!) }));
      default:
        return []; // Roads and what stands on them have their own ghosts.
    }
  };
  return shown(layers(), cut, water);
}

/** The cars of a train on the track where a click would place it. ExAV shows nothing there before the click. */
export function trainPreviewLayers(catalog: RenderCatalog, read: ReadState, quote: Pick<FleetDeploymentPreview, 'query' | 'isReversed' | 'cars'>, variant: Variant, centerX: number, cut: number): Layer[] {
  const stock = read.mixed?.fleet?.trains.find(t => t.id === quote.query.trainId);
  if (!stock) return [];
  const { recipe } = painter(catalog, centerX);
  const cars = quote.cars.flatMap(({ carId, location, heading }) => {
    const car = stock.cars.find(c => c.id === carId);
    return car ? [{ ...car, state: { ...car.state, kind: 'inside' as const, location, heading } }] : [];
  });
  const train = { ...stock, isReversed: quote.isReversed, cars: cars as unknown as typeof stock.cars };
  const rails = new Map(read.mixed!.voxels.flatMap(v => v.traffic?.rail ? [[key(v.position), v.traffic.rail] as const] : []));
  return traversal(cars.flatMap((car, i) => {
    const rail = rails.get(key(car.state.location));
    const handler = rail && railwayProfile.bindings.find(b => b.reference.packId === rail.definition.packId && b.reference.contributionId === rail.definition.contributionId)?.handler;
    return rail && handler ? [prepareCar(read, train, i, rail, handler, recipe(car.definition.recipeId), variant, centerX).layer] : [];
  }), cut);
}
