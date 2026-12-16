import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { compile } from 'json-schema-to-typescript';
import { readFile, writeFile } from 'node:fs/promises';
const schema = JSON.parse(await readFile(new URL('../../prototype/protocol/schema.json', import.meta.url), 'utf8'));
const output = new URL('../src/generated/contracts.ts', import.meta.url);
const generated = await compile(schema, 'GameDocument', {
  bannerComment: '/* Generated from prototype/protocol/schema.json. Run deno task generate:contracts. */',
  unreachableDefinitions: true,
});
if (process.argv.includes('--check')) {
  if (await readFile(output, 'utf8') !== generated) throw new Error('Generated contracts are stale. Run deno task generate:contracts.');
} else await writeFile(output, generated);

// Compact, exact terrain handler metadata. The full art catalog remains lazily loaded.
const catalogBytes = await readFile(new URL('../../src/FreeTrain.Online.Content/bundled-v2.json', import.meta.url));
const catalog = JSON.parse(catalogBytes.toString('utf8'));
const { createHash } = await import('node:crypto');
const packId = catalog.packId;
const definition = (id, recipeId = id) => ({ packId, contributionId: id, recipeId });
const terrain = {
  ruleset: 'terrain-state-1', contentVersion: 'terrain-content-1',
  requiredPacks: [{id:packId, version:catalog.version, catalogHash:createHash('sha256').update(catalogBytes).digest('hex')}],
  definitions: [{reference:definition('system:terrain/mountain','geometry:quarter-mountain-1'),kind:'mountain',treeSpriteCount:0,treeDensity:0,price:0},
    ...catalog.renderRecipes.filter(r=>['forest','terrace','creek'].includes(r.handler)).map(r=>({
      reference:definition(r.id),kind:r.handler==='forest'?'mountain':r.handler,
      treeSpriteCount:r.handler==='forest'?Number(r.fields.count):0,treeDensity:r.handler==='forest'?Number(r.fields.density):0,
      price:r.handler==='forest'?Number(r.fields.price):0,
    }))],
};
const terrainOutput = new URL('../src/generated/terrain-profile.json', import.meta.url);
const terrainJson = JSON.stringify(terrain,null,2)+'\n';
if(process.argv.includes('--check')) {
  if(await readFile(terrainOutput,'utf8')!==terrainJson)throw new Error('Generated terrain profile is stale.');
} else await writeFile(terrainOutput,terrainJson);

// Exact reviewed railway bindings, consumed by untrusted snapshot validation.
const railway={ruleset:'mixed-railway-1',contentVersion:'mixed-railway-content-1',requiredPacks:terrain.requiredPacks,
  trafficOwner:definition('system:traffic','geometry:traffic-components-1'),slopeOwner:definition('system:slope','geometry:eight-cell-slope-1'),bindings:[]};
const add=(id,handler,variant=-1)=>railway.bindings.push({reference:definition(id),handler,variant});
for(let i=0;i<60;i++)add(`system:pattern/${i}`,i<12?'normal':i<28?'junction':'slope',i);
add('system:pier','pier',0);
add('system:pier/slopeNE','pier',1);
for(let d=0;d<8;d+=2)for(let i=2;i<4;i++){const p=d/2*4+i;add(`system:pattern/slope-support-${p}`,'slopesupport',d+i-2);add(`system:pattern/underground-slope-support-${p}`,'slopewall',d+i-2);}
for(const [id,kind] of [['{874B8BFD-1EF4-4828-9C5A-D0EA1049D28D}','bridge'],['{7FD493FF-D6A7-4a13-A471-FB737641D8A0}','girder'],['{3E66FC7A-2B58-4182-8A8E-2D5A01BE78E5}','tunnel'],['{93481807-D998-46d7-B1BE-CB2B5D086D67}','garage']])add(id,kind);
for(const r of catalog.renderRecipes.filter(r=>['electric-pole','signal'].includes(r.handler)))add(r.id,r.handler==='signal'?'signal':'pole');
const crossing='{F4380415-A2F2-41d8-8FCD-ED25A470A84D}';
if(!catalog.contributions.some(c=>c.id===crossing&&c.type==='picture'&&c.pluginId==='system')||
   !catalog.renderRecipes.some(r=>r.id===crossing&&r.handler==='metadata'))throw new Error('Unavailable crossing state binding');
