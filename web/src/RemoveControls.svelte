<script lang="ts">
  import ScrollFrame from './ScrollFrame.svelte';
  import TaskPreview from './TaskPreview.svelte';
  import TaskReview from './TaskReview.svelte';
  import {constructionFence,currentQuote} from './lib/quote-validity.ts';
  import {fixedCityAt,fixedCityQuery} from './lib/fixed-city-edit.ts';
  import { untrack } from 'svelte';
  import { createPlacementHover, placementKey } from './lib/placement-hover.ts';
  import { primaryAction } from './lib/primary-action.ts';
  import { messages } from './lib/localization.ts';
  import { coordinateFields } from './lib/dev-mode.ts';
  import { railwayRevision, railwayReasons, railwayStartLevel } from './lib/railway-edit.ts';
  import { stationBuildingAt, stationBuildingQuery, stationBuildingFence } from './lib/station-building-edit.ts';
  import { removalAt, removalQuery } from './lib/object-removal.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  import type { Selection } from './lib/map-renderer.ts';
  import type { Position, RemovalPreview, RemovalQuery, StationBuildingPreview } from './generated/contracts.ts';
  let {model,view,picked,level=$bindable(1),heightCut,onpreview,onstationpreview,oncitypreview,onpoints,onreset,onreveal}:
    {model:ShellModel;view:ShellState;picked?:Selection|Position;level?:number;heightCut:number;onpreview:(preview?:RemovalPreview)=>void;onstationpreview:(preview?:StationBuildingPreview)=>void;oncitypreview:(preview?:import('./generated/contracts.ts').FixedCityPreview)=>void;onpoints:(points:Position[])=>void;onreset:()=>void;onreveal:()=>void}=$props();
  const text=$derived(messages[view.locale]);
  const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
  let mode=$state<'single'|'line'>('single'),point=$state<'from'|'to'>('from');
  let ax=$state(0),ay=$state(0),bx=$state(0),by=$state(0),hasA=$state(false),hasB=$state(false);
  let autoLevel=$state(true),autoCoordinates=true;
  let result=$state<RemovalPreview>(),stationResult=$state<StationBuildingPreview>();
  let stationTarget=$state(false),cityTarget=$state(false),cityResult=$state<import('./generated/contracts.ts').FixedCityPreview>();
  const preview=$derived(cityResult??stationResult??result);
  function currentFence(){return stationTarget||cityTarget?stationBuildingFence(view.read):constructionFence(view.read);}
  let status=$state<'idle'|'checking'|'ready'|'failed'|'stale'|'terrain'>('idle');
  let fence=$state<string>(),submitting=$state(false);
  let version=0,request:AbortController|undefined;
  let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined;
  // A quote picked by touch, typed coordinates or an inspector's Remove button
  // waits for Confirm: the pointer crossing the map does not replace it.
  let held=false;
  const kinds={terrain:'terrain',forest:'removeForest',creek:'removeCreek',terrace:'removeTerraceObject',slope:'removeSlope',pier:'removePier',railway:'railway',line:'removeLine',groundCover:'groundRemove'} as const;
  const reasons={...railwayReasons,terrainRequired:'removeTerrainHelp',noRailway:'removeNoRailway',nothingRemovable:'removeNothing',operationUnavailable:'removeUnavailable',stationNotFound:'stationNotFound',unavailableStationBinding:'railBinding'} as const;
  function reset(){clearTimeout(hoverTimer);hoverKey='';held=false;version++;request?.abort();result=undefined;stationResult=undefined;cityResult=undefined;oncitypreview();fence=undefined;status='idle';onpreview();onstationpreview();}
  function points(){onpoints([...(hasA?[{x:ax,y:ay,z:level}]:[]),...(mode==='line'&&hasB?[{x:bx,y:by,z:level}]:[])]);}
  function edit(){reset();points();}
  function detectLevel(){if(autoLevel&&autoCoordinates&&view.read){const z=railwayStartLevel(view.read,{x:ax,y:ay},heightCut);if(z!==undefined){level=z;autoCoordinates=false;}}}
  function editStart(){hasA=true;autoCoordinates=true;edit();}
  function choosePoint(next:'from'|'to'){reset();if(next==='to'&&hasA)detectLevel();point=next;points();}
  export function pickMode(){return mode==='single'&&autoLevel?'object':autoLevel&&point==='from'?'auto':'level';}
  export function cancelDraft(){const had=hasA||hasB||status!=='idle';reset();hasA=false;hasB=false;point='from';autoCoordinates=true;onpoints([]);onreset();return had;}
  // ExAV removal acts on click (RailRoadController.onClick → SingleRailRoad.remove,
  // StructPlacementController.remove): with a mouse, the object under the pointer
  // (or the line from A) is quoted as the pointer moves and a left click removes
  // it at once. Touch and typed coordinates keep the review and Confirm.
  const hover=createPlacementHover<Selection|Position>({
    placing:()=>!blocked&&!held&&(mode==='single'||hasA&&point==='to'),key:()=>hoverKey,
    clear:()=>{reset();if(mode==='single')hasA=false;else hasB=false;points();},
    quote:(t,key,place)=>{
      reset();hoverKey=key;const position='kind' in t?t.position:t,selected=mode==='single'&&'kind' in t?t:undefined;
      if(mode==='single'){ax=position.x;ay=position.y;if(autoLevel)level=position.z;autoCoordinates=false;}else{bx=position.x;by=position.y;}
      if(place)void check(selected,true);else hoverTimer=setTimeout(()=>void check(selected),40);
    },
    ready:()=>status==='ready'&&!!preview?.legal,commit:()=>void commit()},
    t=>'kind' in t?`${t.kind}/${'id' in t?t.id:''}/${placementKey(t.position)}`:placementKey(t));
  export const hoverPlacement=hover.hover,placeAt=hover.place;
  async function check(selected?:Selection,place=false){
    const key=hoverKey;reset();hoverKey=key;if(blocked||!view.read)return;
    const read=view.read,revision=railwayRevision(read);if(revision===undefined)return;
    detectLevel();hasA=true;if(mode==='line')hasB=true;points();
    if(![ax,ay,level,...(mode==='line'?[bx,by]:[])].every(Number.isSafeInteger)){status='failed';return;}
    const position={x:ax,y:ay,z:level};
    stationTarget=mode==='single'&&!!stationBuildingAt(read,position);
    cityTarget=mode==='single'&&!!fixedCityAt(read,position);
    if(cityTarget){
      const query=fixedCityQuery(read,position,null,true);if(!query)return;
      fence=currentFence();status='checking';request=new AbortController();const id=version;
      try{const p=await model.previewFixedCity(query,request.signal);if(id!==version||fence!==currentFence()||blocked)return;cityResult=p;status='ready';oncitypreview(p);if(place&&p.legal)await commit();}catch{if(id===version)status='failed';}
      return;
    }
    if(stationTarget){
      const query=stationBuildingQuery(read,position,null,true);
      if(!query){status='terrain';return;}
      fence=currentFence();status='checking';request=new AbortController();const id=version;
      try{
        const preview=await model.previewStationBuilding(query,request.signal);
        if(id!==version||fence!==currentFence()||blocked)return;
        stationResult=preview;status='ready';onstationpreview(preview);if(place&&preview.legal)await commit();
      }catch{if(id===version)status='failed';}
      return;
    }
    const query:RemovalQuery|undefined=mode==='line'?{
      expectedWorldEpoch:read.worldEpoch,expectedMinute:read.tick,expectedGeometryRevision:revision,expectedContentVersion:read.contentVersion as RemovalQuery['expectedContentVersion'],
      position:{x:ax,y:ay,z:level},end:{x:bx,y:by,z:level},expectedEntityId:'0',expectedEntityRevision:'0',
    }:selected?removalQuery(read,selected):removalAt(read,{x:ax,y:ay,z:level});
    if(!query){status='terrain';return;}
    fence=constructionFence(read);status='checking';request=new AbortController();const id=version;
    try{
      const preview=await model.previewRemoval(query,request.signal);
      if(id!==version||fence!==currentFence()||blocked)return;
      result=preview;status='ready';onpreview(preview);if(place&&preview.legal)await commit();
    }catch{if(id===version)status='failed';}
  }
  async function commit(){
    if(blocked||status!=='ready'||!preview?.legal||fence!==currentFence())return;
    const id=version;submitting=true;
    const accepted=await model.send(cityResult?{kind:'editFixedCity',query:cityResult.query,expectedCost:cityResult.cost}:stationResult?{kind:'editStationBuilding',query:stationResult.query,expectedCost:stationResult.cost}:{kind:'removeObject',query:result!.query});submitting=false;
    if(id!==version)return;
    if(accepted)cancelDraft();else {reset();status='stale';}
  }
  $effect(()=>{const p=picked;if(p)untrack(()=>{
    if(blocked)return;
    const position='kind' in p?p.position:p;
    reset();
    if(mode==='single'||point==='from'){
      ax=position.x;ay=position.y;if(autoLevel)level=position.z;hasA=true;autoCoordinates=false;
      if(mode==='line')point='to';
    }else{bx=position.x;by=position.y;hasB=true;}
    points();if(mode==='single'||hasA&&hasB){void check(mode==='single'&&'kind' in p?p:undefined);held=true;}
  });});
  $effect(()=>{
    const current=currentFence();
    if(fence&&(fence!==current||(cityResult||stationResult||result)&&!currentQuote(view.read,(cityResult||stationResult||result)!.query))&&!submitting){reset();status='stale';}
    if(view.connection!=='ready'||view.role==='observer')untrack(()=>cancelDraft());
  });
  $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();onstationpreview();oncitypreview();onpoints([]);});
