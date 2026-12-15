// BGM (owner decision 15 December 2026): track binding, local preferences, the music menu item and the
// Web Audio player's gesture, loop, visibility, cancellation and failure behavior.
import assert from 'node:assert/strict';
import {
  bundledMusic, createMusicPlayer, defaultMusicPreferences, loadMusicPreferences, loopRegion, musicCredit, musicGain,
  musicPreferencesKey, musicSampleRate, musicTitle, musicTracks, resolveMusicPreferences, saveMusicPreferences,
  type MusicState, type MusicTrack,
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

Deno.test('music preferences are local, default to silence and repair invalid values', () => {
  assert.deepEqual(defaultMusicPreferences, { track: null, volume: 0.7 });
  assert.deepEqual(resolveMusicPreferences(null), defaultMusicPreferences);
  assert.deepEqual(resolveMusicPreferences({ track: jutaku.id, volume: 0.25 }), { track: jutaku.id, volume: 0.25 });
  assert.deepEqual(resolveMusicPreferences({ track: 'unknown', volume: 3 }), { track: null, volume: 1 });
  assert.deepEqual(resolveMusicPreferences({ track: 7, volume: Number.NaN }), defaultMusicPreferences);
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assert.equal(saveMusicPreferences({ track: toshi.id, volume: 0.5 }, storage), true);
  assert.deepEqual(JSON.parse(store.get(musicPreferencesKey)!), { track: toshi.id, volume: 0.5 });
  assert.deepEqual(loadMusicPreferences(storage), { track: toshi.id, volume: 0.5 });
  store.set(musicPreferencesKey, '{broken');
  assert.deepEqual(loadMusicPreferences(storage), defaultMusicPreferences);
  assert.equal(saveMusicPreferences(defaultMusicPreferences, { setItem: () => { throw new Error('full'); } }), false);
  assert.equal(musicGain(0), 0); assert.equal(musicGain(1), 1); assert.equal(musicGain(0.5), 0.25);
});

Deno.test('Settings → Music is the first Settings item and opens the local Music panel', () => {
  const settings = menuGroups.find(g => g.id === 'settings')!;
  assert.deepEqual(settings.items[0].sources, ['menuItem_music']);
  assert.deepEqual(menuItem('menuItem_music')?.target, { kind: 'panel', panel: 'music' });
  assert.equal(settings.items[1].target.kind, 'sound');
  assert.equal(registry.music.availability, 'local');
  assert.equal(en.music, 'Music'); assert.equal(ja.music, '音楽'); assert.equal(ja.musicNone, 'なし');
});

// A minimal Web Audio double: records sources, loop settings, gain and suspend/resume.
function fakeAudio() {
  const log: string[] = [];
  const sources: { loop: boolean; loopStart: number; loopEnd: number; offset?: number; stopped: boolean; buffer: unknown }[] = [];
  let state: AudioContextState = 'suspended';
  const gain = { gain: { value: 1, setTargetAtTime(v: number) { this.value = v; } }, connect() {} };
  const context = {
    get state() { return state; }, currentTime: 0, destination: {},
    createGain: () => gain,
    resume: async () => { state = 'running'; log.push('resume'); },
    suspend: async () => { state = 'suspended'; log.push('suspend'); },
    close: async () => { state = 'closed'; log.push('close'); },
    decodeAudioData: async (bytes: ArrayBuffer) => { log.push('decode'); return { length: bytes.byteLength } as unknown as AudioBuffer; },
    createBufferSource() {
      const node = { buffer: null as unknown, loop: false, loopStart: 0, loopEnd: 0, offset: undefined as number | undefined, stopped: false,
        connect() {}, disconnect() {}, start(_when: number, offset: number) { node.offset = offset; }, stop() { node.stopped = true; } };
      sources.push(node); return node;
    },
  } as unknown as AudioContext;
  return { context, gain, sources, log };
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
  later.select(map.id); assert.equal(later.state, 'waiting'); later.dispose();
  player.select(map.id); await settle();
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
  player.select(toshi.id); await settle();
  assert.equal(node.stopped, true); assert.equal(audio.sources.length, 2); assert.equal(audio.sources[1].loopEnd, loopRegion(toshi).end);
  player.select(null); assert.equal(player.state, 'off'); assert.equal(audio.sources[1].stopped, true);
  player.select(toshi.id); await settle();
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
  player.select(map.id); assert.equal(player.state, 'loading');
  player.select(jutaku.id); await settle();
  release(); await settle();
  assert.deepEqual(aborted, ['/assets/bgm/map.opus']);
  assert.equal(audio.sources.length, 1, 'the cancelled track never starts');
  assert.equal(player.track, jutaku.id); assert.equal(player.state, 'playing');
  fail = true; player.select(toshi.id); await settle();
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
    player.select(map.id); assert.equal(player.unlock(), false); assert.equal(player.state, 'waiting');
  } finally { if (saved) globalThis.AudioContext = saved; }
});
