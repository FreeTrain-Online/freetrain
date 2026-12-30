# P8-18 stadium season schedule, games and attendance — 6 December 2026

P8-18 proves that a real soccer stadium plays its seasons as ExAV does. A stadium is
built with the P8-17 tool's command path and completes by ordinary construction. It
then runs for more than two seasons in the live mixed session. Every callback minute
matches an independent seeded model of the source. Covered: the four opening weekend
fixtures, one follow-up per game every 28 days, the 91-day December jump, attendance
by branch, scores and outcomes, the team-genre bookings, the audience phases on the
station listener, the 30-day decay and the new-year reset. A save reopened at an
awkward moment continues byte for byte. Delivered at **domain/session scope**.

No production code changed. The P8-04 season consumers were already wired to the live
stadium by P8-17 (`StadiumSeason.Open` on completion; `StadiumListeners.Sync` for the
listener). This slice is the proof that the plan asks for. Save 14, protocol 17,
content identity, limits and EN/JA text are unchanged. There is no new command or panel.

The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`:
`plugins/org.kohsuke.freetrain.soccerStadium/src/{StadiumStructure,Game,OpponentTeam,PopulationImpl,Const}.cs`
and `core/world/Clock.cs`, under the [P8-01 contract](parity-economy-contract.md)
(ECON-D026–D029, D034) and ECON-POLICY-001.

## What runs, and where

| Source | Port (unchanged here) |
| --- | --- |
| `StadiumStructure` constructor: decay `registerRepeated(30 days)`, price, new-year one-shot, four `Game`s from the first weekend, each `Next(2)` day/night then `OpponentTeam.drawRandom` `Next(18)` | `CityConstruction.CompleteStadium` → `StadiumSeason.Open` on the completion minute's live clock and `stadium` stream |
| `Game.onGameDate` → `StadiumStructure.playGame`: attendance (first match, all draws, or record, capped at capacity), entering audience/3, two scores, the win draw `Next(100) < (strength − opponent)/5 + 50`, popularity ±1, the follow-up `Game` (+28 days, or +91 in December), spend capacity × 1,000 and earn audience × 2,000 | `StadiumSeason.PlayGame`, then the follow-up, the record timeout and both audience phases, in that registration order; bookings `stadiumGame` under サッカーチーム |
| `Game.onStartAudienceReturn` (+1 h) / `onEndAudienceReturn` (+3 h) on `PopulationImpl` | `ReturnStart`/`ReturnEnd`; `StadiumListeners.Sync` rewrites the special listener's `Base`/`Entering` and advances the owner revision in the same successor |
| `Game.onTimeout` (+28 days): the record leaves the past list | `StadiumSeason.Timeout` |
| `onClock` decay −2 (floor 0); `onNewYear` reset and +365 days | `Decay`, `NewYear` |
| `reinforce`/`doPR` +10 (cap 100), 10,000,000 each | `StadiumSeason.Reinforce`/`Publicize` (the `investStadium` command, P8-05) |

## Seeded multi-season traces

[economy-stadium-traces.json](economy-stadium-traces.json) records three seeded
traces. [`scripts/economy-stadium-traces.py`](https://github.com/FreeTrain-Online/freetrain/blob/3aebe6b77d3418af032b4f1118f623030264ab49/scripts/economy-stadium-traces.py)
re-derives them with `--check`. The checker is an independent model. It reuses the
P8-02 oracle's source arithmetic (`first_fixtures`, `play`, the opponent table and the
calendar) and the P8-14 model's seeded subtractive generator and stream-seed
derivation. It adds its own source callback queue (due minute, then registration
order), record timeouts, the population phases, decay, new year and owner
investments. It imports no production or client code and never writes expectations.
The record was authored once by `tmp/p8-18-build-traces.py`.

| Seed | Placed | Completed | Until | Callback minutes | Games | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Y1-10-19 10:00 | Y1-10-20 17:37 (Fri) | Y4-01-31 | 333 | 97 | Unattended: strength and popularity decay to 0 |
| 35 | Y1-12-19 10:00 | Y1-12-21 10:00 | Y4-01-31 | 249 | 92 | December-built: shared-minute games, ECON-D034 divergence |
| 6 | Y2-02-09 10:00 | Y2-02-12 17:21 | Y5-01-31 | 470 | 128 | Reinforce and PR at 12:00 on the 1st of each month: 70 investments, strength at the 100 cap, capped attendance |

Seeds and placement minutes are chosen inputs. **The completion minute is the only
literal that production produced**: construction draws its timing from the
`construction` stream. The .NET test asserts that minute and that the `stadium`
stream is untouched before completion, so the model starts from the seed's fresh
stream. Everything after completion is model output.

Each minute row lists the stadium callbacks of that minute in queue order (game,
returnStart, returnEnd, timeout, decay, newYear), then any investment that minute.
It ends with the SHA-256 of the state vector afterwards. The vector holds strength,
popularity, record, `Base`/`Entering` and the next game id. It also holds every live
game in id order (opponent, date, score, audience, returning audience), the past
list, and every pending stadium callback in (due, registration) order. Game rows also
carry the branch, threshold, record, receipts, follow-up, population and both fixture
lists.

Coverage across the three traces, recorded and checked: 317 games, 1,435 events,
1,052 minutes; attendance branches first 9 / all draws 3 / record 305; 124 wins, 55
draws, 138 losses; 7 capped audiences; 75 negative non-integral thresholds (truncating
division); 34 December 91-day reschedules; 9 new-year resets; 88 decays, 24 at the
strength floor; 21 minutes with two games (the December/January collision; once two
games share a minute their follow-ups stay together); 264 minutes where a game's
follow-up plays before the previous game's timeout; 5 ECON-D034 fixture divergences.

## ECON-D034: both fixture lists

After every game the record carries `fixtures`, the port's list (unplayed games in
scheduling order, `StadiumState.Future`), and `sourceFixtures`, the source
`futureGames` after `RemoveAt(0)`. Only the first is a production expectation. The
checker requires the December-built trace to diverge. The record also keeps P8-02's
`season-built-december` (literal draws) the same way, in `p802December`. After the
Feb 3 game the port lists games `[5, 6, 8, 9]`. The source lists `[6, 7, 8, 9]`: it
keeps played game 7 and drops the Mar 24 fixture. `EconomySchedulerTests` now checks
production's `Future` after every game of that P8-02 trace against the corrected list.

## Live session harness

`StadiumSeasonTests` builds each trace's world: a 64 × 24 flat city at the placement
minute, the trace's seed, one station 19 from the stadium anchor, and the stadium
through `FixedCityConstruction` with the `LegacyPlayer` caller. It completes by natural
construction minute by minute. From there it runs the live `MixedSessionState`:

- **Idle minutes are skipped.** The session is restored one minute before the next
  due callback, of any kind (stock updates, the hourly development and station timers,
  stadium). Without trains an idle minute only advances the session counter.
  `Jumped_minutes_change_nothing_but_the_session_counter` proves this. It runs from
  completion through the first two game days and their audience phases, once minute
  by minute and once jumped. The saves are equal once the session counter is aligned.
- **Investments** use the session's own `investStadium` candidate (`StadiumSeason`
  plus `ReplaceEconomy` plus `Successor`) at the rule's minute, after that minute's
  callbacks. Quote review is P8-05's.
- **At every recorded minute** the test checks the following against the model:
  - the state digest;
  - the SoccerTeam journal entries of that minute (operation, spend, earn, in order);
  - each played game's date, opponent, audience and score;
  - `Future` after the minute's last game.

  It also checks three listener rules. The special listener's provider equals the
  stadium's `Base`/`Entering`. Station demand equals `Base`. The stadium owner's
  revision advances once per callback that changes the population.
- **At every other minute** the stadium state is unchanged and nothing is booked under
  the team genre.
- **At the end** the test checks the final state, fixtures, past list and the
  `stadium` stream state hash. The SoccerTeam booking count is one completion plus
  every recorded receipt.

`Save_and_reopen_at_awkward_points_continues_each_trace_exactly` reopens each trace at
these points:

- inside the first game day, after the game and before both audience phases;
- between the audience phases;
- 20 days into the first December gap;
- the minute before the first new-year reset;
- at a shared-minute game day (seed 35);
- just after an investment (seed 6).

Each reopened save must equal its source bytes. The run must keep matching the model,
and the end must be byte-identical to a run that never stopped.

A mutation check during development: changing the December gap from 91 to 90 days
fails all three traces at their first December game ("Stadium state differs at …").

## Recorded notes (no new decisions)

- **Pre-start clocks.** `StadiumSeason.Open` computes the first weekend from elapsed
  time since the 08:00 world start with C# `%`, as the source does. For a clock
  before the world start, which only a crafted save can produce, that remainder is
  negative. The Python oracle's modulo is not, so the checker requires every trace to
  start after the world start. Production follows the source there.
- **Unattended stadiums.** Without reinforcement or PR, strength and popularity reach
  0 within about 15 months and attendance falls to the record-branch minimum. This is
  source behavior (seeds 1 and 35); seed 6 shows the attended case.

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests --filter "FullyQualifiedName~StadiumSeasonTests|FullyQualifiedName~EconomySchedulerTests"
python3 scripts/economy-stadium-traces.py --check
python3 -m unittest scripts.tests.test_economy_stadium_traces
python3 scripts/economy-fixtures.py --check
```

`StadiumSeasonTests` has 5 methods and 8 runs, all passing in the full .NET run (2,955/2,955): three trace replays, three reopen
replays, the jump equivalence and the P8-02 December lists.
`test_economy_stadium_traces` has 7 tests:

- the checked record;
- the stream seed and unit draw;
- the model reproducing both P8-02 season traces with their literal draws;
- coverage;
- a prefix run;
- scope and digest tampering;
- a rehashed wrong literal.

## Handoff

- **P8-19.** The property panel can show `Future` (corrected fixtures), `Past`
  results with score and attendance, the record, strength and popularity. Each game
  phase advances the stadium owner's revision, so do not fence drafts on it. In the
  unattended traces strength reaches 0. Reinforce/PR is the only way back, as in
  the source.
  *Delivered 6 December:* [stadium properties](parity-economy-stadium-properties.md).
- **P8-20.** Demand at a station equals the stadium's `Base` divided by its stations
  at every phase. On game day the entering audience/3 is `Entering`, which the special
  listener does not supply. The outgoing audience/3 is `Base` between +1 h and +3 h.
  Predict trains against those windows.
  *Delivered 6 December:* [stadium passenger service](parity-economy-stadium-service.md).
