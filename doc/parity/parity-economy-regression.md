# P8-24 economy cross-tool, multiplayer and rollback regression — 6 December 2026

P8-24 adds integrated regressions for the economy on the P8-05 economy world: a
stadium on its completed host, a loan, a renewing deposit, the stock market, two
listed subsidiaries and a held position. No production code changed. The authority
remains stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, and there is no
save (14), protocol (17), content or locale change. The domain cases are
`tests/FreeTrain.Online.Tests/EconomyRegressionTests.cs`; the browser journey is
`web/tests/browser/economy-multiplayer.spec.ts`.

The world is the P8-05 fixture with explicit bank terms: the loan's warning runs 20
minutes in and the loan falls due 30 days later, and the deposit matures after 45 days.
With those terms every one of the eleven economy callback kinds first runs within
nine game months (the stadium's new-year callback is the only one past the first two
months). The scene for trading is Friday 10:30, when the bank and the stock
market are open and the 19:00 game is ahead.

## Injected faults in every economy callback

A clean run of the world (about 18 s for all 396,000 minutes) records, for each
callback kind, the minute it first runs, a save one minute before it and a save up to an
hour earlier. A faulty copy runs beside a
clean one. Its trusted economy dispatcher runs the real handler, with its bookings,
state change and draws, and then fails with an `OverflowException`.

| Callback kind | First runs |
| --- | --- |
| `LoanWarning` | Y1-04-07 06:50 |
| `StockMajor` | Y1-04-07 07:00 |
| `StockMinor` | Y1-04-07 10:00 |
| `GamePlay` | Y1-04-07 19:00 (with the major update) |
| `GameReturnStart` | Y1-04-07 20:00 |
| `GameReturnEnd` | Y1-04-07 22:00 |
| `GameTimeout` | Y1-05-05 19:00 |
| `StadiumDecay` | Y1-05-07 06:30 |
| `LoanDue` | Y1-05-07 06:50 |
| `DepositDue` | Y1-05-22 06:30 |
| `StadiumNewYear` | Y2-01-07 06:30 |

For each kind:

- The injected dispatcher is transparent until the affected minute: the canonical
  bytes equal the clean run's every minute before it.
- The minute fails at exactly the minute where the clean run first performs that work,
  after the real handler ran.
- The published world object, the canonical bytes, the clock and the random bank are
  those of the previous minute. A second attempt fails the same way and changes
  nothing.
- The same saved minute reopened without the fault continues exactly like the clean
  run (equal canonical bytes one minute later).
- Through `SessionHost`, Step is rejected `operationUnavailable` with reason
  `minuteRejected` and changes nothing, Run halts without advancing with `haltReason`
  `minuteRejected` and only the session revision moves, and an Owner command at the
  halted minute (a stadium reinforcement) is still accepted and booked.

Two further cases:

- **Second callback of one minute.** At 19:00 the game runs first (its fixed cost and
  gate, drawing from the `stadium` stream) and the major stock update second. A failure
  in the stock update discards the game's two bookings and its draws with it.
- **Money limit.** Opening cash is chosen so that, after the game's fixed cost, the
  gate exceeds Int64 by one. The minute fails with `MoneyLimitException` and the
  host halts with `moneyLimit`, with the same rollback and recovery behaviour.

## Roles, concurrent trades and quotes

All through `NetworkSession` with an Owner, two Operators and an Observer on the
Friday 10:30 world.

- Observers cannot write in any family. Borrow, deposit, repay, cancel deposit, stock,
  subsidiary, stadium investment, stadium rename and the bankruptcy increment are
  `notAuthorized` at the network and at the host, and the save is unchanged.
- Operators can trade and rename, but the shared bankruptcy increment is the Owner's
  alone. The Owner's application is accepted once; the same expected value is then
  `staleRevision`.
- Eight commands from three roles in one boundary, every quote read first: Operator 1
  borrows (accepted), Operator 2's deposit on the same bank quote is `staleRevision`
  (the limit moved); the Owner buys shares (accepted) and Operator 1's repeat buy is
  `staleRevision` (the price moved); Operator 2 buys a subsidiary (accepted) and the
  Owner's repeat is `staleRevision` (owned); Operator 1 reinforces the stadium
  (accepted) and Operator 2's second use of that review is `staleRevision`.
  Quotes of other families survive the earlier trades. The journal gains exactly four
  entries in FIFO order, cash moves by exactly the four amounts, and the published
  delta changes the bank, stocks, subsidiaries and the one stadium row. A renewed bank
  quote deposits once.
