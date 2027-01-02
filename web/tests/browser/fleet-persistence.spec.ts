import { saveFormatVersion } from '../../src/lib/app-identity.ts';
import { bundledCatalog } from '../helpers/prepared-content.ts';
import {bootstrapSnapshot,liveMixed,savedMixed,setGameSpeed,stepClock} from './browser-helpers.ts';
import { waitForMapDraw } from './map-picking.ts';
import { requireMixedState } from './session.ts';
import { required } from './session.ts';
import { restartWorldServer } from './session.ts';
import { assertExact } from './assertions.ts';
import type { ObservedSession } from './session.ts';
import {browserFixture} from './generated-fixtures.ts';
import {readFileSync,writeFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {ready,closePanel,withoutStocks,withoutStockOpening} from './browser-helpers.ts';
const boot='/api/bootstrap?protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1';
const snapshot=(page:Page)=>bootstrapSnapshot(page,boot);

for(const renderer of ['canvas2d','webgl2'] as const)test.describe(renderer,()=>{
 test.use({renderer});
 for(const way of ['off','back over'] as const)test(`a train glides ${way} the map edge car by car, without a jump`,async({page})=>{
  test.setTimeout(60_000);
  await page.addInitScript(()=>localStorage.setItem('freetrain-online.appearance.v1','{"dayNight":"alwaysDay","season":"spring"}'));
  const canvas=page.locator('canvas.world-canvas');
  const open=async(suffix:string)=>{
   const current=await snapshot(page),save=JSON.parse(readFileSync(browserFixture('outside')+suffix,'utf8'));
   save.paused=true;
   expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:save})).ok()).toBe(true);
   await page.goto('/');await ready(page);
   await expect(canvas).toHaveAttribute('data-renderer',renderer);await expect(canvas).toHaveAttribute('data-presentation','ready');
  };
  // The map with the whole train past its edge: whatever differs from it is a car.
  await open('.50');
  const empty=renderer==='canvas2d'?await canvas.evaluate(el=>{
   const c=el as HTMLCanvasElement,data=c.getContext('2d')!.getImageData(0,0,c.width,c.height).data;
   let text='';for(let i=0;i<data.length;i+=0x8000)text+=String.fromCharCode(...data.subarray(i,i+0x8000));return btoa(text);
  }):'';
  await open(way==='off'?'':'.101');
  const frames=page.evaluate(empty=>new Promise<{time:number;motion:string;cars:number;pixels:number}[]>(resolve=>{
   const c=document.querySelector('canvas.world-canvas') as HTMLCanvasElement,frames:{time:number;motion:string;cars:number;pixels:number}[]=[];
   const reference=Uint8Array.from(atob(empty),x=>x.charCodeAt(0)),start=performance.now();
   const frame=()=>{
    let pixels=0;
    if(reference.length){const data=c.getContext('2d')!.getImageData(0,0,c.width,c.height).data;
     for(let i=0;i<data.length;i+=4)if(data[i]!==reference[i]||data[i+1]!==reference[i+1]||data[i+2]!==reference[i+2])pixels++;}
    const time=performance.now()-start;
    frames.push({time,motion:c.dataset.trainMotionPhase!,cars:Number(c.dataset.movingCars),pixels});
    if(time<6000)requestAnimationFrame(frame);else resolve(frames);
   };
   requestAnimationFrame(frame);
  }),empty);
  await setGameSpeed(page,.125);
  const evidence=`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/edge-${way.split(' ')[0]}-${renderer}`;
  // One picture during each car's exit.
  await expect(canvas).toHaveAttribute('data-train-motion-phase','playing');
  if(way==='off')for(const cars of ['3','2','1']){await expect(canvas).toHaveAttribute('data-moving-cars',cars);writeFileSync(`${evidence}-${cars}.png`,await page.screenshot());}
  const seen=await frames;writeFileSync(`${evidence}.json`,JSON.stringify(seen));
  const first=seen.findIndex(f=>f.motion==='playing'),last=seen.findLastIndex(f=>f.motion==='playing');
  expect(first).toBeGreaterThan(-1);
  const trip=seen.slice(first,last+1);
  // One route from the first car that crosses the edge to the last one.
  expect(trip.map(f=>f.motion).filter(m=>m!=='playing')).toEqual([]);
  if(way==='off'){expect([...new Set(trip.map(f=>f.cars))]).toEqual([3,2,1]);expect(seen.at(-1)!.cars).toBe(0);}
  else expect(trip.at(-1)!.cars).toBe(3); // It may reverse at the end of its short track afterwards.
  if(renderer==='canvas2d') {
   const whole=trip.at(way==='off'?0:-1)!.pixels;expect(whole).toBeGreaterThan(200);
   expect((way==='off'?seen.at(-1)!:trip[0]).pixels).toBe(0);
   // Three voxels in 2.4 seconds. A car that vanished at once would take a third of the pixels.
   for(let i=first+1;i<seen.length;i++)
    expect(Math.abs(seen[i-1].pixels-seen[i].pixels),`frame ${i}`).toBeLessThan(whole*(.12+(seen[i].time-seen[i-1].time)/1200));
  }
 });
});

