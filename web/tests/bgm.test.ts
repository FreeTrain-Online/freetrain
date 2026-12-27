import { bundledCatalog } from './helpers/prepared-content.ts';
// BGM (owner decision 15 December 2026): track binding, local preferences, the Music & sound effects menu item and the
// Web Audio player's gesture, loop, Ambient (owner direction 15 December 2026), visibility, cancellation and
// failure behavior.
import assert from 'node:assert/strict';
import {
  ambientFadeSeconds, ambientIntervalMs, ambientMinimumRestMs, ambientPlaybackMinutes, bundledMusic, connectionTrack, createMusicPlayer, defaultMusicPreferences,
  loadMusicPreferences, loopRegion, musicCredit, musicGain, musicPreferencesKey, musicSampleRate, musicTitle, pauseSuspendMs,
  resolveMusicPreferences, saveMusicPreferences, type MusicState, type MusicTimers, type MusicTrack,
} from '../src/lib/bgm.ts';
import type { RenderCatalog } from '../src/lib/content-recipes.ts';
import { menuGroups, menuItem, registry } from '../src/lib/game-ui.ts';
import en from '../src/locales/en/app.json' with { type: 'json' };
import ja from '../src/locales/ja/app.json' with { type: 'json' };

const catalog: RenderCatalog = bundledCatalog();
const music = bundledMusic(catalog);
const musicTracks = music.map(item => item.track);
const [map, jutaku, toshi] = musicTracks;
const tracks = () => musicTracks;

Deno.test('the three bundled bgm contributions bind in plugin order to their declared Opus files', () => {
  assert.deepEqual(music.map(m => [m.name, m.author, m.track.url.split('/').at(-1)]), [
    ['Pioneers', 'Kouensya A', 'map.opus'],
    ['Housing Boom', '915', 'S_JUTAKU.opus'],
    ['Metropolis', '915', 'TOSHI.opus'],
  ]);
  assert.deepEqual(music.map(m => musicTitle(m, 'en')), ['Pioneers', 'Housing Boom', 'Metropolis']);
  assert.deepEqual(music.map(m => musicTitle(m, 'ja')), ['開拓', '新興住宅地', '都市']);
  assert.deepEqual(music.map(m => musicCredit(m, 'en-GB')), ['Kouensya A', '915', '915']);
  assert.deepEqual(music.map(m => musicCredit(m, 'ja-JP')), ['後援者Ａさん', '915さん', '915さん']);
  const changed = structuredClone(catalog);
  changed.contributions!.find(c => c.id === toshi.id)!.href = 'map.opus';
  assert.throws(() => bundledMusic(changed), /Unbound music recording/);
  const unbound = structuredClone(catalog); unbound.assets = [];
  assert.throws(() => bundledMusic(unbound), /Unbound music recording/);
});

Deno.test('loop regions are one ExAV loop period inside the wrap-around margins', () => {
  // 12 bars at 120 BPM, and the End-of-Track ticks of S_JUTAKU (10080 at 108 BPM) and TOSHI (13560 at 144 BPM).
  assert.deepEqual(musicTracks.map(t => t.periodFrames), [1152000, 5600004, 5650005]);
  for (const t of musicTracks) {
    assert.equal(t.marginFrames, 4800);
    const r = loopRegion(t);
    assert.equal(r.start, 0.1);
    assert.equal(Math.round((r.end - r.start) * musicSampleRate), t.periodFrames);
  }
  assert.equal(loopRegion(map).end - loopRegion(map).start, 24);
});

