import { bundledProfilesData } from '../helpers/prepared-content.ts';
import {readFileSync} from 'node:fs';
import {compatibilityURL} from './transport-helpers.ts';
import {test,expect,type Page} from './fixtures.ts';
import {openMenu,openPanel,ready,stepClock} from './browser-helpers.ts';
import type {ObservedSession} from './session.ts';
import {assertExact} from './assertions.ts';
// The news ticker carries market news (OWNER-MARKET-NEWS-TICKER-2026-12-09); the harness hides it by default.
test.use({newsTicker:true});
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// StockMarketWindowTests writes two worlds and the values the journey checks, all
// from production StockTrading: "open" is Monday Y1-04-03 16:58 (open; two Steps
// reach the 17:00 close, next opening Tuesday 09:00) with units of a news company
// and of 1801 bought and partly sold through tradeStock; "night" is the same world
// at 00:59 before the 01:00 update whose economic event names the held company.
const save=readFileSync('tests/fixtures/stock-market-v16.json');
const night=readFileSync('tests/fixtures/stock-market-v16.json.night.json');
type Row={price:number;perShare:number;change:number;inMarket:number;owned:number;book:string;averagePerShare:number;benefitPerShare:number;
 assessed:string;gain:string;buyMax:number;commission5:string;buyTotal5:string;sellTotal5:string};
type Name={kind:string;id:string|null};type News={sequence:string;minute:string;event:string;lines:{key:string;names:Name[]}[]};
const expected:{held:string;other:string;cash:string;closeMinute:number;nextOpening:number;newsMinute:number;companies:Record<string,Row>;news:News[];nightNews:News[];nightNewsCount:number}=
 JSON.parse(readFileSync('tests/fixtures/stock-market-v16.json.expected.json','utf8'));
