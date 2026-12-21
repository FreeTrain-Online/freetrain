// P9-08 message system (P9-D005, P9-D017) and the news ticker (OWNER-NEWS-TICKER-2026-12-08).
//
// Source (stable ExAV core/framework/MainWindow.cs, ConfigDialog.cs, ErrorMessageBox*.cs, GlobalOptions.cs):
// - MainWindow.showError routes each error by GlobalOptions.showErrorMessageBox (default false): a modal
//   MessageBox with the Stop icon, or statusText = msg with the error icon plus MessageBeep(MB_ICONHAND).
// - statusText sets statusBarTime = Now + messageDisplayTime seconds (default 3, TrackBar 1..10); the
//   500 ms timerStatusBarUpdate clears the text and icon on the first tick where statusBarTime < Now,
//   so a message stays for (N, N + 0.5] seconds.
// - ConfigDialog.onRadioMsgStyle enables the display-time TrackBar only for the status-bar style.
// - Unhandled exceptions (Driver.threadExceptionHandler) always open ErrorMessageBox: "エラーが発生しました",
//   a read-only detail box with the message and every inner exception's stack, and OK.
// Port decisions:
// - P9-D005: the style is one local per-browser preference, never world state. "Message box" is a
//   persistent, non-modal message that needs dismissal. The port never pauses shared time or takes
//   focus for it (adapted from the modal MessageBox, P9-08-A01).
// - OWNER-MESSAGE-TICKER-2026-12-08: ExAV's status-bar style became "Show in the news ticker". The timed
//   status line, its display time (msgStatusLength, 1..10 s) and the 500 ms clearing tick are gone: such
//   messages are the ticker's latest line until a newer one replaces it, with no fallback when the ticker
//   is hidden. A stored "status" style reads as "ticker"; a stored display time is ignored. Screen readers
//   still hear each of them once from a visually hidden live region (announcement).
// - P9-D017: silent in both styles. The error icon and a screen-reader announcement carry the cue;
//   ExAV's MessageBeep is an OS sound and is not reproduced.
// - OWNER-NEWS-TICKER-2026-12-08 (a port addition; ExAV has no message history): a local, default-on
//   ticker beside the map controls shows the latest message and expands to a scrollable log.

export type MessageStyle = 'ticker' | 'box';
export interface MessagePreferences { style: MessageStyle; ticker: boolean }
export const messagePreferencesKey = 'freetrain-online.messages.v1';
export const defaultMessagePreferences: MessagePreferences = { style: 'ticker', ticker: true };
/** Ticker history kept in memory; older entries drop off the end. */
export const historyLimit = 200;
/** Undismissed persistent messages shown at once; older ones stay in the ticker history. */
export const boxLimit = 4;

/** Each field falls back to its default on its own when missing or invalid; the former "status" style is "ticker". */
export function resolveMessagePreferences(value: unknown): MessagePreferences {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof MessagePreferences, unknown>>;
  return {
    style: v.style === 'box' ? 'box' : defaultMessagePreferences.style,
    ticker: typeof v.ticker === 'boolean' ? v.ticker : defaultMessagePreferences.ticker,
  };
}
export function loadMessagePreferences(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): MessagePreferences {
  try { return resolveMessagePreferences(JSON.parse(storage?.getItem(messagePreferencesKey) ?? 'null')); } catch { return { ...defaultMessagePreferences }; }
}
export function saveMessagePreferences(value: MessagePreferences, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(messagePreferencesKey, JSON.stringify(resolveMessagePreferences(value))); return true; } catch { return false; /* Optional local presentation. */ }
}

/** error: a rejection or failure (error icon); notice: news from shared state; info: progress/confirmation. */
export type MessageKind = 'error' | 'notice' | 'info';
/** Where a message came from. `client` is an unexpected browser error (ErrorMessageBox); `server` reports server health (checkpoints). */
export type MessageSource = 'command' | 'connection' | 'economy' | 'clock' | 'client' | 'server';
export interface MessageInput<Text> {
  kind: MessageKind;
  source: MessageSource;
  text: Text;
  /** Absolute game minute when it was posted, for the ticker's time stamp. */
  gameMinute?: string;
  /** Technical details (an exception's message and stack) for the error report. */
  details?: string;
  /** The message has its own approved presentation (P8 notices, the halt chip): history only. */
  historyOnly?: boolean;
}
export interface Message<Text> extends MessageInput<Text> { id: number; postedAt: number }
export interface MessageState<Text> {
  /** Newest first; the first is the ticker's collapsed line. */
  history: Message<Text>[];
  /** The newest message without a presentation of its own, for the hidden live region. */
  announcement?: Message<Text>;
  /** Persistent messages awaiting dismissal, oldest first. */
  boxes: Message<Text>[];
  next: number;
}
export function emptyMessages<Text>(): MessageState<Text> { return { history: [], boxes: [], next: 1 }; }

/**
 * Route one message. Every message becomes the ticker's latest line. Errors follow the style preference
 * (the ticker alone, or also a persistent box); unexpected client errors are always persistent, as
 * ErrorMessageBox is. Messages with no box and no presentation of their own are announced.
 */
