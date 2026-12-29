<script lang="ts">
 import TaskReview from './TaskReview.svelte';
 import TaskPreview from './TaskPreview.svelte';
 import {currentQuote} from './lib/quote-validity.ts';
 import {WorldSpace} from './lib/map-geometry.ts';
 import {untrack,tick} from 'svelte';
 import {createPlacementHover} from './lib/placement-hover.ts';
 import {messages} from './lib/localization.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {stationDefinitions,stationCatalog,stationBuildingQuery,stationBuildingFence} from './lib/station-building-edit.ts';
 import {railwayReasons} from './lib/railway-edit.ts';
 import ObjectProvenance from './ObjectProvenance.svelte';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position,StationBuildingPreview} from './generated/contracts.ts';
 let {model,view,picked,onpreview,level=$bindable(1),heightCut,onreveal,oncatalog}:{model:ShellModel;view:ShellState;picked?:Position;onpreview:(p?:StationBuildingPreview)=>void;level?:number;heightCut:number;onreveal:()=>void;oncatalog:(category:import('./lib/building-catalog.ts').CatalogCategory)=>void}=$props();
 const text=$derived(messages[view.locale]);
 // The shell replaces its view on every publication: derive the members the catalog list depends on, or it is
 // rebuilt several times a second. Raw state keeps its reads off a deep proxy.
 const locale=$derived(view.locale);
 let catalog=$state.raw<Awaited<ReturnType<typeof bundledCatalog>>>();
 $effect(()=>{let active=true;void bundledCatalog().then(c=>{if(active)catalog=c;});return()=>{active=false;};});
 const items=$derived(catalog?stationCatalog(catalog,locale):[]);
 const definitionId=$derived(view.catalogSelections.station);
 const selected=$derived(items.find(d=>d.reference.recipeId===definitionId));
 let x=$state(0),y=$state(0),autoLevel=$state(true);
 let detectCoordinates=true;
 let result=$state<StationBuildingPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'|'missing'>('idle');
 let fence=$state<string>(),submitting=false,version=0,request:AbortController|undefined;
 let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){clearTimeout(hoverTimer);hoverKey='';version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
 export function cancelDraft(){const had=status!=='idle';reset();return had;}
 export function usesAutomaticPick(){return autoLevel;}
 function edit(){reset();}
 // ExAV StructPlacementController: onMouseMove moves the alpha-blended ghost
 // with the pointer and onClick builds at once. A mouse hover quotes the
 // footprint under the pointer and a left click builds it; touch and typed
 // coordinates keep the explicit Check/Confirm review.
 const hover=createPlacementHover({placing:()=>!blocked,key:()=>hoverKey,
  clear:reset,
  quote:(p,key,place)=>{reset();hoverKey=key;x=p.x;y=p.y;detectCoordinates=false;if(autoLevel)level=p.z;
   if(place)void check(true);else hoverTimer=setTimeout(()=>void check(),40);},
  ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()});
 export const hoverPlacement=hover.hover,placeAt=hover.place;
 async function check(place=false){
  const key=hoverKey;reset();hoverKey=key;if(blocked||!view.read)return;
  if(![x,y,level].every(Number.isSafeInteger)){status='failed';return;}
  const read=view.read;
  if(autoLevel&&detectCoordinates&&read.terrain){
   const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),p={x,y,z:0};
   if(space.containsHorizontal(p)){const cell=space.storage(p);level=read.terrain.cells[cell.v*space.horizontalSize+cell.h].ground;}
  }
  const query=stationBuildingQuery(read,{x,y,z:level},stationDefinitions.find(d=>d.reference.recipeId===definitionId)!.reference);
  if(!query){status='missing';return;}
  fence=stationBuildingFence(read);const id=version;request=new AbortController();status='checking';
  try{const p=await model.previewStationBuilding(query,request.signal);if(id!==version||fence!==stationBuildingFence(view.read)||blocked)return;result=p;status='ready';onpreview(p);if(place&&p.legal)await commit();}
  catch{if(id===version)status='failed';}
 }
 async function commit(){
  if(blocked||!result?.legal||status!=='ready'||fence!==stationBuildingFence(view.read))return;
  const id=version;submitting=true;
  const accepted=await model.send({kind:'editStationBuilding',query:result.query,expectedCost:result.cost});submitting=false;
  if(id!==version)return;reset();if(!accepted)status='stale';else void tick().then(hover.resume);
 }
 // Derived text stays stable across snapshots; direct view reads would reset every tick.
 $effect(()=>{void text;void definitionId;untrack(reset);});
 $effect(()=>{const p=picked;if(p)untrack(()=>{reset();x=p.x;y=p.y;detectCoordinates=false;if(autoLevel)level=p.z;void check();});});
 $effect(()=>{const current=stationBuildingFence(view.read);if(fence&&(fence!==current||result&&!currentQuote(view.read,result.query))&&!submitting){reset();status='stale';}if(view.connection!=='ready'||view.role==='observer')untrack(reset);});
 $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();});
 const reasons={...railwayReasons,stationGround:'stationGround',stationNotFound:'stationNotFound',unavailableStationBinding:'railBinding'} as const;
