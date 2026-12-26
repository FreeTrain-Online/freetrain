import {readFileSync} from 'node:fs';
import {restartWorldServer} from './session.ts';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,liveRescues,openPanel,ready} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const E10='10000000000',E11='100000000000',E12='1000000000000';

// The P8-05 economy fixture (a stadium on host 5) with funds lowered to
// 5,000,000: the journal is replayed from a lower initial cash, so the next
// 10,000,000 reinforce/PR spend is a forced deficit.
function lowFunds(){
 const save=JSON.parse(readFileSync('tests/fixtures/economy-v16.json','utf8'));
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

test('P8-08 bankruptcy: Owner-only shared increment applied on choice, exact top-ups and notices for peers, and restart',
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

  // Source default: 10,000,000,000. Only the Owner may change it. Owner direction 8 December: the source's
  // show-message switch is not ported (every rescue is announced), and a choice applies at once, with no
  // Apply or Cancel.
  await openPanel(page,'settings');await openPanel(peer,'settings','ja');await openPanel(operator,'settings');
  await expect(settings(page).getByRole('heading')).toHaveText(en.bankruptcySettings);
  await expect(radio(page,E10)).toBeChecked();await expect(radio(page,E10)).toBeEnabled();
  await expect(settings(page).getByRole('checkbox')).toHaveCount(1);await expect(settings(page).getByRole('button')).toHaveCount(0);
  await expect(settings(page).getByRole('radio')).toHaveCount(3);
  await expect(settings(page).locator('fieldset label.choice')).toHaveText(['¥10,000,000,000','¥100,000,000,000','¥1,000,000,000,000']);
  for(const [p,t] of [[peer,ja],[operator,en]] as const){
   await expect(radio(p,E10)).toBeChecked();await expect(radio(p,E11)).toBeDisabled();
   await expect(settings(p).getByTestId('bankruptcy-owner-only')).toHaveText(t.bankruptcyOwnerOnly);
  }
  await expect(settings(peer).getByText(ja.bankruptcyIncrement,{exact:true})).toBeVisible();
  // The server refuses non-Owners and unoffered values without changing anything.
  const denied=await operatorSession.command({type:'command',requestId:'p8-08-operator',expectedWorldEpoch:(await state(page)).worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E10,increment:E11}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');
  const unoffered=await owner.command({type:'command',requestId:'p8-08-unoffered',expectedWorldEpoch:(await state(page)).worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E10,increment:'50000000000'}});
  expect(unoffered.type==='rejected'&&unoffered.code).toBe('invalidInput');

  // The Owner chooses 100,000,000,000 in the panel, which applies it; both peers follow.
  await owner.acceptedAction(()=>radio(page,E11).check());
  await expect(settings(page).getByTestId('bankruptcy-status')).toHaveText(en.bankruptcyApplied);
  for(const p of [page,peer,operator])await expect(radio(p,E11)).toBeChecked();
  expect((await state(page)).mixed.bankruptcyIncrement).toBe(E11);

  // A change made elsewhere (a raw Owner command) shows at once; the next choice applies against it,
  // and the applied amount is what Settings shows after closing and reopening.
  const elsewhere=await owner.command({type:'command',requestId:'p8-08-elsewhere',expectedWorldEpoch:(await state(page)).worldEpoch,
   payload:{kind:'configureBankruptcy',expectedIncrement:E11,increment:E10}});
  expect(elsewhere.type).toBe('accepted');
  for(const p of [page,peer])await expect(radio(p,E10)).toBeChecked();
  await owner.acceptedAction(()=>radio(page,E11).check());
  await openPanel(page,'help');await openPanel(page,'settings');
  await expect(radio(page,E11)).toBeChecked();await expect(radio(peer,E11)).toBeChecked();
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

  // After a world replacement at 10^12, every peer is notified again.
  await sessions.replaceSave(owner,lowFunds(),'second deficit world');
  await ready(page);await ready(peer,'ja');await ready(operator);
  await openPanel(page,'settings');await expect(radio(page,E10)).toBeChecked();
  await owner.acceptedAction(()=>radio(page,E12).check());
  expect((await operatorSession.command(await invest(operator,'p8-08-reinforce-e12'))).type).toBe('accepted');
  await expect(notice(page)).toHaveCount(1);await expect(notice(page)).toContainText('1 × ¥1,000,000,000,000');
  await expect(notice(operator)).toHaveCount(1);
  await openPanel(peer,'settings','ja');await expect(radio(peer,E12)).toBeChecked();await expect(notice(peer)).toHaveCount(1);
  const saved=await (await page.request.get('/api/saves/download')).json();
  expect(saved.mixed.accounts.bankruptcyIncrement).toBe(E12);
  const rescued=saved.mixed.accounts.transactions.at(-1);
  expect([rescued.topUps,rescued.cashAfter,rescued.expenditure]).toStrictEqual(['1','999995000000','10000000']);

  // Restart: the shared increment and journal reopen exactly; history is not
  // re-announced.
  await restartWorldServer(worldServer);
  for(const [p,secret] of [[page,''],[peer,'observer-test'],[operator,'operator-test']] as const)
   expect((await p.request.post('/api/access',{data:{secret}})).ok()).toBe(true);
  await page.reload();await peer.reload();await ready(page);await ready(peer,'ja');
  await assertExact((await (await page.request.get('/api/saves/download')).json()).mixed.accounts,saved.mixed.accounts,'accounts reopen exactly');
  await openPanel(page,'settings');await openPanel(peer,'settings','ja');
  await expect(radio(page,E12)).toBeChecked();await expect(radio(peer,E12)).toBeChecked();
  await expect(notice(page)).toHaveCount(0);await expect(notice(peer)).toHaveCount(0);
  await assertExact((await state(page)).mixed.rescues,liveRescues(saved.mixed.accounts),'receipts reopen with their increment');
  expect(errors).toEqual([]);
 }finally{await observerContext.close();await operatorContext.close();}
});

