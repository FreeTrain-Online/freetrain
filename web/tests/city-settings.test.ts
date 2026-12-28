import assert from 'node:assert/strict';
import {citySettingFields,citySettingIssue,citySettingsDraft,currentCitySettings,defaultCitySettings,formatCitySetting,loadCityPreset,
 parseCitySetting,sameCitySettings,saveCityPreset,validateCitySettings,cityPresetKey} from '../src/lib/city-settings.ts';
import type {CitySettingField} from '../src/lib/city-settings.ts';
import {messages} from '../src/lib/localization.ts';

const fixtures=JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/city-fixtures.json',import.meta.url)));
const fieldOf:Record<string,CitySettingField[]>={cadence:['updateFrequencyHours'],maxPricePower:['maximumPricePower'],float:['alpha'],
 powerAtZero:['populationPower','landValuePower'],finite:['landPriceScale']};

Deno.test('client admission mirrors every state-independent reviewed settings fixture',()=>{
 let checked=0;
 for(const c of fixtures.groups.settings.cases){
  const fields=fieldOf[c.input.kind];if(!fields)continue; // amp is a server-side context bound
  const value=typeof c.input.value==='string'?Number(c.input.value):c.input.value;
  for(const f of fields){assert.equal(citySettingIssue(f,value)??null,c.expected.reason,c.id);checked++;}
  // Text entry reaches the same reason: NaN/Infinity are text, never JSON numbers.
  if(typeof c.input.value==='string'){const parsed=parseCitySetting(fields[0],c.input.value);assert.equal('reason' in parsed&&parsed.reason,'nonfinite',c.id);}
 }
 assert.equal(checked,17);
});

Deno.test('defaults and exact float32 text round-trip without the source two-decimal rounding',()=>{
 assert.equal(defaultCitySettings.landValuePower,0.30000001192092896);
 const draft=citySettingsDraft(defaultCitySettings);
 assert.deepEqual({alpha:draft.alpha,diffusion:draft.diffusion,bareConductivity:draft.bareConductivity,landValuePower:draft.landValuePower,updateFrequencyHours:draft.updateFrequencyHours},
  {alpha:'0.24',diffusion:'0.99',bareConductivity:'0.8',landValuePower:'0.30000001192092896',updateFrequencyHours:'10'});
 const result=validateCitySettings(draft);
 assert(result.values&&sameCitySettings({...result.values,cityRoads:true,balancedGrowth:true},defaultCitySettings));
 for(const f of citySettingFields)assert.equal(Math.fround(result.values![f])===result.values![f]||!['alpha','diffusion','bareConductivity'].includes(f),true);
 assert.equal(formatCitySetting('alpha',Math.fround(0.123456789)),'0.12345679');
 assert.deepEqual(currentCitySettings(undefined),defaultCitySettings);
 const read={mixed:{city:{settings:{...defaultCitySettings,populationBase:10,alpha:0.24,diffusion:0.99,bareConductivity:0.8}}}} as never;
 assert(sameCitySettings(currentCitySettings(read),defaultCitySettings));
});

Deno.test('text parsing rejects grouping, empty, fractional cadence and out-of-range values with field reasons',()=>{
 const cases:[CitySettingField,string,string|number][]=[['landPriceScale','1,5','invalid-number'],['landPriceScale','','invalid-number'],['landPriceScale',' 1.5 ',1.5],
  ['landPriceScale','.5',0.5],['landPriceScale','1e3',1000],['landPriceScale','1e400','nonfinite'],['alpha','1e39',1e39],['alpha','-Infinity','nonfinite'],
  ['updateFrequencyHours','4',4],['updateFrequencyHours','4.5','nonpositive-or-noninteger-cadence'],['updateFrequencyHours','abc','invalid-number'],
  ['updateFrequencyHours','0',0],['maximumPricePower','0',0],['populationPower','-0.5',-0.5]];
 for(const [f,text,expected] of cases){const r=parseCitySetting(f,text);assert.deepEqual('reason' in r?r.reason:r.value,expected,`${f} ${text}`);}
 const draft={...citySettingsDraft(defaultCitySettings),updateFrequencyHours:'0',maximumPricePower:'1e-320',populationPower:'-1',alpha:'x'};
 assert.deepEqual(validateCitySettings(draft),{issues:{alpha:'invalid-number',updateFrequencyHours:'nonpositive-or-noninteger-cadence',
  maximumPricePower:'invalid-reciprocal-power',populationPower:'nonfinite-power-at-zero'}});
 assert.equal(citySettingIssue('updateFrequencyHours',2147483648),'outside-Int32');
 assert.equal(citySettingIssue('alpha',1e39),'outside-float32');
 assert.equal(validateCitySettings({...citySettingsDraft(defaultCitySettings),alpha:'0.1'}).values?.alpha,Math.fround(0.1));
 assert.equal(citySettingIssue('replacementFactor',1e100),undefined); // no invented balancing cap
});

