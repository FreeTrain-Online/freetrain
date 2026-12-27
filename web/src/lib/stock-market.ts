// P8-16 stock market and holdings (ExAV StockMarketForm 株式市場, StocksWindow
// 保有株式一覧, StocksListHelper and TimeVariedChart). The panels show the published
// market: the arithmetic here mirrors P8-15 `StockTrading` (ECON-D019 checked Int64,
// here BigInt) so fees, totals and holdings update live without a request. A trade
// still reviews the server's `company` quote and sends the units clamped to the MAX;
// the server refuses rather than re-clamps (ECON-F004).
import type {StockCandle} from '../generated/contracts.ts';
import type {Locale} from './localization.ts';
import type {ReadState} from './session-client.ts';
import {currentQuote} from './quote-validity.ts';
import {businessTypeName,companyName,stockMarket,stockMarketText,type StockCompany as CatalogCompany} from './stock-market-catalog.ts';

// The published (read-only) market as the session client holds it.
type ReadEconomy=NonNullable<NonNullable<ReadState['mixed']>['economy']>;
export type StockMarket=NonNullable<ReadEconomy['stocks']>;
export type StockCompany=StockMarket['companies'][number];
export type StockNews=StockMarket['news'][number];
export type StockNewsName=StockNews['lines'][number]['names'][number];
const day=1440n,hour=60n;
// StockCompanyModule.numUNIT: one trading unit (百株) is 100 shares.
export const unit=100;
// StockMarketConfig business hours (bundled <businessHour open="9" close="17"/>).
export const openHour=9n,closeHour=17n;
export const int32Max=2_147_483_647;

// ---- Status (StockCompanyModule.status) and ECON-D038 ----
export type MarketStatus='open'|'closed'|'holiday';
const weekend=(minute:bigint)=>{const d=minute/day%7n;return d===0n||d===6n;};
// HOLIDAY on weekends (national holidays are ignored), OPEN when 9 <= hour < 17.
export function marketStatus(minute:string):MarketStatus {
 const m=BigInt(minute),h=m/hour%24n;
 return weekend(m)?'holiday':h>=openHour&&h<closeHour?'open':'closed';
}
// StockMarketSchedule.NextOpening: now when open, else the next weekday 09:00.
export function nextOpening(minute:string):string {
 const m=BigInt(minute);
 if(marketStatus(minute)==='open')return minute;
 let next=m-m%day+openHour*hour+(m/hour%24n>=openHour?day:0n);
 while(weekend(next))next+=day;
 return next.toString();
}

// ---- StockTrading arithmetic ----
// calcCommition: 1% of the trade, truncated.
export const commission=(priceU:number,amount:number|bigint)=>BigInt(priceU)*BigInt(amount)/100n;
// StockMarketForm.totalExpense / totalIncom.
export const buyTotal=(priceU:number,amount:number|bigint)=>BigInt(priceU)*BigInt(amount)+commission(priceU,amount);
export const sellTotal=(priceU:number,amount:number|bigint)=>BigInt(priceU)*BigInt(amount)-commission(priceU,amount);
// calcBuyableStocks, the buy editor's MAX: 99% of the cash in whole units, capped by the float.
export function buyableUnits(c:Pick<StockCompany,'price'|'inMarket'>,cash:string|bigint):number {
 if(c.price===0)return 0;
 const n=BigInt(cash)*99n/BigInt(c.price)/100n;
 return n>BigInt(c.inMarket)?c.inMarket:Number(n);
}
// averageBoughtPriceU (commission included, truncated), assessedAmount, benefitPerUnit.
export const averageCost=(c:Pick<StockCompany,'owned'|'moneySpent'>)=>c.owned===0?0n:BigInt(c.moneySpent)/BigInt(c.owned);
export const assessed=(c:Pick<StockCompany,'price'|'owned'>)=>BigInt(c.price)*BigInt(c.owned);
export const benefitPerUnit=(c:Pick<StockCompany,'price'|'owned'|'moneySpent'>)=>
 c.owned===0?0n:BigInt(c.price)-averageCost(c)-commission(c.price,1);
// Holdings: book cost (moneySpent), market value (assessed) and gain.
export const gain=(c:Pick<StockCompany,'price'|'owned'|'moneySpent'>)=>assessed(c)-BigInt(c.moneySpent);
// StockData.currentPrice/averageBoughtPrice/benefitPerStock: per share, truncated toward zero.
export const perShare=(valueU:number|bigint)=>BigInt(valueU)/BigInt(unit);
// priceChange: today's close against the previous day's (per share). On the market's
// first day daily[1] is a pre-market slot holding the opening price (ECON-D040).
export const priceChange=(c:Pick<StockCompany,'today'|'daily'>)=>c.today.end-c.daily[1].end;
// dividend: dividendU / numUNIT, per share.
export const dividendPerShare=(c:Pick<StockCompany,'dividend'>)=>c.dividend/unit;
// dividendRatio: dividendU / currentPriceU.
export const dividendRatio=(c:Pick<StockCompany,'dividend'|'price'>)=>c.price===0?undefined:c.dividend/c.price;

