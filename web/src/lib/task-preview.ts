import { instantiate, RecipeImageCache, traversal, type Layer, type RenderCatalog, type Variant, type Vec3 } from './content-recipes.ts';
import { bundledCatalog } from './bundled-catalog.ts';
import { withRecipes } from './pack-catalogs.ts';
import { platformStyles, specialRails, type PassageMaterial, type PlatformStyle, type SignalDirection, type Speed } from './building-catalog.ts';
import { catalogPreviewLayers, drawPreviewGround } from './catalog-preview.ts';
import { drawDirectionArrow, drawDownArrow } from './direction-arrow.ts';
import { coverChance, forestCellLayers } from './land-edit.ts';
import { cityCatalogChoice, fixedCityDefinition, type CityCatalogChoice } from './fixed-city-edit.ts';
import { landPropertyArt, landPropertyRecipe } from './land-property-art.ts';
import { offset } from './map-geometry.ts';
import { roadCatalogLayers, roadLayer, roadStyles } from './road-art.ts';
import { mountainColor, mountainEdge, mountainPoints } from './terrain-renderer.ts';
import { speedLimitCatalog, speedLimitFrame } from './speed-limit-display.ts';

// The pictures of ExAV's construction windows (PreviewDrawer), one per task, drawn from the
// map's own art over its ground and grid. Each scene follows the source window's layout; the
// notes below record where it differs.
type PreviewLight = Pick<Variant, 'season' | 'night'>;
export type TaskSubject =
  | { kind: 'terrain' }
  | { kind: 'track' }
  | { kind: 'speed'; speed?: Speed }
  | { kind: 'slope'; climb: SignalDirection; speed?: Speed }
  | { kind: 'specialRail'; tool: typeof specialRails[number]['tool'] }
  | { kind: 'signal'; id: string; direction: SignalDirection }
  | { kind: 'pole'; id: string }
  | { kind: 'platform'; style: PlatformStyle['id']; direction: SignalDirection }
  | { kind: 'passage'; material: PassageMaterial; part: 'passage' | 'stairs' }
  | { kind: 'road'; id: string }
  | { kind: 'car'; id: string; color: number }
  | { kind: 'accessory'; id: string }
  | { kind: 'landTrade' }
  | { kind: 'cover'; id: string }
  | { kind: 'design'; id: string; choice?: CityCatalogChoice }
  | { kind: 'remove' };
type Point = { x: number; y: number };
type Slope = { position: Vec3; ne: number; se: number; sw: number; nw: number };
export interface TaskScene {
  layers: Layer[];
  /** Voxels the picture centers; the rest may run off its edges. */
  focus: Vec3[];
  /** Frames the voxels alone, so one road style's streetlights do not make its picture taller. */
  flat?: boolean;
  /** The tallest form of a building of variable height. It alone sets the frame and zoom, so both stay the same at every height. */
  tallest?: Layer[];
  ground?: 'grass' | 'water';
  arrow?: { heading: number; position: Vec3 };
  /** Sloping voxels, far to near; corner heights are quarter levels above the voxel's own level. */
  slopes?: Slope[];
  /** White arrows of a mouse stroke: along the ground, or down onto a corner. */
  strokes?: ({ heading: number; position: Vec3 } | { onto: Vec3 })[];
  /** Voxels marked in red below the art, as the bulldozer's target is. */
  marked?: Vec3[];
  picture?: { url: string; width: number; height: number; position: Vec3 };
}
export const bulldozerPicture = { url: '/ui/bulldozer.png', width: 24, height: 16 } as const;

const westEast = 'system:pattern/4', northSouth = 'system:pattern/10';
const range = (from: number, to: number) => Array.from({ length: to - from + 1 }, (_, i) => from + i);
const project = ([x, y, z]: Vec3): Point => ({ x: 16 * (x + y), y: 8 * (y - x) - 16 * z });

