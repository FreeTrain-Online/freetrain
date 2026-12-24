// BGM (owner decision 15 December 2026): Settings → Music & sound (owner direction 15 December 2026). A
// Chromium witness of the None / Ambient / Choose track choice, gesture gating, gapless loop settings, Ambient's
// timed loop, the music and effects volumes, local persistence and EN/JA presentation. Started music sources
// (any buffer over 10 s: effects and bells are short) are recorded with their loop settings; the served Opus
// files are really fetched, hash-checked and decoded. It makes no audible-fidelity claim.
import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {ready,openMenu,closeMenus,closePanel} from './browser-helpers.ts';

// Other contexts start with None (fixtures.ts), because music starts at the first real click.
test.use({music:true});

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
type Start={loop:boolean;loopStart:number;loopEnd:number;offset:number;length:number|null;duration:number};
const ids={map:'{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}',jutaku:'{32A3B9EB-8E86-4F4A-A314-891115B97A9F}',toshi:'{4435A2E7-8B1D-4342-BA93-F2750EF48C41}'};
const periods=[24,116.667,117.708];
const menuItem=(p:Page,source:string)=>p.locator(`#game-menu button[data-menu-source~="${source}"]`);
const starts=(p:Page)=>p.evaluate(()=>(window as any).__musicStarts as Start[]);
const status=(p:Page)=>p.getByTestId('music-status');
const stored=(p:Page,key='freetrain-online.music.v1')=>p.evaluate(k=>JSON.parse(localStorage.getItem(k)??'null'),key);

async function witness(p:Page){
 await p.addInitScript(()=>{
  const w=window as any;w.__musicStarts=[];w.__contexts=0;
  const Original=window.AudioContext;
  window.AudioContext=class extends Original{constructor(...args:any[]){super(...args);w.__contexts++;}} as typeof AudioContext;
  const start=AudioBufferSourceNode.prototype.start;
  AudioBufferSourceNode.prototype.start=function(this:AudioBufferSourceNode,when=0,offset=0,...rest:number[]){
   if((this.buffer?.duration??0)>10)w.__musicStarts.push({loop:this.loop,loopStart:this.loopStart,loopEnd:this.loopEnd,offset,length:rest[0]??null,duration:this.buffer!.duration});
   return start.call(this,when,offset,...rest);
  };
 });
}
async function openSound(p:Page,text=en){
 await openMenu(p,'settings');
 await expect(menuItem(p,'menuItem_music')).toHaveAccessibleName(text.soundAndMusic);
 // 音楽 and 効果音 are one item; the Game menu holds no separate sound switch.
 await expect(menuItem(p,'menuItem_soundEffect')).toHaveCount(1);
 await expect(p.locator('#game-menu [role="switch"]')).toHaveCount(0);
 await menuItem(p,'menuItem_music').click();
 await expect(p.locator('.primary-panel h2')).toHaveText(text.soundAndMusic);
}

