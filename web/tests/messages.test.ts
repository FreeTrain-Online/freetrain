// P9-08 message system (P9-D005, P9-D017), error report (MAN-O11/W12) and news ticker
// (OWNER-NEWS-TICKER-2026-12-08), checked against the P9-02 message and option fixtures.
import assert from 'node:assert/strict';
import {
  boxLimit, defaultMessagePreferences, dismissMessage, emptyMessages, errorDetails, errorReport, historyLimit, isRejection,
  loadMessagePreferences, messagePreferencesKey, postMessage, repeatsLatest, resolveMessagePreferences, saveMessagePreferences,
  clearAnnouncement, tickerLine, tickerLog, visibleBoxes,
  type MessageInput, type MessagePreferences, type MessageState,
} from '../src/lib/messages.ts';
import en from '../src/locales/en/app.json' with { type: 'json' };
import ja from '../src/locales/ja/app.json' with { type: 'json' };

type Case = { id: string; classification: string; input: Record<string, unknown>; expected: { source?: Record<string, unknown>; adapted?: Record<string, unknown> } };
const fixtures = JSON.parse(await Deno.readTextFile(new URL('../../doc/parity/workflow-fixtures.json', import.meta.url)));
const group = (name: string): Case[] => fixtures.groups[name].cases ?? fixtures.groups[name];
const messageCases = group('messages'), optionCases = group('options');
const byId = (cases: Case[], id: string) => cases.find(c => c.id === id)!;
const ticker: MessagePreferences = { ...defaultMessagePreferences };
const box: MessagePreferences = { ...defaultMessagePreferences, style: 'box' };
const error = (text = 'rejected', source: MessageInput<string>['source'] = 'command'): MessageInput<string> => ({ kind: 'error', source, text });

Deno.test('the timed status line is retired: the fixtures still describe the source, and the port keeps no timer (OWNER-MESSAGE-TICKER-2026-12-08)', () => {
  // ExAV cleared statusText on the first 500 ms tick strictly after the display time; the P9-02 fixtures
  // record that source behaviour. The port shows such messages as the ticker's latest line instead, so
  // nothing expires: a message stays until a newer one replaces it.
  assert.equal(messageCases.filter(c => c.id.startsWith('msg-')).length, 5);
  let state = postMessage(emptyMessages<string>(), error('first'), ticker, 0);
  assert.equal(state.history[0]?.text, 'first');
  assert.equal(state.announcement?.text, 'first');
  state = postMessage(state, error('replacement'), ticker, 60_000_000);
  assert.equal(state.history[0]?.text, 'replacement');
  assert.deepEqual(state.history.map(m => m.text), ['replacement', 'first']);
  assert.equal(clearAnnouncement(state).announcement, undefined, 'a new command clears the announcement');
  assert.equal(clearAnnouncement(state).history[0]?.text, 'replacement', 'but the ticker keeps its latest line');
});

Deno.test('the persistent plan mode matches its fixture, and both styles are silent and never pause time', () => {
  let state = postMessage(emptyMessages<string>(), error(), box, 0);
  assert.equal(byId(messageCases, 'plan-persistent-message').expected.adapted!.dismissal, 'explicit');
  assert.deepEqual(state.boxes.map(m => m.text), ['rejected']);
  assert.equal(state.announcement, undefined, 'a box is its own alert');
  assert.equal(state.history[0]?.text, 'rejected', 'the ticker shows it too');
  state = dismissMessage(state, state.boxes[0].id);
  assert.deepEqual(state.boxes, []);
  assert.deepEqual(state.history.map(m => m.text), ['rejected'], 'dismissal keeps the ticker history');
  for (const id of ['error-status-mode', 'error-box-mode']) {
    const adapted = byId(messageCases, id).expected.adapted!;
    assert.deepEqual([adapted.audibleCue, adapted.announcement, adapted.pausesSharedClock], [null, true, false], id);
  }
  assert.equal(byId(messageCases, 'error-box-mode').expected.adapted!.presentation, 'persistent');
});

