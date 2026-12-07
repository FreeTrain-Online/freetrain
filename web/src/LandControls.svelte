<script lang="ts">
 import CatalogPreview from './CatalogPreview.svelte';
 import ObjectProvenance from './ObjectProvenance.svelte';
 import {untrack} from 'svelte';
 import {messages} from './lib/localization.ts';
 import {landQuery,staticGroundDefinitions,groundCatalogDefinitions,mixedGroundDefinitions,forestGroundLabels,riceGroundDefinitions,vinylGroundDefinitions} from './lib/land-edit.ts';
 import {fenceDefinitions,fenceName,fenceSides} from './lib/fence-edit.ts';
 import type {RailwayPickPolicy} from './lib/railway-renderer.ts';
 import {currentQuote,constructionFence} from './lib/quote-validity.ts';
 import {WorldSpace} from './lib/map-geometry.ts';
 import {primaryAction} from './lib/primary-action.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {LandPreview,LandQuery,Position} from './generated/contracts.ts';
 let {model,view,picked,onpreview,onpick,level=$bindable(1),heightCut,onreveal}:{model:ShellModel;view:ShellState;picked?:{position:Position;side?:number};onpreview:(p?:LandPreview)=>void;onpick:()=>void;level?:number;heightCut:number;onreveal:()=>void}=$props();
 const text=$derived(messages[view.locale]);
 let ax=$state(0),ay=$state(0),ex=$state(0),ey=$state(0),action=$state<Exclude<LandQuery['action'],'inspect'>>('buy'),definitionId=$state(staticGroundDefinitions[0].reference.recipeId),autoLevel=$state(true),first=$state<Position>();
 let fenceId=$state(fenceDefinitions.find(d=>!d.remover)!.reference.recipeId),fenceMode=$state<'line'|'rectangle'>('line'),side=$state(0);
 let result=$state<LandPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'>('idle');
 let fence:string|undefined,version=0,request:AbortController|undefined,submitting=false;
 const selectedGround=$derived(action==='cover'?groundCatalogDefinitions.find(d=>d.reference.recipeId===definitionId):undefined);
 const editingFence=$derived(action==='fence');
 const fenceLine=$derived(editingFence&&fenceMode==='line');
 const definition=$derived(editingFence?fenceDefinitions.find(d=>d.reference.recipeId===fenceId)?.reference:selectedGround?.reference);
 const pickLabel=$derived(fenceLine?text.fencePick:selectedGround?.handler==='creek'?text.creekPick:text.landPick);
 function groundLabel(d:typeof groundCatalogDefinitions[number]){
  switch(d.handler){
   case 'creek':return text.groundCreek;
   case 'vinyl':return text[vinylGroundDefinitions.indexOf(d)===0?'groundVinylX':'groundVinylY'];
   case 'forest':{const labels=forestGroundLabels(d.reference.recipeId);return `${text[labels.species]} / ${text[labels.ground]}`;}
   case 'rice':return `${text.groundRicefield} ${riceGroundDefinitions.indexOf(d)+1}`;
   case 'random-land':return `${text.groundMixed} ${mixedGroundDefinitions.indexOf(d)+1}`;
   default:{const i=staticGroundDefinitions.indexOf(d);return `${text.groundFarmland} ${i%4+1} / ${Math.floor(i/4)+1}`;}
  }
 }
 const groundAction=$derived(action==='cover'||action==='removeCover'||action==='bulldoze'||editingFence);
 const help=$derived(editingFence?(fenceLine?text.fenceLineHelp:text.fenceRectangleHelp):action==='bulldoze'?text.groundBulldozeHelp:selectedGround?.handler==='creek'?text.creekLandHelp:selectedGround?.handler==='vinyl'?text.vinylLandHelp:
  selectedGround?.handler==='rice'?text.ricefieldHelp:action==='cover'||action==='removeCover'?`${text.groundHelp} ${text.forestPlantHelp}`:text.landHelp);
 const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
 function reset(){version++;request?.abort();result=undefined;status='idle';fence=undefined;onpreview();}
 export function cancelDraft(){const had=status!=='idle'||!!first;reset();first=undefined;return had;}
 // P9-03: Construction → 地表 / 土地売買 open this task on ground cover or trading.
 export function enter(value:'buy'|'cover'){action=value;}
 export function pickPolicy():RailwayPickPolicy{
  return first||!autoLevel?{kind:'sameLevel',level}:fenceLine?{kind:'railOrGround'}:{kind:'ground'};
 }
 export function fenceAnchor(){return fenceLine?first:undefined;}
 async function check(keepLevel=false){
  reset();if(blocked||!view.read)return;
  if(![ax,ay,ex,ey,level].every(Number.isSafeInteger)){status='failed';return;}
  if(autoLevel&&!keepLevel&&view.read.terrain){const s=new WorldSpace(view.read.map.width,view.read.map.height,view.read.map.levels),p={x:ax,y:ay,z:0};if(s.containsHorizontal(p)){const hv=s.storage(p);level=view.read.terrain.cells[hv.v*s.horizontalSize+hv.h].ground;}}
  const query=landQuery(view.read,{x:ax,y:ay,z:level},{x:ex,y:ey,z:level},action,definition,fenceLine?side:undefined);if(!query){status='failed';return;}
  fence=constructionFence(view.read);const id=version;request=new AbortController();status='checking';
  try{const p=await model.previewLand(query,request.signal);if(id!==version||fence!==constructionFence(view.read)||blocked)return;result=p;status='ready';onpreview(p);}catch{if(id===version)status='failed';}
 }
 async function commit(){
  if(blocked||status!=='ready'||!result?.legal||fence!==constructionFence(view.read))return;
  const id=version;submitting=true;const accepted=await model.send({kind:'tradeLand',query:result.query,expectedAmount:result.amount});submitting=false;
  if(id!==version)return;reset();first=undefined;if(!accepted)status='stale';
 }
 $effect(()=>{if(!editingFence)void text;void action;void definitionId;void fenceId;void fenceMode;untrack(cancelDraft);});
 $effect(()=>{
  const pick=picked;if(!pick)return;
  untrack(()=>{
   const p=pick.position;
   reset();
   if(!first){
    first={...p};ax=ex=p.x;ay=ey=p.y;level=p.z;
    const query=view.read&&landQuery(view.read,p,p,action,definition,fenceLine?side:undefined);
    if(query)onpreview({query,legal:false,reason:'draft',amount:'0',cells:[],reclaimed:[],positions:[p]});
   }else{
    ex=p.x;ey=p.y;first=undefined;
    if(pick.side!==undefined)side=pick.side;
    void check(editingFence);
   }
  });
 });
 $effect(()=>{const read=view.read;if(fence&&(fence!==constructionFence(read)||result&&!currentQuote(read,result.query))&&!submitting){untrack(reset);status='stale';}if(view.connection!=='ready'||view.role==='observer')untrack(cancelDraft);});
 $effect(()=>()=>{version++;request?.abort();onpreview();});
 const skipped=$derived(result?.cells.filter(c=>!['buyable','sellable','placeable','removable'].includes(c.status))??[]);
 const skipReasons={outside:'landOutside',underground:'landUnderground',protected:'landProtected',owned:'landAlreadyOwned',notProperty:'landNotProperty',vacant:'landNotProperty',uneven:'groundUneven',notCover:'groundNotCover'} as const;
 const eligible=$derived(result?.cells.filter(c=>['buyable','sellable','placeable','removable'].includes(c.status))??[]);
 const edgeCount=$derived(eligible.reduce((count,c)=>count+(c.fenceEdges?.filter(e=>c.status==='placeable'||e.previous!==null).length??0),0));
