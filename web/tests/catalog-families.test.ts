// P9-10: every remaining selector family is a shared catalog category.
import assert from 'node:assert/strict';
import {catalogCategories,catalogItems,catalogTool,toolCategory,initialCatalogSelection,isCatalogItem,specialRails,specialRailId,emptyCatalogQueries,type CatalogCategory} from '../src/lib/building-catalog.ts';
import {catalogPreviewLayers} from '../src/lib/catalog-preview.ts';
import {objectOrigin} from '../src/lib/object-provenance.ts';
import {staticGroundArt} from '../src/lib/static-ground-art.ts';
import {groundCatalogDefinitions} from '../src/lib/land-edit.ts';
import {fenceDefinitions} from '../src/lib/fence-edit.ts';
import {stocks} from '../src/lib/stock-catalog.ts';
import {createFixtureService} from '../src/lib/session-client.ts';
import {createShellModel} from '../src/lib/shell-model.ts';
import type {RenderCatalog} from '../src/lib/content-recipes.ts';

const catalog=JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json',import.meta.url))) as RenderCatalog;
const families=['platform','passage','speed','pole','specialRail','road','ground','fence','structure'] as const satisfies readonly CatalogCategory[];

Deno.test('every family is a localized catalog category with the same identities in EN and JA',()=>{
 assert.deepEqual(catalogCategories.map(c=>c.id),['station','platform','passage','stationary','signal','speed','pole','specialRail','road','car','city','ground','fence','structure']);
 assert.deepEqual(Object.keys(emptyCatalogQueries()).sort(),catalogCategories.map(c=>c.id).sort());
 const counts:Record<string,number>={};
 for(const category of families){
  const en=catalogItems(category,'en',catalog),ja=catalogItems(category,'ja',catalog);
  const ids=(items:typeof en)=>items.flatMap(i=>i.variants.map(v=>v.id));
  assert.deepEqual(ids(en),ids(ja),category);
  counts[category]=ids(en).length;
  assert(isCatalogItem(category,initialCatalogSelection[category]),category);
  for(const [items,locale] of [[en,'en'],[ja,'ja']] as const)for(const item of items){
   assert(item.title&&!item.title.includes('undefined'),`${category} ${locale} ${item.id}`);
   for(const v of item.variants){assert(isCatalogItem(category,v.id),v.id);assert(v.title&&v.detail&&!v.detail.includes('undefined'),`${category} ${locale} ${v.id}`);}
  }
  assert(!isCatalogItem(category,'not-a-contribution'));
 }
 assert.deepEqual(counts,{platform:3,passage:3,speed:3,pole:4,specialRail:4,road:3,ground:groundCatalogDefinitions.length,fence:fenceDefinitions.length,structure:3});
 // LandController groupBox: one card per source group, numbered choices within it.
 assert.deepEqual(catalogItems('ground','ja',catalog).map(i=>i.variants.length),[2,1,20,5,6,6,6,2]);
 assert.equal(catalogItems('fence','en',catalog).length,17);
});

Deno.test('a card opens its own task and page without changing the tool command',()=>{
 for(const rail of specialRails){assert.deepEqual(catalogTool('specialRail',rail.id),{tool:rail.tool});assert.equal(toolCategory(rail.tool),'specialRail');assert.equal(specialRailId(rail.tool),rail.id);}
 assert.deepEqual(catalogTool('platform','wide'),{tool:'station',entry:{tool:'station',tab:'platform'}});
 assert.deepEqual(catalogTool('passage','green'),{tool:'station',entry:{tool:'station',tab:'passage'}});
 assert.deepEqual(catalogTool('ground',initialCatalogSelection.ground),{tool:'land',entry:{tool:'land',action:'cover'}});
 assert.deepEqual(catalogTool('fence',initialCatalogSelection.fence),{tool:'land',entry:{tool:'land',action:'fence'}});
 assert.deepEqual(catalogTool('structure','{458C17B4-9426-4060-97B5-9A7090664175}'),{tool:'stadium'});
 assert.deepEqual(catalogTool('structure','{67F02513-0FAE-49ec-8821-B1B90928B053}'),{tool:'terrain',entry:{tool:'terrain',scope:'rectangle'}});
 assert.deepEqual(catalogTool('structure','{28AF2E4F-AAF2-4007-84B8-5CCBD1DB10B0}'),{tool:'terrain',entry:{tool:'terrain',scope:'terrace'}});
 for(const c of ['speed','pole','road','signal','stationary','city','station'] as const)assert.deepEqual(catalogTool(c,initialCatalogSelection[c]),{tool:c});
 assert.equal(toolCategory('stadium'),'structure');assert.equal(toolCategory('build'),undefined);assert.equal(toolCategory('land'),undefined);
});

