import {readFileSync,writeFileSync} from 'node:fs';
import {test,expect} from './fixtures.ts';
import {canonicalState,ready,setGameSpeed} from './browser-helpers.ts';
import {wideMovingFleetSave,tunnelMovingFleetSave} from '../helpers/moving-fleet-save.ts';

test('cold Run and resume fill once, then move continuously through startup delivery stalls',async({page},testInfo)=>{
 test.setTimeout(90_000);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page);
 const save=process.env.FREETRAIN_STARTUP_REGRESSION_WORLD
  ?JSON.parse(readFileSync(process.env.FREETRAIN_STARTUP_REGRESSION_WORLD,'utf8')):wideMovingFleetSave(2);
 save.paused=true;
 const uploaded=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(uploaded.ok(),await uploaded.text()).toBe(true);
 const publications:{time:number;tick:string;steps:number;moves:number[]}[]=[];
 let stalled=0;
 // transport-test: Delay ordered movement publications to measure rendering under delivery stalls.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();let delivery=Promise.resolve();
  server.onMessage(message=>{
   const value=JSON.parse(String(message));
   // Preserve packet order while delaying the first two movement publications.
   // This reproduces cold callbacks/delivery without depending on machine speed.
   const delay=value.type==='delta'&&!value.paused&&value.trainMotion?.steps.length&&stalled<2
    ?[300,700][stalled++]:0;
   delivery=delivery.then(async()=>{if(delay)await new Promise(resolve=>setTimeout(resolve,delay));route.send(message);});
  });
 });
 page.on('websocket',socket=>socket.on('framereceived',frame=>{
  const message=JSON.parse(String(frame.payload));
  if(message.type==='delta')publications.push({time:Date.now(),tick:message.tick,steps:message.trainMotion?.steps.length??0,moves:message.mixedPatch?.fleet?.changes?.moves?.flatMap((t:any)=>t.moveCount??[])??[]});
 }));
 await page.goto('/');await ready(page);
 const canvas=page.locator('.world-canvas');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:20_000});
 await canvas.focus();for(let n=0;n<4;n++)await page.keyboard.press('-');
 await expect(canvas).toHaveAttribute('data-zoom','0.500');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:20_000});
 const cdp=await page.context().newCDPSession(page),report=[];
 await cdp.send('Profiler.enable');
 for(const attempt of ['cold','resume']) {
  await cdp.send('Profiler.start');
  const sample=await page.evaluate(()=>new Promise(resolve=>{
   const canvas=document.querySelector('.world-canvas') as HTMLCanvasElement;
   const intervals:number[]=[],longTasks:{start:number;duration:number}[]=[],poses:{time:number;pose:string}[]=[];
   const start=performance.now();let last=start,lastPose='',baseline='',started=false,lastMoved=start,maxHold=0,missing=0,firstMovement=0;
   const observer=new PerformanceObserver(list=>{for(const task of list.getEntries())longTasks.push({start:task.startTime-start,duration:task.duration});});
   observer.observe({type:'longtask'});
   const frame=(now:number)=>{
    intervals.push(now-last);last=now;
    const pose=canvas.dataset.trainMotionPose??'';
    if(pose&&pose!=='undefined') {
     if(!baseline)baseline=pose;
     if(pose!==baseline&&!started){started=true;firstMovement=now-start;lastMoved=now;}
     if(started){if(pose!==lastPose)lastMoved=now;else maxHold=Math.max(maxHold,now-lastMoved);}
    }else if(started)missing++;
    if(pose!==lastPose){poses.push({time:now-start,pose});lastPose=pose;}
    if(now-start<8000)requestAnimationFrame(frame);
    else {observer.disconnect();resolve({frames:intervals.length,maxFrame:Math.max(...intervals),firstMovement,maxHold,missing,longTasks,poses});}
   };
   requestAnimationFrame(frame);
   (document.querySelector('.transport button') as HTMLButtonElement).click();
  })) as {frames:number;maxFrame:number;firstMovement:number;maxHold:number;missing:number;longTasks:unknown[];poses:unknown[]};
  const {profile}=await cdp.send('Profiler.stop');
  writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/startup-${attempt}.cpuprofile`,JSON.stringify(profile));
  report.push({attempt,...sample,publications:publications.splice(0)});
  writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/train-startup.json`,JSON.stringify(report,null,2));
  await page.getByRole('button',{name:'Pause',exact:false}).first().click();
  await expect(page.getByTestId('clock-state')).toHaveText('Paused');
 }
 await testInfo.attach('train-startup.json',{body:JSON.stringify(report,null,2),contentType:'application/json'});
 for(const sample of report) {
  expect(sample.maxFrame).toBeLessThan(200);
  // A custom world can include unsupported geometry or offscreen cars.
  if(!process.env.FREETRAIN_STARTUP_REGRESSION_WORLD) {
   expect(sample.firstMovement).toBeGreaterThan(500);expect(sample.firstMovement).toBeLessThan(1800);
   expect(sample.maxHold).toBeLessThan(100);expect(sample.missing).toBe(0);
  }
 }
});

