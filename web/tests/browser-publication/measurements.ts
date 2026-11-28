import { percentiles } from '../browser/publication-statistics.ts';
import type { Client } from './browser.ts';
import type { samples } from './browser.ts';

export type BrowserSamples = Awaited<ReturnType<typeof samples>>;
export type Window = { start: number; end: number };
export type Clock = readonly { at: number; offsetMs: number; errorMs: number }[];

function mappedTime(clock: Clock, remote: number) {
  // Match each timestamp to the closest probe in Docker's clock domain.
  // Omit age observations between probes that straddle a wall-clock step.
  const after = clock.findIndex((sample) => sample.at + sample.offsetMs >= remote);
  const before = clock[after < 0 ? clock.length - 1 : Math.max(0, after - 1)];
  const next = clock[after] ?? before;
  const nearest = next.at + next.offsetMs - remote < remote - before.at - before.offsetMs ? next : before;
  return { local: remote - nearest.offsetMs, stable: Math.abs(next.offsetMs - before.offsetMs) <= 12 };
}

export function serverOutput(log: string) {
  const pattern =
    /Session output (\S+) (\w+) (\d+)\/(\d+) target=(\d+) sent=(\d+) bytes=(\d+) sendMs=([\d.]+) queued=(\d+) inFlight=(\d+) awaiting=(\d+) oldestMs=([\d.]+)/g;
  return [...log.matchAll(pattern)].map((
    [
      ,
      id,
      type,
      epoch,
      revision,
      target,
      sent,
      bytes,
      sendMs,
      queued,
      inFlight,
      awaiting,
      oldestMs,
    ],
  ) => ({
    id,
    type,
    epoch,
    revision,
    target: +target,
    sent: +sent,
    bytes: +bytes,
    sendMs: +sendMs,
    queued: +queued,
    retained: +queued + +inFlight + +awaiting,
    oldestMs: +oldestMs,
  }));
}

export function serverRuntime(
  log: string,
  { start, end }: Window,
  clock: Clock,
) {
  const pattern =
    /Session runtime at=(\d+) cpuMs=([\d.]+) allocated=(\d+) gcPauseMs=([\d.]+) gc0=(\d+) gc1=(\d+) gc2=(\d+)/g;
  const rows = [...log.matchAll(pattern)].map(([, at, ...values]) => ({
    at: mappedTime(clock, +at).local,
    values: values.map(Number),
  })).filter((row) => row.at >= start && row.at <= end);
  if (rows.length < 2) throw Error('Missing server runtime counters');
  const elapsed = rows.at(-1)!.at - rows[0].at;
  const [cpu, allocation, gcPauseMs, gen0, gen1, gen2] = rows.at(-1)!.values
    .map((value, i) => value - rows[0].values[i]);
  return {
    elapsedMs: elapsed,
    cpuPercentOfOneCore: cpu * 100 / elapsed,
    allocatedBytesPerSecond: allocation * 1000 / elapsed,
    gcPauseMs,
    collections: [gen0, gen1, gen2],
  };
}

// Read classic Ethernet PCAP from the Caddy interface. The capture filter
// selects TLS TCP traffic. The original frame length includes truncated bytes.
export async function wireRates(
  path: string,
  { start, end }: Window,
  clock: Clock,
) {
  const data = await Deno.readFile(path);
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
  const magic = view.getUint32(0);
  const little = magic === 0xd4c3b2a1 || magic === 0x4d3cb2a1;
  const divisor = magic === 0x4d3cb2a1 || magic === 0xa1b23c4d ? 1e6 : 1e3;
  if (
    (!little && magic !== 0xa1b2c3d4 && magic !== 0xa1b23c4d) ||
    view.getUint32(20, little) !== 1
  ) {
    throw Error('Expected an Ethernet PCAP');
  }
  let shapedIn = 0, shapedOut = 0, bypassIn = 0, bypassOut = 0;
  for (let i = 24; i + 16 <= data.length;) {
    const remote = view.getUint32(i, little) * 1000 + view.getUint32(i + 4, little) / divisor;
    const at = mappedTime(clock, remote).local;
    const captured = view.getUint32(i + 8, little);
    const length = view.getUint32(i + 12, little);
    const frame = i + 16;
    i = frame + captured;
    if (
      at < start || at >= end || captured < 38 || i > data.length ||
      view.getUint16(frame + 12) !== 0x0800
    ) continue;
    const from = view.getUint32(frame + 26);
    const to = view.getUint32(frame + 30);
    const proxy = 0xac1e4603, shaped = 0xac1e4604;
    if (from === proxy && to === shaped) shapedOut += length;
    else if (from === shaped && to === proxy) shapedIn += length;
    else if (from === proxy) bypassOut += length;
    else if (to === proxy) bypassIn += length;
  }
  const kbps = (bytes: number) => bytes * 8 / (end - start);
  return {
    shaped: {
      upstreamKbitPerSecond: kbps(shapedIn),
      downstreamKbitPerSecond: kbps(shapedOut),
    },
    bypass: {
      upstreamKbitPerSecond: kbps(bypassIn),
      downstreamKbitPerSecond: kbps(bypassOut),
    },
  };
}