add(crossing,'crossing');
for(let i=0;i<4;i++)railway.bindings.push({reference:definition(`system:bridge-pier/${i}`,'{874B8BFD-1EF4-4828-9C5A-D0EA1049D28D}'),handler:'pier',variant:i+2});
// Source-bound stationary dimensions, prices and independent variant identities.
const groups={'レンガ橋脚':'Brick pier','コン橋脚':'Concrete pier','レンガ橋脚(側道付)':'Brick pier with side path','コン橋脚(側道付)':'Concrete pier with side path','コン橋脚(複合)':'Composite concrete pier','信号所':'Signal box'};
const counts={};
const stationary=catalog.contributions.filter(c=>c.type==='railStationary').map(c=>{
  const recipe=catalog.renderRecipes.find(r=>r.id===c.id),f=recipe.fields;
  const group=c.declaration.children.find(c=>c.tag==='group').text;
  if(!groups[group]||recipe.status!=='ready'||recipe.frames.some(f=>!['ready','invisible'].includes(f.status)))throw new Error('Unavailable stationary recipe/translation');
  const variant=counts[group]=(counts[group]??0)+1;
  const type={sizeX:f.size[0],sizeY:f.size[1],height:Number(f.height),price:Number(f.price)};
  railway.bindings.push({reference:definition(c.id),handler:'stationary',variant:-1,stationary:type});
  return {id:c.id,pluginId:c.pluginId,groupJa:group,groupEn:groups[group],variant,...type};
});
for(const r of catalog.renderRecipes.filter(r=>r.id.startsWith('system:construction/')))add(r.id,'constructionart');
// STRETCH-ROAD-CARS: DummyCar declarations bind the Traffic accessory slot.
// RailwayProfiles.Build adds them after stationary types, in catalog order.
const dummyCars=catalog.contributions.filter(c=>c.type==='DummyCar').map(c=>{
  const recipe=catalog.renderRecipes.find(r=>r.id===c.id);
  if(recipe?.handler!=='dummy-car'||recipe.status!=='ready'||recipe.frames.some(f=>f.status!=='ready'))throw new Error('Unavailable dummy car recipe: '+c.id);
  // A swatch per colour: the authored body colour (255,0,0) after its map.
  const swatches=Array.from({length:recipe.fields.colors},(_,color)=>{
    const effect=recipe.frames.find(f=>f.selector.color===color).effect;
    const map=effect.kind==='color-map'?effect.maps.find(m=>m.source.join()==='255,0,0'):undefined;
    return effect.kind==='simple'?[255,0,0]:map?.target??null;
  });
  railway.bindings.push({reference:definition(c.id),handler:'dummycar',variant:-1,colors:recipe.fields.colors});
  // original: a port-original plugin (content/original), whose names the client translates.
  return {reference:definition(c.id),pluginId:c.pluginId,original:catalog.original.plugins.some(p=>p.id===c.pluginId),name:recipe.fields.name,colors:recipe.fields.colors,swatches};
});
const roadCarsOutput=new URL('../src/generated/road-cars.json',import.meta.url),roadCarsJson=JSON.stringify(dummyCars,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(roadCarsOutput,'utf8')!==roadCarsJson)throw new Error('Generated road cars are stale.');}else await writeFile(roadCarsOutput,roadCarsJson);
const stationaryOutput=new URL('../src/generated/stationary-types.json',import.meta.url),stationaryJson=JSON.stringify(stationary,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(stationaryOutput,'utf8')!==stationaryJson)throw new Error('Generated stationary types are stale.');}else await writeFile(stationaryOutput,stationaryJson);
const railwayOutput=new URL('../src/generated/railway-profile.json',import.meta.url),railwayJson=JSON.stringify(railway,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(railwayOutput,'utf8')!==railwayJson)throw new Error('Generated railway profile is stale.');}else await writeFile(railwayOutput,railwayJson);

