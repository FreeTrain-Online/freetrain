import {readFileSync} from 'node:fs';
import {restartWorldServer} from './session.ts';
import {assertExact} from './assertions.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,openPanel,ready,savedMixed} from './browser-helpers.ts';
const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const fields=['landPriceScale','maximumPricePower','strengthDiffusion','replacementFactor','populationScale','populationPower','alpha',
 'updateFrequencyHours','landValuePower','diffusion','bareConductivity'] as const;
const values=(s:Record<string,number>)=>Object.fromEntries(fields.map(f=>[f,s[f]]));
const input=(p:Page,f:string)=>p.locator(`[data-testid="development-settings"] input[data-field="${f}"]`);

test('P7-28 owner applies development settings by Return; JA narrow observer, conflicts, refusals, presets and restart keep the world exact',async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(120000);const [en,ja]=texts;
 const seed=JSON.parse(readFileSync('tests/fixtures/city-heat-v16.json','utf8'));
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 peer.on('pageerror',e=>errors.push(String(e)));
 const owner=await sessions.observe(page,'owner');
 try{
  await page.goto('/');await ready(page);
  let s=await state(page);
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+s.worldEpoch,{data:Buffer.from(JSON.stringify(seed))})).ok()).toBe(true);
  await ready(page);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');
  const original=await savedMixed(page),timer=original.city!.heatCallback;
  await openPanel(page,'development');
  const panel=page.getByTestId('development-settings');
  // Exact stored values, including the widened Single default 0.3f.
  await expect(input(page,'bareConductivity')).toHaveValue('0.8');
  await expect(input(page,'landValuePower')).toHaveValue('0.30000001192092896');
  await expect(page.getByTestId('development-timer')).toContainText('10');
  // DevelopConfigure's layout: land value and the note left, the other groups right; the tip is a tooltip.
  const box=async(p:Page,selector:string)=>(await p.locator(`[data-testid="development-settings"] ${selector}`).boundingBox())!;
  const land=await box(page,'[data-group="landValue"]'),development=await box(page,'[data-group="development"]');
  const price=await box(page,'[data-group="price"]'),note=await box(page,'[data-testid="development-note"]');
  expect(development.x).toBeGreaterThanOrEqual(land.x+land.width);expect(development.y).toBe(land.y);
  expect(price.x).toBe(development.x);expect(price.y).toBeGreaterThanOrEqual(development.y+development.height);
  expect(note.y).toBeGreaterThanOrEqual(land.y+land.height);expect(note.x+note.width).toBeLessThanOrEqual(development.x);
  await expect(panel.getByTitle(en.developmentTipBareConductivity,{exact:true})).toContainText(en.developmentEffectBareConductivity);
  const apply=panel.getByRole('button',{name:en.developmentApply,exact:true});
  await expect(apply).toBeDisabled();
  // Static field errors stay local and keep Apply disabled.
  await input(page,'updateFrequencyHours').fill('0');
  await expect(page.getByTestId('development-updateFrequencyHours-error')).toHaveText(en.developmentReasonCadence);
  await expect(input(page,'updateFrequencyHours')).toHaveAttribute('aria-invalid','true');
  await expect(apply).toBeDisabled();
  // A server context refusal names its reason and changes nothing.
  await input(page,'updateFrequencyHours').fill('10');
  await input(page,'populationPower').fill('0');await input(page,'populationScale').fill('-100');
  await apply.click();
  await expect(page.getByTestId('development-rejected')).toHaveAttribute('data-reason','negative-Next-bound');
  await expect(page.getByTestId('development-rejected')).toContainText(en.developmentReasonNegativeNextBound);
  await assertExact((await savedMixed(page)).city!.settings,original.city!.settings,'refused settings leave the save unchanged');
  // Return in a field applies the whole draft atomically.
  await panel.getByRole('button',{name:en.developmentCancel,exact:true}).click();
  await expect(input(page,'populationScale')).toHaveValue('0.1');
  await input(page,'landPriceScale').fill('1.5');await input(page,'updateFrequencyHours').fill('4');
  await input(page,'updateFrequencyHours').press('Enter');
  await expect(page.getByTestId('development-status')).toHaveText(en.developmentApplied);
  await expect(apply).toBeDisabled();
  let saved=await savedMixed(page);
  await assertExact(values(saved.city!.settings),{...values(original.city!.settings),landPriceScale:1.5,updateFrequencyHours:4},'applied settings');
  // Cadence scales later deposits only: the captured diffusion timer is unchanged.
  await assertExact(saved.city!.heatCallback,timer,'diffusion timer keeps its captured interval');
  await expect(page.getByTestId('development-timer')).toContainText('10');
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/development-settings-en.png`});

  // The JA observer sees the live values read-only on a narrow phone layout.
  await openPanel(peer,'development','ja');
  const peerPanel=peer.getByTestId('development-settings');
  await expect(peer.getByTestId('development-owner-only')).toHaveText(ja.developmentOwnerOnly);
  await expect(input(peer,'landPriceScale')).toHaveValue('1.5');
  await expect(input(peer,'landPriceScale')).toBeDisabled();
  await expect(peerPanel.getByRole('button',{name:ja.developmentApply,exact:true})).toBeDisabled();
  await expect(peerPanel.getByText(ja.developmentFieldUpdateFrequencyHours)).toBeVisible();
  await input(peer,'replacementFactor').scrollIntoViewIfNeeded();
  await expect(input(peer,'replacementFactor')).toBeInViewport();
  const width=await peerPanel.evaluate(e=>({scroll:e.scrollWidth,client:e.clientWidth}));
  expect(width.scroll).toBeLessThanOrEqual(width.client);
  // One column on a phone. The tooltip text is only for screen readers there.
  expect((await box(peer,'[data-group="price"]')).x).toBe((await box(peer,'[data-group="landValue"]')).x);
  const tip=(await peerPanel.getByText(ja.developmentTipReplacementFactor,{exact:true}).boundingBox())!;
  expect(tip.height).toBeLessThanOrEqual(1);
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/development-settings-ja-observer.png`});

  // A draft based on values another Owner command replaced is a conflict.
  await input(page,'replacementFactor').fill('3');
  await expect(apply).toBeEnabled();
  const current=values(saved.city!.settings);s=await state(page);
  const other=await owner.command({type:'command',requestId:'other-owner-settings',expectedWorldEpoch:s.worldEpoch,
   payload:{kind:'configureCitySettings',expected:current,settings:{...current,strengthDiffusion:0.5}}});
  expect(other.type).toBe('accepted');
  await expect(page.getByTestId('development-stale')).toHaveText(en.developmentStale);
  await expect(apply).toBeDisabled();
  await expect(input(peer,'strengthDiffusion')).toHaveValue('0.5');
  await panel.getByRole('button',{name:en.developmentCancel,exact:true}).click();
  await expect(input(page,'replacementFactor')).toHaveValue('2.5');
  await expect(input(page,'strengthDiffusion')).toHaveValue('0.5');

  // Save/Load settings are a browser-local preset; Load fills fields only.
  await panel.getByRole('button',{name:en.developmentSavePreset,exact:true}).click();
  await expect(page.getByTestId('development-status')).toHaveText(en.developmentPresetSaved);
  await input(page,'strengthDiffusion').fill('0.9');
  await panel.getByRole('button',{name:en.developmentLoadPreset,exact:true}).click();
  await expect(page.getByTestId('development-status')).toHaveText(en.developmentPresetLoaded);
  await expect(input(page,'strengthDiffusion')).toHaveValue('0.5');
  await expect(apply).toBeDisabled(); // loaded values equal the world's
  saved=await savedMixed(page);
  await assertExact(saved.city!.settings.strengthDiffusion,0.5,'preset load changes nothing until Apply');

  // Not ExAV: the growth switch applies like the values and is shown to everyone.
  const growth=input(page,'growthEnabled');
  await expect(growth).toBeChecked();
  await expect(page.getByTestId('development-growth-paused')).toHaveCount(0);
  await growth.uncheck();
  await expect(apply).toBeEnabled();
  await apply.click();
  await expect(page.getByTestId('development-status')).toHaveText(en.developmentApplied);
  await expect(page.getByTestId('development-growth-paused')).toHaveText(en.developmentGrowthPaused);
  await page.getByTestId('development-growth-paused').scrollIntoViewIfNeeded();
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/development-settings-growth-paused-en.png`});
  saved=await savedMixed(page);
  await assertExact(saved.city!.settings.growthEnabled,false,'growth switch saved with the world');
  await assertExact(saved.city!.settings.strengthDiffusion,0.5,'growth switch leaves the values unchanged');
  await expect(input(peer,'growthEnabled')).not.toBeChecked();
  await expect(input(peer,'growthEnabled')).toBeDisabled();
  await expect(peer.getByTestId('development-growth-paused')).toHaveText(ja.developmentGrowthPaused);

  // Not ExAV: the city road switch sits below the growth switch. This save predates it, so it starts off.
  const roads=input(page,'cityRoads');
  await expect(panel.locator('[data-group="growth"] input')).toHaveCount(3);
  await expect(roads).not.toBeChecked();
  await roads.check();await apply.click();
  await expect(page.getByTestId('development-status')).toHaveText(en.developmentApplied);
  await expect(input(peer,'cityRoads')).toBeChecked();
  await expect(input(peer,'cityRoads')).toBeDisabled();
  await roads.scrollIntoViewIfNeeded();
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/development-settings-city-roads-en.png`});
  saved=await savedMixed(page);
  await assertExact(saved.city!.settings.cityRoads,true,'city road switch saved with the world');
  await assertExact(saved.city!.settings.growthEnabled,false,'city road switch leaves the growth switch unchanged');
  await assertExact(saved.city!.settings.balancedGrowth,undefined,'city road switch leaves the building choice unchanged');
  const balanced=input(page,'balancedGrowth');
  await expect(balanced).not.toBeChecked();
  await balanced.check();await apply.click();
  await expect(page.getByTestId('development-status')).toHaveText(en.developmentApplied);
  await expect(input(peer,'balancedGrowth')).toBeChecked();
  saved=await savedMixed(page);
  await assertExact(saved.city!.settings.balancedGrowth,true,'building choice switch saved with the world');

  // Restart: the per-world values return exactly from the saved world.
  const bytes=await(await page.request.get('/api/saves/download')).body();
  await restartWorldServer(worldServer);
  for(const p of [page,peer])expect((await p.request.post('/api/access',{data:{secret:p===page?'':'observer-test'}})).ok()).toBe(true);
  await page.reload();await peer.reload();await ready(page);await ready(peer,'ja');
  await assertExact(await(await page.request.get('/api/saves/download')).body(),bytes,'restart keeps the saved world bytes');
  await openPanel(page,'development');
  await expect(input(page,'landPriceScale')).toHaveValue('1.5');
  await expect(input(page,'updateFrequencyHours')).toHaveValue('4');
  await expect(input(page,'strengthDiffusion')).toHaveValue('0.5');
  await expect(input(page,'growthEnabled')).not.toBeChecked();
  await expect(input(page,'cityRoads')).toBeChecked();
  await expect(input(page,'balancedGrowth')).toBeChecked();
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
