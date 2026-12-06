# P8-04 economy scheduler, booking and random contracts — 4 December 2026

**Delivered at detached domain scope.** P8-04 registers every state-changing economy
callback with its source timing, runs them on the existing clock inside one detached
minute, consumes the saved streams in source order and books each source spend/earn
call under a named operation and its source genre. Removing an owner tears down its
economy state and cancels its callbacks in the same successor.

The live session still refuses a world that carries economy state, and the save and
wire codecs still refuse it. P8-05 lifts both together with the codecs, transport and
authority. Save12/protocol14, content identity, limits and shipped EN/JA text are
unchanged. No command, panel or browser workflow is added.

Inputs: the [P8-01 contract](web-parity-economy-contract.md), the
[P8-02 fixtures](web-parity-economy-fixtures.md) and the
[P8-03 state contract](web-parity-economy-state.md), all pinned to stable ExAV
`883cf7d…/trunk`. ECON-POLICY-001 applies: port closely; correct only obvious defects
or magnitude mismatches, each with a code comment.

The implementation is [EconomyScheduler.cs](../src/FreeTrain.Online.Simulation/EconomyScheduler.cs).
Handler parsing and teardown live in
[EconomyState.cs](../src/FreeTrain.Online.Simulation/EconomyState.cs).

## Callbacks and their source timing

Every handler id is canonical: `EconomyHandlers.Parse` accepts only the exact
spelling its builders produce, so a forged or stale id never reaches a consumer.

| Source registration | Handler | Timing | Consumer in P8-04 |
| --- | --- | --- | --- |
| `SubsidiaryCompany.clockHandler` | P7 `city/subsidiary/{id}` | `TimeLength.random(14d, 28d)` on `time-length` | P7 repricing, extended with market selection when the world carries economy state (below) |
| `DebtEx` due | `economy/bank/loan/{id}/due` | start + term | `BankTimers.LoanDue` |
| `DebtEx.warningBeforeDue` | `economy/bank/loan/{id}/warning` | due − 30 days, registered after the due one-shot | `BankTimers.LoanWarning` (ECON-D016) |
| `FixedDeposit` due | `economy/bank/deposit/{id}/due` | start + term; renewal re-registers + term | `BankTimers.DepositDue` |
| `Economy` major update | `economy/stocks/major` | repeated 6 h from the first slot ≥ the current hour (1, 7, 13, 19) | `StockEconomy.Update` (P8-14; a non-positive first delay takes the next slot, ECON-D037) |
| `Economy` minor update | `economy/stocks/minor` | repeated 6 h from 4, 10, 16, 22 | `StockEconomy.Update` (P8-14) |
| `StadiumStructure.onClock` | `economy/stadium/{owner}/decay` | repeated 30 days, first after 30 days | `StadiumSeason.Decay` |
| `StadiumStructure.onNewYear` | `economy/stadium/{owner}/new-year` | (13 − month) × 30 + 5 days, then every 365 days | `StadiumSeason.NewYear` |
| `Game.onGameDate` | `economy/stadium/{owner}/game/{game}/play` | four weekly fixtures from the first weekend; each game adds one 28 days later, or 91 days when played in December | `StadiumSeason.PlayGame` |
| `Game.onTimeout` | `…/game/{game}/timeout` | play + 28 days | `StadiumSeason.Timeout` |
| `Game.onStartAudienceReturn` / `onEndAudienceReturn` | `…/return-start`, `…/return-end` | play + 1 h, + 3 h | `StadiumSeason.ReturnStart` / `ReturnEnd` |

Registration order within one source call is preserved. A stadium registers decay,
then new year, then each fixture (day/night draw, opponent draw, game-date one-shot).
A game day registers the follow-up game, then its timeout, then both audience phases.
A loan registers its due one-shot before its warning. The bank and stock status timers
only notify windows and remain derived from the clock (ECON-D030):
`StockMarketSchedule.Status` gives open, closed or holiday (weekends only) at 09:00 to
17:00, and `Roles` gives each update's new-day, events, monthly-accounts, progress and
UI-refresh roles.

