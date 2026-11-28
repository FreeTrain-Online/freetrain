import { join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import type { LinkProfile } from './profiles.ts';

const root = resolve('..');
const suite = join(root, 'web/tests/browser-publication');
const cert = '/data/caddy/pki/authorities/local/root.crt';
const decode = new TextDecoder();
const localDate = () => performance.timeOrigin + performance.now();

export class PublicationStack {
  readonly project = 'freetrain-publication-' + crypto.randomUUID().slice(0, 8);
  readonly owner = crypto.randomUUID();
  readonly shaped = crypto.randomUUID();
  readonly observerA = crypto.randomUUID();
  readonly observerB = crypto.randomUUID();
  readonly origin = 'https://localhost:' +
    (Deno.env.get('FREETRAIN_PUBLICATION_TLS_PORT') ?? 18443);
  readonly wanPort = Deno.env.get('FREETRAIN_PUBLICATION_WAN_PORT') ?? '18444';
  readonly args = [
    'compose',
    '-p',
    this.project,
    '-f',
    join(root, 'deploy/compose.yaml'),
    '-f',
    join(suite, 'compose.yaml'),
  ];
  readonly env = {
    FREETRAIN_ONLINE_IMAGE: Deno.env.get('FREETRAIN_PUBLICATION_IMAGE') ??
      'freetrain-online:publication',
    FREETRAIN_ONLINE_OPERATOR_SECRET: this.owner,
    FREETRAIN_ONLINE_BIND: '127.0.0.1',
    FREETRAIN_ONLINE_HTTP_PORT: Deno.env.get('FREETRAIN_PUBLICATION_HTTP_PORT') ?? '18080',
    FREETRAIN_ONLINE_HTTPS_PORT: new URL(this.origin).port,
    FREETRAIN_ONLINE_TLS: 'internal',
    FREETRAIN_ONLINE_SITE: 'localhost',
    FREETRAIN_ONLINE_CHECKPOINT_INTERVAL: '00:00:30',
    FREETRAIN_ONLINE_SAVE_VOLUME: this.project + '_saves',
    FREETRAIN_PUBLICATION_WAN_PORT: this.wanPort,
    FREETRAIN_PUBLICATION_SHAPED_SECRET: this.shaped,
    FREETRAIN_PUBLICATION_OBSERVER_A_SECRET: this.observerA,
    FREETRAIN_PUBLICATION_OBSERVER_B_SECRET: this.observerB,
  };
  private client?: Deno.HttpClient;

  async compose(
    args: string[],
    input?: Uint8Array<ArrayBuffer>,
    inherit = false,
  ) {
    const process = new Deno.Command('docker', {
      args: [...this.args, ...args],
      env: this.env,
      stdin: input ? 'piped' : 'null',
      stdout: inherit ? 'inherit' : 'piped',
      stderr: inherit ? 'inherit' : 'piped',
    }).spawn();
    if (input) {
      const writer = process.stdin.getWriter();
      await writer.write(input);
      await writer.close();
    }
    const result = await process.output();
    if (!result.success) {
      throw Error(
        `Compose ${args.join(' ')} failed (${result.code})${
          inherit ? '' : ': ' + decode.decode(result.stderr)
        }`,
      );
    }
    return inherit ? '' : decode.decode(result.stdout);
  }

  async start(fixture: Uint8Array<ArrayBuffer>, artifacts: string) {
    if (Deno.env.get('FREETRAIN_PUBLICATION_PREBUILT') !== '1') {
      await this.compose(['build', 'game'], undefined, true);
    }
    await this.compose(['build', 'wan'], undefined, true);
    await this.compose([
      'run',
      '--rm',
      '--no-deps',
      '-T',
      '--entrypoint',
      'sh',
      'game',
      '-ec',
      'cat >/data/saves/checkpoint.json',
    ], fixture);
    await this.compose(['up', '-d', '--no-build'], undefined, true);
    const ca = join(artifacts, 'local-ca.crt');
    for (let attempt = 0;; attempt++) {
      try {
        await this.compose(['cp', `proxy:${cert}`, ca]);
        break;
      } catch (error) {
        if (attempt >= 50) throw error;
        await delay(200);
      }
    }
    this.client = Deno.createHttpClient({
      caCerts: [await Deno.readTextFile(ca)],
    });
    await this.healthy();
    for (const service of ['capture', 'wan']) {
      await this.exec(service, [
        'ethtool',
        '-K',
        'eth0',
        'tso',
        'off',
        'gso',
        'off',
        'gro',
        'off',
      ]);
    }
  }

  async healthy() {
    for (let attempt = 0; attempt < 120; attempt++) {
      try {
        const response = await fetch(this.origin + '/health', {
          client: this.client,
          signal: AbortSignal.timeout(2000),
        });
        if (response.ok && (await response.json()).protocolVersion === 13) {
          return;
        }
      } catch { /* Container may still be starting. */ }
      await delay(250);
    }
    throw Error('Release server did not become healthy over verified HTTPS');
  }

  exec(service: string, args: string[]) {
    return this.compose(['exec', '-T', service, ...args]);
  }

  async clockWindow(durationMs: number, signal: AbortSignal) {
    // Sample in the game container, using the same clock as the state targets.
    // Keep the exec stream open to avoid per-probe setup latency.
    const probe = new Deno.Command('docker', {
      args: [
        ...this.args,
        'exec',
        '-T',
        'game',
        'sh',
        '-c',
        'while IFS= read -r line; do date +%s%3N; done',
      ],
      env: this.env,
      stdin: 'piped',
      stdout: 'piped',
      stderr: 'inherit',
      signal: AbortSignal.timeout(durationMs + 5000),
    }).spawn();
    const input = probe.stdin.getWriter();
    const output = probe.stdout.pipeThrough(new TextDecoderStream()).getReader();
    try {
      let pending = '';
      const sample = async () => {
        const batch = [];
        for (let i = 0; i < 6; i++) {
          const start = localDate();
          await input.write(Uint8Array.of(10));
          while (!pending.includes('\n')) {
            const row = await output.read();
            if (row.done) throw Error('Docker clock probe stopped');
            pending += row.value;
          }
          const finish = localDate();
          const newline = pending.indexOf('\n');
          const remote = Number(pending.slice(0, newline));
          pending = pending.slice(newline + 1);
          const at = (start + finish) / 2;
          batch.push({ at, offsetMs: remote - at, errorMs: (finish - start) / 2 });
        }
        const best = batch.sort((a, b) => a.errorMs - b.errorMs)[0];
        if (!Number.isFinite(best.offsetMs)) throw Error('Could not map Docker and browser clocks');
        return best;
      };
      const clock = [await sample()];
      const start = localDate();
      for (let elapsed = 1000; elapsed < durationMs; elapsed += 1000) {
        await delay(Math.max(0, start + elapsed - localDate()), undefined, { signal });
        clock.push(await sample());
      }
      await delay(Math.max(0, start + durationMs - localDate()), undefined, { signal });
      const end = localDate();
      clock.push(await sample());
      if (clock.filter((row) => row.errorMs <= 10).length < durationMs / 2000) {
        throw Error('Too few low-latency Docker clock samples');
      }
      return { clock: clock.filter((row) => row.errorMs <= 10), window: { start, end } };
    } finally {
      await input.close().catch(() => {});
      await output.cancel();
      await probe.status;
    }
  }

  async shape(profile: LinkProfile) {
    // The relay's browser-facing TCP connection shares eth0. Classify only
    // the relay-to-Caddy connection so it crosses each directional shaper once.
    await this.classify('capture', '172.30.70.4/32');
    await this.classify('wan', '172.30.70.3/32');
    await this.shapeTo('wan', profile, profile.upstreamSeed);
    await this.downstream(profile);
  }

  private async classify(service: string, destination: string) {
    await this.exec(service, [
      'tc',
      'qdisc',
      'replace',
      'dev',
      'eth0',
      'root',
      'handle',
      '1:',
      'prio',
      'bands',
      '3',
      'priomap',
      ...Array(16).fill('0'),
    ]);
    await this.exec(service, [
      'tc',
      'filter',
      'add',
      'dev',
      'eth0',
      'protocol',
      'ip',
      'parent',
      '1:',
      'prio',
      '1',
      'u32',
      'match',
      'ip',
      'dst',
      destination,
      'flowid',
      '1:3',
    ]);
  }

  private shapeTo(service: string, profile: LinkProfile, seed: number, blackout = false) {
    return this.exec(service, [
      'tc',
      'qdisc',
      'replace',
      'dev',
      'eth0',
      'parent',
      '1:3',
      'handle',
      '30:',
      ...this.netem(profile, seed, blackout),
    ]);
  }

  private netem(profile: LinkProfile, seed: number, blackout = false) {
    return [
      'netem',
      'limit',
      '4096',
      'delay',
      `${profile.rtt / 2}ms`,
      `${profile.jitter}ms`,
      'distribution',
      'normal',
      'loss',
      'random',
      blackout ? '100%' : `${profile.loss}%`,
      'rate',
      `${profile.mbit}mbit`,
      'seed',
      String(seed),
    ];
  }

  downstream(profile: LinkProfile, blackout = false) {
    return this.shapeTo('capture', profile, profile.downstreamSeed, blackout);
  }

  async clearShape() {
    for (const service of ['capture', 'wan']) {
      const qdiscs = await this.exec(service, [
        'tc',
        'qdisc',
        'show',
        'dev',
        'eth0',
      ]);
      if (/^qdisc (prio|netem) /m.test(qdiscs)) {
        await this.exec(service, ['tc', 'qdisc', 'del', 'dev', 'eth0', 'root']);
      }
    }
  }

  async startCapture() {
    await this.compose([
      'exec',
      '-d',
      'capture',
      'tcpdump',
      '-i',
      'eth0',
      '-n',
      '-K',
      '-s',
      '96',
      '-U',
      '-w',
      '/tmp/publication.pcap',
      'tcp port 443',
    ]);
    await delay(250);
  }

  async finishCapture(artifacts: string) {
    await this.exec('capture', ['pkill', '-INT', '-x', 'tcpdump']);
    await this.compose([
      'cp',
      'capture:/tmp/publication.pcap',
      join(artifacts, 'wire.pcap'),
    ]);
  }

  async close() {
    this.client?.close();
    await this.compose(
      ['down', '--volumes', '--remove-orphans'],
      undefined,
      true,
    );
  }
}
