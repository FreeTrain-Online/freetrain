# P7-32 — Legal city/development capacity and resources (partial)

1 December 2026. **Partially delivered, wrapped up early by owner request.** The
small EXAV-CITY scene meets its proposed budget and is fully measured in the
domain. The medium scene was built to its full structure count but stopped before
its construction completed. Large and full-extent scenes were not instantiated.
No Chromium measurement ran. No production code changed. Save11/protocol13 and
every admission limit are unchanged.

## Fixture recipe

`tools/TerrainTransportProbe/CityCapacity.cs` (`--city-capacity small|medium|large|extent
directory`) builds every item through its production preview/commit operation on
P4's reciprocally checked 36-cell rings:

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
  Placement comes in four waves, at Monday to Thursday 09:00.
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
| medium 128×128×32 | 32 / 256 / 32 / 2,000 | Built: 32 / 256 / 32 / 2,000 structures, 512 road cells, 16+16+16 land blocks. **Not accepted.** The run was stopped at minute 6,780 (Thursday 17:00) with 142 sites still open. |
| large 256×256×64 | 128 / 1,024 / 128 / 10,000 | **Not attempted.** |
| extent 1500×1090×45 | 128 / 1,024 / 128 / 10,000 | **Not attempted.** |

The binding constraint is **construction throughput, not footprint or an admission
limit**:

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

So the 10,000-structure proposal is not shown to be infeasible by count. Its
production construction is projected to take hours of CPU on this host. The large
and extent budgets remain open with a P11 owner and are not revised downward
here.

## Small-scene measurements

Host: MacBookPro18,2, Apple M1 Max, 64 GiB, 10 logical CPUs, macOS 26.7.1,
.NET SDK 10.0.402, Deno 2.9.8. The probe CLI ran in Release. The medium run was
running at the same time, so timings are indicative only.

| Measure | Result |
| --- | --- |
| Accepted save / snapshot packet | 1.62 / 1.59 MiB. Accounts 0.89 MiB, city 0.20 MiB. |
| Reopen (decode) | 74 ms, byte-identical |
| 24 h tick p50 / p95 / max | 0.6 / 23.1 / 56.8 ms. 9.0 s CPU for 1,440 minutes. |
| Hourly development burst p50 / max | 33 / 57 ms (24 searches, 8 plans) |
| Midnight (Saturday rotation) | 52 ms |
| Heat diffusion ticks | 32 / 57 ms |
| Construction phase | 6,600 minutes, 55,942 callbacks, 253 s CPU. Up to 130 open sites. Worst simulated hour 6.7 s CPU (slowest nominal rate: 24 s). |
| Catalog placement p50 / p95 | 17 / 35 ms. Road preview p50 2.1 ms. |
| Removal preview p50 / p95 | 4.7 / 9.6 ms. Remove plus re-place p50 5.6 ms. |
| Managed retained | 41 MiB |

**Seven-day companion.** It ran from the accepted save to minute 18,660, with a
twin that is reopened at every midnight and noon.

- **Exact continuation:** the twin's bytes are identical to the live run at
  every whole hour.
- **Development:** it built 7 automated sites and 27 developed ground cells.
  Producers grew from 208 to 241.
- **Account journal:** it filled its 8,192-entry window and folded older
  entries into the baseline.
- **Tick cost:** daily tick p95 stayed between 23 and 28 ms.

The xunit witness `CityCapacityTests` reruns this scene (about five minutes).

## Medium-scene partial measurement

The medium run lasted 79 simulated hours after placement began. In 78 of them,
wall time per simulated hour exceeded the 24 s that the slowest nominal clock
allows (p50 35 s, p95 65 s, max 88 s). Open sites peaked at 535. All 2,000
structures were placed legally. The raw log and its hash are in the
manifest.

## Findings and owners

- **CITY-CAP-001 — P11 construction throughput:** construction callbacks cost
  time in proportion to world entities. Every voxel re-fires around the clock.
  A 2,000-structure city builds slower than the slowest clock rate.
- **CITY-CAP-002 — P11 placement cost:** catalog previews grow linearly with the
  city's callback count (`CityCandidate` validation).
- **CITY-CAP-BUDGET — P11:** the medium, large and extent scenes have no
  accepted fixture. EXAV-CITY-M/L remain proposals, neither met nor revised.
- **Browser not measured:** cold decode, frames, feedback, bytes, memory and
  join/save/restart. Use `playwright.city-capacity.config.ts`
  (`city-capacity.spec.ts`, shared capacity harness in `city` mode).
- P4-CAP, FLEET-CAP and STATION-CAP misses remain open. No limit changes and no
  performance acceptance follow from this work.

## Reproduction

```sh
dotnet build tools/TerrainTransportProbe -c Release
dotnet tools/TerrainTransportProbe/bin/Release/net10.0/TerrainTransportProbe.dll \
  --city-capacity small tmp/p7-32-capacity/small
python3 scripts/summarize-city-capacity.py --browser ''
# Browser, after fixtures exist and the client/Release server are built:
cd web && FREETRAIN_CITY_CAPACITY_SCENES=small \
  deno run -A npm:@playwright/test@1.64.1 test --config playwright.city-capacity.config.ts
```

The [result manifest](parity/city-capacity-results.json) binds the hashes of:

- the fixture, railway, expected save and content
- the raw report
- the medium log
- the probe, harness and build

## Validation

The following passed:

- the test project compiles in Release with no warnings
- `deno task check:browser-tests` (3/3)
- the new Playwright configuration lists its P7-32 test
- the summarizer accepts the small evidence
- `git diff --check`

The xunit capacity test, the wider .NET/Deno suites and all Chromium runs were
not executed in this wrap-up.
