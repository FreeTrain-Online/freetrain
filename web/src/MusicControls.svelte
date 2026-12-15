<script lang="ts">
  // BGM (owner decision 15 December 2026, P9-D015): ExAV 設定 → 音楽 as the Music panel. なし and one
  // radio choice per bundled track replace the checked menu items; a choice applies at once. The volume
  // and the choice are kept in this browser only (lib/bgm.ts). ファイルから選択 (user files) stays excluded.
  import { onMount } from 'svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { loadRenderCatalog, type RenderCatalog } from './lib/content-recipes.ts';
  import { bundledMusic, musicCredit, musicTitle, type BundledMusic, type MusicPreferences, type MusicState } from './lib/bgm.ts';
  let { locale, preferences, status, available, onselect, onvolume, onretry }: {
    locale: Locale; preferences: MusicPreferences; status: MusicState; available: boolean;
    onselect: (id: string | null) => void; onvolume: (value: number) => void; onretry: () => void;
  } = $props();
  const text = $derived(messages[locale]);
  let catalog = $state<RenderCatalog>(), tracks = $state<BundledMusic[]>([]), failed = $state(false);
  let active = false;
  function load() {
    failed = false;
    loadRenderCatalog().then(value => { if (active) { catalog = value; tracks = bundledMusic(value); } })
      .catch(() => { if (active) failed = true; });
  }
  onMount(() => { active = true; load(); return () => { active = false; }; });
  const volumePercent = $derived(Math.round(preferences.volume * 100));
</script>

<section class="music-controls" data-testid="music-controls">
  {#if !available}<p role="status" data-testid="music-unavailable">{text.musicUnavailable}</p>{/if}
  {#if failed}<p role="status">{text.musicFailed}</p><button type="button" onclick={load}>{text.musicRetry}</button>{/if}
  <fieldset disabled={!available}>
    <legend>{text.musicTrack}</legend>
    <label class="choice"><input type="radio" name="music-track" value="" data-testid="music-track-none"
      checked={preferences.track === null} onchange={() => onselect(null)}/>{text.musicNone}</label>
    {#each tracks as item (item.id)}
      <label class="choice"><input type="radio" name="music-track" value={item.id} data-testid={`music-track-${item.track.url.split('/').pop()?.replace('.opus', '')}`}
        checked={preferences.track === item.id} onchange={() => onselect(item.id)}/>
        <span>{catalog ? musicTitle(catalog, item, locale) : item.name}<small>{text.musicComposer}: {musicCredit(item, locale)}</small></span></label>
    {/each}
  </fieldset>
  <label class="field">{text.musicVolume} <output data-testid="music-volume-value">{volumePercent}%</output>
    <input type="range" min="0" max="100" step="5" value={volumePercent} disabled={!available} aria-label={text.musicVolume}
      data-testid="music-volume" oninput={e => onvolume(Number(e.currentTarget.value) / 100)}/></label>
  <p role="status" data-testid="music-status" data-state={status}>
    {#if status === 'waiting'}{text.musicWaiting}{:else if status === 'loading'}{text.musicLoading}{:else if status === 'paused'}{text.musicPaused}{:else if status === 'failed'}{text.musicFailed}{/if}
  </p>
  {#if status === 'failed'}<button type="button" data-testid="music-retry" onclick={onretry}>{text.musicRetry}</button>{/if}
  <p class="hint">{text.musicRecording}</p>
</section>
<style>
  fieldset{border:1px solid var(--border,currentColor);border-radius:.4rem;margin:0 0 .5rem;padding:.5rem .75rem;min-width:0}
  legend{font-weight:600;padding:0 .25rem}
  .choice{display:flex;gap:.5rem;align-items:center;min-height:var(--target)}
  .choice input{width:auto;min-height:0;flex:none;margin:0}
  .choice span{display:flex;flex-direction:column;line-height:1.25}
  [role=status]:empty{display:none}
</style>
