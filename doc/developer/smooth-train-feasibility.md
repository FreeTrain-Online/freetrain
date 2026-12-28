# Smooth gameplay train animation: feasibility

Assessment: 3 November 2026. **Feasible as a presentation enhancement while
retaining the authoritative voxel simulation.** First prove smooth rendering with
existing movement times and accounting, and provide multiple shared game-clock
rates. Continuous physical train simulation would be a separate, substantially
larger gameplay change.

**Owner direction, 3 November 2026:** preserve the relationship between train
speeds and every other game system. Offer various slow/fast clock settings that
scale the entire simulation together. Train-only timing changes and economic
coefficient rebalancing are outside this enhancement.

This is a code-based assessment and experiment specification. The shared clock
toolbar and initial live flat-track animation slice are recorded below. Economic
coefficients remain unchanged, and the remaining experiment gates stay open.
Frame rates and latency budgets below are proposed acceptance targets, not measured
results. Existing P5 gates retain their recorded status.

## What the current code establishes

| Concern | Current implementation | Consequence |
| --- | --- | --- |
| Attract train | [DemoRailway](../../web/src/lib/demo-railway.ts), [demoCar](../../web/src/lib/demo-railway-path.ts): continuous quadratic path, tangent quantized to 16 planar directions, each follower samples the path separately | Existing art can depict subvoxel movement without generating new images. The demo uses an entirely known decorative route. |
| Paint cadence | [MapView](../../web/src/MapView.svelte): requestAnimationFrame loop, decorative repaint capped at 30 Hz; live scene repaints on invalidation | Live motion needs its own animation invalidation, with hidden-tab and reduced-motion handling. |
| Movement authority | [FleetMovement.Tick](../../src/FreeTrain.Online.Simulation/FleetMovement.cs): one head step, occupancy check, shift predecessor states through the consist | Fractional rendered positions need not enter occupancy, controllers, collision checks or saves. |
| Atomicity | [MixedSessionState.AdvanceOneMinute](../../src/FreeTrain.Online.Simulation/MixedSessionState.cs): detached minute, validation, then commit | Any presentation history must describe committed minutes only, including rollback after a later callback fails. |
| Time and publication | [NetworkSession](../../src/FreeTrain.Online.Server/NetworkSession.cs): nominal 50 ms pump, one game minute per running pump, publication in 100 ms slots | A fast train can make two moves between publications. Publications may also coalesce during a chunked transfer. |
| Fleet wire state | [FleetWire](../../src/FreeTrain.Online.Persistence/FleetWire.cs), [wire contracts](../../src/FreeTrain.Online.Contracts/WireContracts.cs): current per-car poses, stable IDs, move count and future callback queue | Current snapshots do not provide every intervening pose or the time of each completed movement. A due callback is not a promise of a successful next move. |
| Rendering | [RailwayRenderPlan](../../web/src/lib/railway-renderer.ts), [TerrainScene](../../web/src/lib/terrain-renderer.ts), [TerrainViewport](../../web/src/lib/terrain-viewport.ts): car operations participate in source traversal and retained terrain images | Smooth cars need dynamic composition and matching picks; repainting/rebuilding the complete scene every animation frame is unsuitable. |
| Car art | [train-renderer](../../web/src/lib/train-renderer.ts): planar angles, source curve anchor offsets, separate slope selectors/height offsets | The demo's planar curve cannot be copied unchanged onto slopes, reversals or junctions. |

The six bundled train declarations contain two fast, two medium, one slow and one
superb formation. [RollingStockCatalog](../../src/FreeTrain.Online.Content/RollingStockCatalog.cs)
maps these to 2, 3, 4 and 1 game minutes per voxel respectively. These counts came
from the prepared catalog at the time of the feasibility study.

At the nominal current running rate:

| Native speed | Game minutes / voxel | Wall ms / voxel | Frame intervals at 60 Hz | Frame intervals at 30 Hz |
| --- | ---: | ---: | ---: | ---: |
| Superb | 1 | 50 | 3 | 1.5 |
| Fast | 2 | 100 | 6 | 3 |
| Medium | 3 | 150 | 9 | 4.5 |
| Slow | 4 | 200 | 12 | 6 |

The attract train takes **650 ms per voxel** and uses one of the fast formations.
Its gameplay equivalent currently takes **100 ms**, a 6.5× difference. The entire
game day currently takes a nominal **72 real seconds**. These are arithmetic
consequences of configured rates, not timing measurements under load; the server
explicitly skips unbounded catch-up after stalls. Smoothing alone will retain this
fast pace and the fastest stock will still have few visible frames per voxel.

## Historical clock settings

Both FreeTrain SE's [MainWindow](https://github.com/rdmark/FreeTrainSE/blob/master/FreeTrain/core/framework/MainWindow.cs)
and pinned ExAV `883cf7d:trunk/core/framework/MainWindow.cs` expose Pause plus
four running settings:

| Setting | Desktop timer interval | Game minutes per timer event | Nominal wall ms / game minute | Relative to Normal |
| --- | ---: | ---: | ---: | ---: |
| Slow / ゆっくり | 200 ms | 2 | 100 | 0.5× |
| Normal / 普通 | 100 ms | 2 | 50 | 1× |
| Fast / 高速 | 50 ms | 2 | 25 | 2× |
| Ultra / 最高速 | 1 ms selects a special loop | 2 per loop iteration | Workload-dependent | As fast as possible |

The timer handler calls `clock.tick()` **twice**, and each accepted tick advances
one game minute. Reading the timer intervals alone overstates the time per minute
by two. Ultra pumps UI events and repeats ticks until its conditions change; it
is not a fixed 1 ms/game-minute or guaranteed multiplier. Desktop focus/controller
guards can suppress advancement, and timer/workload limitations affect actual
throughput. This is verified source behavior, not a desktop timing measurement.

The current web rate therefore matches historical **Normal** nominal throughput.
Multiple clock settings are already deferred source-parity work under MAN-T01 /
MAN-A01 in [P1-02](../parity/parity-clock.md), with delivery assigned to P9. Smooth
animation is the separate enhancement; shared speed controls should be linked to
that existing requirement rather than treated as entirely new stretch scope.

Preserve Slow/Normal/Fast semantics and add slower settings for comfortable train
viewing, for example 0.125× and 0.25× alongside 0.5×, 1× and 2×. Treat the exact
extra presets and default as visual/playtest choices. A web equivalent of Ultra
needs bounded simulation batches, input responsiveness and measured capacity,
rather than copying the desktop's unbounded loop. Every preset advances all
systems through the same ordered game minutes; only wall-clock pacing changes.

## Recommended design

