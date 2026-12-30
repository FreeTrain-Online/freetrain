# P8-20 stadium passenger integration — 6 December 2026

P8-20 serves a real soccer stadium with a real station and a real train. After each
game the stadium sends a third of its audience to the station from one to three hours
after kickoff. The train boards a packed load, carries it to the next station and books
the fare there. Then the station returns to its resting supply. The crowd also shows
up in the stations' transport logs, which city development reads at midnight.

An independent model predicts every whole hour and every train call across two games
and three Saturday rotations. The live session matches it at every minute, and an
EN/JA browser scenario checks the same figures. Delivered at **bundled browser/portable
scope**.

No simulation, protocol or save code changed. P8-17 already wired the special listener to
the stadium's `Base` (`StadiumListeners.Sync`), and P6 delivered yards, boarding and
fares. This slice is the proof that they work together. Save 14, protocol 17, content
identity and limits are unchanged. The only product change is the station information
help text (EN/JA), which now says how a stadium supplies stations.

The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`:
`plugins/org.kohsuke.freetrain.soccerStadium/src/{StadiumStructure,Game,PopulationImpl}.cs`,
`core/world/rail/{SpecialStationListenerImpl,Station,Train}.cs`,
`core/world/rail/TransportLog.cs` and the development plugin's `SearchPlan.Update`. The
rules come from the [P8-01 contract](parity-economy-contract.md) (ECON-D027, D028,
D034), the [station contract](parity-station-contract.md) (STATION-D003) and the
[city contract](parity-city-contract.md) (CITY-D007, CITY-D024), under ECON-POLICY-001.

## The scenario

The world is 64 × 64 × 8, flat at level 2. It is created at the world start
(Y1-04-01 08:00) with seed 7. Everything is built with gameplay operations:

| Object | Where | Notes |
| --- | --- | --- |
| Track | (14,30)–(56,30) | Both ends lie inside the world, so the train reverses there instead of leaving the map. |
| Station A, platform | (23,28); (25..28,30), roofed, length 4 | Built first (id 47). |
| Station B, platform | (48,28); (49..52,30) | Id 48. |
| Soccer stadium | anchor (10,35) | Soccer stadium tool command path (`LegacyPlayer`). It completes naturally at Y1-04-04 17:40. The anchor is 14 from A (inside the special reach of 20) and 38 from B. |
| Train | eastbound on A's platform | The P6-21 three-car formation (normal 396, packed 594, fare 400, amenity 100), bought and deployed at Y1-04-07 21:19 under its production Simple controller. |

The train shuttles A → B → east end → B → A → west end → A. Simple yards stop it 30
minutes at every platform call. The deployment minute was chosen so that
packed departures fall inside both post-match windows. It also keeps every train call
off the whole hour, so a call never shares a minute with a station timer or an audience
phase. The first two games are Saturday Y1-04-08 14:00 and Saturday Y1-04-15 19:00.

## What the model predicts

[`scripts/economy-stadium-service.py`](https://github.com/FreeTrain-Online/freetrain/blob/3aebe6b77d3418af032b4f1118f623030264ab49/scripts/economy-stadium-service.py) is
independent: it imports no production, client or content-compiler code. It reuses the
P8-18 season model ([`economy-stadium-traces.py`](https://github.com/FreeTrain-Online/freetrain/blob/3aebe6b77d3418af032b4f1118f623030264ab49/scripts/economy-stadium-traces.py))
for game minutes, audiences, the +1 h/+3 h phases and the SoccerTeam receipts, and adds:

- **Demand (`SpecialStationListenerImpl`).** The stadium's outgoing population (`Base`)
  divided by its stations, uncapped. It reaches stations built before it whose truncated
  anchor distance is under 20, which here is A only. `Base` is 10 at rest and audience/3
  from +1 h to +3 h. The game-day `Entering` value is never supplied to stations.
- **Boarding and unloading (`Station`/`Train`).** Available = max(0, demand − gone).
  Boarded = min(packed, available × amenity × 0.01f × 0.3f), computed in Single and
  truncated. Unloading books passengers × fare × distance × 2 from the boarding cell. An
  origin with no passengers still books a zero fare. A zero-demand departure (B) boards
  nothing and keeps no origin.
- **Station timers.** Every hour, gone × 0.8 and both accumulators × 0.9996, each in
  Single. Every midnight, the transport logs add the fifth root of the day's count. The
  Saturday rotation sets last week's per-day value to (week / 7)^5.
- **Development (`SearchPlan.Update`).** At midnight each station with calls last week
  gets strength (imports + exports × 0.1) × 0.2 and budget int(calls), all per day from
  last week. The station day timers run first: they were registered before the first live
  minute activated the development timer (CITY-D024), and repeated timers re-queue with a
  fresh order.

There are two kinds of inputs that the model does not produce itself. The stadium's
completion minute is the construction result. The train's 291 stops (arrival minute, cell
and departure minute) come from production train movement, which P5/P6 already witness
independently. The C# tests assert both.

The record is [`doc/parity/economy-stadium-service.json`](economy-stadium-service.json).
It has 921 rows: one per whole hour, stadium callback or train call, from the deployment
to the Saturday rotation of Y1-04-22.

- Each row holds both stations' counters, demand and waiting, the train's passengers and
  origin, the fares and SoccerTeam receipts of that minute, and, at midnight, the
  transport logs and the plans.
- `tmp/p8-20-build-service.py` authored the record once.
- `--check` re-derives it, re-checks the P8-18 trace record it depends on and requires
  coverage of both crowds, the pre-rise departure, both fare destinations, zero fares,
  three rotations and the plans.

## What happens

| Minute | Station A demand / waiting | Train | Fare |
| --- | --- | --- | --- |
| Y1-04-08 14:00, game 1 (24,877) | 10 / 9 | — | SoccerTeam −40,000,000, +49,754,000 |
| 15:00 (+1 h) | **8,292** / 8,292 | — | — |
| 15:17 westbound departure | 8,292 / 7,698 | **594 (150%)** | — |
| 16:01 at A again, after the west-end reversal | 8,292 / 7,817 | 0 | ¥950,400 (594 × 400 × 2 × 2) |
| 16:31 eastbound departure | 8,292 / 7,223 | **594** | — |
| 17:00 (+3 h) | **10** / 0 (gone 855) | 594 | — |
| 17:19 at B | 10 / 0 | 0 | **¥11,404,800** (594 × 400 × 24 × 2) |
| Y1-04-15 19:00, game 2 (29,256) | 10 / 8 | — | SoccerTeam −40,000,000, +58,512,000 |
| 19:57 departure before the rise | 10 / 7 | 2 | — |
| 20:00 (+1 h) | **9,752** / 9,750 | 2 | — |
| 21:11 eastbound departure | 9,752 / 9,157 | **594** | — |
| 21:59 at B | 9,752 / 9,157 | 0 | **¥11,404,800** |
| 22:00 (+3 h) | **10** / 0 | — | — |

From deployment to the horizon the train books 145 fares (16 of them zero), ¥26,420,800
in all. A boards 2,070 passengers; B, outside the stadium's reach, boards none. The
westbound crowd of game 1 shows the source's shuttle behavior. A train that leaves a
station toward a dead end reverses and calls at the same station again, so those 594
passengers alight at A, two cells from where they boarded.

### Development reads the logs

| Saturday rotation | Last week per day at A (imports, exports, calls) | Plan A (strength, budget) | Plan B |
| --- | --- | --- | --- |
| Y1-04-08 00:00 | 0, 0.000178, 0.000119 (deployment evening only) | 3.6 × 10⁻⁶, 0 | 3.6 × 10⁻⁵, 0 |
| Y1-04-15 00:00 (game 1's week) | 24.67, 46.25, 20.56 | 5.858, 20 | 4.126, 20 |
| Y1-04-22 00:00 (game 2's week) | 10.67, 36.84, 20.56 | 2.871, 20 | 3.749, 20 |

The two packed loads in game 1's week raise A's import and export logs, and through them
A's plan strength. The week of game 2, with one packed load, gives less. Development
builds nothing within the horizon. The test treats any construction, or any other
provider at A or B, as outside the model.

## Domain verification

`StadiumServiceTests` (4) build the world with production operations:

- **Prediction.** From the deployment, every minute is compared with its record row:
  - both stations' counters, demand and waiting;
  - the train's passengers and boarding cell;
  - the `stationUnload` and SoccerTeam bookings of that minute;
  - the stadium's `Base`;
  - the arrival cell;
  - at midnight, the logs (exact doubles) and plans (exact strength and budget).

  A minute without a row must change none of these. Throughout, the stadium's listener
  serves only A, nothing else supplies A or B, and only the stadium is built.
- **Stops.** The production stops, paired from the stations' call counts, equal the
  record's inputs.
- **Reopen.** The world is saved and reopened at five points: between game 1 and its
  +1 h phase, the minute before the first packed departure, with the crowd aboard, at a
  Saturday rotation, and the minute before game 2's pre-rise departure. Each continues
  to match the record and ends byte-identical to an uninterrupted run.
- **Browser fixtures.** The two committed saves equal fresh production output.

Mutating one fare by ¥1, or one transport log by 10⁻¹⁵, fails the replay.

`scripts/tests/test_economy_stadium_service.py` (7) covers:

- the record check;
- Single boarding: 8,292 → 594 at the cap, 9 → 2, 10 → 3;
- the hourly and daily timers, including the Saturday rotation;
- both crowds' fares;
- plans from the rotated logs;
- digest, scope and P8-18 record drift;
- rehashed wrong literals;
- inputs outside the model: B within reach, a call on a whole hour, overlapping stops.

## Browser

`stadium-service.spec.ts` (Chromium, selected spec; owner direction: no full run) has an
EN desktop Owner and a JA narrow touch Observer. The two committed production saves are
`stadium-service-v14.json`, one minute before game 1's +1 h phase, and
`.game2.json`, one minute before game 2's pre-rise departure. The Owner steps one
minute at a time. At every record row, the saved state (both stations' counters, train
passengers and origin, the minute's fares) must equal the prediction.

- **Game 1.**
  - The listener serves A only, and the help text names the stadium.
  - Station information for A shows demand 10, then 8,292 at +1 h.
  - The packed westbound departure raises boarded today. The Observer's train
    information shows 594 (150%), then 0 when the crowd alights at A again, then 594
    again.
  - Demand returns to 10 at +3 h.
  - At B the Observer reads the alighted count, demand 0 and the help text. The Owner's
    average boarded and the sales report's Railway sales for the day equal the record.
- **Game 2.**
  - The departure before the rise carries 2 (0%). Demand rises to 9,752 and the packed
    departure boards 594.
  - The ¥11,404,800 fare books at B, and demand returns to 10 at +3 h.
  - The save taken with the crowd aboard is reopened and stepped to +3 h. Its bytes equal
    the uninterrupted run.
  - The Railway sales and the last-week-per-day values that development reads equal the
    record.

Evidence: `stadium-service-en-crowd.png`, `stadium-service-ja-packed.png`,
`stadium-service-en-sales.png`.

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests --filter "FullyQualifiedName~StadiumServiceTests"
python3 scripts/economy-stadium-service.py --check
python3 -m unittest scripts/tests/test_economy_stadium_service.py
cd web && deno task check && deno task test
deno task build && deno task test:browser:run stadium-service.spec.ts
```

`FREETRAIN_STADIUM_SERVICE_STOPS` (production stops) and
`FREETRAIN_STADIUM_SERVICE_OUTPUT` (browser saves) write the authoring inputs.

## Handoff

- **P8-23.** The integrated scenario can reuse this layout and the model's demand,
  boarding, fare, log and plan arithmetic. Its stadium crowds then join the per-genre
  balances. Keep train calls off whole hours, or model the clock order: station and phase
  timers run before a train callback registered within the last hour.
- **P8-25.** Game days and their crowds are already reopened exactly. Add backup,
  shutdown, SIGKILL and restore around them.
- **P8-26.** Measure stadium game days with many stations in reach (the share divides
  `Base`) and long service runs.
