import type { DepartureBell, SoundEvent } from '../generated/contracts.ts';
import { bundledBells } from './bundled-audio.ts';
import { loadRenderCatalog, sha256 } from './content-recipes.ts';
import { failureReason, MediaLoadError, missingAssets } from './missing-assets.ts';

type Clip = { url: string; bytes: number; sha256: string; pluginId?: string };
let bellCatalog: ReturnType<typeof loadRenderCatalog> | undefined;
async function departureClip(event: DepartureBell): Promise<Clip> {
  const catalog = await (bellCatalog ??= loadRenderCatalog().catch(error => { bellCatalog = undefined; throw error; }));
  if (event.bell.packId !== catalog.packId || event.bell.recipeId !== event.bell.contributionId) throw new Error('Unknown departure bell');
  const bell = bundledBells(catalog).find(b => b.id === event.bell.contributionId);
  if (!bell) throw new Error('Unknown departure bell');
  return { ...bell.media, pluginId: bell.pluginId };
}

// Local effects use a gesture-unlocked media element. Async loads are cancelled
// on mute/replacement/disconnect; no delayed sound is carried into another world.
export function createBrowserAudio(create = () => new Audio('/assets/station.wav'), hidden = () => document.hidden,
  visible: (event: DepartureBell) => boolean = () => true,
  resolveClip = departureClip,
  verifyClip = async (clip: Clip) => {
    const response = await fetch(clip.url); if (!response.ok) throw new MediaLoadError('unavailable', 'Bell unavailable');
    const bytes = new Uint8Array(await response.arrayBuffer());
    if (bytes.length !== clip.bytes || await sha256(bytes) !== clip.sha256) throw new MediaLoadError('mismatch', 'Bell hash mismatch');
  }) {
  let audio: HTMLAudioElement | undefined, volume = 1;
  let enabled = false, disposed = false, generation = 0, enabling = 0;
  const seen = new Set<string>();
  const play = async (url = '/assets/station.wav', muted = false, bell?: { packId: string; contributionId: string; pluginId?: string }) => {
    if (disposed) return false;
    const current = generation;
    try {
      audio ??= create(); audio.volume = volume; audio.muted = muted; audio.src = url; audio.preload = 'auto'; audio.currentTime = 0;
      await audio.play(); if (muted) audio.pause(); return true;
    } catch (error) {
      // P10-10: a verified bell the browser cannot decode stays silent and is listed; sound stays on for the rest.
      // Any other rejection (autoplay policy) still turns audio off until the next gesture.
      if (bell && error instanceof DOMException && error.name === 'NotSupportedError') {
        missingAssets.report({ kind: 'sound', ...bell, url, reason: 'decode' }); return false;
      }
      if (current === generation) enabled = false; return false;
    }
  };
  return {
    // Called directly from a trusted click or key press with the sound-effect switch on (P9-09-A02).
    // A muted play of the station WAV unlocks the element for later events; nothing is heard.
    async enable() {
      const attempt = ++enabling, current = generation;
      enabled = true; const result = await play(undefined, true);
      if (attempt === enabling && current === generation) enabled = result;
      return enabled;
    },
    disable() { generation++; enabling++; enabled = false; audio?.pause(); },
    cancel() { generation++; audio?.pause(); },
    get enabled() { return enabled; },
    /** The effects volume (owner direction 15 December 2026) as element gain, 0–1. */
    setVolume(gain: number) { volume = Math.min(1, Math.max(0, gain)); if (audio) audio.volume = volume; },
    async event(event: SoundEvent | DepartureBell, worldEpoch: string) {
      if (disposed || event.worldEpoch !== worldEpoch) return;
      if (event.type === 'soundEvent') {
        if (seen.has(event.eventId)) return;
        seen.add(event.eventId); if (seen.size > 128) seen.delete(seen.values().next().value!);
        if (enabled && !hidden()) await play();
        return;
      }
      // Departure identity has already been consumed by the live subscription.
      if (!enabled || hidden() || !visible(event)) return;
      const current = generation, bell = { packId: event.bell.packId, contributionId: event.bell.contributionId };
      let clip: Clip | undefined;
      try {
        clip = await resolveClip(event); await verifyClip(clip);
        if (current === generation && enabled && !hidden() && visible(event)) await play(clip.url, false, { ...bell, pluginId: clip.pluginId });
      } catch (error) {
        // Media failure cannot affect the authoritative simulation. P10-10: the bell is silent and listed.
        if (clip) missingAssets.report({ kind: 'sound', ...bell, pluginId: clip.pluginId, url: clip.url, reason: failureReason(error) });
      }
    },
    dispose() { disposed = true; generation++; enabling++; enabled = false; audio?.pause(); if (audio) audio.src = ''; seen.clear(); },
  };
}
