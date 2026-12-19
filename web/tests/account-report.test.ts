import assert from 'node:assert/strict';
import {accountGenres,accountReportKey,accountReportQuery,accountRows,addAccountGenre,currentAccountReport,defaultAccountDisplay,
 formatMoney,loadAccountDisplay,moveAccountGenre,removeAccountGenre,resolveAccountDisplay,saveAccountDisplay,accountDisplayKey,
 accountPeriods,type AccountGenreId} from '../src/lib/account-report.ts';
import {parseAccountReport} from '../src/lib/protocol.ts';
import {createShellModel} from '../src/lib/shell-model.ts';
import {type SessionClient,type ReadState} from '../src/lib/session-client.ts';
import {createFixtureService} from './helpers/fixture-service.ts';
import type {AccountReport} from '../src/generated/contracts.ts';
import fixture from '../../protocol/fixtures/account-report.json' with {type:'json'};
import economy from '../../doc/parity/economy-fixtures.json' with {type:'json'};

const report=fixture as AccountReport;
const cases=(group:string)=>(economy.groups as Record<string,{cases:{id:string;input:Record<string,unknown>;expected:Record<string,unknown>}[]}>)[group].cases;

Deno.test('P8-02 genre display cases resolve per ECON-D004 with the source catalog order',()=>{
 const catalog=cases('genres')[0].expected as {genres:{id:string}[];defaultDisplay:string[];summaryTabs:string[]};
 assert.deepEqual([...accountGenres],catalog.genres.map(g=>g.id));
 assert.deepEqual([...defaultAccountDisplay],catalog.defaultDisplay);
 assert.deepEqual([...accountPeriods],catalog.summaryTabs);
 for(const c of cases('genres').slice(1))
  assert.deepEqual(resolveAccountDisplay(c.input.stored),(c.expected as {portDisplay:string[]}).portDisplay,c.id);
 // Duplicates and non-lists are not representable source lists.
 assert.deepEqual(resolveAccountDisplay([accountGenres[0],accountGenres[0]]),[...defaultAccountDisplay]);
 assert.deepEqual(resolveAccountDisplay('rail'),[...defaultAccountDisplay]);
});

Deno.test('report rows reproduce the P8-02 report cases in each displayed order and mode',()=>{
 for(const c of cases('reports')){
  const at=c.input.at as string,display=c.input.display as AccountGenreId[];
  // The shared fixture is the session observation at Y1-05-01 10:00.
  if(at!=='Y1-05-01 10:00')continue;
  const rows=(c.expected as {rows:{genre:string;periods:Record<string,{sales:number;expenditures:number;balance:number}>}[]}).rows;
  for(const period of accountPeriods){
   const actual=accountRows(report,display,period);
   assert.deepEqual(actual.map(r=>r.genre),display,c.id);
   assert.deepEqual(actual.map(r=>[r.sales,r.expenditures,r.balance]),
    rows.map(r=>[BigInt(r.periods[period].sales),BigInt(r.periods[period].expenditures),BigInt(r.periods[period].balance)]),`${c.id}/${period}`);
  }
 }
 assert.deepEqual(accountRows(report,[],'today'),[]);
});

Deno.test('account report parser keeps registration order, nested totals and the observation fence',()=>{
 assert.deepEqual(parseAccountReport(structuredClone(report)),report);
 const swapped=structuredClone(report);[swapped.genres[0],swapped.genres[1]]=[swapped.genres[1],swapped.genres[0]];
 assert.throws(()=>parseAccountReport(swapped),/Inconsistent/);
 const month=structuredClone(report);month.genres[4].sales.thisMonth='1';
 assert.throws(()=>parseAccountReport(month),/Inconsistent/);
 const year=structuredClone(report);year.genres[4].expenditures.thisYear='0';
 assert.throws(()=>parseAccountReport(year),/Inconsistent/);
 assert.throws(()=>parseAccountReport({...report,observedMinute:'173399'}),/Stale/);
 assert.throws(()=>parseAccountReport({...report,query:{...report.query,latest:undefined},observedMinute:'173401'}),/Stale/);
 assert.equal(parseAccountReport({...report,observedMinute:'173401'}).observedMinute,'173401');
 for(const invalid of [{cash:'01'},{debts:12},{journalCursor:'-1'},{genres:report.genres.slice(0,4)},{extra:true}])
  assert.throws(()=>parseAccountReport({...report,...invalid}),/Invalid/);
 const negative=structuredClone(report);negative.genres[0].sales.today='-1';
 assert.throws(()=>parseAccountReport(negative),/Invalid/);
 // Debts follow the bank total, which ECON-Q001 can drive negative; it stays raw.
 assert.equal(parseAccountReport({...report,debts:'-5'}).debts,'-5');
});

