<script lang="ts">
 import ScrollFrame from './ScrollFrame.svelte';
 import {onDestroy,tick} from 'svelte';
 import FleetRuleEditor from './FleetRuleEditor.svelte';
 import DecisionModal from './DecisionModal.svelte';
 import FleetGroupManager from './FleetGroupManager.svelte';
 import {messages} from './lib/localization.ts';
 import {controllerUsages,controllerCopyName,validControllerName,missingControllerJunctions,junctionDraftStale} from './lib/fleet-controllers.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {diagramTarget,type DiagramTarget} from './lib/diagram-map.ts';
 import type {Selection} from './lib/map-renderer.ts';
 import {bundledProfiles} from './lib/content-profiles.ts';
 const profile = bundledProfiles.fleetProfile;
 import type {FleetController,FleetHarbor,FleetJunction,Position} from './generated/contracts.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 let {model,view,disabled=false,location,station=false,ondiagram}:{model:ShellModel;view:ShellState;disabled?:boolean;location?:Position;station?:boolean;/** The diagram being set up by clicks on the map. */ondiagram?:(id:string|undefined)=>void}=$props();
 const text=$derived(messages[view.locale]),fleet=$derived(view.read?.mixed?.fleet);
 const blocked=$derived(disabled||view.pending||view.connection!=='ready'||view.role==='observer');
 const instances=$derived(fleet?.controllers.filter(c=>c.provider!==null)??[]);
 const full=$derived(!!fleet&&fleet.controllers.length>=256);
 let selectedId=$state('');
 let ruleTarget=$state<{controllerId:string;location:Position;settingKind:'harbor'|'junction';epoch:string}>();
 function openRules(){
  const target=setting??junction;if(!draft?.source||!target||changed)return;
  ruleTarget={controllerId:draft.source.id,location:{...target.location},settingKind:configurationKind,epoch:draft.epoch};draft=undefined;
 }
 const selected=$derived(instances.find(c=>c.id===selectedId));
 const usages=$derived(fleet&&selected?controllerUsages(fleet,selected.id):undefined);
 let draft=$state<{action:'create'|'rename'|'copy'|'delete'|'configure'|'cleanJunctions';source?:Pick<FleetController,'id'|'revision'|'name'|'kind'>;epoch:string;name:string;provider:string;harbors:FleetHarbor[];junctions:FleetJunction[];geometry:string;removedLocation?:Position;picked?:DiagramTarget}>();
 let configurationKind=$state<'harbor'|'junction'>('harbor');
 let x=$state(0),y=$state(0),z=$state(0),index=$state(0),composing=$state(false),changed=$state(false);
 const stale=$derived(!!draft&&((draft.action==='cleanJunctions'||draft.action==='configure'&&configurationKind==='junction')&&junctionDraftStale(view.read,draft.geometry,draft.action==='configure'&&!draft.removedLocation?draft.junctions[index]?.location:undefined)||draft.epoch!==view.read?.worldEpoch||!!draft.source&&!fleet?.controllers.some(c=>c.id===draft!.source!.id&&c.revision===draft!.source!.revision)));
 const draftUsages=$derived(draft?.source&&fleet?controllerUsages(fleet,draft.source.id):undefined);
 const referenced=$derived(!!draftUsages&&(draftUsages.trains.length+draftUsages.groups.length)>0);
 const setting=$derived(configurationKind==='harbor'?draft?.harbors[index]:undefined);
 const junction=$derived(configurationKind==='junction'?draft?.junctions[index]:undefined);
 const missing=$derived(view.read&&selected?missingControllerJunctions(view.read,selected.id):[]);
 const valid=$derived(!!draft&&(!['create','rename'].includes(draft.action)||validControllerName(draft.name))&&
  (draft.action!=='configure'||!!setting||!!junction||!!draft.removedLocation)&&
  (draft.action!=='configure'||!setting||setting.kind!=='fixed'||setting.minutes>=10)&&
  draft.harbors.every(h=>Number.isInteger(h.minutes)&&h.minutes>=0&&h.minutes<=2147483647&&(h.kind!=='daily'||h.minutes<1440)));
 // ExAV TATModalController: while a diagram's settings are open, a click on the map opens the clicked location's.
 let mapping=$state(false),disconnected=$state(false),mapHeading=$state<HTMLElement>(),settingsButton=$state<HTMLButtonElement>();
 let mappingEpoch:string|undefined;
 $effect(()=>{if(mapping&&(!selected||view.read?.worldEpoch!==mappingEpoch))mapping=false;});
 $effect(()=>ondiagram?.(mapping?selectedId:undefined));
 onDestroy(()=>ondiagram?.(undefined));
 function openMap(){
  if(!selected)return;
  mapping=true;disconnected=false;mappingEpoch=view.read?.worldEpoch;
  void tick().then(()=>mapHeading?.focus({preventScroll:true}));
 }
 function closeMap(){mapping=false;void tick().then(()=>settingsButton?.focus({preventScroll:true}));}
 export function pick(picked:Selection|undefined,at:Position|undefined){
  if(!mapping||draft||ruleTarget||view.pending||!view.read)return;
  const target=diagramTarget(view.read,picked,at);
  disconnected=target==='disconnected';
  if(target&&target!=='disconnected')open('configure',target);
 }
 const targetLabel=(t:DiagramTarget)=>t.object==='station'?t.name:text[t.object==='signal'?'diagramSignal':'controllerJunction'];
 const stationAt=(p:Position)=>view.read?.mixed?.stationGraph?.buildings.find(b=>b.location.x===p.x&&b.location.y===p.y&&b.location.z===p.z)?.name;
 function open(action:NonNullable<typeof draft>['action'],picked?:DiagramTarget){
  if(blocked&&action!=='configure')return;
  if(action!=='create'&&!selected)return;
  draft={action,source:action==='create'?undefined:selected,epoch:view.read!.worldEpoch,
   name:action==='copy'&&fleet&&selected?controllerCopyName(fleet,selected.id):action==='create'?'':selected!.name,
   geometry:view.read!.mixed?.geometryRevision??'0',junctions:(selected?.junctions??[]).map(j=>({...j,location:{...j.location},rules:j.rules?.map(r=>({...r}))})),
   provider:profile.providers[0]?.binding.contributionId??'',harbors:(selected?.harbors??[]).map(h=>({...h,location:{...h.location},rules:h.rules?.map(r=>({...r}))}))};
  // The list opens on the kind that has settings.
  configurationKind=!location&&!draft.harbors.length&&draft.junctions.length?'junction':'harbor';composing=false;changed=false;index=0;x=location?.x??0;y=location?.y??0;z=location?.z??0;
  if(location&&draft){const found=draft.harbors.findIndex(h=>h.location.x===x&&h.location.y===y&&h.location.z===z);index=found;}
  if(picked){
   // As ExAV's getOrCreateJunction and getStationHandler, a location without settings opens with the defaults.
   draft.picked=picked;configurationKind=picked.kind;({x,y,z}=picked.location);add();
  }
 }
 function changeKind(){index=draft&&(configurationKind==='harbor'?draft.harbors:draft.junctions).length?0:-1;}
 function addJunction(){
  if(!draft||![x,y,z].every(v=>Number.isInteger(v)&&v>=-2147483648&&v<=2147483647))return;
  const found=draft.junctions.findIndex(j=>j.location.x===x&&j.location.y===y&&j.location.z===z);
  if(found>=0){index=found;return;}
  if(draft.junctions.length>=8192)return;
  changed=true;draft.junctions.push({location:{x,y,z},defaultRoute:'straight'});index=draft.junctions.length-1;
 }
 function add(){
  if(configurationKind==='junction'){addJunction();return;}
  if(!draft||![x,y,z].every(v=>Number.isInteger(v)&&v>=-2147483648&&v<=2147483647))return;
  const found=draft.harbors.findIndex(h=>h.location.x===x&&h.location.y===y&&h.location.z===z);
  if(found>=0){index=found;return;}
  if(draft.harbors.length>=8192)return;
  changed=true;draft.harbors.push({location:{x,y,z},kind:'fixed',minutes:10,reverse:false});index=draft.harbors.length-1;
 }
 async function apply(){
  if(!draft||stale||blocked||!valid||composing)return;
  const current=draft,provider=profile.providers.find(p=>p.binding.contributionId===current.provider)?.binding;
  const known=new Set(fleet?.controllers.map(c=>c.id));
  const ok=await model.send({kind:'manageFleetController',action:current.action,controllerId:current.source?.id??'0',
   expectedRevision:current.source?.revision??'0',name:['create','rename'].includes(current.action)?current.name:'',
   provider:current.action==='create'?provider??null:null,
   location:current.action==='configure'?current.removedLocation??setting?.location??junction?.location??null:null,
   junctions:current.action==='configure'&&configurationKind==='junction'?current.removedLocation?[]:junction?[{location:junction.location,defaultRoute:junction.defaultRoute}]:[]:null,
   expectedGeometryRevision:current.action==='cleanJunctions'||current.action==='configure'&&configurationKind==='junction'?current.geometry:null,
   harbors:current.action==='configure'&&configurationKind==='harbor'?current.removedLocation?[]:setting?[{location:setting.location,kind:setting.kind,minutes:setting.minutes,reverse:setting.reverse}]:[]:null});
  if(ok&&draft===current){
   draft=undefined;
   // A new row is selected, ready for Settings; a copy leaves its original selected, as in ExAV.
   if(current.action==='create')selectedId=fleet?.controllers.find(c=>c.provider!==null&&!known.has(c.id))?.id??selectedId;
  }
 }
