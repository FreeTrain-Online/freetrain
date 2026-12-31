/// <reference lib="dom" />
// Run from web/ against the Release server and production web/dist. See doc/developer/web-map-rendering.md.
import { chromium, type Browser, type Page } from '@playwright/test';
import { resolve } from 'node:path';
import { mapViewOptionsKey } from '../src/lib/map-view-options.ts';
import type { TestObservationWindow } from '../src/lib/test-observation.ts';

const size = Deno.env.get('SCENARIO') ?? 'small';
const complete = Deno.env.get('COMPLETE') === 'true';
const channel = Deno.env.get('CHANNEL') ?? 'chrome';
const dpr = Number(Deno.env.get('DPR') ?? 2);
const sampleMs = Number(Deno.env.get('SAMPLE_MS') ?? 8000);
const zooms = (Deno.env.get('ZOOMS') ?? '1.5').split(',').map(Number);
const viewport = { width: 1600, height: 1000 };
if (!['small', 'medium'].includes(size) || !Number.isFinite(sampleMs) || sampleMs < 2000 ||
    !Number.isFinite(dpr) || dpr <= 0 || zooms.some(z => z < .5 || z > 4 || !Number.isInteger(4*z))) {
  throw new Error('Invalid SCENARIO, SAMPLE_MS, DPR or ZOOMS');
}

async function census(page: Page) {
  return await page.evaluate(() => {
    const read = (window as TestObservationWindow).__freetrainAppliedSession!().state!;
    const { city, fleet } = read.mixed!;
    return { tick: read.tick, paused: read.paused, rate: read.playbackRate, trains: fleet!.trains.length,
      structures: city!.structures.length, sites: city!.structures.filter(s => s.construction.length).length };
  });
}

// Observe the same animation timestamps as FrameMeter. A publication may delay
// the callback that first sees it or the following frame (async scene prep).
async function sample(page: Page) {
  return await page.evaluate(async ms => {
    const applied = (window as TestObservationWindow).__freetrainAppliedSession!;
    const canvas = document.querySelector<HTMLCanvasElement>('canvas[data-scene="live"]')!;
    const meter = document.querySelector('[data-testid="frame-meter"]')!;
    const windows: string[] = [];
    const meterObserver = new MutationObserver(() => windows.push(meter.textContent!));
    meterObserver.observe(meter, { characterData: true, subtree: true, childList: true });
    const paints: { at: number; ms: number; cars: number; ops: number; update: string }[] = [];
    const observer = new MutationObserver(() => {
      const d = canvas.dataset;
      paints.push({ at: performance.now(), ms: Number(d.paintMs), cars: Number(d.movingCars),
        ops: Number(d.motionOperations), update: d.terrainUpdate + '/' + d.refinement });
    });
    observer.observe(canvas, { attributes: true, attributeFilter: ['data-paint-ms'] });
    const frames: { at: number; revision: string; presented?: string }[] = [];
    await new Promise<void>(resolve => {
      function frame(at: number) {
        frames.push({ at, revision: applied().state!.revision, presented: canvas.dataset.renderRevision });
        if (at - frames[0].at < ms) requestAnimationFrame(frame);
        else resolve();
      }
      requestAnimationFrame(frame);
    });
    observer.disconnect();
    meterObserver.disconnect();
    // The first window includes warm-up time.
    return { frames, paints, windows: windows.slice(1) };
  }, sampleMs);
}

function stats(values: number[]) {
  if (!values.length) return null;
  const sorted = values.toSorted((a, b) => a - b);
  const q = (p: number) => +sorted[Math.ceil(p * sorted.length) - 1].toFixed(2);
  return { n: values.length, mean: +(values.reduce((a,b) => a+b, 0)/values.length).toFixed(2),
    p50: q(.5), p95: q(.95), max: q(1) };
}
function summarize({ frames, paints }: Awaited<ReturnType<typeof sample>>) {
  const changes = frames.map((f,i) => i > 0 && f.revision !== frames[i-1].revision);
  const times = frames.filter((_,i) => changes[i]).map(f => f.at);
  if (times.length < 2 || !paints.length) throw new Error('Expected live publications and map repaints');
  const gaps = frames.slice(1).map((f,i) => f.at - frames[i].at);
  // Gap i ends at frame i+1. Keep the two sides separate to show where work lands.
  const incoming = gaps.filter((_,i) => changes[i+1]);
  const following = gaps.filter((_,i) => changes[i]);
  const other = gaps.filter((_,i) => !changes[i+1] && !changes[i]);
  const updates: Record<string, number> = {};
  for (const { update } of paints) updates[update] = (updates[update] ?? 0) + 1;
  return { fps: +(paints.length*1000/(frames.at(-1)!.at-frames[0].at)).toFixed(1),
    paintMs: stats(paints.map(p => p.ms)), movingCars: stats(paints.map(p => p.cars)), updates,
    publicationIntervalMs: stats(times.slice(1).map((t,i) => t-times[i])),
    intoRevisionMs: stats(incoming), afterRevisionMs: stats(following), otherGapMs: stats(other),
    longestFrameMs: stats(gaps)!.max };
}

