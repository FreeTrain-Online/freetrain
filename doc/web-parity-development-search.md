# P7-26 scheduled development search and station-score consumers

Stable ExAV 2.1.1.12 (`883cf7d`, `trunk/core/world/development/`) runs
`DevelopmentAlgorithm.handleClock` every hour. At midnight it creates or updates
one `SearchPlan` per station with train calls. At other hours each plan runs one
step of its search. `CityDevelopmentSearch`
(`src/FreeTrain.Online.Simulation/CityDevelopmentSearch.cs`) ports that timer,
the midnight update, `SearchPlan.Process`, `pickPlace` and FitPlace's fit and
replacement checks. It uses the [P7-25 rules](web-parity-development-candidates.md)
for land value, candidates, selection, plans and replacement.

In the source, FitPlace removes the replaced owners, builds the plan and
reduces strength in the same call. P7-26 stopped an accepted fit in `Build`;
[P7-27](web-parity-development-construction.md) now does that same-call work.
No player control is added.

## Hourly timer (CITY-D024)

The source registers the timer when a world is created. Worlds start at 08:00,
so it always fires on whole hours. The port has no city field until the first
city activation, and cities saved before P7-26 have no development timer.

- A city without `DevelopmentCallback` receives it at the start of its next
  advanced live minute (`MixedSessionState.AdvanceOneMinute`). It is first due
  at the next whole hour and repeats every 60 minutes.
- Restoring a save never schedules it. A world without a city field gets no
  timer. Like heat activation, the detached city minute
  (`CityConstruction.AdvanceOneMinute`) never creates it, but dispatches an
  existing one the same way.
- Like every repeated timer, it takes a new FIFO order after each call. At a
  shared minute the earlier registration runs first, as in the source. The
  station day timer, registered at the previous midnight, rotates the transport
  logs before the midnight update. Heat diffusion runs before development. Only
  the initial order against hourly station timers can differ from the source,
  and development reads none of their state.
- Before activation no plan exists. A source plan there could only search at
  land value 0, where no candidate is in the price window.

The handler is `city/development`. `CityConstruction.Dispatch` sends it to
`CityDevelopmentSearch.Tick` after any controlled test dispatcher.

## Midnight: station scores

At hour 0 every station whose `Trains.LastWeekPerDay` is above 0 updates its
plan or creates one, in station-ID order (CITY-D007).

- Strength is `(Imports.LastWeekPerDay + Exports.LastWeekPerDay * 0.1) * 0.2`
  and the budget (`vie`) is the truncated `Trains.LastWeekPerDay`. These are the
  station's `TransportLog` values: on Saturday the day timer raises the weekly
  sum of fifth roots of each day's count, divided by 7, to the fifth power. They
  are not unique-train counts or arithmetic passenger means.
- An update changes only strength and budget. Phase, work, scanning and the
  selected plan carry over.
- A new plan starts in `Start` with work `[0,0,0,0]` and scanning `(0,0,0)`,
  the default value of the source's `Location` field, not `UNPLACED`.
- A station without train calls keeps its plan unchanged, including its budget.

Midnight draws no random numbers.

## Hourly search

At hours 1 to 23 every plan runs one step, in station-ID order. A plan with no
budget is skipped. Otherwise the budget drops by one before the phase runs.

| Phase | Source step | Draws |
| --- | --- | --- |
| `Start` | Nothing if strength ≤ 0. If the hour is below the remaining budget, `pickPlace` sets scanning (or `UNPLACED`, saved as null). If scanning is inside the world, go to `SelectStruct1`; otherwise strength grows by `strength * (1 - 0.2) / 7`. A skipped pick keeps the previous scanning, including a stale location from an earlier search. | `pickPlace` only |
| `SelectStruct1` | Price window from the land value at scanning, then the four `work` indexes. | none |
| `SelectStruct2` | `n <= 0` goes to `End` without a draw. The source retry branch keeps the phase. Otherwise the selected builder's plan is drafted at scanning, populating the ULV cache, and the phase becomes `FitPlace`. | `Next(n)`; land sizes `Next(2)` ×4 |
| `FitPlace` | See below. | none |
| `Build` | The source never processes `Build`. A plan saved in `Build` by P7-26 repeats FitPlace (P7-27). | none |
| `End` | Back to `Start`. | none |

