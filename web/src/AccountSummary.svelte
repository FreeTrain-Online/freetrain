<script lang="ts">
 // P8-06 sales report: ExAV AccountSummaryWindow with its GenreSelectorDialog.
 // P8-07 adds its 過去30日/過去12ヶ月 launchers, which open HistoryViewDays and
 // HistoryViewMonths as views of this panel. Reports and histories are read-only
 // server observations; displayed genres, period and mode are local presentation
 // (ECON-D004). Graph and font menu items are not shipped; the dead Close items
 // become this panel's close control and the history views' Back (or Escape).
 import {untrack} from 'svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import {interpolate} from './lib/localization.ts';
 import type {AccountHistoryReport,AccountReport} from './generated/contracts.ts';
 import {accountGenreLabels,accountGenres,accountHistoryLengths,accountHistoryModes,accountHistoryRows,accountPeriods,accountReportKey,
  accountReportQuery,accountRows,accountViews,addAccountGenre,currentAccountHistory,currentAccountReport,formatMoney,loadAccountDisplay,
  moveAccountGenre,removeAccountGenre,saveAccountDisplay,type AccountGenreId,type AccountHistoryMode,type AccountHistoryWindow,
  type AccountPeriod,type AccountView} from './lib/account-report.ts';
 let {model,view,storage=globalThis.localStorage}:{model:ShellModel;view:ShellState;storage?:Storage}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const periodLabels={today:'accountPeriodToday',yesterday:'accountPeriodYesterday',thisMonth:'accountPeriodThisMonth',
  lastMonth:'accountPeriodLastMonth',thisYear:'accountPeriodThisYear',lastYear:'accountPeriodLastYear'} as const;
 const modeLabels={sales:'accountSales',expenditures:'accountExpenditures',balance:'accountBalance'} as const;
 let period=$state<AccountPeriod>('today');
 // Which source window this panel shows; each keeps its own displayed genres.
 let accountView=$state<AccountView>('summary'),mode=$state<AccountHistoryMode>('sales');
 let displays=$state<Record<AccountView,AccountGenreId[]>>(untrack(()=>Object.fromEntries(accountViews.map(v=>[v,loadAccountDisplay(storage,v)])) as Record<AccountView,AccountGenreId[]>));
 const display=$derived(displays[accountView]);
 const historyWindow=$derived<AccountHistoryWindow|undefined>(accountView==='summary'?undefined:accountView);
 let draft=$state<AccountGenreId[]>(),availableChoice=$state<AccountGenreId>(),selectedChoice=$state<AccountGenreId>();
 let saveFailed=$state(false);
 let report=$state.raw<AccountReport>(),history=$state.raw<AccountHistoryReport>(),failed=$state(false),retry=$state(0);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const key=$derived(view.connection==='ready'?accountReportKey(read):undefined);
 const current=$derived(historyWindow?currentAccountHistory(history,read):currentAccountReport(report,read));
 const shown=$derived(report&&report.query.expectedWorldEpoch===read?.worldEpoch?report:undefined);
 const shownHistory=$derived(history&&history.query.expectedWorldEpoch===read?.worldEpoch?history:undefined);
 const rows=$derived(shown?accountRows(shown,display,period):[]);
 const historyRows=$derived(shownHistory&&historyWindow?accountHistoryRows(shownHistory,display,historyWindow,mode):[]);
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
  draft=undefined;saveFailed=false;failed=false;mode='sales';accountView=next;
  queueMicrotask(()=>document.getElementById('account-history-back')?.focus());
 }
 function closeHistory(){
  const from=accountView;draft=undefined;saveFailed=false;failed=false;accountView='summary';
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
 function openEditor(){draft=[...display];availableChoice=undefined;selectedChoice=draft[0];saveFailed=false;
  queueMicrotask(()=>document.getElementById('account-genres-available')?.focus());}
 function cancelEditor():boolean{
  if(!draft)return false;
  draft=undefined;queueMicrotask(()=>document.getElementById('account-edit-genres')?.focus());return true;
 }
 // Escape inside the panel: cancel the editor, else leave a history view; the
 // shell closes the panel only when neither applies.
 export function escape():boolean{
  if(cancelEditor())return true;
  if(accountView==='summary')return false;
  closeHistory();return true;
 }
 function acceptEditor(){
  if(!draft)return;
  const next=[...draft];displays[accountView]=next;saveFailed=!saveAccountDisplay(next,storage,accountView);
  draft=undefined;queueMicrotask(()=>document.getElementById('account-edit-genres')?.focus());
 }
 const canAdd=$derived(!!draft&&!!availableChoice&&!draft.includes(availableChoice));
 const selectedIndex=$derived(draft&&selectedChoice?draft.indexOf(selectedChoice):-1);
</script>
<section class="account-summary" aria-label={text.accountSummary} data-testid="account-summary">
 {#if !mixed}<p role="status">{text.accountNotMixed}</p>
 {:else}
  {#if !historyWindow}
  <dl class="details account-funds">
   <div><dt>{text.accountCash}</dt><dd data-testid="account-cash">{shown?formatMoney(shown.cash,view.locale):'—'}</dd></div>
   <div><dt>{text.accountDebts}</dt><dd data-testid="account-debts">{shown?formatMoney(shown.debts,view.locale):'—'}</dd></div>
  </dl>
  <div class="account-periods" role="tablist" aria-label={text.accountPeriod}>
   {#each accountPeriods as p (p)}
    <button type="button" role="tab" id={`account-period-${p}`} data-period={p} aria-selected={period===p} aria-controls="account-table"
     tabindex={period===p?0:-1} onclick={()=>selectPeriod(p)} onkeydown={periodKey}>{text[periodLabels[p]]}</button>
   {/each}
  </div>
  <div class="table-scroll" id="account-table" role="tabpanel" aria-labelledby={`account-period-${period}`} aria-busy={!current}>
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
  </div>
  <div class="account-launchers">
   <button type="button" id="account-open-days" data-testid="account-open-days" onclick={()=>openHistory('days')}>{text.accountPast30Days}</button>
   <button type="button" id="account-open-months" data-testid="account-open-months" onclick={()=>openHistory('months')}>{text.accountPast12Months}</button>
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
       closed day or month and one column per displayed genre reads in a narrow panel. -->
  <div class="table-scroll history-scroll" aria-busy={!current}>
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
  </div>
  </section>
  {/if}
  {#if observed&&!display.length}<p class="hint" data-testid="account-no-genres">{text.accountNoGenres}</p>{/if}
  {#if observed}<p class="hint" data-testid="account-observed" data-minute={observed.observedMinute}>{text.accountObservedAt}: {formatGameTime(observed.observedMinute,view.locale,true)}</p>{/if}
  {#if !observed}<p role="status" data-testid="account-status">{failed?text.accountUnavailable:text.accountLoading}</p>{/if}
  {#if failed}<button type="button" onclick={()=>{failed=false;retry++;}}>{text.retryNow}</button>{/if}
  {#if draft}
   <!-- Escape inside the editor is its Cancel, before the shell closes the panel; the
        handler only delegates keys from the editor's own buttons and lists. -->
   <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
   <section class="genre-editor" aria-labelledby="account-genre-editor-title" data-testid="account-genre-editor"
    onkeydown={e=>{if(e.key==='Escape'&&!e.isComposing&&e.keyCode!==229){e.preventDefault();e.stopPropagation();cancelEditor();}}}>
    <h4 id="account-genre-editor-title">{text.accountGenreSelector}</h4>
    <p class="hint">{text.accountGenreSelectorHelp}</p>
    <div class="genre-lists">
     <label class="field">{text.accountGenresAvailable}
      <select id="account-genres-available" size={accountGenres.length} value={availableChoice??''}
       onchange={e=>{availableChoice=e.currentTarget.value as AccountGenreId;}}
       ondblclick={()=>{if(canAdd&&availableChoice)draft=addAccountGenre(draft!,availableChoice);}}>
       {#each accountGenres as g (g)}<option value={g}>{text[accountGenreLabels[g]]}</option>{/each}
      </select>
     </label>
     <div class="genre-moves">
      <button type="button" disabled={!canAdd} onclick={()=>{if(availableChoice){draft=addAccountGenre(draft!,availableChoice);selectedChoice=availableChoice;}}}>{text.accountGenreAdd}</button>
      <button type="button" disabled={selectedIndex<0} onclick={()=>{const i=selectedIndex;draft=removeAccountGenre(draft!,selectedChoice!);selectedChoice=draft[Math.min(i,draft.length-1)];}}>{text.accountGenreRemove}</button>
      <button type="button" disabled={selectedIndex<1} onclick={()=>{draft=moveAccountGenre(draft!,selectedChoice!,-1);}}>{text.accountGenreUp}</button>
      <button type="button" disabled={selectedIndex<0||selectedIndex>=draft.length-1} onclick={()=>{draft=moveAccountGenre(draft!,selectedChoice!,1);}}>{text.accountGenreDown}</button>
     </div>
     <label class="field">{text.accountGenresSelected}
      <select id="account-genres-selected" data-testid="account-genres-selected" size={accountGenres.length} value={selectedChoice??''}
       onchange={e=>{selectedChoice=e.currentTarget.value as AccountGenreId;}}>
       {#each draft as g (g)}<option value={g}>{text[accountGenreLabels[g]]}</option>{/each}
      </select>
     </label>
    </div>
    <div class="form-actions">
     <button type="button" class="primary" onclick={acceptEditor}>{text.accountGenresOk}</button>
     <button type="button" onclick={cancelEditor}>{text.accountGenresCancel}</button>
    </div>
   </section>
  {:else}
   <button type="button" id="account-edit-genres" onclick={openEditor}>{text.accountEditGenres}</button>
  {/if}
  {#if saveFailed}<p role="alert">{text.accountGenresSaveFailed}</p>{/if}
  <p class="hint">{historyWindow?text.accountHistoryHelp:text.accountSummaryHelp}</p>
 {/if}
</section>
<style>
 .account-periods{display:flex;flex-wrap:wrap;gap:.25rem;margin:.5rem 0}
 .account-periods [role="tab"]{flex:1 1 auto;min-width:4.5em}
 .account-periods [aria-selected="true"]{font-weight:700;outline:2px solid currentColor;outline-offset:-2px}
 .table-scroll{max-width:100%;overflow-x:auto}
 table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}
 th,td{padding:.35em .25em;text-align:end;white-space:nowrap}
 th:first-child{text-align:start;white-space:normal}
 td.negative{color:var(--danger,#b3261e)}
 .account-funds dd{font-variant-numeric:tabular-nums}
 .genre-editor{border:1px solid var(--border,currentColor);border-radius:.4rem;padding:.5rem .75rem;margin:.75rem 0}
 .genre-lists{display:flex;flex-wrap:wrap;gap:.5rem;align-items:center}
 .genre-lists .field{flex:1 1 9rem;min-width:0}
 .genre-lists select{width:100%}
 .genre-moves{display:flex;flex-direction:column;gap:.25rem}
 .account-launchers{display:flex;flex-wrap:wrap;gap:.25rem;margin:.5rem 0}
 .account-history-head{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:.25rem}
 .account-history-head h3{margin:0}
 .account-modes{display:flex;flex-wrap:wrap;gap:.25rem .75rem;margin:.5rem 0;border:1px solid var(--border,currentColor);padding:.25rem .5rem}
 .account-modes label{display:inline-flex;align-items:center;gap:.25em;min-height:var(--target,32px);white-space:nowrap}
 .account-modes input{width:16px;min-height:16px;margin:0}
 /* The panel scrolls the rows; wide amounts scroll sideways under a fixed period column. */
 .history-scroll th[scope="row"],.history-scroll thead th:first-child{position:sticky;inset-inline-start:0;background:var(--ui-window-background)}
</style>
