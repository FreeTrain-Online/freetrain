<script lang="ts">
 // P8-10 subsidiary market: ExAV MarketWindow (子会社取引, menu 子会社売買). The
 // 自社/他社 toggle shows the SELL list (owned companies) or the BUY list (listed
 // companies, newest first); each row has 名前/評価額/収支/売上/経費 plus its
 // location. 移動 (Go to) frames the owner on the map; 購入/売却 reviews the
 // company's current quote and trades only after Confirm (ECON-D031). Lists and
 // columns are server observations; the mode and selection are local.
 import {untrack} from 'svelte';
 import PropertyTrade from './PropertyTrade.svelte';
 import ScrollFrame from './ScrollFrame.svelte';
 import {interpolate,messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {cityBuildingName} from './lib/fixed-city-edit.ts';
 import {currentMarket,initialMarketMode,marketModes,marketQuery,subsidiaryMarketKey,type MarketMode} from './lib/subsidiary-market.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {SubsidiaryMarketReport} from './generated/contracts.ts';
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
 const name=(s:(typeof rows)[number]['structure'])=>cityBuildingName(catalog,s.definition,view.locale);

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

 let trade=$state<ReturnType<typeof PropertyTrade>>();
 export function escape():boolean{return trade?.escape()??false;}
 // The source window resets its list on a mode change; a company leaving the
 // shown list drops its selection.
 function setMode(next:MarketMode,focus=false){
  if(mode!==next){mode=next;selected=undefined;trade?.clearReview();}
  if(focus)queueMicrotask(()=>document.getElementById(`market-mode-${next}`)?.focus());
 }
 function modeKey(event:KeyboardEvent){
  const i=marketModes.indexOf(mode);
  const next=['ArrowRight','ArrowDown','ArrowLeft','ArrowUp'].includes(event.key)?marketModes[(i+1)%2]:
   event.key==='Home'?marketModes[0]:event.key==='End'?marketModes[1]:undefined;
  if(next){event.preventDefault();setMode(next,true);}
 }
 $effect(()=>{if(selected&&shown&&!rows.some(r=>r.structureId===selected))untrack(()=>{selected=undefined;});});
 $effect(()=>()=>{wanted=undefined;controller?.abort();});
 const tradeLabel=$derived(mode==='buy'?text.marketBuy:text.marketSell);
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
      <tr data-company={r.structureId} class:selected={selected===r.structureId} onclick={()=>{if(selected!==r.structureId){selected=r.structureId;trade?.clearReview();}}}>
       <th scope="row"><label><input type="radio" name="market-company" value={r.structureId} checked={selected===r.structureId}
        onchange={()=>{selected=r.structureId;trade?.clearReview();}}/> <span data-column="name">{name(r.structure)}</span></label>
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
  <PropertyTrade bind:this={trade} {model} {view} {mode} property={row?.structure} name={row?name(row.structure):undefined}
   label={tradeLabel} ontraded={()=>{selected=undefined;}}>
   {#snippet children(button,statusText)}
    <footer>
     {#if shown&&!rows.length}<p class="hint" data-testid="market-empty">{mode==='buy'?text.marketEmptyOther:text.marketEmptyOwn}</p>{/if}
     {#if shown}<p class="hint market-observed" data-testid="market-observed" data-minute={shown.observedMinute}>{interpolate(text.marketObservedAt,{time:formatGameTime(shown.observedMinute,view.locale,true)})}</p>{/if}
     {#if !shown}<p role="status" data-testid="market-loading">{failed?text.marketFailed:text.marketLoading}</p>{/if}
     {#if failed}<button type="button" onclick={()=>{failed=false;retry++;}}>{text.retryNow}</button>{/if}
     <div class="form-actions">
      <button type="button" data-testid="market-go" disabled={!row} onclick={()=>{if(row)ongo(row.structureId);}}>{text.marketGo}</button>
      <button type="button" data-testid="market-inspect" disabled={!row} onclick={()=>{if(row)oninspect(row.structureId);}}>{text.marketInspect}</button>
      {@render button()}
     </div>
     {#if view.role==='observer'}<p class="hint" data-testid="market-observer">{text.marketObserverHint}</p>{/if}
     <p role="status" data-testid="market-status">{statusText}</p>
    </footer>
   {/snippet}
  </PropertyTrade>
 {/if}
</section>
<style>
 :global(.panel-body:has(> .subsidiary-market)){display:flex;flex-direction:column}
 /* The list yields space to the trade review, keeping the footer in view. */
 .subsidiary-market{display:grid;grid-template-rows:auto minmax(0,1fr) minmax(0,auto) auto;min-height:0}
 footer{grid-row:4}
 .market-observed{white-space:pre-line;margin-block:4px}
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
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
</style>
