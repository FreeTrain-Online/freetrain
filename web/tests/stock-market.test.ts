import assert from 'node:assert/strict';
import fixtures from '../../doc/parity/economy-fixtures.json' with {type:'json'};
import save from './fixtures/economy-v16.json' with {type:'json'};
import {assessed,averageCost,benefitPerUnit,buyTotal,buyableUnits,chartCandles,chartRange,commission,createNewsTracker,dividendPerShare,dividendRatio,formatChange,formatDividend,
 gain,holdings,marketStatus,newsLines,newsNames,newsParts,nextOpening,nextSort,parseUnits,perShare,priceChange,reviewChanged,sellTotal,slotDate,sortStocks,stepUnits,unitSteps,
 type StockCompany,type StockMarket,type StockNews} from '../src/lib/stock-market.ts';
import {stockMarket} from '../src/lib/stock-market-catalog.ts';
import {parseMessageValue} from '../src/lib/protocol.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-16: the browser mirrors P8-15 StockTrading (ECON-D019) on the P8-02 fixtures,
// the ECON-D038 hours, the chart rings, and the ECON-D039 news text and notices.
type Group={cases:{id:string;input:any;expected:any;classification?:string}[]};
const groups=(fixtures as unknown as {groups:Record<string,Group>}).groups;
const market=structuredClone((save as any).mixed.economy.stocks) as StockMarket;
const company=(over:Partial<StockCompany>={}):StockCompany=>({...market.companies[0],...over} as StockCompany);
const day=1440n,hour=60n;

Deno.test('trade fixtures: commission, totals and the average book cost follow StockTrading',()=>{
 let operations=0;
 for(const row of groups.stockTrades.cases){
  const s=row.input.state;
  let c={price:s.priceU,total:s.numTotal,inMarket:s.numInMarket,owned:s.numOwn,moneySpent:String(s.moneySpend)};
  row.input.operations.forEach((op:{kind:string;amount:number},i:number)=>{
   const e=row.expected.adapted[i];
   if(e.outcome==='rejected'||e.outcome==='rejected-overflow')return;
   const buy=op.kind==='buy',n=e.amount;
   assert.equal(commission(c.price,n),BigInt(e.commission),row.id);
   assert.equal(buy?buyTotal(c.price,n):sellTotal(c.price,n),BigInt(e.booking[1]),row.id);
   c={price:e.priceU,total:c.total,inMarket:e.numInMarket,owned:e.numOwn,moneySpent:String(e.moneySpend)};
   assert.equal(averageCost(c),BigInt(e.averageU));assert.equal(perShare(c.price),BigInt(e.perShare));
   operations++;
  });
 }
 assert(operations>=10);
});

Deno.test('every bundled MAX purchase at starting cash matches calcBuyableStocks and the adapted spend',()=>{
 for(const row of groups.stockCompanies.cases){
  const e=row.expected,c={price:e.priceU,inMarket:e.numInMarket};
  const max=buyableUnits(c,String(row.input.cash));
  assert.equal(max,e.maxBuy,row.id);
  assert.equal(BigInt(c.price)*BigInt(max),BigInt(e.product));
  assert.equal(buyTotal(c.price,max),BigInt(e.adaptedSpend));
 }
 assert.equal(groups.stockCompanies.cases.length,71);
 assert.equal(buyableUnits({price:10_000,inMarket:100},'1000000'),99);
 assert.equal(buyableUnits({price:10_000,inMarket:100},'2000000'),100);
 assert.equal(buyableUnits({price:0,inMarket:100},'2000000'),0);
});

