import { SaveError } from '../src/lib/save-transfer.ts';

type Module = typeof import('../src/lib/legacy-import.ts');
const root = '/api/saves/legacy/jobs', id = '0123456789abcdef0123456789abcdef', key = 'freetrain-online.import';
function assert(value: unknown, message = 'Assertion failed'): asserts value { if (!value) throw new Error(message); }
async function rejects(action: Promise<unknown>, code: string) {
  try { await action; } catch (error) { assert(error instanceof SaveError && error.code === code, `expected ${code}, got ${error}`); return; }
  throw new Error(`Expected ${code}`);
}
const lines = (...values: unknown[]) => new Response(values.map(value => JSON.stringify(value) + '\n').join(''));
const settle = () => new Promise(resolve => setTimeout(resolve, 5));

/** A new page of the same tab: fresh module state, the same sessionStorage. */
let pages = 0;
const page = (): Promise<Module> => import(`../src/lib/legacy-import.ts?page=${++pages}`);

/** Answers each request with the next response scripted for it, and records the requests. */
async function withServer(script: Record<string, (() => Response)[]>, run: (calls: string[]) => Promise<void>, uploadStatus = 200) {
  const original = { fetch: globalThis.fetch, xhr: globalThis.XMLHttpRequest };
  const calls: string[] = [];
  sessionStorage.clear();
  globalThis.fetch = (input, init) => {
    const call = `${init?.method ?? 'GET'} ${String(input).replace(root, '')}`;
    calls.push(call);
    const next = script[call]?.shift();
    if (!next) return Promise.reject(new TypeError(`No answer for ${call}`));
    return Promise.resolve().then(next);
  };
  globalThis.XMLHttpRequest = class {
    upload: { onprogress?: (event: unknown) => void } = {};
    status = uploadStatus; responseText = '{"code":"saveFailed"}';
    onload?: () => void;
    open(method: string, url: string) { calls.push(`${method} ${url.replace(root, '')}`); }
    abort() {}
    send() { this.upload.onprogress?.({ lengthComputable: true, loaded: 1, total: 2 }); queueMicrotask(() => this.onload?.()); }
  } as unknown as typeof XMLHttpRequest;
  try { await run(calls); await settle(); }
  finally { globalThis.fetch = original.fetch; globalThis.XMLHttpRequest = original.xhr; sessionStorage.clear(); }
}
const created = () => Response.json({ jobId: id, upload: { strategy: 'put', url: `${root}/${id}/upload` } }, { status: 201 });
const accepted = () => new Response(null, { status: 202 });
const gone = () => new Response(null, { status: 204 });
const offline = () => { throw new TypeError('offline'); };
const file = () => new File(['UC'], 'city.ftgd');

Deno.test('an import uploads once, follows its progress across a lost connection and stays with the tab', () => withServer({
  'POST ': [created], [`POST /${id}/start`]: [accepted],
  // The first stream ends without an outcome, the second cannot be opened.
  [`GET /${id}/events`]: [() => lines({ progress: { phase: 'read', fraction: 0.1 } }), offline, () => lines({ progress: { phase: 'map', fraction: 0.2 } }, { result: { digest: 'd' } })],
}, async calls => {
  const module = await page(), phases: string[] = [];
  const run = module.startImport(file(), '1', 'en', 1024, { trains: false, objects: true }, 0);
  run.onprogress = progress => phases.push(progress.phase);
  assert((await run.result).digest === 'd');
  assert(phases.join() === 'upload,read,map', phases.join());
  assert(calls.filter(call => call.startsWith('PUT')).length === 1);
  assert(module.pendingImport() && (await page()).pendingImport());
}));

Deno.test('a reloaded page rejoins the job, and confirming ends it', () => withServer({
  [`GET /${id}`]: [() => Response.json({ state: 'running' })],
  [`GET /${id}/events`]: [() => lines({ result: { digest: 'd' } })],
  [`POST /${id}/confirm?progress=1`]: [() => lines({ progress: { phase: 'load', fraction: 0 } }, { result: { text: 'report' } })],
}, async () => {
  sessionStorage.setItem(key, JSON.stringify({ id, name: 'city.ftgd' }));
  const module = await page(), run = module.resumeImport(0);
  assert(run?.name === 'city.ftgd' && module.resumeImport(0) === run);
  assert((await run.result).digest === 'd');
  assert((await module.confirmImport('2', 'd', () => {}, new AbortController().signal)).text === 'report');
  assert(!module.pendingImport() && !sessionStorage.getItem(key));
}));