Deno.test('music preferences are local, default to Ambient, migrate the track-only record and repair invalid values', () => {
  assert.deepEqual(defaultMusicPreferences, { mode: 'ambient', track: map.id, volume: 0.7, resume: 'ambient' });
  assert.deepEqual(resolveMusicPreferences(null), defaultMusicPreferences);
  assert.deepEqual(resolveMusicPreferences({ mode: 'ambient', track: toshi.id, volume: 0.25 }), { mode: 'ambient', track: toshi.id, volume: 0.25, resume: 'ambient' });
  assert.deepEqual(resolveMusicPreferences({ mode: 'track', track: jutaku.id, volume: 0.5 }), { mode: 'track', track: jutaku.id, volume: 0.5, resume: 'track' });
  // The record before 15 December 2026: a track (Choose track) or null (None), and a volume.
  assert.deepEqual(resolveMusicPreferences({ track: jutaku.id, volume: 0.25 }), { mode: 'track', track: jutaku.id, volume: 0.25, resume: 'track' });
  assert.deepEqual(resolveMusicPreferences({ track: null, volume: 0.4 }), { mode: 'none', track: map.id, volume: 0.4, resume: 'ambient' });
  assert.deepEqual(resolveMusicPreferences({ track: 'unknown', volume: 3 }, musicTracks), { mode: 'ambient', track: map.id, volume: 1, resume: 'ambient' });
  assert.deepEqual(resolveMusicPreferences({ mode: 'track', track: 'unknown' }, musicTracks), { mode: 'track', track: map.id, volume: 0.7, resume: 'track' });
  assert.deepEqual(resolveMusicPreferences({ mode: 'loud', track: 7, volume: Number.NaN }), defaultMusicPreferences);
  // None keeps the latest other choice; an older record without one resumes Ambient.
  assert.equal(resolveMusicPreferences({ ...resolveMusicPreferences({ mode: 'track', track: toshi.id }), mode: 'none' }).resume, 'track');
  assert.equal(resolveMusicPreferences({ mode: 'none', track: toshi.id, volume: 0.5 }).resume, 'ambient');
  assert.equal(resolveMusicPreferences({ mode: 'ambient', resume: 'track' }).resume, 'ambient');
  assert.equal(resolveMusicPreferences({ mode: 'none', resume: 'none' }).resume, 'ambient');
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assert.equal(connectionTrack, map.id);
  assert.equal(saveMusicPreferences({ mode: 'ambient', track: toshi.id, volume: 0.5, resume: 'ambient' }, storage), true);
  assert.deepEqual(JSON.parse(store.get(musicPreferencesKey)!), { mode: 'ambient', track: toshi.id, volume: 0.5, resume: 'ambient' });
  assert.deepEqual(loadMusicPreferences(storage), { mode: 'ambient', track: toshi.id, volume: 0.5, resume: 'ambient' });
  store.set(musicPreferencesKey, '{broken');
  assert.deepEqual(loadMusicPreferences(storage), defaultMusicPreferences);
  assert.equal(saveMusicPreferences(defaultMusicPreferences, { setItem: () => { throw new Error('full'); } }), false);
  assert.equal(musicGain(0), 0); assert.equal(musicGain(1), 1); assert.equal(musicGain(0.5), 0.25);
});

Deno.test('Settings → Music & sound effects is the third Settings item and holds 音楽 and 効果音', () => {
  const settings = menuGroups.find(g => g.id === 'settings')!;
  // Owner direction 15 December 2026: Options, Display, Music & sound effects, City growth parameters.
  assert.deepEqual(settings.items.map(i => i.labelKey), ['gameOptions', 'display', 'soundAndMusic', 'developmentSettings']);
  assert.deepEqual(settings.items[2].sources, ['menuItem_music', 'menuItem_soundEffect', 'menuItem_enableSoundEffect', 'menuItem_disableSoundEffect']);
  assert.deepEqual(menuItem('menuItem_music')?.target, { kind: 'panel', panel: 'sound' });
  assert.deepEqual(settings.items[0].sources[0], 'menuItem_option');
  assert.deepEqual([en.gameOptions, en.display, en.developmentSettings], ['Options', 'Display', 'City growth parameters']);
  assert.deepEqual(registry.sound, { kind: 'panel', panel: 'sound', labelKey: 'soundAndMusic', icon: 'window', availability: 'local' });
  assert.deepEqual([registry.music.kind, registry['music-track'].labelKey], ['field', 'musicChooseTrack']);
  assert.equal(en.soundAndMusic, 'Music & sound effects'); assert.equal(ja.soundAndMusic, '音楽・効果音');
  assert.equal(en.music, 'Music'); assert.equal(ja.music, '音楽'); assert.equal(ja.musicNone, 'なし');
  assert.equal(en.musicAmbient, 'Ambient'); assert.equal(en.musicChooseTrack, 'Choose track');
});