Keep the voxel simulation authoritative. Each car gets a separate ephemeral
render pose: fractional position, sprite selector and stable TrainId/CarId. Only
the renderer consumes this pose. Placement, track edits, inspector values,
occupancy, accounts and saves continue to use committed state.

Start with interpolation of **confirmed history** on a delayed timeline. The
buffer must cover the movement interval as well as publication/delivery jitter:
the future endpoint of a 200 ms segment is not confirmed until its final move.
Try 350–450 ms initially for current bundled speeds and measure actual jitter
before choosing a default. This is a proposed total presentation delay relative
to the server timeline; excessive delivery delay causes underruns. It does not
delay command processing. A local monotonic render clock tracks
authoritative simulation minutes and shared playback rate. It must freeze on
pause/stall and reset on reconnect, epoch replacement and visibility restoration.
Use differences of the existing large integer minute values before conversion to
bounded floating-point interpolation intervals.

For a first controlled replay, capture each committed minute locally. For reliable
live operation at current speed, add a bounded presentation history carrying
per-train/per-car pose transitions with game minute, ordered identity and
discontinuity markers. Stage transitions until the complete minute commits. Send
every transition since the peer's last queued publication, including multiple
moves in one publication; define sequence/gap detection and a current-pose reset
when a peer falls behind the bounded history. A chunked snapshot must either
retain the matching history or explicitly reset it. This is a new, validated
transport contract; the history does not need to enter durable saves.

Interpolating the last two ordinary snapshots is useful only as a limited
straight-track experiment. On a skipped curve it cuts across scenery; on a
junction it can choose a path that never happened. Re-running controllers in the
browser would also risk different choices or extra random draws. Preserve the
actual intermediate route instead. A higher publication rate alone does not
resolve coalescing or stalls.

Follow each stable car ID through its own recorded route. Reuse the demo's idea
of position/tangent sampling and existing angular frames, with geometry derived
from actual entry/exit ports. Its midpoint-to-midpoint Bézier convention differs
from the source car's voxel pose and curve anchor offsets: explicitly define the
new visual anchors, avoid applying both curve corrections, and verify continuous
joins. Parameterize progress by distance within each timed segment where needed
to avoid an unintended speed pulse around bends. Preserve native per-voxel timing,
including its cardinal/diagonal distinction, during the first experiment; changing
travel time by geometric distance would be a gameplay decision.

Flat motion is the first milestone. Slopes need a continuous projected rail
centerline that reconciles the four authored ramp offsets with discrete Z
changes. Quantized pitch/direction artwork may remain visible even with perfectly
smooth translation. Prove both travel directions and ramp/flat joins before
claiming slope support. New art is optional future quality work, not an initial
requirement.

Treat reversal as a change of formation orientation and order, while preserving
car IDs; never interpolate a car to another car's index. Missing-track reversal,
blocked movement, deployment/withdrawal, Outside transitions and world replacement
need explicit hold/reset rules. Never extend a route beyond confirmed history.
On history underrun, hold the last confirmed pose; on a gap, reset instead of
inventing intermediate track. Pause should settle immediately to the committed
pose and discard buffered travel; Step should show the exact resulting pose.
Those explicit controls take precedence over seamless visual continuity.

## Rendering is the main implementation risk

The demo draws all cars over a cached backdrop. Real maps need the existing
ordering of terrain faces, structures, tunnel mouths, bridge foregrounds, poles,
rail before/after layers and height cuts. A single train canvas above the complete
map would fail those cases.

Use the existing operation-based renderer as the starting point. Retain static
operations and prepared images, exclude baked car pixels, then compose fractional
car operations with every overlapping static occluder in the appropriate spatial
and before/after order. Prototype damage-region replay around the union of old
and new sprite bounds, including overhanging art, using a spatial operation index
to find overlaps. Avoid assuming that two global background/foreground planes
can represent all elevations and crossings. Cars spanning cells require explicit
ordering checks at cell boundaries.

Update alpha hit tests, selection highlights and train tracking from the same
render pose and completed paint. A click returns stable IDs and resolves actions
against the latest authoritative state/revision. Construction targeting continues
to use authoritative rail/voxel geometry. Do not mutate immutable ReadState objects
or rebuild TerrainScene for each fractional frame. Preserve readiness checks for
all required recipe variants, including offscreen cars.

There is also a latency tradeoff to prove. At 200 ms/game-minute, slow stock has
800 ms between moves, so strictly historical endpoint interpolation needs roughly
that interval plus publication/delivery margin. Waiting or blocked callbacks must
be represented as holds, rather than stretching travel across the entire dwell.
Animating an already committed step after receipt is another conservative option,
with roughly one-step visual lag and less dependence on a fixed global buffer.
Neither approach supplies both immediate visual response and advance knowledge of
the next collision/controller result. Test whether that delay is acceptable before
adopting slower pacing; predictive movement with authoritative route reservations
would expand the simulation scope and is outside the initial experiment.

## Time and economy: separate decisions

1. **Presentation smoothing:** keep callback minutes, move counts, running costs,
   waits, fares and all simulation rules unchanged. Identical commands and game
   minutes should produce byte-identical saves with smoothing enabled or disabled.
2. **Shared playback speed:** slow all simulation minutes relative to real time.
   The same sequence of game minutes retains the same movement and economic
   results. Costs, income, construction and calendar activity all take longer in
   real time; this changes player pacing without requiring economic coefficients
   to change. Check controls that may depend on wall time independently.
3. **Excluded by owner direction — train speed relative to the calendar:** increase minutes per voxel, alter
   waits or add acceleration. This changes trips per game day and eventually
   passenger demand, timetables, fleet utilization and profitability. It requires
   a separate balancing experiment and explicit rules/content compatibility policy;
   do not introduce it as part of smooth animation or clock settings.

For option 2, keep the real-time 50 ms input/network service loop and accumulate a
bounded simulation-minute allowance. Do not slow the service loop itself. Run,
Pause and Step remain authoritative; playback-rate changes belong to the shared
session and need Owner controls, transport metadata and a defined restart policy.

Suggested comparison settings, preserving existing native speeds:

| Wall ms / game minute | Superb ms / voxel | Fast | Medium | Slow | Real seconds / game day |
| --- | ---: | ---: | ---: | ---: | ---: |
| 50 (current) | 50 | 100 | 150 | 200 | 72 |
| 100 | 100 | 200 | 300 | 400 | 144 |
| 200 | 200 | 400 | 600 | 800 | 288 |
| 325 | 325 | 650 | 975 | 1,300 | 468 |

