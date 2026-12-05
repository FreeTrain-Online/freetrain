# P8-03 canonical economy state, genres and ledger extension — 3 December 2026

**Delivered at detached domain scope.** P8-03 adds the stadium account genre through a
reviewed **Save12/protocol14** change. It also adds an ordered spend/earn ledger call,
refuses genre-history overflow at booking time (the ECON-D033 follow-up) and defines
immutable, strictly validated state for all four economy families. The state is the
subsidiary market, the bank, the stock market and the soccer stadiums.

The economy state has **no live workflow, scheduler binding or codec yet**. A live
session refuses a world that carries it. The save and wire encoders refuse it rather
than dropping it. P8-04 owns callbacks, draws and teardown, and P8-05 owns codecs,
transport and authority.

Inputs: the [P8-01 contract](web-parity-economy-contract.md), its decision register
in [economy-review.json](parity/economy-review.json), and the
[P8-02 fixtures](web-parity-economy-fixtures.md), all pinned to stable ExAV `883cf7d…/trunk`.
ECON-POLICY-001 applies: port closely, and correct only obvious defects or
magnitude mismatches, each with a code comment.

## Fifth account genre (ECON-D002)

`AccountGenre` remains a closed bundled set in registration (report) order:
Rail, Road, Subsidiaries, Others, **SoccerTeam**. Each genre is keyed by its exact
source identity. The stadium plug-in's genre is `{2669F15B-66F2-4c77-8A48-1A20783EB9F5}`,
whose lower-case `4c77` is kept as written. `AccountGenres.FromSourceId` compares
ordinally. A case-folded GUID is therefore an unknown genre and is rejected.
Optional packs declare no genre, so a future genre needs its own decision.

The genre changes the history arrays from four genres to five. That is a contract
change, so it ships as a version change rather than an in-place edit.

| Contract | Before | After |
| --- | --- | --- |
| Save | 11 | **12**. `save-v12.schema.json` adds the fifth genre to both genre enums. The baseline `history` holds exactly 5 entries. |
| Protocol | 13 | **14**. The `schema.json` changes match the save schema. Join/offer `protocolVersion` is 14, and the generated TypeScript is regenerated. |
| Client | Baseline genres compared by position only | Same positional check plus an exact length check. A Save11/protocol13-shaped 4-history baseline is now refused, where it previously passed. |

Save11 is rejected with `incompatibleSave` and is not converted. The five Save11
fixtures and their schema move to `prototype/protocol/historical/save-v11` as
rejection fixtures. Current fixtures are re-issued as `*-v12.json`. No current fixture
carried a baseline, so the version field is the only content change. Their worlds and
bytes are otherwise identical, so P7 continuation traces carry over unchanged. No P7
booking uses the new genre, and no draw changed. The `subsidiaries` draw and the
ECON-D010 assignment still rebase P7 traces at P8-09.

## Ledger extension

- **Ordered calls (ECON-D001).** `ConstructionAccounts.Post` books an ordered list
  of `AccountCall` spend/earn calls under one world revision, minute and operation.
  Each call is one journal entry with its own rescues; zero amounts are calls, and
  an empty list makes no booking. Existing callers keep `Book`/`Earn`/`EarnMany`/`EarnAndBook`
  unchanged. P8 sources need mixed sequences that those helpers cannot express:
  a game day spends its fixed cost and then earns the gate, both under the team
  genre, and a new loan earns its principal under Others.
- **History overflow (ECON-D033 follow-up).** The accounts keep the per-genre
  history folded through the newest entry. Every new entry is folded at booking. A
  booking whose genre `YearTotal` would leave Int64 throws `MoneyLimitException`
  and changes nothing. Rollover only moves amounts within `YearTotal` (day into
  month into year, plus copies into the closed periods and windows), so every
  later fold, compaction and `HistoryAt` read of an accepted state is representable.
  Reports therefore never throw. `Restore` folds as well, so a forged journal that
  only overflows when folded is rejected. `HistoryAt` now rolls forward from the
  cached fold instead of refolding the whole journal.

## Economy state

`EconomyState` lives on `MixedWorld.Economy` as a validated `EconomyGraph`, beside
`CityGraph`. Every successor carries it unless it is replaced explicitly.
`MixedConstructionState.ReplaceEconomy` builds a detached successor with an ordered
call list. The economy and every call validate first, so a rejection leaves world
and accounts untouched. P7 owners are referenced by stable id. The state reuses the
existing clock (`ScheduledAction` mirrors), the accounts and the reserved named
streams.