test('running speed changes keep visible poses and settle after one refill in both directions',async({page},testInfo)=>{
 test.setTimeout(90_000);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page),save=wideMovingFleetSave(2);
 const uploaded=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(uploaded.ok(),await uploaded.text()).toBe(true);
 let stalled=2;
 // transport-test: Delay ordered movement publications to measure rendering under delivery stalls.
 await page.routeWebSocket('**/api/session?*',route=>{
  const server=route.connectToServer();let delivery=Promise.resolve();
  server.onMessage(message=>{
   const value=JSON.parse(String(message));
   const delay=value.type==='delta'&&!value.paused&&value.trainMotion?.steps.length&&stalled<2?[200,400][stalled++]:0;
   delivery=delivery.then(async()=>{if(delay)await new Promise(resolve=>setTimeout(resolve,delay));route.send(message);});
  });
 });
 await page.goto('/');await ready(page);
 const canvas=page.locator('.world-canvas'),speed=page.locator('.command-bar .game-speed');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:20_000});
 await canvas.focus();for(let n=0;n<4;n++)await page.keyboard.press('-');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:20_000});
 await page.getByRole('button',{name:'Run',exact:false}).first().click();
 await expect(canvas).toHaveAttribute('data-train-motion','smooth');
 await expect(canvas).toHaveAttribute('data-train-motion-phase','playing');
 const report=[];
 for(const rate of ['0.25','1','0.125','0.5']) {
  await page.evaluate(()=>{
   (window as any).speedMeasurement=new Promise(resolve=>{
    const c=document.querySelector('.world-canvas') as HTMLCanvasElement,start=performance.now();
    let previous=c.dataset.trainMotionPose??'',last=start,lastMoved=start,maxHold=0,maxJump=0,maxFrame=0,missing=0,frames=0;
    let buffering=false,settled=false,refills=0;const anomalies:unknown[]=[];
    const frame=(now:number)=>{
     const pose=c.dataset.trainMotionPose??'';
     if(c.dataset.trainMotionPhase==='buffering') {
      if(!buffering)refills++;
      buffering=true;settled=false;
     }else if(c.dataset.trainMotionPhase==='playing'&&buffering){buffering=false;settled=true;lastMoved=now;}
     const frameMs=now-last;maxFrame=Math.max(maxFrame,frameMs);last=now;
     if(!pose||pose==='undefined'){missing++;anomalies.push({time:now-start,phase:c.dataset.trainMotionPhase,presentation:c.dataset.presentation,movingCars:c.dataset.movingCars,revision:c.dataset.renderRevision});}
     else if(previous&&previous!=='undefined') {
      const a=JSON.parse(previous),b=JSON.parse(pose);
      // Compare travel per 60 Hz frame, accounting for runner scheduling gaps.
      maxJump=Math.max(maxJump,Math.hypot(a.x-b.x,a.y-b.y)/Math.max(1,frameMs/(1000/60)));
     }
     if(!settled||pose!==previous)lastMoved=now;
     else maxHold=Math.max(maxHold,now-lastMoved);
     previous=pose;frames++;
     if(now-start<4500)requestAnimationFrame(frame);
     else resolve({frames,maxFrame,maxJump,maxHold,missing,refills,settled,anomalies});
    };requestAnimationFrame(frame);
   });
  });
  stalled=0;await setGameSpeed(page,Number(rate));await expect(speed).toBeEnabled();
  const sample=await page.evaluate(()=>(window as any).speedMeasurement);
  report.push({rate,...sample});
  await testInfo.attach(`speed-transition-${rate}.json`,{body:JSON.stringify({rate,...sample},null,2),contentType:'application/json'});
  expect(sample.refills).toBe(1);expect(sample.settled).toBe(true);
  expect(sample.missing).toBe(0);expect(sample.maxJump).toBeLessThan(.7);expect(sample.maxHold).toBeLessThan(100);
  expect(sample.frames).toBeGreaterThan(100);expect(sample.maxFrame).toBeLessThan(200);
 }
 await page.getByRole('button',{name:'Pause',exact:false}).first().click();
 await expect(canvas).toHaveAttribute('data-train-motion','discrete');
 await testInfo.attach('speed-transition.json',{body:JSON.stringify(report,null,2),contentType:'application/json'});
});

