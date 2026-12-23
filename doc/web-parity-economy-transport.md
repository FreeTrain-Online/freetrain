# P8-05 economy persistence, bounded transport and authority — 4 December 2026

**Delivered at persistence/transport/authority scope.** P8-05 saves, restores and
publishes the [P8-03 economy state](web-parity-economy-state.md) with the
[P8-04 callbacks](web-parity-economy-scheduler.md). It lifts the live-session and
codec refusal of `MixedWorld.Economy`, adds a read-only quote/inspection query, and
adds one authoritative economy command (`investStadium`). No economy panel, market,
bank, stock or stadium construction workflow is added; live worlds gain economy state
only by loading a save that carries it until P8-09/P8-11/P8-13/P8-17 create it.

Inputs: the [P8-01 contract](web-parity-economy-contract.md) (ECON-D006, ECON-D031),
the [P8-02 fixtures](web-parity-economy-fixtures.md), and the P7-05
[city boundary](web-parity-city-transport.md) this slice follows.

## Contract change: Save13/protocol15

| Contract | Before | After |
| --- | --- | --- |
| Save | 12 | **13**. `save-v13.schema.json` adds `mixed.economy` (Economy format 1) with its own definitions; `economy` requires `queue`. |
| Protocol | 14 | **15**. `schema.json` adds `liveMixed.economy`, `mixedPatch.economy`, `EconomyQuery`/`EconomyPreview`, the `investStadium` command and the `economyConsumerUnavailable` halt reason. Generated TypeScript is regenerated. |
| Economy | none | **Format 1**. Every durable field of the P8-03 state, with explicit nulls for optional members. |

Save12 returns `incompatibleSave` without conversion. Its fixtures and schema move to
`prototype/protocol/historical/save-v12` as rejection fixtures; current fixtures are
re-issued as `*-v13.json` with only `saveVersion` changed. A world without economy
state encodes exactly as before apart from the version (the economy member is omitted).
Pinned canonical-save hashes (`CityConstructionGuardTests`, `CityCapacityTests`,
`tests/fixtures/performance/backend-expectations.json`; 123 values) were re-pinned only
after every previous value was reproduced exactly by hashing the new bytes with
`saveVersion` rewritten to 12. Draws, callbacks, bookings and continuation are unchanged.

The save schema's queue dependency now also accepts a city-only world (the protocol
schema already did since P7-06); this is a schema correction, not a format change.

## Codec

[EconomyWire](../src/FreeTrain.Online.Persistence/EconomyWire.cs) maps each family
field by field. Doubles (rates, minimum rate, trend velocity, dividend) use the
round-trip form; Int64 values use canonical decimal strings. Restoration runs the
strict P8-03 `EconomyGraph` validation, then the carrying `MixedWorld` checks owner
references (listed companies unowned, half owners, protected stadium hosts). The
mixed queue must equal the saved clock, and `ConstructionBindings` include every
economy callback, so a forged, missing or extra economy handler rejects.

Wire admission bounds, enforced before deserialization in the save envelope and again
by `ValidateLimits`:

| Member | Bound | Rationale |
| --- | --- | --- |
| Listings, owned halves | 8,192 each | City owners are bounded by 8,192 (P7-05). |
| Loans + deposits | 8,192 | The existing per-family admission bound. |
| Business types / companies | 256 / 1,024 | Bundled content declares 39 / 71 (P8-01). |
| Event slots, candle logs | exactly 8, exactly 31 | Source `EventManager`/`StockData.LOGSIZE + 1`. |
| Stadiums | 256 | A stadium encodes to at most about 40 KB, so the family stays well inside the 16 MiB mixed component. |
| Games and past results per stadium | 64 | P8-03 domain bound. |

An encoder that would exceed a bound throws `saveTooLarge` instead of truncating, so a
successor that grows past it is rejected atomically by the existing admission and
transition checks (P8-17 must surface that as a construction rejection). The 16 MiB
mixed, 16 MiB delta and 256 MiB state limits and the 48 KiB transfer chunks are unchanged.

## Live session

- `MixedSessionState.ValidateBoundary` accepts economy state. City worlds keep the
  `CityCandidate` check; railway-only worlds use `EconomyCandidate`. Both share
  `DetachedQueue`, which requires every economy callback exactly once.
- `EconomyDispatcher` is the trusted handoff for economy handlers owned by a later
  slice (stock updates, P8-14), like `CityDispatcher`. It is carried by `Freeze`,
  `Successor`, `SaveCodec.ReadWorld` and host loads; saves contain no executable code.
