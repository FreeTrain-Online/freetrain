// P9-07 embedded minimap (P9-D002, OWNER-MINIMAP-2026-12-06): a port addition. ExAV has no overview
// map; PreviewMapWindow is an unconsumed full-scale preview-world view (P9-D014).
//
// The minimap is a flat plan of the world in ExAV's own screen layout: every ground cell is drawn where
// the quarter view draws it at one reference level (the water level of a terrain world, else 0), one
// column per 16 world pixels and one row per 8. The main view's camera maps onto the same plan, so
// the viewport rectangle and a click land where the map shows that ground at the reference level.
// Content is local presentation read from the live snapshot; nothing here reaches the server.
import type { Camera } from './map-display.ts';
import { mapSpace } from './map-space.ts';
import type { ReadState } from './session-client.ts';
import { cityProfile, cityStructure } from './city-state.ts';
import { bundledProfiles } from './content-profiles.ts';
import {isImmutable} from './immutable-sharing.ts';
const stationProfile = bundledProfiles.stationProfile;

/** World pixels per plan column and per plan row. */
export const overviewUnit = { x: 16, y: 8 } as const;

export interface OverviewPlan {
  columns: number;
  rows: number;
  /** World pixel (at level 0) of plan column 0 and row 0. */
  originX: number;
  originY: number;
  /** The level the camera is projected onto: the water level of a terrain world, else 0. */
  referenceZ: number;
}

type Cell = { x: number; y: number };
const project = (read: ReadState) => { const space = mapSpace(read.map); return (p: Cell) => space.project({ x: p.x, y: p.y, z: 0 }); };

export function overviewPlan(read: ReadState): OverviewPlan {
  const referenceZ = read.terrain?.waterLevel ?? 0;
  if (read.map.coordinateSystem === 'hv') {
    // project(location(h,v,0)) = (32h + 16(v&1), 8v). Rows alternate by half a cell, so the outermost
    // columns are only half covered; the plan starts one column in and drops the last one, giving
    // solid edges: cell (h,v) covers columns 2h+(v&1)-1 and 2h+(v&1) of row v, of 2W-1 columns.
    return { columns: 2 * read.map.width - 1, rows: read.map.height, originX: overviewUnit.x, originY: 0, referenceZ };
  }
  const at = project(read);
  let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
  for (const p of mapSpace(read.map).ground()) {
    const q = at(p); minX = Math.min(minX, q.x); minY = Math.min(minY, q.y); maxX = Math.max(maxX, q.x); maxY = Math.max(maxY, q.y);
  }
  return { columns: (maxX - minX) / overviewUnit.x + 2, rows: (maxY - minY) / overviewUnit.y + 1, originX: minX, originY: minY, referenceZ };
}

/** The plan unit of a ground cell's top-left (it covers two columns of one row). */
export function overviewCell(plan: OverviewPlan, read: ReadState, p: Cell): { column: number; row: number } {
  const q = project(read)(p);
  return { column: (q.x - plan.originX) / overviewUnit.x, row: (q.y - plan.originY) / overviewUnit.y };
}

/**
 * A camera point (world pixels, as Camera.x/y) to plan coordinates. A cell's diamond centre is 16,8
 * pixels from its top-left; it maps to the middle of the cell's painted row. The camera is read at the
 * reference level, which the quarter view draws 16 px higher per level.
 */
export function toOverview(plan: OverviewPlan, world: { x: number; y: number }): { u: number; v: number } {
  return { u: (world.x - plan.originX) / overviewUnit.x, v: (world.y + 16 * plan.referenceZ - plan.originY - 4) / overviewUnit.y };
}
export function fromOverview(plan: OverviewPlan, point: { u: number; v: number }): { x: number; y: number } {
  return { x: plan.originX + point.u * overviewUnit.x, y: plan.originY + 4 + point.v * overviewUnit.y - 16 * plan.referenceZ };
}