- A quiet minute moves only the clock: bank, stock, subsidiary and stadium reviews
  all still book. Held across the 13:00 update, a share review is `staleRevision` and
  changes nothing while the bank review still books. Held across the 17:00 close both
  the share and the bank review are `staleRevision`; renewed reviews report
  `operationUnavailable` (and book nothing), and the stadium still trades.

## Lost receipts, cold rejoin and world replacement

- A share purchase and a borrow are both acknowledged to nobody. Their peers
  reconnect and retry the identical receipts: each returns the original acceptance;
  the same request ID with another payload is `requestConflict`; the save is unchanged.
  After the 13:00 update and the 17:00 close the retry still returns the original
  acceptance, and nothing is booked again. A new request for the same review is
  `staleRevision`.
- A rejoining Observer, and a cold host opened from the saved bytes, agree with the
  live world on the whole economy, the callback queue, the journal, the clock and cash.
- An Owner world replacement with the earlier save fences the earlier receipt, the
  old quotes of every family and the earlier epoch (`staleEpoch`), and the replaced
  world equals the save. Sixty minutes from the replaced world equal sixty minutes from
  an untouched reopen.
- Trades that earn money (borrow, cancel a deposit now, sell shares) on a world at
  Int64 maximum minus one are `moneyLimit` and change nothing; spending is still fine.

## Browser journey

`economy-multiplayer.spec.ts` loads the committed P8-12 bank world (Thursday
Y4-03-06 16:58, open; loans 2 and 4, deposits 1 and 3). The clock never advances, so
there is no timing. An EN desktop Owner, a JA 430×860 touch Operator and an EN Observer:

1. The Operator holds a borrow review; the Owner has the bankruptcy rule open.
2. The Operator's own borrow is accepted, withdraws its stale review with the
   source message, and a second command on the same quote is `staleRevision`. The
   Owner's choice is not stale and applies at once (no Apply since 8 December). The Operator's rule command is
   `notAuthorized`.
3. The Owner borrows 3,000,000 for five years; the acknowledgement is lost after the
   server accepted it. The browser shows the unresolved outcome, reconnects and
   never resends. The loan is booked once. The identical receipt returns the
   original acceptance; a new request ID is `staleRevision`.
4. The Operator and a cold Observer read the same four loans and the same debt; the
   Observer's borrow and rule commands are `notAuthorized`, its borrow button is
   disabled and save download is HTTP 403.
5. The Owner replaces the world with the baseline save. Loans 2 and 4 and the
   original rule return, the open counter shows no review, the canvas survives and the
   old receipt is `staleEpoch`.

## Verification

Reproduce:

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release -m:1 -p:UseSharedCompilation=false --filter 'FullyQualifiedName~EconomyRegressionTests'
deno task --cwd web build
deno task --cwd web test:browser:run economy-multiplayer.spec.ts --project=canonical --workers=1
```

Rule mutations applied one at a time to production code:

| Mutation | Result |
| --- | --- |
| Operators may set the bankruptcy increment | Caught (roles) |
| Observers may write (all three host guards) | Caught (roles) |
| No receipt deduplication | Caught (lost receipts) |
| A failing minute publishes its partial successor | Caught (3 cases) |
| Network layer skips the epoch fence | Caught (replacement) |

The first attempt at the Observer mutation survived because the test's host-level
Observer was not the peer the network had registered, so its commands were refused
for being stale connections, not for their role. The host-level cases now send as the
registered peers' own participants.

## Limits

- One seed and one world; deposit-due, loan-due and the other long timers run on
  short bank terms, not the P8-23 city. Faults use the existing trusted economy
  dispatcher seam and state the save format can carry.
- Faults inside a command (as opposed to a callback) are limited to the Int64 limit and
  the rules the commands already refuse; there is no seam between a command's
  successor and its validation.
- Real crash, restart and backup recovery around each economy event class remain
  P8-25; capacity P8-26.
