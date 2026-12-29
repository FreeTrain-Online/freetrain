<script lang="ts">
  import {onDestroy,untrack} from 'svelte';
  // ExAV TrainPlacementController (車両の配置). A click on the map acts at once: it places the selected train with
  // its tail there, or turns it round when it is already standing there. Adapted (owner direction): 撤去 is a
  // button for the selected train, not a mode for map clicks.
  import {fleetRecoveryReason,fleetStateLabel,fleetWaitingAtSignal} from './lib/fleet-recovery.ts';
  import type {ShellModel,ShellState} from './lib/shell-model.ts';
  import type {PlacementOutline} from './lib/map-renderer.ts';
  import {placementKey} from './lib/placement-hover.ts';
  import type {Position,FleetDeploymentQuery} from './generated/contracts.ts';
  import {messages} from './lib/localization.ts';
  import {coordinateFields} from './lib/dev-mode.ts';
  /** placement: the Owned trains page, which has its own Withdraw button. Otherwise the selected object's own actions.
   * acting: an action is on its way to the server.
   * onoutline: the cells a click would fill with the selected train, or the pointed track where it cannot stand. */
  let {model,view,trainId,disabled,unsaved=false,placement=false,acting=$bindable(false),onmove,onoutline}:{model:ShellModel;view:ShellState;trainId:string;disabled:boolean;unsaved?:boolean;placement?:boolean;acting?:boolean;onmove?:(id:string)=>void;onoutline?:(outline:PlacementOutline|undefined)=>void}=$props();
  const text=$derived(messages[view.locale]),read=$derived(view.read!),train=$derived(read.mixed?.fleet?.trains.find(t=>t.id===trainId));
  const placed=$derived(!!train&&train.state!=='unplaced');
  const blocked=$derived(disabled||unsaved);
  const reason=$derived(train?fleetRecoveryReason(read,train):undefined);
  const reasons={missingRail:'deploymentMissingRail',carOccupied:'deploymentOccupied',duplicateCell:'deploymentDuplicate',invalidPlacementHeading:'deploymentHeading',outside:'deploymentOutside',unboundJunctionController:'deploymentUnbound',trainAlreadyPlaced:'deploymentState',trainNotPlaced:'deploymentState'} as const;
  type Problem=(typeof reasons)[keyof typeof reasons]|'deploymentFailed'|'deploymentPlaced'|'stockDirtyHint';
  let x=$state(0),y=$state(0),z=$state(1),problem=$state<Problem>();
  $effect(()=>{void trainId;void read.worldEpoch;problem=undefined;});
  $effect(()=>{if(!unsaved&&problem==='stockDirtyHint')problem=undefined;});
  const placeable=$derived(placement&&!blocked&&!!train&&!placed);
  const voxelAt=(p:Position)=>read.mixed?.voxels.find(v=>v.position.x===p.x&&v.position.y===p.y&&v.position.z===p.z);
  const deploymentQuery=(action:FleetDeploymentQuery['action'],id:string,tail:Position|null):FleetDeploymentQuery=>
    ({expectedWorldEpoch:read.worldEpoch,expectedRevision:read.revision,expectedMinute:read.tick,expectedContentVersion:read.contentVersion!,trainId:id,action,tail,reverse:false});
  // Port addition: a mouse over track outlines what a click there would do, as in the construction tools (lib/placement-hover.ts).
  let hoverKey='',hoverTimer:ReturnType<typeof setTimeout>|undefined,hoverRequest:AbortController|undefined;
  function clearHover(){if(!hoverKey)return;hoverKey='';clearTimeout(hoverTimer);hoverRequest?.abort();hoverRequest=undefined;onoutline?.(undefined);}
  /** The pointer is over this rail or ground, or has left the map. */
  export function hover(position?:Position){
    const track=placeable&&position&&voxelAt(position)?.traffic?.rail?position:undefined,key=track?placementKey(track):'';
    if(key===hoverKey)return;
    clearHover();
    if(track){hoverKey=key;hoverTimer=setTimeout(()=>void outline(track),40);}
  }
  async function outline(tail:Position){
    const request=hoverRequest=new AbortController();
    try{
      const quote=await model.previewFleetDeployment(deploymentQuery('place',trainId,tail),request.signal);
      if(hoverRequest===request)onoutline?.(quote.legal?{legal:true,cells:quote.cars.map(c=>c.location),train:quote}:{legal:false,cells:[tail]});
    }catch{if(hoverRequest===request)clearHover();} // The next movement asks again.
  }
  $effect(()=>{void trainId;void read.worldEpoch;void placeable;untrack(clearHover);});
  onDestroy(clearHover);
  async function act(action:FleetDeploymentQuery['action'],id:string,tail:Position|null=null){
    if(blocked||acting)return;
    const epoch=read.worldEpoch,query=deploymentQuery(action,id,tail);
    acting=true;problem=undefined;
    try{
      // The server quote gives the action its 12-hour validity in a running world, as for a purchase.
      const quote=await model.previewFleetDeployment(query,new AbortController().signal);
      if(quote.legal)await model.send({kind:'deployFleet',query}); // A refusal is announced with every other command result.
      else problem=reasons[quote.reason as keyof typeof reasons]??'deploymentFailed';
    }catch{if(view.read?.worldEpoch===epoch)problem='deploymentFailed';}
    finally{acting=false;}
  }
  export function withdraw(){void act('withdraw',trainId);}
  /** TrainPlacementController.onClick. `hit` is the train whose picture was clicked, which can stand over the next voxel. */
  export function pick(position:Position|undefined,hit?:string){
    if(unsaved){problem='stockDirtyHint';return;}
    if(blocked||acting||!train)return;
    const standing=position&&voxelAt(position)?.traffic?.car?.trainId;
    if(placed&&(hit===trainId||standing===trainId))void act('reverse',trainId);
    else if(placed)problem='deploymentPlaced';
    else if(position)void act('place',trainId,position);
  }
