// Port addition (no ExAV counterpart): a developer frame meter for the map canvas, shown from the View
// panel beside ExAV's drawBoundingBox debug option. Local presentation only, never world state.
//
// The map's animation-frame loop runs at the display rate but repaints only when something changed, so a
// plain requestAnimationFrame counter would always report the display rate. The meter reports instead:
// - fps: map repaints per second (0 while the map is idle);
// - paintMs: mean MapRenderer.draw time per repaint (the canvas's own cost);
// - worstMs: the longest gap between animation frames, which includes main-thread work outside the
//   draw (incoming publications, scene preparation, UI updates): the stutter a player sees.

export interface FrameStats { fps: number; paintMs: number; worstMs: number }
/** Long enough to average a 5 Hz publication cycle twice, short enough to follow a change. */
export const frameMeterWindowMs = 500;

export class FrameMeter {
  private start?: number;
  private last?: number;
  private draws = 0;
  private paint = 0;
  private worst = 0;
  constructor(private windowMs = frameMeterWindowMs) {}
  /** Discard the open window, e.g. after the page was hidden and frames stopped. */
  reset() { this.start = this.last = undefined; this.draws = this.paint = this.worst = 0; }
  /** Records one map repaint that took `ms`. */
  draw(ms: number) { this.draws++; this.paint += ms; }
  /** Call at the start of each animation frame. Returns the statistics when a window closes. */
  frame(now: number): FrameStats | undefined {
    if (this.last !== undefined) this.worst = Math.max(this.worst, now - this.last);
    this.last = now;
    this.start ??= now;
    const elapsed = now - this.start;
    if (elapsed < this.windowMs) return;
    const stats = { fps: this.draws * 1000 / elapsed, paintMs: this.draws ? this.paint / this.draws : 0, worstMs: this.worst };
    this.start = now; this.draws = this.paint = this.worst = 0;
    return stats;
  }
}
