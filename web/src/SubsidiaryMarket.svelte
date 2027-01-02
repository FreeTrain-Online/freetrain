<script lang="ts">
 // P8-10 subsidiary market: ExAV MarketWindow (子会社取引, menu 子会社売買). The
 // 自社/他社 toggle shows the SELL list (owned companies) or the BUY list (listed
 // companies, newest first); each row has 名前/評価額/収支/売上/経費 plus its
 // location. 移動 (Go to) frames the owner on the map; 購入/売却 reviews the
 // company's current quote and trades only after Confirm (ECON-D031). Lists and
 // columns are server observations; the mode and selection are local.
 import {untrack} from 'svelte';
 import ScrollFrame from './ScrollFrame.svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {economyQuery} from './lib/economy-edit.ts';
 import {currentQuote} from './lib/quote-validity.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {catalogHasPack} from './lib/catalog-index.ts';
 import {cityDefinitionName} from './lib/fixed-city-edit.ts';
 import {currentMarket,initialMarketMode,marketModes,marketQuery,reviewedCompanyChanged,subsidiaryMarketKey,tradeAllowed,type MarketMode} from './lib/subsidiary-market.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {EconomyPreview,SubsidiaryMarketReport} from './generated/contracts.ts';
 let {model,view,ongo,oninspect}:{model:ShellModel;view:ShellState;ongo:(id:string)=>void;oninspect:(id:string)=>void}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const modeLabels={sell:'marketOwnCompanies',buy:'marketOtherCompanies'} as const;
 let mode=$state<MarketMode>(initialMarketMode),selected=$state<string>();
 let report=$state.raw<SubsidiaryMarketReport>(),failed=$state(false),retry=$state(0);
 const key=$derived(view.connection==='ready'?subsidiaryMarketKey(read):undefined);
 const current=$derived(currentMarket(report,read));
 const shown=$derived(report&&report.query.expectedWorldEpoch===read?.worldEpoch?report:undefined);
 const structures=$derived(new Map((read?.mixed?.city?.structures??[]).map(s=>[s.id,s])));
 const rows=$derived((shown?.[mode]??[]).flatMap(r=>{const s=structures.get(r.structureId);return s?[{...r,structure:s}]:[];}));
 const row=$derived(rows.find(r=>r.structureId===selected));

 // Owner names (Structure.name) come from the bundled catalog in the current locale.
 let catalog=$state.raw<Awaited<ReturnType<typeof bundledCatalog>>>();
 $effect(()=>{let active=true;void bundledCatalog().then(c=>{if(active)catalog=c;}).catch(()=>{});return()=>{active=false;};});
 function name(s:{definition:{packId:string;contributionId:string}}){
  return (catalog&&catalogHasPack(catalog,s.definition.packId)?cityDefinitionName(catalog,s.definition.contributionId,view.locale):undefined)??s.definition.contributionId;
 }

 // One request at a time; a key that changes while one is in flight asks for
 // another observation afterwards (as the sales report).
 let wanted:string|undefined,running=false,controller:AbortController|undefined;
 async function refresh(){
  if(running)return;running=true;
  try{
   while(wanted){
    const target=wanted,now=model.state.read;
    if(!now)break;
    controller=new AbortController();
    try{
     const value=await model.subsidiaryMarket(marketQuery(now),controller.signal);
     if(controller.signal.aborted)break;
     report=value;failed=false;
    }catch{if(controller.signal.aborted)break;failed=true;if(wanted===target){wanted=undefined;break;}}
    if(wanted===target)wanted=undefined;
   }
  }finally{running=false;}
 }
 $effect(()=>{void retry;wanted=key&&mixed?key:undefined;if(wanted)void refresh();});

 // Review: the company's current quote, then Confirm or Cancel.
 type Review={mode:MarketMode;preview:EconomyPreview};
 let review=$state.raw<Review>(),status=$state<'idle'|'checking'|'stale'|'unavailable'|'failed'|'bought'|'sold'|'rejected'>('idle');
 let version=0,request:AbortController|undefined,submitting=$state(false);
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function clearReview(next:typeof status='idle'){version++;request?.abort();review=undefined;status=next;}
 async function check(){
  clearReview();
  const now=view.read,id=selected;if(blocked||!now||!id)return;
  const query=economyQuery(now,'subsidiary',id);if(!query){status='stale';return;}
  const reviewMode=mode,target=++version;request=new AbortController();status='checking';
  try{
   const preview=await model.previewEconomy(query,request.signal);
   if(target!==version)return;
   if(!tradeAllowed(preview,reviewMode)){status='unavailable';return;}
   review={mode:reviewMode,preview};status='idle';
   queueMicrotask(()=>document.getElementById('market-confirm')?.focus());
  }catch{if(target===version)status='failed';}
 }
 async function confirm(){
  const r=review;if(!r||blocked||submitting)return;
  const target=version;submitting=true;
  const accepted=await model.send({kind:'tradeSubsidiary',query:r.preview.query,action:r.mode,expectedPrice:r.preview.amount});
  submitting=false;if(target!==version)return;
  clearReview(accepted?r.mode==='buy'?'bought':'sold':view.feedback==='staleRevision'?'stale':view.feedback==='operationUnavailable'?'unavailable':'rejected');
  if(accepted)selected=undefined;
  queueMicrotask(()=>document.getElementById('market-trade')?.focus());
 }
 function cancel():boolean{
  if(!review&&status!=='checking')return false;
  clearReview();queueMicrotask(()=>document.getElementById('market-trade')?.focus());return true;
 }
 // Escape cancels a review before the shell closes the panel.
 export function escape():boolean{return cancel();}
 // A peer trade, repricing or removal of the reviewed company, an expired quote
 // or losing the mutating role invalidates the review; nothing is booked.
 $effect(()=>{
  const now=read,r=review;
  if(r&&!submitting&&(reviewedCompanyChanged(now,r.preview)||!currentQuote(now,r.preview.query)))untrack(()=>clearReview('stale'));
  if(r&&(view.connection!=='ready'||view.role==='observer'))untrack(()=>clearReview());
 });
 // The source window resets its list on a mode change; a company leaving the
 // shown list drops its selection.
 function setMode(next:MarketMode,focus=false){
  if(mode!==next){mode=next;selected=undefined;clearReview();}
  if(focus)queueMicrotask(()=>document.getElementById(`market-mode-${next}`)?.focus());
 }
 function modeKey(event:KeyboardEvent){
  const i=marketModes.indexOf(mode);
  const next=['ArrowRight','ArrowDown','ArrowLeft','ArrowUp'].includes(event.key)?marketModes[(i+1)%2]:
   event.key==='Home'?marketModes[0]:event.key==='End'?marketModes[1]:undefined;
  if(next){event.preventDefault();setMode(next,true);}
 }
 $effect(()=>{if(selected&&shown&&!rows.some(r=>r.structureId===selected))untrack(()=>{selected=undefined;});});
 $effect(()=>()=>{wanted=undefined;controller?.abort();version++;request?.abort();});
 const tradeLabel=$derived(mode==='buy'?text.marketBuy:text.marketSell);
 const statusText=$derived(status==='checking'?text.marketChecking:status==='stale'?text.marketStale:status==='unavailable'?text.marketTradeUnavailable:
  status==='failed'?text.marketQuoteFailed:status==='bought'?text.marketBought:status==='sold'?text.marketSold:status==='rejected'?text[view.feedback as keyof typeof text]??'':'');