export function taskScene(content: RenderCatalog, subject: TaskSubject): TaskScene {
  const place = (id: string, position: Vec3, selectors?: Record<string, number | boolean>): Layer[] => {
    const recipe = content.renderRecipes.find(r => r.id === id);
    const layers = recipe ? instantiate(recipe, `${id}/${position}`, position, selectors ? { selectors } : {}) : [];
    if (!layers.length || layers.some(l => l.frame.status !== 'ready')) throw new Error('Task preview unavailable: ' + id);
    return layers;
  };
  const speedIcon = (speed: Speed, position: Vec3): Layer => ({ entityId: 'speed', recipeId: 'speed', position, frame: speedLimitFrame(speed) });
  switch (subject.kind) {
    case 'terrain': return terrainScene();
    case 'track':
    case 'speed':
      // The source shows plain track for both; the port marks it with the chosen limit.
      return { layers: [...range(-14, 14).flatMap(y => place(northSouth, [0, y, 0])),
        ...(subject.kind === 'speed' && subject.speed ? [-1, 0, 1].map(y => speedIcon(subject.speed!, [0, y, 0])) : [])], focus: [[0, -1, 0], [0, 1, 0]] };
    case 'slope': {
      // SlopeRailRoadController's own note calls its picture positions "utterly incorrect";
      // the port draws the four voxels where the map puts them.
      const d = offset(subject.climb), at = (i: number, z: number): Vec3 => [d.x * i, d.y * i, z];
      const rail = subject.climb % 4 === 0 ? northSouth : westEast;
      return { layers: [
        ...range(-16, -1).flatMap(i => place(rail, at(i, 0))),
        ...[0, 1].flatMap(i => place(`system:pattern/${28 + subject.climb * 2 + i}`, at(i, 0))),
        ...[2, 3].flatMap(i => place(`system:pattern/slope-support-${subject.climb * 2 + i}`, at(i, 0))),
        ...(subject.speed ? [speedIcon(subject.speed, at(0, 0))] : []),
      ], focus: [at(0, 0), at(3, 1)] };
    }
    case 'specialRail': {
      const id = specialRails.find(r => r.tool === subject.tool)!.id;
      if (subject.tool === 'girder') return { layers: range(-14, 14).flatMap(x => [...place('system:pier', [x, 0, 0]), ...place(id, [x, 0, 1], { index: 0 })]), focus: [[-1, 0, 0], [1, 0, 1]] };
      if (subject.tool === 'bridge') {
        // BridgePreview.bmp: north–south trusses of three voxels, each pair meeting over one pier.
        // BridgeRail.create gives the north end sprite 5, the middle 4 and the south end 3;
        // pier/0/1 is PierTop2Impl, the pier top of a north–south bridge.
        const top = content.renderRecipes.find(r => r.id === id)!.frames.find(f => f.key === 'pier/0/1')!;
        return { layers: range(-12, 11).flatMap(y => { const section = (y + 12) % 3;
          return [...place(id, [0, y, 1], { index: 5 - section }), ...(section === 0 ? [{ entityId: `pier/${y}`, recipeId: id, position: [0, y, 0] as Vec3, frame: top }] : [])]; }), focus: [[0, 0, 0], [0, 0, 1]], ground: 'water' };
      }
      // TunnelRail and TrainGarage: five voxels of the building, then open track.
      return { layers: [...range(0, 14).flatMap(x => place(id, [x, 0, 0], { index: 0 })), ...range(-14, -1).flatMap(x => place(westEast, [x, 0, 0]))], focus: [[-2, 0, 0], [2, 0, 0]] };
    }
    case 'signal': {
      const d = offset(subject.direction), rail = subject.direction % 4 === 0 ? northSouth : westEast;
      return { layers: [...range(-12, 12).flatMap(i => place(rail, [d.x * i, d.y * i, 0])), ...place(subject.id, [0, 0, 0], { direction: subject.direction })
        // The live map's drawing order for signals (GEO-007, railway-renderer.ts).
        .map(l => ({ ...l, frame: { ...l.frame, stage: l.frame.stage === 40 ? 10 : 40 } }))],
        focus: [[0, 0, 0], [-d.x, -d.y, 0]], arrow: { heading: subject.direction, position: [-d.x, -d.y, 0] } };
    }
    case 'pole':
      return { layers: range(-14, 14).flatMap(x => [...place(westEast, [x, 0, 0]), ...(x % 5 === 0 ? place(subject.id, [x, 0, 0], { axis: 0 }) : [])]), focus: [[-1, 0, 0], [1, 0, 0]] };
    case 'platform': {
      const style = platformStyles.find(s => s.id === subject.style)!, d = offset(subject.direction);
      // A platform runs along its direction, on its track's own voxels when thin and beside the track when wide.
      const at = (i: number): Vec3 => [d.x * (i - 1), d.y * (i - 1), 0], rail = subject.direction % 4 === 0 ? northSouth : westEast;
      if (style.wide) {
        const side = offset((subject.direction + 2) % 8);
        return { layers: [...range(0, 2).flatMap(i => place(`system:fat-${subject.direction / 2 % 2}`, at(i))),
          ...range(-14, 16).flatMap(i => { const [x, y, z] = at(i); return place(rail, [x + side.x, y + side.y, z]); })], focus: [at(0), at(2)] };
      }
      return { layers: range(-14, 16).flatMap(i => [...place(rail, at(i)), ...(i >= 0 && i <= 2 ? staged(place(`system:thin-${subject.direction + (style.roof ? 1 : 0)}`, at(i)), thinStage(subject.direction)) : [])]), focus: [at(0), at(2)] };
    }
    case 'passage':
      return passageScene(place, subject.material, subject.part);
    case 'road': {
      const recipe = content.renderRecipes.find(r => r.id === subject.id);
      if (!recipe) throw new Error('Task preview unavailable: ' + subject.id);
      // Framing the whole pattern makes the card far taller than the others, so the picture
      // centers its junctions and the roads leading north-east run off the top edge.
      const layers = roadCatalogLayers(recipe);
      return { layers, focus: layers.map(l => l.position).filter(([x, y]) => x - y <= 7), flat: true };
    }
    case 'car': {
      // DummyCarContribution.createPreview shows the car on bare ground; the port puts it on a road.
      const road = roadStyles[0].definition.recipeId, recipe = content.renderRecipes.find(r => r.id === road);
      return { layers: [...range(-14, 14).map(y => roadLayer(recipe, road, [0, y, 0], 5)), ...place(subject.id, [0, 0, 0], { color: subject.color, axis: 0 })], focus: [[0, 0, 0]] };
    }
    case 'accessory': {
      // RoadAccessoryContribution.createPreview shows the accessory on bare ground (its road is
      // commented out); the port puts it on a road, in the same direction.
      const road = roadStyles[0].definition.recipeId, recipe = content.renderRecipes.find(r => r.id === road);
      return { layers: [...range(-14, 14).map(x => roadLayer(recipe, road, [x, 0, 0], 10)), ...place(subject.id, [0, 0, 0], { axis: 0 })], focus: [[0, 0, 0]] };
    }
    case 'landTrade':
      return { layers: range(-1, 1).flatMap(x => range(-1, 1).flatMap(y => place(landPropertyRecipe, [x, y, 0]))), focus: [[-1, -1, 0], [1, 1, 0], [1, -1, 0], [-1, 1, 0]] };
    case 'cover':
      return coverScene(content, place, subject.id);
    case 'design': {
      const scene = designScene(catalogPreviewLayers(content, subject.id, undefined, subject.choice)), definition = fixedCityDefinition(subject.id);
      if (definition?.kind !== 'variable') return scene;
      const choice = { ...cityCatalogChoice(subject.id), ...subject.choice, height: definition.maximumHeight };
      return { ...scene, tallest: catalogPreviewLayers(content, subject.id, undefined, choice) };
    }
    case 'remove':
      return { layers: [], focus: [[0, 0, 0]], marked: range(-1, 1).flatMap(x => range(-1, 1).map((y): Vec3 => [x, y, 0])), picture: { ...bulldozerPicture, position: [0, 0, 0] } };
  }
}
/** FreeTrain SE's Terrain.bmp (MountainController): a hill over the map's ground, its near corner
 *  pointed at, and the ways to drag along its foot. Drawn from the map's own slopes, so it keeps
 *  the season and light. */