// A minimal Web Audio double: records sources, loop settings, gain and suspend/resume.
function fakeAudio() {
  const log: string[] = [], created = { volume: false };
  const sources: { loop: boolean; loopStart: number; loopEnd: number; offset?: number; duration?: number; stopAt?: number; stopped: boolean; buffer: unknown; onended: null | (() => void) }[] = [];
  let state: AudioContextState = 'suspended';
  const gain = { gain: { value: 1, setTargetAtTime(v: number) { this.value = v; } }, connect() {} };
  const fades: { at: number[]; ramps: [number, number][]; disconnected: boolean }[] = [];
  const context = {
    get state() { return state; }, currentTime: 0, destination: {},
    // The first gain is the volume; Ambient adds one fade gain per piece.
    createGain() {
      if (!created.volume) { created.volume = true; return gain; }
      const fade = { at: [] as number[], ramps: [] as [number, number][], disconnected: false };
      fades.push(fade);
      return { gain: { setValueAtTime(v: number, t: number) { fade.at.push(v, t); }, linearRampToValueAtTime(v: number, t: number) { fade.ramps.push([v, t]); } },
        connect() {}, disconnect() { fade.disconnected = true; } };
    },
    resume: async () => { state = 'running'; log.push('resume'); },
    suspend: async () => { state = 'suspended'; log.push('suspend'); },
    close: async () => { state = 'closed'; log.push('close'); },
    decodeAudioData: async (bytes: ArrayBuffer) => { log.push('decode'); return { length: bytes.byteLength } as unknown as AudioBuffer; },
    createBufferSource() {
      const node = { buffer: null as unknown, loop: false, loopStart: 0, loopEnd: 0, offset: undefined as number | undefined, duration: undefined as number | undefined, stopAt: undefined as number | undefined,
        stopped: false, onended: null as null | (() => void),
        connect() {}, disconnect() {}, start(_when: number, offset: number, duration?: number) { node.offset = offset; node.duration = duration; },
        stop(when?: number) { node.stopAt = when; node.stopped = true; } };
      sources.push(node); return node;
    },
  } as unknown as AudioContext;
  return { context, gain, sources, fades, log };
}
const settle = () => new Promise(resolve => setTimeout(resolve, 0));

Deno.test('the player waits for a gesture, then loops the chosen track gaplessly between its margins', async () => {
  const audio = fakeAudio(), states: MusicState[] = [], loads: string[] = [];
  let hidden = false;
  let created = 0;
  const player = createMusicPlayer({ tracks, context: () => { created++; return audio.context; }, hidden: () => hidden, onstate: s => states.push(s),
    load: async (t: MusicTrack) => { loads.push(t.url); return new ArrayBuffer(8); } });
  // Silence never creates an audio context, even after a gesture.
  assert.equal(player.unlock(), true); assert.equal(created, 0); assert.equal(player.state, 'off');
  player.setVolume(0.5);
  const later = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => false, load: async () => new ArrayBuffer(8) });
  later.choose('track', map.id); assert.equal(later.state, 'waiting'); later.dispose();
  player.choose('track', map.id); await settle();
  assert.equal(player.state, 'playing'); assert.deepEqual(loads, [map.url]);
  const node = audio.sources[0];
  assert.deepEqual([node.loop, node.loopStart, node.loopEnd, node.offset], [true, 0.1, 24.1, 0.1]);
  assert.equal(audio.gain.gain.value, 0.25);
  // Hidden tab and a game view that is not live suspend the context; it resumes where it stopped.
  hidden = true; player.visibility(); assert.equal(player.state, 'paused');
  hidden = false; player.visibility(); assert.equal(player.state, 'playing');
  player.setActive(false); assert.equal(player.state, 'paused');
  player.setActive(true); assert.equal(player.state, 'playing');
  assert.equal(audio.sources.length, 1, 'pausing never restarts the track');
  // Choosing another track stops the first; なし stops and frees it.
  player.choose('track', toshi.id); await settle();
  assert.equal(node.stopped, true); assert.equal(audio.sources.length, 2); assert.equal(audio.sources[1].loopEnd, loopRegion(toshi).end);
  player.choose('none'); assert.equal(player.state, 'off'); assert.equal(audio.sources[1].stopped, true);
  player.choose('track', toshi.id); await settle();
  assert.deepEqual(loads, [map.url, toshi.url, toshi.url]);
  player.dispose(); assert.equal(player.state, 'off'); assert.ok(audio.log.includes('close'));
  assert.equal(created, 1);
  assert.deepEqual(states.slice(0, 2), ['loading', 'playing']);
});

