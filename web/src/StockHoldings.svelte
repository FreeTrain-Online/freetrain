<script lang="ts">
 // P8-16 stock holdings: ExAV StocksWindow (保有株式一覧) with buildRetainingList's
 // columns (銘柄, 現在株価, 前日比, 購入価格(平均), 保有株数, 資産評価額), the market
 // status label (tl_status 営業中/時間外/休日), the selected holding's chart and the
 // 取引窓口 button that opens the stock market. Holdings are the published companies
 // with units held (StockCompanyModule's retains set); book cost (moneySpent) and
 // gain (market value less book cost) are added so the window shows what was paid.
 import StockChart from './StockChart.svelte';
 import {messages} from './lib/localization.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {assessed,averageCost,companyLabel,formatChange,formatUnits,gain,holdings,marketStatus,perShare,priceChange,publishedMarket} from './lib/stock-market.ts';
 import type {ShellState} from './lib/shell-model.ts';
 let {view,onmarket}:{view:ShellState;onmarket:(id:string|undefined,source?:HTMLElement)=>void}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const market=$derived(publishedMarket(read));
 const rows=$derived(holdings(market));
 const status=$derived(read?marketStatus(read.tick):'closed');
 let selected=$state<string>();
 const company=$derived(rows.find(c=>c.id===selected));
 const money=(v:bigint|string)=>formatMoney(v,view.locale);
 const totals=$derived({book:rows.reduce((t,c)=>t+BigInt(c.moneySpent),0n),value:rows.reduce((t,c)=>t+assessed(c),0n),gain:rows.reduce((t,c)=>t+gain(c),0n)});
</script>
<section class="shares-holdings" aria-label={text.sharesHoldings} data-testid="shares-holdings" data-status={status}>
 {#if !mixed}<p role="status">{text.sharesNotMixed}</p>
 {:else}
  <div class="holdings-head">
   <p><span>{text.sharesStatus}</span> <strong data-testid="shares-holdings-status" data-status={status}>{status==='open'?text.sharesOpen:status==='closed'?text.sharesClosed:text.sharesHoliday}</strong></p>
   <button type="button" data-testid="shares-holdings-counter" onclick={event=>onmarket(selected,event.currentTarget)}>{text.sharesTradingCounter}</button>
  </div>
  {#if !rows.length}<p data-testid="shares-holdings-empty">{text.sharesNoHoldings}</p>
  {:else}
   <div class="table-scroll">
    <table data-testid="shares-holdings-table">
     <thead><tr><th scope="col">{text.sharesCompany}</th><th scope="col">{text.sharesPrice}</th><th scope="col">{text.sharesChange}</th>
      <th scope="col">{text.sharesAverage}</th><th scope="col">{text.sharesOwned}</th><th scope="col">{text.sharesBookCost}</th>
      <th scope="col">{text.sharesAssessed}</th><th scope="col">{text.sharesGain}</th></tr></thead>
     <tbody>
      {#each rows as c (c.id)}
       {@const change=priceChange(c)}
       {@const g=gain(c)}
       <tr data-id={c.id} class:selected={selected===c.id}>
        <th scope="row" data-column="name"><button type="button" class="link" data-testid={`shares-holding-${c.id}`} aria-pressed={selected===c.id} onclick={()=>{selected=c.id;}}>{companyLabel(c.id,view.locale)}</button></th>
        <td data-column="price">{money(perShare(c.price))}</td>
        <td data-column="change" class:up={change>0} class:down={change<0}>{formatChange(change,view.locale)}</td>
        <td data-column="average">{money(perShare(averageCost(c)))}</td>
        <td data-column="owned">{formatUnits(c.owned,view.locale)}</td>
        <td data-column="book">{money(c.moneySpent)}</td>
        <td data-column="assessed">{money(assessed(c))}</td>
        <td data-column="gain" class:up={g>0n} class:down={g<0n}>{money(g)}</td>
       </tr>
      {/each}
     </tbody>
     <tfoot><tr><th scope="row" colspan="5">{text.sharesTotal}</th><td data-testid="shares-holdings-book">{money(totals.book)}</td>
      <td data-testid="shares-holdings-assessed">{money(totals.value)}</td><td data-testid="shares-holdings-gain">{money(totals.gain)}</td></tr></tfoot>
    </table>
   </div>
   {#if company&&read}<StockChart company={company} locale={view.locale} minute={read.tick} testid="shares-holdings-chart"/>{/if}
  {/if}
  <p class="hint">{text.sharesHoldingsHelp}</p>
 {/if}
</section>
<style>
 .holdings-head{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:.5rem}
 .table-scroll{overflow-x:auto}
 table{border-collapse:collapse;width:100%;font-variant-numeric:tabular-nums}
 th,td{padding:.15rem .4rem;text-align:end;white-space:nowrap}
 th[scope="row"]{text-align:start}
 tr.selected{outline:2px solid currentColor;outline-offset:-2px}
 .up{color:var(--chart-up,#2563eb)}
 .down{color:var(--chart-down,#dc2626)}
 tfoot th,tfoot td{border-top:1px solid currentColor;font-weight:700}
 button.link{background:none;border:none;padding:0;text-decoration:underline;color:inherit;cursor:pointer;min-height:var(--target,24px);text-align:start}
</style>