Deno.test('holdings values: average, assessed, gain per unit, book cost gain and the list columns',()=>{
 // EXAV-SCN-029: ten units bought at 10,000, four sold at 10,100.
 const held=company({price:10_060,owned:6,inMarket:94,moneySpent:'60600'});
 assert.deepEqual([averageCost(held),assessed(held),benefitPerUnit(held),gain(held)],[10_100n,60_360n,10_060n-10_100n-100n,-240n]);
 assert.deepEqual([perShare(averageCost(held)),perShare(benefitPerUnit(held))],[101n,-1n]);
 const none=company({owned:0,moneySpent:'0'});
 assert.deepEqual([averageCost(none),assessed(none),benefitPerUnit(none)],[0n,0n,0n]);
 const zero={start:0,high:0,low:0,end:0},prior={start:97,high:101,low:96,end:100};
 assert.equal(priceChange(company({today:{start:100,high:105,low:99,end:104},daily:[prior,prior,...Array(29).fill(zero)] as any})),4);
 // ECON-D040: on the first day daily[1] is a pre-market slot holding the opening price.
 const open={start:101,high:101,low:101,end:101};
 assert.equal(priceChange(company({today:{start:101,high:105,low:99,end:104},daily:Array(31).fill(open) as any})),3);
 assert.equal(dividendRatio(company({dividend:20,price:10_000})),0.002);assert.equal(dividendRatio(company({price:0})),undefined);
 assert.deepEqual([formatChange(3,'en'),formatChange(0,'en'),formatChange(-12,'ja')],['+3','0','-12']);
 assert.deepEqual([parseUnits('12'),parseUnits('0'),parseUnits('-1'),parseUnits('1.5'),parseUnits('99999999999')],[12,0,undefined,undefined,undefined]);
 const traded={...market,companies:market.companies.map((c,i)=>i===2?{...c,owned:3,moneySpent:'30000'}:{...c,owned:0,moneySpent:'0'})} as StockMarket;
 assert.deepEqual(holdings(traded).map(c=>c.id),[market.companies[2].id]);
});

Deno.test('the lists open in ID order; a heading sorts text ascending and numbers descending, and again reverses it',()=>{
 const ids=(list:readonly StockCompany[])=>list.map(c=>c.id);
 const byId=[...market.companies].map(c=>c.id).sort();
 assert.deepEqual(ids(sortStocks([...market.companies].reverse(),undefined,false,'en')),byId);
 assert.deepEqual([nextSort(undefined,'price',true),nextSort(undefined,'name',false),nextSort({key:'price',descending:true},'price',true),nextSort({key:'price',descending:false},'name',false)],
  [{key:'price',descending:true},{key:'name',descending:false},{key:'price',descending:false},{key:'name',descending:false}]);
 // Yields differ by less than one, which the source's int cast leaves unsorted; ties keep ID order.
 const [a,b,c]=['1','2','3'].map((id,i)=>company({id,price:10_000,dividend:[5,20,5][i]}));
 assert.deepEqual(ids(sortStocks([c,b,a],dividendRatio,true,'en')),['2','1','3']);
 assert.deepEqual(ids(sortStocks([c,b,a],dividendRatio,false,'en')),['1','3','2']);
 // A company without a price has no yield and stays last either way.
 const none=company({id:'0',price:0});
 for(const descending of [true,false])assert.equal(ids(sortStocks([none,b,a],dividendRatio,descending,'en')).at(-1),'0');
 assert.deepEqual(ids(sortStocks([a,b,c],x=>({'1':'b','2':'a','3':'c'})[x.id],false,'en')),['2','1','3']);
 assert.deepEqual([dividendPerShare(company({dividend:20})),formatDividend(0.2,'en'),formatDividend(0.2,'ja')],[0.2,'0.20','0.20']);
});

Deno.test('the unit editor steps by 1 to 10,000 between 0 and its MAX, as NumberEditEx',()=>{
 assert.deepEqual([...unitSteps],[10_000,1_000,100,10,1]);
 assert.deepEqual([stepUnits('0',10,50),stepUnits('45',10,50),stepUnits('5',-10,50),stepUnits('60',1,50),stepUnits('',1,50),stepUnits('0',1,0)],[10,50,0,50,1,0]);
});

Deno.test('ECON-D038: trades open on weekdays 09:00-17:00 and the next opening follows',()=>{
 // Minute 0 is a Sunday (as GameTime: day % 7 == 0 or 6 is the weekend).
 const at=(d:number,h:number,m=0)=>(BigInt(d)*day+BigInt(h)*hour+BigInt(m)).toString();
 const mon=1;
 assert.deepEqual([marketStatus(at(mon,8,59)),marketStatus(at(mon,9)),marketStatus(at(mon,16,59)),marketStatus(at(mon,17)),marketStatus(at(0,10)),marketStatus(at(6,10))],
  ['closed','open','open','closed','holiday','holiday']);
 assert.equal(nextOpening(at(mon,10)),at(mon,10));
 assert.equal(nextOpening(at(mon,8,59)),at(mon,9));
 assert.equal(nextOpening(at(mon,17)),at(mon+1,9));
 assert.equal(nextOpening(at(mon+4,17)),at(mon+7,9));
 assert.equal(nextOpening(at(6,10)),at(mon+7,9));
});

