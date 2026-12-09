<script lang="ts">
 // P8-16 stock market: ExAV StockMarketForm (株式市場, menu 証券会社). The source
 // lists every company (StocksListHelper: 銘柄, 業種, 現在株価, 前日比, 市場株数,
 // 配当利回, 保有株数), charts the selected one and trades it on the 購入/売却 tabs
 // with 手数料 and 支払/収入 shown as the units are typed. Here the list is grouped
 // by business type, both in catalog order. A trade reviews the server's `company`
 // quote, clamps to the editor's MAX and sends only on Confirm; the server refuses
 // rather than re-clamps (ECON-F004). ECON-D038: trades are admitted only while the
 // market is open; the panel opens at any time and shows the status and the next
 // opening. ECON-D039: the owner-approved market news, newest first; each new entry
 // is also posted to the news ticker (OWNER-MARKET-NEWS-TICKER-2026-12-09).
 import {untrack} from 'svelte';
 import StockChart from './StockChart.svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {economyQuery} from './lib/economy-edit.ts';
 import {averageCost,benefitPerUnit,businessLabel,catalogCompany,buyTotal,buyableUnits,commission,companyLabel,dividendRatio,formatChange,formatUnits,formatYield,
  marketGroups,marketStatus,newsNewestFirst,newsParts,nextOpening,parseUnits,perShare,priceChange,publishedMarket,reviewChanged,sellTotal,untilOpening} from './lib/stock-market.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {EconomyPreview} from './generated/contracts.ts';
 let {model,view,initial}:{model:ShellModel;view:ShellState;initial?:string}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const market=$derived(publishedMarket(read));
 const groups=$derived(marketGroups(market));
 const status=$derived(read?marketStatus(read.tick):'closed');
 const opening=$derived(read?nextOpening(read.tick):'0');
 const wait=$derived(read?untilOpening(read.tick,opening):{hours:0,minutes:0});
 const closed=$derived(status!=='open');
 let selected=$state<string|undefined>(untrack(()=>initial));
 const company=$derived(market?.companies.find(c=>c.id===selected));
 type Tab='buy'|'sell';
 let tab=$state<Tab>('buy'),buyText=$state('0'),sellText=$state('0');
 const cash=$derived(read?.cash??'0');
 const buyMax=$derived(company?Math.max(0,buyableUnits(company,cash)):0);
 const sellMax=$derived(company?.owned??0);
 const typed=$derived(parseUnits(tab==='buy'?buyText:sellText));

 // Review: the server's current quote, the clamped units, then Confirm or Cancel.
 type Review={kind:Tab;preview:EconomyPreview;price:number;units:number;clamped:boolean};
 type Phase='idle'|'checking'|'stale'|'closed'|'unavailable'|'failed'|'nothing'|'invalid'|'done'|'rejected';
 let review=$state.raw<Review>(),phase=$state<Phase>('idle'),done=$state<Tab>();
 let version=0,request:AbortController|undefined,submitting=$state(false);
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function clearReview(next:Phase='idle'){version++;request?.abort();review=undefined;phase=next;}
 function select(id:string){
  if(selected!==id){selected=id;buyText='0';sellText='0';clearReview();}
  queueMicrotask(()=>document.getElementById('shares-detail')?.focus());
 }
 async function check(kind:Tab){
  clearReview();
  const now=view.read,c=company;if(blocked||!now||!c)return;
  if(marketStatus(now.tick)!=='open'){phase='closed';return;}
  const requested=parseUnits(kind==='buy'?buyText:sellText);
  if(requested===undefined){phase='invalid';return;}
  const query=economyQuery(now,'company',c.id);if(!query){phase='unavailable';return;}
  const target=++version;request=new AbortController();phase='checking';
  try{
   const preview=await model.previewEconomy(query,request.signal);
   if(target!==version)return;
   const quoted=preview.company;
   if(preview.reason!==null||!quoted){phase='closed';return;}
   const price=Number(preview.amount);
   // The editor's MAX at the quoted price: calcBuyableStocks with the current funds,
   // or the units held. Typed units above it are clamped (ECON-F004).
   const max=kind==='buy'?Math.max(0,buyableUnits(quoted,view.read?.cash??now.cash)):quoted.owned;
   const units=Math.min(requested,max);
   if(units<=0){phase='nothing';return;}
   review={kind,preview,price,units,clamped:units<requested};phase='idle';
   queueMicrotask(()=>document.getElementById('shares-confirm')?.focus());
  }catch{if(target===version)phase='failed';}
 }
 async function confirm(){
  const r=review;if(!r||blocked||submitting)return;
  const target=version;submitting=true;
  const accepted=await model.send({kind:'tradeStock',query:r.preview.query,action:r.kind,amount:r.units,expectedPrice:r.preview.amount});
  submitting=false;if(target!==version)return;
  clearReview(accepted?'done':view.feedback==='staleRevision'?'stale':view.feedback==='operationUnavailable'?'unavailable':'rejected');
  if(accepted){done=r.kind;if(r.kind==='buy')buyText='0';else sellText='0';}
  queueMicrotask(()=>document.getElementById(`shares-action-${r.kind}`)?.focus());
 }
 function cancel():boolean{
  if(!review&&phase!=='checking')return false;
  const kind=review?.kind;clearReview();
  queueMicrotask(()=>document.getElementById(kind?`shares-action-${kind}`:`shares-tab-${tab}`)?.focus());return true;
 }
 // Escape cancels a review before the shell closes the panel.
 export function escape():boolean{return cancel();}
 // A peer trade or the three-hourly update moving the price, the market closing or
 // an expired quote invalidates the review; nothing is booked.
 $effect(()=>{
  const now=read,r=review;
  if(r&&!submitting&&reviewChanged(now,r.preview.query,r.price))untrack(()=>clearReview(now&&marketStatus(now.tick)!=='open'?'closed':'stale'));
  if(r&&(view.connection!=='ready'||view.role==='observer'))untrack(()=>clearReview());
 });
 // A company that leaves the published market leaves the selection.
 $effect(()=>{const m=market;if(selected&&m&&!m.companies.some(c=>c.id===selected))untrack(()=>{selected=undefined;clearReview();});});
 function setTab(next:Tab,focus=false){
  if(tab!==next){tab=next;clearReview();}
  queueMicrotask(()=>document.getElementById(focus?`shares-tab-${next}`:`shares-units-${next}`)?.focus());
 }
 function tabKey(event:KeyboardEvent){
  const order:Tab[]=['buy','sell'],i=order.indexOf(tab);
  const next=['ArrowRight','ArrowDown','ArrowLeft','ArrowUp'].includes(event.key)?order[1-i]:event.key==='Home'?'buy':event.key==='End'?'sell':undefined;
  if(next){event.preventDefault();setTab(next,true);}
 }
 $effect(()=>()=>{version++;request?.abort();});
 const money=(v:bigint|string|number)=>formatMoney(BigInt(v),view.locale);
 const units=(v:number|bigint)=>formatUnits(v,view.locale);
 const statusLabel=$derived(status==='open'?text.sharesOpen:status==='closed'?text.sharesClosed:text.sharesHoliday);
 const stateText=$derived(phase==='checking'?text.sharesChecking:phase==='stale'?text.sharesStale:phase==='closed'?text.sharesWait:
  phase==='unavailable'?text.sharesUnavailable:phase==='failed'?text.sharesQuoteFailed:phase==='nothing'?text.sharesNothing:
  phase==='invalid'?text.sharesInvalidUnits:phase==='done'?(done==='buy'?text.sharesBought:text.sharesSold):
  phase==='rejected'?text[view.feedback as keyof typeof text]??'':'');
 const actionDisabled=$derived(blocked||closed||phase==='checking'||!!review);
 const news=$derived(newsNewestFirst(market));
