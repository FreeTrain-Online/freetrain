import assert from 'node:assert/strict';
import fixtures from '../../doc/parity/economy-fixtures.json' with {type:'json'};
import save from './fixtures/bank-v14.json' with {type:'json'};
import counter from './fixtures/bank-v14.json.counter.json' with {type:'json'};
import closed from './fixtures/bank-v14.json.closed.json' with {type:'json'};
import {bankStatus,bankbookTabs,cancellationPayout,clamp,counterTabs,createLoanWarningTracker,debtLimit,depositAmountDue,depositFill,depositRate,
 depositRows,formatBankDate,formatCounterRate,formatListRate,inListOrder,interestDue,loanAmountDue,loanRate,loanRows,maturity,nextOpening,
 parseAmount,publishedBank,repayAllocation,reviewBasis,reviewChanged,termYears,totalToday,untilOpening} from '../src/lib/bank-counter.ts';
import {economyQuery} from '../src/lib/economy-edit.ts';
import type {BankCounter,BankDeposit,BankLoan,EconomyPreview} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-12: the fixture world and its counter quotes (open, and closed after two
// Steps) are written by BankCounterWindowTests (FREETRAIN_BANK_OUTPUT).
type Mutable=Record<string,any>;
const months=[31,28,31,30,31,30,31,31,30,31,30,31];
// P8-02 fixture instants "Y1-04-03 08:59" on the port calendar.
function at(s:string):string {
 const [, y, mo, d, h, mi]=/^Y(\d+)-(\d\d)-(\d\d) (\d\d):(\d\d)$/.exec(s)!.map(Number);
 return String((y-1)*525600+(months.slice(0,mo-1).reduce((a,b)=>a+b,0)+d-1)*1440+h*60+mi);
}
function read(changes?:(r:Mutable)=>void):ReadState {
 const r:Mutable={worldEpoch:'1',revision:save.revision,tick:save.clock.absoluteMinute,contentVersion:save.contentVersion,cash:'15000000000',
  mixed:{economy:{bank:structuredClone(save.mixed.economy.bank)}}};
 changes?.(r);return r as unknown as ReadState;
}
const group=(id:string)=>(fixtures.groups as Record<string,{cases:Mutable[]}>)[id].cases;

Deno.test('the counter status and next opening follow every P8-02 bankHours case (ECON-D014)',()=>{
 const cases=group('bankHours');assert.equal(cases.length,20);
 for(const c of cases){
  const minute=at(c.input.at);
  assert.equal(bankStatus(minute),c.expected.status,c.id);
  assert.equal(nextOpening(minute),at(c.expected.adapted.nextOpening),c.id);
 }
 // Time to opening from Friday 17:00 is the weekend plus 16 hours.
 assert.deepEqual(untilOpening(at('Y1-04-07 17:00'),nextOpening(at('Y1-04-07 17:00'))),{hours:64,minutes:0});
 assert.deepEqual(untilOpening(at('Y1-04-03 08:59'),nextOpening(at('Y1-04-03 08:59'))),{hours:0,minutes:1});
});

Deno.test('rates, interest and amounts due follow every P8-02 bankTerms case in binary64 (ECON-D013)',()=>{
 const cases=group('bankTerms');assert.equal(cases.length,25);
 for(const c of cases){
  const years=Math.floor(c.input.termDays/365),e=c.expected;
  assert.equal(years,e.years,c.id);
  // The counter offers 1, 3 and 5 years; the rate functions take any whole-year term.
  assert.equal(loanRate(years),e.debtRate,c.id);assert.equal(depositRate(years),e.depositRate,c.id);
  assert.equal(interestDue(String(c.input.principal),e.debtRate,years),BigInt(e.debtInterestDue),c.id);
  assert.equal(interestDue(String(c.input.principal),e.depositRate,years),BigInt(e.depositInterestDue),c.id);
  const term={startMinute:'0',dueMinute:String(c.input.termDays*1440)};
  const loan={...term,id:'1',principal:String(c.input.principal),rate:e.debtRate,fixedInterest:'0'} as BankLoan;
  const deposit={...term,id:'2',principal:String(c.input.principal),rate:e.depositRate,minimumRate:0.0025} as BankDeposit;
  assert.equal(loanAmountDue(loan),BigInt(e.debtAmountDue),c.id);assert.equal(depositAmountDue(deposit),BigInt(e.depositAmountDue),c.id);
  assert.equal(100*e.debtRate,e.debtRatePercent,c.id);
 }
 // The counter labels are 100 x rate as .NET Framework rendered it (15 digits).
 assert.deepEqual(termYears.map(y=>formatCounterRate(loanRate(y),'en')),['5%','6%','7%']);
 assert.deepEqual(termYears.map(y=>formatCounterRate(depositRate(y),'ja')),['0.25%','0.75%','1.25%']);
 assert.equal(formatListRate(loanRate(1),'en'),'5.00%');
 assert.deepEqual([...counterTabs],['borrow','repay','deposit','cancel']);assert.deepEqual([...bankbookTabs],['loans','deposits']);
});

Deno.test('the bankbook rows equal the server counter quote for the fixture world',()=>{
 const r=read(),bank=publishedBank(r);
 assert.equal(bankStatus(r.tick),counter.status);assert.equal(nextOpening(r.tick),counter.nextOpening);
 assert.equal(debtLimit(bank).toString(),counter.debtLimit);
 assert.deepEqual([bank.totalDebt,bank.totalDeposit],[counter.totalDebt,counter.totalDeposit]);
 const values=(rows:{id:string;amountToday:bigint;amountDue:bigint}[])=>rows.map(x=>({id:x.id,amountToday:String(x.amountToday),amountDue:String(x.amountDue)}));
 assert.deepEqual(values(loanRows(r)),counter.loans);assert.deepEqual(values(depositRows(r)),counter.deposits);
 assert.deepEqual(loanRows(r).map(l=>[formatBankDate(l.start),formatBankDate(l.due),String(l.interestDue)]),
  [['1/4/5','4/4/5','360000'],['4/3/3','5/3/3','49999']]);
 assert.deepEqual(depositRows(r).map(d=>[formatBankDate(d.start),formatBankDate(d.due),String(d.interestToday),String(d.interestDue),d.renew]),
  [['1/4/3','4/4/3','5000','22500',true],['1/4/5','6/4/5','2500','31250',false]]);
 // Two Steps later the counter is closed until Friday 09:00 and nothing else moved.
 const later=read(x=>{x.tick=String(BigInt(x.tick)+2n);});
 assert.equal(bankStatus(later.tick),closed.status);assert.equal(nextOpening(later.tick),closed.nextOpening);
 assert.deepEqual(values(loanRows(later)),closed.loans);assert.deepEqual(values(depositRows(later)),closed.deposits);
 // A world without economy state has the empty bank.
 const empty=read(x=>{x.mixed={};});
 assert.deepEqual([loanRows(empty),depositRows(empty),debtLimit(publishedBank(empty))],[[],[],5_000_000_000n]);
});

Deno.test('form fills, clamps, the repay allocation and the cancellation payout follow the source form',()=>{
 assert.equal(parseAmount('1000000'),1_000_000n);
 for(const bad of ['','-1','1,000','1e6',' 1','9223372036854775808','00000000000000000000'])assert.equal(parseAmount(bad),undefined,bad);
 assert.equal(parseAmount('9223372036854775807'),9_223_372_036_854_775_807n);
 assert.deepEqual(clamp(6n,5n),{amount:5n,clamped:true});assert.deepEqual(clamp(5n,5n),{amount:5n,clamped:false});
 assert.deepEqual([95,75,50,25].map(p=>depositFill('1001',p)),[950n,750n,500n,250n]);
 assert.equal(depositFill('-1001',50),-500n);
 // btn_repay_set: full while the rest exceeds amountToday; the last loan takes the rest.
 const loans=[{id:'2',amountToday:'2000000'},{id:'4',amountToday:'1000000'}];
 assert.equal(totalToday(loans),3_000_000n);
 assert.deepEqual(repayAllocation(loans,2_500_000n),[{id:'2',amount:2_000_000n,full:true},{id:'4',amount:500_000n,full:false}]);
 assert.deepEqual(repayAllocation(loans,2_000_000n),[{id:'2',amount:2_000_000n,full:true}]);
 assert.deepEqual(repayAllocation(loans,3_000_000n),[{id:'2',amount:2_000_000n,full:true},{id:'4',amount:1_000_000n,full:true}]);
 assert.deepEqual(repayAllocation(loans,1n),[{id:'2',amount:1n,full:false}]);
 assert.deepEqual(inListOrder(loans,new Set(['4','2'])),['2','4']);
 // 即日解約 pays amountToday, or amountDue once the deposit is due.
 const deposits=publishedBank(read()).deposits;
 assert.equal(cancellationPayout(counter as BankCounter,deposits,['3','1'],save.clock.absoluteMinute),1_507_500n);
 assert.equal(cancellationPayout(counter as BankCounter,deposits,['1'],deposits[0].dueMinute),1_022_500n);
 assert.throws(()=>cancellationPayout(counter as BankCounter,deposits,['9'],save.clock.absoluteMinute));
 assert.equal(formatBankDate(maturity(save.clock.absoluteMinute,5)),'9/3/6');
});

Deno.test('a review is stale when the limit, a reviewed instrument, the quote or the opening hours change',()=>{
 const r=read(),query=economyQuery(r,'bank','1')!;
 const preview={query,reason:null,amount:counter.debtLimit,bank:counter} as EconomyPreview;
 const borrow=reviewBasis(r,undefined,[]),repay=reviewBasis(r,'loan',['4']),cancel=reviewBasis(r,'deposit',['1']);
 for(const b of [borrow,repay,cancel])assert.equal(reviewChanged(r,preview,b===borrow?undefined:b===repay?'loan':'deposit',b),false);
 // A clock tick alone, or loan 2's warning running, changes nothing reviewed.
 const ticked=read(x=>{x.tick=String(BigInt(x.tick)+1n);x.mixed.economy.bank.loans[0].warningCallback=null;});
 assert.equal(reviewChanged(ticked,preview,undefined,borrow),false);assert.equal(reviewChanged(ticked,preview,'loan',repay),false);
 // A peer loan moves the limit: every review is stale (the server fingerprint is the limit).
 const borrowed=read(x=>{x.mixed.economy.bank.totalDebt='4000000';});
 assert.equal(reviewChanged(borrowed,preview,undefined,borrow),true);assert.equal(reviewChanged(borrowed,preview,'deposit',cancel),true);
 // Marking deposit 3 at maturity changes only that deposit; repaying loan 4 removes it.
 const marked=read(x=>{x.mixed.economy.bank.deposits[0].renewAtDue=false;});
 assert.equal(reviewChanged(marked,preview,'deposit',cancel),true);
 assert.equal(reviewChanged(marked,preview,'deposit',reviewBasis(r,'deposit',['3'])),false);
 const repaid=read(x=>{x.mixed.economy.bank.loans.pop();});
 assert.equal(reviewChanged(repaid,preview,'loan',repay),true);
 // Closing time and an expired quote.
 assert.equal(reviewChanged(read(x=>{x.tick=String(BigInt(x.tick)+2n);}),preview,undefined,borrow),true);
 assert.equal(reviewChanged(read(x=>{x.worldEpoch='2';}),preview,undefined,borrow),true);
});

Deno.test('the loan warning is announced once per loan on the transition, never for a world first seen',()=>{
 const tracker=createLoanWarningTracker();
 assert.deepEqual(tracker.observe(read()),[]);
 assert.deepEqual(tracker.observe(read(x=>{x.tick=String(BigInt(x.tick)+1n);})),[]);
 const warned=read(x=>{x.mixed.economy.bank.loans[0].warningCallback=null;});
 assert.deepEqual(tracker.observe(warned).map(l=>l.id),['2']);
 assert.deepEqual(tracker.observe(warned),[]);
 // A loan repaid before its warning ran, or a new epoch, announces nothing.
 const fresh=createLoanWarningTracker();fresh.observe(read());
 assert.deepEqual(fresh.observe(read(x=>{x.mixed.economy.bank.loans.shift();})),[]);
 const epoch=createLoanWarningTracker();epoch.observe(read());
 assert.deepEqual(epoch.observe(read(x=>{x.worldEpoch='2';x.mixed.economy.bank.loans[0].warningCallback=null;})),[]);
 // A reload that first sees the warned loan does not re-announce it.
 assert.deepEqual(createLoanWarningTracker().observe(warned),[]);
});
