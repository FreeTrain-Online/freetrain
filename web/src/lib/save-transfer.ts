import { overviewColors } from './map-overview.ts';

/** Why a save action failed. A cancelled import is not a failure to report. */
export type SaveFailure = 'invalidSave' | 'incompatibleSave' | 'savingUnavailable' | 'slotLimit' | 'saveTooLarge' | 'mapTooLarge' | 'legacySaveTooLarge' | 'saveArchive' | 'missingSave' | 'saveFailed' | 'outOfMemory' | 'staleEpoch' | 'importInterrupted' | 'importBusy' | 'importStale' | 'importFailed' | 'importOutOfMemory' | 'importObjectLimit';
interface SaveThumbnail { width: number; height: number; pixels: string }
export interface SavePreview {
  name: string | null;
  width: number;
  height: number;
  levels: number;
  cash: string | null;
  absoluteMinute: string | null;
  trains: number | null;
  stations: number | null;
  thumbnail: SaveThumbnail | null;
  author?: string | null;
  description?: string | null;
}
/** The checkpoint, listed first even when there is none, or a slot in use. */
export interface SaveSlot { id: string; exists: boolean; updatedAt?: string | null; preview?: SavePreview | null }

export function saveThumbnailUrl({ width, height, pixels }: SaveThumbnail): string | undefined {
  // The slot preview uses the same palette as the in-game minimap.
  const palette = [overviewColors.low, overviewColors.high, overviewColors.water, overviewColors.road,
    overviewColors.rail, overviewColors.building, overviewColors.station];
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const context = canvas.getContext('2d');
  if (!context) return undefined;
  const image = context.createImageData(width, height);
  const tiles = atob(pixels);
  for (let index = 0; index < tiles.length; index++) {
    image.data.set(palette[tiles.charCodeAt(index)], index * 4);
    image.data[index * 4 + 3] = 255;
  }
  context.putImageData(image, 0, 0);
  return canvas.toDataURL();
}
export interface LegacyCount { key: string; count: number }
export interface LegacyAnalysis { digest: string; epoch: number; kept: LegacyCount[]; removed: LegacyCount[]; substituted?: LegacyCount[]; text: string; importable: boolean }
/** The detail is the server's own English reason, when it has one. */
export class SaveError extends Error {
  readonly detail?: string;
  constructor(readonly code: SaveFailure | 'importCancelled', detail?: unknown) { super(code); if (typeof detail === 'string') this.detail = detail; }
}

