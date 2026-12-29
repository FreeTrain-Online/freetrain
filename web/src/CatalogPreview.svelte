<script lang="ts">
  import { catalogPreview } from './lib/catalog-preview.ts';
  import { shownAppearance } from './lib/shown-appearance.svelte.ts';
  import type { SignalDirection } from './lib/building-catalog.ts';
  import type {CityCatalogChoice} from './lib/fixed-city-edit.ts';
  let { id, direction, choice, unavailable }: { id: string; direction?: SignalDirection; choice?:CityCatalogChoice; unavailable: string } = $props();
  let src = $state(''), failed = $state(false), variant = $state(''), subject = '';
  // Optional packs add thousands of cards whose art loads per plugin: draw a preview once it is shown.
  let shown = $state(typeof IntersectionObserver === 'undefined'), element = $state<HTMLElement>();
  $effect(() => {
    if (shown || !element) return;
    const observer = new IntersectionObserver(entries => { if (entries.some(e => e.isIntersecting)) { shown = true; observer.disconnect(); } }, { rootMargin: '200px' });
    observer.observe(element);
    return () => observer.disconnect();
  });
  $effect(() => {
    // An appearance change redraws the same subject in place (P9-05, ExAV updatePreview).
    const current = id, heading = direction, selected=choice, light = { season: shownAppearance.season, night: shownAppearance.night };
    const key = JSON.stringify([current, heading, selected]); let active = true; failed = false;
    if (key !== subject) { subject = key; src = ''; }
    if (!shown) return;
    void catalogPreview(current, heading,selected,light).then(value => { if (active) { src = value; variant = `${light.season}/${light.night ? 'night' : 'day'}`; } }).catch(() => { if (active) failed = true; });
    return () => { active = false; };
  });
</script>
<span bind:this={element} class="catalog-preview" data-preview-id={id} data-direction={choice?.direction??direction} data-height={choice?.height} data-side={choice?.side} data-color={choice?.color} data-variant={src ? variant : undefined} aria-hidden="true">
  {#if src}<img {src} alt="" width="96" height="80"/>{:else}<span title={failed ? unavailable : undefined}>{failed ? '—' : '…'}</span>{/if}
</span>
