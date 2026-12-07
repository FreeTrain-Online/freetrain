// P9-05: appearance modes against the literal P9-02 fixtures (appearanceState,
// appearanceSwitch) and the P9-05 delivery record.
import {
  appearanceKey, dayNightChoices, dayNightLabelKeys, latchSeason, loadAppearanceChoice, resolveAppearance, resolveAppearanceChoice,
  saveAppearanceChoice, seasonChoices, seasonLabelKeys, sourceSeason, type AppearanceChoice, type DayNightChoice, type SeasonChoice, type SeasonLatch,
} from '../src/lib/appearance.ts';
import { messages } from '../src/lib/localization.ts';
import fixtures from '../../doc/parity/workflow-fixtures.json' with { type: 'json' };
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };

const fail = (message: string): never => { throw new Error(message); };
const same = (a: unknown, b: unknown, message: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) fail(`${message}: ${JSON.stringify(a)} != ${JSON.stringify(b)}`); };
const months = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
/** "Y1-06-15 05:59" → absolute source minute (365-day years, day 0 = Y1-01-01). */
function minute(at: string): bigint {
  const [, y, mo, d, h, mi] = /^Y(\d+)-(\d\d)-(\d\d) (\d\d):(\d\d)$/.exec(at) ?? fail(`Bad time ${at}`);
  const day = (Number(y) - 1) * 365 + months.slice(0, Number(mo) - 1).reduce((a, b) => a + b, 0) + Number(d) - 1;
  return BigInt(day) * 1440n + BigInt(Number(h) * 60 + Number(mi));
}
const at = (m: bigint) => String(m);
const Cap = (s: string) => s[0].toUpperCase() + s.slice(1);
const mode: Record<string, DayNightChoice> = { AlignClock: 'followClock', AlwaysDay: 'alwaysDay', AlwaysNight: 'alwaysNight' };
const seasonChoice = (s: string): SeasonChoice => s === 'followCalendar' ? s : s.toLowerCase() as SeasonChoice;
type StateCase = { id: string; classification: string; input: { at?: string; mode?: string; months?: number[]; dayNight?: string; season?: string };
  expected: { source: Record<string, unknown>; adapted?: Record<string, unknown> } };
type Repaint = { at: string; reason: string; season: string; night: boolean };
type SwitchCase = { id: string; classification: string;
  input: { start: string; until: string; mode: string; changes: { at: string; mode: string }[]; freshPictures: string[]; seasonOverrides?: { at: string; season: string }[] };
  expected: { source: { repaints: Repaint[]; freshPictures?: unknown[] }; adapted?: { repaints: Repaint[] } } };

Deno.test('Follow and forced modes produce the P9-02 appearance states (useNightView, season)', () => {
  for (const c of fixtures.groups.appearanceState.cases as StateCase[]) {
    if (c.input.months) {
      same(c.input.months.map(m => Cap(sourceSeason(m))), c.expected.source.seasons, `${c.id} seasons`);
      continue;
    }
    const tick = at(minute(c.input.at!));
    const choice: AppearanceChoice = c.input.mode
      ? { dayNight: mode[c.input.mode], season: 'followCalendar' }
      : { dayNight: c.input.dayNight as DayNightChoice, season: seasonChoice(c.input.season!) };
    const shown = resolveAppearance(choice, tick, latchSeason(undefined, 'w', tick, choice));
    const expected = c.expected.adapted ?? c.expected.source;
    same(shown.night, expected.useNightView, `${c.id} useNightView`);
    same(Cap(shown.season), expected.season, `${c.id} season`);
  }
});

// Replays a fixture minute by minute, recording the shown variant whenever it changes or the
// source repaints. The port redraws on a change; a repaint that changes nothing is invisible.
function replay(c: SwitchCase, adapted: boolean) {
  const start = minute(c.input.start), until = minute(c.input.until);
  let choice: AppearanceChoice = { dayNight: mode[c.input.mode], season: 'followCalendar' };
  let latch: SeasonLatch | undefined, last = '';
  const shown: { at: string; season: string; night: boolean }[] = [];
  for (let m = start; m <= until; m++) {
    const change = c.input.changes.find(x => minute(x.at) === m);
    if (change) choice = { ...choice, dayNight: mode[change.mode] };
    const override = adapted ? c.input.seasonOverrides?.find(x => minute(x.at) === m) : undefined;
    if (override) choice = { ...choice, season: seasonChoice(override.season) };
    latch = latchSeason(latch, 'w', at(m), choice);
    const s = resolveAppearance(choice, at(m), latch), key = `${s.season}/${s.night}`;
    if (key !== last) shown.push({ at: String(m), season: Cap(s.season), night: s.night });
    last = key;
  }
  return shown;
}

