<script lang="ts">
  import { messages, type Locale } from './lib/localization.ts';
  import { colorSchemes, schemeName } from './lib/ui-preferences.ts';
  let { locale, scheme, onchange }: { locale: Locale; scheme: string; onchange: (value: string) => void } = $props();
  const text = $derived(messages[locale]);
</script>
<label class="field">{text.colorScheme}<select aria-label={text.colorScheme} value={scheme} onchange={event => onchange(event.currentTarget.value)}>
  {#each colorSchemes() as option (option.id)}<option value={option.id}>{schemeName(option, locale)}</option>{/each}
</select></label>
