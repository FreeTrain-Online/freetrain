import {readFileSync} from 'node:fs';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page,type WebSocketRoute} from './fixtures.ts';
import {canonicalState as state,openPanel,ready} from './browser-helpers.ts';
import {waitForExact} from './assertions.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// P8-24 uses the committed P8-12 bank world (BankCounterWindowTests: Thu Y4-03-06 16:58, open; loans 2 and 4,
// deposits 1 and 3). The clock never advances: no step, no timing, only commands, receipts and peers.
const baseline=readFileSync('tests/fixtures/bank-v14.json');
const contentVersion='mixed-railway-content-1',E10='10000000000',E11='100000000000';
const money=(v:string|bigint)=>{const n=BigInt(v);return `${n<0n?'-':''}¥${(n<0n?-n:n).toLocaleString('en-US')}`;};
const download=async(p:Page)=>(await (await p.request.get('/api/saves/download')).json()).mixed;
const loanIds=(m:any)=>m.economy.bank.loans.map((l:{id:string})=>l.id);
const borrowings=(m:any)=>m.accounts.transactions.filter((t:{operation:string})=>t.operation==='bankBorrow').length;
async function quote(p:Page){
 const s=await state(p);
 const query={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,expectedContentVersion:contentVersion,subject:'bank',id:'1'};
 const reviewed=await p.request.post(compatibilityURL('/api/economy/preview',[contentVersion]),{data:query});
 expect(reviewed.ok(),await reviewed.text()).toBe(true);
 return {query,worldEpoch:s.worldEpoch};
}
async function rows(p:Page,ids:string[]){
 await expect.poll(()=>p.getByTestId('bank-loan-table').locator('tbody tr').evaluateAll(e=>e.map(r=>r.getAttribute('data-id')))).toEqual(ids);
}

