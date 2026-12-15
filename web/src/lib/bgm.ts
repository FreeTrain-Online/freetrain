// BGM: the bundled ExAV music as pre-rendered PC-98 OPNA recordings (owner decision 15 December 2026,
// reversing OWNER-AUDIO-2026-10-27; doc/web-audio-policy.md, checklist BGM-01–06).
//
// Source (stable ExAV core/framework/BGMManager.cs, lib/DirectXWraper/DirectAudio.cpp, MainWindow.cs,
// core/world/World.cs):
// - 設定 → 音楽 lists なし (silence) and every bgm contribution in plugin order; the current one is
//   checked. Choosing one stops the current BGM and plays the new one; なし stops. A file-dialog item
//   (ファイルから選択) plays user files.
// - The DirectShow BGM player loops by default: at EC_COMPLETE it rewinds the whole file.
// - currentBGM starts null (silence) and is written into each world save, restored on load.
// Port decisions:
// - The music is the three org.kohsuke.freetrain.music MIDI files rendered offline through an emulated
//   YM2608 (scripts/render-bgm.py), served as Ogg Opus and looped gaplessly with Web Audio
//   loopStart/loopEnd inside wrap-around margins. No runtime MIDI synthesis.
// - The choice is local to each player and browser (freetrain-online.music.v1), never world state:
//   in a shared world one player's music must not change another's (adaptation of the World.cs save).
//   Default silence, as for a new ExAV world. User files stay excluded (P9-D015).
// - Browsers allow audio only after a click or key press, so a remembered track starts at the first one.
//   A hidden tab or a game view that is not live (session gate, disconnected, leaving) suspends the
//   music; it resumes where it stopped. Music is independent of the Sound effects switch, as BGM and
//   効果音 are separate in ExAV.
// - A volume control (local, default 70 %) balances the music against the effects; ExAV had none.
import { sha256, type RenderCatalog } from './content-recipes.ts';
import { bundledLocalization, contentText } from './content-localization.ts';
import { matchLocale } from './locale-matching.ts';

export interface MusicTrack {
  id: string; url: string; bytes: number; sha256: string;
  /** One loop period and the wrap-around margin on each side, in frames at musicSampleRate. */
  periodFrames: number; marginFrames: number;
  /** SHA-256 of the source MIDI file the recording was rendered from. */
  sourceSha256: string;
}
export const musicSampleRate = 48000;
// scripts/render-bgm.py --check pins these lines; --render rewrites them.
export const musicTracks: readonly MusicTrack[] = [
  { id: '{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}', url: '/assets/bgm/map.opus', bytes: 285753, sha256: '5c8919a63328a23ad1bd1d716ea093144a653245caa68b4f50d12f3e106fd8ac', periodFrames: 1152000, marginFrames: 4800, sourceSha256: 'ec8835dc1ca6d561f3089bff3399ebd448db48a96d190ffe066e6faf76217fd3' },
  { id: '{32A3B9EB-8E86-4F4A-A314-891115B97A9F}', url: '/assets/bgm/S_JUTAKU.opus', bytes: 1817470, sha256: '0d15d703f004ed003f1f02da183980c923e2e1a4474a810e0e3a0939d784ed48', periodFrames: 5600004, marginFrames: 4800, sourceSha256: '4b242a0cbebcd84090e60045559b9b12c00b9b5545bb41cd54a01816713e8b09' },
  { id: '{4435A2E7-8B1D-4342-BA93-F2750EF48C41}', url: '/assets/bgm/TOSHI.opus', bytes: 1628145, sha256: '5c2d5ea9c1f3e4e0393168886e02365d1e9a9641547e8d655ab07295d063fa28', periodFrames: 5650005, marginFrames: 4800, sourceSha256: '918260dcf41baf840b159730207a7f89b03371e71cbc3a230f8e875f437f2002' },
];

/** Loop region in seconds; Web Audio converts it at the context's own rate. */
export function loopRegion(track: MusicTrack): { start: number; end: number } {
  return { start: track.marginFrames / musicSampleRate, end: (track.marginFrames + track.periodFrames) / musicSampleRate };
}

