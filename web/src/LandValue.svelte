<script lang="ts">
 import {messages} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {landQuery} from './lib/land-edit.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position,LandPreview} from './generated/contracts.ts';
 // locationLabel: the Land value inspection panel's readout, which also shows the reply's own location.
 let {model,view,position,locationLabel,building=false}:{model:ShellModel;view:ShellState;position?:Position;locationLabel?:string;building?:boolean}=$props();
 const text=$derived(messages[view.locale]);let result=$state<LandPreview>();
 // P9-12: a reply for an earlier position is never shown beside a newer one (the hover readout moves fast).
 const shown=$derived(position&&result&&result.query.anchor.x===position.x&&result.query.anchor.y===position.y&&result.query.anchor.z===position.z?result:undefined);
 // The panel holds its last reply, location included, until the newer one arrives: the location, value and
 // ownership always belong to one reply, and the readout never collapses while the pointer moves.
 let held=$state<LandPreview>();
 $effect(()=>{if(locationLabel&&shown?.legal)held=shown;});
 // Replacing the world clears the pointed location, and with it the held reply.
 $effect(()=>{if(!position||held&&held.query.expectedWorldEpoch!==view.read?.worldEpoch)held=undefined;});
 const display=$derived(locationLabel?held:shown);
 $effect(()=>{
  const read=view.read,p=position,controller=new AbortController();
  const query=read&&p&&landQuery(read,p,p,'inspect');
  if(query&&view.connection==='ready')void model.previewLand(query,controller.signal).then(value=>{if(!controller.signal.aborted)result=value;}).catch(()=>{if(!controller.signal.aborted)result=undefined;});
  return()=>controller.abort();
 });
</script>
{#if locationLabel}
 {@const at=display?.query.anchor}
 <p data-testid="land-probe-position">{locationLabel}: {at?`${at.x}, ${at.y}, ${at.z}`:'—'}</p>
{/if}
{#if display?.legal}
 {@const cell=display.cells[0]}
 <dl class="details" data-testid="land-inspector"><div><dt>{building?text.cityLandValue:text.landValue}</dt><dd data-testid="land-current-value">{formatMoney(cell.value,view.locale)}</dd></div></dl>
 {#if !building && (cell.status==='owned'||cell.status==='vacant')}
  <p>{cell.status==='owned'?text.landOwned:text.landUnowned}</p>
 {:else if locationLabel}
  <p aria-hidden="true">&nbsp;</p>
 {/if}
{:else if locationLabel}
 <!-- Nothing answered yet: the readout's layout with no value, so it does not jump on the first reply. -->
 <dl class="details" data-testid="land-inspector-fallback"><div><dt>{text.landValue}</dt><dd>—</dd></div></dl><p aria-hidden="true">&nbsp;</p>
{/if}