export function measure(
  peer: Client,
  samples: BrowserSamples,
  output: ReturnType<typeof serverOutput>,
  { start, end }: Window,
  clock: Clock,
  commandsStart: number,
) {
  const playback = (row: { at: number }) => row.at >= start && row.at < end;
  const deltas = peer.inbound.filter((row) => row.type === 'delta' && playback(row));
  const rows = output.filter((row) =>
    row.id === peer.id && playback({ at: mappedTime(clock, row.sent).local })
  );
  const targets = new Map(
    output.filter((row) => row.id === peer.id && row.type === 'DeltaMessage')
      .map((row) => [row.epoch + '/' + row.revision, row.target]),
  );
  const credits = samples.outbound.filter((row) =>
    row.type === 'stateApplied' && !row.dropped && playback(row)
  );
  let ageSamplesExcluded = 0;
  const applied = credits.flatMap((row) => {
    const target = targets.get(row.worldEpoch + '/' + row.revision);
    if (target === undefined) return [];
    const { local, stable } = mappedTime(clock, target);
    if (!stable) {
      ageSamplesExcluded++;
      return [];
    }
    return [row.at - local];
  });
  const frames = samples.frames.filter(playback);
  const firstPlaying = frames.findIndex((row) => row.motion === 'playing');
  let fallbackFrames = 0;
  let fallbackStart: number | undefined;
  const fallbackDurations = [];
  for (const frame of frames.slice(firstPlaying < 0 ? frames.length : firstPlaying)) {
    if (frame.motion !== 'playing') {
      fallbackFrames++;
      fallbackStart ??= frame.at;
    } else if (fallbackStart !== undefined) {
      fallbackDurations.push(frame.at - fallbackStart);
      fallbackStart = undefined;
    }
  }
  if (fallbackStart !== undefined) fallbackDurations.push(end - fallbackStart);
  const acknowledgements: number[] = [], visible: number[] = [];
  const commandRows = samples.outbound.filter((row) => row.type === 'command' && row.at >= commandsStart);
  for (const command of commandRows) {
    const receipt = peer.inbound.find((row) =>
      row.type === 'accepted' && row.requestId === command.requestId
    );
    if (!receipt) continue;
    acknowledgements.push(receipt.at - command.at);
    const rendered = samples.frames.find((row) =>
      row.at >= command.at && row.epoch === receipt.worldEpoch &&
      BigInt(row.revision ?? 0) >= BigInt(receipt.revision!)
    );
    if (rendered) visible.push(rendered.at - command.at);
  }
  const bytes = peer.inbound.filter(playback).reduce(
    (sum, row) => sum + row.bytes,
    0,
  );
  return {
    deltas: deltas.length,
    applicationBytes: bytes,
    applicationBytesPerSecond: bytes * 1000 / (end - start),
    applicationUpstreamBytes: samples.outbound.filter((row) => !row.dropped && playback(row))
      .reduce((sum, row) => sum + row.bytes, 0),
    publicationsPerSecond: deltas.length * 1000 / (end - start),
    simulationMinutesPerSecond: deltas.length > 1
      ? Number(BigInt(deltas.at(-1)!.tick!) - BigInt(deltas[0].tick!)) * 1000 /
        (deltas.at(-1)!.at - deltas[0].at)
      : 0,
    appliedAgeMs: percentiles(applied),
    ageSamplesExcluded,
    acknowledgementMs: percentiles(acknowledgements),
    visibleMs: percentiles(visible),
    sendMs: percentiles(rows.map((row) => row.sendMs)),
    queuedBytes: percentiles(rows.map((row) => row.queued)),
    retainedBytes: percentiles(rows.map((row) => row.retained)),
    oldestMs: percentiles(rows.map((row) => row.oldestMs)),
    animationFrameGapMs: percentiles(frames.map((row) => row.gap)),
    motion: {
      fallbackEpisodes: fallbackDurations.length,
      fallbackDurationMs: percentiles(fallbackDurations),
      fallbackFrames,
      playingFrames: frames.filter((row) => row.motion === 'playing').length,
      fallbackFraction: firstPlaying < 0 ? 1 : fallbackFrames / (frames.length - firstPlaying),
      distinctPoses: new Set(frames.map((row) => row.pose).filter(Boolean)).size,
    },
  };
}
