import { Buffer } from 'node:buffer';
import { crc32, deflateRawSync } from 'node:zlib';

export interface Entry { name: string | Uint8Array<ArrayBuffer>; data?: string | Uint8Array<ArrayBuffer>; stored?: boolean; flags?: number; method?: number; size?: number }
/** A zip archive as common tools write it, with an extra field in the local header only. */
export function zip(entries: Entry[], comment = ''): Uint8Array<ArrayBuffer> {
  const parts: Uint8Array<ArrayBuffer>[] = [], directory: Uint8Array<ArrayBuffer>[] = [], extra = new Uint8Array(9);
  let offset = 0;
  const bytes = (length: number, fields: [at: number, value: number, size: 2 | 4][]) => {
    const view = new DataView(new ArrayBuffer(length));
    for (const [at, value, size] of fields) size === 2 ? view.setUint16(at, value, true) : view.setUint32(at, value, true);
    return new Uint8Array(view.buffer);
  };
  for (const { name, data = '{}', stored, flags = 0, method, size } of entries) {
    const label = typeof name === 'string' ? new TextEncoder().encode(name) : name, content = typeof data === 'string' ? new TextEncoder().encode(data) : data;
    const packed = stored ? content : new Uint8Array(deflateRawSync(content)), type = method ?? (stored ? 0 : 8), check = crc32(content);
    const local = [bytes(30, [[0, 0x04034b50, 4], [6, flags, 2], [8, type, 2], [14, check, 4], [18, packed.length, 4], [22, size ?? content.length, 4], [26, label.length, 2], [28, extra.length, 2]]), label, extra, packed];
    directory.push(bytes(46, [[0, 0x02014b50, 4], [8, flags, 2], [10, type, 2], [16, check, 4], [20, packed.length, 4], [24, size ?? content.length, 4], [28, label.length, 2], [42, offset, 4]]), label);
    parts.push(...local);
    offset += local.reduce((sum, part) => sum + part.length, 0);
  }
  const note = new TextEncoder().encode(comment), size = directory.reduce((sum, part) => sum + part.length, 0);
  return Uint8Array.from(Buffer.concat([...parts, ...directory, bytes(22, [[0, 0x06054b50, 4], [8, entries.length, 2], [10, entries.length, 2], [12, size, 4], [16, offset, 4], [20, note.length, 2]]), note]));
}
