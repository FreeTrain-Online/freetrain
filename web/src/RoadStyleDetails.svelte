<script lang="ts">
  import type { Definition } from './generated/contracts.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import { messages, type Locale } from './lib/localization.ts';
  import { roadStyle, roadStyleMetadata } from './lib/road-art.ts';

  let { definition, locale, showName = false }: { definition: Definition; locale: Locale; showName?: boolean } = $props();
  const text = $derived(messages[locale]);
  const style = $derived(roadStyle(definition));
  let metadata = $state<ReturnType<typeof roadStyleMetadata>>();
  let unavailable = $state(false);
  $effect(() => {
    const selected = style?.definition;
    metadata = undefined;
    unavailable = false;
    if (!selected) return;
    let active = true;
    void bundledCatalog().then(catalog => {
      if (active) metadata = roadStyleMetadata(catalog, selected);
    }).catch(() => { if (active) unavailable = true; });
    return () => { active = false; };
  });
</script>

{#if style}
  {#if showName}<p data-testid="road-selection">{text[style.label]}</p>{/if}
  <p class="hint">{text[style.description]}</p>
  {#if metadata}<p class="hint" data-testid="road-style-metadata">{text.roadStreetShoulder.replace('{count}', String(metadata.lanes))}</p>
  {:else if unavailable}<p class="hint">{text.roadBinding}</p>{/if}
{/if}