// Hard bankruptcy (owner request, 26 December 2026; not ExAV): with "Continue game after
// bankruptcy" cleared, running out of funds stops the shared game behind a Game Over dialog.
test('hard bankruptcy: the Owner turns continuing off, and every peer sees Game Over until the Owner loads a game or creates a world',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(120000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,lowFunds(),'economy at 5,000,000');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');

  // On by default. Cleared, it applies at once for everyone, and the amount has no use.
  const continues=(p:Page)=>p.getByTestId('bankruptcy-continue');
  await openPanel(page,'settings');await openPanel(peer,'settings','ja');
  await expect(settings(page).getByRole('checkbox',{name:'Continue game after bankruptcy',exact:true})).toBeChecked();
  await expect(continues(peer)).toBeChecked();await expect(continues(peer)).toBeDisabled();
  await owner.acceptedAction(()=>continues(page).uncheck());
  await expect(continues(page)).not.toBeChecked();await expect(continues(page)).toBeEnabled();
  await expect(continues(peer)).not.toBeChecked();
  await expect(radio(page,E10)).toBeDisabled();await expect(radio(page,E10)).toBeChecked();
  await settings(page).scrollIntoViewIfNeeded();
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/hard-bankruptcy-settings-en.png`});
  await owner.acceptedAction(()=>continues(page).check());await expect(radio(page,E10)).toBeEnabled();
  await owner.acceptedAction(()=>continues(page).uncheck());
  await page.reload();await ready(page);await openPanel(page,'settings');await expect(continues(page)).not.toBeChecked();
  const epoch=(await state(page)).worldEpoch;
  expect((await page.request.post('/api/saves/slot1/save?expectedWorldEpoch='+epoch)).ok()).toBe(true);

  // 10,000,000 against funds of 5,000,000. An open panel makes way for the dialog, and Escape does not close it.
  const dialog=(p:Page,t:Record<string,string>)=>p.getByRole('dialog',{name:t.gameOverTitle,exact:true});
  const button=(p:Page,t:Record<string,string>,name:string)=>dialog(p,t).getByRole('button',{name,exact:true});
  expect((await owner.command(await invest(page,'hard-bankruptcy'))).type).toBe('accepted');
  await expect(dialog(page,en)).toBeVisible();await expect(dialog(peer,ja)).toBeVisible();
  await expect(page.locator('.primary-panel')).toHaveCount(0);
  await expect(page.getByTestId('current-funds')).toHaveText('¥0');
  await expect(dialog(page,en).getByRole('button')).toHaveText([en.gameOverLoad,en.newWorld,en.leaveGame]);
  await expect(dialog(peer,ja).getByRole('button')).toHaveText([ja.leaveGame]);
  await expect(dialog(peer,ja).getByTestId('game-over-join-another')).toHaveText(ja.gameOverJoinAnother);
  await expect(dialog(page,en).getByTestId('game-over-join-another')).toHaveCount(0);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/game-over-en.png`});
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/game-over-ja-observer.png`});
  for(let i=0;i<2;i++)await page.keyboard.press('Escape');
  await expect(dialog(page,en)).toBeVisible();
  const over=await state(page);await assertExact([over.cash,over.paused,over.mixed.rescues],['0',true,[]],'no funds, no rescue and a stopped clock');
  const run=await owner.command({type:'command',requestId:'hard-bankruptcy-run',expectedWorldEpoch:epoch,payload:{kind:'run'}});
  expect(run.type==='rejected'&&run.code).toBe('gameOver');
  // A reload does not get around it.
  await page.reload();await expect(dialog(page,en)).toBeVisible();

  // Load game opens Saves; closing it without loading brings the dialog back.
  await button(page,en,en.gameOverLoad).click();
  await expect(dialog(page,en)).toHaveCount(0);await expect(page.locator('.primary-panel h2')).toHaveText(en.saves);
  await closePanel(page);await expect(dialog(page,en)).toBeVisible();
  await button(page,en,en.gameOverLoad).click();
  await page.locator('#save-slot').selectOption('slot1');
  await page.getByRole('button',{name:en.loadGame,exact:true}).click();
  await page.getByRole('button',{name:en.confirmLoad,exact:true}).click();
  await expect(dialog(peer,ja)).toHaveCount(0);await expect(dialog(page,en)).toHaveCount(0);
  await expect.poll(async()=>(await state(page)).cash).toBe('5000000');
  await closePanel(page);await expect(dialog(page,en)).toHaveCount(0);

  // The loaded world keeps the rule. This time, New world: closing it brings the dialog back,
  // and a created world, which starts with the rule off, ends it for both.
  await ready(page);
  const hard=await (await page.request.get('/api/saves/download')).body();
  expect((await owner.command(await invest(page,'hard-bankruptcy-again'))).type).toBe('accepted');
  await button(page,en,en.newWorld).click();
  await expect(dialog(page,en)).toHaveCount(0);await expect(page.locator('.primary-panel h2')).toHaveText(en.newWorld);
  await closePanel(page);await expect(dialog(page,en)).toBeVisible();
  await button(page,en,en.newWorld).click();
  await page.getByRole('button',{name:en.previewWorld,exact:true}).click();
  await page.getByRole('button',{name:en.createWorld,exact:true}).click();
  await page.locator('dialog.decision-dialog').getByRole('button',{name:en.createWorld,exact:true}).click();
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','terrain-state-1');
  await ready(page);await closePanel(page);await expect(dialog(page,en)).toHaveCount(0);await expect(dialog(peer,ja)).toHaveCount(0);
  // An untouched new world reports no funds until it has accounts; the rule must not end it.
  await openPanel(page,'settings');await expect(continues(page)).toBeChecked();
  await owner.acceptedAction(()=>continues(page).uncheck());
  await expect(continues(page)).not.toBeChecked();expect((await state(page)).cash).toBe('15000000000');
  await expect(dialog(page,en)).toHaveCount(0);

  // Back in the hard world, leave.
  await sessions.replaceSave(owner,hard,'hard world again');
  await ready(page);await ready(peer,'ja');
  expect((await owner.command(await invest(page,'hard-bankruptcy-leave'))).type).toBe('accepted');
  await button(peer,ja,ja.leaveGame).tap();await expect(dialog(peer,ja)).toHaveCount(0);
  await expect(peer.locator('.session-dialog')).toBeVisible();
  await button(page,en,en.leaveGame).click();
  await expect(page.locator('.session-dialog')).toBeVisible();await expect(dialog(page,en)).toHaveCount(0);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
