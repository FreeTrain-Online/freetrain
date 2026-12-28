<script lang="ts">
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import { bundledPackId, objectOrigin, type ObjectOrigin } from './lib/object-provenance.ts';
  import { catalogHasPack } from './lib/catalog-index.ts';
  import { messages, type Locale } from './lib/localization.ts';
  let { id, packId = bundledPackId, locale, fields = ['author', 'plugin'] }: { id: string; packId?: string; locale: Locale; fields?: ('author' | 'plugin')[] } = $props();
  const text = $derived(messages[locale]);
  let origin = $state<ObjectOrigin>(), failed = $state(false);
  // Compared by value: each world update passes the same strings again, and the line must stay in place.
  const wantedId = $derived(id), wantedPack = $derived(packId), wantedLocale = $derived(locale);
  $effect(() => {
    const selected = wantedId, pack = wantedPack, language = wantedLocale; let active = true;
    origin = undefined; failed = false;
    // The composed catalog carries every enabled pack's browse document (multi-pack design §4).
    void bundledCatalog().then(catalog => {
      if (active && catalogHasPack(catalog, pack)) origin = objectOrigin(catalog, selected, language);
    }).catch(() => { if (active) failed = true; });
    return () => { active = false; };
  });
</script>
{#if origin}
  <span class="object-provenance">
    {#if fields.includes('author')}<span data-testid="object-author">{text.objectAuthor}: {origin.author ?? text.metadataNotSpecified}</span>{/if}
    {#if fields.includes('plugin')}<span data-testid="object-plugin">{text.objectPlugin}: {origin.plugin ?? text.metadataNotSpecified}</span>{/if}
  </span>
{:else if failed}
  <span class="object-provenance">{text.objectMetadataUnavailable}</span>
{/if}
