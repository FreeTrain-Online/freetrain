// STRETCH-WEATHER: programmatic Canvas 2D rain streaks and drifting snowflakes.
// Drawn on the 2D overlay canvas above WebGL2/Canvas2D terrain and below UI labels/previews.
// Zero bitmap sprites, batched paths/rects (<0.5 ms/frame), coprime layer tiles (384/512)
// to prevent visual repetition, and static fallback under prefers-reduced-motion.
import type { Camera } from './map-display.ts';
import type { Weather } from '../generated/contracts.ts';
import type { WeatherEffectsChoice } from './map-view-options.ts';

export type WeatherKind = Weather['kind'];

export interface WeatherDrawOptions {
  kind: WeatherKind;
  enabled: boolean;
  night: boolean;
  reducedMotion: boolean;
  now: number;
  camera: Camera;
  width: number;
  height: number;
}

const FAR_TILE = 384;
const NEAR_TILE = 512;
const FADE_MS = 1200;
// Daytime rain dims the whole map to an overcast slate. Without it the pale streaks
// disappear against bright ground and only lighten the picture. Night art is dark already.
const DAY_RAIN_SHADE_RGB = '40, 54, 74';
const DAY_RAIN_SHADE_ALPHA = 0.34;

interface RainDrop {
  u: number;
  v: number;
  length: number;
  bucket: 0 | 1 | 2;
  layer: 0 | 1; // 0 = far/soft (384 tile), 1 = near/crisp (512 tile)
}

interface SnowFlake {
  u: number;
  v: number;
  phase: number;
  freq: number;
  amp: number;
  radius: number;
  rot: number;
  spin: number;
  layer: 0 | 1; // 0 = far 6-point crystal star (384 tile), 1 = near 6-arm branched snowflake (512 tile)
}

