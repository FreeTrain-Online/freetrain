import { assertExact } from './assertions.ts';
import { test, expect } from './fixtures.ts';
import { openMenu } from './browser-helpers.ts';

const openInstalledPlugins=async(page:import('@playwright/test').Page,name:string)=>{
  await openMenu(page,'help');
  await page.locator('#game-menu button[data-menu-source~="menuItem_listPlugins"]').click();
  const dialog=page.getByRole('dialog',{name,exact:true});await expect(dialog).toBeVisible();return dialog;
};

test('server-selected source directories prepare at startup and expose their catalogs and notices',async({page})=>{
  await page.goto('/');
  await expect(page.getByTestId('connection')).toHaveText('Connected to game',{timeout:30000});
  const content=await (await page.request.get('/api/content')).json();
  expect(content.packs.map((p:{id:string})=>p.id)).toEqual(['fixture-one','fixture-two']);
  for(const pack of content.packs){
    expect(pack.credits.locales.en).toEqual({title:expect.any(String),text:expect.any(String)});
    expect((await page.request.get(pack.catalogUrl)).status()).toBe(200);
    const notice=await page.request.get(pack.notices[0].url);
    expect(await notice.text()).toBe('Original synthetic fixture, freely usable.\n');
  }
});

test('Japanese set titles fit a narrow dialog that closes by keyboard',async({page})=>{
  await page.setViewportSize({width:360,height:800});
  await page.addInitScript(()=>localStorage.setItem('freetrain-online.locale','ja'));
  await page.goto('/');
  await expect(page.getByTestId('connection')).toHaveText('ゲームに接続済み',{timeout:30000});
  const plugins=await openInstalledPlugins(page,'インストールされているプラグイン');
  const titles=plugins.getByTestId('content-set-titles');
  await expect(titles).toHaveText('FreeTrain Online 標準プラグインセット, 検証セット one, 検証セット two');
  const localized=plugins.locator('tr[data-plugin="synthetic-one"]');
  await expect(localized.locator('[data-column="title"]')).toHaveText('検証プラグイン');
  await expect(localized.locator('[data-column="author"]')).toHaveText('検証用の作者');
  await expect(plugins.locator('tr[data-plugin="synthetic-two"] [data-column="title"]')).toHaveText('Synthetic');
  expect(await titles.evaluate(el=>el.scrollWidth<=el.clientWidth)).toBe(true);
  await page.keyboard.press('Escape');await expect(plugins).toBeHidden();
});

// P9-13: with synthetic optional sets enabled, Plugin list lists each set and its plugins from the verified
// catalogs beside the bundled set. About no longer names plugin sets.
test('installed plugins names the enabled optional sets and About does not',async({page})=>{
  await page.goto('/');
  await expect(page.getByTestId('connection')).toHaveText('Connected to game',{timeout:30000});
  const content=await (await page.request.get('/api/content')).json();
  const dialog=await openInstalledPlugins(page,'Plugin list');
  const contentSets=dialog.getByTestId('content-sets');
  await expect(contentSets.getByTestId('content-set-titles')).toHaveText('FreeTrain Online bundled plugin set, Fixture set one, Fixture set two');
  await expect(contentSets.getByRole('button')).toHaveCount(0);
  await expect(contentSets.getByRole('link')).toHaveCount(0);
  const bundled = await (await page.request.get(content.bundled.catalogUrl)).json();
  await expect(dialog.locator('tbody tr')).toHaveCount(bundled.plugins.length + 2);
  const one=dialog.locator('tr[data-plugin="synthetic-one"]'),two=dialog.locator('tr[data-plugin="synthetic-two"]');
  await expect(one.locator('[data-column="title"]')).toHaveText('Synthetic');
  await expect(one.locator('[data-column="set"]')).toHaveText('fixture-one');await expect(one.locator('[data-column="author"]')).toHaveText('Fixture author');
  await expect(two.locator('[data-column="set"]')).toHaveText('fixture-two');await expect(two.locator('[data-column="dependencies"]')).toHaveText('synthetic-one');
  await dialog.locator('thead th[data-column="set"] button').click();
  await expect(dialog.locator('tbody tr').first()).toHaveAttribute('data-set','fixture-one');
  await expect(dialog.locator('tbody tr').last()).toHaveAttribute('data-set',content.bundled.id);
  await page.keyboard.press('Escape');await expect(dialog).toBeHidden();
  await openMenu(page,'help');
  await page.locator('#game-menu button[data-menu-source~="menuItem_About"]').click();
  const about=page.getByRole('dialog',{name:'About FreeTrain Online',exact:true});
  await expect(about.getByTestId('about-identity')).not.toContainText(content.setHash);
  for(const pack of content.packs)await expect(about.getByTestId('about-identity')).not.toContainText(pack.id);
  await page.keyboard.press('Escape');await expect(about).toBeHidden();
});