// Exact source overlay surfaces and alpha masks, independent of metadata recipes.
// Our content PNG writer emits RGBA8 with filter 0; reject any other encoding.
const { inflateSync }=await import('node:zlib');
const speedIcons={};
for(const [index,speed] of ['Low','Medium','Fast'].entries()){
  const asset=catalog.assets.find(a=>a.path===`trunk/plugins/SpeedLimit/${speed}SpeedIcon.bmp`);
  if(asset?.status!=='converted-surface')throw new Error('Missing speed-limit icon');
  const png=await readFile(new URL('../public'+asset.day.url,import.meta.url));
  if(createHash('sha256').update(png).digest('hex')!==asset.day.sha256||png[24]!==8||png[25]!==6)throw new Error('Invalid speed icon PNG');
  const chunks=[];
  for(let pos=8;pos<png.length;){const n=png.readUInt32BE(pos),kind=png.toString('ascii',pos+4,pos+8);if(kind==='IDAT')chunks.push(png.subarray(pos+8,pos+8+n));pos+=12+n;}
  const raw=inflateSync(Buffer.concat(chunks)),stride=asset.width*4+1;
  if(raw.length!==asset.height*stride)throw new Error('Invalid speed icon rows');
  const mask=Array.from({length:asset.height},(_,y)=>{
    if(raw[y*stride]!==0)throw new Error('Unexpected speed icon filter');
    return Array.from({length:asset.width},(_,x)=>raw[y*stride+1+x*4+3]?'1':'0').join('');
  });
  const id=`{CFC7C99B-4EDE-493B-9DD1-26863390290${index+1}}`;
  speedIcons[speed.toLowerCase()]={id,image:asset.day,width:asset.width,height:asset.height,mask};
}
const speedOutput=new URL('../src/generated/speed-limit-icons.json',import.meta.url),speedJson=JSON.stringify(speedIcons,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(speedOutput,'utf8')!==speedJson)throw new Error('Generated speed-limit icons are stale.');}else await writeFile(speedOutput,speedJson);

// Data-only stock identities for untrusted fleet reads; no pack activation.
const child=(e,tag)=>e.children.find(c=>c.tag===tag);
const carDefinitions=catalog.contributions.filter(c=>c.type==='trainCar');
const capacity=(id,seen=new Set())=>{
  if(seen.has(id))throw new Error('Cyclic car');seen.add(id);
  const c=carDefinitions.find(c=>c.id===id),e=c.declaration;
  if(c.implementation.name==='freetrain.contributions.train.ReverseTrainCarImpl')return capacity(child(e,'base').attributes.carRef,seen);
  return c.implementation.name==='freetrain.world.rail.cttrain.ColorTestTrainCar'?[0,0]:[Number(child(e,'capacity').text),Number(child(e,'seatedcapacity').text)];
};
const stockBinding=id=>({packId,version:catalog.version,catalogHash:terrain.requiredPacks[0].catalogHash,contributionId:id});
const fleet={colorTemplates:catalog.contributions.filter(c=>c.type==='colorMapTrainPicture').map(c=>definition(c.id)),requiredPacks:terrain.requiredPacks,cars:carDefinitions.map(c=>({reference:definition(c.id),normal:capacity(c.id)[0],seated:capacity(c.id)[1]})),
 trains:catalog.contributions.filter(c=>c.type==='train').map(c=>{
  const e=c.declaration,comp=child(e,'composition'),config=child(e,'config');
  let head=null,body=null,tail=null,patterns=[];
  if(comp){head=child(comp,'head')?.attributes.carRef??null;body=child(comp,'body')?.attributes.carRef??null;tail=child(comp,'tail')?.attributes.carRef??null;}
  else {
   const chars=Object.fromEntries(config.children.filter(c=>c.tag==='car').map(c=>[c.attributes.char,c.attributes.ref]));
   patterns=config.children.filter(c=>c.tag==='composition').map(c=>[...c.text.replace(/\s/gu,'')].map(c=>chars[c]));
  }
  return {binding:stockBinding(c.id),pricePerCar:Number(child(e,'price').text),head,body,tail,patterns};
 }),providers:catalog.contributions.filter(c=>c.type==='trainController'&&c.implementation.name==='freetrain.world.rail.tattc.TATTrainControllerPlugIn').map(c=>({binding:stockBinding(c.id),kind:'timetable'}))};
const fleetOutput=new URL('../src/generated/fleet-profile.json',import.meta.url),fleetJson=JSON.stringify(fleet,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(fleetOutput,'utf8')!==fleetJson)throw new Error('Generated fleet profile is stale.');}else await writeFile(fleetOutput,fleetJson);

