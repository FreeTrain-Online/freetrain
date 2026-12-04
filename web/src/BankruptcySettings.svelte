<script lang="ts" module>
 // Kept by the shell, like the development settings, so closing Settings keeps it.
 export interface BankruptcyDraft {epoch:string;base:string;value:string}
</script>
<script lang="ts">
 // P8-08 ExAV ConfigDialog 破産 tab: the show-message check box (this browser
 // only) and the three rescue amounts (a shared world rule; Owner applies).
 import {messages} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {bankruptcyAvailable,currentBankruptcyIncrement,loadBankruptcyMessage,offeredBankruptcyIncrements,saveBankruptcyMessage} from './lib/bankruptcy.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 let {model,view,draft=$bindable(),showMessage=$bindable(),storage=globalThis.localStorage}:
  {model:ShellModel;view:ShellState;draft?:BankruptcyDraft;showMessage:boolean;storage?:Storage}=$props();
 const text=$derived(messages[view.locale]);
 const available=$derived(bankruptcyAvailable(view.read));
 const current=$derived(currentBankruptcyIncrement(view.read));
 const owner=$derived(view.role==='owner');
 const editable=$derived(available&&owner&&view.connection==='ready');
 const selected=$derived(draft?.value??current);
 let conflict=$state(false),applied=$state(false),messageFailed=$state(false);
 const stale=$derived(!!draft&&(conflict||draft.epoch!==view.read?.worldEpoch||draft.base!==current));
 const canApply=$derived(editable&&!view.pending&&!!draft&&!stale&&draft.value!==draft.base);
 function choose(value:string){
  applied=false;
  draft={epoch:draft?.epoch??view.read!.worldEpoch,base:draft?.base??current,value};
 }
 function cancel(){draft=undefined;conflict=false;applied=false;}
 async function apply(){
  if(!canApply||!draft)return;
  const submitted=draft;applied=false;
  const ok=await model.send({kind:'configureBankruptcy',expectedIncrement:submitted.base,increment:submitted.value});
  if(ok){if(draft===submitted)draft=undefined;conflict=false;applied=true;}
  else if(view.feedback==='staleRevision')conflict=true;
 }
 function toggleMessage(value:boolean){showMessage=value;messageFailed=!saveBankruptcyMessage(value,storage);}
 $effect(()=>{if(draft&&view.read&&draft.epoch!==view.read.worldEpoch){draft=undefined;conflict=false;}});
</script>
<section class="bankruptcy-settings" aria-labelledby="bankruptcy-heading" data-testid="bankruptcy-settings">
 <h3 id="bankruptcy-heading">{text.bankruptcySettings}</h3>
 <label class="check"><input type="checkbox" data-testid="bankruptcy-message" checked={showMessage}
  onchange={e=>toggleMessage(e.currentTarget.checked)}/>{text.bankruptcyShowMessage}</label>
 <p class="hint">{text.bankruptcyMessageHelp}</p>
 {#if messageFailed}<p role="status" data-testid="bankruptcy-message-failed">{text.bankruptcyMessageSaveFailed}</p>{/if}
 {#if !available}<p role="status" data-testid="bankruptcy-unavailable">{text.bankruptcyUnavailable}</p>
 {:else}
  <form onsubmit={e=>{e.preventDefault();void apply();}}>
   <fieldset disabled={!editable}>
    <legend>{text.bankruptcyIncrement}</legend>
    {#each offeredBankruptcyIncrements as offer (offer)}
     <label class="choice"><input type="radio" name="bankruptcy-increment" value={offer} data-testid={`bankruptcy-increment-${offer}`}
      checked={selected===offer} onchange={()=>choose(offer)}/>{formatMoney(offer,view.locale)}</label>
    {/each}
   </fieldset>
   <p class="hint">{text.bankruptcyIncrementHelp}</p>
   {#if !owner}<p role="status" data-testid="bankruptcy-owner-only">{text.bankruptcyOwnerOnly}</p>{/if}
   {#if stale}<p role="alert" data-testid="bankruptcy-stale">{text.bankruptcyStale}</p>{/if}
   {#if applied}<p role="status" data-testid="bankruptcy-status">{text.bankruptcyApplied}</p>{/if}
   <div class="form-actions">
    <button class="primary" type="submit" disabled={!canApply}>{text.bankruptcyApply}</button>
    <button type="button" disabled={!draft||view.pending} onclick={cancel}>{text.bankruptcyCancel}</button>
   </div>
  </form>
 {/if}
</section>
<style>
 fieldset{border:1px solid var(--border,currentColor);border-radius:.4rem;margin:0 0 .5rem;padding:.5rem .75rem;min-width:0}
 legend{font-weight:600;padding:0 .25rem}
 .choice,.check{display:flex;gap:.5rem;align-items:center;min-height:var(--target);font-variant-numeric:tabular-nums;white-space:nowrap}
 .choice input{width:auto;min-height:0;flex:none;margin:0}
</style>