At 325 ms/minute the demo's fast formation matches its 650 ms/voxel presentation.
Start visual comparison at 200 ms/minute rather than assuming exact demo speed
is best for gameplay. Slowing the entire clock also slows city development and
cash generation, so assess a complete play session before selecting a default.

Current running expense is distance-based: successful moves 1/5/9/… charge
`(cars * 20 + floor(passengers / 20)) * 2000`. Waiting and blocked attempts do not
charge or count. For three cars and 39 passengers that is 122,000 per charged
move. Never charge on animation frames. If only trains slow down, fewer trips per
day also mean fewer distance-based expenses, while calendar-based demand/expenses
may continue; reducing every cost by the same factor would not preserve balance.
Full passenger/revenue and wider economy acceptance remain P6/P8 work.

## Experiment and decision gates

| Stage | Concrete deliverable | Acceptance |
| --- | --- | --- |
| A: Real-route replay | Capture committed poses from the existing gameplay-built P5-08 ring; replay the same formation through the production car recipes at original timing and the comparison rates | Per-car paths follow the actual junction/curve route; no alternate controller calls; matching endpoints, joins and stable identities. A replay alone grants no live-game credit. |
| B: Live flat-track slice | Feature-flagged interpolation, bounded transport history, dynamic occlusion/picking, authoritative pause/step and a baseline discrete mode | Two clients agree on state/accounts; fastest stock retains every turn despite 10 Hz publication; no ghosts or cross-map interpolation after lifecycle changes. |
| C: Geometry and operation cases | Slopes, bridge/pole/tunnel foregrounds, cuts, reversals, blocked trains, deployment and withdrawal | Continuous supported geometry, correct visible pixels and alpha picks; explicit fallback/reset for unsupported transitions. Outside behavior follows P5-14 rather than supplying an incomplete replacement. |
| D: Shared speed controls | Historical Slow/Normal/Fast equivalents plus extra slow presets and a bounded Ultra policy; compare rates on the same save and command trace, then run a real play session | Equal simulated minutes retain exact saves/accounts/RNG/queue. Record player-visible travel/day/development pacing. Train/calendar relationships and economic coefficients remain unchanged. |

Use the [existing movement](../parity/parity-fleet-movement.md) and
[moving-stock art](../parity/parity-moving-stock-art.md) witnesses as fixtures, not the
decorative island. Exercise two peers, 100 ms RTT plus jitter, deliberately missed
publications, a chunked transfer, disconnect/rejoin, save/reopen, epoch replacement,
hidden tabs, pause/step and reduced motion. Verify a failed minute emits no
animation transition. Inspect intermediate frames, since matching voxel endpoints
cannot establish smoothness or correct occlusion between them.

Proposed initial performance targets: 60 Hz on the supported desktop workload
with p95 paint/composition within 16.7 ms, a measured 30 Hz fallback, and no
unbounded growth in history or caches. Measure visible-car count, overlapped
operation count, damaged pixel area, sprite decode churn, history underruns,
visual lag, transfer bytes and total simulation/publication cost separately.
Include a large mostly static map to catch full-map work hidden inside each frame.
These targets must be qualified on actual scenes/hardware; the existing
P4-CAP-001/002 deferrals do not make them passing.

**Recommendation:** proceed with A/B as a separate enhancement alongside P5.
The rendering/occlusion work is the largest uncertainty; bounded committed history
is the main live transport requirement. Shared clock speed controls preserve the
owner-directed simulation ratios and fulfill existing source-parity scope; extra
slow presets support animation review. Fractional occupancy, acceleration/braking
physics and economic coefficient changes are outside this enhancement.
P5-12/13/14/15 retain authority over reversal, timing/costs,
Outside behavior and multi-train ordering respectively.

## Assessment verification

The bundled speed counts and timing tables were checked against the prepared
catalog and current pump/registration constants. Original and pinned ExAV source
checks confirm all four timer settings and paired minute ticks in both timer
branches. All 18 local assessment links resolve. The six existing
`web/tests/train-renderer.test.ts` tests passed in the initial assessment, including
448 source poses, recipe variants, foreground ordering, junction followers and
localized movement redraw. These verify the existing renderer baseline; they
provide no evidence yet for smooth intermediate frames or the proposed budgets.

## Initial toolbar slice — 4 November 2026

The top toolbar now exposes shared 0.125×, 0.25×, Slow (0.5×), Normal (1×) and
Fast (2×) clock rates. Normal remains the default. Only Owners can change the rate;
other participants see the confirmed shared value. The 50 ms network/input pump
and 100 ms publication slots retain their service cadence. A fractional minute
allowance scales the whole simulation, with bounded batches and discarded stall
time. Pause and Step remain authoritative at every rate.

The chosen rate survives client reconnects within the current session. Loading a
save, creating a world or restarting the server resets it to Normal; it is not
stored in Save 9. Rate commands revise the published session without advancing
simulation minutes or geometry. The toolbar also displays current authoritative
cash with a literal ¥ prefix, including mixed gameplay worlds and narrow layouts.

Focused checks cover all five rates, rejected values/roles, prompt commands at the
slowest rate, pause/step, bounded stalls, peer synchronization, reconnects, English
and Japanese narrow layouts, and live funds changes after purchase/resale. The
existing gameplay-built ring produces byte-identical saves after equal minutes
at every rate, covering fleet poses, move counts, accounts, RNG and callback queue.
This does not close stage D's Ultra policy or play-session pacing review, or grant
any smooth-rendering acceptance for stages A–C.

### Live-running regression fix — 4 November 2026

Normal/Fast exposed a fleet-successor validator that required every changed train
or car revision to increase by exactly one. Live publications can coalesce several
committed moves. A six-second moving-ring reproduction requested 24 resyncs,
repeatedly reloading the full world and disabling controls during synchronization.
The validator now accepts monotonically advancing revisions while retaining
unversioned-change, identity, ownership and queue checks.

Profiling a read-only copy of the affected 400×600 world also identified repeated
full terrain validation during movement. Mixed updates now reuse a validated
immutable predecessor only when every static terrain, footprint and railway field
is unchanged; fleet occupancy, accounts and callbacks are still checked. Static
changes retain full validation. Clock-only reads carry the renderer's validation
certificate as well as the terrain index, preventing intervening clock updates
from triggering another complete terrain scan.

The copied world ran at Normal and Fast without resyncs or disabled-control
flicker. A repeatable gameplay-built moving-ring browser regression checks both
rates, continued movements/publications, responsive menus and a 200 ms p95 ceiling
for a 50 ms event-loop probe. The 252 web unit tests pass, including coalesced
revisions, zero terrain-cell reads for certified updates, full-validation
agreement and rejection of corrupted geometry, occupancy, accounts and callbacks.
These focused checks do not close the wider rendering/performance gates above.


