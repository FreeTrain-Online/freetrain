import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test } from './fixtures.ts';
import { chooseCatalogNode, openPanel, ready } from './browser-helpers.ts';

const texts = ['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const tax=(id:string)=>`tax:${id}`;
test.use({hasTouch:true,actionTimeout:10_000});

for(const ja of [false,true])test(`plugin category tree ${ja?'JA touch':'EN keyboard'} filters populated ExAV branches`,async({page})=>{
 test.setTimeout(120_000);const t=texts[ja?1:0];
 if(ja){await page.setViewportSize({width:430,height:860});await page.addInitScript(()=>localStorage.setItem('freetrain-online.locale','ja'));}
 await page.goto('/');await ready(page,ja?'ja':'en');
 const before=(await page.request.get('/api/saves/download')).body();
 await openPanel(page,'catalog',ja?'ja':'en');const cat=page.locator('#building-catalog');
 const node=(id:string)=>cat.locator(`[role="treeitem"][data-catalog-node='${id}']`);
 await expect(cat.getByRole('tree',{name:t.catalogCategory,exact:true})).toBeVisible();
 await expect(cat.locator('.catalog-tree > [role="treeitem"]')).toHaveCount(16);
 for(const builtin of ['platform','passage','speed'])await expect(node(builtin)).toHaveCount(0);
 const housing=tax('01'),single=tax('0101');
 await chooseCatalogNode(cat,housing,ja);
 await expect(cat.locator('.catalog-item')).toHaveCount(Number(await node(housing).getAttribute('data-count')));
 const singleCount=Number(await node(single).getAttribute('data-count'));
 await chooseCatalogNode(cat,single,ja);
 await expect(cat.locator('.catalog-item')).toHaveCount(singleCount);
 await expect(cat.getByTestId('catalog-tree-path')).toHaveText(`${ja?'住宅':'Housing'} › ${ja?'一戸建て':'Single Houses'}`);
 if(ja){await expect(cat.getByRole('tree')).toHaveCount(0);await cat.locator('.catalog-tree-toggle').tap();}
 await expect(node(single)).toHaveAttribute('aria-selected','true');
 await expect(node(single).locator(':scope > .catalog-tree-row .catalog-tree-icon')).toHaveAttribute('data-icon','icons_sp:0');
 await chooseCatalogNode(cat,housing,ja);
 const search=cat.getByLabel(t.catalogSearch,{exact:true});await search.fill('Warehouse');
 // Categories without matches are hidden, except the selected one; clearing the search restores them.
 await expect(node(tax('10'))).toHaveCount(0);await expect(node(housing)).toHaveCount(1);await expect(node(tax('29'))).toBeVisible();
 await search.fill('');await expect(node(tax('10'))).toHaveCount(1);
 await assertExact(await (await page.request.get('/api/saves/download')).body(),await before,'category browsing preserves the save');
});
