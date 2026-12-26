<script lang="ts">
  // BGM (owner decision 15 December 2026, P9-D015): ExAV 設定 → 音楽 as the Music section of the Music & sound effects
  // panel. Owner direction 15 December 2026: None, Ambient (an occasional random piece, lib/bgm.ts) and Choose
  // track, a drop-down of the bundled tracks with the selected track's composer always below it; choosing from the
  // drop-down also chooses Choose track. A choice applies at once. The volume and the choice are kept in this
  // browser only (lib/bgm.ts). ファイルから選択 (user files) stays excluded.
  import { messages, type Locale } from './lib/localization.ts';
  import { musicCredit, musicTitle, type MusicEntry, type MusicMode, type MusicPreferences, type MusicState } from './lib/bgm.ts';
  let { locale, preferences, status, available, tracks, catalogFailed, onretrycatalog, onchoose, onvolume, onretry }: {
    locale: Locale; preferences: MusicPreferences; status: MusicState; available: boolean;
    tracks: MusicEntry[]; catalogFailed: boolean; onretrycatalog: () => void;
    onchoose: (mode: MusicMode, track: string) => void; onvolume: (value: number) => void; onretry: () => void;
  } = $props();
  const text = $derived(messages[locale]);
  const volumePercent = $derived(Math.round(preferences.volume * 100));
  const selected = $derived(tracks.find(item => item.id === preferences.track));
  const bankFilename = $derived(typeof selected?.track.bank === 'string'
    ? selected.track.bank.split(/[\\/]/).pop()?.trim()
    : undefined);
</script>

<fieldset class="music-controls" data-testid="music-controls" disabled={!available}>
  <legend>{text.music}</legend>
  {#if !available}<p role="status" data-testid="music-unavailable">{text.musicUnavailable}</p>{/if}
  {#if catalogFailed}<p role="status">{text.musicFailed}</p><button type="button" onclick={onretrycatalog}>{text.musicRetry}</button>{/if}
  <div role="radiogroup" aria-label={text.music}>
    <label class="choice"><input type="radio" name="music-mode" value="none" data-testid="music-mode-none"
      checked={preferences.mode === 'none'} onchange={() => onchoose('none', preferences.track)}/>{text.musicNone}</label>
    <label class="choice"><input type="radio" name="music-mode" value="ambient" data-testid="music-mode-ambient"
      checked={preferences.mode === 'ambient'} onchange={() => onchoose('ambient', preferences.track)}/>
      <span>{text.musicAmbient}<small>{text.musicAmbientHint}</small></span></label>
    <label class="choice"><input type="radio" name="music-mode" value="track" data-testid="music-mode-track"
      checked={preferences.mode === 'track'} onchange={() => onchoose('track', preferences.track)}/>{text.musicChooseTrack}</label>
  </div>
  <div class="track">
    <select aria-label={text.musicChooseTrack} data-testid="music-track" value={preferences.track} disabled={!tracks.length}
      onchange={e => onchoose('track', e.currentTarget.value)}>
      {#each tracks as item (item.id)}<option value={item.id}>{musicTitle(item, locale)}</option>{/each}
    </select>
    {#if selected}
      <p class="credit" data-testid="music-composer">{text.musicComposer}: {musicCredit(selected, locale)}</p>
      {#if typeof selected.track.renderer === 'string' && selected.track.renderer.trim()}
        <p class="credit" data-testid="music-synthesizer">
          {text.musicSynthesizer}: {selected.track.renderer}{#if typeof selected.track.rendererVersion === 'string' && selected.track.rendererVersion.trim()}
            {' ' + selected.track.rendererVersion}
          {/if}
        </p>
      {/if}
      {#if bankFilename}
        <p class="credit" data-testid="music-sound-font">{text.musicSoundFont}: {bankFilename}</p>
      {/if}
    {/if}
  </div>
  <label class="field">
    <span>{text.musicVolume}: <output data-testid="music-volume-value">{volumePercent}%</output></span>
    <input type="range" min="0" max="100" step="5" value={volumePercent} aria-label={text.musicVolume}
      data-testid="music-volume" oninput={e => onvolume(Number(e.currentTarget.value) / 100)}/></label>
  <p role="status" data-testid="music-status" data-state={status}>
    {#if status === 'waiting'}{text.musicWaiting}{:else if status === 'loading'}{text.musicLoading}{:else if status === 'paused'}{text.musicPaused}{:else if status === 'failed'}{text.musicFailed}{/if}
  </p>
  {#if status === 'failed'}<button type="button" data-testid="music-retry" onclick={onretry}>{text.musicRetry}</button>{/if}
</fieldset>
<style>
  fieldset{border:1px solid var(--border,currentColor);border-radius:.4rem;margin:0 0 .5rem;padding:.5rem .75rem;min-width:0}
  legend{font-weight:600;padding:0 .25rem}
  .choice{display:flex;gap:.5rem;align-items:center;min-height:var(--target)}
  .choice input{width:auto;min-height:0;flex:none;margin:0}
  .choice span{display:flex;flex-direction:column;line-height:1.25}
  .track{margin:0 0 .5rem;padding-inline-start:1.5rem}
  .credit{margin:.25rem 0 0}
  [role=status]:empty{display:none}
</style>