test('P5-14 Outside exit exchange and return agree for EN/JA peers through HTTP reopen and restart',async({page,browser,baseURL,worldServer,sessions})=>{
 // Allow CI headroom for four restore cycles, two peers and a real backend
 // restart. Keep ordinary assertion waits bounded.
 test.setTimeout(90_000);
 const input=browserFixture('outside');
 const initial=await snapshot(page),save=JSON.parse(readFileSync(input!,'utf8'));
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:Buffer.from(JSON.stringify(save))})).ok()).toBe(true);
 const context=await browser.newContext({baseURL,locale:'ja-JP'}),peer=await context.newPage();
 const observed: ObservedSession[]=[],errors:string[]=[];
 for(const [i,p] of [page,peer].entries()){
  p.on('pageerror',error=>errors.push(String(error)));
  observed[i]=await sessions.observe(p,i===0?'owner':'peer');
 }
 const latest=(i:number)=>observed[i].latest();
 try{
  await test.step('Connect EN and JA peers',async()=>{
   await page.goto('/');await peer.goto('/');await ready(page);await ready(peer,'ja');
  });
  await page.locator('canvas.world-canvas').evaluate(el=>el.setAttribute('data-instance','outside-preserved'));
  const ids=save.mixed.fleet.trains[0].cars.map((c:any)=>c.id);
  // Captured inputs come from the continuously verified real trip. Outputs
  // here are literal source-derived boundaries, independent of those captures.
  for(const phase of [
   {suffix:'',now:100,due:102,move:1,countdown:100,passengers:39,cash:'9878000'},
   {suffix:'.50',now:200,due:202,move:51,countdown:50,passengers:100,cash:'8601200'},
   {suffix:'.101',now:302,due:304,move:102,countdown:null,passengers:100,cash:'6911200'},
   {suffix:'.charged',now:199,due:200,move:1,countdown:50,passengers:100,cash:'10057200'},
  ])await test.step(`Outside phase ${phase.suffix||'initial'}: advance and restore`,async()=>{
   if(phase.suffix){
    const current=await snapshot(page),data=readFileSync(input!+phase.suffix);
    expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data})).ok()).toBe(true);
    for(const i of [0,1])await expect.poll(()=>latest(i)?.worldEpoch).toBe(String(BigInt(current.worldEpoch)+1n));
   }
   const before=await snapshot(page);
   for(let now=phase.now+1;now<=phase.due;now++){
    await stepClock(page);
    for(const i of [0,1])await expect.poll(()=>latest(i)?.tick).toBe(String(now));
    // P8-14: each uploaded phase save holds no market; its first minute opens one.
    if(now<phase.due){const waiting=await snapshot(page);await assertExact(withoutStockOpening(before.mixed,waiting.mixed),before.mixed,"waiting.mixed");}
   }
   const current=await snapshot(page),train=current.mixed.fleet.trains[0];
   expect(train.moveCount).toBe(phase.move);expect(train.passengers).toBe(phase.passengers);expect(train.forwarding).toBe(false);
   expect(train.cars.map((c:any)=>c.id)).toEqual(ids);expect(current.cash).toBe(phase.cash);
   expect(train.cars[0].state).toEqual(phase.countdown===null
    ?{kind:'inside',location:{x:43,y:20,z:2},heading:6,countdown:null}
    :{kind:'outside',location:{x:44,y:20,z:2},heading:2,countdown:phase.countdown});
   expect(withoutStocks(current.mixed.queue.pending)).toHaveLength(1);expect(withoutStocks(current.mixed.queue.pending)[0].dueMinute).toBe(String(phase.due+2));
   const inside=train.cars.filter((c:any)=>c.state.kind==='inside');
   expect(current.mixed.voxels.filter((v:any)=>v.traffic?.car)).toHaveLength(inside.length);
   for(const c of inside)await assertExact(current.mixed.voxels.find((v:any)=>v.traffic?.car?.carId===c.id).position,c.state.location,"current.mixed.voxels.find((v:any)=>v.traffic?.car?.carId===c.id).position");
   if(phase.passengers===100){
    const {accounts}=await savedMixed(page);
    expect(accounts.transactions.filter((a:any)=>(a.revenue??'0')!=='0')).toHaveLength(1);
    expect(accounts.transactions.find((a:any)=>(a.revenue??'0')!=='0')).toMatchObject({absoluteMinute:phase.suffix==='.charged'?'200':'202',revenue:'187200'});
    expect(train.boardingOrigin).toEqual({kind:'outside',location:{x:44,y:20,z:2},heading:2,countdown:51});
    if(phase.suffix==='.charged'){
     const [fare,cost]=accounts.transactions;
     expect(current.mixed.journalCursor).toBe('2');expect(cost.expenditure).toBe('130000');
     expect(cost.worldRevision).toBe(fare.worldRevision);expect(cost.absoluteMinute).toBe(fare.absoluteMinute);
    }
   }
   for(const i of [0,1])await assertExact(requireMixedState(latest(i)).mixed,current.mixed,"requireMixedState(latest(i)).mixed");
   const saved=await(await page.request.get('/api/saves/download')).json();
   expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:Buffer.from(JSON.stringify(saved))})).ok()).toBe(true);
   for(const i of [0,1])await expect.poll(()=>latest(i)?.worldEpoch).toBe(String(BigInt(current.worldEpoch)+1n));
   await assertExact((await snapshot(peer)).mixed,liveMixed(saved.mixed),"(await snapshot(peer)).mixed");
  });
  const saved=await(await page.request.get('/api/saves/download')).json();
  await test.step('Reload JA peer from the saved world',async()=>{
   const rejoined=await observed[1].rejoin(()=>peer.reload());await ready(peer,'ja');
   await assertExact(rejoined.mixed,liveMixed(saved.mixed),"rejoined.mixed");
   await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-instance','outside-preserved');expect(errors).toEqual([]);
  });
  await test.step('Restart backend and rejoin both peers',async()=>{
   // These assertions cover persistence through reload, so release live sessions
   // before stopping the server instead of racing automatic reconnect attempts.
   for(const p of [page,peer])await p.goto('about:blank');
   await restartWorldServer(worldServer);
   for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);
   await page.goto('/');await ready(page);await peer.goto('/');await ready(peer,'ja');
   for(const p of [page,peer])await assertExact((await snapshot(p)).mixed,liveMixed(saved.mixed),"(await snapshot(p)).mixed");
  });
  await test.step('Continue the restored trip after restart',async()=>{
   await stepClock(page);
   for(const p of [page,peer])await expect.poll(async()=>(await snapshot(p)).tick).toBe('201');
   const current=await snapshot(page);expect(current.mixed.fleet.trains[0].moveCount).toBe(1);expect(current.cash).toBe('10057200');
   await stepClock(page);
   for(const p of [page,peer])await expect.poll(async()=>(await snapshot(p)).tick).toBe('202');
   await assertExact((await snapshot(peer)).mixed,(await snapshot(page)).mixed,"(await snapshot(peer)).mixed");expect(errors).toEqual([]);
  });
 }finally{await context.close();}
});

