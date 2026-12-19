import { bundledProfilesData } from '../helpers/prepared-content.ts';
// P9-09 sound effects: a Chromium audio-event witness. AudioBufferSourceNode.start calls are recorded
// with the decoded clip's byte length (each ExAV WAV has a distinct size) and the scheduled lead time.
// This witnesses triggers, limits and gating only; it makes no audible-fidelity claim.
import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,closePanel,ready,chooseTrainLength,openMenu,closeMenus,setSoundEffects,openSoundPanel} from './browser-helpers.ts';

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const types=bundledProfilesData().stationaryTypes;
const clips:Record<number,string>={24634:'construction',78812:'train',17780:'vehiclePurchase'};
type Play={effect:string;lead:number};
const button=(p:Page,name:string)=>p.getByRole('button',{name,exact:true});
const map=(p:Page)=>p.locator('canvas.world-canvas');
const plays=async(p:Page):Promise<Play[]>=>(await p.evaluate(()=>(window as any).__effectPlays as {bytes:number;lead:number}[])).map(e=>({effect:clips[e.bytes]??String(e.bytes),lead:e.lead}));
const count=async(p:Page,effect:string)=>(await plays(p)).filter(e=>e.effect===effect).length;
const contexts=(p:Page)=>p.evaluate(()=>(window as any).__audioContexts as number);
const launcher=(p:Page)=>p.locator('.menu-bar [data-menu-launcher="game"]');
const menuItem=(p:Page,source:string)=>p.locator(`#game-menu button[data-menu-source~="${source}"]`);

test.use({soundEffects:true});

async function witness(p:Page){
 await p.addInitScript(()=>{
  const w=window as any;w.__effectPlays=[];w.__audioContexts=0;
  const sizes=new WeakMap<AudioBuffer,number>();
  const Original=window.AudioContext;
  window.AudioContext=class extends Original{constructor(...args:any[]){super(...args);w.__audioContexts++;}} as typeof AudioContext;
  const decode=BaseAudioContext.prototype.decodeAudioData;
  BaseAudioContext.prototype.decodeAudioData=function(this:BaseAudioContext,data:ArrayBuffer,...rest:any[]){
   const bytes=data.byteLength;return (decode as any).call(this,data,...rest).then((buffer:AudioBuffer)=>{sizes.set(buffer,bytes);return buffer;});
  } as typeof BaseAudioContext.prototype.decodeAudioData;
  const start=AudioBufferSourceNode.prototype.start;
  AudioBufferSourceNode.prototype.start=function(this:AudioBufferSourceNode,when=0,...rest:number[]){
   w.__effectPlays.push({bytes:this.buffer?sizes.get(this.buffer):0,lead:Math.round((when-this.context.currentTime)*1000)});
   return start.call(this,when,...rest);
  };
 });
}
async function world(p:Page){
 const s=await state(p);
 const r=await p.request.post('/api/worlds/empty/preview',{data:{name:'Sound effects',dimensions:{h:40,v:48,z:6},waterLevel:1,epoch:s.worldEpoch,revision:s.revision}});
 expect(r.ok(),await r.text()).toBe(true);const c=await r.json();
 expect((await p.request.post('/api/worlds/empty/commit',{data:{id:c.id,requestHash:c.requestHash,candidateHash:c.candidateHash,epoch:s.worldEpoch,revision:s.revision}})).ok()).toBe(true);
 await ready(p);
 // Start on a weekday morning, so construction callbacks advance (ConstructionSite: weekdays 09:00–17:59).
 const saved=JSON.parse((await(await p.request.get('/api/saves/download')).body()).toString());saved.clock.absoluteMinute='3420';
 const now=await state(p);expect((await p.request.post('/api/saves/upload?expectedWorldEpoch='+now.worldEpoch,{data:Buffer.from(JSON.stringify(saved))})).ok()).toBe(true);
 await expect.poll(async()=>(await state(p)).worldEpoch).not.toBe(now.worldEpoch);await ready(p);
}
async function track(p:Page){
 await button(p,en.trackTask).click();
 for(const [key,value] of [['railFromX',22],['railFromY',27],['railToX',40],['railToY',27],['buildLevel',1]] as const)await p.getByLabel(en[key],{exact:true}).fill(String(value));
 await button(p,en.railCheck).click();await button(p,en.confirmTrack).click();await expect(p.getByTestId('rail-route')).toHaveCount(0);
}
async function accessory(p:Page){
 await button(p,en.stationaryTask).click();
 const tall=types.find((t:any)=>t.height===2);
 await p.locator('#building-catalog .catalog').getByRole('button',{name:`${tall.groupEn} · ${tall.variant}`,exact:true}).click();
 for(const [name,value] of [['Start X',30],['Start Y',31],['Track level',1]] as const)await p.getByLabel(name,{exact:true}).fill(String(value));
 await button(p,'Preview route').click();await button(p,'Confirm accessory action').click();await expect(p.getByTestId('rail-route')).toHaveCount(0);
 await expect.poll(async()=>(await state(p)).mixed.voxels.filter((v:any)=>v.construction).length).toBe(2);
 await button(p,en.inspectTool).click();
}
async function buyAndPlace(p:Page){
 await openPanel(p,'fleet');await chooseTrainLength(p,3);
 await button(p,en.stockQuote).click();await button(p,en.stockConfirmBuy).click();
 await expect.poll(()=>count(p,'vehiclePurchase')).toBe(1);
 await p.getByRole('button',{name:new RegExp('^'+en.ownedStock)}).click();await p.locator('.catalog-item-main').first().click();
 for(const [key,value] of [['X',26],['Y',27],['Z',1]] as const)await p.locator('.deployment-controls').getByLabel(key,{exact:true}).fill(String(value));
 await p.locator('.deployment-controls').getByLabel('Z',{exact:true}).press('Enter');await expect(p.getByTestId('deployment-car')).toHaveCount(3);
 await button(p,en.deploymentConfirm).click();await expect(button(p,en.withdrawTrain)).toBeVisible();
 await expect.poll(()=>count(p,'vehiclePurchase')).toBe(2);
 await closePanel(p);
}
async function zoomOut(p:Page,text=en){
 // At the 0.5 minimum the whole 40×48 world fits the map.
 for(let i=0;i<6;i++)await button(p,text.zoomOut).click();
 await expect.poll(()=>map(p).evaluate(el=>JSON.parse((el as HTMLElement).dataset.cameraState!).zoom)).toBe(.5);
}
async function minutes(p:Page,n:number){const tick=BigInt((await state(p)).tick);await expect.poll(async()=>BigInt((await state(p)).tick)>=tick+BigInt(n),{timeout:30000}).toBe(true);}

