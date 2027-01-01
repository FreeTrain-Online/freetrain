import type { Definition, Snapshot, TrainMotion } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import type { Camera } from './map-display.ts';
import type { Variant } from './content-recipes.ts';
import { sha256 } from './content-recipes.ts';
import { WorldSpace } from './map-geometry.ts';
import { snapshotRead } from './live-mixed-state.ts';
import { immutable } from './protocol.ts';
import { unpackTerrain, type PackedTerrain } from './state-transfer.ts';
import { expandTrainMotion, type TrainMotionPose, type TrainMotionStepRead } from './train-motion-contract.ts';
import type { MovingCar } from './train-motion.ts';

export type DemoLoopMode = 'fade' | 'cycle' | 'pingPong';

export interface DemoCameraWaypoint {
  readonly x: number;
  readonly y: number;
  readonly z: number;
  readonly zoom: number;
  readonly dwellMs: number;
}

export interface DemoCameraPath {
  readonly speed: number;
  readonly loop: DemoLoopMode;
  readonly waypoints: readonly DemoCameraWaypoint[];
}

export interface DemoManifestEntry {
  readonly id: string;
  readonly url: string;
  readonly sha256: string;
  readonly bytes: number;
  readonly season: Variant['season'];
  readonly night: boolean;
  readonly heightCut?: number | null;
  readonly camera: DemoCameraPath;
}

interface DemoManifest {
  readonly entries?: readonly DemoManifestEntry[];
}

export interface DemoMotionData {
  readonly durationMinutes: number;
  readonly msPerMinute: number;
  readonly steps: TrainMotion['steps'];
}

interface DemoBackdropPayload {
  readonly schemaVersion: number;
  readonly snapshot: Snapshot;
  readonly packedTerrain: PackedTerrain;
  readonly motion?: DemoMotionData | null;
}

export interface DemoBackdrop {
  readonly id: string;
  readonly read: ReadState;
  readonly space: WorldSpace;
  readonly season: Variant['season'];
  readonly night: boolean;
  readonly heightCut: number;
  readonly camera: DemoCameraPath;
  readonly motion?: DemoMotionPlayer;
}

/** Fallback dimensions used only before either a live world or a demo backdrop has loaded. */
export const demoFallbackMap = { width: 64, height: 64, levels: 16, coordinateSystem: 'hv' as const };

const validSeasons = new Set<Variant['season']>(['spring', 'summer', 'autumn', 'winter']);
const validLoops = new Set<DemoLoopMode>(['fade', 'cycle', 'pingPong']);

function withExits(step: TrainMotionStepRead, next: TrainMotionStepRead): TrainMotionStepRead {
  const exits = new Map(next.cars.map(c => [c.carId, c.from.outgoing]));
  if (step.cars.every(c => (exits.get(c.carId) ?? c.to.outgoing) === c.to.outgoing)) return step;
  return {
    ...step,
    cars: step.cars.map(c => {
      const outgoing = exits.get(c.carId) ?? c.to.outgoing;
      return outgoing === c.to.outgoing ? c : { ...c, to: { ...c.to, outgoing } };
    }),
  };
}

interface IndexedStep {
  readonly minute: number;
  readonly duration: number;
  readonly step: TrainMotionStepRead;
}

/**
 * Plays back boot-time recorded server TrainMotion steps smoothly on a loop.
 * Emits a MovingCar entry for every train present in the recording—even while stopped
 * at a station or signal—so TrainCompositor hides the static t=0 car sprites cleanly.
 */
export class DemoMotionPlayer {
  private readonly trains: readonly { readonly trainId: string; readonly steps: readonly IndexedStep[] }[];
  private readonly art = new Map<string, Definition>();
  private readonly space: WorldSpace;
  readonly durationMinutes: number;
  readonly msPerMinute: number;
  readonly stepCount: number;

  constructor(data: DemoMotionData, read: ReadState) {
    this.durationMinutes = Math.max(1, data.durationMinutes);
    this.msPerMinute = Math.max(10, data.msPerMinute);
    this.space = new WorldSpace(read.map.width, read.map.height, read.map.levels);
    for (const train of read.mixed?.fleet?.trains ?? []) {
      for (const car of train.cars) this.art.set(car.id, car.definition);
    }
    const expanded = expandTrainMotion({ sequence: String(data.steps.length), reset: false, steps: data.steps });
    const grouped = new Map<string, TrainMotionStepRead[]>();
    let totalSteps = 0;
    for (const step of expanded?.steps ?? []) {
      if (!step.cars.length) continue;
      let list = grouped.get(step.trainId);
      if (!list) grouped.set(step.trainId, list = []);
      list.push(step);
      totalSteps++;
    }
    this.stepCount = totalSteps;
    const trains: { trainId: string; steps: IndexedStep[] }[] = [];
    for (const [trainId, raw] of grouped) {
      const steps: IndexedStep[] = [];
      for (let i = 0; i < raw.length; i++) {
        const current = i + 1 < raw.length ? withExits(raw[i], raw[i + 1]) : raw[i];
        steps.push({ minute: Number(current.minute), duration: Math.max(1, current.duration), step: current });
      }
      if (steps.length) trains.push({ trainId, steps });
    }
    this.trains = trains;
  }

