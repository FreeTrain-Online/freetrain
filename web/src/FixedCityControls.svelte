<script lang="ts">
 import {currentQuote} from './lib/quote-validity.ts';
 import {WorldSpace} from './lib/map-geometry.ts';
 import {untrack,tick} from 'svelte';
 import {createPlacementHover} from './lib/placement-hover.ts';
 import {messages} from './lib/localization.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {cityCatalogChoice,fixedCityDefinitions,fixedCityCatalog,fixedCityQuery,fixedCityFence} from './lib/fixed-city-edit.ts';
 import {railwayReasons} from './lib/railway-edit.ts';
 import ObjectProvenance from './ObjectProvenance.svelte';
 import {catalogItems} from './lib/building-catalog.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position,FixedCityPreview} from './generated/contracts.ts';
 let {model,view,picked,onpreview,onpick,level=$bindable(1),heightCut,onreveal,oncatalog}:{model:ShellModel;view:ShellState;picked?:Position;onpreview:(p?:FixedCityPreview)=>void;onpick:()=>void;level?:number;heightCut:number;onreveal:()=>void;oncatalog:(category:import('./lib/building-catalog.ts').CatalogCategory)=>void}=$props();
 const text=$derived(messages[view.locale]);
 let catalog=$state<Awaited<ReturnType<typeof bundledCatalog>>>();
 $effect(()=>{let active=true;void bundledCatalog().then(c=>{if(active)catalog=c;});return()=>{active=false;};});
 const items=$derived(catalog?fixedCityCatalog(catalog,view.locale):[]);
 const definitionId=$derived(view.catalogSelections.city);
 const selected=$derived(items.find(d=>d.reference.recipeId===definitionId));
 const designs=$derived(catalogItems('city',view.locale,catalog,{cityChoices:view.cityChoices}).find(i=>i.variants.some(v=>v.id===definitionId))?.variants.map(v=>v.id)??[]);
 let x=$state(0),y=$state(0),autoLevel=$state(true),action=$state('place');
 const choice=$derived(cityCatalogChoice(definitionId,view.cityChoices));
 const floors=$derived(choice.height*4),side=$derived(choice.side),direction=$derived(choice.direction),color=$derived(choice.color);
 const validHeight=$derived(Number.isSafeInteger(floors)&&floors%4===0&&!!selected&&floors>=selected.minimumHeight*4&&floors<=selected.maximumHeight*4);
 let detectCoordinates=true;
 let result=$state<FixedCityPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'|'missing'>('idle');
 let fence=$state<string>(),submitting=false,version=0,request:AbortController|undefined;
 let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){clearTimeout(hoverTimer);hoverKey='';version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
 export function cancelDraft(){const had=status!=='idle';reset();return had;}
 export function usesAutomaticPick(){return autoLevel;}
 function edit(){reset();}
 // ExAV MultiSelectorController: onMouseMove moves the alpha-blended ghost with
 // the pointer and onClick builds at once. A mouse hover quotes the footprint
 // under the pointer and a left click builds (or, for a half building, removes)
 // it; touch and typed coordinates keep the explicit Check/Confirm review.
 const hover=createPlacementHover({placing:()=>!blocked,key:()=>hoverKey,
  clear:reset,
  quote:(p,key,place)=>{reset();hoverKey=key;x=p.x;y=p.y;detectCoordinates=false;if(autoLevel)level=p.z;
   if(place)void check(true);else hoverTimer=setTimeout(()=>void check(),40);},
  ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()});
 export const hoverPlacement=hover.hover,placeAt=hover.place;
 async function check(place=false){
  const key=hoverKey;reset();hoverKey=key;if(blocked||!view.read)return;
  if(![x,y,level,floors].every(Number.isSafeInteger)||floors%4!==0||!selected){status='failed';return;}
  const read=view.read;
  if(autoLevel&&detectCoordinates&&read.terrain){
   const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),p={x,y,z:0};
   if(space.containsHorizontal(p)){const cell=space.storage(p);level=read.terrain.cells[cell.v*space.horizontalSize+cell.h].ground;}
  }
  const half=selected.kind==='half'?{side,direction,color}:undefined;
  const query=fixedCityQuery(read,{x,y,z:level},fixedCityDefinitions.find(d=>d.reference.recipeId===definitionId)!.reference,selected.kind==='half'&&action==='remove',selected.kind==='variable'?floors/4:undefined,half);
  if(!query){status='missing';return;}
  fence=fixedCityFence(read);const id=version;request=new AbortController();status='checking';
  try{const p=await model.previewFixedCity(query,request.signal);if(id!==version||fence!==fixedCityFence(view.read)||blocked)return;result=p;status='ready';onpreview(p);if(place&&p.legal)await commit();}
  catch{if(id===version)status='failed';}
 }
 async function commit(){
  if(blocked||!result?.legal||status!=='ready'||fence!==fixedCityFence(view.read))return;
  const id=version;submitting=true;
  const accepted=await model.send({kind:'editFixedCity',query:result.query,expectedCost:result.cost});submitting=false;
  // MultiSelectorController.onClick ends with randomize(): the next design of the same card.
  if(accepted&&action==='place')model.randomizeCityDesign(designs);
  if(id!==version)return;reset();if(!accepted)status='stale';else void tick().then(hover.resume);
 }
 // Derived text stays stable across snapshots; direct view reads would reset every tick.
 $effect(()=>{void text;void definitionId;void floors;void side;void direction;void color;void action;untrack(reset);});
 $effect(()=>{const p=picked;if(p)untrack(()=>{reset();x=p.x;y=p.y;detectCoordinates=false;if(autoLevel)level=p.z;void check();});});
 $effect(()=>{const current=fixedCityFence(view.read);if(fence&&(fence!==current||result&&!currentQuote(view.read,result.query))&&!submitting){reset();status='stale';}if(view.connection!=='ready'||view.role==='observer')untrack(reset);});
 $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();});
 const reasons={invalidPlacement:'cityInvalid',...railwayReasons,stationGround:'stationGround',stationNotFound:'stationNotFound',unavailableStationBinding:'railBinding'} as const;