</script>

<section class="tool-card track-task remove-task" use:primaryAction aria-label={text.removeTool}>
  <h2>{text.removeTool}</h2>
  <TaskPreview subject={{kind:'remove'}} unavailable={text.catalogPreviewUnavailable}/>
  <label>{text.removeMode}<select aria-label={text.removeMode} bind:value={mode} disabled={view.pending} onchange={cancelDraft}><option value="single">{text.removeSingle}</option><option value="line">{text.removeLine}</option></select></label>
  <form onsubmit={event=>{event.preventDefault();void check();held=true;}}>
    <div class="form-actions">
      <label>{text.removeLevel}<input aria-label={text.removeLevel} type="number" min="0" max={(view.read?.map.levels??1)-1} step="1" bind:value={level} disabled={view.pending} oninput={event=>{autoLevel=false;level=event.currentTarget.valueAsNumber;edit();}}/></label>
      <label><input type="checkbox" aria-label={text.railAutoLevel} bind:checked={autoLevel} disabled={view.pending} onchange={()=>{autoCoordinates=true;edit();}}/>{text.railAutoLevel}</label>
    </div>
    {#if coordinateFields}<fieldset disabled={view.pending}><legend>{text[mode==='line'?'railFrom':'removeSingle']}</legend><div class="form-actions">
      <label>X<input aria-label={text[mode==='line'?'railFromX':'removeX']} type="number" step="1" bind:value={ax} oninput={editStart}/></label>
      <label>Y<input aria-label={text[mode==='line'?'railFromY':'removeY']} type="number" step="1" bind:value={ay} oninput={editStart}/></label>
      {#if mode==='line'}<button type="button" aria-pressed={point==='from'} onclick={()=>choosePoint('from')}>{text.railPickFrom}</button>{/if}
    </div></fieldset>{/if}
    {#if mode==='line'&&coordinateFields}
      <fieldset disabled={view.pending}><legend>{text.railTo}</legend><div class="form-actions">
        <label>X<input aria-label={text.railToX} type="number" step="1" bind:value={bx} oninput={()=>{hasB=true;edit();}}/></label>
        <label>Y<input aria-label={text.railToY} type="number" step="1" bind:value={by} oninput={()=>{hasB=true;edit();}}/></label>
        <button type="button" aria-pressed={point==='to'} onclick={()=>choosePoint('to')}>{text.railPickTo}</button>
      </div></fieldset>
    {/if}
    {#if coordinateFields}<button disabled={blocked||status==='checking'}>{text.previewRemoval}</button>{/if}
  </form>
  <TaskReview {view} idle={status==='idle'} help={text[mode==='line'?'taskHelpLineRemove':'removePick']} onreveal={level>heightCut?onreveal:undefined} testid="remove-status" problem={status==='failed'||status==='stale'||status==='terrain'||!!preview&&!preview.legal} status={status==='checking'?text.checkingGeometry:status==='failed'?text.geometryFailed:status==='stale'?text.removeStale:status==='terrain'?text.removeTerrainHelp:preview?preview.legal?text.removeReady:text[reasons[preview.reason as keyof typeof reasons]??'removeUnavailable']:text[mode==='line'?(point==='from'?'railPickFrom':'railPickTo'):'removePick']}>
    {#if cityResult}<p data-testid="city-remove-cost">{text.cornerCost}: ¥{BigInt(cityResult.cost).toLocaleString(view.locale)}</p>{/if}
    {#if stationResult}<p data-testid="station-cost">{text.cornerCost}: ¥{BigInt(stationResult.cost).toLocaleString(view.locale)} · {text.stationCells}: {stationResult.positions.length}</p>{/if}
    {#if hasA&&(preview||coordinateFields)}<p data-testid="remove-target">{cityResult?text.cityTask:stationResult?text.stationBuildingTab:result?text[kinds[result.objectKind]]:text[mode==='line'?'removeLine':'removeSingle']}{#if coordinateFields}{' · '}{ax}, {ay}, {level}{#if mode==='line'&&hasB} → {bx}, {by}, {level}{/if}{:else if preview?.positions.length}{' · '}{text.removeAffected}: {preview.positions.length}{/if}</p>{/if}
    {#if coordinateFields&&preview?.positions.length}
      <details><summary>{text.removeAffected} ({preview.positions.length})</summary><ScrollFrame style="margin-block:1em"><ul class="rail-losses">{#each preview.positions as p}<li>{p.x}, {p.y}, {p.z}</li>{/each}</ul></ScrollFrame></details>
    {/if}
    {#if !coordinateFields&&result?.skipped.length}
      <p>{text.removeSkipped}: {result.skipped.length} · {[...new Set(result.skipped.map(s=>text[reasons[s.reason as keyof typeof reasons]??'removeUnavailable']))].join(' ')}</p>
    {:else if result?.skipped.length}
      <details open><summary>{text.removeSkipped} ({result.skipped.length})</summary><ul class="remove-skips">{#each result.skipped as s}<li>{s.position.x}, {s.position.y}, {s.position.z}: {text[reasons[s.reason as keyof typeof reasons]??'removeUnavailable']}</li>{/each}</ul></details>
    {/if}
    {#snippet actions()}<button class="primary" disabled={blocked||status!=='ready'||!preview?.legal} onclick={commit}>{text.confirmRemoval}</button><button disabled={view.pending||!hasA&&!hasB&&status==='idle'} onclick={cancelDraft}>{text.cancelPreview}</button>{/snippet}
  </TaskReview>
</section>