  get totalMs(): number {
    return this.durationMinutes * this.msPerMinute;
  }

  private pastEdge(pose: TrainMotionPose): boolean {
    return !this.space.containsHorizontal(pose.position);
  }

  private toMovingCar(trainId: string, car: TrainMotionStepRead['cars'][number], progress: number): MovingCar {
    const edge = this.pastEdge(car.to) ? 'leaving' : this.pastEdge(car.from) ? 'entering' : undefined;
    return {
      trainId,
      carId: car.carId,
      from: car.from,
      to: car.to,
      progress,
      definition: this.art.get(car.carId),
      ...(edge ? { edge } : {}),
    };
  }

  sample(elapsedMs: number): MovingCar[] {
    if (!this.trains.length) return [];
    const total = this.durationMinutes;
    const rawMin = elapsedMs / this.msPerMinute;
    const simMinute = ((rawMin % total) + total) % total;
    const result: MovingCar[] = [];

    for (const { trainId, steps } of this.trains) {
      // Binary search for the last step with step.minute <= simMinute.
      let lo = 0, hi = steps.length - 1, idx = -1;
      while (lo <= hi) {
        const mid = (lo + hi) >> 1;
        if (steps[mid].minute <= simMinute) { idx = mid; lo = mid + 1; }
        else hi = mid - 1;
      }
      if (idx < 0) {
        // Before this train's first move: hold at the start of its first step.
        for (const car of steps[0].step.cars) result.push(this.toMovingCar(trainId, car, 0));
      } else {
        const entry = steps[idx];
        const progress = Math.max(0, Math.min(1, (simMinute - entry.minute) / entry.duration));
        for (const car of entry.step.cars) result.push(this.toMovingCar(trainId, car, progress));
      }
    }
    return result;
  }
}

function projectTile(space: WorldSpace, x: number, y: number, z: number): { x: number; y: number } {
  const cx = space.centerX;
  return {
    x: 16 * (x - cx + y) + 16,
    y: 8 * (y - x + cx) - 16 * z + 8,
  };
}

function smoothstep(t: number): number {
  const c = Math.max(0, Math.min(1, t));
  return c * c * (3 - 2 * c);
}

const fadeDurationMs = 500;

export interface DemoCameraSample {
  readonly camera: Camera;
  readonly opacity: number;
  readonly periodMs: number;
  readonly animated: boolean;
}

/**
 * Evaluates a configured demo camera path (static or multi-waypoint panning) at elapsedMs.
 * Waypoints are in tile coordinates (x, y, z) and travel at constant tile speed with smooth easing.
 */
export function demoCameraAt(
  path: DemoCameraPath,
  space: WorldSpace,
  elapsedMs: number,
  width: number,
  height: number,
): DemoCameraSample {
  const responsiveScale = width > 0 && width < 640 ? Math.max(0.65, width / 640) : 1;
  const waypoints = path.waypoints;
  if (!waypoints.length) {
    const center = projectTile(space, space.centerX, space.verticalSize / 2, 0);
    return { camera: { x: center.x, y: center.y, zoom: responsiveScale }, opacity: 1, periodMs: 0, animated: false };
  }
  if (waypoints.length === 1) {
    const w = waypoints[0];
    const p = projectTile(space, w.x, w.y, w.z);
    return { camera: { x: p.x, y: p.y, zoom: w.zoom * responsiveScale }, opacity: 1, periodMs: 0, animated: false };
  }

  const speed = Math.max(0.1, path.speed);
  const loop = validLoops.has(path.loop) ? path.loop : 'fade';

  // Build ordered tour of stops based on loop mode.
  const tour: DemoCameraWaypoint[] = [...waypoints];
  if (loop === 'pingPong' && waypoints.length > 2) {
    for (let i = waypoints.length - 2; i >= 1; i--) tour.push(waypoints[i]);
  }
  const closes = loop === 'cycle' || loop === 'pingPong';

  type Segment =
    | { kind: 'dwell'; at: DemoCameraWaypoint; durationMs: number }
    | { kind: 'move'; from: DemoCameraWaypoint; to: DemoCameraWaypoint; durationMs: number };

  const segments: Segment[] = [];
  for (let i = 0; i < tour.length; i++) {
    const curr = tour[i];
    if (curr.dwellMs > 0) segments.push({ kind: 'dwell', at: curr, durationMs: curr.dwellMs });
    const hasNext = i + 1 < tour.length || closes;
    if (hasNext) {
      const next = tour[(i + 1) % tour.length];
      const dist = Math.hypot(next.x - curr.x, next.y - curr.y);
      const travelMs = Math.max(500, (dist / speed) * 1000);
      segments.push({ kind: 'move', from: curr, to: next, durationMs: travelMs });
    }
  }

  const periodMs = segments.reduce((sum, s) => sum + s.durationMs, 0);
  if (periodMs <= 0) {
    const w = waypoints[0];
    const p = projectTile(space, w.x, w.y, w.z);
    return { camera: { x: p.x, y: p.y, zoom: w.zoom * responsiveScale }, opacity: 1, periodMs: 0, animated: false };
  }

  const t = ((elapsedMs % periodMs) + periodMs) % periodMs;
  let opacity = 1;
  if (loop === 'fade' && periodMs > fadeDurationMs * 3) {
    if (t < fadeDurationMs) opacity = smoothstep(t / fadeDurationMs);
    else if (t > periodMs - fadeDurationMs) opacity = smoothstep((periodMs - t) / fadeDurationMs);
  }

  let cursor = 0;
  for (const seg of segments) {
    if (t < cursor + seg.durationMs || seg === segments[segments.length - 1]) {
      if (seg.kind === 'dwell') {
        const p = projectTile(space, seg.at.x, seg.at.y, seg.at.z);
        return { camera: { x: p.x, y: p.y, zoom: seg.at.zoom * responsiveScale }, opacity, periodMs, animated: true };
      }
      const f = smoothstep((t - cursor) / seg.durationMs);
      const x = seg.from.x + (seg.to.x - seg.from.x) * f;
      const y = seg.from.y + (seg.to.y - seg.from.y) * f;
      const z = seg.from.z + (seg.to.z - seg.from.z) * f;
      const zoom = (seg.from.zoom + (seg.to.zoom - seg.from.zoom) * f) * responsiveScale;
      const p = projectTile(space, x, y, z);
      return { camera: { x: p.x, y: p.y, zoom }, opacity, periodMs, animated: true };
    }
    cursor += seg.durationMs;
  }

  const w = waypoints[0];
  const p = projectTile(space, w.x, w.y, w.z);
  return { camera: { x: p.x, y: p.y, zoom: w.zoom * responsiveScale }, opacity, periodMs, animated: true };
}