The registration kernels that later slices call are `StadiumSeason.Open` (P8-17, on
completion), `BankTimers.OpenLoan` and `OpenDeposit` (P8-11, after their gates and
limit) and `StockMarketSchedule.Register` (P8-13/14, at creation). Each registers
with the timing above and returns its source receipts.

## Detached minute, equal-time order and rollback

`EconomyCandidate` is the detached envelope for any world that carries economy state,
with or without a city. Its queue must hold exactly the railway construction, deployed
train, station, city and economy callbacks. `CityCandidate` shares the same check
(`DetachedQueue`), so a city world's candidate now also requires every economy callback.
`EconomyScheduler.AdvanceOneMinute` runs the next minute on a restored clock and random
bank:

- City handlers keep their P7 consumers. Economy handlers dispatch to the consumers
  above, or to a trusted `EconomyScheduledCallback` that a later slice supplies.
- Handlers created during the minute, such as the follow-up game, its timeout and the
  audience phases, resolve to the same dispatcher, which validates them against state.
- Due callbacks run in FIFO order: due minute, then registration order. Two stadiums
  built in the same minute play their equal-time games in registration order, and the
  first one takes the first draws from the shared `stadium` stream.
- Each callback is one validated successor with one world revision. A repeated
  consumer reports its re-queued entry (`EconomyScheduler.Requeued`), and the queue
  check after the minute proves the prediction.
- Any exception discards the whole minute, including earlier callbacks and their draws.
  This covers a missing consumer, a money-limit overflow, a stale handler or an open
  owner question. Nothing is dropped silently.

`CityConstruction.Dispatch` and its minute route economy handlers the same way, so both
entry points agree. The live session now binds every economy callback and resolves
economy follow-ups to `TickEconomy`. That code path stays unreachable until P8-05
lifts the session's refusal.

## Random contracts

`RandomEx.Next2D(h)` draws `Next(h+1) − Next(h+1)`, left sample first; `Next2D(0)` still
consumes two samples. `NextDouble2D(w, n)` is `Next2D(n) × w / n`. `Next2DExt` is not
ported (ECON-D022): it has no caller and never terminates for 0. A test asserts it is
absent.

| Stream | Consumers in source order | No draw |
| --- | --- | --- |
| `stadium` | Opening: per fixture `Next(2)` then `Next(18)`. Game: attendance `Next(bound)`, `NextDouble` × 2, `Next(100)` only when the scores differ, `Next(18)` for the follow-up | decay, new year, timeout, audience phases, reinforce/PR, removal |
| `subsidiaries` | Repricing of an unowned, unlisted company: `Next(10)`, listed when 0; drawn between the price update and the `time-length` reschedule (ECON-D009) | owned or listed companies, worlds without economy state, removal |
| `time-length` | Unchanged P7 repricing delay | — |
| `stock-economy`, `stock-effects`, `stock-tables` | P8-14: market creation, event choice and dates (`stock-economy`), effect dispersion (`stock-effects`), random targets and tables (`stock-tables`), in source order; see the [stock simulation](web-parity-economy-stock-simulation.md) | every other path |

## Receipts and named operations

`EconomyReceipts` builds each source booking as ordered `AccountCall`s. These are:
subsidiary buy/sell (Subsidiaries); loan opened, repaid and due; deposit opened and
closed; stock buy/sell (all Others); stadium completion, reinforce/PR and game day
(SoccerTeam). A game day spends capacity × 1,000 and then earns audience × 2,000.
`EconomyOperations` names every operation (for example `stadiumGame`, `bankLoanDue`
and `bankDepositDue`). `ConstructionAccounts.Post` books each call as its own journal
entry with its own bankruptcy rescues, zero amounts included, all under the callback's
one revision. The seven P8-02 ledger fixtures reproduce cash and rescues per call,
total top-ups, genre totals and the ECON-D006 one-notification-per-rescuing-booking
shape.

## Consumers delivered here

