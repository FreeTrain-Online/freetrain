<script lang="ts">
  // The vertical scroll bar of every scrolling list. Wrap the scrolling element, which keeps its own size,
  // border and overflow rules:
  //   <ScrollFrame><ul class="long-list">…</ul></ScrollFrame>
  // The bar takes its own column while the content is taller than the frame, so it is always in sight:
  // macOS, iOS and Firefox hide or fade native bars whatever the page asks for. Scrolling itself stays
  // native (wheel, touch, keyboard); like a native bar, this one is for pointers only.
  import type { Snippet } from 'svelte';
  import { scrollable, scrollThumb, scrollTopAt, type ScrollExtent } from './lib/scroll-bar.ts';
  let { children, style, watch }: {
    /** One element: the scrolling frame. */
    children: Snippet;
    /** The frame's place in its parent's flex or grid layout, and its outer margins. */
    style?: string;
    /** Changes with content that resizes no element, such as a textarea's value. */
    watch?: unknown;
  } = $props();
  let root = $state<HTMLDivElement>(), track = $state<HTMLDivElement>(), thumb = $state<HTMLDivElement>();
  let shown = $state(false);
  let pending = 0;
  const frame = () => root!.firstElementChild as HTMLElement;
  const extent = (el: HTMLElement): ScrollExtent => ({ client: el.clientHeight, scroll: el.scrollHeight, top: el.scrollTop });
  function place() {
    if (!shown || !track || !thumb) return;
    const at = scrollThumb(extent(frame()), track.clientHeight);
    thumb.style.height = `${at.length}px`; thumb.style.transform = `translateY(${at.offset}px)`;
  }
  function measure() {
    pending = 0;
    if (!root) return;
    const el = frame();
    // Firefox can only hide both native bars at once: where a frame also scrolls sideways they stay, and a
    // native vertical bar that takes up space needs no second one.
    el.toggleAttribute('data-scrolls-sideways', el.scrollWidth - el.clientWidth > 1);
    const native = el.offsetWidth - el.clientWidth - 2 * el.clientLeft > 2;
    shown = scrollable(extent(el)) && !native;
    place();
  }
  // Measured in the next frame: resizing inside a ResizeObserver callback raises a window error.
  function schedule() { pending ||= requestAnimationFrame(measure); }
  $effect(() => {
    const el = frame(), sizes = new ResizeObserver(schedule);
    const observe = () => { sizes.disconnect(); sizes.observe(el); for (const child of el.children) sizes.observe(child); schedule(); };
    const members = new MutationObserver(observe);
    members.observe(el, { childList: true }); el.addEventListener('scroll', place, { passive: true }); observe();
    return () => { sizes.disconnect(); members.disconnect(); el.removeEventListener('scroll', place); cancelAnimationFrame(pending); pending = 0; };
  });
  $effect(() => { void watch; schedule(); });
  $effect(() => { if (shown) place(); });

  let drag: { id: number; grab: number } | undefined;
  function down(event: PointerEvent) {
    if (event.button > 0) return;
    // Focus stays where it is, as with a native bar.
    event.preventDefault();
    const y = event.clientY - track!.getBoundingClientRect().top, el = frame(), at = scrollThumb(extent(el), track!.clientHeight);
    if (y < at.offset || y > at.offset + at.length) { el.scrollTop += (y < at.offset ? -1 : 1) * el.clientHeight * .9; return; }
    drag = { id: event.pointerId, grab: y - at.offset }; track!.setPointerCapture(event.pointerId);
  }
  function move(event: PointerEvent) {
    if (event.pointerId !== drag?.id) return;
    const el = frame();
    el.scrollTop = scrollTopAt(extent(el), track!.clientHeight, event.clientY - track!.getBoundingClientRect().top - drag.grab);
  }
  function up(event: PointerEvent) { if (event.pointerId === drag?.id) drag = undefined; }
  function wheel(event: WheelEvent) { if (event.ctrlKey) return; event.preventDefault(); frame().scrollTop += event.deltaY * (event.deltaMode === 1 ? 16 : 1); }
</script>

<div bind:this={root} class="scroll-frame" {style}>
  {@render children()}
  {#if shown}
    <div bind:this={track} class="scroll-bar" data-testid="scroll-bar" aria-hidden="true"
      onpointerdown={down} onpointermove={move} onpointerup={up} onpointercancel={up} onlostpointercapture={up} onwheel={wheel}>
      <div bind:this={thumb} class="scroll-thumb"></div>
    </div>
  {/if}
</div>
