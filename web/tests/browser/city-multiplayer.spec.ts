import {readFileSync} from 'node:fs';
import {test,expect,type Page,type WebSocketRoute} from './fixtures.ts';
import {canonicalState as state,closePanel,liveMixed,openPanel,ready,savedMixed} from './browser-helpers.ts';
import {assertExact,waitForExact} from './assertions.ts';
import {browserFixture} from './generated-fixtures.ts';
import {renderedCamera} from './map-picking.ts';

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8')),ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;
const download=async(p:Page)=>(await p.request.get('/api/saves/download')).body();
const fields=['landPriceScale','maximumPricePower','strengthDiffusion','replacementFactor','populationScale','populationPower','alpha',
 'updateFrequencyHours','landValuePower','diffusion','bareConductivity'] as const;
const values=(s:Record<string,number>)=>Object.fromEntries(fields.map(f=>[f,s[f]]));
const input=(p:Page,f:string)=>p.locator(`[data-testid="development-settings"] input[data-field="${f}"]`);

test('P7-30 EN owner and JA narrow operator share seeded growth, settings drafts, a lost receipt, roles, rejoin and world replacement',async({page,browser,baseURL,sessions})=>{
 test.setTimeout(180000);
 const path=browserFixture('mixedCity'),baseline=readFileSync(path);
 const site=JSON.parse(readFileSync(path+'.site.json','utf8')),m=JSON.parse(readFileSync(path+'.milestones.json','utf8'));
 const base=JSON.parse(baseline.toString('utf8'));
 expect(BigInt(base.clock.absoluteMinute)).toBe(BigInt(m.siteMinute)-1n);
 let socket:WebSocketRoute|undefined,lose=false,last:any,commands=0;const receipts:any[]=[],errors:string[]=[];
 // transport-test: Lose the owner's settings acknowledgement after server acceptance, then replay its exact receipt.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();socket=server;
  route.onMessage(message=>{const d=JSON.parse(String(message));if(d.payload?.kind==='configureCitySettings'){commands++;last=d;}server.send(message);});
  server.onMessage(message=>{const d=JSON.parse(String(message));
   if(d.type==='accepted'||d.type==='rejected'){receipts.push(d);if(lose&&d.requestId===last?.requestId){lose=false;server.close();route.close();return;}}
   route.send(message);});
 });
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 for(const p of [page,peer])p.on('pageerror',e=>errors.push(String(e)));
 const operator=await sessions.observe(peer,'operator');
 try{
  await page.goto('/');await ready(page);
  let s=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:baseline})).ok()).toBe(true);
  await ready(page);
  expect((await peer.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  const loaded=await sessions.checkpoint(operator,'operator joins the mixed city');
  await waitForExact(async()=>(await state(page)).mixed,loaded.mixed,'owner and operator share the baseline');
  const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.dataset.instance='city-multiplayer');

  // The Owner opens a settings draft; the JA Operator advances shared time.
  await openPanel(page,'development');
  const panel=page.getByTestId('development-settings'),apply=panel.getByRole('button',{name:en.developmentApply,exact:true});
  const shown=Object.fromEntries(await Promise.all(fields.map(async f=>[f,await input(page,f).inputValue()] as const)));
  await input(page,'replacementFactor').fill('3');await expect(apply).toBeEnabled();
  const camera=await renderedCamera(page);
  s=await state(page);
  expect((await operator.command({type:'command',requestId:'p7-30-step',expectedWorldEpoch:s.worldEpoch,payload:{kind:'step'}})).type).toBe('accepted');
  // The development build is shared exactly by both browsers.
  const grown=await sessions.checkpoint(operator,'development build minute');
  await assertExact(grown.mixed,liveMixed(site.mixed),'site minute matches the seeded trace');
  await waitForExact(async()=>(await state(page)).mixed,grown.mixed,'owner sees the site');
  expect(grown.mixed.city.structures.find((x:any)=>x.id===m.siteId)).toMatchObject({caller:'automated',owned:false});
  // Unrelated growth keeps the Owner's draft, local camera and canvas.
  await expect(input(page,'replacementFactor')).toHaveValue('3');
  await expect(page.getByTestId('development-stale')).toHaveCount(0);await expect(apply).toBeEnabled();
  await assertExact(await renderedCamera(page),camera,'owner camera');
  await expect(canvas).toHaveAttribute('data-instance','city-multiplayer');
  await page.screenshot({path:evidence('city-multiplayer-en-draft')});

  // Apply loses its acknowledgement: the outcome is unresolved, never replayed.
  const before=await download(page);lose=true;
  await input(page,'replacementFactor').press('Enter');
  await expect(page.getByText(en.unresolved).first()).toBeVisible();
  await ready(page);expect(commands).toBe(1);
  const accepted=receipts.find(r=>r.requestId===last.requestId);expect(accepted.type).toBe('accepted');
  const applied=await download(page);expect(applied.equals(before)).toBe(false);
  const settings=(await savedMixed(page)).city!.settings;
  expect(settings.replacementFactor).toBe(3);
  await assertExact({...settings,replacementFactor:site.mixed.city.settings.replacementFactor},site.mixed.city.settings,'only replacementFactor changed');
  await assertExact((await savedMixed(page)).queue,site.mixed.queue,'settings keep the callback queue');
  await assertExact((await savedMixed(page)).city!.plans,site.mixed.city.plans,'settings keep the plans');
  // The disconnect gate closed the panel. The shell kept the draft, which now
  // names replaced values: review, not a second Apply.
  await openPanel(page,'development');
  await expect(page.getByTestId('development-stale')).toHaveText(en.developmentStale);await expect(apply).toBeDisabled();
  await panel.getByRole('button',{name:en.developmentCancel,exact:true}).click();
  await expect(input(page,'replacementFactor')).toHaveValue('3');
  // The identical receipt returns the original acceptance; a new request ID
  // with the old expected values is stale. Neither changes the world.
  let count=receipts.length;socket!.send(JSON.stringify(last));await expect.poll(()=>receipts.length).toBe(count+1);
  await assertExact(receipts.at(-1),accepted,'retried receipt');
  count=receipts.length;socket!.send(JSON.stringify({...last,requestId:'p7-30-new-request'}));await expect.poll(()=>receipts.length).toBe(count+1);
  expect(receipts.at(-1)).toMatchObject({type:'rejected',code:'staleRevision'});
  expect((await download(page)).equals(applied)).toBe(true);
  await waitForExact(async()=>(await state(peer)).mixed,(await state(page)).mixed,'operator receives the applied settings');

  // The Operator reads the live values but cannot apply them by any path.
  await openPanel(peer,'development','ja');
  await expect(peer.getByTestId('development-owner-only')).toHaveText(ja.developmentOwnerOnly);
  await expect(input(peer,'replacementFactor')).toHaveValue('3');await expect(input(peer,'replacementFactor')).toBeDisabled();
  await peer.screenshot({path:evidence('city-multiplayer-ja-operator')});
  s=await state(page);
  const denied=await operator.command({type:'command',requestId:'p7-30-operator-settings',expectedWorldEpoch:s.worldEpoch,
   payload:{kind:'configureCitySettings',expected:values(settings),settings:{...values(settings),alpha:0.25}}});
  expect(denied).toMatchObject({type:'rejected',code:'notAuthorized'});
  await closePanel(peer);

  // Rejoin as an Observer: cold join converges exactly and every write is denied.
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.reload();await ready(peer,'ja');
  const rejoined=await sessions.checkpoint(operator,'observer rejoins');
  await waitForExact(async()=>(await state(page)).mixed,rejoined.mixed,'owner and observer agree after rejoin');
  for(const [id,payload] of [['p7-30-observer-step',{kind:'step'}],['p7-30-observer-cancel',{kind:'cancelCityConstruction',query:{expectedWorldEpoch:s.worldEpoch,
   expectedRevision:rejoined.revision,expectedMinute:rejoined.tick,expectedContentVersion:rejoined.contentVersion,ownerId:m.siteId,expectedOwnerRevision:'0'}}]] as const){
   expect(await operator.command({type:'command',requestId:id,expectedWorldEpoch:s.worldEpoch,payload} as any)).toMatchObject({type:'rejected',code:'notAuthorized'});
  }
  expect((await peer.request.get('/api/saves/download')).status()).toBe(403);
  expect((await download(page)).equals(applied)).toBe(true);

  // World replacement discards the Owner's draft and fences the old epoch.
  await input(page,'alpha').fill('0.25');await expect(apply).toBeEnabled();
  s=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:baseline})).ok()).toBe(true);
  const replaced=await sessions.checkpoint(operator,'world replacement');
  expect(BigInt(replaced.worldEpoch)).toBe(BigInt(s.worldEpoch)+1n);
  await assertExact(replaced.mixed,liveMixed(base.mixed),'replacement is the baseline');
  await waitForExact(async()=>(await state(page)).mixed,replaced.mixed,'owner sees the replacement');
  // Replacement closes panels; reopening shows the replaced world, not the draft.
  await openPanel(page,'development');
  for(const f of fields)await expect(input(page,f)).toHaveValue(shown[f]);
  await expect(apply).toBeDisabled();await expect(page.getByTestId('development-stale')).toHaveCount(0);
  await expect(canvas).toHaveAttribute('data-instance','city-multiplayer');
  count=receipts.length;socket!.send(JSON.stringify(last));await expect.poll(()=>receipts.length).toBe(count+1);
  expect(receipts.at(-1)).toMatchObject({type:'rejected',code:'staleEpoch'});
  expect((await download(page)).equals(baseline)).toBe(true);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
