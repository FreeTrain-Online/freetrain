// P9-09 sound effects (P9-D010, OWNER-SOUND-SWITCH-2026-12-08), checked against the P9-02
// repeatableEffects, effectTriggers and options fixtures.
import assert from 'node:assert/strict';
import {
  commandEffect, constructionSteps, createEffectTriggers, createWebAudioOutput, defaultSoundPreferences, effectClips, effectGain, effectIdleMs,
  loadSoundPreferences, RepeatableEffect, repeatLimits, resolveSoundPreferences, saveSoundPreferences, soundPreferencesKey,
  trainMoves, type EffectId, type EffectOutput, type PlaybackState,
} from '../src/lib/sound-effects.ts';
import { menuItem, registry } from '../src/lib/game-ui.ts';
import type { ReadState } from '../src/lib/session-client.ts';
import type { CommandPayload, Position } from '../src/generated/contracts.ts';
import en from '../src/locales/en/app.json' with { type: 'json' };
import ja from '../src/locales/ja/app.json' with { type: 'json' };

type Case = { id: string; classification: string; input: Record<string, any>; expected: { source?: Record<string, any>; adapted?: Record<string, any> }; decisions?: string[] };
const fixtures = JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/workflow-fixtures.json', import.meta.url)));
const group = (name: string): Case[] => fixtures.groups[name].cases;
const repeatable = group('repeatableEffects'), triggers = group('effectTriggers'), options = group('options');
const byId = (cases: Case[], id: string) => cases.find(c => c.id === id)!;

Deno.test('the repeatable-effect limiter replays every P9-02 repeatableEffects case', () => {
  assert.equal(repeatable.length, 7);
  for (const c of repeatable) {
    const limits = repeatLimits[c.input.effect as keyof typeof repeatLimits], expected = c.expected.source!;
    assert.deepEqual([limits.limit, limits.intervalMs], [expected.limit, expected.intervalMs], c.id);
    const effect = new RepeatableEffect(limits.limit, limits.intervalMs);
    const turns = c.input.turns.map((turn: { playing: boolean[]; requests: boolean[] }) => {
      // The fixture's playing flags describe the kept states at the start of the turn.
      assert.equal(effect.states.length, turn.playing.length, c.id);
      turn.playing.forEach((playing, i) => { (effect.states[i] as { playing: boolean }).playing = playing; });
      const overlap = effect.overlap();
      const results = turn.requests.map(visible => effect.request(visible));
      const playedMs = effect.endOfTurn(() => c.input.effectsEnabled ? { playing: true } : null);
      return { overlap, queued: results.filter(r => r === 'queued').length, dropped: results.filter(r => r === 'dropped').length,
        invisible: results.filter(r => r === 'invisible').length, playedMs, states: effect.states.length };
    });
    assert.deepEqual(turns, expected.turns, c.id);
  }
});

// Minimal reads: only the fields the trigger derivation consults.
const STATES = ['empty', 'bone1', 'bone2', 'bone3', 'walled'];
const GROUNDS = ['ground', 'hole', 'steel', 'woods', 'machine1', 'machine2', 'machine3'];
const site = { packId: 'p', contributionId: 'site', recipeId: 'site' };
const at = { x: 10, y: 12, z: 2 };
const read = (mixed: Record<string, unknown>, epoch = '1') => ({ worldEpoch: epoch, revision: '1', mixed: { voxels: [], ...mixed } }) as unknown as ReadState;
const city = (structures: unknown[]) => ({ structures });
const cityStructure = (id: string, cells: { state: number; ground: number }[]) =>
  ({ id, definition: site, location: at, construction: cells.map((cell, z) => ({ offset: { x: 0, y: 0, z }, cell: { ...cell, needsDoor: false }, callback: null })) });
const stationary = (ownerId: string, cell?: { state: number; ground: number }) =>
  ({ position: at, ownerId, kind: 'stationary', definition: site, ...(cell ? { construction: { ...cell, needsDoor: false } } : {}) });

