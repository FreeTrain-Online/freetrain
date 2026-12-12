// P9-06 map view options (P9-D007, P9-D008, P9-D009).
//
// Source (stable ExAV core/views/map/MapView.cs, HeightCutWindow.cs, core/views/QuarterViewDrawer.cs,
// core/framework/GlobalOptions.cs):
// - Height cut: heightCutHeight starts at size.z-1 ("なし", no cut) and is drawn inclusively, 0..cut.
//   Menu labels are なし at the top level, 地表 at the water level and h-waterLevel otherwise.
// - OnMouseWheel steps one level per event whatever the delta: Win32 Delta<0 (DOM deltaY>0) raises.
//   The source ignores modifiers (P9-F004); the port uses Shift+wheel and Alt/Option with -/+/= (P9-D008),
//   and keeps the plain wheel for zoom and pan.
// - Drag scroll: a press starts a drag for every button; it pans while the truncated pointer distance from
//   the press exceeds 5 px, by (Ctrl?2:1)*(Shift?2:1) sampled at the press. A release that pans suppresses
//   the click; a release back within 5 px still clicks.
// - GlobalOptions.drawBoundingBox and hideTrees: application options, default false. The port keeps them in
//   localStorage (P9-D009), never world state.
// - Port addition: frameRate shows the developer frame meter (frame-meter.ts) over the map, default off,
//   kept with the source's debug option.
// Corrected (P9-F008): ExAV's drag reads AutoScrollPosition but writes the margin-adjusted scrollPos
// setter, so every successful drag also jumps 16 px left and 8 px up. The port pans by the pointer
// distance times the modifier factor only.

export interface MapViewOptions { boundingBoxes: boolean; hideTrees: boolean; frameRate: boolean }
export const mapViewOptionsKey = 'freetrain-online.map-view.v1';
export const defaultMapViewOptions: MapViewOptions = { boundingBoxes: false, hideTrees: false, frameRate: false };

/** Each field falls back to its source default (off) on its own when missing or invalid. */
export function resolveMapViewOptions(value: unknown): MapViewOptions {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof MapViewOptions, unknown>>;
  return {
    boundingBoxes: typeof v.boundingBoxes === 'boolean' ? v.boundingBoxes : false,
    hideTrees: typeof v.hideTrees === 'boolean' ? v.hideTrees : false,
    frameRate: typeof v.frameRate === 'boolean' ? v.frameRate : false,
  };
}
export function loadMapViewOptions(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): MapViewOptions {
  try { return resolveMapViewOptions(JSON.parse(storage?.getItem(mapViewOptionsKey) ?? 'null')); } catch { return { ...defaultMapViewOptions }; }
}
export function saveMapViewOptions(value: MapViewOptions, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(mapViewOptionsKey, JSON.stringify(resolveMapViewOptions(value))); return true; } catch { return false; /* Optional local presentation. */ }
}

// ---- Height cut ------------------------------------------------------------------------------

export type HeightCutLabel = { kind: 'none' } | { kind: 'surface' } | { kind: 'relative'; value: number };
/** HeightCutMenuItem: なし at size.z-1, 地表 at the water level, else height-waterLevel. */
export function heightCutLabel(height: number, levels: number, waterLevel: number): HeightCutLabel {
  if (height === levels - 1) return { kind: 'none' };
  const h = height - waterLevel;
  return h === 0 ? { kind: 'surface' } : { kind: 'relative', value: h };
}
/** The menu items, top (no cut) to bottom (level 0). */
export function heightCutLabels(levels: number, waterLevel: number): { height: number; label: HeightCutLabel }[] {
  return Array.from({ length: levels }, (_, i) => levels - 1 - i).map(height => ({ height, label: heightCutLabel(height, levels, waterLevel) }));
}
export function formatHeightCut(label: HeightCutLabel, text: { heightCutNone: string; heightCutSurface: string }): string {
  return label.kind === 'none' ? text.heightCutNone : label.kind === 'surface' ? text.heightCutSurface : String(label.value);
}
/**
 * Port addition (no ExAV counterpart): the map navigation's height-cut button shows the raw cut level as a
 * circled digit, ⓪ (U+24EA) then ①..⑳ (U+2460..U+2473); levels past 20 fall back to plain digits.
 */
