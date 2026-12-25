# Backend benchmarks and correctness checks

Performance numbers are informational. CI publishes a base-versus-PR comparison
for human review; there are no allocation, timing or payload-size thresholds.
The normal C# tests still enforce deterministic state and protocol correctness.

## PR report

`.github/workflows/backend-benchmarks.yml` checks out the exact PR head and its
base commit and runs both on the same Ubuntu runner. It installs the PR's same
benchmark harness into the disposable base checkout, so a base without the new
benchmark files can still be measured. Production sources and base package
dependencies stay at their respective commits.

Three fresh test processes per version run in alternating base/head order. The
report shows:

- Median milliseconds per operation and the minimum–maximum range.
- Median allocated bytes per operation and percentage changes for both metrics.
- Whether initial/final canonical saves and operation counts match.
- Exact commit SHAs, sample success counts and a link to the raw measurements.

Missing samples, build/test errors and changed states remain visible. Percentage
comparisons are omitted for incomplete samples or different workloads. A slower
or more allocation-heavy implementation does not fail the benchmark job.

Numbers appear in the job summary and the `backend-benchmark-report` artifact,
including JSON measurements, TRX results and build/test/SDK logs. A separate
publisher creates or updates one bot comment on the PR and skips obsolete heads
and older benchmark runs. Manual runs accept an optional `base_ref` and publish
the summary/artifact without creating a PR comment.

