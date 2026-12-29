import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import { ready,openPanel,exposeMapPoint,liveMixed,bootstrapSnapshot,openTask,expectTaskDisabled, stepClock,chooseCatalogVariant } from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
import type {ObservedSession} from './session.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// StadiumConstructionTests writes three production files: a 64x24 world with one
// station at (12,12,2); the same world with a stadium site at (26,26,2), placed
// by the stadium's own controller and advanced to one minute before its natural
// completion; and the snapshot after that minute (the completed stadium).
const world=readFileSync('tests/fixtures/stadium-v16.json');
const site=readFileSync('tests/fixtures/stadium-v16.json.site.json');
const oracle=JSON.parse(readFileSync('tests/fixtures/stadium-v16.json.snapshot.json','utf8'));
const stadiumId='{0EB17496-838E-43c8-941F-896EAF9396AF}';
const compatibility='protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
const snapshot=(p:Page)=>bootstrapSnapshot(p,'/api/bootstrap?'+compatibility);
// deno-lint-ignore no-explicit-any
const stadiums=(s:any)=>s.mixed.city.structures.filter((b:any)=>b.definition.contributionId===stadiumId);
// Screen point of a voxel's ground cell (64x24 world: centre column 11).
async function point(p:Page,x:number,y:number,z:number){return p.locator('canvas.world-canvas').evaluate((el,w)=>{const r=el.getBoundingClientRect(),[cx,cy]=el.dataset.camera!.split(',').map(Number),zoom=Number(el.dataset.zoom);
 return {x:r.x+r.width/2+(w.x-cx)*zoom,y:r.y+r.height/2+(w.y-cy)*zoom};},{x:16*(x-11+y)+16,y:8*(y-(x-11))-16*z+8});}
async function demand(p:Page,l:'en'|'ja',expected:string){
 await openPanel(p,'stations',l);await p.getByLabel(texts[l==='en'?0:1].stationSelect,{exact:true}).selectOption('1');await expect(p.getByTestId('station-demand')).toHaveText(expected);
}