- **Stadium (ECON-D026–D029, D034).** The full season runs here: attendance by first
  match, all draws or record (Int32, truncating, capped at capacity); entering
  audience/3; two scores; the win threshold `(strength − opponent)/5 + 50`; popularity
  ±1; the follow-up fixture; both receipts; and the +1 h/+3 h population phases. Decay
  floors at 0 and new year resets the record. The played game itself leaves the
  fixtures (ECON-D034). P8-17 calls `Open` on completion and P8-19 calls
  `Reinforce`/`Publicize`.
- **Bank timers (ECON-D011, D013, D016).** At loan due the consumer spends amountDue
  minus the fixed interest, delists the loan and its warning, and recalculates. At
  deposit due it either renews, compounding with no booking or recalculation, or earns
  amountDue and delists. Totals follow the ECON-D011 correction: deposits are summed
  for the deposit total and the closing instrument is removed before recalculating.
  Interest keeps whole-year binary64 evaluation with truncation, and an Int64 overflow
  rejects. The warning consumer clears the one-shot. The notice is derived, not stored
  (`EconomyScheduler.Notices`): a loan that is still open whose warning ran. Commands,
  hours, limit and the counter remain P8-11/12.
- **Subsidiary market selection.** This runs only when the world carries economy
  state. Every P7 world has none, so P7 draws and traces are unchanged until P8-09
  enables the market. P8-09 still owns buy/sell, the ECON-D010 price assignment and
  the P7 trace rebase.

**P8-09 update (4 December).** A city world without economy state is now the empty
market: market selection runs in every city world and the economy state appears with
the first listing. P7 traces are rebased; see the
[subsidiary market](web-parity-economy-subsidiaries.md).

## Owner teardown (ECON-D029/D030)

A world successor that omits the economy now follows removed owners in the same
successor (`EconomyGraph.Retaining`). A listing or owned half disappears with its
company, and a stadium disappears with its host together with every callback it owns.
An owner that survives but changes ownership is not torn down: the reference stays and
the world rejects it, so buy and sell must delist explicitly. Naming a stale economy
explicitly is still rejected whole.

The detached command paths that rewrite the queue cancel exactly the dropped
registrations (`EconomyTeardown`): city removal, construction reclamation, development
replacement and land trading. In the live session, the existing binding diff in
`Successor` cancels them. A path that would leave a torn-down callback in the queue is
refused by the queue check rather than run. Unlike the source, which leaves record
timeouts and audience phases registered after removal (P8-02 `upkeep-remove`, source
output), the port leaves nothing pending.

**P8-17 update (6 December).** A stadium's host is now its own completed city stadium
structure, built by the stadium tool; `CityConstruction` calls `StadiumSeason.Open` on
completion and removal books the source 30,000,000 Subsidiaries spend (finding
ECON-F006; `upkeep-remove` corrected). Game-day phases that change `Base`/`Entering`
rewrite the stadium's special listener in the same successor. See the
[stadium construction](web-parity-economy-stadium-construction.md).

**P8-18 update (6 December).** The stadium consumers above are proven on a real
stadium in the live session. Three seeded multi-season traces from the independent
`scripts/economy-stadium-traces.py` match at every callback minute, with exact
save/reopen continuation. The P8-02 December trace's fixtures are checked against the
corrected ECON-D034 list. No consumer changed. See the
[stadium seasons](web-parity-economy-season.md).

**P8-05 update (4 December).** The session and codec refusal is lifted. Live sessions
run these consumers through `TickEconomy` with a trusted `EconomyDispatcher` for later
slices; a missing consumer halts the host with `economyConsumerUnavailable`. Notices are
published per successful minute as `MixedSessionState.EconomyNotices`. See the
[transport contract](web-parity-economy-transport.md).

## Recorded implementation notes

These are plan adaptations or recordings, not new owner corrections. No gameplay
outcome on a reachable bundled path differs from the source except through the
existing ECON corrections.

- **Equal-minute games (P8-03 validation fix).** A December game (+91 days) and the
  following week's January game (+3 × 28 days) both land on the same minute when both
  are day games, or both night games. The source plays both and records both.
  P8-03's `Past` rule required strictly increasing dates and would have rejected this
  reachable state. It now requires play order with non-decreasing dates. A test
  reproduces the collision, and with the old rule restored the test fails.
