// Developer scenarios (server: FreeTrainOnline:DevScenarios:Enabled). The server
// builds a capacity test city in the background and loads it like an uploaded
// save; the new world then arrives over the session like any other load.
export type DevScenarioState = 'idle' | 'building' | 'loading' | 'completed' | 'failed' | 'cancelled';
export interface DevScenarioJob {
  state: DevScenarioState; size: string | null; seed: number | null; complete: boolean | null; cached: boolean;
  progress: number; error: string | null; elapsedSeconds: number;
}
export interface DevScenarioOffer { sizes: string[]; defaultSeed: number; job: DevScenarioJob }
export type DevScenarioFeedback = 'idle' | 'devScenarioBuilding' | 'devScenarioLoading' | 'devScenarioLoaded' | 'devScenarioLoadedCached'
  | 'devScenarioCancelled' | 'devScenarioStale' | 'devScenarioBusy' | 'devScenarioFailed';
export class DevScenarioError extends Error {
  constructor(readonly code: 'devScenarioStale' | 'devScenarioBusy' | 'devScenarioFailed') { super(code); }
}

export const activeJob = (job: DevScenarioJob) => job.state === 'building' || job.state === 'loading';

// Undefined when the server does not offer developer scenarios (the endpoint is
// absent unless enabled) or cannot be read.
export async function readDevScenarios(signal?: AbortSignal): Promise<DevScenarioOffer | undefined> {
  try {
    const response = await fetch('/api/dev/scenarios', { credentials: 'same-origin', signal: signal ?? AbortSignal.timeout(5000) });
    if (!response.ok) return undefined;
    const offer = await response.json();
    return Array.isArray(offer?.sizes) && offer.job ? offer : undefined;
  } catch { return undefined; }
}

async function post(path: string): Promise<DevScenarioJob> {
  let response: Response;
  try { response = await fetch(path, { method: 'POST', credentials: 'same-origin', signal: AbortSignal.timeout(15000) }); }
  catch { throw new DevScenarioError('devScenarioFailed'); }
  if (!response.ok) {
    const result = await response.json().catch(() => ({}));
    throw new DevScenarioError(result.code === 'staleEpoch' ? 'devScenarioStale' : result.code === 'creationBusy' ? 'devScenarioBusy' : 'devScenarioFailed');
  }
  return response.json();
}

export function startDevScenario(request: { size: string; seed: number; complete: boolean; epoch: string }): Promise<DevScenarioJob> {
  const query = new URLSearchParams({ size: request.size, seed: String(request.seed), complete: String(request.complete), expectedWorldEpoch: request.epoch });
  return post('/api/dev/scenarios/build?' + query);
}

export const cancelDevScenario = (): Promise<DevScenarioJob> => post('/api/dev/scenarios/cancel');

export function jobFeedback(job: DevScenarioJob): DevScenarioFeedback {
  switch (job.state) {
    case 'building': return 'devScenarioBuilding';
    case 'loading': return 'devScenarioLoading';
    case 'completed': return job.cached ? 'devScenarioLoadedCached' : 'devScenarioLoaded';
    case 'cancelled': return 'devScenarioCancelled';
    case 'failed': return job.error === 'staleEpoch' ? 'devScenarioStale' : 'devScenarioFailed';
    default: return 'idle';
  }
}