test('changed authoritative catalog blocks join and never reveals a ready world',async({page})=>{
  let sockets=0;page.on('websocket',()=>sockets++);
  // The browser reads a prepared set's browse document instead of its whole catalog.
  await page.route('**/api/content/fixture-one/**/browse.json',async route=>{await route.fulfill({status:200,body:'{}',contentType:'application/json'});});
  await page.goto('/');
  await expect(page.getByRole('heading',{name:'Update required',exact:true})).toBeVisible();
  expect(sockets).toBe(0);
  await expect(page.locator('.command-bar')).toBeHidden();
  await expect(page.locator('.session-dialog')).toBeVisible({timeout:15000});
});

test('reviewed fixed map uses exact prepared source bytes and metadata and reopens as realized terrain',async({page})=>{
 await page.goto('/');await expect(page.getByTestId('connection')).toHaveText('Connected to game',{timeout:30000});
 const original=await(await page.request.get('/api/saves/download')).body();
 try{
  await openMenu(page,'file');await page.getByRole('button',{name:'New world',exact:true}).click();
  await page.getByLabel('World source',{exact:true}).selectOption('heightmap');await page.getByLabel('Prepared map',{exact:true}).selectOption('fixture-map');
  await expect(page.getByLabel('World name',{exact:true})).toHaveValue('Prepared terrain');await expect(page.getByLabel('Stored width (H)',{exact:true})).toHaveValue('3');await expect(page.getByLabel('Stored width (H)',{exact:true})).toBeDisabled();
  await expect(page.getByRole('dialog',{name:'New world',exact:true})).toContainText('Fixture author');
  await page.getByRole('button',{name:'Preview world',exact:true}).click();await expect(page.getByTestId('empty-world-preview')).toContainText('3 × 2 × 6');
  await page.getByRole('button',{name:'Create world',exact:true}).click();await page.locator('dialog.decision-dialog').getByRole('button',{name:'Create world',exact:true}).click();
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-ruleset','terrain-state-1');await expect(page.getByTestId('connection')).toHaveText('Connected to game');
  const captured=await(await page.request.get('/api/saves/download')).body(),data=JSON.parse(captured.toString());
  // The resulting terrain uses bundled geometry. The exact source pack/resource
  // remains provenance; reopening cannot require or decode its image again.
  expect(JSON.parse(data.packedTerrain.provenance.requestJson).Image.Provider.PackId).toBe('fixture-one');
  await page.reload();await expect(page.getByTestId('connection')).toHaveText('Connected to game',{timeout:30000});await assertExact(await(await page.request.get('/api/saves/download')).body(),captured,"await(await page.request.get('/api/saves/download')).body()");
 }finally{
  const state=await(await page.request.get('/api/bootstrap?protocolVersion=20&contentVersion=terrain-content-1&contentVersion=reference-spatial-content-2')).json();
  expect((await page.request.post('/api/saves/upload?expectedWorldEpoch='+state.worldEpoch,{data:original})).ok()).toBe(true);
 }
});
