import assert from 'node:assert/strict';
import { coordinateFieldsEnabled, devModeStorageKey } from '../src/lib/dev-mode.ts';
const store = (value: string | null) => ({ getItem: (key: string) => key === devModeStorageKey ? value : null });
Deno.test('construction coordinate fields show only in dev mode or with the browser flag', () => {
  assert.equal(coordinateFieldsEnabled(true, store(null)), true);
  assert.equal(coordinateFieldsEnabled(false, store('{"coordinateFields":true}')), true);
  for (const value of [null, '', '{}', '{"coordinateFields":"true"}', '{"coordinateFields":1}', 'not json', 'true'])
    assert.equal(coordinateFieldsEnabled(false, store(value)), false, String(value));
  assert.equal(coordinateFieldsEnabled(false, { getItem: () => { throw new Error('opaque origin'); } }), false);
});
