// P9-04: ExAV's Time toolbar button (MainWindow tbTimer, 時間) and its clock drop-down
// (menuItem_ClockStop, menuItem_ClockGo1..4), mapped onto the shared, confirmed clock.
//
// Source behaviour (MainWindow.cs): the button toggles the timer (toggleClock) and shows
// pushed while stopped (updateClock). Each speed item sets the timer interval and starts
// it, so choosing a speed also resumes a stopped clock; 一時停止 stops it. Exactly one item
// is checked: 一時停止 while stopped, otherwise the running speed (clockMenuUpdater).
// Slow/Normal/Fast are 200/100/50 ms per two minutes = 0.5×/1×/2× of the port's 50 ms
// minute. Fastest's CPU-bound 1 ms loop is the fixed 8× preset (P9-D004).
// Kept free of runtime imports so browser specs can read the drop-down; the status clock
// (formatStatusClock) lives in game-time.ts.
import type { CommandPayload, PlaybackRate, Snapshot } from '../generated/contracts.ts';
import type { Messages } from './localization.ts';

export type ClockSource = 'menuItem_ClockStop' | 'menuItem_ClockGo1' | 'menuItem_ClockGo2' | 'menuItem_ClockGo3' | 'menuItem_ClockGo4'
  | 'port:viewing-slowest' | 'port:viewing-slower';
export type ClockItem =
  | { source: ClockSource; kind: 'pause'; labelKey: keyof Messages }
  | { source: ClockSource; kind: 'rate'; rate: PlaybackRate; labelKey: keyof Messages };
export type ClockRole = 'owner' | 'operator' | 'observer';

// Source order, with the two STRETCH-SMOOTH-TRAINS viewing presets (port additions)
// placed by rate between 一時停止 and ゆっくり.
export const clockMenu: readonly ClockItem[] = [
  { source: 'menuItem_ClockStop', kind: 'pause', labelKey: 'pause' },
  { source: 'port:viewing-slowest', kind: 'rate', rate: 0.125, labelKey: 'gameSpeedSlowest' },
  { source: 'port:viewing-slower', kind: 'rate', rate: 0.25, labelKey: 'gameSpeedSlower' },
  { source: 'menuItem_ClockGo1', kind: 'rate', rate: 0.5, labelKey: 'gameSpeedSlow' },
  { source: 'menuItem_ClockGo2', kind: 'rate', rate: 1, labelKey: 'gameSpeedNormal' },
  { source: 'menuItem_ClockGo3', kind: 'rate', rate: 2, labelKey: 'gameSpeedFast' },
  { source: 'menuItem_ClockGo4', kind: 'rate', rate: 8, labelKey: 'gameSpeedFastest' },
];

const rateItem = (rate: number) => clockMenu.find(item => item.kind === 'rate' && item.rate === rate);
export const clockRateLabel = (rate: number | undefined): keyof Messages => (rateItem(rate ?? 1) ?? rateItem(1)!).labelKey;
export const clockRateText = (rate: number) => `${rate}×`;

// clockMenuUpdater: 一時停止 while stopped, otherwise the item of the confirmed rate.
export function clockChecked(read: Pick<Snapshot, 'paused' | 'playbackRate'>): ClockSource {
  return read.paused ? 'menuItem_ClockStop' : (rateItem(read.playbackRate ?? 1) ?? rateItem(1)!).source;
}

// Rates are Owner-only (P9-D004); Operators may still pause, and resume at the
// confirmed rate. Observers change nothing.
export function clockItemEnabled(item: ClockItem, read: Pick<Snapshot, 'paused' | 'playbackRate'>, role: ClockRole | undefined): boolean {
  if (role !== 'owner' && role !== 'operator') return false;
  if (item.kind === 'pause') return true;
  return role === 'owner' || item.rate === (read.playbackRate ?? 1);
}

// The confirmed commands an item sends, in FIFO order. A speed item resumes a
// paused clock (timer.Start()); the rate is kept across pause and resume, which
// corrects ExAV's 9,999 ms Stop sentinel (P9-F006).
export function clockCommands(item: ClockItem, read: Pick<Snapshot, 'paused' | 'playbackRate'>, role: ClockRole | undefined): CommandPayload[] {
  if (!clockItemEnabled(item, read, role)) return [];
  if (item.kind === 'pause') return read.paused ? [] : [{ kind: 'pause' }];
  const commands: CommandPayload[] = [];
  if (item.rate !== (read.playbackRate ?? 1)) commands.push({ kind: 'setPlaybackRate', rate: item.rate });
  if (read.paused) commands.push({ kind: 'run' });
  return commands;
}
