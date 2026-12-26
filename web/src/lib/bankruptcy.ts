// P8-08 bankruptcy settings and notification (ExAV ConfigDialog 破産 tab and
// AccountManager.transact). The increment is a shared world rule that only the
// Owner changes (ECON-D006). ExAV's show-message flag is not ported (owner direction
// 8 December): every rescue is announced and enters the news ticker. Each rescue receipt in the live projection becomes one notification naming its
// rescue count, where the source showed one modal message per loop iteration.
import type {AccountRescue} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {accountGenreLabels,formatMoney,type AccountGenreId} from './account-report.ts';
import {offeredBankruptcyIncrements} from './mixed-state.ts';
import type {Messages} from './localization.ts';

export {offeredBankruptcyIncrements};
export type BankruptcyIncrement=typeof offeredBankruptcyIncrements[number];
// GlobalOptions default: 10,000,000,000.
export const defaultBankruptcyIncrement:BankruptcyIncrement='10000000000';
export const isOfferedIncrement=(value:string|undefined):value is BankruptcyIncrement=>
 offeredBankruptcyIncrements.includes(value as BankruptcyIncrement);

// Worlds with company accounts. A terrain world has the default accounts until a
// railway command (or this setting) makes it a railway world.
export const bankruptcyAvailable=(read:ReadState|undefined)=>!!read&&['terrain-state-1','mixed-railway-1'].includes(read.ruleset??'');
export function currentBankruptcyIncrement(read:ReadState|undefined):string {
 const m=read?.mixed;
 return m?.bankruptcyIncrement??m?.accounts?.bankruptcyIncrement??defaultBankruptcyIncrement;
}

// Hard bankruptcy (owner request, 26 December 2026; not ExAV): instead of adding funds, the
// game ends when they run out. The server keeps funds at zero from then on, so the two
// together mean that the world is over, also after a reload or a load of such a save.
export const hardBankruptcy=(read:ReadState|undefined):boolean=>!!(read?.mixed?.hardBankruptcy??read?.mixed?.accounts?.hardBankruptcy);
export const isGameOver=(read:ReadState|undefined):boolean=>hardBankruptcy(read)&&read!.cash==='0';

// Receipts already present when this browser first sees a world (join, reload or
// a new epoch) are history, not news, and are never announced. Later reads
// announce each receipt with a higher sequence once, oldest first, including ones
// a resynchronizing snapshot still lists after a reconnect.
export interface RescueTracker {observe(read:ReadState|undefined):readonly AccountRescue[]}
export function createRescueTracker():RescueTracker {
 let epoch:string|undefined,seen=0n;
 return {observe(read){
  const rescues=read?.mixed?.rescues;
  if(!read||!rescues)return [];
  const newest=rescues.reduce((m,r)=>BigInt(r.sequence)>m?BigInt(r.sequence):m,0n);
  if(read.worldEpoch!==epoch){epoch=read.worldEpoch;seen=newest;return [];}
  const fresh=rescues.filter(r=>BigInt(r.sequence)>seen);
  if(newest>seen)seen=newest;
  return fresh as readonly AccountRescue[];
 }};
}

export interface RescueNotice {id:string;sequence:string;text:string}
export function rescueNoticeText(r:AccountRescue,text:Messages,locale:string):string {
 const count=new Intl.NumberFormat(locale).format(BigInt(r.topUps));
 return text.bankruptcyNotice.replace('{genre}',text[accountGenreLabels[r.genre as AccountGenreId]]??r.genre)
  .replace('{count}',count).replace('{increment}',formatMoney(r.increment,locale))
  .replace('{total}',formatMoney(BigInt(r.topUps)*BigInt(r.increment),locale)).replace('{cash}',formatMoney(r.cashAfter,locale));
}