// Source presentation is kept separate from exact runtime bindings and admission.
const stockCatalog=catalog.contributions.filter(c=>c.type==='train').map(c=>{
  const e=c.declaration,stock=fleet.trains.find(t=>t.binding.contributionId===c.id);
  const fields=Object.fromEntries(['company','type','name','author','description'].map(key=>[key,child(e,key)?.text??'']));
  const speed=child(e,'speed').text,minutes=({slow:4,medium:3,fast:2,superb:1})[speed]??Number(speed);
  const lengths=Array.from({length:100},(_,i)=>i+1).filter(n=>(stock.body||stock.patterns.some(p=>p.length===n))&&stock.pricePerCar*n<=2147483647);
  return {id:c.id,pluginId:c.pluginId,binding:stock.binding,...fields,minutes,fare:Number(child(e,'fare').text),amenity:Math.max(50,Math.min(200,Number(child(e,'amenity').text))),lengths};
});
const stockOutput=new URL('../src/generated/stock-catalog.json',import.meta.url),stockJson=JSON.stringify(stockCatalog,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(stockOutput,'utf8')!==stockJson)throw new Error('Generated stock catalog is stale.');}else await writeFile(stockOutput,stockJson);

// P8-13 stock market names in manifest load order; economics stay server-side (P8-14).
const market=catalog.stockMarket;
const marketDescriptions=(prefix,rows)=>rows.flatMap((a,k)=>a.kind==='action'
  ?(a.description===null?[]:[{key:`${prefix}/${k}/description`,text:a.description}])
  :a.branches.flatMap((b,i)=>marketDescriptions(`${prefix}/${k}/branches/${i}/actions`,b.actions)));
const stockMarket={binding:terrain.requiredPacks[0],
  businessTypes:market.businessTypes.map(t=>({id:t.id,name:t.name})),
  companies:market.companies.map(c=>({id:c.id,name:c.name,type:c.type})),
  events:market.events.map(e=>({id:e.id,frequency:e.frequency,descriptions:marketDescriptions(`event/${e.id}/actions`,e.actions)}))};
const marketOutput=new URL('../src/generated/stock-market.json',import.meta.url),marketJson=JSON.stringify(stockMarket,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(marketOutput,'utf8')!==marketJson)throw new Error('Generated stock market catalog is stale.');}else await writeFile(marketOutput,marketJson);

// Station geometry admission data; no tool activation or rendering fallback.
const stationProfile={definitions:catalog.contributions.filter(c=>c.type==='station').map(c=>{
 const f=catalog.renderRecipes.find(r=>r.id===c.id).fields;
 return {reference:definition(c.id),sizeX:f.size[0],sizeY:f.size[1],height:Number(f.height)};
}),bells:catalog.contributions.filter(c=>c.type==='trainDepartureBell').map(c=>definition(c.id))};
const stationOutput=new URL('../src/generated/station-profile.json',import.meta.url),stationJson=JSON.stringify(stationProfile,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(stationOutput,'utf8')!==stationJson)throw new Error('Generated station profile is stale.');}else await writeFile(stationOutput,stationJson);