// The units the editor accepts (digits only, a positive Int32).
export function parseUnits(text:string):number|undefined {
 if(!/^[0-9]{1,10}$/.test(text))return undefined;
 const v=Number(text);return v<=int32Max?v:undefined;
}

// ---- Published market ----
export const publishedMarket=(read:ReadState|undefined):StockMarket|undefined=>read?.mixed?.economy?.stocks??undefined;
const catalogCompanies=new Map(stockMarket.companies.map(c=>[c.id,c]));
const catalogTypes=new Map(stockMarket.businessTypes.map(t=>[t.id,t]));
export const catalogCompany=(id:string)=>catalogCompanies.get(id);
// Japanese shows the source name; ` ＮＮＴ`'s leading space (a normalized tab) is trimmed for display.
export const displayCompanyName=(c:CatalogCompany|undefined,id:string,locale:Locale)=>c?companyName(c,locale).trim():id;
export function companyLabel(id:string,locale:Locale):string {return displayCompanyName(catalogCompany(id),id,locale);}
export function businessLabel(id:string,locale:Locale):string {const t=catalogTypes.get(id);return t?businessTypeName(t,locale):id;}
// ---- Company lists (StocksListHelper.Sorter) ----
// The lists open in ID order, as ListViewItemSorter(0,false) leaves them. A heading sorts
// text ascending and numbers descending; the same heading again reverses it. The source
// casts each numeric difference to int, so rows whose values differ by less than one
// (yields, dividends) stay unsorted there; the values are compared directly here.
export type StockSortValue=string|number|bigint|undefined;
export interface StockSort {key:string;descending:boolean}
export const nextSort=(current:StockSort|undefined,key:string,numeric:boolean):StockSort=>
 current?.key===key?{key,descending:!current.descending}:{key,descending:numeric};
export function sortStocks(companies:readonly StockCompany[],value:((c:StockCompany)=>StockSortValue)|undefined,descending:boolean,locale:Locale):StockCompany[] {
 const byId=(a:StockCompany,b:StockCompany)=>a.id<b.id?-1:a.id>b.id?1:0;
 return [...companies].sort((a,b)=>{
  const x=value?.(a),y=value?.(b);
  if(x===undefined||y===undefined)return x===y?byId(a,b):x===undefined?1:-1;
  const order=typeof x==='string'&&typeof y==='string'?x.localeCompare(y,locale):x<y?-1:x>y?1:0;
  return (descending?-order:order)||byId(a,b);
 });
}
// NumberEditEx plus/minus: one step, kept between 0 and the editor's MAX.
export const unitSteps=[10_000,1_000,100,10,1] as const;
export const stepUnits=(text:string,step:number,max:number):number=>Math.max(0,Math.min((parseUnits(text)??0)+step,max));
export const holdings=(market:StockMarket|undefined)=>(market?.companies??[]).filter(c=>c.owned>0);

// ---- Chart (TimeVariedChart, StockData[scale, i]) ----
// Slot 0 shows the current period merged with today's candle; older slots are the
// rings. The market fills its rings with the opening price (ECON-D040), so pre-market
// periods draw flat; an all-zero slot is never market data and is not drawn.
export type ChartScale='daily'|'monthly';
export interface ChartCandle extends StockCandle {age:number}
export function chartCandles(c:StockCompany,scale:ChartScale):ChartCandle[] {
 const ring=scale==='daily'?c.daily:c.monthly;
 return ring.map((k,age)=>age===0?{start:k.start,high:Math.max(k.high,c.today.high),low:Math.min(k.low,c.today.low),end:c.today.end,age}:{...k,age})
  .filter(k=>k.start||k.high||k.low||k.end).reverse();
}
// A bounded value axis: the drawn range, padded, never empty, in three whole-number steps.
export function chartRange(candles:readonly StockCandle[]):{low:number;high:number} {
 if(!candles.length)return {low:0,high:3};
 let low=Math.min(...candles.map(k=>k.low)),high=Math.max(...candles.map(k=>k.high));
 const pad=Math.max(1,Math.ceil((high-low)*0.05));
 low=Math.max(0,low-pad);high=high+pad;
 return {low,high:low+Math.ceil((high-low)/3)*3};
}
// The calendar day or month a slot covers, counted back from the current minute.
export function slotDate(minute:string,scale:ChartScale,age:number):{year:number;month:number;day?:number} {
 const months=[31,28,31,30,31,30,31,31,30,31,30,31];
 const m=BigInt(minute),dayIndex=Number(m/day)-(scale==='daily'?age:0);
 const year=Math.floor(dayIndex/365)+1;let d=dayIndex%365,month=0;
 while(d>=months[month]){d-=months[month];month++;}
 if(scale==='daily')return {year,month:month+1,day:d+1};
 const total=(year-1)*12+month-age;
 return {year:Math.floor(total/12)+1,month:(total%12+12)%12+1};
}

