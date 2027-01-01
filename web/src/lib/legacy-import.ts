import { readLines, SaveError, type ImportProgress, type LegacyAnalysis, type SaveFailure } from './save-transfer.ts';

// A legacy import is a job on the server (doc/developer/save-content-compatibility.md, Staged imports): the file is
// sent once, converted there, and confirmed by loading the result. The conversion outlives this page, so
// the tab remembers the job and rejoins it after a reload or a lost connection.

const root = '/api/saves/legacy/jobs';
const storageKey = 'freetrain-online.import';
interface StoredJob { id: string; name: string }

const codes: Record<string, SaveFailure> = {
  staleEpoch: 'staleEpoch', invalidSave: 'invalidSave', mapTooLarge: 'mapTooLarge', worldObjectLimit: 'importObjectLimit', saveTooLarge: 'legacySaveTooLarge', saveArchive: 'saveArchive',
  staleCandidate: 'importStale', importOutOfMemory: 'importOutOfMemory', importFailed: 'importFailed', outOfMemory: 'outOfMemory',
  // Nobody here cancelled: the server restarted, the job expired, or another Owner removed it.
  missingJob: 'importInterrupted', cancelled: 'importInterrupted',
};
function failure(error: { code?: unknown; detail?: unknown; activeJobId?: unknown }): SaveError {
  if (error.code === 'worldLoading' || error.code === 'queueFull' && error.activeJobId) return new SaveError('importBusy');
  return new SaveError(codes[String(error.code)] ?? 'saveFailed', error.detail);
}

let current: StoredJob | undefined;
function stored(): StoredJob | undefined {
  if (current) return current;
  try {
    const job = JSON.parse(sessionStorage.getItem(storageKey) ?? 'null');
    return typeof job?.id === 'string' && /^[0-9a-f]{32}$/.test(job.id) ? { id: job.id, name: String(job.name) } : undefined;
  } catch { return undefined; }
}
function remember(job: StoredJob | undefined) {
  current = job;
  try { if (job) sessionStorage.setItem(storageKey, JSON.stringify(job)); else sessionStorage.removeItem(storageKey); }
  catch { /* Without storage only the return after a reload is lost. */ }
}

async function call(method: string, path: string, body?: unknown, signal?: AbortSignal): Promise<Response> {
  let response: Response;
  try {
    response = await fetch(root + path, { method, signal, credentials: 'same-origin',
      headers: body ? { 'Content-Type': 'application/json' } : undefined, body: body ? JSON.stringify(body) : undefined });
  } catch { throw new SaveError(signal?.aborted ? 'importCancelled' : 'saveFailed'); }
  if (!response.ok) throw failure(await response.json().catch(() => ({})));
  return response;
}
async function discard(id: string) {
  // A confirmation that was just cancelled may still hold the job for a moment.
  for (let attempt = 0; attempt < 5; attempt++) {
    const response = await fetch(`${root}/${id}`, { method: 'DELETE', credentials: 'same-origin' }).catch(() => undefined);
    if (response?.status !== 409) return; // An unreachable server deletes the job by itself within a day.
    await new Promise(resolve => setTimeout(resolve, 300));
  }
}

/** The last line of a progress stream; earlier ones go to `onprogress`. */
async function follow<T>(response: Response, onprogress: (progress: ImportProgress) => void, signal: AbortSignal): Promise<T> {
  try {
    for await (const line of readLines(response)) {
      if (line.progress) onprogress(line.progress as ImportProgress);
      else if (line.result) return line.result as T;
      else if (line.error) throw failure(line.error as { code?: unknown });
    }
  } catch (error) {
    if (error instanceof SaveError) throw error;
  }
  throw new SaveError(signal.aborted ? 'importCancelled' : 'saveFailed');
}

function upload(url: string, file: File, onprogress: (progress: ImportProgress) => void, signal: AbortSignal): Promise<void> {
  // fetch cannot report how much of a request body was sent.
  return new Promise((resolve, reject) => {
    const request = new XMLHttpRequest();
    request.open('PUT', url);
    request.withCredentials = true;
    request.upload.onprogress = event => { if (event.lengthComputable) onprogress({ phase: 'upload', fraction: event.loaded / event.total }); };
    request.onload = () => {
      if (request.status === 200) { resolve(); return; }
      let error = {};
      try { error = JSON.parse(request.responseText); } catch { /* no body */ }
      reject(failure(error));
    };
    request.onerror = () => reject(new SaveError('saveFailed'));
    request.onabort = () => reject(new SaveError('importCancelled'));
    if (signal.aborted) { reject(new SaveError('importCancelled')); return; }
    signal.addEventListener('abort', () => request.abort(), { once: true });
    request.send(file);
  });
}

