<script lang="ts">
 // P9-12: ExAV's View → 地価の検査 (LandValueInspectorPlugin) activates LandValueInspector, a controller
 // window reading 「カーソルを移動して地価を表示」. While it is active, each mouse move over the map writes
 // 地価：<World.landValue[loc]> to the status bar for the ground under the cursor (GroundDisambiguator).
 // The port retired its status line (OWNER-MESSAGE-TICKER-2026-12-08), so this panel is the controller
 // window and carries the readout (P9-12-A02); a click or tap also reports, for touch screens (P9-12-A03).
 // Beyond ExAV (whose LandValueInspector MapOverlay is commented out): while open, MapView paints the
 // land value heatmap; this panel carries its legend (lib/land-value-map.ts explains the fixed scale).
 import {messages} from './lib/localization.ts';
 import LandValue from './LandValue.svelte';
 import {landValueLegend} from './lib/land-value-map.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position} from './generated/contracts.ts';
 let {model,view,position,available}:{model:ShellModel;view:ShellState;position?:Position;available:boolean}=$props();
 const text=$derived(messages[view.locale]);
 const money=(n:number)=>`¥${n.toLocaleString(view.locale)}`;
 const legend=landValueLegend();
</script>
<section class="land-value-inspection" aria-label={text.menuLandValue} data-testid="land-value-inspection">
 <p class="hint">{text[available?'landValueProbeHint':'landValueProbeUnavailable']}</p>
 {#if available}
  <div aria-live="polite" aria-atomic="true">
   <LandValue {model} {view} {position} locationLabel={text.landValuePointed}/>
  </div>
  <h3>{text.landValueLegend}</h3>
  <ul class="land-value-legend" data-testid="land-value-legend">
   {#each legend as row (row.band)}
    <li><span class="swatch" style:background={row.color} aria-hidden="true"></span>{row.band===0?text.landValueLegendNone:row.max===undefined?`${money(row.min)}+`:`${money(row.min)}–${money(row.max)}`}</li>
   {/each}
  </ul>
 {/if}
</section>
