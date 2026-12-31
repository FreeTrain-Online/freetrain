import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,closePanel,openMenu,openPanel,ready} from './browser-helpers.ts';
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

  // The slot's details show what was saved.
  await openPanel(page,'saves');await page.getByRole('button',{name:en.saveGame,exact:true}).click();
  const details=page.getByTestId('save-details');
  for(const value of ['Mine','Hoshino','A quiet valley.'])await expect(details).toContainText(value);
  await testInfo.attach('world-info-slot.png',{body:await page.locator('.primary-panel').screenshot(),contentType:'image/png'});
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
