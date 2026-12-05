import assert from 'node:assert/strict';
import Ajv from 'ajv';
import schema from '../../prototype/protocol/save-v13.schema.json' with {type:'json'};
import save from './fixtures/economy-v13.json' with {type:'json'};
import {parseMessageValue,immutable,applyDelta,parseEconomyPreview} from '../src/lib/protocol.ts';
import {economyQuery,currentEconomyDraft} from '../src/lib/economy-edit.ts';
import {economyTimers} from '../src/lib/economy-state.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import type {Snapshot,Delta,EconomyPreview} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-05 fixtures are written by EconomyPersistenceTests (FREETRAIN_ECONOMY_OUTPUT):
// the live snapshot one minute before the first game, the game-day delta and the
// resulting snapshot, from the same deterministic production world.
const read=async(name:string)=>JSON.parse(await Deno.readTextFile(new URL('./fixtures/economy-v13.json'+name,import.meta.url)));
// The remote client applies deltas to the normalized, frozen live projection.
const live=(value:unknown)=>immutable(snapshotRead(parseMessageValue(value) as Snapshot) as Snapshot);
const before=async()=>live(await read('.before.json'));

Deno.test('Save13 economy validates against the save schema and Save12 does not',()=>{
 const validate=new Ajv({strict:true,validateFormats:false}).compile(schema);
 assert(validate(save),JSON.stringify(validate.errors));
 assert.equal(validate({...save,saveVersion:12}),false);
 const extra=structuredClone(save) as typeof save&{mixed:{economy:{bank:Record<string,unknown>}}};
 extra.mixed.economy.bank.extra=1;assert.equal(validate(extra),false);
 const noQueue=structuredClone(save) as Record<string,any>;delete noQueue.mixed.queue;delete noQueue.mixed.fleet;delete noQueue.mixed.stationGraph;delete noQueue.mixed.city;
 assert.equal(validate(noQueue),false);
});

Deno.test('a game-day delta patches stadium rows and stocks onto the exact predecessor only',async()=>{
 const base=await before(),delta=parseMessageValue(await read('.delta.json')) as Delta;
 const after=live(await read('.snapshot.json'));
 assert(delta.mixedPatch!.economy!.changes!.stadiums!.upsert!.length===1);
 assert.equal(delta.mixedPatch!.economy!.changes!.bank,undefined);
 const next=applyDelta(base,delta);assert(next);
 assert.deepEqual(JSON.parse(JSON.stringify(next)),after);
 assert.equal(applyDelta(next,delta),undefined);
 const e=next.mixed!.economy!;
 assert.equal(e.stadiums[0].matches,1);assert(e.stadiums[0].games.some(g=>g.result&&g.returnStartCallback));
 // The unchanged bank and subsidiary market are shared with the predecessor.
 assert.equal(e.bank,base.mixed!.economy!.bank);
 // Replacement is reserved for attach/clear; unknown rows are refused.
 const replace=structuredClone(delta);replace.mixedPatch!.economy={replace:{value:base.mixed!.economy!}};
 assert.equal(applyDelta(base,replace),undefined);
 const unknown=structuredClone(delta);unknown.mixedPatch!.economy!.changes!.stadiums={remove:['99']};
 assert.equal(applyDelta(base,unknown),undefined);
 // A patch that drops a queued economy callback leaves the queue inconsistent.
 const dropped=structuredClone(delta);dropped.mixedPatch!.economy!.changes!.stadiums!.upsert![0].decayCallback.dueMinute='1';
 assert.equal(applyDelta(base,dropped),undefined);
});

Deno.test('economy snapshots reject forged references, handlers, order and queue membership',async()=>{
 const good=await read('.before.json');assert(parseMessageValue(structuredClone(good)));
 const live=snapshotRead(parseMessageValue(structuredClone(good)) as Snapshot).mixed!;
 assert.equal(economyTimers(live.economy).length,live.queue!.pending.filter(a=>a.handlerId.startsWith('economy/')).length);
 for(const [name,mutate] of [
  ['owned listing',(e:any)=>{e.subsidiaries.listed[0].structureId='1';}],
  ['listing order',(e:any)=>{e.subsidiaries.listed.reverse();}],
  ['half owner',(e:any)=>{e.subsidiaries.ownedHalves=['3'];}],
  ['loan handler',(e:any)=>{e.bank.loans[0].dueCallback.handlerId='economy/bank/loan/9/due';}],
  ['loan term',(e:any)=>{e.bank.loans[0].startMinute=e.bank.loans[0].dueMinute;}],
  ['asset allocator',(e:any)=>{e.bank.nextAssetId='2';}],
  // ECON-D036 (P8-11): a closed instrument is never retained.
  ['closed loan',(e:any)=>{e.bank.loans[0].closed=true;}],
  ['stock phase',(e:any)=>{e.stocks.majorCallback.dueMinute=String(BigInt(e.stocks.majorCallback.dueMinute)+1n);}],
  ['candle',(e:any)=>{e.stocks.companies[0].today.low=e.stocks.companies[0].today.high+1;}],
  ['shares',(e:any)=>{e.stocks.companies[0].owned=e.stocks.companies[0].total;}],
  ['stadium host',(e:any)=>{e.stadiums[0].ownerId='3';}],
  ['game order',(e:any)=>{e.stadiums[0].games.reverse();}],
  ['fixture callback',(e:any)=>{e.stadiums[0].games[0].playCallback=null;}],
  ['record',(e:any)=>{e.stadiums[0].wins=1;}],
 ] as const){
  const bad=structuredClone(good);mutate(bad.liveMixed.economy);
  assert.throws(()=>parseMessageValue(bad),undefined,name);
 }
 const missing=structuredClone(good);missing.liveMixed.queue.pending=missing.liveMixed.queue.pending.filter((a:{handlerId:string})=>a.handlerId!=='economy/stocks/minor');
 assert.throws(()=>parseMessageValue(missing));
});

