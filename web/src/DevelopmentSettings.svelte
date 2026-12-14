<script lang="ts" module>
 import type {CitySettingsValues} from './generated/contracts.ts';
 import type {CitySettingsDraft} from './lib/city-settings.ts';
 // Kept by the shell, like train colors, so closing the panel keeps the draft.
 // growthEnabled: the draft state of the non-ExAV "Enable city growth" checkbox.
 export interface DevelopmentDraft {epoch:string;base:CitySettingsValues;texts:CitySettingsDraft;growthEnabled:boolean}
</script>
<script lang="ts">
 import {messages} from './lib/localization.ts';
 import {citySettingFields,citySettingGroups,citySettingsAvailable,citySettingsDraft,currentCitySettings,loadCityPreset,
  sameCitySettings,saveCityPreset,validateCitySettings,type CitySettingField} from './lib/city-settings.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 let {model,view,draft=$bindable(),storage=globalThis.localStorage}:{model:ShellModel;view:ShellState;draft?:DevelopmentDraft;storage?:Storage}=$props();
 const text=$derived(messages[view.locale]);
 const current=$derived(currentCitySettings(view.read));
 const texts=$derived(draft?.texts??citySettingsDraft(current));
 const validation=$derived(validateCitySettings(texts));
 const available=$derived(citySettingsAvailable(view.read));
 const owner=$derived(view.role==='owner');
 const editable=$derived(available&&owner&&view.connection==='ready');
 let conflict=$state(false);
 const stale=$derived(!!draft&&(conflict||draft.epoch!==view.read?.worldEpoch||!sameCitySettings(draft.base,current)));
 const growthEnabled=$derived(draft?draft.growthEnabled:current.growthEnabled!==false);
 // Always send the switch explicitly: an absent value would mean enabled.
 const values=$derived(validation.values?{...validation.values,growthEnabled}:undefined);
 const changed=$derived(!!values&&!!draft&&!sameCitySettings(values,draft.base));
 const canApply=$derived(editable&&!view.pending&&!stale&&changed);
 const timer=$derived(view.read?.mixed?.city?.heatCallback);
 let status=$state<'applied'|'saved'|'loaded'|'missing'|'saveFailed'>();
 let rejected=$state<{reason:string;fields:string[]}>();
 const labels={landValue:'developmentGroupLandValue',development:'developmentGroupDevelopment',price:'developmentGroupPrice'} as const;
 const cap=(f:CitySettingField)=>(f[0].toUpperCase()+f.slice(1)) as Capitalize<CitySettingField>;
 const reasonKeys={'invalid-number':'developmentReasonInvalidNumber',nonfinite:'developmentReasonNonfinite','outside-float32':'developmentReasonOutsideFloat32',
  'nonpositive-or-noninteger-cadence':'developmentReasonCadence','outside-Int32':'developmentReasonOutsideInt32','invalid-reciprocal-power':'developmentReasonReciprocalPower',
  'nonfinite-power-at-zero':'developmentReasonPowerAtZero','land-value-range':'developmentReasonLandValueRange','heat-diffusion-range':'developmentReasonHeatDiffusion',
  'price-window-range':'developmentReasonPriceWindow','replacement-threshold-range':'developmentReasonReplacementThreshold',
  'negative-Next-bound':'developmentReasonNegativeNextBound','invalid-Int32-Next-bound':'developmentReasonNextBound','strength-range':'developmentReasonStrength'} as const;
 const reasonText=(reason:string)=>text[reasonKeys[reason as keyof typeof reasonKeys]??'developmentReasonInvalidNumber'];
 const started=():DevelopmentDraft=>draft??{epoch:view.read!.worldEpoch,base:current,texts:citySettingsDraft(current),
  growthEnabled:current.growthEnabled!==false};
 function edit(field:CitySettingField,value:string){
  status=undefined;rejected=undefined;
  const base=started();
  draft={...base,texts:{...base.texts,[field]:value}};
 }
 function toggleGrowth(enabled:boolean){status=undefined;rejected=undefined;draft={...started(),growthEnabled:enabled};}
 function cancel(){draft=undefined;status=undefined;rejected=undefined;conflict=false;}
 async function apply(){
  if(!canApply||!draft||!values)return;
  const submitted=draft,settings=values;rejected=undefined;status=undefined;
  const ok=await model.send({kind:'configureCitySettings',expected:submitted.base,settings});
  if(ok){if(draft===submitted)draft=undefined;status='applied';}
  else if(view.feedback==='staleRevision')conflict=true;
  else if(view.feedback==='invalidInput'&&view.feedbackArguments?.reason)
   rejected={reason:view.feedbackArguments.reason,fields:(view.feedbackArguments.fields??'').split(',').filter(Boolean)};
 }
 function savePreset(){
  if(!validation.values)return;
  try{saveCityPreset(storage,validation.values);status='saved';}catch{status='saveFailed';}
 }
 function loadPreset(){
  const preset=loadCityPreset(storage);rejected=undefined;
  if(!preset){status='missing';return;}
  // Presets hold the eleven values only; the growth checkbox keeps its state.
  draft={...started(),texts:citySettingsDraft(preset)};status='loaded';
 }
 $effect(()=>{if(draft&&view.read&&draft.epoch!==view.read.worldEpoch)draft=undefined;});