// P7 city admission consumes the same pinned declarations as CityProfiles.
// P8-17: the soccer stadium's anonymous FixedSizeStructureContribution.
const isStadium=c=>c.type==='anonymous'&&c.implementation?.name==='freetrain.world.soccerstadium.StructureContributionImpl';
const cityContributions=catalog.contributions.filter(c=>['commercial','varHeightBuilding','HalfVoxelStructure','land','road'].includes(c.type)||isStadium(c));
const popNode=n=>{
 // PopulationImpl starts populs/enters at 10/10 (PopulationBindings).
 if(child(n,'class').attributes.name==='freetrain.world.soccerstadium.PopulationImpl')return {kind:'StadiumPopulation',base:10,factor:1,entering:10,children:[],tables:[]};
 const kind=child(n,'class').attributes.name.replace('freetrain.contributions.population.','');
 return {kind,base:kind==='CombinationPopulation'?0:Number(child(n,'base').text),factor:1,entering:0,
  children:kind==='CombinationPopulation'?n.children.filter(c=>c.tag==='population').map(popNode):[],tables:[]};
};
const city={requiredPacks:terrain.requiredPacks,propertyDefinition:definition('system:land-property'),fenceHostDefinition:definition('system:fence-dummy','geometry:fence-dummy-1'),
 structures:cityContributions.filter(c=>['commercial','varHeightBuilding','HalfVoxelStructure'].includes(c.type)||isStadium(c)).map(c=>{
  const e=c.declaration,r=catalog.renderRecipes.find(r=>r.id===c.id),f=r.fields;
  const kind=isStadium(c)?'stadium':({commercial:'fixed',varHeightBuilding:'variable',HalfVoxelStructure:'half'})[c.type];
  const integer=(tag,fallback)=>Number(child(e,tag)?.text??fallback),size=(child(e,'size')?.text??'1,1').split(',').map(Number);
  return {reference:definition(c.id),kind,sizeX:size[0],sizeY:size[1],minimumHeight:integer(kind==='variable'?'minHeight':'height',1),
   maximumHeight:integer(kind==='variable'?'maxHeight':'height',1),unitPrice:String(child(e,'price')?.text??'0'),
   population:child(e,'population')?popNode(child(e,'population')):null,computerCannotBuild:!!child(e,'computerCannotBuild'),
   halfVariants:kind==='half'?r.frames.map(f=>({...f.selector,side:1-f.selector.side})):[],...(kind==='stadium'?{capacity:integer('capacity',0)}:{})};
 }),ground:cityContributions.filter(c=>c.type==='land').map(c=>{
  const e=c.declaration,r=catalog.renderRecipes.find(r=>r.id===c.id),grid=(child(e,'grid')?.text??'1,1').split(',').map(Number);
  return {reference:definition(c.id),handler:r.handler,selections:r.handler==='random-land'?r.fields.lands.map(id=>definition(id)):[],price:String(child(e,'price')?.text??'0'),gridX:grid[0],gridY:grid[1],
   population:child(e,'population')?popNode(child(e,'population')):null,computerCannotBuild:!!child(e,'computerCannotBuild'),remover:c.implementation.name.endsWith('FenceRemover')};
 }),roads:cityContributions.filter(c=>c.type==='road').map(c=>definition(c.id)),
 // RoadAccessory/DummyCar factories and temporary Roads menus; CityProfiles fails closed on road accessory instances.
 roadExtensions:[['roadAccessory','freetrain.world.road.accessory'],['DummyCar','freetrain.world.road.dummycar']].map(([type,ns])=>{
  const factory=catalog.factories.filter(c=>c.type==='contribution'&&child(c.declaration,'name')?.text===type&&
   child(c.declaration,'implementation')?.attributes.name===`${ns}.${type==='roadAccessory'?'RoadAccessory':'DummyCar'}Contribution`);
  const menu=catalog.contributions.filter(c=>c.type==='menu'&&child(c.declaration,'class')?.attributes.name===`${ns}.MenuContributionImpl`);
  const definitions=catalog.contributions.filter(c=>c.type===type).map(c=>definition(c.id));
  if(factory.length!==1||menu.length!==1)throw new Error('Road extension registration changed: '+type);
  // DummyCar instances bind the accessory slot (STRETCH-ROAD-CARS); road accessories still lack a binding.
  if(definitions.length&&type!=='DummyCar')throw new Error('Road extension definitions lack an implemented binding: '+type);
  return {sourceType:type,factoryId:factory[0].id,menu:definition(menu[0].id),definitions};
 })};
const cityOutput=new URL('../src/generated/city-profile.json',import.meta.url),cityJson=JSON.stringify(city,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(cityOutput,'utf8')!==cityJson)throw new Error('Generated city profile is stale.');}else await writeFile(cityOutput,cityJson);

// Portable source crop accommodations retain their own pinned sheet provenance.
execFileSync('python3', [fileURLToPath(new URL('../../scripts/variable-city-art.py', import.meta.url)), ...(process.argv.includes('--check') ? ['--check'] : [])], {stdio:'inherit'});