function terrainScene(): TaskScene {
  // Quarter levels at lattice corners, i steps east and j steps north of the hill's near corner.
  const height = (i: number, j: number) => Math.min(i, j) <= 0 ? 0 : Math.min(i, j) === 1 ? 4 : 5 + (i * 2 + j) % 3;
  const slopes: Slope[] = [];
  for (const i of range(0, 12).reverse()) for (const j of range(0, 12).reverse()) {
    const corners = { ne: height(i + 1, j + 1), se: height(i + 1, j), sw: height(i, j), nw: height(i, j + 1) };
    const z = Math.floor(Math.min(...Object.values(corners)) / 4);
    slopes.push({ position: [i, -j, z], ne: corners.ne - 4 * z, se: corners.se - 4 * z, sw: corners.sw - 4 * z, nw: corners.nw - 4 * z });
  }
  return { layers: [], slopes, focus: [[-1, 1, 0], [1, -1, 1]], strokes: [{ onto: [0, 0, 0] }, { heading: 0, position: [-1, -1, 0] }, { heading: 2, position: [1, 1, 0] }] };
}
const designScene = (layers: Layer[]): TaskScene => ({ layers, focus: layers.map(l => l.position) });

type Place = (id: string, position: Vec3, selectors?: Record<string, number | boolean>) => Layer[];
const staged = (layers: Layer[], stage: number) => layers.map(l => ({ ...l, frame: { ...l.frame, stage } }));
// ThinPlatform draws east and south platforms before the train, and the others after it.
const thinStage = (direction: number) => direction === 2 || direction === 4 ? 20 : 40;
/** StationPassagewayController: a passage from one thin platform to another, with its stairs. */
function passageScene(place: Place, material: PassageMaterial, part: 'passage' | 'stairs'): TaskScene {
  // Two facing platforms of north–south track: south-bound at x=0 and north-bound at x=1 (passage-edit.ts platformAppearance).
  const layers = range(-14, 14).flatMap(y => [0, 1].flatMap(x => place(northSouth, [x, y, 0])));
  for (const y of range(-3, 3)) for (const [x, direction] of [[0, 4], [1, 0]] as const) {
    const id = y === 0 ? `system:${material}-passage-${direction / 2 * 3 + 1}`
      : y === 1 && part === 'stairs' ? `system:${material}-stair-${direction * 4 | (direction === 0 ? 0 : 4)}` : `system:thin-${direction}`;
    layers.push(...staged(place(id, [x, y, 0]), thinStage(direction)));
  }
  return { layers, focus: [[0, -1, 0], [0, 1, 0], [1, -1, 0], [1, 1, 0], [0, 0, 1]] };
}

