// STRETCH-TRAIN-STRIP: the train control strip above the P9-07 minimap. FreeTrainSDL's
// minimap panel had a fixed 5×6 "train registry" of numbered cells coloured unplaced, placed or moving
// (SDLGUIDrawer.cs at 515e3808); ExAV has no counterpart. Local presentation of the live fleet: nothing
// here reaches the server, and no entry outlives the snapshot it was read from.
import type { ReadState } from './session-client.ts';
import { fleetWaitingAtSignal } from './fleet-recovery.ts';
import { isImmutable } from './immutable-sharing.ts';
import { trainLocation, trainSelectionOptions, type ReadTrain } from './train-information.ts';
import { overviewCell, type OverviewPlan } from './map-overview.ts';

export const trainStripStates = ['moving', 'waiting', 'signal', 'emergency', 'unplaced'] as const;
export type TrainStripState = typeof trainStripStates[number];
/** The existing state names of the train panels. */
export const trainStripLabel = { moving: 'moving', waiting: 'fleetWaiting', signal: 'fleetSignalWaiting', emergency: 'fleetEmergency', unplaced: 'stockUnplaced' } as const;

export interface TrainStripEntry { id: string; /** Position in the strip, from 1. */ number: number; name: string; state: TrainStripState }
export interface TrainStripGroup { id: string; name: string; entries: TrainStripEntry[] }

// A wait at a signal keeps the station state (GEO-005), and finding out scans the voxels. An unchanged
// train keeps its row object, so each stop is looked up once and not on every tick.
const signalWaits = new WeakMap<ReadTrain, boolean>();
export function trainStripState(read: ReadState, train: ReadTrain): TrainStripState {
  switch (train.state) {
    case 'unplaced': return 'unplaced';
    case 'moving': return 'moving';
    case 'emergencystopping': return 'emergency';
    case 'stoppingatsignal': return 'signal';
    case 'stoppingatstation': {
      let signal = signalWaits.get(train);
      if (signal === undefined) { signal = fleetWaitingAtSignal(read, train); if (isImmutable(train)) signalWaits.set(train, signal); }
      return signal ? 'signal' : 'waiting';
    }
  }
}

/** Trains in the order of the train selector's groups; each group's own trains stay together. Empty groups are left out. */
export function trainStripGroups(read: ReadState, rootLabel: string): TrainStripGroup[] {
  const fleet = read.mixed?.fleet;
  if (!fleet) return [];
  const trains = new Map(fleet.trains.map(t => [t.id, t])), groups = new Map<string, TrainStripGroup>();
  for (const row of trainSelectionOptions(fleet, rootLabel)) {
    if (row.group) { groups.set(row.id, { id: row.id, name: row.name, entries: [] }); continue; }
    const train = trains.get(row.id)!;
    groups.get(train.groupId)?.entries.push({ id: train.id, number: 0, name: train.name, state: trainStripState(read, train) });
  }
  let number = 0;
  const shown = [...groups.values()].filter(g => g.entries.length);
  for (const group of shown) for (const entry of group.entries) entry.number = ++number;
  return shown;
}

/** How many trains are in each state, in the fixed state order; a state without a train counts 0, so the line keeps its layout. */
export function trainStripCounts(groups: readonly TrainStripGroup[]): { state: TrainStripState; count: number }[] {
  const entries = groups.flatMap(g => g.entries);
  return trainStripStates.map(state => ({ state, count: entries.filter(e => e.state === state).length }));
}

/** The middle of the train's head cell on the minimap; a train outside the map is held at the edge. */
export function trainStripMarker(plan: OverviewPlan, read: ReadState, id: string | undefined): { u: number; v: number } | undefined {
  const p = trainLocation(read, id);
  if (!p) return undefined;
  const cell = overviewCell(plan, read, p);
  return { u: Math.min(plan.columns, Math.max(0, cell.column + 1)), v: Math.min(plan.rows, Math.max(0, cell.row + .5)) };
}

/**
 * The button an arrow key moves to, from the buttons' places: Left and Right follow the order, Up and Down
 * take the nearest column of the next row (across group names), Home and End the ends.
 */
export function trainStripKeyStep(places: readonly { x: number; y: number }[], current: number, key: string): number | undefined {
  const last = places.length - 1, at = places[current];
  if (!at) return undefined;
  switch (key) {
    case 'ArrowLeft': return Math.max(0, current - 1);
    case 'ArrowRight': return Math.min(last, current + 1);
    case 'Home': return 0;
    case 'End': return last;
    case 'ArrowUp': case 'ArrowDown': {
      const rows = places.map(p => p.y).filter(y => key === 'ArrowUp' ? y < at.y : y > at.y);
      if (!rows.length) return current;
      const row = key === 'ArrowUp' ? Math.max(...rows) : Math.min(...rows);
      let best = current, distance = Infinity;
      places.forEach((p, i) => { if (p.y === row && Math.abs(p.x - at.x) < distance) { best = i; distance = Math.abs(p.x - at.x); } });
      return best;
    }
    default: return undefined;
  }
}

/** The View switch, per browser. It has an effect only while the minimap is shown. */
export const trainStripPreferenceKey = 'freetrain-online.train-strip.v1';
export function loadTrainStripPreference(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): { visible: boolean } {
  try { return { visible: JSON.parse(storage?.getItem(trainStripPreferenceKey) ?? 'null')?.visible !== false }; } catch { return { visible: true }; }
}
export function saveTrainStripPreference(value: { visible: boolean }, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(trainStripPreferenceKey, JSON.stringify({ visible: value.visible })); return true; } catch { return false; /* Optional local presentation. */ }
}