// LandPropertyVoxel's exact 32x16 SimpleSprite, with verified alpha masks.
async function preparedAlpha(media, width, height) {
 const png=await readFile(new URL('../public'+media.url,import.meta.url));
 if(createHash('sha256').update(png).digest('hex')!==media.sha256||png.readUInt32BE(16)!==width||
    png.readUInt32BE(20)!==height||png[24]!==8||png[25]!==6)throw new Error('Invalid prepared PNG: '+media.url);
 const chunks=[];
 for(let pos=8;pos<png.length;){const n=png.readUInt32BE(pos);if(png.toString('ascii',pos+4,pos+8)==='IDAT')chunks.push(png.subarray(pos+8,pos+8+n));pos+=12+n;}
 const raw=inflateSync(Buffer.concat(chunks)),stride=width*4+1;
 if(raw.length!==height*stride)throw new Error('Invalid prepared pixels: '+media.url);
 return Array.from({length:height},(_,y)=>{
  if(raw[y*stride]!==0)throw new Error('Invalid prepared PNG filter: '+media.url);
  return Array.from({length:width},(_,x)=>raw[y*stride+1+x*4+3]?'1':'0').join('');
 });
}
const landAsset=catalog.assets.find(a=>a.path==='trunk/plugins/system/LandProperty.bmp');
if(landAsset?.status!=='converted-surface'||landAsset.width!==32||landAsset.height!==16)throw new Error('Unavailable land property art');
const landMasks={},landSets={},landFrameMasks={};
for(const mode of ['day','night']){
 const media=landAsset[mode],rows=await preparedAlpha(media,32,16);
 const mask=createHash('sha256').update(rows.join('\n')).digest('hex');landMasks[mask]=rows;
 for(const season of ['spring','summer','autumn','winter']){const key=season+'/'+mode;landSets[key]={image:media,width:32,height:16,sourcePath:landAsset.path};landFrameMasks[key]=mask;}
}
const landArt={sourceRevision:catalog.source.revision,sets:landSets,masks:landMasks,frameMasks:landFrameMasks};
const landArtPath=new URL('../src/generated/land-property-art.json',import.meta.url),landArtText=JSON.stringify(landArt,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(landArtPath,'utf8')!==landArtText)throw new Error('Stale property art');}else await writeFile(landArtPath,landArtText);

// RRCrossing constructs its sprites directly from this registered picture.
// Keep presentation-only crops out of the canonical pack identity.
const crossingPicture=catalog.pictures.find(p=>p.id===crossing);
const crossingAsset=catalog.assets.find(a=>a.path==='trunk/plugins/system/crossing.bmp');
if(crossingAsset?.width!==128||crossingAsset.height!==104||crossingPicture?.status!=='prepared-picture')
 throw new Error('Unavailable crossing art');
const crossingSets={},crossingMasks={},crossingFrames=[],crossingAlpha=new Map();
for(const variant of crossingPicture.variants)for(const mode of ['day','night']){
 const {image,path}=variant[mode];
 if(path!==crossingAsset.path||image.sha256!==crossingAsset[mode].sha256)throw new Error('Crossing art provenance changed');
 if(!crossingAlpha.has(image.sha256))crossingAlpha.set(image.sha256,await preparedAlpha(image,128,104));
 crossingSets[variant.season+'/'+mode]={image,width:128,height:104,sourcePath:path};
}
for(const axis of [0,1])for(const front of [false,true])for(const state of [0,1,2,3]){
 const x=32*((axis===0?2:0)+(front?0:1)),y=24*state+(state===0?0:8),height=state===0?32:24;
 const masks={};
 for(const [key,{image}] of Object.entries(crossingSets)){
  const rows=crossingAlpha.get(image.sha256).slice(y,y+height).map(row=>row.slice(x,x+32));
  const hash=createHash('sha256').update(rows.join('\n')).digest('hex');
  crossingMasks[hash]=rows;
  masks[key]=hash;
 }
 crossingFrames.push({key:`${axis}/${front?'front':'rear'}/${state}`, pictureId:crossing, rectangle:[x,y,32,height],
  anchor:[0,state===0?16:8],cell:[0,0,0],stage:front?50:10,selector:{axis,state},status:'ready',
  surfaceSet:crossing,baseSurfaceSet:crossing,masks});
}
const crossingArt={sourceRevision:catalog.source.revision,sets:crossingSets,masks:crossingMasks,frames:crossingFrames};
const crossingArtPath=new URL('../src/generated/crossing-art.json',import.meta.url),crossingArtText=JSON.stringify(crossingArt,null,2)+'\n';
if(process.argv.includes('--check')){
 if(await readFile(crossingArtPath,'utf8')!==crossingArtText)throw new Error('Stale crossing art');
}else await writeFile(crossingArtPath,crossingArtText);