</script>
<section class="fleet-controller-manager" class:full={!location} aria-label={text.controllerManager}>
 {#if location}
  <p class="hint">{text.controllerSharedHelp}</p>
  <label class="field">{text.controllerManager}<select aria-label={text.controllerManager} bind:value={selectedId} disabled={view.pending}>
   <option value="">{text.controllerChoose}</option>
   {#each instances as c}<option value={c.id}>{c.name} · #{c.id}</option>{/each}
  </select></label>
  <div class="form-actions"><button disabled={!selected||view.pending} onclick={()=>open('configure')}>{text.controllerConfigure}</button></div>
  {#if selected&&usages}
   <p data-testid="controller-reference-count">{text.controllerReferences}: {usages.trains.length+usages.groups.length}</p>
   {@render users()}
  {/if}
 {:else if mapping&&selected}
  <div class="diagram-map">
   <h3 bind:this={mapHeading} tabindex="-1">{selected.name}</h3>
   <p>{text.diagramMapHint}</p>
   <p class="hint">{text.diagramMapArrows}</p>
   {#if disconnected}<p role="alert">{text.platformDisconnected}</p>{/if}
   <div class="form-actions">
    <button disabled={view.pending||!coordinateFields&&!selected.harbors.length&&!selected.junctions?.length} onclick={()=>open('configure')}>{text.diagramLocations}</button>
    <button onclick={closeMap}>{text.close}</button>
   </div>
  </div>
 {:else}
  <!-- ExAV TrainControllerDialog: a full-row-select list with its buttons at the end edge. Its 種類 column
       tells TAT from manual driving; TAT is the only type here, so the column counts assignments instead. -->
  <div class="diagrams">
   <ScrollFrame><div class="diagram-list">
    <table>
     <caption class="visually-hidden">{text.controllerManager}</caption>
     <thead><tr><th scope="col">{text.diagramColumnName}</th><th scope="col" class="count">{text.diagramColumnUses}</th></tr></thead>
     <tbody>
      {#each instances as c (c.id)}
       {@const uses=controllerUsages(fleet!,c.id)}
       <!-- The row is a larger pointer target for the button in its first cell; a double click configures (onListDoubleClick). -->
       <!-- svelte-ignore a11y_click_events_have_key_events a11y_no_noninteractive_element_interactions -->
       <tr data-controller-id={c.id} class:selected={selectedId===c.id} onclick={()=>{if(!view.pending)selectedId=c.id;}} ondblclick={()=>{if(!view.pending&&selectedId===c.id)openMap();}}>
        <th scope="row"><button type="button" disabled={view.pending} aria-pressed={selectedId===c.id} title={`${c.name} · #${c.id}`}>{c.name}</button></th>
        <td class="count" data-testid="controller-reference-count">{uses.trains.length+uses.groups.length}</td>
       </tr>
      {/each}
     </tbody>
    </table>
    {#if !instances.length}<p class="hint">{text.diagramEmpty}</p>{/if}
   </div></ScrollFrame>
   <div class="diagram-actions" role="group" aria-label={text.controllerManager}>
    <button disabled={blocked||!view.read||full} onclick={()=>open('create')}>{text.diagramNew}</button>
    <button bind:this={settingsButton} disabled={!selected||view.pending} onclick={openMap}>{text.diagramConfigure}</button>
    <button disabled={blocked||!selected} onclick={()=>open('delete')}>{text.diagramDelete}</button>
    <button disabled={blocked||!selected||full} onclick={()=>open('copy')}>{text.diagramCopy}</button>
    <button disabled={blocked||!selected} onclick={()=>open('rename')}>{text.diagramRename}</button>
   </div>
  </div>
  {#if selected&&missing.length}<div class="form-actions"><button disabled={blocked} onclick={()=>open('cleanJunctions')}>{text.controllerCleanJunctions} ({missing.length})</button></div>{/if}
  {@render users()}
  <div class="groups"><FleetGroupManager {model} {view} disabled={blocked}/></div>
 {/if}
</section>
{#snippet users()}
 {#if usages&&usages.trains.length+usages.groups.length}
  <ul aria-label={text.controllerReferences}>
   {#each usages.trains as t}<li>{text.ownedStock}: {t.name} · #{t.id}</li>{/each}
   {#each usages.groups as g}<li>{text.controllerGroup}: {g.name} · #{g.id}</li>{/each}
  </ul>
 {/if}
{/snippet}
{#if draft}
 <DecisionModal leftAligned title={text[({create:'controllerCreate',rename:'controllerRename',copy:'controllerCopy',delete:'controllerDelete',configure:'controllerConfigure',cleanJunctions:'controllerCleanJunctions'} as const)[draft.action]]} oncancel={()=>{if(!view.pending)draft=undefined;}}>
  {#if draft.source}<p>{draft.source.name} · #{draft.source.id} · {text.controllerTimetable}</p>{/if}
  {#if draft.action==='create'&&profile.providers.length>1}
   <label class="field">{text.controllerType}<select aria-label={text.controllerType} bind:value={draft.provider} disabled={blocked}>
    {#each profile.providers as p}<option value={p.binding.contributionId}>{text.controllerTimetable}</option>{/each}
   </select></label>
  {/if}
  {#if draft.action==='create'||draft.action==='rename'}
   <label class="field">{text.controllerName}<input aria-label={text.controllerName} maxlength="256" bind:value={draft.name} disabled={blocked} oncompositionstart={()=>{composing=true;}} oncompositionend={()=>{composing=false;}}/></label>
  {:else if draft.action==='copy'}<p>{text.controllerCopyHelp}</p><p>{draft.name}</p>
  {:else if draft.action==='delete'}
   <p>{referenced?text.controllerReferenced:text.controllerDeleteHelp}</p>
   <ul>{#each draftUsages?.trains??[] as t}<li>{text.ownedStock}: {t.name} · #{t.id}</li>{/each}{#each draftUsages?.groups??[] as g}<li>{text.controllerGroup}: {g.name} · #{g.id}</li>{/each}</ul>
  {:else if draft.action==='cleanJunctions'}
   <p>{text.controllerCleanJunctionsHelp}</p><ul>{#each missing as j}<li>{j.location.x}, {j.location.y}, {j.location.z}</li>{/each}</ul>
  {:else if draft.action==='configure'}
   {#if !location}<p class="hint">{text.controllerSharedHelp}</p>{/if}
   {#if draft.picked}
    <p data-testid="diagram-target"><strong>{targetLabel(draft.picked)}</strong> · {draft.picked.location.x}, {draft.picked.location.y}, {draft.picked.location.z}</p>
   {:else}
   <label class="field">{text.controllerSettingType}<select aria-label={text.controllerSettingType} bind:value={configurationKind} disabled={changed||!!location} onchange={changeKind}>
    <option value="harbor">{text.controllerHarbor}</option><option value="junction">{text.controllerJunction}</option>
   </select></label>
   {#if location||coordinateFields}<div class="form-actions">
    {#each ['x','y','z'] as axis}<label>{axis.toUpperCase()}<input aria-label={axis.toUpperCase()} type="number" step="1" value={axis==='x'?x:axis==='y'?y:z} disabled={blocked||changed||!!location} oninput={event=>{const n=Number(event.currentTarget.value);if(axis==='x')x=n;else if(axis==='y')y=n;else z=n;}}/></label>{/each}
    <button disabled={blocked||changed||(configurationKind==='harbor'?draft.harbors:draft.junctions).length>=8192&&!(configurationKind==='harbor'?draft.harbors:draft.junctions).some(h=>h.location.x===x&&h.location.y===y&&h.location.z===z)} onclick={add}>{text.controllerLocation}</button>
   </div>{/if}
   {#if (configurationKind==='harbor'?draft.harbors:draft.junctions).length}
    <label class="field">{text.position}<select aria-label={text.position} bind:value={index} disabled={changed||!!location}>{#each (configurationKind==='harbor'?draft.harbors:draft.junctions) as h,i}<option value={i}>{configurationKind==='harbor'&&stationAt(h.location)?`${stationAt(h.location)} · `:''}{h.location.x}, {h.location.y}, {h.location.z}</option>{/each}</select></label>
   {/if}
   {/if}
   {#if draft.removedLocation}<p>{text.controllerRemoveLocation}: {draft.removedLocation.x}, {draft.removedLocation.y}, {draft.removedLocation.z}</p>{/if}
   {#if junction}
    <label class="field">{text.controllerDefaultRoute}<select aria-label={text.controllerDefaultRoute} bind:value={junction.defaultRoute} disabled={blocked} onchange={()=>{changed=true;}}>
     <option value="straight">{text.controllerStraight}</option><option value="curve">{text.controllerCurve}</option>
    </select></label>
    <button disabled={changed} onclick={openRules}>{text.controllerRules}</button>
    {#if changed}<p class="hint">{text.ruleSaveSettingFirst}</p>{/if}
    <button disabled={blocked} onclick={()=>{draft!.removedLocation={...junction.location};changed=true;index=-1;}}>{text.controllerRemoveLocation}</button>
   {/if}
   {#if setting}
    <label class="field">{text.controllerStop}<select aria-label={text.controllerStop} value={setting.kind} disabled={blocked} onchange={event=>{changed=true;setting.kind=event.currentTarget.value as FleetHarbor['kind'];if(setting.kind==='pass'||setting.kind==='advanced'){setting.minutes=0;setting.reverse=false;}else {setting.minutes=setting.kind==='daily'?0:10;setting.reverse=false;}}}>
     <option value="pass">{text.controllerPass}</option><option value="fixed">{text.controllerFixed}</option><option value="daily">{text.controllerDaily}</option><option value="advanced">{text.controllerAdvanced}</option>
    </select></label>
    {#if setting.kind==='advanced'}
     <button disabled={changed} onclick={openRules}>{text.controllerRules}</button>
     {#if changed}<p class="hint">{text.ruleSaveSettingFirst}</p>{/if}
    {:else if setting.kind!=='pass'}
     {#if setting.kind==='daily'}
      <div class="form-actions">
       <label class="field">{text.controllerDepartureHour}<input aria-label={text.controllerDepartureHour} type="number" min="0" max="23" step="1" value={Math.floor(setting.minutes/60)} disabled={blocked} oninput={event=>{changed=true;setting.minutes=Number(event.currentTarget.value)*60+setting.minutes%60;}}/></label>
       <label class="field">{text.controllerDepartureMinute}<input aria-label={text.controllerDepartureMinute} type="number" min="0" max="59" step="1" value={setting.minutes%60} disabled={blocked} oninput={event=>{changed=true;setting.minutes=Math.floor(setting.minutes/60)*60+Number(event.currentTarget.value);}}/></label>
      </div>
     {:else}
      <label class="field">{text.controllerMinutes}<input type="number" min="10" max="2147483647" step="10" bind:value={setting.minutes} disabled={blocked} oninput={()=>{changed=true;}}/></label>
     {/if}
     <label><input type="checkbox" bind:checked={setting.reverse} disabled={blocked} onchange={()=>{changed=true;}}/>{text.controllerReverse}</label>
    {/if}
    <button disabled={blocked} onclick={()=>{draft!.removedLocation={...setting.location};changed=true;index=-1;}}>{text.controllerRemoveLocation}</button>
   {/if}
  {/if}
  {#if stale}<p role="alert">{text.controllerConflict}</p>{/if}
  {#if !['idle','waiting','accepted'].includes(view.feedback)}<p role="alert">{text[view.feedback]}</p>{/if}
  {#snippet actions()}
   <button class="primary" disabled={blocked||stale||!valid||composing||draft!.action==='delete'&&referenced} onclick={apply}>{text[draft!.action==='delete'?'controllerDelete':'controllerApply']}</button>
   <button disabled={view.pending} onclick={()=>{draft=undefined;}}>{text.cancel}</button>
  {/snippet}
 </DecisionModal>
{/if}
{#if ruleTarget}<FleetRuleEditor {model} {view} {disabled} {...ruleTarget} onclose={()=>{ruleTarget=undefined;}}/>{/if}
<style>
 .fleet-controller-manager{min-width:0;}
 .full{flex:1;min-height:0;overflow-y:auto;overscroll-behavior:contain;}
 .diagrams{display:grid;gap:8px;}
 .diagram-map h3{margin-block:0;overflow-wrap:anywhere;}
 .diagram-list{min-width:0;min-height:9rem;max-height:18rem;overflow-y:auto;overscroll-behavior:contain;border:1px solid var(--border);}
 .diagram-list .hint{padding:0 6px;}
 .diagram-actions{display:flex;flex-wrap:wrap;gap:4px;align-content:start;}
 table{width:100%;border-collapse:separate;border-spacing:0;table-layout:fixed;}
 th,td{padding:0 6px;text-align:start;font-weight:400;border-block-end:1px solid var(--border);}
 thead th{position:sticky;inset-block-start:0;z-index:1;padding-block:2px;background:var(--ui-window-background);overflow-wrap:normal;}
 .count{width:7rem;text-align:end;font-variant-numeric:tabular-nums;}
 tbody tr{cursor:pointer;scroll-margin-block-start:2rem;}
 tbody button{display:block;width:100%;min-width:0;min-height:28px;padding:0;border:0;background:none;box-shadow:none;color:inherit;text-align:start;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;}
 tbody button:focus-visible{outline-offset:-2px;}
 tbody tr.selected :is(th,td){background:var(--ui-button-primary);color:#fff;}
 .groups{margin-block-start:12px;border-block-start:1px solid var(--border);}
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap;}
 @container (min-width: 26rem){
  .diagrams{grid-template-columns:minmax(0,1fr) auto;}
  .diagram-actions{flex-direction:column;flex-wrap:nowrap;min-width:7rem;}
 }
 @media (pointer:coarse){tbody button{min-height:44px;}}
 .form-actions input[type="number"]{width:5.5rem;}
 ul{overflow-wrap:anywhere;}
</style>
