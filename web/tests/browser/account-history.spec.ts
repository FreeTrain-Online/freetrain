import {readFileSync} from 'node:fs';
import {restartWorldServer} from './session.ts';
import {test,expect,type Page} from './fixtures.ts';
import {openPanel,ready} from './browser-helpers.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const economy=JSON.parse(readFileSync('../doc/parity/economy-fixtures.json','utf8'));
const [rail,road,subsidiaries]=economy.groups.genres.cases[0].expected.genres.map((g:{id:string})=>g.id) as string[];
const money=(n:number)=>`${n<0?'-':''}¥${Math.abs(n).toLocaleString('en-US')}`;
const MonthDays=[31,28,31,30,31,30,31,31,30,31,30,31];
const minute=(at:string)=>{const [y,m,d,h,mm]=at.slice(1).split(/[- :]/).map(Number);return (y-1)*525600+(MonthDays.slice(0,m-1).reduce((a,b)=>a+b,0)+d-1)*1440+h*60+mm;};
type Snapshot={at:string;daysAgo:number[];monthsAgo:number[]};

// P8-02 recorder-april-first on a railway world whose clock stands at
// Y2-03-31 23:59: each amount is earned as railway sales and, in the same
// revision, spent under subsidiaries, so both recorders follow the fixture.
// One Step crosses midnight, the March month end and the April 1 fiscal reset.
function seed(){
 const save=JSON.parse(readFileSync('../prototype/protocol/saves/mixed-v14.json','utf8'));
 const c=economy.groups.recorders.cases.find((c:{id:string})=>c.id==='recorder-april-first');
 const at=minute('Y2-03-31 23:59');
 const bookings=c.input.bookings.filter((b:{at:string})=>minute(b.at)<=at) as {at:string;amount:number}[];
 const accounts=save.mixed.accounts;let cash=BigInt(accounts.initialCash),sequence=0;
 accounts.transactions=bookings.flatMap((b,i)=>[[rail,true],[subsidiaries,false]].map(([genre,earn])=>{
  cash+=earn?BigInt(b.amount):-BigInt(b.amount);
  return {sequence:String(++sequence),worldRevision:String(i+1),absoluteMinute:String(minute(b.at)),operation:'p8-02.recorder-april-first',genre,
   expenditure:earn?'0':String(b.amount),...(earn?{revenue:String(b.amount)}:{}),topUps:'0',cashAfter:String(cash)};
 }));
 // A booking may not name a revision beyond the world's geometry revision: each
 // seeded revision is one of these bookings, with no geometry change.
 const revision=String(Math.max(Number(save.revision),bookings.length));
 save.revision=revision;save.mixed.geometryRevision=revision;
 delete accounts.baseline;save.clock={absoluteMinute:String(at),nextOrder:'0',pending:[]};save.paused=true;
 const snapshots=c.expected.snapshots as Snapshot[];
 return {save,before:snapshots.find(s=>s.at==='Y2-03-31 23:00')!,after:snapshots.find(s=>s.at==='Y2-04-01 00:00')!};
}
const table=(p:Page)=>p.getByTestId('account-history-table');
// One column per displayed genre, one row per closed day/month, newest first.
async function expectColumn(p:Page,genre:string,values:number[]){
 await expect(table(p).locator(`tbody td[data-genre="${genre}"]`)).toHaveText(values.map(money));
}
async function expectWindow(p:Page,snapshot:Snapshot,window:'days'|'months',mode:'sales'|'expenditures'|'balance'){
 const values=window==='days'?snapshot.daysAgo:snapshot.monthsAgo,zero=values.map(()=>0);
 await expect(table(p)).toHaveAttribute('data-mode',mode);
 await expectColumn(p,rail,mode==='expenditures'?zero:values);
 await expectColumn(p,subsidiaries,mode==='sales'?zero:mode==='expenditures'?values:values.map(v=>-v));
 await expectColumn(p,road,zero);
}

