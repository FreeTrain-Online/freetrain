<script lang="ts">
  import { messages, type Locale } from './lib/localization.ts';
  import { roadExtensions } from './lib/road-extensions.ts';

  let { locale }: { locale: Locale } = $props();
  const text = $derived(messages[locale]);
  // P9-12: Road → アクセサリ/自動車 (their source forms list nothing) are this disclosure of
  // Road construction, which the Road item opens (P9-03-A14).
</script>

<!-- Informational only: no bundled item exists to select, place or remove. -->
<details data-testid="road-extensions">
  <summary>{text.roadExtensions}</summary>
  <dl class="details">
    {#each roadExtensions as extension (extension.sourceType)}
      <div><dt>{text[extension.label]}</dt><dd data-testid="road-extension-{extension.sourceType}">{extension.count ? extension.count.toLocaleString(locale) : text.roadExtensionNone}</dd></div>
    {/each}
  </dl>
  <p class="hint">{text.roadExtensionHelp}</p>
</details>