### P9-04 reconciliation — 7 December 2026

[P9-04](../parity/parity-workflow-clock.md) puts these rates under ExAV's Time control. The
drop-down lists 一時停止, the two viewing presets (0.125×, 0.25×), ゆっくり (0.5×), 普通 (1×),
高速 (2×) and 最高速, which is now the fixed 8× Fastest preset of P9-D004. Choosing a speed
also resumes a paused clock, as ExAV's speed items start the timer. Fastest catches up at
most 16 minutes in a pump. After the first minute, a pump stops once it has spent 30 ms, so
a heavy world runs below 8× rather than delaying commands and publication. Train, calendar
and economy relationships are unchanged: equal minutes give byte-identical saves at every
rate, including 8×. Animation is unchanged: trains animate at 1× and below, and Fast and
Fastest draw committed poses. Stage D's Ultra question is settled by P9-D004 and the
P9-04 measurements; the play-session pacing review stays open.

## Initial live flat-track animation — 4 November 2026

Gameplay trains now animate at **0.125×, 0.25×, Slow (0.5×) and Normal (1×)**.
Fast (2×) uses discrete committed poses. Any role can turn smoothing off for
their own browser under **Game → Settings → Options → Smooth train movement**.
(This replaced the
`?smoothTrains=0` address parameter on 27 December 2026.) The browser's reduced-motion preference also disables it.
These are presentation choices; no train timing, callback, controller, occupancy,
accounting, RNG or durable-save rules change.

This slice uses the conservative alternative described above: **animate an already
committed step after receipt**, with approximately one voxel of visual lag plus
delivery time. Each native callback's newly scheduled interval supplies its
presentation duration, scaled by the shared clock rate. The continuity refinement
below adds a short buffer and adjusts presentation pacing to the observed shared
clock. Blocked callbacks hold; there is no travel beyond confirmed endpoints. This is an initial A/B deliverable,
not completion of every A–C acceptance case.

### Committed history and reset behavior

[SessionHost.TrainMotion](../../src/FreeTrain.Online.Session/SessionHost.TrainMotion.cs)
records per-train, stable-car transitions only after the detached minute commits.
The ephemeral wire extension carries a sequence, game minute, duration and endpoint
position/orientation. An empty car list explicitly marks a discontinuous or
unsupported train transition. It stays in sequence even if another move occurs in
the same publication. No controller is rerun and no random number is drawn for
presentation.

The server retains at most **128 steps / 8,192 car transitions**. Deltas carry every
step since the peer's last queued snapshot. A bounded-history overrun sends a reset
with the current authoritative state. Chunk-transfer coalescing uses this same
sequence comparison. History is outside Save 9 and is cleared on world-epoch
replacement. The browser validates history size, ordering, timestamps, identities,
adjacent endpoints and headings before use, and limits each train's local queue to
32 steps.

Pause and Step settle directly to committed poses and discard buffered motion.
Rate changes, visibility restoration, reconnect and replacement reset local
playback. Deployment, withdrawal, reversal, Outside transitions, history gaps and
queue overflows cannot interpolate between unrelated poses. A reset in a coalesced
publication suppresses subsequent travel for that train until a fresh publication
can establish continuity.

### Fractional rendering and current geometry boundary

[TrainMotionPlayer](../../web/src/lib/train-motion.ts) follows each car's recorded
route independently. Cubic segments join the exact authored planar anchors and
use existing angular frames, with a bounded arc-length lookup for translation.
The source curve offset is incorporated once. Immutable read states stay intact.
All planar frames for deployed cars, including offscreen cars, are preflighted
against the active recipe variant.

[TrainCompositor](../../web/src/lib/train-compositor.ts) indexes the completed scene's
operations spatially and repaints the union of authoritative and fractional sprite
bounds. Each damaged region replays overlapping terrain, rail, cars and foregrounds
in source traversal order, with the same-level roadbed exception described below.
The terrain scene and retained viewport are reused
between animation frames. Replay uses the retained raster's scale and phase;
cached polygon edges and a small paint halo keep terrain edges stable. Fractional
car frames bypass the static subpixel-image cache. Alpha picking, selection and
the existing one-time Find action use the painted pose and stable identities;
commands still resolve against authoritative state.

Flat normal track, curves, simple junction routes and flat bridge composition are
covered by the initial focused checks. **This initial slice used committed discrete
poses for slopes and tunnel transitions across the entire affected consist.**
Slope support was added on 7 November 2026; see Continuous slope traversal below. An intermediate tunnel
probe exposed 25 pickable car pixels at the half-voxel boundary even though both
voxel endpoints were hidden. Tunnel smoothing was enabled on 8 November 2026
with continuous interior occlusion; see Continuous tunnel traversal below. Reversal animation and
Outside presentation remain later geometry/lifecycle work; their existing P5
scope is unchanged.

**7 November 2026:** manual driving has been removed after position jumps and
intermittent packet/disconnect failures in online play. The independent junction
fixes remain: draw choice-junction heads without evaluating controllers and derive
motion headings from committed destinations, including timetable-selected exits.
[Removal decision and historical evidence](../parity/parity-fleet-manual.md).

### Verification and remaining acceptance

Initial verification passed the production frontend build, generated-contract
checks and all **257 web unit tests**. **79 affected backend tests** pass, including complete coalesced route
history, bounded overflow, reload, unsupported-transition markers, failed-minute
rollback after an earlier train moved, and byte-identical ring saves after equal
minutes at every shared rate. Snapshot regression expectations now distinguish
session pacing/presentation metadata from durable state.

The six toolbar/train-rendering browser regressions pass. The live two-client
journey exercises all three slow settings with 100 ms delivery delay plus bounded
jitter, multiple fractional frames, pause/Step, reduced motion, reconnect and the
discrete flag, without resyncs. Normal/Fast responsiveness and the existing
all-stock/eight-variant source pixel and alpha-pick gallery also pass. Intermediate
normal-track and bridge damage replay matches a complete source-order redraw;
tunnel fallback retains hidden pixels and picks. The new composition witness
checks 15 frames and 144,000 picks per light setting.

The full backend run passes **1,326 of 1,327 tests**. Its remaining failure is the
unrelated legacy
`SignalConstructionTests.Shared_controller_reference_survives_exact_save_and_zero_booking_needs_no_journal_slot`
expectation: it attempts to save signal controller `42`, while TRAIN-D010 requires
the reserved reference to be null. That test's expectation and production signal
policy are unchanged by this enhancement.

