<script lang="ts">
 // P8-06 sales report: ExAV AccountSummaryWindow in the source layout, funds and
 // borrowings on one line, the list, and the six period tabs along its lower edge.
 // P8-07 adds its 過去30日/過去12ヶ月 launchers, which open HistoryViewDays and
 // HistoryViewMonths as views of this panel. Reports and histories are read-only
 // server observations; period and mode are local presentation (ECON-D004). Every
 // genre is always shown (owner direction 27 December 2026), so the source's
 // GenreSelectorDialog is not shipped, nor are its graph and font menu items; the dead
 // Close items become this panel's close control and the histories' Back (or Escape).
 import ScrollFrame from './ScrollFrame.svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import {interpolate} from './lib/localization.ts';
 import type {AccountHistoryReport,AccountReport} from './generated/contracts.ts';
 import {accountGenreLabels,accountHistoryLengths,accountHistoryModes,accountHistoryRows,accountPeriods,accountReportKey,
  accountReportQuery,accountRows,currentAccountHistory,currentAccountReport,formatMoney,type AccountHistoryMode,type AccountHistoryWindow,
  type AccountPeriod} from './lib/account-report.ts';
 let {model,view}:{model:ShellModel;view:ShellState}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const periodLabels={today:'accountPeriodToday',yesterday:'accountPeriodYesterday',thisMonth:'accountPeriodThisMonth',
  lastMonth:'accountPeriodLastMonth',thisYear:'accountPeriodThisYear',lastYear:'accountPeriodLastYear'} as const;
 const modeLabels={sales:'accountSales',expenditures:'accountExpenditures',balance:'accountBalance'} as const;
 let period=$state<AccountPeriod>('today');
 // Which source window this panel shows; undefined is the sales report itself.
 let historyWindow=$state<AccountHistoryWindow>(),mode=$state<AccountHistoryMode>('sales');
 let report=$state.raw<AccountReport>(),history=$state.raw<AccountHistoryReport>(),failed=$state(false),retry=$state(0);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const key=$derived(view.connection==='ready'?accountReportKey(read):undefined);
 const current=$derived(historyWindow?currentAccountHistory(history,read):currentAccountReport(report,read));
 const shown=$derived(report&&report.query.expectedWorldEpoch===read?.worldEpoch?report:undefined);
 const shownHistory=$derived(history&&history.query.expectedWorldEpoch===read?.worldEpoch?history:undefined);
 const rows=$derived(shown?accountRows(shown,period):[]);
 const historyRows=$derived(shownHistory&&historyWindow?accountHistoryRows(shownHistory,historyWindow,mode):[]);
 const observed=$derived(historyWindow?shownHistory:shown);
 function agoLabel(n:number){
  return historyWindow==='days'?n===1?text.accountOneDayAgo:interpolate(text.accountDaysAgo,{count:n}):
   n===1?text.accountOneMonthAgo:interpolate(text.accountMonthsAgo,{count:n});
 }

 // One request at a time; a key that changes while one is in flight asks for
 // another observation afterwards, so frequent fares cannot starve the panel.
 // The summary reads the report and a history view reads the windows.
 type Wanted={key:string;history:boolean};
 let wanted:Wanted|undefined,running=false,controller:AbortController|undefined;
 async function refresh(){
  if(running)return;running=true;
  try{
   while(wanted){
    const target=wanted,current=model.state.read;
    if(!current)break;
    controller=new AbortController();
    try{
     if(target.history){
      const value=await model.accountHistory(accountReportQuery(current),controller.signal);
      if(controller.signal.aborted)break;
      history=value;
     }else{
      const value=await model.accountReport(accountReportQuery(current),controller.signal);
      if(controller.signal.aborted)break;
      report=value;
     }
     failed=false;
    }catch{if(controller.signal.aborted)break;failed=true;if(wanted===target){wanted=undefined;break;}}
    if(wanted===target)wanted=undefined;
   }
  }finally{running=false;}
 }
 $effect(()=>{
  void retry;
  wanted=key?{key,history:!!historyWindow}:undefined;
  if(wanted)void refresh();
 });
 $effect(()=>()=>{wanted=undefined;controller?.abort();});

 // Source launchers open a new window with Sales selected; Back (or Escape)
 // closes it and returns focus to its launcher.
 function openHistory(next:AccountHistoryWindow){
  failed=false;mode='sales';historyWindow=next;
  queueMicrotask(()=>document.getElementById('account-history-back')?.focus());
 }
 function closeHistory(){
  const from=historyWindow;failed=false;historyWindow=undefined;
  queueMicrotask(()=>document.getElementById(`account-open-${from}`)?.focus());
 }

 function selectPeriod(next:AccountPeriod,focus=false){
  period=next;
  if(focus)queueMicrotask(()=>document.getElementById(`account-period-${next}`)?.focus());
 }
 function periodKey(event:KeyboardEvent){
  const i=accountPeriods.indexOf(period);
  const next=event.key==='ArrowRight'||event.key==='ArrowDown'?accountPeriods[(i+1)%accountPeriods.length]:
   event.key==='ArrowLeft'||event.key==='ArrowUp'?accountPeriods[(i+accountPeriods.length-1)%accountPeriods.length]:
   event.key==='Home'?accountPeriods[0]:event.key==='End'?accountPeriods[accountPeriods.length-1]:undefined;
  if(next){event.preventDefault();selectPeriod(next,true);}
 }
 // Escape inside the panel leaves a history view; on the report the shell closes the panel.
 export function escape():boolean{
  if(!historyWindow)return false;
  closeHistory();return true;
 }