function mulberry32(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function buildRainDrops(): readonly RainDrop[] {
  const rand = mulberry32(0x41545234); // 'ATR4'
  const drops: RainDrop[] = [];
  // Far layer: 7x7 jittered grid over 384x384 (49 soft short streaks).
  for (let gy = 0; gy < 7; gy++) {
    for (let gx = 0; gx < 7; gx++) {
      drops.push({
        u: (gx + 0.12 + rand() * 0.76) * (FAR_TILE / 7),
        v: (gy + 0.12 + rand() * 0.76) * (FAR_TILE / 7),
        length: 6.5 + rand() * 3.5,
        bucket: rand() < 0.55 ? 0 : 1,
        layer: 0,
      });
    }
  }
  // Near layer: 6x6 jittered grid over 512x512 (36 crisper gentle streaks).
  for (let gy = 0; gy < 6; gy++) {
    for (let gx = 0; gx < 6; gx++) {
      drops.push({
        u: (gx + 0.12 + rand() * 0.76) * (NEAR_TILE / 6),
        v: (gy + 0.12 + rand() * 0.76) * (NEAR_TILE / 6),
        length: 10.5 + rand() * 4.5,
        bucket: rand() < 0.45 ? 1 : 2,
        layer: 1,
      });
    }
  }
  return drops;
}

function buildSnowFlakes(): readonly SnowFlake[] {
  const rand = mulberry32(0x534e4f57); // 'SNOW'
  const flakes: SnowFlake[] = [];
  // Far layer: 5x5 jittered grid over 384x384 (25 smaller 6-spoke crystal stars).
  for (let gy = 0; gy < 5; gy++) {
    for (let gx = 0; gx < 5; gx++) {
      flakes.push({
        u: (gx + 0.14 + rand() * 0.72) * (FAR_TILE / 5),
        v: (gy + 0.14 + rand() * 0.72) * (FAR_TILE / 5),
        phase: rand() * Math.PI * 2,
        freq: 0.45 + rand() * 0.4,
        amp: 5 + rand() * 4,
        radius: 2.5 + rand() * 0.9,
        rot: rand() * Math.PI,
        spin: (rand() - 0.5) * 0.48,
        layer: 0,
      });
    }
  }
  // Near layer: 5x5 jittered grid over 512x512 (25 medium stylized 6-arm branched snowflakes).
  for (let gy = 0; gy < 5; gy++) {
    for (let gx = 0; gx < 5; gx++) {
      flakes.push({
        u: (gx + 0.14 + rand() * 0.72) * (NEAR_TILE / 5),
        v: (gy + 0.14 + rand() * 0.72) * (NEAR_TILE / 5),
        phase: rand() * Math.PI * 2,
        freq: 0.55 + rand() * 0.45,
        amp: 8 + rand() * 5,
        radius: 4.1 + rand() * 1.4,
        rot: rand() * Math.PI,
        spin: (rand() - 0.5) * 0.6,
        layer: 1,
      });
    }
  }
  return flakes;
}

const rainDrops = buildRainDrops();
const snowFlakes = buildSnowFlakes();

function wrap(value: number, period: number): number {
  const m = value % period;
  return m < 0 ? m + period : m;
}

/** Optional URL preview override (?weather=rain|snow|clear) for visual inspection without mutating simulation. */
export function parseWeatherPreview(search: string | undefined = globalThis.location?.search): WeatherKind | undefined {
  if (!search) return undefined;
  const value = new URLSearchParams(search).get('weather');
  return value === 'clear' || value === 'rain' || value === 'snow' ? value : undefined;
}

export function resolveWeatherKind(authoritative: Weather | undefined, preview?: WeatherKind): WeatherKind {
  return preview ?? authoritative?.kind ?? 'clear';
}

export function resolveDisplayedWeather(kind: WeatherKind, effects: WeatherEffectsChoice = 'changing'): WeatherKind {
  if (effects === 'alwaysSunny') return 'clear';
  if (effects === 'alwaysRainy') return 'rain';
  if (effects === 'alwaysSnowy') return 'snow';
  return kind;
}

export class WeatherOverlayPlayer {
  private shown: WeatherKind = 'clear';
  private opacity = 0;
  private lastNow?: number;
  private initialized = false;

  reset() {
    this.shown = 'clear';
    this.opacity = 0;
    this.lastNow = undefined;
    this.initialized = false;
  }

  /**
   * Paints programmatic rain or snow onto `ctx`. Returns true when another animation
   * frame is needed (precipitation visible or fading and reduced-motion is off).
   */
  draw(ctx: CanvasRenderingContext2D, options: WeatherDrawOptions): { animating: boolean; rendered: WeatherKind; opacity: number } {
    const { kind, enabled, night, reducedMotion, now, camera, width, height } = options;
    if (!enabled || width <= 0 || height <= 0) {
      this.shown = kind;
      this.opacity = kind === 'clear' ? 0 : 1;
      this.lastNow = undefined;
      this.initialized = true;
      return { animating: false, rendered: 'clear', opacity: 0 };
    }

    if (!this.initialized || reducedMotion) {
      this.shown = kind;
      this.opacity = kind === 'clear' ? 0 : 1;
      this.lastNow = reducedMotion ? undefined : now;
      this.initialized = true;
    } else {
      const dt = this.lastNow === undefined ? 0 : Math.max(0, Math.min(250, now - this.lastNow));
      this.lastNow = now;
      const step = dt / FADE_MS;
      if (kind === this.shown) {
        this.opacity = kind === 'clear' ? 0 : Math.min(1, this.opacity + step);
      } else if (this.shown === 'clear') {
        this.shown = kind;
        this.opacity = Math.min(1, step);
      } else {
        this.opacity = Math.max(0, this.opacity - step);
        if (this.opacity === 0) this.shown = kind;
      }
    }

    if (this.shown === 'clear' || this.opacity <= 0.005) {
      const transitioning = !reducedMotion && (kind !== 'clear' || this.shown !== kind);
      return { animating: transitioning, rendered: 'clear', opacity: 0 };
    }

    const t = reducedMotion ? 0 : now / 1000;
    ctx.save();
    if (this.shown === 'rain') {
      paintRain(ctx, t, this.opacity, night, camera, width, height);
    } else {
      paintSnow(ctx, t, this.opacity, night, camera, width, height);
    }
    ctx.restore();

    return {
      animating: !reducedMotion,
      rendered: this.shown,
      opacity: this.opacity,
    };
  }
}

function paintRain(
  ctx: CanvasRenderingContext2D,
  t: number,
  opacity: number,
  night: boolean,
  camera: Camera,
  width: number,
  height: number,
) {
  // Gentle, soft, nearly vertical streaks inspired by A-Train IV.
  // Batched into 3 alpha buckets (3 stroke calls total) for minimal frame cost.
  const tiles = [FAR_TILE, NEAR_TILE] as const;
  const speeds = [255, 365] as const;
  const slants = [-0.045, -0.065] as const;
  const parallaxes = [0.22, 0.42] as const;
  const alphas = night ? [0.22, 0.34, 0.48] : [0.34, 0.50, 0.66];
  const rgb = night ? '182, 212, 238' : '232, 242, 252';

  if (!night) {
    ctx.fillStyle = `rgba(${DAY_RAIN_SHADE_RGB}, ${(DAY_RAIN_SHADE_ALPHA * opacity).toFixed(3)})`;
    ctx.fillRect(0, 0, width, height);
  }

  ctx.lineWidth = 1;
  ctx.lineCap = 'round';

  for (let bucket = 0; bucket < 3; bucket++) {
    ctx.strokeStyle = `rgba(${rgb}, ${(alphas[bucket] * opacity).toFixed(3)})`;
    ctx.beginPath();
    for (const drop of rainDrops) {
      if (drop.bucket !== bucket) continue;
      const tile = tiles[drop.layer];
      const cols = Math.ceil(width / tile) + 2;
      const rows = Math.ceil(height / tile) + 2;
      const speed = speeds[drop.layer];
      const slant = slants[drop.layer];
      const parallax = parallaxes[drop.layer];
      const ox = wrap(-camera.x * camera.zoom * parallax + t * speed * slant, tile);
      const oy = wrap(-camera.y * camera.zoom * parallax + t * speed, tile);
      const baseX = wrap(drop.u + ox, tile) - tile;
      const baseY = wrap(drop.v + oy, tile) - tile;
      const dx = drop.length * slant;
      const dy = drop.length;
      for (let r = 0; r < rows; r++) {
        const y = baseY + r * tile;
        if (y + dy < 0 || y > height) continue;
        for (let c = 0; c < cols; c++) {
          const x = baseX + c * tile;
          if (x + 2 < 0 || x - 2 > width) continue;
          const px = Math.round(x) + 0.5;
          const py = Math.round(y);
          ctx.moveTo(px, py);
          ctx.lineTo(px + dx, py + dy);
        }
      }
    }
    ctx.stroke();
  }
}

const ARM_ANGLES = [0, Math.PI / 3, (2 * Math.PI) / 3] as const;
const BRANCH_OFFSET = 0.84; // ~48 degrees for delicate V-chevrons

function addSnowflakePath(ctx: CanvasRenderingContext2D, cx: number, cy: number, radius: number, angle: number, branched: boolean) {
  for (let i = 0; i < 3; i++) {
    const a = angle + ARM_ANGLES[i];
    const cos = Math.cos(a);
    const sin = Math.sin(a);
    const dx = cos * radius;
    const dy = sin * radius;
    ctx.moveTo(cx - dx, cy - dy);
    ctx.lineTo(cx + dx, cy + dy);

    if (branched) {
      const bDist = radius * 0.56;
      const bLen = radius * 0.34;
      const a1 = a + BRANCH_OFFSET;
      const a2 = a - BRANCH_OFFSET;
      const b1x = Math.cos(a1) * bLen;
      const b1y = Math.sin(a1) * bLen;
      const b2x = Math.cos(a2) * bLen;
      const b2y = Math.sin(a2) * bLen;

      // Positive arm V-chevron
      const px = cx + cos * bDist;
      const py = cy + sin * bDist;
      ctx.moveTo(px + b1x, py + b1y);
      ctx.lineTo(px, py);
      ctx.lineTo(px + b2x, py + b2y);

      // Opposite arm V-chevron
      const nx = cx - cos * bDist;
      const ny = cy - sin * bDist;
      ctx.moveTo(nx - b1x, ny - b1y);
      ctx.lineTo(nx, ny);
      ctx.lineTo(nx - b2x, ny - b2y);
    }
  }
}

function paintSnow(
  ctx: CanvasRenderingContext2D,
  t: number,
  opacity: number,
  night: boolean,
  camera: Camera,
  width: number,
  height: number,
) {
  // Gently drifting stylized 6-pointed snowflakes in 2 coprime depth layers.
  // Each layer builds one batched path and strokes twice: a soft cool-ice halo
  // (keeping white crystals crisp over pale winter snow ground) plus the bright crystal.
  const tiles = [FAR_TILE, NEAR_TILE] as const;
  const speeds = [20, 32] as const;
  const parallaxes = [0.20, 0.40] as const;
  const haloWidths = [1.7, 2.0] as const;
  const coreWidths = [0.8, 0.95] as const;
  const haloAlphas = night ? [0.14, 0.20] : [0.24, 0.36];
  const coreAlphas = night ? [0.56, 0.86] : [0.74, 0.94];
  const haloRgb = night ? '144, 192, 240' : '76, 114, 154';
  const coreRgb = night ? '238, 247, 255' : '255, 255, 255';

  ctx.lineCap = 'round';
  ctx.lineJoin = 'round';

  for (let layer = 0; layer < 2; layer++) {
    const tile = tiles[layer];
    const cols = Math.ceil(width / tile) + 2;
    const rows = Math.ceil(height / tile) + 2;
    const parallax = parallaxes[layer];
    const speed = speeds[layer];
    const branched = layer === 1;

    ctx.beginPath();
    for (const flake of snowFlakes) {
      if (flake.layer !== layer) continue;
      const sway = Math.sin(t * flake.freq + flake.phase) * flake.amp;
      const ox = wrap(-camera.x * camera.zoom * parallax, tile);
      const oy = wrap(-camera.y * camera.zoom * parallax + t * speed, tile);
      const baseX = wrap(flake.u + ox + sway, tile) - tile;
      const baseY = wrap(flake.v + oy, tile) - tile;
      const angle = flake.rot + t * flake.spin;
      const pad = flake.radius + 3;
      for (let r = 0; r < rows; r++) {
        const y = baseY + r * tile;
        if (y < -pad || y > height + pad) continue;
        for (let c = 0; c < cols; c++) {
          const x = baseX + c * tile;
          if (x < -pad || x > width + pad) continue;
          addSnowflakePath(ctx, x, y, flake.radius, angle, branched);
        }
      }
    }

    ctx.lineWidth = haloWidths[layer];
    ctx.strokeStyle = `rgba(${haloRgb}, ${(haloAlphas[layer] * opacity).toFixed(3)})`;
    ctx.stroke();

    ctx.lineWidth = coreWidths[layer];
    ctx.strokeStyle = `rgba(${coreRgb}, ${(coreAlphas[layer] * opacity).toFixed(3)})`;
    ctx.stroke();
  }
}
