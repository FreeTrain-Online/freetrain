// P8-06 sales report (ExAV AccountSummaryWindow + GenreSelectorDialog) and
// P8-07 daily/monthly histories (HistoryViewDays/HistoryViewMonths).
// The server observes HistoryAt(now); this module owns only presentation:
// the per-window genre display lists (ECON-D004), period/mode selection and balance.
import type {AccountGenreReport,AccountGenreWindows,AccountHistoryReport,AccountPeriods,AccountReport,AccountReportQuery} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import type {Messages} from './localization.ts';

// Closed bundled set in registration order (ECON-D002), keyed by exact source id.
export const accountGenres=['{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}','{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}',
 '{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}','{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}','{2669F15B-66F2-4c77-8A48-1A20783EB9F5}'] as const;
export type AccountGenreId=typeof accountGenres[number];
export const accountGenreLabels:Record<AccountGenreId,keyof Messages>={
 '{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}':'accountGenreRail','{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}':'accountGenreRoad',
 '{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}':'accountGenreSubsidiaries','{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}':'accountGenreOthers',
 '{2669F15B-66F2-4c77-8A48-1A20783EB9F5}':'accountGenreSoccerTeam'};
// Source tab order: 今日, 昨日, 今月, 昨月, 今年, 昨年.
export const accountPeriods=['today','yesterday','thisMonth','lastMonth','thisYear','lastYear'] as const satisfies readonly (keyof AccountPeriods)[];
export type AccountPeriod=typeof accountPeriods[number];
// Options.genres: the source getter falls back to Rail/Road/Subsidiaries.
export const defaultAccountDisplay:readonly AccountGenreId[]=accountGenres.slice(0,3);
const isGenre=(id:unknown):id is AccountGenreId=>accountGenres.includes(id as AccountGenreId);

// ECON-D004: a missing list gives the default; an unknown id gives the default
// instead of the source's null row; an empty list is kept, as in the source.
export function resolveAccountDisplay(stored:unknown):AccountGenreId[] {
 if(!Array.isArray(stored)||!stored.every(isGenre)||new Set(stored).size!==stored.length)return [...defaultAccountDisplay];
 return [...stored];
}
// The sales report and its two history windows. Each source window keeps its
// own persistent Options (genres, font), so each view has its own list.
export const accountViews=['summary','days','months'] as const;
export type AccountView=typeof accountViews[number];
// Per-browser, per-window local preference (never world state or authority).
export const accountDisplayKeys:Record<AccountView,string>={summary:'freetrain-online.accounts.summary.v1',
 days:'freetrain-online.accounts.days.v1',months:'freetrain-online.accounts.months.v1'};
export const accountDisplayKey=accountDisplayKeys.summary;
export function loadAccountDisplay(storage:Pick<Storage,'getItem'>|undefined=globalThis.localStorage,view:AccountView='summary'):AccountGenreId[] {
 try{const saved=JSON.parse(storage?.getItem(accountDisplayKeys[view])??'null');return resolveAccountDisplay(saved?.version===1?saved.genres:undefined);}
 catch{return [...defaultAccountDisplay];}
}
export function saveAccountDisplay(genres:readonly AccountGenreId[],storage:Pick<Storage,'setItem'>|undefined=globalThis.localStorage,view:AccountView='summary'):boolean {
 try{storage?.setItem(accountDisplayKeys[view],JSON.stringify({version:1,genres:resolveAccountDisplay(genres)}));return !!storage;}catch{return false;}
}

export interface AccountRow {genre:AccountGenreId;sales:bigint;expenditures:bigint;balance:bigint}
// Source GenreListItem.onUpdate: sales, expenditures and balance = sales -
// expenditures (possibly negative) for the selected period (ECON-D003).
export function accountRows(report:AccountReport,display:readonly AccountGenreId[],period:AccountPeriod):AccountRow[] {
 const byId=new Map<string,AccountGenreReport>(report.genres.map(g=>[g.genre,g]));
 return display.flatMap(genre=>{
  const g=byId.get(genre);if(!g)return [];
  const sales=BigInt(g.sales[period]),expenditures=BigInt(g.expenditures[period]);
  return [{genre,sales,expenditures,balance:sales-expenditures}];
 });
}

