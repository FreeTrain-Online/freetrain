// P7-28 DevelopConfigure fields, from ExAV 883cf7d DevelopConfigure.cs.
// The server is authoritative: these checks mirror its state-independent
// admission so field errors appear before Apply. Context checks (current land
// values, diffusion, pickPlace bounds, strengths) are server-only.
import type {CitySettingsValues} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';

// growthEnabled is not an ExAV field: the owner-requested "Enable city growth"
// switch. cityRoads ("Let the city build roads") and balancedGrowth ("Balance which
// buildings appear") are not ExAV either. They are checkboxes, not text boxes, and
// presets do not carry them.
export type CityRule = 'growthEnabled'|'cityRoads'|'balancedGrowth';
export type CitySettingField = Exclude<keyof CitySettingsValues,CityRule>;
export type CitySettingReason = 'invalid-number'|'nonfinite'|'outside-float32'|'nonpositive-or-noninteger-cadence'|'outside-Int32'|
 'invalid-reciprocal-power'|'nonfinite-power-at-zero';
// Source group boxes and their top-to-bottom order.
export const citySettingGroups = [
 {id:'landValue',fields:['bareConductivity','diffusion','alpha','updateFrequencyHours','landValuePower']},
 {id:'development',fields:['populationPower','populationScale','strengthDiffusion']},
 {id:'price',fields:['landPriceScale','maximumPricePower','replacementFactor']},
] as const satisfies readonly {id:string;fields:readonly CitySettingField[]}[];
// Source Apply order, also the wire order.
export const citySettingFields:readonly CitySettingField[]=['landPriceScale','maximumPricePower','strengthDiffusion','replacementFactor',
 'populationScale','populationPower','alpha','updateFrequencyHours','landValuePower','diffusion','bareConductivity'];
const float32=new Set<CitySettingField>(['alpha','diffusion','bareConductivity']);
// Static source defaults: Single statics are widened exactly (0.24f, 0.99f, 0.8f, 0.3f).
// They apply while a world has no city yet; a new city starts with every switch on.
export const defaultCitySettings:CitySettingsValues=Object.freeze({landPriceScale:1,maximumPricePower:0.2,strengthDiffusion:0.2,
 replacementFactor:2.5,populationScale:0.1,populationPower:1,alpha:Math.fround(0.24),updateFrequencyHours:10,
 landValuePower:Math.fround(0.3),diffusion:Math.fround(0.99),bareConductivity:Math.fround(0.8),growthEnabled:true,cityRoads:true,balancedGrowth:true});

export function currentCitySettings(read:ReadState|undefined):CitySettingsValues {
 const s=read?.mixed?.city?.settings;
 if(!s)return {...defaultCitySettings};
 // Snapshots write Single fields as float text (0.24); compare and send the float32 value.
 // They write growthEnabled only when false (absent means enabled), the other switches only when true (absent means off).
 return {...Object.fromEntries(citySettingFields.map(f=>[f,float32.has(f)?Math.fround(s[f]):s[f]])),growthEnabled:s.growthEnabled??true,cityRoads:s.cityRoads??false,balancedGrowth:s.balancedGrowth??false} as CitySettingsValues;
}
export const sameCitySettings=(a:CitySettingsValues,b:CitySettingsValues)=>citySettingFields.every(f=>Object.is(a[f],b[f]))&&
 (a.growthEnabled??true)===(b.growthEnabled??true)&&(a.cityRoads??false)===(b.cityRoads??false)&&
 (a.balancedGrowth??false)===(b.balancedGrowth??false);
export const citySettingsAvailable=(read:ReadState|undefined)=>!!read&&['terrain-state-1','mixed-railway-1'].includes(read.ruleset??'');