</script>
<section class="deployment-controls" aria-label={placement?text.deployTrain:text.fleetOperations}>
  {#if train&&!placement}
    <h3>{text.fleetOperations}</h3>
    <p data-testid="fleet-state">{text.trainState}: {text[fleetStateLabel[train.state]]}{train.forwarding?` · ${text.fleetForwarding}`:''}</p>
  {/if}
  {#if train&&fleetWaitingAtSignal(read,train)}<p data-testid="fleet-wait-harbor">{text.fleetSignalWaiting}</p>{/if}
  {#if reason}<p role="status" data-testid="fleet-recovery-reason">{text[reason]}{placement?'':` ${text.fleetRecoveryHelp}`}</p>{/if}
  <div class="form-actions">
    {#if placement&&!placed&&view.role!=='observer'}
      <p class="deployment-hint">{text.deploymentHint}</p>
    {:else if placement}
      <button type="button" disabled={blocked||acting||!placed} onclick={()=>act('reverse',trainId)}>{text.fleetReverse}</button>
      <button type="button" disabled={!train?.cars[0].state.location} onclick={()=>onmove?.(trainId)}>{text.trainMove}</button>
    {:else if placed}
      <button type="button" disabled={blocked||acting} onclick={withdraw}>{text.withdrawTrain}</button>
      <button type="button" disabled={blocked||acting} onclick={()=>act('reverse',trainId)}>{text.fleetReverse}</button>
    {/if}
  </div>
  {#if problem}<p role="alert">{text[problem]}</p>{/if}
  {#if placement&&coordinateFields}
    <form onsubmit={event=>{event.preventDefault();pick({x,y,z});}}>
      <fieldset class="deployment-target" disabled={blocked||acting} aria-label={text.deploymentCoordinates}>
        <label class="field">X<input aria-label="X" type="number" step="1" required bind:value={x}/></label>
        <label class="field">Y<input aria-label="Y" type="number" step="1" required bind:value={y}/></label>
        <label class="field">Z<input aria-label="Z" type="number" min="0" max={read.map.levels-1} step="1" required bind:value={z}/></label>
        <button type="submit">{text.deploymentApply}</button>
      </fieldset>
    </form>
  {/if}
</section>
