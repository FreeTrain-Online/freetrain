import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {closePanel,openPanel,ready} from './browser-helpers.ts';

const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const canvas=(p:Page)=>p.locator('canvas.world-canvas');
const settled=async(p:Page)=>{await expect(canvas(p)).toHaveAttribute('data-presentation','ready');await expect(canvas(p)).toHaveAttribute('data-refinement','ready');};

function citySaveWithWeather(kind:'clear'|'rain'|'snow',month:number,hour:number){
 const save=JSON.parse(readFileSync('tests/fixtures/economy-v16.json','utf8'));
 const tick=BigInt(save.clock.absoluteMinute);
 // Keep the fixture's valid clock/queue intact; attach authoritative weather at an earlier minute.
 save.mixed.weather={kind,changedMinute:String(tick>360n?tick-360n:0n)};
 save.paused=true;
 void month;void hour;
 return Buffer.from(JSON.stringify(save));
}

test('STRETCH-WEATHER: programmatic rain/snow overlays, Display toggle, HUD indicator, and reduced-motion',
 async({page,browser,baseURL,sessions},testInfo)=>{
 test.setTimeout(180000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const reducedContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:1280,height:800},reducedMotion:'reduce'});
 const reducedPage=await reducedContext.newPage();reducedPage.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.setViewportSize({width:1280,height:800});
  await page.goto('/');await ready(page);

  // 1. Authoritative Rain over a real city (Spring Day + Night).
  await sessions.replaceSave(owner,citySaveWithWeather('rain',4,9),'STRETCH-WEATHER rain');
  await settled(page);
  await expect(canvas(page)).toHaveAttribute('data-weather','rain');
  await expect(canvas(page)).toHaveAttribute('data-weather-rendered','rain');
  await expect(canvas(page)).toHaveAttribute('data-weather-effects','changing');
  await expect(page.getByTestId('weather-status')).toHaveText(en.weatherRain);

  // Force Spring Day for a clear comparison with A-Train IV, wait for fade-in, capture screenshot.
  await openPanel(page,'view');
  const weatherSelect=page.getByLabel(en.weatherEffects,{exact:true});
  await expect(weatherSelect).toHaveValue('changing');
  await expect(weatherSelect.locator('option')).toHaveText([en.weatherEffectsChanging,en.weatherEffectsAlwaysSunny,en.weatherEffectsAlwaysRainy,en.weatherEffectsAlwaysSnowy]);
  await page.getByLabel(en.dayNight,{exact:true}).selectOption({label:en.dayNightAlwaysDay});
  await page.getByLabel(en.season,{exact:true}).selectOption({label:en.seasonSpring});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-terrain-variant','spring/day');
  await page.waitForTimeout(1400);
  await page.screenshot({path:testInfo.outputPath('weather-rain-day.png')});

  // Switch to Night while raining.
  await openPanel(page,'view');
  await page.getByLabel(en.dayNight,{exact:true}).selectOption({label:en.dayNightAlwaysNight});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-terrain-variant','spring/night');
  await page.waitForTimeout(300);
  await page.screenshot({path:testInfo.outputPath('weather-rain-night.png')});

  // 2. Display dropdown overrides visual effects locally while keeping HUD indicator (simulation stays active).
  await openPanel(page,'view');
  await page.getByLabel(en.weatherEffects,{exact:true}).selectOption({label:en.weatherEffectsAlwaysSunny});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-weather','rain');
  await expect(canvas(page)).toHaveAttribute('data-weather-rendered','clear');
  await expect(canvas(page)).toHaveAttribute('data-weather-effects','alwaysSunny');
  await expect(page.getByTestId('weather-status')).toHaveText(en.weatherRain);

  // Reload preserves weatherEffects locally.
  await page.reload();await ready(page);await settled(page);
  await expect(canvas(page)).toHaveAttribute('data-weather-effects','alwaysSunny');
  await expect(canvas(page)).toHaveAttribute('data-weather-rendered','clear');

  // Always snowy renders snow over a rainy world without changing authoritative HUD weather.
  await openPanel(page,'view');
  await page.getByLabel(en.weatherEffects,{exact:true}).selectOption({label:en.weatherEffectsAlwaysSnowy});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-weather','rain');
  await expect(canvas(page)).toHaveAttribute('data-weather-effects','alwaysSnowy');
  await expect(canvas(page)).toHaveAttribute('data-weather-rendered','snow');
  await expect(page.getByTestId('weather-status')).toHaveText(en.weatherRain);

  // Return to Changing weather.
  await openPanel(page,'view');
  await page.getByLabel(en.weatherEffects,{exact:true}).selectOption({label:en.weatherEffectsChanging});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-weather-effects','changing');
  await expect(canvas(page)).toHaveAttribute('data-weather-rendered','rain');

  // 3. Authoritative Snow (Winter Day + Winter Night).
  await sessions.replaceSave(owner,citySaveWithWeather('snow',1,12),'STRETCH-WEATHER snow');
  await settled(page);
  await expect(canvas(page)).toHaveAttribute('data-weather','snow');
  await expect(canvas(page)).toHaveAttribute('data-weather-rendered','snow');
  await expect(page.getByTestId('weather-status')).toHaveText(en.weatherSnow);

  await openPanel(page,'view');
  await page.getByLabel(en.dayNight,{exact:true}).selectOption({label:en.dayNightAlwaysDay});
  await page.getByLabel(en.season,{exact:true}).selectOption({label:en.seasonWinter});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-terrain-variant','winter/day');
  await page.waitForTimeout(1400);
  await page.screenshot({path:testInfo.outputPath('weather-snow-winter-day.png')});

  await openPanel(page,'view');
  await page.getByLabel(en.dayNight,{exact:true}).selectOption({label:en.dayNightAlwaysNight});
  await closePanel(page);
  await expect(canvas(page)).toHaveAttribute('data-terrain-variant','winter/night');
  await page.waitForTimeout(300);
  await page.screenshot({path:testInfo.outputPath('weather-snow-winter-night.png')});

  // 4. Reduced-motion + Japanese locale Observer: calm static snow frame, localized HUD label,
  // and Display weather override available to non-owner roles.
  expect((await reducedPage.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await reducedPage.goto('/');await ready(reducedPage,'ja');await settled(reducedPage);
  await expect(canvas(reducedPage)).toHaveAttribute('data-rendered-reduced-motion','true');
  await expect(canvas(reducedPage)).toHaveAttribute('data-weather-rendered','snow');
  await expect(reducedPage.getByTestId('weather-status')).toHaveText(ja.weatherSnow);
  await openPanel(reducedPage,'view','ja');
  await reducedPage.getByLabel(ja.weatherEffects,{exact:true}).selectOption({label:ja.weatherEffectsAlwaysRainy});
  await closePanel(reducedPage,'ja');
  await expect(canvas(reducedPage)).toHaveAttribute('data-weather-effects','alwaysRainy');
  await expect(canvas(reducedPage)).toHaveAttribute('data-weather-rendered','rain');
  await expect(reducedPage.getByTestId('weather-status')).toHaveText(ja.weatherSnow);

  expect(errors).toEqual([]);
 }finally{await reducedContext.close();}
});

