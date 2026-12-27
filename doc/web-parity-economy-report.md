# P8-06 account summary report — 4 December 2026

**Delivered at bundled browser/portable scope.** P8-06 ships the first playable
economy panel: ExAV's `AccountSummaryWindow` (売上レポート, "Sales report") with its
`GenreSelectorDialog` (removed on 27 December 2026). It reads the ledger P4–P8 already book into. It adds no
booking, timer, random draw or saved state. Daily and monthly histories are
[P8-07](web-parity-economy-history.md).
Bankruptcy settings are [P8-08](web-parity-economy-bankruptcy.md).

Inputs: the [P8-01 contract](web-parity-economy-contract.md) (operation `reports`;
ECON-D002/D003/D004/D005/D032), the [P8-02 fixtures](web-parity-economy-fixtures.md)
(`genres`, `recorders`, `reports`) and the [P8-05 transport](web-parity-economy-transport.md).

## Contract: additive within protocol 15

| Contract | Change |
| --- | --- |
| Save | None. Save 13 is unchanged. |
| Protocol | Still **15**. `schema.json` gains `AccountReportQuery`, `AccountReport`, `AccountGenreReport` and `AccountPeriods`, and generated TypeScript is regenerated. These are additive: the new endpoint is the only producer, and old clients never call it. |
| HTTP | `POST /api/economy/accounts`. It has the same authorization, compatibility, size and error mapping as `/api/economy/preview`. |

`AccountReportQuery` carries the expected world epoch, revision and minute, plus
`latest`, like station information. Without `latest`, the revision and minute must
match the session exactly. With `latest`, the observation may be newer but never
older. A wrong epoch is `staleEpoch`; an expectation ahead of the session is
`staleRevision`; a world without a mixed session is `operationUnavailable`.

`AccountReport` returns the following fields. Money uses canonical decimal strings.
- `cash`: the ledger's current cash.
- `debts`: the bank's outstanding-loan total (ECON-D005).
- `genres`: all five genres in registration order (ECON-D002). Each has `sales` and
  `expenditures` for the six source selectors.
- `journalCursor`: the sequence of the newest booking included.
- `observedRevision` and `observedMinute`.

| Tab (source) | Field | Source `TransactionHistory` value |
| --- | --- | --- |
| 今日 Today | `today` | `day` |
| 昨日 Yesterday | `yesterday` | `yesterday` |
| 今月 This month | `thisMonth` | `month` = day + the completed days of the month |
| 昨月 Last month | `lastMonth` | `lastmonth` |
| 今年 This year | `thisYear` | `year` = month + the completed months of the fiscal year |
| 昨年 Last year | `lastYear` | `lastyear` |

The server computes the report as `ConstructionAccounts.HistoryAt(now)`. Rollover
stays lazy: reading the report rolls the history forward in memory and stores
nothing (ECON-D030). The 31-day/12-month windows are not sent; P8-07 adds them.
Balance (`sales - expenditures`, possibly negative) is computed by the client, as
`GenreListItem.onUpdate` does (ECON-D003).

**ECON-D005 correction.** ExAV's 借入 line shows `AccountManager.totalDebts`, which
is always 0. No bundled caller constructs a core `Debt`, and `FloatingAsset`'s
`addDebt` call is commented out. The port shows `BankState.TotalDebt`; a world
without economy state shows 0. A code comment in
[AccountReportSession.cs](../src/FreeTrain.Online.Session/AccountReportSession.cs)
records the discrepancy. `TotalDebt` is the bank's running total, so the parser
accepts any Int64 and shows it raw. P8-11 settled ECON-Q001 as ECON-D035, but partial
repayments can still make the total negative.

## Browser workflow

**Opening the panel.** "Sales report" (売上レポート) is a new Game-menu panel,
[AccountSummary.svelte](../web/src/AccountSummary.svelte), registered as
`accounts` in [game-ui.ts](../web/src/lib/game-ui.ts). Every role can use it,
Observers included, and it never pauses shared time. Railway-only and city worlds
show the report. Reference and terrain worlds explain that it is unavailable.

**What it shows.** Since 27 December 2026 (owner direction) the panel follows the
source window's layout in the port's own style.
- Funds (資金) and Borrowings (借入) on one line, with the history launchers at its
  end (the source has them in its context menu).