/** The main view's canvas, in plan coordinates. */
export function overviewViewport(plan: OverviewPlan, camera: Camera, width: number, height: number) {
  const a = toOverview(plan, { x: camera.x - width / 2 / camera.zoom, y: camera.y - height / 2 / camera.zoom });
  const b = toOverview(plan, { x: camera.x + width / 2 / camera.zoom, y: camera.y + height / 2 / camera.zoom });
  return { u: a.u, v: a.v, width: b.u - a.u, height: b.v - a.v };
}

/** The camera that puts a plan point at the given point of the canvas (the unobscured centre). */
export function centreOn(plan: OverviewPlan, point: { u: number; v: number }, camera: Camera, width: number, height: number, centre = { x: width / 2, y: height / 2 }): Camera {
  const w = fromOverview(plan, point);
  return { x: w.x - (centre.x - width / 2) / camera.zoom, y: w.y - (centre.y - height / 2) / camera.zoom, zoom: camera.zoom };
}

/**
 * Keyboard equivalent of a click: the arrows move the centred point by a sixteenth of the plan (a
 * quarter with Shift) and Home returns to the middle of the world. Other keys return undefined.
 */
export function overviewKeyStep(plan: OverviewPlan, key: string, shift: boolean, current: { u: number; v: number }): { u: number; v: number } | undefined {
  const f = shift ? 4 : 16, du = Math.max(1, plan.columns / f), dv = Math.max(1, plan.rows / f);
  const clamp = (p: { u: number; v: number }) => ({ u: Math.min(plan.columns, Math.max(0, p.u)), v: Math.min(plan.rows, Math.max(0, p.v)) });
  switch (key) {
    case 'ArrowLeft': return clamp({ u: current.u - du, v: current.v });
    case 'ArrowRight': return clamp({ u: current.u + du, v: current.v });
    case 'ArrowUp': return clamp({ u: current.u, v: current.v - dv });
    case 'ArrowDown': return clamp({ u: current.u, v: current.v + dv });
    case 'Home': return { u: plan.columns / 2, v: plan.rows / 2 };
    default: return undefined;
  }
}

/** Where the plan point lies, as whole percentages of the plan, for the announcement. */
export function overviewPercent(plan: OverviewPlan, point: { u: number; v: number }) {
  const pct = (n: number, d: number) => Math.min(100, Math.max(0, Math.round(n / d * 100)));
  return { x: pct(point.u, plan.columns), y: pct(point.v, plan.rows) };
}

// ---- Content ---------------------------------------------------------------------------------

/** Flat colours, drawn in this order: later kinds cover earlier ones. */
export const overviewColors = {
  water: [58, 120, 184],
  low: [150, 196, 128],
  high: [148, 124, 86],
  road: [196, 196, 188],
  rail: [40, 40, 40],
  building: [208, 130, 52],
  station: [200, 40, 40],
} as const;
export type OverviewKind = Exclude<keyof typeof overviewColors, 'low' | 'high'> | 'land';

const sameDefinition = (a: { packId: string; contributionId: string; recipeId: string }, b: { packId: string; contributionId: string; recipeId: string }) =>
  a.packId === b.packId && a.contributionId === b.contributionId && a.recipeId === b.recipeId;

/** Ground cells covered by each feature kind, in drawing order. */
export function overviewFeatures(read: ReadState): { kind: 'road' | 'rail' | 'building' | 'station'; cells: Cell[] }[] {
  const road: Cell[] = [], rail: Cell[] = [], building: Cell[] = [], station: Cell[] = [];
  const mixed = read.mixed;
  for (const v of mixed?.voxels ?? []) {
    if (v.traffic?.platform) station.push(v.position);
    else if (v.traffic?.rail || v.kind === 'slopefiller' || v.kind === 'slopesupport' || v.kind === 'slopewall' || v.kind === 'pier') rail.push(v.position);
    else if (v.traffic?.road) road.push(v.position);
  }
  for (const s of mixed?.city?.structures ?? []) {
    const d = cityStructure(s.definition);
    const [sx, sy] = !d || d.kind === 'half' ? [1, 1] : [d.sizeX, d.sizeY];
    for (let x = 0; x < sx; x++) for (let y = 0; y < sy; y++) building.push({ x: s.location.x + x, y: s.location.y + y });
  }
  for (const b of mixed?.stationGraph?.buildings ?? []) {
    const d = stationProfile.definitions.find(d => sameDefinition(d.reference, b.definition));
    for (let x = 0; x < (d?.sizeX ?? 1); x++) for (let y = 0; y < (d?.sizeY ?? 1); y++) station.push({ x: b.location.x + x, y: b.location.y + y });
  }
  if (!mixed) {
    // Reference and terrain worlds: the snapshot's own track, building and station lists.
    for (const t of read.tracks) rail.push(t.position);
    for (const e of read.entities ?? []) for (const m of e.footprint) building.push({ x: e.anchor.x + m.offset.x, y: e.anchor.y + m.offset.y });
    for (const b of read.buildings) building.push(b.position);
    for (const s of read.stations) station.push(s.position);
  }
  return [{ kind: 'road', cells: road }, { kind: 'rail', cells: rail }, { kind: 'building', cells: building }, { kind: 'station', cells: station }];
}