Deno.test('a pause fades the music out before suspending, and a quick return cancels the suspension', async () => {
  const audio = fakeAudio(), clock = fakeTimers();
  let hidden = false;
  const suspends = () => audio.log.filter(entry => entry === 'suspend').length;
  const player = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => hidden, timers: clock.timers, load: async () => new ArrayBuffer(8) });
  player.setVolume(0.5); player.unlock(); player.choose('track', map.id); await settle();
  hidden = true; player.visibility();
  assert.equal(audio.gain.gain.value, 0, 'the fade starts at once');
  assert.equal(suspends(), 0, 'the context keeps running for the fade'); assert.equal(clock.left(), pauseSuspendMs);
  // Repeated notifications neither restart the fade nor add a second suspension.
  clock.advance(100); player.visibility(); assert.equal(clock.left(), pauseSuspendMs - 100);
  // A volume change while paused stays silent until the music returns.
  player.setVolume(1); assert.equal(audio.gain.gain.value, 0);
  clock.advance(pauseSuspendMs - 100); assert.equal(suspends(), 1); assert.equal(audio.context.state, 'suspended');
  hidden = false; player.visibility();
  assert.equal(audio.context.state, 'running'); assert.equal(audio.gain.gain.value, 1);
  // Back before the fade has finished: the context is never suspended.
  hidden = true; player.visibility(); clock.advance(50);
  hidden = false; player.visibility(); clock.advance(pauseSuspendMs);
  assert.equal(suspends(), 1); assert.equal(audio.gain.gain.value, 1); assert.equal(audio.sources.length, 1);
  // Leaving the page during the fade leaves no timer behind.
  hidden = true; player.visibility(); player.dispose(); assert.equal(clock.pending.size, 0);
});

Deno.test('the music context is suspended through a rest, None and a failed load', async () => {
  const audio = fakeAudio(), clock = fakeTimers();
  let fail = false;
  const player = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => false, timers: clock.timers, random: () => 0,
    load: async () => { if (fail) throw new Error('hash mismatch'); return new ArrayBuffer(8); } });
  player.unlock(); player.choose('ambient'); await settle();
  assert.equal(player.state, 'playing'); assert.equal(audio.context.state, 'running');
  audio.sources[0].onended!();
  assert.equal(player.state, 'resting'); assert.equal(audio.context.state, 'suspended');
  player.unlock(); assert.equal(audio.context.state, 'suspended', 'a click during the rest does not wake it');
  clock.advance(clock.left()!); await settle();
  assert.equal(player.state, 'playing'); assert.equal(audio.context.state, 'running'); assert.equal(audio.gain.gain.value, musicGain(0.7));
  player.choose('none'); assert.equal(audio.context.state, 'suspended');
  fail = true; player.choose('track', map.id); await settle();
  assert.equal(player.state, 'failed'); assert.equal(audio.context.state, 'suspended');
  fail = false; player.retry(); await settle();
  assert.equal(player.state, 'playing'); assert.equal(audio.context.state, 'running');
  player.dispose(); assert.equal(clock.pending.size, 0);
});

