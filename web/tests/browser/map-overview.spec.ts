import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,openMenu,openPanel,ready} from './browser-helpers.ts';
import {WorldSpace} from '../../src/lib/map-geometry.ts';
// An independent oracle of the plan (H/V worlds): two columns of 16 px per cell, rows of 8 px, read at
// the water level, which the quarter view draws 16 px higher per level.
type OverviewPlan={columns:number;rows:number;referenceZ:number};
// The half-covered first and last columns are trimmed, so column 0 starts 16 px in.
const overviewPlan=(read:{map:{width:number;height:number};terrain?:{waterLevel:number}}):OverviewPlan=>({columns:2*read.map.width-1,rows:read.map.height,referenceZ:read.terrain?.waterLevel??0});
const toOverview=(plan:OverviewPlan,w:{x:number;y:number})=>({u:(w.x-16)/16,v:(w.y+16*plan.referenceZ-4)/8});
// P9-07 (P9-D002, P9-D007; EXAV-ACTION-002, MAN-W10/A13/E03/M02/O03): the embedded minimap and train
// tracking on the gameplay-built fleet world (fleet-information-v16: 32×48, 8 levels, a placed train 17
// and an unplaced train 15). The minimap draws the plan with the map's viewport, follows pans, zooms and
// tracking, and centres the map on a click, tap, drag or arrow key; centring stops following. View →
// Train tracking lands on the tracking selector. The View switch "Show minimap" is local, default on.
// Following resumes after a dropped connection to the same world.
// The harness starts other specs with the minimap off (fixtures.ts); this spec sees the real default.
test.use({minimap:true});
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const map=(p:Page)=>p.locator('canvas.world-canvas');
const mini=(p:Page)=>p.getByTestId('minimap');
const toggle=(p:Page,t=en)=>p.locator('.map-navigation').getByRole('button',{name:t.minimap,exact:true});
const stored=(p:Page)=>p.evaluate(()=>localStorage.getItem('freetrain-online.minimap.v1'));
// One draw's camera, canvas size and minimap viewport, read together.
const observed=(p:Page)=>p.evaluate(()=>{
 const c=document.querySelector<HTMLCanvasElement>('canvas.world-canvas')!,m=document.querySelector<HTMLElement>('[data-testid="minimap"]');
 const r=c.getBoundingClientRect(),v=m?.dataset.viewport?.split(',').map(Number);
 return {camera:JSON.parse(c.dataset.cameraState!) as {x:number;y:number;zoom:number},width:r.width,height:r.height,viewport:v};
});
// The camera after two more frames: following re-frames once a panel closes.
const settledCamera=(p:Page)=>p.evaluate(async()=>{for(let i=0;i<3;i++)await new Promise(r=>requestAnimationFrame(r));return document.querySelector<HTMLCanvasElement>('canvas.world-canvas')!.dataset.cameraState!;});
const centre=(v:number[])=>({u:v[0]+v[2]/2,v:v[1]+v[3]/2});
// data-viewport carries two decimals.
const centredAt=(p:Page,u:number,v:number)=>expect.poll(async()=>{const c=centre((await observed(p)).viewport!);return Math.abs(c.u-u)<.02&&Math.abs(c.v-v)<.02||JSON.stringify(c);}).toBe(true);
const near=(a:number,b:number,tolerance=.02)=>expect(Math.abs(a-b),`${a} vs ${b}`).toBeLessThanOrEqual(tolerance);
// The minimap's viewport is the map's camera on the plan: centred on it, canvas/zoom/16 columns wide.
async function consistent(p:Page,plan:OverviewPlan){
 await expect.poll(async()=>{
  const o=await observed(p);if(!o.viewport)return 'no viewport';
  const c=centre(o.viewport),want=toOverview(plan,o.camera);
  return Math.abs(c.u-want.u)<.02&&Math.abs(c.v-want.v)<.02&&Math.abs(o.viewport[2]-o.width/o.camera.zoom/16)<.02?'ok':JSON.stringify({c,want});
 }).toBe('ok');
}
async function click(p:Page,fx:number,fy:number,tap=false){
 const b=(await mini(p).boundingBox())!,x=b.x+b.width*fx,y=b.y+b.height*fy;
 if(tap)await p.touchscreen.tap(x,y);else await p.mouse.click(x,y);
}
async function upload(page:Page){
 const before=await state(page),input=readFileSync('tests/fixtures/fleet-information-v16.json');
 const response=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:input});expect(response.ok(),await response.text()).toBe(true);
 await page.goto('/');await ready(page);
 const read=await state(page);return {read,plan:overviewPlan(read)};
}
async function follow(page:Page,id:string){
 await openPanel(page,'trains');const info=page.locator('.train-information');
 await info.getByLabel(en.trainSelect,{exact:true}).selectOption(id);await info.getByRole('button',{name:en.trainFollow,exact:true}).click();
 await expect(map(page)).toHaveAttribute('data-following-train',id);await closePanel(page);
}
async function step(page:Page){
 await expect(page.locator('.clock-toggle')).toBeEnabled();
 const tick=(await state(page)).tick;await map(page).focus();await page.keyboard.press('n');
 await expect.poll(async()=>(await state(page)).tick).toBe(String(BigInt(tick)+1n));
}

