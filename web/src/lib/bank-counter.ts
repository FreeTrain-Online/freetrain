// P8-12 bank counter and bankbook (ExAV BankCounterForm 銀行窓口, BankbookWindow
// 負債と預金 and BankbookListHelper). The panels show the published bank: every
// value here mirrors P8-11 `BankCounter`/`BankTimers` in the same binary64 order and
// truncation (ECON-D013), so the lists update live without a request. A transaction
// still reviews the server's `bank` quote and sends the amount clamped against it;
// the server refuses rather than re-clamps.
import type {BankCounter,BankDeposit,BankLoan,EconomyPreview} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {currentQuote} from './quote-validity.ts';

const day=1440n,year=525600n,hour=60n;
// ECON-D015: BankConfig as the bundled manifest leaves it (<businessHour open="9" close="17"/>).
export const openHour=9n,closeHour=17n;
// ECON-D012: getDebtLimit scaled with ExAV's x1000 starting cash.
export const debtLimitBase=5_000_000_000n;
// rb_loan1/3/5 and rb_deposit1/3/5; 1 year is checked when the form opens.
export const termYears=[1,3,5] as const;
export type TermYears=typeof termYears[number];
// tab_main order: 借入, 返済, 定期預金, 定期解約 (pgLoan selected first).
export const counterTabs=['borrow','repay','deposit','cancel'] as const;
export type CounterTab=typeof counterTabs[number];
// BankbookWindow tabs: 借入金 (pgLoan), 定期預金 (pgDeposit).
export const bankbookTabs=['loans','deposits'] as const;
export type BankbookTab=typeof bankbookTabs[number];
// btn_deposit95/75/50/25.
export const depositPercents=[95,75,50,25] as const;
export const int64Max=9_223_372_036_854_775_807n;

export type BankStatus=BankCounter['status'];
const weekend=(minute:bigint)=>{const d=minute/day%7n;return d===0n||d===6n;};
// BankModule.status: HOLIDAY on weekends (national holidays are ignored), OPEN
// when 9 <= hour < 17, else CLOSE.
export function bankStatus(minute:string):BankStatus {
 const m=BigInt(minute),h=m/hour%24n;
 return weekend(m)?'holiday':h>=openHour&&h<closeHour?'open':'closed';
}
// ECON-D014 next opening: now when open, else the next weekday 09:00.
export function nextOpening(minute:string):string {
 const m=BigInt(minute);
 if(bankStatus(minute)==='open')return minute;
 let next=m-m%day+openHour*hour+(m/hour%24n>=openHour?day:0n);
 while(weekend(next))next+=day;
 return next.toString();
}

// BankTimers.LoanRate/DepositRate for whole-year terms, binary64.
export const loanRate=(years:number)=>0.045+years/200;
export const depositRate=(years:number)=>years/400;
const truncate=(value:number)=>{
 const v=Math.trunc(value);
 if(!Number.isFinite(v)||Math.abs(v)>9.223372036854775e18)throw new RangeError('Money limit');
 return BigInt(v);
};
// FloatingAsset.interestDue: (long)(corpus * rate * years), years an integer quotient.
export function interestDue(principal:bigint|string,rate:number,years:number|bigint):bigint {
 return truncate(Number(BigInt(principal))*rate*Number(years));
}
const termOf=(i:{startMinute:string;dueMinute:string})=>BigInt(i.dueMinute)-BigInt(i.startMinute);
// BankTimers.AmountDue: principal + interestDue (+ the loan's fixed repaid interest).
export function loanAmountDue(l:BankLoan):bigint {
 return BigInt(l.principal)+interestDue(l.principal,l.rate,termOf(l)/year)+BigInt(l.fixedInterest);
}
export function depositAmountDue(d:BankDeposit):bigint {
 return BigInt(d.principal)+interestDue(d.principal,d.rate,termOf(d)/year);
}
// BankCounter.AmountToday: a loan accrues whole terms only (0 before due) plus
// its fixed interest; a deposit earns whole elapsed years at the minimum rate.
export function loanAmountToday(l:BankLoan,minute:string):bigint {
 const term=termOf(l),units=(BigInt(minute)-BigInt(l.startMinute))/term;
 return BigInt(l.principal)+truncate(Number(BigInt(l.principal))*l.rate*Number(term/year)*Number(units))+BigInt(l.fixedInterest);
}
export function depositAmountToday(d:BankDeposit,minute:string):bigint {
 return BigInt(d.principal)+interestDue(d.principal,d.minimumRate,elapsedYears(d,minute));
}
const elapsedYears=(d:BankDeposit,minute:string)=>{const e=BigInt(minute)-BigInt(d.startMinute);return e<0n?-((-e+year-1n)/year):e/year;};

