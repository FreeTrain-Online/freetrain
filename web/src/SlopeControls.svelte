<script lang="ts">
  import ScrollFrame from './ScrollFrame.svelte';
  import DirectionPictures from './DirectionPictures.svelte';
  import TaskReview from './TaskReview.svelte';
  import {constructionFence,currentQuote} from './lib/quote-validity.ts';
  import { untrack, tick } from 'svelte';
  import { createPlacementHover } from './lib/placement-hover.ts';
  import { primaryAction } from './lib/primary-action.ts';
  import type { Position, SlopePreview, SlopeQuery } from './generated/contracts.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  import { messages } from './lib/localization.ts';
  import { coordinateFields } from './lib/dev-mode.ts';
  import { railwayRevision, railwayReasons, railwayStartLevel } from './lib/railway-edit.ts';
  let {model,view,picked,level=$bindable(1),onpreview,onpoints,onreveal,heightCut}:
    {model:ShellModel;view:ShellState;picked?:Position;level?:number;onpreview:(p?:SlopePreview)=>void;onpoints:(p:Position[])=>void;onreveal:(level:number)=>void;heightCut:number}=$props();
  const text=$derived(messages[view.locale]);
  const slopeDirections=[{value:0,label:'slopeNorth'},{value:2,label:'slopeEast'},{value:4,label:'slopeSouth'},{value:6,label:'slopeWest'}] as const;
  let action=$state<'lay'|'remove'>('lay'),climb=$state<0|2|4|6>(2);
  let x=$state(0),y=$state(0),hasTarget=$state(false),autoLevel=$state(true);
  let result=$state<SlopePreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'>('idle');
  let fence=$state<string>(),submitting=$state(false);
  let version=0,request:AbortController|undefined;
  let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
  const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
  function reset(){clearTimeout(hoverTimer);hoverKey='';version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
  // The quote shows the whole ramp. The picked voxel needs a mark only without one.
  function points(){
    const quoted=result?result.members.length>0:status==='checking'||hoverKey!==''&&status!=='failed';
    onpoints(hasTarget&&!quoted?[{x,y,z:level}]:[]);
  }
  function edit(){reset();points();}
  export function usesAutomaticPick(){return autoLevel||action==='remove';}
  export function cancelDraft(){const had=hasTarget||status!=='idle';reset();hasTarget=false;onpoints([]);return had;}
  // A removal pick detects the ramp's direction from the slope under it.
  function target(p:Position){
    x=p.x;y=p.y;if(usesAutomaticPick())level=p.z;hasTarget=true;
    if(action==='remove'){
      const member=view.read?.mixed?.voxels.find(v=>v.position.x===x&&v.position.y===y&&v.position.z===level);
      const owner=view.read?.mixed?.slopes.find(s=>s.entityId===member?.ownerId);
      if(owner)climb=owner.climb as typeof climb;
    }
  }
  // ExAV SlopeRailRoadController.onMouseMove draws the ramp ghost at the pointer
  // and onClick builds or removes it at once. With a mouse the quote follows the
  // pointer and a left click applies it; touch and typed coordinates keep Check/Confirm.
  const hover=createPlacementHover({placing:()=>!blocked,key:()=>hoverKey,
    clear:cancelDraft,
    quote:(p,key,place)=>{reset();hoverKey=key;target(p);points();
      if(place)void check(false,true);else hoverTimer=setTimeout(()=>void check(false),40);},
    ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()});
  export const hoverPlacement=hover.hover,placeAt=hover.place;
  async function check(detect=true,place=false){
    if(blocked)return;const key=hoverKey;reset();hoverKey=key;const read=view.read,revision=railwayRevision(read);if(!read||revision===undefined)return;
    if(detect&&autoLevel){const z=railwayStartLevel(read,{x,y},heightCut);if(z!==undefined)level=z;}
    if(![x,y,level].every(Number.isSafeInteger)){status='failed';return;}
    hasTarget=true;
    const query:SlopeQuery={expectedWorldEpoch:read.worldEpoch,expectedMinute:read.tick,expectedGeometryRevision:revision,expectedContentVersion:read.contentVersion as SlopeQuery['expectedContentVersion'],position:{x,y,z:level},action,climb};
    const id=version;fence=constructionFence(read);status='checking';points();request=new AbortController();
    try{
      const preview=await model.previewSlope(query,request.signal);
      if(id!==version||fence!==constructionFence(view.read)||blocked)return;
      result=preview;status='ready';onpreview(preview);points();
      if(place&&preview.legal)await commit();
    }catch{if(id===version){status='failed';onpreview();points();}}
  }
  async function commit(){
    if(blocked||status!=='ready'||!result?.legal||fence!==constructionFence(view.read))return;
    const id=version,query=result.query;submitting=true;
    const accepted=await model.send({kind:'editSlope',query});submitting=false;
    if(id!==version)return;
    if(accepted){cancelDraft();void tick().then(hover.resume);}else {reset();status='stale';points();}
  }
  $effect(()=>{const p=picked;if(p)untrack(()=>{
    if(blocked)return;
    reset();target(p);
    points();void check(false);
  });});
  $effect(()=>{
    const current=constructionFence(view.read);
    if(fence&&(fence!==current||result&&!currentQuote(view.read,result.query))&&!submitting){reset();status='stale';untrack(points);}
    if(view.connection!=='ready'||view.role==='observer')untrack(()=>cancelDraft());
  });
  $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();onpoints([]);});
