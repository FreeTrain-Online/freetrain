<script lang="ts">
  // The foot of every construction card: what the preview says, then the buttons that apply it.
  // The review is two lines high and scrolls, so the card never changes size as messages and
  // costs come and go under the pointer. Refusals and instructions are written to fit it.
  import type { Snippet } from 'svelte';
  import { coordinateFields } from './lib/dev-mode.ts';
  import { messages } from './lib/localization.ts';
  import { compactPlacement } from './lib/compact-placement.svelte.ts';
  import type { ShellState } from './lib/shell-model.ts';
  let { view, status, problem, idle, help, testid, drafted, oncancel, onreveal, children, actions, extra }: { view: ShellState; status: string;
    /** A refusal or an error, which players see. Prompts, progress and coordinates are a developer aid. */
    problem: boolean;
    /** Nothing is previewed: say how to use the tool. */
    idle: boolean; help: string; testid: string;
    /** There is a target or quote for Cancel to drop. */
    drafted: boolean; oncancel: () => void;
    /** Set when the height cut hides the preview. */
    onreveal?: () => void; children?: Snippet; actions: Snippet; /** After Cancel; the compact bar leaves these out. */ extra?: Snippet } = $props();
  const text = $derived(messages[view.locale]);
  const feedback = $derived(['idle', 'waiting', 'accepted'].includes(view.feedback) ? undefined : text[view.feedback]);
  // In the compact bar, Cancel with nothing left to drop brings the card and the catalog back.
  const leaves = $derived(compactPlacement.active && !drafted);
</script>
<div class="task-confirm">
  <div class="task-review" data-testid="task-review">
    {#if onreveal}<button type="button" onclick={onreveal}>{text.revealPreview}</button>{/if}
    <p role="status" data-testid={testid} class:problem>{problem || coordinateFields ? status : ''}</p>
    {#if !problem || coordinateFields}{@render children?.()}{/if}
    {#if feedback}<p role="status">{feedback}</p>{/if}
    {#if idle}<p class="help" data-testid="task-help">{help}</p>{/if}
  </div>
  <div class="form-actions">{@render actions()}<button type="button" disabled={view.pending || !drafted && !leaves} onclick={() => leaves ? compactPlacement.stop() : oncancel()}>{leaves ? text.cancel : text.cancelPreview}</button>{#if !compactPlacement.active}{@render extra?.()}{/if}</div>
</div>

<style>
  .task-confirm { position: sticky; bottom: -8px; padding-block: 4px; background: var(--ui-window-background); }
  .task-review { box-sizing: border-box; block-size: calc(2lh + 10px); margin-block-end: 4px; padding: 4px 6px; overflow: auto; overscroll-behavior: contain; overflow-wrap: anywhere; border: 1px solid var(--border); }
  .task-review > :global(p) { margin: 0; }
  .task-review > button { float: inline-end; margin-inline-start: 6px; }
  .problem { color: var(--danger); font-weight: 600; }
  /* Between two pointed positions nothing is previewed for a moment; the instruction waits that out. */
  .help { color: var(--muted); animation: help 1ms 400ms both; }
  @keyframes help { from { visibility: hidden; } to { visibility: visible; } }
</style>
