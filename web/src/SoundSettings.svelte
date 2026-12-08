<script lang="ts">
  // P9-09 Settings → Sound effects: ExAV 設定 → 効果音 → あり/なし (GlobalOptions.enableSoundEffect, default on,
  // saved at once; disabled when DirectAudio is unavailable). One local switch for the effects and the departure
  // bells (OWNER-SOUND-SWITCH-2026-12-08). Browsers start audio only at a click or key press (P9-09-A02).
  let { on, available, started, failed, text, onchange }: {
    on: boolean; available: boolean; started: boolean; failed: boolean;
    text: { soundEffects: string; playSoundEffects: string; soundOn: string; soundOff: string; soundWaiting: string; soundUnavailable: string; soundFailed: string; soundEffectsHint: string };
    onchange: (on: boolean) => void;
  } = $props();
  const status = $derived(!available ? text.soundUnavailable : !on ? text.soundOff : failed ? text.soundFailed : !started ? text.soundWaiting : text.soundOn);
</script>

<fieldset class="sound-settings" data-testid="sound-settings">
  <legend>{text.soundEffects}</legend>
  <label><input type="checkbox" checked={available && on} disabled={!available} onchange={event => onchange(event.currentTarget.checked)}/>{text.playSoundEffects}</label>
  <p data-testid="sound-feedback" role="status">{status}</p>
  <p class="hint">{text.soundEffectsHint}</p>
</fieldset>
