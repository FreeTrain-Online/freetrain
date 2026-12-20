// BGM: the bundled ExAV music as pre-rendered General MIDI recordings (owner decision 15 December 2026,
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
// - The three org.kohsuke.freetrain.music MIDI files are rendered offline through selected
//   SoundFonts or an emulated YM2608, served as Ogg Opus and looped gaplessly with Web Audio
//   loopStart/loopEnd inside wrap-around margins. No runtime MIDI synthesis.
// - The choice is local to each player and browser (freetrain-online.music.v1), never world state:
//   in a shared world one player's music must not change another's (adaptation of the World.cs save).
//   Default silence, as for a new ExAV world. User files stay excluded (P9-D015).
// - Browsers allow audio only after a click or key press, so a remembered track starts at the first one.
//   A hidden tab or a game view that is not live (session gate, disconnected, leaving) suspends the
//   music; it resumes where it stopped. Music is independent of the Sound effects switch, as BGM and
//   効果音 are separate in ExAV.
// - A volume control (local, default 70 %) balances the music against the effects; ExAV had none.
// - Ambient chooses a random piece and loops it for a randomly chosen 2, 3 or 4 minutes, finishing the
//   current loop period before resting. The next piece differs from the last. Choose track loops indefinitely.
import { PluginContentError, sha256, type RenderCatalog } from './content-recipes.ts';
import { failureReason, MediaLoadError, missingAssets } from './missing-assets.ts';
import { bundledPackId } from './object-provenance.ts';
import { contentText } from './content-localization.ts';
import { matchLocale } from './locale-matching.ts';

export interface MusicTrack {
  id: string; url: string; bytes: number; sha256: string;
  packId?: string;
  /** One loop period and the wrap-around margin on each side, in frames at musicSampleRate. */
  periodFrames: number; marginFrames: number;
  /** SHA-256 of the source MIDI file the recording was rendered from. */
  sourceSha256: string;
}
export const musicSampleRate = 48000;
// scripts/render-bgm.py --check pins these lines and verifies the selected plugin recordings.
export const musicTracks: readonly MusicTrack[] = [
  { id: '{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}', url: '/bgm/map.opus', bytes: 330558, sha256: '07114fac49558eae6fe9c07d782e0d976173923afffb495a98dfce8dbde592a5', periodFrames: 1152000, marginFrames: 4800, sourceSha256: 'ec8835dc1ca6d561f3089bff3399ebd448db48a96d190ffe066e6faf76217fd3' },
  { id: '{32A3B9EB-8E86-4F4A-A314-891115B97A9F}', url: '/bgm/S_JUTAKU.opus', bytes: 1817470, sha256: '0d15d703f004ed003f1f02da183980c923e2e1a4474a810e0e3a0939d784ed48', periodFrames: 5600004, marginFrames: 4800, sourceSha256: '4b242a0cbebcd84090e60045559b9b12c00b9b5545bb41cd54a01816713e8b09' },
  { id: '{4435A2E7-8B1D-4342-BA93-F2750EF48C41}', url: '/bgm/TOSHI.opus', bytes: 1391517, sha256: '18c34435d2337a68b874ad1803962af19c7403f0b6d5a3d21d90307529750736', periodFrames: 5650005, marginFrames: 4800, sourceSha256: '918260dcf41baf840b159730207a7f89b03371e71cbc3a230f8e875f437f2002' },
];

/** Loop region in seconds; Web Audio converts it at the context's own rate. */
export function loopRegion(track: MusicTrack): { start: number; end: number } {
  return { start: track.marginFrames / musicSampleRate, end: (track.marginFrames + track.periodFrames) / musicSampleRate };
}

/** None (silence), Ambient (an occasional random piece) or one chosen track, looped. */
export type MusicMode = 'none' | 'ambient' | 'track';
export const musicModes: readonly MusicMode[] = ['none', 'ambient', 'track'];
/** `track` is the Choose track selection, remembered while another mode is chosen. */
export interface MusicPreferences { mode: MusicMode; track: string; volume: number }
export const musicPreferencesKey = 'freetrain-online.music.v1';
export const defaultMusicPreferences: MusicPreferences = { mode: 'none', track: musicTracks[0].id, volume: 0.7 };
export function resolveMusicPreferences(value: unknown, tracks: readonly MusicTrack[] | null = musicTracks): MusicPreferences {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof MusicPreferences, unknown>>;
  const known = typeof v.track === 'string' && v.track.trim() && (tracks === null || tracks.some(t => t.id === v.track)) ? v.track : undefined;
  // Before 15 December 2026 the record held only a track (null for silence) and a volume.
  const mode = musicModes.includes(v.mode as MusicMode) ? v.mode as MusicMode : known ? 'track' : 'none';
  const volume = typeof v.volume === 'number' && Number.isFinite(v.volume) ? Math.min(1, Math.max(0, v.volume)) : defaultMusicPreferences.volume;
  return { mode, track: known ?? defaultMusicPreferences.track, volume };
}
export function loadMusicPreferences(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage,
  tracks: readonly MusicTrack[] | null = musicTracks): MusicPreferences {
  try { return resolveMusicPreferences(JSON.parse(storage?.getItem(musicPreferencesKey) ?? 'null'), tracks); } catch { return { ...defaultMusicPreferences }; }
}
export function saveMusicPreferences(value: MusicPreferences, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(musicPreferencesKey, JSON.stringify(resolveMusicPreferences(value, null))); return true; } catch { return false; /* Optional local preference. */ }
}
/** Slider position to gain: a squared curve so the lower half of the slider stays usable. */
export const musicGain = (volume: number) => volume * volume;

