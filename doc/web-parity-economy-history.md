# P8-07 daily and monthly history views — 4 December 2026

**Delivered at bundled browser/portable scope.** P8-07 ships ExAV's two sales
history windows, `HistoryViewDays` (月間売上履歴, the past 31 days) and
`HistoryViewMonths` (年間売上履歴, the past 12 months), reached from the sales
report's 過去30日/過去12ヶ月 launchers. Like the [P8-06 sales report](web-parity-economy-report.md),
they read the ledger P4–P8 already book into. They add no booking, timer, random
draw or saved state.

Inputs: the [P8-01 contract](web-parity-economy-contract.md) (operation `histories`;
ECON-D003/D004/D032), the [P8-02 fixtures](web-parity-economy-fixtures.md)
(`genres`, `recorders`, `reports`) and the P8-06 report.

## Contract: additive within protocol 15

| Contract | Change |
| --- | --- |
| Save | None. Save 13 is unchanged. |
| Protocol | Still **15**. `schema.json` gains `AccountHistoryReport`, `AccountGenreWindows` and `AccountWindows`; generated TypeScript is regenerated. The query is P8-06's `AccountReportQuery`. The new endpoint is the only producer, and old clients never call it. The P8-06 `AccountReport` is unchanged. |
| HTTP | `POST /api/economy/account-history`. Authorization, compatibility, size and error mapping match `/api/economy/accounts`. |

A sibling query was chosen over extending `AccountReport`, so the P8-06 contract
and its shared fixture stay as delivered. The fences are P8-06's, shared in one
session helper: a wrong epoch is `staleEpoch`, an expectation ahead of the session
is `staleRevision` (exact unless `latest`), and a world without a mixed session is
`operationUnavailable`.

`AccountHistoryReport` returns, for all five genres in registration order
(ECON-D002), `sales` and `expenditures` windows. It also returns `journalCursor`,
`observedRevision` and `observedMinute`. Each window is:

| Field | Source | Length |
| --- | --- | --- |
| `daysAgo` | `TransactionHistory.dayAgo.sales(i)` / `expenditures(i)` for `i < 31` | exactly 31 |
| `monthsAgo` | `monthAgo.sales(i)` / `expenditures(i)` for `i < 12` | exactly 12 |

Index 0 is one day (one month) ago. The recorder's 32nd/13th slots are kept by the
source but never displayed, so they stay server-side (P8-02 `hiddenDayAgo`/
`hiddenMonthAgo`). The observation is `ConstructionAccounts.HistoryAt(now)`;
rollover stays lazy and reading stores nothing (ECON-D030). Balance is the
client's difference (ECON-D003). Values are the canonical decimal `Counter` form.

## Browser workflow

**Launchers.** The sales report panel gains **Past 30 days** (過去30日) and **Past 12
months** (過去12ヶ月) buttons, the ports of the source context-menu items. Each
opens its history as a view of the same panel, titled **30-day sales history**
(月間売上履歴) or **12-month sales history** (年間売上履歴). The source opens a
separate window owned by the summary; the shell has one panel at a time.
**Back to sales report** (売上レポートに戻る), or Escape anywhere in the view,
closes the history and returns focus to its launcher, as closing the source child
window leaves the summary. Escape on the summary still closes the panel. Every
role can use the views, Observers included, and they never pause shared time.

**Mode.** A radio group (表示: 売上/経費/収支, Show: Sales/Expenses/Balance) is the
port of the source radio buttons. Opening a view selects Sales, as each source
window opens with Sales checked. Native radios give arrow-key selection.

**Table.** One row per closed day (`1日前`…`31日前`, "1 day ago"…) or month
(`1ヶ月前`…`12ヶ月前`) and one column per category. Amounts are raw signed ¥
values (ECON-D032), with negative balances marked. The source list view has genres
as rows and 31 or 12 day/month columns. The port transposes it so that a 352-px side
panel or a narrow sheet scrolls vertically, the usual direction. The period column
stays fixed while wide amounts scroll sideways, and on a wide panel the rows scroll
under their headings. This is a presentation change only:
every value is the source cell.

**Refreshing.** P8-06's refresh key (epoch, live journal cursor, game day, bank total)
drives the view, with one request in flight and one coalesced follow-up. The summary
fetches the report and a history view fetches the windows.

**Categories (ECON-D004, changed 27 December 2026).** Every history always shows all
five categories. Each source window has its own genre list, and the port kept one
per-browser list per view until the owner removed the editor
([report](web-parity-economy-report.md)). The histories have no help text either; the
player's manual describes them.

**Dispositions (ECON-D004, completed here).**
- **Font menu (フォント選択):** not shipped. Fonts are local presentation settings.
- **Graph item (グラフの表示, sales report):** not shipped; it has no handler. No chart is invented. The accessible table is the history presentation.
- **Close (閉じる) on all three windows:** dead in the source (no handler). The sales report's is the panel close control. A history's is Back/Escape.

## Verification

| Check | Result |
| --- | --- |
| `AccountHistoryTests` (4) | Every P8-02 `recorders` snapshot (31/12 windows, the hidden slots withheld even when non-zero) and every `reports` case's windows in its Sales/Expenditures/Balance mode, read through `SessionHost.AccountHistoryReport`. The shared fixture equals the session observation of `report-balance`. **Compaction:** 430 days × 22 ordered calls across all genres (9,460 entries) are compacted to the 8,192-entry window. Before and after a real Step over midnight, every window equals the uncompacted ledger's `HistoryAt`, with every day and month slot populated. Reopen is exact. Fences and read-only save bytes. |
| Shared contract fixture | `prototype/protocol/fixtures/account-history.json` (P8-02 `report-balance` at Y1-05-01 10:00) is written by the worksheet `tmp/p8-07-author-history-fixture.py`. The worksheet independently transliterates `TransactionHistory.Recorder` and checks each displayed balance window against P8-02 before writing. The fixture round-trips in C# `ContractTests` and validates in `contracts.test.mjs`. |
| Web unit (`account-history.test.ts`, 6) | P8-02 column counts and source mode order. Both `reports` cases at the shared instant in their mode, with every genre shown; balance = sales − expenditures. Parser order/length/fence/negative checks. Currency of a history by journal cursor and game day. Shell-model epoch fence. |
| Chromium (`account-history.spec.ts`) | A railway world carrying P8-02 `recorder-april-first` as railway sales and mirrored subsidiary expenses at Y2-03-31 23:59, with an EN Owner and a JA narrow touch Observer. Both views equal the 23:00 snapshot. One shell Step crosses midnight, the March month end and April 1, and both peers then equal the Y2-04-01 00:00 snapshot in every mode. Launcher/Back/Escape focus. JA keyboard radios and source labels. All five categories, narrow width, an Observer reload (reconnect) and a checkpoint restart. EN/JA screenshots. `account-summary.spec.ts` still passes with the shared Escape path. |

No new save/protocol version, limit, native/optional or P8-exit credit.
