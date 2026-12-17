export type SaveFeedback = 'idle' | 'saving' | 'saved' | 'loaded' | 'invalidSave' | 'incompatibleSave' | 'savingUnavailable' | 'saveTooLarge' | 'missingSave' | 'saveFailed' | 'staleEpoch';
export interface SaveSlot { id: string; exists: boolean; updatedAt?: string | null }
export interface LegacyCount { key: string; count: number }
export interface LegacyAnalysis { digest: string; epoch: number; kept: LegacyCount[]; removed: LegacyCount[]; text: string }
export class SaveError extends Error { constructor(readonly code: SaveFeedback) { super(code); } }
export async function legacyRequest(action: 'analyse'|'confirm', file: File, epoch: string, locale: string, digest?: string): Promise<LegacyAnalysis> {
  if (file.size > 64 * 1024 * 1024) throw new SaveError('saveTooLarge');
  const query = new URLSearchParams({ expectedWorldEpoch: epoch, fileName: file.name, locale });
  if (digest) query.set('digest', digest);
  let response: Response;
  try { response = await fetch(`/api/saves/legacy/${action}?${query}`, { method: 'POST', body: file, credentials: 'same-origin' }); }
  catch { throw new SaveError('saveFailed'); }
  if (!response.ok) {
    const result = await response.json().catch(() => ({}));
    throw new SaveError(result.code === 'staleEpoch' ? 'staleEpoch' : result.code === 'invalidSave' ? 'invalidSave' : 'saveFailed');
  }
  return response.json();
}
export async function saveRequest(path: string, epoch: string, body?: File): Promise<void> {
  if (body && body.size > 256 * 1024 * 1024) throw new SaveError('saveTooLarge');
  let response: Response;
  try { response = await fetch(`/api/saves/${path}?expectedWorldEpoch=${encodeURIComponent(epoch)}`, {
    method: 'POST', headers: body ? { 'Content-Type': 'application/json' } : undefined, body,
    signal: AbortSignal.timeout(15000), credentials: 'same-origin',
  }); } catch { throw new SaveError('saveFailed'); }
  if (!response.ok) {
    const result = await response.json().catch(() => ({}));
    const code = ['invalidSave', 'incompatibleSave', 'savingUnavailable', 'saveTooLarge', 'missingSave', 'staleEpoch'].includes(result.code) ? result.code : 'saveFailed';
    throw new SaveError(code);
  }
}
export async function downloadSave(): Promise<void> {
  const response = await fetch('/api/saves/download', { signal: AbortSignal.timeout(15000), credentials: 'same-origin' });
  if (!response.ok) {
    const result=await response.json().catch(()=>({}));
    throw new SaveError(result.code==='savingUnavailable'?'savingUnavailable':'saveFailed');
  }
  const url = URL.createObjectURL(await response.blob());
  const link = document.createElement('a'); link.href = url; link.download = 'freetrain-online-save.json'; link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
export async function listSaveSlots(): Promise<SaveSlot[]> {
  const response = await fetch('/api/saves', { signal: AbortSignal.timeout(5000), credentials: 'same-origin' });
  if (!response.ok) throw new SaveError('saveFailed');
  return response.json();
}
export interface SaveStatus { savingAvailable:boolean;loadingAvailable:boolean;startupError:SaveFeedback|null }
export async function saveStatus():Promise<SaveStatus> {
  const response=await fetch('/api/saves/status',{signal:AbortSignal.timeout(5000),credentials:'same-origin'});
  if(!response.ok)throw new SaveError('saveFailed');
  return response.json();
}
