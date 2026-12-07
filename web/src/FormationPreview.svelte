<script lang="ts">
  import {formationPreview} from './lib/catalog-preview.ts';
  import {shownAppearance} from './lib/shown-appearance.svelte.ts';
  let {cars,label,unavailable}:{cars:string[];label:string;unavailable:string}=$props();
  let preview=$state<{src:string;width:number;height:number}>(),failed=$state(false),variant=$state(''),subject='';
  $effect(()=>{
    // An appearance change redraws the same formation in place (P9-05; TrainTradingDialog updatePreview).
    const ids=cars,light={season:shownAppearance.season,night:shownAppearance.night},key=JSON.stringify(ids);let active=true;failed=false;
    if(key!==subject){subject=key;preview=undefined;}
    void formationPreview(ids,light).then(value=>{if(active){preview=value;variant=`${light.season}/${light.night?'night':'day'}`;}}).catch(()=>{if(active)failed=true;});
    return ()=>{active=false;};
  });
</script>
<div class="formation-preview" aria-label={label} data-car-count={cars.length} data-variant={preview?variant:undefined}>
  {#if preview}<img src={preview.src} width={preview.width} height={preview.height} alt={label}/>{:else}<span title={failed?unavailable:undefined}>{failed?'—':'…'}</span>{/if}
</div>