Deno.test('construction progress, decoration, hours and completion trigger construction.wav as the effectTriggers fixtures say', () => {
  const steps = triggers.filter(c => c.input.operation === 'constructionStep');
  assert.equal(steps.length, 8);
  for (const c of steps) {
    const source = c.expected.source!, before = { state: STATES.indexOf(c.input.state), ground: GROUNDS.indexOf(c.input.ground) };
    const after = { state: STATES.indexOf(source.stateAfter), ground: source.decoration ? GROUNDS.indexOf(source.decoration) : before.ground };
    const sound = source.sound === 'construction.wav' ? 1 : 0;
    // A city site: progress keeps the structure; the walling of the last cell replaces it (CityConstruction).
    const cityAfter = source.finished ? cityStructure('6', []) : cityStructure('5', [after]);
    assert.equal(constructionSteps(read({ city: city([cityStructure('5', [before])]) }), read({ city: city([cityAfter]) })).length, sound, `${c.id} (city)`);
    // A railway stationary site: completion moves the voxels to a new owner without construction.
    const voxelAfter = source.finished ? stationary('9') : stationary('8', after);
    assert.equal(constructionSteps(read({ voxels: [stationary('8', before)] }), read({ voxels: [voxelAfter] })).length, sound, `${c.id} (stationary)`);
  }
  // Removal, cancellation and new sites are silent; each step of a coalesced publication is a request.
  const two = [{ state: 1, ground: 2 }, { state: 0, ground: 0 }];
  assert.equal(constructionSteps(read({ city: city([cityStructure('5', two)]) }), read({ city: city([]) })).length, 0, 'removed site');
  assert.equal(constructionSteps(read({ city: city([]) }), read({ city: city([cityStructure('5', two)]) })).length, 0, 'new site');
  assert.deepEqual(constructionSteps(read({ city: city([cityStructure('5', two)]) }), read({ city: city([cityStructure('5', [{ state: 3, ground: 2 }, { state: 1, ground: 0 }])]) })),
    [at, at, { ...at, z: 3 }], 'two steps on one cell, one on the next floor');
  assert.equal(constructionSteps(read({ voxels: [stationary('8', { state: 2, ground: 0 })] }), read({ voxels: [] })).length, 0, 'removed stationary');
  assert.equal(constructionSteps(read({ voxels: [stationary('8', { state: 2, ground: 0 })] }), read({ voxels: [stationary('7', { state: 3, ground: 0 })] })).length, 0, 'another site');
  const finished = constructionSteps(read({ city: city([cityStructure('5', [{ state: 4, ground: 0 }, { state: 3, ground: 0 }])]) }), read({ city: city([cityStructure('6', [])]) }));
  assert.deepEqual(finished, [{ ...at, z: 3 }], 'only the last cell steps when the site completes');
});

const train = (id: string, moveCount: number, head: { kind: string; location: Position | null }) => ({ id, moveCount, cars: [{ id: 'c' + id, state: { heading: 0, countdown: null, ...head } }] });
const fleet = (...trains: unknown[]) => ({ trains });

Deno.test('a train move with the head inside triggers train.wav at the head (trainMove fixtures)', () => {
  for (const c of triggers.filter(c => c.input.operation === 'trainMove')) {
    const head = c.input.head === 'inside' ? { kind: 'inside', location: at } : { kind: 'outside', location: null };
    const moves = trainMoves(read({ fleet: fleet(train('1', 10, head)) }), read({ fleet: fleet(train('1', 11, head)) }));
    assert.deepEqual(moves, c.expected.source!.sound === 'train.wav' ? [at] : [], c.id);
  }
  // No move, a new train, a placement reset and several moves (capped at the 1-play limit: the rest drop).
  const inside = { kind: 'inside', location: at };
  assert.deepEqual(trainMoves(read({ fleet: fleet(train('1', 10, inside)) }), read({ fleet: fleet(train('1', 10, inside)) })), []);
  assert.deepEqual(trainMoves(read({ fleet: fleet() }), read({ fleet: fleet(train('1', 3, inside)) })), []);
  assert.deepEqual(trainMoves(read({ fleet: fleet(train('1', 10, inside)) }), read({ fleet: fleet(train('1', 0, inside)) })), []);
  assert.deepEqual(trainMoves(read({ fleet: fleet(train('1', 10, inside)) }), read({ fleet: fleet(train('1', 14, inside)) })), [at]);
});

