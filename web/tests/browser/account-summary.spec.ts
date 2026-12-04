import {readFileSync} from 'node:fs';
import {restartWorldServer} from './session.ts';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,ready} from './browser-helpers.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const economy=JSON.parse(readFileSync('../doc/parity/economy-fixtures.json','utf8'));
const periods=['today','yesterday','thisMonth','lastMonth','thisYear','lastYear'] as const;
const tabKeys={today:'accountPeriodToday',yesterday:'accountPeriodYesterday',thisMonth:'accountPeriodThisMonth',
 lastMonth:'accountPeriodLastMonth',thisYear:'accountPeriodThisYear',lastYear:'accountPeriodLastYear'} as const;
const [rail,road,subsidiaries,others,team]=economy.groups.genres.cases[0].expected.genres.map((g:{id:string})=>g.id) as string[];
type Totals={sales:number;expenditures:number;balance:number};
const money=(n:number)=>`${n<0?'-':''}¥${Math.abs(n).toLocaleString('en-US')}`;
const MonthDays=[31,28,31,30,31,30,31,31,30,31,30,31];
const minute=(at:string)=>{const [y,m,d,h,mm]=at.slice(1).split(/[- :]/).map(Number);return (y-1)*525600+(MonthDays.slice(0,m-1).reduce((a,b)=>a+b,0)+d-1)*1440+h*60+mm;};

// P8-02 report-balance: the April bookings on a railway world whose clock stands
// at Y1-04-30 23:59; one Step crosses both midnight and the April month end.
function seed(){
 const save=JSON.parse(readFileSync('../prototype/protocol/saves/mixed-v13.json','utf8'));
 const c=economy.groups.reports.cases.find((c:{id:string})=>c.id==='report-balance');
 const at=minute('Y1-04-30 23:59');
 const bookings=c.input.bookings.filter((b:{at:string})=>minute(b.at)<=at);
 const accounts=save.mixed.accounts;let cash=BigInt(accounts.initialCash);
 accounts.transactions=bookings.map((b:{at:string;kind:string;genre:string;amount:number},i:number)=>{
  const earn=b.kind==='earn';cash+=earn?BigInt(b.amount):-BigInt(b.amount);
  return {sequence:String(i+1),worldRevision:String(i+1),absoluteMinute:String(minute(b.at)),operation:'p8-02.report-balance',genre:b.genre,
   expenditure:earn?'0':String(b.amount),...(earn?{revenue:String(b.amount)}:{}),topUps:'0',cashAfter:String(cash)};
 });
 delete accounts.baseline;save.clock={absoluteMinute:String(at),nextOrder:'0',pending:[]};save.paused=true;
 return {save,bookings,cash,expected:c.expected.rows as {genre:string;periods:Record<string,Totals>}[]};
}
const row=(p:Page,genre:string)=>p.locator(`[data-testid="account-table"] tr[data-genre="${genre}"]`);
async function expectRow(p:Page,genre:string,t:Totals){
 const r=row(p,genre);
 await expect(r.locator('[data-column="sales"]')).toHaveText(money(t.sales));
 await expect(r.locator('[data-column="expenditures"]')).toHaveText(money(t.expenditures));
 await expect(r.locator('[data-column="balance"]')).toHaveText(money(t.balance));
}
const totals=(sales:number,expenditures:number)=>({sales,expenditures,balance:sales-expenditures});

