import {savedHeatNumbers} from '../helpers/saved-heat.ts';
import { bundledCatalog } from '../helpers/prepared-content.ts';
import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,exposeMapPoint,liveMixed,openPanel,ready,savedMixed,setGameSpeed,expectCompletedCity,stepClock} from './browser-helpers.ts';
import {assertExact} from './assertions.ts';
import {browserFixture} from './generated-fixtures.ts';
import {panMapBy,projectMapPoint,renderedCamera,renderedTool} from './map-picking.ts';
import {restartWorldServer,type ObservedSession} from './session.ts';

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8')),ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const catalog=bundledCatalog();
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;

// Pick one opaque 3x3 sample of the actual recipe frame drawn at a voxel.
async function pickCity(page:Page,building:any,text:Record<string,string>,touch:boolean){return test.step('Pick the city owner on the map',async()=>{
 await closePanel(page);await page.getByRole('button',{name:text.referenceInspect,exact:true}).click();await renderedTool(page,'inspect');
 const site=building.construction.length>0,voxel=site?building.construction.find((c:any)=>c.offset.x===0&&c.offset.y===0&&c.offset.z===0):null;
 const recipe=site?`system:construction/ground/${voxel.cell.ground}`:building.definition.recipeId;
 const frame=catalog.renderRecipes.find((r:any)=>r.id===recipe).frames.find((f:any)=>f.status==='ready'&&f.cell.every((v:number)=>v===0));
 const mask=catalog.masks[frame.masks['spring/day']];let sample:any;
 for(let y=1;y<mask.length-1&&!sample;y++)for(let x=1;x<mask[y].length-1&&!sample;x++)
  if(mask.slice(y-1,y+2).every((r:string)=>r.slice(x-1,x+2)==='111'))sample={x:x+.5,y:y+.5};
 expect(sample).toBeTruthy();
 const center=Math.floor(((await state(page)).map.height-1)/2),l=building.location;
 const q={x:16*(l.x-center+l.y)-frame.anchor[0]+sample.x,y:8*(l.y-l.x+center)-16*l.z-frame.anchor[1]+sample.y};
 const before=await renderedCamera(page);
 const centered=await panMapBy(page,{x:(q.x-before.x)*before.zoom,y:(q.y-before.y)*before.zoom});
 await exposeMapPoint(page,(await projectMapPoint(page,q,centered)).point);
 const {point}=await projectMapPoint(page,q,await renderedCamera(page));
 if(touch)await page.touchscreen.tap(point.x,point.y);else await page.mouse.click(point.x,point.y);
 await expect(page.getByTestId('selected-object')).toContainText(`${text===ja?'建物':'Building'} · ${building.id}`);
});}

