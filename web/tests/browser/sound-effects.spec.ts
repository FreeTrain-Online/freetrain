// P9-09 sound effects: a Chromium audio-event witness. AudioBufferSourceNode.start calls are recorded
// with the decoded clip's byte length (each ExAV WAV has a distinct size) and the scheduled lead time.
// This witnesses triggers, limits and gating only; it makes no audible-fidelity claim.
import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,closePanel,ready} from './browser-helpers.ts';

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
const types=JSON.parse(readFileSync('src/generated/stationary-types.json','utf8'));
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
 await openPanel(p,'fleet');await p.getByLabel(en.stockLength,{exact:true}).selectOption('3');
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
 // Before any real gesture nothing is created or played; an untrusted click opens Settings without starting audio.
 await launcher(page).dispatchEvent('click');await menuItem(page,'menuItem_option').dispatchEvent('click');
 const sound=page.getByTestId('sound-settings');
 await expect(sound.getByRole('checkbox',{name:en.playSoundEffects,exact:true})).toBeChecked();
 await expect(page.getByTestId('sound-feedback')).toHaveText(en.soundWaiting);
 expect(await contexts(page)).toBe(0);
 await closePanel(page);
 await world(page);
 // The first real click starts output; the panel shows it.
 await openPanel(page,'settings');await expect(page.getByTestId('sound-feedback')).toHaveText(en.soundOn);
 await sound.scrollIntoViewIfNeeded();await test.info().attach('sound-effects-en-settings.png',{body:await page.screenshot(),contentType:'image/png'});
 await closePanel(page);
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
  await openPanel(peer,'settings','ja');await expect(peer.getByTestId('sound-feedback')).toHaveText(ja.soundOn);await closePanel(peer);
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

  // Game → Settings → Sound effects: one item with an on/off switch, green when on, grey when off. It flips
  // in place, is saved at once and stops every effect.
  await launcher(page).click();
  const toggle=menuItem(page,'menuItem_soundEffect'),track=toggle.locator('.menu-switch');
  await expect(toggle).toHaveAttribute('role','switch');await expect(toggle).toHaveAccessibleName(en.soundEffects);
  await expect(toggle).toHaveAttribute('aria-checked','true');await expect(track).toHaveCSS('background-color','rgb(46, 133, 64)');
  await test.info().attach('sound-effects-en-menu-on.png',{body:await page.locator('#game-menu').screenshot(),contentType:'image/png'});
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-checked','false');await expect(track).toHaveCSS('background-color','rgb(138, 145, 141)');
  await test.info().attach('sound-effects-en-menu-off.png',{body:await page.locator('#game-menu').screenshot(),contentType:'image/png'});
  expect(await page.evaluate(()=>localStorage.getItem('freetrain-online.sound.v1'))).toBe('{"effects":false}');
  await page.keyboard.press('Escape');
  const silent=(await plays(page)).length;await minutes(page,240);
  expect((await plays(page)).length,'switched off: nothing plays').toBe(silent);
  // The Observer keeps its own switch and still hears the world.
  const peerBefore=await count(peer,'train')+await count(peer,'construction');
  await expect.poll(async()=>await count(peer,'train')+await count(peer,'construction'),{timeout:30000}).toBeGreaterThan(peerBefore);

  // Settings switch on again: the change is a gesture, so sound resumes at once.
  await openPanel(page,'settings');await sound.getByRole('checkbox',{name:en.playSoundEffects,exact:true}).check();
  await expect(page.getByTestId('sound-feedback')).toHaveText(en.soundOn);await closePanel(page);
  const resumed=await count(page,'train');await expect.poll(()=>count(page,'train'),{timeout:30000}).toBeGreaterThan(resumed);

  // Out of view: pan far away and no construction or train sound is requested.
  await map(page).dispatchEvent('wheel',{deltaX:100000,deltaY:0,deltaMode:0});
  await expect.poll(()=>map(page).evaluate(el=>JSON.parse((el as HTMLElement).dataset.cameraState!).x)).toBeGreaterThan(10000);
  await minutes(page,30);const away=(await plays(page)).length;await minutes(page,240);
  expect((await plays(page)).length,'invisible locations are never requested').toBe(away);

  // JA menu wording on the Observer.
  await launcher(peer).click();
  await expect(menuItem(peer,'menuItem_soundEffect')).toHaveAccessibleName(ja.soundEffects);
  await expect(menuItem(peer,'menuItem_soundEffect')).toHaveAttribute('aria-checked','true');
  await test.info().attach('sound-effects-ja-menu.png',{body:await peer.screenshot(),contentType:'image/png'});
  await peer.keyboard.press('Escape');
  await page.getByRole('button',{name:en.pause,exact:false}).first().click();
  const tally=async(p:Page)=>{const t:Record<string,number[]>={};for(const e of await plays(p))(t[e.effect]??=[]).push(e.lead);return t;};
  await test.info().attach('sound-effects-plays.json',{body:JSON.stringify({owner:await tally(page),observer:await tally(peer)},null,1),contentType:'application/json'});
  // Reload keeps the stored choice; corrupt storage falls back to on.
  await page.evaluate(()=>localStorage.setItem('freetrain-online.sound.v1','{"effects":"yes"}'));await page.reload();await ready(page);
  await openPanel(page,'settings');await expect(sound.getByRole('checkbox',{name:en.playSoundEffects,exact:true})).toBeChecked();await closePanel(page);
 }finally{await context.close();}
 expect(errors).toEqual([]);
});