export function heightCutGlyph(height: number): string {
  if (height === 0) return '⓪';
  return Number.isInteger(height) && height >= 1 && height <= 20 ? String.fromCodePoint(0x245F + height) : String(height);
}
/** drawer.heightCutHeight after one step; the source never leaves 0..size.z-1. */
export function stepHeightCut(cut: number, step: number, levels: number): number {
  return Math.min(levels - 1, Math.max(0, cut + Math.sign(step)));
}

type WheelInput = Pick<WheelEvent, 'deltaX' | 'deltaY' | 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>;
/**
 * Shift+wheel steps the cut by one level per event (P9-D008), whatever the magnitude (the source
 * OnMouseWheel tests only the sign). DOM deltaY>0 is Win32 Delta<0, which raises the cut. Browsers that
 * turn Shift+wheel into horizontal scrolling report the same turn as deltaX. Returns undefined when the
 * event is not a cut gesture (plain wheel zooms or pans; Ctrl/Cmd is pinch or page zoom), else -1, 0 or 1.
 */
export function heightCutWheelStep(event: WheelInput): -1 | 0 | 1 | undefined {
  if (!event.shiftKey || event.ctrlKey || event.metaKey || event.altKey) return undefined;
  const delta = event.deltaY || event.deltaX;
  return delta > 0 ? 1 : delta < 0 ? -1 : 0;
}

type KeyInput = Pick<KeyboardEvent, 'key' | 'code' | 'altKey' | 'ctrlKey' | 'metaKey'>;
/**
 * Alt/Option with - lowers and with + or = raises the cut (P9-D008, P9-Q007), by typed character or
 * physical key: macOS Option turns the typed character into – or ≠. Ctrl/Cmd stays browser page zoom.
 */
export function heightCutKeyStep(event: KeyInput): -1 | 1 | undefined {
  if (!event.altKey || event.ctrlKey || event.metaKey) return undefined;
  if (event.key === '-' || event.key === '−' || event.code === 'Minus' || event.code === 'NumpadSubtract') return -1;
  if (event.key === '+' || event.key === '=' || event.code === 'Equal' || event.code === 'NumpadAdd') return 1;
  return undefined;
}

export type MapKeyAction = 'cutDown' | 'cutUp' | 'zoomOut' | 'zoomIn';
/**
 * The map's step keys: Alt/Option steps the cut; plain - / + / = zoom; Ctrl/Cmd (browser page zoom) and
 * other modifiers are left to the browser (undefined).
 */
export function mapStepKey(event: KeyInput): MapKeyAction | undefined {
  const cut = heightCutKeyStep(event);
  if (cut) return cut < 0 ? 'cutDown' : 'cutUp';
  if (event.altKey || event.ctrlKey || event.metaKey) return undefined;
  if (event.key === '+' || event.key === '=') return 'zoomIn';
  if (event.key === '-' || event.key === '−') return 'zoomOut';
  return undefined;
}

// ---- Drag pan --------------------------------------------------------------------------------

export const panThreshold = 5;
/** dragAccel = (Ctrl?2:1)*(Shift?2:1), sampled when the button goes down. */
export function panAccel(event: Pick<PointerEvent, 'ctrlKey' | 'shiftKey'>): number {
  return (event.ctrlKey ? 2 : 1) * (event.shiftKey ? 2 : 1);
}
/** MapViewWindow.distance: the integer-truncated Euclidean distance. */
export function panDistance(a: { x: number; y: number }, b: { x: number; y: number }): number {
  return Math.trunc(Math.sqrt((a.x - b.x) ** 2 + (a.y - b.y) ** 2));
}
/**
 * scrollByDrag: pans only while the pointer is more than 5 px from the press, so moving back within
 * 5 px stops panning (the view stays where the last pan left it) and lets the release click. The
 * returned offset is in screen pixels; the map follows the pointer (scroll decreases by the offset).
 */
export function panStep(start: { x: number; y: number }, current: { x: number; y: number }, accel: number): { panned: boolean; dx: number; dy: number } {
  if (panDistance(start, current) <= panThreshold) return { panned: false, dx: 0, dy: 0 };
  return { panned: true, dx: (current.x - start.x) * accel, dy: (current.y - start.y) * accel };
}
