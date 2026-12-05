import {readFileSync} from 'node:fs';
import {restartWorldServer} from './session.ts';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,liveRescues,openPanel,ready} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const E10='10000000000',E11='100000000000',E12='1000000000000';

// The P8-05 economy fixture (a stadium on host 5) with funds lowered to
// 5,000,000: the journal is replayed from a lower initial cash, so the next
// 10,000,000 reinforce/PR spend is a forced deficit.
function lowFunds(){
 const save=JSON.parse(readFileSync('tests/fixtures/economy-v14.json','utf8'));
 const accounts=save.mixed.accounts;const drop=14_665_500_000n;
 accounts.initialCash=String(BigInt(accounts.initialCash)-drop);
 for(const t of accounts.transactions)t.cashAfter=String(BigInt(t.cashAfter)-drop);
 expect(accounts.transactions.at(-1).cashAfter).toBe('5000000');
 return Buffer.from(JSON.stringify(save));
}
const settings=(p:Page)=>p.getByTestId('bankruptcy-settings');
const radio=(p:Page,value:string)=>p.getByTestId(`bankruptcy-increment-${value}`);
// An Operator (a mutating role) reinforces the stadium: 10,000,000 SoccerTeam spend.
async function invest(p:Page,requestId:string){
 const s=await state(p);
 const query={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,expectedContentVersion:'mixed-railway-content-1',subject:'stadium',id:'5'};
 const reviewed=await p.request.post(compatibilityURL('/api/economy/preview',['mixed-railway-content-1']),{data:query});
 expect(reviewed.ok(),await reviewed.text()).toBe(true);
 return {type:'command' as const,requestId,expectedWorldEpoch:s.worldEpoch,payload:{kind:'investStadium' as const,query,action:'reinforce',expectedCost:'10000000'}};
}

