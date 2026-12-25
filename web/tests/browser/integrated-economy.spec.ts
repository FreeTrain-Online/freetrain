import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {closePanel,exposeMapPoint,openPanel,ready,savedMixed,stepClock} from './browser-helpers.ts';
import {savedHeatNumbers} from '../helpers/saved-heat.ts';
import {browserFixture} from './generated-fixtures.ts';
import {renderedTool} from './map-picking.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// IntegratedEconomyScenarioTests writes three production saves of the P8-23 scenario
// (FREETRAIN_INTEGRATED_ECONOMY_OUTPUT): the P7-29 city with its stadium, bank,
// holdings and subsidiary trades at Y1-03-31 23:59, the same world one minute later
// (Y1-04-01 00:00, after the fiscal year end) and at the horizon Y1-04-10 12:00.
// doc/parity/economy-integrated-scenario.json is the independent prediction
// (scripts/economy-integrated-scenario.py) of every value read here.
type Periods=Record<'today'|'yesterday'|'thisMonth'|'lastMonth'|'thisYear'|'lastYear',string>;
type Observed={cash:string;report:Record<string,{sales:Periods;expenditures:Periods}>;
 bank:{loans:[number,number,string,string,number][];deposits:[number,number,string,string,boolean][];totalDebt:number;totalDeposit:number};
 stocks:{companies:[string,number,number,number,number][]};balanceSheet:Record<string,string>;
 stadium:{strength:number;popularity:number;record:[number,number,number];past:number[]}};
const record:{milestones:{name:string;at:string;observed:Observed}[];games:[string,number,number,number,number,number][]}=
 JSON.parse(readFileSync('../doc/parity/economy-integrated-scenario.json','utf8'));
const milestone=(name:string)=>record.milestones.find(m=>m.name===name)!;
const genres={RailService:'{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}',RoadService:'{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}',
 Subsidiaries:'{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}',Others:'{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}',SoccerTeam:'{2669F15B-66F2-4c77-8A48-1A20783EB9F5}'} as const;
const shown=['RailService','RoadService','Subsidiaries'] as const;   // the source default display
const money=(v:string|number|bigint,locale='en')=>{const n=BigInt(v);return `${n<0n?'-':''}¥${new Intl.NumberFormat(locale).format(n<0n?-n:n)}`;};
const MonthDays=[31,28,31,30,31,30,31,31,30,31,30,31];
const minute=(at:string)=>{const [y,m,d,h,mm]=at.slice(1).split(/[- :]/).map(Number);return (y-1)*525600+(MonthDays.slice(0,m-1).reduce((a,b)=>a+b,0)+d-1)*1440+h*60+mm;};
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;

