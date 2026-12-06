# P8-25 economy save/reopen, checkpoint and recovery continuation — 6 December 2026

P8-25 extends P7-31 to the economy. Around every economy event class it reopens
the world from a disk checkpoint, restarts and kills the server, restores a backup and
rejects broken or oversized inputs, and it requires the continued world to equal the
uninterrupted one byte for byte and the P8-23 oracle exactly. No production code
changed. There is no save (14), protocol (17), content or locale change. The authority
remains stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`. The domain and server
cases are `tests/FreeTrain.Online.Tests/EconomyContinuationTests.cs`; the browser journey is
`web/tests/browser/economy-continuation.spec.ts`.

## Event classes

| Class | Where it is exercised |
| --- | --- |
| Market listing and delisting (`subsidiary-listing`, `subsidiary-delisting`) | P8-23 city: 10 listings from Y1-01-17 12:43, delistings from Y1-03-08 03:46 |
| Stock updates (`StockMajor`, `StockMinor`) and stock event dates | P8-23 city: 396 major and 397 minor updates, 7 event-date minutes (10 dates) |
| Stadium completion, game day, both audience phases, decay, record timeout | P8-23 city: completion Y1-01-03 16:15, five games from Y1-03-06 19:00, decay, timeout Y1-04-03 19:00 |
| April rollover (`fiscal-year-end`) and the three month boundaries | P8-23 city: Y1-04-01 00:00 |
| Every owner command kind (placeStadium, deposit, borrow, repay, cancelDeposit, stockBuy/Sell, subsidiaryBuy/Sell, reinforce, publicize) | P8-23 city: cut before the first command of each kind and after it |
| Loan warning, loan due, deposit due (renewal), stadium new year | P8-24 economy world with explicit bank terms (see Bank timers) |

## City pass (P8-23 city, Y1-01-01 08:00 to Y1-04-10 12:00)

`CityPass` runs the P8-23 city again, minute by minute, with the owner's commands, beside:

- **A twin reopened from disk at every economy event minute.** Whenever a minute runs
  an economy callback, lists or delists a company, moves a stock event date, completes the
  stadium or starts a month, the twin is compared with the run by name (bank, stocks,
  market, stadiums, economy callbacks, accounts, random, queue, and the P7-31 city parts)
  and by full canonical bytes, written through one `SaveStorage` lifetime and read back
  through another. There were 825 such reopens.
- **Branches at the first occurrence of every class and command.** Each branch is cut one
  minute before the first occurrence, at it and one minute after it. It is checkpointed to
  disk, reopened, run beside the live copy through the next three minutes (compared each
  minute) and past the next hour, and checked for exactly one registration of every
  economy callback. There were 61 branches: 22 around the 11 command kinds and 39 around 13 event classes.
- **The P8-23 oracle at its milestones.** At `opened`, `firstGame`, `yearEnd`, `april` and
  `horizon`, both the run and the reopened twin equal the P8-23 production save byte for
  byte, and the twin's observed report, bank, market, subsidiaries, stadium and balance
  sheet equal the independent prediction in `economy-integrated-scenario.json`. Game days
  (5) and stock-event-date minutes are counted against the record.

The pass takes about four minutes (Release) on top of the P8-23 trace it reuses.

## Bank timers (independent model, P8-24 economy world)

The P8-23 city cannot reach a bank timer (the counter offers terms of 1, 3 or 5 years, and
a year of that city takes about 5½ minutes). The three timers therefore run on the P8-24
economy world with explicit terms: a 1,000,000 loan whose warning fires 20 minutes in and
that falls due 30 days and 20 minutes after its start, and a 500,000 deposit that matures
after 366 days. The run goes to Y2-04-10 06:30, so every one of the eleven economy callback
kinds first occurs. A twin is reopened from disk at each of the 3,027 economy event minutes,
and 36 branches are cut around the first occurrence of each kind.

`scripts/economy-bank-timers.py --check` (no production imports; records
`doc/parity/economy-bank-timers.json`, authored by `tmp/p8-25-build-bank-timers.py`) predicts
every timer event and the bank after it from the P8-11 decided rules:

| Event | Minute | Booking | Bank after |
| --- | --- | --- | --- |
| `LoanWarning` | Y1-04-07 06:50 | none | unchanged: debt 1,000,000, deposit 500,000 |
| `LoanDue` | Y1-05-07 06:50 | `bankLoanDue` expenditure 1,000,000 | no loans, debt 0, deposit total recalculated to 501,250 (ECON-D011) |
| `DepositDue` | Y2-04-08 06:30 | none | principal 501,250 (compounded one whole year at 0.25%), start Y2-04-08, due Y3-04-09, totals not recalculated |

Production equals the prediction event for event. A term under a year earns no interest,
because the source divides two integers; the Python test also checks a two-year loan.
A year-long P8-23 variant was not run: the three timers are proven on the lighter world, and
the P8-23 city's open instruments (deposit 2 matures Y4-01-02, loan 4 is due Y4-04-04) stay
beyond any practical horizon.

## Server backup, shutdown, kill, restart and restore

For three scenes of the city pass (the first market listing at Y1-01-17 12:43, the first game
at Y1-03-06 19:00 and the April 1 rollover), each the save one minute before the event, the
event minute and the uninterrupted hour after it (each equal to the next minute run of the
trace):

1. The server starts from the checkpoint; the Owner's backup slot is byte-exact; one Step plays
   the event minute.
2. Graceful shutdown writes exactly that minute.
3. A leftover half-written temporary file is ignored; restart; 60 Steps equal the oracle's hour.
4. The backup loads (world epoch + 1), replays the event minute, and is saved as a checkpoint.
5. Another restart equals the event minute and replays the same hour.

Eight rejected inputs, each as a checkpoint at startup, an upload and a named slot, leave the
world and the named files unchanged: a truncated save, an incompatible pack hash, an
unsupported economy format, a deposit timer with no instrument, a stadium whose owner does not
exist, a stock-event-date array of the wrong size, an economy callback missing from the queue and a
file one byte over the limit. The startup checkpoint is reported and discarded; the backup restores
and continues over the game minute; the rejected slot and upload change nothing.

## Browser (`economy-continuation.spec.ts`)

An EN desktop Owner and a JA 430×860 touch Observer, on the generated `economyContinuation`
scenes (the first game and the fiscal year end). For each: the baseline replaces the world;
both peers read the save's cash from the sales report; a slot backup downloads exact bytes; (first scene) six
broken uploads and an oversized file are rejected and leave the world and epoch alone; the event minute is
stepped and the world is exact after a graceful restart; a checkpoint, two lost minutes and a SIGKILL
recover the world and replay to the exact hour; the backup restores and replays the event minute. Both
scenes were killed two minutes after their checkpoint (93,303 and 129,603) and recovered at the checkpoint
(93,301 and 129,601), then replayed to the oracle hour.

## Verification

Reproduce:

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release -m:1 -p:UseSharedCompilation=false --filter 'FullyQualifiedName~EconomyContinuationTests'
python3 scripts/economy-bank-timers.py --check
python3 -m unittest scripts.tests.test_economy_bank_timers
deno task --cwd web build
deno task --cwd web test:browser:run economy-continuation.spec.ts --project=canonical --workers=1
```

## Limits

- One seed and one command schedule. A year-long run of the P8-23 city and the real bank timers
  on it were not run; the timers are proven on a world with explicit terms and the independent model.
- Real crash recovery is a SIGKILL of the checkpoint server at two scenes. Power loss during a
  write, a Linux container and other engines were not run.
- Large worlds, resource budgets and year-scale soak stay with P8-26 and P11.
