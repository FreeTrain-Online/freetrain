<script lang="ts">
 // P8-16 stock holdings: ExAV StocksWindow (保有株式一覧) with buildRetainingList's
 // columns (銘柄, 業種, 現在株価, 前日比, 購入価格(平均), 配当利回, １株配当, 保有株数,
 // 資産評価額), the market status label (tl_status 営業中/時間外/休日), the selected
 // holding's chart and the 取引窓口 button that opens the Stock market page. Holdings are the
 // published companies with units held (StockCompanyModule's retains set); book cost
 // (moneySpent) and gain (market value less book cost) are added so the window shows
 // what was paid. The chart stands under the list, not beside it, so every column fits.
 import ScrollFrame from './ScrollFrame.svelte';
 import StockChart from './StockChart.svelte';
 import StockTable,{type StockColumn} from './StockTable.svelte';
 import {messages} from './lib/localization.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {assessed,averageCost,businessLabel,catalogCompany,companyLabel,dividendPerShare,dividendRatio,formatChange,formatDividend,formatUnits,formatYield,gain,holdings,marketStatus,perShare,priceChange,publishedMarket} from './lib/stock-market.ts';
 import type {ShellState} from './lib/shell-model.ts';
 let {view,onmarket}:{view:ShellState;onmarket:(id:string|undefined)=>void}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const market=$derived(publishedMarket(read));
 const rows=$derived(holdings(market));
 const status=$derived(read?marketStatus(read.tick):'closed');
 let selected=$state<string>();
 const company=$derived(rows.find(c=>c.id===selected));
 const money=(v:bigint|string)=>formatMoney(v,view.locale);
 const totals=$derived({book:rows.reduce((t,c)=>t+BigInt(c.moneySpent),0n),value:rows.reduce((t,c)=>t+assessed(c),0n),gain:rows.reduce((t,c)=>t+gain(c),0n)});
 const sector=(id:string)=>businessLabel(catalogCompany(id)?.type??'',view.locale);
 const columns=$derived<StockColumn[]>([
  {key:'name',label:text.sharesCompany,words:true,text:c=>companyLabel(c.id,view.locale),sort:c=>companyLabel(c.id,view.locale)},
  {key:'sector',label:text.sharesSector,words:true,text:c=>sector(c.id),sort:c=>sector(c.id)},
  {key:'price',label:text.sharesPrice,text:c=>money(perShare(c.price)),sort:c=>c.price},
  {key:'change',label:text.sharesChange,text:c=>formatChange(priceChange(c),view.locale),sort:priceChange,tone:priceChange},
  {key:'average',label:text.sharesAverage,text:c=>money(perShare(averageCost(c))),sort:averageCost},
  {key:'yield',label:text.sharesYield,text:c=>formatYield(dividendRatio(c),view.locale),sort:dividendRatio},
  {key:'dividend',label:text.sharesDividend,text:c=>formatDividend(dividendPerShare(c),view.locale),sort:c=>c.dividend},
  {key:'owned',label:text.sharesOwned,text:c=>formatUnits(c.owned,view.locale),sort:c=>c.owned},
  {key:'assessed',label:text.sharesAssessed,text:c=>money(assessed(c)),sort:assessed},
  {key:'book',label:text.sharesBookCost,text:c=>money(c.moneySpent),sort:c=>BigInt(c.moneySpent)},
  {key:'gain',label:text.sharesGain,text:c=>money(gain(c)),sort:gain,tone:gain}]);
</script>
{#snippet totalRow()}<tr><th scope="row" colspan="8">{text.sharesTotal}</th><td data-testid="shares-holdings-assessed">{money(totals.value)}</td>
 <td data-testid="shares-holdings-book">{money(totals.book)}</td><td data-testid="shares-holdings-gain">{money(totals.gain)}</td></tr>{/snippet}
<section class="shares-holdings" aria-label={text.sharesHoldings} data-testid="shares-holdings" data-status={status}>
 {#if !mixed}<p role="status">{text.sharesNotMixed}</p>
 {:else}
  <div class="holdings-head">
   <p><span class="label">{text.sharesStatus}</span> <strong class="status" data-testid="shares-holdings-status" data-status={status}>{status==='open'?text.sharesOpen:status==='closed'?text.sharesClosed:text.sharesHoliday}</strong></p>
   <button type="button" data-testid="shares-holdings-counter" onclick={()=>onmarket(selected)}>{text.sharesTradingCounter}</button>
  </div>
  <ScrollFrame><div class="holdings-list">
   <StockTable companies={rows} {columns} locale={view.locale} caption={text.sharesHoldings} testid="shares-holdings-table" rowTestid="shares-holding" {selected} onselect={id=>{selected=id;}} foot={rows.length?totalRow:undefined}/>
   {#if !rows.length}<p class="hint" data-testid="shares-holdings-empty">{text.sharesNoHoldings}</p>{/if}
  </div></ScrollFrame>
  <h3>{company?companyLabel(company.id,view.locale):rows.length?text.sharesSelectCompany:text.sharesChart}</h3>
  <StockChart {company} locale={view.locale} minute={read?.tick??'0'} testid="shares-holdings-chart"/>
 {/if}
</section>
<style>
 .shares-holdings{display:grid;gap:8px}
 .shares-holdings p,.shares-holdings h3{margin:0}
 .holdings-head{display:flex;flex-wrap:wrap;justify-content:flex-end;align-items:center;gap:8px}
 .label{color:var(--muted)}
 .status{display:inline-block;min-width:6em;padding:2px 6px;border:1px solid var(--border);box-shadow:inset 1px 1px #7d877f,inset -1px -1px #fff;text-align:center}
 .holdings-list{min-height:140px;max-height:clamp(160px,34vh,320px);overflow:auto;border:1px solid var(--border);background:#fff}
 .holdings-list .hint{padding:8px}
</style>
