<script lang="ts">
 // P8-12 BankbookListHelper lists, shared by the bankbook and the counter. Source
 // columns: loans 返済期日/借入額/利率/満期利息/借入日 and deposits
 // 満期日/預金額/利率/預入日/備考 (元利継続 or 満期日解約). The browser adds each
 // instrument's current amount (amountToday) and maturity amount (amountDue).
 // The hidden ID column is the row's data attribute.
 import ScrollFrame from './ScrollFrame.svelte';
 import {messages,type Locale} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {formatBankDate,formatListRate,type DepositRow,type LoanRow} from './lib/bank-counter.ts';
 let {kind,rows,locale,testid,selected,ontoggle,fill=false}:{kind:'loans'|'deposits';rows:readonly(LoanRow|DepositRow)[];locale:Locale;testid:string;
  fill?:boolean;selected?:ReadonlySet<string>;ontoggle?:(id:string,on:boolean)=>void}=$props();
 const text=$derived(messages[locale]);
 const loans=$derived(kind==='loans');
 const money=(v:bigint)=>formatMoney(v,locale);
 const isDeposit=(r:LoanRow|DepositRow):r is DepositRow=>'renew' in r;
</script>
<!-- The counter's list takes the rest of its page and scrolls under its headings. -->
<ScrollFrame style={fill ? 'flex:1 1 0;min-height:160px' : undefined}><div class="table-scroll">
 <table data-testid={testid} data-kind={kind}>
  <caption class="visually-hidden">{loans?text.bankLoans:text.bankDeposits}</caption>
  <thead><tr>
   {#if selected}<th scope="col"><span class="visually-hidden">{text.bankSelect}</span></th>{/if}
   <th scope="col" class="start">{loans?text.bankLoanDue:text.bankDepositDue}</th>
   <th scope="col">{loans?text.bankLoanPrincipal:text.bankDepositPrincipal}</th>
   <th scope="col">{text.bankRate}</th>
   {#if loans}<th scope="col">{text.bankInterestAtMaturity}</th><th scope="col" class="start">{text.bankLoanStart}</th>
   {:else}<th scope="col" class="start">{text.bankDepositStart}</th><th scope="col" class="start">{text.bankRemarks}</th>{/if}
   <th scope="col">{text.bankAmountToday}</th><th scope="col">{text.bankAmountDue}</th>
  </tr></thead>
  <tbody>
   {#each rows as r (r.id)}
    <tr data-id={r.id} class:selected={selected?.has(r.id)}>
     {#if selected}<td><label class="pick"><input type="checkbox" checked={selected.has(r.id)} data-testid={`${testid}-pick-${r.id}`}
      aria-label={`${loans?text.bankLoanDue:text.bankDepositDue} ${formatBankDate(r.due)} ${money(r.principal)}`}
      onchange={e=>ontoggle?.(r.id,e.currentTarget.checked)}/></label></td>{/if}
     <td data-column="due">{formatBankDate(r.due)}</td>
     <td data-column="principal">{money(r.principal)}</td>
     <td data-column="rate">{formatListRate(r.rate,locale)}</td>
     {#if !isDeposit(r)}<td data-column="interest">{money(r.interestDue)}</td><td data-column="start">{formatBankDate(r.start)}</td>
     {:else}<td data-column="start">{formatBankDate(r.start)}</td><td data-column="remarks">{r.renew?text.bankRenew:text.bankCancelAtDue}</td>{/if}
     <td data-column="today">{money(r.amountToday)}</td>
     <td data-column="amountDue">{money(r.amountDue)}</td>
    </tr>
   {/each}
  </tbody>
 </table>
 {#if !rows.length}<p class="hint" data-testid={`${testid}-empty`}>{loans?text.bankNoLoans:text.bankNoDeposits}</p>{/if}
</div></ScrollFrame>
<style>
 .table-scroll{max-width:100%;overflow:auto;border:1px solid var(--border);background:#fff}
 table{width:100%;border-collapse:separate;border-spacing:0;font-variant-numeric:tabular-nums}
 th,td{padding:4px 6px;text-align:end;white-space:nowrap;border-block-end:1px solid #d9ddd8}
 th:not(:last-child),td:not(:last-child){border-inline-end:1px solid #d9ddd8}
 thead th{position:sticky;inset-block-start:0;z-index:1;background:var(--ui-window-background);border-color:var(--border);font-weight:400}
 th.start,td:first-child,td[data-column="due"],td[data-column="start"],td[data-column="remarks"]{text-align:start}
 tbody tr.selected td{background:#dfe9e4}
 .hint{margin:0;padding:8px}
 .pick{display:inline-flex;align-items:center;min-height:var(--target,32px);min-width:var(--target,24px)}
 .pick input{width:16px;min-height:16px;margin:0}
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
</style>
