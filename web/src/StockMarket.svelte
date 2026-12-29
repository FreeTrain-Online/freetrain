<script lang="ts">
 // P8-16 stock market: ExAV StockMarketForm (株式市場, menu 証券会社). The source
 // lists every company (StocksListHelper: 銘柄, 業種, 現在株価, 前日比, 市場株数,
 // 発行株数, 配当利回, １株配当, 保有株数) over the chart of the selected one and the
 // 購入/売却 tabs, with 手数料 and 支払/収入 shown as the units are typed or stepped
 // (NumberEditEx), and the securities logo at the lower left (pictureBox1). A review takes
 // the chart's place. A trade reviews the server's `company`
 // quote, clamps to the editor's MAX and sends only on Confirm; the server refuses
 // rather than re-clamps (ECON-F004). ECON-D038: trades are admitted only while the
 // market is open; the panel opens at any time and shows the status and the next
 // opening.
 import ScrollFrame from './ScrollFrame.svelte';
 import {tick,untrack} from 'svelte';
 import StockChart from './StockChart.svelte';
 import StockTable,{type StockColumn} from './StockTable.svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {economyQuery} from './lib/economy-edit.ts';
 import {averageCost,benefitPerUnit,businessLabel,catalogCompany,buyTotal,buyableUnits,commission,companyLabel,dividendPerShare,dividendRatio,formatChange,formatDividend,formatUnits,formatYield,
  marketStatus,nextOpening,parseUnits,perShare,priceChange,publishedMarket,reviewChanged,sellTotal,stepUnits,unitSteps,untilOpening} from './lib/stock-market.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {EconomyPreview} from './generated/contracts.ts';
 let {model,view}:{model:ShellModel;view:ShellState}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const market=$derived(publishedMarket(read));
 const status=$derived(read?marketStatus(read.tick):'closed');
 const opening=$derived(read?nextOpening(read.tick):'0');
 const wait=$derived(read?untilOpening(read.tick,opening):{hours:0,minutes:0});
 const closed=$derived(status!=='open');
 let selected=$state<string>();
 const company=$derived(market?.companies.find(c=>c.id===selected));
 type Tab='buy'|'sell';
 let tab=$state<Tab>('buy'),buyText=$state('0'),sellText=$state('0');
 const cash=$derived(read?.cash??'0');
 const buyMax=$derived(company?Math.max(0,buyableUnits(company,cash)):0);
 const sellMax=$derived(company?.owned??0);
 const typed=$derived(parseUnits(tab==='buy'?buyText:sellText));

 let section=$state<HTMLElement>();
 const stacked=640;
 const setUnits=(kind:Tab,value:number)=>{if(kind==='buy')buyText=String(value);else sellText=String(value);clearReview();};
 const step=(kind:Tab,by:number)=>setUnits(kind,stepUnits(kind==='buy'?buyText:sellText,by,kind==='buy'?buyMax:sellMax));

 // Review: the server's current quote, the clamped units, then Confirm or Cancel.
 type Review={kind:Tab;preview:EconomyPreview;price:number;units:number;clamped:boolean};
 type Phase='idle'|'checking'|'stale'|'closed'|'unavailable'|'failed'|'nothing'|'invalid'|'done'|'rejected';
 let review=$state.raw<Review>(),phase=$state<Phase>('idle'),done=$state<Tab>();
 let version=0,request:AbortController|undefined,submitting=$state(false);
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function clearReview(next:Phase='idle'){version++;request?.abort();review=undefined;phase=next;}
 export function select(id:string){
  if(selected!==id){selected=id;buyText='0';sellText='0';clearReview();}
  // As in the source list, focus stays on the row. Where the parts are stacked, the chart comes into view.
  void tick().then(()=>{if(section&&section.clientWidth<stacked)document.getElementById('shares-detail')?.scrollIntoView({block:'nearest'});});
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
 const actionDisabled=$derived(!company||blocked||closed||phase==='checking'||!!review);
 const short=(v:number)=>v>=1000?`${v/1000}K`:String(v);
 const sector=(id:string)=>businessLabel(catalogCompany(id)?.type??'',view.locale);
 const columns=$derived<StockColumn[]>([
  {key:'name',label:text.sharesCompany,words:true,text:c=>companyLabel(c.id,view.locale),sort:c=>companyLabel(c.id,view.locale)},
  {key:'sector',label:text.sharesSector,words:true,text:c=>sector(c.id),sort:c=>sector(c.id)},
  {key:'price',label:text.sharesPrice,text:c=>money(perShare(c.price)),sort:c=>c.price},
  {key:'change',label:text.sharesChange,text:c=>formatChange(priceChange(c),view.locale),sort:priceChange,tone:priceChange},
  {key:'inMarket',label:text.sharesInMarket,text:c=>units(c.inMarket),sort:c=>c.inMarket},
  {key:'issued',label:text.sharesIssued,text:c=>units(c.total),sort:c=>c.total},
  {key:'yield',label:text.sharesYield,text:c=>formatYield(dividendRatio(c),view.locale),sort:dividendRatio},
  {key:'dividend',label:text.sharesDividend,text:c=>formatDividend(dividendPerShare(c),view.locale),sort:c=>c.dividend},
  {key:'owned',label:text.sharesOwned,text:c=>units(c.owned),sort:c=>c.owned}]);
</script>
{#snippet amount(kind:Tab,label:string,max:number)}
 {@const typedText=kind==='buy'?buyText:sellText}
 <div class="amount">
  <button type="button" class="fill" data-testid={`shares-max-${kind}`} disabled={!company} onclick={()=>setUnits(kind,max)}>{text.sharesMax}</button>
  <div class="steps">{#each unitSteps as n (n)}<button type="button" data-testid={`shares-plus-${kind}-${n}`} aria-label={`+${units(n)}`} disabled={!company} onclick={()=>step(kind,n)}>+{short(n)}</button>{/each}</div>
  <label for={`shares-units-${kind}`}>{label}</label>
  <input id={`shares-units-${kind}`} data-testid={`shares-units-${kind}`} inputmode="numeric" autocomplete="off" disabled={!company} value={typedText}
   oninput={event=>{if(kind==='buy')buyText=event.currentTarget.value;else sellText=event.currentTarget.value;clearReview();}}/>
  <button type="button" class="fill" data-testid={`shares-zero-${kind}`} disabled={!company} onclick={()=>setUnits(kind,0)}>0</button>
  <div class="steps">{#each unitSteps as n (n)}<button type="button" data-testid={`shares-minus-${kind}-${n}`} aria-label={`−${units(n)}`} disabled={!company} onclick={()=>step(kind,-n)}>−{short(n)}</button>{/each}</div>
 </div>
{/snippet}
<section class="shares-market" aria-label={text.sharesMarket} data-testid="shares-market" data-status={status} bind:this={section}>
 {#if !mixed}<p role="status">{text.sharesNotMixed}</p>
 {:else}
  <div class="shares-head"><dl class="shares-hours">
   <dt>{text.sharesStatus}</dt><dd class="status" data-testid="shares-status" data-status={status}>{statusLabel}</dd>
   {#if closed}<dt>{text.sharesNextOpening}</dt><dd data-testid="shares-opening" data-minute={opening}>{text.sharesOpensIn.replace('{date}',formatGameTime(opening,view.locale,true))
    .replace('{hours}',String(wait.hours)).replace('{minutes}',String(wait.minutes))}</dd>{/if}
  </dl>{#if market}<p class="hint">{text.sharesUnitsNote}</p>{/if}</div>
  {#if !market}<p role="status" data-testid="shares-not-opened">{text.sharesNotOpened}</p>
  {:else}
   <ScrollFrame><div class="shares-list"><StockTable companies={market.companies} {columns} locale={view.locale} caption={text.sharesMarket} testid="shares-companies" rowTestid="shares-company" {selected} onselect={select}/></div></ScrollFrame>
   <section id="shares-detail" class="shares-detail" aria-labelledby="shares-detail-title" data-testid="shares-detail" data-id={company?.id}>
    <h3 id="shares-detail-title">{#if company}{companyLabel(company.id,view.locale)} <small>{sector(company.id)}</small>{:else}{text.sharesSelectCompany}{/if}</h3>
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
    <div class="shares-price" hidden={!!review}><StockChart {company} locale={view.locale} minute={read?.tick??'0'}/></div>
    <div class="shares-trade">
     <div class="shares-tabs" role="tablist" aria-label={text.sharesMarket}>
      {#each ['buy','sell'] as const as t (t)}
       <button type="button" role="tab" id={`shares-tab-${t}`} data-testid={`shares-tab-${t}`} aria-selected={tab===t} aria-controls="shares-tab-panel"
        tabindex={tab===t?0:-1} onclick={()=>setTab(t)} onkeydown={tabKey}>{t==='buy'?text.sharesTabBuy:text.sharesTabSell}</button>
      {/each}
     </div>
     <div id="shares-tab-panel" class="shares-page" role="tabpanel" aria-labelledby={`shares-tab-${tab}`} data-tab={tab}>
      {#if tab==='buy'}
       {@const n=typed??0}
       <dl class="shares-fields">
        <dt>{text.sharesOwned}</dt><dd data-testid="shares-owned">{company?units(company.owned):''}</dd>
        <dt>{text.sharesCash}</dt><dd data-testid="shares-cash">{money(cash)}</dd>
       </dl>
       {@render amount('buy',text.sharesBuyUnits,buyMax)}
       <dl class="shares-fields">
        <dt>{text.sharesCommission}</dt><dd data-testid="shares-commission-buy">{company?money(commission(company.price,n)):''}</dd>
        <dt>{text.sharesPayment}</dt><dd data-testid="shares-total-buy">{company?money(buyTotal(company.price,n)):''}</dd>
       </dl>
      {:else}
       {@const n=typed??0}
       <dl class="shares-fields">
        <dt>{text.sharesOwned}</dt><dd data-testid="shares-owned">{company?units(company.owned):''}</dd>
        <dt>{text.sharesAveragePerShare}</dt><dd data-testid="shares-average">{company?money(perShare(averageCost(company))):''}</dd>
       </dl>
       {@render amount('sell',text.sharesSellUnits,sellMax)}
       <dl class="shares-fields">
        <dt>{text.sharesBenefitPerShare}</dt><dd data-testid="shares-benefit">{company?money(perShare(benefitPerUnit(company))):''}</dd>
        <dt>{text.sharesCommission}</dt><dd data-testid="shares-commission-sell">{company?money(commission(company.price,n)):''}</dd>
        <dt>{text.sharesIncome}</dt><dd data-testid="shares-total-sell">{company?money(sellTotal(company.price,n)):''}</dd>
       </dl>
      {/if}
      <!-- Messages stand beside the button, so they take no line of their own. The header shows a
           closed market and its next opening; a review it withdrew is then only announced. -->
      <div class="act">
       {#if view.role==='observer'}<p class="hint" data-testid="shares-observer">{text.sharesObserverHint}</p>{/if}
       <p role="status" class:visually-hidden={phase==='closed'&&closed} data-testid="shares-message" data-state={phase}>{stateText}</p>
       <button type="button" id={`shares-action-${tab}`} data-testid={`shares-action-${tab}`} disabled={actionDisabled} onclick={()=>check(tab)}>{tab==='buy'?text.sharesBuy:text.sharesSell}</button>
      </div>
     </div>
    </div>
    <img class="shares-logo" src="/ui/menu-securities.png" alt="" width="64" height="16" data-testid="shares-logo"/>
   </section>
  {/if}
 {/if}
</section>
<style>
 .shares-market{container-type:inline-size}
 .shares-market p,.shares-market h3{margin:0}
 .shares-head{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:baseline;gap:0 16px;margin-block-end:4px}
 .shares-hours{display:flex;flex-wrap:wrap;gap:0 8px;margin:0}
 dt,.amount label{color:var(--muted)}
 .status{font-weight:700;margin-inline-end:16px}
 .shares-list{height:clamp(160px,34vh - 50px,270px);overflow:auto;border:1px solid var(--border);background:#fff}
 /* StockMarketForm: the chart at the lower left, the trade tabs at the lower right. */
 .shares-detail{display:grid;grid-template-columns:minmax(0,1fr) 340px;grid-template-rows:auto 1fr auto;gap:4px 8px;align-items:start;margin-block-start:8px}
 .shares-detail>h3{grid-column:1/-1}
 .shares-trade{grid-column:2;grid-row:2/span 2}
 .shares-review,.shares-price{grid-column:1;grid-row:2}
 .shares-logo{display:block;grid-column:1;grid-row:3;image-rendering:pixelated}
 .shares-tabs{display:flex;gap:2px;padding-inline:4px}
 .shares-tabs [role="tab"]{min-width:7em;box-shadow:none;margin-block-end:-1px}
 .shares-tabs [aria-selected="true"]{position:relative;font-weight:700;background:var(--ui-window-background);border-block-end-color:transparent}
 .shares-page{display:grid;gap:8px;padding:8px;border:1px solid var(--border)}
 .shares-fields{display:grid;grid-template-columns:auto minmax(0,13em);justify-content:end;gap:4px 8px;align-items:center;margin:0}
 .shares-fields dt{text-align:end;overflow-wrap:normal}
 /* Read-only values are sunken fields, as in the source window. */
 .shares-fields dd{min-height:calc(1.45em + 6px);padding:2px 6px;border:1px solid var(--border);box-shadow:inset 1px 1px #7d877f,inset -1px -1px #fff;text-align:end;white-space:nowrap}
 .amount{display:grid;grid-template-columns:auto minmax(0,1fr);gap:4px;align-items:center}
 .amount label{max-width:8em;text-align:end;overflow-wrap:normal}
 .amount input{font-variant-numeric:tabular-nums;text-align:end}
 .amount .fill{justify-self:end;min-width:4em}
 .steps{display:grid;grid-template-columns:repeat(5,minmax(0,1fr))}
 .steps button{min-width:0;padding-inline:0;font-size:12px;font-variant-numeric:tabular-nums}
 .act{display:flex;align-items:center;justify-content:flex-end;gap:8px}
 .act p{flex:1 1 0;overflow-wrap:normal}
 /* Empty, it stays in the page: a hidden live region would not announce its next text. */
 .act p:empty{flex:0 0 0}
 .act button{flex:none;min-width:8em;font-weight:700}
 .shares-review{display:flex;flex-direction:column;gap:8px;padding:8px;border:1px solid var(--border)}
 .shares-review .details{margin:0}
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
 /* Keep `stacked` in the script equal to this width. */
 @container (max-width:639px){
  .shares-detail{grid-template:none/minmax(0,1fr)}
  .shares-detail>*{grid-area:auto}
  .shares-review{order:1}
  .shares-logo{order:2}
  .shares-tabs{padding-inline:0}
  .shares-tabs [role="tab"]{flex:1 1 auto}
  .shares-fields{grid-template-columns:auto minmax(0,1fr)}
 }
</style>
