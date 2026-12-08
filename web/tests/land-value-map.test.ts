// Land value inspection heatmap: fixed band scale, overlay reuse, wire parsing and the
// structure-free terrain scene painted while the Land value inspection panel is open.
import assert from 'node:assert/strict';
import {variableCityArt} from '../src/lib/variable-city-art.ts';
import {cityScene,addCity,fixedDefinitions} from './helpers/city-scene.ts';
import {addRail} from './helpers/station-scene.ts';
import {TerrainScene} from '../src/lib/terrain-renderer.ts';
import {RecipeImageCache,type RenderCatalog,type Variant} from '../src/lib/content-recipes.ts';
import {landValueBand,landValueColors,landValueHex,landValueLegend,landValueOverlay,landValueShade,landValueThresholds} from '../src/lib/land-value-map.ts';
import {parseLandValueMap} from '../src/lib/protocol.ts';
import {messages} from '../src/lib/localization.ts';
import type {LandValueMap} from '../src/generated/contracts.ts';

const catalog=variableCityArt(JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json',import.meta.url))) as RenderCatalog);
const day:Variant={season:'spring',night:false};
const images=()=>new RecipeImageCache(async media=>{const b=Object.values(catalog.surfaceSets).flatMap(Object.values).find(b=>b.image.url===media.url)!;return {image:{} as CanvasImageSource,width:b.width,height:b.height};});
const fixture=JSON.parse(await Deno.readTextFile(new URL('../../prototype/protocol/fixtures/land-value-map.json',import.meta.url))) as LandValueMap;
const map=(width:number,height:number,value:(i:number)=>number,minute='1'):LandValueMap=>({query:{expectedWorldEpoch:'1'},observedRevision:'1',observedMinute:minute,
  horizontalSize:width,verticalSize:height,values:Array.from({length:width*height},(_,i)=>value(i))});

Deno.test('the fixed scale bands steady-state values from unvalued land to a major hub core', () => {
  assert.deepEqual([0,10,20,30,50,60,140,150,270,280,350,360,470,100000].map(landValueBand),[0,1,1,2,2,3,4,5,6,7,7,8,8,8]);
  assert.equal(landValueColors.length,landValueThresholds.length+1);
  const legend=landValueLegend();
  assert.deepEqual(legend.map(r=>[r.min,r.max]),[[0,0],[10,20],[30,50],[60,90],[100,140],[150,200],[210,270],[280,350],[360,undefined]]);
  // Contiguous over multiples of ten, and every band is visibly darker than the one before.
  for(let i=1;i<legend.length-1;i++)assert.equal(legend[i].max!+10,legend[i+1].min);
  const luminance=(rgb:readonly number[])=>.2126*rgb[0]+.7152*rgb[1]+.0722*rgb[2];
  for(let i=1;i<landValueColors.length;i++)assert(luminance(landValueColors[i])<luminance(landValueColors[i-1]),String(i));
});

Deno.test('slopes are lit like mountain faces and flat ground keeps the band color', () => {
  assert.equal(landValueShade(4),landValueHex(4));
  assert.equal(landValueShade(4,{ne:0,se:0,sw:0,nw:0}),landValueHex(4));
  const facing=landValueShade(4,{ne:0,se:0,sw:0,nw:4}),away=landValueShade(4,{ne:0,se:4,sw:0,nw:0});
  assert.notEqual(facing,away);assert.match(facing,/^#[0-9a-f]{6}$/);
});

Deno.test('an overlay is reused while no band changes, so the scene is not rebuilt', () => {
  const first=landValueOverlay(map(2,2,i=>i*10));
  assert.deepEqual([...first.bands],[0,1,1,2]);
  assert.equal(landValueOverlay(map(2,2,i=>i===3?50:i*10,'2'),first),first);
  const changed=landValueOverlay(map(2,2,i=>i===3?60:i*10,'3'),first);
  assert.notEqual(changed,first);assert.notEqual(changed.key,first.key);assert.deepEqual([...changed.bands],[0,1,1,3]);
});

Deno.test('land value maps parse only with one multiple of ten per column', () => {
  assert.deepEqual(parseLandValueMap(structuredClone(fixture)).values,[0,10,60,150,360,470]);
  assert.throws(()=>parseLandValueMap({...structuredClone(fixture),values:[0,10,60]}));
  assert.throws(()=>parseLandValueMap({...structuredClone(fixture),values:[0,10,60,150,360,475]}));
  assert.throws(()=>parseLandValueMap({...structuredClone(fixture),values:[0,10,60,150,360,-10]}));
  assert.throws(()=>parseLandValueMap({...structuredClone(fixture),extra:true}));
});

Deno.test('the heatmap scene drops structures and paints every ground column by band', async () => {
  const s=cityScene(),railId=addRail(s,30,50);addCity(s,fixedDefinitions.find(d=>d.sizeX===2&&d.sizeY===2)!);
  const {width,height}=s.map,cache=images();
  const normal=await TerrainScene.prepare(s,catalog,cache,day,31);
  assert(normal.operations.some(o=>o.target.id===railId));assert(normal.operations.some(o=>o.target.kind==='building'));
  const heat=landValueOverlay(map(width,height,i=>i%2?150:0));
  const scene=await TerrainScene.prepare(s,catalog,cache,day,31,normal,heat);
  assert(scene.operations.every(o=>o.target.kind==='terrain'),'only terrain remains');
  assert(scene.operations.every(o=>o.target.kind!=='terrain'||!['forest','creek'].includes(o.target.surface)),'no terrain cover');
  const fills=scene.operations.filter(o=>'points' in o&&o.target.kind==='terrain'&&o.target.surface==='ground'&&o.points.length===4);
  assert.equal(fills.length,width*height,'one filled diamond per column on this flat world');
  assert.deepEqual(new Set(fills.map(o=>'color' in o&&o.color)),new Set([landValueHex(0),landValueHex(5)]));
  // Switching between the normal and heatmap scenes is a full rebuild.
  assert.equal(scene.changedColumns(normal),undefined);
  // A band change repaints only that column; an unchanged overlay repaints nothing.
  const bands=heat.bands.slice();bands[7]=8;
  const next=await TerrainScene.prepare(s,catalog,cache,day,31,scene,{...heat,bands,key:'next'});
  assert.deepEqual(next.changedColumns(scene),[7]);
  assert.deepEqual((await TerrainScene.prepare(s,catalog,cache,day,31,next,{...heat,bands,key:'again'})).changedColumns(next),[]);
  await assert.rejects(TerrainScene.prepare(s,catalog,cache,day,31,undefined,landValueOverlay(map(2,2,()=>0))));
});

Deno.test('the heatmap legend uses reviewed English and Japanese wording', () => {
  for(const key of ['landValueLegend','landValueLegendNone'] as const)
    if(!messages.en[key]?.trim()||!messages.ja[key]?.trim()||messages.en[key]===messages.ja[key])throw new Error('Missing or untranslated '+key);
});