Full stages A–C acceptance remains open for fastest-stock live smoothing,
deliberately missed/chunked-publication journeys, broader infrastructure/cut
combinations, hidden-tab/process-restart workflows, continuous slopes/tunnels and
large moving-fleet capacity. The proposed 60 Hz / p95 16.7 ms target and 30 Hz
fallback are not established by these focused tests. Stage D's Ultra and complete
play-session pacing review also remain open.


### Continuity and car-over-track refinement — 4 November 2026

Owner playtesting found a brief pause at each voxel and track pixels covering the
leading/trailing ends of moving cars. Both came from presentation rather than
simulation timing.

The player now schedules adjacent confirmed steps on **one contiguous timeline**.
A **200 ms startup buffer** covers the normal 100 ms publication cadence plus
ordinary delivery jitter. A bounded sample of shared game-clock publications
estimates actual wall time per minute; small, bounded corrections to future
segment durations keep the buffer aligned without moving the current car or its
joins. Coalesced steps keep their order. Genuine blocked callback intervals remain
holds, and an actual history underrun still holds at the confirmed endpoint.
Pause/Step and lifecycle resets discard the buffer as before. The extra buffer is
presentation latency, and changes no movement callbacks, costs or game-clock rate.

The renderer also continues fractional painting over the **last completed scene**
while its committed successor prepares. Previously the scene-key handoff could
fall back to a discrete frame at every movement publication even while the motion
player still had buffered travel.

Moving car pixels now take precedence over **same-level flat ground and rail
beds across voxel boundaries**. When a later roadbed operation overlaps a car,
the compositor masks out the car's opaque pixels from that operation. It leaves
the surrounding terrain in its original order and retains bridge, signal, pole
and higher-level foreground occlusion. Alpha picking applies the same exception.
The reusable mask surface is bounded by the damaged region. Slopes and tunnels
retain their existing discrete fallback.

Focused unit coverage plays 60 confirmed moves at each slow rate with 0–100 ms
publication jitter and both nominal and 8% slower wall-clock pacing. It checks
every 10 ms sample for uninterrupted progress and continuous joins, plus genuine
blocked holds and underruns. The live two-client browser witness now measures
3.4 seconds at each slow rate with delayed/jittered delivery, requiring no missing
fractional frames and no unchanged-pose interval reaching 75 ms after startup.

A separate pixel oracle renders all flat track first and whole cars afterward.
It checks 80 intermediate/end frames per light setting across all eight directions
and both formation orientations, including opaque head/tail pixels and their alpha
picks. The infrastructure damage-replay test retains its foreground and tunnel
fallback checks. The current frontend build, **259 web unit tests** and all
**seven toolbar/train-rendering browser regressions** pass. The backend
simulation/persistence implementation is unchanged by this refinement.


### Tight-turn car overlap refinement — 4 November 2026

Owner playtesting found brief car-to-car overlap flickers immediately before and
after tight 90-degree bends, affecting cars with a following neighbor. A focused
pixel reproduction failed on the old renderer at 51% progress entering the bend.
The rounded voxel depths could swap neighboring cars' paint order repeatedly;
a two-car diagnostic found up to seven swaps where continuous depth required one.

Overlapping moving cars at the same level now resolve their opaque pixels using
**continuous fractional V/H depth**. Near-equal coordinates tolerate floating-point
noise, and stable car IDs settle exact ties. The compositor's existing pixel masks
protect a nearer car from a later-painted farther car; picking uses the same rule.
Terrain, roadbeds and structural foregrounds retain their existing composition.
This does not change car positions, angular art, simulation or playback timing.

A literal legal route containing two adjacent 45-degree curves supplies the tight
90-degree regression. An independent full-frame reference paints flat track and
then cars ordered by their fractional positions. The test compares pixels and
picks at opaque car-to-car intersections across **2,816 frames per light setting**:
all eight approach directions, both turn directions, both formation orientations,
and samples around every car's turn entry, boundary and exit. Both day and night
pass. Unit tests also verify continuous neighbor ordering and deterministic ties.
The frontend build, **261 web unit tests**, the new sharp-turn browser regression
and all seven existing toolbar/train-rendering browser regressions pass.

### Zoom refinement during running trains — 4 November 2026

Local train publications previously cancelled unfinished viewport builds. At wide
zooms, repeated publications could prevent the raster from ever reaching the new
scale. Compatible updates now let the build finish against its original scene,
then patch the completed image to the latest state before publishing pixels and
picks together. Global changes still replace pending work. The reported render
zoom now reflects the displayed raster rather than the requested scale.

Compatible scenes also retain the bounded terrain polygon cache, and the train
compositor updates spatial buckets only for changed operations. A regression
checks completion under continuous local updates, including initial rendering,
and verifies cache reuse and bounded spatial-index work for a local change.

The live browser regression uses a 512×64 map with a moving three-car ring at a
1920×1080 window. Zooms of 200%, 50% and 150% finish at both Normal and Fast while
running. In the 50% samples, each rate produced 181 frames over three seconds,
with 16.7 ms p95 frame intervals and 7.1/7.7 ms p95 map paint times respectively.
These measurements cover this flat-track fixture; dense landscapes and larger
fleets remain separate performance cases. The fractional pixel/picking comparison
also passes.

### Scene retention during prolonged running — 4 November 2026

A longer two-train session exposed an unbounded scene-retention chain. The
viewport builder retained the shared scope of `TerrainScene.prepare`, including
its `previous` scene reference. Each publication consequently kept older scenes,
world reads and per-scene sprite caches alive. Zoom changes made this especially
costly as more visible geometry and raster scales were materialized.

Preparation now releases that scene reference after copying reusable cache data.
An explicit-GC probe went from **100 retained scenes / 170 MB JavaScript heap**
to **one current scene / 23 MB** for the same 100 preparations. The permanent
regression checks collection for both small maps and progressive viewport maps,
and runs as part of `deno task test` through `test:render-memory`.

A separate `@performance` browser regression uses two moving three-car rings at
2× on the 512×64 map and a 1920×1080 window. It alternates 50% and 200% zoom over
six ten-second samples, checks continued movement for both trains and compares
garbage-collected heap at the endpoints. Collection during the minute is left
to the browser. The evidence is saved as `two-train-memory.json`.

The minute-long run passed with 601–602 frames per ten-second sample, 16.7–16.8 ms
p95 frame intervals and 5.8–8.9 ms p95 map paint times. Collected JavaScript heap
was 44.0 MB at the start and 32.2 MB at the end. The frontend build and all 264
unit tests, including the explicit-GC regression, also pass.

### Runtime cost with multiple moving trains — 4 November 2026

