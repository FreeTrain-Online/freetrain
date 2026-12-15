// BGM (owner decision 15 December 2026): track binding, local preferences, the Music & sound menu item and the
// Web Audio player's gesture, loop, Ambient (owner direction 15 December 2026), visibility, cancellation and
// failure behavior.
import assert from 'node:assert/strict';
import {
  ambientFadeSeconds, ambientIntervalMs, ambientMinimumRestMs, bundledMusic, createMusicPlayer, defaultMusicPreferences,
  loadMusicPreferences, loopRegion, musicCredit, musicGain, musicPreferencesKey, musicSampleRate, musicTitle, musicTracks,
  resolveMusicPreferences, saveMusicPreferences, type MusicState, type MusicTimers, type MusicTrack,
} from '../src/lib/bgm.ts';
import type { RenderCatalog } from '../src/lib/content-recipes.ts';
import { menuGroups, menuItem, registry } from '../src/lib/game-ui.ts';
import en from '../src/locales/en/app.json' with { type: 'json' };
import ja from '../src/locales/ja/app.json' with { type: 'json' };

const catalog: RenderCatalog = JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json', import.meta.url)));
const [map, jutaku, toshi] = musicTracks;

Deno.test('the three bundled bgm contributions bind, in plugin order, to recordings of their exact MIDI files', () => {
  const music = bundledMusic(catalog);
  assert.deepEqual(music.map(m => [m.name, m.author, m.track.url]), [
    ['開拓', '後援者Ａさん', '/assets/bgm/map.opus'],
    ['新興住宅地', '915さん', '/assets/bgm/S_JUTAKU.opus'],
    ['都市', '915さん', '/assets/bgm/TOSHI.opus'],
  ]);
  assert.deepEqual(music.map(m => musicTitle(catalog, m, 'en')), ['Pioneering', 'New residential area', 'City']);
  assert.deepEqual(music.map(m => musicTitle(catalog, m, 'ja')), ['開拓', '新興住宅地', '都市']);
  assert.deepEqual(music.map(m => musicCredit(m, 'en-GB')), ['Kouensya A', '915', '915']);
  assert.deepEqual(music.map(m => musicCredit(m, 'ja-JP')), ['後援者Ａさん', '915さん', '915さん']);
  // A changed MIDI file no longer matches its recording, and the track is not offered.
  const changed = structuredClone(catalog);
  changed.assets!.find(a => a.path.endsWith('/TOSHI.mid'))!.native!.sha256 = 'f'.repeat(64);
  assert.deepEqual(bundledMusic(changed).map(m => m.name), ['開拓', '新興住宅地']);
  const unbound = structuredClone(catalog); unbound.assets = [];
  assert.deepEqual(bundledMusic(unbound), []);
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

Deno.test('music preferences are local, default to silence, migrate the track-only record and repair invalid values', () => {
  assert.deepEqual(defaultMusicPreferences, { mode: 'none', track: map.id, volume: 0.7 });
  assert.deepEqual(resolveMusicPreferences(null), defaultMusicPreferences);
  assert.deepEqual(resolveMusicPreferences({ mode: 'ambient', track: toshi.id, volume: 0.25 }), { mode: 'ambient', track: toshi.id, volume: 0.25 });
  assert.deepEqual(resolveMusicPreferences({ mode: 'track', track: jutaku.id, volume: 0.5 }), { mode: 'track', track: jutaku.id, volume: 0.5 });
  // The record before 15 December 2026: a track (Choose track) or null (None), and a volume.
  assert.deepEqual(resolveMusicPreferences({ track: jutaku.id, volume: 0.25 }), { mode: 'track', track: jutaku.id, volume: 0.25 });
  assert.deepEqual(resolveMusicPreferences({ track: null, volume: 0.4 }), { mode: 'none', track: map.id, volume: 0.4 });
  assert.deepEqual(resolveMusicPreferences({ track: 'unknown', volume: 3 }), { mode: 'none', track: map.id, volume: 1 });
  assert.deepEqual(resolveMusicPreferences({ mode: 'track', track: 'unknown' }), { mode: 'track', track: map.id, volume: 0.7 });
  assert.deepEqual(resolveMusicPreferences({ mode: 'loud', track: 7, volume: Number.NaN }), defaultMusicPreferences);
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assert.equal(saveMusicPreferences({ mode: 'ambient', track: toshi.id, volume: 0.5 }, storage), true);
  assert.deepEqual(JSON.parse(store.get(musicPreferencesKey)!), { mode: 'ambient', track: toshi.id, volume: 0.5 });
  assert.deepEqual(loadMusicPreferences(storage), { mode: 'ambient', track: toshi.id, volume: 0.5 });
  store.set(musicPreferencesKey, '{broken');
  assert.deepEqual(loadMusicPreferences(storage), defaultMusicPreferences);
  assert.equal(saveMusicPreferences(defaultMusicPreferences, { setItem: () => { throw new Error('full'); } }), false);
  assert.equal(musicGain(0), 0); assert.equal(musicGain(1), 1); assert.equal(musicGain(0.5), 0.25);
});

Deno.test('Settings → Music & sound is the third Settings item and holds 音楽 and 効果音', () => {
  const settings = menuGroups.find(g => g.id === 'settings')!;
  // Owner direction 15 December 2026: Game options, Display, Music & sound, City growth parameters.
  assert.deepEqual(settings.items.map(i => i.labelKey), ['gameOptions', 'display', 'soundAndMusic', 'developmentSettings']);
  assert.deepEqual(settings.items[2].sources, ['menuItem_music', 'menuItem_soundEffect', 'menuItem_enableSoundEffect', 'menuItem_disableSoundEffect']);
  assert.deepEqual(menuItem('menuItem_music')?.target, { kind: 'panel', panel: 'sound' });
  assert.deepEqual(settings.items[0].sources[0], 'menuItem_option');
  assert.deepEqual([en.gameOptions, en.display, en.developmentSettings], ['Game options', 'Display', 'City growth parameters']);
  assert.deepEqual(registry.sound, { kind: 'panel', panel: 'sound', labelKey: 'soundAndMusic', icon: 'window', availability: 'local' });
  assert.deepEqual([registry.music.kind, registry['music-track'].labelKey], ['field', 'musicChooseTrack']);
  assert.equal(en.soundAndMusic, 'Music & sound'); assert.equal(ja.soundAndMusic, '音楽・効果音');
  assert.equal(en.music, 'Music'); assert.equal(ja.music, '音楽'); assert.equal(ja.musicNone, 'なし');
  assert.equal(en.musicAmbient, 'Ambient'); assert.equal(en.musicChooseTrack, 'Choose track');
});

// A minimal Web Audio double: records sources, loop settings, gain and suspend/resume.
function fakeAudio() {
  const log: string[] = [], created = { volume: false };
  const sources: { loop: boolean; loopStart: number; loopEnd: number; offset?: number; duration?: number; stopped: boolean; buffer: unknown; onended: null | (() => void) }[] = [];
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
      const node = { buffer: null as unknown, loop: false, loopStart: 0, loopEnd: 0, offset: undefined as number | undefined, duration: undefined as number | undefined,
        stopped: false, onended: null as null | (() => void),
        connect() {}, disconnect() {}, start(_when: number, offset: number, duration?: number) { node.offset = offset; node.duration = duration; },
        stop() { node.stopped = true; } };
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
  const player = createMusicPlayer({ context: () => { created++; return audio.context; }, hidden: () => hidden, onstate: s => states.push(s),
    load: async (t: MusicTrack) => { loads.push(t.url); return new ArrayBuffer(8); } });
  // Silence never creates an audio context, even after a gesture.
  assert.equal(player.unlock(), true); assert.equal(created, 0); assert.equal(player.state, 'off');
  player.setVolume(0.5);
  const later = createMusicPlayer({ context: () => audio.context, hidden: () => false, load: async () => new ArrayBuffer(8) });
  later.choose('track', map.id); assert.equal(later.state, 'waiting'); later.dispose();
  player.choose('track', map.id); await settle();
  assert.equal(player.state, 'playing'); assert.deepEqual(loads, ['/assets/bgm/map.opus']);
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
  assert.deepEqual(loads, ['/assets/bgm/map.opus', '/assets/bgm/TOSHI.opus', '/assets/bgm/TOSHI.opus']);
  player.dispose(); assert.equal(player.state, 'off'); assert.ok(audio.log.includes('close'));
  assert.equal(created, 1);
  assert.deepEqual(states.slice(0, 2), ['loading', 'playing']);
});

Deno.test('a newer choice cancels a pending load and a failed load can be retried', async () => {
  const audio = fakeAudio();
  let release!: () => void, fail = false;
  const aborted: string[] = [];
  const player = createMusicPlayer({ context: () => audio.context, hidden: () => false,
    load: (t: MusicTrack, signal: AbortSignal) => {
      signal.addEventListener('abort', () => aborted.push(t.url));
      if (fail) return Promise.reject(new Error('hash mismatch'));
      return t === map ? new Promise(resolve => { release = () => resolve(new ArrayBuffer(4)); }) : Promise.resolve(new ArrayBuffer(4));
    } });
  player.unlock();
  player.choose('track', map.id); assert.equal(player.state, 'loading');
  player.choose('track', jutaku.id); await settle();
  release(); await settle();
  assert.deepEqual(aborted, ['/assets/bgm/map.opus']);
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
    const player = createMusicPlayer({ hidden: () => false });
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

Deno.test('Ambient plays one random piece once with a fade, rests about three minutes and never repeats a piece', async () => {
  const audio = fakeAudio(), clock = fakeTimers(), loads: string[] = [];
  const rolls = [0.99, 0.5, 0, 0.5, 0.5];
  const player = createMusicPlayer({ context: () => audio.context, hidden: () => false, timers: clock.timers, random: () => rolls.shift() ?? 0,
    load: async (t: MusicTrack) => { loads.push(t.url); return new ArrayBuffer(8); } });
  player.choose('ambient'); assert.equal(player.state, 'waiting', 'nothing before a gesture');
  player.unlock(); await settle();
  // 0.99 of three pieces: the last (都市), played once from the loop start for one period.
  assert.equal(player.state, 'playing'); assert.equal(player.track, toshi.id);
  const first = audio.sources[0], length = loopRegion(toshi).end - loopRegion(toshi).start;
  assert.deepEqual([first.loop, first.offset, first.duration], [false, 0.1, length]);
  assert.deepEqual(audio.fades[0].at, [1, length - ambientFadeSeconds]);
  assert.deepEqual(audio.fades[0].ramps, [[0, length]]);
  // The piece ends: silence, and the next start is due a drawn interval (0.5 → 180 s) after this one started.
  first.onended!();
  assert.equal(player.state, 'resting'); assert.equal(player.track, null); assert.equal(audio.fades[0].disconnected, true);
  assert.equal(clock.left(), (ambientIntervalMs.min + ambientIntervalMs.max) / 2 - length * 1000);
  clock.advance(clock.left()!); await settle();
  // 0 of the two pieces other than 都市: 開拓 (24 s), then at least the minimum rest after it.
  assert.equal(player.state, 'playing'); assert.equal(player.track, map.id);
  audio.sources[1].onended!();
  assert.equal(clock.left(), (ambientIntervalMs.min + ambientIntervalMs.max) / 2 - 24_000);
  clock.advance(clock.left()!); await settle();
  // 0.5 of the two pieces other than 開拓: 都市 again (pieces may recur, never back to back).
  assert.equal(player.track, toshi.id);
  assert.deepEqual(loads, ['/assets/bgm/TOSHI.opus', '/assets/bgm/map.opus', '/assets/bgm/TOSHI.opus']);
  // A stop for another reason (choosing again) is not a piece ending.
  player.choose('track', jutaku.id); await settle();
  audio.sources[2].onended?.();
  assert.equal(player.state, 'playing'); assert.equal(audio.sources[3].loop, true); assert.equal(clock.pending.size, 0);
  player.dispose();
});

Deno.test('Ambient rests after a long piece, counts silence only while audible, and stops cleanly', async () => {
  const audio = fakeAudio(), clock = fakeTimers();
  let hidden = false;
  const rolls = [0.99, 0];
  const player = createMusicPlayer({ context: () => audio.context, hidden: () => hidden, timers: clock.timers, random: () => rolls.shift() ?? 0,
    load: async () => new ArrayBuffer(8) });
  player.unlock(); player.choose('ambient'); await settle();
  assert.equal(player.track, toshi.id);
  audio.sources[0].onended!();
  // The shortest interval (150 s) after the 117.7 s 都市 leaves 32.3 s, never less than the minimum rest.
  const length = loopRegion(toshi).end - loopRegion(toshi).start, rest = clock.left()!;
  assert.equal(rest, Math.max(ambientMinimumRestMs, ambientIntervalMs.min - length * 1000));
  assert.ok(rest >= ambientMinimumRestMs);
  clock.advance(10_000);
  hidden = true; player.visibility();
  assert.equal(clock.pending.size, 0, 'a hidden tab holds the countdown');
  clock.advance(600_000);
  hidden = false; player.visibility();
  assert.equal(clock.left(), rest - 10_000, 'it resumes with the time that was left');
  player.setActive(false); assert.equal(clock.pending.size, 0, 'so does a game view that is not live');
  player.setActive(true);
  player.choose('none'); assert.equal(player.state, 'off'); assert.equal(clock.pending.size, 0, 'None cancels the next piece');
  player.choose('ambient'); await settle();
  player.dispose(); assert.equal(clock.pending.size, 0);
});