/** LandBuilderContribution previews fill the picture with the cover; a creek runs through it. */
function coverScene(content: RenderCatalog, place: Place, id: string): TaskScene {
  const recipe = content.renderRecipes.find(r => r.id === id), focus: Vec3[] = [[0, 0, 0]];
  const fill = (cell: (x: number, y: number) => Layer[]): TaskScene => ({ layers: range(-16, 16).flatMap(x => range(Math.max(-16, -x - 26, x - 9), Math.min(16, 26 - x, x + 9)).flatMap(y => cell(x, y))), focus });
  const mod = (n: number) => (n % 3 + 3) % 3;
  switch (recipe?.handler) {
    case 'creek': return { layers: range(-14, 14).flatMap(y => place(id, [0, y, 0], { connections: 10 })), focus };
    case 'vinyl': return fill((x, y) => place(id, [x, y, 0], { index: recipe.fields.axis === 'x' ? 2 - mod(x) : mod(y) }));
    case 'rice': return fill((x, y) => place(id, [x, y, 0], { x: mod(x), y: mod(y) }));
    case 'random-land': { const lands = recipe.fields.lands as string[]; return fill((x, y) => place(lands[coverChance(x, y) % lands.length], [x, y, 0])); }
    case 'forest': return fill((x, y) => forestCellLayers(recipe, [x, y, 0]));
    default: return fill((x, y) => place(id, [x, y, 0]));
  }
}

