import {liveMixed,savedMixed} from './browser-helpers.ts';
import { assertExact } from './assertions.ts';
import {readFileSync,mkdirSync} from 'node:fs';
import {test,expect,type Page,type WebSocketRoute} from './fixtures.ts';
import {canonicalState,closePanel,openPanel,ready} from './browser-helpers.ts';

const state=canonicalState;
const evidence=process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!;

test('purchase confirmation stays enabled through minute 720 and expires at minute 721',async({page})=>{
  test.setTimeout(60000);
  let transport:WebSocketRoute|undefined;
  const replies=new Map<string,string>();
 // transport-test: Control quote clock boundaries and replay exact trade requests.
  await page.routeWebSocket('**/api/session?*',route=>{
    const server=route.connectToServer();transport=server;
    route.onMessage(m=>server.send(m));
    server.onMessage(m=>{const message=JSON.parse(String(m));if(message.requestId?.startsWith('quote-clock-'))replies.set(message.requestId,message.type);route.send(m);});
  });
  await page.goto('/');await ready(page);await openPanel(page,'fleet');
  const before=await state(page);
  await page.getByRole('button',{name:'Get purchase quote',exact:true}).click();
  const dialog=page.getByRole('dialog',{name:'Purchase quote',exact:true});await expect(dialog).toBeVisible();
  async function step(first:number,last:number){
    for(let n=first;n<=last;n++)transport!.send(JSON.stringify({type:'command',requestId:`quote-clock-${n}`,expectedWorldEpoch:before.worldEpoch,payload:{kind:'step'}}));
    await expect.poll(()=>replies.get(`quote-clock-${last}`)).toBe('accepted');
  }
  for(let n=1;n<=720;n+=32)await step(n,Math.min(n+31,720));
  await expect.poll(async()=>(await state(page)).tick).toBe(String(BigInt(before.tick)+720n));
  await expect(dialog.getByRole('button',{name:'Confirm purchase',exact:true})).toBeEnabled();
  await step(721,721);
  await expect(dialog.getByText('This quote is out of date.',{exact:false})).toBeVisible();
  await expect(dialog.getByRole('button',{name:'Confirm purchase',exact:true})).toBeDisabled();
});