const deploy = (action: 'place' | 'withdraw' | 'reverse'): CommandPayload => ({ kind: 'deployFleet', query: { action } } as unknown as CommandPayload);
const trade = (action: 'buy' | 'sell'): CommandPayload => ({ kind: 'tradeFleet', query: { action }, expectedPrice: '0' } as unknown as CommandPayload);

Deno.test('placement, removal and purchase play vehiclePurchase.wav only after an own accepted command (placement and purchase fixtures)', () => {
  const placements = triggers.filter(c => c.input.operation === 'placementClick');
  assert.equal(placements.length, 9);
  for (const c of placements) {
    const action = c.expected.source!.action as 'placed' | 'removed' | 'reversed' | null;
    // A source error is a rejected command in the port: no accepted payload, so nothing plays.
    const payload = action === 'placed' ? deploy('place') : action === 'removed' ? deploy('withdraw') : action === 'reversed' ? deploy('reverse') : undefined;
    const sound = payload && commandEffect(payload);
    assert.equal(sound ? `${sound}.wav` : null, c.expected.source!.sound, c.id);
  }
  assert.equal(`${commandEffect(trade('buy'))}.wav`, byId(triggers, 'purchase-ok').expected.source!.sound);
  assert.equal(commandEffect(trade('sell')), undefined, 'selling has no source sound');
  assert.equal(commandEffect({ kind: 'step' } as CommandPayload), undefined);
  // P9-D010 plan: own purchase heard, a peer's purchase (seen only as new fleet state) is silent.
  const plan = byId(triggers, 'plan-own-and-peer-purchase');
  assert.deepEqual(plan.decisions, ['P9-D010']);
  const played: EffectId[] = [];
  const output: EffectOutput = { active: true, play(effect) { played.push(effect); return { playing: true }; }, stop() {} };
  const effects = createEffectTriggers(output, () => true);
  effects.observe(read({ fleet: fleet() })); effects.observe(read({ fleet: fleet(train('1', 0, { kind: 'unplaced', location: null })) }));
  assert.deepEqual(played, [], plan.expected.adapted!.peer ?? 'peer silent');
  effects.command(trade('buy'));
  assert.deepEqual(played.map(e => `${e}.wav`), [plan.expected.adapted!.own]);
});