Four moving trains under 4× browser CPU throttling exposed viewport-wide work on
each publication: regrouping every visible operation, rebuilding the animation
index, and copying the entire overscanned terrain image. Small maps additionally
repainted their complete terrain on every animation frame because they did not
use `TerrainViewport`.

`TerrainOperationIndex` now supplies shared column and spatial lookups for terrain
patches and fractional train replay. Local updates replace only changed columns,
retain the previous scene's operation array for immutable picks, and synchronously
repaint queried damage into the retained image. Full scene/zoom replacements keep
their progressive buffer behavior. Small maps now use the retained viewport too.

For flat, same-level roadbeds, composition paints the bed once and then cars in
continuous depth order. Other geometry keeps the general foreground/mask path,
whose temporary mask is now bounded to the affected sprite rather than the whole
damage rectangle. The independent fractional, roadbed-overlap and tight-turn
pixel/picking comparisons all pass.

The same four-train stress workload at 50% zoom measured:

| Rate | Previous p95 frame interval | Updated p95 frame interval | Previous p95 paint | Updated p95 paint |
| --- | ---: | ---: | ---: | ---: |
| Normal (1×) | 133.4 ms | 50.1 ms | 64.5 ms | 26.3 ms |
| Fast (2×) | 149.9 ms | 33.4 ms | 61.9 ms | 16.0 ms |

Without CPU throttling, **six moving three-car trains** produced 361–362 frames
over each six-second sample at both rates, with 16.7 ms p95 frame intervals and
4.7/5.3 ms p95 paint times respectively. No sampled animation poses were missing
or held. These are flat-ring fixture measurements at 1920×1080; CPU profiles and
timing evidence are written by `train-runtime.spec.ts` to `train-runtime.json`
and `train-runtime-{rate}.cpuprofile`. Optional
`FREETRAIN_TRAIN_RUNTIME_COUNT` and `FREETRAIN_TRAIN_RUNTIME_CPU_RATE` select the
fleet size and CPU throttling (defaults: four trains and 4×).

The build/check, all 266 unit tests, existing all-rate pause/reconnect/reduced-motion
browser checks, zoom refinement and minute-long memory regression pass. The latter
retained 41.8 MB of collected JavaScript heap at its start and 34.0 MB at its end.
Simulation, controller, clock and persistence rules are unchanged.

### Fast returns to discrete train rendering — 4 November 2026

Owner playtesting found 2× smoothing visibly choppy despite the runtime
improvements, while 1× remains pleasant. Smooth animation is now limited to
Normal (1×) and slower rates. Fast (2×) uses discrete committed poses and clears
buffered travel; returning to Normal resumes smoothing from fresh confirmed
steps. The runtime optimizations remain in place. Earlier 2× smoothing measurements
above describe the experiment, not the current rendering policy. The sustained
memory regression now runs at 1× to keep exercising the smooth-animation path.

### Run startup buffering — 4 November 2026

Owner playtesting found two long train-motion pauses immediately after Run while
panning and buttons remained responsive. An isolated copy of the local 400 × 600,
three-train save kept browser frames within 33.4 ms, but a Debug server delivered
some consecutive movement publications 350–450 ms apart. The player initially
assumed 50 ms per game minute and adjusted slowly, so it could exhaust its route
buffer before learning the actual pace. This reproduction identifies a
presentation-buffer problem alongside slower server throughput; it does not
establish the cost of individual backend operations.

After a paused-to-running transition, the player now retains confirmed steps
during a **600–1,500 ms initial hold**. It seeds its clock measurement from Run,
calibrates directly to observed throughput during that hold, and schedules all
buffered steps together when playback begins. The ordinary 200 ms buffer and
gradual corrections continue afterward. The bounded pacing estimate now permits
up to 20 times nominal minute duration, covering the measured Debug throughput
that exceeded the previous four-times ceiling. Pause, Step, speed changes,
history gaps and lifecycle resets still discard travel; genuine blocked minutes
remain holds. Simulation timing, accounting and saves are unchanged.

The deterministic regression includes two cold callback delays, slower sustained
delivery, Normal and slower presets, startup cancellation and genuine blocked
minutes. The previous player fails the new cold-start case with an underrun.
The Chromium regression injects ordered 300 ms and 700 ms delivery stalls and
measures from the Run click through both cold start and resume. A focused release
run began moving at 1.24 s and 0.66 s respectively, then recorded no missing poses
or unchanged-pose frames during the remainder of each eight-second sample;
maximum frame spacing was 16.8 ms. These are focused local measurements, not a
guarantee against unbounded server or network stalls.

The same browser check against the copied three-train world on a Debug server
began moving at 1.10 s and 0.71 s, with no subsequent motion holds or missing
poses. The frontend build, web unit checks and six clock/motion browser
regressions pass, including two-peer Pause/Step, reduced motion and reconnect.

### Running speed transitions — 4 November 2026

The same refill now applies when changing a running session to Normal or a slower
speed, including returning from Fast. Previously every rate change discarded
confirmed travel, snapped to the current authoritative pose and restarted at the
nominal pace. The player now retains the exact fractional position and remaining
confirmed route during the 600–1,500 ms refill, recalibrates its presentation clock,
then resumes from that position at the new pace. Remaining genuine blocked minutes
are retained. Rapid speed selections keep the held pose and restart calibration
for the latest selection; Pause still cancels the refill immediately.

The shared simulation rate takes effect immediately as before. The delay affects
animation only, with no changes to command processing, accounting or persistence.
Fast retains its existing discrete-rendering policy.

Unit coverage exercises faster and slower transitions at nominal and 1.8-times
nominal wall time, exact fractional continuity, retained intermediate steps,
rapid selections, Pause cancellation and a rate change during a genuine blocked
interval. The browser regression switches through 0.25×, 1×, 0.125× and 0.5× while
running, delaying the first two movement publications at each change by 200 ms and
400 ms in stream order. It checks for missing poses and frame-to-frame jumps
throughout each transition, plus continuous motion after the refill.
The canvas exposes a buffering/playing diagnostic so regressions distinguish the
single intentional refill from subsequent motion stalls. Existing two-peer
continuity measurements wait for playing before sampling.

Validation passes: frontend build, 271 web unit tests plus the render-memory
check, and seven clock/motion browser cases, including multiplayer, Fast fallback,
Pause/Step, reduced motion and reconnect. The reconnect witness reframes the
current train after the camera resets so it continues checking visible motion.

### Foreground animation recovery — 4 November 2026

