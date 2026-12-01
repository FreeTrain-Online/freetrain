# P7 integrated acceptance — 1 December 2026

**P7 closes at bundled browser/portable city scope.** A legal mixed city grows
under source-derived land-value, population, construction and development rules.
It uses real city producers and committed passenger feedback. Each bundled city
family is either built through EN/JA gameplay controls or has an explicit
reviewed empty, source-only or P8 disposition. [The P8 handoff](web-parity-p8-city-handoff.md)
names the ownership/valuation, ordered booking, station score/settings and
special-provider interfaces P8 consumes, with their independent witnesses.

This acceptance has limits. It does not accept the full economy, the stadium or
historical imports. It does not accept native fidelity, real optional suites or
city capacity beyond the measured small and medium domain scenes.

Reviewed implementation base: `2da3aea1789c24f9856cde00f480eb09588c391e`.
Behavior authority is stable ExAV 2.1.1.12, archive Git
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, subtree `trunk/`.
This review adds only documentation and an execution record. No production code
changed. Save11/protocol13, the bundled catalog hash (`649b3654…2d981122`) and
all runtime limits are unchanged.

## Criterion-by-criterion exit review

The master P7 gate: a mixed city evolves under source-derived rules;
construction/removal/rotation/variation and road/rail interactions work; seeded
traces cover development and population schedules. The ordered checklist adds
the land, ground, fence and road families, EN/JA workflows, exact continuation,
atomic multi-client publication, a disposition for every family/API, and explicit
capacity and P8–P11 boundaries. Controlled P6 supply alone cannot meet the gate.
Each row below is met at its stated scope; no fixture or prepared recipe alone
earns gameplay credit.