</script>
<section class="shares-market" aria-label={text.sharesMarket} data-testid="shares-market" data-status={status}>
 {#if !mixed}<p role="status">{text.sharesNotMixed}</p>
 {:else}
  <dl class="details shares-summary">
   <div><dt>{text.sharesStatus}</dt><dd data-testid="shares-status" data-status={status}>{statusLabel}</dd></div>
   {#if closed}<div><dt>{text.sharesNextOpening}</dt><dd data-testid="shares-opening" data-minute={opening}>{text.sharesOpensIn.replace('{date}',formatGameTime(opening,view.locale,true))
    .replace('{hours}',String(wait.hours)).replace('{minutes}',String(wait.minutes))}</dd></div>{/if}
   <div><dt>{text.sharesCash}</dt><dd data-testid="shares-cash">{money(cash)}</dd></div>
  </dl>
  {#if closed}<p class="hint" data-testid="shares-wait">{text.sharesWait}</p>{/if}
  {#if !market}<p role="status" data-testid="shares-not-opened">{text.sharesNotOpened}</p>
  {:else}
   <p class="hint">{text.sharesUnitsNote}</p>
   <div class="table-scroll">
    <table class="shares-list" data-testid="shares-companies">
     <thead><tr><th scope="col">{text.sharesCompany}</th><th scope="col">{text.sharesPrice}</th><th scope="col">{text.sharesChange}</th>
      <th scope="col">{text.sharesInMarket}</th><th scope="col">{text.sharesYield}</th><th scope="col">{text.sharesOwned}</th></tr></thead>
     {#each groups as g (g.type)}
      <tbody data-type={g.type}>
       <tr class="sector"><th scope="rowgroup" colspan="6" data-testid={`shares-sector-${g.type}`}>{businessLabel(g.type,view.locale)}</th></tr>
       {#each g.companies as c (c.id)}
        {@const change=priceChange(c)}
        <tr data-id={c.id} class:selected={selected===c.id}>
         <th scope="row" data-column="name"><button type="button" class="link" data-testid={`shares-company-${c.id}`} aria-pressed={selected===c.id} onclick={()=>select(c.id)}>{companyLabel(c.id,view.locale)}</button></th>
         <td data-column="price">{money(perShare(c.price))}</td>
         <td data-column="change" class:up={change>0} class:down={change<0}>{formatChange(change,view.locale)}</td>
         <td data-column="inMarket">{units(c.inMarket)}</td>
         <td data-column="yield">{formatYield(dividendRatio(c),view.locale)}</td>
         <td data-column="owned">{units(c.owned)}</td>
        </tr>
       {/each}
      </tbody>
     {/each}
    </table>
   </div>
   {#if company}
    {@const c=company}
    <section id="shares-detail" class="shares-detail" tabindex="-1" aria-labelledby="shares-detail-title" data-testid="shares-detail" data-id={c.id}>
     <h3 id="shares-detail-title">{companyLabel(c.id,view.locale)} <small>{businessLabel(catalogCompany(c.id)?.type??'',view.locale)}</small></h3>
     {#if read}<StockChart company={c} locale={view.locale} minute={read.tick}/>{/if}
     <div class="shares-tabs" role="tablist" aria-label={text.sharesMarket}>
      {#each ['buy','sell'] as const as t (t)}
       <button type="button" role="tab" id={`shares-tab-${t}`} data-testid={`shares-tab-${t}`} aria-selected={tab===t} aria-controls="shares-tab-panel"
        tabindex={tab===t?0:-1} onclick={()=>setTab(t)} onkeydown={tabKey}>{t==='buy'?text.sharesTabBuy:text.sharesTabSell}</button>
      {/each}
     </div>
     <div id="shares-tab-panel" role="tabpanel" aria-labelledby={`shares-tab-${tab}`} data-tab={tab}>
      {#if tab==='buy'}
       {@const n=typed??0}
       <dl class="details">
        <div><dt>{text.sharesOwned}</dt><dd data-testid="shares-owned">{units(c.owned)}</dd></div>
        <div><dt>{text.sharesCash}</dt><dd data-testid="shares-buy-cash">{money(cash)}</dd></div>
       </dl>
       <div class="amount">
        <label for="shares-units-buy">{text.sharesBuyUnits}</label>
        <input id="shares-units-buy" data-testid="shares-units-buy" inputmode="numeric" autocomplete="off" bind:value={buyText} oninput={()=>clearReview()}/>
        <button type="button" data-testid="shares-max-buy" onclick={()=>{buyText=String(buyMax);clearReview();}}>{text.sharesMax}</button>
       </div>
       <dl class="details">
        <div><dt>{text.sharesCommission}</dt><dd data-testid="shares-commission-buy">{money(commission(c.price,n))}</dd></div>
        <div><dt>{text.sharesPayment}</dt><dd data-testid="shares-total-buy">{money(buyTotal(c.price,n))}</dd></div>
       </dl>
       <div class="form-actions"><button type="button" id="shares-action-buy" data-testid="shares-action-buy" disabled={actionDisabled} onclick={()=>check('buy')}>{text.sharesBuy}</button></div>
      {:else}
       {@const n=typed??0}
       <dl class="details">
        <div><dt>{text.sharesOwned}</dt><dd data-testid="shares-owned">{units(c.owned)}</dd></div>
        <div><dt>{text.sharesAveragePerShare}</dt><dd data-testid="shares-average">{money(perShare(averageCost(c)))}</dd></div>
        <div><dt>{text.sharesBenefitPerShare}</dt><dd data-testid="shares-benefit">{money(perShare(benefitPerUnit(c)))}</dd></div>
       </dl>
       <div class="amount">
        <label for="shares-units-sell">{text.sharesSellUnits}</label>
        <input id="shares-units-sell" data-testid="shares-units-sell" inputmode="numeric" autocomplete="off" bind:value={sellText} oninput={()=>clearReview()}/>
        <button type="button" data-testid="shares-max-sell" onclick={()=>{sellText=String(sellMax);clearReview();}}>{text.sharesMax}</button>
       </div>
       <dl class="details">
        <div><dt>{text.sharesCommission}</dt><dd data-testid="shares-commission-sell">{money(commission(c.price,n))}</dd></div>
        <div><dt>{text.sharesIncome}</dt><dd data-testid="shares-total-sell">{money(sellTotal(c.price,n))}</dd></div>
       </dl>
       <div class="form-actions"><button type="button" id="shares-action-sell" data-testid="shares-action-sell" disabled={actionDisabled} onclick={()=>check('sell')}>{text.sharesSell}</button></div>
      {/if}
     </div>
     {#if review}
      {@const r=review}
      <section class="shares-review" aria-labelledby="shares-review-title" data-testid="shares-review" data-kind={r.kind}>
       <h3 id="shares-review-title">{r.kind==='buy'?text.sharesBuy:text.sharesSell} · {companyLabel(r.preview.query.id,view.locale)}</h3>
       {#if r.clamped}<p role="alert" data-testid="shares-clamped">{(r.kind==='buy'?text.sharesClampedBuy:text.sharesClampedSell).replace('{units}',units(r.units))}</p>{/if}
       <dl class="details">
        <div><dt>{text.sharesUnits}</dt><dd data-testid="shares-review-units">{units(r.units)}</dd></div>
        <div><dt>{text.sharesPrice}</dt><dd data-testid="shares-review-price">{money(perShare(r.price))}</dd></div>
        <div><dt>{text.sharesUnitPrice}</dt><dd data-testid="shares-review-unit-price">{money(r.price)}</dd></div>
        <div><dt>{text.sharesCommission}</dt><dd data-testid="shares-review-commission">{money(commission(r.price,r.units))}</dd></div>
        <div><dt>{r.kind==='buy'?text.sharesPayment:text.sharesIncome}</dt><dd data-testid="shares-review-total">{money(r.kind==='buy'?buyTotal(r.price,r.units):sellTotal(r.price,r.units))}</dd></div>
       </dl>
       <div class="form-actions">
        <button type="button" class="primary" id="shares-confirm" data-testid="shares-confirm" disabled={blocked||submitting} onclick={confirm}>{r.kind==='buy'?text.sharesConfirmBuy:text.sharesConfirmSell}</button>
        <button type="button" data-testid="shares-cancel" disabled={submitting} onclick={cancel}>{text.sharesCancelReview}</button>
       </div>
      </section>
     {/if}
    </section>
   {/if}
   {#if view.role==='observer'}<p class="hint" data-testid="shares-observer">{text.sharesObserverHint}</p>{/if}
   <p role="status" data-testid="shares-message" data-state={phase}>{stateText}</p>
   <section class="shares-news" aria-labelledby="shares-news-title" data-testid="shares-news">
    <h3 id="shares-news-title">{text.sharesNews}</h3>
    {#if news.length}
     <ol>
      {#each news as n (n.sequence)}
       <li data-sequence={n.sequence} data-event={n.event}>
        <time data-minute={n.minute}>{formatGameTime(n.minute,view.locale)}</time>
        <!-- A company's name in the news is a link that selects it (its chart and trading). -->
        {#each newsParts(n,view.locale) as parts,i (i)}<span class="news-line">{#each parts as p,j (j)}{#if p.company}<button type="button" class="link" data-testid={`shares-news-company-${p.company}`} onclick={()=>select(p.company!)}>{p.text}</button>{:else}{p.text}{/if}{/each}</span>{/each}
       </li>
      {/each}
     </ol>
    {:else}<p data-testid="shares-news-empty">{text.sharesNewsEmpty}</p>{/if}
   </section>
  {/if}
 {/if}
</section>
<style>
 .table-scroll{overflow-x:auto;max-height:20rem;overflow-y:auto}
 .shares-list{border-collapse:collapse;width:100%;font-variant-numeric:tabular-nums}
 .shares-list th,.shares-list td{padding:.15rem .4rem;text-align:end;white-space:nowrap}
 .shares-list th[scope="row"],.shares-list .sector th{text-align:start}
 .shares-list .sector th{font-weight:700;padding-top:.4rem}
 .shares-list tr.selected{outline:2px solid currentColor;outline-offset:-2px}
 .shares-list .up{color:var(--chart-up,#2563eb)}
 .shares-list .down{color:var(--chart-down,#dc2626)}
 button.link{background:none;border:none;padding:0;text-decoration:underline;color:inherit;cursor:pointer;min-height:var(--target,24px);text-align:start}
 .shares-detail{margin:.75rem 0;outline:none}
 .shares-tabs{display:flex;gap:.25rem;margin:.5rem 0}
 .shares-tabs [role="tab"]{flex:1 1 auto;min-width:5em}
 .shares-tabs [aria-selected="true"]{font-weight:700;outline:2px solid currentColor;outline-offset:-2px}
 .amount{display:flex;flex-wrap:wrap;align-items:center;gap:.25rem .5rem;margin:.25rem 0}
 .amount input{flex:1 1 8em;min-width:0;font-variant-numeric:tabular-nums;text-align:end}
 .shares-review{border:1px solid var(--border,currentColor);border-radius:.4rem;padding:.5rem .75rem;margin:.75rem 0}
 .shares-review h3{margin:0 0 .25rem}
 .shares-news ol{list-style:none;padding:0;margin:0;max-height:12rem;overflow-y:auto}
 .shares-news li{display:flex;flex-wrap:wrap;gap:.25rem .5rem;padding:.2rem 0;border-bottom:1px solid var(--border,#8884)}
 .shares-news time{font-variant-numeric:tabular-nums;opacity:.8}
 .shares-news button.link{box-shadow:none;min-width:0;min-height:0;vertical-align:baseline}
</style>
