// Typed X/Y coordinate fields, the Pick start/end buttons and the Preview/Check
// buttons in the construction dialogs, and the coordinates on the Owned trains
// page, are developer aids: players pick on the map, which previews by itself. So are
// the prompts, progress and coordinates in the construction dialogs (TaskReview.svelte): players see only
// refusals and errors there. They show under the Vite dev server (`deno task dev`)
// or when this browser-storage flag is set, as the browser test fixtures do:
//   localStorage.setItem('freetrain-online.dev.v1', '{"coordinateFields":true}')
export const devModeStorageKey = 'freetrain-online.dev.v1';

type Reader = Pick<Storage, 'getItem'>;
function devFlag(name: 'coordinateFields' | 'pseudoLocale', dev: boolean, storage?: Reader): boolean {
  if (dev) return true;
  // Reading localStorage itself throws in an opaque origin.
  try { return JSON.parse((storage ?? globalThis.localStorage)?.getItem(devModeStorageKey) ?? 'null')?.[name] === true; }
  catch { return false; }
}
export function coordinateFieldsEnabled(dev = import.meta.env?.DEV === true, storage?: Reader): boolean {
  return devFlag('coordinateFields', dev, storage);
}
/** Whether the generated test language is offered (pseudo-locale.ts), with the flag '{"pseudoLocale":true}'. */
export function pseudoLocaleEnabled(dev = import.meta.env?.DEV === true, storage?: Reader): boolean {
  return devFlag('pseudoLocale', dev, storage);
}

export const coordinateFields = coordinateFieldsEnabled();