test('P8-06 sales report: EN owner and JA narrow observer read exact P8-02 totals across midnight and a month end, a live peer booking and restart',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(150000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  const {save,bookings,cash,expected}=seed();
  await sessions.replaceSave(owner,Buffer.from(JSON.stringify(save)),'P8-02 April ledger');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await openPanel(page,'accounts');await openPanel(peer,'accounts','ja');
  const panel=page.getByTestId('account-summary'),peerPanel=peer.getByTestId('account-summary');

  // Before midnight: Y1-04-30 23:59. Funds and the source default display.
  await expect(page.getByTestId('account-cash')).toHaveText(money(Number(cash)));
  await expect(page.getByTestId('account-debts')).toHaveText('¥0');
  await expect(panel.locator('tbody tr')).toHaveCount(3);
  await expect(panel.locator('tbody th')).toHaveText([en.accountGenreRail,en.accountGenreRoad,en.accountGenreSubsidiaries]);
  const april=(genre:string,today:boolean)=>bookings.filter((b:{genre:string;at:string})=>b.genre===genre&&(!today||b.at.startsWith('Y1-04-30')));
  const sum=(rows:{kind:string;amount:number}[],kind:string)=>rows.filter(r=>r.kind===kind).reduce((a,r)=>a+r.amount,0);
  for(const genre of [rail,road,subsidiaries]){
   await expectRow(page,genre,totals(sum(april(genre,true),'earn'),sum(april(genre,true),'spend')));
  }
  await panel.getByRole('tab',{name:en.accountPeriodThisMonth,exact:true}).click();
  for(const genre of [rail,road,subsidiaries])await expectRow(page,genre,totals(sum(april(genre,false),'earn'),sum(april(genre,false),'spend')));
  await expect(row(page,rail).locator('[data-column="balance"]')).toHaveText('-¥250');

  // One Step through the shell: Y1-05-01 00:00. Every period of the default
  // rows equals P8-02 report-balance (no rail/road/subsidiary booking on May 1).
  await sessions.minute(owner,()=>page.locator('.transport .step').click(),'midnight and April month end');
  await expect(page.getByTestId('account-observed')).toHaveAttribute('data-minute',String(minute('Y1-05-01 00:00')));
  for(const period of periods){
   await panel.getByRole('tab',{name:en[tabKeys[period]],exact:true}).click();
   await expect(panel.getByRole('tab',{name:en[tabKeys[period]],exact:true})).toHaveAttribute('aria-selected','true');
   for(const r of expected)await expectRow(page,r.genre,r.periods[period]);
  }
  await panel.getByRole('tab',{name:en.accountPeriodLastMonth,exact:true}).click();
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/account-summary-en.png`});

  // The JA observer rolls over with the peer step; keyboard tab navigation.
  await expect(peer.getByTestId('account-observed')).toHaveAttribute('data-minute',String(minute('Y1-05-01 00:00')));
  await expect(peerPanel.locator('thead th')).toHaveText([ja.accountCategory,ja.accountSales,ja.accountExpenditures,ja.accountBalance]);
  await expect(peerPanel.locator('tbody th')).toHaveText([ja.accountGenreRail,ja.accountGenreRoad,ja.accountGenreSubsidiaries]);
  await peerPanel.getByRole('tab',{name:ja.accountPeriodToday,exact:true}).focus();
  await peer.keyboard.press('ArrowRight');
  await expect(peerPanel.getByRole('tab',{name:ja.accountPeriodYesterday,exact:true})).toBeFocused();
  for(const r of expected)await expectRow(peer,r.genre,r.periods.yesterday);
  await peer.keyboard.press('End');
  await expect(peerPanel.getByRole('tab',{name:ja.accountPeriodLastYear,exact:true})).toHaveAttribute('aria-selected','true');
  await peer.keyboard.press('ArrowLeft');
  for(const r of expected)await expectRow(peer,r.genre,r.periods.thisYear);

  // Genre display editor: a per-browser preference, available to Observers.
  await peerPanel.getByRole('button',{name:ja.accountEditGenres,exact:true}).click();
  const editor=peer.getByTestId('account-genre-editor');
  await editor.getByLabel(ja.accountGenresAvailable).selectOption(rail);
  await expect(editor.getByRole('button',{name:ja.accountGenreAdd,exact:true})).toBeDisabled();
  for(const g of [others,team]){
   await editor.getByLabel(ja.accountGenresAvailable).selectOption(g);
   await editor.getByRole('button',{name:ja.accountGenreAdd,exact:true}).click();
  }
  await editor.getByRole('button',{name:ja.accountGenreUp,exact:true}).click();
  await editor.getByLabel(ja.accountGenresSelected).selectOption(road);
  await editor.getByRole('button',{name:ja.accountGenreRemove,exact:true}).click();
  // Cancel (Escape) discards the draft; OK applies it.
  await editor.getByRole('button',{name:ja.accountGenresOk,exact:true}).focus();
  await peer.keyboard.press('Escape');
  await expect(editor).toHaveCount(0);await expect(peerPanel).toBeVisible();
  await expect(peerPanel.locator('tbody tr')).toHaveCount(3);
  await peerPanel.getByRole('button',{name:ja.accountEditGenres,exact:true}).click();
  for(const g of [team,others]){
   await editor.getByLabel(ja.accountGenresAvailable).selectOption(g);
   await editor.getByRole('button',{name:ja.accountGenreAdd,exact:true}).click();
  }
  await editor.getByRole('button',{name:ja.accountGenresOk,exact:true}).click();
  await expect(peerPanel.locator('tbody th')).toHaveText([ja.accountGenreRail,ja.accountGenreRoad,ja.accountGenreSubsidiaries,ja.accountGenreSoccerTeam,ja.accountGenreOthers]);
  await expect(panel.locator('tbody tr')).toHaveCount(3);
  const width=await peerPanel.evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));
  expect(width.scroll).toBeLessThanOrEqual(width.client);
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/account-summary-ja-observer.png`});

  // Restart: the shared ledger reopens exactly; each browser keeps its display.
  await restartWorldServer(worldServer);
  for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:p===page?'':'observer-test'}})).ok()).toBe(true);
  await page.reload();await peer.reload();await ready(page);await ready(peer,'ja');
  await openPanel(page,'accounts');await openPanel(peer,'accounts','ja');
  await panel.getByRole('tab',{name:en.accountPeriodLastMonth,exact:true}).click();
  for(const r of expected)await expectRow(page,r.genre,r.periods.lastMonth);
  await expect(peerPanel.locator('tbody tr')).toHaveCount(5);
  await expectRow(peer,team,totals(0,0));

  // A live booking by another participant refreshes both reports, and debts
  // read the bank's outstanding loans (ECON-D005).
  await sessions.replaceSave(owner,readFileSync('tests/fixtures/economy-v13.json'),'stadium and bank economy');
  // Replacing the world resynchronizes every client, which closes open panels.
  await ready(page);await ready(peer,'ja');
  await openPanel(page,'accounts');await openPanel(peer,'accounts','ja');
  await expect(page.getByTestId('account-debts')).toHaveText('¥1,000,000');
  await expect(peer.getByTestId('account-debts')).toHaveText('¥1,000,000');
  await expect(page.getByTestId('account-cash')).toHaveText('¥14,670,500,000');
  await panel.getByRole('tab',{name:en.accountPeriodToday,exact:true}).click();
  await panel.getByRole('button',{name:en.accountEditGenres,exact:true}).click();
  await page.getByTestId('account-genre-editor').getByLabel(en.accountGenresAvailable).selectOption(team);
  await page.getByTestId('account-genre-editor').getByRole('button',{name:en.accountGenreAdd,exact:true}).click();
  await page.getByTestId('account-genre-editor').getByRole('button',{name:en.accountGenresOk,exact:true}).click();
  await expectRow(page,team,totals(0,330_000_000));
  await peerPanel.getByRole('tab',{name:ja.accountPeriodToday,exact:true}).click();
  await expectRow(peer,others,totals(1_000_000,500_000));
  const s=await state(page);
  const query={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,expectedContentVersion:'mixed-railway-content-1',subject:'stadium',id:'5'};
  const reviewed=await page.request.post(compatibilityURL('/api/economy/preview',['mixed-railway-content-1']),{data:query});
  expect(reviewed.ok(),`${reviewed.status()} ${await reviewed.text()} ${JSON.stringify(query)}`).toBe(true);
  const receipt=await owner.command({type:'command',requestId:'p8-06-reinforce',expectedWorldEpoch:s.worldEpoch,
   payload:{kind:'investStadium',query,action:'reinforce',expectedCost:'10000000'}});
  expect(receipt.type).toBe('accepted');
  await expectRow(page,team,totals(0,340_000_000));
  await expectRow(peer,team,totals(0,340_000_000));
  await expect(page.getByTestId('account-cash')).toHaveText('¥14,660,500,000');
  await expect(peer.getByTestId('account-cash')).toHaveText('¥14,660,500,000');
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