async function expectReport(p:Page,t:Record<string,string>,o:Observed,period:'thisYear'|'lastYear',names:readonly (keyof typeof genres)[],locale:string){
 const panel=p.getByTestId('account-summary');
 const tab=panel.getByRole('tab',{name:t[period==='thisYear'?'accountPeriodThisYear':'accountPeriodLastYear'],exact:true});
 await tab.click();await expect(tab).toHaveAttribute('aria-selected','true');
 await expect(p.getByTestId('account-cash')).toHaveText(money(o.cash,locale));
 for(const g of names){
  const r=p.locator(`[data-testid="account-table"] tr[data-genre="${genres[g]}"]`),v=o.report[g];
  const sales=BigInt(v.sales[period]),spent=BigInt(v.expenditures[period]);
  await expect(r.locator('[data-column="sales"]')).toHaveText(money(sales,locale));
  await expect(r.locator('[data-column="expenditures"]')).toHaveText(money(spent,locale));
  await expect(r.locator('[data-column="balance"]')).toHaveText(money(sales-spent,locale));
 }
}
async function expectSheet(p:Page,o:Observed,locale:string){
 await expect(p.getByTestId('balance-sheet')).toHaveAttribute('aria-busy','false');
 const s=o.balanceSheet,a=p.getByTestId('balance-assets');
 for(const k of ['cash','deposits','securities','subsidiaries','land','trains'])
  await expect(a.locator(`tr[data-line="${k}"] td`)).toHaveText(money(s[k],locale));
 await expect(p.getByTestId('balance-total-assets')).toHaveText(money(s.assets,locale));
 await expect(p.getByTestId('balance-liabilities').locator('tr[data-line="loans"] td')).toHaveText(money(s.loans,locale));
 await expect(p.getByTestId('balance-net')).toHaveText(money(s.net,locale));
}
async function showAllGenres(p:Page,t:Record<string,string>){
 const panel=p.getByTestId('account-summary');
 await panel.getByRole('button',{name:t.accountEditGenres,exact:true}).click();
 const editor=p.getByTestId('account-genre-editor');
 for(const g of [genres.Others,genres.SoccerTeam]){
  await editor.getByLabel(t.accountGenresAvailable).selectOption(g);
  await editor.getByRole('button',{name:t.accountGenreAdd,exact:true}).click();
 }
 await editor.getByRole('button',{name:t.accountGenresOk,exact:true}).click();
 await expect(panel.locator('tbody tr')).toHaveCount(5);
}
async function expectBank(p:Page,o:Observed,locale:string){
 await expect(p.getByTestId('bankbook-total-debt')).toHaveText(money(o.bank.totalDebt,locale));
 await expect(p.getByTestId('bankbook-total-deposit')).toHaveText(money(o.bank.totalDeposit,locale));
 await p.getByTestId('bankbook-tab-loans').click();
 await expect(p.getByTestId('bankbook-loans').locator('tbody tr')).toHaveCount(o.bank.loans.length);
 for(const [id,principal] of o.bank.loans)
  await expect(p.locator(`[data-testid="bankbook-loans"] tr[data-id="${id}"] [data-column="principal"]`)).toHaveText(money(principal,locale));
 await p.getByTestId('bankbook-tab-deposits').click();
 await expect(p.getByTestId('bankbook-deposits').locator('tbody tr')).toHaveCount(o.bank.deposits.length);
 for(const [id,principal] of o.bank.deposits)
  await expect(p.locator(`[data-testid="bankbook-deposits"] tr[data-id="${id}"] [data-column="principal"]`)).toHaveText(money(principal,locale));
}
async function expectHoldings(p:Page,o:Observed,locale:string){
 const held=o.stocks.companies.filter(c=>c[2]>0);
 await expect(p.getByTestId('shares-holdings-table').locator('tbody tr')).toHaveCount(held.length);
 for(const [id,price,owned,,spent] of held){
  const r=p.locator(`[data-testid="shares-holdings-table"] tr[data-id="${id}"]`);
  await expect(r.locator('[data-column="book"]')).toHaveText(money(spent,locale));
  await expect(r.locator('[data-column="assessed"]')).toHaveText(money(BigInt(price)*BigInt(owned),locale));
 }
 await expect(p.getByTestId('shares-holdings-assessed')).toHaveText(money(o.balanceSheet.securities,locale));
}
// The stadium's anchor is (8,28,2) on the 64x64 P7 city map (centre column 31);
// a footprint cell picks its sprite with the Inspect tool.
async function point(p:Page,x:number,y:number,z:number){return p.locator('canvas.world-canvas').evaluate((el,w)=>{const r=el.getBoundingClientRect(),[cx,cy]=el.dataset.camera!.split(',').map(Number),zoom=Number(el.dataset.zoom);
 return {x:r.x+r.width/2+(w.x-cx)*zoom,y:r.y+r.height/2+(w.y-cy)*zoom};},{x:16*(x-31+y)+16,y:8*(y-(x-31))-16*z+8});}
