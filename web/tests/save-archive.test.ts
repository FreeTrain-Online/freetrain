import { openArchive } from '../src/lib/save-archive.ts';
import { SaveError } from '../src/lib/save-transfer.ts';
import { zip as archive, type Entry } from './zip.ts';

function assert(value: unknown, message = 'Assertion failed'): asserts value { if (!value) throw new Error(message); }
const zip = (entries: Entry[], comment?: string) => new File([archive(entries, comment)], 'city.zip');
async function rejects(action: Promise<unknown>, code: string) {
  try { await action; } catch (error) { assert(error instanceof SaveError && error.code === code, `expected ${code}, got ${error}`); return; }
  throw new Error(`Expected ${code}`);
}
Deno.test('a FreeTrain Online save is unpacked under the name of its archive', async () => {
  const data = JSON.stringify({ saveVersion: 16, filler: 'x'.repeat(200_000) });
  for (const stored of [false, true]) {
    const { file, legacy } = await openArchive(zip([{ name: 'readme.txt' }, { name: 'saves/' }, { name: 'saves/City.JSON', data, stored }, { name: '__MACOSX/saves/._City.JSON' }], 'a note'), 1 << 20);
    assert(!legacy && file.name === 'city.zip' && await file.text() === data);
  }
});

Deno.test('a legacy save stays in its archive, whatever its size and the encoding of its name', async () => {
  // 堀竹.ftgt in Shift-JIS.
  const file = zip([{ name: new Uint8Array([0x96, 0x78, 0x92, 0x7c, ...new TextEncoder().encode('.ftgt')]), size: 400 * 1024 * 1024 }]);
  const opened = await openArchive(file, 1024);
  assert(opened.legacy && opened.file === file);
});

Deno.test('archives without exactly one readable save are refused', async () => {
  await rejects(openArchive(zip([]), 1024), 'saveArchive');
  await rejects(openArchive(zip([{ name: 'readme.txt' }]), 1024), 'saveArchive');
  await rejects(openArchive(zip([{ name: 'a.json' }, { name: 'b.ftgd' }]), 1024), 'saveArchive');
  await rejects(openArchive(zip([{ name: 'a.json', flags: 1 }]), 1024), 'saveArchive');
  await rejects(openArchive(zip([{ name: 'a.json', data: 'x'.repeat(1025) }]), 1024), 'saveTooLarge');
  await rejects(openArchive(zip([{ name: 'a.json', method: 14 }]), 1024), 'invalidSave');
  // More or less content than declared.
  for (const size of [100, 300]) await rejects(openArchive(zip([{ name: 'a.json', data: 'x'.repeat(200), size }]), 1024), 'invalidSave');
  await rejects(openArchive(new File(['not a zip archive, but long enough for one'], 'a.zip'), 1024), 'invalidSave');
  await rejects(openArchive(new File([], 'a.zip'), 1024), 'invalidSave');
  await rejects(openArchive(new File([zip([{ name: 'a.json' }]).slice(20)], 'a.zip'), 1024), 'invalidSave');
});
