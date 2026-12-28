import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,openPanel,ready,setHeightCut} from './browser-helpers.ts';
import {projectMapPoint,renderedCamera} from './map-picking.ts';
import {assertExact} from './assertions.ts';
// P9-06 (P9-D007/D008/D009; MAN-W11, MAN-A14): the height cut as a labelled View slider with the
// source なし/地表/±n labels, Shift+wheel and Alt/Option - / + / = steps (plain wheel and keys still
// zoom, Ctrl stays browser zoom); drag pan for every button and tool beyond 5 px with Ctrl/Shift ×2
// sampled at the press, a release within 5 px still clicking; ExAV's hideTrees and drawBoundingBox
// as local, per-browser View options. Runs on the default canonical terrain world (terrain-v14:
// 3×3, 6 levels, water level 3, a forested mountain at (1,0,2)), then an empty 30×42 world for the
// terrain edit whose local repaint is outlined.
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const canvas=(p:Page)=>p.locator('canvas.world-canvas');
const settled=async(p:Page)=>{await expect(canvas(p)).toHaveAttribute('data-presentation','ready');await expect(canvas(p)).toHaveAttribute('data-refinement','ready');};
const cut=(p:Page,z:number)=>expect(canvas(p)).toHaveAttribute('data-terrain-cut',String(z));
const stored=(p:Page)=>p.evaluate(()=>localStorage.getItem('freetrain-online.map-view.v1'));
const zoom=async(p:Page)=>Number(await canvas(p).getAttribute('data-zoom'));
// The screen point over the middle of a tile's top face at level z; the tile may lie off the map.
async function at(p:Page,tile:{x:number;y:number;z:number}){
 const middle=Math.floor(((await state(p)).map.height-1)/2);
 return (await projectMapPoint(p,{x:16*(tile.x-middle+tile.y)+16,y:8*(tile.y-tile.x+middle)-16*tile.z+8})).point;
}
// Device pixels of a CSS rectangle of the map canvas.
const pixels=(p:Page,r:{x:number;y:number;w:number;h:number})=>canvas(p).evaluate((el,r)=>{
 const c=el as HTMLCanvasElement,b=c.getBoundingClientRect(),d=c.width/b.width;
 return Array.from(c.getContext('2d')!.getImageData(Math.round((r.x-b.x)*d),Math.round((r.y-b.y)*d),Math.round(r.w*d),Math.round(r.h*d)).data);
},r);
async function drag(p:Page,from:{x:number;y:number},by:{x:number;y:number},button:'left'|'right'|'middle'='left',back?:{x:number;y:number}){
 await p.mouse.move(from.x,from.y);await p.mouse.down({button});
 await p.mouse.move(from.x+by.x,from.y+by.y,{steps:4});
 if(back)await p.mouse.move(from.x+back.x,from.y+back.y,{steps:1});
 await p.mouse.up({button});
}
const prevented=(p:Page,init:KeyboardEventInit)=>canvas(p).evaluate((el,init)=>{const e=new KeyboardEvent('keydown',{...init,bubbles:true,cancelable:true});el.dispatchEvent(e);return e.defaultPrevented;},init);

