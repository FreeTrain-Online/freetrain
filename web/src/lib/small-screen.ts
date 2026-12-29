import { MediaQuery } from 'svelte/reactivity';

/** The layouts where a tool card shares little height with the map: style.css's narrow (639px) and short (600px) breakpoints. */
export const smallScreen = new MediaQuery('(max-width: 639px), (max-height: 600px)', false);
