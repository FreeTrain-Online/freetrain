import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,ready,savedMixed} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
import type {ObservedSession} from './session.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// P8-20: the independent prediction (scripts/economy-stadium-service.py) and two
// production saves from StadiumServiceTests: one minute before game 1's +1 h
// audience phase, and one minute before game 2's pre-rise departure.
const record=JSON.parse(readFileSync('../doc/parity/economy-stadium-service.json','utf8'));
const fixtures=[readFileSync('tests/fixtures/stadium-service-v14.json'),readFileSync('tests/fixtures/stadium-service-v14.json.game2.json')];
const MonthDays=[31,28,31,30,31,30,31,31,30,31,30,31];
const minute=(at:string)=>{const [y,m,d,h,mm]=at.slice(1).split(/[- :]/).map(Number);return (y-1)*525600+(MonthDays.slice(0,m-1).reduce((a,b)=>a+b,0)+d-1)*1440+h*60+mm;};
// deno-lint-ignore no-explicit-any
type Row=any;
const rows=new Map<number,Row>(record.rows.map((r:Row)=>[minute(r.at),r]));
const [game1,game2]=record.games;
const packed=record.inputs.stock.packed,normal=record.inputs.stock.normal,rail='{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}';
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;
const at=(l:number[])=>({x:l[0],y:l[1],z:l[2]});
// Station.averageLoaded/Unloaded: accumulated x 24 x (1 - 0.9996) in Single, truncated.
const perDay=Math.fround(24*Math.fround(1-Math.fround(0.9996)));
const average=(n:number)=>Math.trunc(Math.fround(Math.fround(n)*perDay));
// The rail sales of a game day up to a minute: the record's fares since midnight.
const railToday=(m:number)=>record.rows.filter((r:Row)=>r.fares&&minute(r.at)<=m&&Math.floor(minute(r.at)/1440)===Math.floor(m/1440))
 .reduce((sum:number,r:Row)=>sum+r.fares.reduce((a:number,b:number)=>a+b,0),0);

// deno-lint-ignore no-explicit-any
function observed(mixed:any){
 // deno-lint-ignore no-explicit-any
 const b=(l:number[])=>mixed.stationGraph.buildings.find((x:any)=>x.location.x===l[0]&&x.location.y===l[1]&&x.location.z===l[2]);
 // deno-lint-ignore no-explicit-any
 const v=(x:any)=>[x.imports.today,x.exports.today,x.trains.today,x.passengers.gone,x.passengers.accumulatedLoaded,x.passengers.accumulatedUnloaded];
 const t=mixed.fleet.trains[0],o=t.boardingOrigin?.location;
 return {A:v(b(record.inputs.stations.A)),B:v(b(record.inputs.stations.B)),train:o?[t.passengers,o.x,o.y,o.z]:[t.passengers]};
}
// deno-lint-ignore no-explicit-any
const fares=(mixed:any,m:number)=>mixed.accounts.transactions.filter((t:any)=>t.operation==='stationUnload'&&Number(t.absoluteMinute)===m).map((t:any)=>Number(t.revenue??0));
async function stationPanel(p:Page,id:string,l:'en'|'ja'){
 const t=texts[l==='en'?0:1];
 await openPanel(p,'stations',l);await p.getByLabel(t.stationSelect,{exact:true}).selectOption(id);
 await expect(p.getByTestId('station-information-name')).toContainText(`#${id}`);
}
async function trainPanel(p:Page,id:string,l:'en'|'ja'){
 const t=texts[l==='en'?0:1];
 await openPanel(p,'trains',l);await p.getByLabel(t.trainSelect,{exact:true}).selectOption(id);
 await p.getByRole('button',{name:t.trainMove,exact:true}).click();
 await p.getByTestId('information-passengers').scrollIntoViewIfNeeded();
}
const fmt=(n:number,l:string)=>n.toLocaleString(l);