</script>
<section class="subsidiary-market" aria-label={text.subsidiaryMarket} data-testid="subsidiary-market" data-mode={mode}>
 {#if !mixed}<p role="status">{text.marketNotMixed}</p>
 {:else}
  <div class="market-modes" role="radiogroup" aria-label={text.marketShow}>
   {#each marketModes as m (m)}
    <button type="button" role="radio" id={`market-mode-${m}`} data-testid={`market-mode-${m}`} aria-checked={mode===m}
     tabindex={mode===m?0:-1} onclick={()=>setMode(m)} onkeydown={modeKey}>{text[modeLabels[m]]}</button>
   {/each}
  </div>
  <ScrollFrame><div class="table-scroll" aria-busy={!current}>
   <table data-testid="market-table" data-mode={mode}>
    <caption class="visually-hidden">{text[modeLabels[mode]]}</caption>
    <thead><tr><th scope="col">{text.marketName}</th><th scope="col">{text.marketPrice}</th><th scope="col">{text.marketProfit}</th>
     <th scope="col">{text.marketSales}</th><th scope="col">{text.marketCost}</th></tr></thead>
    <tbody>
     {#each rows as r (r.structureId)}
      <!-- The radio is the keyboard selection; the row click is its pointer shortcut. -->
      <!-- svelte-ignore a11y_click_events_have_key_events a11y_no_noninteractive_element_interactions -->
      <tr data-company={r.structureId} class:selected={selected===r.structureId} onclick={()=>{if(selected!==r.structureId){selected=r.structureId;clearReview();}}}>
       <th scope="row"><label><input type="radio" name="market-company" value={r.structureId} checked={selected===r.structureId}
        onchange={()=>{selected=r.structureId;clearReview();}}/> <span data-column="name">{name(r.structure)}</span></label>
        <small data-column="location">{r.structure.location.x}, {r.structure.location.y}, {r.structure.location.z}</small></th>
       <td data-column="price">{formatMoney(r.marketPrice,view.locale)}</td>
       <td data-column="profit" class:negative={BigInt(r.profit)<0n}>{formatMoney(r.profit,view.locale)}</td>
       <td data-column="sales" class:negative={BigInt(r.sales)<0n}>{formatMoney(r.sales,view.locale)}</td>
       <td data-column="cost">{formatMoney(r.cost,view.locale)}</td>
      </tr>
     {/each}
    </tbody>
   </table>
  </div></ScrollFrame>
  {#if review}
   {@const q=review.preview.subsidiary!}
   {@const s=structures.get(q.structureId)}
   <ScrollFrame><section class="market-review" aria-labelledby="market-review-title" data-testid="market-review" data-company={q.structureId} data-action={review.mode}>
    <h3 id="market-review-title">{review.mode==='buy'?text.marketReviewBuy:text.marketReviewSell}</h3>
    <dl class="details">
     <div><dt>{text.marketName}</dt><dd data-testid="market-review-name">{s?name(s):q.structureId}</dd></div>
     {#if s}<div><dt>{text.marketLocation}</dt><dd>{s.location.x}, {s.location.y}, {s.location.z}</dd></div>{/if}
     <div><dt>{text.marketProfit}</dt><dd>{formatMoney(q.profit,view.locale)}</dd></div>
     <div><dt>{text.marketSales}</dt><dd>{formatMoney(q.sales,view.locale)}</dd></div>
     <div><dt>{text.marketCost}</dt><dd>{formatMoney(q.cost,view.locale)}</dd></div>
     <div><dt>{review.mode==='buy'?text.marketPurchasePrice:text.marketSalePrice}</dt><dd data-testid="market-review-price">{formatMoney(review.preview.amount,view.locale)}</dd></div>
    </dl>
    <div class="form-actions">
     <button type="button" class="primary" id="market-confirm" data-testid="market-confirm" disabled={blocked||submitting} onclick={confirm}>{review.mode==='buy'?text.marketConfirmBuy:text.marketConfirmSell}</button>
     <button type="button" data-testid="market-cancel" disabled={submitting} onclick={cancel}>{text.marketCancel}</button>
    </div>
   </section></ScrollFrame>
  {/if}
  <footer>
   {#if shown&&!rows.length}<p class="hint" data-testid="market-empty">{mode==='buy'?text.marketEmptyOther:text.marketEmptyOwn}</p>{/if}
   {#if shown}<p class="hint" data-testid="market-observed" data-minute={shown.observedMinute}>{text.marketObservedAt}: {formatGameTime(shown.observedMinute,view.locale,true)}</p>{/if}
   {#if !shown}<p role="status" data-testid="market-loading">{failed?text.marketFailed:text.marketLoading}</p>{/if}
   {#if failed}<button type="button" onclick={()=>{failed=false;retry++;}}>{text.retryNow}</button>{/if}
   <div class="form-actions">
    <button type="button" data-testid="market-go" disabled={!row} onclick={()=>{if(row)ongo(row.structureId);}}>{text.marketGo}</button>
    <button type="button" data-testid="market-inspect" disabled={!row} onclick={()=>{if(row)oninspect(row.structureId);}}>{text.marketInspect}</button>
    <button type="button" id="market-trade" data-testid="market-trade" disabled={!row||blocked||status==='checking'||!!review} onclick={check}>{tradeLabel}</button>
   </div>
   {#if view.role==='observer'}<p class="hint" data-testid="market-observer">{text.marketObserverHint}</p>{/if}
   <p role="status" data-testid="market-status">{statusText}</p>
  </footer>
 {/if}
</section>
<style>
 :global(.panel-body:has(> .subsidiary-market)){display:flex;flex-direction:column}
 /* The list yields space to the trade review, keeping the footer in view. */
 .subsidiary-market{display:grid;grid-template-rows:auto minmax(0,1fr) minmax(0,auto) auto;min-height:0}
 footer{grid-row:4}
 footer p:last-child{margin-block-end:0}
 .market-modes{display:flex;flex-wrap:wrap;gap:.25rem;margin:.5rem 0}
 .market-modes [role="radio"]{flex:1 1 auto;min-width:6em}
 .market-modes [aria-checked="true"]{font-weight:700;outline:2px solid currentColor;outline-offset:-2px}
 .table-scroll{overflow:auto;overscroll-behavior:contain}
 table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}
 th,td{padding:.35em .25em;text-align:end;white-space:nowrap}
 th:first-child{text-align:start;white-space:normal;min-width:9em}
 tbody tr{cursor:pointer}
 tbody tr.selected{outline:2px solid currentColor;outline-offset:-2px}
 tbody label{display:inline-flex;align-items:center;gap:.25em;min-height:var(--target,32px)}
 tbody input{width:16px;min-height:16px;margin:0}
 tbody small{display:block;opacity:.8}
 td.negative{color:var(--danger,#b3261e)}
 /* The name column stays visible while wide amounts scroll sideways. */
 tbody th,thead th{position:sticky;background:var(--ui-window-background)}
 tbody th,thead th:first-child{inset-inline-start:0}
 thead th{inset-block-start:0;z-index:1}
 thead th:first-child{z-index:2}
 .market-review{overflow:auto;overscroll-behavior:contain;border:1px solid var(--border,currentColor);border-radius:.4rem;padding:.5rem .75rem}
 .market-review h3{margin:0 0 .25rem}
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
</style>