/** A cache key that changes whenever the drawn content can: world, terrain geometry and structural features, not ticks or train movement. */
const voxelHashCache = new WeakMap<readonly unknown[], string>();
const structureHashCache = new WeakMap<readonly unknown[], string>();
const buildingHashCache = new WeakMap<readonly unknown[], string>();

function hashString(h: number, s: string): number {
  for (let i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619);
  return h;
}
function hashInt(h: number, n: number): number {
  return Math.imul(h ^ (n | 0), 16777619);
}

function hashVoxels(voxels: NonNullable<ReadState['mixed']>['voxels']): string {
  const cached = isImmutable(voxels) ? voxelHashCache.get(voxels) : undefined;
  if (cached !== undefined) return cached;
  let h1 = 0x811c9dc5 | 0, h2 = 0x9e3779b9 | 0, count = 0;
  for (let i = 0; i < voxels.length; i++) {
    const v = voxels[i], t = v.traffic;
    let kind = 0;
    if (t?.platform) kind = 3;
    else if (t?.rail || v.kind === 'slopefiller' || v.kind === 'slopesupport' || v.kind === 'slopewall' || v.kind === 'pier') kind = 2;
    else if (t?.road) kind = 1;
    if (!kind) continue;
    count++;
    const p = v.position;
    h1 = hashInt(hashInt(hashInt(h1, kind), p.x), p.y);
    h2 = Math.imul(h2 ^ ((p.x * 73856093) ^ (p.y * 19349663) ^ (kind * 83492791)), 2246822519);
  }
  const key = `${count}:${h1 >>> 0}:${h2 >>> 0}`;
  if (isImmutable(voxels)) voxelHashCache.set(voxels, key);
  return key;
}

function hashFootprintOwners(
  rows: readonly { location: { x: number; y: number }; definition: { packId: string; contributionId: string; recipeId: string } }[] | undefined,
  cache: WeakMap<readonly unknown[], string>,
): string {
  if (!rows?.length) return '0';
  const cached = isImmutable(rows) ? cache.get(rows) : undefined;
  if (cached !== undefined) return cached;
  let h1 = 0x811c9dc5 | 0, h2 = 0x9e3779b9 | 0;
  for (let i = 0; i < rows.length; i++) {
    const r = rows[i];
    h1 = hashString(hashInt(hashInt(h1, r.location.x), r.location.y), r.definition.recipeId);
    h2 = hashString(hashString(Math.imul(h2 ^ ((r.location.x * 73856093) ^ (r.location.y * 19349663)), 2246822519), r.definition.packId), r.definition.contributionId);
  }
  const key = `${rows.length}:${h1 >>> 0}:${h2 >>> 0}`;
  if (isImmutable(rows)) cache.set(rows, key);
  return key;
}