</script>
<section class="tool-card track-task slope-task" use:primaryAction aria-label={text.slopeTask}>
  <h2>{text.slopeTask}</h2>
  {#if action==='remove'}<p class="hint">{text.slopeRemovalHelp}</p>{/if}
  <form onsubmit={event=>{event.preventDefault();void check();}}>
    <div class="form-actions">
      <label>{text.railAction}<select aria-label={text.railAction} bind:value={action} disabled={view.pending} onchange={edit}><option value="lay">{text.railLay}</option><option value="remove">{text.railRemove}</option></select></label>
    </div>
    <DirectionPictures label={text.slopeDirection} options={slopeDirections.map(d=>({value:d.value,label:text[d.label]}))} value={climb} subject={climb=>({kind:'slope',climb})} disabled={view.pending} unavailable={text.catalogPreviewUnavailable} onchoose={d=>{climb=d;edit();}}/>
    <div class="form-actions">
      {#if coordinateFields}<label>X<input aria-label={text.slopeX} type="number" step="1" bind:value={x} disabled={view.pending} oninput={()=>{hasTarget=true;edit();}}/></label>
      <label>Y<input aria-label={text.slopeY} type="number" step="1" bind:value={y} disabled={view.pending} oninput={()=>{hasTarget=true;edit();}}/></label>{/if}
      <label>{text.slopeLevel}<input aria-label={text.slopeLevel} type="number" min="0" max={(view.read?.map.levels??1)-1} step="1" bind:value={level} disabled={view.pending} oninput={event=>{autoLevel=false;level=event.currentTarget.valueAsNumber;edit();}}/></label>
    </div>
    <label><input type="checkbox" aria-label={text.railAutoLevel} bind:checked={autoLevel} disabled={view.pending} onchange={edit}/>{text.railAutoLevel}</label>
    {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.slopeCheck}</button>{/if}
  </form>
  <TaskReview {view} idle={status==='idle'} help={text[action==='remove'?'taskHelpSlopeRemove':'taskHelpSlope']} onreveal={result?.members.some(m=>m.position.z>heightCut)?()=>onreveal(Math.max(...result!.members.map(m=>m.position.z))):undefined} testid="slope-status" problem={status==='failed'||status==='stale'||!!result&&!result.legal} status={status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.railStale:result?result.legal?text.railLegal:text[railwayReasons[result.reason as keyof typeof railwayReasons]??'geometryFailed']:text.slopePick}>
    {#if result}<p data-testid="slope-cost">{text.cornerCost}: {BigInt(result.cost).toLocaleString(view.locale)} · {text.railCells}: {result.members.length} · {text.railPiers}: {result.addedPiers.length} · {text.railLosses}: {result.losses.length}</p>{/if}
    {#if result}
      {#if coordinateFields}<p data-testid="slope-base">{text.slopeBase}: {result.base.x}, {result.base.y}, {result.base.z} → {result.base.z+1}</p>{/if}
      {#if coordinateFields}<details><summary>{text.slopeFootprint} ({result.members.length})</summary><ScrollFrame style="margin-block:1em"><ul class="rail-losses">{#each result.members as member}<li>{member.position.x}, {member.position.y}, {member.position.z} · {text[member.kind==='traffic'?'slopeRail':member.kind==='slopefiller'?'slopeInvisible':member.kind==='slopewall'?'slopeWall':'slopeSupport']}</li>{/each}</ul></ScrollFrame></details>{/if}
      {#if coordinateFields}{#if result.losses.length}<details open><summary>{text.railLossDetails}</summary><ScrollFrame style="margin-block:1em"><ul class="rail-losses" data-testid="slope-losses">{#each result.losses as loss}<li>{text[loss.kind==='pier'?'railPierLoss':'railAccessoryLoss']}: {loss.position.x}, {loss.position.y}, {loss.position.z} · {text.owner}: {loss.ownerId}{#if loss.supportedOwnerId}{' · '}{text.railwaySupportedOwner}: {loss.supportedOwnerId}{/if}</li>{/each}</ul></ScrollFrame></details>{/if}{/if}
    {/if}
    {#snippet actions()}<button class="primary" disabled={blocked||status!=='ready'||!result?.legal} onclick={commit}>{text.slopeConfirm}</button><button disabled={view.pending||(!hasTarget&&!result)} onclick={cancelDraft}>{text.cancelPreview}</button>{/snippet}
  </TaskReview>
</section>
