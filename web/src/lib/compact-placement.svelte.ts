// On a phone the map, the building catalog and the task card take turns. The catalog opens over the
// whole map. Once an object is picked it shrinks to a strip naming that object, above a bar with the
// review line, Confirm and Cancel. The strip opens the catalog again, or the task card's options.
// The card stays mounted throughout, so its options, target and quote survive every change.
import { MediaQuery } from 'svelte/reactivity';
import type { Tool } from './game-ui.ts';

/** style.css's narrow (639px) breakpoint, and its short (600px) one for a phone held sideways;
 * a short desktop window keeps its panels, which stand beside the map. */
const phone = new MediaQuery('(max-width: 639px), (max-height: 600px) and (pointer: coarse)', false);
/** panels: the catalog if it is open, else the task card. bar: the map, with the placement bar.
 * options: the map, with the whole task card. The catalog is a strip in the last two. */
let stage = $state<'panels' | 'bar' | 'options'>('panels');

export const compactPlacement = {
  /** The layout uses these stages at all. */
  get available() { return phone.current; },
  /** The task card is only its review and buttons now. */
  get active() { return stage === 'bar' && phone.current; },
  /** An open catalog is only its strip now. */
  get minimized() { return stage !== 'panels' && phone.current; },
  start() { stage = 'bar'; },
  options() { stage = 'options'; },
  stop() { stage = 'panels'; },
};

/** Tools that place something. Inspect, removal and terrain keep their cards. */
export const placesObjects = (tool: Tool) => tool !== 'inspect' && tool !== 'remove' && tool !== 'terrain';
