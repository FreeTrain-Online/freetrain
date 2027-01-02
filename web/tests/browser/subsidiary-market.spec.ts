import {readFileSync} from 'node:fs';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,ready,setGameSpeed,stepClock} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// SubsidiaryMarketWindowTests writes the world and its lists before and after the
// listing step (FREETRAIN_SUBSIDIARY_MARKET_OUTPUT): owned fixed companies 1 and 5,
// listed companies 2 (fixed) and 4 (half, newest), unlisted variable company 3,
// which one Step lists through its seeded `subsidiaries` draw.
const save=readFileSync('tests/fixtures/subsidiary-market-v16.json');
type Row={structureId:string;listed:boolean;owned:boolean;listedMinute:string|null;marketPrice:string;profit:string;sales:string;cost:string};
type Lists={sell:Row[];buy:Row[]};
const initial:Lists=JSON.parse(readFileSync('tests/fixtures/subsidiary-market-v16.json.market.json','utf8'));
const stepped:Lists=JSON.parse(readFileSync('tests/fixtures/subsidiary-market-v16.json.stepped.json','utf8'));
const company=(id:string)=>[...initial.sell,...initial.buy,...stepped.buy].find(r=>r.structureId===id)!;
const money=(v:string)=>{const n=BigInt(v);return `${n<0n?'-':''}¥${(n<0n?-n:n).toLocaleString('en-US')}`;};
const contentVersion='mixed-railway-content-1';

const table=(p:Page)=>p.getByTestId('market-table');
async function expectRows(p:Page,rows:Row[]){
 await expect.poll(()=>table(p).locator('tbody tr').evaluateAll(e=>e.map(r=>r.getAttribute('data-company')))).toEqual(rows.map(r=>r.structureId));
 for(const r of rows){
  const tr=table(p).locator(`tr[data-company="${r.structureId}"]`);
  await expect(tr.locator('[data-column="price"]')).toHaveText(money(r.marketPrice));
  await expect(tr.locator('[data-column="profit"]')).toHaveText(money(r.profit));
  await expect(tr.locator('[data-column="sales"]')).toHaveText(money(r.sales));
  await expect(tr.locator('[data-column="cost"]')).toHaveText(money(r.cost));
  await expect(tr.locator('[data-column="name"]')).not.toBeEmpty();
 }
}
async function mode(p:Page,m:'sell'|'buy'){
 await p.getByTestId(`market-mode-${m}`).click();
 await expect(p.getByTestId(`market-mode-${m}`)).toHaveAttribute('aria-checked','true');
}
const choose=(p:Page,id:string)=>table(p).locator(`tr[data-company="${id}"] input[type="radio"]`).check();
async function quote(p:Page,id:string){
 const s=await state(p);
 const query={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,expectedContentVersion:contentVersion,subject:'subsidiary',id};
 const reviewed=await p.request.post(compatibilityURL('/api/economy/preview',[contentVersion]),{data:query});
 expect(reviewed.ok(),await reviewed.text()).toBe(true);
 return {query,price:(await reviewed.json()).amount as string,worldEpoch:s.worldEpoch};
}
const download=async(p:Page)=>(await (await p.request.get('/api/saves/download')).json()).mixed;

test('a property sale stays open past the server quote lifetime and confirms at the reviewed price',async({page,sessions})=>{
 test.setTimeout(90000);
 const owner=await sessions.observe(page,'owner');
 await page.goto('/');await ready(page);
 await sessions.replaceSave(owner,save,'property sale in a running world');
 await openPanel(page,'market');await choose(page,'1');await page.getByTestId('market-inspect').click();
 await page.getByTestId('market-trade').click();
 const price=company('1').marketPrice;
 await expect(page.getByTestId('market-review-price')).toHaveText(money(price));
 const start=BigInt((await state(page)).tick);
 await setGameSpeed(page,8);
 await expect.poll(async()=>BigInt((await state(page)).tick)-start,{timeout:60000}).toBeGreaterThan(720n);
 await expect(page.getByTestId('market-review-price')).toHaveText(money(price));
 await owner.acceptedAction(()=>page.getByTestId('market-confirm').click());
 await expect(page.getByTestId('market-status')).toHaveText(texts[0].marketSold);
 const sales=(await download(page)).accounts.transactions.filter((t:{operation:string})=>t.operation==='subsidiarySell');
 expect(sales).toHaveLength(1);
 expect(sales[0].revenue).toBe(price);
});

