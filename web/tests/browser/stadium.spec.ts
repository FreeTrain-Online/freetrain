import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {ready,openPanel,exposeMapPoint,liveMixed,bootstrapSnapshot} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
import type {ObservedSession} from './session.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// StadiumConstructionTests writes three production files: a 64x24 world with one
// station at (12,12,2); the same world with a stadium site at (26,26,2), placed
// by the stadium's own controller and advanced to one minute before its natural
// completion; and the snapshot after that minute (the completed stadium).
const world=readFileSync('tests/fixtures/stadium-v14.json');
const site=readFileSync('tests/fixtures/stadium-v14.json.site.json');
const oracle=JSON.parse(readFileSync('tests/fixtures/stadium-v14.json.snapshot.json','utf8'));
const stadiumId='{0EB17496-838E-43c8-941F-896EAF9396AF}';
const compatibility='protocolVersion=18&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
const snapshot=(p:Page)=>bootstrapSnapshot(p,'/api/bootstrap?'+compatibility);
// deno-lint-ignore no-explicit-any
const stadiums=(s:any)=>s.mixed.city.structures.filter((b:any)=>b.definition.contributionId===stadiumId);
// Screen point of a voxel's ground cell (64x24 world: centre column 11).
async function point(p:Page,x:number,y:number,z:number){return p.locator('canvas.world-canvas').evaluate((el,w)=>{const r=el.getBoundingClientRect(),[cx,cy]=el.dataset.camera!.split(',').map(Number),zoom=Number(el.dataset.zoom);
 return {x:r.x+r.width/2+(w.x-cx)*zoom,y:r.y+r.height/2+(w.y-cy)*zoom};},{x:16*(x-11+y)+16,y:8*(y-(x-11))-16*z+8});}
async function demand(p:Page,l:'en'|'ja',expected:string){
 await openPanel(p,'stations',l);await p.getByLabel(texts[l==='en'?0:1].stationSelect,{exact:true}).selectOption('1');await expect(p.getByTestId('station-demand')).toHaveText(expected);
}

test('P8-17 stadium: EN Owner builds with the stadium tool and pays at natural completion, a JA narrow Operator picks and removes it, Observer refused, exact reopen and checkpoint restart',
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

  // EN Owner: the special-structure tool shows the source facts and reviews a
  // level 10x6 site with nothing to pay until completion (ECON-D026).
  await expect(observer.getByRole('button',{name:en.stadiumTask,exact:true})).toBeDisabled();
  await page.getByRole('button',{name:en.stadiumTask,exact:true}).click();
  const card=page.locator('.stadium-task');
  await expect(card).toContainText(en.stadiumDescription);
  await expect(card.getByTestId('stadium-facts')).toHaveText(`${en.stationaryDimensions}: 10 × 6 × 2 · ${en.price}: ¥330,000,000 · ${en.stadiumCapacity}: 40,000`);
  const before=await snapshot(page),cash=BigInt(before.cash);
  // A slope-free but occupied site (the station) is refused with the source message.
  await card.getByLabel(en.stadiumX,{exact:true}).fill('8');await card.getByLabel(en.stadiumY,{exact:true}).fill('8');
  await card.locator('form').getByRole('button',{name:en.stationCheck,exact:true}).click();
  await expect(card.getByTestId('stadium-status')).toHaveText(en.stadiumInvalid);
  await card.getByLabel(en.stadiumX,{exact:true}).fill('26');await card.getByLabel(en.stadiumY,{exact:true}).fill('26');
  await card.locator('form').getByRole('button',{name:en.stationCheck,exact:true}).click();
  await expect(card.getByTestId('stadium-status')).toHaveText(en.stadiumLegal);
  await expect(card.getByTestId('stadium-cost')).toHaveText(`${en.cornerCost}: ¥0 · ${en.stadiumChargedAtCompletion} · ${en.cityCells}: 120`);
  // The Observer's own command is refused by the server.
  const query={expectedWorldEpoch:before.worldEpoch,expectedGeometryRevision:before.mixed.geometryRevision,expectedMinute:before.tick,
   expectedContentVersion:'mixed-railway-content-1',action:'place',position:{x:26,y:26,z:2},
   definition:{packId:'exav-stable-bundled',contributionId:stadiumId,recipeId:stadiumId},ownerId:'0',expectedOwnerRevision:'0'};
  expect((await observerSession.command({type:'command',requestId:'stadium-observer',expectedWorldEpoch:before.worldEpoch,payload:{kind:'editFixedCity',query,expectedCost:'0'}})).code).toBe('notAuthorized');
  await card.getByRole('button',{name:en.stadiumConfirm,exact:true}).click();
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
  await sessions.minute(owner,()=>page.locator('.transport .step').click(),'stadium completion');
  await assertExact((await snapshot(page)).mixed,liveMixed(oracle.mixed),'completed stadium');
  expect(atSite-BigInt((await snapshot(page)).cash)).toBe(330_000_000n);
  for(const [p,l] of [[page,'en'],[operator,'ja']] as const)await demand(p,l,'10');
  for(const [p,name] of [[page,'en'],[operator,'ja']] as const)await p.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stadium-${name}-completed.png`});
  const built=stadiums(await snapshot(operator))[0];
  await assertExact([built.owned,built.subsidiary,built.construction.length],[true,null,0],'completed stadium owner');
  await assertExact((await snapshot(operator)).mixed.economy.stadiums.map((s:{ownerId:string})=>s.ownerId),[built.id],'stadium state host');

  // JA narrow Operator: remove mode picks the stadium sprite by touch and
  // reviews PThreeDimStructure's 500,000 x 10 x 6 charge (ECON-F006).
  await operator.getByRole('button',{name:ja.stadiumTask,exact:true}).click();
  const jaCard=operator.locator('.stadium-task');
  await jaCard.getByRole('radio',{name:ja.stadiumRemove}).check();
  await jaCard.getByRole('button',{name:ja.stadiumPickRemove,exact:true}).click();
  const at=await exposeMapPoint(operator,await point(operator,31,28,2));await operator.touchscreen.tap(at.x,at.y);
  await expect(jaCard.getByTestId('stadium-status')).toHaveText(ja.stadiumRemovalLegal);
  await operator.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/stadium-ja-removal-review.png`});
  await expect(jaCard.getByTestId('stadium-cost')).toHaveText(`${ja.cornerCost}: ¥30,000,000 · ${ja.cityCells}: 120`);
  const beforeRemoval=BigInt((await snapshot(page)).cash);
  await jaCard.getByRole('button',{name:ja.stadiumConfirmRemoval,exact:true}).click();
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
