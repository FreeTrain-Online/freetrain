import assert from 'node:assert/strict';
import { loadSmoothTrains, saveSmoothTrains, smoothTrainsKey } from '../src/lib/smooth-trains.ts';

Deno.test('smooth trains default on and keep a stored choice', () => {
  const store = new Map<string, string>(), storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => void store.set(k, v) };
  assert.equal(loadSmoothTrains(storage), true);
  assert(saveSmoothTrains(false, storage)); assert.equal(loadSmoothTrains(storage), false);
  assert(saveSmoothTrains(true, storage)); assert.equal(loadSmoothTrains(storage), true);
  for (const invalid of ['{corrupt', 'null', '{}', '{"enabled":"no"}']) {
    store.set(smoothTrainsKey, invalid); assert.equal(loadSmoothTrains(storage), true, invalid);
  }
  assert.equal(saveSmoothTrains(false, { setItem: () => { throw new Error('quota'); } }), false);
});
