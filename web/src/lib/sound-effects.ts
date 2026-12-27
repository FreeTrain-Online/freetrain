// P9-09 sound effects (P9-D010; one switch by owner direction OWNER-SOUND-SWITCH-2026-12-08).
//
// Source (stable ExAV core/framework/sound/*.cs, MainWindow.cs, ConstructionSite.cs, Train.cs,
// TrainPlacementController.cs, TrainTradingDialog.cs, GlobalOptions.cs):
// - GlobalOptions.enableSoundEffect (default true) is set by 設定 → 効果音 → あり/なし, saved at once;
//   both items are disabled, and effects off, when DirectAudio cannot start.
// - RepeatableSoundEffectImpl.play(loc) returns unless MapView.isVisibleInAny(loc); otherwise it queues
//   while countOverlap()+queue < concurrentPlaybackMax, where countOverlap first drops finished plays from
//   the FRONT of the list only. At the end of the turn the queue plays with lead times 0, interval,
//   2·interval… through SoundEffectManager.play, which returns null (no state kept) when effects are off.
// - ConstructionSite: construction.wav at 5 / 200 ms on every step that advances a voxel's state (never on
//   the ground-decoration step). Train.move: train.wav at 1 / 300 ms on every move with the head inside.
// - vehiclePurchase.wav: TrainPlacementController after a successful placement or removal (asynchronous);
//   TrainTradingDialog after buying (synchronous, before the spend). No visibility gate.
// Port decisions:
// - P9-D010 / OWNER-SOUND-SWITCH-2026-12-08: one local switch, default on, per browser in localStorage; it
//   gates these effects and the departure bells (as ExAV's SoundEffectManager does). Browsers allow audio
//   only after a click or key press, so output starts at the first one (P9-09-A02). Owner direction
//   15 December 2026: the switch and a volume sit in the Music & sound effects panel with the music.
// - The browser sees the simulation through publications, so one applied publication is one source turn,
//   and the steps and moves are read from it: a construction cell's state increase and a train's moveCount
//   increase (P9-09-A03). Peers' construction and trains are heard where visible on this map; the purchase
//   and placement sound plays only for this player's own accepted command (P9-D010).
// - Hidden tabs are silent and a world replacement, disconnect or the switch turning off stops every
//   effect and forgets pending ones; nothing is replayed later.
import type { CommandPayload, Position } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import { sha256 } from './content-recipes.ts';
import { failureReason, MediaLoadError, missingAssets } from './missing-assets.ts';

// Owner direction 15 December 2026: a local effects volume beside the music's (ExAV had none), default full,
// for the three effects and the departure bells, with the music slider's squared curve.
export interface SoundPreferences { effects: boolean; volume: number }
export const soundPreferencesKey = 'freetrain-online.sound.v1';
export const defaultSoundPreferences: SoundPreferences = { effects: true, volume: 1 };
export function resolveSoundPreferences(value: unknown): SoundPreferences {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof SoundPreferences, unknown>>;
  return {
    effects: typeof v.effects === 'boolean' ? v.effects : defaultSoundPreferences.effects,
    volume: typeof v.volume === 'number' && Number.isFinite(v.volume) ? Math.min(1, Math.max(0, v.volume)) : defaultSoundPreferences.volume,
  };
}
/** Slider position to gain: the squared curve of musicGain (lib/bgm.ts). */
export const effectGain = (volume: number) => volume * volume;
export function loadSoundPreferences(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): SoundPreferences {
  try { return resolveSoundPreferences(JSON.parse(storage?.getItem(soundPreferencesKey) ?? 'null')); } catch { return { ...defaultSoundPreferences }; }
}
export function saveSoundPreferences(value: SoundPreferences, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(soundPreferencesKey, JSON.stringify(resolveSoundPreferences(value))); return true; } catch { return false; /* Optional local preference. */ }
}

