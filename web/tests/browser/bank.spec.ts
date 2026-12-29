import {readFileSync} from 'node:fs';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,ready,stepClock} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// BankCounterWindowTests writes the world and its counter quote at the fixture
// minute (Thu Y4-03-06 16:58, open) and after two Steps (17:00, closed until Fri
// 09:00): loans 2 (3 yr, 2,000,000; its 30-day warning runs at 16:59) and 4
// (1 yr, 1,000,000); deposits 1 (3 yr, 1,000,000, renewing) and 3 (5 yr,
// 500,000, ending at maturity).
const save=readFileSync('tests/fixtures/bank-v16.json');
type Instrument={id:string;amountToday:string;amountDue:string};
type Counter={status:string;nextOpening:string;debtLimit:string;totalDebt:string;loans:Instrument[];deposits:Instrument[]};
const counter:Counter=JSON.parse(readFileSync('tests/fixtures/bank-v16.json.counter.json','utf8'));
const closedCounter:Counter=JSON.parse(readFileSync('tests/fixtures/bank-v16.json.closed.json','utf8'));
const money=(v:string|bigint)=>{const n=BigInt(v);return `${n<0n?'-':''}¥${(n<0n?-n:n).toLocaleString('en-US')}`;};
const contentVersion='mixed-railway-content-1',others='{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}';
const download=async(p:Page)=>(await (await p.request.get('/api/saves/download')).json()).mixed;

// Exact bankbook columns (BankbookListHelper) for the fixture instruments.
const loanColumns:Record<string,string[]>={
 '2':['4/4/5',money(2_000_000n),'6.00%',money(360_000n),'1/4/5',money(2_000_000n),money(2_360_000n)],
 '4':['5/3/3',money(1_000_000n),'5.00%',money(49_999n),'4/3/3',money(1_000_000n),money(1_049_999n)]};
const depositColumns=(remark:string[])=>({
 '1':['4/4/3',money(1_000_000n),'0.75%','1/4/3',remark[0],money(1_005_000n),money(1_022_500n)],
 '3':['6/4/5',money(500_000n),'1.25%','1/4/5',remark[1],money(502_500n),money(531_250n)]} as Record<string,string[]>);
async function expectRows(p:Page,testid:string,ids:string[],columns?:Record<string,string[]>){
 const table=p.getByTestId(testid);
 await expect.poll(()=>table.locator('tbody tr').evaluateAll(e=>e.map(r=>r.getAttribute('data-id')))).toEqual(ids);
 for(const [id,cells] of Object.entries(columns??{}))
  await expect(table.locator(`tr[data-id="${id}"] td[data-column]`)).toHaveText(cells);
}
async function tab(p:Page,name:string){
 await p.getByTestId(`bank-tab-${name}`).click();
 await expect(p.getByTestId(`bank-tab-${name}`)).toHaveAttribute('aria-selected','true');
}
async function quote(p:Page){
 const s=await state(p);
 const query={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,expectedContentVersion:contentVersion,subject:'bank',id:'1'};
 const reviewed=await p.request.post(compatibilityURL('/api/economy/preview',[contentVersion]),{data:query});
 expect(reviewed.ok(),await reviewed.text()).toBe(true);
 return {query,worldEpoch:s.worldEpoch,body:await reviewed.json()};
}