- **ECON-Q002 stays open.** A due callback on a closed (early-repaid or cancelled) loan
  or deposit raises `EconomyConsumerUnavailableException("ECON-Q002 …")`, so the
  minute is refused and no answer is chosen. Closed instruments cannot exist before
  P8-11's commands. **ECON-Q001/Q002 must be settled before P8-11.** *P8-11 (5
  December):* settled as ECON-D035/D036. The due consumers close through
  `BankCounter.Close`, and a closed instrument no longer exists, so this refusal is
  gone. See the [bank domain](web-parity-economy-bank.md).
- **Stock first delay.** The source's first delay is not positive when the market is
  created inside a slot hour after :00 (a debug assertion). The source creates the
  market only at world creation, 08:00, giving 300/120 minutes. The clock refuses a
  non-positive delay, so P8-13/14 need a decision if they ever attach a market later.
- **Checked Int32 arithmetic.** Attendance and the game-day receipts keep the source's
  Int32 arithmetic but reject on overflow instead of wrapping. This is unreachable with
  the bundled 40,000 capacity.
- **Derived notices.** The loan warning is a derived notification, not world state;
  P8-12 presents it. This matches the publication rules: no side channel enters saves.

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
python3 scripts/review-economy.py --check
python3 scripts/economy-fixtures.py --check
python3 -m unittest discover -s scripts/tests
```

`EconomySchedulerTests` has 14 test methods (18 runs with theories expanded), all
driving production kernels and the detached scheduler from P8-02 literals:

- `RandomEx` sample order and `Next2DExt` absence, plus canonical handler parsing;
- the seven ledger fixtures;
- all **92** stadium schedules: times, weekdays, night flags, opponents, draws,
  decay/new-year dates, the completion receipt and registration order;
- all **23** game days: attendance branches and cap, scores, threshold, popularity,
  record, receipts, follow-up, timeout and both population phases;
- stadium upkeep;
- both integrated season traces, run minute by minute through the detached scheduler
  with every draw and receipt matched;
- the equal-minute December/January collision;
- equal-time FIFO order with two stadiums, and whole-minute rollback on an ECON-Q002
  due;
- three bank traces (loan full cycle with the corrected warning and totals, deposit
  renewal over two years, cancel at maturity);
- both stock schedules through a recording consumer, and refusal without it;
- the `market-unowned-listing` draw order, listing and due times, with no
  `subsidiaries` draw for owned companies or for a P7 world;
- teardown of a mid-season stadium and a listed company;
- queue-membership refusals.

The P8-03 teardown test now checks that removal delists and that a stale named economy
is still refused.

Fresh results on 4 December: .NET **2,781/2,781** pass (93 economy tests, 18 of them
new scheduler runs). The P8-01 review and P8-02 fixtures pass offline and against the
archive, as do project boundaries and `git diff --check`. The Python suite runs 311
tests: 310 pass and one is skipped.

The three delivery-inventory failures carried since ECON-D033 are fixed. The P5/P6/P7
reconcilers froze the UI keys they scanned from live panels into their reports. So when
ECON-D033 added `moneyLimit` to the land, fence, ground, passage and trading panels,
the reports drifted, even though the scripts say later edits must not break `--check`.
The reconcilers still scan those keys and require EN/JA wording on every run, but no
longer write them into `city-`, `station-` or `train-delivery.json`. The regenerated
reports differ only by that removed block. Removing the Japanese `moneyLimit` string
still fails the city check. No web,
protocol or locale file changed, so the web suites were not rerun.

Results, commands and log hashes are recorded under `tmp/p8-04-*`, including
`p8-04-validation.json`. No browser, native or optional workflow and no P8-exit credit
is claimed.

**P8-14 update (5 December).** `EconomyScheduler.Dispatch` now runs both stock updates
through `StockEconomy.Dispatch` (validated handler and due minute, `Requeued`). An
injected `EconomyScheduledCallback` still runs first and may decline with null. Every
bundled mixed world opens its market on its first live minute (ECON-D037), so its queue
always holds the two stock updates after that minute. The P8-04 stock schedule test now
runs the production consumer behind a declining recording hook.
