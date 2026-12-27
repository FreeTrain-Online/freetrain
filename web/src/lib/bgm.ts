// BGM: play Ogg Opus music recordings while playing the game
//
// - Ogg Opus music recordings are read from plugins and looped gaplessly with Web Audio
//   loopStart/loopEnd inside wrap-around margins.
// - The choice is local to each player and browser (freetrain-online.music.v1), never world state:
//   in a shared world one player's music must not change another's (adaptation of the World.cs save).
//   Default Ambient (owner direction 24 December 2026); a new ExAV world was silent.
// - The connection screen before a game loops Pioneers (owner direction 24 December 2026) unless this
//   browser's stored choice is None. Entering the game changes to the player's own choice.
// - Browsers allow audio only after a click or key press, so a remembered track starts at the first one.
//   A hidden tab or an interrupted game (disconnected, leaving) fades out and suspends the
//   music; it resumes where it stopped. Music is independent of the Sound effects switch.
// - The audio context runs only while a piece loads or plays, never through a rest, None or a failure: a silent
//   running context holds the output device, and background Safari sessions then made other audio crackle.
// - A volume control (local, default 70 %) balances the music against the effects.
// - Ambient chooses a random piece and loops it for a randomly chosen 2, 3 or 4 minutes, finishing the
//   current loop period before resting. The next piece differs from the last. Choose track loops indefinitely.
import { PluginContentError, sha256, type RenderCatalog } from './content-recipes.ts';
import { uncomposedCatalog } from './pack-catalogs.ts';
import { failureReason, MediaLoadError, missingAssets } from './missing-assets.ts';
import { bundledPackId } from './object-provenance.ts';
import { contentText } from './content-localization.ts';

export interface MusicTrack {
  id: string; url: string; bytes: number; sha256: string;
  packId?: string;
  renderer?: string | null;
  rendererVersion?: string | null;
  bank?: string | null;
  /** One loop period and the wrap-around margin on each side, in frames at musicSampleRate. */
  periodFrames: number; marginFrames: number;
}
export const musicSampleRate = 48000;
/** Loop region in seconds; Web Audio converts it at the context's own rate. */
export function loopRegion(track: MusicTrack): { start: number; end: number } {
  return { start: track.marginFrames / musicSampleRate, end: (track.marginFrames + track.periodFrames) / musicSampleRate };
}

/** None (silence), Ambient (an occasional random piece) or one chosen track, looped. */
export type MusicMode = 'none' | 'ambient' | 'track';
export const musicModes: readonly MusicMode[] = ['none', 'ambient', 'track'];
/** `track` is the Choose track selection, remembered while another mode is chosen. `resume` is the latest
 * mode other than None, which the connection screen's Music switch turns back on. */
export interface MusicPreferences { mode: MusicMode; track: string; volume: number; resume: Exclude<MusicMode, 'none'> }
export const musicPreferencesKey = 'freetrain-online.music.v1';
export const defaultMusicPreferences: MusicPreferences = { mode: 'ambient', track: '{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}', volume: 0.7, resume: 'ambient' };
/** 開拓 (Pioneers), looped on the connection screen. */
export const connectionTrack = '{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}';
export function resolveMusicPreferences(value: unknown, tracks: readonly MusicTrack[] | null = null): MusicPreferences {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof MusicPreferences, unknown>>;
  const known = typeof v.track === 'string' && v.track.trim() && (tracks === null || tracks.some(t => t.id === v.track)) ? v.track : undefined;
  // Before 15 December 2026 the record held only a track (null for silence) and a volume.
  const mode = musicModes.includes(v.mode as MusicMode) ? v.mode as MusicMode : known ? 'track' : v.track === null ? 'none' : defaultMusicPreferences.mode;
  const volume = typeof v.volume === 'number' && Number.isFinite(v.volume) ? Math.min(1, Math.max(0, v.volume)) : defaultMusicPreferences.volume;
  const resume = mode !== 'none' ? mode : v.resume === 'track' ? 'track' : defaultMusicPreferences.resume;
  return { mode, track: known ?? tracks?.[0]?.id ?? defaultMusicPreferences.track, volume, resume };
}
export function loadMusicPreferences(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage,
  tracks: readonly MusicTrack[] | null = null): MusicPreferences {
  try { return resolveMusicPreferences(JSON.parse(storage?.getItem(musicPreferencesKey) ?? 'null'), tracks); } catch { return { ...defaultMusicPreferences }; }
}
export function saveMusicPreferences(value: MusicPreferences, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(musicPreferencesKey, JSON.stringify(resolveMusicPreferences(value, null))); return true; } catch { return false; /* Optional local preference. */ }
}
/** Slider position to gain: a squared curve so the lower half of the slider stays usable. */
export const musicGain = (volume: number) => volume * volume;

export interface MusicEntry {
  id: string; pluginId: string; name: string; author: string; track: MusicTrack;
  localization: Pick<RenderCatalog, 'packId' | 'source' | 'localizations'>;
}

export function bundledMusic(catalog: RenderCatalog): MusicEntry[] {
  const base = uncomposedCatalog(catalog);
  return catalogMusic(base, `/api/content/${bundledPackId}/${base.contentKey}/`);
}