// Exact text: the shortest decimal that reads back to the same float32 or double.
// The source showed {0:0.00}/{0:0.000}; re-applying that rounded text silently
// changed LAND_VAL_POWER from (double)0.3f to 0.3. The port shows what is stored.
export function formatCitySetting(field:CitySettingField,value:number):string {
 if(float32.has(field))for(let p=1;p<=9;p++){const t=Number(value.toPrecision(p));if(Math.fround(t)===value)return String(t);}
 return String(value);
}
// double.Parse/float.Parse/int.Parse in the invariant decimal form; no grouping.
const decimal=/^\s*[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?\s*$/u;
const integer=/^\s*[+-]?\d+\s*$/u;
export function parseCitySetting(field:CitySettingField,text:string):{value:number}|{reason:CitySettingReason} {
 const t=text.trim();
 if(/^[+-]?(?:nan|infinity|∞)$/iu.test(t))return {reason:'nonfinite'};
 if(field==='updateFrequencyHours'){
  if(!integer.test(text)){
   if(!decimal.test(text))return {reason:'invalid-number'};
   return {reason:'nonpositive-or-noninteger-cadence'};
  }
 }else if(!decimal.test(text))return {reason:'invalid-number'};
 const value=Number(t);
 if(!Number.isFinite(value))return {reason:float32.has(field)?'outside-float32':'nonfinite'};
 return {value};
}
export function citySettingIssue(field:CitySettingField,value:number):CitySettingReason|undefined {
 if(!Number.isFinite(value))return 'nonfinite';
 if(float32.has(field)&&!Number.isFinite(Math.fround(value)))return 'outside-float32';
 if(field==='updateFrequencyHours'){
  if(value<1||Math.floor(value)!==value)return 'nonpositive-or-noninteger-cadence';
  if(value>2147483647)return 'outside-Int32';
 }
 if(field==='maximumPricePower'&&!(value>0&&Number.isFinite(1/value)))return 'invalid-reciprocal-power';
 if((field==='populationPower'||field==='landValuePower')&&value<0)return 'nonfinite-power-at-zero';
}
export type CitySettingsDraft=Record<CitySettingField,string>;
export const citySettingsDraft=(values:CitySettingsValues):CitySettingsDraft=>
 Object.fromEntries(citySettingFields.map(f=>[f,formatCitySetting(f,values[f])])) as CitySettingsDraft;
export function validateCitySettings(draft:CitySettingsDraft):{values?:CitySettingsValues;issues:Partial<Record<CitySettingField,CitySettingReason>>} {
 const issues:Partial<Record<CitySettingField,CitySettingReason>>={},values={} as Record<CitySettingField,number>;
 for(const f of citySettingFields){
  const parsed=parseCitySetting(f,draft[f]);
  if('reason' in parsed){issues[f]=parsed.reason;continue;}
  const issue=citySettingIssue(f,parsed.value);
  // float.Parse: the server stores the nearest float32, so compare and send that.
  if(issue)issues[f]=issue;else values[f]=float32.has(f)?Math.fround(parsed.value):parsed.value;
 }
 return Object.keys(issues).length?{issues}:{values:values as CitySettingsValues,issues};
}

// Source Save/Load settings wrote Core.options.devParams, a local preference
// separate from the world; Load only fills the dialog and Apply is still needed.
export const cityPresetKey='freetrain.developmentPreset.v1';
export function saveCityPreset(storage:Pick<Storage,'setItem'>,values:CitySettingsValues){
 storage.setItem(cityPresetKey,JSON.stringify(Object.fromEntries(citySettingFields.map(f=>[f,values[f]]))));
}
// A missing, corrupt or now-invalid preset loads nothing. The source's unsaved
// devParams array is eleven zeros, which would fill two invalid fields.
export function loadCityPreset(storage:Pick<Storage,'getItem'>):CitySettingsValues|undefined {
 try{
  const raw=storage.getItem(cityPresetKey);if(!raw)return;
  const value=JSON.parse(raw) as Record<string,unknown>;
  if(!value||typeof value!=='object'||Array.isArray(value)||Object.keys(value).length!==citySettingFields.length)return;
  for(const f of citySettingFields)if(typeof value[f]!=='number'||citySettingIssue(f,value[f] as number))return;
  return Object.fromEntries(citySettingFields.map(f=>[f,value[f]])) as unknown as CitySettingsValues;
 }catch{return;}
}
