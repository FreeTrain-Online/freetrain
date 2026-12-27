// P8-06 sales report (ExAV AccountSummaryWindow) and
// P8-07 daily/monthly histories (HistoryViewDays/HistoryViewMonths).
// The server observes HistoryAt(now); this module owns only presentation:
// period/mode selection and balance. Every genre is always shown (owner direction
// 27 December 2026), so ExAV's GenreSelectorDialog and Options.genres are not ported.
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
export interface AccountRow {genre:AccountGenreId;sales:bigint;expenditures:bigint;balance:bigint}
// Source GenreListItem.onUpdate: sales, expenditures and balance = sales -
// expenditures (possibly negative) for the selected period (ECON-D003).
export function accountRows(report:AccountReport,period:AccountPeriod):AccountRow[] {
 const byId=new Map<string,AccountGenreReport>(report.genres.map(g=>[g.genre,g]));
 return accountGenres.flatMap(genre=>{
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
export type AccountHistoryWindow='days'|'months';
export const accountHistoryLengths={days:31,months:12} as const satisfies Record<AccountHistoryWindow,number>;
export const accountHistoryModes=['sales','expenditures','balance'] as const;
export type AccountHistoryMode=typeof accountHistoryModes[number];
export interface AccountHistoryRow {genre:AccountGenreId;values:bigint[]}
export function accountHistoryRows(history:AccountHistoryReport,window:AccountHistoryWindow,mode:AccountHistoryMode):AccountHistoryRow[] {
 const byId=new Map<string,AccountGenreWindows>(history.genres.map(g=>[g.genre,g]));
 const field=window==='days'?'daysAgo':'monthsAgo';
 return accountGenres.flatMap(genre=>{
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