test('P9-07 minimap and tracking: plan, viewport, click/drag/keys to centre, View → Train tracking, local switch',async({page},testInfo)=>{
 test.setTimeout(120000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await page.setViewportSize({width:1280,height:900});
 const {read,plan}=await upload(page);

 // 1. Open by default on a wide screen, with the plan of the 32×48 world: 2W-1 columns by H rows.
 await expect(mini(page)).toBeVisible();await expect(toggle(page)).toHaveAttribute('aria-expanded','true');
 await expect(mini(page)).toHaveAttribute('data-columns','63');await expect(mini(page)).toHaveAttribute('data-rows','48');
 await expect(mini(page)).toHaveAccessibleName(en.minimap);await expect(page.locator('#minimap-hint')).toHaveText(en.minimapHint);
 const box=(await mini(page).boundingBox())!;expect(box.width).toBe(240);near(box.height,Math.round(240*48*8/(63*16)),1);
 // The height-cut popup from the map navigation opens over the minimap and takes hits where they overlap.
 const cutToggle=page.getByTestId('height-cut-toggle');await cutToggle.click();
 const popup=page.locator('#height-cut-popup');await expect(popup).toBeVisible();
 const pb=(await popup.boundingBox())!,ob=(await page.locator('#map-overview').boundingBox())!;
 const ox=Math.max(pb.x,ob.x),oy=Math.max(pb.y,ob.y);
 expect(ox<Math.min(pb.x+pb.width,ob.x+ob.width)&&oy<Math.min(pb.y+pb.height,ob.y+ob.height),'popup overlaps the minimap').toBe(true);
 expect(await page.evaluate(([x,y])=>!!document.elementFromPoint(x,y)?.closest('#height-cut-popup'),[ox+2,oy+2])).toBe(true);
 await page.screenshot({path:testInfo.outputPath('minimap-height-cut-popup.png')});
 await cutToggle.click();await expect(popup).toHaveCount(0);
 // Rails are drawn in their flat colour at their plan cells (read back from the minimap's pixels).
 const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
 const rails=read.mixed!.voxels.filter(v=>v.traffic?.rail).map(v=>space.storage(v.position)).map(s=>({fx:(2*s.h+(s.v&1))/plan.columns,fy:(s.v+.5)/plan.rows}));
 expect(rails.length).toBeGreaterThan(0);
 await expect(mini(page).locator('img')).toHaveJSProperty('complete',true);
 // The minimap is an image (the map stays the page's only canvas); read its pixels back through one.
 const colours=await mini(page).locator('img').evaluate((img,cells)=>{const i=img as HTMLImageElement,c=document.createElement('canvas');c.width=i.naturalWidth;c.height=i.naturalHeight;const x=c.getContext('2d')!;x.drawImage(i,0,0);return cells.map(p=>Array.from(x.getImageData(Math.floor(p.fx*c.width),Math.floor(p.fy*c.height),1,1).data.slice(0,3)).join(','));},rails);
 expect(await page.locator('canvas.world-canvas').count()).toBe(1);
 expect(colours.filter(c=>c==='40,40,40').length,colours.join(' ')).toBeGreaterThanOrEqual(Math.ceil(rails.length/2));
 await consistent(page,plan);

 // 2. A click centres the map there; a drag keeps centring; zoom keeps the centre and narrows the frame.
 await click(page,.25,.5);
 // A click lands on whole CSS pixels: within a tenth of a plan unit.
 await expect.poll(async()=>{const v=centre((await observed(page)).viewport!);return Math.abs(v.u-plan.columns/4)<.1&&Math.abs(v.v-plan.rows/2)<.1;}).toBe(true);
 await consistent(page,plan);
 await page.mouse.move(box.x+box.width*.25,box.y+box.height*.5);await page.mouse.down();await page.mouse.move(box.x+box.width*.75,box.y+box.height*.25,{steps:5});await page.mouse.up();
 await expect.poll(async()=>{const v=centre((await observed(page)).viewport!);return Math.abs(v.u-plan.columns*.75)<.6&&Math.abs(v.v-plan.rows*.25)<.6;}).toBe(true);
 const wide=(await observed(page)).viewport!;
 await map(page).focus();await page.keyboard.press('+');
 await expect.poll(async()=>(await observed(page)).viewport![2]).toBeLessThan(wide[2]);await consistent(page,plan);
 near(centre((await observed(page)).viewport!).u,centre(wide).u,.05);

 // 3. Keyboard: the arrows move a sixteenth (Shift a quarter), Home returns to the middle; announced.
 await mini(page).focus();await page.keyboard.press('Home');
 await centredAt(page,plan.columns/2,plan.rows/2);
 await page.keyboard.press('ArrowRight');
 await centredAt(page,plan.columns/2+plan.columns/16,plan.rows/2);
 await expect(page.getByTestId('minimap-announcement')).toHaveText(en.minimapPosition.replace('{x}','56').replace('{y}','50'));
 await page.keyboard.press('Shift+ArrowDown');
 await centredAt(page,plan.columns/2+plan.columns/16,plan.rows/2+plan.rows/4);
 await expect(mini(page)).toBeFocused();

 // 4. Tracking: the frame follows the followed train; centring from the minimap stops following.
 await follow(page,'17');const followed=(await observed(page)).camera;
 // Train 17 does not move on every tick.
 for(let i=0;i<3;i++)await step(page);
 await expect.poll(async()=>JSON.stringify((await observed(page)).camera)).not.toBe(JSON.stringify(followed));
 await expect(map(page)).toHaveAttribute('data-following-train','17');await consistent(page,plan);
 await click(page,.1,.1);await expect(map(page)).toHaveAttribute('data-following-train','');

 // 5. MapView 列車追跡 folds into View → Train information, which opens its panel (P9-03-A14).
 await openMenu(page,'view');await page.locator('#game-menu button[data-menu-source~="menuItem_trainTracking"]').click();
 await expect(page.locator('#primary-panel .train-information select')).toBeVisible();
 await page.screenshot({path:testInfo.outputPath('map-overview-en-desktop.png')});

 // 6. Collapse from the map navigation, then the View switch: local, default on, per-field fallback.
 await closePanel(page);
 await toggle(page).click();await expect(mini(page)).toHaveCount(0);await expect(toggle(page)).toHaveAttribute('aria-expanded','false');
 await toggle(page).click();await expect(mini(page)).toBeVisible();
 await openPanel(page,'view');const show=page.getByLabel(en.showMinimap,{exact:true});
 await expect(show).toBeChecked();await show.uncheck();
 await expect(mini(page)).toHaveCount(0);await expect(toggle(page)).toHaveCount(0);expect(JSON.parse((await stored(page))!)).toEqual({visible:false});
 await page.reload();await ready(page);await expect(map(page)).toHaveAttribute('data-camera-state',/zoom/);await expect(mini(page)).toHaveCount(0);
 await page.evaluate(()=>localStorage.setItem('freetrain-online.minimap.v1','{corrupt'));
 await page.reload();await ready(page);await expect(mini(page)).toBeVisible();
 expect(errors).toEqual([]);
});

test('P9-07 JA 390 px touch Observer: minimap behind its button, tap to centre, independent switch',async({page,browser,baseURL},testInfo)=>{
 test.setTimeout(90000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await page.setViewportSize({width:1280,height:900});
 const {plan}=await upload(page);
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  await expect(toggle(peer,ja)).toHaveAttribute('aria-expanded','false');await expect(mini(peer)).toHaveCount(0);
  const button=(await toggle(peer,ja).boundingBox())!;expect(button.width).toBeGreaterThanOrEqual(44);expect(button.height).toBeGreaterThanOrEqual(44);
  await toggle(peer,ja).tap();await expect(mini(peer)).toBeVisible();
  const b=(await mini(peer).boundingBox())!;expect(b.x).toBeGreaterThanOrEqual(0);expect(b.x+b.width).toBeLessThanOrEqual(390);expect(b.width).toBeLessThanOrEqual(180);
  const before=JSON.stringify((await observed(peer)).camera);
  await click(peer,.8,.3,true);
  await expect.poll(async()=>JSON.stringify((await observed(peer)).camera)).not.toBe(before);await consistent(peer,plan);
  await peer.screenshot({path:testInfo.outputPath('map-overview-ja-narrow-observer.png')});
  // The Observer's switch is its own; the Owner's minimap stays.
  await openPanel(peer,'view','ja');await peer.getByLabel(ja.showMinimap,{exact:true}).uncheck();await expect(mini(peer)).toHaveCount(0);
  await expect(mini(page)).toBeVisible();
  expect(errors).toEqual([]);
 }finally{await context.close();}
});

test('P9-07 following resumes after a reconnection to the same world, with camera and map focus kept',async({page})=>{
 test.setTimeout(90000);
 let drop!:()=>void,offline=false;
 await page.route('**/api/bootstrap?*',route=>offline?route.fulfill({status:503}):route.continue());
 // transport-test: Drop the session socket to exercise the reconnect path.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();drop=()=>{offline=true;server.close();route.close();};
  route.onMessage(message=>server.send(message));
 });
 await page.setViewportSize({width:1280,height:900});
 const {plan}=await upload(page);
 await follow(page,'17');await map(page).focus();
 await expect(page.locator('.primary-panel')).toHaveCount(0);
 const camera=await settledCamera(page);
 drop();await expect(page.getByRole('dialog')).toBeVisible();await expect(map(page)).toHaveAttribute('data-scene','demo');
 await expect(map(page)).toHaveAttribute('data-following-train','17');
 offline=false;await ready(page);
 await expect(map(page)).toHaveAttribute('data-following-train','17');
 expect(await settledCamera(page)).toBe(camera);await expect(map(page)).toBeFocused();
 for(let i=0;i<3;i++)await step(page);
 await expect.poll(()=>map(page).getAttribute('data-camera-state')).not.toBe(camera);
 await expect(map(page)).toHaveAttribute('data-following-train','17');await consistent(page,plan);
});