export function catalogMusic(catalog: RenderCatalog, mediaRoot: string): MusicEntry[] {
  const tracks = new Map<string, NonNullable<RenderCatalog['musicTracks']>[number]>();
  for (const track of catalog.musicTracks ?? []) {
    if (typeof track.id !== 'string' || tracks.has(track.id) || typeof track.url !== 'string' ||
      !track.url.startsWith(mediaRoot) || !/\.opus$/i.test(track.url) ||
      /[?#%\\]|(^|\/)\.\.?($|\/)/.test(track.url) || !/^[0-9a-f]{64}$/.test(track.sha256) ||
      !Number.isSafeInteger(track.bytes) || track.bytes <= 0 ||
      !Number.isSafeInteger(track.periodFrames) || !Number.isSafeInteger(track.marginFrames) ||
      track.marginFrames <= 0 || track.periodFrames <= track.marginFrames ||
      track.periodFrames + 2 * track.marginFrames > 2147483647)
      throw new PluginContentError('Invalid music recording', track.pluginId, track.id);
    tracks.set(track.id, track);
  }

  const assets = new Map(catalog.assets?.filter(asset => asset.mediaType === 'opus').map(asset => [asset.path, asset.native]));
  const songs: MusicEntry[] = [];
  for (const contribution of catalog.contributions ?? []) {
    const { id, pluginId, href, sourcePath } = contribution;
    if (contribution.type !== 'bgm' || !href || !/\.opus$/i.test(href)) continue;
    const track = tracks.get(id);
    const path = sourcePath.slice(0, sourcePath.lastIndexOf('/') + 1) + href;
    const asset = assets.get(path);
    if (!track || track.pluginId !== pluginId || asset?.url !== track.url ||
      asset.sha256 !== track.sha256 || asset.bytes !== track.bytes)
      throw new PluginContentError('Unbound music recording', pluginId, id);

    tracks.delete(id);
    const { packId, source } = catalog;
    const block = catalog.localizations?.[pluginId];
    songs.push({
      id, pluginId, name: contribution.name ?? id, author: contribution.author ?? '',
      track: { ...track, packId },
      localization: { packId, source, localizations: block ? { [pluginId]: block } : undefined },
    });
  }
  for (const track of tracks.values())
    throw new PluginContentError('Unbound music recording', track.pluginId, track.id);
  return songs;
}

export function musicTitle(item: MusicEntry, locale: string): string {
  return contentText(item.localization, item, 'name', item.name, locale);
}
export function musicCredit(item: MusicEntry, locale: string): string {
  return contentText(item.localization, item, 'author', item.author, locale);
}

/** `resting` is Ambient's silence between pieces. */
export type MusicState = 'off' | 'waiting' | 'loading' | 'playing' | 'paused' | 'resting' | 'failed';
// Ambient rests at least half a minute after a run. Its final loop period fades at the end.
export const ambientPlaybackMinutes = { min: 2, max: 4 };
export const ambientIntervalMs = { min: 150_000, max: 210_000 };
export const ambientMinimumRestMs = 30_000;
export const ambientFadeSeconds = 2;
// Suspending at full level cuts the waveform mid-swing, which crackles in the speakers. Fade out first
// (time constant), then suspend once the music is inaudible.
export const pauseFadeSeconds = 0.015, pauseSuspendMs = 150;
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
  const tracks = options.tracks ?? (() => []);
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
  /** A piece is loading or playing where it can be heard; otherwise the context is suspended. */
  const wanted = () => audible() && !!current && state !== 'failed';
  // Faded out for a pause; `suspending` is the pending context suspension after the fade.
  let silenced = false, suspending: unknown;
  const fadeTo = (value: number, seconds: number) => { if (gain && context) gain.gain.setTargetAtTime(value, context.currentTime, seconds); };
  const cancelSuspend = () => { if (suspending !== undefined) timers.clear(suspending); suspending = undefined; };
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
    if (wanted()) {
      cancelSuspend();
      if (silenced) { silenced = false; fadeTo(musicGain(volume), pauseFadeSeconds); }
      void context.resume().catch(() => {});
    } else if (!silenced) {
      silenced = true; fadeTo(0, pauseFadeSeconds);
      const suspend = () => { suspending = undefined; void context?.suspend().catch(() => {}); };
      if (source) suspending = timers.set(suspend, pauseSuspendMs); else suspend();
    }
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
    set('resting'); apply();
  };
  async function start() {
    const generationAtStart = ++generation;
    abort?.abort(); abort = undefined; stopSource(); clearRest();
    if (mode === 'none' || (mode === 'track' && !chosen)) { buffer = undefined; current = undefined; set('off'); apply(); return; }
    if (!unlocked) { set('waiting'); return; }
    const track = mode === 'track' ? chosen : pick();
    if (!track) { buffer = undefined; current = undefined; set('off'); apply(); return; }
    if (!ensureContext()) { set('failed'); return; }
    const ctx = context!, out = gain!;
    current = track;
    set('loading'); apply();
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
          // P10-10: the track stays silent (status "failed") and Plugin list lists it. A cancelled load is not missing.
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
    } catch { if (generationAtStart === generation) { set('failed'); apply(); } }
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
      if (!silenced) fadeTo(musicGain(volume), 0.03);
    },
    /** The game view or connection screen is showing (true), or a disconnect or leaving interrupts the game (false). */
    setActive(value: boolean) { active = value; apply(); },
    /** Call on visibilitychange. */
    visibility() { apply(); },
    dispose() {
      disposed = true; generation++; abort?.abort(); stopSource(); clearRest(); cancelSuspend(); buffer = undefined; current = undefined;
      const closing = context; context = undefined; gain = undefined; void closing?.close().catch(() => {}); set('off');
    },
  };
}
export type MusicPlayer = ReturnType<typeof createMusicPlayer>;
