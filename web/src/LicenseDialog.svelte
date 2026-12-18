<script lang="ts">
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import licenseText from '../../content/bundled-v2/source/trunk/doc/COPYING.txt?raw';
  import stbImageSharpLicense from '../../doc/notices/StbImageSharp/LICENSE.txt?raw';
  import libOpnMidiNotice from '../../doc/notices/libOPNMIDI/NOTICE.txt?raw';
  import soundFontNotice from '../../doc/notices/SoundFonts/NOTICE.txt?raw';
  import soundFontLicense from '../../doc/notices/SoundFonts/MuseScore_General_License.md?raw';
  let { locale, onclose }: { locale: Locale; onclose: () => void } = $props();
  const text = $derived(messages[locale]);
</script>

<DecisionModal title={text.license} oncancel={onclose} wide>
  <!-- The LGPL preamble and copyright notice are in About. -->
  <!-- Keyboard focus lets readers scroll the long license with arrow and Page Down keys. -->
  <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
  <pre class="license-text" tabindex="0" role="region" aria-label="GNU Lesser General Public License 2.1">{licenseText}</pre>
  <hr />
  <pre class="license-text">{stbImageSharpLicense}</pre>
  <hr />
  <pre class="license-text">{libOpnMidiNotice}</pre>
  <hr />
  <pre class="license-text">{soundFontNotice}</pre>
  <hr />
  <pre class="license-text">{soundFontLicense}</pre>
  {#snippet actions()}
    <button class="primary" onclick={onclose}>{text.closeDialog}</button>
  {/snippet}
</DecisionModal>

<style>
  .license-text { white-space: pre-wrap; overflow-wrap: anywhere; font: inherit; tab-size: 2; margin: 0; }
</style>
