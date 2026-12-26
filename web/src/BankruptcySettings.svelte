<script lang="ts">
 // P8-08 ExAV ConfigDialog 破産 tab: the three rescue amounts (a shared world rule;
 // Owner applies). Owner direction 8 December: the show-message check box is gone,
 // since every rescue always reaches the news ticker, and the rule is explained in
 // the manual rather than here. Choosing an amount applies it at once (no Apply or
 // Cancel), against the amount shown, so a change made elsewhere meanwhile is
 // refused as stale and the choice falls back to the current amount.
 // Continue game after bankruptcy (owner request, 26 December 2026; not ExAV) comes first:
 // cleared, the game ends when funds run out, so the amount has no use and is disabled.
 import {messages} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {bankruptcyAvailable,currentBankruptcyIncrement,hardBankruptcy,offeredBankruptcyIncrements} from './lib/bankruptcy.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 let {model,view}:{model:ShellModel;view:ShellState}=$props();
 const text=$derived(messages[view.locale]);
 const available=$derived(bankruptcyAvailable(view.read));
 const current=$derived(currentBankruptcyIncrement(view.read));
 const owner=$derived(view.role==='owner');
 const editable=$derived(available&&owner&&view.connection==='ready');
 // The amount being applied, shown until the server answers.
 let sending=$state<string>();
 let switching=$state<boolean>();
 let applied=$state(false);
 const selected=$derived(sending??current);
 const continues=$derived(switching??!hardBankruptcy(view.read));
 const busy=$derived(sending!==undefined||switching!==undefined);
 async function toggle(input:HTMLInputElement){
  const value=input.checked;applied=false;
  if(!editable||view.pending||busy){input.checked=continues;return;}
  switching=value;
  const ok=await model.send({kind:'configureBankruptcy',expectedIncrement:current,increment:current,hardBankruptcy:!value});
  switching=undefined;applied=ok===true;
  if(!ok)input.checked=!hardBankruptcy(view.read);
 }
 async function choose(value:string,input:HTMLInputElement){
  applied=false;
  if(!editable||view.pending||busy||value===current){input.checked=value===selected;return;}
  sending=value;
  const ok=await model.send({kind:'configureBankruptcy',expectedIncrement:current,increment:value});
  sending=undefined;applied=ok===true;
  // A refused change shows the current amount again; the reason is in the messages.
  if(!ok)input.checked=value===current;
 }
</script>
<section class="bankruptcy-settings" aria-labelledby="bankruptcy-heading" data-testid="bankruptcy-settings">
 <h3 id="bankruptcy-heading">{text.bankruptcySettings}</h3>
 {#if !available}<p role="status" data-testid="bankruptcy-unavailable">{text.bankruptcyUnavailable}</p>
 {:else}
  <label class="choice continue"><input type="checkbox" checked={continues} disabled={!editable||busy} data-testid="bankruptcy-continue"
   onchange={e=>void toggle(e.currentTarget)}/>{text.bankruptcyContinue}</label>
  <fieldset disabled={!editable||busy||!continues}>
   <legend>{text.bankruptcyIncrement}</legend>
   {#each offeredBankruptcyIncrements as offer (offer)}
    <label class="choice"><input type="radio" name="bankruptcy-increment" value={offer} data-testid={`bankruptcy-increment-${offer}`}
     checked={selected===offer} onchange={e=>void choose(offer,e.currentTarget)}/>{formatMoney(offer,view.locale)}</label>
   {/each}
  </fieldset>
  {#if !owner}<p role="status" data-testid="bankruptcy-owner-only">{text.bankruptcyOwnerOnly}</p>{/if}
  {#if applied}<p role="status" data-testid="bankruptcy-status">{text.bankruptcyApplied}</p>{/if}
 {/if}
</section>
<style>
 fieldset{border:1px solid var(--border,currentColor);border-radius:.4rem;margin:0 0 .5rem;padding:.5rem .75rem;min-width:0}
 legend{font-weight:600;padding:0 .25rem}
 .choice{display:flex;gap:.5rem;align-items:center;min-height:var(--target);font-variant-numeric:tabular-nums;white-space:nowrap}
 .continue{white-space:normal}
 .choice input{width:auto;min-height:0;flex:none;margin:0}
</style>
