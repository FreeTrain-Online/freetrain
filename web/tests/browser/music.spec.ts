// BGM (owner decision 15 December 2026): Settings → Music. A Chromium witness of selection, gesture
// gating, gapless loop settings, volume, local persistence and EN/JA presentation. Started sources are
// recorded with their loop settings; the served Opus files are really fetched, hash-checked and decoded.
// It makes no audible-fidelity claim.
import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {ready,openMenu,closeMenus,closePanel} from './browser-helpers.ts';

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const ja=JSON.parse(readFileSync('src/locales/ja/app.json','utf8'));
type Start={loop:boolean;loopStart:number;loopEnd:number;offset:number;duration:number};
const menuItem=(p:Page,source:string)=>p.locator(`#game-menu button[data-menu-source~="${source}"]`);
const starts=(p:Page)=>p.evaluate(()=>(window as any).__musicStarts as Start[]);
const status=(p:Page)=>p.getByTestId('music-status');
const stored=(p:Page)=>p.evaluate(()=>JSON.parse(localStorage.getItem('freetrain-online.music.v1')??'null'));

async function witness(p:Page){
 await p.addInitScript(()=>{
  const w=window as any;w.__musicStarts=[];w.__contexts=0;
  const Original=window.AudioContext;
  window.AudioContext=class extends Original{constructor(...args:any[]){super(...args);w.__contexts++;}} as typeof AudioContext;
  const start=AudioBufferSourceNode.prototype.start;
  AudioBufferSourceNode.prototype.start=function(this:AudioBufferSourceNode,when=0,offset=0,...rest:number[]){
   // Only the music loops; effects and bells are one-shot.
   if(this.loop)w.__musicStarts.push({loop:this.loop,loopStart:this.loopStart,loopEnd:this.loopEnd,offset,duration:this.buffer?.duration??0});
   return start.call(this,when,offset,...rest);
  };
 });
}
async function openMusic(p:Page,text=en){
 await openMenu(p,'settings');
 await expect(menuItem(p,'menuItem_music')).toHaveAccessibleName(text.music);
 await menuItem(p,'menuItem_music').click();
 await expect(p.locator('.primary-panel h2')).toHaveText(text.music);
}

test('BGM: Settings → Music plays the bundled tracks as gapless loops, local per browser, EN and JA',async({page,browser,baseURL})=>{
 test.setTimeout(120000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await witness(page);await page.goto('/');await ready(page);
 // Default silence (a new ExAV world has no BGM): nothing plays and no music context exists.
 expect(await stored(page)).toEqual({track:null,volume:.7});
 await openMusic(page);
 await expect(page.getByTestId('music-track-none')).toBeChecked();
 const panel=page.getByTestId('music-controls');
 for(const [name,composer] of [['Pioneering','Kouensya A'],['New residential area','915'],['City','915']]){
  await expect(panel.getByRole('radio',{name:new RegExp('^'+name)})).toBeVisible();
  await expect(panel.locator('label',{hasText:name})).toContainText(`${en.musicComposer}: ${composer}`);
 }
 await expect(panel).toContainText(en.musicRecording);
 expect(await starts(page)).toEqual([]);

 // 開拓: one 24 s period between 100 ms margins, started at the loop start.
 await page.getByTestId('music-track-map').check();
 await expect(status(page)).toHaveAttribute('data-state','playing');
 const [first]=await starts(page);
 expect(first.loop).toBe(true);
 expect([first.loopStart,first.loopEnd,first.offset].map(v=>+v.toFixed(4))).toEqual([.1,24.1,.1]);
 expect(first.duration).toBeCloseTo(24.2,2);
 expect(await stored(page)).toEqual({track:'{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}',volume:.7});

 // Volume is local and applies at once.
 const volume=page.getByTestId('music-volume');
 await volume.fill('40');
 await expect(page.getByTestId('music-volume-value')).toHaveText('40%');
 await expect.poll(async()=>(await stored(page)).volume).toBe(.4);

 // 都市 replaces it, keeping the silence before the end marker (117.708 s).
 await page.getByTestId('music-track-TOSHI').check();
 await expect.poll(async()=>(await starts(page)).length).toBe(2);
 await expect(status(page)).toHaveAttribute('data-state','playing');
 const toshi=(await starts(page))[1];
 expect(+(toshi.loopEnd-toshi.loopStart).toFixed(3)).toBe(117.708);
 // なし stops.
 await page.getByTestId('music-track-none').check();
 await expect(status(page)).toHaveAttribute('data-state','off');
 expect((await stored(page)).track).toBe(null);
 await page.getByTestId('music-track-S_JUTAKU').check();
 await expect(status(page)).toHaveAttribute('data-state','playing');
 await closePanel(page);

 // A reload remembers the choice but waits for a real click before any sound.
 await page.reload();await ready(page);
 expect(await starts(page)).toEqual([]);
 expect(await page.evaluate(()=>(window as any).__contexts)).toBe(0);
 await openMusic(page);
 await expect(page.getByTestId('music-track-S_JUTAKU')).toBeChecked();
 await expect(status(page)).toHaveAttribute('data-state','playing');
 const resumed=(await starts(page))[0];
 expect(+(resumed.loopEnd-resumed.loopStart).toFixed(3)).toBe(116.667);
 await expect(page.getByTestId('music-volume-value')).toHaveText('40%');
 await closePanel(page);

 // A JA player in another browser keeps its own choice (silence) and reads the panel in Japanese.
 const context=await browser.newContext({baseURL,locale:'ja-JP'});const peer=await context.newPage();
 try{
  await witness(peer);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await openMusic(peer,ja);
  await expect(peer.getByTestId('music-track-none')).toBeChecked();
  await expect(peer.getByTestId('music-controls')).toContainText('開拓');
  await expect(peer.getByTestId('music-controls')).toContainText(`${ja.musicComposer}: 後援者Ａさん`);
  await expect(peer.getByTestId('music-controls').getByRole('radio',{name:ja.musicNone})).toBeVisible();
  expect(await starts(peer)).toEqual([]);
  await closeMenus(peer);
 }finally{await context.close();}
 expect(errors).toEqual([]);
});