export function accountReportQuery(read:ReadState):AccountReportQuery {
 return {expectedWorldEpoch:read.worldEpoch,expectedRevision:read.revision,expectedMinute:read.tick,latest:true};
}
// Totals change only on a booking (journal cursor), at midnight (lazy
// rollover) or, for debts, when the bank total moves. A new key refreshes.
export function accountReportKey(read:ReadState|undefined):string|undefined {
 const m=read?.mixed;
 if(!read||!m||m.journalCursor===undefined)return undefined;
 return JSON.stringify([read.worldEpoch,m.journalCursor,(BigInt(read.tick)/1440n).toString(),m.economy?.bank.totalDebt??'0']);
}
// A report is current when it already reflects the read's bookings and day.
export function currentAccountReport(report:AccountReport|undefined,read:ReadState|undefined):report is AccountReport {
 const m=read?.mixed;
 return !!report&&!!read&&!!m&&report.query.expectedWorldEpoch===read.worldEpoch&&m.journalCursor!==undefined&&
  report.journalCursor===m.journalCursor&&BigInt(report.observedMinute)/1440n===BigInt(read.tick)/1440n&&
  report.debts===(m.economy?.bank.totalDebt??'0');
}

// P8-07: HistoryViewDays shows dayAgo[0..30] (1-31 days ago) and
// HistoryViewMonths monthAgo[0..11] (1-12 months ago); the radio buttons pick
// sales, expenditures or balance = sales - expenditures (ECON-D003), Sales first.
export type AccountHistoryWindow=Exclude<AccountView,'summary'>;
export const accountHistoryLengths={days:31,months:12} as const satisfies Record<AccountHistoryWindow,number>;
export const accountHistoryModes=['sales','expenditures','balance'] as const;
export type AccountHistoryMode=typeof accountHistoryModes[number];
export interface AccountHistoryRow {genre:AccountGenreId;values:bigint[]}
export function accountHistoryRows(history:AccountHistoryReport,display:readonly AccountGenreId[],window:AccountHistoryWindow,mode:AccountHistoryMode):AccountHistoryRow[] {
 const byId=new Map<string,AccountGenreWindows>(history.genres.map(g=>[g.genre,g]));
 const field=window==='days'?'daysAgo':'monthsAgo';
 return display.flatMap(genre=>{
  const g=byId.get(genre);if(!g)return [];
  const sales=g.sales[field].map(v=>BigInt(v)),expenditures=g.expenditures[field].map(v=>BigInt(v));
  return [{genre,values:mode==='sales'?sales:mode==='expenditures'?expenditures:sales.map((v,i)=>v-expenditures[i])}];
 });
}
// Same refresh key as the report: windows move only on a booking or at midnight.
export function currentAccountHistory(history:AccountHistoryReport|undefined,read:ReadState|undefined):history is AccountHistoryReport {
 const m=read?.mixed;
 return !!history&&!!read&&!!m&&history.query.expectedWorldEpoch===read.worldEpoch&&m.journalCursor!==undefined&&
  history.journalCursor===m.journalCursor&&BigInt(history.observedMinute)/1440n===BigInt(read.tick)/1440n;
}

// Money keeps the raw signed amount (ECON-D032); only grouping is localized.
export function formatMoney(value:bigint|string,locale:string):string {
 const n=BigInt(value);
 return `${n<0n?'-':''}¥${new Intl.NumberFormat(locale).format(n<0n?-n:n)}`;
}

// GenreSelectorDialog (SubListSelector): every genre stays available in
// registration order and Add is refused for one already selected; the
// selected list keeps its order. Moves never duplicate or invent an identity.
export function addAccountGenre(selected:readonly AccountGenreId[],genre:AccountGenreId):AccountGenreId[] {
 return selected.includes(genre)||!isGenre(genre)?[...selected]:[...selected,genre];
}
export function removeAccountGenre(selected:readonly AccountGenreId[],genre:AccountGenreId):AccountGenreId[] {
 return selected.filter(g=>g!==genre);
}
export function moveAccountGenre(selected:readonly AccountGenreId[],genre:AccountGenreId,offset:-1|1):AccountGenreId[] {
 const i=selected.indexOf(genre),j=i+offset;
 if(i<0||j<0||j>=selected.length)return [...selected];
 const next=[...selected];[next[i],next[j]]=[next[j],next[i]];return next;
}
