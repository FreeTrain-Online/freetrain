import { bundledCatalog } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import {fixedCityInspection,completedFixedCityOwner,fixedCityDefinitions,fixedCityCatalog,fixedCityAt,fixedCityQuery,fixedCityFence,halfVoxelPolygon,halfVoxelFrontEdge,halfPointerSide,resolveHalfPointerSelection,cityCatalogChoice} from '../src/lib/fixed-city-edit.ts';
import {stadiumDefinition} from '../src/lib/stadium-edit.ts';
import {catalogItems} from '../src/lib/building-catalog.ts';
import {catalogContribution} from '../src/lib/catalog-index.ts';
import {parseFixedCityPreview} from '../src/lib/protocol.ts';
import type {Snapshot} from '../src/generated/contracts.ts';
Deno.test('fixed catalog binds authored dimensions, prices, localized names and supported variants',async()=>{
 const content=bundledCatalog();
 for(const locale of ['en','ja'] as const){
  const rows=fixedCityCatalog(content,locale),items=catalogItems('city',locale,content).flatMap(i=>i.variants);
  assert.equal(rows.length,items.length);assert(rows.length>20);
  for(const d of rows){
   const i=items.findIndex(v=>v.id===d.reference.recipeId);
   assert(d.title.length);if(locale==='en')assert(!/[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]/u.test(d.title));assert.equal(items[i].price,Number(d.unitPrice)*(d.kind==='variable'?d.minimumHeight:1));
   assert.equal(items[i].id,d.reference.recipeId);
   assert(items[i].detail.includes(`${d.sizeX} × ${d.sizeY} × ${d.minimumHeight}`));
   const recipe=content.renderRecipes.find((r:any)=>r.id===d.reference.recipeId);assert.equal(recipe.handler,d.kind==='half'?'half-voxel':d.kind==='variable'?'variable-height':'fixed-3d');
   if(d.kind==='fixed')assert.equal(recipe.frames.length,d.sizeX*d.sizeY*d.minimumHeight);
  }
 }
});
Deno.test('fixed removal resolves each occupied cell and previews reject inconsistent or duplicate responses',async()=>{
 const s=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-city.json',import.meta.url))) as Snapshot;
 const b=s.mixed!.city!.structures[0],d=fixedCityDefinitions.find(d=>d.reference.recipeId===b.definition.recipeId)!;
 for(let x=0;x<d.sizeX;x++)for(let y=0;y<d.sizeY;y++)for(let z=0;z<b.height;z++){
  const p={x:b.location.x+x,y:b.location.y+y,z:b.location.z+z},q=fixedCityQuery(s,p,null,true)!;
  assert.equal(fixedCityAt(s,p)?.id,b.id);assert.equal(q.ownerId,b.id);assert.equal(q.expectedOwnerRevision,b.revision);
 }
 assert.equal(fixedCityFence(s),fixedCityFence({...s,tick:String(BigInt(s.tick)+1n)}));
 const query=fixedCityQuery(s,b.location,b.definition)!;
 const p={query,legal:true,reason:null,cost:'100',positions:[b.location],losses:[]};assert.deepEqual(parseFixedCityPreview(p),p);
 for(const bad of [{...p,positions:[]},{...p,positions:[b.location,b.location]},{...p,reason:'obstacle'},{...p,legal:false},{...p,cost:'-1'}])assert.throws(()=>parseFixedCityPreview(bad));
});

Deno.test('inspection follows natural fresh-owner completion but never demolition, rebuild or world replacement',async()=>{
 const before=JSON.parse(await Deno.readTextFile(new URL('../../protocol/fixtures/snapshot-city.json',import.meta.url))) as Snapshot;
 const site=before.mixed!.city!.structures.find(s=>s.construction.length)!;
 const after=structuredClone(before),newId=before.mixed!.nextEntityId;
 const completed={...structuredClone(site),id:newId,construction:[]};
 after.mixed!.city!.structures=after.mixed!.city!.structures.filter(s=>s.id!==site.id).concat(completed);
 assert.equal(completedFixedCityOwner(fixedCityInspection(before,site.id),after,site.id)?.id,newId);
 assert.equal(completedFixedCityOwner(fixedCityInspection(before,site.id),{...after,worldEpoch:'999'},site.id),undefined);
 completed.construction=structuredClone(site.construction);assert.equal(completedFixedCityOwner(fixedCityInspection(before,site.id),after,site.id),undefined);
 after.mixed!.city!.structures=[];assert.equal(completedFixedCityOwner(fixedCityInspection(before,site.id),after,site.id),undefined);
});

