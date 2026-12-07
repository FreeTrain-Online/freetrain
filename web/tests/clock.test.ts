// P9-04: the Time control and status clock against the literal P9-02 fixtures
// (clockMenu, statusClock) and the P9-04 delivery record.
import { clockChecked, clockCommands, clockItemEnabled, clockMenu, clockRateLabel, type ClockRole } from '../src/lib/clock.ts';
import { formatStatusClock } from '../src/lib/game-time.ts';
import { messages } from '../src/lib/localization.ts';
import fixtures from '../../doc/parity/workflow-fixtures.json' with { type: 'json' };
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };
import schema from '../../prototype/protocol/schema.json' with { type: 'json' };
import { parseMessage } from '../src/lib/protocol.ts';

const fail = (message: string): never => { throw new Error(message); };
const same = (a: unknown, b: unknown, message: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) fail(`${message}: ${JSON.stringify(a)} != ${JSON.stringify(b)}`); };
type State = { paused: boolean; playbackRate: number };
type Case = { id: string; classification: string; input: { actions: string[] }; expected: { source: Record<string, unknown>; adapted?: Record<string, unknown> } };
const rational = (value: string) => { const [n, d] = value.split('/').map(Number); return n / (d ?? 1); };

// Apply a confirmed command as the server does (SessionHost, FIFO order).
function apply(state: State, command: { kind: string; rate?: number }): State {
  if (command.kind === 'setPlaybackRate') return { ...state, playbackRate: command.rate! };
  if (command.kind === 'run') return { ...state, paused: false };
  if (command.kind === 'pause') return { ...state, paused: true };
  return fail(`Unexpected command ${command.kind}`);
}
function act(state: State, action: string, role: ClockRole = 'owner'): State {
  if (action === 'load') return { paused: false, playbackRate: 1 }; // OnLoad starts the 100 ms timer: Normal.
  if (action === 'tbTimer') return apply(state, { kind: state.paused ? 'run' : 'pause' }); // toggleClock
  const item = clockMenu.find(i => i.source === action) ?? fail(`No port item for ${action}`);
  return clockCommands(item, state, role).reduce(apply, state);
}

Deno.test('every source clock item has a port item at its P9-02 rate, Fastest at the P9-D004 preset', () => {
  const cases = fixtures.groups.clockMenu.cases as Case[];
  for (const c of cases) {
    const last = c.input.actions.at(-1)!;
    if (!/^menuItem_ClockGo\d$/.test(last)) continue;
    const item = clockMenu.find(i => i.source === last) ?? fail(`Missing ${last}`);
    if (item.kind !== 'rate') fail(`${last} is not a speed`);
    const expected = c.expected.adapted?.rate ?? c.expected.source.portRateEquivalent;
    same(item.rate, rational(String(expected)), `${c.id} rate`);
  }
  same(clockMenu.map(i => i.source).filter(s => s.startsWith('menuItem_')),
    ['menuItem_ClockStop', 'menuItem_ClockGo1', 'menuItem_ClockGo2', 'menuItem_ClockGo3', 'menuItem_ClockGo4'], 'source order');
  const rates = clockMenu.flatMap(i => i.kind === 'rate' ? [i.rate] : []);
  same(rates, [...rates].sort((a, b) => a - b), 'rates ascend');
  same(rates, schema.$defs.PlaybackRate.enum, 'menu rates equal the wire enum');
  for (const item of clockMenu) if (!messages.en[item.labelKey]?.trim() || !messages.ja[item.labelKey]?.trim()) fail(`Missing label ${item.labelKey}`);
  same(['pause', 'gameSpeedSlow', 'gameSpeedNormal', 'gameSpeedFast', 'gameSpeedFastest'].map(k => messages.ja[k as keyof typeof messages.ja]),
    ['一時停止', 'ゆっくり', '普通', '高速', '最高速'], 'JA labels follow the source items');
});

Deno.test('menu and toolbar sequences reach the P9-02 running state, rate and checked item', () => {
  for (const c of fixtures.groups.clockMenu.cases as Case[]) {
    const state = c.input.actions.reduce((s, a) => act(s, a), { paused: true, playbackRate: 1 });
    const source = c.expected.source, adapted = c.expected.adapted;
    if (c.classification === 'source-result') {
      same(!state.paused, source.enabled, `${c.id} running`);
      same(state.paused, source.toolbarPushed, `${c.id} toolbar pushed (updateClock)`);
      same([clockChecked(state)], source.checked, `${c.id} checked (clockMenuUpdater)`);
      if (source.portRateEquivalent) same(state.playbackRate, rational(String(source.portRateEquivalent)), `${c.id} rate`);
    } else {
      // Plan adaptations and the P9-F006 correction: the adapted output sits beside the source.
      same(!state.paused, adapted!.running, `${c.id} adapted running`);
      same(state.playbackRate, rational(String(adapted!.rate)), `${c.id} adapted rate`);
    }
  }
});

