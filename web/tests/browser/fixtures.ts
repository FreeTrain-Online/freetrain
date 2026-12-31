import { test as base } from '@playwright/test';
import { spawn, type ChildProcess } from 'node:child_process';
import { appendFileSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { writeTimings } from './run-timings.ts';
import { BrowserDiagnostics } from './diagnostics.ts';
import { SessionFixture } from './session.ts';
import { attachProcessEvidence, ProcessEvidence, processEvidenceDirectory, processLogOffsets } from './process-evidence.ts';
import { clearCompletedTraceScratch } from './trace-storage.ts';

export * from '@playwright/test';

type WorldServer = { pid?: () => number | undefined; baseURL?: string; restart?: () => Promise<void>; crash?: () => Promise<void>; reset?: () => Promise<void> };
const managedProjects = ['canonical', 'startup'];

async function freePort(): Promise<number> {
  const server = createServer();
  await new Promise<void>((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', resolve);
  });
  const address = server.address();
  if (!address || typeof address === 'string') throw new Error('No local test port');
  await new Promise<void>((resolve, reject) => server.close(error => error ? reject(error) : resolve()));
  return address.port;
}

async function running(evidence: ProcessEvidence, label: string, command: string, args: string[], env: NodeJS.ProcessEnv, url: string, cwd = process.cwd()) {
  const logs = evidence.start(label, command);
  const child = spawn(command, args, { cwd, env, stdio: ['ignore', 'pipe', 'pipe'] });
  let output = '', error: Error | undefined;
  child.on('error', value => { error = value; });
  const capture = (bytes: Buffer) => { output = (output + bytes.toString()).slice(-8000); };
  child.stdout!.on('data', bytes => { capture(bytes); appendFileSync(logs.stdout, bytes); });
  child.stderr!.on('data', bytes => { capture(bytes); appendFileSync(logs.stderr, bytes); });
  child.on('exit', (code, signal) => logs.event('exit', { code, signal }));
  try {
    const deadline = Date.now() + 60_000;
    while (Date.now() < deadline) {
      if (error) throw error;
      if (child.exitCode !== null || child.signalCode !== null) throw new Error(`Test server exited (${child.signalCode ?? child.exitCode}): ${output}\nLogs: ${logs.stdout}, ${logs.stderr}`);
      try { if ((await fetch(url, { signal: AbortSignal.timeout(1000) })).ok) { logs.event('ready', { pid: child.pid, url }); return child; } } catch { /* Starting. */ }
      await new Promise(resolve => setTimeout(resolve, 50));
    }
    throw new Error(`Test server did not become ready at ${url}: ${output}`);
  } catch (error) {
    logs.event('startup-failed', { error: String(error) });
    await stop(child);
    throw new Error(`${String(error)}\nProcess evidence: ${logs.stdout}, ${logs.stderr}`, { cause: error });
  }
}

async function stop(child: ChildProcess) {
  if (child.exitCode !== null || child.signalCode !== null || !child.pid) return;
  const exited = new Promise<void>(resolve => child.once('exit', () => resolve()));
  child.kill('SIGTERM');
  const force = setTimeout(() => child.kill('SIGKILL'), 5000);
  try { await exited; } finally { clearTimeout(force); }
}

// P9-07: the minimap overlays the map's lower right corner, where earlier specs click map points.
// Every context starts with the local Show minimap switch off unless a spec opts in with
// test.use({ minimap: true }); a value the page stores itself (or a test writes) is kept.
const hideMinimap = `(() => { try { if (localStorage.getItem('freetrain-online.minimap.v1') === null) localStorage.setItem('freetrain-online.minimap.v1', '{"visible":false}'); } catch { /* opaque origin */ } })()`;
// P9-08: the news ticker floats left of the map controls in the same corner, so contexts likewise start
// with Show news ticker off unless a spec opts in with test.use({ newsTicker: true }). The other message
// preferences keep their defaults.
const hideNewsTicker = `(() => { try { if (localStorage.getItem('freetrain-online.messages.v1') === null) localStorage.setItem('freetrain-online.messages.v1', '{"ticker":false}'); } catch { /* opaque origin */ } })()`;
// P9-09: sound effects default on and start at the first real click, so every context starts with the
// switch off unless a spec opts in with test.use({ soundEffects: true }); audio specs may also switch it on.
// Typed X/Y fields and the Pick/Preview buttons in the construction dialogs are developer aids
// (src/lib/dev-mode.ts); specs place by coordinates, so every context starts with them shown unless a spec sets test.use({ coordinateFields: false }).
const showCoordinateFields = `(() => { try { if (localStorage.getItem('freetrain-online.dev.v1') === null) localStorage.setItem('freetrain-online.dev.v1', '{"coordinateFields":true}'); } catch { /* opaque origin */ } })()`;
const muteEffects = `(() => { try { if (localStorage.getItem('freetrain-online.sound.v1') === null) localStorage.setItem('freetrain-online.sound.v1', '{"effects":false}'); } catch { /* opaque origin */ } })()`;
// Music defaults to Ambient and likewise starts at the first real click, so every context starts with None
// unless a spec opts in with test.use({ music: true }).
const muteMusic = `(() => { try { if (localStorage.getItem('freetrain-online.music.v1') === null) localStorage.setItem('freetrain-online.music.v1', '{"mode":"none"}'); } catch { /* opaque origin */ } })()`;

// Test browsers have no GPU, and the map does not use WebGL2 on the CPU, which is slow. Contexts go without it and
// show the map on Canvas 2D, whose pixels specs can also read. For test.use({ renderer: 'webgl2' }) the name of the
// software renderer is hidden, so that the map uses it.
const withoutWebGL2 = `(() => { const original = HTMLCanvasElement.prototype.getContext; HTMLCanvasElement.prototype.getContext = function (type, ...rest) { return type === 'webgl2' ? null : original.call(this, type, ...rest); }; })()`;
const withSoftwareWebGL2 = `(() => { const original = WebGL2RenderingContext.prototype.getExtension; WebGL2RenderingContext.prototype.getExtension = function (name) { return name === 'WEBGL_debug_renderer_info' ? null : original.call(this, name); }; })()`;

export const test = base.extend<{ resetWorld: void; diagnostics: BrowserDiagnostics | undefined; processEvidence: void; sessions: SessionFixture; minimap: boolean; minimapDefault: void; newsTicker: boolean; soundEffects: boolean; music: boolean; coordinateFields: boolean; renderer: 'webgl2' | 'canvas2d' }, { worldServer: WorldServer }>({
  sessions: async ({}, use, testInfo) => { await use(new SessionFixture(testInfo)); },
  diagnostics: [async ({ browser }, use, testInfo) => {
    clearCompletedTraceScratch(browser, testInfo);
    const diagnostics = new BrowserDiagnostics(testInfo);
    diagnostics.install(browser);
    try { await use(diagnostics); } finally { await diagnostics.finish(); }
  }, { auto: true }],
  minimap: [false, { option: true }],
  newsTicker: [false, { option: true }],
  soundEffects: [false, { option: true }],
  music: [false, { option: true }],
  coordinateFields: [true, { option: true }],
  renderer: ['canvas2d', { option: true }],
  minimapDefault: [async ({ browser, minimap, newsTicker, soundEffects, music, coordinateFields, renderer, diagnostics: _diagnostics }, use) => {
    const original = browser.newContext;
    browser.newContext = async options => { const context = await original.call(browser, options); if (!minimap) await context.addInitScript(hideMinimap); if (!newsTicker) await context.addInitScript(hideNewsTicker); if (!soundEffects) await context.addInitScript(muteEffects); if (!music) await context.addInitScript(muteMusic); if (coordinateFields) await context.addInitScript(showCoordinateFields); await context.addInitScript(renderer === 'webgl2' ? withSoftwareWebGL2 : withoutWebGL2); return context; };
    try { await use(); } finally { browser.newContext = original; }
  }, { auto: true }],
  processEvidence: [async ({}, use, testInfo) => {
    const directory = processEvidenceDirectory(testInfo.workerIndex);
    const offsets = processLogOffsets(directory);
    const configurationDirectory = resolve(process.env.FREETRAIN_BROWSER_ARTIFACT_ROOT!, 'processes', 'configuration');
    const configurationOffsets = processLogOffsets(configurationDirectory);
    try { await use(); } finally {
      try { await attachProcessEvidence(testInfo, directory, offsets);
        if (existsSync(configurationDirectory))
          await attachProcessEvidence(testInfo, configurationDirectory, configurationOffsets, 'configuration-processes'); }
      catch (error) { testInfo.annotations.push({ type: 'diagnostic-capture-error', description: String(error) }); }
    }
  }, { auto: true }],
  worldServer: [async ({}, use, workerInfo) => {
    const project = workerInfo.project.name;
    // Dedicated optional-content/capacity configurations continue to own servers.
    if (!managedProjects.includes(project)) {
      await use({}); return;
    }
    const configuration = process.env.FREETRAIN_ONLINE_TEST_SERVER_CONFIGURATION ?? 'Release';
    if (!['Debug', 'Release'].includes(configuration)) throw new Error('Invalid test server configuration');
    const offset = workerInfo.parallelIndex * 4 + 1;
    const port = process.env.FREETRAIN_ONLINE_TEST_SERVER_PORT
      ? Number(process.env.FREETRAIN_ONLINE_TEST_SERVER_PORT) + offset : await freePort();
    const webPort = process.env.FREETRAIN_ONLINE_TEST_WEB_PORT
      ? Number(process.env.FREETRAIN_ONLINE_TEST_WEB_PORT) + offset : await freePort();
    const apiURL = `http://127.0.0.1:${port}`, baseURL = `http://127.0.0.1:${webPort}`;
    const directory = mkdtempSync(join(tmpdir(), 'freetrain-browser-worker-'));
    const evidence = new ProcessEvidence(processEvidenceDirectory(workerInfo.workerIndex));
    const children: ChildProcess[] = [];
    const started = performance.now();
    let backendMs = 0, previewMs = 0;
    try {
      // Restore a real, small canonical save before startup. Creation APIs require
      // a connected peer; checkpoint restoration also avoids generating a large
      // world that these tests immediately replace. Startup has no checkpoint.
      const baseline = project === 'canonical'
        ? readFileSync('../protocol/saves/terrain-v16.json') : undefined;
      if (baseline) writeFileSync(join(directory, 'checkpoint.json'), baseline);
      const backendArgs = [
        resolve(`../src/FreeTrain.Online.Server/bin/${configuration}/net10.0/FreeTrain.Online.Server.dll`),
        '--urls', apiURL,
      ];
      const backendEnv = { ...process.env, FreeTrainOnline__Saves__Directory: directory,
        FreeTrainOnline__Participants__1__Id: 'builder',
        FreeTrainOnline__Participants__1__Role: 'operator',
        FreeTrainOnline__Participants__1__Secret: 'operator-test',
        FreeTrainOnline__Participants__0__Id: 'viewer',
        FreeTrainOnline__Participants__0__Role: 'observer',
        FreeTrainOnline__Participants__0__Secret: 'observer-test',
        FreeTrainOnline__Participants__2__Id: 'mayor',
        FreeTrainOnline__Participants__2__Role: 'owner',
        FreeTrainOnline__Participants__2__Secret: 'owner-test',
      };
      // Reuse the exact web/restart assertions against a portable Linux runtime.
      // Mount current managed output read-only; each worker still owns its saves.
      const containerImage = process.env.FREETRAIN_ONLINE_TEST_CONTAINER_IMAGE;
      const startBackend = () => containerImage ? running(evidence, 'backend', 'docker', [
        'run', '--rm', '--init', '--ulimit', 'core=0', '-p', `127.0.0.1:${port}:8080`,
        '-e', 'FreeTrainOnline__OperatorSecret=fleet-container-test',
        '--mount', `type=bind,source=${resolve('..')},target=${resolve('..')},readonly`,
        '--mount', `type=bind,source=${directory},target=/data/saves`,
        '--workdir', resolve('../src/FreeTrain.Online.Server'),
        ...Object.entries(backendEnv).filter(([key]) => key.startsWith('FreeTrainOnline__'))
          .flatMap(([key,value]) => ['-e', `${key}=${key === 'FreeTrainOnline__Saves__Directory' ? '/data/saves' : value}`]),
        '--entrypoint', 'dotnet', containerImage, backendArgs[0],
        '--urls', 'http://0.0.0.0:8080',
      ], process.env, `${apiURL}/health`) : running(evidence, 'backend', 'dotnet', backendArgs, backendEnv,
        `${apiURL}/health`, resolve('../src/FreeTrain.Online.Server'));
      const backendStarted = performance.now();
      children.push(await startBackend());
      backendMs = performance.now() - backendStarted;
      const previewStarted = performance.now();
      children.push(await running(evidence, 'preview', 'deno', ['run', '-A', 'npm:vite@8.3.8', ...(process.env.FREETRAIN_ONLINE_TEST_DEV_CLIENT==='1'?[]:['preview']), '--host', '127.0.0.1',
        '--port', String(webPort), '--strictPort'], { ...process.env, FREETRAIN_ONLINE_API_TARGET: apiURL }, baseURL));
      previewMs = performance.now() - previewStarted;
      writeTimings(`worker-${workerInfo.workerIndex}`, { project, backendMs, previewMs,
        startupMs: performance.now() - started });
      let first = true;
      await use({ baseURL, pid: () => children[0].pid, restart: async () => {
        await stop(children[0]);
        children[0] = await startBackend();
      }, crash: async () => {
        // No shutdown checkpoint: recovery uses the last checkpoint on disk.
        const child = children[0];
        if (child.exitCode === null && child.signalCode === null) {
          const exited = new Promise<void>(resolve => child.once('exit', () => resolve()));
          child.kill('SIGKILL'); await exited;
        }
        children[0] = await startBackend();
      }, reset: async () => {
        if (first) { first = false; return; }
        // Also isolate access throttles, credentials, receipts and save slots.
        // A world upload alone leaves those server-wide states behind.
        await stop(children[0]);
        // Keep the bind-mount root stable across Docker Desktop restarts.
        for (const name of readdirSync(directory)) rmSync(join(directory,name), { recursive: true, force: true });
        if (baseline) writeFileSync(join(directory, 'checkpoint.json'), baseline);
        children[0] = await startBackend();
      } });
    } finally {
      try { for (const child of children.reverse()) await stop(child); }
      finally { rmSync(directory, { recursive: true, force: true }); }
    }
  }, { scope: 'worker', timeout: 120_000 }],
  baseURL: async ({ worldServer }, use, testInfo) => {
    await use(worldServer.baseURL ?? testInfo.project.use.baseURL);
  },
  resetWorld: [async ({ diagnostics, processEvidence, worldServer }, use) => {
    diagnostics?.record('world-reset');
    await worldServer.reset?.();
    await use();
  }, { auto: true }],
});

/** Full language/direction lifecycle matrices remain in comprehensive validation. */
export const extended = () => test.info().config.metadata.extended === true;
