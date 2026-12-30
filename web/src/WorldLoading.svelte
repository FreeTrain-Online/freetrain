<script lang="ts">
  // Another map is being loaded or imported: the game is stopped for everyone, and what the server still
  // publishes is not to be shown. The Owner's own dialogs open above this screen.
  import { onMount } from 'svelte';
  import type { LoadingWorld } from './lib/session-client.ts';
  import type { Messages } from './lib/localization.ts';
  import { participantLabel } from './lib/participants.ts';
  import { cancelActiveImport } from './lib/legacy-import.ts';
  let { loading, text, owner }: { loading: LoadingWorld; text: Messages; owner: boolean } = $props();
  let screen: HTMLElement;
  let cancelling = $state(false);
  const name = $derived(loading.participantId ? participantLabel(loading.participantId, text.localParticipant) : text.owner);
  const covered = () => !!document.querySelector('dialog:modal');
  onMount(() => {
    const origin = document.activeElement as HTMLElement | null;
    if (!covered()) screen.focus({ preventScroll: true });
    const keepFocus = (event: FocusEvent) => { if (!covered() && !screen.contains(event.target as Node)) screen.focus({ preventScroll: true }); };
    document.addEventListener('focusin', keepFocus);
    return () => { document.removeEventListener('focusin', keepFocus); if (screen.contains(document.activeElement) && origin?.isConnected) origin.focus({ preventScroll: true }); };
  });
  async function cancel() { cancelling = true; await cancelActiveImport(); cancelling = false; }
</script>
<div class="session-scrim world-loading" data-testid="world-loading" data-source={loading.source}>
  <section class="session-dialog" bind:this={screen} tabindex="-1" aria-labelledby="world-loading-title">
    <div class="panel-title"><h2 id="world-loading-title">{text.worldLoadingTitle}</h2></div>
    <div class="panel-body">
      <p role="status">{text[loading.source === 'import' ? 'worldLoadingImport' : 'worldLoadingSave'].replace('{name}', name)}</p>
      <progress class="world-loading-progress" aria-labelledby="world-loading-title"></progress>
      {#if loading.source === 'import' && owner}
        <div class="form-actions"><button disabled={cancelling} onclick={cancel}>{text.worldLoadingCancel}</button></div>
      {/if}
    </div>
  </section>
</div>
<style>
  .world-loading { background: #17241e; }
  .world-loading-progress { inline-size: 100%; block-size: 1rem; }
</style>