Deno.test('errors follow the style; client errors are always persistent; every message is the ticker\'s latest line', () => {
  let state = postMessage(emptyMessages<string>(), error('ticker error'), ticker, 0);
  assert.equal(state.history[0]?.text, 'ticker error');
  assert.equal(state.announcement?.text, 'ticker error');
  assert.deepEqual(state.boxes, []);
  state = postMessage(state, error('box error'), box, 10);
  assert.equal(state.history[0]?.text, 'box error');
  assert.equal(state.announcement?.text, 'ticker error', 'a persistent error is announced by its own alert');
  assert.deepEqual(state.boxes.map(m => m.text), ['box error']);
  state = postMessage(state, { ...error('crash', 'client'), details: 'Error: crash\n at x' }, ticker, 20);
  assert.deepEqual(state.boxes.map(m => m.text), ['box error', 'crash'], 'ErrorMessageBox ignores showErrorMessageBox');
  state = postMessage(state, { kind: 'info', source: 'command', text: 'progress' }, box, 30);
  assert.equal(state.history[0]?.text, 'progress');
  assert.equal(state.announcement?.text, 'progress');
  state = postMessage(state, { kind: 'notice', source: 'economy', text: 'loan due', historyOnly: true }, ticker, 40);
  assert.equal(state.history[0]?.text, 'loan due');
  assert.equal(state.announcement?.text, 'progress', 'P8 notices keep their own presentation');
  assert.deepEqual(state.history.map(m => m.text), ['loan due', 'progress', 'crash', 'box error', 'ticker error'], 'newest first');
  assert.deepEqual(state.history.map(m => m.id), [5, 4, 3, 2, 1]);
});

Deno.test('no rejection is lost: history is capped generously and boxes beyond the visible four stay queued', () => {
  let state: MessageState<string> = emptyMessages();
  for (let i = 0; i < historyLimit + 5; i++) state = postMessage(state, error(`e${i}`), box, i);
  assert.equal(state.history.length, historyLimit);
  assert.equal(state.history[0].text, `e${historyLimit + 4}`);
  assert.equal(state.boxes.length, historyLimit, 'undismissed boxes are bounded like the history');
  assert.deepEqual(visibleBoxes(state).map(m => m.text), Array.from({ length: boxLimit }, (_, i) => `e${historyLimit + 1 + i}`));
  for (const m of visibleBoxes(state)) state = dismissMessage(state, m.id);
  assert.deepEqual(visibleBoxes(state).map(m => m.text), Array.from({ length: boxLimit }, (_, i) => `e${historyLimit - 3 + i}`), 'older messages surface after dismissal');
  for (const code of ['invalidInput', 'staleRevision', 'unavailable', 'unresolved', 'leaveFailed']) assert.equal(isRejection(code), true, code);
  for (const code of ['idle', 'waiting', 'accepted']) assert.equal(isRejection(code), false, code);
});

Deno.test('the local preference: defaults, per-field fallback, and the retired status style and display time', () => {
  const style = byId(optionCases, 'opt-show-error-message-box').expected;
  assert.equal(style.source!.default, false);
  assert.equal(style.adapted!.default, 'timed');
  assert.equal(defaultMessagePreferences.style, 'ticker', 'the source default (not a message box) is the news ticker');
  assert.equal(resolveMessagePreferences({ style: 'status' }).style, 'ticker', 'a stored status-bar style reads as the ticker');
  assert.equal('displayTime' in resolveMessagePreferences({ displayTime: 7 }), false, 'a stored display time is ignored');
  assert.deepEqual(resolveMessagePreferences({ style: 'box', displayTime: 2.5, ticker: 'yes' }), { style: 'box', ticker: true });
  assert.deepEqual(resolveMessagePreferences('garbage'), defaultMessagePreferences);
  assert.equal(defaultMessagePreferences.ticker, true, 'the news ticker is shown by default');
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assert.equal(saveMessagePreferences({ style: 'box', ticker: false }, storage), true);
  assert.deepEqual(JSON.parse(store.get(messagePreferencesKey)!), { style: 'box', ticker: false });
  assert.deepEqual(loadMessagePreferences(storage), { style: 'box', ticker: false });
  store.set(messagePreferencesKey, '{not json');
  assert.deepEqual(loadMessagePreferences(storage), defaultMessagePreferences);
  const failing = { getItem: () => { throw new Error('denied'); }, setItem: () => { throw new Error('denied'); } };
  assert.deepEqual(loadMessagePreferences(failing), defaultMessagePreferences);
  assert.equal(saveMessagePreferences(defaultMessagePreferences, failing), false);
});