test('visibility return refills once, and focus or interrupted animation frames continue without a refill',async({page},testInfo)=>{
 test.setTimeout(90_000);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page),save=wideMovingFleetSave(2);
 const uploaded=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(uploaded.ok(),await uploaded.text()).toBe(true);
 await page.goto('/');await ready(page);
 const canvas=page.locator('.world-canvas');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:20_000});
 await canvas.focus();for(let n=0;n<4;n++)await page.keyboard.press('-');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:20_000});
 await page.getByRole('button',{name:'Run',exact:false}).first().click();
 await expect(canvas).toHaveAttribute('data-train-motion-phase','playing');
 const report=[];
 for(const reason of ['focus','visibility','heavyFrame','withheldFrames']) {
  const refill=reason==='visibility',interrupted=reason==='heavyFrame'||reason==='withheldFrames';
  await page.evaluate(refill=>{
   (window as any).foregroundMeasurement=new Promise(resolve=>{
    const c=document.querySelector('.world-canvas') as HTMLCanvasElement,start=performance.now();
    let buffering=false,settled=!refill,refills=0,frames=0,missing=0,maxHold=0,maxJump=0,maxFrame=0,last=start,lastMoved=start,previous='';
    const frame=(now:number)=>{
     const pose=c.dataset.trainMotionPose??'';
     const frameMs=now-last;last=now;
     if(c.dataset.trainMotionPhase==='buffering') {
      if(!buffering)refills++;
      buffering=true;settled=false;lastMoved=now;
     }else if(c.dataset.trainMotionPhase==='playing'&&buffering){buffering=false;settled=true;lastMoved=now;previous=pose;}
     if(settled) {
      maxFrame=Math.max(maxFrame,frameMs);
      frames++;
      if(!pose||pose==='undefined')missing++;
      else if(previous&&previous!=='undefined') {
       const a=JSON.parse(previous),b=JSON.parse(pose);
       maxJump=Math.max(maxJump,Math.hypot(a.x-b.x,a.y-b.y)/Math.max(1,frameMs/(1000/60)));
      }
      // A route may continue exactly where it was before the missed frames.
      if(pose!==previous||frameMs>250)lastMoved=now;else maxHold=Math.max(maxHold,now-lastMoved);
     }
     previous=pose;
     if(now-start<4500)requestAnimationFrame(frame);
     else resolve({refills,settled,frames,missing,maxHold,maxJump,maxFrame});
    };requestAnimationFrame(frame);
   });
  },refill);
  if(reason==='heavyFrame')await page.evaluate(()=>{
   // Withhold animation callbacks without emitting focus or visibility events.
   const until=performance.now()+750;while(performance.now()<until){ /* Withhold frames. */ }
  });else if(reason==='withheldFrames')await page.evaluate(async()=>{
   // A covered window that does not report document.hidden: no frames, but
   // publications still arrive. Clicking it focuses it before the first frame.
   window.dispatchEvent(new Event('blur'));
   const native=window.requestAnimationFrame,held:FrameRequestCallback[]=[];
   window.requestAnimationFrame=callback=>held.push(callback);
   await new Promise(resolve=>setTimeout(resolve,750));
   window.dispatchEvent(new Event('focus'));
   window.requestAnimationFrame=native;for(const callback of held)native.call(window,callback);
  });else await page.evaluate(async reason=>{
   window.dispatchEvent(new Event('blur'));
   if(reason==='visibility') {
    Object.defineProperty(document,'hidden',{configurable:true,value:true});document.dispatchEvent(new Event('visibilitychange'));
   }
   await new Promise(resolve=>setTimeout(resolve,1000));
   if(reason==='visibility') {
    delete (document as any).hidden;document.dispatchEvent(new Event('visibilitychange'));
   }
   window.dispatchEvent(new Event('focus'));
   if(reason==='visibility') {
    // Native focus may also arrive some frames after visibility.
    await new Promise(resolve=>setTimeout(resolve,50));
    window.dispatchEvent(new Event('focus'));
   }
  },reason);
  const sample=await page.evaluate(()=>(window as any).foregroundMeasurement);report.push({reason,...sample});
  expect(sample.refills,reason).toBe(refill?1:0);expect(sample.settled,reason).toBe(true);expect(sample.frames,reason).toBeGreaterThan(60);
  expect(sample.missing).toBe(0);expect(sample.maxHold).toBeLessThan(100);expect(sample.maxJump).toBeLessThan(.7);
  if(interrupted)expect(sample.maxFrame,reason).toBeGreaterThan(700);else expect(sample.maxFrame,reason).toBeLessThan(200);
  await expect(page.getByTestId('clock-state')).toHaveText('Running');
 }
 await page.getByRole('button',{name:'Pause',exact:false}).first().click();
 await expect(canvas).toHaveAttribute('data-train-motion','discrete');
 await testInfo.attach('foreground-return.json',{body:JSON.stringify(report,null,2),contentType:'application/json'});
});