Deno.test('charts merge today into the current slot, drop pre-market slots and keep a bounded axis',()=>{
 const zero={start:0,high:0,low:0,end:0};
 const daily=[{start:100,high:101,low:99,end:100},{start:98,high:100,low:97,end:99},...Array(29).fill(zero)];
 const c=company({today:{start:100,high:110,low:95,end:108},daily:daily as any,monthly:[{start:90,high:120,low:80,end:100},...Array(30).fill(zero)] as any});
 assert.deepEqual(chartCandles(c,'daily').map(k=>[k.age,k.start,k.high,k.low,k.end]),[[1,98,100,97,99],[0,100,110,95,108]]);
 assert.deepEqual(chartCandles(c,'monthly').map(k=>[k.age,k.high,k.low,k.end]),[[0,120,80,108]]);
 assert.ok(chartCandles(company(),'daily').length<=31);
 assert.deepEqual(chartRange([]),{low:0,high:3});
 const r=chartRange([{start:100,high:100,low:100,end:100}]);assert(r.low<100&&r.high>100);assert.equal((r.high-r.low)%3,0);
 // Y1-04-03 (day 92): the daily slot one back is 4/2, the monthly slot one back is March.
 const minute=(92n*day+10n*hour).toString();
 assert.deepEqual([slotDate(minute,'daily',0),slotDate(minute,'daily',1),slotDate(minute,'monthly',1),slotDate(minute,'monthly',4)],
  [{year:1,month:4,day:3},{year:1,month:4,day:2},{year:1,month:3},{year:0,month:12}]);
 assert.deepEqual(slotDate(minute,'monthly',3),{year:1,month:1});
});

const entry=(sequence:number,event:string,names:StockNews['lines'][number]['names']):StockNews=>({sequence:String(sequence),minute:'1000',event,lines:[{key:`event/${event}/actions/0`,names}]}) as StockNews;
const someBusiness=stockMarket.businessTypes[0].id,someCompany=stockMarket.companies[0].id,other=stockMarket.companies[1].id;
Deno.test('ECON-D039 news text: the source description with its %target% names in each locale',()=>{
 assert.deepEqual([newsLines(entry(1,'s001',[{kind:'economy',id:null}]),'en'),newsLines(entry(1,'s001',[{kind:'economy',id:null}]),'ja')],[['A wave of prosperity'],['好景気の波']]);
 assert.deepEqual([newsLines(entry(1,'s003',[{kind:'economy',id:null}]),'en'),newsLines(entry(1,'s003',[{kind:'economy',id:null}]),'ja')],[['Economy: minor fluctuations'],['経済微変動']]);
 assert.deepEqual([newsLines(entry(1,'s004',[{kind:'business',id:someBusiness}]),'en'),newsLines(entry(1,'s004',[{kind:'business',id:someBusiness}]),'ja')],
  [['Fishery and Forestry: off to a flying start'],['水産・林業好調']]);
 assert.deepEqual(newsLines(entry(1,'s008',[{kind:'company',id:someCompany}]),'en'),['Daisei Construction: going through an internal reform']);
 assert.deepEqual(newsLines(entry(1,'s009',[{kind:'company',id:someCompany}]),'ja'),['大製建設の事故・醜聞']);
 // ArrayedTarget: と / など.
 const pair=[{kind:'company',id:someCompany},{kind:'and',id:null},{kind:'company',id:other}] as const;
 assert.deepEqual([newsNames(pair,'ja'),newsNames(pair,'en')],[`大製建設と${stockMarket.companies[1].name}`,`Daisei Construction and ${newsNames([pair[2]],'en')}`]);
 assert.deepEqual([newsNames([{kind:'company',id:someCompany},{kind:'others',id:null}],'ja'),newsNames([{kind:'company',id:someCompany},{kind:'others',id:null}],'en')],
  ['大製建設など','Daisei Construction and others']);
 // Each company name is its own part, so the panel links it; the joined parts are the line.
 const two=newsNames([pair[2]],'en');
 assert.deepEqual(newsParts(entry(1,'s008',[...pair]),'en'),[[{text:'Daisei Construction',company:someCompany},{text:' and ',company:undefined},{text:two,company:other},{text:': going through an internal reform'}]]);
 assert.deepEqual(newsParts(entry(1,'s009',[{kind:'company',id:someCompany}]),'ja'),[[{text:'大製建設',company:someCompany},{text:'の事故・醜聞'}]]);
 // ` ＮＮＴ` is trimmed for display.
 assert.equal(newsNames([{kind:'company',id:'9432'}],'ja'),'ＮＮＴ');
});