test('BGM: Music & sound offers None, Ambient and Choose track, local per browser, with both volumes, EN and JA',async({page,browser,baseURL})=>{
 test.setTimeout(120000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await witness(page);await page.goto('/');await ready(page);
 // Ambient by default (owner direction 24 December 2026), but nothing plays before a click and no music context exists.
 expect(await stored(page)).toEqual({mode:'ambient',track:ids.map,volume:.7,resume:'ambient'});
 expect(await starts(page)).toEqual([]);expect(await page.evaluate(()=>(window as any).__contexts)).toBe(0);
 await openSound(page);
 const panel=page.getByTestId('music-controls'),select=page.getByTestId('music-track');
 await expect(page.getByTestId('music-mode-ambient')).toBeChecked();
 await expect(status(page)).toHaveAttribute('data-state','playing');
 expect(await starts(page)).toHaveLength(1);
 await page.getByTestId('music-mode-none').check();
 await expect(status(page)).toHaveAttribute('data-state','off');
 await page.evaluate(()=>{(window as any).__musicStarts=[];});
 await expect(panel.getByRole('radio')).toHaveCount(3);
 for(const name of [en.musicNone,en.musicAmbient,en.musicChooseTrack])await expect(panel.getByRole('radio',{name:new RegExp('^'+name)})).toBeVisible();
 await expect(select.locator('option')).toHaveText(['Pioneers','Housing Boom','Metropolis']);
 // The drop-down's composer shows whichever music is chosen.
 await expect(page.getByTestId('music-composer')).toHaveText(`${en.musicComposer}: Kouensya A`);
 await expect(page.getByTestId('music-synthesizer')).toHaveText('Synthesizer: FluidSynth 2.6.4');
 await expect(page.getByTestId('music-sound-font')).toHaveText(`${en.musicSoundFont}: FluidR3_GM.sf2`);
 expect(await starts(page)).toEqual([]);

 // Choose track loops the drop-down's track: 開拓, one 24 s period between 100 ms margins, from the loop start.
 await page.getByTestId('music-mode-track').check();
 await expect(status(page)).toHaveAttribute('data-state','playing');
 await expect(page.getByTestId('music-composer')).toHaveText(`${en.musicComposer}: Kouensya A`);
 const [first]=await starts(page);
 expect(first.loop).toBe(true);
 expect([first.loopStart,first.loopEnd,first.offset].map(v=>+v.toFixed(4))).toEqual([.1,24.1,.1]);
 expect(first.duration).toBeCloseTo(24.2,2);
 expect(await stored(page)).toEqual({mode:'track',track:ids.map,volume:.7,resume:'track'});

 // Volume is local and applies at once.
 await page.getByTestId('music-volume').fill('40');
 await expect(page.getByTestId('music-volume-value')).toHaveText('40%');
 await expect(panel.getByText(`${en.musicVolume}: 40%`,{exact:true})).toBeVisible();
 await expect.poll(async()=>(await stored(page)).volume).toBe(.4);

 // 都市 from the drop-down replaces it, keeping the silence before the end marker (117.708 s).
 await select.selectOption({label:'Metropolis'});
 await expect.poll(async()=>(await starts(page)).length).toBe(2);
 await expect(status(page)).toHaveAttribute('data-state','playing');
 await expect(page.getByTestId('music-composer')).toHaveText(`${en.musicComposer}: 915`);
 await expect(page.getByTestId('music-sound-font')).toHaveText(`${en.musicSoundFont}: MuseScore_General.sf3`);
 const toshi=(await starts(page))[1];
 expect(+(toshi.loopEnd-toshi.loopStart).toFixed(3)).toBe(117.708);

 // Ambient: a random piece loops for a timed run, then finishes its current period.
 await page.getByTestId('music-mode-ambient').check();
 await expect.poll(async()=>(await starts(page)).length).toBe(3);
 await expect(status(page)).toHaveAttribute('data-state','playing');
 await expect(page.getByTestId('music-composer')).toHaveText(`${en.musicComposer}: 915`);
 const ambient=(await starts(page))[2];
 expect(ambient.loop).toBe(true);
 expect(+ambient.offset.toFixed(4)).toBe(.1);
 expect(periods.map(v=>+v.toFixed(1))).toContain(+(ambient.loopEnd-ambient.loopStart).toFixed(1));
 expect(ambient.length).toBeNull();
 expect(await stored(page)).toEqual({mode:'ambient',track:ids.toshi,volume:.4,resume:'ambient'});

 // None stops; choosing from the drop-down chooses Choose track again.
 await page.getByTestId('music-mode-none').check();
 await expect(status(page)).toHaveAttribute('data-state','off');
 expect((await stored(page)).mode).toBe('none');
 await select.selectOption({label:'Housing Boom'});
 await expect(page.getByTestId('music-synthesizer')).toHaveText('Synthesizer: libOPNMIDI 1.6.3');
 await expect(panel.getByText('Nuked OPNA-LLE (YM2608)')).toHaveCount(0);
 await expect(page.getByTestId('music-sound-font')).toHaveText(`${en.musicSoundFont}: necopn_gm.wopn`);
 await expect(page.getByTestId('music-mode-track')).toBeChecked();
 await expect(status(page)).toHaveAttribute('data-state','playing');

 // Sound effects: the switch (off in this browser, fixtures.ts) and a local volume beside the bells.
 const effects=page.getByTestId('sound-effect-controls');
 await expect(effects.getByRole('checkbox',{name:en.soundEffectsEnabled})).not.toBeChecked();
 await page.getByTestId('sound-volume').fill('50');
 await expect(page.getByTestId('sound-volume-value')).toHaveText('50%');
 await expect(effects.getByText(`${en.soundVolume}: 50%`,{exact:true})).toBeVisible();
 await expect.poll(()=>stored(page,'freetrain-online.sound.v1')).toEqual({effects:false,volume:.5});
 const bells=effects.getByLabel(en.departureBells,{exact:true});
 await expect(bells.locator('option')).toHaveCount(6);
 await bells.focus();
 // Trusted type-ahead, not selectOption: a real change event runs effects between the bind:value listener and
 // onchange, which once let the stale prop undo every pick after the first. Repeating one letter cycles the
 // options that start with it on every platform (arrow keys open the popup on macOS).
 const options=bells.locator('option');
 for(const name of ['High trill','High tone','High trill']){
  await page.keyboard.press('h');
  await expect(bells).toHaveValue(await options.filter({hasText:new RegExp(`^${name}$`)}).getAttribute('value') as string);
  await expect(effects.getByTestId('audio-credit')).toHaveCount(1);
 }
 await test.info().attach('music-and-sound-en.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
 await closePanel(page);

 // A reload remembers the choices but waits for a real click before any sound.
 await page.reload();await ready(page);
 expect(await starts(page)).toEqual([]);
 expect(await page.evaluate(()=>(window as any).__contexts)).toBe(0);
 await openSound(page);
 await expect(page.getByTestId('music-mode-track')).toBeChecked();
 await expect(select).toHaveValue(ids.jutaku);
 await expect(status(page)).toHaveAttribute('data-state','playing');
 const resumed=(await starts(page))[0];
 expect(+(resumed.loopEnd-resumed.loopStart).toFixed(3)).toBe(116.667);
 await expect(page.getByTestId('music-volume-value')).toHaveText('40%');
 await expect(page.getByTestId('sound-volume-value')).toHaveText('50%');
 await closePanel(page);

 // A JA player in another browser keeps its own choice (the Ambient default) and reads the panel in Japanese.
 const context=await browser.newContext({baseURL,locale:'ja-JP'});const peer=await context.newPage();
 try{
  await witness(peer);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await openSound(peer,ja);
  await expect(peer.getByTestId('music-mode-ambient')).toBeChecked();
  await expect(status(peer)).toHaveAttribute('data-state','playing');
  await peer.getByTestId('music-mode-none').check();
  await expect(status(peer)).toHaveAttribute('data-state','off');
  await peer.evaluate(()=>{(window as any).__musicStarts=[];});
  await expect(peer.getByTestId('music-track').locator('option').first()).toHaveText('開拓');
  await peer.getByTestId('music-mode-track').check();
  await expect(peer.getByTestId('music-composer')).toHaveText(`${ja.musicComposer}: 後援者Ａさん`);
  await expect(peer.getByTestId('music-synthesizer')).toHaveText(`${ja.musicSynthesizer}: FluidSynth 2.6.4`);
  await expect(peer.getByTestId('music-sound-font')).toHaveText(`${ja.musicSoundFont}: FluidR3_GM.sf2`);
  await expect(status(peer)).toHaveAttribute('data-state','playing');
  await peer.getByTestId('music-mode-none').check();
  await expect(status(peer)).toHaveAttribute('data-state','off');
  for(const name of [ja.musicNone,ja.musicAmbient,ja.musicChooseTrack])
   await expect(peer.getByTestId('music-controls').getByRole('radio',{name:new RegExp('^'+name)})).toBeVisible();
  await expect(peer.getByTestId('sound-effect-controls').getByRole('checkbox',{name:ja.soundEffectsEnabled})).toBeVisible();
  await expect(peer.getByLabel(ja.soundVolume,{exact:true})).toBeVisible();
  await test.info().attach('music-and-sound-ja.png',{body:await peer.locator('.primary-panel').screenshot(),contentType:'image/png'});
  expect((await starts(peer)).filter(s=>s.loop)).toHaveLength(1);
  await closeMenus(peer);
 }finally{await context.close();}
 expect(errors).toEqual([]);
});

test('BGM: the connection screen loops Pioneers behind its own Music switch, which resumes the latest choice',async({page})=>{
 await witness(page);
 let signedOut=true;
 await page.route('**/api/bootstrap?*',route=>signedOut?route.fulfill({status:401,json:{anonymousAccess:false}}):route.continue());
 await page.route('**/api/access',route=>{signedOut=false;return route.fulfill({status:204});});
 await page.goto('/');
 const options=page.getByRole('group',{name:en.options,exact:true});
 const effects=options.getByRole('switch',{name:en.soundEffects,exact:true}),music=options.getByRole('switch',{name:en.music,exact:true});
 const key=page.getByLabel(en.operatorSecret,{exact:true}),effectsOn=async()=>(await stored(page,'freetrain-online.sound.v1')).effects;
 // Page loads here take close to the default five seconds.
 await expect(music).toBeChecked({timeout:15000});await expect(effects).not.toBeChecked();
 // Sound effects, Music, Language and the color scheme, inside one outline.
 await expect(options.locator('label')).toHaveCount(4);
 await expect(options.locator('label').nth(0)).toHaveText(en.soundEffects);await expect(options.locator('label').nth(1)).toHaveText(en.music);
 await expect(options.locator('select')).toHaveCount(2);
 // Nothing plays before a gesture; the first click loops 開拓, whatever the in-game choice. Effects are separate.
 expect(await starts(page)).toEqual([]);
 await effects.click();await expect(effects).toBeChecked();await expect.poll(effectsOn).toBe(true);
 await expect.poll(async()=>(await starts(page)).length).toBe(1);
 const [first]=await starts(page);
 expect(first.loop).toBe(true);expect(+(first.loopEnd-first.loopStart).toFixed(3)).toBe(24);
 expect((await stored(page)).mode).toBe('ambient');
 await test.info().attach('connection-options-en.png',{body:await page.locator('.session-dialog').screenshot(),contentType:'image/png'});
 // Music off is stored, leaves the effects alone and survives a reload; without another choice, on is Ambient.
 await music.click();await expect(music).not.toBeChecked();
 await expect.poll(async()=>(await stored(page)).mode).toBe('none');expect(await effectsOn()).toBe(true);
 await page.reload();await expect(music).not.toBeChecked({timeout:15000});await expect(effects).toBeChecked();
 await key.click();
 // Intentional bounded absence window: no music may start late after a gesture with the switch off.
 await page.waitForTimeout(600);expect(await starts(page)).toEqual([]);
 await music.click();await expect(music).toBeChecked();
 await expect.poll(async()=>(await starts(page)).length).toBe(1);
 expect((await stored(page)).mode).toBe('ambient');
 // A track chosen before None is resumed after a reload. As the page's first gesture, turning music off plays nothing.
 await page.evaluate(track=>localStorage.setItem('freetrain-online.music.v1',JSON.stringify({mode:'track',track,volume:.7})),ids.toshi);
 await page.reload();await expect(music).toBeChecked({timeout:15000});
 await music.click();await expect(music).not.toBeChecked();
 await page.waitForTimeout(600);expect(await starts(page)).toEqual([]);
 await page.reload();await expect(music).not.toBeChecked({timeout:15000});
 await music.click();await expect(music).toBeChecked();
 await expect.poll(async()=>(await starts(page)).length).toBe(1);
 expect(await stored(page)).toEqual({mode:'track',track:ids.toshi,volume:.7,resume:'track'});
 // Entering the game changes from 開拓 to that track.
 await key.fill('test');await page.getByRole('button',{name:en.connect,exact:true}).click();await ready(page);
 await expect.poll(async()=>(await starts(page)).length).toBe(2);
 const entered=(await starts(page))[1];expect(+(entered.loopEnd-entered.loopStart).toFixed(3)).toBe(117.708);
 await openSound(page);await expect(page.getByTestId('music-mode-track')).toBeChecked();
});