// ---- Market news (ECON-D039) ----
const descriptions=new Map(stockMarket.events.flatMap(e=>e.descriptions.map(d=>[d.key,d.text] as const)));
const literal=(key:string,original:string,locale:Locale)=>stockMarketText(key,original,locale);
// Target.getTargetNames: names joined with と (and) or followed by など (and others).
export function newsNames(names:readonly StockNewsName[],locale:Locale):string {
 return names.map(n=>n.kind==='economy'?literal('literal/economy-name','経済',locale):n.kind==='business'?businessLabel(n.id!,locale):
  n.kind==='company'?companyLabel(n.id!,locale):n.kind==='and'?literal('literal/target-and','と',locale):literal('literal/target-others','など',locale)).join('');
}
// SingleAction.execute: the description with %target% replaced by the names. Each
// name is its own part, so the Stock market panel can link a company's name; the
// localized description keeps its %target% placeholder.
export interface NewsPart {text:string;company?:string}
export function newsParts(entry:StockNews,locale:Locale):NewsPart[][] {
 return entry.lines.map(l=>{
  const key=`${l.key}/description`,original=descriptions.get(key);
  if(original===undefined)return [];
  const names=l.names.map(n=>({text:newsNames([n],locale),company:n.kind==='company'?n.id!:undefined}));
  return stockMarketText(key,original,locale).split('%target%').flatMap((text,i)=>i?[...names,{text}]:[{text}]).filter(p=>p.text);
 });
}
export const newsLines=(entry:StockNews,locale:Locale):string[]=>newsParts(entry,locale).map(parts=>parts.map(p=>p.text).join(''));
export const newsCompanies=(entry:StockNews)=>[...new Set(entry.lines.flatMap(l=>l.names.filter(n=>n.kind==='company').map(n=>n.id!)))];
export const newsNewestFirst=(market:StockMarket|undefined)=>[...(market?.news??[])].reverse();

// OWNER-MARKET-NEWS-TICKER-2026-12-09: every fresh entry enters the news ticker (the
// Stock market panel also lists the news, newest first). An event that names a held company or
// the whole economy is also one non-blocking notice on every peer (ECON-D039). A world
// first seen (join, reload, reopen or a new epoch) is history, not news; later entries
// are reported once.
export interface FreshNews {entry:StockNews;notice:boolean}
export interface NewsTracker {observe(read:ReadState|undefined):readonly FreshNews[]}
export function createNewsTracker():NewsTracker {
 let epoch:string|undefined,seen=0n;
 return {observe(read){
  if(!read)return [];
  const market=publishedMarket(read),news=market?.news??[];
  const last=news.length?BigInt(news[news.length-1].sequence):0n;
  if(read.worldEpoch!==epoch){epoch=read.worldEpoch;seen=last;return [];}
  const fresh=news.filter(n=>BigInt(n.sequence)>seen);
  if(last>seen)seen=last;
  const held=new Set(holdings(market).map(c=>c.id));
  return fresh.map(entry=>({entry,notice:entry.lines.some(l=>l.names.some(x=>x.kind==='economy'||x.kind==='company'&&held.has(x.id!)))}));
 }};
}

// ---- Review ----
// A company quote commits to the unit price and the open status (ECON-D038). The
// browser marks a review stale on the same changes, before sending.
export function reviewChanged(read:ReadState|undefined,query:{expectedWorldEpoch:string;expectedMinute:string;expectedRevision:string;expectedContentVersion:string;id:string},price:number):boolean {
 if(!read||!currentQuote(read,query)||marketStatus(read.tick)!=='open')return true;
 const c=publishedMarket(read)?.companies.find(x=>x.id===query.id);
 return !c||c.price!==price;
}
// Time until the next opening, in whole hours and minutes.
export function untilOpening(minute:string,opening:string):{hours:number;minutes:number} {
 const span=BigInt(opening)-BigInt(minute);
 return {hours:Number(span/hour),minutes:Number(span%hour)};
}
// StocksListHelper.formatPriceChange (+n / 0 / -n) and formatRate ("P2").
export const formatChange=(change:number,locale:string)=>`${change>0?'+':''}${new Intl.NumberFormat(locale).format(change)}`;
export const formatYield=(rate:number|undefined,locale:string)=>rate===undefined||!Number.isFinite(rate)?'—':
 new Intl.NumberFormat(locale,{style:'percent',minimumFractionDigits:2,maximumFractionDigits:2}).format(rate);
// The lists show the dividend per share with "N2".
export const formatDividend=(value:number,locale:string)=>new Intl.NumberFormat(locale,{minimumFractionDigits:2,maximumFractionDigits:2}).format(value);
export const formatUnits=(units:number|bigint,locale:string)=>new Intl.NumberFormat(locale).format(units);
