<script lang="ts">
 import {currentQuote} from './lib/quote-validity.ts';
 import {untrack,tick} from 'svelte';
 import {createPlacementHover,placementKey} from './lib/placement-hover.ts';
 import {messages} from './lib/localization.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import {stationBuildingFence} from './lib/station-building-edit.ts';
 import {passageQuery} from './lib/passage-edit.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position,PassagePreview,PassageQuery} from './generated/contracts.ts';
 import {passageMaterials,type CatalogCategory} from './lib/building-catalog.ts';
 let {model,view,picked,onpreview,onpick,onframe,oncatalog,level=$bindable(2),heightCut,onreveal}:{oncatalog:(category:CatalogCategory)=>void;model:ShellModel;view:ShellState;picked?:Position;onpreview:(p?:PassagePreview)=>void;onpick:()=>void;onframe:(p:Position[])=>void;level?:number;heightCut:number;onreveal:()=>void}=$props();
 const text=$derived(messages[view.locale]);
 let action=$state<'place'|'remove'>('place');
 // StationPassagewayController typeCombo is a built in task choice.
 const materialEntry=$derived(passageMaterials.find(m=>m.id===view.catalogSelections.passage)??passageMaterials[0]);
 const material=$derived(materialEntry.id as PassageQuery['material']);
 let part=$state<'passage'|'stairs'>('passage');
 let x=$state(0),y=$state(0),endX=$state(1),endY=$state(0),anchor=$state<Position>();
 let result=$state<PassagePreview>(),checking=$state(false),failed=$state(false),stale=$state(false);
 let fence=$state<string>(),version=0,request:AbortController|undefined;
 let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){clearTimeout(hoverTimer);hoverKey='';version++;request?.abort();fence=undefined;result=undefined;checking=false;failed=false;stale=false;onpreview();}
 function edit(){anchor=undefined;reset();}
 export function cancelDraft(){const had=!!result||checking||!!anchor;anchor=undefined;reset();return had;}
 export function isRemoving(){return action==='remove';}
 export function usesAutomaticPick(){return true;}
 export function pickPolicy(){return anchor?{kind:'sameLevel' as const,level:anchor.z}:{kind:'thinPlatformOrGround' as const};}
 // Source align4To: select the dominant horizontal axis at the anchor height.
 function aligned(p:Position,from:Position){return Math.abs(p.x-from.x)>=Math.abs(p.y-from.y)?{x:p.x,y:from.y}:{x:from.x,y:p.y};}
 // ExAV StationPassagewayController.onMouseMove: stairs follow the pointer; a
 // passage follows it from its anchor, and onClick builds or removes at once.
 // With a mouse, the first click still places the anchor; touch and typed
 // coordinates keep Check/Confirm.
 const hover=createPlacementHover({placing:()=>!blocked&&(part==='stairs'||!!anchor),key:()=>hoverKey,
  clear:reset,
  quote:(p,key,place)=>{reset();hoverKey=key;
   if(part==='stairs'){x=p.x;y=p.y;level=p.z;}else{const end=aligned(p,anchor!);endX=end.x;endY=end.y;}
   if(place)void check(true);else hoverTimer=setTimeout(()=>void check(),40);},
  ready:()=>!checking&&!!result?.legal,commit:()=>void commit()},
  p=>part==='stairs'||!anchor?placementKey(p):placementKey({...aligned(p,anchor),z:anchor.z}));
 export const hoverPlacement=hover.hover,placeAt=hover.place;
 async function check(place=false){
  const key=hoverKey;reset();hoverKey=key;if(blocked||!view.read)return;
  if(![x,y,endX,endY,level].every(Number.isSafeInteger)){failed=true;return;}
  const q=passageQuery(view.read,{x,y,z:level},part==='stairs'?{x,y,z:level}:{x:endX,y:endY,z:level},material,action==='remove',part);if(!q)return;
  fence=stationBuildingFence(view.read);const id=version;request=new AbortController();checking=true;
  try{const p=await model.previewPassage(q,request.signal);if(id!==version||blocked||fence!==stationBuildingFence(view.read))return;result=p;onpreview(p);if(place&&p.legal)await commit();}
  catch{if(id===version)failed=true;}finally{if(id===version)checking=false;}
 }
 async function commit(){
  if(blocked||!result?.legal||fence!==stationBuildingFence(view.read))return;
  const p=result;anchor=undefined;reset();const accepted=await model.send({kind:'editPassage',query:p.query,expectedCost:p.cost});
  if(accepted)void tick().then(hover.resume);
 }
 $effect(()=>{const p=picked;if(p)untrack(()=>{
  reset();if(part==='stairs'){x=p.x;y=p.y;level=p.z;void check();return;}if(!anchor){anchor=p;x=p.x;y=p.y;level=p.z;return;}
  const end=aligned(p,anchor);endX=end.x;endY=end.y;
  void check();
 });});
 // Derived text stays stable across snapshots; direct view reads would reset every tick.
 $effect(()=>{void text;void material;untrack(()=>{anchor=undefined;reset();});});
 $effect(()=>{if(fence&&(fence!==stationBuildingFence(view.read)||result&&!currentQuote(view.read,result.query))){reset();anchor=undefined;stale=true;}if(view.connection!=='ready'||view.role==='observer')untrack(()=>{anchor=undefined;reset();});});
 $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();});
