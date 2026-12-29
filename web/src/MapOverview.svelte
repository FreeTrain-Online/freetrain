<script lang="ts">
  // P9-07 embedded minimap (P9-D002): a local plan of the live world with the main view's viewport.
  // A click, tap or drag centres the main view on that point; the arrow keys and Home do the same
  // from the keyboard. See lib/map-overview.ts for the plan geometry. The plan is an image and the
  // viewport a positioned frame, so the map stays the page's only canvas.
  import type { ReadState } from './lib/session-client.ts';
  import type { Camera } from './lib/map-display.ts';
  import { trainStripMarker } from './lib/train-strip.ts';
  import { overviewImage, overviewKey, overviewKeyStep, overviewPercent, overviewSize, overviewViewport, toOverview, type OverviewPlan } from './lib/map-overview.ts';
  let { read, text, narrow, highlight, worldCentre, oncentre }: {
    read: ReadState;
    text: { minimap: string; minimapHint: string; minimapPosition: string };
    narrow: boolean;
    /** The train chosen in the train control strip, ringed on the plan (STRETCH-TRAIN-STRIP). */
    highlight?: string;
    /** The world point at the main view's unobscured centre. */
    worldCentre: () => { x: number; y: number };
    oncentre: (point: { u: number; v: number }, plan: OverviewPlan) => void;
  } = $props();
  let element = $state<HTMLDivElement>(), frame = $state<HTMLDivElement>();
  let plan = $state<OverviewPlan>(), source = $state<string>();
  let planImage: HTMLCanvasElement | undefined, scaledImage: HTMLCanvasElement | undefined, key = '', epoch = '', builtAt = -Infinity, rebuild: ReturnType<typeof setTimeout> | undefined, generation = 0;
  let view: { camera: Camera; width: number; height: number } | undefined;
  let announcement = $state('');
  const size = $derived(plan ? overviewSize(plan, narrow ? 180 : 240, narrow ? 120 : 160) : { width: 0, height: 0 });
  const marker = $derived(plan && highlight ? trainStripMarker(plan, read, highlight) : undefined);
  // The image follows the world and its edits; ticks alone (moving trains) never rebuild it, and a busy
  // world rebuilds at most once a second.
  function build() {
    rebuild = undefined;
    const next = overviewKey(read);
    if (next === key) return;
    const { plan: p, pixels } = overviewImage(read);
    const c = planImage ?? document.createElement('canvas');
    if (c.width !== p.columns) c.width = p.columns;
    if (c.height !== p.rows) c.height = p.rows;
    c.getContext('2d')!.putImageData(new ImageData(pixels as Uint8ClampedArray<ArrayBuffer>, p.columns, p.rows), 0, 0);
    planImage = c; key = next; epoch = read.worldEpoch; builtAt = performance.now(); plan = p;
    encode();
  }
  // Scale the plan to the shown size (nearest pixel) before encoding, so the image stays small.
  function encode() {
    if (!planImage || !plan || !size.width) return;
    const dpr = devicePixelRatio || 1, scaled = scaledImage ?? document.createElement('canvas'), ticket = ++generation, built = key;
    scaledImage = scaled;
    const targetW = Math.round(size.width * dpr), targetH = Math.round(size.height * dpr);
    if (scaled.width !== targetW) scaled.width = targetW;
    if (scaled.height !== targetH) scaled.height = targetH;
    const ctx = scaled.getContext('2d')!; ctx.imageSmoothingEnabled = false; ctx.drawImage(planImage, 0, 0, targetW, targetH);
    scaled.toBlob(blob => {
      if (!blob || ticket !== generation) return;
      if (source) URL.revokeObjectURL(source);
      source = URL.createObjectURL(blob);
      if (element) element.dataset.overviewKey = built;
    });
  }
  $effect(() => {
    const next = overviewKey(read);
    if (next === key) return;
    const wait = read.worldEpoch !== epoch ? 0 : builtAt + 1000 - performance.now();
    if (wait <= 0) { if (rebuild) clearTimeout(rebuild); build(); }
    else rebuild ??= setTimeout(build, wait);
  });
  $effect(() => { void size.width; void size.height; encode(); paint(); });
  $effect(() => () => { if (rebuild) clearTimeout(rebuild); generation++; if (source) URL.revokeObjectURL(source); });
  /** Called by the map after each draw with the camera it drew. */
  export function sync(camera: Camera, width: number, height: number) { view = { camera, width, height }; paint(); }
  function paint() {
    if (!element || !frame || !plan || !view || !size.width) return;
    const r = overviewViewport(plan, view.camera, view.width, view.height), sx = size.width / plan.columns, sy = size.height / plan.rows;
    frame.style.left = `${r.u * sx}px`; frame.style.top = `${r.v * sy}px`;
    frame.style.width = `${Math.max(2, r.width * sx)}px`; frame.style.height = `${Math.max(2, r.height * sy)}px`;
    element.dataset.viewport = [r.u, r.v, r.width, r.height].map(n => n.toFixed(2)).join(',');
    element.dataset.columns = String(plan.columns); element.dataset.rows = String(plan.rows);
  }
  function at(event: PointerEvent) {
    const r = element!.getBoundingClientRect();
    return { u: (event.clientX - r.left) / r.width * plan!.columns, v: (event.clientY - r.top) / r.height * plan!.rows };
  }
  let pointer: number | undefined;
  function down(event: PointerEvent) {
    if (!plan || event.button > 0) return;
    event.preventDefault(); element!.focus({ preventScroll: true });
    pointer = event.pointerId; element!.setPointerCapture?.(event.pointerId); oncentre(at(event), plan);
  }
  function move(event: PointerEvent) { if (plan && event.pointerId === pointer) oncentre(at(event), plan); }
  function up(event: PointerEvent) { if (event.pointerId === pointer) pointer = undefined; }
  function keydown(event: KeyboardEvent) {
    if (!plan || event.altKey || event.ctrlKey || event.metaKey) return;
    const next = overviewKeyStep(plan, event.key, event.shiftKey, toOverview(plan, worldCentre()));
    if (!next) return;
    event.preventDefault(); oncentre(next, plan);
    const p = overviewPercent(plan, next);
    announcement = text.minimapPosition.replace('{x}', String(p.x)).replace('{y}', String(p.y));
  }