`pickPlace` makes up to four attempts around the station's base location. The
amplitude is `10 + trunc(landValue^1 * 0.1)` at the station. Each attempt draws
X then Y as `centre + Next(amp) - Next(amp)`. A candidate is the ground level of
that column. It must be inside the world, not below the water level, and either
empty or holding an entity that `IsReplaceable` accepts at that cell's land
value. Owned entities (stations, Traffic, parcels and owned buildings) are never
accepted.

All draws use the saved `development` stream (CITY-D008). No other stream
advances.

### FitPlace

1. The source `isOutsideWorld(cube)` tests the four corner columns, including
   the exclusive far ends, and ignores Z (CITY-D022). A cube whose last column
   is inside but whose far end is outside fails. A plan taller than the world
   passes; its cells above the world hold no entity.
2. `isOnGround`: every column's ground level equals the plan's level, with no
   mountain at that level.
3. Every entity in the cube must be replaceable at the land value of the
   scanning location.

| Result | Effect |
| --- | --- |
| Outside or not on the ground | Back to `Start`; strength unchanged. |
| An entity is not replaceable | Strength gains `(int)Math.Pow(plan.value, 1/0.2)`; back to `Start`. The stale plan stays saved, as in the source. |
| Accepted | Removal, build, strength reduction and `End` in the same call ([P7-27](web-parity-development-construction.md)). |

### Rejection penalty (CITY-D023)

The default exponent is 5. Every bundled V2 plan value is at least 500,000, so
the power is far above the Int32 range. C# leaves that conversion unspecified.
The stable .NET Framework x86/x64 runtime returns the integer-indefinite
Int32.MinValue, also for NaN, so a rejected fit sets strength near −2.1 × 10⁹.
`Start` then stops searching until the next midnight update. The port keeps that
result: in-range values truncate toward zero, and out-of-range, infinite or NaN
values give Int32.MinValue. Treating the cast as an invalid state would halt
every world at its first rejected fit. Every other development cast keeps its
explicit invalid state.

## Station removal and rebuild

Removing a station drops its plan in the same world successor
(`DevelopmentAlgorithm.onStationRemoved`). A saved plan for a missing station
remains invalid. The ULV cache keeps its samples, which are values, not entity
references. A station rebuilt in the same place has a new identity. It gets a
fresh plan at its first midnight with train calls.

## Persistence and validation

Existing `CitySearchPlan` fields hold the whole continuation: phase, strength,
budget, work, scanning and the selected plan. P7-26 adds no field and does not
change the save format. Validation now matches reachable source states:

- In `Start`, scanning may be null (`UNPLACED`), the initial `(0,0,0)` even
  outside the world, or a stale location. Later phases need scanning inside the
  world.
- A selected plan's site must be inside the world, but its cube may leave it,
  because FitPlace rejects it or, if it is tall, passes it (CITY-D022).
- In `FitPlace` and `Build`, the selected site equals scanning.
- Land plan sides are 3 to 5, the range of `Rand(4,2)`.

## Atomicity

Development runs inside the detached minute. A later failing callback, an
invalid state (for example a negative `Next` bound from settings, or a
non-finite strength) or a queue failure discards the minute's draws, plans,
cache entries and timer with everything else. The session host now also halts on
`CityDevelopmentInvalidStateException`, reporting `minuteRejected` as it already
does for overflow and argument failures.

Each hour does bounded work: one step per plan, at most 16 `pickPlace` draws, one
selection draw with no retry loop, four land-size draws and one scan of the
plan's cube.

## Changed tests and fixtures

The hourly timer appears in every active city:

