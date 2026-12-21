// Decodes a Save 16 city heat buffer (protocol/README.md, Save 16): base64 of Brotli-compressed
// byte planes of wrapping 32-bit residuals, against the previous cell or a reference buffer.
// The browser never reads saved heat; this is an independent check of the server's HeatCodec.
import { Buffer } from 'node:buffer';
import { brotliDecompressSync } from 'node:zlib';

export function decodeSavedHeat(text: string, cells: number, reference?: Float32Array): Float32Array {
  const planes = brotliDecompressSync(Buffer.from(text, 'base64'));
  if (planes.length !== cells * 4) throw new Error(`heat buffer has ${planes.length} bytes, expected ${cells * 4}`);
  const values = new Float32Array(cells), bits = new Uint32Array(values.buffer);
  const basis = reference && new Uint32Array(reference.buffer, reference.byteOffset, cells);
  let previous = 0;
  for (let i = 0; i < cells; i++) {
    const residual = (planes[i] | planes[cells + i] << 8 | planes[2 * cells + i] << 16 | planes[3 * cells + i] << 24) >>> 0;
    previous = bits[i] = (residual + (basis ? basis[i] : previous)) >>> 0;
  }
  return values;
}

// The number a snapshot carries for a Single: JSON.parse of its shortest round-trip decimal,
// so a saved buffer compares exactly with snapshot heat arrays.
function snapshotNumber(value: number): number {
  for (let digits = 1; digits <= 9; digits++) {
    const decimal = Number(value.toPrecision(digits));
    if (Math.fround(decimal) === value) return decimal;
  }
  return value;
}
export interface SavedHeat { horizontalSize: number; verticalSize: number; q: string; back: string; rho: string }
export interface HeatNumbers { horizontalSize: number; verticalSize: number; q: number[]; back: number[]; rho: number[] }
/** A saved heat object in the snapshot form: three number arrays. */
export function savedHeatNumbers(heat: SavedHeat): HeatNumbers {
  const cells = (heat.horizontalSize + 2) * (heat.verticalSize + 2);
  const q = decodeSavedHeat(heat.q, cells), back = decodeSavedHeat(heat.back, cells, q), rho = decodeSavedHeat(heat.rho, cells);
  const numbers = (values: Float32Array) => Array.from(values, snapshotNumber);
  return { horizontalSize: heat.horizontalSize, verticalSize: heat.verticalSize, q: numbers(q), back: numbers(back), rho: numbers(rho) };
}