Deno.test('refresh key follows bookings, the game day and the bank total; currency keeps the raw signed amount',()=>{
 const read={worldEpoch:'2',revision:'9',tick:'173400',mixed:{journalCursor:'8',economy:{bank:{totalDebt:'1000000'}}}} as unknown as ReadState;
 assert.deepEqual(accountReportQuery(read),{expectedWorldEpoch:'2',expectedRevision:'9',expectedMinute:'173400',latest:true});
 const key=accountReportKey(read);
 assert.equal(accountReportKey({...read,revision:'10',tick:'173439'} as ReadState),key,'a later minute of the same day');
 for(const changed of [{tick:'174240'},{worldEpoch:'3'},{mixed:{journalCursor:'9',economy:{bank:{totalDebt:'1000000'}}}},{mixed:{journalCursor:'8',economy:{bank:{totalDebt:'0'}}}}])
  assert.notEqual(accountReportKey({...read,...changed} as unknown as ReadState),key);
 assert.equal(accountReportKey({...read,mixed:{accounts:{}}} as unknown as ReadState),undefined,'saved snapshots carry no live cursor');
 assert.equal(currentAccountReport(report,read),true);
 assert.equal(currentAccountReport(report,{...read,tick:'174840'} as ReadState),false,'after midnight');
 assert.equal(currentAccountReport(report,{...read,mixed:{journalCursor:'9',economy:{bank:{totalDebt:'1000000'}}}} as unknown as ReadState),false);
 assert.equal(currentAccountReport(report,{...read,mixed:{journalCursor:'8'}} as unknown as ReadState),false,'no bank means no debts');
 assert.equal(formatMoney(-250n,'en'),'-¥250');
 assert.equal(formatMoney('9223372036854775807','en'),'¥9,223,372,036,854,775,807');
 assert.equal(formatMoney('-9223372036854775808','ja'),'-¥9,223,372,036,854,775,808');
});

Deno.test('genre selector moves keep one identity per genre and the display is a browser-local preference',()=>{
 const [rail,road,subsidiaries,others,team]=accountGenres;
 let selected=addAccountGenre([rail,road],team);assert.deepEqual(selected,[rail,road,team]);
 assert.deepEqual(addAccountGenre(selected,team),selected,'Add is refused for a selected genre');
 assert.deepEqual(addAccountGenre(selected,'{00000000-0000-0000-0000-000000000000}' as AccountGenreId),selected);
 selected=moveAccountGenre(selected,team,-1);assert.deepEqual(selected,[rail,team,road]);
 assert.deepEqual(moveAccountGenre(selected,rail,-1),selected);assert.deepEqual(moveAccountGenre(selected,road,1),selected);
 assert.deepEqual(removeAccountGenre(selected,rail),[team,road]);
 const values=new Map<string,string>();
 const storage={getItem:(k:string)=>values.get(k)??null,setItem:(k:string,v:string)=>{values.set(k,v);}};
 assert.deepEqual(loadAccountDisplay(storage),[...defaultAccountDisplay]);
 assert.equal(saveAccountDisplay([others,subsidiaries],storage),true);
 assert.deepEqual(loadAccountDisplay(storage),[others,subsidiaries]);
 assert.equal(saveAccountDisplay([],storage),true);assert.deepEqual(loadAccountDisplay(storage),[]);
 values.set(accountDisplayKey,'{broken');assert.deepEqual(loadAccountDisplay(storage),[...defaultAccountDisplay]);
 values.set(accountDisplayKey,JSON.stringify({version:2,genres:[team]}));assert.deepEqual(loadAccountDisplay(storage),[...defaultAccountDisplay]);
 assert.equal(saveAccountDisplay([rail],{setItem:()=>{throw new Error('quota');}}),false);
});

Deno.test('shell model refuses an account report from a replaced world epoch',async()=>{
 const service=createFixtureService({normal:1});let resolve!:(r:AccountReport)=>void;
 const model=createShellModel(()=>({...service.connect(),accountReport:()=>new Promise<AccountReport>(r=>{resolve=r;})}) as SessionClient,'en',0);
 try{
  while(model.state.connection!=='ready')await new Promise(r=>setTimeout(r,1));
  const read=model.state.read!;const q={...accountReportQuery(read)};
  const pending=model.accountReport(q,new AbortController().signal);
  const rejected=assert.rejects(pending,/Stale/);
  service.publish({...structuredClone(read),worldEpoch:String(BigInt(read.worldEpoch)+1n)} as never);
  resolve({...report,query:q});
  await rejected;
  const fresh=model.state.read!;const q2=accountReportQuery(fresh);
  const second=model.accountReport(q2,new AbortController().signal);
  service.publish({...structuredClone(fresh),revision:String(BigInt(fresh.revision)+1n),tick:String(BigInt(fresh.tick)+1n)} as never);
  resolve({...report,query:q2});
  assert.equal((await second).query,q2,'a latest report survives a clock tick');
 }finally{model.dispose();}
});
