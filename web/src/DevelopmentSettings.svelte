<script lang="ts" module>
 import type {CitySettingsValues} from './generated/contracts.ts';
 import type {CitySettingsDraft} from './lib/city-settings.ts';
 // Kept by the shell, like train colors, so closing the panel keeps the draft.
 // growthEnabled, cityRoads and balancedGrowth: the draft states of the non-ExAV checkboxes.
 export interface DevelopmentDraft {epoch:string;base:CitySettingsValues;texts:CitySettingsDraft;growthEnabled:boolean;cityRoads:boolean;balancedGrowth:boolean}
</script>
<script lang="ts">
 import {messages} from './lib/localization.ts';
 import {citySettingFields,citySettingGroups,citySettingsAvailable,citySettingsDraft,currentCitySettings,loadCityPreset,
  sameCitySettings,saveCityPreset,validateCitySettings,type CityRule,type CitySettingField} from './lib/city-settings.ts';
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
 const cityRoads=$derived((draft??current).cityRoads===true);
 const balancedGrowth=$derived((draft??current).balancedGrowth===true);
 // Always send the switches explicitly: an absent growthEnabled would mean enabled.
 const values=$derived(validation.values?{...validation.values,growthEnabled,cityRoads,balancedGrowth}:undefined);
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
  growthEnabled:current.growthEnabled!==false,cityRoads:current.cityRoads===true,balancedGrowth:current.balancedGrowth===true};
 function edit(field:CitySettingField,value:string){
  status=undefined;rejected=undefined;
  const base=started();
  draft={...base,texts:{...base.texts,[field]:value}};
 }
 function toggle(rule:CityRule,enabled:boolean){status=undefined;rejected=undefined;draft={...started(),[rule]:enabled};}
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
  // Presets hold the eleven values only; the checkboxes keep their state.
  draft={...started(),texts:citySettingsDraft(preset)};status='loaded';
 }
 $effect(()=>{if(draft&&view.read&&draft.epoch!==view.read.worldEpoch)draft=undefined;});
