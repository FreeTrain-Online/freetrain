<script lang="ts">
  // P9-08 news ticker (OWNER-NEWS-TICKER-2026-12-08, a port addition; ExAV keeps no message history).
  // Collapsed, it shows exactly one message: the latest (OWNER-MESSAGE-TICKER-2026-12-08: it replaces the
  // timed status line). Activating it expands a
  // read-only, scrollable log of earlier messages, newest first. It sits to the left of the map controls
  // and is a local Settings switch (default on). It is not a live region: the hidden announcement and
  // persistent messages already announce each message once.
  import ScrollFrame from './ScrollFrame.svelte';
  import { tickerLog } from './lib/messages.ts';
  let { lines, latestKind, text }: {
    /** Newest first. */
    lines: readonly string[];
    latestKind?: 'error' | 'notice' | 'info';
    text: { newsTicker: string; newsTickerEmpty: string; newsTickerExpand: string; newsTickerCollapse: string; newsTickerLog: string; messageErrorPrefix: string };
  } = $props();
  let expanded = $state(false);
  const latest = $derived(lines[0]);
  let toggle = $state<HTMLButtonElement>(), log = $state<HTMLTextAreaElement>();
  // A new message scrolls the open log back to the newest line.
  $effect(() => { void lines.length; if (log) log.scrollTop = 0; });
  function collapse() { expanded = false; toggle?.focus({ preventScroll: true }); }
</script>

<div class="news-ticker" class:expanded data-testid="news-ticker" role="group" aria-label={text.newsTicker}>
  {#if expanded}
    <div class="news-ticker-log">
      <ScrollFrame watch={lines}><textarea bind:this={log} readonly rows="8" aria-label={text.newsTickerLog} data-testid="news-ticker-log" value={tickerLog(lines.length ? lines : [text.newsTickerEmpty])}
        onkeydown={event => { if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); collapse(); } }}></textarea></ScrollFrame>
    </div>
  {/if}
  <button bind:this={toggle} type="button" class="news-ticker-latest" class:error={latestKind === 'error'} aria-expanded={expanded} title={expanded ? text.newsTickerCollapse : text.newsTickerExpand}
    data-testid="news-ticker-latest" onclick={() => { if (expanded) collapse(); else expanded = true; }}
    onkeydown={event => { if (event.key === 'Escape' && expanded) { event.preventDefault(); event.stopPropagation(); collapse(); } }}>
    {#if latestKind === 'error'}<span class="message-icon" aria-hidden="true"></span><span class="sr-only">{text.messageErrorPrefix}</span>{/if}
    <span class="news-ticker-text">{latest ?? text.newsTickerEmpty}</span>
    <span class="news-ticker-caret" aria-hidden="true">{expanded ? '▾' : '▴'}</span>
  </button>
</div>
