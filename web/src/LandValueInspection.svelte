<script lang="ts">
 // P9-12: ExAV's View → 地価の検査 (LandValueInspectorPlugin) activates LandValueInspector, a controller
 // window reading 「カーソルを移動して地価を表示」. While it is active, each mouse move over the map writes
 // 地価：<World.landValue[loc]> to the status bar for the ground under the cursor (GroundDisambiguator).
 // The port retired its status line (OWNER-MESSAGE-TICKER-2026-12-08), so this panel is the controller
 // window and carries the readout (P9-12-A02); a click or tap also reports, for touch screens (P9-12-A03).
 import {messages} from './lib/localization.ts';
 import LandValue from './LandValue.svelte';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {Position} from './generated/contracts.ts';
 let {model,view,position,available}:{model:ShellModel;view:ShellState;position?:Position;available:boolean}=$props();
 const text=$derived(messages[view.locale]);
</script>
<section class="land-value-inspection" aria-label={text.menuLandValue} data-testid="land-value-inspection">
 <p class="hint">{text[available?'landValueProbeHint':'landValueProbeUnavailable']}</p>
 {#if available}
  <div aria-live="polite" aria-atomic="true">
   {#if position}
    <p data-testid="land-probe-position">{text.landValuePointed}: {position.x}, {position.y}, {position.z}</p>
    <LandValue {model} {view} {position}/>
   {:else}<p>{text.landValueProbeNone}</p>{/if}
  </div>
 {/if}
</section>