const cache = new RecipeImageCache();
export interface TaskPicture { url: string; height: number }
const pictures = new Map<string, Promise<TaskPicture>>();
const images = new Map<string, Promise<HTMLImageElement>>();
function loadImage(url: string): Promise<HTMLImageElement> {
  let pending = images.get(url);
  if (!pending) {
    pending = new Promise<HTMLImageElement>((resolve, reject) => { const image = new Image(); image.onload = () => resolve(image); image.onerror = () => reject(new Error('Picture unavailable')); image.src = url; })
      .catch(error => { images.delete(url); throw error; });
    images.set(url, pending);
  }
  return pending;
}
/** Pixels of a layer relative to the scene's origin voxel. */
function bounds(layers: readonly Layer[]) {
  const boxes = layers.map(({ position, frame }) => { const p = project(position), [ax, ay] = frame.anchor!, [, , w, h] = frame.rectangle!; return { left: p.x - ax, top: p.y - ay, right: p.x - ax + w, bottom: p.y - ay + h }; });
  return { left: Math.min(...boxes.map(b => b.left)), top: Math.min(...boxes.map(b => b.top)), right: Math.max(...boxes.map(b => b.right)), bottom: Math.max(...boxes.map(b => b.bottom)) };
}
/** Owner direction 29 December: every task picture shows its subject at this one zoom. */
export const taskZoom = 2;
/** The exception (owner direction 30 December): a building whose tallest form would make a
 *  picture higher than this at `taskZoom` is shown at zoom 1, whatever its chosen height. */