Deno.test('the growth switch reads absent as enabled and takes part in comparison',()=>{
 assert.equal(defaultCitySettings.growthEnabled,true);
 const settings={...defaultCitySettings,populationBase:10};
 assert.equal(currentCitySettings({mixed:{city:{settings:{...settings,growthEnabled:undefined}}}} as never).growthEnabled,true);
 const paused=currentCitySettings({mixed:{city:{settings:{...settings,growthEnabled:false}}}} as never);
 assert.equal(paused.growthEnabled,false);
 assert(!sameCitySettings(paused,defaultCitySettings));
 assert(sameCitySettings({...defaultCitySettings,growthEnabled:undefined},defaultCitySettings));
 assert(!citySettingFields.includes('growthEnabled' as never));
});

Deno.test('the city road switch is on for a world without a city, absent means off, and it takes part in comparison',()=>{
 assert.equal(currentCitySettings(undefined).cityRoads,true);assert.equal(currentCitySettings(undefined).balancedGrowth,true);
 const {cityRoads:_,balancedGrowth:_balanced,...settings}={...defaultCitySettings,populationBase:10};
 const old=currentCitySettings({mixed:{city:{settings}}} as never);
 assert.equal(old.cityRoads,false);assert.equal(old.balancedGrowth,false);
 assert.equal(currentCitySettings({mixed:{city:{settings:{...settings,cityRoads:true}}}} as never).cityRoads,true);
 assert.equal(currentCitySettings({mixed:{city:{settings:{...settings,balancedGrowth:true}}}} as never).balancedGrowth,true);
 assert(!sameCitySettings({...old,balancedGrowth:true},old));
 assert(!sameCitySettings(old,defaultCitySettings));
 assert(sameCitySettings({...old,cityRoads:undefined},old));
 assert(!citySettingFields.includes('cityRoads' as never));assert(!citySettingFields.includes('balancedGrowth' as never));
});

Deno.test('local presets are browser-only, validated on load and never partial',()=>{
 const store=new Map<string,string>(),storage={getItem:(k:string)=>store.get(k)??null,setItem:(k:string,v:string)=>{store.set(k,v);}};
 assert.equal(loadCityPreset(storage),undefined);
 // Presets hold the eleven values only, never the switches.
 const {growthEnabled:_,cityRoads:_roads,balancedGrowth:_balanced,...values}={...defaultCitySettings,landPriceScale:3,updateFrequencyHours:4};
 saveCityPreset(storage,{...values,growthEnabled:false,cityRoads:true,balancedGrowth:true});assert.deepEqual(loadCityPreset(storage),values);
 for(const bad of ['{',JSON.stringify({...values,updateFrequencyHours:0}),JSON.stringify({...values,extra:1}),JSON.stringify({landPriceScale:3}),'[]','null'])
  {store.set(cityPresetKey,bad);assert.equal(loadCityPreset(storage),undefined,bad);}
});

Deno.test('every field, group and reason has English and Japanese wording',()=>{
 for(const locale of ['en','ja'] as const){
  const t=messages[locale] as Record<string,string>;
  for(const f of citySettingFields){const c=f[0].toUpperCase()+f.slice(1);for(const p of ['developmentField','developmentTip','developmentEffect'])assert(t[p+c]?.trim(),`${locale} ${p}${c}`);}
 }
 assert.equal(messages.ja.developmentFieldUpdateFrequencyHours,'地価上昇補正係数 (>= 0, 整数)');
 assert.equal(messages.ja.developmentSettings,'発展パラメータ調整');
});
