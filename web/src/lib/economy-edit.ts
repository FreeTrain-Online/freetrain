import type {EconomyQuery} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {currentQuote} from './quote-validity.ts';

type Subject=EconomyQuery['subject'];
// Whether the subject exists in the joined economy (P8-05 inspection fence).
function present(read:ReadState,subject:Subject,id:string):boolean {
 // P8-09: every city world has the subsidiary market; before its first listing
 // or trade the world carries no economy state (the empty economy).
 if(subject==='subsidiary')return !!read.mixed?.city?.structures.some(s=>s.id===id&&s.subsidiary&&!s.construction.length);
 // P8-11: every mixed world has the single bank (id 1), empty until first used.
 if(subject==='bank')return !!read.mixed&&id==='1';
 const e=read.mixed?.economy;if(!e)return false;
 switch(subject){
  case 'loan':return e.bank.loans.some(l=>l.id===id);
  case 'deposit':return e.bank.deposits.some(d=>d.id===id);
  case 'company':return !!e.stocks?.companies.some(c=>c.id===id);
  case 'stadium':return e.stadiums.some(s=>s.ownerId===id);
 }
}
export function economyQuery(read:ReadState,subject:Subject,id:string):EconomyQuery|undefined {
 if(!present(read,subject,id))return;
 return {expectedWorldEpoch:read.worldEpoch,expectedRevision:read.revision,expectedMinute:read.tick,
  expectedContentVersion:read.contentVersion,subject,id};
}
export function currentEconomyDraft(read:ReadState,query:EconomyQuery):boolean {
 return currentQuote(read,query)&&present(read,query.subject,query.id);
}
