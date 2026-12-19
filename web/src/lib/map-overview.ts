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
import { cityProfile } from './city-state.ts';
import { bundledProfiles } from './content-profiles.ts';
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
    const d = cityProfile.structures.find(d => sameDefinition(d.reference, s.definition));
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

/** A cache key that changes whenever the drawn content can: world, revision and geometry. */
export function overviewKey(read: ReadState): string {
  return [read.worldEpoch, read.revision, read.terrain?.geometryRevision ?? '', read.mixed?.geometryRevision ?? '', read.map.width, read.map.height].join('/');
}

/** The minimap image, one RGBA pixel per plan unit. */
export function overviewImage(read: ReadState, plan = overviewPlan(read)): { plan: OverviewPlan; pixels: Uint8ClampedArray } {
  const { columns, rows } = plan, pixels = new Uint8ClampedArray(columns * rows * 4);
  const put = (column: number, row: number, color: readonly number[]) => {
    for (const c of [column, column + 1]) {
      if (c < 0 || c >= columns || row < 0 || row >= rows) continue;
      const i = (row * columns + c) * 4; pixels[i] = color[0]; pixels[i + 1] = color[1]; pixels[i + 2] = color[2]; pixels[i + 3] = 255;
    }
  };
  const terrain = read.terrain, levels = read.map.levels;
  const land = (ground: number) => {
    if (!terrain) return overviewColors.low;
    if (ground < terrain.waterLevel) return overviewColors.water;
    const t = Math.min(1, Math.max(0, (ground - terrain.waterLevel) / Math.max(1, levels - 1 - terrain.waterLevel)));
    return overviewColors.low.map((l, i) => Math.round(l + (overviewColors.high[i] - l) * t));
  };
  if (read.map.coordinateSystem === 'hv') {
    const w = read.map.width;
    for (let v = 0; v < read.map.height; v++) for (let h = 0; h < w; h++) put(2 * h + (v & 1) - 1, v, land(terrain?.cells[v * w + h]?.ground ?? 0));
  } else {
    for (const p of mapSpace(read.map).ground()) { const c = overviewCell(plan, read, p); put(c.column, c.row, overviewColors.low); }
  }
  for (const { kind, cells } of overviewFeatures(read)) for (const p of cells) { const c = overviewCell(plan, read, p); put(c.column, c.row, overviewColors[kind]); }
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
