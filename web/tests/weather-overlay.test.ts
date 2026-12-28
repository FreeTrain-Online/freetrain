import assert from 'node:assert/strict';
import {
  parseWeatherPreview, resolveDisplayedWeather, resolveWeatherKind, WeatherOverlayPlayer,
} from '../src/lib/weather-overlay.ts';
import { patchMixed } from '../src/lib/live-mixed-state.ts';
import type { MixedRead } from '../src/generated/contracts.ts';

function mockContext() {
  let strokes = 0, fills = 0, lines = 0;
  const ctx = {
    lineWidth: 0,
    lineCap: 'butt',
    lineJoin: 'miter',
    strokeStyle: '',
    fillStyle: '',
    save() {},
    restore() {},
    beginPath() {},
    moveTo() {},
    lineTo() { lines++; },
    stroke() { strokes++; },
    fillRect() { fills++; },
  } as unknown as CanvasRenderingContext2D;
  return { ctx, stats: () => ({ strokes, fills, lines }) };
}

Deno.test('parseWeatherPreview and resolveWeatherKind obey preview override and fallback to clear', () => {
  assert.equal(parseWeatherPreview(''), undefined);
  assert.equal(parseWeatherPreview('?weather=rain'), 'rain');
  assert.equal(parseWeatherPreview('?weather=snow'), 'snow');
  assert.equal(parseWeatherPreview('?weather=clear'), 'clear');
  assert.equal(parseWeatherPreview('?weather=typhoon'), undefined);

  assert.equal(resolveWeatherKind(undefined), 'clear');
  assert.equal(resolveWeatherKind({ kind: 'rain', changedMinute: '360' }), 'rain');
  assert.equal(resolveWeatherKind({ kind: 'rain', changedMinute: '360' }, 'snow'), 'snow');
  assert.equal(resolveWeatherKind({ kind: 'snow', changedMinute: '360' }, 'clear'), 'clear');

  assert.equal(resolveDisplayedWeather('clear', 'changing'), 'clear');
  assert.equal(resolveDisplayedWeather('rain', 'changing'), 'rain');
  assert.equal(resolveDisplayedWeather('snow', 'changing'), 'snow');
  assert.equal(resolveDisplayedWeather('rain', 'alwaysSunny'), 'clear');
  assert.equal(resolveDisplayedWeather('snow', 'alwaysSunny'), 'clear');
  assert.equal(resolveDisplayedWeather('clear', 'alwaysRainy'), 'rain');
  assert.equal(resolveDisplayedWeather('snow', 'alwaysRainy'), 'rain');
  assert.equal(resolveDisplayedWeather('clear', 'alwaysSnowy'), 'snow');
  assert.equal(resolveDisplayedWeather('rain', 'alwaysSnowy'), 'snow');
});

