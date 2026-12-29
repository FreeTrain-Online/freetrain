// The geometry of ScrollFrame.svelte's vertical scroll bar.
export const minimumThumb = 20;
export interface ScrollExtent { /** Visible height. */ client: number; /** Content height. */ scroll: number; top: number }

/** Whether the content is taller than its frame. Fractional layouts report up to a pixel too much. */
export const scrollable = ({ client, scroll }: Pick<ScrollExtent, 'client' | 'scroll'>) => client > 0 && scroll - client > 1;

/** The thumb's place on a track: as long as the visible share, but never too short to grab. */
export function scrollThumb({ client, scroll, top }: ScrollExtent, track: number): { offset: number; length: number } {
  const length = Math.min(track, Math.max(minimumThumb, track * client / scroll)), range = scroll - client;
  return { offset: range > 0 ? Math.min(1, Math.max(0, top / range)) * (track - length) : 0, length };
}

/** The scroll position that puts the thumb at an offset on the track. */
export function scrollTopAt(extent: ScrollExtent, track: number, offset: number): number {
  const free = track - scrollThumb(extent, track).length;
  return free > 0 ? Math.min(1, Math.max(0, offset / free)) * (extent.scroll - extent.client) : 0;
}
