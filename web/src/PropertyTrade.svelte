<script lang="ts">
 // The inspector and the market share the same quote, confirmation and invalidation rules.
 import {tick,untrack,type Snippet} from 'svelte';
 import ScrollFrame from './ScrollFrame.svelte';
 import {messages} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {economyQuery} from './lib/economy-edit.ts';
 import {reviewedCompanyChanged,samePropertyOffer,tradeAllowed,type MarketMode} from './lib/subsidiary-market.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {CityStructure,EconomyPreview} from './generated/contracts.ts';

 let {model,view,property,name,mode,label,disabled=false,ontraded,children}:{
  model:ShellModel;view:ShellState;property?:Pick<CityStructure,'id'|'location'>;name?:string;
  mode:MarketMode;label:string;disabled?:boolean;ontraded?:()=>void;
  children:Snippet<[Snippet,string,boolean]>;
 }=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 let tradeButton=$state<HTMLButtonElement>(),confirmButton=$state<HTMLButtonElement>();
 // Review: the company's current quote, then Confirm or Cancel.
 type Review={mode:MarketMode;preview:EconomyPreview};
 let review=$state.raw<Review>(),status=$state<'idle'|'checking'|'stale'|'unavailable'|'failed'|'bought'|'sold'|'rejected'>('idle');
 let version=0,request:AbortController|undefined,submitting=$state(false);
 const blocked=$derived(disabled||view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 export function clearReview(next:typeof status='idle'){version++;request?.abort();review=undefined;status=next;}
 async function check(){
  clearReview();
  const now=view.read,id=property?.id;if(blocked||!now||!id)return;
  const query=economyQuery(now,'subsidiary',id);if(!query){status='stale';return;}
  const reviewMode=mode,target=++version;request=new AbortController();status='checking';
  try{
   const preview=await model.previewEconomy(query,request.signal);
   if(target!==version)return;
   if(!tradeAllowed(preview,reviewMode)){status='unavailable';return;}
   review={mode:reviewMode,preview};status='idle';
   void tick().then(()=>confirmButton?.focus());
  }catch{if(target===version)status='failed';}
 }
 async function confirm(){
  const r=review;if(!r||blocked||submitting)return;
  // Like train sales, start the server's quote lifetime at confirmation.
  // Never apply a different offer on the strength of the earlier review.
  const query=read&&economyQuery(read,'subsidiary',r.preview.query.id);
  if(!query||reviewedCompanyChanged(read,r.preview)){clearReview('stale');return;}
  const target=version;request=new AbortController();submitting=true;
  try{
   const fresh=await model.previewEconomy(query,request.signal);
   if(target!==version)return;
   if(blocked||!tradeAllowed(fresh,r.mode)||!samePropertyOffer(r.preview,fresh)||reviewedCompanyChanged(model.state.read,r.preview)){
    clearReview('stale');return;
   }
   const accepted=await model.send({kind:'tradeSubsidiary',query:fresh.query,action:r.mode,expectedPrice:r.preview.amount});
   if(target!==version)return;
   clearReview(accepted?r.mode==='buy'?'bought':'sold':view.feedback==='staleRevision'?'stale':view.feedback==='operationUnavailable'?'unavailable':'rejected');
   if(accepted)ontraded?.();
   void tick().then(()=>tradeButton?.focus());
  }catch{if(target===version)clearReview('failed');}
  finally{submitting=false;}
 }
 function cancel():boolean{
  if(submitting)return true;
  if(!review&&status!=='checking')return false;
  clearReview();void tick().then(()=>tradeButton?.focus());return true;
 }
 // Escape cancels a review before the shell closes the panel.
 export function escape():boolean{return cancel();}
 // A peer trade, repricing, removal or loss of the mutating role ends the review.
 $effect(()=>{
  const now=read,r=review;
  if(r&&!submitting&&reviewedCompanyChanged(now,r.preview))untrack(()=>clearReview('stale'));
  const syncing=view.connection==='loading'&&view.connectionStage==='synchronizing';
  if(r&&((view.connection!=='ready'&&!syncing)||view.role==='observer'))untrack(()=>clearReview());
 });
 $effect(()=>()=>{version++;request?.abort();});
 const statusText=$derived(status==='checking'?text.marketChecking:status==='stale'?text.marketStale:status==='unavailable'?text.marketTradeUnavailable:
  status==='failed'?text.marketQuoteFailed:status==='bought'?text.marketBought:status==='sold'?text.marketSold:status==='rejected'?text[view.feedback as keyof typeof text]??'':'');
</script>
  {#if review}
   {@const q=review.preview.subsidiary!}
   {@const s=property?.id===q.structureId?property:undefined}
   <ScrollFrame><section class="market-review" aria-labelledby="market-review-title" data-testid="market-review" data-company={q.structureId} data-action={review.mode}>
    <h3 id="market-review-title">{review.mode==='buy'?text.marketReviewBuy:text.marketReviewSell}</h3>
    <dl class="details">
     <div><dt>{text.marketName}</dt><dd data-testid="market-review-name">{name??q.structureId}</dd></div>
     {#if s}<div><dt>{text.marketLocation}</dt><dd>{s.location.x}, {s.location.y}, {s.location.z}</dd></div>{/if}
     <div><dt>{text.marketProfit}</dt><dd>{formatMoney(q.profit,view.locale)}</dd></div>
     <div><dt>{text.marketSales}</dt><dd>{formatMoney(q.sales,view.locale)}</dd></div>
     <div><dt>{text.marketCost}</dt><dd>{formatMoney(q.cost,view.locale)}</dd></div>
     <div><dt>{review.mode==='buy'?text.marketPurchasePrice:text.marketSalePrice}</dt><dd data-testid="market-review-price">{formatMoney(review.preview.amount,view.locale)}</dd></div>
    </dl>
    <div class="form-actions">
     <button type="button" class="primary" bind:this={confirmButton} id="market-confirm" data-testid="market-confirm" disabled={blocked||submitting} onclick={confirm}>{review.mode==='buy'?text.marketConfirmBuy:text.marketConfirmSell}</button>
     <button type="button" data-testid="market-cancel" disabled={submitting} onclick={cancel}>{text.marketCancel}</button>
    </div>
   </section></ScrollFrame>
  {/if}
{#snippet trade()}
 <button bind:this={tradeButton} type="button" id="market-trade" data-testid="market-trade"
  disabled={!property||blocked||status==='checking'||!!review} onclick={check}>{label}</button>
{/snippet}
{@render children(trade,statusText,!!review)}
<style>
 .market-review{overflow:auto;overscroll-behavior:contain;border:1px solid var(--border,currentColor);border-radius:.4rem;padding:.5rem .75rem}
 .market-review h3{margin:0 0 .25rem}
</style>
