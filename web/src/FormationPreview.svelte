<script lang="ts">
  import {trainPreview,trainPreviewSize} from './lib/catalog-preview.ts';
  import {shownAppearance} from './lib/shown-appearance.svelte.ts';
  import {previewCars,type Stock} from './lib/stock-catalog.ts';
  import {messages,type Locale} from './lib/localization.ts';
  import ToolIcon from './ToolIcon.svelte';
  let {stock,label,locale}:{stock:Stock;label:string;locale:Locale}=$props();
  const text=$derived(messages[locale]);
  // TrainTradingDialog's day and night buttons. Adapted: ExAV's switch the whole map's night view;
  // these change only the picture, which otherwise looks like the map does now.
  let chosen=$state<boolean>();
  const night=$derived(chosen??shownAppearance.night),cars=$derived(previewCars(stock));
  let src=$state(''),failed=$state(false),variant=$state(''),subject='';
  $effect(()=>{
    // A change of light redraws the same train in place (P9-05; TrainTradingDialog updatePreview).
    const ids=cars,light={season:shownAppearance.season,night},key=JSON.stringify(ids);let active=true;failed=false;
    if(key!==subject){subject=key;src='';}
    void trainPreview(ids,light).then(value=>{if(active){src=value;variant=`${light.season}/${light.night?'night':'day'}`;}}).catch(()=>{if(active){src='';failed=true;}});
    return ()=>{active=false;};
  });
</script>
<div class="formation-preview">
  <div class="formation-light" role="group" aria-label={text.dayNight}>
    <button type="button" aria-label={text.stockPreviewDay} title={text.stockPreviewDay} aria-pressed={!night} onclick={()=>{chosen=false;}}><ToolIcon name="alwaysDay"/></button>
    <button type="button" aria-label={text.stockPreviewNight} title={text.stockPreviewNight} aria-pressed={night} onclick={()=>{chosen=true;}}><ToolIcon name="alwaysNight"/></button>
  </div>
  <div class="formation-picture" data-car-count={cars.length} data-variant={src?variant:undefined}>
    {#if src}<img {src} width={trainPreviewSize.width} height={trainPreviewSize.height} alt={label}/>{:else}<span title={failed?text.catalogPreviewUnavailable:undefined}>{failed?'—':'…'}</span>{/if}
  </div>
</div>
