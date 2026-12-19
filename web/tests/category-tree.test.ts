// P9-11: CategoryTreeWnd as the catalog's category tree (OWNER-CATEGORY-TREE-2026-12-08).
import assert from 'node:assert/strict';
import {catalogCategories,catalogMenuGroups,catalogItems,catalogTree,catalogNodeId,catalogNodePath,catalogVariantFilter,prunedCatalogTree,
 visibleCatalogItems,allCatalogFilter,emptyCatalogFilters,type CatalogCategory,type CatalogTreeNode} from '../src/lib/building-catalog.ts';
import {messages,type Locale} from '../src/lib/localization.ts';
import {createFixtureService} from '../src/lib/session-client.ts';
import {createShellModel} from '../src/lib/shell-model.ts';
import type {RenderCatalog} from '../src/lib/content-recipes.ts';
import {catalogIconSheets,catalogIconSize,catalogNodeIcon,catalogTreeIcons,type CatalogIcon} from '../src/lib/catalog-tree-icons.ts';

const catalog=JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json',import.meta.url))) as RenderCatalog;
const itemsOf=(locale:Locale)=>(category:CatalogCategory)=>catalogItems(category,locale,catalog);
const tree=(locale:Locale,queries:Partial<Record<CatalogCategory,string>>={})=>catalogTree(locale,itemsOf(locale),queries);
const ids=(nodes:readonly CatalogTreeNode[]):string[]=>nodes.flatMap(n=>[n.id,...ids(n.children)]);
const shape=(nodes:readonly CatalogTreeNode[]):unknown=>nodes.map(n=>[n.id,n.kind,n.count,shape(n.children)]);
const city=(t:readonly CatalogTreeNode[])=>catalogNodePath(t,'city').at(-1)!;

Deno.test('the tree follows the menu bar, then the catalog categories in source order',()=>{
 assert.deepEqual(catalogMenuGroups.flatMap(g=>g.categories),catalogCategories.map(c=>c.id));
 for(const locale of ['en','ja'] as const){
  const t=tree(locale),text=messages[locale];
  assert.deepEqual(t.map(n=>[n.id,n.label]),[['menu:rail',text.menuRail],['menu:road',text.menuRoad],['menu:construction',text.menuConstruction]]);
  assert.deepEqual(t.flatMap(n=>n.children.map(c=>c.id)),catalogCategories.map(c=>c.id));
  for(const n of t.flatMap(n=>n.children))assert.equal(n.label,text[catalogCategories.find(c=>c.id===n.category)!.label]);
 }
 // The id format the browser helpers rebuild (browser-helpers.ts catalogNode).
 assert.deepEqual([catalogNodeId('city'),catalogNodeId('city',{group:'g',subgroup:'*'}),catalogNodeId('city',{group:'g',subgroup:'s'})],['city','["city","g"]','["city","g","s"]']);
 // Stable identities: the same nodes, kinds and counts in both languages; only labels differ.
 assert.deepEqual(shape(tree('en')),shape(tree('ja')));
 assert.notDeepEqual(ids(tree('en')).map(id=>catalogNodePath(tree('en'),id).at(-1)!.label),ids(tree('ja')).map(id=>catalogNodePath(tree('ja'),id).at(-1)!.label));
});

Deno.test('city buildings and ground cover nest their source groups; counts are cards',()=>{
 const en=tree('en'),ja=tree('ja');
 for(const category of catalogCategories.map(c=>c.id)){
  const node=catalogNodePath(en,category).at(-1)!;
  assert.equal(node.count,catalogItems(category,'en',catalog).length,category);
  if(!['city','ground','car'].includes(category))assert.equal(node.children.length,0,category);
  // STRETCH-ROAD-CARS: one node per vehicle, each holding its four declared types.
  if(category==='car')assert.deepEqual(node.children.map(c=>c.count),[4,4,4,4,4,4,4],category);
 }
 // P7-12's XML <group> values in source order; the ungrouped buildings are one "Not specified" node.
 const groups=city(ja).children;
 assert.equal(groups.length,21);
 assert.deepEqual(groups.slice(0,3).map(g=>[g.filter!.group,g.label]),[['Half-voxel buildings','半ボクセル建築'],['',messages.ja.cityUngrouped],['Port facilities (container terminal)','港湾施設(コンテナ埠頭)']]);
 assert.equal(city(en).children[1].label,messages.en.cityUngrouped);
 assert.equal(groups.reduce((n,g)=>n+g.count,0),city(ja).count);
 // Only the half-voxel group names a subgroup: deep selection reaches it.
 const deep=groups.filter(g=>g.children.length);
 assert.deepEqual(deep.map(g=>[g.filter!.group,g.children.map(c=>[c.filter,c.label,c.count])]),[['Half-voxel buildings',[[{group:'Half-voxel buildings',subgroup:'Old houses'},'古い民家',8]]]]);
 assert.deepEqual(catalogNodePath(en,catalogNodeId('city',{group:'Half-voxel buildings',subgroup:'Old houses'})).map(n=>n.label),
  ['Construction','City buildings','Half-voxel buildings','Old houses']);
 // LandController groups: one node per ground cover card.
 const ground=catalogNodePath(en,'ground').at(-1)!;
 assert.deepEqual(ground.children.map(g=>g.count),[1,1,1,1,1,1,1,1]);
 assert.deepEqual(ground.children.map(g=>g.label),catalogItems('ground','en',catalog).map(i=>i.title));
 // Menu groups total their categories.
 for(const menu of en)assert.equal(menu.count,menu.children.reduce((n,c)=>n+c.count,0));
});