test('P8-10 subsidiary market: EN Owner and JA narrow Operator buy and sell with stale-quote and role checks, live peers and checkpoint restart',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(180000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const operatorContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const observerContext=await browser.newContext({baseURL});
 const operator=await operatorContext.newPage(),observer=await observerContext.newPage();
 for(const p of [operator,observer])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,save,'P8-10 subsidiary market world');
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator'),observerSession=await sessions.observe(observer,'observer');
  await operator.goto('/');await ready(operator,'ja');await observer.goto('/');await ready(observer);
  await operatorSession.ready();await observerSession.ready();
  const before=await download(page);

  // The window opens on 自社 (own companies) for every role, newest listing first in 他社.
  await openPanel(page,'market');await openPanel(operator,'market','ja');await openPanel(observer,'market');
  for(const p of [page,operator,observer]){
   await expect(p.getByTestId('market-mode-sell')).toHaveAttribute('aria-checked','true');
   await expectRows(p,initial.sell);
  }
  await expect(page.getByTestId('market-mode-sell')).toHaveText('My properties');
  await expect(page.getByTestId('market-mode-buy')).toHaveText('For sale');
  await expect(page.getByTestId('market-observed')).toContainText('annual estimates');
  await expect(table(page).locator('thead th')).toHaveText([en.marketName,en.marketPrice,en.marketProfit,en.marketSales,en.marketCost]);
  await expect(table(operator).locator('thead th')).toHaveText([ja.marketName,ja.marketPrice,ja.marketProfit,ja.marketSales,ja.marketCost]);
  await expect(operator.getByTestId('market-mode-sell')).toHaveText(ja.marketOwnCompanies);
  await expect(operator.getByTestId('market-mode-buy')).toHaveText(ja.marketOtherCompanies);
  await expect(table(page).locator('tr[data-company="5"] [data-column="location"]')).toHaveText('44, 40, 2');
  // Keyboard: the mode radios move with the arrow keys.
  await page.getByTestId('market-mode-sell').focus();await page.keyboard.press('ArrowRight');
  await expect(page.getByTestId('market-mode-buy')).toBeFocused();
  await expect(page.getByTestId('market-mode-buy')).toHaveAttribute('aria-checked','true');
  await expectRows(page,initial.buy);
  for(const p of [operator,observer])await mode(p,'buy');
  await expectRows(operator,initial.buy);

  // Go to frames the owner on the local map only; nothing is sent or changed.
  const canvas=page.locator('canvas.world-canvas');
  await expect(page.getByTestId('market-go')).toBeDisabled();
  await choose(page,'2');
  const camera=await canvas.getAttribute('data-camera');
  await page.getByTestId('market-go').click();
  await expect(canvas).not.toHaveAttribute('data-camera',camera!);
  const atTwo=await canvas.getAttribute('data-camera');
  await choose(page,'4');await page.getByTestId('market-go').click();
  await expect(canvas).not.toHaveAttribute('data-camera',atTwo!);
  expect((await state(page)).revision).toBe((await state(observer)).revision);

  // Observers inspect but cannot trade; the server refuses their command too.
  await choose(observer,'2');
  await expect(observer.getByTestId('market-trade')).toHaveText(en.marketBuy);
  await expect(observer.getByTestId('market-trade')).toBeDisabled();
  await expect(observer.getByTestId('market-observer')).toHaveText(en.marketObserverHint);
  const watched=await quote(observer,'2');
  const denied=await observerSession.command({type:'command',requestId:'p8-10-observer',expectedWorldEpoch:watched.worldEpoch,
   payload:{kind:'tradeSubsidiary',query:watched.query,action:'buy',expectedPrice:watched.price}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');

  // The Owner reviews company 2; a raw quote is held for the server-side check.
  const held=await quote(page,'2');
  expect(held.price).toBe(company('2').marketPrice);
  await choose(page,'2');await page.getByTestId('market-trade').click();
  const review=page.getByTestId('market-review');
  await expect(review).toHaveAttribute('data-action','buy');
  await expect(page.getByTestId('market-review-price')).toHaveText(money(company('2').marketPrice));
  await expect(page.getByTestId('market-confirm')).toBeFocused();
  await expect(page.getByTestId('market-review-name')).toHaveText(await table(page).locator('tr[data-company="2"] [data-column="name"]').innerText());

  // The JA Operator buys it first (touch, narrow sheet).
  await choose(operator,'2');
  await expect(operator.getByTestId('market-trade')).toHaveText(ja.marketBuy);
  await operator.getByTestId('market-trade').tap();
  await expect(operator.getByTestId('market-review-price')).toHaveText(money(company('2').marketPrice));
  await expect(operator.getByTestId('market-confirm')).toHaveText(ja.marketConfirmBuy);
  const cash=BigInt((await state(page)).cash);
  await operatorSession.acceptedAction(()=>operator.getByTestId('market-confirm').tap());
  await expect(operator.getByTestId('market-status')).toHaveText(ja.marketBought);
  await expect(operator.getByTestId('market-review')).toHaveCount(0);
  expect(BigInt((await state(page)).cash)).toBe(cash-BigInt(company('2').marketPrice));
  const width=await operator.getByTestId('subsidiary-market').evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));
  expect(width.scroll).toBeLessThanOrEqual(width.client);
  await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/subsidiary-market-ja-operator.png`});

  // The Owner's open review is stale and books nothing; the held quote is refused.
  await expect(review).toHaveCount(0);
  await expect(page.getByTestId('market-status')).toHaveText(en.marketStale);
  const stale=await owner.command({type:'command',requestId:'p8-10-stale',expectedWorldEpoch:held.worldEpoch,
   payload:{kind:'tradeSubsidiary',query:held.query,action:'buy',expectedPrice:held.price}});
  expect(stale.type==='rejected'&&stale.code).toBe('staleRevision');

  // Every peer's lists follow: 2 left 他社 and joined 自社.
  const owned2={...company('2'),owned:true,listed:false,listedMinute:null};
  for(const p of [page,operator,observer])await expectRows(p,initial.buy.filter(r=>r.structureId!=='2'));
  for(const p of [page,operator,observer])await mode(p,'sell');
  for(const p of [page,operator,observer])await expectRows(p,[initial.sell[0],owned2,initial.sell[1]]);

  // The EN Owner sells company 1: Escape and Cancel discard the review; Confirm sells.
  const journal=(await download(page)).accounts.transactions.length;
  await choose(page,'1');
  await expect(page.getByTestId('market-trade')).toHaveText(en.marketSell);
  await page.getByTestId('market-trade').click();
  await expect(page.getByTestId('market-review-price')).toHaveText(money(company('1').marketPrice));
  await page.keyboard.press('Escape');
  await expect(review).toHaveCount(0);await expect(page.getByTestId('subsidiary-market')).toBeVisible();
  await expect(page.getByTestId('market-trade')).toBeFocused();
  await page.getByTestId('market-trade').click();await page.getByTestId('market-cancel').click();
  await expect(review).toHaveCount(0);
  expect((await download(page)).accounts.transactions.length).toBe(journal);
  await page.getByTestId('market-trade').click();
  await expect(page.getByTestId('market-confirm')).toHaveText(en.marketConfirmSell);
  const sold=BigInt((await state(page)).cash);
  await owner.acceptedAction(()=>page.getByTestId('market-confirm').click());
  await expect(page.getByTestId('market-status')).toHaveText(en.marketSold);
  expect(BigInt((await state(page)).cash)).toBe(sold+BigInt(company('1').marketPrice));
  const after=await download(page);
  expect(after.accounts.transactions.length).toBe(journal+1);
  const receipt=after.accounts.transactions.at(-1);
  expect([receipt.operation,receipt.genre,receipt.revenue,receipt.expenditure]).toStrictEqual(
   ['subsidiarySell','{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}',company('1').marketPrice,'0']);
  for(const p of [page,operator,observer])await expectRows(p,[owned2,initial.sell[1]]);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/subsidiary-market-en-owner.png`});

  // The city inspector shows subsidiary ownership and market value.
  await choose(page,'2');await page.getByTestId('market-inspect').click();
  await expect(page.getByTestId('city-ownership')).toHaveText(en.cityOwnedByCompany);
  await expect(page.getByTestId('city-subsidiary')).toHaveText(en.citySubsidiaryOwned);
  await expect(page.getByRole('button',{name:en.citySellProperty,exact:true})).toBeEnabled();
  await expect(page.getByTestId('city-market-price')).toHaveText(money(company('2').marketPrice));
  await mode(operator,'buy');await choose(operator,'4');await operator.getByTestId('market-inspect').tap();
  await expect(operator.getByTestId('city-subsidiary')).toHaveText(ja.citySubsidiaryOnSale);
  await expect(operator.getByTestId('city-subsidiary')).toHaveAttribute('data-owned','false');
  // Development protection alone does not make the half-tile building ours (ECON-D008).
  await expect(operator.getByTestId('city-ownership')).toHaveAttribute('data-owned','false');
  await expect(operator.getByTestId('city-ownership')).toHaveText(ja.cityUnowned);
  await expect(operator.getByTestId('city-market-price')).toHaveText(money(company('4').marketPrice));
  await operator.getByRole('button',{name:ja.cityBuyProperty,exact:true}).tap();
  await expect(operator.getByTestId('market-review-price')).toHaveText(money(company('4').marketPrice));
  await operator.getByTestId('market-cancel').tap();
  await expect(operator.getByTestId('city-subsidiary')).toHaveText(ja.citySubsidiaryOnSale);

  // One shell Step reprices company 3, which enters 他社 newest first on every peer.
  await openPanel(page,'market');await openPanel(operator,'market','ja');
  for(const p of [page,operator,observer])await mode(p,'buy');
  await sessions.minute(owner,()=>stepClock(page),'company 3 listed');
  const listed=stepped.buy.filter(r=>r.structureId!=='2');
  expect(listed.map(r=>r.structureId)).toStrictEqual(['3','4']);
  for(const p of [page,operator,observer])await expectRows(p,listed);
  const reopened=await download(page);
  expect(reopened.economy.subsidiaries.listed.map((l:{structureId:string})=>l.structureId)).toStrictEqual(['4','3']);
  expect(before.economy.subsidiaries.listed.map((l:{structureId:string})=>l.structureId)).toStrictEqual(['2','4']);

  // Checkpoint restart: ownership, listings, prices and the journal reopen exactly.
  await sessions.restartCheckpoint(worldServer,[{session:owner},{session:operatorSession,secret:'operator-test'},{session:observerSession,secret:'observer-test'}],'market restart');
  await ready(page);await ready(operator,'ja');await ready(observer);
  await assertExact(await download(page),reopened,'market world reopens exactly');
  await openPanel(page,'market');await openPanel(operator,'market','ja');
  await expectRows(page,[owned2,initial.sell[1]]);await expectRows(operator,[owned2,initial.sell[1]]);
  await mode(page,'buy');await mode(operator,'buy');
  await expectRows(page,listed);await expectRows(operator,listed);
  // Both peers inspect a listed property. The Observer can only read its price.
  await openPanel(observer,'market');await mode(observer,'buy');
  for(const p of [page,observer]){
   await choose(p,'4');await p.getByTestId('market-inspect').click();
   await expect(p.getByTestId('market-trade')).toHaveText(en.cityBuyProperty);
  }
  await expect(observer.getByTestId('market-trade')).toBeDisabled();
  const action=page.getByTestId('market-trade');
  await action.click();await expect(page.getByTestId('market-confirm')).toBeFocused();
  await expect(page.getByRole('button',{name:en.cityRemove,exact:true})).toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(action).toBeFocused();await expect(review).toHaveCount(0);
  await expect(page.getByRole('button',{name:en.cityRemove,exact:true})).toBeVisible();
  await action.click();
  await expect(page.getByTestId('market-review-price')).toHaveText(money(company('4').marketPrice));
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/inspector-property-review.png`});
  await owner.acceptedAction(()=>page.getByTestId('market-confirm').click());
  await expect(page.getByTestId('market-status')).toHaveText(en.marketBought);
  await expect(page.getByTestId('city-ownership')).toHaveText(en.cityOwnedByCompany);
  await expect(action).toHaveText(en.citySellProperty);
  await expect(observer.getByTestId('market-trade')).toHaveText(en.citySellProperty);
  await expect(observer.getByTestId('market-trade')).toBeDisabled();
  await action.click();await expect(page.getByTestId('market-confirm')).toHaveText(en.marketConfirmSell);
  await owner.acceptedAction(()=>page.getByTestId('market-confirm').click());
  await expect(page.getByTestId('market-status')).toHaveText(en.marketSold);
  await expect(page.getByTestId('city-subsidiary')).toHaveText(en.citySubsidiaryNotForSale);
  await expect(action).toHaveText(en.cityBuyProperty);await expect(action).toBeDisabled();
  expect(errors).toEqual([]);
 }finally{await operatorContext.close();await observerContext.close();}
});
