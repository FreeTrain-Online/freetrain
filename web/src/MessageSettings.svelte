<script lang="ts">
  // P9-08 Settings → error message display (ConfigDialog groupBox1, P9-D005) and the news ticker switch.
  // Source: radioMsgBox "メッセージボックスを表示" / radioStatus "ステータスバーに表示" and the display-time
  // TrackBar (1..10 s), enabled only for the status-bar style (onRadioMsgStyle). Applied at once and kept
  // in this browser only; ExAV applied the dialog on OK into its application options file.
  import type { MessagePreferences } from './lib/messages.ts';
  import { maxDisplayTime, minDisplayTime } from './lib/messages.ts';
  let { preferences = $bindable(), text }: {
    preferences: MessagePreferences;
    text: { messageSettings: string; messageStyle: string; messageStyleBox: string; messageStyleStatus: string; messageDisplayTime: string; messageDisplaySeconds: string; messageStyleHint: string; showNewsTicker: string };
  } = $props();
  const seconds = (n: number) => text.messageDisplaySeconds.replace('{seconds}', String(n));
</script>

<fieldset class="message-settings" data-testid="message-settings">
  <legend>{text.messageSettings}</legend>
  <!-- The source radio pair becomes one select: the shell's controls stay square (ui-preferences). -->
  <label class="field">{text.messageStyle}<select aria-label={text.messageStyle} bind:value={preferences.style}>
    <option value="box">{text.messageStyleBox}</option><option value="status">{text.messageStyleStatus}</option>
  </select></label>
  <label class="field">{text.messageDisplayTime}
    <span class="message-time"><input type="range" min={minDisplayTime} max={maxDisplayTime} step="1" aria-label={text.messageDisplayTime} aria-valuetext={seconds(preferences.displayTime)}
      disabled={preferences.style !== 'status'} bind:value={preferences.displayTime}/><output data-testid="message-display-time">{seconds(preferences.displayTime)}</output></span>
  </label>
  <p class="hint">{text.messageStyleHint}</p>
  <label><input type="checkbox" bind:checked={preferences.ticker}/>{text.showNewsTicker}</label>
</fieldset>
