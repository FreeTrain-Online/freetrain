import type { SnapshotRead as Snapshot } from './live-mixed-state.ts';
import type {Economy,MixedAction} from '../generated/contracts.ts';
import {entitiesById} from './entity-index.ts';
import {sameExcept} from './immutable-sharing.ts';
import {maximumGameMinute} from './game-time.ts';
import {stadiumDefinition} from './city-state.ts';

// P8-05 economy component. The schema already bounds shapes and ranges; this
// checks what the schema cannot: canonical order, owner references, the exact
// callback handler/interval/due of every family member and the source phases.
const day=1440n,stockInterval=360n,decayInterval=30n*day,warningLead=30n*day,recordEffective=28n*day;
const ascending=(ids:string[])=>ids.every((id,i)=>i===0||BigInt(ids[i-1])<BigInt(id));
export function economyTimers(e:Economy|undefined):MixedAction[] {
 if(!e)return [];
 return [
  ...e.bank.loans.flatMap(l=>[l.dueCallback,l.warningCallback]),
  ...e.bank.deposits.map(d=>d.dueCallback),
  ...(e.stocks?[e.stocks.majorCallback,e.stocks.minorCallback]:[]),
  ...e.stadiums.flatMap(s=>[...s.games.flatMap(g=>[g.playCallback,g.timeoutCallback,g.returnStartCallback,g.returnEndCallback]),s.decayCallback,s.newYearCallback]),
 ].filter((a):a is MixedAction=>!!a);
}
function callback(a:MixedAction|null,handler:string,due:bigint|undefined,interval=0n):boolean {
 return !!a&&a.handlerId===handler&&BigInt(a.interval)===interval&&(due===undefined||BigInt(a.dueMinute)===due)&&
  (interval!==0n||a.registration===a.order)&&BigInt(a.registration)<=BigInt(a.order)&&BigInt(a.dueMinute)>0n&&BigInt(a.dueMinute)<=maximumGameMinute;
}
/** Proves an unchanged economy valid when only city structures changed: it reads the
 * listed, half-owned and stadium structures alone. False means unproven. */