| Criterion / P7 steps | Independent witnesses and runtime evidence | Acceptance scope |
| --- | --- | --- |
| Source contract, fixtures, state, lifecycle and transport (01–05) | [Contract](web-parity-city-contract.md) (209 declarations, 215 controls, 26 decisions), [703 literal cases / 197 files](web-parity-city-fixtures.md), [state](web-parity-city-state.md), [construction](web-parity-city-construction.md), [transport](web-parity-city-transport.md) | City owners reuse the single spatial index, Traffic, clock, accounts and named random streams. Strict City format 1 codecs and current-format-only Save11/protocol13 apply. The source review stays an immutable specification. |
| Land value and trade (06, 14, 15, 23) | [Heat](web-parity-city-heat.md): 11 traces, 8 coordinate and 9 conductivity vectors. [Feedback](web-parity-city-passenger-feedback.md): boarding heat 7.5, land 0→10, demand 10→20. [Trading](web-parity-land-trading.md): source vector 50,7,10,20,30 = 117 against native preview 80. [Crossings](web-parity-road-crossings.md): playable road conductivity | Source offsets, borders, Single/double grouping, relative 10-hour timer and road→sea→mountain precedence are kept. Reviewed quotes equal actual debits (CITY-D004). Sales use current value (CITY-D005). EN/JA buy/sell/inspect workflows, peers and checkpoint restart are covered. |
| Fixed, variable and half-voxel structures, catalog, rotation and variation (07–12) | [Fixed](web-parity-fixed-city.md), [rendering](web-parity-city-rendering.md), [first producer](web-parity-city-building.md), [variable](web-parity-variable-city.md), [half](web-parity-half-city.md), [catalog](web-parity-city-catalog.md). Pixel and alpha-pick galleries: 63.4M fixed, 112.6M variable, 14.7M half | All 129 ordinary definitions (66 fixed, 55 variable, 8 half) are reachable in both locales with authored orientations, height and side choices only. Their authoritative identity, footprint and cost are verified. Each family has EN/JA construction, removal and reopen witnesses, and the P7-32 small scene commits all 129 through production preview/commit. Not every definition was built individually in the browser. No unsupported rotation, colour or fallback art. |
| Ground, forest, ricefield, creek and fence families (16–20) | [Static ground](web-parity-static-ground.md) (20 tiles, 5 mixes), [forest](web-parity-forest-authoring.md) (18 treatments), [ricefields](web-parity-ricefields.md) (2 styles), [creeks](web-parity-creeks.md) (66 land registrations), [fences](web-parity-fences.md) (16 styles, 68 frames) | Source booking semantics (per area, per success or none) are kept. Draws from saved streams. No invented growth, harvest or farm income. Agricultural listeners attach and detach in both directions. All 66 land registrations are implemented or have a disposition. |
| Roads, crossings and extensions (21–24) | [Topology](web-parity-road-topology.md), [rendering](web-parity-road-rendering.md) (45 style/mask bindings), [crossings](web-parity-road-crossings.md), [extensions](web-parity-road-extensions.md) | All three bundled styles; road-first and rail-first crossings with real trains and lamp phases. The two road-extension catalogs are reviewed empty. There are no moving cars or bus routes (CITY-D017). |
| Real providers and passenger effects (13–14) | [Population](web-parity-city-population.md): 27 provider vectors, 42 tables, demand 10→40 and 600/480/60 residents/outgoing/incoming in EN/JA. [Feedback](web-parity-city-passenger-feedback.md) | All 112 populated definitions bind to real completed owners. STATION-D003/SCN-D01 asymmetry survives refresh, rebuild and reopen. Ordered effects are consumed once, inside the minute. The bundled traffic monitor has no subscriber (CITY-D016). |
| Development: ULV, search, construction and settings (25–28) | [Candidates](web-parity-development-candidates.md) (32 literal cases), [search](web-parity-development-search.md) (EXAV-SCN-023, 72-hour oracle traces for three seeds), [construction](web-parity-development-construction.md) (EXAV-SCN-024 09:40/10:20/11:00/11:40), [settings](web-parity-development-settings.md) (11 fields) | Midnight fifth-power station scores, hourly steps, FitPlace and same-call build all run in production. Land, fixed and variable plans are covered in the domain. Settings are admitted atomically, with no timer reschedule. The development adaptations are CITY-D021–D026. |
| Mixed-city growth and seeded traces (29) | [Mixed city](web-parity-mixed-city.md): `MixedCityScenarioTests`, `mixed-city.spec.ts` | A legal 64×64 city built from 22 previewed commands runs seed 3 from minute 480 to 14,640 against an independent draw/score model. Seven milestone twins are byte-identical. Developed-producer demolition and rebuild, plus host disconnect and reconnect, run in the domain. EN Owner and JA touch Observer journeys cover the developed site. |
| Multiplayer, rollback and continuation (30–31) | [Regression](web-parity-city-regression.md) (9 cases, 7 injected faults), [continuation](web-parity-city-continuation.md) (12 cases, 27 event classes, 62 branches) | Stale quotes, FIFO cancellation, lost receipts, role denials and cold rejoin are covered. Every fault is byte-identical at its first affected minute. Backup, graceful shutdown, SIGKILL recovery and restore replay exactly. Corrupt and oversized inputs leave the world and named files unchanged. |
| Capacity (32) | [City capacity](web-parity-city-capacity.md), [results](parity/city-capacity-results.json) | Small (8/32/8/200) and medium (32/256/32/2,000) are met in the domain, with 24-hour and seven-day continuation. Large and extent are inadmissible under protocol 13. Browser measurements were not taken. See the P11 qualifications below. |
| Content, localization and distribution (33) | [City delivery](web-parity-city-delivery.md), [bindings](parity/city-delivery.json) | 198 runtime-bound, 5 browser-adaptation, 4 reviewed-empty and 2 P8 declarations. 200 recipes / 2,417 frames with no fallback art. 324 catalog strings, 194 EN/JA UI keys, clean amd64/arm64 images. |

Exhaustive definition coverage and representative integrated journeys are
separate. No single city contains every definition, style and setting. Browser
growth uses one pinned seed and one accepted setting (`landPriceScale` 2.5); its
developed building is fixed. Land and variable development, and the
land → fixed → variable replacement chain, have domain witnesses only.

## Decisions and resolved differences

All 26 [city decisions](parity/city-delivery.json) are implemented and bound to
runtime witnesses: 15 retain source behavior and 11 are adaptations within the
existing plan. This is the current disposition. P7-01's future-tense register
describes its original stage.