const root = resolve('..');
const output = resolve(root, 'tmp', 'profile-zoom', size + (complete ? '-complete' : '-unfinished'),
  new Date().toISOString().replaceAll(':', '-'));
await Deno.mkdir(output, { recursive: true });
const listener = Deno.listen({ hostname: '127.0.0.1', port: 0 });
const url = 'http://127.0.0.1:' + listener.addr.port;
listener.close();
const saves = await Deno.makeTempDir({ prefix: 'profile-zoom-' });
const server = new Deno.Command('dotnet', {
  args: ['src/FreeTrain.Online.Server/bin/Release/net10.0/FreeTrain.Online.Server.dll', '--urls', url, '--webroot', resolve('dist')],
  cwd: root, stdout: 'null', stderr: 'inherit',
  env: { FreeTrainOnline__Saves__Directory: saves, FreeTrainOnline__OperatorSecret: '', FreeTrainOnline__TrustedProxy: '',
    FreeTrainOnline__StartupWorld__Scenario: size, FreeTrainOnline__StartupWorld__Seed: '3',
    FreeTrainOnline__StartupWorld__ScenarioComplete: String(complete) },
}).spawn();
let browser: Browser | undefined;
try {
  browser = await chromium.launch({ channel });
  const { gpu } = await (await browser.newBrowserCDPSession()).send('SystemInfo.getInfo');
  const config = { size, complete, channel, browser: browser.version(), renderer: gpu.auxAttributes?.glRenderer,
    canvas: gpu.featureStatus?.['2d_canvas'], dpr, viewport, sampleMs };
  console.log(config);
  const page = await browser.newPage({ viewport, deviceScaleFactor: dpr, locale: 'en-US' });
  const errors: string[] = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.addInitScript(key => {
    (window as TestObservationWindow).__freetrainObserveApplied = true;
    localStorage.setItem(key, JSON.stringify({ frameRate: true }));
  }, mapViewOptionsKey);
  let exited = false;
  server.status.then(() => exited = true);
  const deadline = Date.now() + 600000;
  while (true) {
    if (exited || Date.now() > deadline) throw new Error('Release server unavailable');
    const health = await page.request.get(url + '/health', { timeout: 5000 }).catch(() => undefined);
    if (health?.ok()) break;
    await page.waitForTimeout(250);
  }
  await page.goto(url);
  const canvas = page.locator('canvas[data-scene="live"]');
  await page.locator('canvas[data-scene="live"][data-presentation="ready"]').waitFor({ timeout: 300000 });
  await page.getByTestId('frame-meter').waitFor();
  const initial = await census(page);
  console.log({ initial, output });
  if (!initial.trains || complete !== (initial.sites === 0)) throw new Error('Unexpected starting city');
  if (initial.paused) await page.getByRole('button', { name: /\bRun$/ }).click();
  const cdp = await page.context().newCDPSession(page);
  for (const zoom of zooms) {
    const delta = zoom - Number(await canvas.getAttribute('data-zoom'));
    const button = page.getByRole('button', { name: delta > 0 ? 'Zoom in' : 'Zoom out', exact: true });
    for (let i=0; i<Math.round(Math.abs(delta)*4); i++) await button.click();
    await page.waitForTimeout(3000);
    if (Number(await canvas.getAttribute('data-zoom')) !== zoom) throw new Error('Zoom did not settle at ' + zoom);
    const before = await census(page);
    const raw = await sample(page);
    const after = await census(page);
    if (errors.length || after.paused) throw new Error(errors.join('\n') || 'Clock stopped');
    const summary = summarize(raw);
    console.log(JSON.stringify({ zoom, before, after, summary, windows: raw.windows }));
    const path = resolve(output, 'zoom-' + zoom);
    await Deno.writeTextFile(path + '.json', JSON.stringify({ config, initial, zoom, before, after, summary, ...raw }, null, 2));
    // Keep CPU sampling overhead out of the frame measurements.
    if (Deno.env.get('CPU_PROFILE') === '1') {
      await cdp.send('Profiler.enable');
      await cdp.send('Profiler.start');
      await page.waitForTimeout(4000);
      const { profile } = await cdp.send('Profiler.stop');
      await cdp.send('Profiler.disable');
      await Deno.writeTextFile(path + '.cpuprofile', JSON.stringify(profile));
    }
  }
} finally {
  await browser?.close();
  try { server.kill(); } catch { /* Already exited. */ }
  await server.status;
  await Deno.remove(saves, { recursive: true });
}