test('P8-24 EN Owner, JA Operator and Observer: a settings draft survives trading, concurrent borrowing, a lost receipt, role denials, cold rejoin and world replacement',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(180000);const [en,ja]=texts;
 const errors:string[]=[];let socket:WebSocketRoute|undefined,lose=false,last:any,commands=0;const receipts:any[]=[];
 // transport-test: Lose the Owner's borrow acknowledgement after server acceptance, then replay its exact receipt.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();socket=server;
  route.onMessage(message=>{const d=JSON.parse(String(message));if(d.payload?.kind==='borrowBank'){commands++;last=d;}server.send(message);});
  server.onMessage(message=>{const d=JSON.parse(String(message));
   if(d.type==='accepted'||d.type==='rejected'){receipts.push(d);if(lose&&d.requestId===last?.requestId){lose=false;server.close();route.close();return;}}
   route.send(message);});
 });
 const operatorContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const observerContext=await browser.newContext({baseURL});
 const operator=await operatorContext.newPage(),observer=await observerContext.newPage();
 for(const p of [page,operator,observer])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const operatorSession=await sessions.observe(operator,'operator');
  await page.goto('/');await ready(page);
  let s=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:baseline})).ok()).toBe(true);
  await ready(page);
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  await operator.goto('/');await ready(operator,'ja');await operatorSession.ready();
  const start=await download(page);expect(loanIds(start)).toEqual(['2','4']);
  const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.dataset.instance='economy-multiplayer');

  // The JA Operator holds a MAX borrow review; the EN Owner holds a bankruptcy-rule draft.
  await openPanel(operator,'bank','ja');
  await operator.getByTestId('bank-loan-max').tap();await operator.getByTestId('bank-action-borrow').tap();
  await expect(operator.getByTestId('bank-review')).toBeVisible();
  await openPanel(page,'settings');
  const rule=page.getByTestId('bankruptcy-settings'),apply=rule.getByRole('button',{name:en.bankruptcyApply,exact:true});
  await page.getByTestId(`bankruptcy-increment-${E11}`).check();await expect(apply).toBeEnabled();

  // The Operator's own trade (a raw borrow on a fresh quote) withdraws its stale review.
  const held=await quote(operator);
  const lent=await operatorSession.command({type:'command',requestId:'p8-24-operator-borrow',expectedWorldEpoch:held.worldEpoch,
   payload:{kind:'borrowBank',query:held.query,years:1,amount:'1000000'}});
  expect(lent.type).toBe('accepted');
  await expect(operator.getByTestId('bank-review')).toHaveCount(0);
  await expect(operator.getByTestId('bank-message')).toHaveText(ja.bankStale);
  // A later command on the same quote is stale, whoever sends it, and books nothing.
  const again=await operatorSession.command({type:'command',requestId:'p8-24-operator-again',expectedWorldEpoch:held.worldEpoch,
   payload:{kind:'borrowBank',query:held.query,years:1,amount:'1000000'}});
  expect(again.type==='rejected'&&again.code).toBe('staleRevision');
  // The rule draft compares values only: unrelated trading keeps it, and the Owner applies it.
  await expect(page.getByTestId('bankruptcy-stale')).toHaveCount(0);await expect(apply).toBeEnabled();
  await expect(page.getByTestId(`bankruptcy-increment-${E11}`)).toBeChecked();
  await apply.click();
  await expect(rule.getByTestId('bankruptcy-status')).toHaveText(en.bankruptcyApplied);
  expect((await state(page)).mixed.bankruptcyIncrement).toBe(E11);
  // Operators cannot change the shared rule by any path.
  s=await state(page);
  const denied=await operatorSession.command({type:'command',requestId:'p8-24-operator-rule',expectedWorldEpoch:s.worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E11,increment:E10}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');
  expect((await state(page)).mixed.bankruptcyIncrement).toBe(E11);

  // The Owner borrows 3,000,000; the acknowledgement is lost after server acceptance.
  await openPanel(page,'bank');
  await page.getByTestId('bank-loan-term-5').check();await page.getByTestId('bank-amount-borrow').fill('3000000');
  await page.getByTestId('bank-action-borrow').click();
  await expect(page.getByTestId('bank-review-amount')).toHaveText(money(3_000_000n));
  const before=await download(page);lose=true;
  await page.getByTestId('bank-confirm').click();
  await expect(page.getByText(en.unresolved).first()).toBeVisible();
  await ready(page);expect(commands).toBe(1);
  const accepted=receipts.find(r=>r.requestId===last.requestId);expect(accepted.type).toBe('accepted');
  // Booked once, on every peer: the two loans are 5 (Operator) and 6 (Owner).
  const applied=await download(page);
  expect(loanIds(applied)).toEqual(['2','4','5','6']);expect(borrowings(applied)-borrowings(before)).toBe(1);
  expect(borrowings(applied)-borrowings(start)).toBe(2);
  await waitForExact(async()=>(await state(operator)).mixed,(await state(page)).mixed,'operator receives the Owner loan');
  // The identical receipt returns the original acceptance; a new request for the same review is stale.
  let count=receipts.length;socket!.send(JSON.stringify(last));await expect.poll(()=>receipts.length).toBe(count+1);
  expect(receipts.at(-1)).toStrictEqual(accepted);
  count=receipts.length;socket!.send(JSON.stringify({...last,requestId:'p8-24-new-request'}));await expect.poll(()=>receipts.length).toBe(count+1);
  expect(receipts.at(-1)).toMatchObject({type:'rejected',code:'staleRevision'});
  expect(borrowings(await download(page))).toBe(borrowings(applied));
  expect(commands).toBe(1);

  // The JA Operator and a cold Observer see exactly the same bank; the Observer cannot write.
  await openPanel(operator,'bank','ja');await rows(operator,['2','4','5','6']);
  await expect(operator.getByTestId('bank-total-debt')).toHaveText(money(BigInt(applied.economy.bank.totalDebt)));
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  const observerSession=await sessions.observe(observer,'observer');
  await observer.goto('/');await ready(observer);await observerSession.ready();
  await openPanel(observer,'bank');await rows(observer,['2','4','5','6']);
  await expect(observer.getByTestId('bank-total-debt')).toHaveText(money(BigInt(applied.economy.bank.totalDebt)));
  await expect(observer.getByTestId('bank-action-borrow')).toBeDisabled();
  const watched=await quote(observer);
  for(const [id,payload] of [['borrow',{kind:'borrowBank',query:watched.query,years:1,amount:'1000'}],
   ['rule',{kind:'configureBankruptcy',expectedIncrement:E11,increment:E10}]] as const){
   const refused=await observerSession.command({type:'command',requestId:'p8-24-observer-'+id,expectedWorldEpoch:watched.worldEpoch,payload} as any);
   expect(refused.type==='rejected'&&refused.code).toBe('notAuthorized');
  }
  expect((await observer.request.get('/api/saves/download')).status()).toBe(403);
  await waitForExact(async()=>(await state(observer)).mixed,(await state(page)).mixed,'observer matches the Owner');
  await observer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/economy-multiplayer-observer.png`});

  // World replacement restores the baseline bank and rule, withdraws the open counter and fences the old receipt.
  s=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:baseline})).ok()).toBe(true);
  const replaced=await sessions.checkpoint(operatorSession,'world replacement');
  expect(BigInt(replaced.worldEpoch)).toBe(BigInt(s.worldEpoch)+1n);
  await expect.poll(async()=>loanIds(await download(page))).toEqual(['2','4']);
  const restored=await download(page);
  expect((await state(page)).mixed.bankruptcyIncrement).toBe(E10);expect(borrowings(restored)).toBe(borrowings(start));
  await waitForExact(async()=>(await state(page)).mixed,replaced.mixed,'owner sees the replacement');
  await openPanel(page,'bank');await rows(page,['2','4']);
  await expect(page.getByTestId('bank-total-debt')).toHaveText(money(BigInt(start.economy.bank.totalDebt)));
  await expect(page.getByTestId('bank-review')).toHaveCount(0);
  await expect(canvas).toHaveAttribute('data-instance','economy-multiplayer');
  count=receipts.length;socket!.send(JSON.stringify(last));await expect.poll(()=>receipts.length).toBe(count+1);
  expect(receipts.at(-1)).toMatchObject({type:'rejected',code:'staleEpoch'});
  expect(loanIds(await download(page))).toEqual(['2','4']);
  expect(errors).toEqual([]);
 }finally{await operatorContext.close();await observerContext.close();}
});