Deno.test('error details follow ErrorMessageBox: message, stack and every inner exception', () => {
  const inner = new Error('inner failure');
  const outer = new Error('outer failure', { cause: inner });
  const details = errorDetails(outer);
  assert.ok(details.indexOf('outer failure') < details.indexOf('inner failure'));
  assert.ok(details.includes('messages.test.ts'), 'stack frames are kept');
  assert.equal(errorDetails('plain'), 'plain');
  assert.equal(errorDetails({ code: 7 }), '{"code":7}');
  const loop: Error & { cause?: unknown } = new Error('loop'); loop.cause = loop;
  assert.equal(errorDetails(loop).split('loop').length - 1 <= 16, true, 'a cyclic cause chain ends (ExAV 2009.05.06 fix)');
});

Deno.test('the copyable report names build, protocol, content set and recent messages, in EN and JA', () => {
  for (const t of [en, ja]) {
    const labels = { title: t.reportTitle, build: t.reportBuild, protocol: t.reportProtocol, contentSet: t.reportContentSet, packs: t.reportPacks, world: t.reportWorld,
      role: t.reportRole, gameTime: t.reportGameTime, locale: t.reportLocale, browser: t.reportBrowser, reported: t.reportReported, error: t.reportError,
      recent: t.reportRecent, steps: t.reportSteps, none: t.reportNone };
    const report = errorReport({ app: 'FreeTrain Online', build: 'abc123', protocol: 18, locale: 'en', userAgent: 'UA/1', contentSet: 'set-hash', packs: ['base', 'optional'],
      worldEpoch: 'epoch-1', revision: 'r9', ruleset: 'mixed', role: 'owner', gameTime: '1年4月1日' }, labels,
      { message: 'boom', details: 'Error: boom\n at here', recent: ['[t] second', '[t] first'], reportedAt: new Date('2026-12-08T10:00:00Z') });
    for (const part of ['abc123', `${t.reportProtocol}: 18`, 'set-hash', 'base, optional', 'epoch-1 · r9 · mixed', 'owner', 'UA/1', 'boom', 'Error: boom', '[t] second\n[t] first', t.reportSteps, '2026-12-08T10:00:00.000Z'])
      assert.ok(report.includes(part), part);
    const bare = errorReport({ app: 'A', build: 'development', protocol: 18, locale: 'ja', userAgent: 'UA' }, labels, { recent: [], reportedAt: new Date(0) });
    assert.ok(bare.includes(`${t.reportContentSet}: ${t.reportNone}`));
    assert.ok(bare.includes(`${t.reportRecent}:\n${t.reportNone}`));
  }
});

Deno.test('ticker lines and log: one latest line, the log newest first; looping client errors collapse', () => {
  assert.equal(tickerLine('Track cannot be placed here.', '1年4月1日(土)  8時00分'), '[1年4月1日(土)  8時00分] Track cannot be placed here.');
  assert.equal(tickerLine('Connection unavailable.', undefined), 'Connection unavailable.');
  assert.equal(tickerLog(['newest', 'older']), 'newest\nolder');
  let state = postMessage(emptyMessages<string>(), { ...error('boom', 'client'), details: 'd' }, ticker, 1000);
  const key = (m: { text: string }) => m.text;
  assert.equal(repeatsLatest(state, { source: 'client', key: 'boom' }, key, 2000), true);
  assert.equal(repeatsLatest(state, { source: 'client', key: 'boom' }, key, 7000), false);
  assert.equal(repeatsLatest(state, { source: 'client', key: 'other' }, key, 2000), false);
  state = postMessage(state, error('rejected'), ticker, 1500);
  assert.equal(repeatsLatest(state, { source: 'client', key: 'boom' }, key, 2000), true, 'other sources do not interrupt the comparison');
});