The read-only benchmark workflow executes PR code. The write-enabled publisher
executes only default-branch code and validates the downloaded JSON as data; it
does not run PR scripts or binaries. PR lookup comes from GitHub's commit/PR APIs,
including fork PRs whose `workflow_run.pull_requests` list is empty. No personal
access token is needed. The publisher workflow must first exist on the default
branch, as required by [GitHub's `workflow_run` trigger](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#workflow_run).

## Local runs

Run correctness checks and print one set of measurements:

```sh
FREETRAIN_BACKEND_PERFORMANCE_OUTPUT="$PWD/tmp/backend-measurements" \
  dotnet test tests/FreeTrain.Online.Tests -c Release \
  --filter 'Category=BackendPerformance' --logger 'console;verbosity=detailed'
```

Use an absolute measurement output path. For the same comparison as CI, prepare
a **fresh, clean, disposable base checkout** and a separate PR checkout:

```sh
python3 scripts/benchmark-backend.py \
  --base /tmp/freetrain-base --head "$PWD" \
  --output "$PWD/tmp/backend-comparison" --repetitions 3
node .github/scripts/backend-benchmark-report.cjs \
  tmp/backend-comparison/report.json > tmp/backend-comparison/summary.md
```

The comparison output directory must be new or empty. The runner overlays only
the two benchmark C# sources, their expected-state JSON and the corresponding
resource entry in the base test project. It restores locked dependencies and
builds both versions in Release. Always inspect failed build/test logs when a
base's APIs or save contract are incompatible with the PR harness.

## Scenarios and correctness

The fixture uses only bundled public content and never reads a developer save,
`tmp/`, Chromium or a live server. Both map sizes contain two purchased/deployed
three-car trains, two stations/platforms and six active city construction sites.
The small map is 64×64×24 with 1,024 natural owners; the large map is 400×600×24
with 55,179. Dynamic content is built through production domain operations;
literal natural owners are installed once outside the measurement.

| Cases | Measured operation |
|---|---|
| Small/large mixed simulation | One minute, averaged across 64 minutes |
| Midnight boundary | One minute, averaged across four minutes |
| Small/large unchanged replacement | One replacement, averaged across 32/three calls |
| Running publication, one/four peers | One 50 ms tick, averaged across 17 ticks |
| Paused publication, one/four peers | One 50 ms tick, averaged across 128 ticks |

Construction, heat diffusion and hourly callbacks execute within the daytime
window. The midnight case exercises daily/hourly station work and stopped trains.
The publication cases use real `NetworkSession.Tick`, publication and queue code,
followed by the socket sender's JSON encoding. They drain in-memory queues;
socket I/O, joins and backpressure are outside this benchmark.
The harness binds the server's cached outbound encoder when available, falling
back to the original JSON encoding on older base commits. Delegate lookup occurs
outside measurement, so comparisons include the actual encoding work for each
version.

The nine measured cases and a tenth retention test still enforce:

- Fixed operation counts and complete canonical save hashes from
  `backend-expectations.json`, covering geometry, accounts, clock/queue, random
  streams and all heat buffers. These are behavior expectations, not performance
  baselines. Do not refresh them merely to accept an optimization.
- Exact save/reopen continuation and real train/construction/station progress.
- Correct per-peer delta bases, full heat on diffusion and empty-buffer references
  for unchanged heat; paused worlds send no deltas.
- Collection of obsolete worlds while the current session remains alive, guarding
  against history chains in future validation certificates and occupancy caches.

These invariants run in the normal C# suite. Each benchmark sample also runs them
and retains its test exit status in the report.

## Refreshing expectations after a content change

The expectations record the bundled `catalogHash` as well as complete save hashes.
Saves embed this identity in required packs and content bindings, so a bitmap-only
catalog change also changes every save hash. The harness reports a catalog
mismatch before comparing save hashes, while still writing measurements for review.
When the comparison runner overlays the head harness onto a base with a different
catalog, that base also reports the mismatch; inspect its recorded measurements
and test log rather than treating it as an optimization regression.

To refresh expectations deliberately:

1. Run the focused local command above with a new absolute measurement output
   directory. Measurements are written even when the pinned checks fail.
2. Review the content change and verify the saved-state differences. For an
   identity-only change, use a disposable diagnostic copy of the harness to
   substitute the previous catalog identity before hashing, and require all nine
   initial/final hash pairs to match the previous expectations. Keep this
   substitution out of the committed harness. If other state changed, review
   those differences explicitly before accepting new expectations.
3. Set `catalogHash` in `backend-expectations.json` to the value in
   `src/FreeTrain.Online.Content/bundled-v2.sha256`, and copy each reviewed
   measurement's `initialSha256` and `finalSha256` into its corresponding case.
   Preserve the operation counts and full-save hash assertions.
4. Rerun the focused tests and the full C# suite. Include the reason for the
   refresh and the state-comparison evidence in the change description.

The pins were refreshed again on 21 December 2026 when the bundled pack id changed
from `exav-stable-bundled` to `fto-bundled` (a clean break: saves bearing the old id
no longer load). With a disposable diagnostic copy of `SaveCodec` that wrote the old
id in place of the new one (and mapped it back on load), all nine initial/final hash
pairs here and the other pinned-save tests (city construction trace and branch, city
and economy capacity, startup scenario) reproduced their previous values. The
committed balance-sheet and registered-bookings fixtures differ from their previous
bytes only in the id.

The pins were refreshed on 21 December 2026 for Save 16, which stores city heat as
compact base64 buffers (`HeatCodec`). With a disposable diagnostic copy of `SaveCodec`
that wrote `"saveVersion":15` and heat as JSON number arrays again (and admitted them
on load), all nine initial/final hash pairs here and the other pinned-save tests (city
construction trace and branch, city and economy capacity, startup scenario) reproduced
their previous values, so only the version and heat encoding changed. Every migrated
fixture's heat also decodes to exactly its previous Save 15 numbers.

The pins were refreshed again on 19 December 2026 after four catalog-only commits
(`559c078e` vehicle sprites, `e865f8d4` plugin consolidation and English-source
localization, `54330bd1` inert plugin code purge, `ab0a01b9` BMP-to-PNG assets)
had left the save pins at the `559c078e` catalog identity (`ca5ba93b…`). With a
disposable diagnostic patch that wrote `ca5ba93b…` in place of the current identity
(and mapped it back on load), all nine initial/final hash pairs here and the other
pinned-save tests (city construction trace and branch, city and economy capacity,
startup scenario) reproduced their previous values. The `54330bd1` and `ca5ba93b…`
saves of the small scene also differ only in their catalog identity fields.

The pins were refreshed again on 16 December 2026 when the road-car sprite sheet
was redrawn (a lower city bus with a distinct windshield and rear, and head and
tail lights on every vehicle; `cars.png` only). With a disposable diagnostic patch
reporting the previous catalog identity, all nine initial/final hash pairs here
and the other pinned-save tests (city construction branch, city and economy
capacity, startup scenario) reproduced their previous values.

The pins were refreshed again on 16 December 2026 when the original road-car
plugin was retitled 自動車 and credited to C477@2両目 (title, author and a
heritage comment in its manifest only). With a disposable diagnostic patch
reporting the previous catalog identity, all nine initial/final hash pairs here
and the other pinned-save tests (city construction branch, city and economy
capacity, startup scenario) reproduced their previous values.

The pins were refreshed for STRETCH-ROAD-CARS (16 December 2026): the bundled
catalog gained the original road-car plugin and saves became Save 15. Substituting
the previous catalog identity and `"saveVersion":14` reproduced all nine previous
initial/final hash pairs, so only the header bytes changed.

The pins were refreshed for commit `99c67d5a`'s bitmap alpha correction.
Replacing only its new catalog identity with the preceding identity reproduced
all 18 previous save hashes; the behavior and retention checks also passed.

P7-26 added the hourly development timer to every active city, so the five
final hashes of the minute and running-publication cases were refreshed. A
semantic comparison of the small, large and midnight final saves against the
preceding commit differed only in the new `city/development` timer, FIFO
registration/order numbers and world/session revisions. Heat buffers, accounts,
construction progress, station logs and random streams were identical, and the
initial hashes and operation counts were unchanged.

P8-13's stock market data changed the catalog identity again. With the previous
identity substituted before hashing, all 18 initial/final hashes reproduced the
preceding expectations, and the operation counts were unchanged.

P8-14 opens the stock market in every bundled mixed world on its first minute
(ECON-D037), so the same five final hashes were refreshed. With the opening
disabled in a disposable diagnostic copy, all 18 initial/final hashes reproduced
the preceding expectations; the initial hashes and operation counts are unchanged.
The running-publication cases now also measure stock-bearing deltas (an opening or
six-hourly update republishes the whole `stocks` field) against their own recorded
bound, while every other delta keeps the 100,000-byte bound.

P8-16 moved saves to Save14 (the stock market news log), so all 18 initial/final
hashes were refreshed. With saveVersion rewritten to 13 and the news log removed
in a disposable diagnostic copy of `SaveCodec`, all 18 reproduced the preceding
expectations; the operation counts are unchanged.

The pins were refreshed on 25 December 2026 for commit `f01f27b3`, which converted
plugin manifests to colour-and-sprite children and corrected prices. In the pinned
saves, only the converted building's definition ID (`{BC43CE38…}` became
`…-0:0`), its price (20,000,000 became 2,000,000) and the resulting cash differ. At the
commit before it (`8da8d6f3`) the previous pins still pass. The city and economy
capacity pins were refreshed for the same reason. The world-default departure bell added
at the same time changes no pinned save: a world without that choice writes no new field.

## Interpretation

`GC.GetAllocatedBytesForCurrentThread` brackets synchronous operations with no
`await` inside the measurement. Setup, warmup, reporting and save/reopen checks
are excluded. An operation moved to another thread needs a revised measurement
scope. Shared-runner timing is noisy; three samples and ranges provide context,
not statistical confidence or a performance verdict.

Use the live profiling harness for process/native/GC CPU, real sockets, sustained
load and end-to-end latency. Review improvements against the PR's freshly measured
base rather than a machine-specific checked-in allocation allowance.