export interface BundledMusic { id: string; pluginId: string; name: string; author: string; track: MusicTrack }
/** The catalog's bgm contributions in plugin order, each bound to its recording only when the recording
 * was rendered from exactly the prepared MIDI file; anything else is not offered. */
export function bundledMusic(catalog: RenderCatalog): BundledMusic[] {
  return catalogMusic(catalog, musicTracks);
}
export function optionalMusic(catalog: RenderCatalog, mediaRoot: string): BundledMusic[] {
  const tracks = catalog.musicTracks ?? [];
  const ids = new Set<string>();
  for (const track of tracks) {
    if (typeof track.id !== 'string' || ids.has(track.id) || !track.url.startsWith(mediaRoot) || !track.url.endsWith('.opus') ||
      /[?#%\\]|(^|\/)\.\.?($|\/)/.test(track.url) || !/^[0-9a-f]{64}$/.test(track.sha256) ||
      !Number.isSafeInteger(track.bytes) || track.bytes <= 0 ||
      !Number.isSafeInteger(track.periodFrames) || !Number.isSafeInteger(track.marginFrames) ||
      track.marginFrames <= 0 || track.periodFrames <= track.marginFrames ||
      track.periodFrames + 2 * track.marginFrames > 2147483647)
      throw new PluginContentError('Invalid optional music recording',
        typeof track.pluginId==='string'?track.pluginId:undefined,typeof track.id==='string'?track.id:undefined);
    ids.add(track.id);
  }
  const songs = catalogMusic(catalog, tracks.map(track => ({ ...track, packId: catalog.packId })));
  if (songs.length !== tracks.length) {
    const ids=new Set(songs.map(song=>song.id)),track=tracks.find(item=>!ids.has(item.id));
    throw new PluginContentError('Unbound optional music recording',track?.pluginId,track?.id);
  }
  return songs;
}
function catalogMusic(catalog: RenderCatalog, tracks: readonly MusicTrack[]): BundledMusic[] {
  return (catalog.contributions ?? []).filter(c => c.type === 'bgm').flatMap(c => {
    const children = c.declaration?.children;
    const href = (c.href ?? children?.find(n => n.tag === 'href')?.text)?.trim();
    const track = tracks.find(t => t.id === c.id);
    if (!href || !track || /[\\:#?%]|(^|\/)\.\.?($|\/)/.test(href)) return [];
    const source = c.sourcePath.slice(0, c.sourcePath.lastIndexOf('/') + 1) + href;
    const asset = catalog.assets?.find(a => a.path === source);
    // The MIDI files are retained unmodified, so the prepared bytes hash equal to the source.
    if (asset?.native?.sha256 !== track.sourceSha256) return [];
    const name = c.name ?? children?.find(n => n.tag === 'name')?.text ?? c.id;
    const author = c.author ?? children?.find(n => n.tag === 'author')?.text ?? '';
    return [{ id: c.id, pluginId: c.pluginId, name, author, track }];
  });
}
export function musicTitle(catalog: RenderCatalog, item: BundledMusic, locale: string): string {
  return contentText(catalog, item, 'name', item.name, locale);
}
export function musicCredit(item: BundledMusic, locale: string, catalog?: RenderCatalog): string {
  if (catalog) return contentText(catalog, item, 'author', item.author, locale);
  return item.author;
}

/** `resting` is Ambient's silence between pieces. */
export type MusicState = 'off' | 'waiting' | 'loading' | 'playing' | 'paused' | 'resting' | 'failed';
// Ambient rests at least half a minute after a run. Its final loop period fades at the end.
export const ambientPlaybackMinutes = { min: 2, max: 4 };
export const ambientIntervalMs = { min: 150_000, max: 210_000 };
export const ambientMinimumRestMs = 30_000;
export const ambientFadeSeconds = 2;
export interface MusicTimers { set(run: () => void, ms: number): unknown; clear(handle: unknown): void; now(): number }
const realTimers: MusicTimers = { set: (run, ms) => setTimeout(run, ms), clear: handle => clearTimeout(handle as number), now: () => performance.now() };
export interface MusicPlayerOptions {
  tracks?: () => readonly MusicTrack[];
  context?: () => AudioContext;
  hidden?: () => boolean;
  load?: (track: MusicTrack, signal: AbortSignal) => Promise<ArrayBuffer>;
  onstate?: (state: MusicState) => void;
  /** Ambient's piece, duration and interval choices; Math.random by default. */
  random?: () => number;
  timers?: MusicTimers;
}
async function fetchTrack(track: MusicTrack, signal: AbortSignal): Promise<ArrayBuffer> {
  const response = await fetch(track.url, { signal }); if (!response.ok) throw new MediaLoadError('unavailable', 'Music unavailable');
  const bytes = new Uint8Array(await response.arrayBuffer());
  if (bytes.length !== track.bytes || await sha256(bytes) !== track.sha256) throw new MediaLoadError('mismatch', 'Music hash mismatch');
  return bytes.buffer;
}

/** One music source per page. unlock() must run inside a trusted click or key handler. */
export function createMusicPlayer(options: MusicPlayerOptions = {}) {
  const available = !!options.context || typeof globalThis.AudioContext === 'function';
  const hidden = options.hidden ?? (() => document.hidden);
  const load = options.load ?? fetchTrack;
  const random = options.random ?? Math.random, timers = options.timers ?? realTimers;
  const tracks = options.tracks ?? (() => musicTracks);
  let context: AudioContext | undefined, gain: GainNode | undefined, source: AudioBufferSourceNode | undefined, fade: GainNode | undefined;
  let mode: MusicMode = 'none', chosen: MusicTrack | undefined, current: MusicTrack | undefined, last: MusicTrack | undefined;
  let volume = defaultMusicPreferences.volume, active = true, unlocked = false, disposed = false;
  let state: MusicState = 'off', generation = 0, abort: AbortController | undefined;
  // Ambient's countdown to the next piece; it runs only while the music could be heard.
  let rest: { remaining: number; handle?: unknown; since: number } | undefined;
  // Only the current recording stays decoded (a two-minute stereo buffer is about 45 MB).
  let buffer: { track: MusicTrack; data: AudioBuffer } | undefined;
  const set = (next: MusicState) => { if (state !== next) { state = next; options.onstate?.(next); } };
  const stopSource = () => {
    if (source) { source.onended = null; try { source.stop(); } catch { /* not started */ } source.disconnect(); source = undefined; }
    fade?.disconnect(); fade = undefined;
  };
  const audible = () => active && !hidden() && !disposed;
  const holdRest = () => {
    if (rest?.handle === undefined) return;
    timers.clear(rest.handle); rest.handle = undefined; rest.remaining = Math.max(0, rest.remaining - (timers.now() - rest.since));
  };
  const runRest = () => {
    if (!rest || rest.handle !== undefined || !audible()) return;
    rest.since = timers.now(); rest.handle = timers.set(() => { rest = undefined; void start(); }, rest.remaining);
  };
  const clearRest = () => { if (rest?.handle !== undefined) timers.clear(rest.handle); rest = undefined; };
  // The context exists only once music is wanted after a gesture: silence creates no audio context.
  const ensureContext = () => {
    if (context) return true;
    try {
      context = options.context ? options.context() : new AudioContext();
      gain = context.createGain(); gain.gain.value = musicGain(volume); gain.connect(context.destination);
      return true;
    } catch { context = undefined; gain = undefined; return false; }
  };
  const apply = () => {
    if (audible()) runRest(); else holdRest();
    if (!context || context.state === 'closed') return;
    if (audible()) void context.resume().catch(() => {}); else void context.suspend().catch(() => {});
    if (source) set(audible() ? 'playing' : 'paused');
  };
  /** Ambient: never the piece just heard, when there is another. */
  const pick = () => {
    const availableTracks = tracks();
    const pool = availableTracks.length > 1 ? availableTracks.filter(t => t.id !== last?.id) : availableTracks;
    return pool[Math.min(pool.length - 1, Math.floor(random() * pool.length))];
  };
  /** Ambient: the run ended after `played` seconds; wait for the next. */
  const ended = (played: number) => {
    stopSource(); buffer = undefined; current = undefined;
    const interval = ambientIntervalMs.min + random() * (ambientIntervalMs.max - ambientIntervalMs.min);
    rest = { remaining: Math.max(ambientMinimumRestMs, interval - played * 1000), since: 0 };
    set('resting'); runRest();
  };
  async function start() {
    const generationAtStart = ++generation;
    abort?.abort(); abort = undefined; stopSource(); clearRest();
    if (mode === 'none' || (mode === 'track' && !chosen)) { buffer = undefined; current = undefined; set('off'); return; }
    if (!unlocked) { set('waiting'); return; }
    if (!ensureContext()) { set('failed'); return; }
    const ctx = context!, out = gain!, track = mode === 'track' ? chosen! : pick();
    current = track;
    apply(); set('loading');
    try {
      let data = buffer?.track.sha256 === track.sha256 ? buffer.data : undefined;
      if (!data) {
        buffer = undefined;
        const controller = abort = new AbortController();
        try {
          const bytes = await load(track, controller.signal);
          if (generationAtStart !== generation) return;
          data = await ctx.decodeAudioData(bytes);
        } catch (error) {
          // P10-10: the track stays silent (status "failed") and Installed plugins lists it. A cancelled load is not missing.
          if (generationAtStart === generation && !controller.signal.aborted)
            missingAssets.report({ kind: 'sound', packId: track.packId ?? bundledPackId, contributionId: track.id, url: track.url, reason: failureReason(error) });
          throw error;
        }
        if (generationAtStart !== generation) return;
        missingAssets.loaded(track.url);
        buffer = { track, data };
      }
      const node = ctx.createBufferSource(), region = loopRegion(track);
      node.buffer = data;
      if (mode === 'track') {
        node.loop = true; node.loopStart = region.start; node.loopEnd = region.end;
        node.connect(out); node.start(0, region.start);
      } else {
        // Keep one source looping gaplessly. The audio clock pauses with the context, so the
        // chosen duration counts only audible playback; stop at the next loop boundary.
        const length = region.end - region.start, at = ctx.currentTime, piece = ctx.createGain();
        const minutes = ambientPlaybackMinutes.min + Math.floor(random() * (ambientPlaybackMinutes.max - ambientPlaybackMinutes.min + 1));
        const played = Math.ceil(minutes * 60 / length) * length;
        piece.gain.setValueAtTime(1, at + Math.max(0, played - ambientFadeSeconds));
        piece.gain.linearRampToValueAtTime(0, at + played);
        piece.connect(out); node.connect(piece); fade = piece;
        node.loop = true; node.loopStart = region.start; node.loopEnd = region.end;
        node.onended = () => { if (generationAtStart === generation && source === node) ended(played); };
        node.start(at, region.start);
        node.stop(at + played);
        last = track;
      }
      source = node;
      set('playing'); apply();
    } catch { if (generationAtStart === generation) set('failed'); }
  }
  return {
    available,
    get state() { return state; },
    get mode() { return mode; },
    /** The chosen track, or Ambient's current piece; null in silence and between Ambient pieces. */
    get track() { return current?.id ?? null; },
    /** From a trusted click or key press: create and resume the context, then play what is chosen. */
    unlock() {
      if (!available || disposed) return false;
      unlocked = true; apply();
      if (mode !== 'none' && (state === 'waiting' || state === 'failed')) void start();
      return true;
    },
    /** None, Ambient, or a track to loop. An unknown track is silence. */
    choose(next: MusicMode, id?: string | null) {
      const availableTracks = tracks();
      const track = next === 'track' ? availableTracks.find(t => t.id === id) : undefined;
      const sameChoice = track?.id === chosen?.id && track?.url === chosen?.url;
      const ambientStillAvailable = next !== 'ambient' || !current || availableTracks.some(t => t.url === current!.url);
      if (next === mode && sameChoice && ambientStillAvailable && state !== 'failed' && state !== 'off') return;
      mode = next; chosen = track; void start();
    },
    retry() { if (mode !== 'none') void start(); },
    setVolume(value: number) {
      volume = Math.min(1, Math.max(0, value));
      if (gain && context) gain.gain.setTargetAtTime(musicGain(volume), context.currentTime, 0.03);
    },
    /** The game view is live (true) or replaced by the gate, a disconnect or leaving (false). */
    setActive(value: boolean) { active = value; apply(); },
    /** Call on visibilitychange. */
    visibility() { apply(); },
    dispose() {
      disposed = true; generation++; abort?.abort(); stopSource(); clearRest(); buffer = undefined; current = undefined;
      const closing = context; context = undefined; gain = undefined; void closing?.close().catch(() => {}); set('off');
    },
  };
}
export type MusicPlayer = ReturnType<typeof createMusicPlayer>;
