<script lang="ts">
  import { onMount } from 'svelte';
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  let { locale, src, onclose }: { locale: Locale; src: string; onclose: () => void } = $props();
  let frame: HTMLIFrameElement;
  let current = $state('');
  const text = $derived(messages[locale]);
  onMount(() => {
    current = src;
    const origin = new URL(src).origin;
    const receive = (event: MessageEvent) => {
      if (event.source !== frame?.contentWindow || event.origin !== origin || typeof event.data !== 'object' || !event.data) return;
      if (event.data.type === 'freetrain-manual-close') onclose();
      if (event.data.type === 'freetrain-manual-location' && typeof event.data.href === 'string') {
        try { const next = new URL(event.data.href); if (next.origin === origin) current = next.href; } catch { /* ignore malformed messages */ }
      }
    };
    window.addEventListener('message', receive);
    return () => window.removeEventListener('message', receive);
  });
</script>
<DecisionModal title={text.manual} oncancel={onclose} widest>
  <iframe bind:this={frame} title={text.manual} {src} loading="eager" referrerpolicy="strict-origin-when-cross-origin"></iframe>
  {#snippet actions()}
    <a href={current} target="_blank" rel="noopener noreferrer">{text.openInNewTab}</a>
    <button class="primary" onclick={onclose}>{text.close}</button>
  {/snippet}
</DecisionModal>
<style>
  iframe { display: block; width: 100%; height: min(65dvh, 640px); border: 0; background: #f7f8f2; }
  :global(.decision-dialog:has(iframe)) { overflow: hidden; }
  :global(.decision-dialog:has(iframe) .panel-body) { padding: 0; overflow: auto; }
  :global(.decision-dialog:has(iframe) .panel-footer) { align-items: center; justify-content: flex-end; }
  :global(.decision-dialog:has(iframe) .panel-footer a) { margin-right: auto; }
  @media (max-width: 500px) { iframe { height: min(70dvh, 680px); } }
</style>
