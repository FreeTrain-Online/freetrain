// P8-21 computed balance sheet, a port adaptation of ExAV BalanceSheetForm, whose
// balanceSheet.html shows literal sample values. The server values every line
// (BalanceSheet.Compute; ECON-D007 with ECON-D041 bank totals and ECON-D042 trains);
// this module owns only presentation: the row order, the refresh key, and whether an
// observation still describes the read.
import type {AccountReportQuery,BalanceSheet,BalanceSheetLine} from '../generated/contracts.ts';
import type {Messages} from './localization.ts';
import type {ReadState} from './session-client.ts';

export function balanceSheetQuery(read:ReadState):AccountReportQuery {
 return {expectedWorldEpoch:read.worldEpoch,expectedRevision:read.revision,expectedMinute:read.tick,latest:true};
}

// The sample page's two boxes: 資産評価 (Asset Value, 資金 first) and 負債 (Liabilities).
export const assetLines=['deposits','securities','subsidiaries','land','trains'] as const;
export type AssetLine=typeof assetLines[number];
export const assetLabels:Record<AssetLine,keyof Messages>={deposits:'balanceDeposits',securities:'balanceSecurities',
 subsidiaries:'balanceSubsidiaries',land:'balanceLand',trains:'balanceTrains'};
export interface BalanceRow {line:AssetLine|'cash'|'loans';amount:bigint;count?:number}
export function assetRows(sheet:BalanceSheet):BalanceRow[] {
 const row=(line:AssetLine,l:BalanceSheetLine):BalanceRow=>({line,amount:BigInt(l.amount),count:l.count});
 return [{line:'cash',amount:BigInt(sheet.cash)},...assetLines.map(k=>row(k,sheet[k]))];
}
export function liabilityRows(sheet:BalanceSheet):BalanceRow[] {
 return [{line:'loans',amount:BigInt(sheet.loans.amount),count:sheet.loans.count}];
}

const year=525_600n,hour=60n;
// What the sheet reads changes on a booking (cash, and every trade of a land parcel,
// subsidiary, stock or train), a bank total, a held company's price, an owned
// company's repricing, the land parcels, the city settings and heat timer, or a
// train's whole years since purchase. Heat also takes station deposits within the
// hour, so the game hour is part of the key; a minute alone never refreshes.
export function balanceSheetKey(read:ReadState|undefined):string|undefined {
 const m=read?.mixed;
 if(!read||!m||m.journalCursor===undefined)return undefined;
 const tick=BigInt(read.tick),economy=m.economy;
 const city=m.city;
 return JSON.stringify([read.worldEpoch,m.journalCursor,(tick/hour).toString(),
  economy?.bank.totalDebt??'0',economy?.bank.totalDeposit??'0',economy?.bank.loans.length??0,economy?.bank.deposits.length??0,
  economy?.stocks?.companies.filter(c=>c.owned>0).map(c=>[c.id,c.price,c.owned])??[],
  economy?.subsidiaries.ownedHalves??[],
  city?.structures.filter(s=>s.subsidiary).map(s=>[s.id,s.owned,s.subsidiary!.marketPrice,s.construction.length])??[],
  city?.properties.map(p=>p.id)??[],city?.settings??null,city?.heatCallback?.dueMinute??null,
  m.fleet?.trains.map(t=>[t.id,t.cars.length,t.purchaseMinute,t.purchaseMinute===null?null:((tick-BigInt(t.purchaseMinute))/year).toString()])??[]]);
}
