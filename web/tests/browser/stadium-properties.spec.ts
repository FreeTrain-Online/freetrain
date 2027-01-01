import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {ready,exposeMapPoint,liveMixed,bootstrapSnapshot,closePanel,stepClock} from './browser-helpers.ts';
import {renderedTool} from './map-picking.ts';
import {assertExact} from './assertions.ts';
import type {ObservedSession} from './session.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// StadiumPropertiesTests writes two production files: the P8-17 stadium world
// (station at (12,12,2), stadium owner 3 at (26,26,2)) run through two games and
// stopped one minute before the third, unnamed; and the snapshot after that minute.
const world=readFileSync('tests/fixtures/stadium-properties-v16.json');
const oracle=JSON.parse(readFileSync('tests/fixtures/stadium-properties-v16.json.snapshot.json','utf8'));
const compatibility='protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
const snapshot=(p:Page)=>bootstrapSnapshot(p,'/api/bootstrap?'+compatibility);
// deno-lint-ignore no-explicit-any
const stadium=async(p:Page)=>(await snapshot(p)).mixed.economy.stadiums.find((s:any)=>s.ownerId==='3');
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;
// Screen point of a voxel's ground cell (64x24 world: centre column 11), as stadium.spec.ts.
async function point(p:Page,x:number,y:number,z:number){return p.locator('canvas.world-canvas').evaluate((el,w)=>{const r=el.getBoundingClientRect(),[cx,cy]=el.dataset.camera!.split(',').map(Number),zoom=Number(el.dataset.zoom);
 return {x:r.x+r.width/2+(w.x-cx)*zoom,y:r.y+r.height/2+(w.y-cy)*zoom};},{x:16*(x-11+y)+16,y:8*(y-(x-11))-16*z+8});}
// StadiumStructure.onClick: the Inspect tool picks the stadium sprite and opens its properties.
async function inspectStadium(p:Page,l:'en'|'ja',touch:boolean){return test.step(`Inspect the stadium (${l})`,async()=>{
 const t=texts[l==='en'?0:1];
 await closePanel(p);await p.getByRole('button',{name:t.referenceInspect,exact:true}).click();await renderedTool(p,'inspect');
 const at=await exposeMapPoint(p,await point(p,31,28,2));
 if(touch)await p.touchscreen.tap(at.x,at.y);else await p.mouse.click(at.x,at.y);
 await expect(p.getByTestId('stadium-properties')).toBeVisible();
});}
const rows=(p:Page,id:string)=>p.getByTestId(id).locator('tbody tr');
async function cells(p:Page,id:string){return rows(p,id).evaluateAll(trs=>trs.map(tr=>[...tr.querySelectorAll('td')].map(td=>td.textContent)));}