Deno.test('the switch is local, default on, saved at once and falls back per field (options and sound-menu fixtures), with a volume', () => {
  const option = byId(options, 'opt-enable-sound-effect');
  assert.deepEqual(option.decisions, ['P9-D010']);
  assert.deepEqual([option.expected.source!.default, option.expected.adapted!.scope, option.expected.adapted!.default], [true, 'local', true]);
  assert.deepEqual(defaultSoundPreferences, { effects: option.expected.adapted!.default, volume: 1 });
  assert.equal(soundPreferencesKey, 'freetrain-online.sound.v1');
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assert.deepEqual(loadSoundPreferences(storage), { effects: true, volume: 1 });
  for (const choice of ['on', 'off'] as const) {
    const source = byId(triggers, `sound-menu-${choice}`).expected.source!;
    assert.equal(saveSoundPreferences({ effects: choice === 'on', volume: 0.5 }, storage), source.savedImmediately);
    assert.deepEqual(loadSoundPreferences(storage), { effects: source.enableSoundEffect, volume: 0.5 });
  }
  for (const bad of ['not json', '{"effects":"yes"}', '[]', 'null']) { store.set(soundPreferencesKey, bad); assert.deepEqual(loadSoundPreferences(storage), { effects: true, volume: 1 }, bad); }
  // Records from before the volume (15 December 2026) keep their switch; each field falls back on its own.
  assert.deepEqual(resolveSoundPreferences({ effects: false, extra: 1 }), { effects: false, volume: 1 });
  assert.deepEqual(resolveSoundPreferences({ effects: 'yes', volume: 0.25 }), { effects: true, volume: 0.25 });
  assert.deepEqual(resolveSoundPreferences({ effects: true, volume: 7 }), { effects: true, volume: 1 });
  assert.deepEqual(resolveSoundPreferences({ effects: true, volume: Number.NaN }), { effects: true, volume: 1 });
  assert.equal(effectGain(0.5), 0.25); assert.equal(effectGain(1), 1);
  assert.equal(loadSoundPreferences({ getItem() { throw new Error('blocked'); } }).effects, true);
  assert.equal(saveSoundPreferences({ effects: false, volume: 1 }, { setItem() { throw new Error('quota'); } }), false);
  // sound-unavailable: without Web Audio the output reports unavailable and never enables.
  const unavailable = byId(triggers, 'sound-unavailable').expected.source!;
  assert.equal(typeof (globalThis as { AudioContext?: unknown }).AudioContext, 'undefined');
  const output = createWebAudioOutput({ hidden: () => false });
  assert.equal(output.available, unavailable.menusEnabled);
  assert.equal(output.enable(), false); assert.equal(output.play('train', 0), null);
  // Registry, labels and EN/JA wording: the switch and volume are in the Music & sound effects panel (owner direction 15 December 2026).
  assert.deepEqual(registry['sound-effects'], { kind: 'switch', labelKey: 'soundEffectsEnabled', icon: 'switch', destination: 'sound', availability: 'local' });
  assert.deepEqual([registry['sound-volume'].kind, registry['sound-volume'].labelKey], ['field', 'soundVolume']);
  for (const key of ['soundEffects', 'soundEffectsEnabled', 'soundVolume', 'soundUnavailable', 'soundFailed'] as const)
    assert.ok((en as Record<string, string>)[key]?.trim() && (ja as Record<string, string>)[key]?.trim(), key);
  assert.equal((ja as Record<string, string>).soundEffects, '効果音');
  // 効果音 and its あり/なし pair open the Music & sound effects panel, with 音楽, as one menu item.
  const item = menuItem('menuItem_soundEffect')!;
  assert.deepEqual(item.sources, ['menuItem_music', 'menuItem_soundEffect', 'menuItem_enableSoundEffect', 'menuItem_disableSoundEffect']);
  assert.deepEqual([item.labelKey, item.target], ['soundAndMusic', { kind: 'panel', panel: 'sound' }]);
});

