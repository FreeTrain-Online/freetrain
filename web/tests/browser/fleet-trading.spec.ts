import {liveMixed,savedMixed,setGameSpeed} from './browser-helpers.ts';
import { assertExact } from './assertions.ts';
import {readFileSync,mkdirSync} from 'node:fs';
import {test,expect,type Page,type WebSocketRoute} from './fixtures.ts';
import {canonicalState,closePanel,openPanel,ready,chooseTrainLength} from './browser-helpers.ts';

const state=canonicalState;
const evidence=process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!;

test('a purchase in a running world sends the price on screen',async({page})=>{
  await page.goto('/');await ready(page);
  const initial=await state(page),seed=readFileSync('tests/fixtures/fixed-city-v16.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:seed})).ok()).toBe(true);
  await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(initial.worldEpoch);
  await setGameSpeed(page,0.125);
  await openPanel(page,'fleet');
  const started=(await state(page)).tick;
  await expect.poll(async()=>BigInt((await state(page)).tick)-BigInt(started)).toBeGreaterThanOrEqual(2n);
  await page.getByRole('button',{name:'Buy',exact:true}).click();
  await expect(page.getByLabel('Quantity (trains)',{exact:true})).toHaveValue('0');
  const after=await state(page);
  expect(after.paused).toBe(false);expect(after.mixed.fleet.trains).toHaveLength(1);
});
async function desktopColumns(page:Page){
  const boxes=await page.locator('.fleet-controls').evaluate(el=>{
    const sidebar=el.querySelector<HTMLElement>('.fleet-sidebar')!,details=el.querySelector<HTMLElement>('.fleet-details')!,body=el.closest('.panel-body')!;
    const a=sidebar.getBoundingClientRect(),b=details.getBoundingClientRect(),panel=body.getBoundingClientRect();
    const canvas=document.querySelector('canvas.world-canvas')!.getBoundingClientRect(),stage=document.querySelector('.map-stage')!.getBoundingClientRect();
    return {panelLeft:el.closest('.primary-panel')!.getBoundingClientRect().left,toolbarRight:document.querySelector('.tool-strip')!.getBoundingClientRect().right,canvasRight:canvas.right,stageRight:stage.right,left:a.right,right:b.left,top:a.top,detailsTop:b.top,bodyOverflow:body.scrollHeight-body.clientHeight,
      detailsOverflow:details.scrollHeight-details.clientHeight,sidebarOverflow:sidebar.scrollHeight-sidebar.clientHeight,
      panelRight:panel.right,viewport:innerWidth,rows:[...sidebar.querySelectorAll('li')].map(row=>row.getBoundingClientRect().height)};
  });
  expect(boxes.panelLeft).toBe(boxes.toolbarRight+8);
  expect(boxes.canvasRight).toBe(boxes.stageRight);
  expect(boxes.right).toBeGreaterThan(boxes.left);expect(Math.abs(boxes.top-boxes.detailsTop)).toBeLessThan(2);
  expect(boxes.bodyOverflow).toBeLessThanOrEqual(1);expect(boxes.detailsOverflow).toBeLessThanOrEqual(1);expect(boxes.sidebarOverflow).toBeLessThanOrEqual(1);
  expect(boxes.panelRight).toBeLessThanOrEqual(boxes.viewport);
  for(const height of boxes.rows)expect(height).toBeLessThanOrEqual(60);
}

test('first train purchase retains an existing city and its callbacks',async({page})=>{
  await page.goto('/');await ready(page);
  const initial=await state(page),seed=readFileSync('tests/fixtures/fixed-city-v16.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:seed})).ok()).toBe(true);
  await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(initial.worldEpoch);
  const before=await state(page);
  expect(before.mixed.fleet).toBeUndefined();expect(before.mixed.city.structures.length).toBeGreaterThan(0);
  await openPanel(page,'fleet');
  const response=page.waitForResponse(r=>r.url().includes('/api/fleet/preview'));
  await page.getByRole('button',{name:'Buy',exact:true}).click();
  expect((await response).ok()).toBe(true);
  await expect(page.getByLabel('Quantity (trains)',{exact:true})).toHaveValue('0');
  const after=await state(page);
  expect(after.mixed.fleet.trains).toHaveLength(1);
  await assertExact(after.mixed.city,before.mixed.city,"after.mixed.city");
  await assertExact(after.mixed.stationGraph,before.mixed.stationGraph,"after.mixed.stationGraph");
  await assertExact(after.mixed.queue,before.mixed.queue,"after.mixed.queue");
});

test('purchase, duplicate clicks, rename and resale publish once to two peers and reopen exactly',async({page,browser,baseURL})=>{
  const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
  let socket:WebSocketRoute|undefined,lastTrade:any;
  const receipts:any[]=[];
 // transport-test: Control quote clock boundaries and replay exact trade requests.
  await page.routeWebSocket('**/api/session?*',route=>{
    const server=route.connectToServer();socket=server;
    route.onMessage(message=>{const m=JSON.parse(String(message));if(m.payload?.kind==='tradeFleet')lastTrade=m;server.send(message);});
    server.onMessage(message=>{const m=JSON.parse(String(message));if(['accepted','rejected'].includes(m.type))receipts.push(m);route.send(message);});
  });
  await page.goto('/');await ready(page);const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.setAttribute('data-instance','trade-preserved'));
  const context=await browser.newContext({baseURL}),peer=await context.newPage();
  try{
    await peer.goto('/');await ready(peer);await openPanel(page,'fleet');await expect(page.locator('.primary-panel').getByRole('combobox',{name:'Language',exact:true})).toHaveCount(0);await openPanel(peer,'fleet');
    await peer.getByRole('button',{name:'Owned trains',exact:false}).click();await expect(peer.getByText('No trains owned.',{exact:false})).toBeVisible();
    for(const [width,height] of [[1024,768],[1280,900]]){
      await page.setViewportSize({width,height});
      await expect.poll(async()=>page.locator('.fleet-layout').evaluate(el=>getComputedStyle(el).gridTemplateColumns.split(' ').length)).toBe(2);
      await desktopColumns(page);
    }
    await page.screenshot({path:`${evidence}/fleet-columns-purchase-en.png`});
    const before=await state(page);
    const company=page.getByLabel('Company',{exact:true}),type=page.getByLabel('Type',{exact:true});
    await expect(type).toBeDisabled();
    expect(await company.locator('option').allTextContents()).toEqual(['All','FreeTrain','JR East']);
    await expect(page.getByPlaceholder('Search',{exact:true})).toBeVisible();
    await company.selectOption('JR East');await expect(type).toBeEnabled();
    expect(await type.locator('option').allTextContents()).toEqual(['All','485 Series','E3 Series']);await expect(page.locator('.fleet-catalog li')).toHaveCount(2);
    await page.getByLabel('Type',{exact:true}).selectOption('485 Series');await expect(page.locator('.fleet-catalog li')).toHaveCount(1);
    await page.getByRole('button',{name:/JR East.*485 Series.*Raicho/}).click();
    await page.getByLabel('Search catalog',{exact:true}).fill('no-such-stock');await expect(page.getByText('No rolling stock matches these filters.')).toBeVisible();
    await page.getByLabel('Search catalog',{exact:true}).fill('Raicho');await expect(page.locator('.fleet-catalog li')).toHaveCount(1);
    await chooseTrainLength(page,3);await page.getByLabel('Quantity (trains)',{exact:true}).fill('2');
    const picture=page.locator('.formation-picture'),details=page.locator('.fleet-details');
    await expect(details.getByRole('heading',{name:'485 Series Raicho',exact:true})).toBeVisible();
    await expect(picture).toHaveAttribute('data-car-count','5');await expect(picture).toHaveAttribute('data-variant',/\/day$/);
    const day=await picture.locator('img').getAttribute('src');
    await page.getByRole('button',{name:'Show by night',exact:true}).click();await expect(picture).toHaveAttribute('data-variant',/\/night$/);
    expect(await picture.locator('img').getAttribute('src')).not.toBe(day);
    await page.screenshot({path:`${evidence}/fleet-purchase-night-en.png`});
    await page.getByRole('button',{name:'Show by day',exact:true}).click();await expect(picture).toHaveAttribute('data-variant',/\/day$/);
    await expect(page.getByTestId('stock-total')).toHaveText('¥300,000,000');await expect(page.getByTestId('stock-capacity')).toHaveText('200 passengers per train');
    await expect(page.getByTestId('stock-trip-range')).toHaveText('Long');
    const quantity=page.getByLabel('Quantity (trains)',{exact:true}),buy=page.getByRole('button',{name:'Buy',exact:true});
    await quantity.fill('0');await expect(page.getByTestId('stock-total')).toHaveText('---');await expect(buy).toBeDisabled();
    await quantity.fill('2');
    await page.screenshot({path:`${evidence}/fleet-purchase-en.png`});
    await assertExact(await state(page),before,"await state(page)");
    await buy.dblclick();
    await expect(quantity).toHaveValue('0');await expect(quantity).toBeFocused();await expect(buy).toBeDisabled();
    await expect(page.locator('.decision-dialog')).toHaveCount(0);
    await expect(peer.locator('.catalog li')).toHaveCount(2);
    const bought=await state(page);expect(bought.mixed.fleet.trains).toHaveLength(2);
    expect(bought.cash).toBe('14700000000');await expect(page.getByTestId('current-funds')).toHaveText('¥14,700,000,000');expect(bought.mixed.journalCursor).toBe('1');
    await assertExact(bought.mixed.fleet.trains.map((t:any)=>t.cars.length),[3,3],"bought.mixed.fleet.trains.map((t:any)=>t.cars.length)");
    // The same wire request reuses its original receipt; a new request with the old query rejects.
    const count=receipts.length;socket!.send(JSON.stringify(lastTrade));await expect.poll(()=>receipts.length).toBe(count+1);
    expect(receipts.at(-1).type).toBe('accepted');await assertExact(await state(page),bought,"await state(page)");
    socket!.send(JSON.stringify({...lastTrade,requestId:'stale-trade-new-id'}));await expect.poll(()=>receipts.at(-1)?.requestId).toBe('stale-trade-new-id');expect(receipts.at(-1).code).toBe('staleRevision');
    await page.getByRole('button',{name:'Owned trains',exact:false}).click();
    await expect(page.locator('.fleet-owned .catalog-item-main').first()).toHaveAttribute('aria-pressed','true');
    await page.locator('.fleet-owned .catalog-item-main').last().click();
    await page.getByRole('button',{name:'Buy trains',exact:true}).click();
    await page.getByRole('button',{name:'Owned trains',exact:false}).click();
    await expect(page.locator('.fleet-owned .catalog-item-main').first()).toHaveAttribute('aria-pressed','true');
    const id=bought.mixed.fleet.trains[0].id;await page.getByRole('button',{name:new RegExp(`TR${id}.*#${id}`)}).click();
    for(const [width,height] of [[1024,768],[1280,900]]){await page.setViewportSize({width,height});await desktopColumns(page);}
    await page.screenshot({path:`${evidence}/fleet-columns-owned-en.png`});
    await page.getByLabel('Name',{exact:true}).fill('Northern Star');
    await closePanel(page);await expect(page.getByRole('dialog',{name:'Unsaved train name',exact:true})).toBeVisible();
    expect((await page.getByRole('dialog',{name:'Unsaved train name',exact:true}).boundingBox())!.x).toBe((await page.locator('.primary-panel').boundingBox())!.x);
    await page.getByRole('button',{name:'Keep editing',exact:true}).click();
    await expect(page.getByLabel('Name',{exact:true})).toHaveValue('Northern Star');
    await page.getByLabel('Name',{exact:true}).press('Enter');await expect(peer.getByRole('button',{name:/Northern Star/})).toBeVisible();
    await openPanel(page,'settings');await page.getByLabel('Language',{exact:true}).selectOption('ja');
    await openPanel(page,'fleet','ja');await page.getByRole('button',{name:'保有車両',exact:false}).click();await page.getByRole('button',{name:/Northern Star/}).click();await desktopColumns(page);
    // The sale price is on the page. Sell asks first, and a sale leaves no other train selected.
    await expect(page.getByTestId('owned-sale-price')).toHaveText('¥75,000,000');
    const sell=page.locator('.fleet-details').getByRole('button',{name:'売却',exact:true}),dialog=page.getByRole('dialog',{name:'列車の売却',exact:true});
    await sell.click();await expect(dialog).toContainText('Northern Starを¥75,000,000で売却しますか？');
    // The question stands on the Trains panel, on a large screen and on a small one with enlarged text.
    const size=page.viewportSize()!;
    for(const [width,height,font] of [[size.width,size.height,''],[1024,600,''],[390,844,''],[390,844,'200%']] as const){
      await page.setViewportSize({width,height});await page.locator('html').evaluate((el,f)=>{el.style.fontSize=f;},font);
      await expect.poll(async()=>{const d=(await dialog.boundingBox())!,p=(await page.locator('.primary-panel').boundingBox())!;
        return [Math.abs(d.x+d.width/2-p.x-p.width/2)<=1,Math.abs(d.y+d.height/2-p.y-p.height/2)<=1,d.x>=0,d.y>=0,d.x+d.width<=width,d.y+d.height<=height];}).toEqual(Array(6).fill(true));
      await expect(dialog.getByRole('button',{name:'売却',exact:true})).toBeInViewport({ratio:1});
      await page.screenshot({path:`${evidence}/fleet-sell-ja-${width}${font?'-large-text':''}.png`});
    }
    await page.locator('html').evaluate(el=>{el.style.fontSize='';});await page.setViewportSize(size);
    await dialog.getByRole('button',{name:'キャンセル',exact:true}).click();await expect(dialog).toHaveCount(0);await expect(sell).toBeFocused();
    expect((await state(page)).mixed.fleet.trains).toHaveLength(2);
    await sell.click();await dialog.getByRole('button',{name:'売却',exact:true}).dblclick();
    await expect(peer.locator('.catalog li')).toHaveCount(1);await expect(page.locator('.decision-dialog')).toHaveCount(0);
    await expect(page.locator('.fleet-owned [aria-pressed="true"]')).toHaveCount(0);await expect(page.getByRole('button',{name:'保有車両',exact:false})).toBeFocused();
    const sold=await state(page);expect(sold.cash).toBe('14775000000');await expect(page.getByTestId('current-funds')).toHaveText('¥14,775,000,000');expect(sold.mixed.journalCursor).toBe('2');expect((await savedMixed(page)).accounts.transactions.at(-1).revenue).toBe('75000000');
    const saved=await(await page.request.get('/api/saves/download')).json();await assertExact(liveMixed(saved.mixed),sold.mixed,"saved.mixed");
    expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+sold.worldEpoch,{data:Buffer.from(JSON.stringify(saved))})).ok()).toBe(true);
    await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(sold.worldEpoch);
    await peer.reload();await ready(peer);await assertExact((await state(peer)).mixed,liveMixed(saved.mixed),"(await state(peer)).mixed");
    await expect(canvas).toHaveAttribute('data-instance','trade-preserved');expect(errors).toEqual([]);
    await openPanel(page,'fleet','ja');await page.getByRole('button',{name:'保有車両',exact:false}).click();await expect(page.locator('.catalog li')).toHaveCount(1);
    mkdirSync(evidence,{recursive:true});await page.screenshot({path:`${evidence}/fleet-owned-ja.png`});
  }finally{await context.close();}
});