test('tunnel and bridge viewport redraws settle promptly while paused and running @performance',async({page},testInfo)=>{
 test.setTimeout(180_000);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page),save=process.env.FREETRAIN_VIEWPORT_REGRESSION_WORLD
  ?JSON.parse(readFileSync(process.env.FREETRAIN_VIEWPORT_REGRESSION_WORLD,'utf8')):tunnelMovingFleetSave();
 save.paused=true;
 const upload=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(upload.ok(),await upload.text()).toBe(true);
 const cdp=await page.context().newCDPSession(page),report=[];
 await cdp.send('Profiler.enable');await cdp.send('Profiler.start');
 const initialStart=Date.now();
 await page.goto('/');await expect(page.locator('.command-bar')).toBeVisible({timeout:60_000});await ready(page);
 const initialMs=Date.now()-initialStart;
 const initialProfile=await cdp.send('Profiler.stop');
 writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/tunnel-viewport-initial.cpuprofile`,JSON.stringify(initialProfile.profile));
 const canvas=page.locator('.world-canvas');
 await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:30_000});
 const tunnel=save.mixed.voxels.find((v:any)=>v.traffic?.rail?.definition.contributionId==='{3E66FC7A-2B58-4182-8A8E-2D5A01BE78E5}');
 const target=tunnel?.position??save.mixed.fleet.trains[0].cars[0].state.location;
 const box=(await canvas.boundingBox())!;await page.mouse.move(box.x+box.width/2,box.y+box.height/2);await page.mouse.down({button:'middle'});
 await canvas.evaluate((c,{target,v})=>{
  const [cx,cy]=c.dataset.camera!.split(',').map(Number),zoom=Number(c.dataset.zoom),b=c.getBoundingClientRect(),center=Math.floor((v-1)/2);
  const x=16*(target.x+target.y-center)+16,y=8*(-target.x+target.y+center)-16*target.z+8;
  c.dispatchEvent(new PointerEvent('pointermove',{bubbles:true,pointerId:1,button:1,buttons:4,clientX:b.x+b.width/2+(cx-x)*zoom,clientY:b.y+b.height/2+(cy-y)*zoom}));
 },{target,v:save.map.height});await page.mouse.up({button:'middle'});
 await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:30_000});
 for(const running of [false,true]) {
  if(running)await setGameSpeed(page,0.125); // a speed also resumes the clock
  await cdp.send('Profiler.start');
  try {
   for(const zoom of [.5,1,.5]) {
    const began=Date.now();await canvas.focus();const current=Number(await canvas.getAttribute('data-zoom'));
    for(let n=0;n<Math.round(Math.abs(zoom-current)/.25);n++)await page.keyboard.press(zoom>current?'+':'-');
    await expect(canvas).toHaveAttribute('data-zoom',zoom.toFixed(3));
    await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:30_000});
    const redrawMs=Date.now()-began;
    await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:30_000});
    const sample={running,zoom,redrawMs,refinementMs:Date.now()-began};report.push(sample);console.log('viewport redraw',sample);
   }
   const panStart=Date.now(),camera=await canvas.getAttribute('data-camera');
   await canvas.evaluate((el,direction)=>el.dispatchEvent(new WheelEvent('wheel',{bubbles:true,cancelable:true,deltaX:el.clientWidth*.8*direction,deltaY:0})),running?-1:1);
   await expect(canvas).not.toHaveAttribute('data-camera',camera!);
   await expect(canvas).toHaveAttribute('data-presentation','ready',{timeout:30_000});
   const panMs=Date.now()-panStart;
   await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:30_000});
   report.push({running,zoom:.5,redrawMs:panMs,refinementMs:Date.now()-panStart,pan:true});
   const timing=await canvas.evaluate(el=>new Promise<{p95Frame:number;p95Paint:number}>(resolve=>{
    const frames:number[]=[],paint:number[]=[],start=performance.now();let last=start;
    const observer=new MutationObserver(()=>paint.push(Number(el.dataset.paintMs)));observer.observe(el,{attributes:true,attributeFilter:['data-paint-ms']});
    const frame=(now:number)=>{frames.push(now-last);last=now;
     if(now-start<2000)requestAnimationFrame(frame);
     else {observer.disconnect();const p95=(v:number[])=>v.sort((a,b)=>a-b)[Math.floor(v.length*.95)]??0;resolve({p95Frame:p95(frames),p95Paint:p95(paint)});}
    };requestAnimationFrame(frame);
   }));
   console.log('tunnel viewport frames',{running,...timing});
   expect(timing.p95Frame).toBeLessThan(70);expect(timing.p95Paint).toBeLessThan(40);
  }finally {
   const {profile}=await cdp.send('Profiler.stop');
   writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/tunnel-viewport-${running?'running':'paused'}.cpuprofile`,JSON.stringify(profile));
  }
  if(running)await page.getByRole('button',{name:'Pause',exact:false}).first().click();
 }
 console.log('tunnel viewport',{initialMs,redraws:report});
 await testInfo.attach('tunnel-viewport.json',{body:JSON.stringify({initialMs,redraws:report},null,2),contentType:'application/json'});
 for(const sample of report)expect(sample.redrawMs).toBeLessThan(3000);
});

