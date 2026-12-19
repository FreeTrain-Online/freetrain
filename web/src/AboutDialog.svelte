<script lang="ts">
  // P9-13: Game → About FreeTrain Online (ExAV Help → FreeTrain Ex Avについて, AboutDialog). ExAV showed about.html's
  // copyright lines, the file version, and DirectDraw's free video memory and display mode. A browser has no video
  // memory figure or surface allocation (P9-D006, MAN-M07), so About shows the build, protocol, save format and the
  // world's and server's content identity instead, as selectable text (P9-13-A04/A05). About also carries the
  // readme's license preamble and LGPL notice (readme.txt / readme_ftexav.txt), with each copyright line once, and
  // opens Credits and License; the connect dialog shows it without a world's identity.
  import DecisionModal from './DecisionModal.svelte';
  import CreditsDialog from './CreditsDialog.svelte';
  import LicenseDialog from './LicenseDialog.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { aboutLines, deadHomepages, lineage, lineageIcons, portIcon, portLineage, type AboutIdentity } from './lib/content-diagnostics.ts';
  let { locale, identity, onclose }: { locale: Locale; identity: AboutIdentity; onclose: () => void } = $props();
  const text = $derived(messages[locale]);
  const labels = $derived({ build: text.aboutBuild, protocol: text.aboutProtocol, saveFormat: text.aboutSaveFormat, worldRules: text.aboutWorldRules,
    requiredContent: text.aboutRequiredContent, bundledContent: text.aboutBundledContent, optionalContent: text.aboutOptionalContent,
    contentSet: text.aboutContentSet, none: text.aboutNone });
  let nested = $state<'credits' | 'license'>();
  // about.html's layout: each line's icon to the left, the product in bold, the copyright and homepage right-aligned.
  const copyrights = $derived([
    ...lineage.map(e => ({ ...e, icon: lineageIcons[e.product], linked: !deadHomepages.has(e.url) })),
    { product: identity.app, ...portLineage, icon: portIcon, linked: true },
  ]);
</script>

<DecisionModal title={text.menuAbout} oncancel={onclose} wide>
  <div class="about-heading"><img src="/assets/ui/freetrain-online-logo.svg" width="120" height="61" alt=""/><strong>{identity.app}</strong></div>
  <dl class="details about-identity" aria-label={text.aboutIdentityLabel} data-testid="about-identity">
    {#each aboutLines(identity, labels) as [label, value], i}<div data-line={i}><dt>{label}</dt><dd>{value}</dd></div>{/each}
  </dl>
  <p data-testid="about-license-preamble">{text.licensePreamble}</p>
  <section class="about-lineage" data-testid="about-lineage">
    {#each copyrights as entry}
      <p data-product={entry.product}><img src={entry.icon} width="32" height="32" alt=""/><strong>{entry.product}</strong>
        <span>© Copyright by {entry.holder} et al, {entry.since}-</span>
        {#if entry.linked}<a href={entry.url} target="_blank" rel="noopener noreferrer">{entry.url}</a>{:else}<span>{entry.url}</span>{/if}</p>
    {/each}
  </section>
  <section data-testid="about-license">
    <p>{text.licenseFreeSoftware}</p>
    <p>{text.licenseWarranty}</p>
  </section>
  {#snippet actions()}
    <button type="button" aria-haspopup="dialog" onclick={() => { nested = 'credits'; }}>{text.credits}</button>
    <button type="button" aria-haspopup="dialog" onclick={() => { nested = 'license'; }}>{text.license}</button>
    <button type="button" class="primary" onclick={onclose}>{text.closeDialog}</button>
  {/snippet}
</DecisionModal>
{#if nested === 'credits'}<CreditsDialog {locale} onclose={() => { nested = undefined; }}/>{/if}
{#if nested === 'license'}<LicenseDialog {locale} onclose={() => { nested = undefined; }}/>{/if}

<style>
  .about-heading { display: flex; align-items: center; gap: 12px; }
  /* Labels keep a fixed share so long hashes never squeeze them to one character per line. */
  .about-identity dt { flex: 0 0 auto; max-width: 40%; }
  .about-identity dd { flex: 1 1 0; margin: 0; min-width: 0; overflow-wrap: anywhere; text-align: end; user-select: text; }
  .about-lineage p { display: grid; grid-template-columns: 32px 1fr; grid-auto-rows: min-content; column-gap: 8px; min-height: 32px; margin-block: 8px; }
  .about-lineage img { grid-row: 1 / span 3; image-rendering: pixelated; }
  .about-lineage span, .about-lineage a { grid-column: 2; justify-self: end; text-align: end; overflow-wrap: anywhere; }
</style>
