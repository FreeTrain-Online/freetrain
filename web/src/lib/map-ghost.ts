// The translucent art a construction tool shows before the click, as ExAV's controllers draw with
// drawAlpha. One ghost belongs to one tool; it prepares its scene again when its key changes.
import type { ReadyScene, View } from './content-recipes.ts';

const ids = new WeakMap<object, number>();
let lastId = 0;
/** A stable name for one quote. A quote can hold thousands of cells, too many to serialize on every frame. */
export function previewId(preview: object): number {
  let id = ids.get(preview);
  if (id === undefined) ids.set(preview, id = ++lastId);
  return id;
}

export class MapGhost {
  private key = '';
  private scene?: ReadyScene;
  private pending = false;
  constructor(private invalidate: () => void) {}
  /** Sprites shown now: none before the art is ready. */
  get size(): number { return this.scene?.layers.length ?? 0; }
  get ready(): boolean { return this.scene !== undefined; }
  /** The art stands in for the tool's outline. Art still loading counts, so that the outline does not
   * flash at every move of the pointer; art that cannot be prepared leaves the outline to do the work. */
  get covers(): boolean { return this.pending || this.size > 0; }
  /** An empty key shows nothing. See `covers` for art that cannot be prepared. */
  update(key: string, prepare: () => Promise<ReadyScene | undefined>) {
    if (key === this.key) return;
    this.key = key;
    this.scene = undefined;
    this.pending = !!key;
    if (!key) return;
    const settle = (scene?: ReadyScene) => { if (this.key === key) { this.scene = scene; this.pending = false; this.invalidate(); } };
    void prepare().then(settle, () => settle());
  }
  draw(ctx: CanvasRenderingContext2D, view: View, width: number, height: number) {
    if (!this.scene?.layers.length) return;
    // The layers are in drawing order already. An area can hold tens of thousands: skip those off screen.
    const visible = this.scene.layers.filter(({ position: [x, y, z], frame }) => {
      if (!frame.rectangle || !frame.anchor) return true;
      const left = view.x + (16 * (x + y) - frame.anchor[0]) * view.zoom, top = view.y + (8 * (y - x) - 16 * z - frame.anchor[1]) * view.zoom;
      return left < width && top < height && left + frame.rectangle[2] * view.zoom > 0 && top + frame.rectangle[3] * view.zoom > 0;
    });
    ctx.save();
    ctx.globalAlpha = .55;
    this.scene.draw(ctx, view, undefined, visible);
    ctx.restore();
  }
}