// D4 current-format saves with changed content: analyse, then confirm with the same file. (Legacy files are jobs:
// legacy-import.ts.) The request asks for progress=1: the server streams NDJSON phase lines and a final
// result or error line. XMLHttpRequest also reports the upload. Aborting the signal cancels the server's work.
export interface ImportProgress { phase: string; fraction: number; step?: number; steps?: number }
/** A source file, or a server slot ID. */
export type ImportSource = File | string;
/** The largest file the server receives, and the largest FreeTrain Online save. */
export const maximumBytes = 256 * 1024 * 1024;
const importCodes = new Set<SaveFailure>(['staleEpoch', 'invalidSave', 'incompatibleSave', 'saveTooLarge', 'mapTooLarge', 'missingSave', 'outOfMemory']);
function importError(code: unknown, detail?: unknown): SaveError {
  if (code === 'cancelled') return new SaveError('importCancelled');
  if (code === 'worldLoading') return new SaveError('importBusy');
  return new SaveError(importCodes.has(code as SaveFailure) ? code as SaveFailure : 'saveFailed', detail);
}
/** Complete NDJSON lines from a growing response text, from a character offset; returns the lines and the next offset. */
export function importLines(text: string, offset: number): { lines: Record<string, unknown>[]; offset: number } {
  const lines: Record<string, unknown>[] = [];
  let end: number;
  while ((end = text.indexOf('\n', offset)) >= 0) {
    const line = text.slice(offset, end).trim(); offset = end + 1;
    if (line) lines.push(JSON.parse(line));
  }
  return { lines, offset };
}
/** The lines of a streamed NDJSON response as they arrive. */
export async function* readLines(response: Response): AsyncGenerator<Record<string, unknown>> {
  const reader = response.body!.pipeThrough(new TextDecoderStream()).getReader();
  let pending = '';
  try {
    while (true) {
      const { done, value } = await reader.read();
      if (done) return;
      const next = importLines(pending += value, 0);
      pending = pending.slice(next.offset);
      yield* next.lines;
    }
  } finally { void reader.cancel().catch(() => {}); }
}
export function importRequest(action: 'analyse' | 'confirm', source: ImportSource, epoch: string, locale: string,
  options: { digest?: string; onprogress?: (progress: ImportProgress) => void; signal?: AbortSignal } = {}): Promise<LegacyAnalysis> {
  if (typeof source !== 'string' && source.size > maximumBytes) return Promise.reject(importError('saveTooLarge'));
  const query = new URLSearchParams({ expectedWorldEpoch: epoch, locale, progress: '1' });
  if (typeof source === 'string') query.set('slot', source); else query.set('fileName', source.name);
  if (options.digest) query.set('digest', options.digest);
  return new Promise((resolve, reject) => {
    const request = new XMLHttpRequest();
    let offset = 0, result: LegacyAnalysis | undefined, failure: SaveError | undefined;
    const read = () => {
      if (request.status !== 200) return;
      const next = importLines(request.responseText, offset); offset = next.offset;
      for (const line of next.lines) {
        if (line.progress) options.onprogress?.(line.progress as ImportProgress);
        else if (line.result) result = line.result as LegacyAnalysis;
        else if (line.error) { const { code, detail } = line.error as { code?: unknown; detail?: unknown }; failure = importError(code, detail); }
      }
    };
    request.open('POST', `/api/saves/partial/${action}?${query}`);
    request.withCredentials = true;
    request.upload.onprogress = event => { if (event.lengthComputable) options.onprogress?.({ phase: 'upload', fraction: event.loaded / event.total }); };
    request.onprogress = read;
    request.onload = () => {
      if (request.status !== 200) {
        let error: { code?: unknown; detail?: unknown } = {};
        try { error = JSON.parse(request.responseText); } catch { /* no body */ }
        reject(importError(error.code, error.detail)); return;
      }
      try { read(); } catch { reject(new SaveError('saveFailed')); return; }
      if (result) resolve(result); else reject(failure ?? new SaveError('saveFailed'));
    };
    request.onerror = () => reject(new SaveError('saveFailed'));
    request.onabort = () => reject(new SaveError('importCancelled'));
    if (options.signal?.aborted) { reject(new SaveError('importCancelled')); return; }
    options.signal?.addEventListener('abort', () => request.abort(), { once: true });
    request.send(typeof source === 'string' ? null : source);
  });
}
/** Saves the running game to a new slot; returns its ID. */
export const saveNewSlot = async (epoch: string): Promise<string> => (await saveRequest('new', epoch)).id!;
async function saveError(response: Response): Promise<SaveError> {
  const result = await response.json().catch(() => ({}));
  const code = ['invalidSave', 'incompatibleSave', 'savingUnavailable', 'slotLimit', 'saveTooLarge', 'mapTooLarge', 'missingSave', 'staleEpoch', 'outOfMemory'].includes(result.code) ? result.code : result.code === 'worldLoading' ? 'importBusy' : 'saveFailed';
  return new SaveError(code, result.detail);
}
export async function saveRequest(path: string, epoch: string, body?: File): Promise<{ id?: string }> {
  if (body && body.size > maximumBytes) throw new SaveError('saveTooLarge');
  let response: Response;
  try { response = await fetch(`/api/saves/${path}?expectedWorldEpoch=${encodeURIComponent(epoch)}`, {
    method: 'POST', headers: body ? { 'Content-Type': 'application/json' } : undefined, body,
    // A load first saves the running game.
    signal: AbortSignal.timeout(60_000), credentials: 'same-origin',
  }); } catch { throw new SaveError('saveFailed'); }
  if (!response.ok) throw await saveError(response);
  return response.json();
}
/** A stored save as it was written. */
export async function readSlot(id: string): Promise<Blob> {
  const response = await fetch(`/api/saves/${id}/download`, { signal: AbortSignal.timeout(60_000), credentials: 'same-origin' });
  if (!response.ok) throw await saveError(response);
  return response.blob();
}
/** Downloads a stored save, not the running game. */
export async function downloadSave(id: string): Promise<void> {
  const url = URL.createObjectURL(await readSlot(id));
  const link = document.createElement('a'); link.href = url; link.download = `freetrain-online-${id}.json`; link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
export async function listSaveSlots(): Promise<SaveSlot[]> {
  // The server reads a whole save the first time it describes it.
  const response = await fetch('/api/saves', { signal: AbortSignal.timeout(30_000), credentials: 'same-origin' });
  if (!response.ok) throw new SaveError('saveFailed');
  return response.json();
}
export interface SaveStatus { savingAvailable:boolean;loadingAvailable:boolean;startupError:SaveFailure|null;legacyImportBytes:number;maximumSlots:number }
export async function saveStatus():Promise<SaveStatus> {
  const response=await fetch('/api/saves/status',{signal:AbortSignal.timeout(5000),credentials:'same-origin'});
  if(!response.ok)throw new SaveError('saveFailed');
  return response.json();
}
