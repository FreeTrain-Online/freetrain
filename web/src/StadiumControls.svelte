<script lang="ts">
 import TaskReview from './TaskReview.svelte';
 // Stable ExAV soccerStadium PlacementController (FixedSizeStructController):
 // place or remove mode, ground-only placement, removal of a completed stadium
 // only. Original authors, LGPL-2.1-or-later. P8-17.
 import TaskPreview from './TaskPreview.svelte';
 import {currentQuote} from './lib/quote-validity.ts';
 import {WorldSpace} from './lib/map-geometry.ts';
 import {untrack,tick} from 'svelte';
 import {createPlacementHover} from './lib/placement-hover.ts';
 import {messages} from './lib/localization.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {specialStructures} from './lib/building-catalog.ts';
 import ObjectProvenance from './ObjectProvenance.svelte';
 import {stadiumDefinition,stadiumQuery} from './lib/stadium-edit.ts';
 import {fixedCityFence} from './lib/fixed-city-edit.ts';
 import {railwayReasons} from './lib/railway-edit.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position,FixedCityPreview} from './generated/contracts.ts';
 let {model,view,picked,onpreview,oncatalog,level=$bindable(1),heightCut,onreveal}:{oncatalog:(category:'structure')=>void;model:ShellModel;view:ShellState;picked?:Position;onpreview:(p?:FixedCityPreview)=>void;level?:number;heightCut:number;onreveal:()=>void}=$props();
 const text=$derived(messages[view.locale]);
 const d=stadiumDefinition;
 let x=$state(0),y=$state(0),autoLevel=$state(true),action=$state<'place'|'remove'>('place');
 let detectCoordinates=true;
 let result=$state<FixedCityPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'|'missing'>('idle');
 let fence=$state<string>(),submitting=false,version=0,request:AbortController|undefined;
 let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){clearTimeout(hoverTimer);hoverKey='';version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
 export function cancelDraft(){const had=status!=='idle';reset();return had;}
 export function usesAutomaticPick(){return autoLevel;}
 // Remove mode selects the stadium itself (exact object picking).
 export function removing(){return action==='remove';}
 // ExAV StructPlacementController: onMouseMove moves the alpha-blended ghost
 // with the pointer and onClick builds at once; in remove mode onClick removes
 // the stadium under the pointer (soccerStadium PlacementController.remove). A
 // mouse hover quotes the footprint under the pointer and a left click applies
 // it; touch and typed coordinates keep the explicit Check/Confirm review.
 const hover=createPlacementHover({placing:()=>!blocked,key:()=>hoverKey,
  clear:reset,
  quote:(p,key,place)=>{reset();hoverKey=key;x=p.x;y=p.y;detectCoordinates=false;if(autoLevel||action==='remove')level=p.z;
   if(place)void check(true);else hoverTimer=setTimeout(()=>void check(),40);},
  ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()});
 export const hoverPlacement=hover.hover,placeAt=hover.place;
 async function check(place=false){
  const key=hoverKey;reset();hoverKey=key;if(blocked||!view.read)return;
  if(![x,y,level].every(Number.isSafeInteger)){status='failed';return;}
  const read=view.read;
  if(action==='place'&&autoLevel&&detectCoordinates&&read.terrain){
   const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),p={x,y,z:0};
   if(space.containsHorizontal(p)){const cell=space.storage(p);level=read.terrain.cells[cell.v*space.horizontalSize+cell.h].ground;}
  }
  const query=stadiumQuery(read,{x,y,z:level},action==='remove');
  if(!query){status='missing';return;}
  fence=fixedCityFence(read);const id=version;request=new AbortController();status='checking';
  try{const p=await model.previewFixedCity(query,request.signal);if(id!==version||fence!==fixedCityFence(view.read)||blocked)return;result=p;status='ready';onpreview(p);if(place&&p.legal)await commit();}
  catch{if(id===version)status='failed';}
 }
 async function commit(){
  if(blocked||!result?.legal||status!=='ready'||fence!==fixedCityFence(view.read))return;
  const id=version;submitting=true;
  const accepted=await model.send({kind:'editFixedCity',query:result.query,expectedCost:result.cost});submitting=false;
  if(id!==version)return;reset();if(!accepted)status='stale';else void tick().then(hover.resume);
 }
 $effect(()=>{void text;void action;untrack(reset);});
 $effect(()=>{const p=picked;if(p)untrack(()=>{reset();x=p.x;y=p.y;detectCoordinates=false;if(autoLevel||action==='remove')level=p.z;void check();});});
 $effect(()=>{const current=fixedCityFence(view.read);if(fence&&(fence!==current||result&&!currentQuote(view.read,result.query))&&!submitting){reset();status='stale';}if(view.connection!=='ready'||view.role==='observer')untrack(reset);});
 $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();});
 const reasons={invalidPlacement:'stadiumInvalid',...railwayReasons,stationGround:'stationGround',stationNotFound:'stationNotFound',unavailableStationBinding:'railBinding'} as const;
