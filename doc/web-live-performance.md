# Live world update performance — 14 November 2026

## Protocol 12 compact mixed state

Protocol 12 projects cash and a bounded journal cursor for the live session. It retains railway owners and their voxels, fleet and station records, city rendering and editing fields, and the callback metadata used to validate the graph. Land inspection obtains current values from the server. Save 11 remains the source for journal history, all three heat buffers, and deterministic continuation.

Each mixed delta addresses an exact predecessor and carries sparse keyed changes. A missing member reuses the immutable predecessor. A removal names an existing key, and an explicit order preserves ordered collections. A coalesced delta that exceeds the ordinary frame size uses the complete size-checked live snapshot. Deployment pairs the server and web build at protocol 12. [Contract and rollout](../prototype/protocol/README.md#compact-mixed-publications)

On the frozen 400×600 two-train scene, Chrome received 95.5 KB/s over 39.1 seconds at 1× and rendered the final server revision. The p95 parse and apply times were 0.5 and 13.1 ms. A matched serialization replay puts a typical heat-change delta at 10.6 KB, down from 2.80 MB. Padding the journal from 3,050 to 8,000 entries leaves all 340 matched compact frame sizes identical.

## Bounded live delivery

Mixed worlds trial a 200 ms publication slot for confirmed train motion and
other live state. Commands and ordered effects can publish between slots.
Simulation pacing continues at 50 ms. The train player uses a 200–400 ms
adaptive steady-play buffer. Startup and foreground return keep their own
history fill and pacing calibration. [Applied state credit](../prototype/protocol/README.md#applied-state-credit)

The socket worker differences and encodes a target once it can send it.
`NetworkOptions.OutputCapacity` bounds retained receipts and effects, which
also share a 256 KiB serialized budget per peer. A negotiated peer can have one
ordinary frame of up to 16 MiB in flight or awaiting browser application.
The ordinary send deadline is two seconds and the ordinary retention budget is
five seconds. Bulk transfers have a 30-second total budget, including writer
wait and packing. The socket phase also uses five seconds plus estimated wire
bytes at 500 KB/s, within that total. Up to two bulk writers run concurrently.
After a full state is confirmed, staged work gets five seconds to drain, with
an absolute retention limit of 35 seconds for ordinary work.

Output-limit warnings report queued, sending and awaiting bytes and the oldest
retained work by connection. The `session.state.applied.age` histogram measures
staging through browser application and the return of the acknowledgement.
Debug transfer logs split writer wait, packing, WebSocket send and actual frame
bytes. The browser reports its own application milestones in the playback probe.

The sections below document the previous protocol 11 optimization and earlier measurements.

The 400×600 checkpoint with two trains, two live stations and six city buildings
exposed repeated transmission and validation of unchanged city heat, plus broad
terrain-mask scans on train moves. The initial normal-speed recording used
91–94% of a browser CPU core, delivered 7–8 MB/s of decoded WebSocket payload,
and had 367–400 ms p95 browser frame gaps. Detailed baseline evidence is in
`tmp/live-performance-2026-11-14/analysis.md`.

## Heat references (protocol 11)

`Delta.cityHeatBaseRevision`, when present, equals both the delta's
`baseRevision` and the receiving client's current revision. The delta's
`mixed.city.heat` retains its horizontal/vertical dimensions and carries empty
`q`, `back` and `rho` arrays. This explicitly references the exact heat buffers
in that immutable predecessor, within the same world epoch. The client checks
the base, dimensions, placeholder and validated predecessor before reconstructing
the full read state. Empty buffers without a reference, references without city
state, mixed full-buffer/reference payloads and wrong bases are rejected.

The publisher compares all three buffers by exact Single bits before referencing
them. Changed heat, newly introduced city state, joins, resync and replacement
snapshots carry complete buffers. Saves and checkpoints continue to store full
heat in Save 11; no migration or compatibility negotiation was added. Protocol
10 clients receive the existing HTTP 426 response and must refresh alongside
the server update. Limits and coherent base-to-successor publication are unchanged.

## Validation reuse

The client compares incoming mixed records by value and retains equal immutable
subtrees. Revisions alone never authorize reuse. This makes unchanged geometry,
account history and heat available by identity, without serializing the complete
mixed graph for every clock/movement update.

Geometry certificates cover terrain data, owner classification, footprints,
railway components, slopes and tunnel backups. Runtime station counters, city
timers and construction state are checked separately. Natural terrain validation
can survive mixed-owner changes only when all terrain owners, terrain data and
tunnel backups remain identical. Changed geometry still receives full spatial
validation. Heat certificates require immutable buffers and retain dimension checks.
Entity indexes are shared between city, fleet, station and successor checks and
owned weakly by immutable arrays, allowing obsolete worlds to be collected.

Objects and short arrays in a read are frozen. Long arrays are recorded in a
`WeakSet` instead, because Safari visits every element when `Object.isFrozen`
reads a frozen array and reads its elements more slowly. Client code asks
`isImmutable` in `immutable-sharing.ts`, which knows both. In WebKit 27.2 this
raised the medium developer city from 11 to 46 fps standing still and from 6 to
36 fps panning (26 December 2026, headless, 1600×1000 at 2× pixels). Chrome
stayed at 60 fps.

Successor checks still reject journal rewrites, allocator/revision rewind,
unversioned owner changes, invalid passenger/provider graphs and stale bases.
The voxel payload check visits actual voxel/slope owners instead of iterating
every natural terrain entity on every update.

## Renderer invalidation

The renderer caches a key of visual inputs when read state changes. Heat,
accounts, station counters and scheduler-only changes do not prepare a new static
scene. Car poses/reversal, rail components, platform appearance, construction art,
terrain and presentation variants still invalidate their visual dependencies.

Ground masks are grouped into projected 64-pixel buckets. A train-only change
does not inspect the complete previous terrain operation list. Changes to static
masks conservatively map affected buckets back into ground columns over the full
height range, then compare their mask signatures. Existing source depth order,
old/new damage bounds, overlap replay and alpha picking are preserved.

## WebGL2 map (prototype, opt-in)

`/?renderer=webgl2` paints the terrain, structures and trains with WebGL2 on a
canvas below the existing one. Previews, names and selection stay on the 2D
canvas, and picking, scenes and draw order are the same code for both. Canvas 2D
remains the default; the start page demo and the PNG export always use it.

- `webgl-sprites.ts` holds the shaders, the texture atlas and the buffers.
  `webgl-map-view.ts` packs each terrain operation as one 32-byte instance in the
  existing paint order, for the view and a margin around it. Panning and zooming
  within the margin rebuild nothing; a local edit replaces only its columns.
- No picture of the map is kept. Each frame paints the visible rows again, so a
  moving train needs no damage replay. `TrainCompositor.layers` names, for each
  moving car, the operations that hide it; those are cut out of the car.
- A lost context, a missing WebGL2 or art that does not fit falls back to Canvas
  2D. `data-renderer` on the map canvas names the painter in use.

Measured on 26 December 2026 on one Mac, headless, with the medium city and its
moving trains, in frames per second (standing still / panning / zoomed out):

| Browser | Canvas 2D | WebGL2 |
| --- | --- | --- |
| WebKit 27.2, 1600x1000 at 2x | 42 / 29 / 15 | 60 / 60 / 60 |
| Firefox, 1560x875 at 1x | 57 / 33 / 12 | 117 / 119 / 119 |

Against Canvas 2D at whole-number scales, no pixel differs by more than 48 of 255
and most are equal; the rest are antialiased polygon edges. At fractional zoom
about 0.1% of the pixels pick the neighboring texel, but some 16% at 0.5x in
WebKit, whose canvas rounds such ties the other way than Chrome's. `webgl-map-view.test.ts`
compares patched maps with fresh ones, and `webgl-renderer.spec.ts` compares both
painters in the live app and loses the context.

## Verification

Regression coverage checks exact heat reuse and replacement, malformed references,
signed-zero changes, station-only updates against full validation, stale/malformed
owners, no full terrain-operation scan for ordinary car moves, and coverage of
every changed full-render column during city stage/build/removal transitions.
Existing rendering, save/reopen, station, fleet and contract suites also apply.

Validation completed with 2,395 server tests, 408 client tests, two memory
retention checks, and nine browser checks covering English/Japanese construction,
city transport and checkpoint continuation, train startup/speed/focus recovery,
and departure sound including retries, reconnect and rejected callbacks. Content,
generated-contract, locale and Svelte checks pass. The sound cases were rerun
with their complete generated fixtures after an initial missing-fixture failure.

## Checkpoint measurements

The same preserved checkpoint was restored for each scenario in a disposable
Release server. Both baseline and optimized runs used headless Chromium 156,
1440×1000, DPR 1, zoom 150%, the same camera, and approximately 12.5-second
recording windows. Normal-speed results were repeated independently:

| Metric | Baseline | Optimized |
|---|---:|---:|
| Client task CPU, % of one core | 91–94% | 40–41% |
| Browser frame cadence (rAF callbacks/sec) | 11–12 | 55–56 |
| Frame gap p95 | 367–400 ms | 16.8 ms |
| Incoming WebSocket application payload | 7.1–8.0 MB/s | 1.13–1.17 MB/s |
| `applyDelta` inclusive sampled time/window | 8.65–8.70 s | 1.10–1.17 s |
| `validMixed` inclusive sampled time/window | 5.16–5.56 s | 0.66–0.68 s |

The representative unchanged-heat delta falls from about 2.12 MB to 187 KB,
approximately 91% fewer bytes. Total bandwidth falls about 84–85% in paired
runs; the optimized client receives more individual publications, so total
traffic reduction differs from the per-message reduction. Validation timings
are nested within update timings and must not be added together.

With sound enabled the optimized recording used 44% client CPU, had 16.8 ms
p95 frame gaps, and recorded three media playback calls. Discrete rendering
used 22% client CPU. Fast-speed results depend on the trains' waiting/movement
phase and should not be treated as a normalized renderer comparison.

The independent repeat reported no page errors or console warnings and checked
that the rendered revision caught up exactly with the paused authoritative save.
Three 139–181 ms long tasks remain in that recording. Server CPU remains around
1.5 CPU-seconds per second; server serialization/admission work was outside
these first three optimizations. Individual scenario windows are short, and
frame cadence counts browser callbacks rather than distinct painted game frames.

Evidence: `tmp/live-performance-2026-11-14/{report.json,repeat/report.json}`
contains the baseline; `after/report.json` and `after-repeat/report.json` contain
optimized results. `cpu-attribution.json` contains source-mapped samples, and
`after/build-assets/` preserves the matching bundles/maps. The temporary
`tmp/profile-live.ts` harness can rerun the preserved checkpoint with
`PROFILE_SAVE`, `PROFILE_OUTPUT` and optional `PROFILE_CASES=running` overrides.

These changes do not close the broader P11 capacity, native fidelity or
multi-client performance gates.
