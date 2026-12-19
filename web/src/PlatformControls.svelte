<script lang="ts">
 import {currentQuote} from './lib/quote-validity.ts';
 import {WorldSpace,offset} from './lib/map-geometry.ts';
 import {untrack,tick} from 'svelte';
 import {createPlacementHover} from './lib/placement-hover.ts';
 import {messages} from './lib/localization.ts';
 import {coordinateFields} from './lib/dev-mode.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import {stationBuildingFence} from './lib/station-building-edit.ts';
 import {widePlatformAt,widePlatformQuery,type PlatformPreview} from './lib/wide-platform-edit.ts';
 import {thinPlatformQuery} from './lib/thin-platform-edit.ts';
 import {railwayReasons} from './lib/railway-edit.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position,Heading} from './generated/contracts.ts';
 import {platformStyles,signalDirections,type CatalogCategory} from './lib/building-catalog.ts';
 let {model,view,picked,removeTarget,onpreview,onpick,onframe,oncatalog,level=$bindable(1),heightCut,onreveal}:{oncatalog:(category:CatalogCategory)=>void;model:ShellModel;view:ShellState;picked?:Position;removeTarget?:Position;onpreview:(p?:PlatformPreview)=>void;onpick:()=>void;onframe:(positions:Position[])=>void;level?:number;heightCut:number;onreveal:()=>void}=$props();
 const text=$derived(messages[view.locale]);
 let action=$state<'place'|'remove'>('place'),length=$state(4),secondLane=$state(false);
 // Platform styles and directions are built in, so they live on this task.
 const style=$derived(platformStyles.find(s=>s.id===view.catalogSelections.platform)??platformStyles[0]);
 const roof=$derived(style.roof),wide=$derived(style.wide),direction=$derived(view.platformDirection as Heading);
 let x=$state(0),y=$state(0),autoLevel=$state(true);
 let detectCoordinates=true;
 let result=$state<PlatformPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'|'missing'|'invalid'>('idle');
 let fence=$state<string>(),submitting=false,version=0,request:AbortController|undefined;
 let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){clearTimeout(hoverTimer);hoverKey='';version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
 export function cancelDraft(){const had=status!=='idle';reset();return had;}
 export function isRemoving(){return action==='remove';}
 export function pickPolicy(){return wide&&action==='place'?{kind:'widePlatform' as const,direction}:{kind:'railOrGround' as const};}
 export function usesAutomaticPick(){return autoLevel;}
 function edit(){reset();}
 // ExAV PlatformController: onMouseMove moves the platform ghost with the
 // pointer and onClick builds or removes at once. A mouse hover quotes the
 // platform at the pointer and a left click applies it; touch and typed
 // coordinates keep Check/Confirm.
 const hover=createPlacementHover({placing:()=>!blocked,key:()=>hoverKey,
  clear:reset,
  quote:(p,key,place)=>{reset();hoverKey=key;x=p.x;y=p.y;detectCoordinates=false;if(autoLevel)level=p.z;
   if(place)void check(true);else hoverTimer=setTimeout(()=>void check(),40);},
  ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()});
 export const hoverPlacement=hover.hover,placeAt=hover.place;
 async function check(place=false){
  const key=hoverKey;reset();hoverKey=key;if(blocked||!view.read)return;
  if(![x,y,level].every(Number.isSafeInteger)){status='failed';return;}
  if(!Number.isInteger(length)||length<1||length>100){status='invalid';return;}
  const read=view.read;
  if(autoLevel&&detectCoordinates&&read.terrain){
   const space=new WorldSpace(read.map.width,read.map.height,read.map.levels),p={x,y,z:0};
   if(space.containsHorizontal(p)){const d=wide?offset((direction+2)%8):{x:0,y:0},lane={x:x+d.x,y:y+d.y,z:0};
    if(!space.containsHorizontal(lane)){status='failed';return;}
    const cell=space.storage(lane);level=read.terrain.cells[cell.v*space.horizontalSize+cell.h].ground;}
  }
  const at=action==='remove'?widePlatformAt(read,{x,y,z:level}):undefined;
  const query=at||action==='place'&&wide?widePlatformQuery(read,{x,y,z:level},direction,length,secondLane,action==='remove'):thinPlatformQuery(read,{x,y,z:level},direction,length,roof,action==='remove');
  if(!query){status='missing';return;}
  fence=stationBuildingFence(read);const id=version;request=new AbortController();status='checking';
  try{const p=await ('secondLane' in query?model.previewWidePlatform(query,request.signal):model.previewThinPlatform(query,request.signal));if(id!==version||fence!==stationBuildingFence(view.read)||blocked)return;result=p;status='ready';onpreview(p);if(place&&p.legal)await commit();}
  catch{if(id===version)status='failed';}
 }
 async function commit(){
  if(blocked||!result?.legal||status!=='ready'||fence!==stationBuildingFence(view.read))return;
  const id=version;submitting=true;
  const accepted=await model.send('secondLane' in result.query?{kind:'editWidePlatform',query:result.query,expectedCost:result.cost}:{kind:'editThinPlatform',query:result.query,expectedCost:result.cost});submitting=false;
  if(id!==version)return;reset();if(!accepted)status='stale';else void tick().then(hover.resume);
 }
 // Derived text stays stable across snapshots; direct view reads would reset every tick.
 $effect(()=>{void text;void style;void direction;untrack(reset);});
 $effect(()=>{const p=removeTarget??picked;if(p)untrack(()=>{reset();if(removeTarget)action='remove';x=p.x;y=p.y;detectCoordinates=false;if(autoLevel||removeTarget)level=p.z;void check();});});
 $effect(()=>{const current=stationBuildingFence(view.read);if(fence&&(fence!==current||result&&!currentQuote(view.read,result.query))&&!submitting){reset();status='stale';}if(view.connection!=='ready'||view.role==='observer')untrack(reset);});
 $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();});
 const reasons={...railwayReasons,stationGround:'stationGround',platformNotFound:'platformNotFound',invalidPlatformGeometry:'platformGeometry',incompatiblePlatformRail:'platformRail',unavailableStationBinding:'railBinding'} as const;
