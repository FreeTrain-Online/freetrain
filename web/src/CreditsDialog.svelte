<script lang="ts">
  // The contributors roll upwards over the original FreeTrain splash screen, then start again. Scrolling by hand
  // (wheel, touch or keys) takes over; the roll continues after a short rest. With reduced motion it is a plain list.
  import { onMount } from 'svelte';
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { creditSections, specialThanks, type CreditName } from './lib/credits.ts';
  let { locale, onclose }: { locale: Locale; onclose: () => void } = $props();
  const text = $derived(messages[locale]);
  const sections = $derived(creditSections(text));
  const thanks = $derived(specialThanks(text));
  const PIXELS_PER_SECOND = 40, REST_MS = 3000;
  let roll: HTMLElement;
  let restUntil = 0;
  const rest = () => { restUntil = performance.now() + REST_MS; };
  // Fingers resting on a trackpad or mouse keep sending tiny wheel events. They are not scrolling, so they must not
  // hold the roll; slow scrolling still counts through the position it moves (see step).
  const wheel = (event: WheelEvent) => { if (Math.abs(event.deltaY) >= 4 || event.deltaMode !== WheelEvent.DOM_DELTA_PIXEL) rest(); };

  onMount(() => {
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    // The browser may round scrollTop, so the exact position is kept here.
    let position = roll.scrollTop, written = position, last = performance.now();
    let frame = requestAnimationFrame(function step(now) {
      const elapsed = Math.min(Math.max(now - last, 0), 100); last = now;
      if (Math.abs(roll.scrollTop - written) > 1) { rest(); position = written = roll.scrollTop; }
      else if (!reduced.matches && now >= restUntil) {
        position += elapsed * PIXELS_PER_SECOND / 1000;
        // Both ends are an empty screen, so the restart is not visible.
        if (position >= roll.scrollHeight - roll.clientHeight) position = 0;
        roll.scrollTop = position; written = roll.scrollTop;
      }
      frame = requestAnimationFrame(step);
    });
    return () => cancelAnimationFrame(frame);
  });
</script>

{#snippet credit(name: CreditName)}
  {#if typeof name === 'string'}{name}{:else}<span lang="ja">{name.ja}</span> / {name.roman}{/if}
{/snippet}

<DecisionModal title={text.credits} oncancel={onclose} wide>
  <div class="stage">
    <!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions -->
    <div class="roll" role="region" aria-label={text.credits} tabindex="0" data-testid="credits-roll" bind:this={roll}
      onwheel={wheel} onpointerdown={rest} ontouchmove={rest} onkeydown={rest}>
      {#each sections as section}
        <section>
          <h3>{section.title}</h3>
          <ul>{#each section.names as name}<li>{@render credit(name)}</li>{/each}</ul>
        </section>
      {/each}
      <section data-testid="credits-thanks">
        <h3>{thanks.title}</h3>
        {#each thanks.paragraphs as paragraph}<p>{paragraph}</p>{/each}
      </section>
    </div>
  </div>
  {#snippet actions()}
    <button class="primary" onclick={onclose}>{text.closeDialog}</button>
  {/snippet}
</DecisionModal>

<style>
  .stage { position: relative; aspect-ratio: 4 / 3; max-height: calc(var(--viewport-height, 100dvh) - 140px); width: 100%;
    background: #fff url('/ui/credits-splash.jpg') center / cover; }
  .roll { position: absolute; inset: 0; overflow: hidden auto; scrollbar-width: none; overscroll-behavior: contain; overflow-wrap: normal;
    padding-inline: 8px; text-align: center; font-size: 18px; font-weight: 700; line-height: 1.7; color: #fff;
    /* The outline is painted under the fill, so it never thins the letters. */
    -webkit-text-stroke: 5px #10131f; paint-order: stroke fill; }
  .roll:focus-visible { outline: 2px solid var(--focus); outline-offset: 2px; }
  /* One empty screen before the first line and after the last. */
  .roll::before, .roll::after { content: ''; display: block; height: 100%; }
  section { margin-block-end: 48px; }
  section:last-child { margin-block-end: 0; }
  /* Shadow the painted outline and fill together to avoid Safari's text-shadow clipping. */
  h3, li, p { filter: drop-shadow(0 3px 2px #000c); }
  h3 { margin: 0 0 8px; font-size: 22px; color: #ffe27a; }
  ul { margin: 0; padding: 0; list-style: none; }
  p { margin: 0 0 12px; text-wrap: balance; }
  @media (max-width: 639px) { .roll { font-size: 15px; -webkit-text-stroke-width: 4px; } h3 { font-size: 18px; } }
  @media (prefers-reduced-motion: reduce) { .roll { padding-block: 12px; } .roll::before, .roll::after { content: none; } }
</style>