Deno.test('variable selection retains exact height and removal resolves invisible upper occupied members',async()=>{
 const {cityScene,addCity}=await import('./helpers/city-scene.ts');
 const d=fixedCityDefinitions.find(d=>d.kind==='variable'&&d.sizeX===1&&d.sizeY===1)!;
 const s=cityScene(),b=addCity(s,d,10,22,undefined,0,false,d.maximumHeight);
 const query=fixedCityQuery(s,b.location,b.definition,false,d.maximumHeight)!;
 assert.equal(query.height,d.maximumHeight);assert.deepEqual(parseFixedCityPreview({query,legal:true,reason:null,cost:d.unitPrice,positions:[b.location],losses:[]}).query,query);
 const upper={...b.location,z:b.location.z+b.height-1};assert.equal(fixedCityAt(s,upper)?.id,b.id);
 assert.equal(fixedCityQuery(s,upper,null,true)?.ownerId,b.id);assert.equal(fixedCityQuery(s,upper,null,true)?.height,undefined);
 for(const height of [0,-1,257,1.5])assert.throws(()=>parseFixedCityPreview({query:{...query,height},legal:true,reason:null,cost:'1',positions:[b.location],losses:[]}));
});

Deno.test('P7-12 all 130 registered cards preserve source categories, identities, eligibility and complete selected art',async()=>{
 const {catalogPreviewLayers}=await import('../src/lib/catalog-preview.ts');
 const {cityCatalogChoice}=await import('../src/lib/fixed-city-edit.ts');
 const {objectOrigin}=await import('../src/lib/object-provenance.ts');
 const content=bundledCatalog();
 assert.equal(fixedCityDefinitions.length,130);
 assert.deepEqual(['fixed','variable','half','stadium'].map(k=>fixedCityDefinitions.filter(d=>d.kind===k).length),[66,55,8,1]);
 // The soccer stadium is an ordinary card: named, priced and filed under Soccer Stadiums.
 const stadium=(locale:'en'|'ja')=>catalogItems('city',locale,content).find(i=>i.variants[0].id===stadiumDefinition.reference.recipeId)!;
 assert.deepEqual([stadium('en').title,stadium('ja').title],['Soccer stadium','サッカースタジアム']);
 assert.deepEqual([stadium('en').variants[0].price,stadium('en').variants[0].detail,stadium('en').variants[0].categoryIds],[330_000_000,'10 × 6 × 2',['501002']]);
 for(const locale of ['en','ja'] as const){
  const items=catalogItems('city',locale,content),variants=items.flatMap(i=>i.variants);
  assert.equal(new Set(variants.map(v=>v.id)).size,130);
  assert(!variants.some(v=>v.id.includes('null-contrib')));
  for(const d of fixedCityDefinitions){
   const row=variants.find(v=>v.id===d.reference.recipeId)!;
   const source=catalogContribution(content,d.reference.contributionId)!;
   const field=(tag:string)=>String(source[tag]??'');
   assert.equal(row.sourceGroup,field('group'));assert.equal(row.sourceSubgroup,field('subgroup'));
   assert(row.search!.includes(d.reference.contributionId));
   assert(!row.detail.includes(source.type),row.detail); // An internal type name is not text for players.
   const origin=objectOrigin(content,row.id,locale)!;assert(origin.author);assert(row.search!.includes(origin.author));
   const initial=cityCatalogChoice(row.id);
   const choices=d.kind==='variable'?[{...initial,height:d.minimumHeight},{...initial,height:d.maximumHeight}]:d.kind==='half'?d.halfVariants.map(v=>({...initial,side:v.side===0?'back' as const:'fore' as const,direction:v.direction as 0|2|4|6,color:v.color})):[initial];
   for(const choice of choices){
    const layers=catalogPreviewLayers(content,row.id,undefined,choice);assert(layers.length);
    assert(layers.every(l=>l.frame.status==='ready'));
    if(d.kind==='variable'){
     assert.equal(Math.max(...layers.map(l=>l.position[2])),choice.height-1);
     const selected=catalogItems('city',locale,content,{[row.id]:choice}).flatMap(i=>i.variants).find(v=>v.id===row.id)!;
     assert.equal(selected.price,Number(d.unitPrice)*choice.height);assert(selected.detail.includes(`${d.sizeX} × ${d.sizeY} × ${choice.height}`));
    }
    if(d.kind==='half'){assert.equal(layers.length,1);assert.equal(layers[0].frame.selector.side,choice.side==='fore'?0:1);assert.equal(layers[0].frame.selector.direction,choice.direction);}
   }
   if(d.kind==='variable')assert.throws(()=>catalogPreviewLayers(content,row.id,undefined,{...initial,height:d.maximumHeight+1}));
   if(d.kind==='half')assert.throws(()=>catalogPreviewLayers(content,row.id,undefined,{...initial,color:99}));
  }
 }
});