Deno.test('a newer choice cancels a pending load and a failed load can be retried', async () => {
  const audio = fakeAudio();
  let release!: () => void, fail = false;
  const aborted: string[] = [];
  const player = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => false,
    load: (t: MusicTrack, signal: AbortSignal) => {
      signal.addEventListener('abort', () => aborted.push(t.url));
      if (fail) return Promise.reject(new Error('hash mismatch'));
      return t === map ? new Promise(resolve => { release = () => resolve(new ArrayBuffer(4)); }) : Promise.resolve(new ArrayBuffer(4));
    } });
  player.unlock();
  player.choose('track', map.id); assert.equal(player.state, 'loading');
  player.choose('track', jutaku.id); await settle();
  release(); await settle();
  assert.deepEqual(aborted, [map.url]);
  assert.equal(audio.sources.length, 1, 'the cancelled track never starts');
  assert.equal(player.track, jutaku.id); assert.equal(player.state, 'playing');
  fail = true; player.choose('track', toshi.id); await settle();
  assert.equal(player.state, 'failed'); assert.equal(audio.sources[0].stopped, true);
  fail = false; player.retry(); await settle();
  assert.equal(player.state, 'playing'); assert.equal(audio.sources.length, 2);
  player.dispose();
});

Deno.test('without Web Audio the player stays off and offers nothing to unlock', () => {
  const saved = globalThis.AudioContext;
  try {
    // @ts-ignore: simulate a browser without Web Audio
    delete globalThis.AudioContext;
    const player = createMusicPlayer({ tracks, hidden: () => false });
    assert.equal(player.available, false);
    player.choose('track', map.id); assert.equal(player.unlock(), false); assert.equal(player.state, 'waiting');
  } finally { if (saved) globalThis.AudioContext = saved; }
});

// A manual clock for Ambient's rest between pieces.
function fakeTimers() {
  let now = 0, next = 1;
  const pending = new Map<number, { at: number; run: () => void }>();
  const timers: MusicTimers = {
    set: (run, ms) => { const id = next++; pending.set(id, { at: now + ms, run }); return id; },
    clear: id => { pending.delete(id as number); },
    now: () => now,
  };
  return {
    timers, pending,
    advance(ms: number) {
      now += ms;
      for (const [id, t] of [...pending].sort((a, b) => a[1].at - b[1].at)) if (t.at <= now) { pending.delete(id); t.run(); }
    },
    /** Time left on the only pending timer. */
    left: () => { const [t] = [...pending.values()]; return t ? t.at - now : undefined; },
  };
}

Deno.test('Ambient loops one random piece for an integer number of minutes, finishes its loop and rests', async () => {
  const audio = fakeAudio(), clock = fakeTimers(), loads: string[] = [];
  const rolls = [0.99, 0.5, 0.5, 0, 0.5, 0.5, 0.5];
  const player = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => false, timers: clock.timers, random: () => rolls.shift() ?? 0,
    load: async (t: MusicTrack) => { loads.push(t.url); return new ArrayBuffer(8); } });
  player.choose('ambient'); assert.equal(player.state, 'waiting', 'nothing before a gesture');
  player.unlock(); await settle();
  // 0.99 of three pieces: the last (都市); 0.5 chooses three minutes.
  assert.equal(player.state, 'playing'); assert.equal(player.track, toshi.id);
  const first = audio.sources[0], length = loopRegion(toshi).end - loopRegion(toshi).start;
  const played = Math.ceil(3 * 60 / length) * length;
  assert.deepEqual([first.loop, first.loopStart, first.loopEnd, first.offset, first.duration], [true, 0.1, loopRegion(toshi).end, 0.1, undefined]);
  assert.equal(first.stopAt, played);
  assert.deepEqual(audio.fades[0].at, [1, played - ambientFadeSeconds]);
  assert.deepEqual(audio.fades[0].ramps, [[0, played]]);
  // The run ends at the loop boundary, then rests at least 30 seconds.
  first.onended!();
  assert.equal(player.state, 'resting'); assert.equal(player.track, null); assert.equal(audio.fades[0].disconnected, true);
  assert.equal(clock.left(), Math.max(ambientMinimumRestMs, (ambientIntervalMs.min + ambientIntervalMs.max) / 2 - played * 1000));
  clock.advance(clock.left()!); await settle();
  // The next pick excludes 都市; 開拓 repeats until the chosen three minutes have elapsed.
  assert.equal(player.state, 'playing'); assert.equal(player.track, map.id);
  assert.equal(audio.sources[1].stopAt, 192);
  audio.sources[1].onended!();
  assert.equal(clock.left(), ambientMinimumRestMs);
  clock.advance(clock.left()!); await settle();
  // 0.5 of the two pieces other than 開拓: 都市 again (pieces may recur, never back to back).
  assert.equal(player.track, toshi.id);
  assert.deepEqual(loads, [toshi.url, map.url, toshi.url]);
  // A stop for another reason (choosing again) is not a piece ending.
  player.choose('track', jutaku.id); await settle();
  audio.sources[2].onended?.();
  assert.equal(player.state, 'playing'); assert.equal(audio.sources[3].loop, true); assert.equal(clock.pending.size, 0);
  player.dispose();
});