test('P8-17 stadium: EN Owner builds it from the City buildings catalog and pays at natural completion, a JA narrow Operator removes it with the Remove tool, Observer refused, exact reopen and checkpoint restart',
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
  await sessions.replaceSave(owner,world,'P8-17 station world');
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator'),observerSession:ObservedSession=await sessions.observe(observer,'observer');
  await operator.goto('/');await ready(operator,'ja');await observer.goto('/');await ready(observer);
  await operatorSession.ready();await observerSession.ready();

  // EN Owner: the City buildings card shows the source facts and reviews a
  // level 10x6 site with nothing to pay until completion (ECON-D026).
  await expectTaskDisabled(observer,'city');
  await openTask(page,'city');
  const catalog=page.locator('#building-catalog');await chooseCatalogVariant(catalog,stadiumId);
  await expect(catalog.locator('.catalog-active')).toContainText(en.stadiumTask);
  await page.getByRole('button',{name:en.closeCatalog,exact:true}).click();
  const card=page.locator('.city-task');
  await expect(card).toContainText(en.stadiumDescription);
  await expect(card.getByText(`${en.stationaryDimensions}: 10 × 6 × 2 · ${en.price}: ¥330,000,000 · ${en.stadiumCapacity}: 40,000`,{exact:true})).toBeVisible();
  const before=await snapshot(page),cash=BigInt(before.cash);
  // A slope-free but occupied site (the station) is refused with the source message.
  await card.getByLabel(en.cityX,{exact:true}).fill('8');await card.getByLabel(en.cityY,{exact:true}).fill('8');
  await card.locator('form').getByRole('button',{name:en.stationCheck,exact:true}).click();
  await expect(card.getByTestId('city-status')).toHaveText(en.cityInvalid);
  await card.getByLabel(en.cityX,{exact:true}).fill('26');await card.getByLabel(en.cityY,{exact:true}).fill('26');
  await card.locator('form').getByRole('button',{name:en.stationCheck,exact:true}).click();
  await expect(card.getByTestId('city-status')).toHaveText(en.cityLegal);
  await expect(card.getByTestId('city-cost')).toHaveText(`${en.cornerCost}: ¥0 · ${en.stadiumChargedAtCompletion} · ${en.cityCells}: 120`);
  // The Observer's own command is refused by the server.
  const query={expectedWorldEpoch:before.worldEpoch,expectedGeometryRevision:before.mixed.geometryRevision,expectedMinute:before.tick,
   expectedContentVersion:'mixed-railway-content-1',action:'place',position:{x:26,y:26,z:2},
   definition:{packId:'fto-bundled',contributionId:stadiumId,recipeId:stadiumId},ownerId:'0',expectedOwnerRevision:'0'};
  expect((await observerSession.command({type:'command',requestId:'stadium-observer',expectedWorldEpoch:before.worldEpoch,payload:{kind:'editFixedCity',query,expectedCost:'0'}})).code).toBe('notAuthorized');
  await card.getByRole('button',{name:en.cityConfirm,exact:true}).click();
  await expect.poll(async()=>stadiums(await snapshot(operator)).map((b:{construction:unknown[]})=>b.construction.length).join()).toBe('120');
  expect(BigInt((await snapshot(page)).cash)).toBe(cash);
  expect((await snapshot(page)).mixed.economy).toBeUndefined();

  // Natural completion (the production site one minute earlier): StadiumStructure
  // spends 330,000,000 for the team, opens the season and attaches its special
  // listener 19 from the station (reach 20, uncapped share of 10).
  await sessions.replaceSave(owner,site,'P8-17 stadium site one minute before completion');
  await operatorSession.ready();await observerSession.ready();
  for(const [p,l] of [[page,'en'],[operator,'ja']] as const)await demand(p,l,'0');
  const atSite=BigInt((await snapshot(page)).cash);
  await sessions.minute(owner,()=>stepClock(page),'stadium completion');
  await assertExact((await snapshot(page)).mixed,liveMixed(oracle.mixed),'completed stadium');
  expect(atSite-BigInt((await snapshot(page)).cash)).toBe(330_000_000n);
  for(const [p,l] of [[page,'en'],[operator,'ja']] as const)await demand(p,l,'10');
  for(const [p,name] of [[page,'en'],[operator,'ja']] as const)await p.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stadium-${name}-completed.png`});
  const built=stadiums(await snapshot(operator))[0];
  await assertExact([built.owned,built.subsidiary,built.construction.length],[true,null,0],'completed stadium owner');
  await assertExact((await snapshot(operator)).mixed.economy.stadiums.map((s:{ownerId:string})=>s.ownerId),[built.id],'stadium state host');

  // JA narrow Operator: the Remove tool picks the stadium sprite by touch and
  // reviews PThreeDimStructure's 500,000 x 10 x 6 charge (ECON-F006).
  await openTask(operator,'remove');
  const jaCard=operator.locator('.remove-task');
  const at=await exposeMapPoint(operator,await point(operator,31,28,2));await operator.touchscreen.tap(at.x,at.y);
  await expect(jaCard.getByTestId('remove-status')).toHaveText(ja.removeReady);
  await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stadium-ja-removal-review.png`});
  await expect(jaCard.getByTestId('city-remove-cost')).toHaveText(`${ja.cornerCost}: ¥30,000,000`);
  const beforeRemoval=BigInt((await snapshot(page)).cash);
  await jaCard.getByRole('button',{name:ja.confirmRemoval,exact:true}).click();
  await expect.poll(async()=>stadiums(await snapshot(page)).length).toBe(0);
  const removed=await snapshot(page);
  expect(beforeRemoval-BigInt(removed.cash)).toBe(30_000_000n);
  await assertExact(removed.mixed.economy.stadiums,[],'stadium state removed');
  await assertExact(removed.mixed.queue.pending.filter((a:{handlerId:string})=>a.handlerId.startsWith('economy/stadium/')),[],'stadium callbacks cancelled');
  await assertExact(removed.mixed.stationGraph.listeners,[],'special listener detached');
  for(const [p,l] of [[page,'en'],[operator,'ja']] as const)await demand(p,l,'0');

  // Exact reopen and checkpoint restart.
  const saved=await (await page.request.get('/api/saves/download')).body();
  await sessions.replaceSave(owner,saved,'P8-17 reopen');
  await assertExact((await snapshot(page)).mixed,removed.mixed,'reopened world');
  await sessions.restartCheckpoint(worldServer,[{session:owner},{session:operatorSession,secret:'operator-test'},{session:observerSession,secret:'observer-test'}],'stadium restart');
  await assertExact((await snapshot(page)).mixed,removed.mixed,'restarted world');
  expect(errors).toEqual([]);
 }finally{await operatorContext.close();await observerContext.close();}
});
