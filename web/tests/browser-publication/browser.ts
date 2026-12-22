/// <reference lib="dom" />
import { type Browser, expect, type Page } from '@playwright/test';
import { panMapBy, renderedCamera } from '../browser/map-picking.ts';

interface Frame {
  at: number;
  gap: number;
  epoch?: string;
  revision?: string;
  motion?: string;
  pose?: string;
}

interface Packet {
  type: string;
  requestId?: string;
  payload?: { kind: string };
  code?: string;
  index?: number;
  transferId?: string;
  worldEpoch?: string;
  revision?: string;
  baseRevision?: string;
  tick?: string;
}

type Outbound = Packet & { at: number; bytes: number; dropped?: boolean };

declare global {
  interface Window {
    publication: {
      socket?: WebSocket;
      frames: Frame[];
      outbound: Outbound[];
      events: { type: string; at: number; code?: number }[];
      stall: boolean;
    };
  }
}

export const canvas = (page: Page) => page.locator('canvas.world-canvas');
const wall = () => performance.timeOrigin + performance.now();
export const ready = async (page: Page) => {
  await expect(page.getByTestId('connection')).toHaveText('Connected to game', {
    timeout: 32_000,
  });
  await expect(canvas(page)).toHaveAttribute('data-presentation', 'ready', {
    timeout: 15_000,
  });
};

export async function client(
  browser: Browser,
  origin: string,
  id: string,
  secret: string,
  port?: string,
) {
  const context = await browser.newContext({
    baseURL: origin,
    ignoreHTTPSErrors: true,
    viewport: { width: 1440, height: 1000 },
    locale: 'en',
  });
  const page = await context.newPage();
  await page.addInitScript(({ port }) => {
    const clock = () => performance.timeOrigin + performance.now();
    const encoder = new TextEncoder();
    const probe: Window['publication'] = globalThis.window.publication = {
      frames: [],
      outbound: [],
      events: [],
      stall: false,
    };
    const RealSocket = WebSocket;
    globalThis.WebSocket = class extends RealSocket {
      constructor(input: string | URL, protocols?: string | string[]) {
        const url = new URL(input);
        if (port && url.pathname === '/api/session') url.port = port;
        super(url, protocols);
        if (url.pathname !== '/api/session') return;
        probe.socket = this;
        this.addEventListener(
          'open',
          () => probe.events.push({ type: 'open', at: clock() }),
        );
        this.addEventListener('close', (event) => {
          probe.events.push({ type: 'close', at: clock(), code: event.code });
          probe.stall = false;
        });
      }
      override send(data: string | ArrayBufferLike | Blob | ArrayBufferView) {
        if (typeof data === 'string' && probe.socket === this) {
          const packet = JSON.parse(data) as Packet;
          const dropped = packet.type === 'stateApplied' && probe.stall;
          probe.outbound.push({ ...packet, at: clock(), bytes: encoder.encode(data).length, dropped });
          if (dropped) return;
        }
        super.send(data);
      }
    };
    let previous = performance.now();
    const frame = (at: number) => {
      const data = document.querySelector<HTMLCanvasElement>(
        'canvas.world-canvas',
      )?.dataset;
      probe.frames.push({
        at: performance.timeOrigin + at,
        gap: at - previous,
        epoch: data?.worldEpoch,
        revision: data?.renderRevision,
        motion: data?.trainMotionPhase,
        pose: data?.trainMotionPose,
      });
      previous = at;
      requestAnimationFrame(frame);
    };
    requestAnimationFrame(frame);
  }, { port });
  const inbound: (Packet & { bytes: number; at: number })[] = [];
  const errors: string[] = [];
  const recovery: string[] = [];
  const payloads: { at: number; text: string }[] = [];
  page.on('pageerror', (error) => errors.push(error.message));
  page.on('console', (message) => {
    if (message.text().startsWith('[FreeTrain] Session')) {
      recovery.push(message.text());
    }
  });
  page.on('websocket', (socket) => {
    if (new URL(socket.url()).pathname !== '/api/session') return;
    if (new URL(socket.url()).protocol !== 'wss:') errors.push('Session connected without TLS');
    socket.on('framereceived', ({ payload }) => {
      const at = wall();
      const text = String(payload);
      const packet = JSON.parse(text) as Packet;
      if (packet.type === 'delta') payloads.push({ at, text });
      const {
        type,
        requestId,
        code,
        index,
        transferId,
        worldEpoch,
        revision,
        baseRevision,
        tick,
      } = packet;
      inbound.push({
        at,
        type,
        requestId,
        code,
        index,
        transferId,
        worldEpoch,
        revision,
        baseRevision,
        tick,
        bytes: Buffer.byteLength(text),
      });
    });
  });
  await expect(await page.request.post('/api/access', { data: { secret } }))
    .toBeOK();
  const cdp = await context.newCDPSession(page);
  await cdp.send('Performance.enable');
  return {
    id,
    context,
    page,
    cdp,
    inbound,
    payloads,
    errors,
    recovery,
    shaped: !!port,
  };
}

export type Client = Awaited<ReturnType<typeof client>>;
export async function start(client: Client) {
  // Waiting for load would include late artwork unrelated to connection readiness.
  await client.page.goto('/', { waitUntil: 'domcontentloaded' });
  await ready(client.page);
}

export async function camera(
  page: Page,
  target: { x: number; y: number; z: number },
  height: number,
) {
  const current = await renderedCamera(page);
  const center = Math.trunc((height - 1) / 2);
  const x = 16 * (target.x - center + target.y) + 16;
  const y = 8 * (target.y - target.x + center) - 16 * target.z + 8;
  return await panMapBy(page, { x: (x - current.x) * current.zoom, y: (y - current.y) * current.zoom });
}

export async function clockButton(
  peer: Client,
  name: 'Run' | 'Pause' | 'Single step',
) {
  if (name === 'Single step') {
    // The command bar has no Step button (ExAV has none); the map's N key sends it.
    const map = peer.page.locator('canvas.world-canvas');
    await map.focus();
    await map.press('n');
  } else {
    await peer.page.getByRole('button', { name: new RegExp(`\\b${name}$`, 'i') })
      .click();
  }
  if (name !== 'Single step') {
    await expect(peer.page.getByTestId('clock-state')).toHaveText(
      name === 'Run' ? 'Running' : 'Paused',
    );
  }
  await expect(peer.page.locator('.command-feedback')).toHaveAttribute('data-feedback', 'accepted', { timeout: 5000 });
}

export async function samples(peer: Client) {
  return await peer.page.evaluate(() => {
    const { frames, outbound, events } = globalThis.window.publication;
    return { frames, outbound, events };
  });
}

export async function rendered(
  peer: Client,
  identity: { revision: string; worldEpoch: string },
) {
  await expect(canvas(peer.page)).toHaveAttribute(
    'data-world-epoch',
    identity.worldEpoch,
    { timeout: 15_000 },
  );
  await expect(canvas(peer.page)).toHaveAttribute(
    'data-render-revision',
    identity.revision,
    { timeout: 15_000 },
  );
}