export function certifyEconomy(previous:Snapshot,read:Snapshot):boolean {
 const e=read.mixed!.economy,old=previous.mixed!.city?.structures??[],rows=read.mixed!.city?.structures??[];
 if(!e||e!==previous.mixed!.economy||old.length!==rows.length)return false;
 const used=new Set([...e.subsidiaries.listed.map(l=>l.structureId),...e.subsidiaries.ownedHalves,...e.stadiums.map(s=>s.ownerId)]);
 return rows.every((s,i)=>{const o=old[i];
  return s===o||s.id===o.id&&(!used.has(s.id)||s.owned===o.owned&&!s.construction.length===!o.construction.length&&
   !s.subsidiary===!o.subsidiary&&s.halves.length===o.halves.length&&sameExcept(s.definition,o.definition));});
}
export function validEconomy(read:Snapshot):boolean {
 const e=read.mixed?.economy;if(!e)return true;
 const city=read.mixed!.city,structures=new Map((city?.structures??[]).map(s=>[s.id,s]));
 // Subsidiary market: completed companies only; listed ones are unowned.
 const listed=e.subsidiaries.listed,halves=e.subsidiaries.ownedHalves,listedIds=new Set(listed.map(l=>l.structureId));
 if(listedIds.size!==listed.length||!ascending(halves)||halves.some(id=>listedIds.has(id))||
  listed.some((l,i)=>i>0&&(BigInt(listed[i-1].listedMinute)>BigInt(l.listedMinute)||listed[i-1].listedMinute===l.listedMinute&&BigInt(listed[i-1].structureId)>=BigInt(l.structureId))))return false;
 const company=(id:string)=>{const s=structures.get(id);return s&&!s.construction.length&&s.subsidiary?s:undefined;};
 for(const l of listed){const s=company(l.structureId);if(!s||(s.halves.length?halves.includes(s.id):s.owned)||BigInt(l.listedMinute)>BigInt(read.tick))return false;}
 if(halves.some(id=>!company(id)?.halves.length))return false;
 // Bank: creation-order ids below the allocator, each with its exact due one-shot.
 const b=e.bank,ids=[...b.loans.map(l=>l.id),...b.deposits.map(d=>d.id)];
 if(new Set(ids).size!==ids.length||ids.some(id=>BigInt(id)>=BigInt(b.nextAssetId))||!ascending(b.loans.map(l=>l.id))||!ascending(b.deposits.map(d=>d.id)))return false;
 for(const l of b.loans){const due=BigInt(l.dueMinute);
  // ECON-D036 (P8-11): a closed instrument leaves with its callbacks; none is retained.
  if(l.closed||due<=BigInt(l.startMinute)||!callback(l.dueCallback,`economy/bank/loan/${l.id}/due`,due)||
   l.warningCallback&&!callback(l.warningCallback,`economy/bank/loan/${l.id}/warning`,due-warningLead))return false;}
 for(const d of b.deposits){const due=BigInt(d.dueMinute);
  if(d.closed||due<=BigInt(d.startMinute)||!callback(d.dueCallback,`economy/bank/deposit/${d.id}/due`,due))return false;}
 // Stock market: declaration order, six-hourly phases, consistent share counts and candles.
 const k=e.stocks;
 if(k){
  if(new Set(k.businesses.map(x=>x.id)).size!==k.businesses.length||new Set(k.companies.map(x=>x.id)).size!==k.companies.length||
   !callback(k.majorCallback,'economy/stocks/major',undefined,stockInterval)||BigInt(k.majorCallback.dueMinute)%stockInterval!==60n||
   !callback(k.minorCallback,'economy/stocks/minor',undefined,stockInterval)||BigInt(k.minorCallback.dueMinute)%stockInterval!==240n)return false;
  for(const c of k.companies){
   if(c.owned+c.inMarket>c.total||c.owned===0&&c.moneySpent!=='0')return false;
   for(const v of [c.today,...c.daily,...c.monthly])if(v.low>v.high||v.start<v.low||v.start>v.high||v.end<v.low||v.end>v.high)return false;
  }
  // P8-16 market news (ECON-D039): sequence order, past minutes, the world's names.
  const businesses=new Set(k.businesses.map(x=>x.id)),companies=new Set(k.companies.map(x=>x.id));
  for(let i=0;i<k.news.length;i++){
   const n=k.news[i],p=k.news[i-1];
   if(p&&(BigInt(p.sequence)>=BigInt(n.sequence)||BigInt(p.minute)>BigInt(n.minute))||BigInt(n.sequence)<1n||BigInt(n.minute)>BigInt(read.tick))return false;
   for(const name of n.lines.flatMap(l=>l.names))
    if(name.kind==='business'?!businesses.has(name.id!):name.kind==='company'?!companies.has(name.id!):name.id!==null)return false;
  }
 }
 // Stadiums: protected hosts outside the market, games in id order with
 // callbacks that match their play state (ECON-D034: fixtures are derived).
 const entities=entitiesById(read.entities!);
 if(!ascending(e.stadiums.map(s=>s.ownerId)))return false;
 for(const s of e.stadiums){
  const host=entities.get(s.ownerId),root=`economy/stadium/${s.ownerId}`;
  // P8-17: the host is its own completed city stadium with that capacity.
  const structure=read.mixed?.city?.structures.find(o=>o.id===s.ownerId),definition=structure&&stadiumDefinition(structure.definition);
  if(!structure||structure.construction.length||!definition||definition.capacity!==s.capacity)return false;
  if(!host||!host.owned||host.silentlyReclaimable||listedIds.has(s.ownerId)||halves.includes(s.ownerId)||
   BigInt(s.wins)+BigInt(s.draws)>BigInt(s.matches)||!ascending(s.games.map(g=>g.id))||s.games.some(g=>BigInt(g.id)>=BigInt(s.nextGameId))||
   !callback(s.decayCallback,`${root}/decay`,undefined,decayInterval)||!callback(s.newYearCallback,`${root}/new-year`,undefined))return false;
  const games=new Map(s.games.map(g=>[g.id,g])),past=new Set(s.past);
  if(past.size!==s.past.length||s.past.some(id=>!games.get(id)?.result)||
   s.past.some((id,i)=>i>0&&BigInt(games.get(s.past[i-1])!.dateMinute)>BigInt(games.get(id)!.dateMinute)))return false;
  for(const g of s.games){const date=BigInt(g.dateMinute),at=`${root}/game/${g.id}`;
   if(!g.result){if(!callback(g.playCallback,`${at}/play`,date)||g.timeoutCallback||g.returnStartCallback||g.returnEndCallback)return false;continue;}
   if(g.playCallback||past.has(g.id)!==!!g.timeoutCallback||!past.has(g.id)&&!g.returnEndCallback||
    g.timeoutCallback&&!callback(g.timeoutCallback,`${at}/timeout`,date+recordEffective)||
    g.returnStartCallback&&(!g.returnEndCallback||!callback(g.returnStartCallback,`${at}/return-start`,date+60n))||
    g.returnEndCallback&&!callback(g.returnEndCallback,`${at}/return-end`,date+180n)||
    g.result.returningAudience!==(!g.returnStartCallback&&g.returnEndCallback?Math.trunc(g.result.audience/3):10)||
    g.result.audience>Math.max(10000,s.capacity))return false;
  }
 }
 const timers=economyTimers(e);
 return new Set(timers.map(t=>t.handlerId)).size===timers.length;
}