</script>
<section class="development-settings" aria-label={text.developmentSettings} data-testid="development-settings">
 <p class="hint">{text.developmentSettingsHelp}</p>
 {#if !available}<p role="status">{text.developmentUnavailable}</p>
 {:else}
  {#if !owner}<p role="status" data-testid="development-owner-only">{text.developmentOwnerOnly}</p>{/if}
  {#if !view.read?.mixed?.city}<p class="hint" data-testid="development-inactive">{text.developmentInactive}</p>
  {:else if timer}<p class="hint" data-testid="development-timer">{text.developmentTimer.replace('{hours}',new Intl.NumberFormat(view.locale).format(BigInt(timer.interval)/60n))}</p>{/if}
  {#if current.growthEnabled===false}<p role="status" data-testid="development-growth-paused">{text.developmentGrowthPaused}</p>{/if}
  <form id="development-settings-form" onsubmit={e=>{e.preventDefault();void apply();}} novalidate>
   <fieldset disabled={!editable} data-group="growth">
    <label class="toggle"><input type="checkbox" data-field="growthEnabled" checked={growthEnabled}
     aria-describedby="development-growthEnabled-hint" onchange={e=>toggleGrowth(e.currentTarget.checked)}/>{text.developmentGrowthEnabled}</label>
    <p class="hint" id="development-growthEnabled-hint">{text.developmentGrowthEnabledHelp}</p>
   </fieldset>
   {#each citySettingGroups as group (group.id)}
    <fieldset disabled={!editable} data-group={group.id}>
     <legend>{text[labels[group.id]]}</legend>
     {#each group.fields as field (field)}
      {@const issue=validation.issues[field]}
      {@const serverIssue=rejected?.fields.includes(field)}
      <label class="field">{text[`developmentField${cap(field)}`]}
       <input data-field={field} inputmode={field==='updateFrequencyHours'?'numeric':'decimal'} autocomplete="off" spellcheck="false"
        value={texts[field]} aria-invalid={!!issue||serverIssue} aria-describedby={`development-${field}-hint${issue?` development-${field}-error`:''}`}
        oninput={e=>edit(field,e.currentTarget.value)}/>
      </label>
      <p class="hint" id={`development-${field}-hint`}><span>{text[`developmentTip${cap(field)}`]}</span><span>{text[`developmentEffect${cap(field)}`]}</span></p>
      {#if issue}<p class="field-error" id={`development-${field}-error`} data-testid={`development-${field}-error`}>{reasonText(issue)}</p>{/if}
     {/each}
    </fieldset>
   {/each}
   <p class="hint">{text.developmentSettingsRanges}</p>
   {#if stale}<p role="alert" data-testid="development-stale">{text.developmentStale}</p>{/if}
   {#if rejected}<p role="alert" data-testid="development-rejected" data-reason={rejected.reason}>{text.developmentRejected} {reasonText(rejected.reason)}</p>{/if}
   {#if status}<p role="status" data-testid="development-status">{text[({applied:'developmentApplied',saved:'developmentPresetSaved',loaded:'developmentPresetLoaded',missing:'developmentPresetMissing',saveFailed:'developmentPresetFailed'} as const)[status]]}</p>{/if}
   <div class="form-actions">
    <button class="primary" type="submit" disabled={!canApply}>{text.developmentApply}</button>
    <button type="button" disabled={!draft||view.pending} onclick={cancel}>{text.developmentCancel}</button>
    <button type="button" disabled={!validation.values} onclick={savePreset}>{text.developmentSavePreset}</button>
    <button type="button" disabled={!editable||view.pending} onclick={loadPreset}>{text.developmentLoadPreset}</button>
   </div>
   <p class="hint">{text.developmentPresetHelp}</p>
  </form>
 {/if}
</section>
<style>
 fieldset{border:1px solid var(--border,currentColor);border-radius:.4rem;margin:0 0 .75rem;padding:.5rem .75rem;min-width:0}
 legend{font-weight:600;padding:0 .25rem}
 input{width:100%;font-variant-numeric:tabular-nums}
 .toggle{display:flex;align-items:center;gap:.5rem;font-weight:600}
 .toggle input{width:auto;margin:0}
 .hint span{display:block}
 .field-error{color:var(--danger,#b3261e);margin:.1rem 0 .5rem}
 input[aria-invalid="true"]{outline:2px solid var(--danger,#b3261e)}
</style>