- Without a consumer, a due stock update (or, until P8-11's ECON-D036, a due on a closed instrument)
  raises `EconomyConsumerUnavailableException`. The host discards the whole minute,
  pauses with `haltReason` `economyConsumerUnavailable`, and answers an explicit Step
  with `operationUnavailable` and that reason. Commands, saves and loads stay available.
  EN/JA text: “Stopped: an economy handler is unavailable” / 「停止：経済の処理を利用できません」.
- `EconomyNotices` publishes `EconomyScheduler.Notices` (the ECON-D016 loan warning)
  for the last successful minute only, like `PassengerEffects`. They are never saved,
  frozen or replayed. P8-12 presents the warning from the same transition in the
  published bank ([bank counter and bankbook](web-parity-economy-bank-counter.md)).

## Publication

Snapshots carry the complete economy in `liveMixed.economy` and the shared queue.
Deltas carry `mixedPatch.economy`: `replace` only to attach or clear the section,
otherwise `changes` with `subsidiaries` and `bank` replaced whole when changed, `stocks`
as `replace` or `changes` (since Protocol 20; a company row names only its changed
members), and `stadiums` as rows keyed by owner id. An unchanged minute sends no
economy member. The client (`economy-state.ts`) validates order, owner references, the
exact handler/interval/due of every family member, stock phases, candles and share
counts, and stadium game/callback consistency, after the schema; the queue check
includes every economy timer. A patch on a stale base, an unknown row or an
inconsistent result is refused and needs resynchronization.

## Authority (ECON-D031)

- `POST /api/economy/preview` takes an `EconomyQuery` (epoch, revision, minute,
  content, subject, canonical id) and returns an `EconomyPreview`: the quote `amount`
  plus exactly one inspected subject. Amounts are the subsidiary market price, the
  loan/deposit maturity amount (`reason` `operationUnavailable` when closed), the
  company's per-unit price, or the stadium upkeep cost. Every authenticated role may
  preview; previews book, mutate and draw nothing. Unknown subjects or non-canonical
  ids are `invalidInput`; an absent subject is `staleRevision`; a world without economy
  is `operationUnavailable`.
- `investStadium` (`reinforce` or `publicize`, with `expectedCost`) joins the command
  FIFO. Observers are refused (`notAuthorized`) before dispatch; Owners and Operators
  spend as for construction. At execution the issued quote is re-reviewed and the
  cost must equal the quote. The quote fingerprint is the amount and outcome, not the
  inspected subject, so a clock tick or game callback does not invalidate it, while a
  consumed quote or changed cost is `staleRevision`. The receipt is one SoccerTeam
  spend of 10,000,000 under `stadiumReinforce`/`stadiumPublicity` in the command's
  world revision; strength or popularity rises by 10, capped at 100 (spent regardless).
  P8-19 owns the browser workflow and naming.
  *P8-19 (6 December):* the panel reviews this quote and sends `investStadium` only on
  Confirm; naming is the new `renameStadium` command, fenced on the confirmed names
  ([stadium properties](web-parity-economy-stadium-properties.md)).
- The shared bankruptcy increment (ECON-D006) is **not** a P8-05 command
  (delivered by [P8-08](web-parity-economy-bankruptcy.md) with protocol 16). The ledger
  replays every retained journal entry with one increment, so changing it needs the
  P8-08 ledger work to keep reopen exact. P8-08 owns the command and panel.

No other family has a command yet: subsidiary buy/sell (P8-09), bank (P8-11, after
ECON-Q001/Q002) and stock trades (P8-15) reuse this query fence, quote review and
FIFO path. P8-11 delivers the bank commands; see the [bank domain](web-parity-economy-bank.md).
P8-15 delivers `tradeStock`; see [stock trading](web-parity-economy-stock-trading.md).
P8-16 moves the economy to **Save 14/protocol 17**: `stocks` gains the required `news`
log (at most 16 entries; ECON-D039) and the `company` quote's reason reports a closed
market (ECON-D038). See [stock panels](web-parity-economy-stock-panels.md).
P8-17 builds and removes stadiums with the existing `editFixedCity` command and adds
the `city-stadium` provider input within Save 14/protocol 17; see the
[stadium construction](web-parity-economy-stadium-construction.md).

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
deno task --cwd web test && deno task --cwd web check
python3 scripts/review-economy.py --check
python3 scripts/economy-fixtures.py --check
python3 -m unittest discover -s scripts/tests
```

`EconomyPersistenceTests` (8 facts, 20 runs) builds every family through its
production kernel (`StadiumSeason.Open`, `BankTimers.OpenLoan`/`OpenDeposit`,
`StockMarketSchedule.Register`, listings) on the P8-03 city world and covers:

- exact Save13 round trip of all families, and byte-identical uninterrupted and
  reopened twins through stock updates, the loan warning, the first game and both
  audience phases;
- queue-membership acceptance and rejection on railway-only and city worlds;
- whole-minute rejection and the `economyConsumerUnavailable` halt/Step path without
  a stock consumer, and resumption under the trusted consumer;
- the loan-warning notice for its minute only, never saved;
- live snapshot/delta publication (stadium rows only, stocks only on a shared 19:00
  minute, no economy patch on a quiet minute), which also writes the web fixtures
  `web/tests/fixtures/economy-v13.json*` (`FREETRAIN_ECONOMY_OUTPUT`) and checks them;
- wire bounds without truncation, including envelope rejection;
- twelve malformed or forged inputs (unknown/missing fields, no queue, format, Save12,
  handler, closed warning, owned listing, stadium host, queue mismatch, negative
  rate, duplicate property), each preserving world, epoch and file;
- quotes for every family, role/stale/consumed-quote checks, a quote surviving a
  clock tick, Operator and Owner receipts, two identical reads, reopen and epoch
  replacement;
- no economic authority on a world without economy state.

`web/tests/economy-state.test.ts` checks the Save13 schema, the game-day delta on the
exact predecessor (shared unchanged subtrees, refusal on reapply, replacement,
unknown rows and a broken queue), thirteen forged snapshots plus a missing queued
timer, and strict preview parsing and draft currency.

Fresh results on 4 December: .NET **2,803/2,803** (113 economy tests, 20 new
persistence runs). Web **500 + 2** unit tests and `deno task check` (svelte-check 0
errors). P8-01 review and P8-02 fixtures pass offline and against the archive, as do
project boundaries and `git diff --check`. Python: 311 run, 310 pass, 1 existing skip.
Chromium regression spot check: `persistence.spec.ts` 5/5 pass; two `multiplayer.spec.ts`
tests and `city-transport.spec.ts` fail identically on the unmodified base commit
`051cb88f`, so they are pre-existing and not attributed to this slice. Commands, logs
and hashes are in `tmp/p8-05-validation.json`. No browser economy workflow, native,
optional or P8-exit credit is claimed.
