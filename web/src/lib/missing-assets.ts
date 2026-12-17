/** P10-10: content media that failed to load in this browser page while the server has the plugin. A
 * contribution whose picture is missing draws as a placeholder, a red X across each voxel it occupies, and
 * stays pickable (owner direction, 17 December); a sound plays as silence. The world itself is untouched;
 * the server and other browsers keep the object. Help → Installed plugins lists the entries so the
 * placeholder is explained, not silent.
 *
 * ExAV has no fallback either: `BitmapSurfaceLoader.load` (core/framework/graphics/SurfaceLoaders.cs, pinned
 * 883cf7d) calls `new Bitmap(fileName)` the first time a picture is drawn, so a missing or broken file throws
 * from the draw. The placeholder and the list are a port adaptation, recorded here. */
export type MissingAssetKind = 'picture' | 'sound';
/** unavailable: not served or the network failed. mismatch: bytes, hash or extent differ from the catalog.
 * decode: served intact but the browser could not decode it. */
export type MissingAssetReason = 'unavailable' | 'mismatch' | 'decode';
export interface MissingAsset {
  kind: MissingAssetKind;
  /** The content set, or 'core' for the port's own effects. */
  packId: string;
  pluginId?: string;
  /** The contribution drawn as a placeholder (render recipe id), or the silent sound's id. */
  contributionId: string;
  url: string;
  reason: MissingAssetReason;
}

export class MediaLoadError extends Error {
  constructor(readonly reason: MissingAssetReason, message: string) { super(message); }
}
/** Network errors (fetch rejects with TypeError) and unserved files are unavailable; other errors are decode
 * failures unless the loader classified them. */
export function failureReason(error: unknown): MissingAssetReason {
  if (error instanceof MediaLoadError) return error.reason;
  return error instanceof TypeError ? 'unavailable' : 'decode';
}

const key = (a: Pick<MissingAsset, 'kind' | 'packId' | 'contributionId' | 'url'>) => [a.kind, a.packId, a.contributionId, a.url].join('\n');

export class MissingAssets {
  private entries = new Map<string, MissingAsset>();
  private listeners = new Set<(entries: readonly MissingAsset[]) => void>();
  private snapshot: readonly MissingAsset[] = [];
  report(entry: MissingAsset) {
    const k = key(entry), previous = this.entries.get(k);
    if (previous && previous.reason === entry.reason && previous.pluginId === entry.pluginId) return;
    this.entries.set(k, { ...entry }); this.changed();
  }
  /** A later successful load of the same media clears its entries (a transient network failure). */
  loaded(url: string) {
    let removed = false;
    for (const [k, entry] of this.entries) if (entry.url === url) { this.entries.delete(k); removed = true; }
    if (removed) this.changed();
  }
  get list(): readonly MissingAsset[] { return this.snapshot; }
  subscribe(listener: (entries: readonly MissingAsset[]) => void): () => void {
    this.listeners.add(listener); listener(this.snapshot);
    return () => { this.listeners.delete(listener); };
  }
  clear() { if (this.entries.size) { this.entries.clear(); this.changed(); } }
  private changed() {
    this.snapshot = [...this.entries.values()].sort((a, b) =>
      a.packId.localeCompare(b.packId) || a.contributionId.localeCompare(b.contributionId) || a.url.localeCompare(b.url));
    for (const listener of this.listeners) listener(this.snapshot);
  }
}
/** The page-wide registry: every RecipeImageCache and audio player reports here. */
export const missingAssets = new MissingAssets();