Deno.test('Ambient chooses two minutes at the lower bound, holds rest while hidden, and stops cleanly', async () => {
  const audio = fakeAudio(), clock = fakeTimers();
  let hidden = false;
  const rolls = [0.99, 0, 0];
  const player = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => hidden, timers: clock.timers, random: () => rolls.shift() ?? 0,
    load: async () => new ArrayBuffer(8) });
  player.unlock(); player.choose('ambient'); await settle();
  assert.equal(player.track, toshi.id);
  assert.equal(audio.sources[0].stopAt, Math.ceil(ambientPlaybackMinutes.min * 60 / (loopRegion(toshi).end - loopRegion(toshi).start)) * (loopRegion(toshi).end - loopRegion(toshi).start));
  audio.sources[0].onended!();
  // The shortest interval has elapsed during playback, leaving the minimum rest.
  const length = loopRegion(toshi).end - loopRegion(toshi).start, rest = clock.left()!;
  assert.equal(rest, Math.max(ambientMinimumRestMs, ambientIntervalMs.min - Math.ceil(120 / length) * length * 1000));
  assert.ok(rest >= ambientMinimumRestMs);
  clock.advance(10_000);
  hidden = true; player.visibility(); clock.advance(pauseSuspendMs);
  assert.equal(clock.pending.size, 0, 'a hidden tab holds the countdown');
  clock.advance(600_000);
  hidden = false; player.visibility();
  assert.equal(clock.left(), rest - 10_000, 'it resumes with the time that was left');
  player.setActive(false); clock.advance(pauseSuspendMs); assert.equal(clock.pending.size, 0, 'so does a game view that is not live');
  player.setActive(true);
  player.choose('none'); assert.equal(player.state, 'off'); assert.equal(clock.pending.size, 0, 'None cancels the next piece');
  player.choose('ambient'); await settle();
  player.dispose(); assert.equal(clock.pending.size, 0);
});

Deno.test('Ambient can choose four minutes and finishes exactly at a loop boundary', async () => {
  const audio = fakeAudio(), clock = fakeTimers();
  const rolls = [0, 0.999, 0];
  const player = createMusicPlayer({ tracks, context: () => audio.context, hidden: () => false, timers: clock.timers,
    random: () => rolls.shift() ?? 0, load: async () => new ArrayBuffer(8) });
  player.unlock(); player.choose('ambient'); await settle();
  assert.equal(player.track, map.id);
  assert.equal(audio.sources[0].stopAt, ambientPlaybackMinutes.max * 60);
  assert.equal(clock.pending.size, 0, 'rest starts only after the final loop has ended');
  audio.sources[0].onended!();
  assert.equal(player.state, 'resting'); assert.equal(clock.left(), ambientMinimumRestMs);
  player.dispose();
});