test('many moving trains remain responsive with smooth Normal and discrete Fast @performance',async({page},testInfo)=>{
 test.setTimeout(120_000);
 const trains=Number(process.env.FREETRAIN_TRAIN_RUNTIME_COUNT??4),cpuRate=Number(process.env.FREETRAIN_TRAIN_RUNTIME_CPU_RATE??4);
 await page.setViewportSize({width:1920,height:1080});
 const before=await canonicalState(page),save=wideMovingFleetSave(trains);
 const upload=await page.request.post('/api/saves/upload?expectedWorldEpoch='+before.worldEpoch,{data:JSON.stringify(save)});
 expect(upload.ok(),await upload.text()).toBe(true);
 await page.goto('/');await ready(page);
 const canvas=page.locator('.world-canvas'),speed=page.locator('.command-bar .game-speed');
 await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:15_000});
 await canvas.focus();for(let n=0;n<4;n++)await page.keyboard.press('-');
 await expect(canvas).toHaveAttribute('data-zoom','0.500');
 await expect(canvas).toHaveAttribute('data-refinement','ready',{timeout:15_000});
 const cdp=await page.context().newCDPSession(page),report=[];
 // Repeatable CPU pressure exposes work that exceeds a frame on slower devices.
 await cdp.send('Emulation.setCPUThrottlingRate',{rate:cpuRate});
 try {
  for(const rate of ['1','2']) {
   // A speed also resumes the clock; each pass pauses again at its end.
   await setGameSpeed(page,Number(rate));await expect(speed).toBeEnabled();
   const cars=rate==='1'?trains*3:0;
   await expect(canvas).toHaveAttribute('data-moving-cars',String(cars));
   await expect(canvas).toHaveAttribute('data-train-motion',cars?'smooth':'discrete');
   await cdp.send('Profiler.enable');await cdp.send('Profiler.start');
   const sample=await canvas.evaluate((el,cars)=>new Promise<{frames:number;p95Frame:number;p95Paint:number;maxOperations:number;maxHold:number;missing:number;poses:number}>(resolve=>{
    const intervals:number[]=[],paints:number[]=[],operations:number[]=[],poses=new Set<string>();
    const start=performance.now();let last=start,lastMoved=start,lastPose='',maxHold=0,missing=0;
    const frame=(now:number)=>{
     const c=el as HTMLCanvasElement,pose=c.dataset.trainMotionPose??'';
     if(now-start>1000) {
      intervals.push(now-last);paints.push(Number(c.dataset.paintMs));operations.push(Number(c.dataset.motionOperations));
      if(Number(c.dataset.movingCars)!==cars||Boolean(pose)!==Boolean(cars))missing++;
      if(cars){
       if(pose!==lastPose){lastMoved=now;lastPose=pose;}else maxHold=Math.max(maxHold,now-lastMoved);
       poses.add(pose);
      }
     }else {lastMoved=now;lastPose=pose;}
     last=now;
     if(now-start<7000)requestAnimationFrame(frame);
     else {const p95=(a:number[])=>a.sort((x,y)=>x-y)[Math.floor(a.length*.95)];resolve({frames:intervals.length,p95Frame:p95(intervals),p95Paint:p95(paints),maxOperations:Math.max(...operations),maxHold,missing,poses:poses.size});}
    };requestAnimationFrame(frame);
   }),cars);
   const {profile}=await cdp.send('Profiler.stop');
   const nodes=new Map(profile.nodes.map(node=>[node.id,node.callFrame.functionName])),counts=new Map<string,number>();
   for(const id of profile.samples??[]){const name=nodes.get(id)??'?';counts.set(name,(counts.get(name)??0)+1);}
   const hot=[...counts].sort((a,b)=>b[1]-a[1]).slice(0,25);
   report.push({trains,cpuRate,rate,sample,hot});
   writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/train-runtime-${rate}.cpuprofile`,JSON.stringify(profile));
   writeFileSync(`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/train-runtime.json`,JSON.stringify(report,null,2));
   expect(sample.frames).toBeGreaterThan(cpuRate===1?300:150);
   expect(sample.p95Frame).toBeLessThan(cpuRate===1?34:70);
   expect(sample.p95Paint).toBeLessThan(cpuRate===1?17:40);
   expect(sample.missing).toBe(0);expect(sample.maxHold).toBeLessThan(75);
   await page.getByRole('button',{name:'Pause',exact:false}).first().click();
  }
 }finally {await cdp.send('Emulation.setCPUThrottlingRate',{rate:1});}
 await testInfo.attach('train-runtime.json',{body:JSON.stringify(report,null,2),contentType:'application/json'});
});