Deno.test('economy quotes are strict, echo their subject and follow the joined state',async()=>{
 const s=await before() as unknown as ReadState;
 const query=economyQuery(s,'stadium','5');assert(query);
 assert.equal(economyQuery(s,'stadium','4'),undefined);assert.equal(economyQuery(s,'loan','99'),undefined);
 // P8-14: the fixture market lists the bundled companies.
 assert(economyQuery(s,'subsidiary','2'));assert(economyQuery(s,'company',s.mixed!.economy!.stocks!.companies[0].id));
 assert.equal(economyQuery(s,'company','1001'),undefined);
 // P8-09: a city world without economy state still inspects its companies.
 const plain={...s,mixed:{...s.mixed!,economy:undefined}} as ReadState;
 assert(economyQuery(plain,'subsidiary','2'));assert.equal(economyQuery(plain,'stadium','5'),undefined);
 const sub=s.mixed!.city!.structures.find(x=>x.id==='2')!.subsidiary!;
 const subsidiaryQuery=economyQuery(s,'subsidiary','2')!;
 const quote:EconomyPreview={query:subsidiaryQuery,reason:null,amount:sub.marketPrice,
  subsidiary:{structureId:'2',listed:true,owned:false,listedMinute:'0',marketPrice:sub.marketPrice,profit:'-5',sales:'7',cost:'12'}};
 assert.deepEqual(parseEconomyPreview(structuredClone(quote)),quote);
 assert.throws(()=>parseEconomyPreview({...quote,subsidiary:{...quote.subsidiary!,cost:undefined}}));
 assert.throws(()=>parseEconomyPreview({...quote,amount:String(BigInt(sub.marketPrice)+1n)}));
 assert(currentEconomyDraft(s,query));
 assert.equal(currentEconomyDraft({...s,worldEpoch:'2'},query),false);
 assert.equal(currentEconomyDraft({...s,tick:String(BigInt(s.tick)+721n)},query),false);
 const stadium=s.mixed!.economy!.stadiums[0];
 const preview:EconomyPreview={query,reason:null,amount:'10000000',stadium};
 assert.deepEqual(parseEconomyPreview(structuredClone(preview)),preview);
 assert.throws(()=>parseEconomyPreview({...preview,amount:'9999999'}));
 assert.throws(()=>parseEconomyPreview({...preview,stadium:{...stadium,ownerId:'6'}}));
 assert.throws(()=>parseEconomyPreview({...preview,loan:s.mixed!.economy!.bank.loans[0]}));
 assert.throws(()=>parseEconomyPreview({...preview,query:{...query,subject:'bond'}}));
 const loan=s.mixed!.economy!.bank.loans[0],loanQuery=economyQuery(s,'loan',loan.id)!;
 assert(parseEconomyPreview({query:loanQuery,reason:null,amount:'1004500',loan}));
 assert.throws(()=>parseEconomyPreview({query:loanQuery,reason:'operationUnavailable',amount:'1004500',loan}));
 // P8-11: every mixed world has the single bank (id 1), with or without economy state.
 const bankQuery=economyQuery(plain,'bank','1')!;assert(bankQuery);assert.equal(economyQuery(s,'bank','2'),undefined);
 const terms=[{years:1,loanRate:0.049999999999999996,depositRate:0.0025},{years:3,loanRate:0.06,depositRate:0.0075},{years:5,loanRate:0.07,depositRate:0.0125}];
 const bank:EconomyPreview={query:bankQuery,reason:null,amount:'4999000000',bank:{status:'open',nextOpening:s.tick,debtLimit:'4999000000',
  totalDebt:'1000000',totalDeposit:'0',terms,loans:[{id:'1',amountToday:'1000000',amountDue:'1049999'}],deposits:[]}};
 assert.deepEqual(parseEconomyPreview(structuredClone(bank)),bank);
 assert.throws(()=>parseEconomyPreview({...bank,amount:'5000000000'}));
 assert.throws(()=>parseEconomyPreview({...bank,reason:'operationUnavailable'}));
 assert.deepEqual(parseEconomyPreview({...bank,reason:'operationUnavailable',bank:{...bank.bank!,status:'holiday'}}).bank!.status,'holiday');
 assert.throws(()=>parseEconomyPreview({...bank,bank:{...bank.bank!,terms:[...terms].reverse()}}));
 assert.throws(()=>parseEconomyPreview({...bank,query:{...bankQuery,id:'2'}}));
});