export interface MusicPreferences { track: string | null; volume: number }
export const musicPreferencesKey = 'freetrain-online.music.v1';
export const defaultMusicPreferences: MusicPreferences = { track: null, volume: 0.7 };
export function resolveMusicPreferences(value: unknown): MusicPreferences {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof MusicPreferences, unknown>>;
  const track = typeof v.track === 'string' && musicTracks.some(t => t.id === v.track) ? v.track : null;
  const volume = typeof v.volume === 'number' && Number.isFinite(v.volume) ? Math.min(1, Math.max(0, v.volume)) : defaultMusicPreferences.volume;
  return { track, volume };
}
export function loadMusicPreferences(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): MusicPreferences {
  try { return resolveMusicPreferences(JSON.parse(storage?.getItem(musicPreferencesKey) ?? 'null')); } catch { return { ...defaultMusicPreferences }; }
}
export function saveMusicPreferences(value: MusicPreferences, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(musicPreferencesKey, JSON.stringify(resolveMusicPreferences(value))); return true; } catch { return false; /* Optional local preference. */ }
}
/** Slider position to gain: a squared curve so the lower half of the slider stays usable. */
export const musicGain = (volume: number) => volume * volume;

export interface BundledMusic { id: string; pluginId: string; name: string; author: string; track: MusicTrack }
/** The catalog's bgm contributions in plugin order, each bound to its recording only when the recording
 * was rendered from exactly the prepared MIDI file; anything else is not offered. */