</script>
<section class="tool-card track-task city-task" use:primaryAction aria-label={text.cityTask}>
 <h2>{text.cityTask}</h2>
 <form onsubmit={e=>{e.preventDefault();void check();}}>
 <fieldset disabled={view.pending}>
 <p data-testid="catalog-selection">{text.cityType}: {selected?.title}{#if selected?.orientation} · {selected.orientation}{/if}</p>
 <button type="button" onclick={()=>oncatalog('city')}>{text.chooseFromCatalog}</button>
 {#if selected}<p>{selected.description}</p><p>{text.stationaryDimensions}: {selected.sizeX} × {selected.sizeY} × {selected.kind==='variable'?floors/4:selected.minimumHeight} · {text.price}: ¥{validHeight?(BigInt(selected.unitPrice)*BigInt(selected.kind==='variable'?floors/4:1)).toLocaleString(view.locale):'—'}</p><ObjectProvenance id={definitionId} locale={view.locale}/><p>{[selected.group,selected.subgroup].filter(Boolean).join(' · ')} · {text[selected.computerCannotBuild?'cityManualOnly':'cityAutomaticEligible']}</p>{/if}
 {#if selected?.kind==='half'}
 <label>{text.cityHalfAction}<select aria-label={text.cityHalfAction} bind:value={action} onchange={edit}><option value="place">{text.cityHalfPlace}</option><option value="remove">{text.cityHalfRemove}</option></select></label>
 <!-- P9-10: halfvoxel ControllerForm side/direction/colour selectors live in the catalog card. -->
 <p data-testid="city-half-choice">{text.cityHalfSide}: {text[side==='fore'?'cityHalfFore':'cityHalfBack']} · {text.cityHalfDirection}: {text[(['signalNorth','signalEast','signalSouth','signalWest'] as const)[direction/2]]}{#if new Set(selected.halfVariants.map(v=>v.color)).size>1} · {text.cityHalfColor}: {color}{/if}</p>
 <p class="hint">{text.cityHalfHelp}</p>
 {/if}
 {#if selected?.kind==='variable'}<label>{text.cityHeight}<input aria-label={text.cityHeight} type="number" min={selected.minimumHeight*4} max={selected.maximumHeight*4} step="4" value={floors} oninput={event=>model.setCityChoice(definitionId,{height:event.currentTarget.valueAsNumber/4})}/></label>{/if}
 <div class="form-actions">{#if coordinateFields}<label>X<input aria-label={text.cityX} type="number" step="1" bind:value={x} oninput={()=>{detectCoordinates=true;edit();}}/></label><label>Y<input aria-label={text.cityY} type="number" step="1" bind:value={y} oninput={()=>{detectCoordinates=true;edit();}}/></label>{/if}<label>{text.cityLevel}<input aria-label={text.cityLevel} type="number" step="1" bind:value={level} oninput={()=>{autoLevel=false;edit();}}/></label></div>
 <label><input type="checkbox" bind:checked={autoLevel} onchange={()=>{detectCoordinates=true;edit();}}/>{text.railAutoLevel}</label>
 <button type="button" onclick={()=>{reset();onpick();}}>{text.cityPick}</button>
 </fieldset>
 <p class="hint">{text.cityHelp}</p>{#if action==='remove'}<p class="hint">{text.removalHoverHelp}</p>{/if}
 {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.stationCheck}</button>{/if}
 </form>
 <p role="status" data-testid="city-status">{status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:status==='missing'?text.cityMissing:result?result.legal?text.cityLegal:text[reasons[result.reason as keyof typeof reasons]??'geometryFailed']:text.cityPick}</p>
 {#if result}
 {#if result.losses.length}<details open><summary>{text.railLossDetails}</summary><ul>{#each result.losses as loss}<li>{text.railReclamationLoss}: {loss.ownerId} · {loss.position.x}, {loss.position.y}, {loss.position.z}</li>{/each}</ul></details>{/if}{/if}
 {#if level>heightCut}<button onclick={onreveal}>{text.revealPreview}</button>{/if}
 <div class="form-actions">{#if result}<p class="city-cost-review" data-testid="city-cost">{text.cornerCost}: ¥{BigInt(result.cost).toLocaleString(view.locale)} · {text.cityCells}: {result.positions.length}</p>{/if}<button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{text.cityConfirm}</button><button disabled={view.pending||(!result&&status!=='checking')} onclick={reset}>{text.cancelPreview}</button></div>
</section>

<style>.city-cost-review {flex-basis:100%;margin:0 0 4px;}</style>
