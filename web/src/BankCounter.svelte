<script lang="ts">
 // P8-12 bank counter: ExAV BankCounterForm (銀行窓口, menu 銀行), in its layout: the
 // 資金総額/負債総額 header with the bank's logo, then a page with its form above its
 // list, and the four tabs 借入/返済/定期預金/定期解約 along the bottom. A review takes
 // the list's place, so the tabs stay where they are. The
 // values are the published bank (lib/bank-counter.ts mirrors BankCounter); each
 // transaction reviews the server's `bank` quote, clamps against it with the source
 // message and sends only on Confirm. The source window waits for opening time
 // (営業開始までお待ちください); this panel opens at any time and shows the status
 // and the next opening, with transactions disabled until the counter opens.
 import ScrollFrame from './ScrollFrame.svelte';
 import {untrack} from 'svelte';
 import BankInstrumentTable from './BankInstrumentTable.svelte';
 import SteppedInput from './SteppedInput.svelte';
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {economyQuery} from './lib/economy-edit.ts';
 import {bankStatus,cancellationPayout,clamp,counterTabs,debtLimit,depositFill,depositPercents,depositRate,depositRows,formatBankDate,
  formatCounterRate,inListOrder,loanRate,loanRows,maturity,nextOpening,parseAmount,publishedBank,repayAllocation,
  reviewBasis,reviewChanged,termYears,totalToday,untilOpening,interestDue,type Allocation,type CounterTab,type ReviewBasis,type TermYears} from './lib/bank-counter.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {EconomyPreview} from './generated/contracts.ts';
 let {model,view}:{model:ShellModel;view:ShellState}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const mixed=$derived(!!read&&isMixedWorld(read));
 const tabLabels={borrow:'bankTabBorrow',repay:'bankTabRepay',deposit:'bankTabDeposit',cancel:'bankTabCancel'} as const;
 let tab=$state<CounterTab>('borrow');
 let loanYears=$state<TermYears>(1),depositYears=$state<TermYears>(1);
 let loanText=$state('0'),repayText=$state('0'),depositText=$state('0');
 let repaySelected=$state(new Set<string>()),cancelSelected=$state(new Set<string>());
 const bank=$derived(publishedBank(read));
 const status=$derived(read?bankStatus(read.tick):'closed');
 const opening=$derived(read?nextOpening(read.tick):'0');
 const wait=$derived(read?untilOpening(read.tick,opening):{hours:0,minutes:0});
 const loans=$derived(loanRows(read)),deposits=$derived(depositRows(read));
 const limit=$derived(debtLimit(bank));
 const amountStep=1_000_000n; // STRETCH-STEPPED-INPUT: the first step from zero (ExAV's boxes only take typing).
 const repayMax=$derived(totalToday(loans.filter(l=>repaySelected.has(l.id))));
 const selectedDeposits=$derived(deposits.filter(d=>cancelSelected.has(d.id)));
 // A row that leaves the bank leaves the selection.
 $effect(()=>{
  const l=new Set(loans.map(r=>r.id)),d=new Set(deposits.map(r=>r.id));
  untrack(()=>{
   if([...repaySelected].some(id=>!l.has(id)))repaySelected=new Set([...repaySelected].filter(id=>l.has(id)));
   if([...cancelSelected].some(id=>!d.has(id)))cancelSelected=new Set([...cancelSelected].filter(id=>d.has(id)));
  });
 });

 // Review: the server's current bank quote, the clamped request, then Confirm or Cancel.
 type Kind='borrow'|'deposit'|'repay'|'cancelNow'|'cancelAtMaturity';
 type Review={kind:Kind;preview:EconomyPreview;years:TermYears;amount:bigint;clamped:boolean;ids:string[];allocation:Allocation[];basis:ReviewBasis};
 type Status='idle'|'checking'|'stale'|'closed'|'unavailable'|'failed'|'nothing'|'select'|'invalid'|'done'|'rejected';
 let review=$state.raw<Review>(),phase=$state<Status>('idle'),done=$state<Kind>();
 let version=0,request:AbortController|undefined,submitting=$state(false);
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 const closed=$derived(status!=='open');
 function clearReview(next:Status='idle'){version++;request?.abort();review=undefined;phase=next;}
 const kindOf=(k:Kind)=>k==='repay'?'loan':k==='borrow'||k==='deposit'?undefined:'deposit';
 async function check(kind:Kind){
  clearReview();
  const now=view.read;if(blocked||!now)return;
  if(bankStatus(now.tick)!=='open'){phase='closed';return;}
  const ids=kind==='repay'?inListOrder(loans,repaySelected):kind==='cancelNow'||kind==='cancelAtMaturity'?inListOrder(deposits,cancelSelected):[];
  // 対象リスト行を選択してください.
  if((kind==='repay'||kind==='cancelNow'||kind==='cancelAtMaturity')&&!ids.length){phase='select';return;}
  const typed=kind==='borrow'?loanText:kind==='deposit'?depositText:kind==='repay'?repayText:'0';
  const requested=parseAmount(typed);
  if(requested===undefined&&kind!=='cancelNow'&&kind!=='cancelAtMaturity'){phase='invalid';return;}
  const query=economyQuery(now,'bank','1');if(!query){phase='unavailable';return;}
  const years=kind==='deposit'?depositYears:loanYears,basis=reviewBasis(now,kindOf(kind),ids),target=++version;
  request=new AbortController();phase='checking';
  try{
   const preview=await model.previewEconomy(query,request.signal);
   if(target!==version)return;
   const counter=preview.bank;
   if(!counter||preview.reason!==null||counter.status!=='open'){phase='closed';return;}
   let amount=0n,clamped=false,allocation:Allocation[]=[];
   if(kind==='borrow')({amount,clamped}=clamp(requested!,BigInt(counter.debtLimit)));
   else if(kind==='deposit')({amount,clamped}=clamp(requested!,BigInt(view.read?.cash??now.cash)));
   else if(kind==='repay'){
    const selected=ids.map(id=>counter.loans.find(l=>l.id===id));
    if(selected.some(l=>!l)){phase='stale';return;}
    ({amount,clamped}=clamp(requested!,totalToday(selected as {amountToday:string}[])));
    allocation=repayAllocation(selected as {id:string;amountToday:string}[],amount);
   }else if(kind==='cancelNow'){
    try{amount=cancellationPayout(counter,publishedBank(view.read).deposits,ids,preview.query.expectedMinute);}catch{phase='stale';return;}
   }
   // The source does nothing for an amount of zero or less.
   if(kind!=='cancelNow'&&kind!=='cancelAtMaturity'&&amount<=0n){phase='nothing';return;}
   review={kind,preview,years,amount,clamped,ids,allocation,basis};phase='idle';
   queueMicrotask(()=>document.getElementById('bank-confirm')?.focus());
  }catch{if(target===version)phase='failed';}
 }
 async function confirm(){
  const r=review;if(!r||blocked||submitting)return;
  const target=version;submitting=true;
  const q=r.preview.query,amount=r.amount.toString();
  const ids=r.ids as [string,...string[]];
  const accepted=await model.send(r.kind==='borrow'?{kind:'borrowBank',query:q,years:r.years,amount}:
   r.kind==='deposit'?{kind:'depositBank',query:q,years:r.years,amount}:
   r.kind==='repay'?{kind:'repayBank',query:q,loans:ids,amount}:
   {kind:'cancelDeposit',query:q,deposits:ids,mode:r.kind==='cancelNow'?'now':'atMaturity',expectedAmount:r.kind==='cancelNow'?amount:'0'});
  submitting=false;if(target!==version)return;
  clearReview(accepted?'done':view.feedback==='staleRevision'?'stale':view.feedback==='operationUnavailable'?'unavailable':'rejected');
  if(accepted){
   done=r.kind;
   if(r.kind==='repay')repaySelected=new Set();
   if(r.kind==='cancelNow'||r.kind==='cancelAtMaturity')cancelSelected=new Set();
  }
  queueMicrotask(()=>document.getElementById(`bank-action-${r.kind}`)?.focus());
 }
 function cancel():boolean{
  if(!review&&phase!=='checking')return false;
  const kind=review?.kind;clearReview();
  queueMicrotask(()=>document.getElementById(kind?`bank-action-${kind}`:'bank-tab-'+tab)?.focus());return true;
 }
 // Escape cancels a review before the shell closes the panel.
 export function escape():boolean{return cancel();}
 // A peer transaction that moves the debt limit or changes a selected instrument,
 // the counter closing, or an expired quote invalidates the review; nothing is booked.
 $effect(()=>{
  const now=read,r=review;
  if(r&&!submitting&&reviewChanged(now,r.preview,kindOf(r.kind),r.basis))untrack(()=>clearReview(now&&bankStatus(now.tick)!=='open'?'closed':'stale'));
  if(r&&(view.connection!=='ready'||view.role==='observer'))untrack(()=>clearReview());
 });
 function setTab(next:CounterTab,focus=false){
  if(tab!==next){tab=next;clearReview();}
  // tab_main_SelectedIndexChanged focuses the page's amount box.
  queueMicrotask(()=>document.getElementById(focus?`bank-tab-${next}`:`bank-amount-${next}`)?.focus());
 }
 function tabKey(event:KeyboardEvent){
  const i=counterTabs.indexOf(tab),n=counterTabs.length;
  const next=['ArrowRight','ArrowDown'].includes(event.key)?counterTabs[(i+1)%n]:['ArrowLeft','ArrowUp'].includes(event.key)?counterTabs[(i+n-1)%n]:
   event.key==='Home'?counterTabs[0]:event.key==='End'?counterTabs[n-1]:undefined;
  if(next){event.preventDefault();setTab(next,true);}
 }
 function toggle(set:Set<string>,id:string,on:boolean):Set<string>{const next=new Set(set);if(on)next.add(id);else next.delete(id);clearReview();return next;}
 $effect(()=>()=>{version++;request?.abort();});
 const money=(v:bigint|string)=>formatMoney(v,view.locale);
 const statusLabel=$derived(status==='open'?text.bankOpen:status==='closed'?text.bankClosed:text.bankHoliday);
 const doneText=$derived(done==='borrow'?text.bankBorrowed:done==='deposit'?text.bankDeposited:done==='repay'?text.bankRepaid:
  done==='cancelNow'?text.bankCancelledNow:text.bankCancelledAtMaturity);
 const stateText=$derived(phase==='checking'?text.bankChecking:phase==='stale'?text.bankStale:phase==='closed'?text.bankWait:
  phase==='unavailable'?text.bankUnavailable:phase==='failed'?text.bankQuoteFailed:phase==='nothing'?text.bankNothing:
  phase==='select'?text.bankSelectRows:phase==='invalid'?text.bankInvalidAmount:phase==='done'?doneText:
  phase==='rejected'?text[view.feedback as keyof typeof text]??'':'');
 const actionDisabled=$derived(blocked||closed||phase==='checking'||!!review);
 const helpText=$derived(text[({borrow:'bankHelpBorrow',repay:'bankHelpRepay',deposit:'bankHelpDeposit',cancel:'bankHelpCancel'} as const)[tab]]);
 const actionLabels={borrow:'bankBorrow',deposit:'bankDeposit',repay:'bankRepay',cancelNow:'bankCancelNow',cancelAtMaturity:'bankCancelAtMaturity'} as const;
 const confirmLabels={borrow:'bankConfirmBorrow',deposit:'bankConfirmDeposit',repay:'bankConfirmRepay',cancelNow:'bankConfirmCancelNow',cancelAtMaturity:'bankConfirmCancelAtMaturity'} as const;
