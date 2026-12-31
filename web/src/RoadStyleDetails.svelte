<script lang="ts">
  import type { Definition } from './generated/contracts.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import { messages, type Locale } from './lib/localization.ts';
  import { roadDescription, roadStyle, roadStyleMetadata, roadTitle } from './lib/road-art.ts';
  import type { RenderCatalog } from './lib/content-recipes.ts';

  let { definition, locale, showName = false }: { definition: Definition; locale: Locale; showName?: boolean } = $props();
  const text = $derived(messages[locale]);
  const style = $derived(roadStyle(definition));
  let catalog = $state<RenderCatalog>();
  let metadata = $state<ReturnType<typeof roadStyleMetadata>>();
  let unavailable = $state(false);
  $effect(() => {
    const selected = style?.definition;
    metadata = undefined;
    unavailable = false;
    if (!selected) return;
    let active = true;
    void bundledCatalog().then(c => {
      if (!active) return;
      catalog = c;
      metadata = roadStyleMetadata(c, selected);
    }).catch(() => { if (active) unavailable = true; });
    return () => { active = false; };
  });
  const description = $derived(style ? roadDescription(style, locale, catalog) : '');
</script>

{#if style}
  {#if showName}<p data-testid="road-selection">{roadTitle(style, locale, catalog)}</p>{/if}
  {#if description}<p class="hint">{description}</p>{/if}
  {#if metadata}
    {#if metadata.style === 'street' && metadata.sidewalk === 'shoulder'}
      <p class="hint" data-testid="road-style-metadata">{text.roadStreetShoulder.replace('{count}', String(metadata.lanes))}{metadata.diagonal ? ` · ${text.roadDiagonalTag}` : ''}</p>
    {:else}
      <p class="hint" data-testid="road-style-metadata">{metadata.style} · {metadata.sidewalk} · {metadata.lanes}{metadata.diagonal ? ` · ${text.roadDiagonalTag}` : ''}</p>
    {/if}
  {:else if unavailable}<p class="hint">{text.roadBinding}</p>{/if}
{/if}