export function overviewKey(read: ReadState): string {
  const base = `${read.worldEpoch}/${read.map.coordinateSystem}/${read.map.width}/${read.map.height}/${read.map.levels}/${read.terrain?.geometryRevision ?? ''}/${read.terrain?.waterLevel ?? ''}`;
  if (read.mixed) {
    return `${base}/m/${hashVoxels(read.mixed.voxels)}/${hashFootprintOwners(read.mixed.city?.structures, structureHashCache)}/${hashFootprintOwners(read.mixed.stationGraph?.buildings, buildingHashCache)}`;
  }
  if (read.terrain) return `${base}/t`;
  // Reference world: small lists, exclude moving trains and clock ticks.
  let h = 0x811c9dc5 | 0;
  for (const t of read.tracks) h = hashInt(hashInt(h, t.position.x), t.position.y);
  for (const b of read.buildings) h = hashInt(hashInt(h, b.position.x), b.position.y);
  for (const s of read.stations) h = hashInt(hashInt(h, s.position.x), s.position.y);
  for (const e of read.entities ?? []) {
    h = hashInt(hashInt(hashInt(h, e.anchor.x), e.anchor.y), e.footprint.length);
    for (const m of e.footprint) h = hashInt(hashInt(h, m.offset.x), m.offset.y);
  }
  return `${base}/r/${read.tracks.length}/${read.buildings.length}/${read.stations.length}/${read.entities?.length ?? 0}/${h >>> 0}`;
}

const littleEndian = new Uint8Array(new Uint32Array([0x01020304]).buffer)[0] === 4;
const packRgba = (r: number, g: number, b: number): number =>
  littleEndian ? ((255 << 24) | (b << 16) | (g << 8) | r) >>> 0 : ((r << 24) | (g << 16) | (b << 8) | 255) >>> 0;

interface TerrainBaseCache {
  key: string;
  pixels: Uint8ClampedArray;
}
const terrainBaseCache = new WeakMap<readonly unknown[], TerrainBaseCache>();

function terrainLandLut(levels: number, waterLevel: number | undefined): Uint32Array {
  const size = Math.max(1, levels);
  const lut = new Uint32Array(size);
  if (waterLevel === undefined) {
    lut.fill(packRgba(overviewColors.low[0], overviewColors.low[1], overviewColors.low[2]));
    return lut;
  }
  const waterPx = packRgba(overviewColors.water[0], overviewColors.water[1], overviewColors.water[2]);
  const span = Math.max(1, levels - 1 - waterLevel);
  const [lr, lg, lb] = overviewColors.low, [hr, hg, hb] = overviewColors.high;
  for (let ground = 0; ground < size; ground++) {
    if (ground < waterLevel) lut[ground] = waterPx;
    else {
      const t = Math.min(1, Math.max(0, (ground - waterLevel) / span));
      lut[ground] = packRgba(Math.round(lr + (hr - lr) * t), Math.round(lg + (hg - lg) * t), Math.round(lb + (hb - lb) * t));
    }
  }
  return lut;
}