Deno.test('every card shows source art or is explicitly art-free, and names its owning plugin',()=>{
 const prepared=staticGroundArt(catalog);
 let drawn=0,artFree=0;
 for(const category of families)for(const direction of [0,2,4,6] as const){
  for(const v of catalogItems(category,'en',catalog,{platformDirection:direction}).flatMap(i=>i.variants)){
   if(v.previewId===null){artFree++;continue;}
   const layers=catalogPreviewLayers(prepared,v.previewId??v.id,undefined,undefined,category==='road'?direction%3:undefined);
   assert(layers.length&&layers.every(l=>l.frame.status==='ready'),`${category} ${v.id}`);drawn++;
   if(v.originId!==null){const origin=objectOrigin(catalog,v.originId??v.id,'en');assert(origin?.plugin,`${category} ${v.id} plugin`);}
  }
 }
 // Only Mountain2 (a terrain tool with no picture) is art-free, in each of the four passes.
 assert.equal(artFree,4);assert(drawn>0);
 // Platform art follows the chosen direction (ThinPlatform system:thin-<direction+roof>).
 assert.deepEqual(catalogItems('platform','en',catalog,{platformDirection:4}).map(i=>i.variants[0].previewId),['system:thin-5','system:thin-4','system:fat-0']);
});

Deno.test('shell model retains validated family choices locally',()=>{
 const service=createFixtureService({normal:2,delayed:40});
 const model=createShellModel(()=>service.connect(),'en',1);
 try{
  model.selectCatalogItem('platform','wide',6);
  assert.equal(model.state.catalogSelections.platform,'wide');assert.equal(model.state.platformDirection,6);
  model.selectCatalogItem('platform','thin',3 as 2);assert.equal(model.state.catalogSelections.platform,'wide');
  model.selectCatalogItem('pole','{FD1635C1-05BF-41af-9185-4891B983E2A4}',2);assert.equal(model.state.catalogSelections.pole,initialCatalogSelection.pole);
  model.selectCatalogItem('pole','{FD1635C1-05BF-41af-9185-4891B983E2A4}');assert.equal(model.state.catalogSelections.pole,'{FD1635C1-05BF-41af-9185-4891B983E2A4}');
  model.selectCatalogItem('speed','not-a-speed');assert.equal(model.state.catalogSelections.speed,initialCatalogSelection.speed);
  model.setCatalogQuery('fence','hedge');assert.equal(model.state.catalogQueries.fence,'hedge');assert.equal(model.state.catalogQueries.ground,'');
  model.setRoadPattern(2);assert.equal(model.state.roadPattern,2);model.setRoadPattern(3);model.setRoadPattern(-1);assert.equal(model.state.roadPattern,2);
  // cbRandDesign: only when enabled, only among the card's own designs.
  const card=catalogItems('city','en',catalog).find(i=>i.variants.length>2)!,designs=card.variants.map(v=>v.id);
  model.selectCatalogItem('city',designs[0]);model.randomizeCityDesign(designs,()=>.99);assert.equal(model.state.catalogSelections.city,designs[0]);
  model.setCityRandomDesign(true);model.randomizeCityDesign(designs,()=>.99);assert.equal(model.state.catalogSelections.city,designs.at(-1));
  model.randomizeCityDesign(['not-a-design',designs[1]],()=>0);assert.equal(model.state.catalogSelections.city,designs.at(-1));
  // TrainTradingDialog: stock, its permitted length and the filters survive panel changes.
  const stock=stocks.find(s=>s.lengths.length>1)!;
  model.selectTrain(stock.id);model.setTrainLength(stock.id,stock.lengths.at(-1)!);model.setTrainLength(stock.id,999);
  assert.equal(model.state.trainCatalog.stock,stock.id);assert.equal(model.state.trainCatalog.lengths[stock.id],stock.lengths.at(-1));
  model.selectTrain('not-a-train');assert.equal(model.state.trainCatalog.stock,stock.id);
  model.setTrainSearch({company:stock.company,type:stock.type});model.setTrainSearch({query:'x'});
  assert.deepEqual([model.state.trainCatalog.company,model.state.trainCatalog.type,model.state.trainCatalog.query],[stock.company,stock.type,'x']);
  model.setTrainSearch({company:''});assert.equal(model.state.trainCatalog.type,'');
 }finally{model.dispose();}
});