</script>
<section class="account-summary" aria-label={text.accountSummary} data-testid="account-summary">
 {#if !mixed}<p role="status">{text.accountNotMixed}</p>
 {:else}
  {#if !historyWindow}
  <div class="account-head">
   <dl class="account-funds">
    <div><dt>{text.accountCash}</dt><dd data-testid="account-cash">{shown?formatMoney(shown.cash,view.locale):'—'}</dd></div>
    <div><dt>{text.accountDebts}</dt><dd data-testid="account-debts">{shown?formatMoney(shown.debts,view.locale):'—'}</dd></div>
   </dl>
   <div class="account-launchers">
    <button type="button" id="account-open-days" data-testid="account-open-days" onclick={()=>openHistory('days')}>{text.accountPast30Days}</button>
    <button type="button" id="account-open-months" data-testid="account-open-months" onclick={()=>openHistory('months')}>{text.accountPast12Months}</button>
   </div>
  </div>
  <ScrollFrame><div class="account-list" id="account-table" role="tabpanel" aria-labelledby={`account-period-${period}`} aria-busy={!current}>
   <table data-testid="account-table" data-period={period}>
    <thead><tr><th scope="col">{text.accountCategory}</th><th scope="col">{text.accountSales}</th><th scope="col">{text.accountExpenditures}</th><th scope="col">{text.accountBalance}</th></tr></thead>
    <tbody>
     {#each rows as row (row.genre)}
      <tr data-genre={row.genre}>
       <th scope="row">{text[accountGenreLabels[row.genre]]}</th>
       <td data-column="sales">{formatMoney(row.sales,view.locale)}</td>
       <td data-column="expenditures">{formatMoney(row.expenditures,view.locale)}</td>
       <td data-column="balance" class:negative={row.balance<0n}>{formatMoney(row.balance,view.locale)}</td>
      </tr>
     {/each}
    </tbody>
   </table>
  </div></ScrollFrame>
  <div class="account-periods" role="tablist" aria-label={text.accountPeriod}>
   {#each accountPeriods as p (p)}
    <button type="button" role="tab" id={`account-period-${p}`} data-period={p} aria-selected={period===p} aria-controls="account-table"
     tabindex={period===p?0:-1} onclick={()=>selectPeriod(p)} onkeydown={periodKey}>{text[periodLabels[p]]}</button>
   {/each}
  </div>
  {:else}
  <!-- Escape anywhere in a history view (its radios included) closes it, as closing
       the source child window returns to the sales report. -->
  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <section class="account-history" aria-labelledby="account-history-title" data-testid="account-history" data-window={historyWindow}
   onkeydown={e=>{if(e.key==='Escape'&&!e.isComposing&&e.keyCode!==229){e.preventDefault();e.stopPropagation();closeHistory();}}}>
  <div class="account-history-head">
   <h3 id="account-history-title" data-testid="account-history-title">{historyWindow==='days'?text.accountDaysTitle:text.accountMonthsTitle}</h3>
   <button type="button" id="account-history-back" data-testid="account-history-back" onclick={closeHistory}>{text.accountHistoryBack}</button>
  </div>
  <fieldset class="account-modes" data-testid="account-history-modes">
   <legend>{text.accountHistoryMode}</legend>
   {#each accountHistoryModes as m (m)}
    <label><input type="radio" name="account-history-mode" value={m} checked={mode===m} onchange={()=>{mode=m;}}/> {text[modeLabels[m]]}</label>
   {/each}
  </fieldset>
  <!-- Transposed from the source list view (genres as rows, 31/12 columns): one row per
       closed day or month and one column per genre reads in a narrow panel. -->
  <ScrollFrame><div class="account-list history-scroll" aria-busy={!current}>
   <table data-testid="account-history-table" data-window={historyWindow} data-mode={mode} aria-labelledby="account-history-title">
    <thead><tr><th scope="col">{text.accountPeriod}</th>
     {#each historyRows as row (row.genre)}<th scope="col" data-genre={row.genre}>{text[accountGenreLabels[row.genre]]}</th>{/each}
    </tr></thead>
    <tbody>
     {#if shownHistory}
      {#each {length:accountHistoryLengths[historyWindow]} as _,i (i)}
       <tr data-ago={i+1}>
        <th scope="row">{agoLabel(i+1)}</th>
        {#each historyRows as row (row.genre)}<td data-genre={row.genre} class:negative={row.values[i]<0n}>{formatMoney(row.values[i],view.locale)}</td>{/each}
       </tr>
      {/each}
     {/if}
    </tbody>
   </table>
  </div></ScrollFrame>
  </section>
  {/if}
  {#if observed}<p class="hint" data-testid="account-observed" data-minute={observed.observedMinute}>{text.accountObservedAt}: {formatGameTime(observed.observedMinute,view.locale,true)}</p>{/if}
  {#if !observed}<p role="status" data-testid="account-status">{failed?text.accountUnavailable:text.accountLoading}</p>{/if}
  {#if failed}<button type="button" onclick={()=>{failed=false;retry++;}}>{text.retryNow}</button>{/if}
 {/if}
</section>
<style>
 .account-summary{container-type:inline-size}
 .account-head{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:4px 16px;margin-block-end:4px}
 .account-funds{display:flex;flex-wrap:wrap;gap:0 24px;margin:0}
 .account-funds div{display:flex;gap:8px}
 .account-funds dt{overflow-wrap:normal}
 .account-funds dd{white-space:nowrap}
 .account-launchers{display:flex;flex-wrap:wrap;gap:4px}
 .account-launchers button{padding-inline:8px;overflow-wrap:normal}
 .account-list{max-width:100%;overflow:auto;border:1px solid var(--border);background:#fff}
 table{width:100%;border-collapse:separate;border-spacing:0;font-variant-numeric:tabular-nums}
 th,td{padding:4px 6px;text-align:end;white-space:nowrap;border-block-end:1px solid #d9ddd8;font-weight:400}
 th:not(:last-child),td:not(:last-child){border-inline-end:1px solid #d9ddd8}
 th:first-child{text-align:start}
 thead th{position:sticky;inset-block-start:0;z-index:1;background:var(--ui-window-background);border-color:var(--border)}
 td.negative{color:var(--danger,#b3261e)}
 /* The tabs hang from the list's lower edge, as in the source window. */
 .account-periods{position:relative;z-index:1;display:flex;gap:2px;margin-block-start:-1px;padding-inline:4px}
 .account-periods [role="tab"]{min-width:6em;padding-inline:8px;overflow-wrap:normal;box-shadow:none}
 .account-periods [aria-selected="true"]{font-weight:700;background:var(--ui-window-background);border-block-start-color:transparent}
 .account-history-head{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:4px}
 .account-history-head h3{margin:0}
 .account-modes{display:flex;flex-wrap:wrap;gap:4px 12px;margin:4px 0;border:1px solid var(--border);padding:0 8px}
 .account-modes label{display:inline-flex;align-items:center;gap:4px;min-height:var(--target,32px);white-space:nowrap}
 .account-modes input{width:16px;min-height:16px;margin:0}
 /* The rows scroll under their headings; wide amounts scroll sideways past a fixed period column. */
 .history-scroll{max-height:max(240px,100vh - 360px)}
 .history-scroll th:first-child{position:sticky;inset-inline-start:0;background:var(--ui-window-background)}
 .history-scroll thead th:first-child{z-index:2}
 @container (max-width:559px){
  .history-scroll{max-height:none}
  .account-periods{padding-inline:0}
  .account-periods [role="tab"]{flex:1 1 auto;min-width:min-content;padding-inline:4px}
 }
</style>