export type EffectId = 'construction' | 'train' | 'vehiclePurchase';
export interface EffectClip { url: string; bytes: number; sha256: string }
// ExAV core/res/*.wav (883cf7d81cf4), served unchanged under web/public/effects/.
export const effectClips: Record<EffectId, EffectClip> = {
  construction: { url: '/effects/construction.wav', bytes: 24634, sha256: 'b8abf914200b3806a933cca03805042db53d827bb99dd6b3c3bb376a54532563' },
  train: { url: '/effects/train.wav', bytes: 78812, sha256: 'f556e0b0ce18bbe2b9f8c86f3468a6767a6a4f96cab3386338d36da08d890efe' },
  vehiclePurchase: { url: '/effects/vehiclePurchase.wav', bytes: 17780, sha256: 'e5078f98c3c28dff9c2750008b0923c0f7cee1ad34000cbe5679ec5a5ea38110' },
};
/** RepeatableSoundEffectImpl(segment, concurrentPlaybackMax, intervalTime) for each caller. The bell limit
 * is the default constructor (P9-F007); the P6-20 bell player is unchanged and does not use it (P9-09-F001). */
export const repeatLimits = {
  construction: { limit: 5, intervalMs: 200 },
  train: { limit: 1, intervalMs: 300 },
  departureBell: { limit: 3, intervalMs: 200 },
} as const;

export interface PlaybackState { readonly playing: boolean }
export type RequestResult = 'invisible' | 'queued' | 'dropped';
/** RepeatableSoundEffectImpl: one per effect and local view. */
export class RepeatableEffect {
  readonly states: PlaybackState[] = [];
  queue = 0;
  constructor(readonly limit: number, readonly intervalMs: number) {}
  /** countOverlap: finished plays leave only from the front of the list. */
  overlap(): number {
    while (this.states.length && !this.states[0].playing) this.states.shift();
    return this.states.length;
  }
  request(visible: boolean): RequestResult {
    if (!visible) return 'invisible';
    if (this.overlap() + this.queue < this.limit) { this.queue++; return 'queued'; }
    return 'dropped';
  }
  /** onTurnEnd: the whole queue plays at lead times 0, interval, 2·interval…; returns those played. */
  endOfTurn(play: (leadMs: number) => PlaybackState | null): number[] {
    const played: number[] = [];
    for (let ms = 0; this.queue > 0; this.queue--, ms += this.intervalMs) {
      const state = play(ms);
      if (state) { this.states.push(state); played.push(ms); }
    }
    return played;
  }
  reset() { this.states.length = 0; this.queue = 0; }
}

const key = (p: Position) => `${p.x},${p.y},${p.z}`;
/** ConstructionSite.VoxelImpl state: empty 0, bone1–3, walled 4. A finished site loses its cells. */
const walled = 4;

/** Construction steps between two publications of the same world, one location per step: a cell whose
 * state rose, or the remaining steps of a site that finished. The port completes a site in the step that
 * walls its last cell by replacing the site with a new owner of the same definition at the same place and
 * no construction (StationaryConstruction, CityConstruction). New sites, decoration (ground only),
 * removal and cancellation make no sound. */
export function constructionSteps(before: ReadState | undefined, after: ReadState): Position[] {
  const b = before?.mixed, a = after.mixed, out: Position[] = [];
  if (!b || !a || b === a) return out;
  const steps = (from: number, to: number, p: Position) => { for (let s = from; s < Math.min(to, walled); s++) out.push(p); };
  // Railway stationary structures (station buildings and the like) keep construction on their voxels.
  if (b.voxels !== a.voxels) {
    const next = new Map(a.voxels.map(v => [key(v.position), v]));
    for (const v of b.voxels) {
      if (!v.construction) continue;
      const now = next.get(key(v.position));
      if (!now) continue;
      if (now.construction) { if (now.ownerId === v.ownerId) steps(v.construction.state, now.construction.state, v.position); }
      else if (now.kind === v.kind && now.definition?.contributionId === v.definition?.contributionId) steps(v.construction.state, walled, v.position);
    }
  }
  // City structures list their construction cells by offset from the structure's location.
  const bc = b.city, ac = a.city;
  if (bc && ac && bc.structures !== ac.structures) {
    const byId = new Map(ac.structures.map(s => [s.id, s]));
    const completed = new Map(ac.structures.filter(s => !s.construction.length).map(s => [`${key(s.location)}|${s.definition.contributionId}`, s]));
    for (const s of bc.structures) {
      if (!s.construction.length) continue;
      const now = byId.get(s.id) ?? completed.get(`${key(s.location)}|${s.definition.contributionId}`);
      if (!now || now === s) continue;
      const cells = new Map(now.construction.map(c => [key(c.offset), c.cell.state]));
      for (const c of s.construction) {
        const to = now.construction.length ? cells.get(key(c.offset)) : walled;
        if (to === undefined) continue;
        steps(c.cell.state, to, { x: s.location.x + c.offset.x, y: s.location.y + c.offset.y, z: s.location.z + c.offset.z });
      }
    }
  }
  return out;
}

