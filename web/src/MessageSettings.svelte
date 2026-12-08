<script lang="ts">
  // P9-08 Settings → game message display (ConfigDialog groupBox1, P9-D005) and the news ticker switch.
  // Source: radioMsgBox "メッセージボックスを表示" / radioStatus "ステータスバーに表示" and the display-time
  // TrackBar (1..10 s). Owner direction 8 December (OWNER-MESSAGE-TICKER-2026-12-08): the status-bar
  // choice is "Show in the news ticker" and the display time is gone, since the ticker keeps its latest
  // message until a newer one arrives; Show news ticker comes first. Applied at once and kept in this
  // browser only; ExAV applied the dialog on OK into its application options file.
  import type { MessagePreferences } from './lib/messages.ts';
  let { preferences = $bindable(), text }: {
    preferences: MessagePreferences;
    text: { messageSettings: string; messageStyle: string; messageStyleBox: string; messageStyleTicker: string; showNewsTicker: string };
  } = $props();
</script>

<fieldset class="message-settings" data-testid="message-settings">
  <legend>{text.messageSettings}</legend>
  <label><input type="checkbox" bind:checked={preferences.ticker}/>{text.showNewsTicker}</label>
  <!-- The source radio pair becomes one select: the shell's controls stay square (ui-preferences). -->
  <label class="field">{text.messageStyle}<select aria-label={text.messageStyle} bind:value={preferences.style}>
    <option value="box">{text.messageStyleBox}</option><option value="ticker">{text.messageStyleTicker}</option>
  </select></label>
</fieldset>