test('P8-08 bankruptcy: Owner-only shared increment, per-browser message, exact top-ups and notices for peers, stale drafts and restart',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(180000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const observerContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const operatorContext=await browser.newContext({baseURL});
 const peer=await observerContext.newPage(),operator=await operatorContext.newPage();
 for(const p of [peer,operator])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,lowFunds(),'P8-05 economy at 5,000,000');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator');
  await peer.goto('/');await ready(peer,'ja');await operator.goto('/');await ready(operator);await operatorSession.ready();

  // Source defaults: 10,000,000,000 and the message on. Only the Owner may apply.
  await openPanel(page,'settings');await openPanel(peer,'settings','ja');await openPanel(operator,'settings');
  await expect(settings(page).getByRole('heading')).toHaveText(en.bankruptcySettings);
  await expect(radio(page,E10)).toBeChecked();await expect(radio(page,E10)).toBeEnabled();
  await expect(settings(page).getByTestId('bankruptcy-message')).toBeChecked();
  await expect(settings(page).getByRole('radio')).toHaveCount(3);
  await expect(settings(page).locator('label.choice')).toHaveText(['¥10,000,000,000','¥100,000,000,000','¥1,000,000,000,000']);
  for(const [p,t] of [[peer,ja],[operator,en]] as const){
   await expect(radio(p,E10)).toBeChecked();await expect(radio(p,E11)).toBeDisabled();
   await expect(settings(p).getByTestId('bankruptcy-owner-only')).toHaveText(t.bankruptcyOwnerOnly);
   await expect(settings(p).getByRole('button',{name:t.bankruptcyApply,exact:true})).toBeDisabled();
  }
  await expect(settings(peer).getByText(ja.bankruptcyIncrement,{exact:true})).toBeVisible();
  await expect(settings(peer).getByText(ja.bankruptcyShowMessage,{exact:true})).toBeVisible();
  // The server refuses non-Owners and unoffered values without changing anything.
  const denied=await operatorSession.command({type:'command',requestId:'p8-08-operator',expectedWorldEpoch:(await state(page)).worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E10,increment:E11}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');
  const unoffered=await owner.command({type:'command',requestId:'p8-08-unoffered',expectedWorldEpoch:(await state(page)).worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E10,increment:'50000000000'}});
  expect(unoffered.type==='rejected'&&unoffered.code).toBe('invalidInput');

  // The Owner applies 100,000,000,000 through the panel; both peers follow.
  await radio(page,E11).check();
  await owner.acceptedAction(()=>settings(page).getByRole('button',{name:en.bankruptcyApply,exact:true}).click());
  await expect(settings(page).getByTestId('bankruptcy-status')).toHaveText(en.bankruptcyApplied);
  for(const p of [page,peer,operator])await expect(radio(p,E11)).toBeChecked();
  expect((await state(page)).mixed.bankruptcyIncrement).toBe(E11);

  // A stale draft: the Owner picks 10^12, the rule changes elsewhere (a raw Owner
  // command), and the panel refuses to apply until Cancel shows the current value.
  await radio(page,E12).check();
  const elsewhere=await owner.command({type:'command',requestId:'p8-08-elsewhere',expectedWorldEpoch:(await state(page)).worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E11,increment:E10}});
  expect(elsewhere.type).toBe('accepted');
  await expect(settings(page).getByTestId('bankruptcy-stale')).toHaveText(en.bankruptcyStale);
  await expect(settings(page).getByRole('button',{name:en.bankruptcyApply,exact:true})).toBeDisabled();
  await expect(radio(page,E12)).toBeChecked();await expect(radio(peer,E10)).toBeChecked();
  await settings(page).getByRole('button',{name:en.bankruptcyCancel,exact:true}).click();
  await expect(radio(page,E10)).toBeChecked();await expect(settings(page).getByTestId('bankruptcy-stale')).toHaveCount(0);
  // The draft survives closing and reopening Settings.
  await radio(page,E11).check();await openPanel(page,'help');await openPanel(page,'settings');
  await expect(radio(page,E11)).toBeChecked();
  await owner.acceptedAction(()=>settings(page).getByRole('button',{name:en.bankruptcyApply,exact:true}).click());
  for(const p of [page,peer])await settings(p).scrollIntoViewIfNeeded();
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/bankruptcy-settings-en.png`});
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/bankruptcy-settings-ja-observer.png`});

  // Forced deficit: 5,000,000 - 10,000,000 < 0, one 10^11 top-up. Every peer
  // shows one notice for the booking; top-ups never count as sales.
  const receipt=await operatorSession.command(await invest(operator,'p8-08-reinforce'));
  expect(receipt.type).toBe('accepted');
  const after=await state(page),journal=(await (await page.request.get('/api/saves/download')).json()).mixed.accounts;
  expect(after.cash).toBe(String(5_000_000n-10_000_000n+100_000_000_000n));
  const reinforce=journal.transactions.at(-1);
  await assertExact(after.mixed.rescues,[{sequence:reinforce.sequence,absoluteMinute:reinforce.absoluteMinute,operation:'stadiumReinforce',
   genre:'{2669F15B-66F2-4c77-8A48-1A20783EB9F5}',topUps:'1',increment:E11,cashAfter:'99995000000'}],'one 10^11 rescue receipt');
  await assertExact(after.mixed.rescues,liveRescues(journal),'receipts derive from the saved journal');
  const notice=(p:Page)=>p.getByTestId('bankruptcy-notices').locator('.bankruptcy-notice');
  await expect(notice(page)).toHaveCount(1);
  await expect(notice(page)).toContainText('Bankrupt. Funds were increased to continue: 1 × ¥100,000,000,000 (¥100,000,000,000) for a Soccer team payment. Funds are now ¥99,995,000,000.');
  await expect(notice(peer)).toHaveCount(1);
  await expect(notice(peer)).toContainText('破産しました。お金を増やして続行します');
  await expect(notice(peer)).toContainText('1回');await expect(notice(operator)).toHaveCount(1);
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/bankruptcy-notice-ja-observer.png`});
  // Dismissal is local; the Observer's narrow layout keeps the map usable.
  await notice(page).getByRole('button',{name:en.bankruptcyDismiss,exact:true}).click();
  await expect(notice(page)).toHaveCount(0);await expect(notice(peer)).toHaveCount(1);
  const box=await notice(peer).boundingBox();expect(box!.width).toBeLessThanOrEqual(430);
  // Not hidden by the open bottom-sheet panel: the notice is the hit target.
  await expect(notice(peer)).toBeInViewport();
  expect(await notice(peer).evaluate(e=>{const r=e.getBoundingClientRect();return e.contains(document.elementFromPoint(r.left+r.width/2,r.top+r.height/2));})).toBe(true);
  await expect(settings(peer)).toBeVisible();
  // No second rescue: the funds now cover the next spend, and no notice repeats.
  expect((await operatorSession.command(await invest(operator,'p8-08-again'))).type).toBe('accepted');
  await expect(notice(peer)).toHaveCount(1);await expect(notice(page)).toHaveCount(0);

  // The Observer turns its message off (this browser only). After a world
  // replacement at 10^12, the Owner is notified and the Observer is not.
  await settings(peer).getByTestId('bankruptcy-message').uncheck();
  await expect(notice(peer)).toHaveCount(0);
  await sessions.replaceSave(owner,lowFunds(),'second deficit world');
  await ready(page);await ready(peer,'ja');await ready(operator);
  await openPanel(page,'settings');await expect(radio(page,E10)).toBeChecked();
  await radio(page,E12).check();
  await owner.acceptedAction(()=>settings(page).getByRole('button',{name:en.bankruptcyApply,exact:true}).click());
  expect((await operatorSession.command(await invest(operator,'p8-08-reinforce-e12'))).type).toBe('accepted');
  await expect(notice(page)).toHaveCount(1);await expect(notice(page)).toContainText('1 × ¥1,000,000,000,000');
  await expect(notice(operator)).toHaveCount(1);
  await openPanel(peer,'settings','ja');await expect(settings(peer).getByTestId('bankruptcy-message')).not.toBeChecked();
  await expect(radio(peer,E12)).toBeChecked();await expect(notice(peer)).toHaveCount(0);
  const saved=await (await page.request.get('/api/saves/download')).json();
  expect(saved.mixed.accounts.bankruptcyIncrement).toBe(E12);
  const rescued=saved.mixed.accounts.transactions.at(-1);
  expect([rescued.topUps,rescued.cashAfter,rescued.expenditure]).toStrictEqual(['1','999995000000','10000000']);

  // Restart: the shared increment and journal reopen exactly; history is not
  // re-announced; each browser keeps its message preference.
  await restartWorldServer(worldServer);
  for(const [p,secret] of [[page,''],[peer,'observer-test'],[operator,'operator-test']] as const)
   expect((await p.request.post('/api/access',{data:{secret}})).ok()).toBe(true);
  await page.reload();await peer.reload();await ready(page);await ready(peer,'ja');
  await assertExact((await (await page.request.get('/api/saves/download')).json()).mixed.accounts,saved.mixed.accounts,'accounts reopen exactly');
  await openPanel(page,'settings');await openPanel(peer,'settings','ja');
  await expect(radio(page,E12)).toBeChecked();await expect(radio(peer,E12)).toBeChecked();
  await expect(settings(peer).getByTestId('bankruptcy-message')).not.toBeChecked();
  await expect(settings(page).getByTestId('bankruptcy-message')).toBeChecked();
  await expect(notice(page)).toHaveCount(0);await expect(notice(peer)).toHaveCount(0);
  await assertExact((await state(page)).mixed.rescues,liveRescues(saved.mixed.accounts),'receipts reopen with their increment');
  expect(errors).toEqual([]);
 }finally{await observerContext.close();await operatorContext.close();}
});
