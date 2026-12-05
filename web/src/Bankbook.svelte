<script lang="ts">
 // P8-12 bankbook: ExAV BankbookWindow (負債と預金, menu 借入金・預金一覧). The 借入金
 // and 定期預金 tabs list the published bank with BankbookListHelper's columns and
 // the browser's current and maturity amounts; the status label shows 営業/閉店/休日
 // and the 銀行窓口 button opens the counter. Read-only for every role.
 import BankInstrumentTable from './BankInstrumentTable.svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {bankStatus,bankbookTabs,depositRows,loanRows,nextOpening,publishedBank,type BankbookTab} from './lib/bank-counter.ts';
 import type {ShellState} from './lib/shell-model.ts';
 let {view,oncounter}:{view:ShellState;oncounter:(source:HTMLElement)=>void}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const tabLabels={loans:'bankLoans',deposits:'bankDeposits'} as const;
 let tab=$state<BankbookTab>('loans');
 const status=$derived(read?bankStatus(read.tick):'closed');
 const bank=$derived(publishedBank(read));
 function tabKey(event:KeyboardEvent){
  const i=bankbookTabs.indexOf(tab);
  const next=['ArrowRight','ArrowDown','ArrowLeft','ArrowUp'].includes(event.key)?bankbookTabs[(i+1)%2]:
   event.key==='Home'?bankbookTabs[0]:event.key==='End'?bankbookTabs[1]:undefined;
  if(next){event.preventDefault();tab=next;queueMicrotask(()=>document.getElementById(`bankbook-tab-${next}`)?.focus());}
 }
</script>
<section class="bankbook" aria-label={text.bankbook} data-testid="bankbook" data-status={status}>
 {#if !mixed}<p role="status">{text.bankNotMixed}</p>
 {:else}
  <div class="bankbook-bar">
   <p data-testid="bankbook-status" data-status={status}>{status==='open'?text.bankOpen:status==='closed'?text.bankClosed:text.bankHoliday}
    {#if status!=='open'}<small data-testid="bankbook-opening">{text.bankNextOpening}: {formatGameTime(nextOpening(read!.tick),view.locale,true)}</small>{/if}</p>
   <button type="button" data-testid="bankbook-counter" onclick={e=>oncounter(e.currentTarget)}>{text.bankCounter}</button>
  </div>
  <dl class="details">
   <div><dt>{text.bankTotalDebt}</dt><dd data-testid="bankbook-total-debt">{formatMoney(bank.totalDebt,view.locale)}</dd></div>
   <div><dt>{text.bankTotalDeposit}</dt><dd data-testid="bankbook-total-deposit">{formatMoney(bank.totalDeposit,view.locale)}</dd></div>
  </dl>
  <div class="bankbook-tabs" role="tablist" aria-label={text.bankbook}>
   {#each bankbookTabs as t (t)}
    <button type="button" role="tab" id={`bankbook-tab-${t}`} data-testid={`bankbook-tab-${t}`} aria-selected={tab===t} aria-controls="bankbook-panel"
     tabindex={tab===t?0:-1} onclick={()=>{tab=t;}} onkeydown={tabKey}>{text[tabLabels[t]]}</button>
   {/each}
  </div>
  <div id="bankbook-panel" role="tabpanel" aria-labelledby={`bankbook-tab-${tab}`}>
   {#if tab==='loans'}<BankInstrumentTable kind="loans" rows={loanRows(read)} locale={view.locale} testid="bankbook-loans"/>
   {:else}<BankInstrumentTable kind="deposits" rows={depositRows(read)} locale={view.locale} testid="bankbook-deposits"/>{/if}
  </div>
  <p class="hint">{text.bankbookHelp}</p>
 {/if}
</section>
<style>
 .bankbook-bar{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:.25rem .5rem}
 .bankbook-bar p{margin:0;font-weight:700}
 .bankbook-bar small{display:block;font-weight:400}
 .bankbook-tabs{display:flex;flex-wrap:wrap;gap:.25rem;margin:.5rem 0}
 .bankbook-tabs [role="tab"]{flex:1 1 auto;min-width:6em}
 .bankbook-tabs [aria-selected="true"]{font-weight:700;outline:2px solid currentColor;outline-offset:-2px}
</style>