</script>
<section class="passage-task" use:primaryAction aria-label={text.passageTab}>
 <p class="hint">{part==='stairs'?text.stairSummary:text.passageSummary}</p>
 <form onsubmit={e=>{e.preventDefault();void check();}}>
 <fieldset disabled={blocked}>
 <label>{text.passagePart}<select aria-label={text.passagePart} bind:value={part} onchange={edit}><option value="passage">{text.passageType}</option><option value="stairs">{text.stairType}</option></select></label>
 <label>{part==='stairs'?text.stairAction:text.passageAction}<select aria-label={part==='stairs'?text.stairAction:text.passageAction} bind:value={action} onchange={edit}><option value="place">{text.stationaryPlace}</option><option value="remove">{text.railRemove}</option></select></label>
 <label>{part==='stairs'?text.stairMaterial:text.passageMaterial}<select aria-label={part==='stairs'?text.stairMaterial:text.passageMaterial} value={material} onchange={event=>model.selectCatalogItem('passage',event.currentTarget.value)}>{#each passageMaterials as option}<option value={option.id}>{text[option.label]}</option>{/each}</select></label>
 <div class="form-actions">
 {#if coordinateFields}<label>{part==='stairs'?text.stairX:text.passageStartX}<input type="number" step="1" bind:value={x} oninput={edit}/></label>
 <label>{part==='stairs'?text.stairY:text.passageStartY}<input type="number" step="1" bind:value={y} oninput={edit}/></label>
 {#if part==='passage'}<label>{text.passageEndX}<input type="number" step="1" bind:value={endX} oninput={edit}/></label>
 <label>{text.passageEndY}<input type="number" step="1" bind:value={endY} oninput={edit}/></label>{/if}{/if}
 <label>{part==='stairs'?text.stairLevel:text.passageLevel}<input type="number" step="1" bind:value={level} oninput={edit}/></label>
 </div>
 <button type="button" onclick={()=>{anchor=undefined;reset();onpick();}}>{part==='stairs'?text.stairPick:text.passagePick}</button>
 {#if coordinateFields}<button disabled={checking}>{text.stationCheck}</button>{/if}
 </fieldset>
 </form>
 <p class="hint">{text[action==='place'?(part==='stairs'?'placementHoverHelp':'placementAnchorHelp'):part==='stairs'?'removalHoverHelp':'removalAnchorHelp']}</p>
 <details><summary>{text.help}</summary><p class="hint">{text.passageHelp}</p></details>
 <p role="status" data-testid="passage-status">{checking?text.checkingGeometry:failed?text.geometryFailed:stale?text.railStale:result?result.legal?(part==='stairs'?text.stairLegal:text.passageLegal):result.reason==='outside'?text.trainOutside:result.reason==='stairTarget'?text.stairTarget:result.reason==='stairNeighbor'?text.stairNeighbor:result.reason==='passageTarget'?text.passageTarget:result.reason==='moneyLimit'?text.moneyLimit:text.passageGeometry:anchor?text.passagePickEnd:part==='stairs'?text.stairPick:text.passagePick}</p>
 {#if level>heightCut}<button onclick={onreveal}>{text.revealPreview}</button>{/if}
 {#if result}<p data-testid="passage-cost">{text.cornerCost}: ¥{result.cost} · {text.stationCells}: {result.positions.length}</p>{/if}
 {#if result?.positions.length}<button type="button" onclick={()=>onframe(result!.positions)}>{text.passageFrame}</button>{/if}
 <div class="form-actions"><button class="primary" disabled={blocked||!result?.legal} onclick={commit}>{action==='remove'?text.confirmRemoval:part==='stairs'?text.stairConfirm:text.passageConfirm}</button><button disabled={view.pending||(!anchor&&!result&&!checking)} onclick={()=>{anchor=undefined;reset();}}>{text.cancelPreview}</button></div>
</section>
<style>
 fieldset > label {display:grid;gap:3px;margin-block:6px;}
 .form-actions label {max-width:7rem;display:grid;}
 input {min-width:0;width:100%;}
</style>