function safeDemoUrl(url: string): boolean {
  return /^\/api\/demo\/[0-9a-f]{64}\.json$/.test(url);
}

let cachedBackdrop: Promise<DemoBackdrop | null> | undefined;

export function clearDemoBackdropCache(): void {
  cachedBackdrop = undefined;
}

/**
 * Fetches /api/demo, picks a random configured entry, verifies its content-addressed SHA-256,
 * unpacks the visual-only snapshot and recorded train motion, and caches the result for the page lifetime.
 */
export function loadDemoBackdrop(random = Math.random): Promise<DemoBackdrop | null> {
  return cachedBackdrop ??= (async () => {
    const manifestRes = await fetch('/api/demo', { credentials: 'same-origin', cache: 'no-cache' });
    if (!manifestRes.ok) throw new Error(`Demo manifest unavailable (${manifestRes.status})`);
    const manifest = await manifestRes.json() as DemoManifest;
    const entries = (manifest.entries ?? []).filter(e => e && typeof e.url === 'string' && safeDemoUrl(e.url) && /^[0-9a-f]{64}$/.test(e.sha256));
    if (!entries.length) return null;

    // Pick a random starting index and fall back across remaining entries if one fails.
    const start = Math.floor(random() * entries.length) % entries.length;
    for (let offset = 0; offset < entries.length; offset++) {
      const entry = entries[(start + offset) % entries.length];
      try {
        const res = await fetch(entry.url, { credentials: 'same-origin' });
        if (!res.ok) continue;
        const bytes = new Uint8Array(await res.arrayBuffer());
        if (await sha256(bytes) !== entry.sha256) continue;
        const payload = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(bytes)) as DemoBackdropPayload;
        if (payload.schemaVersion !== 1 || !payload.snapshot || !payload.packedTerrain) continue;

        const snapshot = payload.snapshot;
        const unpacked = unpackTerrain(payload.packedTerrain, snapshot.map);
        if (snapshot.mixed || snapshot.liveMixed) unpacked.entities.push(...(snapshot.entities ?? []));
        Object.assign(snapshot, unpacked);
        const read = immutable(snapshotRead(snapshot));
        const season: Variant['season'] = validSeasons.has(entry.season) ? entry.season : 'spring';
        const heightCut = entry.heightCut != null
          ? Math.max(0, Math.min(read.map.levels - 1, entry.heightCut))
          : read.map.levels - 1;
        const motion = payload.motion?.steps?.length ? new DemoMotionPlayer(payload.motion, read) : undefined;
        const space = new WorldSpace(read.map.width, read.map.height, read.map.levels);
        return {
          id: entry.id,
          read,
          space,
          season,
          night: entry.night === true,
          heightCut,
          camera: entry.camera,
          motion,
        };
      } catch {
        // Try next entry if another is configured.
      }
    }
    return null;
  })().catch(() => {
    cachedBackdrop = undefined;
    return null;
  });
}
