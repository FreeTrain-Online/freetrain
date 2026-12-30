import { SaveError } from './save-transfer.ts';

// A zip archive with one save in it. A legacy save stays zipped: the server's converter unpacks it, and it may be
// larger than any upload (LocalImportStore.UnpackInput chooses the save the same way). A FreeTrain Online
// save is unpacked here and then goes the way of any .json file.

const endBytes = 22, entryBytes = 46, localBytes = 30, maximumCommentBytes = 0xffff, maximumDirectoryBytes = 16 * 1024 * 1024;
const view = async (blob: Blob) => new DataView(await blob.arrayBuffer());

/** The legacy archive itself, or the save unpacked under the archive's name. */
export async function openArchive(file: File, maximumBytes: number): Promise<{ file: File; legacy: boolean }> {
  try { return await open(file, maximumBytes); }
  // Anything else is an archive that contradicts itself or that the browser cannot unpack.
  catch (error) { throw error instanceof SaveError ? error : new SaveError('invalidSave'); }
}

async function open(file: File, maximumBytes: number): Promise<{ file: File; legacy: boolean }> {
  const tail = await view(file.slice(Math.max(0, file.size - endBytes - maximumCommentBytes)));
  let end = tail.byteLength - endBytes;
  while (end >= 0 && !(tail.getUint32(end, true) === 0x06054b50 && end + endBytes + tail.getUint16(end + 20, true) === tail.byteLength)) end--;
  if (end < 0) throw new SaveError('invalidSave');
  const count = tail.getUint16(end + 10, true), size = tail.getUint32(end + 12, true), start = tail.getUint32(end + 16, true);
  if (size > maximumDirectoryBytes) throw new SaveError('invalidSave');

  const directory = await view(file.slice(start, start + size));
  const saves: { at: number; json: boolean }[] = [];
  for (let index = 0, at = 0; index < count; index++) {
    if (directory.getUint32(at, true) !== 0x02014b50) throw new SaveError('invalidSave');
    const nameBytes = directory.getUint16(at + 28, true);
    // Older archives hold names in the encoding of the system that made them; only the ASCII parts matter here.
    const name = new TextDecoder().decode(new Uint8Array(directory.buffer, at + entryBytes, nameBytes));
    // Hidden files include the ._ files macOS adds.
    if (/\.(json|ftgd|ftgt)$/i.test(name) && !name.slice(name.lastIndexOf('/') + 1).startsWith('.')) saves.push({ at, json: /\.json$/i.test(name) });
    at += entryBytes + nameBytes + directory.getUint16(at + 30, true) + directory.getUint16(at + 32, true);
  }
  const [save] = saves;
  if (saves.length !== 1 || directory.getUint16(save.at + 8, true) & 1) throw new SaveError('saveArchive'); // Bit 0: encrypted.
  if (!save.json) return { file, legacy: true };

  const method = directory.getUint16(save.at + 10, true), packed = directory.getUint32(save.at + 20, true);
  const unpacked = directory.getUint32(save.at + 24, true), offset = directory.getUint32(save.at + 42, true);
  if (unpacked > maximumBytes) throw new SaveError('saveTooLarge');
  if (method !== 0 && method !== 8) throw new SaveError('invalidSave');
  const local = await view(file.slice(offset, offset + localBytes));
  const data = offset + localBytes + local.getUint16(26, true) + local.getUint16(28, true);
  const content = file.slice(data, data + packed).stream();
  const reader = (method === 8 ? content.pipeThrough(new DecompressionStream('deflate-raw')) : content).getReader();
  const chunks: Uint8Array<ArrayBuffer>[] = [];
  let bytes = 0;
  for (let part = await reader.read(); !part.done; part = await reader.read()) {
    // The archive may declare less than it holds.
    if ((bytes += part.value.byteLength) > unpacked) { void reader.cancel().catch(() => {}); throw new SaveError('invalidSave'); }
    chunks.push(part.value);
  }
  if (bytes !== unpacked) throw new SaveError('invalidSave');
  return { file: new File(chunks, file.name, { type: 'application/json' }), legacy: false };
}
