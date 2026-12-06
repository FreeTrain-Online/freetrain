import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {openPanel,ready} from './browser-helpers.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// BalanceSheetTests writes the mixed-economy world (FREETRAIN_BALANCE_SHEET_OUTPUT):
// funds, one deposit, holdings in 1801 and 1802, owned subsidiaries 1 (fixed) and 3
// (half), four land parcels, two 3-car trains and one loan, at Monday 12:59 with the
// stock market open. doc/parity/economy-balance-sheet.json is the independent
// prediction (scripts/economy-balance-sheet.py) for that save and one Step later,
// when the 13:00 update reprices the holdings.
const save=readFileSync('tests/fixtures/balance-sheet-v14.json');
type Line={amount:string;count:number};
type Sheet={minute:number;cash:string;deposits:Line;securities:Line;subsidiaries:Line;land:Line;trains:Line;assets:string;loans:Line;liabilities:string;net:string};
const record:{sheets:{open:Sheet;stepped:Sheet}}=JSON.parse(readFileSync('../doc/parity/economy-balance-sheet.json','utf8'));
const money=(v:string)=>{const n=BigInt(v);return `${n<0n?'-':''}¥${(n<0n?-n:n).toLocaleString('en-US')}`;};
const assets=['deposits','securities','subsidiaries','land','trains'] as const;
const labels={deposits:'balanceDeposits',securities:'balanceSecurities',subsidiaries:'balanceSubsidiaries',land:'balanceLand',trains:'balanceTrains'} as const;
const counts={deposits:'balanceCountInstruments',securities:'balanceCountCompanies',subsidiaries:'balanceCountCompanies',land:'balanceCountParcels',trains:'balanceCountTrains'} as const;
const count=(t:Record<string,string>,key:string,n:number)=>t[key].replace('{count}',String(n));

async function expectSheet(p:Page,t:Record<string,string>,s:Sheet){
 const panel=p.getByTestId('balance-sheet');
 await expect(p.getByTestId('balance-observed')).toHaveAttribute('data-minute',String(s.minute));
 await expect(panel).toHaveAttribute('aria-busy','false');
 const a=p.getByTestId('balance-assets');
 await expect(a.locator('thead th')).toHaveText(t.balanceAssets);
 await expect(p.getByTestId('balance-total-assets')).toHaveText(money(s.assets));
 await expect(a.locator('tbody tr')).toHaveCount(6);
 await expect(a.locator('tr[data-line="cash"] th')).toHaveText(t.balanceCash);
 await expect(a.locator('tr[data-line="cash"] td')).toHaveText(money(s.cash));
 for(const k of assets){
  const row=a.locator(`tr[data-line="${k}"]`);
  await expect(row.locator('th')).toHaveText(t[labels[k]]+count(t,counts[k],s[k].count));
  await expect(row.locator('td')).toHaveText(money(s[k].amount));
 }
 const l=p.getByTestId('balance-liabilities');
 await expect(l.locator('thead th')).toHaveText(t.balanceLiabilities);
 await expect(p.getByTestId('balance-total-liabilities')).toHaveText(money(s.liabilities));
 await expect(l.locator('tr[data-line="loans"] th')).toHaveText(t.balanceLoans+count(t,'balanceCountInstruments',s.loans.count));
 await expect(l.locator('tr[data-line="loans"] td')).toHaveText(money(s.loans.amount));
 await expect(p.getByTestId('balance-net')).toHaveText(money(s.net));
}

test('P8-21 balance sheet: EN Owner and JA narrow Observer read the independently predicted sheet, live across the 13:00 stock update',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(150000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,save,'P8-21 balance sheet world');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');

  // Both roles open the read-only sheet from the Game menu; it is labelled as an
  // adaptation and offers no command.
  await openPanel(page,'balance');await openPanel(peer,'balance','ja');
  await expect(page.locator('#primary-panel h2')).toHaveText(en.balanceSheet);
  await expect(page.getByTestId('balance-adaptation')).toHaveText(en.balanceAdaptation);
  await expect(peer.getByTestId('balance-adaptation')).toHaveText(ja.balanceAdaptation);
  await expectSheet(page,en,record.sheets.open);
  await expectSheet(peer,ja,record.sheets.open);
  await expect(page.getByTestId('balance-sheet').getByRole('button')).toHaveCount(0);
  await expect(page.getByTestId('balance-sheet')).toContainText(en.balanceSheetHelp);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/balance-sheet-en.png`});

  // One shell Step reaches 13:00: the stock update reprices the holdings, so the
  // securities line, both totals and the net move on every peer; nothing else does.
  await sessions.minute(owner,()=>page.locator('.transport .step').click(),'13:00 stock update');
  await expectSheet(page,en,record.sheets.stepped);
  await expectSheet(peer,ja,record.sheets.stepped);
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/balance-sheet-ja-narrow.png`});

  // ECON-D041: the loans line is the sales report's Borrowings.
  await openPanel(page,'accounts');
  await expect(page.getByTestId('account-debts')).toHaveText(money(record.sheets.stepped.loans.amount));
  await expect(page.getByTestId('account-cash')).toHaveText(money(record.sheets.stepped.cash));
  // Escape closes the sheet; reopening reads it again.
  await openPanel(peer,'accounts','ja');await openPanel(peer,'balance','ja');
  await expectSheet(peer,ja,record.sheets.stepped);
  await peer.keyboard.press('Escape');
  await expect(peer.getByTestId('balance-sheet')).toHaveCount(0);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