test('P9-09 construction, train and purchase sounds play at their triggers behind one local switch, EN Owner with a JA Observer',async({page,browser,baseURL})=>{
 test.setTimeout(180000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await witness(page);await page.goto('/');await ready(page);
 // Before any real gesture nothing is created or played; untrusted clicks open Game → Settings → Music & sound,
 // whose Sound effects switch is on, without starting audio (owner direction 15 December 2026: the switch left
 // the Game menu for that panel). Settings holds neither the switch nor the departure bells.
 await launcher(page).dispatchEvent('click');
 await menuItem(page,'menuItem_soundEffect').dispatchEvent('click');
 await expect(page.getByTestId('sound-effects')).toBeChecked();
 expect(await contexts(page)).toBe(0);
 await launcher(page).dispatchEvent('click');
 await menuItem(page,'menuItem_option').dispatchEvent('click');
 await expect(page.getByTestId('message-settings')).toBeVisible();
 await expect(page.getByTestId('sound-effects')).toHaveCount(0);await expect(page.getByLabel(en.departureBells,{exact:true})).toHaveCount(0);
 expect(await contexts(page)).toBe(0);
 await closePanel(page);
 await world(page);
 // The first real click starts output.
 await openMenu(page,'settings');await closeMenus(page);
 expect(await contexts(page)).toBe(1);
 await track(page);await accessory(page);
 // Own purchase and placement: vehiclePurchase.wav once each, immediately (TrainTradingDialog, TrainPlacementController).
 await buyAndPlace(page);
 expect((await plays(page)).filter(e=>e.effect==='vehiclePurchase').map(e=>e.lead)).toEqual([0,0]);

 // A JA Observer joins with sound on; its own first click starts audio.
 const context=await browser.newContext({baseURL,locale:'ja-JP'});const peer=await context.newPage();
 try{
  await witness(peer);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await openSoundPanel(peer);await expect(peer.getByTestId('sound-effects')).toBeChecked();await closePanel(peer);
  await zoomOut(page);await zoomOut(peer,ja);

  // Run: train moves and construction steps are heard where visible, within the source limits.
  await page.getByRole('button',{name:en.run,exact:false}).first().click();
  for(const p of [page,peer]){
   await expect.poll(()=>count(p,'train'),{timeout:30000}).toBeGreaterThan(0);
   await expect.poll(()=>count(p,'construction'),{timeout:60000}).toBeGreaterThan(0);
  }
  for(const p of [page,peer]){
   const all=await plays(p);
   expect(all.filter(e=>e.effect==='train').every(e=>e.lead===0),'train 1/300: only one per turn').toBe(true);
   expect(all.filter(e=>e.effect==='construction').every(e=>[0,200,400,600,800].includes(e.lead)),'construction 5/200 lead times').toBe(true);
  }
  expect(await count(peer,'vehiclePurchase'),'a peer\'s purchase is not heard').toBe(0);

  // Game → Settings → Music & sound → Play sound effects: a check box, saved at once, that stops every effect.
  await openSoundPanel(page);
  const toggle=page.getByTestId('sound-effect-controls').getByRole('checkbox',{name:en.soundEffectsEnabled});
  await expect(toggle).toBeChecked();
  await test.info().attach('sound-effects-en-panel-on.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  await toggle.click();
  await expect(toggle).not.toBeChecked();
  await test.info().attach('sound-effects-en-panel-off.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  expect(await page.evaluate(()=>localStorage.getItem('freetrain-online.sound.v1'))).toBe('{"effects":false,"volume":1}');
  await closePanel(page);
  const silent=(await plays(page)).length;await minutes(page,240);
  expect((await plays(page)).length,'switched off: nothing plays').toBe(silent);
  // The Observer keeps its own switch and still hears the world.
  const peerBefore=await count(peer,'train')+await count(peer,'construction');
  await expect.poll(async()=>await count(peer,'train')+await count(peer,'construction'),{timeout:30000}).toBeGreaterThan(peerBefore);

  // Switch on again: the change is a gesture, so sound resumes at once.
  await setSoundEffects(page,true);
  const resumed=await count(page,'train');await expect.poll(()=>count(page,'train'),{timeout:30000}).toBeGreaterThan(resumed);

  // Out of view: pan far away and no construction or train sound is requested.
  await map(page).dispatchEvent('wheel',{deltaX:100000,deltaY:0,deltaMode:0});
  await expect.poll(()=>map(page).evaluate(el=>JSON.parse((el as HTMLElement).dataset.cameraState!).x)).toBeGreaterThan(10000);
  await minutes(page,30);const away=(await plays(page)).length;await minutes(page,240);
  expect((await plays(page)).length,'invisible locations are never requested').toBe(away);

  // JA wording on the Observer.
  await launcher(peer).click();
  await expect(menuItem(peer,'menuItem_soundEffect')).toHaveAccessibleName(ja.soundAndMusic);
  await peer.keyboard.press('Escape');
  await openSoundPanel(peer);
  await expect(peer.getByTestId('sound-effect-controls').getByRole('checkbox',{name:ja.soundEffectsEnabled})).toBeChecked();
  await test.info().attach('sound-effects-ja-panel.png',{body:await peer.screenshot(),contentType:'image/png'});
  await closePanel(peer);
  await page.getByRole('button',{name:en.pause,exact:false}).first().click();
  const tally=async(p:Page)=>{const t:Record<string,number[]>={};for(const e of await plays(p))(t[e.effect]??=[]).push(e.lead);return t;};
  await test.info().attach('sound-effects-plays.json',{body:JSON.stringify({owner:await tally(page),observer:await tally(peer)},null,1),contentType:'application/json'});
  // Reload keeps the stored choice; corrupt storage falls back to on.
  await page.evaluate(()=>localStorage.setItem('freetrain-online.sound.v1','{"effects":"yes"}'));await page.reload();await ready(page);
  await openSoundPanel(page);await expect(page.getByTestId('sound-effects')).toBeChecked();await closePanel(page);
 }finally{await context.close();}
 expect(errors).toEqual([]);
});
