import { bundledCatalog, bundledProfilesData } from '../helpers/prepared-content.ts';
import { restartWorldServer } from './session.ts';
import { assertExact, waitForExact } from './assertions.ts';
import {readFileSync} from 'node:fs';
import { test, expect, type Page } from './fixtures.ts';
import {canonicalState as state,ready,closePanel,exposeMapPoint} from './browser-helpers.ts';
const profile=bundledProfilesData().stationProfile;
const catalog=bundledCatalog();
const definition=profile.definitions.find((d:any)=>d.sizeX===1&&d.sizeY===1&&d.height===1).reference;
const compat='protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
const save=async(p:Page)=>(await p.request.get('/api/saves/download')).body();
test.use({hasTouch:true});
async function pick(page:Page,p:any,ja=false,readOnly=false){return test.step("Pick the intended station or platform",async()=>{
 await closePanel(page);await page.getByRole('button',{name:ja?'確認':'Inspect',exact:true}).click();
 await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-presentation','ready');
 const frame=catalog.renderRecipes.find((r:any)=>r.id===(p.kind==='wide'?`system:fat-${p.direction/2%2}`:`system:thin-${p.direction}`)).frames[0],mask=catalog.masks[frame.masks['spring/day']];
 let sample:{x:number;y:number}|undefined;
 for(let y=1;y<mask.length-1&&!sample;y++)for(let x=1;x<mask[y].length-1&&!sample;x++)if(mask.slice(y-1,y+2).every((r:string)=>r.slice(x-1,x+2)==='111'))sample={x:x+.5,y:y+.5};
 expect(sample).toBeTruthy();
 const point=await page.locator('canvas.world-canvas').evaluate((el,a)=>{const r=el.getBoundingClientRect(),[cx,cy]=el.dataset.camera!.split(',').map(Number),zoom=Number(el.dataset.zoom),x=a.location.x-19,y=a.location.y;return {x:r.x+r.width/2+(16*(x+y)-a.anchor[0]+a.sample.x-cx)*zoom,y:r.y+r.height/2+(8*(y-x)-16*a.location.z-a.anchor[1]+a.sample.y-cy)*zoom};},{location:p.location,anchor:frame.anchor,sample:sample!});
 const exposed=await exposeMapPoint(page,point);if(ja)await page.touchscreen.tap(exposed.x,exposed.y);else await page.mouse.click(exposed.x,exposed.y);
 await expect(page.getByTestId('platform-properties')).toHaveAttribute('data-platform-id',p.id);
 await expect(page.getByLabel(ja?'駅との接続':'Station connection',{exact:true})).toBeVisible();
 if(!readOnly)await expect(page.getByLabel(ja?'駅との接続':'Station connection',{exact:true})).toBeEnabled();
});}
for(const ja of [false,true])test(`P6-12 ${ja?'JA narrow touch':'EN desktop'} platform properties connect reconnect clear conflicts parent removal and exact peer reopen`,async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(180000);if(ja)await page.setViewportSize({width:430,height:860});await page.addInitScript(ja=>localStorage.setItem('freetrain-online.locale',ja?'ja':'en'),ja);
 const errors:string[]=[];let serial=0;
 page.on('pageerror',e=>errors.push(String(e)));
 const observedSession=await sessions.observe(page,'page');
 const context=await browser.newContext({baseURL}),peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 async function command(payload:any){return test.step("Send a correlated domain command",async()=>{const requestId='properties-'+(++serial),s=await state(page);expect((await observedSession.command({type:'command',requestId,expectedWorldEpoch:s.worldEpoch,payload})).type).toBe('accepted');});}
 async function station(x:number,y:number,remove?:any){return test.step("Prepare a station through the server",async()=>{const s=await state(page),query={expectedWorldEpoch:s.worldEpoch,expectedGeometryRevision:s.mixed?.geometryRevision??s.terrain.geometryRevision,expectedMinute:s.tick,expectedContentVersion:s.contentVersion,action:remove?'remove':'place',position:{x,y,z:2},definition:remove?null:definition,stationId:remove?.id??'0',expectedStationRevision:remove?.revision??'0'};
  const r=await page.request.post('/api/station/building/preview?'+compat,{data:query});expect(r.ok()).toBe(true);const q=await r.json();expect(q.legal,q.reason).toBe(true);await command({kind:'editStationBuilding',query,expectedCost:q.cost});});}
 async function place(x:number,y:number,wide=false){return test.step("Place a platform through the server",async()=>{const s=await state(page),query:any={expectedWorldEpoch:s.worldEpoch,expectedGeometryRevision:s.mixed.geometryRevision,expectedMinute:s.tick,expectedContentVersion:s.contentVersion,action:'place',position:{x,y,z:2},direction:2,length:4,platformId:'0',expectedPlatformRevision:'0',...(wide?{secondLane:false}:{roof:false})};
  const r=await page.request.post('/api/station/'+(wide?'wide-platform':'platform')+'/preview?'+compat,{data:query}),q=await r.json();expect(q.legal,q.reason).toBe(true);await command({kind:wide?'editWidePlatform':'editThinPlatform',query,expectedCost:q.cost});});}
 const label=(en:string,jp:string)=>ja?jp:en;
 const name=()=>page.getByLabel(label('Platform name','ホーム名'),{exact:true}),host=()=>page.getByLabel(label('Station connection','駅との接続'),{exact:true});
 const saved=(id:string,read:(p:any)=>unknown)=>expect.poll(async()=>read((await state(peer)).mixed.stationGraph.platforms.find((p:any)=>p.id===id)));
 const savedName=(id:string)=>saved(id,p=>p.name),savedHost=(id:string)=>saved(id,p=>p.hostId),savedBell=(id:string)=>saved(id,p=>p.bell.contributionId);
 try{
  await page.goto('/');await ready(page,ja?'ja':'en');const s=await state(page),r=await page.request.post('/api/worlds/empty/preview',{data:{name:'Platform properties',dimensions:{h:48,v:40,z:8},waterLevel:2,epoch:s.worldEpoch,revision:s.revision}}),candidate=await r.json();expect(r.ok()).toBe(true);
  expect((await page.request.post('/api/worlds/empty/commit',{data:{id:candidate.id,requestHash:candidate.requestHash,candidateHash:candidate.candidateHash,epoch:s.worldEpoch,revision:s.revision}})).ok()).toBe(true);await ready(page,ja?'ja':'en');
  expect((await peer.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);await peer.goto('/');await ready(peer);
  await station(19,25);await station(24,24);await place(25,25);await place(25,28,true);await place(25,31);
  let g=(await state(page)).mixed.stationGraph;const [a,b]=g.buildings.map((b:any)=>b.id),[slim,wide,child]=g.platforms;
  const accounts=(await state(page)).mixed.journalCursor,queue=(await state(page)).mixed.queue;
  await pick(page,slim,ja);await expect(page.getByText(label('Wide-platform track connections','広いホームの線路接続'),{exact:true})).toHaveCount(0);
  // A new platform has no bell of its own: it follows the world's default (default-bell.spec.ts).
  const bellSelect=page.getByLabel(label('Departure bells','発車ベル'),{exact:true});
  await expect(bellSelect).toHaveValue('');await expect(bellSelect.locator('option').first()).toHaveText(ja?/^ワールドの既定（.+）$/:/^World default \(.+\)$/);
  // The connection and the bell save when they are picked, one after another without waiting.
  await host().selectOption(b);await bellSelect.selectOption(profile.bells[2].contributionId);await savedHost(slim.id).toBe(b);await savedBell(slim.id).toBe(profile.bells[2].contributionId);
  await expect(host()).toHaveValue(b);await expect(bellSelect).toHaveValue(profile.bells[2].contributionId);await expect(page.locator('.panel-footer')).toHaveCount(0);
  const before=await save(page);await page.getByRole('button',{name:label('Preview bell','ベルを試聴'),exact:true}).click();await assertExact(await save(page),before,"await save(page)");
  // A pick takes the focus from the name: both are saved.
  await name().fill('Independent / 独立ホーム');await bellSelect.focus();await bellSelect.selectOption(profile.bells[3].contributionId);await savedBell(slim.id).toBe(profile.bells[3].contributionId);await savedName(slim.id).toBe('Independent / 独立ホーム');await expect(name()).toHaveValue('Independent / 独立ホーム');
  await assertExact((await state(page)).mixed.stationGraph.platforms[0].bell,profile.bells[3],"(await state(page)).mixed.stationGraph.platforms[0].bell");
  // The standard bell can be the platform's own choice, and the choice can be given back.
  const standard=profile.bells.find((b:any)=>b.contributionId==='{9B087AEA-6E9C-48cd-A1F3-1B774500752E}');
  for(const [value,own] of [[standard.contributionId,true],['',undefined]] as const){
   await bellSelect.selectOption(value);await saved(slim.id,p=>[p.bell.contributionId,p.ownBell]).toEqual([standard.contributionId,own]);await expect(bellSelect).toHaveValue(value);
  }
  // Closing the panel saves the name and never asks. Escape restores it, and an empty one is not saved.
  const dialog=page.locator('.decision-dialog');
  await name().fill('Applied on close / 適用');await closePanel(page);await expect(page.locator('.primary-panel')).toHaveCount(0);await expect(dialog).toHaveCount(0);await savedName(slim.id).toBe('Applied on close / 適用');await pick(page,slim,ja);
  await name().fill('Undone');await name().press('Escape');await expect(name()).toHaveValue('Applied on close / 適用');await name().fill('  ');await name().press('Enter');await expect(name()).toHaveValue('Applied on close / 適用');
  await host().selectOption('');await savedHost(slim.id).toBe(null);await expect(page.getByTestId('platform-disconnected')).toBeVisible();
  await host().selectOption(wide.id);await savedHost(slim.id).toBe(wide.id);await expect(host().locator('option:checked')).toHaveText(`${wide.name} · ${wide.id} → ${g.buildings[0].name}`);
  // Child links remain source ordered. Reparenting the wide platform clears both.
  await pick(page,child,ja);await host().selectOption(wide.id);await savedHost(child.id).toBe(wide.id);await name().fill('Child / 子');await name().press('Enter');await savedName(child.id).toBe('Child / 子');
  await pick(page,wide,ja);await expect(page.getByText(label('Wide-platform track connections','広いホームの線路接続'),{exact:true})).toBeVisible();
  await name().fill('Parent / 親');await name().press('Enter');await host().selectOption(b);await bellSelect.selectOption(profile.bells[2].contributionId);await savedHost(wide.id).toBe(b);await savedBell(wide.id).toBe(profile.bells[2].contributionId);await savedName(wide.id).toBe('Parent / 親');
  g=(await state(page)).mixed.stationGraph;expect(g.platforms.filter((p:any)=>p.id!==wide.id).every((p:any)=>p.hostId===null)).toBe(true);expect(g.platforms.find((p:any)=>p.id===wide.id).hostId).toBe(b);
  // A peer's name wins over one still being typed.
  await name().fill('Local draft');await pick(peer,wide);await peer.getByLabel('Platform name',{exact:true}).fill('Peer / 相手');await peer.getByLabel('Platform name',{exact:true}).press('Enter');
  await savedName(wide.id).toBe('Peer / 相手');await expect.poll(async()=>(await state(page)).mixed.stationGraph.platforms.find((p:any)=>p.id===wide.id).name).toBe('Peer / 相手');await expect(name()).toHaveValue('Local draft');await name().press('Enter');await expect(name()).toHaveValue('Peer / 相手');
  // A peer's pick shows here at once, and the name being typed stays.
  await name().fill('Keep after removal');await peer.getByLabel('Departure bells',{exact:true}).selectOption(profile.bells[4].contributionId);await expect(bellSelect).toHaveValue(profile.bells[4].contributionId);
  g=(await state(page)).mixed.stationGraph;await station(24,24,g.buildings.find((s:any)=>s.id===b));await expect(host()).toHaveValue('');await expect(host().locator(`option[value="${b}"]`)).toHaveCount(0);await expect(name()).toHaveValue('Keep after removal');
  await name().press('Enter');await savedName(wide.id).toBe('Keep after removal');
  await host().selectOption(a);await savedHost(wide.id).toBe(a);await name().fill('Final parent / 最終');await name().press('Enter');await savedName(wide.id).toBe('Final parent / 最終');
  const final=await save(page);g=(await state(page)).mixed.stationGraph;
  expect((await state(page)).mixed.journalCursor).toBe(String(BigInt(accounts)+1n)); // removed station, properties are free
  expect((await state(page)).mixed.queue.pending).toHaveLength(queue.pending.length-2);
  await waitForExact(async()=>(await state(peer)).mixed.stationGraph,g,"async()=>(await state(peer)).mixed.stationGraph");
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/platform-properties-${ja?'ja':'en'}.png`});
  await closePanel(peer);const current=await state(page);expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:final})).ok()).toBe(true);await ready(page,ja?'ja':'en');await ready(peer);await assertExact(await save(page),final,"await save(page)");
  await restartWorldServer(worldServer);for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:p===page?'':'operator-test'}})).ok()).toBe(true);await page.reload();await peer.reload();await ready(page,ja?'ja':'en');await ready(peer);await assertExact(await save(page),final,"await save(page)");
  await pick(page,g.platforms.find((p:any)=>p.id===wide.id),ja);await expect(name()).toHaveValue('Final parent / 最終');await expect(host()).toHaveValue(a);await expect(page.getByLabel(label('Departure bells','発車ベル'),{exact:true})).toHaveValue(profile.bells[4].contributionId);
  // World replacement drops a name being typed and never replays it.
  await name().fill('Replaced draft');const replaced=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+replaced.worldEpoch,{data:final})).ok()).toBe(true);await ready(page,ja?'ja':'en');await expect(dialog).toHaveCount(0);await expect(page.locator('.primary-panel')).toHaveCount(0);await assertExact(await save(page),final,"await save(page)");
  // A late candidate response cannot reopen a closed editor.
  let release!:()=>void,seen=false;const held=new Promise<void>(r=>{release=r;});
  await page.route('**/api/station/platform/properties?*',async route=>{const response=await route.fetch();seen=true;await held;await route.fulfill({response});});
  await pick(page,g.platforms.find((p:any)=>p.id===wide.id),ja,true);await expect.poll(()=>seen).toBe(true);await closePanel(page);release();await expect(page.locator('.platform-properties')).toHaveCount(0);await page.unroute('**/api/station/platform/properties?*');
  await closePanel(peer);expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);await peer.reload();await ready(peer);await pick(peer,g.platforms.find((p:any)=>p.id===wide.id),false,true);
  await expect(peer.getByLabel('Platform name',{exact:true})).toBeDisabled();await expect(peer.getByLabel('Station connection',{exact:true})).toBeDisabled();await expect(peer.getByLabel('Departure bells',{exact:true})).toBeDisabled();await expect(peer.getByRole('button',{name:'Remove platform…',exact:true})).toBeDisabled();
  await assertExact(await save(page),final,"await save(page)");expect(observedSession.count('soundEvent')).toBe(0);expect(errors).toEqual([]);
 }finally{await context.close();}
});