Deno.test('WeatherOverlayPlayer paints programmatic rain and snow and respects Display toggle and reduced-motion', () => {
  const player = new WeatherOverlayPlayer();
  const camera = { x: 100, y: 50, zoom: 1 };

  // Clear produces no draw calls and requests no animation frame.
  let m = mockContext();
  let r = player.draw(m.ctx, { kind: 'clear', enabled: true, night: false, reducedMotion: false, now: 1000, camera, width: 640, height: 480 });
  assert.deepEqual(r, { animating: false, rendered: 'clear', opacity: 0 });
  assert.deepEqual(m.stats(), { strokes: 0, fills: 0, lines: 0 });

  // Rain animates with batched streaks (3 stroke calls total) and requests another frame.
  m = mockContext();
  r = player.draw(m.ctx, { kind: 'rain', enabled: true, night: false, reducedMotion: false, now: 1100, camera, width: 640, height: 480 });
  assert.equal(r.animating, true);
  assert.equal(r.rendered, 'rain');
  assert.equal(m.stats().strokes, 3);
  assert(m.stats().lines > 50, 'expected visible rain streaks');
  assert.equal(m.stats().fills, 1, 'expected one overcast shade under daytime rain');

  // Display toggle off suppresses all drawing and animation frames immediately.
  m = mockContext();
  r = player.draw(m.ctx, { kind: 'rain', enabled: false, night: false, reducedMotion: false, now: 1200, camera, width: 640, height: 480 });
  assert.deepEqual(r, { animating: false, rendered: 'clear', opacity: 0 });
  assert.deepEqual(m.stats(), { strokes: 0, fills: 0, lines: 0 });

  // Reduced-motion renders a calm static snow frame (2 layers x 2 batched halo/core strokes) without requesting continuous animation.
  player.reset();
  m = mockContext();
  r = player.draw(m.ctx, { kind: 'snow', enabled: true, night: false, reducedMotion: true, now: 2000, camera, width: 640, height: 480 });
  assert.deepEqual(r, { animating: false, rendered: 'snow', opacity: 1 });
  assert.equal(m.stats().strokes, 4);
  assert(m.stats().lines > 100, 'expected static stylized snowflake crystals under reduced motion');
});

Deno.test('daytime rain darkens the whole map in step with the fade; night rain and snow add no shade', () => {
  const camera = { x: 0, y: 0, zoom: 1 };
  const shade = (kind: 'rain' | 'snow', night: boolean, opacity = 1) => {
    const player = new WeatherOverlayPlayer();
    const options = { enabled: true, night, reducedMotion: false, camera, width: 640, height: 480 };
    player.draw(mockContext().ctx, { ...options, kind: 'clear', now: 0 });
    // Frame steps are capped at 250 ms, so the 1200 ms fade needs several frames.
    const frames = Math.ceil(opacity * 1200 / 100);
    for (let i = 1; i < frames; i++) player.draw(mockContext().ctx, { ...options, kind, now: i * 100 });
    const m = mockContext();
    player.draw(m.ctx, { ...options, kind, now: frames * 100 });
    return { fills: m.stats().fills, style: String(m.ctx.fillStyle) };
  };
  const alpha = (style: string) => Number(style.match(/, ([\d.]+)\)$/)?.[1]);
  const full = shade('rain', false), half = shade('rain', false, 0.5);
  assert.equal(full.fills, 1);
  assert(alpha(full.style) > 0.2 && alpha(full.style) < 0.5, full.style);
  assert(Math.abs(alpha(half.style) - alpha(full.style) / 2) < 0.002, `${half.style} vs ${full.style}`);
  assert.equal(shade('rain', true).fills, 0);
  assert.equal(shade('snow', false).fills, 0);
  assert.equal(shade('snow', true).fills, 0);
});

Deno.test('patchMixed updates and clears live weather field patches', () => {
  const base: MixedRead = {
    geometryRevision: '1',
    nextEntityId: '1',
    voxels: [],
    slopes: [],
    accounts: { initialCash: '0', bankruptcyIncrement: '1000000', transactions: [] },
  };
  const rainy = patchMixed(base, {
    geometryRevision: '1',
    nextEntityId: '1',
    journalCursor: '0',
    bankruptcyIncrement: '1000000',
    weather: { value: { kind: 'rain', changedMinute: '130320' } },
  });
  assert.deepEqual(rainy.weather, { kind: 'rain', changedMinute: '130320' });
  const unchanged = patchMixed(rainy, {
    geometryRevision: '1',
    nextEntityId: '1',
    journalCursor: '0',
    bankruptcyIncrement: '1000000',
  });
  assert.deepEqual(unchanged.weather, { kind: 'rain', changedMinute: '130320' });
  const cleared = patchMixed(rainy, {
    geometryRevision: '1',
    nextEntityId: '1',
    journalCursor: '0',
    bankruptcyIncrement: '1000000',
    weather: { value: null },
  });
  assert.equal(cleared.weather, undefined);
});
