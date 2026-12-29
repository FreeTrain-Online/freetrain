<script module lang="ts">
  // Vector traces of ExAV's toolbar bitmaps (core/res/Toolbar.bmp, ten 16×15 icons, and
  // core/res/DayNight.bmp, three 16×15 icons; LGPL, ExAV 2.1.1.12 @ 883cf7d81cf4). Each
  // keeps the source pixel grid as its
  // viewBox; pixel staircases are drawn as diagonals and curves. Black pixels use
  // currentColor; the source's mid-grey (#808080) is currentColor at half opacity over the
  // button, or white at half opacity over black. Icons marked port-drawn have no ExAV art
  // and are drawn in the same grid (owner directions 8 and 29 December).
  export const toolIconNames = ['track', 'slope', 'station', 'accessory', 'trainPlacement', 'trainTrading', 'trainDiagram', 'terrain', 'buildings', 'bulldozer', 'land', 'road', 'inspect', 'signal', 'speed', 'car', 'roadAccessory', 'platform', 'passage', 'landTrade', 'fence', 'stadium', 'followClock', 'alwaysDay', 'alwaysNight', 'players', 'minimap', 'rain', 'snow'] as const;
  export type ToolIconName = typeof toolIconNames[number];
  export const isToolIconName = (value: string): value is ToolIconName => (toolIconNames as readonly string[]).includes(value);
</script>
<script lang="ts">
  let { name }: { name: ToolIconName } = $props();