test('P8-19 stadium properties: EN Owner and JA narrow Operator rename, reinforce and PR across a game; drafts survive the game, a peer rename stales a draft, Observer refused, exact reopen',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(240000);const [en,ja]=texts;
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const operatorContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const observerContext=await browser.newContext({baseURL});
 const operator=await operatorContext.newPage(),observer=await observerContext.newPage();
 for(const p of [operator,observer])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,world,'P8-19 stadium one minute before its third game');
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  expect((await observer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator'),observerSession:ObservedSession=await sessions.observe(observer,'observer');
  await operator.goto('/');await ready(operator,'ja');await observer.goto('/');await ready(observer);
  await operatorSession.ready();await observerSession.ready();

  // EN Owner: the dialog in source order; the building row shows the contribution name.
  await inspectStadium(page,'en',false);
  await expect(page.getByTestId('city-building-name')).toHaveText('Soccer stadium');
  await expect(page.getByTestId('stadium-name')).toHaveValue('');await expect(page.getByTestId('stadium-team')).toHaveValue('');
  expect(await cells(page,'stadium-recent')).toEqual([['3/12','Sunflash Hiroshima','1-0','24,677'],['3/19','Urawa Mets','4-2','29,056']]);
  expect(await cells(page,'stadium-upcoming')).toEqual([['3/26','Iwata Jewels'],['4/2','Nagoya Orcas'],['4/9','Osaka Gophers'],['4/16','Iwata Jewels']]);
  await expect(page.getByTestId('stadium-record')).toHaveText('This season: 2 won, 0 lost, 0 drawn');
  await expect(page.getByTestId('stadium-strength')).toHaveText('26 / 100');await expect(page.getByTestId('stadium-popularity')).toHaveText('28 / 100');
  await expect(page.getByTestId('stadium-publicize')).toHaveText(en.stadiumPublicize);await expect(page.getByTestId('stadium-reinforce')).toHaveText(en.stadiumReinforce);

  // EN Observer: read-only; its own command is refused by the server (ECON-D031).
  await inspectStadium(observer,'en',false);
  await expect(observer.getByTestId('stadium-name')).toHaveAttribute('readonly','');
  for(const id of ['stadium-ok','stadium-publicize','stadium-reinforce'])await expect(observer.getByTestId(id)).toBeDisabled();
  const before=await snapshot(page);
  expect((await observerSession.command({type:'command',requestId:'stadium-rename-observer',expectedWorldEpoch:before.worldEpoch,
   payload:{kind:'renameStadium',ownerId:'3',expectedStadiumName:null,expectedTeamName:null,stadiumName:'Observer Park',teamName:'Observer FC'}})).code).toBe('notAuthorized');

  // JA narrow Operator: Japanese labels, source opponent names and the record.
  await inspectStadium(operator,'ja',true);
  await expect(operator.getByTestId('city-building-name')).toHaveText('サッカースタジアム');
  expect(await cells(operator,'stadium-recent')).toEqual([['3/12','サソルッチェ狭島','1-0','24,677'],['3/19','浦和ブルース','4-2','29,056']]);
  await expect(operator.getByTestId('stadium-record')).toHaveText('今シーズン対戦成績　 2勝 0敗 0分');
  await expect(operator.getByRole('heading',{name:ja.stadiumRecentResults})).toBeVisible();
  await expect(operator.getByTestId('stadium-publicize')).toHaveText('チームPR強化 (10,000,000)');
  await operator.getByTestId('stadium-team').fill('緑ヶ丘FC');

  // Owner drafts both names and reviews PR, then the third game is played: the
  // drafts and the review survive the game callback that advances the owner revision.
  await page.getByTestId('stadium-name').fill('  Riverside Park ');await page.getByTestId('stadium-team').fill('Riverside FC');
  await page.getByTestId('stadium-publicize').click();
  await expect(page.getByTestId('stadium-review')).toContainText('Boost team PR for ¥10,000,000? Popularity 28 → 38.');
  const revision=(await snapshot(page)).mixed.city.structures.find((s:{id:string})=>s.id==='3').revision;
  await sessions.minute(owner,()=>stepClock(page),'third game');
  await assertExact((await snapshot(page)).mixed,liveMixed(oracle.mixed),'third game matches production');
  expect(BigInt((await snapshot(page)).mixed.city.structures.find((s:{id:string})=>s.id==='3').revision)).toBeGreaterThan(BigInt(revision));
  await expect(rows(page,'stadium-recent')).toHaveCount(3);
  expect((await cells(page,'stadium-recent'))[2]).toEqual(['3/26','Iwata Jewels','4-4','24,098']);
  expect((await cells(page,'stadium-upcoming')).at(-1)).toEqual(['4/23','Urawa Mets']);
  await expect(page.getByTestId('stadium-record')).toHaveText('This season: 2 won, 0 lost, 1 drawn');
  await expect(operator.getByTestId('stadium-record')).toHaveText('今シーズン対戦成績　 2勝 0敗 1分');
  await expect(page.getByTestId('stadium-name')).toHaveValue('  Riverside Park ');await expect(operator.getByTestId('stadium-team')).toHaveValue('緑ヶ丘FC');
  await expect(page.getByTestId('stadium-review')).toBeVisible();
  await page.screenshot({path:evidence('stadium-properties-en-after-game')});
  const cash=BigInt((await snapshot(page)).cash);
  await page.getByTestId('stadium-invest-confirm').click();
  await expect(page.getByTestId('stadium-invest-status')).toHaveText(en.stadiumPublicized);
  await expect(page.getByTestId('stadium-popularity')).toHaveText('38 / 100');
  expect(cash-BigInt((await snapshot(page)).cash)).toBe(10_000_000n);
  await page.getByTestId('stadium-ok').click();
  await expect(page.getByTestId('stadium-names-status')).toHaveText(en.stadiumNamesApplied);
  // The stadium's own name never replaces the contribution name.
  await expect(page.getByTestId('city-building-name')).toHaveText('Soccer stadium');
  await assertExact([(await stadium(page)).stadiumName,(await stadium(page)).teamName],['Riverside Park','Riverside FC'],'trimmed names');
  expect(BigInt((await snapshot(page)).cash)).toBe(cash-10_000_000n);

  // The Operator's draft was edited from the unnamed stadium: stale until Cancel.
  await expect(operator.getByTestId('stadium-names-status')).toHaveText(ja.stadiumNamesStale);
  await expect(operator.getByTestId('stadium-ok')).toBeDisabled();
  await expect(operator.getByTestId('city-building-name')).toHaveText('サッカースタジアム');
  await operator.screenshot({path:evidence('stadium-properties-ja-stale')});
  await operator.getByTestId('stadium-cancel').click();
  await expect(operator.getByTestId('stadium-name')).toHaveValue('Riverside Park');await expect(operator.getByTestId('stadium-team')).toHaveValue('Riverside FC');
  await operator.getByTestId('stadium-team').fill('リバーサイドFC');await operator.getByTestId('stadium-ok').click();
  await expect(operator.getByTestId('stadium-names-status')).toHaveText(ja.stadiumNamesApplied);
  await expect(page.getByTestId('stadium-team')).toHaveValue('リバーサイドFC');
  // A raw rename on the superseded basis is refused (a second browser's stale draft).
  expect((await operatorSession.command({type:'command',requestId:'stadium-rename-stale',expectedWorldEpoch:before.worldEpoch,
   payload:{kind:'renameStadium',ownerId:'3',expectedStadiumName:'Riverside Park',expectedTeamName:'Riverside FC',stadiumName:'X',teamName:'Y'}})).code).toBe('staleRevision');
  // Operator reinforces: review, then Confirm (charged at the source price).
  await operator.getByTestId('stadium-reinforce').click();
  await expect(operator.getByTestId('stadium-review')).toContainText('¥10,000,000でチーム戦力を補強しますか？ 戦力 26 → 36');
  await operator.getByTestId('stadium-invest-confirm').click();
  await expect(operator.getByTestId('stadium-strength')).toHaveText('36 / 100');
  await expect(page.getByTestId('stadium-strength')).toHaveText('36 / 100');
  await assertExact([(await stadium(page)).strength,(await stadium(page)).popularity],[36,38],'levels');

  // Exact reopen keeps the names and the season.
  const named=await snapshot(page);
  const saved=await (await page.request.get('/api/saves/download')).body();
  await sessions.replaceSave(owner,saved,'P8-19 reopen');
  await assertExact((await snapshot(page)).mixed,named.mixed,'reopened world');
  await inspectStadium(page,'en',false);
  await expect(page.getByTestId('stadium-name')).toHaveValue('Riverside Park');await expect(page.getByTestId('stadium-team')).toHaveValue('リバーサイドFC');
  expect(errors).toEqual([]);
 }finally{await operatorContext.close();await observerContext.close();}
});