// Every mixed world has the bank (ExAV BankModule in otherObjects); without
// economy state it is the empty bank.
type ReadBank=NonNullable<NonNullable<ReadState['mixed']>['economy']>['bank'];
const emptyBank:ReadBank={loans:[],deposits:[],totalDebt:'0',totalDeposit:'0',nextAssetId:'1'};
export const publishedBank=(read:ReadState|undefined):ReadBank=>read?.mixed?.economy?.bank??emptyBank;
export const debtLimit=(bank:{totalDebt:string})=>debtLimitBase-BigInt(bank.totalDebt);

// One bankbook row: BankbookListHelper's columns with the counter's amounts.
export interface LoanRow {id:string;due:string;start:string;principal:bigint;rate:number;interestDue:bigint;amountToday:bigint;amountDue:bigint}
export interface DepositRow extends LoanRow {renew:boolean;interestToday:bigint}
export function loanRows(read:ReadState|undefined):LoanRow[] {
 const now=read?.tick??'0';
 return publishedBank(read).loans.map(l=>{const due=loanAmountDue(l);return {id:l.id,due:l.dueMinute,start:l.startMinute,principal:BigInt(l.principal),
  rate:l.rate,interestDue:due-BigInt(l.principal),amountToday:loanAmountToday(l,now),amountDue:due};});
}
export function depositRows(read:ReadState|undefined):DepositRow[] {
 const now=read?.tick??'0';
 return publishedBank(read).deposits.map(d=>{const due=depositAmountDue(d),today=depositAmountToday(d,now);
  return {id:d.id,due:d.dueMinute,start:d.startMinute,principal:BigInt(d.principal),rate:d.rate,interestDue:due-BigInt(d.principal),
   interestToday:today-BigInt(d.principal),amountToday:today,amountDue:due,renew:d.renewAtDue};});
}

// The numeric edit accepts digits only (numelicEdit_KeyPress); long.Parse.
export function parseAmount(text:string):bigint|undefined {
 if(!/^[0-9]{1,19}$/.test(text))return undefined;
 const v=BigInt(text);return v<=int64Max?v:undefined;
}
// btn_loan_set/btn_deposit_set/btn_repay_set: more than the maximum is clamped
// (with the source message); the source then does nothing for v <= 0.
export function clamp(requested:bigint,maximum:bigint):{amount:bigint;clamped:boolean} {
 return requested>maximum?{amount:maximum,clamped:true}:{amount:requested,clamped:false};
}
// btn_deposit95..25: liquidAssets * p / 100 (long arithmetic truncates toward zero).
export const depositFill=(cash:bigint|string,percent:number)=>BigInt(cash)*BigInt(percent)/100n;

// btn_repay_set: in list order, repay each selected loan in full while the
// remainder exceeds its amountToday, then the rest.
export interface Allocation {id:string;amount:bigint;full:boolean}
export function repayAllocation(selected:readonly {id:string;amountToday:string}[],amount:bigint):Allocation[] {
 const result:Allocation[]=[];let rest=amount;
 for(const l of selected){
  const today=BigInt(l.amountToday);
  if(today<rest){result.push({id:l.id,amount:today,full:true});rest-=today;}
  else{result.push({id:l.id,amount:rest,full:rest===today});break;}
 }
 return result;
}
// list_repay_SelectedIndexChanged: maxRepay is the selection's amountToday total.
export const totalToday=(rows:readonly {amountToday:string|bigint}[])=>rows.reduce((t,r)=>t+BigInt(r.amountToday),0n);
// What 即日解約 pays: amountDue once due, else amountToday (BankCounter.CancellationAmount).
export function cancellationPayout(counter:BankCounter,deposits:readonly BankDeposit[],ids:readonly string[],minute:string):bigint {
 return ids.reduce((t,id)=>{
  const q=counter.deposits.find(d=>d.id===id),d=deposits.find(d=>d.id===id);
  if(!q||!d)throw new Error('Unknown deposit');
  return t+BigInt(BigInt(minute)>=BigInt(d.dueMinute)?q.amountDue:q.amountToday);
 },0n);
}

