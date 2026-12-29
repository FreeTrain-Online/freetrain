import assert from 'node:assert/strict';
import {catalogCategories,catalogBrowsableCategories,catalogItems,catalogTree,catalogNodePath,catalogVariantFilter,prunedCatalogTree,
 visibleCatalogItems,allCatalogFilter,emptyCatalogFilters,type CatalogCategory,type CatalogItem,type CatalogTreeNode} from '../src/lib/building-catalog.ts';
import {type Locale} from '../src/lib/localization.ts';
import {createFixtureService} from './helpers/fixture-service.ts';
import {createShellModel} from '../src/lib/shell-model.ts';
import type {RenderCatalog} from '../src/lib/content-recipes.ts';
import {catalogIconSheets,catalogIconSize,catalogNodeIcon,catalogTreeIcons,type CatalogIcon} from '../src/lib/catalog-tree-icons.ts';
import { bundledCatalog, bundledProfilesData } from './helpers/prepared-content.ts';
const taxonomy = bundledProfilesData().categoryTree;

const catalog = bundledCatalog();
const itemsOf=(locale:Locale)=>(category:CatalogCategory)=>catalogItems(category,locale,catalog);
const tree=(locale:Locale,queries:Partial<Record<CatalogCategory,string>>={})=>catalogTree(locale,itemsOf(locale),queries);
const ids=(nodes:readonly CatalogTreeNode[]):string[]=>nodes.flatMap(n=>[n.id,...ids(n.children)]);
const tax=(_category:CatalogCategory,id:string)=>`tax:${id}`;

Deno.test('the catalog contains only plugin contributions with strict category IDs',()=>{
 const known=new Set(taxonomy.map(c=>c.id));known.add('00');
 const contributionIds=new Set(catalog.contributions!.map(c=>c.id));
 for(const category of catalogCategories.map(c=>c.id)){
  const items=catalogItems(category,'en',catalog);
  // No bundled plugin declares a road accessory (tests/road-accessories.test.ts adds one).
  if(['platform','passage','speed','accessory'].includes(category)){assert.deepEqual(items,[]);continue;}
  assert(items.length>0,category);
  for(const v of items.flatMap(i=>i.variants)){
   assert(v.categoryIds?.length,`${category}/${v.id}`);
   for(const id of v.categoryIds!)assert(known.has(id),id);
  }
 }
 for(const contribution of catalog.contributions!){
  const nodes=contribution.categories ?? [];
  for(const node of nodes){assert(known.has(node.byid), node.byid);}
 }
 assert(contributionIds.size>0);
});

Deno.test('the populated ExAV taxonomy filters at every level',()=>{
 const en=tree('en'),ja=tree('ja');
 assert.deepEqual(en.map(n=>n.id),[...['01','10','11','21','28','29','30','40','50','59','70','80','81','82','85'].map(id=>`tax:${id}`),'tools']);
 assert.deepEqual(en.map(n=>n.id),ja.map(n=>n.id));
 assert(!ids(en).some(id=>['platform','passage','speed'].includes(id)));
 assert.deepEqual(catalogNodePath(en,tax('city','101002')).map(n=>n.label),['Stores','Regional Convenience Chain Stores','Convenience Stores']);
 assert.deepEqual(catalogNodePath(ja,tax('city','101002')).map(n=>n.label),['店舗','地域チェーン日用品店','コンビニ']);
 for(const nodeId of ids(en))assert(catalogNodePath(en,nodeId).at(-1)!.members>0,nodeId);
 assert.equal(catalogNodePath(en,'tools').at(-1)!.members,catalogBrowsableCategories.reduce((sum,{id})=>sum+catalogItems(id,'en',catalog).length,0));
 const items=catalogItems('city','en',catalog);
 const railway=catalogNodePath(en,'tax:80').at(-1)!;
 const railwayFamilies=catalogBrowsableCategories.filter(({id})=>visibleCatalogItems(catalogItems(id,'en',catalog),railway.filter!,'','en').length>0);
 assert(railwayFamilies.some(({id})=>id==='station'));
 assert(railwayFamilies.some(({id})=>id==='signal'));
 assert.equal(railway.count,railwayFamilies.reduce((sum,{id})=>sum+visibleCatalogItems(catalogItems(id,'en',catalog),railway.filter!,'','en').length,0));
 for(const id of ['10','1010','101002']){
  const node=catalogNodePath(en,tax('city',id)).at(-1)!;
  assert(node.count>=visibleCatalogItems(items,node.filter!,'','en').length);
 }
 assert(catalogNodePath(en,tax('city','10')).at(-1)!.count>=catalogNodePath(en,tax('city','101002')).at(-1)!.count);
 const half=items.flatMap(i=>i.variants).find(v=>v.sourceGroup==='Half-tile buildings')!;
 assert.deepEqual(catalogVariantFilter(half,en,'city'),{group:'tax:0101',subgroup:'*'});
 assert.equal(visibleCatalogItems(items,allCatalogFilter,'','en').length,items.length);
});