Deno.test('a speed resumes a paused clock; Operators pause and resume only at the confirmed rate; Observers change nothing', () => {
  const paused = { paused: true, playbackRate: 2 }, running = { paused: false, playbackRate: 2 };
  const item = (source: string) => clockMenu.find(i => i.source === source)!;
  same(clockCommands(item('menuItem_ClockGo1'), paused, 'owner'), [{ kind: 'setPlaybackRate', rate: 0.5 }, { kind: 'run' }], 'owner speed while paused');
  same(clockCommands(item('menuItem_ClockGo3'), paused, 'owner'), [{ kind: 'run' }], 'current speed while paused');
  same(clockCommands(item('menuItem_ClockGo3'), running, 'owner'), [], 'current speed while running');
  same(clockCommands(item('menuItem_ClockStop'), running, 'operator'), [{ kind: 'pause' }], 'operator pause');
  same(clockCommands(item('menuItem_ClockStop'), paused, 'operator'), [], 'pause while paused');
  same(clockCommands(item('menuItem_ClockGo3'), paused, 'operator'), [{ kind: 'run' }], 'operator resumes at the confirmed rate');
  same(clockCommands(item('menuItem_ClockGo4'), paused, 'operator'), [], 'operator cannot change the rate');
  same(clockMenu.filter(i => clockItemEnabled(i, running, 'operator')).map(i => i.source), ['menuItem_ClockStop', 'menuItem_ClockGo3'], 'operator items');
  same(clockMenu.filter(i => clockItemEnabled(i, running, 'observer')).length, 0, 'observer items');
  same(clockMenu.filter(i => clockItemEnabled(i, running, 'owner')).length, clockMenu.length, 'owner items');
  same([clockChecked(paused), clockChecked(running)], ['menuItem_ClockStop', 'menuItem_ClockGo3'], 'checked');
  same(clockRateLabel(8), 'gameSpeedFastest', 'button label');
});

Deno.test('the Japanese status clock is Time.displayString; English keeps its P1 wording', () => {
  const months = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  const minute = (at: string) => {
    const [, y, mo, d, h, mi] = /^Y(\d+)-(\d+)-(\d+) (\d+):(\d+)$/.exec(at)!.map(Number);
    const day = months.slice(0, mo - 1).reduce((a, b) => a + b, 0) + d - 1;
    return String(BigInt(y - 1) * 525600n + BigInt(day * 1440 + h * 60 + mi));
  };
  const cases = fixtures.groups.statusClock.cases as { id: string; input: { at: string }; expected: { source: { text: string } } }[];
  same(cases.length, 5, 'status cases');
  for (const c of cases) same(formatStatusClock(minute(c.input.at), 'ja'), c.expected.source.text, c.id);
  same(formatStatusClock(minute('Y1-04-01 08:00'), 'en'), 'Year 1 · 4/1 (Sat) 08:00', 'English');
});

Deno.test('the delivery record binds the clock menu the production model offers', () => {
  const record = (delivery.slices as Record<string, { clockMenu?: { source: string; rate: number | null }[] }>)['P9-04'] ?? fail('No P9-04 record');
  same(record.clockMenu!.map(i => [i.source, i.rate]), clockMenu.map(i => [i.source, i.kind === 'rate' ? i.rate : null]), 'clock menu = workflow-delivery.json');
});

Deno.test('protocol 18 snapshots carry Fastest (8); other rates are rejected', async () => {
  const snapshot = JSON.parse(await Deno.readTextFile(new URL('../../prototype/protocol/fixtures/snapshot-mixed.json', import.meta.url)));
  for (const rate of [0.125, 0.25, 0.5, 1, 2, 8]) same((parseMessage(JSON.stringify({ ...snapshot, playbackRate: rate })) as { playbackRate?: number }).playbackRate, rate, `rate ${rate}`);
  for (const rate of [0, 3, 4, 16]) {
    let refused = false;
    try { parseMessage(JSON.stringify({ ...snapshot, playbackRate: rate })); } catch { refused = true; }
    if (!refused) fail(`rate ${rate} accepted`);
  }
});