test('P9-06 map view options: labelled cut, Shift+wheel and Alt keys, modifier drag pan, hidden trees and no drawing-range option, local per browser',
 async({page,browser,baseURL},testInfo)=>{
 test.setTimeout(180000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  await page.setViewportSize({width:1280,height:900});
  await page.goto('/');await ready(page);await settled(page);
  const map=canvas(page);

  // 1. Display panel: Show trees, and neither a height-cut slider nor a drawing-range switch (owner direction 14 December).
  await openPanel(page,'view');
  await expect(page.locator('#primary-panel input[type="range"]')).toHaveCount(0);
  await expect(page.getByLabel(en.showTrees,{exact:true})).toBeChecked();
  await expect(page.locator('#primary-panel').getByText('drawing range')).toHaveCount(0);
  await page.screenshot({path:testInfo.outputPath('map-view-en-view-panel.png')});
  await closePanel(page);
  // 1a. The navigation button's slider starts at なし/None (levels-1) and names every level by the source labels.
  await page.getByTestId('height-cut-toggle').click();
  const slider=page.locator('#height-cut-popup input[type="range"]');
  await expect(slider).toHaveValue('5');await expect(slider).toHaveAttribute('aria-valuetext',en.heightCutNone);
  for(const [z,label] of [['3',en.heightCutSurface],['4','1'],['1','-2'],['0','-3']]){
   await slider.fill(z);await expect(slider).toHaveAttribute('aria-valuetext',label);await cut(page,Number(z));
  }
  await slider.fill('5');await cut(page,5);await slider.press('Escape');
  await expect(page.getByTestId('height-cut-toggle')).toHaveText('5');

  // 1b. Port addition: the navigation button shows the raw cut in a CSS-drawn circle and opens a vertical
  // copy of the slider above it; outside presses and Escape close it.
  const toggle=page.getByTestId('height-cut-toggle');
  await expect(toggle).toHaveText('5');await expect(toggle).toHaveAttribute('aria-expanded','false');
  await toggle.click();await expect(toggle).toHaveAttribute('aria-expanded','true');
  const popupSlider=page.locator('#height-cut-popup input[type="range"]');
  await expect(popupSlider).toBeFocused();await expect(popupSlider).toHaveValue('5');
  const sliderBox=(await popupSlider.boundingBox())!;expect(sliderBox.height).toBeGreaterThan(sliderBox.width);
  await popupSlider.fill('3');await cut(page,3);
  await page.screenshot({path:testInfo.outputPath('map-view-en-height-cut-popup.png')});
  await expect(toggle).toHaveText('3');await expect(popupSlider).toHaveAttribute('aria-valuetext',en.heightCutSurface);
  await popupSlider.press('ArrowUp');await cut(page,4);await expect(toggle).toHaveText('4');
  await popupSlider.press('Escape');await expect(page.locator('#height-cut-popup')).toHaveCount(0);await expect(toggle).toBeFocused();
  await toggle.click();await expect(page.locator('#height-cut-popup')).toBeVisible();
  await page.mouse.click(40,300);await expect(page.locator('#height-cut-popup')).toHaveCount(0);
  await toggle.click();await page.locator('#height-cut-popup input[type="range"]').fill('5');await cut(page,5);
  await toggle.click();await expect(page.locator('#height-cut-popup')).toHaveCount(0);await expect(toggle).toHaveText('5');

  // 2. Shift+wheel steps one level per event whatever the magnitude; DOM deltaY<0 (Win32 Delta>0) lowers.
  // Chromium reports a Shift+wheel turn as deltaX. Plain wheel zooms and leaves the cut.
  const z0=await zoom(page);
  await map.dispatchEvent('wheel',{deltaY:-1,deltaMode:0,shiftKey:true});await cut(page,4);
  await expect(page.getByTestId('height-cut-toggle')).toHaveText('4');
  await map.dispatchEvent('wheel',{deltaX:-360,deltaMode:0,shiftKey:true});await cut(page,3);
  await expect(page.getByTestId('height-cut-toggle')).toHaveText('3');
  await expect(page.getByTestId('height-cut-announcement')).toHaveText(`${en.heightCut}: ${en.heightCutSurface}`);
  for(let i=0;i<3;i++)await map.dispatchEvent('wheel',{deltaY:120,deltaMode:0,shiftKey:true});
  await cut(page,5);await expect(page.getByTestId('height-cut-toggle')).toHaveText('5');
  await map.dispatchEvent('wheel',{deltaY:0,deltaMode:0,shiftKey:true});await cut(page,5);
  expect(await zoom(page)).toBe(z0);
  const box=(await map.boundingBox())!,center={x:box.x+box.width/2,y:box.y+box.height/2};
  await page.mouse.move(center.x,center.y);
  await page.keyboard.down('Shift');await page.mouse.wheel(0,-100);await page.keyboard.up('Shift');
  await cut(page,4);expect(await zoom(page)).toBe(z0);
  await page.mouse.wheel(0,-100);
  await expect.poll(()=>zoom(page)).toBeGreaterThan(z0);await cut(page,4);

  // 3. Alt/Option with - / + / = steps the cut; plain - zooms out; Ctrl stays the browser's page zoom.
  await map.focus();
  const z1=await zoom(page);
  await page.keyboard.press('Alt+Minus');await cut(page,3);
  await page.keyboard.press('Alt+Equal');await cut(page,4);
  await page.keyboard.press('Alt+Shift+Equal');await cut(page,5);
  await page.keyboard.press('Alt+Equal');await cut(page,5);
  expect(await zoom(page)).toBe(z1);
  await page.keyboard.press('Minus');await expect.poll(()=>zoom(page)).toBeLessThan(z1);await cut(page,5);
  expect(await prevented(page,{key:'-',code:'Minus',ctrlKey:true})).toBe(false);
  expect(await prevented(page,{key:'–',code:'Minus',altKey:true})).toBe(true);await cut(page,4);
  await page.keyboard.press('Alt+Equal');await cut(page,5);

  // 4. Drag pan in a construction tool, for every button, beyond 5 px; Ctrl and Shift each double it.
  await page.getByRole('button',{name:en.trackTask,exact:true}).click();
  for(const [mods,factor,button] of [[[],1,'left'],[['Shift'],2,'left'],[['Control','Shift'],4,'left'],[[],1,'right']] as const){
   const before=await renderedCamera(page);
   for(const m of mods)await page.keyboard.down(m);
   await drag(page,center,{x:40,y:20},button);
   for(const m of mods)await page.keyboard.up(m);
   await expect.poll(async()=>{const c=await renderedCamera(page);return [Math.round((before.x-c.x)*c.zoom),Math.round((before.y-c.y)*c.zoom)];}).toEqual([40*factor,20*factor]);
  }
  expect(await canvas(page).evaluate(el=>{const e=new MouseEvent('contextmenu',{bubbles:true,cancelable:true});el.dispatchEvent(e);return e.defaultPrevented;})).toBe(true);
  await page.getByRole('button',{name:en.inspectTool,exact:true}).click();
  await page.getByRole('button',{name:en.homeMap,exact:true}).click();await settled(page);

  // 5. In Inspect a release within 5 px still clicks, also after panning out and back (scrollByDrag);
  // a release beyond 5 px pans and never picks.
  const selection=page.getByTestId('map-selection'),none=`${en.inspectTool} · ${en.pickObject}`;
  const ground=await at(page,{x:1,y:1,z:3});
  await expect(selection).toHaveText(none);
  await drag(page,ground,{x:4,y:3});
  await expect(selection).toContainText(`${en.inspectTool} · ${en.terrain} ·`);
  // A click off the world clears the selection.
  const blank=await at(page,{x:-6,y:6,z:0});await drag(page,blank,{x:3,y:3});await expect(selection).toHaveText(none);
  const beforePan=await renderedCamera(page);
  await drag(page,ground,{x:30,y:0});
  await expect.poll(async()=>Math.round((beforePan.x-(await renderedCamera(page)).x)*beforePan.zoom)).toBe(30);
  await expect(selection).toHaveText(none);
  // Out 30 px and back to 3 px: the view stays where the pan left it and the release clicks.
  const beforeBack=await renderedCamera(page),back=await at(page,{x:1,y:1,z:3});
  // Start 27 px right of the cell: after the 30 px pan the release 3 px from the press is over it.
  await drag(page,{x:back.x+27,y:back.y},{x:30,y:0},'left',{x:3,y:0});
  await expect(selection).toContainText(`${en.inspectTool} · ${en.terrain} ·`);
  expect(Math.round((beforeBack.x-(await renderedCamera(page)).x)*beforeBack.zoom)).toBe(30);

  // 6. Show trees, unchecked (source 樹木の描画を省略, inverted). The forested mountain (1,0,2) lies under the sea at full view, so
  // cut at level 2, where the source still draws its trees. Exactly its two tree sprites disappear and
  // return; the choice is stored locally and never shared.
  await setHeightCut(page,2);await cut(page,2);
  await page.getByRole('button',{name:en.homeMap,exact:true}).click();await settled(page);
  const whole=await map.boundingBox().then(b=>({x:b!.x,y:b!.y,w:b!.width,h:b!.height}));
  const drawn=async()=>Number(await map.getAttribute('data-drawn'));
  const shownCount=await drawn(),shown=await pixels(page,whole);
  await openPanel(page,'view');await page.getByLabel(en.showTrees,{exact:true}).uncheck();await closePanel(page);
  await expect(map).toHaveAttribute('data-hide-trees','true');await settled(page);
  await expect.poll(drawn).toBe(shownCount-2);
  const hidden=await pixels(page,whole);let changed=0;
  for(let i=0;i<shown.length;i+=4)if(Math.abs(shown[i]-hidden[i])+Math.abs(shown[i+1]-hidden[i+1])+Math.abs(shown[i+2]-hidden[i+2])>90)changed++;
  expect(changed).toBeGreaterThan(20);
  expect(JSON.parse((await stored(page))!)).toEqual({hideTrees:true,showPassengers:true,frameRate:false,weatherEffects:'changing'});
  await page.screenshot({path:testInfo.outputPath('map-view-en-hidden-trees.png')});
  await openPanel(page,'view');await page.getByLabel(en.showTrees,{exact:true}).check();await closePanel(page);await setHeightCut(page,5);
  await expect(map).toHaveAttribute('data-hide-trees','false');await cut(page,5);await settled(page);

  // 7. Replace the world with an empty 30×42 world (water level 1, as corner-terrain.spec) for the steps below.
  const s0=await state(page);
  const preview=await page.request.post('/api/worlds/empty/preview',{data:{name:'Empty',dimensions:{h:30,v:42,z:6},waterLevel:1,epoch:s0.worldEpoch,revision:s0.revision}});expect(preview.ok()).toBe(true);
  const c=await preview.json();expect((await page.request.post('/api/worlds/empty/commit',{data:{id:c.id,requestHash:c.requestHash,candidateHash:c.candidateHash,epoch:s0.worldEpoch,revision:s0.revision}})).ok()).toBe(true);
  await expect(map).toHaveAttribute('data-ruleset','terrain-state-1');await ready(page);await settled(page);

  // 8. Reload keeps the choices; an invalid field falls back to off on its own.
  await page.reload();await ready(page);await settled(page);
  await openPanel(page,'view');
  await expect(page.getByLabel(en.showTrees,{exact:true})).toBeChecked();
  await closePanel(page);
  // An earlier version's boundingBoxes field is ignored.
  await page.evaluate(()=>localStorage.setItem('freetrain-online.map-view.v1',JSON.stringify({boundingBoxes:true,hideTrees:true,frameRate:'on'})));
  await page.reload();await ready(page);await settled(page);
  await expect(map).toHaveAttribute('data-hide-trees','true');await expect(page.getByTestId('frame-meter')).toHaveCount(0);
  await expect(map).not.toHaveAttribute('data-draw-ranges');
  await page.evaluate(()=>localStorage.setItem('freetrain-online.map-view.v1','{corrupt'));
  await page.reload();await ready(page);await settled(page);await expect(map).toHaveAttribute('data-hide-trees','false');

  // 8b. Port addition: the developer frame meter is off by default, reports over the map while on, and
  // never takes pointer input from it.
  await expect(page.getByTestId('frame-meter')).toHaveCount(0);
  await openPanel(page,'view');await page.getByLabel(en.frameRate,{exact:true}).check();await closePanel(page);
  const meter=page.getByTestId('frame-meter');
  await expect(meter).toHaveText(/^\d+ fps · draw \d+\.\d ms · longest frame \d+ ms$/);
  await expect(meter).toHaveCSS('pointer-events','none');
  expect(JSON.parse((await stored(page))!)).toMatchObject({frameRate:true});
  await openPanel(page,'view');await page.getByLabel(en.frameRate,{exact:true}).uncheck();await closePanel(page);
  await expect(meter).toHaveCount(0);

  // 9. JA 390 px touch Observer: the same local choices and source labels, reachable at narrow width;
  // its cut and hidden trees never reach the Owner.
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');await settled(peer);
  await peer.getByTestId('height-cut-toggle').tap();
  const peerSlider=peer.locator('#height-cut-popup input[type="range"]');
  await expect(peerSlider).toHaveAttribute('aria-valuetext','なし');
  const popup=(await peer.locator('#height-cut-popup').boundingBox())!;
  expect(popup.x).toBeGreaterThanOrEqual(0);expect(popup.x+popup.width).toBeLessThanOrEqual(390);
  // The empty world's water level is 1.
  await peerSlider.fill('1');await expect(peerSlider).toHaveAttribute('aria-valuetext','地表');await cut(peer,1);
  await peerSlider.press('Escape');
  await openPanel(peer,'view','ja');
  {
   const control=peer.getByLabel(ja.showTrees,{exact:true});await control.scrollIntoViewIfNeeded();
   const b=(await control.boundingBox())!;expect(b.x).toBeGreaterThanOrEqual(0);expect(b.x+b.width).toBeLessThanOrEqual(390);
  }
  expect(ja.showTrees).toBe('樹木を表示');
  await expect(peer.getByLabel(ja.showTrees,{exact:true})).toBeChecked();
  await peer.getByLabel(ja.showTrees,{exact:true}).tap();
  await expect(peer.getByLabel(ja.showTrees,{exact:true})).not.toBeChecked();
  await peer.screenshot({path:testInfo.outputPath('map-view-ja-narrow-observer.png')});
  await closePanel(peer);
  await expect(canvas(peer)).toHaveAttribute('data-hide-trees','true');
  await expect(map).toHaveAttribute('data-hide-trees','false');await cut(page,5);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});

test('STRETCH-PLATFORM-PASSENGERS: Show passengers is on by default, hides and returns the people on platforms, and stays in this browser',
 async({page})=>{
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await page.goto('/');await ready(page);
 // A paused world with a full crowd on three platforms.
 const {worldEpoch}=await state(page);
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+worldEpoch,{data:readFileSync('tests/fixtures/station-controller-v16.json')})).ok()).toBe(true);
 await page.reload();await ready(page);await settled(page);
 const map=canvas(page),drawn=async()=>Number(await map.getAttribute('data-drawn')),saved=(await state(page)).mixed;
 expect(saved.waiting.length).toBeGreaterThan(0);
 await expect(map).toHaveAttribute('data-show-passengers','true');
 const shown=await drawn();
 await openPanel(page,'view');const option=page.getByLabel(en.showPassengers,{exact:true});
 await expect(option).toBeChecked();await option.uncheck();await closePanel(page);
 await expect(map).toHaveAttribute('data-show-passengers','false');await settled(page);
 await expect.poll(drawn).toBeLessThan(shown-50);const hidden=await drawn();
 expect(JSON.parse((await stored(page))!)).toMatchObject({showPassengers:false});
 await page.reload();await ready(page);await settled(page);
 await expect(map).toHaveAttribute('data-show-passengers','false');await expect.poll(drawn).toBe(hidden);
 await openPanel(page,'view');await page.getByLabel(en.showPassengers,{exact:true}).check();await closePanel(page);
 await expect(map).toHaveAttribute('data-show-passengers','true');await settled(page);await expect.poll(drawn).toBe(shown);
 await assertExact((await state(page)).mixed.waiting,saved.waiting,'waiting passengers unchanged by the option');
 expect(errors).toEqual([]);
});