| Decision | Final P7 disposition |
| --- | --- |
| CITY-D001–D003 | Heat indexing, initialization, buffers and conductivity precedence retained from source (P7-06/21/23). |
| CITY-D004 | Adaptation: staged actual buy traversal. The reviewed quote equals the debit, where native preview underquotes (P7-15). |
| CITY-D005 | Current-value resale; no acquisition-price input (P7-15). |
| CITY-D006, D009 | Stale non-null ULV cache is durable state; source index and empty-pool outcomes kept, with faults as explicit invalid states (P7-25). |
| CITY-D007 | Adaptation: contribution-ID price ties, station-ID plan order and discovery-order removal (P7-25–27). |
| CITY-D008 | Adaptation: process statics become saved named streams (`construction`, `development`, `land-selection`, `forest`, `time-length`) and per-world settings. Previews and galleries never draw (P7-04/27/28). |
| CITY-D010, D011 | Adaptation, then source retention: atomic settings admission with source-safe domains; cadence scales later deposits without rescheduling (P7-28). |
| CITY-D012, D020 | Caller-specific ownership, booking and gates: catalog player charged, automated plans uncharged (P7-04/07/09/12/27). |
| CITY-D013 | Adaptation: direct-catalog placement replaces commented or throwing native builders; the hidden null is not legal (P7-09–12). |
| CITY-D014 | Land and fence entry booking, rice/vinyl extra calls and forest backing retained; no invented growth (P7-16–20). |
| CITY-D015 | Commercial/HV valuation and `price +=` repricing implemented as minimum P7 valuation. Markets remain P8. |
| CITY-D016, D019 | P6 asymmetry, half-owner listener retention and ordered effects retained; no fabricated traffic consumer (P7-11/13/14). |
| CITY-D017 | Three roads; empty extension menus; obsolete controller and Bus stub source-only (P7-21–24). |
| CITY-D018 | Controlled special stadium provider only; stadium lifecycle remains P8. |
| CITY-D021–D026 | Adaptations: out-of-world ULV null; too-tall plan restarts before removal; penalty cast to Int32.MinValue; hourly timer on next live minute; Apply activates an inactive city; exact round-trip settings text (P7-25–28). |

All four follow-ups (CITY-F001–F004) are delivered: heat traces, index and cache
algorithms, settings domains and minimum valuation. All ten EXAV scenarios
(SCN-017–024/030/031) and seven acceptance companions (SCN-D01, EXAV-CITY-GROW,
search phases, vertical FIFO, settings hazards, booking callers, gallery) name
their production witnesses in the delivery bindings. No P7 decision is unassigned.

## Retained qualifications and open items

Every open item has an owner. None is waived by this closure.

- **P8:** subsidiary market list, purchase, sale and history over
  `CitySubsidiary`; day/month/year account reports and April fiscal presentation
  over the existing `AccountHistory`; banking and stocks. Also the two soccer
  stadium structures, their 40 source strings, the game/event schedule driving
  `StadiumPopulation`, and the reserved `stadium`, `subsidiaries` and `stock-*`
  streams. See the
  [handoff](web-parity-p8-city-handoff.md).
- **P9:** final action-map and manual closure for the city MAN/DEV rows, the
  reachable colour-test authoring workflow and help chapters. Also the EN
  inspector's wrapped "Owner" label (see the fresh captures). DEV-D06 taxonomy
  proposals receive no gameplay credit.
- **P10:** historical desktop city imports, timer migration and required-pack
  diagnostics. Save11-only continuation accepts no historical file.
- **P11:** CITY-CAP-002 (placement still pays a linear world rebuild: 26 ms at
  2,000 structures). CITY-CAP-BUDGET: large/extent are inadmissible under the
  8,192 city-owner/construction-cell wire limit, recorded and not revised; closing
  it needs an owner decision. The medium development-plus-heat minute takes up to
  435 ms. Browser city capacity (`city-capacity.spec.ts`) is unmeasured. Year
  rollover continuation, Linux container runtime and long soak are also open.
  P4-CAP-001/002, FLEET-CAP-001/002 and STATION-CAP-001/002/004 remain open.
- **P1/P2/UX3:** original-runtime, human and native fidelity; IME, display,
  zoom, touch and accessibility on real devices; other browser engines. Chromium
  touch emulation and literal pixels do not close them. ASSET-CROP canonical
  conversion remains POST-ASSETS-07.
- **Optional suites (P2-03/EXTRA-06):** 197 road accessories, 108 dummy cars, Ayase
  sidewalks and other optional city content. Synthetic source/prepared mounts
  grant no real optional-suite credit.
- **Browser regression maintenance: resolved.** The stale cover-catalog count in
  `forest.spec.ts` and `static-ground.spec.ts` (45, but 48 since P7-19 added the
  creek and two greenhouse orientations) is corrected; both specs pass 4/4 in EN
  and JA. The EN station-family failure (first recorded in P7-26/27) was a client
  defect. Since `6ce5f19a`, a planned `worldProfileChanged` re-bootstrap counted
  as a transport failure. Repeated whole-profile save loads therefore escalated
  the reconnect backoff 0.25→5 s, past the page-ready wait. `reconnectSchedule`
  now reconnects a planned re-bootstrap at 250 ms without growing the failure
  backoff, and two unit tests cover it. The EN all-families case (35 definitions)
  and the JA representative case pass 2/2; the `@extended` JA sweep was not run.

