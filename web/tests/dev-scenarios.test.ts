import { cancelDevScenario, DevScenarioError, jobFeedback, readDevScenarios, startDevScenario, type DevScenarioJob } from '../src/lib/dev-scenarios.ts';
function assert(value: unknown, message = 'Assertion failed'): asserts value { if (!value) throw new Error(message); }
const job = (patch: Partial<DevScenarioJob>): DevScenarioJob =>
  ({ state: 'idle', size: null, seed: null, complete: null, cached: false, progress: 0, error: null, elapsedSeconds: 0, ...patch });
async function withFetch(handler: (url: string, init?: RequestInit) => Response | Promise<Response>, test: () => Promise<void>) {
  const original = globalThis.fetch;
  globalThis.fetch = ((input: RequestInfo | URL, init?: RequestInit) => Promise.resolve(handler(String(input), init))) as typeof fetch;
  try { await test(); } finally { globalThis.fetch = original; }
}
async function rejects(action: () => Promise<unknown>, code: string) {
  try { await action(); } catch (error) { assert(error instanceof DevScenarioError && error.code === code, `expected ${code}`); return; }
  throw new Error('Request unexpectedly succeeded');
}

Deno.test('developer scenarios are offered only when the server serves them', async () => {
  await withFetch(() => new Response('', { status: 404 }), async () => { assert(await readDevScenarios() === undefined); });
  await withFetch(() => Response.json({ unexpected: true }), async () => { assert(await readDevScenarios() === undefined); });
  await withFetch(() => { throw new TypeError('offline'); }, async () => { assert(await readDevScenarios() === undefined); });
  await withFetch(() => Response.json({ sizes: ['small', 'medium'], defaultSeed: 3, job: job({}) }), async () => {
    const offer = await readDevScenarios();
    assert(offer?.sizes.join() === 'small,medium' && offer.defaultSeed === 3);
  });
});

Deno.test('build requests carry the choice and epoch, and refusals keep their codes', async () => {
  const seen: string[] = [];
  await withFetch((url, init) => { seen.push(`${init?.method} ${url}`); return Response.json(job({ state: 'building', size: 'medium' }), { status: 202 }); }, async () => {
    assert((await startDevScenario({ size: 'medium', seed: -7, complete: false, epoch: '12' })).state === 'building');
    await cancelDevScenario();
  });
  assert(seen[0] === 'POST /api/dev/scenarios/build?size=medium&seed=-7&complete=false&expectedWorldEpoch=12', seen[0]);
  assert(seen[1] === 'POST /api/dev/scenarios/cancel', seen[1]);
  for (const [status, code, expected] of [[409, 'staleEpoch', 'devScenarioStale'], [409, 'creationBusy', 'devScenarioBusy'], [400, 'invalidInput', 'devScenarioFailed'], [403, undefined, 'devScenarioFailed']] as const)
    await withFetch(() => Response.json(code ? { code } : {}, { status }), () => rejects(() => startDevScenario({ size: 'small', seed: 3, complete: true, epoch: '1' }), expected));
  await withFetch(() => { throw new TypeError('offline'); }, () => rejects(() => cancelDevScenario(), 'devScenarioFailed'));
});

Deno.test('job states map to player feedback', () => {
  assert(jobFeedback(job({})) === 'idle');
  assert(jobFeedback(job({ state: 'building' })) === 'devScenarioBuilding');
  assert(jobFeedback(job({ state: 'loading' })) === 'devScenarioLoading');
  assert(jobFeedback(job({ state: 'completed' })) === 'devScenarioLoaded');
  assert(jobFeedback(job({ state: 'completed', cached: true })) === 'devScenarioLoadedCached');
  assert(jobFeedback(job({ state: 'cancelled' })) === 'devScenarioCancelled');
  assert(jobFeedback(job({ state: 'failed', error: 'staleEpoch' })) === 'devScenarioStale');
  assert(jobFeedback(job({ state: 'failed', error: 'saveFailed' })) === 'devScenarioFailed');
});
