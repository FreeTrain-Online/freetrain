// Smooth train movement (STRETCH-SMOOTH-TRAINS, not ExAV): trains glide between committed steps at 1× and below.
// Options holds the switch for every role (owner request, 27 December 2026). It replaces the ?smoothTrains=0
// address parameter. The choice is kept in this browser, never in the world, and affects only this browser's map;
// the server never learns it.
export const smoothTrainsKey = 'freetrain-online.smooth-trains.v1';

/** On unless this browser stored a valid "off". */
export function loadSmoothTrains(storage?: Pick<Storage, 'getItem'>): boolean {
  // Reading localStorage itself throws in an opaque origin.
  try { return JSON.parse((storage ?? globalThis.localStorage)?.getItem(smoothTrainsKey) ?? 'null')?.enabled !== false; } catch { return true; }
}
export function saveSmoothTrains(enabled: boolean, storage?: Pick<Storage, 'setItem'>): boolean {
  try { (storage ?? globalThis.localStorage).setItem(smoothTrainsKey, JSON.stringify({ enabled })); return true; } catch { return false; /* Optional local presentation. */ }
}