test('P8-07 histories: EN owner and JA narrow observer read exact P8-02 windows across April 1, with reconnect and restart',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(150000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  const {save,before,after}=seed();
  await sessions.replaceSave(owner,Buffer.from(JSON.stringify(save)),'P8-02 fiscal-year ledger');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await openPanel(page,'accounts');await openPanel(peer,'accounts','ja');
  const panel=page.getByTestId('account-summary'),peerPanel=peer.getByTestId('account-summary');

  // Launchers on the sales report open the source windows as views of this panel.
  await panel.getByRole('button',{name:en.accountPast30Days,exact:true}).click();
  await expect(page.getByTestId('account-history-title')).toHaveText(en.accountDaysTitle);
  await expect(page.getByTestId('account-history-back')).toBeFocused();
  await expect(page.getByRole('radio',{name:en.accountSales,exact:true})).toBeChecked();
  await expect(table(page).locator('thead th')).toHaveText([en.accountPeriod,en.accountGenreRail,en.accountGenreRoad,en.accountGenreSubsidiaries]);
  await expect(table(page).locator('tbody th')).toHaveText(Array.from({length:31},(_,i)=>i?en.accountDaysAgo.replace('{count}',String(i+1)):en.accountOneDayAgo));
  // Y2-03-31 23:59 equals the 23:00 snapshot: no midnight in between.
  await expectWindow(page,before,'days','sales');
  await page.getByRole('radio',{name:en.accountBalance,exact:true}).check();
  await expectWindow(page,before,'days','balance');
  // Back (and Escape) closes the history and returns focus to its launcher.
  await page.keyboard.press('Escape');
  await expect(panel.getByRole('button',{name:en.accountPast30Days,exact:true})).toBeFocused();
  await expect(page.getByTestId('account-table')).toBeVisible();
  await panel.getByRole('button',{name:en.accountPast12Months,exact:true}).click();
  await expect(page.getByTestId('account-history-title')).toHaveText(en.accountMonthsTitle);
  await expect(page.getByRole('radio',{name:en.accountSales,exact:true})).toBeChecked();
  await expect(table(page).locator('tbody th')).toHaveText(Array.from({length:12},(_,i)=>i?en.accountMonthsAgo.replace('{count}',String(i+1)):en.accountOneMonthAgo));
  await expectWindow(page,before,'months','sales');
  await peerPanel.getByRole('button',{name:ja.accountPast12Months,exact:true}).click();
  await expect(peer.getByTestId('account-history-title')).toHaveText(ja.accountMonthsTitle);
  await expectWindow(peer,before,'months','sales');

  // One Step through the shell: Y2-04-01 00:00. Both peers refresh on the
  // lazy rollover: the March month closes and the fiscal year resets.
  await sessions.minute(owner,()=>page.locator('.transport .step').click(),'midnight, March month end and April 1');
  for(const p of [page,peer])await expect(p.getByTestId('account-observed')).toHaveAttribute('data-minute',String(minute('Y2-04-01 00:00')));
  await expectWindow(page,after,'months','sales');
  await page.getByRole('radio',{name:en.accountExpenditures,exact:true}).check();
  await expectWindow(page,after,'months','expenditures');
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/account-history-months-en.png`});
  await page.getByTestId('account-history-back').click();
  await expect(panel.getByRole('button',{name:en.accountPast12Months,exact:true})).toBeFocused();
  await panel.getByRole('button',{name:en.accountPast30Days,exact:true}).click();
  await expectWindow(page,after,'days','sales');

  // JA observer: source labels, keyboard radios and a per-history genre list.
  await expectWindow(peer,after,'months','sales');
  await expect(table(peer).locator('tbody th').first()).toHaveText(ja.accountOneMonthAgo);
  await expect(table(peer).locator('tbody th').nth(11)).toHaveText('12ヶ月前');
  await peer.getByRole('radio',{name:ja.accountSales,exact:true}).focus();
  await peer.keyboard.press('ArrowRight');
  await expect(peer.getByRole('radio',{name:ja.accountExpenditures,exact:true})).toBeChecked();
  await expectWindow(peer,after,'months','expenditures');
  await peer.keyboard.press('ArrowRight');
  await expectWindow(peer,after,'months','balance');
  await peerPanel.getByRole('button',{name:ja.accountEditGenres,exact:true}).click();
  const editor=peer.getByTestId('account-genre-editor');
  await editor.getByLabel(ja.accountGenresSelected).selectOption(road);
  await editor.getByRole('button',{name:ja.accountGenreRemove,exact:true}).click();
  await editor.getByLabel(ja.accountGenresSelected).selectOption(subsidiaries);
  await editor.getByRole('button',{name:ja.accountGenreUp,exact:true}).click();
  await editor.getByRole('button',{name:ja.accountGenresOk,exact:true}).click();
  await expect(table(peer).locator('thead th')).toHaveText([ja.accountPeriod,ja.accountGenreSubsidiaries,ja.accountGenreRail]);
  const width=await peerPanel.evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));
  expect(width.scroll).toBeLessThanOrEqual(width.client);
  await table(peer).scrollIntoViewIfNeeded();
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/account-history-ja-observer.png`});
  // The sales report and the 30-day history keep their own lists.
  await peer.keyboard.press('Escape');
  await expect(peerPanel.getByRole('button',{name:ja.accountPast12Months,exact:true})).toBeFocused();
  await expect(peerPanel.getByTestId('account-table').locator('tbody th')).toHaveText([ja.accountGenreRail,ja.accountGenreRoad,ja.accountGenreSubsidiaries]);
  await peerPanel.getByRole('button',{name:ja.accountPast30Days,exact:true}).click();
  await expect(table(peer).locator('thead th')).toHaveCount(4);
  await expectWindow(peer,after,'days','sales');

  // Reconnect: a reloaded observer reads the same windows and keeps its list.
  await peer.reload();await ready(peer,'ja');
  await openPanel(peer,'accounts','ja');
  await peerPanel.getByRole('button',{name:ja.accountPast12Months,exact:true}).click();
  await expect(table(peer).locator('thead th')).toHaveText([ja.accountPeriod,ja.accountGenreSubsidiaries,ja.accountGenreRail]);
  await expectColumn(peer,rail,after.monthsAgo);await expectColumn(peer,subsidiaries,after.monthsAgo.map(()=>0));

  // Restart: the shared ledger reopens exactly.
  await restartWorldServer(worldServer);
  for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:p===page?'':'observer-test'}})).ok()).toBe(true);
  await page.reload();await peer.reload();await ready(page);await ready(peer,'ja');
  await openPanel(page,'accounts');await openPanel(peer,'accounts','ja');
  await panel.getByRole('button',{name:en.accountPast12Months,exact:true}).click();
  await expectWindow(page,after,'months','sales');
  await page.getByTestId('account-history-back').click();
  await panel.getByRole('button',{name:en.accountPast30Days,exact:true}).click();
  await page.getByRole('radio',{name:en.accountBalance,exact:true}).check();
  await expectWindow(page,after,'days','balance');
  await peerPanel.getByRole('button',{name:ja.accountPast12Months,exact:true}).click();
  await expectColumn(peer,rail,after.monthsAgo);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