- A ruled list with one row per category, always all five in registration order:
  category, sales, expenses and balance. Negative balances are marked.
- The six period tabs along the list's lower edge (`role=tablist`, roving tabindex,
  arrow/Home/End keys).
- The observation time. The panel has no help text; the player's manual explains the
  periods and what each category holds under City and economy → Read the accounts.

**Money format.** Amounts are raw signed values with locale digit grouping and a ¥
prefix (ECON-D032), for example `-¥250`.

**Refreshing.** The report is fetched again when the refresh key changes. The key is
the world epoch, the live `journalCursor` (any booking, including a peer's), the
game day (lazy rollover at midnight, month end and April 1) and the published bank
`totalDebt`. Only one request is in flight at a time. A key that changes while a
request is pending queues exactly one more request, so frequent fares cannot starve
the panel. A failure shows a Retry control.

**Categories (ECON-D004, changed 27 December 2026).** The source's 表示項目の編集
opens `GenreSelectorDialog`, and its default list is Rail, Road and Subsidiaries. The
port had the same editor as a per-browser preference. The owner removed it: every
category is always shown, so bank and stock bookings (Others) and the stadium's
(Soccer team) are visible without a setting. Lists saved under
`freetrain-online.accounts.*.v1` are ignored.

**Not shipped (ECON-D004).**
- 表示項目の編集 and its `GenreSelectorDialog` (see above).
- The font menu: local presentation settings already cover fonts.
- The unwired graph item: no chart is invented.
- The dead Close menu item: the panel has its own close control.
- The 過去30日/過去12ヶ月 history launchers: delivered by P8-07 ([daily and monthly histories](web-parity-economy-history.md)).

**World replacement.** Replacing the world resynchronizes the client, which closes
panels as before. Reopening re-keys the report on the new epoch.

## Fixes found while delivering

- **`investStadium` over the socket (P8-05 defect).** `NetworkEndpoints.Valid` did
  not list `InvestStadiumCommand`. A browser-sent invest command was therefore
  treated as an unexpected message, and the socket was closed. P8-05 had exercised
  the command only through `SessionHost.Enqueue`. The shape check now admits it, and
  the session still names every refusal (subject, action, quote, cost, role).
- **Browser transport helper.** `web/tests/browser/transport-helpers.ts` still sent
  `protocolVersion=13` after P8-03 and P8-05, so `canonicalState`, `bootstrap` and
  other helper HTTP calls received 426. It now sends 15.

## Verification

| Check | Result |
| --- | --- |
| `AccountReportTests` (5) | All 6 `recorders` cases at each of their query instants and all 3 `reports` cases, read back exactly through `SessionHost.AccountReport` (every genre, every period, cash, cursor). Fences, read-only save bytes, a real Step over midnight and exact reopen. Bank debts and economy receipts (SoccerTeam completion; Others loan/deposit). Production callers: the P5 edge-exit fare earned before the same move's expense, P5 purchase/resale (Rail) and P7 land buy/sell (Subsidiaries), each matching its journal by genre. Socket shape check for `investStadium`. |
| Shared contract fixture | `prototype/protocol/fixtures/account-report.json` (the P8-02 `report-balance` and `report-expenditures` values at Y1-05-01 10:00) round-trips in C# `ContractTests` and validates in `contracts.test.mjs`. |
| Web unit (`account-report.test.ts`, 6) | The P8-02 genre and period order. Every `reports` case at the shared fixture's instant in all six periods, with every genre shown. Parser order/nesting/fence/negative checks. Refresh key and currency format. Shell-model epoch fence. |
| Chromium (`account-summary.spec.ts`) | Uploads a railway world carrying P8-02 `report-balance`'s April bookings at Y1-04-30 23:59 (EN Owner and JA narrow Observer peer). Today/This month values before. One shell Step crosses midnight and the April month end, and every tab equals `report-balance`. All five categories, the source layout and no help text or editor. JA keyboard tab navigation and narrow width. Checkpoint restart. Economy fixture: Borrowings ¥1,000,000; an Owner `investStadium` refreshes both peers to SoccerTeam ¥340,000,000 and the new cash. EN/JA screenshots. |

No new save/protocol version, limit, native/optional or P8-exit credit.