</script>
<section class="tool-card track-task land-task" use:primaryAction aria-label={text.landTask}>
 <h2>{text.landTask}</h2>
 <form onsubmit={e=>{e.preventDefault();first=undefined;void check();}}>
 <fieldset disabled={view.pending}>
 <label>{text.landAction}<select aria-label={text.landAction} bind:value={action}><option value="buy">{text.landBuy}</option><option value="sell">{text.landSell}</option><option value="cover">{text.groundPlace}</option><option value="removeCover">{text.groundRemove}</option><option value="bulldoze">{text.groundBulldoze}</option><option value="fence">{text.fence}</option></select></label>
 {#if action==='cover'}<label>{text.groundType}<select aria-label={text.groundType} bind:value={definitionId}>{#each groundCatalogDefinitions as d}<option value={d.reference.recipeId}>{groundLabel(d)} · ¥{BigInt(d.price).toLocaleString(view.locale)}</option>{/each}</select></label><CatalogPreview id={definitionId} unavailable={text.geometryFailed}/><ObjectProvenance id={definitionId} locale={view.locale}/>{/if}
 {#if editingFence}
  <label class="fence-type">{text.fenceType}<select aria-label={text.fenceType} bind:value={fenceId}>{#each fenceDefinitions as d}<option value={d.reference.recipeId}>{text[fenceName(d.reference.recipeId)]}</option>{/each}</select></label>
  <CatalogPreview id={fenceId} unavailable={text.geometryFailed}/><ObjectProvenance id={fenceId} locale={view.locale}/>
  <div class="form-actions">
   <label>{text.fenceShape}<select aria-label={text.fenceShape} bind:value={fenceMode}><option value="line">{text.fenceLine}</option><option value="rectangle">{text.fenceRectangle}</option></select></label>
   {#if fenceLine}<label>{text.fenceSide}<select aria-label={text.fenceSide} bind:value={side} onchange={cancelDraft}>{#each fenceSides as label,i}<option value={i}>{text[label]}</option>{/each}</select></label>{/if}
  </div>
 {/if}
 <div class="form-actions"><label>{text.landAnchorX}<input aria-label={text.landAnchorX} type="number" bind:value={ax} oninput={cancelDraft}/></label><label>{text.landAnchorY}<input aria-label={text.landAnchorY} type="number" bind:value={ay} oninput={cancelDraft}/></label></div>
 <div class="form-actions"><label>{text.landEndX}<input aria-label={text.landEndX} type="number" bind:value={ex} oninput={cancelDraft}/></label><label>{text.landEndY}<input aria-label={text.landEndY} type="number" bind:value={ey} oninput={cancelDraft}/></label></div>
 <label>{text.landLevel}<input aria-label={text.landLevel} type="number" bind:value={level} oninput={()=>{autoLevel=false;cancelDraft();}}/></label>
 <label><input type="checkbox" bind:checked={autoLevel} onchange={cancelDraft}/>{text.railAutoLevel}</label>
 <button type="button" onclick={()=>{cancelDraft();onpick();}}>{pickLabel}</button>
 </fieldset><p class="hint">{help}</p><button disabled={blocked||status==='checking'}>{text[editingFence?'fenceReview':groundAction?'groundCheck':'landCheck']}</button>
 </form>
 <p role="status" data-testid="land-status">{status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:result?result.legal?text[editingFence?'fenceReviewReady':groundAction?'groundReviewReady':'cityLegal']:result.reason==='noEligibleCells'?text.landNoCells:result.reason==='moneyLimit'?text.moneyLimit:text.cityInvalid:pickLabel}</p>
 {#if result}<details><summary>{text.landSkipped}: {skipped.length}</summary><ul>{#each skipped as c}<li>{c.position.x}, {c.position.y}, {c.position.z} · {text[editingFence&&c.status==='notCover'?'fenceEmpty':skipReasons[c.status as keyof typeof skipReasons]??'landNotProperty']}</li>{/each}</ul></details>
 {#if result.reclaimed.length}<details open><summary>{text.landReclaimed}: {result.reclaimed.length}</summary><ul>{#each result.reclaimed as r}<li>{r.ownerId} · {r.position.x}, {r.position.y}, {r.position.z}{#if !groundAction} · ¥{(BigInt(r.value)+BigInt(r.removalCost)).toLocaleString(view.locale)}{/if}</li>{/each}</ul></details>{/if}{/if}
 {#if level>heightCut}<button onclick={onreveal}>{text.revealPreview}</button>{/if}
 <div class="form-actions">{#if result}<p style="flex-basis:100%;margin:0" data-testid="land-counts">{#if editingFence}{text.fenceEdges}: {edgeCount}{:else}{text.landSelected}: {eligible.length}{/if} · {text.landSkipped}: {skipped.length}</p><p style="flex-basis:100%;margin:0" data-testid="land-amount">{text[action==='sell'?'landCredit':'landDebit']}: ¥{BigInt(result.amount).toLocaleString(view.locale)}</p>{/if}<button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{text[editingFence?'fenceConfirm':groundAction?'groundConfirm':'landConfirm']}</button><button disabled={view.pending||(!first&&!result&&status!=='checking')} onclick={cancelDraft}>{text.cancelPreview}</button></div>
</section>
<style>
 .fence-type {display:grid;gap:2px;margin-top:4px;}
</style>