export function postMessage<Text>(state: MessageState<Text>, input: MessageInput<Text>, preferences: MessagePreferences, now: number): MessageState<Text> {
  const message: Message<Text> = { ...input, id: state.next, postedAt: now };
  const history = [message, ...state.history].slice(0, historyLimit);
  const next = { ...state, history, next: state.next + 1 };
  if (input.historyOnly) return next;
  const persistent = input.kind === 'error' && (input.source === 'client' || preferences.style === 'box');
  if (persistent) return { ...next, boxes: [...state.boxes, message].slice(-historyLimit) };
  return { ...next, announcement: message };
}
/** A new command clears the announcement so that a repeat of the same message is heard again. */
export function clearAnnouncement<Text>(state: MessageState<Text>): MessageState<Text> {
  return state.announcement ? { ...state, announcement: undefined } : state;
}
export function dismissMessage<Text>(state: MessageState<Text>, id: number): MessageState<Text> {
  return { ...state, boxes: state.boxes.filter(m => m.id !== id) };
}
/** The boxes on screen: the newest `boxLimit`, oldest first. */
export function visibleBoxes<Text>(state: MessageState<Text>): Message<Text>[] { return state.boxes.slice(-boxLimit); }

/** Command feedback codes that are not rejections, and post no message. */
const progress = new Set(['idle', 'waiting', 'accepted']);
export function isRejection(feedback: string): boolean { return !progress.has(feedback); }

/** One ticker line: "[game time] text". */
export function tickerLine(text: string, time: string | undefined): string { return time ? `[${time}] ${text}` : text; }
/** The expanded ticker's text, newest first, one message per line. */
export function tickerLog(lines: readonly string[]): string { return lines.join('\n'); }

/** Text of an unexpected error: ErrorMessageBox's message, stack and inner exceptions (Error.cause). */
export function errorDetails(error: unknown): string {
  const parts: string[] = [];
  let current: unknown = error;
  for (let depth = 0; current !== undefined && current !== null && depth < 8; depth++) {
    if (current instanceof Error) {
      parts.push(current.stack && current.stack.includes(current.message) ? current.stack : `${current.name}: ${current.message}${current.stack ? `\n${current.stack}` : ''}`);
      current = (current as { cause?: unknown }).cause;
    } else { parts.push(typeof current === 'string' ? current : safeJson(current)); break; }
  }
  return parts.join('\n');
}
function safeJson(value: unknown): string { try { return JSON.stringify(value) ?? String(value); } catch { return String(value); } }

export interface ReportIdentity {
  app: string; build: string; protocol: number; locale: string; userAgent: string;
  contentSet?: string; packs?: readonly string[]; worldEpoch?: string; revision?: string; ruleset?: string; role?: string; gameTime?: string;
}
export interface ReportLabels {
  title: string; build: string; protocol: string; contentSet: string; packs: string; world: string; role: string;
  gameTime: string; locale: string; browser: string; reported: string; error: string; recent: string; steps: string; none: string;
}
/**
 * The copyable bug report (MAN-O11/W12): build and content-set identity, the error's details,
 * the recent messages as reproduction hints, and a prompt for the steps. ExAV wrote errorreport_*.log
 * and an errordata_*.ftgt save beside the executable; the browser copies text instead, and the
 * report never carries the world itself or raw server internals.
 */
export function errorReport(identity: ReportIdentity, labels: ReportLabels, options: { details?: string; message?: string; recent: readonly string[]; reportedAt: Date }): string {
  const value = (v: string | undefined) => v === undefined || v === '' ? labels.none : v;
  const lines = [
    `${identity.app} — ${labels.title}`,
    `${labels.reported}: ${options.reportedAt.toISOString()}`,
    `${labels.build}: ${identity.build}`,
    `${labels.protocol}: ${identity.protocol}`,
    `${labels.contentSet}: ${value(identity.contentSet)}`,
    `${labels.packs}: ${identity.packs?.length ? identity.packs.join(', ') : labels.none}`,
    `${labels.world}: ${identity.worldEpoch ? `${identity.worldEpoch} · ${value(identity.revision)} · ${value(identity.ruleset)}` : labels.none}`,
    `${labels.role}: ${value(identity.role)}`,
    `${labels.gameTime}: ${value(identity.gameTime)}`,
    `${labels.locale}: ${identity.locale}`,
    `${labels.browser}: ${identity.userAgent}`,
    '',
    `${labels.error}:`,
    options.message ? options.message : labels.none,
    ...(options.details ? [options.details] : []),
    '',
    `${labels.recent}:`,
    ...(options.recent.length ? options.recent : [labels.none]),
    '',
    `${labels.steps}:`,
    '',
  ];
  return lines.join('\n');
}

/**
 * A repeat of the newest message from the same source within `windowMs` (a looping client error). The
 * text decides; stacks of the same failure can differ between call sites and are not compared.
 */
export function repeatsLatest<Text>(state: MessageState<Text>, input: Pick<MessageInput<Text>, 'source'> & { key: string }, keyOf: (m: Message<Text>) => string, now: number, windowMs = 5000): boolean {
  const latest = state.history.find(m => m.source === input.source);
  return !!latest && now - latest.postedAt < windowMs && keyOf(latest) === input.key;
}