</script>
<section class="platform-task" use:primaryAction aria-label={text.platformTab}>
 <p class="hint">{text.platformConnectionHelp}</p>
 <form onsubmit={e=>{e.preventDefault();void check();}}>
 <fieldset disabled={view.pending}>
 <label>{text.platformAction}<select aria-label={text.platformAction} bind:value={action} onchange={edit}><option value="place">{text.stationaryPlace}</option><option value="remove">{text.railRemove}</option></select></label>
 {#if action==='place'}
 <label>{text.platformStyle}<select aria-label={text.platformStyle} value={style.id} onchange={event=>model.selectCatalogItem('platform',event.currentTarget.value)}>{#each platformStyles as option}<option value={option.id}>{text[option.label]}</option>{/each}</select></label>
 <label>{text.platformDirection}<select aria-label={text.platformDirection} value={direction} onchange={event=>model.selectCatalogItem('platform',style.id,Number(event.currentTarget.value) as typeof view.platformDirection)}>{#each signalDirections as option}<option value={option.value}>{text[option.label]}</option>{/each}</select></label>
 {#if wide}<label class="automatic"><input type="checkbox" bind:checked={secondLane} onchange={edit}/>{text.platformSecondLane}</label>{/if}
 <label>{text.platformLength}<input aria-label={text.platformLength} type="number" min="1" max="100" step="1" bind:value={length} oninput={edit}/></label>
 <p>{text.stationUpkeep}: ¥{(180000n*BigInt(Number.isSafeInteger(length)?length:0)).toLocaleString(view.locale)}</p>
 {/if}
 <div class="form-actions">{#if coordinateFields}<label>X<input aria-label={text.platformX} type="number" step="1" bind:value={x} oninput={()=>{detectCoordinates=true;edit();}}/></label><label>Y<input aria-label={text.platformY} type="number" step="1" bind:value={y} oninput={()=>{detectCoordinates=true;edit();}}/></label>{/if}<label>{text.platformLevel}<input aria-label={text.platformLevel} type="number" step="1" bind:value={level} oninput={()=>{autoLevel=false;edit();}}/></label></div>
 <label class="automatic"><input type="checkbox" bind:checked={autoLevel} onchange={()=>{detectCoordinates=true;edit();}}/>{text.railAutoLevel}</label>
 <button type="button" onclick={()=>{reset();onpick();}}>{text.platformPick}</button>
 </fieldset>
 <p class="hint">{text[action==='place'?'placementHoverHelp':'removalHoverHelp']}</p>
 <details><summary>{text.help}</summary><p class="hint">{wide?text.platformWideHelp:text.platformHelp}</p></details>
 {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.stationCheck}</button>{/if}
 </form>
 <p role="status" data-testid="platform-status">{status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:status==='missing'?text.platformNotFound:status==='invalid'?text.platformGeometry:result?result.legal?text.platformLegal:text[reasons[result.reason as keyof typeof reasons]??'geometryFailed']:text.platformPick}</p>
 {#if level>heightCut}<button onclick={onreveal}>{text.revealPreview}</button>{/if}
 <div class="platform-confirm">
 {#if result}<p data-testid="platform-cost">{text.cornerCost}: ¥{BigInt(result.cost).toLocaleString(view.locale)} · {text.stationCells}: {result.positions.length}</p>
 {/if}
 {#if result?.positions.length}<button type="button" onclick={()=>onframe(result!.positions)}>{text.platformFrame}</button>{/if}
 <div class="form-actions"><button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{text[action==='remove'?'confirmRemoval':wide?'platformWideConfirm':'platformConfirm']}</button><button disabled={view.pending||(!result&&status!=='checking')} onclick={reset}>{text.cancelPreview}</button></div>
 </div>
</section>

<style>
 fieldset > label {display:grid;gap:3px;margin-block:6px;}
 fieldset > label.automatic {display:flex;align-items:center;}
 .platform-confirm {position:sticky;bottom:-8px;padding-block:4px;background:var(--ui-window-background);}
 .platform-confirm p {margin-block:4px;}
</style>