Deno.test('one publication is one turn: visible requests queue, the rest drop, invisible ones never count', () => {
  const plays: [EffectId, number][] = [];
  let active = true;
  const states: { playing: boolean }[] = [];
  const output: EffectOutput = { get active() { return active; }, play(effect, ms) { plays.push([effect, ms]); const s = { playing: true }; states.push(s); return s; }, stop() { for (const s of states) s.playing = false; } };
  const visible = (p: Position) => p.x < 50;
  const effects = createEffectTriggers(output, visible);
  const cells = (state: number, x = at.x) => [{ id: 's' + x, definition: site, location: { ...at, x }, construction: [0, 1, 2, 3, 4, 5, 6].map(z => ({ offset: { x: 0, y: 0, z }, cell: { state, ground: 0, needsDoor: false }, callback: null })) }];
  effects.observe(read({ city: city(cells(0)) }));
  assert.deepEqual(plays, [], 'the first publication is only a baseline');
  effects.observe(read({ city: city(cells(1)) }));
  assert.deepEqual(plays, [0, 200, 400, 600, 800].map(ms => ['construction', ms]), 'seven steps: five queued, two dropped');
  plays.length = 0;
  effects.observe(read({ city: city(cells(2)) }));
  assert.deepEqual(plays, [], 'five still playing');
  output.stop(); effects.observe(read({ city: city(cells(3)) }));
  assert.equal(plays.length, 5, 'finished plays leave from the front');
  plays.length = 0; output.stop();
  effects.observe(read({ city: city(cells(0, 90)) })); effects.observe(read({ city: city(cells(1, 90)) }));
  assert.deepEqual(plays, [], 'outside the map view nothing is requested');
  active = false; effects.observe(read({ city: city(cells(0)) })); effects.observe(read({ city: city(cells(1)) }));
  assert.deepEqual(plays, [], 'switched off, locked or hidden: the turn is skipped');
  active = true; effects.observe(read({ city: city(cells(1)) }, '2')); effects.observe(read({ city: city(cells(2)) }, '3'));
  assert.deepEqual(plays, [], 'a world replacement never diffs across epochs');
  effects.observe(read({ city: city(cells(3)) }, '3'));
  assert.equal(plays.length, 5);
  effects.reset(); effects.observe(read({ city: city(cells(4)) }, '3'));
  assert.equal(plays.length, 5, 'after a reset the next publication is a new baseline');
  assert.equal(effects.repeatable.construction.states.length, 0);
});

class FakeContext {
  state = 'suspended'; currentTime = 2; started: { when: number; buffer: unknown; to: unknown }[] = []; closed = false;
  readonly destination = {};
  readonly gain = { gain: { value: 1, setTargetAtTime(v: number) { this.value = v; } }, connect() {} };
  createGain() { return this.gain; }
  resume() { this.state = 'running'; return Promise.resolve(); }
  suspend() { this.state = 'suspended'; return Promise.resolve(); }
  close() { this.closed = true; return Promise.resolve(); }
  decodeAudioData(data: ArrayBuffer) { return Promise.resolve({ bytes: data.byteLength }); }
  createBufferSource() {
    const context = this;
    const node = { buffer: undefined as unknown, to: undefined as unknown, onended: null as null | (() => void), connect(to: unknown) { node.to = to; }, start(when: number) { context.started.push({ when, buffer: node.buffer, to: node.to }); }, stop() { node.onended?.(); } };
    return node;
  }
}

Deno.test('Web Audio output starts in a gesture, verifies the three clips and schedules lead times', async () => {
  const context = new FakeContext();
  let hidden = false;
  const loaded: string[] = [];
  const output = createWebAudioOutput({ context: () => context as unknown as AudioContext, hidden: () => hidden,
    load: async clip => { loaded.push(clip.url); return new ArrayBuffer(clip.bytes); } });
  assert.equal(output.available, true);
  assert.equal(output.play('construction', 0), null, 'nothing before the gesture');
  assert.equal(output.enable(), true);
  await new Promise(resolve => setTimeout(resolve, 0));
  assert.deepEqual(loaded.sort(), Object.values(effectClips).map(c => c.url).sort());
  assert.equal(output.active, true);
  const first = output.play('construction', 0), second = output.play('construction', 400) as PlaybackState;
  assert.deepEqual(context.started.map(s => [s.when, (s.buffer as { bytes: number }).bytes]), [[2, 24634], [2.4, 24634]]);
  // Every effect plays through the volume gain.
  assert.ok(context.started.every(s => s.to === context.gain));
  assert.equal(context.gain.gain.value, 1);
  output.setVolume(0.5); assert.equal(context.gain.gain.value, 0.25);
  assert.equal(first?.playing, true);
  hidden = true; assert.equal(output.play('train', 0), null, 'hidden tab'); assert.equal(output.active, false); hidden = false;
  output.disable(); assert.equal(second.playing, false, 'switching off stops every effect');
  assert.equal(output.play('train', 0), null);
  output.enable(); assert.notEqual(output.play('vehiclePurchase', 0), null);
  output.dispose(); assert.equal(context.closed, true); assert.equal(output.play('train', 0), null);
  // A failed or tampered clip keeps the effects silent and lets a later gesture retry.
  const broken = createWebAudioOutput({ context: () => new FakeContext() as unknown as AudioContext, hidden: () => false, load: () => Promise.reject(new Error('hash')) });
  broken.enable(); await new Promise(resolve => setTimeout(resolve, 0));
  assert.equal(broken.failed, true); assert.equal(broken.active, false);
});

