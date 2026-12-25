import {readFileSync} from 'node:fs';
import {restartWorldServer} from './session.ts';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,openPanel,ready} from './browser-helpers.ts';
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const standard='{9B087AEA-6E9C-48cd-A1F3-1B774500752E}';
const settings=(p:Page)=>p.getByTestId('default-bell-settings');
const bells=(p:Page)=>settings(p).getByRole('combobox');
const saved=async(p:Page)=>(await state(p)).mixed!.defaultBell?.contributionId;

test('the default departure bell belongs to the world and only the Owner sets it',async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(120000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const observerContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const operatorContext=await browser.newContext({baseURL});
 const peer=await observerContext.newPage(),operator=await operatorContext.newPage();
 for(const p of [peer,operator])p.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,readFileSync('../protocol/saves/mixed-v16.json'),'railway world');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  expect((await operator.request.post('/api/access',{data:{secret:'operator-test'}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator');
  await peer.goto('/');await ready(peer,'ja');await operator.goto('/');await ready(operator);await operatorSession.ready();
  await openPanel(page,'sound');await openPanel(peer,'sound','ja');await openPanel(operator,'sound');

  // The standard bell until the Owner chooses another; the others only see it.
  await expect(bells(page)).toHaveAccessibleName(en.defaultBell);await expect(bells(page)).toHaveValue(standard);await expect(bells(page)).toBeEnabled();
  for(const [p,t] of [[peer,ja],[operator,en]] as const){
   await expect(bells(p)).toHaveValue(standard);await expect(bells(p)).toBeDisabled();
   await expect(settings(p).getByTestId('default-bell-owner-only')).toHaveText(t.defaultBellOwnerOnly);
   await expect(settings(p).getByRole('button',{name:t.previewBell,exact:true})).toBeEnabled();
  }

  // Trusted type-ahead, not selectOption: a real change event runs effects between the bind:value listener and
  // onchange, which once let the stale prop undo every pick after the first. Repeating one letter cycles the
  // options that start with it on every platform (arrow keys open the popup on macOS). Each pick is applied, and
  // the drop-down, disabled meanwhile, gets the focus back.
  const options=bells(page).locator('option');let id='';
  await bells(page).focus();
  for(const name of ['High trill','High tone','High trill']){
   await page.keyboard.press('h');
   id=await options.filter({hasText:new RegExp(`^${name}$`)}).getAttribute('value') as string;
   await expect.poll(()=>saved(page)).toBe(id);
   await expect(bells(page)).toBeEnabled();await expect(bells(page)).toHaveValue(id);await expect(bells(page)).toBeFocused();
   for(const p of [peer,operator])await expect(bells(p)).toHaveValue(id);
  }

  // A direct command from an Operator is refused.
  const current=await state(page),chosen=current.mixed!.defaultBell!;
  const denied=await operatorSession.command({type:'command',requestId:'default-bell-operator',expectedWorldEpoch:current.worldEpoch,
   payload:{kind:'configureDefaultBell',expected:chosen,bell:{...chosen,contributionId:standard,recipeId:standard}}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');
  await test.info().attach('default-bell-en.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  await test.info().attach('default-bell-ja.png',{body:await peer.locator('.primary-panel').screenshot(),contentType:'image/png'});
  expect(await peer.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);

  // It sticks: closing the panel, a reload and a server restart.
  await closePanel(page);await openPanel(page,'sound');await expect(bells(page)).toHaveValue(id);
  await page.reload();await ready(page);await openPanel(page,'sound');await expect(bells(page)).toHaveValue(id);
  await restartWorldServer(worldServer);
  expect((await page.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);
  await page.reload();await ready(page);await openPanel(page,'sound');await expect(bells(page)).toHaveValue(id);
  expect(errors).toEqual([]);
 }finally{await observerContext.close();await operatorContext.close();}
});
