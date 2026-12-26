<script lang="ts">
 // Hard bankruptcy (owner request, 26 December 2026; not ExAV, which always adds funds): the
 // world is over once funds reach zero. The server keeps the clock stopped and refuses every
 // command, so the dialog has no Close and Escape does nothing. Loading and New world are the Owner's.
 import DecisionModal from './DecisionModal.svelte';
 import type {Messages} from './lib/localization.ts';
 let {text,owner,onload,onnew,onleave}:{text:Messages;owner:boolean;onload:()=>void;onnew:()=>void;onleave:()=>void}=$props();
</script>
<DecisionModal title={text.gameOverTitle} oncancel={()=>{}}>
 <p data-testid="game-over">{text.gameOverHint}</p>
 {#if !owner}<p data-testid="game-over-join-another">{text.gameOverJoinAnother}</p>{/if}
 {#snippet actions()}
  {#if owner}<button class="primary" onclick={onload}>{text.gameOverLoad}</button><button onclick={onnew}>{text.newWorld}</button>{/if}
  <button class:primary={!owner} onclick={onleave}>{text.leaveGame}</button>
 {/snippet}
</DecisionModal>