test('P8-20 stadium passenger service: EN Owner and JA narrow Observer watch two post-match crowds rise, board packed, pay fares and decay as independently predicted; exact reopen mid-service',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(420000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner:ObservedSession=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await sessions.observe(peer,'observer');await peer.goto('/');await ready(peer,'ja');
  let serial=0;
  // One Step at a time; every minute with a record row is compared with the
  // prediction: both stations' counters, the train and the fares of the minute.
  async function stepTo(target:number,check:(m:number)=>Promise<void>=async()=>{}){
   let s=await state(page);
   for(let m=Number(s.tick);m<target;){
    const r=await owner.command({type:'command',requestId:'stadium-service-'+(++serial),expectedWorldEpoch:s.worldEpoch,payload:{kind:'step'}});
    expect(r.type).toBe('accepted');m++;
    const row=rows.get(m);
    if(!row)continue;
    s=await sessions.checkpoint(owner,`minute ${row.at}`);
    expect(Number(s.tick)).toBe(m);
    const saved=await savedMixed(page),o=observed(saved);
    await assertExact([o.A,o.B,o.train,fares(saved,m)],[row.A.slice(0,6),row.B.slice(0,6),row.train,row.fares??[]],`prediction at ${row.at}`);
    await check(m);
   }
  }
  const load=async(i:number,phase:string)=>{await sessions.replaceSave(owner,fixtures[i],phase);await ready(page);await ready(peer,'ja');return await state(page);};

  // ---- Game 1: one minute before the +1 h phase, the crowd is not yet at the station.
  let s=await load(0,'P8-20 game 1, one minute before the audience leaves');
  expect(Number(s.tick)).toBe(minute(game1.riseAt)-1);
  // deno-lint-ignore no-explicit-any
  const ids=Object.fromEntries((['A','B'] as const).map(k=>[k,s.mixed.stationGraph.buildings.find((b:any)=>b.location.x===record.inputs.stations[k][0]).id]));
  const trainId=s.mixed.fleet.trains[0].id;
  const listener=s.mixed.stationGraph.listeners.find((l:{provider?:{input:string}})=>l.provider?.input==='city-stadium');
  expect(listener.stations).toEqual([ids.A]);
  await stationPanel(page,ids.A,'en');
  await expect(page.getByText(texts[0].stationSupplyHelp,{exact:true})).toBeVisible();
  const before=rows.get(minute(game1.riseAt)-60);
  await expect(page.getByTestId('station-demand')).toHaveText('10');
  await expect(page.getByTestId('station-waiting')).toHaveText(fmt(before.A[7],'en'));
  await trainPanel(peer,trainId,'ja');
  const [first,second]=game1.departures,[back,away]=game1.crowdFares;
  await stepTo(minute(game1.crowdFares[1].at),async m=>{
   const row=rows.get(m);
   if(m===minute(game1.riseAt)){
    // +1 h: the special listener supplies the outgoing audience/3 to A only, uncapped.
    await expect(page.getByTestId('station-demand')).toHaveText(fmt(game1.base,'en'));
    await expect(page.getByTestId('station-waiting')).toHaveText(fmt(row.A[7],'en'));
    await page.screenshot({path:evidence('stadium-service-en-crowd')});
   }
   if(m===minute(first.at)){
    // The packed formation boards 594 (150%) of the 8,292 waiting.
    expect(first.boarded).toBe(packed);
    await expect(page.getByTestId('station-boarded-today')).toHaveText(fmt(row.A[1],'en'));
    await expect(page.getByTestId('station-waiting')).toHaveText(fmt(row.A[7],'en'));
    await expect(peer.getByTestId('information-passengers')).toHaveText(`${fmt(packed,'ja')} (${fmt(Math.trunc(packed*100/normal),'ja')}%)`);
    await peer.screenshot({path:evidence('stadium-service-ja-packed')});
   }
   if(m===minute(back.at)){
    // That train reversed at the west end and unloads its crowd at A again (2 voxels).
    await expect(page.getByTestId('station-alighted-today')).toHaveText(fmt(row.A[0],'en'));
    await expect(peer.getByTestId('information-passengers')).toHaveText('0 (0%)');
   }
   if(m===minute(second.at))await expect(peer.getByTestId('information-passengers')).toHaveText(`${fmt(packed,'ja')} (150%)`);
   if(m===minute(game1.fallAt)){
    // +3 h: back to the resting 10; the gone count keeps decaying hourly.
    await expect(page.getByTestId('station-demand')).toHaveText('10');
    await expect(page.getByTestId('station-waiting')).toHaveText(fmt(row.A[7],'en'));
   }
  });
  // At B, 24 voxels from the boarding cell: 594 x 400 x 24 x 2.
  expect(away).toMatchObject({station:'B',passengers:packed,distance:24,revenue:11_404_800});
  await stationPanel(peer,ids.B,'ja');
  await expect(peer.getByTestId('station-alighted-today')).toHaveText(fmt(rows.get(minute(away.at)).B[0],'ja'));
  await expect(peer.getByTestId('station-demand')).toHaveText('0');
  await expect(peer.getByText(texts[1].stationSupplyHelp,{exact:true})).toBeAttached();
  await expect(page.getByTestId('station-average-boarded')).toHaveText(fmt(average(rows.get(minute(away.at)).A[4]),'en'));
  await openPanel(page,'accounts');
  await expect(page.locator(`[data-testid="account-table"] tr[data-genre="${rail}"] [data-column="sales"]`))
   .toHaveText(`¥${railToday(minute(away.at)).toLocaleString('en-US')}`);
  await page.screenshot({path:evidence('stadium-service-en-sales')});

  // ---- Game 2: the last departure before the rise boards only the resting crowd.
  s=await load(1,'P8-20 game 2, one minute before the pre-rise departure');
  expect(Number(s.tick)).toBe(minute(game2.departures[0].at)-1);
  await stationPanel(page,ids.A,'en');await trainPanel(peer,trainId,'ja');
  const [early,crowd]=game2.departures;
  let mid:Buffer|undefined;
  await stepTo(minute(game2.fallAt),async m=>{
   const row=rows.get(m);
   if(m===minute(early.at)){
    expect([early.demand,early.boarded]).toEqual([10,2]);
    await expect(peer.getByTestId('information-passengers')).toHaveText(`${fmt(2,'ja')} (0%)`);
   }
   if(m===minute(game2.riseAt))await expect(page.getByTestId('station-demand')).toHaveText(fmt(game2.base,'en'));
   if(m===minute(crowd.at)){
    expect(crowd.boarded).toBe(packed);
    await expect(page.getByTestId('station-boarded-today')).toHaveText(fmt(row.A[1],'en'));
    await expect(peer.getByTestId('information-passengers')).toHaveText(`${fmt(packed,'ja')} (150%)`);
    mid=await(await page.request.get('/api/saves/download')).body();
   }
   if(m===minute(game2.crowdFares[0].at)){
    // The crowd reaches B a minute before the +3 h phase: 594 x 400 x 24 x 2.
    expect([game2.crowdFares[0].station,row.fares]).toEqual(['B',[11_404_800]]);
    await expect(peer.getByTestId('information-passengers')).toHaveText('0 (0%)');
    await expect(page.getByTestId('station-demand')).toHaveText(fmt(game2.base,'en'));
   }
   if(m===minute(game2.fallAt))await expect(page.getByTestId('station-demand')).toHaveText('10');
  });
  const straight=await(await page.request.get('/api/saves/download')).body();
  // Exact reopen with the packed crowd aboard: the same minutes give the same save.
  await sessions.replaceSave(owner,mid!,'P8-20 reopen with the crowd aboard');await ready(page);await ready(peer,'ja');
  await stepTo(minute(game2.fallAt));
  await assertExact((await(await page.request.get('/api/saves/download')).body()).toString(),straight.toString(),'reopened service continues exactly');
  await openPanel(page,'accounts');
  await expect(page.locator(`[data-testid="account-table"] tr[data-genre="${rail}"] [data-column="sales"]`))
   .toHaveText(`¥${railToday(minute(game2.fallAt)).toLocaleString('en-US')}`);
  // Development reads these logs at midnight; the plans it made from last week's
  // logs (game 1 included) are in the save.
  const saved=JSON.parse(straight.toString());
  const week=record.rows.find((r:Row)=>r.at===game2.at.slice(0,8)+' 00:00');
  // deno-lint-ignore no-explicit-any
  await assertExact(saved.mixed.stationGraph.buildings.map((b:any)=>[b.imports.lastWeekPerDay,b.exports.lastWeekPerDay,b.trains.lastWeekPerDay]),
   (['A','B'] as const).map(k=>week.logs[k].map((l:number[])=>l[2])),'last week per day, read by development');
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