Deno.test('a card with variants in different categories exposes only matching variants',()=>{
 const items=[{id:'family',title:'Family',variants:[
  {id:'house',title:'House',label:'1',detail:'',categoryIds:['0101']},
  {id:'store',title:'Store',label:'2',detail:'',categoryIds:['101002']},
 ]}];
 assert.deepEqual(visibleCatalogItems(items,{group:'tax:01',subgroup:'*'},'','en')[0].variants.map(v=>v.id),['house']);
 assert.deepEqual(visibleCatalogItems(items,{group:'tax:10',subgroup:'*'},'','en')[0].variants.map(v=>v.id),['store']);
 assert.equal(visibleCatalogItems(items,{group:'tax:28',subgroup:'*'},'','en').length,0);
});

Deno.test('a search hides categories without matches and keeps the selected path',()=>{
 const searched=tree('en',{city:'Warehouse'});
 assert(ids(prunedCatalogTree(tree('en'),'tax:28')).includes(tax('city','10')));
 const matched=prunedCatalogTree(searched,'tax:28');
 assert(!ids(matched).includes(tax('city','10')));
 assert(ids(matched).includes(tax('city','28')));
 const none=prunedCatalogTree(tree('en',Object.fromEntries(catalogCategories.map(c=>[c.id,'zz-none']))),'tax:80');
 assert.deepEqual(ids(none),['tax:80']);
});

Deno.test('taxonomy selections survive locale changes',()=>{
 const service=createFixtureService({normal:2,delayed:40}),model=createShellModel(()=>service.connect(),'en',1);
 try{
  assert.deepEqual(model.state.catalogFilters,emptyCatalogFilters());
  model.setCatalogFilter('city','tax:1010');
  assert.deepEqual(model.state.catalogFilters.city,{group:'tax:1010',subgroup:'*'});
  model.setLocale('ja');assert.equal(model.state.catalogFilters.city.group,'tax:1010');
 }finally{model.dispose();}
});

Deno.test('every displayed tree node has an inherited or declared ExAV icon',async()=>{
 const t=tree('en');
 for(const id of Object.keys(catalogTreeIcons))if(id!=='tax:00'&&id!=='accessory')assert(ids(t).includes(id),id);
 for(const [src,path] of Object.entries(catalogIconSheets)){
  const bytes=await Deno.readFile(new URL('../public'+path,import.meta.url));
  const view=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength);
  const asset={width:view.getUint32(16),height:view.getUint32(20)};
  assert.equal(asset.height,catalogIconSize.height,src);
 }
 const walk=(nodes:readonly CatalogTreeNode[],inherited?:CatalogIcon)=>{for(const n of nodes){const icon=catalogNodeIcon(n,inherited);assert.ok(icon,n.id);walk(n.children,icon);}};
 walk(t);
});

Deno.test('tree counts equal the cards each node shows, searching or not',()=>{
 // Real optional-pack shapes: a card spanning several branches, nested and duplicate IDs, and text split between its variants.
 const optional:CatalogItem[]=[
  {id:'a',title:'Mixed block',variants:[{id:'a1',title:'North',label:'1',detail:'tall',categoryIds:['0101','10']},{id:'a2',title:'South',label:'2',detail:'low',categoryIds:['101002','1010']}]},
  {id:'b',title:'Loose shed',variants:[{id:'b1',title:'Shed',label:'1',detail:'',categoryIds:['00']}]},
  {id:'c',title:'Unknown branch',variants:[{id:'c1',title:'Tower',label:'1',detail:'',search:'author name',categoryIds:['0199','zz']}]},
 ];
 for(const locale of ['en','ja'] as const){
  const items=Object.fromEntries(catalogBrowsableCategories.map(({id})=>[id,[...catalogItems(id,locale,catalog),...(id==='city'?optional:[])]])) as Record<CatalogCategory,CatalogItem[]>;
  for(const query of ['','south','SOUTH','author name','station','駅','no such item']){
   const shown=(node:CatalogTreeNode,q:string)=>catalogBrowsableCategories.filter(({id})=>!node.category||node.category===id)
    .reduce((sum,{id})=>sum+visibleCatalogItems(items[id],node.filter!,q,locale).length,0);
   const queries=Object.fromEntries(catalogBrowsableCategories.map(({id})=>[id,query]));
   const check=(nodes:readonly CatalogTreeNode[]):void=>{for(const node of nodes){
    assert.equal(node.members,shown(node,''),`${locale} ${node.id} members`);assert.equal(node.count,shown(node,query),`${locale} ${node.id} "${query}"`);check(node.children);}};
   check(catalogTree(locale,c=>items[c],queries));
  }
 }
});

Deno.test('building the tree reads each card once, however many categories exist',()=>{
 let reads=0;
 const items:CatalogItem[]=Array.from({length:500},(_,i)=>({id:`${i}`,title:`Card ${i}`,variants:[{id:`${i}`,title:`Card ${i}`,label:'',detail:'',
  get categoryIds(){reads++;return [taxonomy[i%taxonomy.length].id];}}]}));
 catalogTree('en',c=>c==='city'?items:[],{city:'card'});
 assert(reads<=2*items.length,`${reads} category reads for ${items.length} cards`);
});
