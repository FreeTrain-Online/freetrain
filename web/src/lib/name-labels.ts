// P9-14 station and train names on the map: ExAV ConfigDialog's 全般 check boxes (drawStationNames,
// drawTrainNames) and its フォント tab (fontselectStation/fontselectTrain, FontDialog, the black sample labels).
//
// Source (stable ExAV core/framework/GlobalOptions.cs, FontOptions.cs, ConfigDialog.cs, core/views/QuarterViewDrawer.cs):
// - drawStationNames defaults true, drawTrainNames false; both application options, redrawing the world on change.
// - fontstringStationNames "ＭＳ Ｐゴシック, 10pt", fontstringTrainNames "ＭＳ Ｐゴシック, 8pt" (a proportional Japanese
//   sans serif); colorvalueStationNames 0x00ffffff, colorvalueTrainNames 0x00ffff00.
// - Each FontDialog has MinSize 8, MaxSize 16 (points), ShowColor and no vertical fonts.
// - Names are drawn with a one-pixel black shadow, then the colour.
// Adapted (P9-14-A02): browsers have no portable installed-font list, so the family is one of three generic families
// (MS P Gothic → sans serif) without style or effects; the size stays in points within the FontDialog range.
// Corrected (P9-14-F001): ExAV stores both colours with a zero alpha byte, and Color.FromArgb keeps it, so ExAV's
// default brushes are fully transparent and only the black shadow shows until a colour is picked in the FontDialog
// (which returns an opaque colour). The port draws the intended opaque white and yellow (FontOptions' own
// Color.White and Color.Yellow).

export const labelFonts = ['sans-serif', 'serif', 'monospace'] as const;
export type LabelFont = typeof labelFonts[number];
export interface NameLabels { visible: boolean; font: LabelFont; size: number; color: string }
/** FontDialog MinSize/MaxSize, in points. */
export const labelSizeRange = { min: 8, max: 16 } as const;

export function validLabelSize(value: unknown): value is number {
  return Number.isInteger(value) && (value as number) >= labelSizeRange.min && (value as number) <= labelSizeRange.max;
}

/** Each field falls back to its own default when missing or invalid. */
export function resolveNameLabels(value: unknown, defaults: NameLabels): NameLabels {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof NameLabels, unknown>>;
  return {
    visible: typeof v.visible === 'boolean' ? v.visible : defaults.visible,
    font: labelFonts.includes(v.font as LabelFont) ? v.font as LabelFont : defaults.font,
    size: validLabelSize(v.size) ? v.size : defaults.size,
    color: typeof v.color === 'string' && /^#[0-9a-f]{6}$/i.test(v.color) ? v.color : defaults.color,
  };
}

/**
 * Reads the current record; with none, the visibility, family and colour of the earlier (v1, CSS pixel) record carry
 * over while the size takes the source default, since a v1 size was almost always the old 12 px default.
 */
export function loadNameLabels(key: string, legacyKey: string, defaults: NameLabels,
  storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): NameLabels {
  try {
    const saved = JSON.parse(storage?.getItem(key) ?? 'null');
    if (saved !== null) return resolveNameLabels(saved, defaults);
    const legacy = JSON.parse(storage?.getItem(legacyKey) ?? 'null');
    return resolveNameLabels(legacy && typeof legacy === 'object' ? { ...legacy, size: undefined } : null, defaults);
  } catch { return { ...defaults }; }
}

export function saveNameLabels(key: string, value: NameLabels, defaults: NameLabels,
  storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(key, JSON.stringify(resolveNameLabels(value, defaults))); return !!storage; } catch { return false; /* Optional local presentation. */ }
}

/** Canvas/CSS font for a label: the size is in points, as in the source FontDialog. */
export const labelFont = (labels: Pick<NameLabels, 'size' | 'font'>) => `${labels.size}pt ${labels.font}`;
/** CSS pixel height of a point size (1 pt = 4/3 CSS px). */
export const labelPixels = (size: number) => size * 4 / 3;