</script>
<section class="station-building-task" use:primaryAction aria-label={text.stationTask}>
 <TaskPreview subject={{kind:'design',id:definitionId}} unavailable={text.catalogPreviewUnavailable}/>
 <form onsubmit={e=>{e.preventDefault();void check();}}>
 <fieldset disabled={view.pending}>
 <p data-testid="catalog-selection">{text.stationBuildingType}: {selected?.title}{#if selected?.orientation} · {selected.orientation}{/if}</p>
 <button type="button" onclick={()=>oncatalog('station')}>{text.chooseFromCatalog}</button>
 {#if selected}<p>{selected.description}</p><p>{text.stationaryDimensions}: {selected.sizeX} × {selected.sizeY} × {selected.height} · {text.price}: ¥{BigInt(selected.price).toLocaleString(view.locale)} · {text.stationUpkeep}: ¥{BigInt(selected.upkeep).toLocaleString(view.locale)}</p><ObjectProvenance id={definitionId} locale={view.locale}/>{/if}
 <div class="form-actions">{#if coordinateFields}<label>X<input aria-label={text.stationX} type="number" step="1" bind:value={x} oninput={()=>{detectCoordinates=true;edit();}}/></label><label>Y<input aria-label={text.stationY} type="number" step="1" bind:value={y} oninput={()=>{detectCoordinates=true;edit();}}/></label>{/if}<label>{text.stationLevel}<input aria-label={text.stationLevel} type="number" step="1" bind:value={level} oninput={()=>{autoLevel=false;edit();}}/></label></div>
 <label><input type="checkbox" bind:checked={autoLevel} onchange={()=>{detectCoordinates=true;edit();}}/>{text.railAutoLevel}</label>
 </fieldset>
 {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.stationCheck}</button>{/if}
 </form>
 <TaskReview {view} idle={status==='idle'} help={text.taskHelpStation} onreveal={level>heightCut?onreveal:undefined} testid="station-status" problem={status==='failed'||status==='stale'||status==='missing'||!!result&&!result.legal} status={status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:status==='missing'?text.stationNotFound:result?result.legal?text.stationLegal:text[reasons[result.reason as keyof typeof reasons]??'geometryFailed']:''}>
   {#if result}<p data-testid="station-cost">{text.cornerCost}: ¥{BigInt(result.cost).toLocaleString(view.locale)} · {text.stationCells}: {result.positions.length}{#if !coordinateFields&&result.losses.length}{' · '}{text.railLosses}: {result.losses.length}{/if}</p>{/if}
   {#if coordinateFields&&result?.losses.length}<details open><summary>{text.railLossDetails}</summary><ul>{#each result.losses as loss}<li>{text.railReclamationLoss}: {loss.ownerId} · {loss.position.x}, {loss.position.y}, {loss.position.z}</li>{/each}</ul></details>{/if}
   {#snippet actions()}<button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{text.stationConfirm}</button><button disabled={view.pending||(!result&&status!=='checking')} onclick={reset}>{text.cancelPreview}</button>{/snippet}
 </TaskReview>
</section>
