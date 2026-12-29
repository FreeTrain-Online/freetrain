// On a phone the catalog and the task card cover most of the map. Once an object is picked for
// placement they give way to a bar along the bottom edge: the review line, Confirm and Cancel.
// The card stays mounted behind the bar, so its options, target and quote survive the change.
import { MediaQuery } from 'svelte/reactivity';
import type { Tool } from './game-ui.ts';

/** style.css's narrow (639px) breakpoint, and its short (600px) one for a phone held sideways;
 * a short desktop window keeps its panels, which stand beside the map. */
const phone = new MediaQuery('(max-width: 639px), (max-height: 600px) and (pointer: coarse)', false);
let picked = $state(false);

export const compactPlacement = {
  /** The layout uses the bar at all. */
  get available() { return phone.current; },
  /** The panels are hidden behind the bar now. */
  get active() { return picked && phone.current; },
  start() { picked = true; },
  stop() { picked = false; },
};

/** Tools that place something. Inspect, removal and terrain keep their cards. */
export const placesObjects = (tool: Tool) => tool !== 'inspect' && tool !== 'remove' && tool !== 'terrain';