/** Waits for the outcome, reconnecting while the server is briefly unreachable. */
async function watch(id: string, onprogress: (progress: ImportProgress) => void, signal: AbortSignal, retryDelay: number): Promise<LegacyAnalysis> {
  for (let failures = 0; ;) {
    try {
      return await follow<LegacyAnalysis>(await call('GET', `/${id}/events`, undefined, signal), progress => { failures = 0; onprogress(progress); }, signal);
    } catch (error) {
      if (!(error instanceof SaveError) || error.code !== 'saveFailed' || ++failures > 20) throw error;
      await new Promise(resolve => setTimeout(resolve, retryDelay));
    }
  }
}

/** The import this tab is working on. It belongs to the page, not to the panel that shows it. */
export class RunningImport {
  readonly controller = new AbortController();
  readonly result: Promise<LegacyAnalysis>;
  progress: ImportProgress | undefined;
  onprogress: ((progress: ImportProgress) => void) | undefined;
  #id: string | undefined;
  constructor(readonly name: string, work: (report: (progress: ImportProgress) => void, own: (id: string) => void, signal: AbortSignal) => Promise<LegacyAnalysis>) {
    this.result = this.#run(work);
  }
  async #run(work: ConstructorParameters<typeof RunningImport>[1]) {
    await Promise.resolve(); // `running` is assigned before any work can end.
    try {
      return await work(progress => { this.progress = progress; this.onprogress?.(progress); }, id => { this.#id = id; }, this.controller.signal);
    } catch (error) {
      const reason = error instanceof SaveError ? error : new SaveError('saveFailed');
      // After a lost connection the job may still finish, so the tab keeps it.
      if (this.#id && reason.code !== 'saveFailed') { remember(undefined); void discard(this.#id); }
      throw reason;
    } finally { if (running === this) running = undefined; }
  }
}
let running: RunningImport | undefined;

/** Missing content the server may replace with something similar instead of removing it. */
export interface Substitute { trains: boolean; objects: boolean }

export function startImport(file: File, epoch: string, locale: string, maximumBytes: number, substitute: Substitute, retryDelay = 1500): RunningImport {
  return running = new RunningImport(file.name, async (report, own, signal) => {
    if (file.size > maximumBytes) throw new SaveError('legacySaveTooLarge');
    const job = await (await call('POST', '', { fileName: file.name, sizeBytes: file.size, locale, expectedWorldEpoch: epoch,
      substituteTrains: substitute.trains, substituteObjects: substitute.objects }, signal)).json();
    own(job.jobId); remember({ id: job.jobId, name: file.name });
    try { await upload(job.upload.url, file, report, signal); }
    // Without the whole file the job is of no use, whatever stopped it.
    catch (error) { throw error instanceof SaveError && error.code === 'saveFailed' ? new SaveError('importInterrupted') : error; }
    await call('POST', `/${job.jobId}/start`, undefined, signal);
    return watch(job.jobId, report, signal, retryDelay);
  });
}

export const pendingImport = (): boolean => !!running || !!stored();

/** Rejoins the import of this tab, if there is one. */
export function resumeImport(retryDelay = 1500): RunningImport | undefined {
  const job = stored();
  if (running || !job) return running;
  return running = new RunningImport(job.name, async (report, own, signal) => {
    own(job.id);
    const { state } = await (await call('GET', `/${job.id}`, undefined, signal)).json();
    if (state === 'created') throw new SaveError('importInterrupted'); // The page went away during the upload.
    if (state === 'uploaded') await call('POST', `/${job.id}/start`, undefined, signal);
    return watch(job.id, report, signal, retryDelay);
  });
}

/** Loads the converted game. A refused or cancelled import is gone; it can be tried again after a lost connection,
 * or when another world replaced the one the player agreed to give up. */
export async function confirmImport(epoch: string, digest: string, onprogress: (progress: ImportProgress) => void, signal: AbortSignal): Promise<{ text: string }> {
  const job = stored();
  if (!job) throw new SaveError('importInterrupted');
  // The new world can reach this page before the answer does. Nothing must offer the import again by then.
  remember(undefined);
  try {
    return await follow<{ text: string }>(await call('POST', `/${job.id}/confirm?progress=1`, { expectedWorldEpoch: epoch, digest }, signal), onprogress, signal);
  } catch (error) {
    if (error instanceof SaveError && error.code !== 'saveFailed' && error.code !== 'staleEpoch') void discard(job.id); else remember(job);
    throw error;
  }
}
/** Ends whatever import stopped the game, also one another page or Owner started. */
export async function cancelActiveImport(): Promise<void> {
  await fetch(`${root}/active`, { method: 'DELETE', credentials: 'same-origin' }).catch(() => undefined);
}
/** Declines a converted import. */
export function discardImport(): void {
  const job = stored();
  remember(undefined);
  if (job) void discard(job.id);
}
