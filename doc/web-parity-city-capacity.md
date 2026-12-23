# P7-32 — Legal city/development capacity and resources (partial)

1 December 2026. **Small and medium delivered in the domain. Large/extent are
inadmissible under protocol 13. Browser not measured.**

- The small and medium EXAV-CITY scenes meet their proposed budgets, reach
  acceptance with every catalog site complete, and continue exactly for seven
  days.
- That followed a behaviour-preserving construction performance change (see
  [Construction performance](#construction-performance)).
- The large and full-extent budgets of 10,000 structures exceed the protocol-13
  city wire limits. They are recorded, not revised.
- No Chromium measurement ran. Save11/protocol13 and every admission limit are
  unchanged.

## Fixture recipe

`CapacityCityScene` in
[`src/FreeTrain.Online.Scenarios`](../src/FreeTrain.Online.Scenarios/CapacityCityScene.cs)
builds every item through its production preview/commit operation on P4's
reciprocally checked 36-cell rings. `tools/TerrainTransportProbe/CityCapacity.cs`
(`--city-capacity small|medium|large|extent directory`) writes the fixtures and
measures them. The library has no file or console output, so other code can
build the same scenes. The developer worlds
([`DevCityScene`](../src/FreeTrain.Online.Scenarios/DevCityScene.cs)) reuse the
city development below on their own railway network, with a mixed building
order. Each capacity scene is built as follows:

- **Stations and platforms:** two one-cell station buildings and two four-cell
  thin platforms per ring, as in P6-26.
- **Fleet:** the P5-28 head/body/tail formation, two per ring. Small uses four
  cars per formation; the other scenes use eight.
- **Settings:** the city is activated and the accepted P7-29 setting
  `landPriceScale` 2.5 is applied. The seed is 3.
- **Roads:** straight vacant runs on every eighth Y line, with one clear cell on
  each side.
- **Land:** owned 3×3 parcels with a hedge on the north edge, 3×3 static
  farmland and 3×3 forest. A 7×7 block around each station stays free for
  development (EXAV-CITY-GROW).
- **Structures:** the catalog places every player-placeable definition once,
  then 1×1 definitions in rotation (fixed, variable at minimum height, half).
  Placement comes in four waves, at Monday to Thursday 09:00. Medium uses
  three, Monday to Wednesday (see [Medium-scene schedule](#medium-scene-schedule)).
- **Completion:** sites complete through the production construction lifecycle
  by Friday 23:00 (minute 8,580). The fixture is accepted there, one hour before
  the Saturday station-score rotation.

Validation runs at acceptance and at every hour of the measured run. It checks:

- admission
- hosted platforms and exact car occupancy
- one callback per train
- every construction and repricing callback is queued
- every listener is a unique city producer
- the heat timer is queued

Missing budget items are recorded as rejections, never dropped silently.

## Reconciliation with EXAV-CITY

| Scene | Proposed trains / cars / stations / structures | Instantiated |
| --- | --- | --- |
| small 64×64×16 | 8 / 32 / 8 / 200 | **8 / 32 / 8 / 200**. All 129 placeable definitions are present (99 fixed, 77 variable, 24 half). Also 128 road cells, 4 parcels (36 properties, 12 fence edges), 36 ground cells, 208 producers/listeners and 272 railway voxels. Pending callbacks: 234 of 65,536. |
| medium 128×128×32 | 32 / 256 / 32 / 2,000 | **32 / 256 / 32 / 2,000** (1,078 fixed, 634 variable, 288 half), all complete at minute 8,580. Also 512 road cells, 16 parcels (144 properties, 48 fence edges), 144 ground cells, 1,788 producers/listeners and 1,088 railway voxels. Pending callbacks: 2,130 of 65,536. |
| large 256×256×64 | 128 / 1,024 / 128 / 10,000 | **Inadmissible under protocol 13** (owner decision, 1 December 2026: recorded, budget not revised, no fixture). A single-wave cost run placed all 10,000 structures, then failed save admission: `City wire limit/format.` |
| extent 1500×1090×45 | 128 / 1,024 / 128 / 10,000 | **Inadmissible under protocol 13**, as for large. |

**Correction (1 December 2026).** For large and extent, the binding constraint
is an admission limit after all. `CityWire.ValidateLimits` caps both of these
at 8,192 (`ProtocolIdentity.MaximumRailwayVoxels`):

- city owners: properties + structures + ground + fence hosts
- the total of construction cells across open sites

A 10,000-structure city cannot be saved or transported under Save11/protocol 13.
Meeting EXAV-CITY-L needs a wire/limit change, which is outside the performance
work. For small and medium, the original analysis below described the
throughput bottleneck, which has since been removed (see
[Construction performance](#construction-performance)):

- **Small scene headroom is large.** It uses 272 of 8,192 railway voxels, 234 of
  65,536 callbacks and a 0.2 MiB city section of the 16 MiB mixed budget.
- **Every construction voxel re-fires.** Each voxel callback re-fires every
  40–120 minutes until done, including nights and weekends. Small needed 55,942
  callbacks for 200 structures.
- **Each callback rebuilds world-wide state.** It scans every structure and
  rebuilds spatial entities. On small (588 entities) that cost 4.2 ms per
  callback.
- **Catalog placement grows with city size.** Placement checks every city
  callback against the queue. On small it took 17 ms p50. On medium it grew
  from 32 ms (250 structures) to 83 ms (2,000 structures).

The large and extent budgets are not revised downward. They are recorded as
infeasible under the current protocol limits.

## Construction performance

The construction-callback and placement costs were reduced on 1 December 2026,
without changing game behaviour. Save bytes, random draws, callback order,
revisions, errors and limits are unchanged. Save hashes generated before the
change guard this: `CityConstructionGuardTests`, and the checkpoint, accepted
and seven-day hashes in `CityCapacityTests`. The probe mode
`--city-construction-cost small|medium|large dir [hours]` places the whole
budget in one wave and runs two construction hours. M1 Max, Release, run
alone:

| Scene (entities) | ms per construction callback, before → after | Placement p50, before → after |
| --- | --- | --- |
| small (588) | 4.1 → 0.44 (marginal 0.08) | 18.8 → 16.0 ms at 200 |
| medium (3,548) | 27.9 → 0.88 (marginal 0.14) | 24.6–80.2 → 13.6–26.3 ms, 250 → 2,000 |

The small fixture build to the accepted minute fell from 256 s to 30 s, with
identical bytes. A progress tick now takes an incremental successor of about
10 µs. Most of the remaining minute cost is train moves, each a complete world
replacement.

## Small and medium measurements

Host: MacBookPro18,2, Apple M1 Max, 64 GiB, 10 logical CPUs, macOS 26.7.1,
.NET SDK 10.0.402, Deno 2.9.8. The probe CLI ran in Release, one scene at a
time, after the construction performance work.

| Measure | Small | Medium |
| --- | --- | --- |
| Accepted save / snapshot packet | 1.62 / 1.59 MiB (accounts 0.89, city 0.20) | 5.89 / 5.65 MiB (accounts 1.60, city 1.50) |
| Reopen (decode) | 76 ms, byte-identical | 192 ms, byte-identical |
| Fixture build to the accepted minute | 29 s | 330 s |
| Construction phase | 6,600 minutes, 55,942 callbacks, 24.7 s CPU, up to 130 open sites. Worst simulated hour 0.6 s | 6,600 minutes, 78,524 callbacks, 292 s CPU, up to 729 open sites. Simulated hour p50 2.6 s, worst 4.3 s |
| 24 h tick p50 / p95 / max | 0.5 / 7.2 / 18.0 ms; 3.0 s CPU | 16.7 / 111.0 / 434.6 ms; 80.2 s CPU |
| Hourly development/heat tick p50 / max | 10 / 18 ms | 230 / 435 ms |
| Midnight (Saturday rotation) | 18 ms | 435 ms |
| Catalog placement p50 / p95 | 13 / 25 ms. Road preview p50 2.2 ms | 17 / 24 ms. Road preview p50 7.1 ms |
| Removal preview p50 / p95 | 2.0 / 2.7 ms. Remove plus re-place p50 2.6 ms | 13.1 / 22.4 ms. Remove plus re-place p50 21.3 ms |
| Managed retained | 41 MiB | 68 MiB |

The slowest nominal clock allows 24 s per simulated hour (400 ms per minute).
Both construction phases are well inside it. In medium, the minute that runs
the hourly development search and heat diffusion together takes 230–435 ms.
Its maximum (the Saturday midnight) exceeds 400 ms. That is a P11 measurement,
not a construction cost.

**Seven-day companions.** Each ran from the accepted save to minute 18,660,
with a twin that is reopened at every midnight and noon.

- **Exact continuation:** the twin's bytes are identical to the live run at
  every whole hour, in both scenes.
- **Development:**
  - Small built 7 automated sites and 27 developed ground cells; producers
    grew from 208 to 241.
  - Medium started no automated site in seven days; producers stayed at 1,788.
- **Account journal:** small filled its 8,192-entry window and folded older
  entries into the baseline.
- **Tick cost:** daily tick p95 was 7–8 ms (small) and 103–111 ms (medium).

The small fixture's bytes equal the pre-optimization build: the save, the
expected save, the day-1 save and the railway. The xunit witness
`CityCapacityTests` reruns the small scene (about 1.5 minutes) and pins those
hashes, including the wave checkpoints.

## Medium-scene schedule

With the original four waves (Monday–Thursday 09:00), medium reached the
accepted minute with 6 catalog sites still open:

- Thursday's wave of 468 fills left 96 sites open on Thursday evening.
- 6 of them were still open after Friday's working hours.

ExAV's `ConstructionSite` (883cf7d) has no completion deadline. Each voxel
re-polls every 40–119 minutes and advances only on weekdays 09:00–17:59, behind
the floor gates, so this was faithful source pacing. Owner decision,
1 December 2026: medium places its fill in **three waves, Monday–Wednesday
09:00**, keeping the Friday 23:00 acceptance and its all-complete rule. Small
keeps four waves and its bytes.

## Findings and owners

- **CITY-CAP-001 — P11 construction throughput: resolved** for the measured
  scenes. A progress callback no longer rebuilds the world. Medium
  construction runs far faster than the slowest clock rate (see
  [Construction performance](#construction-performance)). Voxels still re-fire
  around the clock, as in the source.
- **CITY-CAP-002 — P11 placement cost: reduced, not flat.** The quadratic
  validation is gone. Placement still pays one complete world rebuild, which
  is linear in city size: 26 ms at 2,000 structures and about 120 ms at
  10,000.
- **CITY-CAP-BUDGET — P11:** large and extent are inadmissible under protocol
  13 (8,192 city owners and construction cells); the budget is not revised.
  Small and medium are met. Closing this needs a new owner decision.
- **Browser not measured:** cold decode, frames, feedback, bytes, memory and
  join/save/restart. Use `playwright.city-capacity.config.ts`
  (`city-capacity.spec.ts`, shared capacity harness in `city` mode).
- P4-CAP, FLEET-CAP and STATION-CAP misses remain open. No limit changes and no
  performance acceptance follow from this work.

## Reproduction

```sh
dotnet build tools/TerrainTransportProbe -c Release
dotnet tools/TerrainTransportProbe/bin/Release/net10.0/TerrainTransportProbe.dll \
  --city-capacity small tmp/p7-32-capacity/small     # about 1.5 min
dotnet tools/TerrainTransportProbe/bin/Release/net10.0/TerrainTransportProbe.dll \
  --city-capacity medium tmp/p7-32-capacity/medium   # about 24 min
# Construction cost curves (single wave, two construction hours):
dotnet tools/TerrainTransportProbe/bin/Release/net10.0/TerrainTransportProbe.dll \
  --city-construction-cost medium tmp/city-cost-medium 2
# Browser, after fixtures exist and the client/Release server are built:
cd web && FREETRAIN_CITY_CAPACITY_SCENES=small \
  deno run -A npm:@playwright/test@1.64.1 test --config playwright.city-capacity.config.ts
```

The [result manifest](parity/city-capacity-results.json) binds the hashes of:

- each fixture's save, railway, expected save and content
- the raw reports
- the probe, harness and build

## Validation

The following passed:

- the test project compiles in Release with no warnings
- `deno task check:browser-tests` (3/3)
- the new Playwright configuration lists its P7-32 test
- the summarizer accepts the small and medium evidence
- `git diff --check`

After the construction performance work (1 December 2026):

- the full Release .NET suite passed (2,682/2,682)
- `CityCapacityTests` passed with every pinned hash
- `CityConstructionGuardTests` passed (2/2)

The Deno suites and all Chromium runs were not executed.