test('P7-29 EN owner and JA narrow touch observer watch seeded development build, complete and feed service; reopen and restart keep milestones',async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(240000);
 const path=browserFixture('mixedCity'),baseline=readFileSync(path);
 const site=JSON.parse(readFileSync(path+'.site.json','utf8')),completed=JSON.parse(readFileSync(path+'.completed.json','utf8'));
 const m=JSON.parse(readFileSync(path+'.milestones.json','utf8'));
 const base=JSON.parse(baseline.toString('utf8'));
 // The fixture is the commands-built city one minute before the development build.
 expect(BigInt(base.clock.absoluteMinute)).toBe(BigInt(m.siteMinute)-1n);
 expect(base.mixed.city.structures.some((s:any)=>s.caller==='automated')).toBe(false);
 expect(base.mixed.city.settings.landPriceScale).toBe(m.landPriceScale);
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 const errors:string[]=[];for(const p of [page,peer])p.on('pageerror',e=>errors.push(String(e)));
 const owner:ObservedSession=await sessions.observe(page,'owner');await sessions.observe(peer,'observer');
 let serial=0;
 const step=async()=>{const s=await state(page);const r=await owner.command({type:'command',requestId:'mixed-city-'+(++serial),expectedWorldEpoch:s.worldEpoch,payload:{kind:'step'}});expect(r.type).toBe('accepted');};
 const station=async(p:Page,text:Record<string,string>,language:string)=>{
  await openPanel(p,'stations',language);await p.getByLabel(text.stationSelect,{exact:true}).selectOption(m.station);
  await expect(p.getByTestId('station-information-name')).toContainText(m.station);
 };
 try{
  await page.goto('/');await ready(page);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await sessions.replaceSave(owner,baseline,'mixed city baseline');await ready(page);await ready(peer,'ja');

  // Service from real city providers is already running at both stations.
  await station(page,en,'en');
  expect(Number((await page.getByTestId('station-calls-yesterday').innerText()).replace(/\D/g,''))).toBeGreaterThan(0);
  expect(Number((await page.getByTestId('station-boarded-yesterday').innerText()).replace(/\D/g,''))).toBeGreaterThan(0);
  await closePanel(page);

  // 04:00: the hourly development step accepts its fit and starts the site.
  await sessions.minute(owner,()=>stepClock(page),'development build minute');
  await assertExact((await state(page)).mixed,liveMixed(site.mixed),'site minute matches the seeded trace');
  const building=site.mixed.city.structures.find((s:any)=>s.id===m.siteId);
  expect(building).toMatchObject({caller:'automated',owned:false,location:m.location});
  await pickCity(page,building,en,false);
  await expect(page.getByTestId('city-building-name')).toContainText('Construction site');
  await expect(page.getByTestId('city-ownership')).toHaveAttribute('data-owned','false');
  await expect(page.getByTestId('city-ownership')).toHaveText(en.cityUnownedSite);
  await expect(page.getByTestId('market-trade')).toHaveCount(0);
  await expect(page.getByTestId('land-current-value')).toHaveText(/^¥[\d,]+$/);
  await expect(page.locator('.primary-panel')).not.toContainText(en.landUnowned);
  await page.screenshot({path:evidence('mixed-city-en-site')});
  await pickCity(peer,building,ja,true);
  await expect(peer.getByTestId('city-building-name')).toContainText('建設現場');
  await expect(peer.getByTestId('city-ownership')).toHaveText(ja.cityUnownedSite);
  await peer.screenshot({path:evidence('mixed-city-ja-site')});
  await closePanel(page);await closePanel(peer);

  // Run at double speed, pause short of completion, then step to the exact minute.
  // P9-04: a speed choice also resumes the paused clock (ExAV timer.Start()).
  await setGameSpeed(page,2);
  await expect.poll(async()=>(await state(page)).playbackRate).toBe(2);
  await expect.poll(async()=>BigInt((await state(page)).tick)>=BigInt(m.completedMinute)-120n,{timeout:60000}).toBe(true);
  await page.locator('.transport button').first().click();
  await expect.poll(async()=>(await state(page)).paused).toBe(true);
  let tick=BigInt((await state(page)).tick);expect(tick).toBeLessThan(BigInt(m.completedMinute));
  for(;tick<BigInt(m.completedMinute);tick++)await step();
  const done=await sessions.checkpoint(owner,'completion minute');
  await assertExact(done.mixed,liveMixed(completed.mixed),'completion matches the seeded trace');
  const finished=completed.mixed.city.structures.find((s:any)=>s.id===m.completedId);
  expect(finished.construction).toEqual([]);
  expect(completed.mixed.stationGraph.listeners.find((l:any)=>l.providerId===m.completedId).stations).toContain(m.station);
  await pickCity(page,finished,en,false);
  await expectCompletedCity(page,en);
  await expect(page.getByTestId('city-ownership')).toHaveText(en.cityUnowned);
  await expect(page.getByTestId('city-residents')).toBeVisible();
  await page.screenshot({path:evidence('mixed-city-en-completed')});
  // The JA observer reads the raised demand of the serving station.
  await station(peer,ja,'ja');
  await expect(peer.getByTestId('station-demand')).toHaveText(new Intl.NumberFormat('ja').format(m.demandAfter));
  expect(m.demandAfter).toBeGreaterThan(m.demandBefore);
  await peer.screenshot({path:evidence('mixed-city-ja-station')});

  // Save/reopen and backend restart keep milestones, cash, owners and the queue.
  const bytes=await(await page.request.get('/api/saves/download')).body();
  await sessions.replaceSave(owner,bytes,'reopen completed city');await ready(page);await ready(peer,'ja');
  const reopened=await savedMixed(page);
  const city=completed.mixed.city;
  await assertExact(reopened,{...completed.mixed,city:{...city,heat:savedHeatNumbers(city.heat)}},'reopened save');
  await restartWorldServer(worldServer);
  for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:p===page?'':'observer-test'}})).ok()).toBe(true);
  await page.reload();await peer.reload();await ready(page);await ready(peer,'ja');
  const restarted=await savedMixed(page);
  await assertExact(restarted.accounts,completed.mixed.accounts,'cash and bookings');
  await assertExact(restarted.city!.structures.map(s=>[s.id,s.owned,s.caller]),completed.mixed.city.structures.map((s:any)=>[s.id,s.owned,s.caller]),'owners');
  await assertExact(restarted.queue,completed.mixed.queue,'callback queue');
  await assertExact(restarted.city!.plans,completed.mixed.city.plans,'development plans');
  for(const p of [page,peer])await assertExact((await state(p)).mixed,liveMixed(completed.mixed),'restarted live state');
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