| Family | State | Not state (why) |
| --- | --- | --- |
| Subsidiary market | `Listed` (structure id, listing minute; ordered by minute then id; newest first is presentation per ECON-D009), `OwnedHalves` (ECON-D008). | SELL set: derived from `CityStructure.Owned` for fixed/variable owners and from `OwnedHalves` for half owners. Price inputs and the repricing callback: P7 `CitySubsidiary`. |
| Bank | Loans: principal, rate, start, due, fixed interest (`_interestFixedEx`), closed flag, due and warning callbacks. Deposits: principal, rate, minimum rate, start, due, renew-at-due, closed flag, due callback. Running `TotalDebt`/`TotalDeposit`, `NextAssetId`. | Term = due − start (renewal keeps it). Unit period equals term for both counter constructors, so `_lastUnitTime` always equals start and no unit-period timer exists. Status timers are derived from the clock (ECON-D030). |
| Stock market | Economy trend; `NextEventDays[8]`; per business: id, market scale (event-mutable), trend. Per company: id, capital, sales, five capacities, trend, total/in-market/owned shares, money spent, dividend, price, **proper price**, today's candle, 31 daily and 31 monthly candles. Major (01:00) and minor (04:00) six-hourly callbacks. | Content data (names, accounting/market parameters, weights): P8-13. Trend attenuation (constant 0.3) and acceleration (written before read). Real sales, benefit, investment, fixed expense and both scores: recomputed monthly, debug-only. `_mkt_supplied`/`_totalScore`: recomputed before use. `phase1/phase2` (ECON-D022). Chart ranges: presentation (ECON-D025). |
| Stadium | Owner id, names, capacity, strength, popularity, season record, `Base`/`Entering` population, game objects (opponent, date, result, play/timeout/return callbacks), the `Past` record list, `NextGameId`, 30-day decay and new-year callbacks. | Fixtures: derived as the unplayed games in id (scheduling) order (ECON-D034). `baseP` (unused). Opponent names (presentation; strength/popularity are bound to P8-02's 18-row table). |

### Recorded representation decisions

- **Declaration order replaces hash order.** The source iterates `Hashtable`/`Set`
  values for businesses, companies and bank assets. The port uses declaration
  order (ECON-D020) and creation (id) order.
- **Durable proper price.** ExAV marks `_properPriceU` `[NonSerialized]`. The port
  keeps it durable so that save/restart continuation stays exact. This follows the
  existing round-trip rule and is not a new correction; the code comment records the
  discrepancy. *P8-14 correction of this record:* the source does not leave the price
  collapsing until month start. `StockCompanyModule.onNewWorld` also runs on every
  load and ends with `Economy.runEconomy()`, which recomputes the proper prices and
  re-aims each company trend from the loaded price. The port does not re-account at
  load either; see the [stock simulation](web-parity-economy-stock-simulation.md).
- **Today's candle.** The source getter merges `sp_today` into log slot 0 on read.
  That merge is idempotent with the 01:00 roll, so the port stores today apart and
  never mutates on read.
- **Closed bank assets.** A repaid or cancelled instrument is delisted but stays
  referenced by its pending due one-shot, which the source never unregisters
  (ECON-Q002). The `Closed` flag represents both possible answers without a format
  change. Closed loans have no warning (ECON-D016). *P8-11:* settled as ECON-D036.
  Closing removes the instrument with its due callback, and the graph now rejects
  `Closed` (the field stays in the format; see the [bank domain](web-parity-economy-bank.md)).
- **Running totals.** `TotalDebt`/`TotalDeposit` move by principal/repayment
  between recalculations (ECON-D011). They are therefore state and may go
  negative under ECON-Q001 as worded. *P8-11:* ECON-D035 removes the double
  subtraction on a closing repayment. Partial repayments can still make the total
  negative, so it stays unconstrained.
- **Stock-count invariant.** Bundled events never change share counts, so
  `owned + inMarket ≤ total` and `total ≥ 1` hold. Content that adds such effects
  needs a new decision at P8-13/14.

**P8-09 update (4 December).** A missing `MixedWorld.Economy` in a city world is the
empty economy for the subsidiary market; repricing or a trade materializes it. Buy and
sell toggle `CityStructure.Owned` (fixed/variable) or `OwnedHalves` (half) and delist
in the same successor. See the [subsidiary market](web-parity-economy-subsidiaries.md).

## ECON-D034: fixture removal (owner-directed correction, 3 December 2026)

This was raised as owner question ECON-Q003 and settled by the owner the same day.
**`playGame` removes `futureGames[0]`, not the game being played.**
`StadiumStructure.playGame` asserts in debug builds that the played game is first,
then calls `RemoveAt(0)`. Release builds skip the assertion. A December-built
stadium breaks that assumption: its December games reschedule +91 days while its
January games reschedule +28, so the list falls out of date order. P8-02's
`season-built-december` trace shows the Jan 6 game appending Feb 3 after Mar 24/31.
When Feb 3 plays, the source removes the Mar 24 entry. The fixture list then
shows a played game and hides a pending one. Every game callback still fires at its
own time, so bookings, results and draws are unaffected. Only the property
dialog's fixture list is wrong.

**Correction (ECON-POLICY-001).** The port removes the played game itself. The
fixture list is no longer stored: `StadiumState.Future` derives it as the unplayed
games in scheduling (id) order, which is the source list without the defect.
Validation rejects a played game that is neither recorded nor awaiting a callback.
The code comment on `StadiumState.Future` records the ExAV discrepancy. P8-18
schedules and plays games against this state, and P8-02's December trace keeps
its source list beside the corrected one.

## Validation and boundaries

`EconomyGraph` validates every family on its own. It checks canonical ordering,
id allocation, finite non-negative rates and dividends, positive terms and
principals, trend step/target clamps, candle ordering, the 31-slot logs, stadium
levels 0–100 and record arithmetic. For each game it checks that the result,
callbacks and list membership agree, including the audience-return phase. It also
rejects unreferenced games. Every callback gets its exact handler id and interval:
360 minutes for stock updates, 30 days for decay, one-shots otherwise. One-shot
registration must equal order. The source phases are enforced (major at
01/07/13/19:00, minor at 04/10/16/22:00, due/warning/timeout/return offsets).
Callback registrations and orders must be unique.

`ValidateWorld` checks references against the carrying world:

- A listing must name a completed P7 company that is unowned.
- An owned half must be a half owner.
- A stadium host must be a protected (owned, not silently reclaimable) spatial
  owner outside the market.

Removing a referenced owner without its economy successor is rejected whole. P8-04
owns teardown in the same successor.

**P8-04 update (4 December).** Teardown is delivered: a successor that omits the
economy now drops the listings, owned halves and stadiums of removed owners, with
their callbacks, in that same successor. Naming a stale economy is still rejected.
The `Past` rule is relaxed from strictly increasing to non-decreasing dates in play
order: a December game and the next week's January game can share a minute. See the
[scheduler contract](web-parity-economy-scheduler.md).

The live session (`MixedSessionState`) rejects a world that carries economy state.
`MixedWire.Read` throws `NotSupportedException`. No clock binding, dispatcher or
codec exists before P8-04/P8-05, so neither path can drop the state silently.

**P8-05 update (4 December).** The live session and the save/wire codecs now accept
economy state (Save13/protocol15, Economy format 1). See the
[transport contract](web-parity-economy-transport.md).

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
deno task --cwd web test && deno task --cwd web check
python3 scripts/review-economy.py --check
python3 scripts/economy-fixtures.py --check
python3 -m unittest discover -s scripts/tests
```

`EconomyStateTests` (75 cases), together with the updated `MoneyLimitTests`,
`SaveRejectionTests` (Save11 now retired) and the client `mixed-state` test, cover
the following:

- the five genres against P8-02's `genres-catalog` case;
- exact-identity lookup;
- team bookings in source call order;
- a compacted Save12 baseline round trip;
- refusal of a four-history baseline, a case-folded genre and Save11;
- history overflow at booking for spend, earn and mixed calls, across midnight and fiscal reset, and in a forged journal;
- 62 single-defect rejections, each verified to fail for its intended reason;
- the world-reference rejections, which preserve world and accounts;
- the open-question shapes (ECON-Q001/Q002) and ECON-D034 fixture derivation;
- the stadium opponent table against P8-02;
- live-session/codec refusal;
- owner teardown.

Pinned canonical-save hashes (`CityConstructionGuardTests`, `CityCapacityTests` and
`tests/fixtures/performance/backend-expectations.json`) were re-pinned for the Save12
format only. Before re-pinning, every previous hash was reproduced exactly by
hashing with `saveVersion` rewritten to 11. Where a journal baseline exists, the
all-zero fifth genre history was also removed. Draws, callbacks, bookings and
continuation are therefore unchanged.

Fresh results on 3 December: .NET **2,763/2,763** pass. The web client passes
496 + 2 unit tests, and `deno task check` passes (svelte-check 0 errors). The
P8-01 review and P8-02 fixtures pass offline and against the archive, as do
project boundaries and `git diff --check`. The Python suite runs 311 tests: 307
pass, one historical-sample test is skipped, and **3 fail**
(`test_city_delivery`/`test_station_delivery`/`test_train_delivery` inventories).
Those three fail identically on the unmodified ECON-D033 commit: it added the
`moneyLimit` locale key without refreshing the delivery reports, so P8-03 did not
cause them and does not change them.

Commands, logs and hashes are under `tmp/p8-03-*`. No browser workflow, native,
optional or P8-exit credit is claimed.
