type PaintTile = (ctx: CanvasRenderingContext2D, x: number, y: number, width: number, height: number) => void;

const crcTable = Uint32Array.from({ length: 256 }, (_, value) => {
  for (let bit = 0; bit < 8; bit++) {
    value = (value >>> 1) ^ ((value & 1) ? 0xedb88320 : 0);
  }
  return value;
});
const ascii = new TextEncoder();

function chunk(type: string, data = new Uint8Array()): Uint8Array<ArrayBuffer> {
  const bytes = new Uint8Array(data.length + 12);
  const fields = new DataView(bytes.buffer);
  fields.setUint32(0, data.length);
  bytes.set(ascii.encode(type), 4);
  bytes.set(data, 8);
  let crc = 0xffffffff;
  for (const byte of bytes.subarray(4, -4)) crc = (crc >>> 8) ^ crcTable[(crc ^ byte) & 255];
  fields.setUint32(bytes.length - 4, crc ^ 0xffffffff);
  return bytes;
}

export function yieldMapExport(): Promise<void> {
  return new Promise(resolve => setTimeout(resolve, 0));
}

/** Render a single PNG in bands so large maps fit within browser canvas limits. */
export async function renderMapPng(width: number, height: number, paint: PaintTile): Promise<Blob> {
  const tileWidth = Math.min(width, 2048);
  // Cap the uncompressed band at about 8 MiB, even on the widest supported map.
  const stride = 4 * width + 1;
  const bandHeight = Math.min(256, Math.floor(8 * 1024 * 1024 / stride));
  const canvas = document.createElement('canvas');
  canvas.width = tileWidth;
  canvas.height = Math.min(height, bandHeight);
  const ctx = canvas.getContext('2d', { alpha: false, willReadFrequently: true });
  if (!ctx) throw new Error('Map export canvas unavailable');

  const header = new Uint8Array(13);
  const fields = new DataView(header.buffer);
  fields.setUint32(0, width);
  fields.setUint32(4, height);
  header[8] = 8; // Eight bits per channel.
  header[9] = 6; // RGBA.
  const parts: BlobPart[] = [new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', header)];
  let y = 0;
  let deadline = performance.now() + 16;
  const rows = new ReadableStream<Uint8Array<ArrayBuffer>>({
    async pull(controller) {
      const rowCount = Math.min(bandHeight, height - y);
      const band = new Uint8Array(stride * rowCount);
      for (let x = 0; x < width; x += tileWidth) {
        const columns = Math.min(tileWidth, width - x);
        paint(ctx, x, y, columns, rowCount);
        const pixels = ctx.getImageData(0, 0, columns, rowCount).data;
        const rowBytes = columns * 4;
        for (let row = 0; row < rowCount; row++) {
          // The leading zero in each scanline selects the PNG None filter.
          band.set(pixels.subarray(row * rowBytes, (row + 1) * rowBytes), row * stride + 1 + x * 4);
        }
        if (performance.now() >= deadline) {
          await yieldMapExport();
          deadline = performance.now() + 16;
        }
      }
      y += rowCount;
      controller.enqueue(band);
      if (y === height) controller.close();
    },
  });
  const reader = rows.pipeThrough(new CompressionStream('deflate')).getReader();
  try {
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      parts.push(chunk('IDAT', value));
    }
    parts.push(chunk('IEND'));
    return new Blob(parts, { type: 'image/png' });
  } finally {
    canvas.width = canvas.height = 0;
  }
}
