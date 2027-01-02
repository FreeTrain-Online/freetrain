import {readFileSync} from 'node:fs';
import {test,expect,type Locator,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,dismissSaveError,openMenu,openPanel,ready,saveCard,saveInNewSlot} from './browser-helpers.ts';
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const dialog=(p:Page)=>p.locator('dialog.decision-dialog');
const open=async(p:Page,tap=false)=>{await openMenu(p,'file',tap);const item=p.locator('#game-menu button[data-menu-source~="port:world-info"]');await (tap?item.tap():item.click());await expect(dialog(p)).toBeVisible();};
// The value beside a label of the facts below the texts.
const fact=(p:Page,label:string)=>dialog(p).getByTestId('world-facts').locator('div').filter({has:p.getByText(label,{exact:true})}).locator('dd');
const info=async(p:Page)=>{const {name,author,description}=(await state(p)).terrain!;return {name,author,description};};

test('the world name, author and description belong to the save and only the Owner changes them',async({page,browser,baseURL,sessions},testInfo)=>{
 test.setTimeout(120000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const observerContext=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:780},isMobile:true,hasTouch:true});
 const operatorContext=await browser.newContext({baseURL});
 const peer=await observerContext.newPage(),operator=await operatorContext.newPage();
 for(const p of [peer,operator])p.on('pageerror',e=>errors.push(String(e)));
 const original=await(await page.request.get('/api/saves/download')).body();
 try{
  for(const [p,secret] of [[page,'owner-test'],[peer,'observer-test'],[operator,'operator-test']] as const)
   expect((await p.request.post('/api/access',{data:{secret}})).ok()).toBe(true);
  const operatorSession=await sessions.observe(operator,'operator');
  await page.goto('/');await ready(page);await peer.goto('/');await ready(peer,'ja');await operator.goto('/');await ready(operator);await operatorSession.ready();

  // A new world: the default name of the language, and the login name as the author.
  await openPanel(page,'newWorld');
  await expect(page.getByLabel(en.worldName,{exact:true})).toHaveAttribute('placeholder','Nameless');
  await expect(page.getByLabel(en.worldAuthor,{exact:true})).toHaveValue('mayor');
  await page.getByRole('button',{name:en.previewWorld,exact:true}).click();
  await page.getByRole('button',{name:en.createWorld,exact:true}).click();
  await dialog(page).getByRole('button',{name:en.createWorld,exact:true}).click();
  await expect.poll(()=>info(page)).toEqual({name:'Nameless',author:'mayor',description:undefined});
  await ready(page);await ready(peer,'ja');await closePanel(page);

  // The Owner edits all three. Tab stays in the dialog and passes through the description.
  await open(page);
  const name=dialog(page).getByLabel(en.worldName,{exact:true}),author=dialog(page).getByLabel(en.worldAuthor,{exact:true}),description=dialog(page).getByLabel(en.worldDescription,{exact:true});
  await expect(name).toHaveValue('Nameless');await expect(author).toHaveValue('mayor');await expect(description).toHaveValue('');
  await name.focus();await page.keyboard.press('Tab');await expect(author).toBeFocused();await page.keyboard.press('Tab');await expect(description).toBeFocused();
  await name.fill('堀竹鉄道');await author.fill('');await description.fill('A quiet valley.\nTwo stations.');
  await testInfo.attach('world-info-en.png',{body:await page.screenshot(),contentType:'image/png'});
  await dialog(page).getByRole('button',{name:en.worldInfoSave,exact:true}).click();await expect(dialog(page)).toHaveCount(0);
  const first={name:'堀竹鉄道',author:undefined,description:'A quiet valley.\nTwo stations.'};
  expect(await info(page)).toEqual(first);await expect.poll(()=>info(peer)).toEqual(first);

  // The Observer reads them, and sees a later change at once.
  await open(peer,true);const read=dialog(peer);
  await expect(read.getByTestId('world-info')).toContainText('堀竹鉄道');await expect(read).toContainText('Two stations.');
  await expect(read.getByTestId('world-facts')).toContainText('30 × 42 × 6');await expect(fact(peer,ja.saveCountTrains)).toHaveText('0');await expect(fact(peer,ja.worldObjects)).toHaveText('0 / 65,536');
  await expect(read).toContainText(ja.worldInfoOwnerOnly);await expect(read.getByRole('textbox')).toHaveCount(0);
  await open(page);await author.fill('Hoshino');await dialog(page).getByRole('button',{name:en.worldInfoSave,exact:true}).click();await expect(dialog(page)).toHaveCount(0);
  await expect(read.getByTestId('world-info')).toContainText('Hoshino');
  expect(await peer.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);
  await testInfo.attach('world-info-ja.png',{body:await peer.screenshot(),contentType:'image/png'});
  await read.getByRole('button',{name:ja.closeDialog,exact:true}).tap();await expect(read).toHaveCount(0);

  // A change made elsewhere while the dialog is open is refused first; the typed text stays.
  await open(page);await name.fill('Mine');
  const second=await browser.newContext({baseURL});
  try{
   const other=await second.newPage();expect((await other.request.post('/api/access',{data:{secret:''}})).ok()).toBe(true);
   await other.goto('/');await ready(other);await open(other);await dialog(other).getByLabel(en.worldName,{exact:true}).fill('Theirs');
   await dialog(other).getByRole('button',{name:en.worldInfoSave,exact:true}).click();await expect(dialog(other)).toHaveCount(0);
  }finally{await second.close();}
  await dialog(page).getByRole('button',{name:en.worldInfoSave,exact:true}).click();
  await expect(dialog(page).getByTestId('world-info-refused')).toHaveText(en.worldInfoRefused);await expect(name).toHaveValue('Mine');expect((await info(page)).name).toBe('Theirs');
  await dialog(page).getByRole('button',{name:en.worldInfoSave,exact:true}).click();await expect(dialog(page)).toHaveCount(0);
  expect(await info(page)).toEqual({name:'Mine',author:'Hoshino',description:first.description});

  // A direct command from an Operator is refused.
  const current=await state(page),expected=await info(page);
  const denied=await operatorSession.command({type:'command',requestId:'world-info-operator',expectedWorldEpoch:current.worldEpoch,
   payload:{kind:'configureWorldInfo',expected,info:{name:'Denied'}}});
  expect(denied.type==='rejected'&&denied.code).toBe('notAuthorized');

  // The list of saves: the automatic checkpoint first, selected when there is one, and no slots yet.
  await openPanel(page,'saves');
  const list=page.locator('.save-list > li > *'),details=page.getByTestId('save-details');
  const write=page.getByRole('button',{name:en.saveGame,exact:true}),load=page.getByRole('button',{name:en.loadGame,exact:true});
  await expect(list).toHaveCount(1);await expect(list.first()).toHaveAttribute('data-slot','checkpoint');await expect(list.first()).toContainText(en.checkpoint);
  await expect(saveCard(page,'checkpoint')).toHaveAttribute('aria-pressed','true');await expect(write).toBeDisabled();await expect(load).toBeEnabled();
  const height=()=>page.locator('.save-list').evaluate(l=>l.getBoundingClientRect().height),empty=await height();
  // Each new slot goes to the end and is selected; its details show what was saved.
  expect(await saveInNewSlot(page,en)).toBe('slot1');expect(await saveInNewSlot(page,en)).toBe('slot2');
  await expect(list).toHaveCount(3);await expect(list.last()).toHaveAttribute('data-slot','slot2');await expect(list.last()).toContainText('Mine');
  await expect(list.last().locator('img')).toHaveCount(1);await expect(write).toBeEnabled();await expect(load).toBeEnabled();
  // Beside the details the list is five cards high, however many there are.
  for(let n=3;n<=5;n++)expect(await saveInNewSlot(page,en)).toBe(`slot${n}`);
  await expect(list).toHaveCount(6);expect(await height()).toBe(empty);
  const spare=(cards:number)=>page.locator('.save-list').evaluate((l,n)=>{const all=[...l.children].map(c=>c.getBoundingClientRect());return l.clientHeight-8-(all[n-1].bottom-all[0].top);},cards);
  expect(await spare(5)).toBe(0);
  await expect(page.locator('.save-slots').getByTestId('scroll-bar')).toBeVisible();
  await testInfo.attach('saves-six.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  // Four on a phone, where the details are below it, and a selected save still brings its buttons into view.
  await page.setViewportSize({width:390,height:780});expect(await spare(4)).toBe(0);
  await saveCard(page,'slot2').click();await expect(load).toBeInViewport();
  await testInfo.attach('saves-phone.png',{body:await page.screenshot(),contentType:'image/png'});
  await page.setViewportSize({width:1280,height:900});
  for(const id of ['slot3','slot4','slot5'])expect((await page.request.post(`/api/saves/${id}/delete?expectedWorldEpoch=${(await state(page)).worldEpoch}`)).ok()).toBe(true);
  // Opened again, it starts from the checkpoint and not from the last selection.
  await expect(saveCard(page,'slot2')).toHaveAttribute('aria-pressed','true');await closePanel(page);await openPanel(page,'saves');
  await expect(saveCard(page,'checkpoint')).toHaveAttribute('aria-pressed','true');await expect(page.locator('.save-card[aria-pressed="true"]')).toHaveCount(1);
  await saveCard(page,'slot1').click();await expect(details.locator('h3')).toHaveText('Mine');await expect(details.locator('h3')).toHaveAttribute('title',`${en.saveSlot} 1 · Mine`);
  await expect(details.getByText(en.worldName,{exact:true})).toHaveCount(0);
  await write.click();await expect(page.getByTestId('save-feedback')).toHaveText('');await expect(write).toBeEnabled();await expect(list).toHaveCount(3);
  // Export downloads the selected save, not the running game.
  const exported=page.getByRole('button',{name:en.downloadSave,exact:true});
  for(const id of ['slot1','checkpoint']){
   await saveCard(page,id).click();
   const [file,response]=await Promise.all([page.waitForEvent('download'),page.waitForResponse(r=>r.url().endsWith(`/api/saves/${id}/download`)),exported.click()]);
   expect(response.ok()).toBe(true);expect(file.suggestedFilename()).toBe(`freetrain-online-${id}.json`);
   expect(JSON.parse(readFileSync(await file.path(),'utf8')).saveVersion).toBeGreaterThan(0);
  }
  // The checkpoint can be loaded but not saved over.
  await saveCard(page,'checkpoint').click();await expect(write).toBeDisabled();await expect(load).toBeEnabled();await saveCard(page,'slot1').click();
  for(const value of ['Mine','Hoshino',en.worldDescription,'A quiet valley.'])await expect(details).toContainText(value);
  await testInfo.attach('world-info-slot.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  // Delete asks first, takes only the named slot and leaves nothing selected; the checkpoint has no Delete.
  const remove=page.getByRole('button',{name:en.deleteSlot,exact:true}),running=await info(page);
  await saveCard(page,'checkpoint').click();await expect(remove).toBeDisabled();await saveCard(page,'slot1').click();
  await remove.click();await expect(dialog(page)).toContainText(`${en.saveSlot} 1 · Mine`);
  await testInfo.attach('save-delete.png',{body:await page.screenshot(),contentType:'image/png'});
  await page.keyboard.press('Escape');await expect(dialog(page)).toHaveCount(0);await expect(list).toHaveCount(3);await expect(remove).toBeFocused();
  await remove.click();await dialog(page).getByRole('button',{name:en.deleteSlot,exact:true}).click();
  await expect(list).toHaveCount(2);await expect(saveCard(page,'slot1')).toHaveCount(0);
  await expect(saveCard(page,'slot2')).toBeFocused();await expect(details).toContainText(en.selectSave);
  for(const button of [write,load,remove,exported])await expect(button).toBeDisabled();
  expect(await info(page)).toEqual(running);
  // One that was deleted elsewhere leaves the list when it is used.
  await saveCard(page,'slot2').click();
  expect((await page.request.post(`/api/saves/slot2/delete?expectedWorldEpoch=${(await state(page)).worldEpoch}`)).ok()).toBe(true);
  await remove.click();await dialog(page).getByRole('button',{name:en.deleteSlot,exact:true}).click();
  await testInfo.attach('save-error.png',{body:await page.screenshot(),contentType:'image/png'});await dismissSaveError(page,en.missingSave);await expect(list).toHaveCount(1);
  // Long names are cut with an ellipsis, so every card has the same size; the tooltip has the whole name.
  const names=['Short','A very long world name that goes on well past the edge of its card','とても長い名前の世界'.repeat(8),'W'.repeat(100)];
  const preview={width:30,height:42,levels:6,cash:null,absoluteMinute:null,trains:null,stations:null,thumbnail:null};
  await page.route('**/api/saves',route=>route.fulfill({json:names.map((name,n)=>({id:n?`slot${n}`:'checkpoint',exists:true,updatedAt:'2027-01-01T00:00:00Z',preview:{...preview,name}}))}));
  for(const viewport of [{width:390,height:780},{width:1280,height:900}]){
   await page.setViewportSize(viewport);await closePanel(page);await openPanel(page,'saves');await expect(list).toHaveCount(4);
   const cards=await list.evaluateAll(all=>all.map(c=>({height:c.getBoundingClientRect().height,cut:(e=>e.scrollWidth>e.clientWidth)(c.querySelector('strong')!)})));
   expect(cards).toEqual([false,true,true,true].map(cut=>({height:66,cut})));
   await expect(page.locator('.save-slots').getByTestId('scroll-bar')).toHaveCount(0);
   // The heading of the details is the name, cut in the same way instead of widening the panel.
   const heading=details.locator('h3');
   for(const [n,name] of names.entries()){
    await saveCard(page,n?`slot${n}`:'checkpoint').click();await expect(heading).toHaveText(name);
    expect(await heading.evaluate(e=>({cut:e.scrollWidth>e.clientWidth,lines:Math.round(e.clientHeight/parseFloat(getComputedStyle(e).lineHeight)),inside:e.getBoundingClientRect().right<=e.closest('.save-browser')!.getBoundingClientRect().right+1}))).toEqual({cut:n>0,lines:1,inside:true});
   }
   await testInfo.attach(`saves-heading-${viewport.width}.png`,{body:await page.screenshot(),contentType:'image/png'});
  }
  await saveCard(page,'slot2').click();await expect(details).toContainText(names[2]);await expect(saveCard(page,'slot2')).toHaveAttribute('title',`${en.saveSlot} 2 · ${names[2]}`);
  // An author or a description that is not set shows a dash.
  for(const label of [en.worldAuthor,en.worldDescription])await expect(details.locator('dl > div').filter({has:page.getByText(label,{exact:true})}).locator('dd')).toHaveText('—');
  await testInfo.attach('saves-long.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  await page.unroute('**/api/saves');
  // With every detail and a description that scrolls, both columns end on the same line.
  const full={...preview,name:'Short',author:'Hoshino',description:'A quiet valley.\n'.repeat(20),cash:1000,absoluteMinute:0,trains:5,stations:6};
  await page.route('**/api/saves',route=>route.fulfill({json:[{id:'checkpoint',exists:true,updatedAt:'2027-01-01T00:00:00Z',preview:full}]}));
  await closePanel(page);await openPanel(page,'saves');await expect(details.getByTestId('scroll-bar')).toBeVisible();
  const bottom=(l:Locator)=>l.evaluate(e=>e.getBoundingClientRect().bottom);
  expect(Math.abs(await bottom(page.locator('.save-new'))-await bottom(load))).toBeLessThan(1);
  await testInfo.attach('saves-full.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  await page.unroute('**/api/saves');
  // Without a checkpoint a placeholder that cannot be selected keeps its place.
  await page.route('**/api/saves',route=>route.fulfill({json:[{id:'checkpoint',exists:false}]}));
  await closePanel(page);await openPanel(page,'saves');
  await expect(list).toHaveCount(1);await expect(list.first()).toContainText(en.noCheckpoint);await expect(saveCard(page,'checkpoint')).toHaveCount(0);await expect(details).toContainText(en.selectSave);await expect(load).toBeDisabled();
  await testInfo.attach('saves-empty.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
  await page.unroute('**/api/saves');
  await page.reload();await ready(page);expect((await info(page)).name).toBe('Mine');

  // What stands in a world with a railway.
  const {worldEpoch}=await state(page);
  expect((await page.request.post(`/api/saves/upload?expectedWorldEpoch=${worldEpoch}`,{data:readFileSync('../protocol/saves/stations-v16.json')})).ok()).toBe(true);
  await expect.poll(async()=>(await state(page)).worldEpoch).not.toBe(worldEpoch);await ready(page);await ready(peer,'ja');
  await open(page);await open(peer,true);
  for(const [key,value] of [['saveDimensions','64 × 24 × 8'],['saveCountTrains','0'],['saveCountStations','1'],['saveCountPlatforms','2'],['saveCountTrack','13']] as const)
   for(const [p,t] of [[page,en],[peer,ja]] as const)await expect(fact(p,t[key])).toHaveText(value);
  await expect(dialog(page).getByText(en.saveCountRoads,{exact:true})).toHaveCount(0);
  await testInfo.attach('world-facts-en.png',{body:await page.screenshot(),contentType:'image/png'});
  await testInfo.attach('world-facts-ja.png',{body:await peer.screenshot(),contentType:'image/png'});
  expect(errors).toEqual([]);
 }finally{
  const {worldEpoch}=await state(page);await page.request.post(`/api/saves/upload?expectedWorldEpoch=${worldEpoch}`,{data:original});
  await observerContext.close();await operatorContext.close();
 }
});