</script>

<!-- A 2D pointer and arrow-key widget: "application" is its ARIA role, which Svelte lists as non-interactive. -->
<!-- svelte-ignore a11y_no_noninteractive_element_interactions, a11y_no_noninteractive_tabindex -->
<div bind:this={element} class="map-overview-plan" data-testid="minimap" tabindex="0" role="application" aria-label={text.minimap} aria-describedby="minimap-hint"
  aria-keyshortcuts="ArrowUp ArrowDown ArrowLeft ArrowRight Shift+ArrowUp Shift+ArrowDown Shift+ArrowLeft Shift+ArrowRight Home"
  style:width={`${size.width}px`} style:height={`${size.height}px`}
  onpointerdown={down} onpointermove={move} onpointerup={up} onpointercancel={up} onlostpointercapture={up} onkeydown={keydown} oncontextmenu={event => event.preventDefault()}>
  {#if source}<img src={source} alt="" draggable="false" width={size.width} height={size.height}/>{/if}
  <div bind:this={frame} class="map-overview-viewport"></div>
  {#if marker && plan}<div class="map-overview-train" data-testid="minimap-train" style:left={`${marker.u / plan.columns * size.width}px`} style:top={`${marker.v / plan.rows * size.height}px`}></div>{/if}
</div>
<span id="minimap-hint" class="sr-only">{text.minimapHint}</span>
<span class="sr-only" aria-live="polite" data-testid="minimap-announcement">{announcement}</span>
