// Land value inspection heatmap (beyond ExAV: LandValueInspector's MapOverlay/drawVoxel is
// commented out in the source, so the original only had the status-bar readout).
//
// The scale is fixed rather than relative to the current maximum, so colors keep their
// meaning as a city grows and can be compared between worlds. ExAV's value is
// (int)Math.Pow(q, 0.3)*10 (CityHeat.Value), always a multiple of 10. The 0.3 power
// compresses the heat field strongly. Measured steady states of the ported diffusion
// (Alpha 0.24, Diffusion 0.99, bare rho 0.8) for one station, by passengers per
// 10-hour update:
//   1,000 → 140 at the station, 90 three cells out, 50 at eight
//   5,000 → 230 / 140 / 80
//  20,000 → 360 / 220 / 130 (a major hub)
//  50,000 → 470 / 290 / 170
// A 96-day saved city peaked at 190 (median 60). Bands therefore widen by 10 each step
// and the darkest band starts at a major hub's core. Road cells (rho 0.999) retain heat
// and can sit at the top band along busy corridors.
import type {LandValueMap} from '../generated/contracts.ts';

/** Inclusive lower bound of each band after the unvalued band 0. */
export const landValueThresholds = [10, 30, 60, 100, 150, 210, 280, 360] as const;
/** Band 0 (no value) is a neutral paper tone; bands 1–8 run from pale pink to deep red. */
export const landValueColors = [
  [244, 239, 230], [253, 224, 210], [252, 187, 161], [252, 146, 114], [251, 106, 74],
  [239, 59, 44], [203, 24, 29], [165, 15, 21], [103, 0, 13],
] as const satisfies readonly (readonly [number, number, number])[];

export function landValueBand(value: number): number {
  let band = 0;
  while (band < landValueThresholds.length && value >= landValueThresholds[band]) band++;
  return band;
}

export const landValueHex = (band: number) => '#' + landValueColors[band].map(n => n.toString(16).padStart(2, '0')).join('');

/** Legend rows: [min, max] in displayed land value; max is undefined for the open top band. */
export function landValueLegend(): {band: number; min: number; max?: number; color: string}[] {
  return landValueColors.map((_, band) => ({
    band,
    min: band === 0 ? 0 : landValueThresholds[band - 1],
    // Values are multiples of 10, so a band ends 10 below the next threshold.
    max: band === 0 ? 0 : band < landValueThresholds.length ? landValueThresholds[band] - 10 : undefined,
    color: landValueHex(band),
  }));
}

/** Banded per-column values for the renderer; key changes only when some band changes. */
export interface LandValueOverlay {
  readonly width: number;
  readonly height: number;
  readonly bands: Uint8Array;
  readonly key: string;
}

export function landValueOverlay(map: LandValueMap, previous?: LandValueOverlay): LandValueOverlay {
  const bands = new Uint8Array(map.values.length);
  for (let i = 0; i < bands.length; i++) bands[i] = landValueBand(map.values[i]);
  // Reuse the previous overlay when nothing visible changed, so the scene is not rebuilt.
  if (previous && previous.width === map.horizontalSize && previous.height === map.verticalSize &&
    previous.bands.length === bands.length && previous.bands.every((b, i) => b === bands[i])) return previous;
  return {width: map.horizontalSize, height: map.verticalSize, bands, key: `${map.query.expectedWorldEpoch}/${map.observedRevision}/${map.observedMinute}`};
}

/**
 * The band color lit like a mountain face (MountainVoxel's ColorMap light vector), so
 * slopes stay readable once trees, buildings and textures are hidden. Flat ground is
 * unshaded.
 */
export function landValueShade(band: number, corners?: {ne: number; se: number; sw: number; nw: number}): string {
  const rgb = landValueColors[band];
  if (!corners) return landValueHex(band);
  const dv = corners.sw - corners.ne, dh = corners.se - corners.nw;
  const light = (dh: number, dv: number) => Math.abs(80 * (dh - dv) - 20 * (dh + dv) + 2560) / Math.sqrt((dh * dh + dv * dv + 512) * 2 * (6400 + 400 + 6400));
  const factor = Math.min(1.2, Math.max(.65, light(dh, dv) / light(0, 0)));
  return '#' + rgb.map(n => Math.min(255, Math.round(n * factor)).toString(16).padStart(2, '0')).join('');
}