Deno.test('half-voxel cursor geometry matches ExAV HVCursor halves and front edges',()=>{
 const c={x:16,y:8},rx=16,ry=8;
 // X-axis (East/West): NW parallelogram is back, SE parallelogram is fore.
 assert.deepEqual(halfVoxelPolygon(2,'back',c,rx,ry),[{x:0,y:8},{x:16,y:0},{x:24,y:4},{x:8,y:12}]);
 assert.deepEqual(halfVoxelPolygon(2,'fore',c,rx,ry),[{x:8,y:12},{x:24,y:4},{x:32,y:8},{x:16,y:16}]);
 assert.deepEqual(halfVoxelPolygon(6,'back',c,rx,ry),halfVoxelPolygon(2,'back',c,rx,ry));
 assert.deepEqual(halfVoxelPolygon(6,'fore',c,rx,ry),halfVoxelPolygon(2,'fore',c,rx,ry));
 // Y-axis (North/South): NE parallelogram is back, SW parallelogram is fore.
 assert.deepEqual(halfVoxelPolygon(0,'back',c,rx,ry),[{x:16,y:0},{x:32,y:8},{x:24,y:12},{x:8,y:4}]);
 assert.deepEqual(halfVoxelPolygon(0,'fore',c,rx,ry),[{x:8,y:4},{x:24,y:12},{x:16,y:16},{x:0,y:8}]);
 assert.deepEqual(halfVoxelPolygon(4,'back',c,rx,ry),halfVoxelPolygon(0,'back',c,rx,ry));
 assert.deepEqual(halfVoxelPolygon(4,'fore',c,rx,ry),halfVoxelPolygon(0,'fore',c,rx,ry));
 // Front edge endpoints belong to the half polygon for every (direction, side).
 for(const dir of [0,2,4,6] as const){
  for(const side of ['back','fore'] as const){
   const poly=halfVoxelPolygon(dir,side,c,rx,ry);
   const front=halfVoxelFrontEdge(dir,side,c,rx,ry);
   assert(poly.some(p=>p.x===front.a.x&&p.y===front.a.y),`dir=${dir} side=${side} a`);
   assert(poly.some(p=>p.x===front.b.x&&p.y===front.b.y),`dir=${dir} side=${side} b`);
  }
 }
 // Pointer quadrant splits match the X-axis (SW-NE) and Y-axis (NW-SE) diagonals.
 assert.equal(halfPointerSide(2,{x:10,y:5}),'back');
 assert.equal(halfPointerSide(2,{x:22,y:11}),'fore');
 assert.equal(halfPointerSide(0,{x:22,y:5}),'back');
 assert.equal(halfPointerSide(0,{x:10,y:11}),'fore');
});

Deno.test('half-voxel pointer targeting auto-pairs open half on place and picks pointed half on remove',async()=>{
 const {cityScene}=await import('./helpers/city-scene.ts');
 const halfDef=fixedCityDefinitions.find(d=>d.kind==='half')!;
 const id=halfDef.reference.recipeId;
 const s=cityScene();
 const loc={x:14,y:12,z:2};
 const base=cityCatalogChoice(id);
 // Empty tile preserves explicit user choice.
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'back',direction:2},'place',{x:22,y:11}),{side:'back',direction:2,color:0});
 // Add a single back-half facing East (direction 2).
 s.mixed!.city!.structures.push({
  id:'50',revision:'1',definition:halfDef.reference,location:loc,height:1,owned:true,
  subsidiary:{marketPrice:'2500000',totalLandValue:'0',profit:'0',lastValuation:'2500000',nextRepricingMinute:'100',book:'0'},
  halves:[{definition:halfDef.reference,side:'back',direction:2,color:0}],construction:[],
 });
 // Placing onto a 1-half tile auto-targets the open opposite half (fore) and preserves compatible axis (West=6 stays West=6).
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'back',direction:6},'place'),{side:'fore',direction:6,color:0});
 // Perpendicular facing (North=0) snaps to the existing half's compatible axis (East=2).
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'back',direction:0},'place'),{side:'fore',direction:2,color:0});
 // Removing from a 1-half tile targets the sole occupied half even if choice.side is fore.
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'fore',direction:0},'remove',{x:22,y:11}),{side:'back',direction:2,color:0});
 // Add the second half (fore, facing West=6).
 s.mixed!.city!.structures[0].halves.push({definition:halfDef.reference,side:'fore',direction:6,color:0});
 // Placing onto a full 2-half tile keeps explicit choice so the preview reports invalid placement.
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'back',direction:0},'place'),{side:'back',direction:0,color:0});
 // Removing from a 2-half tile picks back vs fore directly from the pointer's sub-tile half.
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'fore',direction:0},'remove',{x:10,y:5}),{side:'back',direction:2,color:0});
 assert.deepEqual(resolveHalfPointerSelection(s,loc,id,{...base,side:'back',direction:0},'remove',{x:22,y:11}),{side:'fore',direction:6,color:0});
});