async function expectStadium(p:Page,t:Record<string,string>,o:Observed,locale:string,touch:boolean){
 await closePanel(p);await p.getByRole('button',{name:t.referenceInspect,exact:true}).click();await renderedTool(p,'inspect');
 const at=await exposeMapPoint(p,await point(p,13,30,2));
 if(touch)await p.touchscreen.tap(at.x,at.y);else await p.mouse.click(at.x,at.y);
 await expect(p.getByTestId('stadium-properties')).toBeVisible();
 const s=o.stadium,[matches,wins,draws]=s.record;
 await expect(p.getByTestId('stadium-strength')).toHaveText(`${s.strength} / 100`);
 await expect(p.getByTestId('stadium-popularity')).toHaveText(`${s.popularity} / 100`);
 await expect(p.getByTestId('stadium-record')).toHaveText(t.stadiumSeasonRecord.replace('{wins}',String(wins)).replace('{losses}',String(matches-wins-draws)).replace('{draws}',String(draws)));
 const rows=p.getByTestId('stadium-recent').locator('tbody tr');
 await expect(rows).toHaveCount(s.past.length);
 for(const id of s.past){
  const [,,,audience,home,away]=record.games.find(g=>g[1]===id)!;
  const r=p.locator(`[data-testid="stadium-recent"] tr[data-game="${id}"] td`);
  await expect(r.nth(2)).toHaveText(`${home}-${away}`);
  await expect(r.nth(3)).toHaveText(new Intl.NumberFormat(locale).format(audience));
 }
}

test('P8-23 integrated economy: EN Owner and JA narrow touch Observer read the independent prediction across the fiscal year end and at the horizon',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(300000);const [en,ja]=texts;
 const path=browserFixture('integratedEconomy');
 const yearEnd=readFileSync(path),april=JSON.parse(readFileSync(path+'.april.json','utf8')),horizon=readFileSync(path+'.horizon.json');
 expect(String(JSON.parse(yearEnd.toString('utf8')).clock.absoluteMinute)).toBe(String(minute(milestone('yearEnd').at)));
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,yearEnd,'P8-23 city at the fiscal year end');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');

  // Y1-03-31 23:59: the year's bookings per genre, cash and the balance sheet.
  const before=milestone('yearEnd').observed,after=milestone('april').observed,end=milestone('horizon').observed;
  await openPanel(page,'accounts');await showAllGenres(page,en);
  await expectReport(page,en,before,'thisYear',Object.keys(genres) as (keyof typeof genres)[],'en');
  await openPanel(peer,'accounts','ja');
  await expectReport(peer,ja,before,'thisYear',shown,'ja');
  await openPanel(peer,'balance','ja');await expectSheet(peer,before,'ja');

  // One shell Step crosses April 1 00:00: this year becomes last year on every peer,
  // and the live world equals the uninterrupted production run.
  await openPanel(page,'accounts');
  await sessions.minute(owner,()=>stepClock(page),'fiscal year end');
  await expect(page.getByTestId('account-observed')).toHaveAttribute('data-minute',String(minute(milestone('april').at)));
  await expectReport(page,en,after,'lastYear',Object.keys(genres) as (keyof typeof genres)[],'en');
  await expectReport(page,en,after,'thisYear',Object.keys(genres) as (keyof typeof genres)[],'en');
  await page.screenshot({path:evidence('integrated-economy-april-en')});
  await expectSheet(peer,after,'ja');
  await openPanel(peer,'accounts','ja');await expectReport(peer,ja,after,'lastYear',shown,'ja');
  // Save 16 stores heat compactly; savedMixed decodes it.
  expect(await savedMixed(page)).toEqual({...april.mixed,city:{...april.mixed.city,heat:savedHeatNumbers(april.mixed.city.heat)}});

  // Y1-04-10 12:00: the bank, the holdings and the stadium's results.
  await sessions.replaceSave(owner,horizon,'P8-23 city at the horizon');
  await ready(page);await ready(peer,'ja');
  await openPanel(page,'balance');await expectSheet(page,end,'en');
  await openPanel(page,'bankbook');await expectBank(page,end,'en');
  await openPanel(peer,'bankbook','ja');await expectBank(peer,end,'ja');
  await openPanel(page,'holdings');await expectHoldings(page,end,'en');
  await openPanel(peer,'holdings','ja');await expectHoldings(peer,end,'ja');
  await expectStadium(page,en,end,'en',false);
  await expectStadium(peer,ja,end,'ja',true);
  await peer.screenshot({path:evidence('integrated-economy-stadium-ja-narrow')});
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