> Since 23 December 2026, neither a frame gap nor window focus alone refills
> the buffer. See [Frame-gap recovery](#frame-gap-recovery--23-december-2026).

Returning from another window or a hidden page now uses the same calibrated
600–1,500 ms refill. Visibility restoration previously reset the player to nominal
pacing without refilling. Window focus return had no motion recovery, and an
occluded window can stop animation callbacks without setting `document.hidden`.

The first visible frame resyncs to the latest committed world, discards stale
background travel and buffers fresh confirmed steps. Recovery is requested by
window focus, visibility restoration, or a gap exceeding 250 ms between animation
callbacks. Nearby focus/visibility notifications coalesce so they do not restart
the refill twice. The existing terrain images and camera remain available.
Simulation speed and persistence are unchanged. Pause cancels the refill, Fast
and reduced motion retain their existing behavior, and returning focus never
resumes held driving keys.

Unit coverage exercises fresh-history recovery at Normal and slower rates with
delayed publications, plus paused/disabled/Fast and cancellation guards. The
Chromium regression covers focus events while still visible, hidden/visible
transitions with notifications in adjacent frames, and a deterministic 750 ms
interruption of animation callbacks without lifecycle events. Each path must
refill once and then retain visible, continuous poses. These are automated browser
reproductions; the test does not control native macOS window occlusion.

Fresh refills wait for two movement publications and a 32 ms break in delivery
before starting early; the 1,500 ms upper limit remains. This lets queued packets
drain before estimating server pace, avoiding an early start or an oversized route
backlog caused by measuring stale packets in the middle of a delivery burst.

Validation passes: frontend build, 274 web unit tests plus the render-memory
check, and ten clock/motion/manual-driving browser cases. The delayed multiplayer
fixture serializes delivery so injected jitter retains WebSocket message order.

### Continuous slope traversal — 7 November 2026

Confirmed movement history now includes each car's slope climb direction and
quarter-ramp level. Surface and underground ramps use the same recorded route.
Outside and lifecycle discontinuities retain their existing reset markers (Outside until
27 December; see [Leaving the map](#leaving-the-map--27-december-2026)).
The client validates the ramp's storage-Z transition, direction and level order,
including directly adjoining ramps, before buffering it on the existing timeline.

The four authored car offsets correspond to effective elevations of base Z,
base Z + ¼, base Z + ½ and base Z + ¾. Interpolating that elevation removes the
voxel-height jump between ramp levels 1 and 2. Existing pitch frames switch at
halfway points on ramp/flat joins; translation stays continuous, including for
reversed formations and reverse-tail recipes. Native callback timing, speed
controls, Pause/Step, reduced motion and persistence retain their existing rules.

Damage replay and alpha picking use the car's current route elevation rather
than its newer authoritative voxel. Both ramp roadbed levels and the ramp's own
surface supports remain under whole car sprites. Underground walls and other
structural foregrounds keep their source traversal order.

Coverage includes backend committed histories for all four directions, both
travel directions, surface/underground ramps and reversed formations; every
bundled recipe's authored endpoints and fractional height continuity; malformed
ramp routes; and 1,568 Chromium pixel/picking frames covering surface ramps,
flat joins, multiple cars and coalesced authority in day and night variants.

### Continuous tunnel traversal — 8 November 2026

Committed history now retains every car's route across tunnel entries, interiors
and exits, using the existing buffered flat-track timeline and native timing.
The renderer identifies the frontmost S/W portal from complete voxel topology;
changing its neighbor invalidates the affected cached column too.

Fractional cars stay behind overlapping tunnel foregrounds and solid interior
backgrounds. Only the frontmost portal background stays behind the visible car.
Roadbed masks subtract tunnel coverage before removing pixels, so a hidden car
cannot erase surrounding ground or make a hidden sprite pickable. Painting and
alpha picking use the same coverage, including when authority is several cells
ahead of presentation.

Coverage includes three-car committed histories in all four directions and both
formation orientations, portal-neighbor cache invalidation, and 1,008 day/night
Chromium frames compared pixel-for-pixel with an independent clipped-sprite
oracle. The frames cover both portals, hidden interiors and the half-cell join,
with 1,940,400 sampled alpha picks. Outside and lifecycle resets remain discrete
(Outside until 27 December; see [Leaving the map](#leaving-the-map--27-december-2026)).

### Tunnel and large-map rendering follow-up — 8 November 2026

The initial tunnel compositor repeated clipping for each covered ground/rail
operation. Flat tunnel scenes now paint the static bed once and clip the whole
consist once; scenes with other foregrounds reuse each car's clipped mask across
the damaged tiles. The focused 504-frame workload dropped from 140,448 to 1,512
scene paint calls while retaining the independent pixel and picking oracle.

A saved 400×600 map with 53,222 terrain occupants, bridges, tunnels and two trains
also exposed a separate paused-rendering bottleneck. Unordered immutable entity
arrays fell back to a linear ID search for every rendered terrain cell. A weakly
owned ID index now serves those arrays, while sorted arrays retain binary search
and mutable fixtures retain uncached lookups. Uncacheable cells no longer pay
for dependency serialization after the bounded operation cache fills.

Cold views, scale changes and uncovered pans reveal the current viewport first,
then fill the larger panning buffer. Presentation readiness describes the visible
area; refinement readiness still includes background prefetch. Refinement gets an
8 ms work allowance per frame. In an isolated copy of that saved map, initial
display fell from about 21 seconds to about 2 seconds; uncached visible pan/zoom
redraws took 0.3–1.9 seconds versus the earlier 30-second timeout. Settled running
frames had a 16.8 ms p95 interval and 2.7 ms p95 paint time. Full panning-buffer
prefetch can take several additional seconds on this map.

Regression coverage includes frozen unordered-ID lookup work and collection,
early viewport reveal with matching picks, the tunnel paint-work budget, and
paused/running pan and zoom journeys with an optional saved-world override via
`FREETRAIN_VIEWPORT_REGRESSION_WORLD`.

### Frame-gap recovery — 23 December 2026

A gap over 250 ms between animation callbacks used to discard the buffered route
and refill for 600–1,500 ms, so one heavy frame stopped every train. Window focus
did the same, even if the window had stayed visible, for example on a second
monitor. Only visibility restoration refills now. Focus does nothing to train
motion, and a frame gap alone continues the confirmed route:

- A route with less than one buffer left moves later by the shortfall, at most by
  the missed time. Trains continue without a hold or a step back.
- A covered window that still receives publications stays at the current pace.
  Elapsed steps are dropped instead of the whole route when the queue is full.
- Packets that waited for the page no longer change the measured server pace.
- New steps play 15% faster while a retained route reaches more than the largest
  buffer (400 ms) ahead, until the delay is gone.
- After more than two seconds with no confirmed route left, the refill still runs.

A headed Chromium on macOS, with native windows and no simulated events, reports a
covered window as hidden after about one second. Uncovering it therefore refills
once. Clicking back into a window that stayed visible causes no refill and no hold.

The server keeps one unconfirmed update in flight. In a simulation with up to
500 ms round-trip time this limit caused no holds, only more delay from 250 ms up.

### Panning buffer and dense views — 24 December 2026

At the smallest zoom, a pan on a large map used to run into empty map for seconds.
The panning buffer was not too small: it is measured in viewports, so it reaches
half a screen to each side and one screen above and below at every zoom. But at
50% zoom that is about 287,000 draw operations, and each refill repainted all of
them. A larger buffer at small zooms would make every refill slower.

Refills now do less work instead:

- A new image copies the pixels it shares with the last one. Only the newly
  exposed strips are looked up and painted. Both images lie a whole number of
  physical pixels apart, so the copy equals a repaint.
- The first image after a jump covers the view with a small margin, the next one
  part of the buffer, the last one the whole buffer.
- While the camera moves, the image is shifted ahead of it. During a fast pan a
  small image follows the camera, and the full buffer waits until it slows down.
- Bare terrain is only looked up on the levels it can draw on, and the spatial
  index of a large map fills a bucket when a query first needs it.
- A change of the whole map, such as nightfall, also shows the view first.

A dense small city has a different cost: every publication rebuilt its scene, and
every frame replays the art around each car. Cells, grid masks, building rows and
recipe references that a publication did not touch are now reused. The boxes
around moving cars are painted on one sheet, so that each frame uploads one
surface to the map canvas instead of one per box.

Tests compare every image a panned, refilled and patched viewport publishes with
one built whole at the same place: the operations and spatial queries in unit
tests, and the pixels in Chromium at three zooms and three pixel ratios.

### Construction without full validation — 24 December 2026

Since November, a publication that changed static geometry was validated in full. On
the 1500×1090 map the client then checked all 1.6 million terrain cells again for a
single removed rail, which took about 380 ms of main-thread work in a decoder replay. Construction, removal and city growth are now proven from the validated
predecessor: the added, removed and changed rows, the rows that refer to them, and
the terrain columns next to a change. An index of occupied cells passes from each
world to its successor. Whatever cannot be proven this way is still validated in full,
so the shortcut never causes a refusal of its own.

A .NET test records a short construction session as a fixture. Web tests replay it,
compare the result with the server's last world, and compare the verdict on damaged
copies with full validation.

### Smaller freeze bookkeeping — 24 December 2026

The client freezes every world it applies and keeps a set of the values that are frozen
throughout, so that it does not walk them again. That set held every row and car
position and grew by one to two thousand entries per publication. Each time V8 rebuilt
its table, the publication took 17–54 ms in a Chrome replay, about every 10–15 seconds
of play. The set now holds only values that are costly to walk again, 107 to 144
per publication, and no publication of the same replays took more than 11 ms.

Replays of a recorded snapshot must share equal terrain cells, as the live client does
when it unpacks the terrain. With 1.6 million separate cells the same rebuild takes
about a second, which does not happen in play.

### Trains turning at junctions — 24 December 2026

A train that turned at a junction jumped several voxels ahead. A recorded step ends with
the exit that each car will take. For the leading car on a junction this is only the
straight-ahead guess, because the controller chooses when the train leaves. The player
compared that guess with the exit in the next step, found a break in the route, and
dropped every buffered step, so the train appeared at its published position.

The player now joins steps by position, heading, orientation and slope. It takes the exit
from the later step and corrects the end of the earlier one, so the curve is right too.
In 1,200 recorded publications of each of two large saves, all 188 breaks between moves
were this guess. Replaying 600 of them at 5 Hz, moving cars lost their route 782 and 800
times before the change, and 8 and 18 times after it. The rest are reversals and trains leaving
the map, which the server marks as breaks. Every correction arrived before its step
started to play.

### Leaving the map — 27 December 2026

A train that left the map jumped from the first car's exit to the last one's, and again
when it came back. The server marked every move with a car outside as a break, so the
client dropped the route of the whole train.

The server now records these moves too. A step lists only the cars that are on the map
before or after the move. A car that crosses the edge starts or ends in the voxel just
past it. While the whole train is past the edge there are no steps, so the countdown does
not cut the last car's exit short. The wire format is unchanged. An older client sees a
step without some of the cars, drops the route and shows the jumps as before.

Playback runs behind the published world, which places cars past the edge while they are
still on their way there. The client therefore draws them from their definition, where the
scene shows the track under them, so a height cut hides them as usual. In the same way, a car that is
published on the map waits past the edge until its own entry plays.

A car is cut along the edge as it crosses. All of it shows at its last voxel on the map and
none at the voxel past the edge, so nothing appears or disappears at once. Both painters
use the same cut, and a click past it does not pick the car.

Two cases still jump: a train that returns to a track which continues beyond its return
point, and a train in an older save that left through ExAV's hidden rows. Both would
have to appear in the middle of the map.

A browser test plays an exit and a return against the server with both painters. On
Canvas 2D it also checks that the number of car pixels never changes abruptly.

### Reversing at the last stop — 28 December 2026

A train that reversed at the end of its track jumped one voxel when it left. The simulation
reverses a train and makes its first move in the same minute, as ExAV does. The server marked
that minute as a break, so the client showed the train where the move ended.

The server now records the move from where the train stood, with the cars in their new order
and orientation. The client accepts it as the next step of the route: a car that turned back
looks the same until it moves. The wire format and the simulation are unchanged. An older
client drops the route and shows the jump as before.

A reversal without a move, for example when the way back is blocked, is still a break. So is
a reversal while part of the train is past the edge of the map.

### Building catalog with large plugin sets — 24 December 2026

With AdditionalPluginSet loaded, opening the building catalog froze the client and
then lost the connection. The shell replaces its view on every publication, and the
catalog read its inputs straight from it, so each publication rebuilt every card list
and the category tree. On a 1500×1090 save that took about 880 ms per publication. The
client could not acknowledge what it received, and the server ended the session
(`outputLag`). Nothing had asked for plugin art yet, so loading art on demand did not
help.

The catalog now rebuilds only when one of its inputs changes. Building it is cheaper
too: the tree visits each card once instead of once per category, and search text and
matched languages are kept. The list renders 60 cards at a time and adds more as it
scrolls, because the 3,201 cards of "By tool" made 45,057 page elements. In the same
Chrome session the longest freeze on opening fell from 995 to 169 ms, and typing in the
search stayed within 64 ms. The map alone takes about 60 ms per publication on this save.

One pause remains: the first preview from a very large plugin validates its recipe file
(up to 31 MB) on the main thread, for up to 333 ms.