// P9-13: PluginListDialog shows each plugin's <homepage> and <version>, which the catalog does not carry.
// Read them from the pinned manifests as Plugin.cs does (InnerText; a missing <version> is ""), each
// manifest checked against the source index, plus the owner-excluded plugins' source titles.
const bundledReview=JSON.parse(await readFile(new URL('../../content/bundled-v2/review.json',import.meta.url),'utf8'));
const sourceIndex=JSON.parse(await readFile(new URL('../../content/bundled-v2/source-index.json',import.meta.url),'utf8'));
const indexed=new Map(sourceIndex.files.map(f=>[f.path,f.sha256]));
const xmlText=text=>text.replace(/<[^>]*>/g,'').replace(/&(lt|gt|amp|quot|apos|#\d+|#x[0-9a-f]+);/gi,(_,e)=>
 ({lt:'<',gt:'>',amp:'&',quot:'"',apos:"'"})[e.toLowerCase()]??String.fromCodePoint(e[1].toLowerCase()==='x'?parseInt(e.slice(2),16):Number(e.slice(1))));
const element=(xml,tag)=>{const m=xml.match(new RegExp(`<${tag}>([\\s\\S]*?)</${tag}>`));return m?xmlText(m[1]):undefined;};
const manifestRows=[];
for(const p of bundledReview.plugins){
 const bytes=await readFile(new URL('../../content/bundled-v2/source/'+p.path,import.meta.url));
 if(createHash('sha256').update(bytes).digest('hex')!==indexed.get(p.path))throw new Error('Plugin manifest differs from the source index: '+p.path);
 // root.SelectSingleNode: only the manifest's own children, never a contribution's <author> or <name>.
 const xml=bytes.toString('utf8').replace(/<contribution\b[\s\S]*?<\/contribution>/g,''),title=element(xml,'title'),homepage=element(xml,'homepage');
 if(title!==p.title||(element(xml,'author')??'')!==p.author||homepage===undefined)throw new Error('Plugin manifest metadata changed: '+p.path);
 manifestRows.push({id:p.id,homepage,version:element(xml,'version')??''});
}
// Port-original plugins (content/original) are checked against the catalog's own file hashes.
for(const p of catalog.plugins.filter(p=>p.path.startsWith('original/'))){
 const record=catalog.original.files.find(f=>f.path===p.path);
 const bytes=await readFile(new URL('../../content/'+p.path,import.meta.url));
 if(!record||createHash('sha256').update(bytes).digest('hex')!==record.sha256)throw new Error('Original manifest differs from the catalog: '+p.path);
 const xml=bytes.toString('utf8').replace(/<contribution\b[\s\S]*?<\/contribution>/g,''),homepage=element(xml,'homepage');
 if(element(xml,'title')!==p.title||(element(xml,'author')??'')!==p.author||homepage===undefined)throw new Error('Plugin manifest metadata changed: '+p.path);
 manifestRows.push({id:p.id,homepage,version:element(xml,'version')??''});
}
const excludedPlugins=[...new Set(catalog.excluded.map(e=>e.pluginId))].map(id=>{
 const p=bundledReview.plugins.find(x=>x.id===id);
 if(!p||p.scope!=='excluded'||catalog.plugins.some(x=>x.id===id))throw new Error('Unexpected excluded plugin '+id);
 return {id,title:p.title,author:p.author,reason:catalog.excluded.find(e=>e.pluginId===id).reason};
});
if(catalog.plugins.some(p=>!manifestRows.some(r=>r.id===p.id)))throw new Error('A selected plugin has no manifest');
const pluginManifests={packId,version:catalog.version,sourceRevision:catalog.source.revision,engineVersion:catalog.source.engineVersion,
 plugins:manifestRows,excluded:excludedPlugins};
const manifestsOutput=new URL('../src/generated/plugin-manifests.json',import.meta.url),manifestsJson=JSON.stringify(pluginManifests,null,2)+'\n';
if(process.argv.includes('--check')){if(await readFile(manifestsOutput,'utf8')!==manifestsJson)throw new Error('Generated plugin manifests are stale.');}else await writeFile(manifestsOutput,manifestsJson);

execFileSync('python3', [fileURLToPath(new URL('../../scripts/static-ground-art.py', import.meta.url)), ...(process.argv.includes('--check') ? ['--check'] : [])], {stdio:'inherit'});
