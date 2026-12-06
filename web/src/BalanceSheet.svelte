<script lang="ts">
 // P8-21 computed balance sheet: a port adaptation of ExAV BalanceSheetForm, whose
 // balanceSheet.html shows literal sample values (資産評価 123, 資金 500,000,000,
 // 負債 111) and computes nothing. The server values every line (ECON-D007 with the
 // owner's ECON-D041 bank totals and ECON-D042 trains); the panel is read-only for
 // every role and keeps the sample page's two boxes, Asset Value and Liabilities.
 import {messages,interpolate} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {BalanceSheet} from './generated/contracts.ts';
 import {assetLabels,assetRows,balanceSheetKey,balanceSheetQuery,liabilityRows,type BalanceRow} from './lib/balance-sheet.ts';
 let {model,view}:{model:ShellModel;view:ShellState}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const key=$derived(view.connection==='ready'?balanceSheetKey(read):undefined);
 let sheet=$state.raw<BalanceSheet>(),sheetKey=$state<string>(),failed=$state(false),retry=$state(0);
 const shown=$derived(sheet&&sheet.query.expectedWorldEpoch===read?.worldEpoch?sheet:undefined);
 const current=$derived(!!shown&&sheetKey===key);
 const assets=$derived(shown?assetRows(shown):[]),liabilities=$derived(shown?liabilityRows(shown):[]);
 function label(row:BalanceRow):string {
  return row.line==='cash'?text.balanceCash:row.line==='loans'?text.balanceLoans:text[assetLabels[row.line]];
 }
 function count(row:BalanceRow):string|undefined {
  if(row.count===undefined)return undefined;
  const k={deposits:'balanceCountInstruments',loans:'balanceCountInstruments',securities:'balanceCountCompanies',
   subsidiaries:'balanceCountCompanies',land:'balanceCountParcels',trains:'balanceCountTrains'} as const;
  return interpolate(text[k[row.line as keyof typeof k]],{count:row.count});
 }

 // One request at a time; a key that changes while one is in flight asks for one
 // more observation afterwards, so frequent fares cannot starve the panel.
 let wanted:string|undefined,running=false,controller:AbortController|undefined;
 async function refresh(){
  if(running)return;running=true;
  try{
   while(wanted){
    const target=wanted,now=model.state.read;
    if(!now)break;
    controller=new AbortController();
    try{
     const value=await model.balanceSheet(balanceSheetQuery(now),controller.signal);
     if(controller.signal.aborted)break;
     sheet=value;sheetKey=target;failed=false;
    }catch{if(controller.signal.aborted)break;failed=true;if(wanted===target){wanted=undefined;break;}}
    if(wanted===target)wanted=undefined;
   }
  }finally{running=false;}
 }
 $effect(()=>{
  void retry;
  wanted=key;
  if(wanted)void refresh();
 });
 $effect(()=>()=>{wanted=undefined;controller?.abort();});
</script>
<section class="balance-sheet" aria-label={text.balanceSheet} data-testid="balance-sheet" aria-busy={mixed&&!current}>
 {#if !mixed}<p role="status">{text.accountNotMixed}</p>
 {:else}
  <p class="adaptation" data-testid="balance-adaptation">{text.balanceAdaptation}</p>
  <div class="boxes">
   <table data-testid="balance-assets" aria-labelledby="balance-assets-title">
    <thead><tr><th scope="col" id="balance-assets-title">{text.balanceAssets}</th>
     <td data-testid="balance-total-assets">{shown?formatMoney(shown.assets,view.locale):'—'}</td></tr></thead>
    <tbody>
     {#each assets as row (row.line)}
      <tr data-line={row.line}><th scope="row">{label(row)}{#if count(row)}<span class="count">{count(row)}</span>{/if}</th>
       <td class:negative={row.amount<0n}>{formatMoney(row.amount,view.locale)}</td></tr>
     {/each}
    </tbody>
   </table>
   <table data-testid="balance-liabilities" aria-labelledby="balance-liabilities-title">
    <thead><tr><th scope="col" id="balance-liabilities-title">{text.balanceLiabilities}</th>
     <td data-testid="balance-total-liabilities">{shown?formatMoney(shown.liabilities,view.locale):'—'}</td></tr></thead>
    <tbody>
     {#each liabilities as row (row.line)}
      <tr data-line={row.line}><th scope="row">{label(row)}{#if count(row)}<span class="count">{count(row)}</span>{/if}</th>
       <td class:negative={row.amount<0n}>{formatMoney(row.amount,view.locale)}</td></tr>
     {/each}
    </tbody>
   </table>
  </div>
  <dl class="details net">
   <div><dt>{text.balanceNet}</dt><dd data-testid="balance-net" class:negative={!!shown&&BigInt(shown.net)<0n}>{shown?formatMoney(shown.net,view.locale):'—'}</dd></div>
  </dl>
  {#if shown}<p class="hint" data-testid="balance-observed" data-minute={shown.observedMinute}>{text.accountObservedAt}: {formatGameTime(shown.observedMinute,view.locale,true)}</p>{/if}
  {#if !shown}<p role="status" data-testid="balance-status">{failed?text.balanceUnavailable:text.accountLoading}</p>{/if}
  {#if failed}<button type="button" onclick={()=>{failed=false;retry++;}}>{text.retryNow}</button>{/if}
  <p class="hint">{text.balanceSheetHelp}</p>
 {/if}
</section>
<style>
 .adaptation{font-style:italic}
 .boxes{display:flex;flex-wrap:wrap;gap:.75rem;align-items:flex-start}
 .boxes table{flex:1 1 15rem;min-width:0;border-collapse:collapse;font-variant-numeric:tabular-nums}
 .boxes thead th,.boxes thead td{font-weight:700;border:1px solid var(--border,currentColor);padding:.35em .4em}
 th,td{padding:.35em .25em;text-align:end;white-space:nowrap}
 th{text-align:start;white-space:normal;font-weight:400}
 tbody tr{border-bottom:1px solid var(--border,currentColor)}
 .count{display:block;font-size:.85em;opacity:.8}
 td.negative,dd.negative{color:var(--danger,#b3261e)}
 .net dd{font-variant-numeric:tabular-nums;font-weight:700}
</style>
