// P8-10 subsidiary market window (ExAV MarketWindow). The server observes both
// source lists with their 評価額/収支/売上/経費 columns (binary64 Math.Log values,
// never recomputed here); this module owns only presentation: the 自社/他社
// mode, the live refresh key, the per-company status the inspector shows, and
// whether a reviewed quote still describes the company.
import type {AccountReportQuery,EconomyPreview,SubsidiaryMarketReport,SubsidiaryQuote} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';

// Source toolbar order: 自社 (tbModeSell, pushed when the window opens), 他社 (tbModeBuy).
export const marketModes=['sell','buy'] as const;
export type MarketMode=typeof marketModes[number];
export const initialMarketMode:MarketMode='sell';

export function marketQuery(read:ReadState):AccountReportQuery {
 return {expectedWorldEpoch:read.worldEpoch,expectedRevision:read.revision,expectedMinute:read.tick,latest:true};
}

// Completed P7 owners carrying a subsidiary (construction sites have none).
type LiveStructure=NonNullable<NonNullable<ReadState['mixed']>['city']>['structures'][number];
function companies(read:ReadState):readonly LiveStructure[] {
 return read.mixed?.city?.structures.filter(s=>s.subsidiary&&!s.construction.length)??[];
}
const isHalf=(s:{halves:readonly unknown[]})=>s.halves.length>0;

// SubsidiaryCompany.isOwned (ECON-D008): fixed and variable owners keep it in
// `owned`; half owners are always entity-owned and keep subsidiary ownership in
// the market's ownedHalves.
export interface CompanyStatus {owned:boolean;listed:boolean;marketPrice:string}
export function companyStatus(read:ReadState|undefined,id:string):CompanyStatus|undefined {
 const s=read?.mixed?.city?.structures.find(c=>c.id===id);
 if(!read||!s?.subsidiary||s.construction.length)return undefined;
 const market=read.mixed?.economy?.subsidiaries;
 return {owned:isHalf(s)?!!market?.ownedHalves.includes(id):s.owned,listed:!!market?.listed.some(l=>l.structureId===id),
  marketPrice:s.subsidiary.marketPrice};
}

// A row changes only when a company is repriced (price and land value), listed,
// delisted, bought, sold, completed or removed. A new key refreshes the lists;
// a clock tick alone does not.
export function subsidiaryMarketKey(read:ReadState|undefined):string|undefined {
 if(!read?.mixed)return undefined;
 const market=read.mixed.economy?.subsidiaries;
 return JSON.stringify([read.worldEpoch,market?.listed??[],market?.ownedHalves??[],
  companies(read).map(s=>[s.id,s.owned,s.subsidiary!.marketPrice,s.subsidiary!.totalLandValue])]);
}

// The observation already reflects the read: the same rows, in the same order,
// with the same ownership, listing and price.
export function currentMarket(report:SubsidiaryMarketReport|undefined,read:ReadState|undefined):report is SubsidiaryMarketReport {
 if(!report||!read||report.query.expectedWorldEpoch!==read.worldEpoch)return false;
 const listed=read.mixed?.economy?.subsidiaries.listed??[];
 const buy=[...listed].reverse().map(l=>l.structureId);
 const sell=companies(read).filter(s=>companyStatus(read,s.id)!.owned).map(s=>s.id);
 const same=(rows:readonly SubsidiaryQuote[],ids:readonly string[])=>rows.length===ids.length&&rows.every((r,i)=>{
  const status=companyStatus(read,r.structureId);
  return r.structureId===ids[i]&&!!status&&status.owned===r.owned&&status.listed===r.listed&&status.marketPrice===r.marketPrice;
 });
 return same(report.sell,sell)&&same(report.buy,buy);
}

// The player can leave a review open across clock ticks. Changes to the
// property or the world still invalidate it immediately.
export function reviewedCompanyChanged(read:ReadState|undefined,preview:EconomyPreview):boolean {
 if(!read||read.worldEpoch!==preview.query.expectedWorldEpoch||read.contentVersion!==preview.query.expectedContentVersion)return true;
 const q=preview.subsidiary;
 const status=q&&companyStatus(read,q.structureId);
 return !q||!status||status.owned!==q.owned||status.listed!==q.listed||status.marketPrice!==q.marketPrice;
}
// A new server quote may have a later minute and revision. Only submit it
// when the entire offer, including the listing and operating figures, matches.
export function samePropertyOffer(review:EconomyPreview,fresh:EconomyPreview):boolean {
 const a=review.subsidiary,b=fresh.subsidiary;
 return !!a&&!!b&&review.amount===fresh.amount&&a.structureId===b.structureId&&
  a.owned===b.owned&&a.listed===b.listed&&a.listedMinute===b.listedMinute&&
  a.marketPrice===b.marketPrice&&a.profit===b.profit&&a.sales===b.sales&&a.cost===b.cost;
}
// The source window offers 購入 only in 他社 (an unowned listed company) and 売却
// only in 自社 (an owned one).
export function tradeAllowed(preview:EconomyPreview,mode:MarketMode):boolean {
 const q=preview.subsidiary;
 return !!q&&preview.reason===null&&(mode==='buy'?q.listed&&!q.owned:q.owned);
}
