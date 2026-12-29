<script lang="ts">
  // STRETCH-TRAIN-STRIP: one numbered button per train above the minimap, with its state as a
  // colour and a mark, and a line under them for the chosen train. See lib/train-strip.ts.
  import ScrollFrame from './ScrollFrame.svelte';
  import type { messages, Locale } from './lib/localization.ts';
  import { trainStripCounts, trainStripKeyStep, trainStripLabel, type TrainStripEntry, type TrainStripGroup, type TrainStripState } from './lib/train-strip.ts';
  let { groups, selected, following, text, onselect, onfollow, oninformation }: {
    groups: TrainStripGroup[];
    selected?: string;
    following?: string;
    text: typeof messages[Locale];
    onselect: (id: string | undefined) => void;
    onfollow: (id: string | undefined) => void;
    oninformation: (id: string, source: HTMLElement) => void;
  } = $props();
  let strip = $state<HTMLDivElement>();
  const entries = $derived(groups.flatMap(g => g.entries)), counts = $derived(trainStripCounts(groups));
  const chosen = $derived(entries.find(e => e.id === selected));
  // One tab stop for the whole strip: the last focused train, else the chosen one, else the first.
  let focused = $state<string>();
  const tabStop = $derived((entries.find(e => e.id === focused) ?? chosen ?? entries[0])?.id);
  // A double click chooses the train and follows it, whatever its first click did to the choice.
  function follow(entry: TrainStripEntry) { onselect(entry.id); if (entry.state !== 'unplaced') onfollow(entry.id); }
  function keydown(event: KeyboardEvent) {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    if (event.key === 'Escape' && selected) { event.preventDefault(); event.stopPropagation(); onselect(undefined); return; }
    const buttons = [...strip!.querySelectorAll<HTMLButtonElement>('button[data-train]')], current = buttons.indexOf(event.target as HTMLButtonElement);
    const next = trainStripKeyStep(buttons.map(b => ({ x: b.offsetLeft, y: b.offsetTop })), current, event.key);
    if (next === undefined) return;
    event.preventDefault(); buttons[next].focus();
  }
</script>

{#snippet mark(state: TrainStripState)}
  <svg viewBox="0 0 10 10" width="10" height="10" fill="currentColor" aria-hidden="true" focusable="false">
    {#if state === 'moving'}<path d="M2 0l7 5-7 5z"/>
    {:else if state === 'waiting'}<path d="M1 1h8v8H1z"/>
    {:else if state === 'signal'}<path d="M1 0h3v10H1zM6 0h3v10H6z"/>
    {:else if state === 'emergency'}<path d="M3.500 0h3l-.5 6h-2zM3.500 7.200h3V10h-3z"/>
    {:else}<circle cx="5" cy="5" r="3.500" fill="none" stroke="currentColor" stroke-width="1.500"/>{/if}
  </svg>
{/snippet}

<!-- svelte-ignore a11y_interactive_supports_focus -->
<ScrollFrame><div bind:this={strip} class="train-strip-cells" data-testid="train-strip" role="toolbar" aria-label={text.trainStrip} onkeydown={keydown}>
  {#each groups as group (group.id)}
    {#if groups.length > 1}<span class="train-strip-group" title={group.name}>{group.name}</span>{/if}
    {#each group.entries as entry (entry.id)}
      {@const label = `${entry.number}. ${entry.name} · ${text[trainStripLabel[entry.state]]}`}
      <button data-train={entry.id} data-state={entry.state} class:following={following === entry.id} aria-label={label} title={label} aria-pressed={selected === entry.id}
        tabindex={tabStop === entry.id ? 0 : -1} onfocus={() => { focused = entry.id; }} onclick={event => { if (event.detail < 2) onselect(selected === entry.id ? undefined : entry.id); }} ondblclick={() => follow(entry)}><span>{entry.number}</span>{@render mark(entry.state)}</button>
    {/each}
  {/each}
</div></ScrollFrame>
<!-- Always present, so choosing a train never moves the buttons above it. -->
<div class="train-strip-caption" data-testid="train-strip-caption">
  {#if chosen}
    <span class="train-strip-name" title={chosen.name}><strong>{chosen.name}</strong><span>{text[trainStripLabel[chosen.state]]}</span></span>
    <button aria-label={following === chosen.id ? text.trainStopFollowing : text.trainFollow} title={following === chosen.id ? text.trainStopFollowing : text.trainFollow} aria-pressed={following === chosen.id}
      disabled={chosen.state === 'unplaced'} onclick={() => onfollow(following === chosen.id ? undefined : chosen.id)}><svg viewBox="0 0 16 16" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.500" aria-hidden="true"><circle cx="8" cy="8" r="4.500"/><path d="M8 0v5M8 11v5M0 8h5M11 8h5"/></svg></button>
    <button aria-label={text.trainInformation} title={text.trainInformation} onclick={event => oninformation(chosen.id, event.currentTarget)}><svg viewBox="0 0 16 16" width="16" height="16" fill="currentColor" aria-hidden="true"><path d="M6.500 1h3v3h-3zM5 6h4.500v7H11v2H5v-2h1.500V8H5z"/></svg></button>
  {:else}
    {#each counts as { state, count } (state)}
      {@const label = `${text[trainStripLabel[state]]}: ${count}`}
      <span class="train-strip-count" data-state={state} title={label}><span class="train-strip-mark">{@render mark(state)}</span><span aria-hidden="true">{count}</span><span class="sr-only">{label}</span></span>
    {/each}
  {/if}
</div>