Deno.test('the effects context runs only around effects, never silently in a hidden or idle session', async () => {
  const context = new FakeContext(), pending = new Map<number, { run: () => void; ms: number }>();
  let hidden = false, next = 1;
  const nodes: { onended: null | (() => void) }[] = [], create = context.createBufferSource.bind(context);
  context.createBufferSource = () => { const node = create(); nodes.push(node); return node; };
  const output = createWebAudioOutput({ context: () => context as unknown as AudioContext, hidden: () => hidden, load: async clip => new ArrayBuffer(clip.bytes),
    timers: { set: (run, ms) => { pending.set(next, { run, ms }); return next++; }, clear: handle => { pending.delete(handle as number); } } });
  const idle = () => { const [[id, timer]] = [...pending]; assert.equal(timer.ms, effectIdleMs); pending.delete(id); timer.run(); };
  output.enable(); await new Promise(resolve => setTimeout(resolve, 0));
  assert.equal(context.state, 'running'); idle(); assert.equal(context.state, 'suspended', 'idle after the gesture');
  assert.equal(output.active, true, 'a suspended output still takes effects');
  const first = output.play('train', 0), second = output.play('train', 100);
  assert.equal(context.state, 'running', 'an effect wakes it'); assert.equal(pending.size, 0);
  nodes[0].onended!(); assert.equal(first?.playing, false); assert.equal(pending.size, 0, 'the second is still sounding');
  nodes[1].onended!(); assert.equal(second?.playing, false); idle(); assert.equal(context.state, 'suspended');
  // Hiding stops the effects and suspends at once; no ended event is needed to free the repeat limit.
  const third = output.play('construction', 0);
  hidden = true; output.stop();
  assert.equal(third?.playing, false); assert.equal(context.state, 'suspended'); assert.equal(pending.size, 0);
  assert.equal(output.play('train', 0), null); assert.equal(context.state, 'suspended');
  hidden = false; output.play('train', 0); assert.equal(context.state, 'running');
  output.disable(); assert.equal(context.state, 'suspended', 'switched off'); assert.equal(pending.size, 0);
  output.dispose();
});

Deno.test('the served effect files are the pinned ExAV bytes', async () => {
  for (const [id, clip] of Object.entries(effectClips)) {
    const bytes = await Deno.readFile(new URL(`../public${clip.url}`, import.meta.url));
    const digest = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), b => b.toString(16).padStart(2, '0')).join('');
    assert.deepEqual([bytes.length, digest], [clip.bytes, clip.sha256], id);
  }
});

Deno.test('P10-10: a missing effect clip is silent and listed while the other clips still play', async () => {
  const { missingAssets, MediaLoadError } = await import('../src/lib/missing-assets.ts');
  missingAssets.clear();
  const context = new FakeContext();
  const output = createWebAudioOutput({ context: () => context as unknown as AudioContext, hidden: () => false,
    load: async clip => { if (clip.url === effectClips.train.url) throw new MediaLoadError('unavailable', '404'); return new ArrayBuffer(clip.bytes); } });
  output.enable(); await new Promise(resolve => setTimeout(resolve, 0));
  assert.equal(output.play('train', 0), null, 'the missing clip plays as silence');
  assert.notEqual(output.play('construction', 0), null, 'the others still play');
  assert.deepEqual(missingAssets.list, [{ kind: 'sound', packId: 'core', contributionId: 'train', url: effectClips.train.url, reason: 'unavailable' }]);
  output.dispose(); missingAssets.clear();
});