test('train quotes and confirmation work while city simulation is running',async({page})=>{
  await page.goto('/');await ready(page);
  const initial=await state(page),seed=readFileSync('tests/fixtures/fixed-city-v14.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:seed})).ok()).toBe(true);
  await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(initial.worldEpoch);
  await page.getByLabel('Game speed',{exact:true}).selectOption('0.125');
  await page.getByRole('button',{name:'Run',exact:false}).first().click();
  await openPanel(page,'fleet');
  const started=(await state(page)).tick;
  await page.getByRole('button',{name:'Get purchase quote',exact:true}).click();
  const dialog=page.getByRole('dialog',{name:'Purchase quote',exact:true});
  await expect(dialog).toBeVisible();
  await expect.poll(async()=>BigInt((await state(page)).tick)-BigInt(started)).toBeGreaterThanOrEqual(2n);
  await expect(dialog.getByRole('button',{name:'Confirm purchase',exact:true})).toBeEnabled();
  await dialog.getByRole('button',{name:'Confirm purchase',exact:true}).click();
  await expect(dialog).toHaveCount(0);
  const after=await state(page);
  expect(after.paused).toBe(false);expect(after.mixed.fleet.trains).toHaveLength(1);
});
async function desktopColumns(page:Page){
  const boxes=await page.locator('.fleet-controls').evaluate(el=>{
    const sidebar=el.querySelector<HTMLElement>('.fleet-sidebar')!,details=el.querySelector<HTMLElement>('.fleet-details')!,body=el.closest('.panel-body')!;
    const a=sidebar.getBoundingClientRect(),b=details.getBoundingClientRect(),panel=body.getBoundingClientRect();
    const canvas=document.querySelector('canvas')!.getBoundingClientRect(),stage=document.querySelector('.map-stage')!.getBoundingClientRect();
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

test('first train quote and purchase retain an existing city and its callbacks',async({page})=>{
  await page.goto('/');await ready(page);
  const initial=await state(page),seed=readFileSync('tests/fixtures/fixed-city-v14.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:seed})).ok()).toBe(true);
  await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(initial.worldEpoch);
  const before=await state(page);
  expect(before.mixed.fleet).toBeUndefined();expect(before.mixed.city.structures.length).toBeGreaterThan(0);
  await openPanel(page,'fleet');
  const response=page.waitForResponse(r=>r.url().includes('/api/fleet/preview'));
  await page.getByRole('button',{name:'Get purchase quote',exact:true}).click();
  expect((await response).ok()).toBe(true);
  const dialog=page.getByRole('dialog',{name:'Purchase quote',exact:true});
  await expect(dialog).toBeVisible();await assertExact(await state(page),before,"await state(page)");
  await dialog.getByRole('button',{name:'Confirm purchase',exact:true}).click();
  await expect(dialog).toHaveCount(0);
  const after=await state(page);
  expect(after.mixed.fleet.trains).toHaveLength(1);
  await assertExact(after.mixed.city,before.mixed.city,"after.mixed.city");
  await assertExact(after.mixed.stationGraph,before.mixed.stationGraph,"after.mixed.stationGraph");
  await assertExact(after.mixed.queue,before.mixed.queue,"after.mixed.queue");
});

test('purchase, stale/cancelled quotes, duplicate confirmation, rename and resale publish once to two peers and reopen exactly',async({page,browser,baseURL})=>{
  const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
  let socket:WebSocketRoute|undefined,lastTrade:any;
  const receipts:any[]=[];
 // transport-test: Control quote clock boundaries and replay exact trade requests.
  await page.routeWebSocket('**/api/session?*',route=>{
    const server=route.connectToServer();socket=server;
    route.onMessage(message=>{const m=JSON.parse(String(message));if(m.payload?.kind==='tradeFleet')lastTrade=m;server.send(message);});
    server.onMessage(message=>{const m=JSON.parse(String(message));if(['accepted','rejected'].includes(m.type))receipts.push(m);route.send(message);});
  });
  await page.goto('/');await ready(page);const canvas=page.locator('canvas');await canvas.evaluate(el=>el.setAttribute('data-instance','trade-preserved'));
  const context=await browser.newContext({baseURL}),peer=await context.newPage();
  try{
    await peer.goto('/');await ready(peer);await openPanel(page,'fleet');await expect(page.locator('.primary-panel').getByRole('combobox',{name:'Language',exact:true})).toHaveCount(0);await openPanel(peer,'fleet');
    await peer.getByRole('button',{name:'Owned stock',exact:false}).click();await expect(peer.getByText('No trains owned.',{exact:false})).toBeVisible();
    for(const [width,height] of [[1024,768],[1280,900]]){
      await page.setViewportSize({width,height});
      await expect.poll(async()=>page.locator('.fleet-layout').evaluate(el=>getComputedStyle(el).gridTemplateColumns.split(' ').length)).toBe(2);
      await desktopColumns(page);
    }
    await page.screenshot({path:`${evidence}/fleet-columns-purchase-en.png`});
    const before=await state(page);
    await page.getByLabel('Company',{exact:true}).selectOption('JR東日本');await expect(page.locator('.fleet-catalog li')).toHaveCount(2);
    await page.getByLabel('Type',{exact:true}).selectOption('485系');await expect(page.locator('.fleet-catalog li')).toHaveCount(1);
    await page.getByRole('button',{name:/JR East.*485 series.*Raicho/}).click();
    await page.getByLabel('Search catalog',{exact:true}).fill('no-such-stock');await expect(page.getByText('No rolling stock matches these filters.')).toBeVisible();
    await page.getByLabel('Search catalog',{exact:true}).fill('Raicho');await expect(page.locator('.fleet-catalog li')).toHaveCount(1);
    await page.getByLabel('Formation length (cars)',{exact:true}).selectOption('3');await page.getByLabel('Quantity (trains)',{exact:true}).fill('2');
    await expect(page.locator('.formation-preview')).toHaveAttribute('data-car-count','3');
    await expect(page.locator('.formation-preview img')).toHaveCount(1);
    await page.screenshot({path:`${evidence}/fleet-purchase-en.png`});
    await page.getByRole('button',{name:'Get purchase quote',exact:true}).click();let dialog=page.getByRole('dialog',{name:'Purchase quote',exact:true});
    await expect(dialog).toBeVisible();expect((await dialog.boundingBox())!.x).toBe((await page.locator('.primary-panel').boundingBox())!.x);await expect(dialog.getByTestId('stock-total')).toHaveText('300,000,000');
    await expect(dialog).toContainText('400');await expect(dialog).toContainText('Capacities below are totals');
    await assertExact(await state(page),before,"await state(page)");await page.keyboard.press('Escape');await expect(page.getByRole('button',{name:'Get purchase quote',exact:true})).toBeFocused();
    await page.getByRole('button',{name:'Get purchase quote',exact:true}).click();await expect(dialog).toBeVisible();
    await peer.getByRole('button',{name:'Step',exact:false}).first().click();
    await expect(dialog.getByText('This quote is out of date.',{exact:false})).toHaveCount(0);await expect(dialog.getByRole('button',{name:'Confirm purchase',exact:true})).toBeEnabled();
    await dialog.getByRole('button',{name:'Cancel',exact:true}).click();
    await page.getByRole('button',{name:'Get purchase quote',exact:true}).click();await expect(dialog).toBeVisible();
    await dialog.getByRole('button',{name:'Confirm purchase',exact:true}).dblclick();
    await expect(dialog).toHaveCount(0);await expect(peer.locator('.catalog li')).toHaveCount(2);
    const bought=await state(page);expect(bought.mixed.fleet.trains).toHaveLength(2);
    expect(bought.cash).toBe('14700000000');await expect(page.getByTestId('current-funds')).toHaveText('¥14,700,000,000');expect(bought.mixed.journalCursor).toBe('1');
    await assertExact(bought.mixed.fleet.trains.map((t:any)=>t.cars.length),[3,3],"bought.mixed.fleet.trains.map((t:any)=>t.cars.length)");
    // The same wire request reuses its original receipt; a new request with the old query rejects.
    const count=receipts.length;socket!.send(JSON.stringify(lastTrade));await expect.poll(()=>receipts.length).toBe(count+1);
    expect(receipts.at(-1).type).toBe('accepted');await assertExact(await state(page),bought,"await state(page)");
    socket!.send(JSON.stringify({...lastTrade,requestId:'stale-trade-new-id'}));await expect.poll(()=>receipts.at(-1)?.requestId).toBe('stale-trade-new-id');expect(receipts.at(-1).code).toBe('staleRevision');
    await page.getByRole('button',{name:'Owned stock',exact:false}).click();
    await expect(page.locator('.fleet-owned .catalog-item-main').first()).toHaveAttribute('aria-pressed','true');
    await page.locator('.fleet-owned .catalog-item-main').last().click();
    await page.getByRole('button',{name:'Purchase stock',exact:true}).click();
    await page.getByRole('button',{name:'Owned stock',exact:false}).click();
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
    await page.getByRole('button',{name:'売却見積もり',exact:true}).click();dialog=page.getByRole('dialog',{name:'売却見積もり',exact:true});
    expect((await dialog.boundingBox())!.x).toBe((await page.locator('.primary-panel').boundingBox())!.x);
    await expect(dialog.getByTestId('stock-total')).toHaveText('75,000,000');await dialog.getByRole('button',{name:'キャンセル',exact:true}).click();
    expect((await state(page)).mixed.fleet.trains).toHaveLength(2);
    await page.getByRole('button',{name:'売却見積もり',exact:true}).click();await dialog.getByRole('button',{name:'売却を確定',exact:true}).click();
    await expect(peer.locator('.catalog li')).toHaveCount(1);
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
  await page.getByRole('button',{name:'購入見積もり',exact:true}).click();const dialog=page.getByRole('dialog',{name:'購入見積もり',exact:true});
  await expect(dialog.getByTestId('stock-total')).toHaveText('60,000,000');
  const b=await dialog.boundingBox();expect(b!.x).toBeGreaterThanOrEqual(0);expect(b!.x+b!.width).toBeLessThanOrEqual(390);
  await page.screenshot({path:`${evidence}/fleet-purchase-ja-narrow.png`});
  await dialog.getByRole('button',{name:'購入を確定',exact:true}).click();await expect(dialog).toHaveCount(0);
  const context=await browser.newContext({baseURL}),viewer=await context.newPage();
  try{
    expect((await viewer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
    await viewer.goto('/');await ready(viewer);await openPanel(viewer,'fleet');
    await viewer.getByLabel('Search catalog',{exact:true}).fill('Komachi');await expect(viewer.locator('.fleet-catalog li')).toHaveCount(1);
    await viewer.getByRole('button',{name:/JR East.*E3 series.*Komachi/}).click();await expect(viewer.getByRole('button',{name:'Get purchase quote',exact:true})).toBeDisabled();
    await viewer.getByRole('button',{name:'Owned stock',exact:false}).click();await viewer.locator('.catalog-item-main').click();
    await expect(viewer.getByLabel('Name',{exact:true})).toBeDisabled();await expect(viewer.getByRole('button',{name:'Get sale quote',exact:true})).toBeDisabled();
    expect((await state(viewer)).mixed.fleet.trains).toHaveLength(1);
  }finally{await context.close();}
});

test('placed inventory requires withdrawal before sale and rename drafts detect a peer edit',async({page,browser,baseURL})=>{
  const before=await state(page),save=readFileSync('../prototype/protocol/saves/fleet-v14.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:save})).ok()).toBe(true);
  await page.goto('/');await ready(page);await openPanel(page,'fleet');await page.getByRole('button',{name:'Owned stock',exact:false}).click();
  await page.locator('.catalog-item-main').first().click();await expect(page.getByText('Withdraw this train before selling.')).toBeVisible();
  await expect(page.getByRole('button',{name:'Get sale quote',exact:true})).toBeDisabled();
  const context=await browser.newContext({baseURL}),peer=await context.newPage();
  try{
    await peer.goto('/');await ready(peer);await openPanel(peer,'fleet');await peer.getByRole('button',{name:'Owned stock',exact:false}).click();await peer.locator('.catalog-item-main').first().click();
    await page.getByLabel('Name',{exact:true}).fill('My draft');await peer.getByLabel('Name',{exact:true}).fill('Peer name');await peer.getByRole('button',{name:'Rename train',exact:true}).click();
    await expect(page.getByText('This train changed while you were editing.',{exact:false})).toBeVisible();await expect(page.getByLabel('Name',{exact:true})).toHaveValue('My draft');
    await expect(page.getByRole('button',{name:'Rename train',exact:true})).toBeDisabled();await page.getByRole('button',{name:'Reset draft',exact:true}).click();await expect(page.getByLabel('Name',{exact:true})).toHaveValue('Peer name');
  }finally{await context.close();}
});

 test('reference worlds expose unavailable purchase diagnostics while retaining local stock browsing',async({page})=>{
  const initial=await state(page);
  const save=readFileSync('../prototype/protocol/saves/reference-v14.json');
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:save})).ok()).toBe(true);
  await page.goto('/');await ready(page);await openPanel(page,'fleet');
  await expect(page.getByText('Rolling stock is unavailable for this world or selected pack.')).toBeVisible();
  await expect(page.getByRole('button',{name:'Get purchase quote',exact:true})).toBeDisabled();
  await page.getByLabel('Search catalog',{exact:true}).fill('Color test');await expect(page.locator('.fleet-catalog li')).toHaveCount(1);
 });