Deno.test('the shown variant switches at the P9-02 repaint minutes: 06:00/18:00, a new season at 06:00 of day 1, choices at once', () => {
  for (const c of fixtures.groups.appearanceSwitch.cases as SwitchCase[]) {
    const expected = (c.expected.adapted ?? c.expected.source).repaints;
    // Visible changes are the repaints whose variant differs from the one before.
    const visible = expected.filter((r, i) => i === 0 || r.season !== expected[i - 1].season || r.night !== expected[i - 1].night)
      .map(r => ({ at: String(minute(r.at)), season: r.season, night: r.night }));
    same(replay(c, !!c.expected.adapted), visible, c.id);
  }
});

Deno.test('a mode change re-reads the calendar season (source PictureManager.reset), as does a new world', () => {
  const choice: AppearanceChoice = { dayNight: 'followClock', season: 'followCalendar' };
  const before = at(minute('Y1-02-28 17:00')), early = at(minute('Y1-03-01 03:00'));
  const latch = latchSeason(latchSeason(undefined, 'w', before, choice), 'w', early, choice);
  same(resolveAppearance(choice, early, latch).season, 'winter', 'Mar 1 03:00 still shows winter art');
  const night: AppearanceChoice = { ...choice, dayNight: 'alwaysNight' };
  same(resolveAppearance(night, early, latchSeason(latch, 'w', early, night)).season, 'spring', 'mode change repaints at once');
  same(resolveAppearance(choice, early, latchSeason(latch, 'other', early, choice)).season, 'spring', 'world replacement repaints');
  same(resolveAppearance(choice, early, latchSeason(undefined, 'w', early, choice)).season, 'spring', 'joining repaints (World.onNewWorld)');
  // Fast rates skip published minutes: a crossing is detected without landing on 06:00.
  const skipped = latchSeason(latch, 'w', at(minute('Y1-03-01 06:07')), choice);
  same(skipped.season, 'spring', 'crossing detected across skipped minutes');
});

Deno.test('choices persist per browser and fall back to Follow per field on a missing or invalid value', () => {
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => void store.set(k, v) };
  same(loadAppearanceChoice(storage), { dayNight: 'followClock', season: 'followCalendar' }, 'missing');
  same(saveAppearanceChoice({ dayNight: 'alwaysNight', season: 'winter' }, storage), true, 'saved');
  same(JSON.parse(store.get(appearanceKey)!), { dayNight: 'alwaysNight', season: 'winter' }, 'stored shape');
  same(loadAppearanceChoice(storage), { dayNight: 'alwaysNight', season: 'winter' }, 'reload');
  store.set(appearanceKey, '{"dayNight":"dusk","season":"summer"}');
  same(loadAppearanceChoice(storage), { dayNight: 'followClock', season: 'summer' }, 'invalid day/night');
  store.set(appearanceKey, '{"dayNight":"alwaysDay","season":"Winter"}');
  same(loadAppearanceChoice(storage), { dayNight: 'alwaysDay', season: 'followCalendar' }, 'invalid season');
  store.set(appearanceKey, 'not json');
  same(loadAppearanceChoice(storage), { dayNight: 'followClock', season: 'followCalendar' }, 'corrupt');
  same(resolveAppearanceChoice(null), { dayNight: 'followClock', season: 'followCalendar' }, 'null');
  const throwing = { getItem: () => { throw new Error('blocked'); }, setItem: () => { throw new Error('blocked'); } };
  same(loadAppearanceChoice(throwing), { dayNight: 'followClock', season: 'followCalendar' }, 'storage unavailable');
  same(saveAppearanceChoice({ dayNight: 'alwaysDay', season: 'spring' }, throwing), false, 'save unavailable');
});

Deno.test('EN/JA labels exist; JA follows the source tooltips; the delivery record names the choices', () => {
  for (const key of [...Object.values(dayNightLabelKeys), ...Object.values(seasonLabelKeys), 'dayNight', 'season'] as const)
    if (!messages.en[key]?.trim() || !messages.ja[key]?.trim()) fail(`Missing label ${key}`);
  same(dayNightChoices.map(c => messages.ja[dayNightLabelKeys[c]]), ['昼と夜', '常に昼', '常に夜'], 'JA day/night (viewDayAndNight/viewAlwaysDay/viewAlwaysNight)');
  const slice = (delivery.slices as Record<string, { choices?: { dayNight: string[]; season: string[] } }>)['P9-05'] ?? fail('P9-05 not in the delivery record');
  same(slice.choices, { dayNight: dayNightChoices, season: seasonChoices }, 'delivery record choices');
});