/** The minimap image, one RGBA pixel per plan unit. */
export function overviewImage(read: ReadState, plan = overviewPlan(read)): { plan: OverviewPlan; pixels: Uint8ClampedArray } {
  const { columns, rows } = plan;
  const terrain = read.terrain, levels = read.map.levels;
  let pixels: Uint8ClampedArray;

  if (read.map.coordinateSystem === 'hv') {
    const w = read.map.width, h = read.map.height;
    const baseKey = `${columns}/${rows}/${w}/${h}/${levels}/${terrain?.waterLevel ?? ''}`;
    const cells = terrain?.cells;
    const cached = cells && isImmutable(cells) ? terrainBaseCache.get(cells) : undefined;
    if (cached && cached.key === baseKey) {
      pixels = new Uint8ClampedArray(cached.pixels);
    } else {
      pixels = new Uint8ClampedArray(columns * rows * 4);
      const words = new Uint32Array(pixels.buffer);
      const lut = terrainLandLut(levels, terrain?.waterLevel);
      const maxGround = lut.length - 1;
      for (let v = 0; v < h; v++) {
        const rowOffset = v * columns, cellRow = v * w;
        let col = (v & 1) - 1;
        for (let u = 0; u < w; u++, col += 2) {
          const g = cells ? cells[cellRow + u].ground : 0;
          const px = lut[g < 0 ? 0 : g > maxGround ? maxGround : g];
          if (col >= 0 && col < columns) words[rowOffset + col] = px;
          const c2 = col + 1;
          if (c2 >= 0 && c2 < columns) words[rowOffset + c2] = px;
        }
      }
      if (cells && isImmutable(cells)) {
        terrainBaseCache.set(cells, { key: baseKey, pixels: new Uint8ClampedArray(pixels) });
      }
    }
  } else {
    pixels = new Uint8ClampedArray(columns * rows * 4);
    const words = new Uint32Array(pixels.buffer);
    const lowPx = packRgba(overviewColors.low[0], overviewColors.low[1], overviewColors.low[2]);
    const space = mapSpace(read.map);
    for (const p of space.ground()) {
      const q = space.project({ x: p.x, y: p.y, z: 0 });
      const col = (q.x - plan.originX) / overviewUnit.x, row = (q.y - plan.originY) / overviewUnit.y;
      if (row < 0 || row >= rows) continue;
      const rowOffset = row * columns;
      if (col >= 0 && col < columns) words[rowOffset + col] = lowPx;
      if (col + 1 >= 0 && col + 1 < columns) words[rowOffset + col + 1] = lowPx;
    }
  }

  const words = new Uint32Array(pixels.buffer);
  const space = mapSpace(read.map);
  const ox = plan.originX, oy = plan.originY;
  for (const { kind, cells } of overviewFeatures(read)) {
    const color = overviewColors[kind];
    const px = packRgba(color[0], color[1], color[2]);
    for (let i = 0; i < cells.length; i++) {
      const p = cells[i], q = space.project({ x: p.x, y: p.y, z: 0 });
      const col = (q.x - ox) / overviewUnit.x, row = (q.y - oy) / overviewUnit.y;
      if (row < 0 || row >= rows) continue;
      const rowOffset = row * columns;
      if (col >= 0 && col < columns) words[rowOffset + col] = px;
      if (col + 1 >= 0 && col + 1 < columns) words[rowOffset + col + 1] = px;
    }
  }
  return { plan, pixels };
}

/** The kind drawn at a plan unit, for tests and diagnostics. */
export function overviewKindAt(pixels: Uint8ClampedArray, plan: OverviewPlan, column: number, row: number): OverviewKind | 'empty' {
  const i = (row * plan.columns + column) * 4;
  if (!pixels[i + 3]) return 'empty';
  const rgb = [pixels[i], pixels[i + 1], pixels[i + 2]];
  for (const kind of ['water', 'road', 'rail', 'building', 'station'] as const) if (overviewColors[kind].every((c, n) => c === rgb[n])) return kind;
  return 'land';
}

/** CSS size of the minimap: the plan's world aspect inside the given box, never under 24 px high. */
export function overviewSize(plan: OverviewPlan, maxWidth: number, maxHeight: number): { width: number; height: number } {
  const w = plan.columns * overviewUnit.x, h = plan.rows * overviewUnit.y, scale = Math.min(maxWidth / w, maxHeight / h);
  return { width: Math.max(24, Math.round(w * scale)), height: Math.max(24, Math.round(h * scale)) };
}

// ---- Preference ------------------------------------------------------------------------------

/** The View switch "Show minimap": per browser, default on (owner direction 7 December). */
export interface OverviewPreference { visible: boolean }
export const overviewPreferenceKey = 'freetrain-online.minimap.v1';
export const defaultOverviewPreference: OverviewPreference = { visible: true };
export function resolveOverviewPreference(value: unknown): OverviewPreference {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof OverviewPreference, unknown>>;
  return { visible: typeof v.visible === 'boolean' ? v.visible : true };
}
export function loadOverviewPreference(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): OverviewPreference {
  try { return resolveOverviewPreference(JSON.parse(storage?.getItem(overviewPreferenceKey) ?? 'null')); } catch { return { ...defaultOverviewPreference }; }
}
export function saveOverviewPreference(value: OverviewPreference, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(overviewPreferenceKey, JSON.stringify(resolveOverviewPreference(value))); return true; } catch { return false; /* Optional local presentation. */ }
}
