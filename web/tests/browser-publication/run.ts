import { type Browser, chromium, expect } from '@playwright/test';
import { deepStrictEqual } from 'node:assert/strict';
import { join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import {
  camera,
  canvas,
  type Client,
  client,
  clockButton,
  ready,
  rendered,
  samples,
  start,
} from './browser.ts';
import { measure, serverOutput, serverRuntime, wireRates } from './measurements.ts';
import { bypass, lossControl, outageMs, playbackMs, profiles } from './profiles.ts';
import { PublicationStack } from './stack.ts';

const boot = '/api/bootstrap?protocolVersion=18&contentVersion=mixed-railway-content-1&metadataOnly=true';
const checkpointHash = 'd36d9ac7004b6eba54fd6d68ff83742e2e7eababf614c354d0ca28b10e90afbb';
const wall = () => performance.timeOrigin + performance.now();
await Deno.mkdir(resolve('../tmp'), { recursive: true });
const artifactRoot = resolve(
  Deno.env.get('FREETRAIN_BROWSER_ARTIFACT_ROOT') ?? await Deno.makeTempDir({
    dir: resolve('../tmp'),
    prefix: 'browser-publication-',
  }),
);
const fixturePath = resolve(
  Deno.args[0] ??
    '../tmp/session-network-p0-2026-11-28/fixture/checkpoint.json',
);
const fixture = await Deno.readFile(fixturePath);
const hash = Array.from(
  new Uint8Array(await crypto.subtle.digest('SHA-256', fixture)),
  (b) => b.toString(16).padStart(2, '0'),
).join('');
if (hash !== checkpointHash) {
  throw Error(`Unexpected incident fixture hash: ${hash}`);
}
const fixtureText = new TextDecoder().decode(fixture);
const seed = JSON.parse(fixtureText);
const selected = Deno.args.slice(1);
const canceled = new AbortController();
const cancel = () => canceled.abort();
Deno.addSignalListener('SIGINT', cancel);
Deno.addSignalListener('SIGTERM', cancel);
const cases = [bypass, ...profiles].flatMap((profile) =>
  (profile.mbit ? [1, 4] : [4]).map((count) => ({
    profile,
    count,
    id: `${profile.mbit ? profile.id : 'unshaped'}-${count}`,
  }))
);
const lossCase = { profile: lossControl, count: 4, id: '300ms-5mbit-loss-4' };
const available = [...cases, lossCase];
for (const id of selected) {
  if (!available.some((item) => item.id === id)) {
    throw Error(`Unknown case: ${id}`);
  }
}
await Deno.mkdir(artifactRoot, { recursive: true });
const stack = new PublicationStack();

async function saveEvidence(
  directory: string,
  filename: string,
  data: unknown,
) {
  await Deno.writeTextFile(
    join(directory, filename),
    JSON.stringify(data, null, 2) + '\n',
  );
}

async function bootstrap(peer: Client) {
  const response = await peer.page.request.get(boot);
  await expect(response).toBeOK();
  return await response.json() as {
    serverIncarnation: string;
    worldEpoch: string;
  };
}

async function download(peer: Client) {
  const response = await peer.page.request.get('/api/saves/download');
  await expect(response).toBeOK();
  return await response.json();
}

async function step(peer: Client) {
  const before = await download(peer);
  await clockButton(peer, 'Single step');
  const after = await download(peer);
  expect(BigInt(after.clock.absoluteMinute)).toBe(
    BigInt(before.clock.absoluteMinute) + 1n,
  );
  return after;
}

async function markRuntime(peer: Client) {
  const { metrics } = await peer.cdp.send('Performance.getMetrics');
  return Object.fromEntries(
    metrics.map((metric) => [metric.name, metric.value]),
  );
}

async function startRuntime(peer: Client) {
  await peer.cdp.send('HeapProfiler.startSampling', {
    samplingInterval: 32768,
    includeObjectsCollectedByMajorGC: true,
    includeObjectsCollectedByMinorGC: true,
  });
  await peer.cdp.send('Profiler.enable');
  await peer.cdp.send('Profiler.setSamplingInterval', { interval: 2000 });
  const before = await markRuntime(peer);
  await peer.cdp.send('Profiler.start');
  return before;
}

async function stopRuntime(
  peer: Client,
  before: Awaited<ReturnType<typeof markRuntime>>,
  elapsed: number,
  directory: string,
) {
  const after = await markRuntime(peer);
  const { profile } = await peer.cdp.send('Profiler.stop');
  const heap = await peer.cdp.send('HeapProfiler.stopSampling');
  await saveEvidence(directory, `${peer.id}.cpuprofile`, profile);
  const gc = new Set(
    profile.nodes.filter((node) => node.callFrame.functionName === '(garbage collector)').map((node) =>
      node.id
    ),
  );
  const gcMs = (profile.samples ?? []).reduce(
    (sum, id, i) => sum + (gc.has(id) ? (profile.timeDeltas?.[i] ?? 0) / 1000 : 0),
    0,
  );
  return {
    taskPercentOfOneRendererMainThread: (after.TaskDuration - before.TaskDuration) * 100_000 / elapsed,
    jsPercentOfOneRendererMainThread: (after.ScriptDuration - before.ScriptDuration) * 100_000 / elapsed,
    sampledGcMs: gcMs,
    sampledAllocationBytesPerSecond: heap.profile.samples.reduce((sum, sample) => sum + sample.size, 0) *
      1000 / elapsed,
    heapBytesBefore: before.JSHeapUsedSize,
    heapBytesAfter: after.JSHeapUsedSize,
  };
}

async function exactState(peers: Client[], authority: Client) {
  const save = await download(authority);
  const identity = {
    revision: save.revision as string,
    worldEpoch: (await bootstrap(authority)).worldEpoch,
  };
  await Promise.all(peers.map((peer) => rendered(peer, identity)));
  const credits = await Promise.all(peers.map((peer) => samples(peer)));
  for (const { outbound } of credits) {
    expect(
      outbound.findLast((row) => row.type === 'stateApplied' && !row.dropped),
    ).toMatchObject(identity);
  }
  return { ...identity, minute: save.clock.absoluteMinute as string };
}

async function continuation(peer: Client) {
  const before = await bootstrap(peer);
  const saved = await download(peer);
  await expect(
    await peer.page.request.post(
      '/api/saves/checkpoint/save?expectedWorldEpoch=' + before.worldEpoch,
    ),
  ).toBeOK();
  await stack.compose(['restart', 'game'], undefined, true);
  await stack.healthy();
  const secret = peer.id === 'shaped' ? stack.shaped : stack.owner;
  await expect(
    await peer.page.request.post('/api/access', { data: { secret } }),
  ).toBeOK();
  await peer.page.reload({ waitUntil: 'domcontentloaded' });
  await ready(peer.page);
  const after = await bootstrap(peer);
  expect(after.serverIncarnation).not.toBe(before.serverIncarnation);
  deepStrictEqual(await download(peer), saved);
  return {
    before,
    after,
    continuation: await exactState([peer], peer),
    steppedMinute: (await step(peer)).clock.absoluteMinute,
  };
}

async function run(browser: Browser, item: typeof cases[number]) {
  const { id, count, profile } = item;
  const directory = join(artifactRoot, id);
  await Deno.mkdir(directory);
  console.log('Starting ' + id);
  const peers: Client[] = [];
  const make = async (id: string, secret: string, shaped = false) => {
    const peer = await client(
      browser,
      stack.origin,
      id,
      secret,
      shaped ? stack.wanPort : undefined,
    );
    peers.push(peer);
    return peer;
  };
  const errors: string[] = [];
  const remember = (condition: boolean, message: string) => {
    if (!condition) errors.push(message);
  };
  let capture = false;
  try {
    await stack.clearShape();
    if (profile.mbit) await stack.shape(profile);
    await stack.startCapture();
    capture = true;
    const authority = count === 1
      ? await make('shaped', stack.shaped, true)
      : await make('operator-1', stack.owner);
    const before = await bootstrap(authority);
    await expect(
      await authority.page.request.post(
        '/api/saves/upload?expectedWorldEpoch=' + before.worldEpoch,
        {
          headers: { 'Content-Type': 'application/json' },
          data: fixtureText,
        },
      ),
    ).toBeOK();
    const firstJoinStart = wall();
    await start(authority);
    const firstJoinMs = wall() - firstJoinStart;
    const target = seed.mixed.fleet.trains[0].cars[0].state.location;
    const cameraState = await camera(authority.page, target, seed.map.height);
    const commandsStart = wall();
    let joining: Client | undefined;
    let joinMs = firstJoinMs;
    let bulkRejection: string | undefined;
    if (count === 4) {
      await Promise.all(
        [
          make('observer-a', stack.observerA),
          make('observer-b', stack.observerB),
        ].map(async (pending) => {
          const observer = await pending;
          await start(observer);
          await camera(observer.page, target, seed.map.height);
        }),
      );
    }
    await clockButton(authority, 'Run');
    if (count === 4) {
      joining = await make('shaped', stack.shaped, profile.mbit > 0);
      const joinStart = wall();
      const work = start(joining);
      // Give an early WebSocket command a known epoch while the real browser assembles the join.
      const requestId = 'publication-before-join';
      if (profile.mbit) {
        const worldEpoch = (await bootstrap(authority)).worldEpoch;
        await expect.poll(
          () => joining!.inbound.some((row) => row.type === 'stateChunk'),
          { timeout: 15_000 },
        ).toBe(true);
        await joining.page.evaluate(({ requestId, worldEpoch }) => {
          globalThis.window.publication.socket!.send(JSON.stringify({
            type: 'command',
            requestId,
            expectedWorldEpoch: worldEpoch,
            payload: { kind: 'pause' },
          }));
        }, { requestId, worldEpoch });
        await clockButton(authority, 'Pause');
        await clockButton(authority, 'Run');
      }
      await work;
      joinMs = wall() - joinStart;
      await camera(joining.page, target, seed.map.height);
      if (profile.mbit) {
        await expect.poll(
          () => joining!.inbound.find((row) => row.requestId === requestId)?.code,
          { timeout: 5000 },
        )
          .toBe('synchronizing');
        bulkRejection = 'synchronizing';
      }
    }
    const throttled = joining ?? authority;
    const activeParts = await Promise.all(peers.map(startRuntime));
    const { clock, window } = await stack.clockWindow(playbackMs, canceled.signal);
    const runtime = await Promise.all(
      peers.map((peer, index) =>
        stopRuntime(
          peer,
          activeParts[index],
          window.end - window.start,
          directory,
        )
      ),
    );
    const qdiscs = profile.mbit
      ? await Promise.all(
        ['capture', 'wan'].map((service) =>
          stack.exec(service, ['tc', '-s', 'qdisc', 'show', 'dev', 'eth0'])
        ),
      )
      : [];
    const netemDrops = qdiscs.map((value) =>
      Number(/qdisc netem[^\n]*\n[^\n]*\bdropped (\d+)/.exec(value)?.[1] ?? 0)
    );
    if (qdiscs.length) await saveEvidence(directory, 'qdiscs.json', qdiscs);
    await saveEvidence(directory, 'playback.json', { window, clock, runtime, netemDrops });
    if (id === lossCase.id) {
      remember(netemDrops.some((drops) => drops > 0), 'The random loss control dropped no packets');
    }
    const preOutage = await Promise.all(peers.map(samples));

    let outage: {
      start: number;
      restore: number;
      resumed: number;
      disconnected: number;
    } | undefined;
    let stall: {
      started: number;
      closed: number;
      recovered: number;
      dropped: number;
    } | undefined;
    if (profile.mbit) {
      await stack.downstream(profile, true);
      const started = wall();
      await delay(outageMs);
      await stack.downstream(profile);
      const restore = wall();
      await expect.poll(
        async () =>
          (await samples(throttled)).outbound.some((row) =>
            row.type === 'stateApplied' && row.at >= restore && !row.dropped
          ),
        { timeout: profile.budget.recoveryMaxMs },
      ).toBe(true);
      const recovered = await samples(throttled);
      outage = {
        start: started,
        restore,
        resumed: recovered.outbound.find((row) => row.type === 'stateApplied' && row.at >= restore)!.at,
        disconnected: recovered.events.filter((row) => row.type === 'close' && row.at >= started).length,
      };

      await throttled.page.evaluate(() => {
        globalThis.window.publication.stall = true;
      });
      const stallStart = wall();
      await expect.poll(
        async () =>
          (await samples(throttled)).events.some((row) => row.type === 'close' && row.at >= stallStart),
        { timeout: 9000 },
      ).toBe(true);
      const closed = (await samples(throttled)).events.find((row) =>
        row.type === 'close' && row.at >= stallStart
      )!.at;
      await ready(throttled.page);
      const after = await samples(throttled);
      stall = {
        started: stallStart,
        closed,
        recovered: wall(),
        dropped: after.outbound.filter((row) => row.dropped && row.at >= stallStart).length,
      };
      remember(
        stall.dropped === 1 &&
          stall.recovered - closed <= profile.budget.recoveryMaxMs,
        'State-credit stall exceeded recovery budget',
      );
      if (throttled !== authority) {
        remember(
          (await samples(authority)).events.filter((row) => row.type === 'open')
            .length === 1,
          'Healthy owner reconnected during the deliberate stall',
        );
      }
    }

    if (
      (await authority.page.getByTestId('clock-state').textContent()) ===
        'Running'
    ) await clockButton(authority, 'Pause');
    for (let i = 0; i < 4; i++) await clockButton(throttled, 'Single step');
    const speed = throttled.page.getByLabel('Game speed', { exact: true });
    await speed.selectOption('2');
    await expect(speed).toHaveValue('2');
    await expect(throttled.page.locator('.command-feedback')).toHaveAttribute('data-feedback', 'accepted');
    await clockButton(throttled, 'Run');
    const fastStart = wall();
    await delay(3500);
    const fast = (await samples(throttled)).frames.filter((row) => row.at >= fastStart && row.revision);
    await clockButton(throttled, 'Pause');
    await expect(canvas(throttled.page)).toHaveAttribute(
      'data-train-motion',
      'discrete',
    );
    remember(
      fast.length > 20 && fast.every((row) => row.motion === 'discrete') &&
        new Set(fast.map((row) => row.revision)).size > 5,
      'Fast mode did not render changing discrete states',
    );
    const final = await exactState(peers, authority);
    const snapshot = await Promise.all(peers.map(samples));
    await stack.finishCapture(directory);
    capture = false;
    const log = await stack.compose(['logs', '--no-color', 'game']);
    await Deno.writeTextFile(join(directory, 'server.log'), log);
    const output = serverOutput(log);
    const metrics = peers.map((peer, index) => {
      const result = measure(
        peer,
        snapshot[index],
        output,
        window,
        clock,
        commandsStart,
      );
      const budget = peer.shaped ? profile.budget : bypass.budget;
      remember(
        preOutage[index].events.filter((row) => row.type === 'close').length ===
          0,
        peer.id + ' disconnected before deliberate faults',
      );
      remember(
        !snapshot[index].outbound.some((row) => row.type === 'resync'),
        peer.id + ' requested an unexpected resync',
      );
      const closes = snapshot[index].events.filter((row) => row.type === 'close');
      const outsideFaults = closes.filter((row) =>
        !(peer === throttled && (
          (outage && row.at >= outage.start && row.at <= outage.resumed) ||
          (stall && row.at >= stall.started && row.at <= stall.recovered)
        ))
      );
      remember(outsideFaults.length === 0, peer.id + ' disconnected outside deliberate faults');
      remember(
        peer.errors.length === 0,
        peer.id + ' reported page errors: ' + peer.errors.join('; '),
      );
      remember(
        result.deltas >= 36 && result.appliedAgeMs.count >= 35 &&
          result.appliedAgeMs.p95! <= budget.appliedP95Ms &&
          result.appliedAgeMs.max! <= budget.appliedMaxMs,
        peer.id + ' applied-state age exceeded budget or samples were missing',
      );
      remember(
        result.retainedBytes.count > 0 &&
          result.retainedBytes.max! <= budget.retainedMaxBytes &&
          result.oldestMs.p95! <= budget.oldestP95Ms,
        peer.id + ' backlog exceeded budget',
      );
      remember(
        result.animationFrameGapMs.count > 100 &&
          result.animationFrameGapMs.p95! <= budget.frameGapP95Ms,
        peer.id + ' frame-gap p95 exceeded budget',
      );
      remember(
        result.motion.distinctPoses > 10 &&
          result.motion.fallbackFraction <= budget.maxMotionFallbackFraction,
        peer.id + ' normal-speed motion fallback exceeded budget',
      );
      if (result.acknowledgementMs.count) {
        remember(
          result.visibleMs.count === result.acknowledgementMs.count &&
            result.acknowledgementMs.p95! <= budget.commandP95Ms &&
            result.visibleMs.p95! <= budget.commandP95Ms &&
            result.acknowledgementMs.max! <= budget.commandMaxMs &&
            result.visibleMs.max! <= budget.commandMaxMs,
          peer.id + ' command latency exceeded budget',
        );
      }
      return {
        id: peer.id,
        shaped: peer.shaped,
        ...result,
        runtime: runtime[index],
        socketEvents: snapshot[index].events,
        recovery: [...peer.recovery],
      };
    });
    remember(
      joinMs <= profile.budget.joinMaxMs,
      'Incident-scale join exceeded budget',
    );
    const wire = await wireRates(join(directory, 'wire.pcap'), window, clock);
    remember(
      wire.shaped.downstreamKbitPerSecond +
          wire.bypass.downstreamKbitPerSecond > 0,
      'Missing TCP wire capture',
    );
    if (!profile.mbit) {
      await Deno.writeTextFile(
        join(directory, 'compact-deltas.ndjson'),
        peers[0].payloads.filter((row) => row.at >= window.start && row.at < window.end).map((row) =>
          row.text
        ).join('\n') + '\n',
      );
    }
    await saveEvidence(
      directory,
      'raw.json',
      peers.map((peer, i) => ({
        id: peer.id,
        inbound: peer.inbound,
        ...snapshot[i],
      })),
    );
    const reopened = id === '300ms-5mbit-4' ? await continuation(authority) : undefined;
    const report = {
      id,
      peers: count,
      profile,
      browser: browser.version(),
      hash,
      camera: cameraState,
      clock,
      window,
      firstJoinMs,
      joinMs,
      bulkRejection,
      outage,
      stall,
      fastFrames: fast.length,
      final,
      reopened,
      wire,
      netemDrops,
      server: serverRuntime(log, window, clock),
      metrics,
      errors,
    };
    await saveEvidence(directory, 'report.json', report);
    console.log(id + ': ' + (errors.length ? errors.join('; ') : 'passed'));
    return report;
  } finally {
    if (capture) {
      await stack.finishCapture(directory).catch(console.error);
      await Deno.writeTextFile(
        join(directory, 'server.log'),
        await stack.compose(['logs', '--no-color', 'game']),
      );
      await saveEvidence(
        directory,
        'partial.json',
        await Promise.all(peers.map(async (peer) => ({
          id: peer.id,
          inbound: peer.inbound,
          errors: peer.errors,
          recovery: [...peer.recovery],
          samples: await samples(peer).catch(() => undefined),
        }))),
      );
    }
    await Promise.all(peers.map((peer) => peer.context.close()));
  }
}

let browser: Browser | undefined;
const summary: unknown[] = [];
let failed = false;
try {
  await stack.start(fixture, artifactRoot);
  browser = await chromium.launch({
    executablePath: Deno.env.get('FREETRAIN_PUBLICATION_CHROME'),
    args: [
      '--disable-background-timer-throttling',
      '--disable-renderer-backgrounding',
      '--disable-backgrounding-occluded-windows',
    ],
  });
  for (
    const item of (selected.length ? selected.map((id) => available.find((item) => item.id === id)!) : cases)
  ) {
    if (canceled.signal.aborted) break;
    try {
      const report = await run(browser, item);
      summary.push(report);
      failed ||= report.errors.length > 0;
    } catch (error) {
      failed = true;
      console.error(item.id, error);
      summary.push({ id: item.id, errors: [String(error)] });
    }
    await saveEvidence(artifactRoot, 'summary.json', summary);
  }
} finally {
  try {
    await browser?.close();
  } finally {
    Deno.removeSignalListener('SIGINT', cancel);
    Deno.removeSignalListener('SIGTERM', cancel);
    await stack.close();
  }
}
console.log('Publication evidence: ' + artifactRoot);
if (failed || canceled.signal.aborted) Deno.exit(1);
