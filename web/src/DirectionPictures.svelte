<script lang="ts" generics="T extends 0 | 2 | 4 | 6">
  // ExAV's slope, platform and signal windows choose a direction by its picture. The pictures sit
  // where the map puts their directions: north upper left, east upper right, west lower left, south lower right.
  // A small screen keeps the buttons in those places with their names only.
  import TaskPreview from './TaskPreview.svelte';
  import { smallScreen } from './lib/small-screen.ts';
  import type { TaskSubject } from './lib/task-preview.ts';
  let { label, options, value, subject, disabled = false, unavailable, onchoose }:
    { label: string; options: readonly { value: T; label: string }[]; value: T; subject: (value: T) => TaskSubject; disabled?: boolean; unavailable: string; onchoose: (value: T) => void } = $props();
  const placed = $derived([0, 2, 6, 4].map(d => options.find(o => o.value === d)!));
</script>
<div class="direction-pictures" class:names={smallScreen.current} role="group" aria-label={label}>
  <span class="hint" aria-hidden="true">{label}</span>
  {#each placed as option (option.value)}
    <button type="button" data-direction={option.value} aria-label={option.label} aria-pressed={value === option.value} {disabled} onclick={() => onchoose(option.value)}>
      <TaskPreview compact subject={subject(option.value)} {unavailable}/><span class="caption" aria-hidden="true">{option.label}</span>
    </button>
  {/each}
</div>

<style>
  .direction-pictures { display: grid; grid-template-columns: 1fr 1fr; gap: 4px; margin-block: 6px; }
  .hint { grid-column: 1 / -1; margin: 0; }
  button { position: relative; display: block; padding: 0; overflow: hidden; }
  button[aria-pressed='true'] { outline: 2px solid var(--focus); outline-offset: -1px; }
  button:focus-visible { outline: 3px solid var(--focus); outline-offset: 1px; }
  .caption { position: absolute; inset-block-end: 0; inset-inline-start: 0; padding: 0 4px; background: var(--ui-window-background); color: var(--ink); font-size: 11px; line-height: 16px; }
  button[aria-pressed='true'] .caption { font-weight: 600; }
  .names button { min-height: var(--target); padding: 0 4px; }
  .names .caption { position: static; padding: 0; background: none; font-size: inherit; }
</style>