Deno.test('market news: history is silent; later news enters the ticker once and notifies when it names a held company or the economy',()=>{
 const tracker=createNewsTracker();
 const at=(epoch:string,news:StockNews[],owned:string[]=[])=>({worldEpoch:epoch,tick:'2000',mixed:{economy:{stocks:{...market,news,
  companies:market.companies.map(c=>owned.includes(c.id)?{...c,owned:1,moneySpent:'100'}:c)}}}}) as unknown as ReadState;
 const first=[entry(1,'s001',[{kind:'economy',id:null}])];
 assert.deepEqual(tracker.observe(at('1',first)),[]);
 const held=entry(2,'s008',[{kind:'company',id:someCompany}]),unheld=entry(3,'s009',[{kind:'company',id:other}]),sector=entry(4,'s004',[{kind:'business',id:someBusiness}]);
 assert.deepEqual(tracker.observe(at('1',[...first,held,unheld,sector],[someCompany])).map(n=>[n.entry.sequence,n.notice]),[['2',true],['3',false],['4',false]]);
 assert.deepEqual(tracker.observe(at('1',[...first,held,unheld,sector],[someCompany])),[]);
 const economy=entry(5,'s002',[{kind:'economy',id:null}]);
 assert.deepEqual(tracker.observe(at('1',[held,unheld,sector,economy])).map(n=>[n.entry.sequence,n.notice]),[['5',true]]);
 // A new epoch (reload, reopen or replacement) is history again.
 assert.deepEqual(tracker.observe(at('2',[entry(9,'s002',[{kind:'economy',id:null}])])),[]);
});

Deno.test('a review is stale when the price moves, the market closes or the quote expires',()=>{
 const c=market.companies[3];
 const open=(9n*day+10n*hour).toString();   // a Tuesday 10:00
 const state=(tick:string,price=c.price)=>({worldEpoch:'1',revision:'5',tick,contentVersion:'mixed-railway-content-1',
  mixed:{economy:{stocks:{...market,companies:market.companies.map(x=>x.id===c.id?{...x,price}:x)}}}}) as unknown as ReadState;
 const query={expectedWorldEpoch:'1',expectedRevision:'5',expectedMinute:open,expectedContentVersion:'mixed-railway-content-1',id:c.id};
 assert.equal(marketStatus(open),'open');
 assert.equal(reviewChanged(state(open),query,c.price),false);
 assert.equal(reviewChanged(state(open,c.price+1),query,c.price),true);
 assert.equal(reviewChanged(state((9n*day+17n*hour).toString()),query,c.price),true);
 assert.equal(reviewChanged(state((10n*day+11n*hour).toString()),query,c.price),true);
});

Deno.test('published news is validated against the market and the clock',async()=>{
 const good=JSON.parse(await Deno.readTextFile(new URL('./fixtures/economy-v16.json.before.json',import.meta.url)));
 const tick=BigInt(good.tick);
 const set=(news:StockNews[])=>{const v=structuredClone(good);v.liveMixed.economy.stocks.news=news;return v;};
 const at=(n:StockNews,minute=tick)=>({...n,minute:String(minute)});
 assert(parseMessageValue(set([at(entry(1,'s008',[{kind:'company',id:someCompany}]),tick-1n),at(entry(2,'s004',[{kind:'business',id:someBusiness}]))])));
 for(const [name,news] of [
  ['sequence order',[at(entry(2,'s001',[])),at(entry(1,'s001',[]))]],
  ['minute order',[at(entry(1,'s001',[])),at(entry(2,'s001',[]),tick-1n)]],
  ['future',[at(entry(1,'s001',[]),tick+1n)]],
  ['company',[at(entry(1,'s008',[{kind:'company',id:'no-such'}]))]],
  ['business',[at(entry(1,'s004',[{kind:'business',id:'no-such'}]))]],
  ['connector id',[at(entry(1,'s001',[{kind:'and',id:'x'}]))]],
  ['seventeen',Array.from({length:17},(_,i)=>at(entry(i+1,'s001',[])))],
 ] as const)assert.throws(()=>parseMessageValue(set([...news] as StockNews[])),undefined,name);
});
