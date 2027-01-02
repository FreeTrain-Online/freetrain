<script lang="ts">
 import {messages} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {cityQuery} from './lib/city-edit.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {CityPreview} from './generated/contracts.ts';
 let {model,view,id}:{model:ShellModel;view:ShellState;id:string}=$props();
 const text=$derived(messages[view.locale]);
 // Keyed by owner so the previous reading stays on screen while the next tick's query is in flight.
 let result=$state<{id:string;value:CityPreview}>();
 $effect(()=>{
  const read=view.read,target=id,controller=new AbortController();
  const query=read&&cityQuery(read,target);
  if(!query||view.connection!=='ready'){result=undefined;return;}
  void model.cityInformation(query,controller.signal).then(value=>{
   if(!controller.signal.aborted)result={id:target,value};
  }).catch(()=>{});
  return ()=>controller.abort();
 });
 const population=$derived(result?.id===id?result.value.population:undefined);
 // Outgoing and incoming have no fixed ceiling (schools and stadiums report few residents), so each half
 // spans the largest of the three counts.
 const half=(n:number)=>`${50*n/Math.max(1,population!.residents,population!.outgoing,population!.incoming)}%`;
 const fmt=(n:number)=>new Intl.NumberFormat(view.locale).format(n);
</script>
{#if population}<div data-testid="city-population">
 <dl class="details">
  <div><dt>{text.cityLandValue}</dt><dd data-testid="city-land-value">{formatMoney(BigInt(population.landValue),view.locale)}</dd></div>
  <div><dt>{text.cityResidents}</dt><dd data-testid="city-residents">{fmt(population.residents)}</dd></div>
 </dl>
 <div class="population-flow" role="group" aria-label={text.cityFlow}>
  <div class="population-flow-labels">
   <span>{text.cityFlowOut} <strong data-testid="city-outgoing">{fmt(population.outgoing)}</strong></span>
   <span>{text.cityFlowIn} <strong data-testid="city-incoming">{fmt(population.incoming)}</strong></span>
  </div>
  <div class="population-flow-meter" aria-hidden="true">
   <span class="population-flow-out" style:width={half(population.outgoing)}></span>
   <span class="population-flow-in" style:width={half(population.incoming)}></span>
  </div>
 </div>
</div>{/if}
<style>
 .population-flow { margin: 8px 0; }
 .population-flow-labels { display: flex; justify-content: space-between; gap: 8px; font-variant-numeric: tabular-nums; }
 .population-flow-meter { position: relative; height: 12px; margin-top: 2px; background: #fff; border: 1px solid var(--border); }
 .population-flow-meter::after { content: ''; position: absolute; left: 50%; top: -3px; bottom: -3px; width: 2px; margin-left: -1px; background: var(--ink); }
 .population-flow-out, .population-flow-in { position: absolute; top: 0; bottom: 0; }
 .population-flow-out { right: 50%; background: #c0392b; }
 .population-flow-in { left: 50%; background: #2e8b3e; }
</style>