test('Japanese narrow purchase and observer catalog browse preserve controls at enlarged text',async({page,browser,baseURL})=>{
  await page.setViewportSize({width:390,height:844});await page.goto('/');await ready(page);await openPanel(page,'settings');
  await page.getByLabel('Language',{exact:true}).selectOption('ja');await openPanel(page,'fleet','ja');
  await page.locator('.primary-panel .sheet-toggle').click();
  await page.locator('html').evaluate(el=>el.style.fontSize='200%');
  await page.getByLabel('編成両数（両）',{exact:true}).selectOption('2');await page.getByLabel('購入編成数（編成）',{exact:true}).fill('1');
  await expect(page.getByTestId('stock-total')).toHaveText('¥60,000,000');
  const buy=page.getByRole('button',{name:'購入',exact:true});await buy.scrollIntoViewIfNeeded();
  const b=await buy.boundingBox();expect(b!.x).toBeGreaterThanOrEqual(0);expect(b!.x+b!.width).toBeLessThanOrEqual(390);
  await page.screenshot({path:`${evidence}/fleet-purchase-ja-narrow.png`});
  await buy.click();await expect(page.getByLabel('購入編成数（編成）',{exact:true})).toHaveValue('0');
  const context=await browser.newContext({baseURL}),viewer=await context.newPage();
  try{
    expect((await viewer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
    await viewer.goto('/');await ready(viewer);await openPanel(viewer,'fleet');
    await viewer.getByLabel('Search catalog',{exact:true}).fill('Komachi');await expect(viewer.locator('.fleet-catalog li')).toHaveCount(1);
    await viewer.getByRole('button',{name:/JR East.*E3 Series.*Komachi/}).click();await expect(viewer.getByRole('button',{name:'Buy',exact:true})).toBeDisabled();
    await viewer.getByRole('button',{name:'Owned trains',exact:false}).click();await viewer.locator('.catalog-item-main').click();
    await expect(viewer.getByLabel('Name',{exact:true})).toBeDisabled();await expect(viewer.getByRole('button',{name:'Sell',exact:true})).toBeDisabled();
    expect((await state(viewer)).mixed.fleet.trains).toHaveLength(1);
  }finally{await context.close();}
});

test('placed inventory requires withdrawal before sale and rename drafts detect a peer edit',async({page,browser,baseURL})=>{
  const before=await state(page),save=readFileSync('../protocol/saves/fleet-v16.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:save})).ok()).toBe(true);
  await page.goto('/');await ready(page);await openPanel(page,'fleet');await page.getByRole('button',{name:'Owned trains',exact:false}).click();
  await page.locator('.catalog-item-main').first().click();const sell=page.getByRole('button',{name:'Sell',exact:true});
  await expect(page.getByTestId('owned-sale-price')).toHaveText(/^¥[\d,]+$/);await expect(sell).toBeDisabled();await expect(sell).toHaveAttribute('title','Withdraw this train before selling.');
  const context=await browser.newContext({baseURL}),peer=await context.newPage();
  try{
    await peer.goto('/');await ready(peer);await openPanel(peer,'fleet');await peer.getByRole('button',{name:'Owned trains',exact:false}).click();await peer.locator('.catalog-item-main').first().click();
    await page.getByLabel('Name',{exact:true}).fill('My draft');await peer.getByLabel('Name',{exact:true}).fill('Peer name');await peer.getByRole('button',{name:'Rename train',exact:true}).click();
    await expect(page.getByText('This train changed while you were editing.',{exact:false})).toBeVisible();await expect(page.getByLabel('Name',{exact:true})).toHaveValue('My draft');
    await expect(page.getByRole('button',{name:'Rename train',exact:true})).toBeDisabled();await page.getByRole('button',{name:'Reset draft',exact:true}).click();await expect(page.getByLabel('Name',{exact:true})).toHaveValue('Peer name');
  }finally{await context.close();}
});

 test('reference worlds expose unavailable purchase diagnostics while retaining local stock browsing',async({page})=>{
  const initial=await state(page);
  const save=readFileSync('../protocol/saves/reference-v16.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:save})).ok()).toBe(true);
  await page.goto('/');await ready(page);await openPanel(page,'fleet');
  await expect(page.getByText('Rolling stock is unavailable for this world or selected pack.')).toBeVisible();
  await expect(page.getByRole('button',{name:'Buy',exact:true})).toBeDisabled();
  await page.getByLabel('Search catalog',{exact:true}).fill('modifiable colors');await expect(page.locator('.fleet-catalog li')).toHaveCount(1);
 });