export function bundledMusic(catalog: RenderCatalog): BundledMusic[] {
  return (catalog.contributions ?? []).filter(c => c.type === 'bgm').flatMap(c => {
    const children = c.declaration.children;
    const href = children.find(n => n.tag === 'href')?.text?.trim();
    const track = musicTracks.find(t => t.id === c.id);
    if (!href || !track || /[\\:#?%]|(^|\/)\.\.?($|\/)/.test(href)) return [];
    const source = c.sourcePath.slice(0, c.sourcePath.lastIndexOf('/') + 1) + href;
    const asset = catalog.assets?.find(a => a.path === source);
    // The MIDI files are retained unmodified, so the prepared bytes hash equal to the source.
    if (asset?.native?.sha256 !== track.sourceSha256) return [];
    return [{ id: c.id, pluginId: c.pluginId, name: children.find(n => n.tag === 'name')?.text ?? c.id,
      author: children.find(n => n.tag === 'author')?.text ?? '', track }];
  });
}
export function musicTitle(catalog: RenderCatalog, item: BundledMusic, locale: string): string {
  return contentText(bundledLocalization, catalog, item, 'name', item.name, locale);
}
// The romanizations of the About credits (originalContributorNames); Japanese keeps the declared text.
const romanizedComposers: Record<string, string> = { '後援者Ａさん': 'Kouensya A', '915さん': '915' };
export function musicCredit(item: BundledMusic, locale: string): string {
  return matchLocale(locale, ['ja', 'en']) === 'en' ? romanizedComposers[item.author] ?? item.author : item.author;
}

export type MusicState = 'off' | 'waiting' | 'loading' | 'playing' | 'paused' | 'failed';
export interface MusicPlayerOptions {
  context?: () => AudioContext;
  hidden?: () => boolean;
  load?: (track: MusicTrack, signal: AbortSignal) => Promise<ArrayBuffer>;
  onstate?: (state: MusicState) => void;
}
async function fetchTrack(track: MusicTrack, signal: AbortSignal): Promise<ArrayBuffer> {
  const response = await fetch(track.url, { signal }); if (!response.ok) throw new Error('Music unavailable');
  const bytes = new Uint8Array(await response.arrayBuffer());
  if (bytes.length !== track.bytes || await sha256(bytes) !== track.sha256) throw new Error('Music hash mismatch');
  return bytes.buffer;
}

/** One looping music source per page. unlock() must run inside a trusted click or key handler. */
export function createMusicPlayer(options: MusicPlayerOptions = {}) {
  const available = !!options.context || typeof globalThis.AudioContext === 'function';
  const hidden = options.hidden ?? (() => document.hidden);
  const load = options.load ?? fetchTrack;
  let context: AudioContext | undefined, gain: GainNode | undefined, source: AudioBufferSourceNode | undefined;
  let desired: MusicTrack | undefined, volume = defaultMusicPreferences.volume, active = true, unlocked = false, disposed = false;
  let state: MusicState = 'off', generation = 0, abort: AbortController | undefined;
  // Only the current recording stays decoded (a two-minute stereo buffer is about 45 MB).
  let buffer: { id: string; data: AudioBuffer } | undefined;
  const set = (next: MusicState) => { if (state !== next) { state = next; options.onstate?.(next); } };
  const stopSource = () => { if (source) { try { source.stop(); } catch { /* not started */ } source.disconnect(); source = undefined; } };
  const audible = () => active && !hidden() && !disposed;
  // The context exists only once a track is wanted after a gesture: silence creates no audio context.
  const ensureContext = () => {
    if (context) return true;
    try {
      context = options.context ? options.context() : new AudioContext();
      gain = context.createGain(); gain.gain.value = musicGain(volume); gain.connect(context.destination);
      return true;
    } catch { context = undefined; gain = undefined; return false; }
  };
  const apply = () => {
    if (!context || context.state === 'closed') return;
    if (audible()) void context.resume().catch(() => {}); else void context.suspend().catch(() => {});
    if (source) set(audible() ? 'playing' : 'paused');
  };
  async function start() {
    const track = desired, current = ++generation;
    abort?.abort(); abort = undefined; stopSource();
    if (!track) { buffer = undefined; set('off'); return; }
    if (!unlocked) { set('waiting'); return; }
    if (!ensureContext()) { set('failed'); return; }
    const ctx = context!, out = gain!;
    apply(); set('loading');
    try {
      let data = buffer?.id === track.id ? buffer.data : undefined;
      if (!data) {
        buffer = undefined;
        const controller = abort = new AbortController();
        const bytes = await load(track, controller.signal);
        if (current !== generation) return;
        data = await ctx.decodeAudioData(bytes);
        if (current !== generation) return;
        buffer = { id: track.id, data };
      }
      const node = ctx.createBufferSource(), region = loopRegion(track);
      node.buffer = data; node.loop = true; node.loopStart = region.start; node.loopEnd = region.end;
      node.connect(out); node.start(0, region.start); source = node;
      set('playing'); apply();
    } catch { if (current === generation) set('failed'); }
  }
  return {
    available,
    get state() { return state; },
    get track() { return desired?.id ?? null; },
    /** From a trusted click or key press: create and resume the context, then play the chosen track. */
    unlock() {
      if (!available || disposed) return false;
      unlocked = true; apply();
      if (desired && (state === 'waiting' || state === 'failed')) void start();
      return true;
    },
    select(id: string | null) {
      const track = id ? musicTracks.find(t => t.id === id) : undefined;
      if (track?.id === desired?.id && state !== 'failed' && state !== 'off') return;
      desired = track; void start();
    },
    retry() { if (desired) void start(); },
    setVolume(value: number) {
      volume = Math.min(1, Math.max(0, value));
      if (gain && context) gain.gain.setTargetAtTime(musicGain(volume), context.currentTime, 0.03);
    },
    /** The game view is live (true) or replaced by the gate, a disconnect or leaving (false). */
    setActive(value: boolean) { active = value; apply(); },
    /** Call on visibilitychange. */
    visibility() { apply(); },
    dispose() {
      disposed = true; generation++; abort?.abort(); stopSource(); buffer = undefined;
      const closing = context; context = undefined; gain = undefined; void closing?.close().catch(() => {}); set('off');
    },
  };
}
export type MusicPlayer = ReturnType<typeof createMusicPlayer>;
