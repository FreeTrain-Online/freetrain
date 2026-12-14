// P9-05 appearance modes (P9-D003, P9-D016; OWNER-APPEARANCE-2026-12-06).
// Local, per-browser presentation: never world state, never sent to the server.
//
// Source (ExAV core/views/GlobalViewOptions.cs, core/world/Time.cs, core/world/Clock.cs):
// - NightSpriteMode { AlignClock, AlwaysDay, AlwaysNight }; useNightView is
//   dayOrNight==Night under AlignClock, else the forced mode.
// - Time.dayOrNight: DayTime when 6 <= hour < 18.
// - Time.season = ((month+9)%12)/3 over Season { Spring, Summer, Autumn, Winter }.
// - Pictures reload only at a repaint: the exact 06:00/18:00 tick, world creation and
//   a mode change (PictureManager.reset). A new season's art therefore appears at the
//   06:00 repaint of its first day (P9-D016), not at midnight.
// Adaptation: ExAV saves nightSpriteMode with the World; the port keeps both choices
// in localStorage (P9-05-A01), and adds a season override ExAV lacks (P9-05-A02).
import { gameDate } from './game-time.ts';

export type Season = 'spring' | 'summer' | 'autumn' | 'winter';
export type DayNightChoice = 'followClock' | 'alwaysDay' | 'alwaysNight';
export type SeasonChoice = 'followCalendar' | Season;
export interface AppearanceChoice { dayNight: DayNightChoice; season: SeasonChoice }
export interface Appearance { season: Season; night: boolean }

export const seasons: readonly Season[] = ['spring', 'summer', 'autumn', 'winter']; // Season enum order
export const dayNightChoices: readonly DayNightChoice[] = ['followClock', 'alwaysDay', 'alwaysNight'];
export const seasonChoices: readonly SeasonChoice[] = ['followCalendar', ...seasons];
// Locale keys for the Display panel choices (source tooltips 昼と夜 / 常に昼 / 常に夜).
export const dayNightLabelKeys = { followClock: 'dayNightFollowClock', alwaysDay: 'dayNightAlwaysDay', alwaysNight: 'dayNightAlwaysNight' } as const;
export const seasonLabelKeys = { followCalendar: 'seasonFollowCalendar', spring: 'seasonSpring', summer: 'seasonSummer', autumn: 'seasonAutumn', winter: 'seasonWinter' } as const;
export const defaultAppearanceChoice: AppearanceChoice = { dayNight: 'followClock', season: 'followCalendar' };
export const appearanceKey = 'freetrain-online.appearance.v1';
/** Presentation outside a live world (demo scene, previews before joining). */
export const neutralAppearance: Appearance = { season: 'spring', night: false };

/** Each field falls back to Follow on its own when missing or invalid. */
export function resolveAppearanceChoice(value: unknown): AppearanceChoice {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof AppearanceChoice, unknown>>;
  return {
    dayNight: dayNightChoices.includes(v.dayNight as DayNightChoice) ? v.dayNight as DayNightChoice : 'followClock',
    season: seasonChoices.includes(v.season as SeasonChoice) ? v.season as SeasonChoice : 'followCalendar',
  };
}
export function loadAppearanceChoice(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): AppearanceChoice {
  try { return resolveAppearanceChoice(JSON.parse(storage?.getItem(appearanceKey) ?? 'null')); } catch { return { ...defaultAppearanceChoice }; }
}
export function saveAppearanceChoice(value: AppearanceChoice, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(appearanceKey, JSON.stringify(resolveAppearanceChoice(value))); return true; } catch { return false; /* Optional local presentation. */ }
}

/** Time.season: ((month+9)%12)/3, month 1–12. */
export function sourceSeason(month: number): Season { return seasons[Math.floor(((month + 9) % 12) / 3)]; }
/** Time.dayOrNight: night unless 6 <= hour < 18. */
export function isNightHour(hour: number): boolean { return hour < 6 || hour >= 18; }
/** Index of the 12-hour window that starts at each 06:00/18:00 repaint (Clock.tick). */
export function repaintWindow(absoluteMinute: string): bigint { return (BigInt(absoluteMinute) + 360n) / 720n; }

/**
 * The season shown under Follow calendar: the calendar season at the last repaint.
 * A repaint is a 06:00/18:00 crossing, a different world, or a choice change.
 * Published ticks may skip minutes at fast rates, so a crossing is any change of the
 * repaint window, not equality with 06:00.
 */
export interface SeasonLatch { world: string; window: bigint; season: Season; choice: string }
export function latchSeason(latch: SeasonLatch | undefined, world: string, tick: string, choice: AppearanceChoice): SeasonLatch {
  const window = repaintWindow(tick), key = `${choice.dayNight}/${choice.season}`;
  if (latch && latch.world === world && latch.choice === key) {
    if (latch.window === window) return latch;
    // Clock repaint: the art reloads at the window's own 06:00/18:00 minute.
    return { world, window, season: sourceSeason(gameDate(window > 0n ? String(window * 720n - 360n) : tick).month), choice: key };
  }
  // World creation/replacement, joining or a choice change: repaint now.
  return { world, window, season: sourceSeason(gameDate(tick).month), choice: key };
}

/** The art variant a choice produces at a minute (useNightView and the latched season). */
export function resolveAppearance(choice: AppearanceChoice, tick: string, latch: SeasonLatch): Appearance {
  const night = choice.dayNight === 'followClock' ? isNightHour(gameDate(tick).hour) : choice.dayNight === 'alwaysNight';
  return { night, season: choice.season === 'followCalendar' ? latch.season : choice.season };
}