</script>
<svg viewBox="0 0 16 15" fill="currentColor" aria-hidden="true" focusable="false" data-icon={name}>
  {#if name === 'track'}<!-- Toolbar.bmp #0 -->
    <path d="M4 0h2v15H4zM10 0h2v15h-2zM3 1h10v1H3zM3 4h10v1H3zM3 7h10v1H3zM3 10h10v1H3zM3 13h10v1H3z"/>
  {:else if name === 'slope'}<!-- Toolbar.bmp #1 -->
    <path d="M0 10 14 3h2v4L2 14H0z"/><path fill-rule="evenodd" d="M11 8.5 14 7v7h-3zM12 10h1v1h-1zM12 12h1v1h-1zM5 11.5l3-1.5v4H5zM6 12h1v1H6z"/>
  {:else if name === 'station'}<!-- Toolbar.bmp #2 -->
    <path d="M5.5.6 9 4H2z"/><path fill-rule="evenodd" d="M3 4h5v3H3zM4 5h1v2H4z"/><path d="M1 7h14v3H1zM0 11h16v1H0zM0 13h16v1H0zM2 12h1v1H2zM5 12h1v1H5zM8 12h1v1H8zM11 12h1v1h-1zM14 12h1v1h-1z"/>
  {:else if name === 'accessory'}<!-- Toolbar.bmp #3 -->
    <path fill-rule="evenodd" d="M2 2a1 1 0 0 1 1-1h1a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1zM3 3.5a.5.5 0 1 0 1 0 .5.5 0 1 0-1 0zM3 5.5a.5.5 0 1 0 1 0 .5.5 0 1 0-1 0z"/><path d="M3 8h1v6H3z"/><path fill-rule="evenodd" d="M7 11V7l2-2h4l2 2v4zM8 8v1h2V8zM12 8v1h2V8z"/><path d="M8 11h1v3H8zM13 11h1v3h-1z"/>
  {:else if name === 'trainPlacement'}<!-- Toolbar.bmp #4 -->
    <path d="M6 0h4v2.4H6z"/><path fill="none" stroke="currentColor" stroke-width="1.1" d="M2.34 10.5A6 6 0 1 1 13.66 10.5"/><g transform="translate(4 0)"><path fill-rule="evenodd" d="M0 7.6Q0 6 2 6h4q2 0 2 1.6V13q0 1-1 1H1q-1 0-1-1zM1 8h6v2H5v1H3v-1H1z"/><path fill="currentColor" fill-opacity=".5" d="M2 8h1v2H2zM5 8h1v2H5z"/><circle fill="#fff" fill-opacity=".55" cx="1.5" cy="12.5" r=".55"/><circle fill="#fff" fill-opacity=".55" cx="6.5" cy="12.5" r=".55"/><path d="M1 14h1v1H1zM6 14h1v1H6z"/></g>
  {:else if name === 'trainTrading'}<!-- Toolbar.bmp #5 -->
    <path fill="none" stroke="currentColor" d="M1 .3 3.5 4 6 .3M3.5 4v5.5M1 5.5h5M1 7.5h5"/><g transform="translate(8 0)"><path fill-rule="evenodd" d="M0 7.6Q0 6 2 6h4q2 0 2 1.6V13q0 1-1 1H1q-1 0-1-1zM1 8h6v2H5v1H3v-1H1z"/><path fill="currentColor" fill-opacity=".5" d="M2 8h1v2H2zM5 8h1v2H5z"/><circle fill="#fff" fill-opacity=".55" cx="1.5" cy="12.5" r=".55"/><circle fill="#fff" fill-opacity=".55" cx="6.5" cy="12.5" r=".55"/><path d="M1 14h1v1H1zM6 14h1v1H6z"/></g>
  {:else if name === 'trainDiagram'}<!-- Toolbar.bmp #6 -->
    <circle fill="none" stroke="currentColor" cx="4.5" cy="4.5" r="4"/><path fill="none" stroke="currentColor" d="M4.5 2v2.5H7"/><g transform="translate(8 0)"><path fill-rule="evenodd" d="M0 7.6Q0 6 2 6h4q2 0 2 1.6V13q0 1-1 1H1q-1 0-1-1zM1 8h6v2H5v1H3v-1H1z"/><path fill="currentColor" fill-opacity=".5" d="M2 8h1v2H2zM5 8h1v2H5z"/><circle fill="#fff" fill-opacity=".55" cx="1.5" cy="12.5" r=".55"/><circle fill="#fff" fill-opacity=".55" cx="6.5" cy="12.5" r=".55"/><path d="M1 14h1v1H1zM6 14h1v1H6z"/></g>
  {:else if name === 'terrain'}<!-- Toolbar.bmp #7 -->
    <path d="M4.5 0 7 3H2zM4 3h1v3H4zM12 9h1v3h-1zM10 12h5l-2.5 3z"/><path fill="none" stroke="currentColor" stroke-opacity=".5" d="M1 7.5 8 4.5l7 3-7 3z"/>
  {:else if name === 'buildings'}<!-- Toolbar.bmp #8 -->
    <path d="M12 0h1v1.5L10 4.5V6H8V4zM11 4h4v1h-4z"/><path fill="currentColor" fill-opacity=".5" d="M12 2h1v2h-1z"/><path fill-rule="evenodd" d="M3 6h10v9H3zM4 7h2v2H4zM7 7h2v2H7zM10 7h2v2h-2zM4 10h2v2H4zM7 10h2v2H7zM10 10h2v2h-2z"/><path fill="currentColor" fill-opacity=".5" d="M4 7h1v2H4zM7 7h1v2H7zM10 7h1v2h-1zM4 10h1v2H4zM7 10h1v2H7zM10 10h1v2h-1z"/><path fill="#fff" fill-opacity=".55" d="M9 13h2v2H9z"/>
  {:else if name === 'bulldozer'}<!-- Toolbar.bmp #9 -->
    <path d="M10 4h5l1 1v1H9V5zM10 6h1v2h-1zM13 6h2v2h-2zM3 8h13v2H3zM1 10h3v2H1zM4 7h1v1H4z"/><rect x="4" y="10" width="12" height="3" rx="1.5"/><path fill="#fff" fill-opacity=".55" d="M5 10h1v1H5zM7 10h1v1H7zM9 10h1v1H9zM11 10h1v1h-1zM13 10h1v1h-1zM6 11h1v1H6zM8 11h1v1H8zM10 11h1v1h-1zM12 11h1v1h-1z"/><path fill="none" stroke="currentColor" d="M.5 7l1 1.5v2.5l-1 2"/>
  {:else if name === 'land'}<!-- Port-drawn: two Japanese cedars (sugi). -->
    <path d="M3.70 0.00C4.85 1.44 5.51 3.60 5.84 5.40L5.35 6.00C6.34 7.80 7.00 9.60 7.00 11.04L4.69 12.00V15H2.71V12L0.40 11.04C0.40 9.60 1.06 7.80 2.05 6.00L1.55 5.40C1.88 3.60 2.54 1.44 3.70 0.00zM10.60 3.00C11.62 4.15 12.20 5.88 12.49 7.32L12.05 7.80C12.92 9.24 13.50 10.68 13.50 11.83L11.47 12.60V15H9.73V12.6L7.70 11.83C7.70 10.68 8.28 9.24 9.15 7.80L8.72 7.32C9.00 5.88 9.58 4.15 10.60 3.00z"/>
  {:else if name === 'road'}<!-- Port-drawn: no ExAV art. -->
    <path d="M3 0h1.5v15H3zM11.5 0h1.5v15h-1.5zM7.25 .5h1.5v2h-1.5zM7.25 4.5h1.5v2h-1.5zM7.25 8.5h1.5v2h-1.5zM7.25 12.5h1.5v2h-1.5z"/>
  {:else if name === 'inspect'}<!-- Port-drawn: no ExAV art. -->
    <path fill="#fff" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round" transform="translate(2.3 .1) scale(.655)" d="M4.5 11.5V1.5Q4.5.5 5.5.5h1q1 0 1 1v4h2q1 0 1 1h2q1 0 1 1h2q1 0 1 1v7l-2 3v3h-9v-3l-5-6v-2q0-1 1-1h1l2 2zM7.5 5.5V10M10.5 6.5V10M13.5 7.5V10"/>
  {:else if name === 'signal'}<!-- Port-drawn: a three-light signal on its post. -->
    <path fill-rule="evenodd" d="M5 1.5A1.5 1.5 0 0 1 6.5 0h3A1.5 1.5 0 0 1 11 1.5v7A1.5 1.5 0 0 1 9.5 10h-3A1.5 1.5 0 0 1 5 8.5zM6.9 2a1.1 1.1 0 1 0 2.2 0 1.1 1.1 0 1 0-2.2 0zM6.9 5a1.1 1.1 0 1 0 2.2 0 1.1 1.1 0 1 0-2.2 0zM6.9 8a1.1 1.1 0 1 0 2.2 0 1.1 1.1 0 1 0-2.2 0z"/><path d="M7.3 10h1.4v3.5H7.3zM4.5 13.5h7V15h-7z"/>
  {:else if name === 'speed'}<!-- Port-drawn: the map's speed-limit triangle over track. -->
    <path fill-rule="evenodd" d="M8 0l5.5 9.5h-11zM7.3 3.2h1.4l-.3 3.3h-.8zM7.3 7.2h1.4v1.3H7.3z"/><path d="M0 11h16v1H0zM0 14h16v1H0zM2 10.5h1.2V15H2zM5.6 10.5h1.2V15H5.6zM9.2 10.5h1.2V15H9.2zM12.8 10.5H14V15h-1.2z"/>
  {:else if name === 'car'}<!-- Port-drawn: a car from the side. -->
    <path fill-rule="evenodd" d="M4.5 3h5.2q.8 0 1.3.6L13 6.5l2 .5q1 .3 1 1.3V11H0V8.2q0-1 .9-1.3L2.4 6.5 3.3 3.8Q3.6 3 4.5 3zM4.7 4.2 3.9 6.5H6.8V4.2zM8 4.2v2.3h3.5L9.9 4.2z"/><circle cx="3.8" cy="11.2" r="1.9"/><circle cx="12.2" cy="11.2" r="1.9"/><circle fill="#fff" fill-opacity=".55" cx="3.8" cy="11.2" r=".7"/><circle fill="#fff" fill-opacity=".55" cx="12.2" cy="11.2" r=".7"/>
  {:else if name === 'roadAccessory'}<!-- Port-drawn: a bus stop: a round sign on its pole beside a roofed shelter. -->
    <path fill-rule="evenodd" d="M3 0a3 3 0 1 1 0 6 3 3 0 0 1 0-6zM1.6 2.300h2.800v1.400H1.600z"/><path d="M2.4 6h1.2v7.500H2.400zM6 3h10v1.500H6zM7 4.500h1.200v9H7zM13.800 4.500H15v9h-1.200zM8.200 9h5.600v1.300H8.200zM0 13.500h16V15H0z"/>
  {:else if name === 'platform'}<!-- Port-drawn: the station icon's platform under a canopy. -->
    <path d="M1 2h14v1.5H1zM3.5 3.5h1.2V8H3.5zM11.3 3.5h1.2V8h-1.2zM1 8h14v2.5H1zM0 11.5h16v1H0zM0 14h16v1H0zM2 12.5h1V14H2zM5 12.5h1V14H5zM8 12.5h1V14H8zM11 12.5h1V14h-1zM14 12.5h1V14h-1z"/>
  {:else if name === 'passage'}<!-- Port-drawn: a footbridge with stairs on both sides. -->
    <path fill-rule="evenodd" d="M3 1h10v5H3zM4.5 2.5h1.5v1.5H4.5zM7.250 2.5h1.5v1.5h-1.5zM10 2.5h1.5v1.5H10z"/><path fill="none" stroke="currentColor" stroke-width="1.3" d="M3.3 5.5v2H1.9v2.5H.6V15M12.7 5.5v2h1.4v2.5h1.3V15"/><path d="M4 6h1.2v9H4zM10.8 6H12v9h-1.2zM5.2 12h5.6v1H5.2zM5.2 14h5.6v1H5.2z"/>
  {:else if name === 'landTrade'}<!-- Port-drawn: a yen sign over a plot of land. -->
    <path fill-opacity=".5" d="M8 7l8 4-8 4-8-4z"/><path fill="none" stroke="currentColor" stroke-width="1.5" d="M4.5.500 8 5l3.5-4.5M8 5v6.5M4.8 6h6.4M4.8 8.3h6.4"/>
  {:else if name === 'fence'}<!-- Port-drawn: a picket fence. -->
    <path d="M1 3.5 2.5 1.5 4 3.5V14H1zM6.5 3.5 8 1.5l1.5 2V14h-3zM12 3.5l1.5-2 1.5 2V14h-3zM0 5.5h16V7H0zM0 10h16v1.5H0z"/>
  {:else if name === 'stadium'}<!-- Port-drawn: a pitch inside its stands. -->
    <path fill-rule="evenodd" d="M4 1h8l4 4v5l-4 4H4l-4-4V5zM4.5 3.5 2.5 5.5v4l2 2h7l2-2v-4l-2-2z"/><path fill="none" stroke="currentColor" stroke-width=".9" d="M8 3.5v8"/><circle fill="none" stroke="currentColor" stroke-width=".9" cx="8" cy="7.5" r="1.7"/>
  {:else if name === 'followClock'}<!-- DayNight.bmp #0 -->
    <path d="M15 0h1v15H0z"/><circle fill="#fff" stroke="currentColor" stroke-opacity=".5" stroke-width=".6" cx="4.5" cy="4.5" r="2.3"/><path fill="none" stroke="currentColor" d="M4.5 0v1.6M4.5 7.4V9M0 4.5h1.6M7.4 4.5H9M1.2 1.2l1.4 1.4M6.4 6.4l1.4 1.4M7.8 1.2 6.4 2.6M2.6 6.4 1.2 7.8"/><path fill="#fff" d="M7.31 9.92A3.8 3.8 0 1 0 12.47 5.5A3.4 3.4 0 0 1 7.31 9.92Z"/>
  {:else if name === 'alwaysDay'}<!-- DayNight.bmp #1 (rays drawn as lines, matching followClock's sun) -->
    <path fill="none" stroke="currentColor" stroke-width="1.4" d="M8 .3v2.5M8 12.2v2.5M.8 7.5h2.5M12.7 7.5h2.5M2.91 2.41l1.77 1.77M11.32 10.82l1.77 1.77M13.09 2.41l-1.77 1.77M4.68 10.82l-1.77 1.77"/><circle fill="#fff" stroke="currentColor" stroke-opacity=".5" stroke-width=".9" cx="8" cy="7.5" r="3.7"/>
  {:else if name === 'alwaysNight'}<!-- DayNight.bmp #2 -->
    <path d="M0 0h16v15H0z"/><path fill="#fff" d="M3.5 1.2 4 3l1.8.5L4 4l-.5 1.8L3 4l-1.8-.5L3 3z"/><path fill="#fff" d="M4.63 10.23A5.3 5.3 0 1 0 11.7 3.53A4.9 4.9 0 0 1 4.63 10.23Z"/>
  {:else if name === 'players'}<!-- Port-drawn: the session's connected-players indicator. -->
    <path fill-opacity=".5" d="M11 1.2a2.3 2.3 0 1 1 0 4.6 2.3 2.3 0 0 1 0-4.6zM12.2 13.5V12A6 6 0 0 0 10 7.3 4.4 4.4 0 0 1 15.6 11.6v1.9z"/>
    <circle cx="5.8" cy="4.2" r="2.8"/><path d="M.4 14.5v-1.7a5.4 5.4 0 0 1 10.8 0v1.7z"/>
  {:else if name === 'minimap'}<!-- Port-drawn: the minimap toggle, a tri-folded paper map with a route; the middle panel is shaded as the fold. -->
    <path fill="#fff" stroke="currentColor" stroke-linejoin="round" d="M.5 2.5 5.5.5l5 2 5-2v12l-5 2-5-2-5 2z"/><path fill-opacity=".3" d="M5.5.5l5 2v12l-5-2z"/><path fill="none" stroke="currentColor" stroke-linejoin="round" d="M5.5.5v12M10.5 2.5v12"/><path fill="none" stroke="currentColor" stroke-width=".9" stroke-linecap="round" stroke-linejoin="round" d="M2.6 11 4 7.4l4 2.2 5.2-4.4"/>
  {:else if name === 'rain'}<!-- Port-drawn: gentle cloud with three soft rain streaks. -->
    <path d="M4.5 9h7.5a2.7 2.7 0 0 0 .3-5.38A4 4 0 0 0 4.6 4.4 2.3 2.3 0 0 0 4.5 9z"/><path fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round" d="M5 11l-.5 2.8M8.3 11l-.5 2.8M11.6 11l-.5 2.8"/>
  {:else if name === 'snow'}<!-- Port-drawn: six-point snowflake on the 16x15 grid. -->
    <path fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round" d="M8 1.5v12M2.8 4.5l10.4 6M13.2 4.5l-10.4 6M6.5 2.7 8 4.2l1.5-1.5M6.5 12.3 8 10.8l1.5 1.5M3.3 6.5 4.8 6l-.4-1.6M12.7 8.5 11.2 9l.4 1.6M12.7 6.5 11.2 6l.4-1.6M3.3 8.5 4.8 9l-.4 1.6"/>
  {/if}
</svg>

<style>
  svg { display: block; width: var(--tool-icon-width, 24px); height: var(--tool-icon-height, 23px); margin: auto; flex: none; }
</style>