Deno.test('a page lost during the upload, an expired job and a server failure end the import', async () => {
  for (const [answer, code, reported] of [
    [() => Response.json({ state: 'created' }), 'importInterrupted'],
    [() => Response.json({ code: 'missingJob' }, { status: 404 }), 'importInterrupted'],
    [() => Response.json({ state: 'failed' }), 'importOutOfMemory'],
    [() => Response.json({ state: 'failed' }), 'importObjectLimit', 'worldObjectLimit'],
  ] as const) await withServer({
    [`GET /${id}`]: [answer], [`DELETE /${id}`]: [gone],
    [`GET /${id}/events`]: [() => lines({ error: { code: reported ?? code } })],
  }, async calls => {
    sessionStorage.setItem(key, JSON.stringify({ id, name: 'city.ftgd' }));
    const module = await page();
    await rejects(module.resumeImport(0)!.result, code);
    assert(!module.pendingImport() && module.resumeImport(0) === undefined);
    assert(calls.includes(`DELETE /${id}`));
  });
});

Deno.test('cancelling deletes the job, also while a confirmation still holds it', () => withServer({
  'POST ': [created], [`POST /${id}/start`]: [accepted],
  [`GET /${id}/events`]: [() => new Response(new ReadableStream({ start(stream) { cancelled = () => stream.error(new Error('aborted')); } }))],
  [`DELETE /${id}`]: [() => new Response(null, { status: 409 }), gone],
}, async calls => {
  const module = await page(), run = module.startImport(file(), '1', 'en', 1024, { trains: false, objects: true }, 0);
  while (!cancelled) await settle();
  run.controller.abort(); cancelled();
  await rejects(run.result, 'importCancelled');
  assert(!module.pendingImport());
  await new Promise(resolve => setTimeout(resolve, 350));
  assert(calls.filter(call => call.startsWith('DELETE')).length === 2);
}));
let cancelled: (() => void) | undefined;

Deno.test('a confirmation keeps the job only when it can be tried again', async () => {
  for (const [answer, code, kept] of [
    [offline, 'saveFailed', true],
    [() => Response.json({ code: 'staleEpoch' }, { status: 409 }), 'staleEpoch', true],
    [() => Response.json({ code: 'staleCandidate' }, { status: 409 }), 'importStale', false],
    [() => lines({ error: { code: 'outOfMemory' } }), 'outOfMemory', false],
  ] as const) await withServer({ [`POST /${id}/confirm?progress=1`]: [answer], [`DELETE /${id}`]: [gone] }, async calls => {
    sessionStorage.setItem(key, JSON.stringify({ id, name: 'city.ftgd' }));
    const module = await page();
    await rejects(module.confirmImport('1', 'd', () => {}, new AbortController().signal), code);
    assert(module.pendingImport() === kept && calls.includes(`DELETE /${id}`) === !kept);
  });
});

Deno.test('a file that is too large, a busy server and a failed upload are refused in their own words', async () => {
  await withServer({}, async calls => {
    await rejects((await page()).startImport(file(), '1', 'en', 1, { trains: false, objects: true }).result, 'legacySaveTooLarge');
    assert(calls.length === 0);
  });
  await withServer({ 'POST ': [() => Response.json({ code: 'queueFull', activeJobId: id }, { status: 409 })] }, async () => {
    const module = await page();
    await rejects(module.startImport(file(), '1', 'en', 1024, { trains: false, objects: true }).result, 'importBusy');
    assert(!module.pendingImport());
  });
  await withServer({ 'POST ': [created], [`DELETE /${id}`]: [gone] }, async calls => {
    await rejects((await page()).startImport(file(), '1', 'en', 1024, { trains: false, objects: true }).result, 'importInterrupted');
    assert(calls.includes(`DELETE /${id}`));
  }, 503);
});