// The selection in list order (the source enumerates SelectedItems by index).
export function inListOrder(list:readonly {id:string}[],selected:ReadonlySet<string>):string[] {
 return list.filter(i=>selected.has(i.id)).map(i=>i.id);
}

// What a review commits to. The server's quote fingerprint is the debt limit and
// the open status; repay/cancel revalidate their instruments. The browser marks a
// review stale on the same changes, before sending.
const terms=(i:BankLoan|BankDeposit)=>JSON.stringify([i.principal,i.rate,i.startMinute,i.dueMinute,
 'fixedInterest' in i?i.fixedInterest:null,'renewAtDue' in i?i.renewAtDue:null,'minimumRate' in i?i.minimumRate:null]);
export interface ReviewBasis {totalDebt:string;instruments:Record<string,string>}
export function reviewBasis(read:ReadState|undefined,kind:'loan'|'deposit'|undefined,ids:readonly string[]):ReviewBasis {
 const bank=publishedBank(read),list:readonly(BankLoan|BankDeposit)[]=kind==='loan'?bank.loans:kind==='deposit'?bank.deposits:[];
 return {totalDebt:bank.totalDebt,instruments:Object.fromEntries(ids.map(id=>{const i=list.find(x=>x.id===id);return [id,i?terms(i):''];}))};
}
export function reviewChanged(read:ReadState|undefined,preview:EconomyPreview,kind:'loan'|'deposit'|undefined,basis:ReviewBasis):boolean {
 if(!read||!currentQuote(read,preview.query)||bankStatus(read.tick)!=='open')return true;
 return JSON.stringify(reviewBasis(read,kind,Object.keys(basis.instruments)))!==JSON.stringify(basis);
}

// ECON-D016 warning (DebtEx.warningBeforeDue 借入金の返済期限が近づいています。):
// the server derives it (EconomyScheduler.Notices) from a loan still outstanding
// whose warning one-shot ran; every peer sees the same transition in the
// published bank. A world first seen (join, reload, reopen or a new epoch) is
// history, not news.
export interface LoanWarningTracker {observe(read:ReadState|undefined):readonly BankLoan[]}
export function createLoanWarningTracker():LoanWarningTracker {
 let epoch:string|undefined,armed=new Set<string>();
 return {observe(read){
  if(!read)return [];
  const loans=publishedBank(read).loans;
  const fresh=read.worldEpoch===epoch?loans.filter(l=>l.warningCallback===null&&armed.has(l.id)):[];
  epoch=read.worldEpoch;armed=new Set(loans.filter(l=>l.warningCallback!==null).map(l=>l.id));
  return fresh;
 }};
}

// Presentation: source formatDate (year/month/day), formatRate ("P2") and the
// counter's rate labels (100 * rate, shortest .NET Framework rendering).
export function formatBankDate(minute:string):string {
 const m=BigInt(minute),months=[31,28,31,30,31,30,31,31,30,31,30,31];
 let d=Number(m/day%365n),month=0;
 while(d>=months[month]){d-=months[month];month++;}
 return `${m/year+1n}/${month+1}/${d+1}`;
}
export const formatListRate=(rate:number,locale:string)=>new Intl.NumberFormat(locale,{style:'percent',minimumFractionDigits:2,maximumFractionDigits:2}).format(rate);
export const formatCounterRate=(rate:number,locale:string)=>`${new Intl.NumberFormat(locale,{maximumSignificantDigits:15}).format(100*rate)}%`;
// Time until the next opening, in whole hours and minutes.
export function untilOpening(minute:string,opening:string):{hours:number;minutes:number} {
 const span=BigInt(opening)-BigInt(minute);
 return {hours:Number(span/hour),minutes:Number(span%hour)};
}
// A maturity date as the transaction would set it if it ran at this minute.
export const maturity=(minute:string,years:number)=>(BigInt(minute)+BigInt(years)*year).toString();