Deno.test('a node shows its cards; search filters cards and counts; Show all off prunes empty nodes',()=>{
 const items=catalogItems('city','ja',catalog);
 const half=visibleCatalogItems(items,{group:'Half-voxel buildings',subgroup:'Old houses'},'','ja');
 assert.equal(half.length,8);assert(half.every(i=>i.variants.every(v=>v.sourceGroup==='Half-voxel buildings')));
 assert.equal(visibleCatalogItems(items,allCatalogFilter,'','ja').length,items.length);
 assert.equal(visibleCatalogItems(items,{group:'存在しない',subgroup:'*'},'','ja').length,0);
 const searched=tree('ja',{city:'倉庫'});
 const c=city(searched);
 assert.equal(c.count,visibleCatalogItems(items,allCatalogFilter,'倉庫','ja').length);
 assert(c.count>0&&c.count<items.length);
 // Another category's search does not touch the city counts.
 assert.equal(city(tree('ja',{signal:'zz'})).count,items.length);
 // 全表示 on: every node; off: only nodes with matching cards, plus the selected path.
 assert.deepEqual(prunedCatalogTree(searched,true,'signal'),searched);
 const selected=catalogNodeId('city',{group:'Convenience store',subgroup:'*'});
 const pruned=prunedCatalogTree(searched,false,selected);
 const kept=ids(pruned);
 assert(kept.includes(selected)&&kept.includes('signal')&&kept.includes('menu:road'));
 assert.deepEqual(city(pruned).children.map(g=>g.filter!.group).sort(),
  [...new Set(['Convenience store',...city(searched).children.filter(g=>g.count>0).map(g=>g.filter!.group)])].sort());
 assert(city(pruned).children.every(g=>g.count>0||g.id===selected));
 const none=prunedCatalogTree(tree('en',Object.fromEntries(catalogCategories.map(c=>[c.id,'zz-none']))),false,'pole');
 assert.deepEqual(ids(none),['menu:rail','pole']);
});

Deno.test('the current choice resolves to its deepest node',()=>{
 const t=tree('en');
 const half=catalogItems('city','en',catalog).flatMap(i=>i.variants).find(v=>v.sourceGroup==='Half-voxel buildings')!;
 assert.deepEqual(catalogVariantFilter(half,t,'city'),{group:'Half-voxel buildings',subgroup:'Old houses'});
 const ungrouped=catalogItems('city','en',catalog).flatMap(i=>i.variants).find(v=>v.sourceGroup==='')!;
 assert.deepEqual(catalogVariantFilter(ungrouped,t,'city'),{group:'',subgroup:'*'});
 const signal=catalogItems('signal','en',catalog)[0].variants[0];
 assert.deepEqual(catalogVariantFilter(signal,t,'signal'),allCatalogFilter);
 const ground=catalogItems('ground','en',catalog)[2].variants[0];
 assert.equal(catalogNodePath(t,catalogNodeId('ground',catalogVariantFilter(ground,t,'ground'))).at(-1)!.label,catalogItems('ground','en',catalog)[2].title);
});

Deno.test('the tree node and Show all are validated local shell state',()=>{
 const service=createFixtureService({normal:2,delayed:40});
 const model=createShellModel(()=>service.connect(),'en',1);
 try{
  assert.deepEqual(model.state.catalogFilters,emptyCatalogFilters());
  assert.equal(model.state.catalogShowAll,true);
  model.setCatalogFilter('city','Half-voxel buildings','Old houses');model.setCatalogFilter('ground','farmland');
  const filters=model.state.catalogFilters;
  model.setCatalogFilter('city','*','Old houses');model.setCatalogFilter('nowhere' as CatalogCategory,'x');
  assert.equal(model.state.catalogFilters,filters);
  assert.deepEqual(filters.city,{group:'Half-voxel buildings',subgroup:'Old houses'});assert.deepEqual(filters.ground,{group:'farmland',subgroup:'*'});
  assert.deepEqual(filters.signal,allCatalogFilter);
  model.setCatalogShowAll(false);
  model.setLocale('ja');
  assert.equal(model.state.catalogFilters,filters);assert.equal(model.state.catalogShowAll,false);
 }finally{model.dispose();}
});

Deno.test('every tree node shows a 建物類別一覧 icon, its own or its parent\'s',async()=>{
 const t=tree('en'),all=ids(t);
 // Mapped nodes exist (a renamed source group must move its entry) and indices fall within the 16×15 strips.
 for(const id of Object.keys(catalogTreeIcons))assert.ok(all.includes(id),id);
 for(const [src,path] of Object.entries(catalogIconSheets)){
  const bytes=await Deno.readFile(new URL('../public'+path,import.meta.url));
  const view=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength);
  const asset={width:view.getUint32(16),height:view.getUint32(20)};
  assert.equal(asset.height,catalogIconSize.height,src);
  for(const icon of Object.values(catalogTreeIcons).filter(i=>i.src===src))assert.ok(icon.index>=0&&icon.index<asset.width/catalogIconSize.width,`${src}:${icon.index}`);
 }
 const walk=(nodes:readonly CatalogTreeNode[],inherited?:CatalogIcon)=>{for(const n of nodes){const icon=catalogNodeIcon(n,inherited);assert.ok(icon,n.id);walk(n.children,icon);}};
 walk(t);
 // Unmapped nodes inherit (StructCategory: iconIdx = Parent.iconIdx).
 const forest=catalogNodePath(t,catalogNodeId('ground',{group:'forest/forestGrass',subgroup:'*'}));
 assert.deepEqual(forest.reduce<CatalogIcon|undefined>((i,n)=>catalogNodeIcon(n,i),undefined),catalogTreeIcons.ground);
});
