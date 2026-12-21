<script lang="ts">
  // P9-09 (P9-D010, OWNER-SOUND-SWITCH-2026-12-08): ExAV 設定 → 効果音 あり/なし as one local switch, default on,
  // for the three effects and the departure bells. Owner direction 15 December 2026: it leaves the Game menu for
  // the Sound effects section of the Music & sound panel, with a local volume (ExAV had none) and the departure
  // bell preview that was in Settings. Applied at once and kept in this browser only (lib/sound-effects.ts).
  import { messages, type Locale } from './lib/localization.ts';
  import type { SoundPreferences } from './lib/sound-effects.ts';
  import BellControls from './BellControls.svelte';
  let { locale, preferences, available, onswitch, onvolume }: {
    locale: Locale; preferences: SoundPreferences; available: boolean;
    onswitch: (on: boolean) => void; onvolume: (value: number) => void;
  } = $props();
  const text = $derived(messages[locale]);
  const volumePercent = $derived(Math.round(preferences.volume * 100));
</script>

<fieldset class="sound-effect-controls" data-testid="sound-effect-controls">
  <legend>{text.soundEffects}</legend>
  <!-- MainWindow: both items disabled when DirectAudio cannot start; the stored choice is kept (P9-09-A06). -->
  {#if !available}<p role="status" data-testid="sound-unavailable">{text.soundUnavailable}</p>{/if}
  <label><input type="checkbox" data-testid="sound-effects" checked={available && preferences.effects} disabled={!available}
    onchange={e => onswitch(e.currentTarget.checked)}/>{text.soundEffectsEnabled}</label>
  <BellControls {locale} volume={preferences.volume}/>
  <label class="field">
    <span>{text.soundVolume}: <output data-testid="sound-volume-value">{volumePercent}%</output></span>
    <input type="range" min="0" max="100" step="5" value={volumePercent} disabled={!available} aria-label={text.soundVolume}
      data-testid="sound-volume" oninput={e => onvolume(Number(e.currentTarget.value) / 100)}/></label>
</fieldset>
<style>
  fieldset{border:1px solid var(--border,currentColor);border-radius:.4rem;margin:0 0 .5rem;padding:.5rem .75rem;min-width:0}
  legend{font-weight:600;padding:0 .25rem}
  [role=status]:empty{display:none}
</style>