export const tallestPicture = 256;
/** A picture's width and least height; a taller subject makes it taller unless its size is `fixed`. */
export interface TaskPictureSize { width: number; height: number; fixed?: boolean }
/** Where the picture looks, and its height. */
export function taskFrame(scene: TaskScene, { width, height: least, fixed }: TaskPictureSize): { x: number; y: number; zoom: number; height: number } {
  const focus = scene.tallest?.map(l => l.position) ?? scene.focus, keys = new Set(focus.map(p => p.join()));
  const shown = scene.flat ? [] : scene.tallest ?? scene.layers.filter(l => keys.has(l.position.join()));
  const cells = focus.map(project).map(p => ({ left: p.x, top: p.y, right: p.x + 32, bottom: p.y + 16 }));
  const boxes = shown.length ? [...cells, bounds(shown)] : cells;
  const left = Math.min(...boxes.map(b => b.left)), right = Math.max(...boxes.map(b => b.right)), top = Math.min(...boxes.map(b => b.top)), bottom = Math.max(...boxes.map(b => b.bottom));
  const zoom = scene.tallest && (bottom - top) * taskZoom + 8 > tallestPicture ? 1 : taskZoom;
  const height = fixed ? least : Math.max(least, (bottom - top) * zoom + 8);
  return { x: Math.round((width - (left + right) * zoom) / 2), y: Math.round((height - (top + bottom) * zoom) / 2), zoom, height };
}
async function subjectContent(subject: TaskSubject): Promise<RenderCatalog> {
  const composed = await bundledCatalog(), ids = 'id' in subject ? [subject.id] : [];
  let content = await withRecipes(composed, ids);
  const lands = subject.kind === 'cover' ? content.renderRecipes.find(r => r.id === subject.id)?.fields.lands : undefined;
  if (Array.isArray(lands)) content = await withRecipes(composed, [...ids, ...lands as string[]]);
  return speedLimitCatalog(landPropertyArt(content));
}
/** Pictures kept for reuse; the oldest goes first. */
const kept = 48;
export function taskPreview(subject: TaskSubject, size: TaskPictureSize, light: PreviewLight): Promise<TaskPicture> {
  const key = JSON.stringify([subject, size, light.season, light.night]);
  let pending = pictures.get(key);
  if (!pending) {
    pending = (async () => {
      const content = await subjectContent(subject), scene = taskScene(content, subject), layers = traversal(scene.layers);
      const ready = await cache.ready(content, layers, { season: light.season, night: light.night });
      const sprite = scene.picture && await loadImage(scene.picture.url);
      const canvas = document.createElement('canvas'); const view = taskFrame(scene, size);
      canvas.width = size.width; canvas.height = view.height;
      const ctx = canvas.getContext('2d')!;
      ctx.imageSmoothingEnabled = false;
      drawPreviewGround(ctx, view, light, scene.ground === 'water');
      const at = (p: Vec3) => { const q = project(p); return { x: view.x + q.x * view.zoom, y: view.y + q.y * view.zoom }; };
      if (scene.marked) {
        ctx.fillStyle = light.night ? '#e0502058' : '#e0502094'; ctx.beginPath();
        for (const p of scene.marked) { const q = at(p), z = view.zoom; ctx.moveTo(q.x + 16 * z, q.y); ctx.lineTo(q.x + 32 * z, q.y + 8 * z); ctx.lineTo(q.x + 16 * z, q.y + 16 * z); ctx.lineTo(q.x, q.y + 8 * z); ctx.closePath(); }
        ctx.fill();
      }
      for (const slope of scene.slopes ?? []) {
        const q = at(slope.position);
        ctx.beginPath(); for (const p of mountainPoints(slope)) ctx.lineTo(q.x + p.x * view.zoom, q.y + p.y * view.zoom);
        ctx.closePath(); ctx.fillStyle = mountainColor(slope, light, false); ctx.fill();
        ctx.strokeStyle = mountainEdge(light); ctx.lineWidth = view.zoom; ctx.lineJoin = 'round'; ctx.stroke();
      }
      ready.draw(ctx, view, { kind: 'normal' }, layers);
      for (const stroke of scene.strokes ?? []) {
        const q = at('onto' in stroke ? stroke.onto : stroke.position);
        if ('onto' in stroke) drawDownArrow(ctx, q.x + 16 * view.zoom, q.y + 14 * view.zoom, view.zoom);
        else drawDirectionArrow(ctx, stroke.heading, q.x + 16 * view.zoom, q.y + 8 * view.zoom, view.zoom, { lift: 0 });
      }
      if (scene.arrow) { const q = at(scene.arrow.position); drawDirectionArrow(ctx, scene.arrow.heading, q.x + 16 * view.zoom, q.y + 8 * view.zoom, view.zoom, { lift: 2 }); }
      if (sprite) { const p = scene.picture!, q = at(p.position); ctx.drawImage(sprite, q.x + (16 - p.width / 2) * view.zoom, q.y + (8 - p.height / 2 - 2) * view.zoom, p.width * view.zoom, p.height * view.zoom); }
      return { url: canvas.toDataURL(), height: view.height };
    })().catch(error => { pictures.delete(key); throw error; });
    pictures.set(key, pending);
    if (pictures.size > kept) pictures.delete(pictures.keys().next().value!);
  }
  return pending;
}