</script>
<section class="tool-card track-task stadium-task" use:primaryAction aria-label={text.stadiumTask}>
 <h2>{text.stadiumTask}</h2>
 <TaskPreview subject={{kind:'design',id:specialStructures[0].preview}} unavailable={text.catalogPreviewUnavailable}/>
 <p>{text.stadiumDescription}</p>
 <button type="button" onclick={()=>oncatalog('structure')}>{text.chooseFromCatalog}</button>
 <ObjectProvenance id={specialStructures[0].id} locale={view.locale}/>
 <form onsubmit={e=>{e.preventDefault();void check();}}>
 <fieldset disabled={view.pending}>
 <div class="mode" role="radiogroup" aria-label={text.stadiumMode}>
  <label><input type="radio" name="stadium-mode" value="place" bind:group={action}/>{text.stadiumPlace}</label>
  <label><input type="radio" name="stadium-mode" value="remove" bind:group={action}/>{text.stadiumRemove}</label>
 </div>
 <p data-testid="stadium-facts">{text.stationaryDimensions}: {d.sizeX} × {d.sizeY} × {d.minimumHeight} · {text.price}: {formatMoney(d.unitPrice,view.locale)} · {text.stadiumCapacity}: {(d.capacity??0).toLocaleString(view.locale)}</p>
 <div class="form-actions">{#if coordinateFields}<label>X<input aria-label={text.stadiumX} type="number" step="1" bind:value={x} oninput={()=>{detectCoordinates=true;reset();}}/></label><label>Y<input aria-label={text.stadiumY} type="number" step="1" bind:value={y} oninput={()=>{detectCoordinates=true;reset();}}/></label>{/if}<label>{text.cityLevel}<input aria-label={text.stadiumLevel} type="number" step="1" bind:value={level} oninput={()=>{autoLevel=false;reset();}}/></label></div>
 {#if action==='place'}<label><input type="checkbox" bind:checked={autoLevel} onchange={()=>{detectCoordinates=true;reset();}}/>{text.railAutoLevel}</label>{/if}
 </fieldset>
 {#if action==='remove'}<p class="hint">{text.stadiumRemoveHelp}</p>{/if}
 {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.stationCheck}</button>{/if}
 </form>
 <TaskReview {view} idle={status==='idle'} help={text[action==='remove'?'taskHelpStadiumRemove':'taskHelpStadium']} onreveal={level>heightCut?onreveal:undefined} testid="stadium-status" problem={status==='failed'||status==='stale'||status==='missing'||!!result&&!result.legal} status={status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:status==='missing'?text.stadiumMissing:result?result.legal?(action==='place'?text.stadiumLegal:text.stadiumRemovalLegal):text[reasons[result.reason as keyof typeof reasons]??'geometryFailed']:''}>
   {#if result}<p data-testid="stadium-cost">{`${text.cornerCost}: ${formatMoney(result.cost,view.locale)}${action==='place'?` · ${text.stadiumChargedAtCompletion}`:''} · ${text.cityCells}: ${result.positions.length}`}{#if !coordinateFields&&result.losses.length}{' · '}{text.railLosses}: {result.losses.length}{/if}</p>{/if}
   {#if coordinateFields&&result?.losses.length}<details open><summary>{text.railLossDetails}</summary><ul>{#each result.losses as loss}<li>{text.railReclamationLoss}: {loss.ownerId} · {loss.position.x}, {loss.position.y}, {loss.position.z}</li>{/each}</ul></details>{/if}
   {#snippet actions()}<button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{action==='place'?text.stadiumConfirm:text.stadiumConfirmRemoval}</button><button disabled={view.pending||(!result&&status!=='checking')} onclick={reset}>{text.cancelPreview}</button>{/snippet}
 </TaskReview>
</section>

<style>.mode {display:flex;gap:12px;}</style>