</script>
{#snippet settingGroup(group:(typeof citySettingGroups)[number])}
 <fieldset disabled={!editable} data-group={group.id}>
  <legend>{text[labels[group.id]]}</legend>
  {#each group.fields as field (field)}
   {@const issue=validation.issues[field]}
   {@const serverIssue=rejected?.fields.includes(field)}
   {@const id=`development-${field}`}
   <!-- The source shows the tip as a tooltip on the label, the hint bar and the box; it stays in the page for screen readers. -->
   <div class="setting" title={text[`developmentTip${cap(field)}`]}>
    <label for={id}>{text[`developmentField${cap(field)}`]}:</label>
    <span class="effect" id={`${id}-effect`}>{text[`developmentEffect${cap(field)}`]}</span>
    <input {id} data-field={field} inputmode={field==='updateFrequencyHours'?'numeric':'decimal'} autocomplete="off" spellcheck="false"
     value={texts[field]} aria-invalid={!!issue||serverIssue} aria-describedby={`${id}-tip ${id}-effect${issue?` ${id}-error`:''}`}
     oninput={e=>edit(field,e.currentTarget.value)}/>
    <span class="sr-only" id={`${id}-tip`}>{text[`developmentTip${cap(field)}`]}</span>
    {#if issue}<p class="field-error" id={`${id}-error`} data-testid={`${id}-error`}>{reasonText(issue)}</p>{/if}
   </div>
  {/each}
 </fieldset>
{/snippet}
<section class="development-settings" aria-label={text.developmentSettings} data-testid="development-settings">
 {#if !available}<p role="status">{text.developmentUnavailable}</p>
 {:else}
  {#if !owner}<p role="status" data-testid="development-owner-only">{text.developmentOwnerOnly}</p>{/if}
  {#if !view.read?.mixed?.city}<p class="hint" data-testid="development-inactive">{text.developmentInactive}</p>
  {:else if timer}<p class="hint" data-testid="development-timer">{text.developmentTimer.replace('{hours}',new Intl.NumberFormat(view.locale).format(BigInt(timer.interval)/60n))}</p>{/if}
  {#if current.growthEnabled===false}<p role="status" data-testid="development-growth-paused">{text.developmentGrowthPaused}</p>{/if}
  <form id="development-settings-form" onsubmit={e=>{e.preventDefault();void apply();}} novalidate>
   <fieldset disabled={!editable} data-group="growth">
    <label class="toggle"><input type="checkbox" data-field="growthEnabled" checked={growthEnabled}
     aria-describedby="development-growthEnabled-hint" onchange={e=>toggle('growthEnabled',e.currentTarget.checked)}/>{text.developmentGrowthEnabled}</label>
    <p class="hint" id="development-growthEnabled-hint">{text.developmentGrowthEnabledHelp}</p>
    <label class="toggle"><input type="checkbox" data-field="cityRoads" checked={cityRoads}
     aria-describedby="development-cityRoads-hint" onchange={e=>toggle('cityRoads',e.currentTarget.checked)}/>{text.developmentCityRoads}</label>
    <p class="hint" id="development-cityRoads-hint">{text.developmentCityRoadsHelp}</p>
    <label class="toggle"><input type="checkbox" data-field="balancedGrowth" checked={balancedGrowth}
     aria-describedby="development-balancedGrowth-hint" onchange={e=>toggle('balancedGrowth',e.currentTarget.checked)}/>{text.developmentBalancedGrowth}</label>
    <p class="hint" id="development-balancedGrowth-hint">{text.developmentBalancedGrowthHelp}</p>
   </fieldset>
   <!-- DevelopConfigure's two columns: land value and the note, then development and building price. -->
   <div class="columns">
    <div class="column">
     {@render settingGroup(citySettingGroups[0])}
     <p class="note" data-testid="development-note">{text.developmentPresetHelp}</p>
    </div>
    <div class="column">
     {@render settingGroup(citySettingGroups[1])}
     {@render settingGroup(citySettingGroups[2])}
    </div>
   </div>
   {#if stale}<p role="alert" data-testid="development-stale">{text.developmentStale}</p>{/if}
   {#if rejected}<p role="alert" data-testid="development-rejected" data-reason={rejected.reason}>{text.developmentRejected} {reasonText(rejected.reason)}</p>{/if}
   {#if status}<p role="status" data-testid="development-status">{text[({applied:'developmentApplied',saved:'developmentPresetSaved',loaded:'developmentPresetLoaded',missing:'developmentPresetMissing',saveFailed:'developmentPresetFailed'} as const)[status]]}</p>{/if}
   <div class="form-actions">
    <button type="button" disabled={!validation.values} onclick={savePreset}>{text.developmentSavePreset}</button>
    <button type="button" disabled={!editable||view.pending} onclick={loadPreset}>{text.developmentLoadPreset}</button>
    <span class="decide">
     <button class="primary" type="submit" disabled={!canApply}>{text.developmentApply}</button>
     <button type="button" disabled={!draft||view.pending} onclick={cancel}>{text.developmentCancel}</button>
    </span>
   </div>
  </form>
 {/if}
</section>
<style>
 .development-settings{container-type:inline-size}
 fieldset{border:1px solid var(--border,currentColor);margin:0 0 8px;padding:4px 8px 8px;min-width:0}
 legend{padding:0 4px}
 .toggle{display:flex;align-items:center;gap:8px;font-weight:600}
 .toggle input{width:auto;margin:0}
 /* One column in reading order; the note follows the last group. */
 .columns{display:flex;flex-direction:column}
 .column{display:contents}
 .note{order:1;margin:0 0 8px}
 .setting{position:relative;display:grid;grid-template-columns:minmax(0,1fr) 7.5em;column-gap:8px;align-items:center}
 .setting+.setting{margin-block-start:10px}
 .setting label{align-self:end;text-align:end;overflow-wrap:normal}
 /* SystemColors.Highlight in the source; here the color scheme's primary surface, which always carries white text. */
 .effect{grid-row:2;align-self:start;padding:1px 4px;background:var(--ui-button-primary);color:#fff;font-size:12px;text-align:center;overflow-wrap:normal}
 .setting input{grid-column:2;grid-row:1/3;font-variant-numeric:tabular-nums}
 .setting input[aria-invalid="true"]{outline:2px solid var(--danger,#b3261e)}
 .field-error{grid-column:1/-1}
 .field-error{color:var(--danger,#b3261e);margin:4px 0 0;text-align:end}
 .decide{display:flex;gap:4px;margin-inline-start:auto}
 .form-actions button{min-width:7em}
 @container (min-width:600px){
  .columns{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
  .column{display:block}
  .note{margin:0 8px 8px}
 }
</style>