for(const renderer of ['canvas2d','webgl2'] as const)test.describe(renderer,()=>{
 test.use({renderer});
 test('STRETCH-WEATHER: the daytime rain shade stays until the night artwork is on screen',async({page,sessions})=>{
  test.setTimeout(120000);
  // Keep the WebGL2 picture readable after the frame that painted it.
  await page.addInitScript(()=>{
   const original=HTMLCanvasElement.prototype.getContext as (this:HTMLCanvasElement,type:string,options?:object)=>RenderingContext|null;
   HTMLCanvasElement.prototype.getContext=function(this:HTMLCanvasElement,type:string,options?:object){
    return original.call(this,type,type==='webgl2'?{...options,preserveDrawingBuffer:true}:options);
   } as typeof HTMLCanvasElement.prototype.getContext;
  });
  const owner=await sessions.observe(page,'owner');
  await page.setViewportSize({width:1280,height:800});
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,citySaveWithWeather('rain',4,9),'STRETCH-WEATHER rain at nightfall');
  await settled(page);
  await expect(canvas(page)).toHaveAttribute('data-renderer',renderer);
  const choose=async(label:string,variant:string)=>{
   await page.getByLabel(en.dayNight,{exact:true}).selectOption({label});
   await expect(canvas(page)).toHaveAttribute('data-terrain-variant',variant);
   await settled(page);
  };
  await openPanel(page,'view');
  await page.getByLabel(en.season,{exact:true}).selectOption({label:en.seasonSpring});
  await choose(en.dayNightAlwaysDay,'spring/day');
  await page.waitForTimeout(1400);// The rain fades in over 1200 ms.
  // The mean brightness of the whole map, as composited, in every animation frame.
  await page.evaluate(()=>{
   const samples:number[]=[];Object.assign(globalThis,{weatherSamples:samples});
   const probe=document.createElement('canvas');probe.width=64;probe.height=40;
   const ctx=probe.getContext('2d',{willReadFrequently:true})!;
   const sample=()=>{
    for(const name of ['canvas.world-canvas-gl','canvas.world-canvas']){
     const layer=document.querySelector<HTMLCanvasElement>(name);
     if(layer?.width)ctx.drawImage(layer,0,0,64,40);
    }
    const {data}=ctx.getImageData(0,0,64,40);let sum=0;
    for(let i=0;i<data.length;i+=4)sum+=data[i]*.299+data[i+1]*.587+data[i+2]*.114;
    samples.push(sum/(64*40));requestAnimationFrame(sample);
   };
   requestAnimationFrame(sample);
  });
  const take=()=>page.evaluate(()=>(globalThis as unknown as {weatherSamples:number[]}).weatherSamples.splice(0));
  await page.waitForTimeout(300);
  const day=await take();
  await choose(en.dayNightAlwaysNight,'spring/night');await page.waitForTimeout(300);
  const nightfall=await take();
  await choose(en.dayNightAlwaysDay,'spring/day');await page.waitForTimeout(300);
  const daybreak=await take();
  const shaded=Math.max(...day),dark=nightfall.at(-1)!;
  expect(dark).toBeLessThan(shaded/2);
  // Streaks move, so allow a little noise. An unshaded day is some 40 levels brighter.
  expect(Math.max(...nightfall),'no bright flash before night').toBeLessThan(shaded+6);
  expect(Math.min(...daybreak),'no extra dark flash before day').toBeGreaterThan(dark-6);
  expect(daybreak.at(-1)!).toBeGreaterThan(shaded-6);
 });
});