</script>
{#snippet terms(kind:'loan'|'deposit')}
 <div class="terms" role="radiogroup" aria-label={kind==='loan'?text.bankLoanTerm:text.bankDepositTerm}>
  <span class="label" aria-hidden="true">{kind==='loan'?text.bankLoanTerm:text.bankDepositTerm}</span>
  <span class="label" aria-hidden="true">{kind==='loan'?text.bankLoanRate:text.bankDepositRate}</span>
  {#each termYears as y (y)}
   {@const checked=(kind==='loan'?loanYears:depositYears)===y}
   <label class="term" class:checked><input type="radio" name={`bank-${kind}-term`} value={y} data-testid={`bank-${kind}-term-${y}`} {checked}
    aria-describedby={`bank-${kind}-rate-${y}`} onchange={()=>{if(kind==='loan')loanYears=y;else depositYears=y;clearReview();}}/>
    {text.bankYears.replace('{years}',String(y))}</label>
   <span class="value" id={`bank-${kind}-rate-${y}`} data-testid={`bank-${kind}-rate-${y}`}>{formatCounterRate(kind==='loan'?loanRate(y):depositRate(y),view.locale)}</span>
  {/each}
 </div>
{/snippet}
{#snippet act(kind:Kind,main=true)}
 <button type="button" class:primary={main&&!review} id={`bank-action-${kind}`} data-testid={`bank-action-${kind}`} disabled={actionDisabled} onclick={()=>check(kind)}>{text[actionLabels[kind]]}</button>
{/snippet}
<section class="bank-counter" aria-label={text.bankCounter} data-testid="bank-counter" data-status={status}>
 {#if !mixed}<p role="status">{text.bankNotMixed}</p>
 {:else}
  <div class="bank-head">
   <dl class="bank-fields">
    <dt>{text.bankTotalCapital}</dt><dd class="value" data-testid="bank-cash">{money(read?.cash??'0')}</dd>
    <dt>{text.bankTotalDebt}</dt><dd class="value" data-testid="bank-total-debt">{money(bank.totalDebt)}</dd>
   </dl>
   <dl class="bank-fields bank-hours">
    <dt>{text.bankStatus}</dt><dd class="bank-status" data-testid="bank-status" data-status={status}>{statusLabel}</dd>
    {#if closed}<dt>{text.bankNextOpening}</dt><dd data-testid="bank-opening" data-minute={opening}>{text.bankOpensIn.replace('{date}',formatGameTime(opening,view.locale,true))
     .replace('{hours}',String(wait.hours)).replace('{minutes}',String(wait.minutes))}</dd>{/if}
   </dl>
   <img class="bank-logo" src="/ui/menu-bank.png" alt="" width="32" height="32" data-testid="bank-logo"/>
  </div>
  <div id="bank-tab-panel" class="bank-page" role="tabpanel" aria-labelledby={`bank-tab-${tab}`} data-tab={tab}>
   <div class="bank-form">
    {#if tab==='borrow'}
     {@render terms('loan')}
     <div class="entry">
      <span class="label">{text.bankDebtLimit}</span><span class="value" data-testid="bank-limit">{money(limit)}</span>
      <label for="bank-amount-borrow">{text.bankLoanAmount}</label>
      <SteppedInput id="bank-amount-borrow" label={text.bankLoanAmount} bind:value={loanText} max={limit} floor={amountStep} locale={view.locale} onedit={()=>clearReview()}/>
      <button type="button" data-testid="bank-loan-max" onclick={()=>{loanText=(limit>0n?limit:0n).toString();clearReview();}}>{text.bankMax}</button>
     </div>
     <div class="acts">{@render act('borrow')}</div>
    {:else if tab==='repay'}
     <div class="entry">
      <label for="bank-amount-repay">{text.bankRepayAmount}</label>
      <SteppedInput id="bank-amount-repay" label={text.bankRepayAmount} bind:value={repayText} max={repayMax} floor={amountStep} locale={view.locale} onedit={()=>clearReview()}/>
      <button type="button" data-testid="bank-repay-max" onclick={()=>{repayText=repayMax.toString();clearReview();}}>{text.bankMax}</button>
     </div>
     <div class="acts">{@render act('repay')}</div>
    {:else if tab==='deposit'}
     {@render terms('deposit')}
     <div class="entry">
      <label for="bank-amount-deposit">{text.bankDepositAmount}</label>
      <SteppedInput id="bank-amount-deposit" label={text.bankDepositAmount} bind:value={depositText} max={BigInt(read?.cash??'0')} floor={amountStep} locale={view.locale} onedit={()=>clearReview()}/>
      <span class="label fills-label" id="bank-of-funds">{text.bankOfFunds}</span>
      <div class="fills" role="group" aria-labelledby="bank-of-funds">
       {#each depositPercents as p (p)}<button type="button" data-testid={`bank-deposit-${p}`} onclick={()=>{depositText=depositFill(read?.cash??'0',p).toString();clearReview();}}>{p}%</button>{/each}
      </div>
     </div>
     <div class="acts">{@render act('deposit')}</div>
    {:else}
     <div class="entry">
      <span class="label">{text.bankInterestNow}</span><span class="value" data-testid="bank-interest-now">{money(selectedDeposits.reduce((t,d)=>t+d.interestToday,0n))}</span>
      <span class="label">{text.bankCancelInterestDue}</span><span class="value" data-testid="bank-interest-due">{money(selectedDeposits.reduce((t,d)=>t+d.interestDue,0n))}</span>
     </div>
     <div class="acts">{@render act('cancelNow')}{@render act('cancelAtMaturity',false)}</div>
    {/if}
   </div>
   <div class="bank-notes">
    {#if closed}<p class="hint" data-testid="bank-wait">{text.bankWait}</p>{/if}
    {#if view.role==='observer'}<p class="hint" data-testid="bank-observer">{text.bankObserverHint}</p>{/if}
    <!-- The closed counter already shows the wait message above; the result is then only announced. -->
    <p role="status" class:visually-hidden={phase==='closed'&&closed} data-testid="bank-message" data-state={phase}>{stateText}</p>
    {#if !stateText&&!review}<p class="hint">{helpText}</p>{/if}
   </div>
   {#if review}
   {@const r=review}
   {@const rate=r.kind==='borrow'?loanRate(r.years):depositRate(r.years)}
   {@const interest=r.kind==='borrow'||r.kind==='deposit'?interestDue(r.amount,rate,r.years):0n}
   <section class="bank-review" aria-labelledby="bank-review-title" data-testid="bank-review" data-kind={r.kind}>
    <h3 id="bank-review-title">{text[actionLabels[r.kind]]}</h3>
    {#if r.clamped}<p role="alert" data-testid="bank-clamped">{r.kind==='borrow'?text.bankClampLoan:r.kind==='deposit'?text.bankClampDeposit:text.bankClampRepay}</p>{/if}
    <ScrollFrame style="flex:1 1 auto"><dl class="details">
     {#if r.kind==='borrow'||r.kind==='deposit'}
      <div><dt>{r.kind==='borrow'?text.bankLoanTerm:text.bankDepositTerm}</dt><dd data-testid="bank-review-term">{text.bankYears.replace('{years}',String(r.years))}</dd></div>
      <div><dt>{text.bankRate}</dt><dd data-testid="bank-review-rate">{formatCounterRate(rate,view.locale)}</dd></div>
      <div><dt>{r.kind==='borrow'?text.bankLoanAmount:text.bankDepositAmount}</dt><dd data-testid="bank-review-amount">{money(r.amount)}</dd></div>
      <div><dt>{text.bankInterestAtMaturity}</dt><dd data-testid="bank-review-interest">{money(interest)}</dd></div>
      <div><dt>{text.bankAmountDue}</dt><dd data-testid="bank-review-due-amount">{money(r.amount+interest)}</dd></div>
      <div><dt>{r.kind==='borrow'?text.bankLoanDue:text.bankDepositDue}</dt><dd data-testid="bank-review-due">{formatBankDate(maturity(r.preview.query.expectedMinute,r.years))}</dd></div>
      {#if r.kind==='borrow'}<div><dt>{text.bankDebtLimit}</dt><dd data-testid="bank-review-limit">{money(r.preview.bank!.debtLimit)}</dd></div>{/if}
     {:else if r.kind==='repay'}
      {#each r.allocation as a (a.id)}
       {@const l=loans.find(x=>x.id===a.id)}
       <div data-loan={a.id} data-full={a.full}><dt>{l?formatBankDate(l.due):a.id}</dt><dd>{money(a.amount)} {a.full?text.bankRepayFull:text.bankRepayPartial}</dd></div>
      {/each}
      <div><dt>{text.bankRepayAmount}</dt><dd data-testid="bank-review-amount">{money(r.amount)}</dd></div>
     {:else}
      {#each r.ids as id (id)}
       {@const d=deposits.find(x=>x.id===id)}
       <div data-deposit={id}><dt>{d?formatBankDate(d.due):id}</dt><dd>{d?money(d.principal):''}</dd></div>
      {/each}
      {#if r.kind==='cancelNow'}<div><dt>{text.bankPayout}</dt><dd data-testid="bank-review-amount">{money(r.amount)}</dd></div>
      {:else}<p class="hint">{text.bankAtMaturityNote}</p>{/if}
     {/if}
    </dl></ScrollFrame>
    <div class="form-actions">
     <button type="button" class="primary" id="bank-confirm" data-testid="bank-confirm" disabled={blocked||submitting} onclick={confirm}>{text[confirmLabels[r.kind]]}</button>
     <button type="button" data-testid="bank-cancel" disabled={submitting} onclick={cancel}>{text.bankCancelReview}</button>
    </div>
   </section>
   {:else if tab==='borrow'}<BankInstrumentTable fill kind="loans" rows={loans} locale={view.locale} testid="bank-loan-table"/>
   {:else if tab==='repay'}<BankInstrumentTable fill kind="loans" rows={loans} locale={view.locale} testid="bank-repay-table" selected={repaySelected} ontoggle={(id,on)=>{repaySelected=toggle(repaySelected,id,on);}}/>
   {:else if tab==='deposit'}<BankInstrumentTable fill kind="deposits" rows={deposits} locale={view.locale} testid="bank-deposit-table"/>
   {:else}<BankInstrumentTable fill kind="deposits" rows={deposits} locale={view.locale} testid="bank-cancel-table" selected={cancelSelected} ontoggle={(id,on)=>{cancelSelected=toggle(cancelSelected,id,on);}}/>{/if}
  </div>
  <div class="bank-tabs" role="tablist" aria-label={text.bankCounter}>
   {#each counterTabs as t (t)}
    <button type="button" role="tab" id={`bank-tab-${t}`} data-testid={`bank-tab-${t}`} aria-selected={tab===t} aria-controls="bank-tab-panel"
     tabindex={tab===t?0:-1} onclick={()=>setTab(t)} onkeydown={tabKey}>{text[tabLabels[t]]}</button>
   {/each}
  </div>
 {/if}
</section>
<style>
 .bank-counter{container-type:inline-size}
 .label,dt{color:var(--muted)}
 .label,.entry label{overflow-wrap:normal}
 /* Read-only values are sunken fields, as in the source window. */
 .value{display:block;padding:2px 6px;border:1px solid var(--border);box-shadow:inset 1px 1px #7d877f,inset -1px -1px #fff;text-align:end;font-variant-numeric:tabular-nums;white-space:nowrap}
 .bank-head{display:grid;grid-template-columns:auto minmax(0,1fr) auto;gap:4px 24px;align-items:start;margin-block-end:8px}
 .bank-fields{display:grid;grid-template-columns:auto minmax(11em,auto);gap:4px 8px;align-items:center;margin:0}
 .bank-hours{grid-template-columns:auto minmax(0,1fr);justify-self:start}
 .bank-hours dd{padding:3px 0}
 .bank-status{font-weight:700}
 .bank-logo{display:block;grid-row:1;grid-column:-2}
 .bank-page{display:flex;flex-direction:column;gap:8px;min-height:380px;padding:8px;border:1px solid var(--border)}
 .bank-form{display:flex;flex-wrap:wrap;align-items:flex-end;gap:8px 24px}
 .terms{display:grid;grid-template-columns:auto minmax(5em,auto);gap:4px 8px;align-items:center}
 .term{position:relative;display:grid;place-items:center;min-height:var(--target,32px);min-width:4.5em;padding:2px 8px;border:1px solid var(--border);background:var(--ui-button-alternative);box-shadow:inset 1px 1px #fff,inset -1px -1px #7d877f;white-space:nowrap;cursor:pointer}
 .term.checked{background:var(--ui-button-primary);color:#fff;font-weight:700;box-shadow:inset 1px 1px #17241e,inset -1px -1px #fff}
 .term:has(:focus-visible){outline:2px solid var(--focus);outline-offset:2px}
 .term input{position:absolute;inset:0;width:100%;height:100%;min-height:0;margin:0;opacity:0;cursor:pointer}
 .entry{display:grid;grid-template-columns:auto minmax(0,16em) auto;gap:6px 8px;align-items:center;align-self:flex-start}
 .entry>.label,.entry>label{grid-column:1}
 .fills{grid-column:2/-1;display:flex;gap:4px}
 .fills button{flex:1 1 auto}
 .acts{display:grid;gap:4px;margin-inline-start:auto}
 .acts button{min-width:7em;font-weight:700}
 .acts button:not(:first-child){font-weight:400}
 .bank-notes{min-height:1.45em}
 .bank-notes p{margin:0}
 .bank-review{flex:1 0 auto;display:flex;flex-direction:column;gap:8px;padding:8px;border:1px solid var(--border)}
 .bank-review h3,.bank-review p{margin:0}
 .bank-review .details{grid-template-columns:repeat(auto-fit,minmax(min(100%,260px),1fr));gap:4px 32px;align-content:start;max-height:200px;margin:0;overflow-y:auto}
 /* The tabs hang from the page's lower edge and stay in view while the panel scrolls. */
 .bank-tabs{position:sticky;inset-block-end:-8px;z-index:1;display:flex;gap:2px;margin-block-start:-1px;padding-inline:4px}
 .bank-tabs [role="tab"]{min-width:7em;padding-inline:10px;box-shadow:none}
 .bank-tabs [aria-selected="true"]{font-weight:700;background:var(--ui-window-background);border-block-start-color:transparent}
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
 @container (max-width:559px){
  .bank-head{grid-template-columns:minmax(0,1fr) auto;gap:4px 8px}
  .bank-fields{grid-template-columns:auto minmax(0,1fr)}
  .bank-hours{grid-column:1/-1}
  .bank-page{min-height:0}
  .bank-form>*{flex:1 1 100%}
  .terms{grid-template-columns:none;grid-template-rows:auto auto;grid-auto-flow:column;grid-auto-columns:minmax(0,1fr)}
  .term{min-width:0;padding-inline:4px}
  .terms .value{text-align:center}
  /* A long label wraps before it squeezes the amount. */
  .entry{grid-template-columns:fit-content(50%) minmax(0,1fr) auto}
  /* The amount's label takes its own row, so the longest amounts fit between the step buttons. */
  .entry>label{grid-column:1/-1}
  .entry>:global(.stepped){grid-column:1/3}
  .acts{grid-auto-flow:column;margin:0}
  .bank-tabs{padding-inline:0}
  .bank-tabs [role="tab"]{flex:1 1 auto;min-width:min-content;padding-inline:4px;overflow-wrap:normal}
 }
</style>