test('P5-13 limited movement timing and 39-passenger costs agree for EN/JA peers through reopen',async({page,browser,baseURL,sessions})=>{
 const input=browserFixture('timing');
 const save=JSON.parse(readFileSync(input!,'utf8')),initial=await snapshot(page);
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:Buffer.from(JSON.stringify(save))})).ok()).toBe(true);
 const context=await browser.newContext({baseURL,locale:'ja-JP'}),peer=await context.newPage();
 const observed: ObservedSession[]=[],errors:string[]=[];
 for(const [i,p] of [page,peer].entries()){
  p.on('pageerror',error=>errors.push(String(error)));
  observed[i]=await sessions.observe(p,i===0?'owner':'peer');
 }
 const latest=(i:number)=>observed[i].latest();
 try{
  await page.goto('/');await peer.goto('/');await ready(page);await ready(peer,'ja');
  for(const p of [page,peer])await p.locator('canvas.world-canvas').evaluate(el=>el.setAttribute('data-instance','timing-preserved'));
  const ids=save.mixed.fleet.trains[0].cars.map((c:any)=>c.id),times=[102,106,109,111,113,115,117,119,121,123,125,127,129,131,133,135,137];
  let now=100;const charges:number[]=[];
  for(const [index,due] of times.entries()){
   while(now<due){
    await stepClock(page);now++;
    for(const i of [0,1])await expect.poll(()=>latest(i)?.tick).toBe(String(now));
   }
   const current=await snapshot(page),fleet=current.mixed.fleet,move=index+1;
   expect(fleet.trains[0].moveCount).toBe(move);expect(fleet.trains[0].passengers).toBe(39);
   expect(fleet.trains[0].cars.map((c:any)=>c.id)).toEqual(ids);
   if(move%4===1)charges.push(due);
   expect(current.cash).toBe(String(10000000-charges.length*122000));
   await assertExact((await savedMixed(page)).accounts.transactions.map((a:any)=>a.absoluteMinute),charges.map(String),"(await savedMixed(page)).accounts.transactions.map((a:any)=>a.absoluteMinute)");
   for(const a of (await savedMixed(page)).accounts.transactions)expect(a).toMatchObject({operation:'trainMove',expenditure:'122000',genre:'{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}'});
   expect(withoutStocks(current.mixed.queue.pending)).toHaveLength(1);
   expect(withoutStocks(current.mixed.queue.pending)[0].dueMinute).toBe(String(times[index+1]??139));
   await assertExact(requireMixedState(latest(0)).mixed,current.mixed,"requireMixedState(latest(0)).mixed");await assertExact(requireMixedState(latest(1)).mixed,current.mixed,"requireMixedState(latest(1)).mixed");
   for(const c of fleet.trains[0].cars)expect(current.mixed.voxels.find((v:any)=>JSON.stringify(v.position)===JSON.stringify(c.state.location)).traffic.car.carId).toBe(c.id);
   if(move===4){
    const saved=await(await page.request.get('/api/saves/download')).json();
    expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:Buffer.from(JSON.stringify(saved))})).ok()).toBe(true);
    for(const i of [0,1])await expect.poll(()=>latest(i)?.worldEpoch).toBe(String(BigInt(current.worldEpoch)+1n));
    await assertExact(requireMixedState(latest(1)).mixed,liveMixed(saved.mixed),"requireMixedState(latest(1)).mixed");
   }
  }
  expect(charges).toEqual([102,113,121,129,137]);
  const saved=await(await page.request.get('/api/saves/download')).json();
  const rejoined=await observed[1].rejoin(()=>peer.reload());await ready(peer,'ja');
  await assertExact(rejoined.mixed,liveMixed(saved.mixed),"rejoined.mixed");
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-instance','timing-preserved');expect(errors).toEqual([]);
 }finally{await context.close();}
});

