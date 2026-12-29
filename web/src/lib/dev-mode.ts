// Typed X/Y coordinate fields, the Pick start/end buttons and the Preview/Check
// buttons in the construction dialogs, and the coordinates on the Owned trains
// page, are developer aids: players pick on the map, which previews by itself. So are
// the prompts, progress and coordinates in the construction dialogs (TaskReview.svelte): players see only
// refusals and errors there. They show under the Vite dev server (`deno task dev`)
// or when this browser-storage flag is set, as the browser test fixtures do:
//   localStorage.setItem('freetrain-online.dev.v1', '{"coordinateFields":true}')
export const devModeStorageKey = 'freetrain-online.dev.v1';

export function coordinateFieldsEnabled(dev = import.meta.env?.DEV === true,
  storage?: Pick<Storage, 'getItem'>): boolean {
  if (dev) return true;
  // Reading localStorage itself throws in an opaque origin.
  try { return JSON.parse((storage ?? globalThis.localStorage)?.getItem(devModeStorageKey) ?? 'null')?.coordinateFields === true; }
  catch { return false; }
}

export const coordinateFields = coordinateFieldsEnabled();
