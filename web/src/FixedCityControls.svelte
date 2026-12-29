<script lang="ts">
 import TaskReview from './TaskReview.svelte';
 import TaskPreview from './TaskPreview.svelte';
 import {currentQuote} from './lib/quote-validity.ts';
 import {WorldSpace} from './lib/map-geometry.ts';
 import {untrack,tick} from 'svelte';
 import {createPlacementHover,placementKey} from './lib/placement-hover.ts';
 import {messages} from './lib/localization.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {cityCatalogChoice,fixedCityDefinition,fixedCityCatalog,fixedCityQuery,fixedCityFence,halfDiamondSvgPoints,resolveHalfPointerSelection,type CityPointerTarget} from './lib/fixed-city-edit.ts';
 import {railwayReasons} from './lib/railway-edit.ts';
 import ObjectProvenance from './ObjectProvenance.svelte';
 import {catalogItems,cityDesigns,signalDirections} from './lib/building-catalog.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {CityHalfSelection,Position,FixedCityPreview} from './generated/contracts.ts';
 let {model,view,picked,onpreview,level=$bindable(1),heightCut,onreveal,oncatalog}:{model:ShellModel;view:ShellState;picked?:Position;onpreview:(p?:FixedCityPreview)=>void;level?:number;heightCut:number;onreveal:()=>void;oncatalog:(category:import('./lib/building-catalog.ts').CatalogCategory)=>void}=$props();
 const text=$derived(messages[view.locale]);
 const halfSides=['back','fore'] as const;
 // The shell replaces its view on every publication: derive the members the catalog list depends on, or it is
 // rebuilt several times a second. Raw state keeps its reads off a deep proxy.
 const locale=$derived(view.locale),cityChoices=$derived(view.cityChoices);
 let catalog=$state.raw<Awaited<ReturnType<typeof bundledCatalog>>>();
 $effect(()=>{let active=true;void bundledCatalog().then(c=>{if(active)catalog=c;});return()=>{active=false;};});
 const items=$derived(catalog?fixedCityCatalog(catalog,locale):[]);
 const definitionId=$derived(view.catalogSelections.city);
 const selected=$derived(items.find(d=>d.reference.recipeId===definitionId));
 const designs=$derived(cityDesigns(catalogItems('city',locale,catalog,{cityChoices}).find(i=>i.variants.some(v=>v.id===definitionId)),definitionId));
 let x=$state(0),y=$state(0),autoLevel=$state(true),action=$state<'place'|'remove'>('place');
 const choice=$derived(cityCatalogChoice(definitionId,view.cityChoices));
 const floors=$derived(choice.height*4),side=$derived(choice.side),direction=$derived(choice.direction),color=$derived(choice.color);
 const validHeight=$derived(Number.isSafeInteger(floors)&&floors%4===0&&!!selected&&floors>=selected.minimumHeight*4&&floors<=selected.maximumHeight*4);
 const pictured=$derived(selected?.kind==='variable'&&!validHeight?undefined:choice);
 let detectCoordinates=true;
 let result=$state<FixedCityPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'|'missing'>('idle');
 let hoveredHalf=$state<CityHalfSelection>();
 let fence=$state<string>(),submitting=false,version=0,request:AbortController|undefined;
 let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){clearTimeout(hoverTimer);hoverKey='';hoveredHalf=undefined;version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
 export function cancelDraft(){const had=status!=='idle';reset();return had;}
 export function usesAutomaticPick(){return autoLevel;}
 function edit(){reset();}
 function chooseHalfSide(nextSide:'back'|'fore'){
  if(!selected||selected.kind!=='half')return;
  const fits=(d:number)=>selected.halfVariants.some(v=>v.side===(nextSide==='fore'?1:0)&&v.direction===d&&v.color===color);
  const nextDir=(fits(direction)?direction:(signalDirections.find(d=>fits(d.value))?.value??direction)) as 0|2|4|6;
  model.setCityChoice(definitionId,{side:nextSide,direction:nextDir});
  void tick().then(hover.resume);
 }
 function chooseHalfDirection(nextDir:0|2|4|6){
  if(!selected||selected.kind!=='half')return;
  model.setCityChoice(definitionId,{direction:nextDir});
  void tick().then(hover.resume);
 }
 export function rotateHalf():boolean{
  if(!selected||selected.kind!=='half')return false;
  const supported=signalDirections.map(d=>d.value).filter(d=>selected.halfVariants.some(v=>v.direction===d&&v.side===(side==='fore'?1:0)&&v.color===color));
  if(supported.length<2)return false;
  chooseHalfDirection(supported[(supported.indexOf(direction)+1)%supported.length]);
  return true;
 }
 export function flipHalf():boolean{
  if(!selected||selected.kind!=='half')return false;
  const nextSide:'back'|'fore'=side==='back'?'fore':'back';
  if(!selected.halfVariants.some(v=>v.side===(nextSide==='fore'?1:0)))return false;
  chooseHalfSide(nextSide);
  return true;
 }
 function resolveTargetHalf(target:CityPointerTarget):CityHalfSelection|undefined{
  return view.read&&selected?.kind==='half'?resolveHalfPointerSelection(view.read,target.position,definitionId,choice,action,target.offset):undefined;
 }
 function targetKey(target:CityPointerTarget):string{
  const half=resolveTargetHalf(target);
  return half?`${placementKey(target.position)}:${half.side}:${half.direction}:${half.color}`:placementKey(target.position);
 }
 // ExAV MultiSelectorController / HVControllerImpl: onMouseMove moves the alpha-blended ghost
 // (and half-voxel cursor) with the pointer and onClick builds or removes at once.
 // Touch and typed coordinates keep the explicit Check/Confirm review.
 const hover=createPlacementHover<CityPointerTarget>({placing:()=>!blocked,key:()=>hoverKey,
  clear:reset,
  quote:(target,key,place)=>{reset();hoverKey=key;x=target.position.x;y=target.position.y;detectCoordinates=false;if(autoLevel)level=target.position.z;
   const resolvedHalf=resolveTargetHalf(target);
   if(place)void check(true,resolvedHalf);else hoverTimer=setTimeout(()=>void check(false,resolvedHalf),40);},
  ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()},targetKey);
 export const hoverPlacement=hover.hover,placeAt=hover.place;
 async function check(place=false,resolvedHalf?:CityHalfSelection){
  const key=hoverKey;reset();hoverKey=key;hoveredHalf=resolvedHalf;if(blocked||!view.read)return;
  if(![x,y,level,floors].every(Number.isSafeInteger)||floors%4!==0||!selected){status='failed';return;}
  const read=view.read;
  if(autoLevel&&detectCoordinates&&read.terrain){
   const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),p={x,y,z:0};
   if(space.containsHorizontal(p)){const cell=space.storage(p);level=read.terrain.cells[cell.v*space.horizontalSize+cell.h].ground;}
  }
  const half=selected.kind==='half'?(resolvedHalf??{side,direction,color}):undefined;
  const query=fixedCityQuery(read,{x,y,z:level},fixedCityDefinition(definitionId)!.reference,selected.kind==='half'&&action==='remove',selected.kind==='variable'?floors/4:undefined,half);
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
 {#if selected}<TaskPreview subject={{kind:'design',id:definitionId,choice:pictured}} unavailable={text.catalogPreviewUnavailable}/>{/if}
 <form onsubmit={e=>{e.preventDefault();void check();}}>
 <fieldset disabled={view.pending}>
 <p data-testid="catalog-selection">{text.cityType}: {selected?.title}{#if selected?.orientation} · {selected.orientation}{/if}</p>
 <button type="button" onclick={()=>oncatalog('city')}>{text.chooseFromCatalog}</button>
 {#if selected}<p>{selected.description}</p><p>{text.stationaryDimensions}: {selected.sizeX} × {selected.sizeY} × {selected.kind==='variable'?floors/4:selected.minimumHeight} · {text.price}: ¥{validHeight?(BigInt(selected.unitPrice)*BigInt(selected.kind==='variable'?floors/4:1)).toLocaleString(view.locale):'—'}</p><ObjectProvenance id={definitionId} locale={view.locale}/><p>{[selected.group,selected.subgroup].filter(Boolean).join(' · ')} · {text[selected.computerCannotBuild?'cityManualOnly':'cityAutomaticEligible']}</p>{/if}
 {#if selected?.kind==='half'}
 <label>{text.cityHalfAction}<select aria-label={text.cityHalfAction} bind:value={action} onchange={edit}><option value="place">{text.cityHalfPlace}</option><option value="remove">{text.cityHalfRemove}</option></select></label>
 <div class="city-half-controls">
  <div role="group" aria-label={text.cityHalfSide}>
   <span class="hint">{text.cityHalfSide}</span>
   <div class="catalog-option-buttons">
    {#each halfSides.filter(s => selected.halfVariants.some(v => v.side === (s === 'fore' ? 1 : 0))) as s}
     <button type="button" aria-pressed={side===s} disabled={view.pending} onclick={()=>chooseHalfSide(s)}><svg class="half-diamond-icon" viewBox="0 0 20 12" aria-hidden="true"><polygon points="10,1 19,6 10,11 1,6" fill="none" stroke="currentColor" stroke-width="1.2"/><polygon points={halfDiamondSvgPoints(direction,s)} fill="currentColor" fill-opacity="0.72"/></svg>{text[s==='fore'?'cityHalfFore':'cityHalfBack']}</button>
    {/each}
   </div>
  </div>
  <div role="group" aria-label={text.cityHalfDirection}>
   <span class="hint">{text.cityHalfDirection}</span>
   <div class="catalog-option-buttons">
    {#each signalDirections.filter(d => selected.halfVariants.some(v => v.direction === d.value && v.side === (side === 'fore' ? 1 : 0) && v.color === color)) as d}
     <button type="button" aria-pressed={direction===d.value} disabled={view.pending} onclick={()=>chooseHalfDirection(d.value)}>{text[d.label]}</button>
    {/each}
   </div>
  </div>
 </div>
 <p data-testid="city-half-choice">{text.cityHalfSide}: {text[(hoveredHalf?.side??side)==='fore'?'cityHalfFore':'cityHalfBack']} · {text.cityHalfDirection}: {text[(['signalNorth','signalEast','signalSouth','signalWest'] as const)[(hoveredHalf?.direction??direction)/2]]}{#if new Set(selected.halfVariants.map(v=>v.color)).size>1} · {text.cityHalfColor}: {color}{/if}</p>
 {/if}
 {#if selected?.kind==='variable'}<label>{text.cityHeight}<input aria-label={text.cityHeight} type="number" min={selected.minimumHeight*4} max={selected.maximumHeight*4} step="4" value={floors} oninput={event=>model.setCityChoice(definitionId,{height:event.currentTarget.valueAsNumber/4})}/></label>{/if}
 <div class="form-actions">{#if coordinateFields}<label>X<input aria-label={text.cityX} type="number" step="1" bind:value={x} oninput={()=>{detectCoordinates=true;edit();}}/></label><label>Y<input aria-label={text.cityY} type="number" step="1" bind:value={y} oninput={()=>{detectCoordinates=true;edit();}}/></label>{/if}<label>{text.cityLevel}<input aria-label={text.cityLevel} type="number" step="1" bind:value={level} oninput={()=>{autoLevel=false;edit();}}/></label></div>
 <label><input type="checkbox" bind:checked={autoLevel} onchange={()=>{detectCoordinates=true;edit();}}/>{text.railAutoLevel}</label>
 </fieldset>
 {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.stationCheck}</button>{/if}
 </form>
 <TaskReview {view} idle={status==='idle'} help={text[selected?.kind==='half'&&action==='remove'?'removePick':'taskHelpCity']} onreveal={level>heightCut?onreveal:undefined} testid="city-status" problem={status==='failed'||status==='stale'||status==='missing'||!!result&&!result.legal} status={status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:status==='missing'?text.cityMissing:result?result.legal?text.cityLegal:text[reasons[result.reason as keyof typeof reasons]??'geometryFailed']:''}>
   {#if result}<p data-testid="city-cost">{text.cornerCost}: ¥{BigInt(result.cost).toLocaleString(view.locale)} · {text.cityCells}: {result.positions.length}{#if !coordinateFields&&result.losses.length}{' · '}{text.railLosses}: {result.losses.length}{/if}</p>{/if}
   {#if coordinateFields&&result?.losses.length}<details open><summary>{text.railLossDetails}</summary><ul>{#each result.losses as loss}<li>{text.railReclamationLoss}: {loss.ownerId} · {loss.position.x}, {loss.position.y}, {loss.position.z}</li>{/each}</ul></details>{/if}
   {#snippet actions()}<button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{text.cityConfirm}</button><button disabled={view.pending||(!result&&status!=='checking')} onclick={reset}>{text.cancelPreview}</button>{/snippet}
 </TaskReview>
</section>