// Inventory regression is self-contained; the moving case below consumes a
// gameplay-built save emitted by the focused backend movement test.
function inventory(){
 const save=JSON.parse(readFileSync('../protocol/saves/fleet-v16.json','utf8'));
 const sold=JSON.parse(readFileSync('../protocol/fixtures/delta-fleet-sale.json','utf8'));
 save.mixed=sold.mixed;save.revision=sold.revision;
 save.spatial.entities=save.spatial.entities.map((e:any)=>sold.entities.find((changed:any)=>changed.id===e.id)??e);
 save.clock.pending=[];save.clock.absoluteMinute='130089';
 return save;
}
test('fleet Save10 two-peer load, scalar delta, rejected upload and reconnect retain one exact graph',async({page,browser,baseURL,sessions})=>{
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const initial=await snapshot(page),save=inventory(),data=Buffer.from(JSON.stringify(save));
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data})).ok()).toBe(true);
 const peerContext=await browser.newContext({baseURL});const peer=await peerContext.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 const observed: ObservedSession[]=[];
 for(const [i,p] of [page,peer].entries())observed[i]=await sessions.observe(p,i===0?'owner':'peer');
 try{
  await page.goto('/');await ready(page);await peer.goto('/');await ready(peer);
  for(const p of [page,peer])await p.locator('canvas.world-canvas').evaluate(el=>el.setAttribute('data-instance','fleet-preserved'));
  const joined=await Promise.all(observed.map(session=>session.ready()));
  await assertExact(joined[0],joined[1],'peer join checkpoint');await assertExact(requireMixedState(joined[0],'fleet').mixed.fleet,save.mixed.fleet,"requireMixedState(joined[0],'fleet').mixed.fleet");
  expect(joined[0].cash).toBe('7050000000');expect(required((await savedMixed(page)).accounts.transactions.at(-1),'sale transaction').revenue).toBe('50000000');
  const beforeTime=await peer.getByTestId('game-time').textContent();
  await stepClock(page);
  await expect.poll(async()=>(await snapshot(page)).tick).toBe('130090');
  await expect(peer.getByTestId('game-time')).not.toHaveText(beforeTime!);
  await sessions.checkpoint(observed[0],'scalar minute applied');for(const session of observed)await assertExact(session.latest()!.mixed!.fleet,save.mixed.fleet,"session.latest()!.mixed!.fleet");
  const saved=await(await page.request.get('/api/saves/download')).json();expect(saved.saveVersion).toBe(saveFormatVersion);await assertExact(withoutStockOpening(save.mixed,saved.mixed),save.mixed,"saved.mixed");
  const bad=structuredClone(saved);bad.mixed.fleet.trains[0].controllerId='999';
  const current=await snapshot(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:Buffer.from(JSON.stringify(bad))})).status()).toBe(400);
  const badRevenue=structuredClone(saved);badRevenue.mixed.accounts.transactions.at(-1).revenue='50000001';
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+current.worldEpoch,{data:Buffer.from(JSON.stringify(badRevenue))})).status()).toBe(400);
  await assertExact(await snapshot(peer),current,"await snapshot(peer)");
  expect((await page.request.get('/api/bootstrap?protocolVersion=11&contentVersion=mixed-railway-content-1')).status()).toBe(426);
  await peer.reload();await ready(peer);
  await assertExact((await observed[1].ready()).mixed,liveMixed(saved.mixed),"(await observed[1].ready()).mixed");
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-instance','fleet-preserved');expect(errors).toEqual([]);
 }finally{await peerContext.close();}
});