## Fresh validation and historical evidence

Fresh checks for this review are listed below. Slice counts above are dated
historical evidence, and the delivery bindings tie them to current files. Only
the critical integrated Chromium specs ran, at the owner's request; the other
city specs keep their recorded P7-08–33 evidence. Capacity workloads, container
builds and optional, native or original-runtime comparisons were not rerun.

| Fresh check | Result | Evidence |
| --- | --- | --- |
| Full Release .NET suite | **2,682/2,682**, zero failed or skipped. The heightmap allocation case that failed under load in P7-28–33 passed this time. | `tmp/p7-34-dotnet.log` |
| Client (Deno) | **495/495** (493 ordinary, two retention) | `tmp/p7-34-deno.log` |
| Python | **277/278 with one existing skip** (owner-supplied historical persistence sample) | `tmp/p7-34-python.log` |
| Source, fixtures and delivery | City delivery bindings, P7-01 review against the pinned archive, P6-01 review, station and train delivery overlays, 703 city fixture cases / 197 files, bundled preparation (catalog `649b3654…`) and project boundaries pass | `tmp/p7-34-source.log` |
| Generated/content/locales/browser policy/Svelte and production build | Pass; svelte-check 0 errors, 0 warnings over 349 files; existing bundle-size advisory | `tmp/p7-34-web-build.log` |
| Critical Chromium (owner request) | **3/3 on the first run**, zero skips or retries: `mixed-city`, `city-multiplayer`, `city-continuation`; their two fixture generators pass | `tmp/p7-34-chromium.log`, `tmp/p7-34-browser/` |
| Corrected cover-count specs | `forest` and `static-ground` **4/4 on the first run** after the 45→48 expectation fix; browser-test policy passes | `tmp/p7-34-cover-chromium.log` |
| Reconnect fix | Client **497/497** (two new backoff cases), build and svelte-check 0/0; `station-building` P6-28 EN all-families and JA representative **2/2 on the first run** | `tmp/p7-34-reconnect-deno.log`, `tmp/p7-34-station-family-fixed.log` |
| `git diff --check` | Pass | `tmp/p7-34-whitespace.log` |

Host Deno and `.deno-version` are 2.9.8; the Dockerfile still pins 2.9.7 and no
container was built here. The .NET SDK is 10.0.402.

Inspected fresh captures: `mixed-city-en-completed.png` shows the developed
Large farmhouse beside the east station, unowned, with land value 20 and 10
residents. `mixed-city-ja-station.png` shows the JA narrow station list with
ST 2 demand 23. Both show current browser presentation only, with no native or
human fidelity credit. In the EN inspector, the narrow label column wraps
"Owner" as "Owne r". This is cosmetic and assigned to P9 panel layout.

Execution and artifact hashes are in the [results record](parity/city-acceptance-results.json).

Reproduce from the repository root:

```sh
dotnet build FreeTrain.Online.slnx -c Release --no-restore
dotnet test FreeTrain.Online.slnx -c Release --no-build --no-restore
deno task --cwd web test
deno task --cwd web check
python3 -m unittest discover -s scripts/tests
python3 scripts/reconcile-city-delivery.py --check
python3 scripts/review-city.py --check --source-root ../freetrain-exav-archive
python3 scripts/city-fixtures.py --check
python3 scripts/check-project-boundaries.py
git diff --check
```

From `web/` (built Release backend and browser sockets required):

```sh
deno task build
deno run -A npm:@playwright/test@1.64.1 test mixed-city.spec.ts city-multiplayer.spec.ts city-continuation.spec.ts --project=canonical --workers=1
deno run -A npm:@playwright/test@1.64.1 test forest.spec.ts static-ground.spec.ts --project=canonical --workers=1
deno run -A npm:@playwright/test@1.64.1 test station-building.spec.ts --project=canonical --grep "P6-28 (EN desktop constructs and reopens every|JA narrow touch constructs and reopens a representative)" --workers=1
```

P7's qualified exit is met. P8 economy and game plugins are next. This report and
the handoff carry unresolved acceptance to the phases that own it. They grant no
stadium, market, report, import or capacity parity here.