/** Train.move between two publications: one request per move (moveCount rise) at the current head,
 * only while the head is inside the world. More requests than the limit would all be dropped. */
export function trainMoves(before: ReadState | undefined, after: ReadState): Position[] {
  const b = before?.mixed?.fleet, a = after.mixed?.fleet, out: Position[] = [];
  if (!b || !a || b === a) return out;
  const prior = new Map(b.trains.map(t => [t.id, t]));
  for (const t of a.trains) {
    const p = prior.get(t.id);
    if (!p || p === t) continue;
    const head = t.cars[0].state;
    if (head.kind !== 'inside' || !head.location) continue;
    for (let i = 0; i < Math.min(t.moveCount - p.moveCount, repeatLimits.train.limit); i++) out.push(head.location);
  }
  return out;
}

/** vehiclePurchase.wav after this player's own accepted purchase, placement or removal; a reverse is silent. */
export function commandEffect(payload: CommandPayload): EffectId | undefined {
  if (payload.kind === 'tradeFleet' && payload.query.action === 'buy') return 'vehiclePurchase';
  if (payload.kind === 'deployFleet' && (payload.query.action === 'place' || payload.query.action === 'withdraw')) return 'vehiclePurchase';
}

export interface EffectOutput {
  /** SoundEffectManager.play: a playback state, or null when nothing plays (off, locked, hidden, unloaded). */
  play(effect: EffectId, leadMs: number): PlaybackState | null;
  /** Whether play can produce sound now; when false the turn is skipped without diffing. */
  readonly active: boolean;
  stop(): void;
}

/** The two repeatable effects of one local view, fed one publication (turn) at a time. */
export function createEffectTriggers(output: EffectOutput, visible: (p: Position) => boolean) {
  const repeatable = {
    construction: new RepeatableEffect(repeatLimits.construction.limit, repeatLimits.construction.intervalMs),
    train: new RepeatableEffect(repeatLimits.train.limit, repeatLimits.train.intervalMs),
  };
  let baseline: ReadState | undefined;
  return {
    repeatable,
    observe(read: ReadState | undefined) {
      const before = baseline; baseline = read;
      if (!read || !before || before === read || before.worldEpoch !== read.worldEpoch || !output.active) return;
      for (const p of constructionSteps(before, read)) repeatable.construction.request(visible(p));
      for (const p of trainMoves(before, read)) repeatable.train.request(visible(p));
      repeatable.construction.endOfTurn(ms => output.play('construction', ms));
      repeatable.train.endOfTurn(ms => output.play('train', ms));
    },
    command(payload: CommandPayload) { const effect = commandEffect(payload); if (effect) output.play(effect, 0); },
    /** World replacement, disconnect or the switch turning off: nothing pending survives. */
    reset() { baseline = undefined; repeatable.construction.reset(); repeatable.train.reset(); output.stop(); },
  };
}

/** The context is suspended after this long without an effect. */
export const effectIdleMs = 5000;
export interface EffectTimers { set(run: () => void, ms: number): unknown; clear(handle: unknown): void }
const realTimers: EffectTimers = { set: (run, ms) => setTimeout(run, ms), clear: handle => clearTimeout(handle as number) };

/** Web Audio output for the three clips. enable() must run inside a click or key handler.
 * The context runs only around effects: a silent running context holds the output device, and background
 * Safari sessions then made other audio crackle. play() wakes it. */
