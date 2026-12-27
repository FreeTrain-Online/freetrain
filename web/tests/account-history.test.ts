import assert from 'node:assert/strict';
import {accountGenres,accountHistoryLengths,accountHistoryModes,accountHistoryRows,accountReportQuery,currentAccountHistory} from '../src/lib/account-report.ts';
import {parseAccountHistory} from '../src/lib/protocol.ts';
import {createShellModel} from '../src/lib/shell-model.ts';
import {type SessionClient,type ReadState} from '../src/lib/session-client.ts';
import {createFixtureService} from './helpers/fixture-service.ts';
import type {AccountHistoryReport} from '../src/generated/contracts.ts';
import fixture from '../../protocol/fixtures/account-history.json' with {type:'json'};
import economy from '../../doc/parity/economy-fixtures.json' with {type:'json'};

// P8-07 daily and monthly histories (HistoryViewDays/HistoryViewMonths).
const history=fixture as AccountHistoryReport;
type Case={id:string;input:Record<string,unknown>;expected:Record<string,unknown>};
const cases=(group:string)=>(economy.groups as Record<string,{cases:Case[]}>)[group].cases;

Deno.test('P8-02 history columns and modes match the source windows',()=>{
 const catalog=cases('genres')[0].expected as {historyColumns:{days:number;months:number}};
 assert.deepEqual(accountHistoryLengths,catalog.historyColumns);
 assert.deepEqual([...accountHistoryModes],['sales','expenditures','balance'],'source radio order, Sales first');
});

Deno.test('history rows show every genre and reproduce every P8-02 report case at the shared instant in its mode',()=>{
 let checked=0;
 for(const c of cases('reports')){
  // The shared fixture is the session observation at Y1-05-01 10:00.
  if(c.input.at!=='Y1-05-01 10:00')continue;
  const mode=c.input.mode as 'sales'|'expenditures'|'balance';
  const rows=(c.expected as {rows:{genre:string;daysAgo:number[];monthsAgo:number[]}[]}).rows;
  const days=accountHistoryRows(history,'days',mode),months=accountHistoryRows(history,'months',mode);
  assert.deepEqual(days.map(r=>r.genre),[...accountGenres],c.id);
  // A case lists the genres its source window displayed.
  const listed=(all:typeof days)=>rows.map(r=>all.find(a=>a.genre===r.genre)!.values);
  assert.deepEqual(listed(days),rows.map(r=>r.daysAgo.map(BigInt)),`${c.id}/days`);
  assert.deepEqual(listed(months),rows.map(r=>r.monthsAgo.map(BigInt)),`${c.id}/months`);
  checked++;
 }
 assert.equal(checked,2);
 // Every mode is consistent: balance is sales minus expenditures, possibly negative.
 for(const window of ['days','months'] as const){
  const [s,e,b]=accountHistoryModes.map(m=>accountHistoryRows(history,window,m));
  b.forEach((row,i)=>assert.deepEqual(row.values,s[i].values.map((v,j)=>v-e[i].values[j])));
  assert.ok(b.every(r=>r.values.length===accountHistoryLengths[window]));
 }
 assert.equal(accountHistoryRows(history,'days','balance')[0].values[29],-500n);
});

Deno.test('account history parser keeps registration order, exact window lengths and the observation fence',()=>{
 assert.deepEqual(parseAccountHistory(structuredClone(history)),history);
 const swapped=structuredClone(history);[swapped.genres[0],swapped.genres[1]]=[swapped.genres[1],swapped.genres[0]];
 assert.throws(()=>parseAccountHistory(swapped),/Inconsistent/);
 assert.throws(()=>parseAccountHistory({...history,observedMinute:'173399'}),/Stale/);
 assert.throws(()=>parseAccountHistory({...history,query:{...history.query,latest:undefined},observedMinute:'173401'}),/Stale/);
 assert.equal(parseAccountHistory({...history,observedMinute:'173401'}).observedMinute,'173401');
 // The hidden 32nd/13th slots are never sent; a 32-slot window or a short one is invalid.
 const long=structuredClone(history) as unknown as {genres:{sales:{daysAgo:string[]}}[]};long.genres[0].sales.daysAgo.push('0');
 assert.throws(()=>parseAccountHistory(long),/Invalid/);
 const short=structuredClone(history) as unknown as {genres:{expenditures:{monthsAgo:string[]}}[]};short.genres[4].expenditures.monthsAgo.pop();
 assert.throws(()=>parseAccountHistory(short),/Invalid/);
 const negative=structuredClone(history);negative.genres[2].sales.daysAgo[0]='-1';
 assert.throws(()=>parseAccountHistory(negative),/Invalid/);
 for(const invalid of [{journalCursor:'01'},{genres:history.genres.slice(0,4)},{extra:true}])
  assert.throws(()=>parseAccountHistory({...history,...invalid}),/Invalid/);
});

Deno.test('a history is current for the read journal cursor and game day',()=>{
 const read={worldEpoch:'2',revision:'9',tick:'173400',mixed:{journalCursor:'8'}} as unknown as ReadState;
 assert.equal(currentAccountHistory(history,read),true);
 assert.equal(currentAccountHistory(history,{...read,revision:'10',tick:'173439'} as ReadState),true,'a later minute of the same day');
 assert.equal(currentAccountHistory(history,{...read,tick:'174840'} as ReadState),false,'after midnight');
 assert.equal(currentAccountHistory(history,{...read,mixed:{journalCursor:'9'}} as unknown as ReadState),false,'after a booking');
 assert.equal(currentAccountHistory(history,{...read,worldEpoch:'3'} as ReadState),false);
 assert.equal(currentAccountHistory(undefined,read),false);
});

Deno.test('shell model refuses an account history from a replaced world epoch',async()=>{
 const service=createFixtureService({normal:1});let resolve!:(r:AccountHistoryReport)=>void;
 const model=createShellModel(()=>({...service.connect(),accountHistory:()=>new Promise<AccountHistoryReport>(r=>{resolve=r;})}) as SessionClient,'en',0);
 try{
  while(model.state.connection!=='ready')await new Promise(r=>setTimeout(r,1));
  const read=model.state.read!;const q={...accountReportQuery(read)};
  const pending=model.accountHistory(q,new AbortController().signal);
  const rejected=assert.rejects(pending,/Stale/);
  service.publish({...structuredClone(read),worldEpoch:String(BigInt(read.worldEpoch)+1n)} as never);
  resolve({...history,query:q});
  await rejected;
  const fresh=model.state.read!;const q2=accountReportQuery(fresh);
  const second=model.accountHistory(q2,new AbortController().signal);
  service.publish({...structuredClone(fresh),revision:String(BigInt(fresh.revision)+1n),tick:String(BigInt(fresh.tick)+1n)} as never);
  resolve({...history,query:q2});
  assert.equal((await second).query,q2,'a latest history survives a clock tick');
 }finally{model.dispose();}
});