test('P8-12 bank counter and bankbook: EN Owner and JA narrow Operator borrow, repay, deposit and cancel with closed hours, limit and stale-quote checks, the loan warning, peers and checkpoint restart',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(240000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const operatorContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const observerContext=await browser.newContext({baseURL});
 const operator=await operatorContext.newPage(),observer=await observerContext.newPage();
 for(const p of [operator,observer])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,save,'P8-12 bank world');
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator'),observerSession=await sessions.observe(observer,'observer');
  await operator.goto('/');await ready(operator,'ja');await observer.goto('/');await ready(observer);
  await operatorSession.ready();await observerSession.ready();
  const initialCash=BigInt((await state(page)).cash);

  // The bankbook (負債と預金) lists both instruments with the source columns on every peer.
  for(const [p,l] of [[page,'en'],[operator,'ja'],[observer,'en']] as const)await openPanel(p,'bankbook',l);
  await expect(page.getByTestId('bankbook-status')).toHaveAttribute('data-status','open');
  await expect(page.getByTestId('bankbook-status')).toHaveText(en.bankOpen);
  await expect(operator.getByTestId('bankbook-status')).toHaveText(ja.bankOpen);
  for(const p of [page,operator,observer])await expectRows(p,'bankbook-loans',['2','4'],loanColumns);
  await expect(page.getByTestId('bankbook-loans').locator('thead th')).toHaveText(
   [en.bankLoanDue,en.bankLoanPrincipal,en.bankRate,en.bankInterestAtMaturity,en.bankLoanStart,en.bankAmountToday,en.bankAmountDue]);
  await expect(operator.getByTestId('bankbook-loans').locator('thead th')).toHaveText(
   [ja.bankLoanDue,ja.bankLoanPrincipal,ja.bankRate,ja.bankInterestAtMaturity,ja.bankLoanStart,ja.bankAmountToday,ja.bankAmountDue]);
  await expect(page.getByTestId('bankbook-total-debt')).toHaveText(money(counter.totalDebt));
  // Keyboard: the 借入金/定期預金 tabs move with the arrow keys.
  await page.getByTestId('bankbook-tab-loans').focus();await page.keyboard.press('ArrowRight');
  await expect(page.getByTestId('bankbook-tab-deposits')).toBeFocused();
  await expectRows(page,'bankbook-deposits',['1','3'],depositColumns([en.bankRenew,en.bankCancelAtDue]));
  await operator.getByTestId('bankbook-tab-deposits').tap();
  await expectRows(operator,'bankbook-deposits',['1','3'],depositColumns([ja.bankRenew,ja.bankCancelAtDue]));
  for(const [id,i] of [['1',0],['3',1]] as const)
   expect(counter.deposits[i]).toStrictEqual({id,amountToday:String(BigInt(depositColumns([])[id][5].replace(/[¥,]/g,''))),amountDue:String(BigInt(depositColumns([])[id][6].replace(/[¥,]/g,'')))});

  // 銀行窓口 opens the counter from the bankbook; the counter shows funds, debt, limit and rates.
  await page.getByTestId('bankbook-counter').click();
  await expect(page.getByTestId('bank-counter')).toBeVisible();
  await expect(page.getByTestId('bank-status')).toHaveText(en.bankOpen);
  // The logo stands in the window, and the tabs run along the bottom under a list whose columns all fit.
  await expect.poll(()=>page.getByTestId('bank-logo').evaluate(i=>(i as HTMLImageElement).naturalWidth)).toBe(32);
  const list=page.getByTestId('bank-loan-table').locator('..');
  expect(await list.evaluate(e=>e.scrollWidth<=e.clientWidth)).toBe(true);
  const listBox=(await list.boundingBox())!,tabsBox=(await page.getByTestId('bank-tab-borrow').boundingBox())!;
  expect(tabsBox.y).toBeGreaterThanOrEqual(listBox.y+listBox.height);
  await expect(page.getByTestId('bank-total-debt')).toHaveText(money(counter.totalDebt));
  await expect(page.getByTestId('bank-cash')).toHaveText(money(initialCash));
  await expect(page.getByTestId('bank-limit')).toHaveText(money(counter.debtLimit));
  for(const [y,r] of [[1,'5%'],[3,'6%'],[5,'7%']] as const)await expect(page.getByTestId(`bank-loan-rate-${y}`)).toHaveText(r);
  await expect(page.getByTestId('bank-tab-borrow')).toHaveAttribute('aria-selected','true');
  await openPanel(operator,'bank','ja');await openPanel(observer,'bank');
  await expect(operator.getByTestId('bank-tab-borrow')).toHaveText(ja.bankTabBorrow);
  await expect(operator.getByTestId('bank-action-borrow')).toHaveText(ja.bankBorrow);

  // Observers see the counter but cannot transact; the server refuses them too.
  await expect(observer.getByTestId('bank-action-borrow')).toBeDisabled();
  await expect(observer.getByTestId('bank-observer')).toHaveText(en.bankObserverHint);
  const watched=await quote(observer);
  const denied=await observerSession.command({type:'command',requestId:'p8-12-observer',expectedWorldEpoch:watched.worldEpoch,
   payload:{kind:'borrowBank',query:watched.query,years:1,amount:'1000'}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');

  // The JA Operator reviews MAX for one year; a raw quote is held for the server check.
  const held=await quote(page);
  expect(held.body.bank).toStrictEqual({...counter,terms:held.body.bank.terms});
  await operator.getByTestId('bank-loan-max').tap();
  await expect(operator.getByTestId('bank-amount-borrow')).toHaveValue(counter.debtLimit);
  await operator.getByTestId('bank-action-borrow').tap();
  await expect(operator.getByTestId('bank-review-amount')).toHaveText(money(counter.debtLimit));
  await expect(operator.getByTestId('bank-confirm')).toHaveText(ja.bankConfirmBorrow);

  // The EN Owner borrows 3,000,000 for five years: term, rate, interest and due amount before Confirm.
  await page.getByTestId('bank-loan-term-5').check();
  await page.getByTestId('bank-amount-borrow').fill('3000000');
  await page.getByTestId('bank-action-borrow').click();
  await expect(page.getByTestId('bank-review')).toHaveAttribute('data-kind','borrow');
  await expect(page.getByTestId('bank-review-term')).toHaveText('5 yr');
  await expect(page.getByTestId('bank-review-rate')).toHaveText('7%');
  await expect(page.getByTestId('bank-review-amount')).toHaveText(money(3_000_000n));
  await expect(page.getByTestId('bank-review-interest')).toHaveText(money(1_050_000n));
  await expect(page.getByTestId('bank-review-due-amount')).toHaveText(money(4_050_000n));
  await expect(page.getByTestId('bank-review-due')).toHaveText('9/3/6');
  await expect(page.getByTestId('bank-confirm')).toBeFocused();
  await owner.acceptedAction(()=>page.getByTestId('bank-confirm').click());
  await expect(page.getByTestId('bank-message')).toHaveText(en.bankBorrowed);
  expect(BigInt((await state(page)).cash)).toBe(initialCash+3_000_000n);
  let journal=(await download(page)).accounts.transactions;
  expect([journal.at(-1).operation,journal.at(-1).genre,journal.at(-1).revenue]).toStrictEqual(['bankBorrow',others,'3000000']);
  // The Operator's review is stale (the limit moved); the held quote is refused at the server.
  await expect(operator.getByTestId('bank-review')).toHaveCount(0);
  await expect(operator.getByTestId('bank-message')).toHaveText(ja.bankStale);
  const stale=await owner.command({type:'command',requestId:'p8-12-stale',expectedWorldEpoch:held.worldEpoch,
   payload:{kind:'borrowBank',query:held.query,years:1,amount:'1000'}});
  expect(stale.type==='rejected'&&stale.code).toBe('staleRevision');
  const limitAfter=BigInt(counter.debtLimit)-3_000_000n;
  for(const p of [page,operator,observer])await expect(p.getByTestId('bank-limit')).toHaveText(money(limitAfter));
  for(const p of [page,operator,observer])await expect(p.getByTestId('bank-total-debt')).toHaveText(money(6_000_000n));
  await expectRows(observer,'bank-loan-table',['2','4','5']);

  // Limit: more than the limit is clamped with the source message; the server refuses an unclamped request.
  await operator.getByTestId('bank-amount-borrow').fill('9999999999');
  await operator.getByTestId('bank-action-borrow').tap();
  await expect(operator.getByTestId('bank-clamped')).toHaveText(ja.bankClampLoan);
  await expect(operator.getByTestId('bank-review-amount')).toHaveText(money(limitAfter));
  await operator.getByTestId('bank-cancel').tap();
  await expect(operator.getByTestId('bank-review')).toHaveCount(0);
  const over=await quote(operator);
  const refused=await operatorSession.command({type:'command',requestId:'p8-12-limit',expectedWorldEpoch:over.worldEpoch,
   payload:{kind:'borrowBank',query:over.query,years:1,amount:String(limitAfter+1n)}});
  expect(refused.type==='rejected'&&refused.code).toBe('operationUnavailable');
  const width=await operator.getByTestId('bank-counter').evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));
  expect(width.scroll).toBeLessThanOrEqual(width.client);

  // The JA Operator deposits 25% of funds for three years (0.75%); all funds would be clamped.
  await operator.getByTestId('bank-tab-deposit').tap();
  await operator.getByTestId('bank-amount-deposit').fill('99999999999999');
  await operator.getByTestId('bank-action-deposit').tap();
  await expect(operator.getByTestId('bank-clamped')).toHaveText(ja.bankClampDeposit);
  await operator.getByTestId('bank-cancel').tap();
  const funds=BigInt((await state(operator)).cash),quarter=funds*25n/100n;
  await operator.getByTestId('bank-deposit-25').tap();
  await expect(operator.getByTestId('bank-amount-deposit')).toHaveValue(String(quarter));
  await operator.getByTestId('bank-deposit-term-3').check();
  await operator.getByTestId('bank-action-deposit').tap();
  await expect(operator.getByTestId('bank-review-rate')).toHaveText('0.75%');
  await expect(operator.getByTestId('bank-review-interest')).toHaveText(money(BigInt(Math.trunc(Number(quarter)*0.0075*3))));
  await operatorSession.acceptedAction(()=>operator.getByTestId('bank-confirm').tap());
  await expect(operator.getByTestId('bank-message')).toHaveText(ja.bankDeposited);
  expect(BigInt((await state(page)).cash)).toBe(funds-quarter);
  await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/bank-counter-ja-operator.png`});

  // The EN Owner repays: nothing selected gives the source message; loans 4 and 5
  // take 1,500,000 in list order (4 in full, 5 in part); Escape and Cancel book nothing.
  await tab(page,'repay');
  await page.getByTestId('bank-amount-repay').fill('1500000');
  await page.getByTestId('bank-action-repay').click();
  await expect(page.getByTestId('bank-message')).toHaveText(en.bankSelectRows);
  await page.getByTestId('bank-repay-table-pick-5').check();await page.getByTestId('bank-repay-table-pick-4').check();
  await page.getByTestId('bank-repay-max').click();
  await expect(page.getByTestId('bank-amount-repay')).toHaveValue('4000000');
  await page.getByTestId('bank-amount-repay').fill('1500000');
  await page.getByTestId('bank-action-repay').click();
  const review=page.getByTestId('bank-review');
  await expect(review.locator('[data-loan]')).toHaveText([`5/3/3${money(1_000_000n)} ${en.bankRepayFull}`,`9/3/6${money(500_000n)} ${en.bankRepayPartial}`]);
  journal=(await download(page)).accounts.transactions;
  await page.keyboard.press('Escape');
  await expect(review).toHaveCount(0);await expect(page.getByTestId('bank-counter')).toBeVisible();
  await expect(page.getByTestId('bank-action-repay')).toBeFocused();
  await page.getByTestId('bank-action-repay').click();await page.getByTestId('bank-cancel').click();
  await expect(review).toHaveCount(0);
  expect((await download(page)).accounts.transactions.length).toBe(journal.length);
  await page.getByTestId('bank-action-repay').click();
  await owner.acceptedAction(()=>page.getByTestId('bank-confirm').click());
  await expect(page.getByTestId('bank-message')).toHaveText(en.bankRepaid);
  const repaid=(await download(page)).accounts.transactions.slice(journal.length);
  expect(repaid.map((t:{operation:string;expenditure:string})=>[t.operation,t.expenditure])).toStrictEqual([['bankRepay','1000000'],['bankRepay','500000']]);
  expect(repaid[0].worldRevision).toBe(repaid[1].worldRevision);
  // ECON-D035: the closing repayment recalculates (2,360,000 + 4,050,000), the partial one decrements.
  for(const p of [page,operator,observer])await expect(p.getByTestId('bank-total-debt')).toHaveText(money(5_910_000n));
  await openPanel(observer,'bankbook');
  await expectRows(observer,'bankbook-loans',['2','5'],{'2':loanColumns['2'],
   '5':['9/3/6',money(2_500_000n),'7.00%',money(875_000n),'4/3/6',money(2_500_000n),money(3_375_000n)]});
  await openPanel(observer,'bank');

  // Cancel deposit 1 now (current interest 5,000 of 22,500 at maturity) and mark the Operator's at maturity.
  await tab(page,'cancel');
  await page.getByTestId('bank-cancel-table-pick-1').check();
  await expect(page.getByTestId('bank-interest-now')).toHaveText(money(5_000n));
  await expect(page.getByTestId('bank-interest-due')).toHaveText(money(22_500n));
  expect(await page.getByTestId('bank-cancel-table').locator('..').evaluate(e=>e.scrollWidth<=e.clientWidth)).toBe(true);
  await page.getByTestId('bank-action-cancelNow').click();
  await expect(page.getByTestId('bank-review-amount')).toHaveText(money(1_005_000n));
  const beforeCancel=BigInt((await state(page)).cash);
  await owner.acceptedAction(()=>page.getByTestId('bank-confirm').click());
  expect(BigInt((await state(page)).cash)).toBe(beforeCancel+1_005_000n);
  journal=(await download(page)).accounts.transactions;
  expect([journal.at(-1).operation,journal.at(-1).genre,journal.at(-1).revenue]).toStrictEqual(['bankDepositCancel',others,'1005000']);
  await page.getByTestId('bank-cancel-table-pick-6').check();
  await page.getByTestId('bank-action-cancelAtMaturity').click();
  await expect(page.getByTestId('bank-confirm')).toHaveText(en.bankConfirmCancelAtMaturity);
  await owner.acceptedAction(()=>page.getByTestId('bank-confirm').click());
  await expect(page.getByTestId('bank-message')).toHaveText(en.bankCancelledAtMaturity);
  expect((await download(page)).accounts.transactions.length).toBe(journal.length);
  await operator.getByTestId('bank-tab-cancel').tap();
  await expect(operator.getByTestId('bank-cancel-table').locator('tr[data-id="6"] [data-column="remarks"]')).toHaveText(ja.bankCancelAtDue);
  await expectRows(operator,'bank-cancel-table',['3','6']);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/bank-counter-en-owner.png`});

  // One Step (16:59): loan 2's 30-day warning is one non-blocking notice on every peer.
  const notice=(p:Page)=>p.getByTestId('bank-notice');
  await expect(notice(page)).toHaveCount(0);
  await sessions.minute(owner,()=>stepClock(page),'loan warning');
  await expect(notice(page).locator('span')).toHaveText(en.bankLoanWarning.replace('{date}','4/4/5'));
  await expect(notice(operator).locator('span')).toHaveText(ja.bankLoanWarning.replace('{date}','4/4/5'));
  await expect(notice(observer)).toHaveCount(1);
  await expect(notice(operator)).toBeInViewport();
  await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/bank-notice-ja-operator.png`});
  await notice(page).getByRole('button',{name:en.bankruptcyDismiss,exact:true}).click();
  await expect(notice(page)).toHaveCount(0);await expect(notice(observer)).toHaveCount(1);
  await expect(page.getByTestId('bank-counter')).toBeVisible();

  // An open review when the counter closes (17:00) is withdrawn; every peer shows
  // the next opening; a fresh quote is refused at the server.
  await tab(page,'borrow');await page.getByTestId('bank-loan-term-1').check();
  await page.getByTestId('bank-amount-borrow').fill('1000000');
  await page.getByTestId('bank-action-borrow').click();
  await expect(page.getByTestId('bank-review')).toBeVisible();
  await sessions.minute(owner,()=>stepClock(page),'counter closes');
  await expect(page.getByTestId('bank-review')).toHaveCount(0);
  await expect(page.getByTestId('bank-message')).toHaveText(en.bankWait);
  for(const [p,t] of [[page,en],[operator,ja],[observer,en]] as const){
   await expect(p.getByTestId('bank-status')).toHaveText(t.bankClosed);
   await expect(p.getByTestId('bank-opening')).toHaveAttribute('data-minute',closedCounter.nextOpening);
   await expect(p.getByTestId('bank-wait')).toHaveText(t.bankWait);
  }
  await expect(page.getByTestId('bank-opening')).toContainText('(in 16 h 0 min)');
  await expect(operator.getByTestId('bank-opening')).toContainText('（あと16時間0分）');
  await expect(page.getByTestId('bank-action-borrow')).toBeDisabled();
  await operator.getByTestId('bank-tab-cancel').tap();
  await expect(operator.getByTestId('bank-action-cancelNow')).toBeDisabled();
  const late=await quote(page);
  expect([late.body.reason,late.body.bank.status,late.body.bank.nextOpening]).toStrictEqual(['operationUnavailable','closed',closedCounter.nextOpening]);
  const after=await owner.command({type:'command',requestId:'p8-12-closed',expectedWorldEpoch:late.worldEpoch,
   payload:{kind:'borrowBank',query:late.query,years:1,amount:'1000000'}});
  expect(after.type==='rejected'&&after.code).toBe('operationUnavailable');
  await openPanel(operator,'bankbook','ja');
  await expect(operator.getByTestId('bankbook-status')).toContainText(ja.bankClosed);

  // Checkpoint restart: the bank reopens exactly; the warning is history, not news.
  const reopened=await download(page);
  await sessions.restartCheckpoint(worldServer,[{session:owner},{session:operatorSession,secret:'operator-test'},{session:observerSession,secret:'observer-test'}],'bank restart');
  await ready(page);await ready(operator,'ja');await ready(observer);
  await assertExact(await download(page),reopened,'bank world reopens exactly');
  await openPanel(page,'bankbook');await openPanel(operator,'bankbook','ja');
  for(const p of [page,operator])await expectRows(p,'bankbook-loans',['2','5']);
  await page.getByTestId('bankbook-tab-deposits').click();
  await expectRows(page,'bankbook-deposits',['3','6']);
  await expect(page.getByTestId('bankbook-status')).toHaveAttribute('data-status','closed');
  for(const p of [page,operator,observer])await expect(notice(p)).toHaveCount(0);
  expect(errors).toEqual([]);
 }finally{await operatorContext.close();await observerContext.close();}
});

test('STRETCH-STEPPED-INPUT bank amounts step by their first digit: EN keyboard and mouse hold, JA narrow touch, limits and no command',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(120000);const [en,ja]=texts;
 const narrow=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:360,height:780},isMobile:true,hasTouch:true});
 const operator=await narrow.newPage();
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);await sessions.replaceSave(owner,save,'stepped input bank world');
  const revision=(await state(page)).revision;
  await openPanel(page,'bank');
  const input=page.getByRole('spinbutton',{name:en.bankLoanAmount,exact:true});
  await expect(input).toHaveAttribute('id','bank-amount-borrow');
  const up=page.getByRole('button',{name:en.amountIncrease.replace('{field}',en.bankLoanAmount),exact:true});
  const down=page.getByRole('button',{name:en.amountDecrease.replace('{field}',en.bankLoanAmount),exact:true});
  await expect(down).toBeDisabled();
  // Keyboard: first-digit steps, the next power of ten, and no Tab stop on the step buttons.
  await input.focus();
  for(const [key,value] of [['ArrowUp','1000000'],['ArrowUp','2000000'],['PageUp','10000000'],['ArrowUp','20000000'],['ArrowDown','10000000'],['ArrowDown','9000000'],['PageDown','1000000'],['ArrowDown','0']]){
   await page.keyboard.press(key);await expect(input).toHaveValue(value);
  }
  await page.keyboard.press('Tab');await expect(page.getByTestId('bank-loan-max')).toBeFocused();
  // Typing is untouched until a step, which rounds to the next even amount.
  await input.fill('1500000');await expect(input).toHaveAttribute('aria-valuetext',money(1_500_000n));
  await up.click();await expect(input).toHaveValue('2000000');
  // MAX is the debt limit; up stops there and does not lower a larger typed amount.
  await page.getByTestId('bank-loan-max').click();await expect(up).toBeDisabled();
  await down.click();await expect(input).toHaveValue('4000000000');
  await up.click();await expect(input).toHaveValue(counter.debtLimit);
  await input.fill('9999999999');await expect(up).toBeDisabled();
  // Holding repeats, stops on release and does not add the release's click.
  await input.fill('0');await up.hover();await page.mouse.down();
  await expect.poll(async()=>BigInt(await input.inputValue())).toBeGreaterThan(3_000_000n);
  await page.mouse.up();const stopped=await input.inputValue();
  await page.evaluate(()=>new Promise(r=>setTimeout(r,400)));
  await expect(input).toHaveValue(stopped);
  // A step withdraws an open review, as typing does, and a review still follows the stepped amount.
  await input.fill('2000000');await page.getByTestId('bank-action-borrow').click();
  await expect(page.getByTestId('bank-review-amount')).toHaveText(money(2_000_000n));
  await up.click();await expect(page.getByTestId('bank-review')).toHaveCount(0);await expect(input).toHaveValue('3000000');
  // Repay is bounded by the selected loans: nothing to step to until one is picked.
  await tab(page,'repay');await expect(page.getByTestId('bank-amount-repay-up')).toBeDisabled();
  await page.getByTestId('bank-repay-table-pick-2').check();
  for(const value of ['1000000','2000000']){await page.getByTestId('bank-amount-repay-up').click();await expect(page.getByTestId('bank-amount-repay')).toHaveValue(value);}
  await expect(page.getByTestId('bank-amount-repay-up')).toBeDisabled();
  await tab(page,'borrow');
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stepped-input-en.png`});

  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  await operator.goto('/');await ready(operator,'ja');await openPanel(operator,'bank','ja');
  for(const [name,label] of [['borrow',ja.bankLoanAmount],['repay',ja.bankRepayAmount],['deposit',ja.bankDepositAmount]] as const){
   await tab(operator,name);
   const plus=operator.getByRole('button',{name:ja.amountIncrease.replace('{field}',label),exact:true});
   if(name==='repay')await operator.getByTestId('bank-repay-table-pick-2').check();
   await plus.tap();await plus.tap();
   const field=operator.getByTestId(`bank-amount-${name}`);await expect(field).toHaveValue('2000000');
   const box=(await plus.boundingBox())!;expect(Math.min(box.width,box.height)).toBeGreaterThanOrEqual(44);
   // Stepping by touch does not open the keyboard, and the longest amount fits.
   await expect(field).not.toBeFocused();
   if(name!=='repay')await field.fill('15000000000');
   expect(await field.evaluate(e=>e.scrollWidth<=e.clientWidth)).toBe(true);
   expect(await operator.getByTestId('bank-counter').evaluate(e=>e.scrollWidth<=e.clientWidth)).toBe(true);
   await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stepped-input-ja-${name}.png`});
  }
  // The longer English labels leave room for the longest amounts too.
  await page.setViewportSize({width:360,height:780});
  for(const [name,longest] of [['borrow','5000000000'],['repay','5000000000'],['deposit','15000000000']] as const){
   await tab(page,name);const field=page.getByTestId(`bank-amount-${name}`);await field.fill(longest);
   await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stepped-input-en-narrow-${name}.png`});
   expect(await field.evaluate(e=>e.scrollWidth<=e.clientWidth),name).toBe(true);
  }
  expect((await state(page)).revision).toBe(revision);
 }finally{await narrow.close();}
});