// Names and messages as the reviewed catalog gives them (ECON-T007, ECON-D039).
const catalog=bundledProfilesData().stockMarket;
const overlay=JSON.parse(readFileSync('../content/localization/fto-bundled/stock-market-en.json','utf8')).entries;
const sourceName=(kind:'company'|'business',id:string)=>(kind==='company'?catalog.companies:catalog.businessTypes).find((x:{id:string})=>x.id===id).name.trim();
const name=(kind:'company'|'business',id:string,l:'en'|'ja')=>l==='ja'?sourceName(kind,id):overlay[`${kind}/${id}/name`].text;
const newsText=(n:News,l:'en'|'ja')=>n.lines.map(line=>{
 const key=`${line.key}/description`,original=catalog.events.flatMap((e:{descriptions:{key:string;text:string}[]})=>e.descriptions).find((d:{key:string})=>d.key===key).text;
 const names=line.names.map(x=>x.kind==='economy'?(l==='ja'?'経済':'Economy'):x.kind==='and'?(l==='ja'?'と':' and '):x.kind==='others'?(l==='ja'?'など':' and others'):name(x.kind as 'company'|'business',x.id!,l)).join('');
 return (l==='ja'?original:overlay[key].text).replace('%target%',names);
});
const money=(v:string|bigint|number)=>{const n=BigInt(v);return `${n<0n?'-':''}¥${(n<0n?-n:n).toLocaleString('en-US')}`;};
const change=(v:number)=>`${v>0?'+':''}${v.toLocaleString('en-US')}`;
const units=(v:number)=>v.toLocaleString('en-US');
const contentVersion='mixed-railway-content-1',others='{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}';
const evidence=(p:Page,file:string)=>p.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${file}.png`});
const typeOf=(id:string)=>catalog.companies.find((c:{id:string})=>c.id===id).type;
const dividend=(c:{dividend:number})=>(c.dividend/100).toLocaleString('en-US',{minimumFractionDigits:2,maximumFractionDigits:2});
const rowIds=(p:Page,table:string)=>p.getByTestId(table).locator('tbody tr').evaluateAll(e=>e.map(r=>r.getAttribute('data-id')));
// An unexpected client error (such as a chart resize loop) is posted as a message box, not thrown.
const noClientError=(p:Page)=>expect(p.locator('[data-testid="message-box"][data-source="client"]')).toHaveCount(0);
const pressed=(p:Page)=>p.locator('.shares-pages [aria-pressed="true"]');
// Both pages are wide enough on a desktop that their company tables do not scroll sideways.
const noSideScroll=async(p:Page,table:string)=>{const w=await p.getByTestId(table).locator('xpath=..').evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));expect(w.scroll,`${table} ${JSON.stringify(w)}`).toBeLessThanOrEqual(w.client);};
const download=async(p:Page)=>(await (await p.request.get('/api/saves/download')).json()).mixed;
// The stock world is too large for a bootstrap snapshot: read each peer's observed session.
// deno-lint-ignore no-explicit-any
const snap=async(session:ObservedSession)=>(await session.ready()) as any;
const cash=async(session:ObservedSession)=>BigInt((await snap(session)).cash);
const companyOf=async(session:ObservedSession,id:string)=>((s:any)=>(s.liveMixed??s.mixed).economy)(await snap(session)).stocks.companies.find((c:{id:string})=>c.id===id);
async function quote(session:ObservedSession,id:string){
 const p=session.page,s=await snap(session);
 const query={expectedWorldEpoch:s.worldEpoch,expectedRevision:s.revision,expectedMinute:s.tick,expectedContentVersion:contentVersion,subject:'company',id};
 const reviewed=await p.request.post(compatibilityURL('/api/economy/preview',[contentVersion]),{data:query});
 expect(reviewed.ok(),await reviewed.text()).toBe(true);
 return {query,worldEpoch:s.worldEpoch,body:await reviewed.json()};
}
async function holdingRows(p:Page,ids:string[]){
 await expect.poll(()=>p.getByTestId('shares-holdings-table').locator('tbody tr').evaluateAll(e=>e.map(r=>r.getAttribute('data-id')))).toEqual(ids);
}

test('P8-16 stock market and holdings: EN Owner and JA narrow Operator buy and sell with fee and total before commit, MAX clamps, stale quotes, peers, the 17:00 close, market news on a held company and checkpoint restart',
 async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(300000);const [en,ja]=texts;const {held,other}=expected;const h=expected.companies[held],o=expected.companies[other];
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const operatorContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const observerContext=await browser.newContext({baseURL});
 const operator=await operatorContext.newPage(),observer=await observerContext.newPage();
 for(const p of [operator,observer])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,save,'P8-16 stock world');
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator'),observerSession=await sessions.observe(observer,'observer');
  await operator.goto('/');await ready(operator,'ja');await observer.goto('/');await ready(observer);
  await operatorSession.ready();await observerSession.ready();
  expect(await cash(owner)).toBe(BigInt(expected.cash));

  // 保有株式一覧: the two holdings with book cost, market value and gain on every peer.
  for(const [p,l] of [[page,'en'],[operator,'ja'],[observer,'en']] as const)await openPanel(p,'holdings',l);
  await expect(page.getByTestId('shares-holdings-status')).toHaveText(en.sharesOpen);
  await expect(operator.getByTestId('shares-holdings-status')).toHaveText(ja.sharesOpen);
  const order=[other,held].sort();
  for(const p of [page,operator,observer])await holdingRows(p,order);
  for(const [id,r] of [[held,h],[other,o]] as const)
   await expect(page.getByTestId('shares-holdings-table').locator(`tr[data-id="${id}"] > *`)).toHaveText(
    [name('company',id,'en'),name('business',typeOf(id),'en'),money(r.perShare),change(r.change),money(r.averagePerShare),/%$/,dividend(await companyOf(owner,id)),
     units(r.owned),money(r.assessed),money(r.book),money(r.gain)]);
  // Before a selection the chart is an empty, named grid, as in the source window.
  await expect(page.getByTestId('shares-holdings-chart')).toHaveAttribute('data-count','0');
  await expect(operator.getByTestId(`shares-holding-${held}`)).toHaveText(name('company',held,'ja'));
  await expect(page.getByTestId('shares-holdings-book')).toHaveText(money(BigInt(h.book)+BigInt(o.book)));
  await expect(page.getByTestId('shares-holdings-gain')).toHaveText(money(BigInt(h.gain)+BigInt(o.gain)));
  await page.getByTestId(`shares-holding-${held}`).click();
  await expect(page.getByTestId('shares-holdings-chart')).not.toHaveAttribute('data-count','0');
  await noSideScroll(page,'shares-holdings-table');
  await evidence(page,'stock-holdings-en-owner');await evidence(operator,'stock-holdings-ja-operator');

  // 取引窓口 opens the stock market on the selected holding.
  await page.getByTestId('shares-holdings-counter').click();
  await expect(page.getByTestId('shares-market')).toBeVisible();await expect(page.getByTestId('shares-holdings')).toBeHidden();
  await expect(page.locator('.shares-pages button')).toHaveText([en.sharesMarket,en.sharesHoldings,en.sharesNews]);
  await expect(pressed(page)).toHaveText(en.sharesMarket);await expect(pressed(page)).toBeFocused();
  await expect(page.getByTestId('shares-detail')).toHaveAttribute('data-id',held);
  await expect(page.getByTestId('shares-status')).toHaveText(en.sharesOpen);
  await expect(page.getByTestId('shares-cash')).toHaveText(money(expected.cash));
  await noSideScroll(page,'shares-companies');
  // The company chosen in the holdings is in view in the list.
  await expect(page.getByTestId('shares-companies').locator(`tr[data-id="${held}"]`)).toBeInViewport();
  // StocksListHelper: one flat list in ID order with the source columns; a heading sorts it.
  const allIds=catalog.companies.map((c:{id:string})=>c.id).sort();
  expect(await rowIds(page,'shares-companies')).toEqual(allIds);
  const published=(await snap(owner)),all=(published.liveMixed??published.mixed).economy.stocks.companies as {id:string;price:number;total:number;dividend:number}[];
  const byPrice=[...all].sort((x,y)=>y.price-x.price||(x.id<y.id?-1:1)).map(c=>c.id);
  await page.getByTestId('shares-companies-sort-price').click();
  await expect(page.getByTestId('shares-companies').locator('th[aria-sort]')).toHaveAttribute('aria-sort','descending');
  expect(await rowIds(page,'shares-companies')).toEqual(byPrice);
  await page.getByTestId('shares-companies-sort-price').click();
  await expect(page.getByTestId('shares-companies').locator('th[aria-sort]')).toHaveAttribute('aria-sort','ascending');
  expect((await rowIds(page,'shares-companies'))[0]).not.toBe(byPrice[0]);
  const row=page.getByTestId('shares-companies').locator(`tr[data-id="${held}"]`);
  await expect(row.locator('[data-column]')).toHaveText([name('company',held,'en'),name('business',typeOf(held),'en'),money(h.perShare),change(h.change),units(h.inMarket),
   units(all.find(c=>c.id===held)!.total),/%$/,dividend(all.find(c=>c.id===held)!),units(h.owned)]);
  // StockMarketForm: the list above, the chart at the lower left and the trade tabs at the lower right.
  const box=async(id:string)=>(await page.getByTestId(id).boundingBox())!;
  const listBox=(await page.getByTestId('shares-companies').locator('..').boundingBox())!,chartBox=await box('shares-chart'),tradeBox=await box('shares-tab-buy');
  expect(chartBox.y).toBeGreaterThanOrEqual(listBox.y+listBox.height);expect(tradeBox.y).toBeGreaterThanOrEqual(listBox.y+listBox.height);
  expect(tradeBox.x).toBeGreaterThanOrEqual(chartBox.x+chartBox.width);
  // The securities logo stands under the chart, moved from the View menu.
  await expect.poll(()=>page.getByTestId('shares-logo').evaluate(i=>(i as HTMLImageElement).naturalWidth)).toBe(64);
  const logoBox=await box('shares-logo');
  expect(logoBox.x).toBe(chartBox.x);expect(logoBox.y).toBeGreaterThanOrEqual(chartBox.y+chartBox.height);
  await evidence(page,'stock-market-en-owner-open');
  // The chart is one labelled image with a bounded set of candles and a table.
  const chart=page.getByTestId('shares-chart');
  await expect(chart.locator('svg title')).toContainText(name('company',held,'en'));
  expect(Number(await chart.getAttribute('data-count'))).toBeGreaterThan(0);
  expect(Number(await chart.getAttribute('data-count'))).toBeLessThanOrEqual(31);
  await chart.getByTestId('shares-chart-monthly').check();
  await expect(chart).toHaveAttribute('data-scale','monthly');
  await chart.locator('summary').click();
  await expect(chart.getByTestId('shares-chart-table').locator('tbody tr')).toHaveCount(Number(await chart.getAttribute('data-count')));
  // Market news, newest first, with the reviewed wording in each locale. Another page keeps the typed units.
  await page.getByTestId('shares-units-buy').fill('3');
  await page.getByTestId('shares-page-news').click();await expect(page.getByTestId('shares-news')).toBeVisible();
  await evidence(page,'stock-news-en-owner');
  await expect(page.getByTestId('shares-news').locator('li .news-line')).toHaveText(expected.news.slice().reverse().flatMap(n=>newsText(n,'en')));
  // The View items open their pages: Stock holdings its own, Stock market the first, where a second choice closes the panel.
  const choose=async(label:string)=>{await openMenu(page,'view');await page.locator('#game-menu').getByRole('button',{name:label,exact:true}).click();};
  await choose(en.sharesHoldings);await expect(pressed(page)).toHaveText(en.sharesHoldings);
  await choose(en.menuSecurities);await expect(pressed(page)).toHaveText(en.sharesMarket);
  await expect(page.getByTestId('shares-units-buy')).toHaveValue('3');await page.getByTestId('shares-zero-buy').click();
  await openPanel(operator,'shares','ja');await operator.getByTestId('shares-page-news').tap();
  await expect(operator.getByTestId('shares-news').locator('li .news-line')).toHaveText(expected.news.slice().reverse().flatMap(n=>newsText(n,'ja')));
  await operator.getByTestId('shares-page-market').tap();
  await expect(operator.getByTestId('shares-status')).toHaveText(ja.sharesOpen);

  // Observers follow the market but cannot trade; the server refuses them too.
  await openPanel(observer,'shares');
  await expect(observer.getByTestId('shares-units-buy')).toBeDisabled();
  await evidence(observer,'stock-market-en-observer-unselected');
  // The whole row selects its company.
  await observer.getByTestId('shares-companies').locator(`tr[data-id="${other}"] [data-column="yield"]`).click();
  await expect(observer.getByTestId('shares-detail')).toHaveAttribute('data-id',other);
  await expect(observer.getByTestId('shares-action-buy')).toBeDisabled();
  await expect(observer.getByTestId('shares-observer')).toHaveText(en.sharesObserverHint);
  const watched=await quote(observerSession,other);
  const denied=await observerSession.command({type:'command',requestId:'p8-16-observer',expectedWorldEpoch:watched.worldEpoch,
   payload:{kind:'tradeStock',query:watched.query,action:'buy',amount:1,expectedPrice:watched.body.amount}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');

  // The JA Operator reviews MAX on the held (news) company; a raw quote is held for the server check.
  const heldQuote=await quote(owner,held);
  expect([heldQuote.body.reason,heldQuote.body.amount]).toEqual([null,String(h.price)]);
  await operator.getByTestId(`shares-company-${held}`).tap();
  await operator.getByTestId('shares-max-buy').tap();
  await expect(operator.getByTestId('shares-units-buy')).toHaveValue(String(h.buyMax));
  await operator.getByTestId('shares-action-buy').tap();
  await expect(operator.getByTestId('shares-review-units')).toHaveText(units(h.buyMax));
  await expect(operator.getByTestId('shares-confirm')).toHaveText(ja.sharesConfirmBuy);

  // The EN Owner buys five units of it: fee and payment before Confirm.
  // NumberEditEx: steps add and take away units, stop at 0 and at the MAX; 0 clears.
  await page.getByTestId('shares-plus-buy-10').click();await page.getByTestId('shares-minus-buy-1').click();
  await expect(page.getByTestId('shares-units-buy')).toHaveValue('9');
  await page.getByTestId('shares-minus-buy-100').click();await expect(page.getByTestId('shares-units-buy')).toHaveValue('0');
  await page.getByTestId('shares-max-buy').click();await page.getByTestId('shares-plus-buy-1').click();
  await expect(page.getByTestId('shares-units-buy')).toHaveValue(String(h.buyMax));
  await page.getByTestId('shares-zero-buy').click();await expect(page.getByTestId('shares-units-buy')).toHaveValue('0');
  await page.getByTestId('shares-units-buy').fill('5');
  await expect(page.getByTestId('shares-commission-buy')).toHaveText(money(h.commission5));
  await expect(page.getByTestId('shares-total-buy')).toHaveText(money(h.buyTotal5));
  await page.getByTestId('shares-action-buy').click();
  await expect(page.getByTestId('shares-review')).toHaveAttribute('data-kind','buy');
  await expect(page.getByTestId('shares-chart')).toBeHidden();
  await evidence(page,'stock-market-en-owner-review');
  await expect(page.getByTestId('shares-review-units')).toHaveText('5');
  await expect(page.getByTestId('shares-review-price')).toHaveText(money(h.perShare));
  await expect(page.getByTestId('shares-review-unit-price')).toHaveText(money(h.price));
  await expect(page.getByTestId('shares-review-commission')).toHaveText(money(h.commission5));
  await expect(page.getByTestId('shares-review-total')).toHaveText(money(h.buyTotal5));
  await expect(page.getByTestId('shares-confirm')).toBeFocused();
  await owner.acceptedAction(()=>page.getByTestId('shares-confirm').click());
  await expect(page.getByTestId('shares-message')).toHaveText(en.sharesBought);
  expect(await cash(owner)).toBe(BigInt(expected.cash)-BigInt(h.buyTotal5));
  let journal=(await download(page)).accounts.transactions;
  expect([journal.at(-1).operation,journal.at(-1).genre,journal.at(-1).expenditure]).toStrictEqual(['stockBuy',others,h.buyTotal5]);
  // StockData.buy moves the price by price*units/total.
  const bought=await companyOf(owner,held),impact=Math.trunc(h.price*5/bought.total);
  expect(impact).toBeGreaterThan(0);
  expect([bought.owned,bought.price,bought.moneySpent]).toEqual([h.owned+5,h.price+impact,String(BigInt(h.book)+BigInt(h.buyTotal5))]);
  // The Operator's review is stale (the price moved); the held quote is refused at the server.
  await expect(operator.getByTestId('shares-review')).toHaveCount(0);
  await expect(operator.getByTestId('shares-message')).toHaveText(ja.sharesStale);
  const stale=await owner.command({type:'command',requestId:'p8-16-stale',expectedWorldEpoch:heldQuote.worldEpoch,
   payload:{kind:'tradeStock',query:heldQuote.query,action:'buy',amount:1,expectedPrice:heldQuote.body.amount}});
  expect(stale.type==='rejected'&&stale.code).toBe('staleRevision');
  for(const p of [page,operator,observer]){
   await expect(p.getByTestId('shares-companies').locator(`tr[data-id="${held}"] [data-column="owned"]`)).toHaveText(units(h.owned+5));
   await expect(p.getByTestId('shares-companies').locator(`tr[data-id="${held}"] [data-column="price"]`)).toHaveText(money(Math.trunc((h.price+impact)/100)));
  }

  // MAX: typed units above it are clamped with a message; the server refuses an unclamped request.
  await operator.getByTestId(`shares-company-${other}`).tap();
  await operator.getByTestId('shares-tab-sell').tap();
  await operator.getByTestId('shares-units-sell').fill('9999');
  await operator.getByTestId('shares-action-sell').tap();
  await expect(operator.getByTestId('shares-clamped')).toHaveText(ja.sharesClampedSell.replace('{units}',units(o.owned)));
  await expect(operator.getByTestId('shares-review-units')).toHaveText(units(o.owned));
  await operator.getByTestId('shares-cancel').tap();
  await expect(operator.getByTestId('shares-review')).toHaveCount(0);
  const over=await quote(operatorSession,other);
  const refused=await operatorSession.command({type:'command',requestId:'p8-16-over',expectedWorldEpoch:over.worldEpoch,
   payload:{kind:'tradeStock',query:over.query,action:'sell',amount:o.owned+1,expectedPrice:over.body.amount}});
  expect(refused.type==='rejected'&&refused.code).toBe('operationUnavailable');
  const width=await operator.getByTestId('shares-market').evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));
  expect(width.scroll).toBeLessThanOrEqual(width.client);

  // The JA Operator sells five units of 1801: average and gain per share, fee and income.
  await expect(operator.getByTestId('shares-average')).toHaveText(money(o.averagePerShare));
  await expect(operator.getByTestId('shares-benefit')).toHaveText(money(o.benefitPerShare));
  await operator.getByTestId('shares-units-sell').fill('5');
  await expect(operator.getByTestId('shares-commission-sell')).toHaveText(money(o.commission5));
  await expect(operator.getByTestId('shares-total-sell')).toHaveText(money(o.sellTotal5));
  await operator.getByTestId('shares-action-sell').tap();
  await expect(operator.getByTestId('shares-review-total')).toHaveText(money(o.sellTotal5));
  const beforeSale=await cash(owner);
  await owner.publication(await operatorSession.acceptedAction(()=>operator.getByTestId('shares-confirm').tap()));
  await expect(operator.getByTestId('shares-message')).toHaveText(ja.sharesSold);
  expect(await cash(owner)).toBe(beforeSale+BigInt(o.sellTotal5));
  journal=(await download(page)).accounts.transactions;
  expect([journal.at(-1).operation,journal.at(-1).genre,journal.at(-1).revenue]).toStrictEqual(['stockSell',others,o.sellTotal5]);
  await evidence(operator,'stock-market-ja-operator');
  for(const p of [page,operator,observer])await noClientError(p);
  // A sale keeps the average; book cost is the average times the units left.
  await openPanel(observer,'holdings');
  const otherRow=observer.getByTestId('shares-holdings-table').locator(`tr[data-id="${other}"]`);
  await expect(otherRow.locator('[data-column="owned"]')).toHaveText(units(o.owned-5));
  await expect(otherRow.locator('[data-column="average"]')).toHaveText(money(o.averagePerShare));
  await expect(otherRow.locator('[data-column="book"]')).toHaveText(money(BigInt(o.book)/BigInt(o.owned)*BigInt(o.owned-5)));

  // Escape and Cancel book nothing.
  journal=(await download(page)).accounts.transactions;
  await page.getByTestId('shares-units-buy').fill('2');await page.getByTestId('shares-action-buy').click();
  await expect(page.getByTestId('shares-review')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('shares-review')).toHaveCount(0);await expect(page.getByTestId('shares-market')).toBeVisible();
  await expect(page.getByTestId('shares-action-buy')).toBeFocused();
  await page.getByTestId('shares-action-buy').click();await page.getByTestId('shares-cancel').click();
  expect((await download(page)).accounts.transactions.length).toBe(journal.length);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stock-market-en-owner.png`});

  // ECON-D038: an open review when the market closes (17:00) is withdrawn; every
  // peer shows the next opening; a fresh quote and trade are refused at the server.
  await sessions.minute(owner,()=>stepClock(page),'16:59');
  await page.getByTestId('shares-action-buy').click();
  await expect(page.getByTestId('shares-review')).toBeVisible();
  await sessions.minute(owner,()=>stepClock(page),'market closes');
  await expect(page.getByTestId('shares-review')).toHaveCount(0);
  await expect(page.getByTestId('shares-message')).toHaveText(en.sharesWait);
  await openPanel(observer,'shares');
  for(const [p,t] of [[page,en],[operator,ja],[observer,en]] as const){
   await expect(p.getByTestId('shares-status')).toHaveText(t.sharesClosed);
   await expect(p.getByTestId('shares-opening')).toHaveAttribute('data-minute',String(expected.nextOpening));
  }
  await expect(page.getByTestId('shares-opening')).toContainText('(in 16 h 0 min)');
  await expect(operator.getByTestId('shares-opening')).toContainText('（あと16時間0分）');
  await evidence(page,'stock-market-en-owner-closed');
  await expect(page.getByTestId('shares-action-buy')).toBeDisabled();
  await expect(operator.getByTestId('shares-action-sell')).toBeDisabled();
  const late=await quote(owner,held);
  expect(late.body.reason).toBe('operationUnavailable');
  const after=await owner.command({type:'command',requestId:'p8-16-closed',expectedWorldEpoch:late.worldEpoch,
   payload:{kind:'tradeStock',query:late.query,action:'buy',amount:1,expectedPrice:late.body.amount}});
  expect(after.type==='rejected'&&after.code).toBe('operationUnavailable');
  await openPanel(operator,'holdings','ja');
  await expect(operator.getByTestId('shares-holdings-status')).toHaveText(ja.sharesClosed);

  // Checkpoint restart: the market and holdings reopen exactly.
  const reopened=await download(page);
  await sessions.restartCheckpoint(worldServer,[{session:owner},{session:operatorSession,secret:'operator-test'},{session:observerSession,secret:'observer-test'}],'stock restart');
  await ready(page);await ready(operator,'ja');await ready(observer);
  await assertExact(await download(page),reopened,'stock world reopens exactly');
  await openPanel(page,'holdings');await holdingRows(page,order);
  await expect(page.getByTestId('shares-holdings-table').locator(`tr[data-id="${held}"] [data-column="owned"]`)).toHaveText(units(h.owned+5));
  await expect(page.getByTestId('shares-holdings-table').locator(`tr[data-id="${other}"] [data-column="owned"]`)).toHaveText(units(o.owned-5));

  // ECON-D039 market news: the night world joins quietly; the 01:00 update's event
  // names the held company, so every peer gets one notice; dismissal is local. Every
  // fresh event enters the news ticker (OWNER-MARKET-NEWS-TICKER-2026-12-09).
  await sessions.replaceSave(owner,night,'P8-16 night world');
  await ready(page);await ready(operator,'ja');await ready(observer);
  const notice=(p:Page)=>p.getByTestId('shares-news-notice');
  for(const p of [page,operator,observer])await expect(notice(p)).toHaveCount(0);
  await openPanel(page,'shares');await page.getByTestId('shares-page-news').click();
  await expect(page.getByTestId('shares-news').locator('li')).toHaveCount(expected.nightNewsCount);
  const tickerBefore=await page.getByTestId('news-ticker-latest').textContent();
  await sessions.minute(owner,()=>stepClock(page),'01:00 news');
  const fresh=expected.nightNews;
  expect(fresh.some(n=>n.lines.some(l=>l.names.some(x=>x.kind==='company'&&x.id===held)))).toBe(true);
  await expect(notice(page).locator('span')).toHaveText(fresh.map(n=>en.sharesNewsNotice.replace('{text}',newsText(n,'en').join(' / '))));
  await expect(notice(operator).locator('span')).toHaveText(fresh.map(n=>ja.sharesNewsNotice.replace('{text}',newsText(n,'ja').join(' / '))));
  await expect(notice(observer)).toHaveCount(fresh.length);
  await expect(notice(operator).first()).toBeInViewport();
  await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stock-news-ja-operator.png`});
  await expect(page.getByTestId('shares-news').locator('li').first()).toHaveAttribute('data-sequence',fresh.at(-1)!.sequence);
  await expect(page.getByTestId('shares-news').locator('li').first().locator('.news-line')).toHaveText(newsText(fresh.at(-1)!,'en'));
  // The ticker's latest line is the newest event, in each peer's locale.
  await expect(page.getByTestId('news-ticker-latest')).toContainText(en.sharesNewsNotice.replace('{text}',newsText(fresh.at(-1)!,'en').join(' / ')));
  await expect(operator.getByTestId('news-ticker-latest')).toContainText(ja.sharesNewsNotice.replace('{text}',newsText(fresh.at(-1)!,'ja').join(' / ')));
  await expect(observer.getByTestId('news-ticker-latest')).toContainText(en.sharesNewsNotice.replace('{text}',newsText(fresh.at(-1)!,'en').join(' / ')));
  expect(await page.getByTestId('news-ticker-latest').textContent()).not.toBe(tickerBefore);
  await notice(page).first().getByRole('button',{name:en.bankruptcyDismiss,exact:true}).click();
  await expect(notice(page)).toHaveCount(fresh.length-1);await expect(notice(observer)).toHaveCount(fresh.length);
  // A company named in the news opens it on the Stock market page.
  await page.getByTestId('shares-news').locator('li').first().getByTestId(`shares-news-company-${held}`).click();
  await expect(pressed(page)).toHaveText(en.sharesMarket);
  await expect(page.getByTestId('shares-detail')).toHaveAttribute('data-id',held);
  // A reload is history, not news.
  await operator.reload();await ready(operator,'ja');await operatorSession.ready();
  await expect(notice(operator)).toHaveCount(0);
  expect(errors).toEqual([]);
 }finally{await operatorContext.close();await observerContext.close();}
});