- Three tests used a development timer as a deliberately unavailable later
  consumer. They now bind a controlled dispatcher that is unavailable, so the
  same rollback is still exercised.
- The population test jumps the clock past the timer's due minute. It now drops
  the timer first, like a city saved before P7-26.
- The live/detached construction parity test starts both runtimes from the
  same activated timer, because only the live minute activates it.
- `web/tests/fixtures/station-information-midnight-v11.json`,
  `city-heat-v11.json` and `fixed-city-v11.json` with its companions were
  regenerated with their documented generators, and
  `city-heat-v11.json.snapshot.json` by one production step from that seed.
  They differ only in the timer, FIFO numbers and revisions; heat buffers,
  accounts and station logs are unchanged. The regenerated fixed-city delta also
  uses the unchanged-heat base reference that the client gained after that
  fixture was last generated.
- `city-transport.spec.ts` stepped into a minute where development was an
  unsupported consumer and expected the minute to be rejected. Development is
  now supported there, so the spec checked that the saved `Build` plan spends
  one budget hour and the timer re-registers. P7-27 changed that step to a
  build. The .NET suite covers rollback.
- The station-capacity probe expects the timer once heat activates.
- Five final hashes in `tests/fixtures/performance/backend-expectations.json`
  were refreshed. Saved states differ only in the timer, FIFO numbers and
  revisions (see that fixture's README).

## Verification

`tests/FreeTrain.Online.Tests/CityDevelopmentSearchTests.cs`:

- The four literal `pickPlace` vectors: draw order, retries, the zero amplitude
  and `UNPLACED` after four failed attempts.
- CITY-D023 boundaries: 73⁵ and 74⁵, NaN, infinities and negative truncation.
- EXAV-SCN-023 on a real station world: midnight gives strength 24 and budget 7.
  Scripted hours walk every phase with the named draws
  `(12,3) (12,1) (12,0) (12,2) (26,0) (2,0) (2,1) (2,1) (2,0)`: scanning
  (23,14,2), work `[0,26,0,0]`, a 3×5 greenhouse plan worth 800,000 with final
  price 3,000,000, the cached sample (300, 0), the fit reported as `Build`,
  budget exhaustion, and a midnight update.
- A rejected fit gives strength 24 + Int32.MinValue and later steps draw nothing.
  The far-corner and raised-ground cases restart without a penalty. A tall
  variable plan passes the corner test with no entities above the world.
- Start gates: no pick when the hour is not below the budget, stale scanning,
  zero amplitude with 16 draws and `UNPLACED`, water, and `End` without a draw
  at land value 0.
- Live production traces for seeds 7, 11 and 42 in a world with owned parcels on
  every fourth column. A real Saturday day timer rotates the logs before the
  same-minute midnight update. For 72 hours each step matches an independent
  source-rule oracle: phase, strength, budget, scanning, plan and the
  development stream position. Saves reopen exactly and continue identically
  from every phase of the first day. No other stream changes.
- Station-ID order for two stations, a plan kept without train calls, no plan
  without them, removal in the same successor and a fresh plan after rebuild.
- Timer activation at minutes 1979, 1980 and 1999, restore without
  scheduling, detached minutes that dispatch but never activate, and no timer
  without a city.
- Rollback for a later failing heat callback, a negative `Next` bound and a
  non-finite strength.

Selected Chromium specs for city, land, road, station and fleet trading
workflows pass with the timer, including city heat, city transport, fixed city,
station information and station transport. The forest, static-ground and EN
station-building specs fail identically on the unchanged parent commit: the
land cover catalog shows 48 options where the specs expect 45, and the station
family replacement does not reload. Those failures predate P7-26.

Fourteen of fifteen rule mutations fail these tests. The survivor reverses the
station order at midnight. That order is not observable, because midnight draws
nothing and the plans are re-sorted by station ID.

[Validation](../tmp/p7-26-validation.json) is kept locally under ignored `tmp/`.
