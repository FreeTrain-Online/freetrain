<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { sha256, type RenderCatalog } from './lib/content-recipes.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import { bundledBells, bellCredit, type BundledBell } from './lib/bundled-audio.ts';
  import { contentText } from './lib/content-localization.ts';
  import { effectGain, loadSoundPreferences } from './lib/sound-effects.ts';
  // volume: the effects volume (owner direction 15 December 2026); where no panel passes it, the stored one.
  // label: the drop-down's name. fallback: the bell that rings without a choice; it adds a first option, ''.
  let { locale, selected=$bindable(), disabled=false, volume, label, fallback, onchange }: { locale: Locale; selected?:string; disabled?:boolean; volume?:number; label?:string; fallback?:string; onchange?:(id:string)=>void } = $props();
  const text = $derived(messages[locale]);
  const name = $derived(label ?? text.departureBells);
  let catalog = $state<RenderCatalog>(), bells = $state<BundledBell[]>([]), loaded = $state(false), failed = $state(false);
  let bell = $state(''), bellFailed = $state(false);
  const heard = $derived(bell || fallback || '');
  let bellContext: AudioContext | undefined, bellGeneration = 0;
  let active = false;
  const title = (item: BundledBell) => catalog ? contentText(catalog, item, 'name', item.name, locale) : item.name;
  function stopBell() { bellGeneration++; if (bellContext) void bellContext.close(); bellContext = undefined; }
  async function previewBell() {
    stopBell(); bellFailed = false;
    const current = bellGeneration, item = bells.find(item => item.id === heard); if (!item) return;
    try {
      const context = bellContext = new AudioContext(); const resumed = context.resume();
      const response = await fetch(item.media.url); if (!response.ok) throw new Error('Bell unavailable');
      const bytes = new Uint8Array(await response.arrayBuffer());
      if (bytes.length !== item.media.bytes || await sha256(bytes) !== item.media.sha256) throw new Error('Bell hash mismatch');
      const buffer = await context.decodeAudioData(bytes.buffer); await resumed;
      if (current !== bellGeneration) return;
      const level = context.createGain(); level.gain.value = effectGain(volume ?? loadSoundPreferences().volume); level.connect(context.destination);
      const sound = context.createBufferSource(); sound.buffer = buffer; sound.connect(level);
      sound.onended = () => { if (current === bellGeneration) stopBell(); }; sound.start();
    } catch { if (current === bellGeneration) { stopBell(); bellFailed = true; } }
  }
  // Follows the prop only: reading bell here too would rerun this when the drop-down changes it, and a real
  // user event runs effects between the bind:value listener and onchange, so the stale prop undid the pick.
  $effect(()=>{const value=selected;if(value!==undefined&&value!==untrack(()=>bell)){bell=value;stopBell();}});
  function changed(){stopBell();selected=bell;onchange?.(bell);}
  function load() {
    failed = false;
    bundledCatalog().then(value => {
      if (!active) return;
      catalog = value; bells = bundledBells(value); loaded = true;
      bell = selected ?? bells[0]?.id ?? '';
    }).catch(() => { if (active) failed = true; });
  }
  onMount(() => {
    active = true; load();
    const hidden = () => { if (document.hidden) stopBell(); };
    document.addEventListener('visibilitychange', hidden);
    return () => { active = false; stopBell(); document.removeEventListener('visibilitychange', hidden); };
  });
</script>

<!-- No box or heading of its own: the labelled drop-down names it (owner direction 15 December 2026). -->
<div class="bell-controls" data-testid="bell-controls">
  {#if failed}<p role="status">{text.soundFailed}</p><button type="button" onclick={load}>{text.retryNow}</button>{/if}
  <label class="field">{name}<select aria-label={name} bind:value={bell} disabled={!loaded||disabled} onchange={changed}>
    {#if fallback !== undefined}<option value="">{text.platformDefaultBell.replace('{bell}', bells.filter(item => item.id === fallback).map(title)[0] ?? '')}</option>{/if}
    {#each bells as item (item.id)}<option value={item.id}>{title(item)}</option>{/each}
  </select></label>
  <button type="button" disabled={!loaded || !heard} onclick={previewBell}>{text.previewBell}</button>
  {#each bells.filter(item => item.id === heard) as item}<p data-testid="audio-credit">{text.audioCredit}: {catalog ? bellCredit(catalog, item, locale) : item.author}</p>{/each}
  {#if bellFailed}<p role="status">{text.soundFailed}</p>{/if}
</div>