test('production fleet transport moves one coherent consist for two browser peers and continues after HTTP reopen',async({page,browser,baseURL,sessions})=>{
 const input=browserFixture('moving');
 const save=JSON.parse(readFileSync(input!,'utf8')),initial=await snapshot(page);
 expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+initial.worldEpoch,{data:Buffer.from(JSON.stringify(save))})).ok()).toBe(true);
 const context=await browser.newContext({baseURL,locale:'ja-JP'}),peer=await context.newPage(),errors:string[]=[],observed: ObservedSession[]=[];
 for(const [i,p] of [page,peer].entries()){
  p.on('pageerror',error=>errors.push(String(error)));
  observed[i]=await sessions.observe(p,i===0?'owner':'peer');
 }
 try{
  await page.goto('/');await peer.goto('/');
  for(const p of [page,peer]){await ready(p,p===peer?'ja':'en');await expect(p.locator('canvas.world-canvas')).toHaveAttribute('data-presentation','ready');}
  const canvas=page.locator('canvas.world-canvas');await canvas.evaluate(el=>el.setAttribute('data-instance','moving-preserved'));
  let sheets=0;page.on('request',r=>{if(r.url().includes('/content/')&&r.url().endsWith('.png'))sheets++;});
  for(const session of observed)await session.ready();
  const joined=await Promise.all(observed.map(session=>session.ready()));await assertExact(joined[0],joined[1],'peer join checkpoint');
  const first=requireMixedState(joined[0],'fleet').mixed.fleet.trains[0],ids=first.cars.map((c:any)=>c.id);
  expect(first.cars.map((c:any)=>c.state.location)).toEqual([{x:24,y:18,z:2},{x:24,y:19,z:2},{x:24,y:20,z:2}]);
  // Literal straight N/S car pose: frame 0 at voxel origin +(0,-9).
  const catalog=bundledCatalog();
  const poses=JSON.parse(readFileSync('../doc/parity/train-fixtures.json','utf8')).groups.rendering.cases;
  const ports=JSON.parse(readFileSync('../src/FreeTrain.Online.Content/reference-spatial.json','utf8')).normalRailPorts;
  async function pickCar(state:any,target=page,index=0){
   const canvas=target.locator('canvas.world-canvas');
   await expect(canvas).toHaveAttribute('data-render-revision',state.revision);
   await expect(canvas).toHaveAttribute('data-presentation','ready');
   const c=state.mixed.fleet.trains[0].cars[index],p=c.state.location,center=Math.trunc((state.map.height-1)/2);
   const rail=state.mixed.voxels.find((v:any)=>v.traffic?.car?.carId===c.id).traffic.rail,h=c.state.heading;
   // This gameplay save assigns simple: its selectable junction stays straight.
   const outgoing=rail.pattern>=12||ports[rail.pattern].includes(h)?h:ports[rail.pattern].includes((h+7)%8)?(h+7)%8:(h+1)%8;
   const pose=poses.find((r:any)=>r.input.kind==='level'&&r.input.recipe===c.definition.recipeId&&r.input.heading===h&&r.input.outgoing===outgoing&&r.input.isReversed===state.mixed.fleet.trains[0].isReversed);
   const frame=catalog.renderRecipes.find((r:any)=>r.id===c.definition.recipeId).frames.find((f:any)=>f.selector.angle===pose.expected.selector);
   // A roof pixel away from the rail and following cars.
   const mask=catalog.masks[frame.masks['spring/day']];let sample:{a:number;b:number}|undefined;
   for(let b=1;b<12&&!sample;b++)for(let a=5;a<27&&!sample;a++)if(mask[b][a]==='1')sample={a,b};
   expect(sample).toBeDefined();
   const q={x:16*(p.x-center+p.y)+pose.expected.offset[0]+sample!.a+.5,y:8*(p.y-p.x+center)-16*p.z+pose.expected.offset[1]+sample!.b+.5};
   const pan=await canvas.evaluate((el,q)=>{const r=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return Math.abs(q.x-x)*z>r.width/3||Math.abs(q.y-y)*z>r.height/3?{deltaX:(q.x-x)*z,deltaY:(q.y-y)*z,deltaMode:0}:undefined;},q);
   if(pan){const before=await canvas.getAttribute('data-camera');await canvas.dispatchEvent('wheel',pan);await expect(canvas).not.toHaveAttribute('data-camera',before!);await expect(canvas).toHaveAttribute('data-presentation','ready');}
   await waitForMapDraw(target);
   await expect(canvas).toHaveAttribute('data-refinement','ready');
   const point=await canvas.evaluate((el,q)=>{const r=el.getBoundingClientRect(),[x,y]=el.dataset.camera!.split(',').map(Number),z=Number(el.dataset.zoom);return {x:r.x+r.width/2+(q.x-x)*z,y:r.y+r.height/2+(q.y-y)*z};},q);
   await target.mouse.click(point.x,point.y);await expect(target.locator('.train-information')).toHaveAttribute('data-car-id',c.id);
   const head=state.mixed.fleet.trains[0].cars[0].state.location;
   await expect(target.getByTestId('information-position')).toHaveText(`${head.x}, ${head.y}, ${head.z}`);
   await closePanel(target);
  }
  await pickCar(joined[0]);await pickCar(joined[0],page,1);await pickCar(joined[0]);await pickCar(joined[1],peer);
  const beforePixels=await canvas.evaluate(el=>el.toDataURL());
  async function steps(tick:number){return test.step("Advance to the movement boundary",async()=>{
   for(let n=0;n<2;n++){
    const requestId=`move-step-${tick}-${n}`,epoch=(await snapshot(page)).worldEpoch;
    expect((await observed[0].command({type:'command',requestId,expectedWorldEpoch:epoch,payload:{kind:'step'}})).type).toBe('accepted');
    await sessions.checkpoint(observed[0],`moving minute ${tick-1+n}`);
    await expect.poll(async()=>(await snapshot(page)).tick).toBe(String(tick-1+n));
   }
   const a=requireMixedState(await sessions.checkpoint(observed[0],`moving boundary ${tick}`),'fleet','queue'),b=observed[1].latest()!;
   await assertExact(a,b,'moving peer checkpoint');const train=a.mixed.fleet.trains[0];expect(train.cars.map((c:any)=>c.id)).toEqual(ids);
   const slots=a.mixed.voxels.filter((v:any)=>v.traffic?.car);expect(slots).toHaveLength(3);
   for(const car of train.cars)expect(required(slots.find((v:any)=>v.traffic.car.carId===car.id),'car voxel').position).toEqual(car.state.location);
   return a;
  });}
  const moved=await steps(102);expect(moved.mixed.fleet.trains[0].moveCount).toBe(1);
  await expect.poll(()=>canvas.evaluate(el=>el.toDataURL())).not.toBe(beforePixels);await pickCar({...joined[0],...moved});
  await pickCar({...joined[1],...moved},peer);
  await canvas.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/moving-fleet-straight.png`});
  expect(sheets).toBe(0);await expect(canvas).toHaveAttribute('data-instance','moving-preserved');
  await assertExact(moved.mixed.fleet.trains[0].cars.map((c:any)=>c.state.location),[{x:24,y:17,z:2},{x:24,y:18,z:2},{x:24,y:19,z:2}],"moved.mixed.fleet.trains[0].cars.map((c:any)=>c.state.location)");
  expect(BigInt(moved.cash)).toBe(BigInt(joined[0].cash)-120000n);
  expect((await savedMixed(page)).accounts.transactions.at(-1)).toMatchObject({operation:'trainMove',expenditure:'120000',absoluteMinute:'102'});
  expect(withoutStocks(moved.mixed.queue.pending)).toHaveLength(1);expect(withoutStocks(moved.mixed.queue.pending)[0].dueMinute).toBe('104');
  const saved=await(await page.request.get('/api/saves/download')).json();await assertExact(liveMixed(saved.mixed),moved.mixed,"saved.mixed");
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+moved.worldEpoch,{data:Buffer.from(JSON.stringify(saved))})).ok()).toBe(true);
  await observed[0].publication({worldEpoch:String(BigInt(moved.worldEpoch)+1n),revision:'0',tick:'0'});
  await sessions.checkpoint(observed[0],'moving save reopened');
  for(const session of observed)await assertExact(session.latest()!.mixed,liveMixed(saved.mixed),"session.latest()!.mixed");
  const second=await steps(104);await assertExact(second.mixed.fleet.trains[0].cars[0].state.location,{x:24,y:16,z:2},"second.mixed.fleet.trains[0].cars[0].state.location");
  const curve=await steps(106);expect(curve.mixed.fleet.trains[0].cars[0].state).toMatchObject({location:{x:25,y:15,z:2},heading:1});
  await pickCar({...joined[0],...curve});
  await expect(canvas).toHaveAttribute('data-presentation','ready');
  await canvas.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/moving-fleet-curve.png`});
  expect(observed.map(session=>session.observation.generation)).toEqual([1,1]);
  const rejoined=await observed[1].rejoin(()=>peer.reload());
  await assertExact(rejoined.mixed,curve.mixed,"rejoined.mixed");
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