export function createWebAudioOutput(options: {
  context?: () => AudioContext; hidden?: () => boolean;
  load?: (clip: EffectClip) => Promise<ArrayBuffer>; timers?: EffectTimers;
} = {}) {
  const available = !!options.context || typeof globalThis.AudioContext === 'function';
  const hidden = options.hidden ?? (() => document.hidden);
  const load = options.load ?? (async (clip: EffectClip) => {
    const response = await fetch(clip.url); if (!response.ok) throw new MediaLoadError('unavailable', 'Effect sound unavailable');
    const bytes = new Uint8Array(await response.arrayBuffer());
    if (bytes.length !== clip.bytes || await sha256(bytes) !== clip.sha256) throw new MediaLoadError('mismatch', 'Effect sound hash mismatch');
    return bytes.buffer;
  });
  let context: AudioContext | undefined, gain: GainNode | undefined, enabled = false, loading: Promise<void> | undefined, failed = false;
  let volume = defaultSoundPreferences.volume;
  const timers = options.timers ?? realTimers;
  // Set once a gesture has started the context; a suspended context may then resume without another.
  let unlocked = false, idle: unknown;
  const buffers = new Map<EffectId, AudioBuffer>(), sources = new Map<AudioBufferSourceNode, { playing: boolean }>();
  const stayAwake = () => { if (idle !== undefined) timers.clear(idle); idle = undefined; };
  const suspend = () => { stayAwake(); if (context && unlocked) void context.suspend().catch(() => {}); };
  const suspendWhenIdle = () => { stayAwake(); if (!sources.size) idle = timers.set(suspend, effectIdleMs); };
  const stop = () => {
    // A suspended context fires no ended events, so each playback finishes here.
    for (const [source, state] of sources) { source.onended = null; state.playing = false; try { source.stop(); } catch { /* not started */ } }
    sources.clear(); suspend();
  };
  return {
    available,
    get enabled() { return enabled; },
    get failed() { return failed; },
    get active() { return enabled && unlocked && !!context && !hidden() && buffers.size > 0; },
    enable() {
      if (!available) return false;
      enabled = true; failed = false;
      try {
        if (!context) {
          context = options.context ? options.context() : new AudioContext();
          gain = context.createGain(); gain.gain.value = effectGain(volume); gain.connect(context.destination);
        }
      } catch { context = undefined; gain = undefined; enabled = false; failed = true; return false; }
      const current = context;
      void current.resume().then(() => { if (context === current) { unlocked = true; if (hidden() || !enabled) suspend(); else suspendWhenIdle(); } }, () => { failed = true; });
      // P10-10: each clip loads on its own; a failed one plays as silence and Plugin list lists it.
      loading ??= Promise.all((Object.keys(effectClips) as EffectId[]).map(async id => {
        try {
          const buffer = await current.decodeAudioData(await load(effectClips[id]));
          if (context === current) { buffers.set(id, buffer); missingAssets.loaded(effectClips[id].url); }
        } catch (error) {
          if (context === current) missingAssets.report({ kind: 'sound', packId: 'core', contributionId: id, url: effectClips[id].url, reason: failureReason(error) });
          throw error;
        }
      })).then(() => {}, () => { failed = true; loading = undefined; });
      return true;
    },
    disable() { enabled = false; stop(); },
    stop,
    setVolume(value: number) {
      volume = Math.min(1, Math.max(0, value));
      if (gain && context) gain.gain.setTargetAtTime(effectGain(volume), context.currentTime, 0.03);
    },
    play(effect: EffectId, leadMs: number): PlaybackState | null {
      const buffer = buffers.get(effect);
      if (!enabled || !unlocked || !context || !gain || hidden() || !buffer) return null;
      const node = context.createBufferSource(), state = { playing: true };
      node.buffer = buffer; node.connect(gain); sources.set(node, state); stayAwake();
      node.onended = () => { state.playing = false; sources.delete(node); suspendWhenIdle(); };
      // Always resume: a suspension may still be under way while the state reads running. The clock
      // stands still while suspended, so the lead time counts from the resumption.
      void context.resume().catch(() => {});
      node.start(context.currentTime + leadMs / 1000);
      return state;
    },
    dispose() { enabled = false; stop(); const closing = context; context = undefined; unlocked = false; gain = undefined; buffers.clear(); loading = undefined; void closing?.close().catch(() => {}); },
  };
}
