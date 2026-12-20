# P6-27 station content, distribution and wording reconciliation

The 11 November 2026 delivery audit recorded [station delivery bindings](parity/station-delivery.json)
and [execution results](parity/station-delivery-results.json) alongside the
P6-01 source review. The recorded build used Save10 and protocol9. Integrated
phase acceptance is recorded in [P6-28](web-parity-p6-acceptance.md).

The audit generator and tests are [archived](../attic/tools/station-delivery-audit/).
They used the retired checked-in catalog and generated station profile. The
delivery JSON remains available as historical evidence and for downstream
checks. The station source review still runs via `python3 scripts/review-stations.py --check`.

## Content, controls and decisions

The inventory accounts for all 99 P6-assigned declarations: 35 constructed station
definitions, six exact departure bells, one station-list action, 54 P4 stationary
decorations and three retained, deferred BGM declarations. Station-shaped
stationary decorations remain P4 objects and do not supply station service.
All station definitions match the generated registration profile; each station
and decoration resolves its own ready recipe. All six bells resolve their exact
hashed WAV, including the authored silence choice. No replacement art is admitted.

All 149 renderer selectors are enumerated: eight slim platform/roof selectors,
two wide centers, one wide yard, 42 passage selectors and 96 stair selectors.
Every frame must resolve its prepared surface and all eight season/light alpha
masks. Lane edits use the same yard/center recipes and retain independent graph
ownership; they do not introduce another art family.

The source's 12 operations, 78 control/action records, 14 decisions, four dependency
chains and 26 acceptance descriptions each have explicit implementation and
executable witness bindings. Operation rows retain every MAN/DEV/EXAV requirement
and source control name. These bindings reconcile semantics; they are not a claim
that every desktop control has a separate web widget. Host properties share one
inspector, orientation and length use typed controls, and station lists use stable
IDs instead of desktop name/hash identity. Tests and source fixtures are distinct:
construction, actual yard/controller service, passenger exchange and continuation
come from domain/browser witnesses, never from a ready recipe or fixture alone.

The 15 source scenarios retain their expected hashes and companion phases.
SCN-009 TURNING/diagram acceptance remains the P5 implementation and P9/P10
boundary; SCN-016 legacy timer migration remains P10; SCN-020 generic timed
ConstructionSite is a negative station dependency and remains P7. SCN-030 covers
station aggregates, with development consumers still P7/P9. Ordinary/special
provider inputs are explicitly controlled, preserving SCN-D01 listener asymmetry;
this audit grants no evolving-city gameplay credit.

EXAV-GAL-001 is reconciled as a portable correction: three ordinary index23 stair
recipes use authored x288 with original x388 rectangles retained in correction
metadata. The six raw invalid witnesses, source bitmap bytes and independent
source-review tables remain unchanged. P6-15's exhaustive pixels/picks and the
fresh stair browser comparison verify the corrected portable rendering. Original
ExAV execution/native/human fidelity is still unaccepted and is carried explicitly
to P6-28/P2; it is not silently closed by the correction.

## English and Japanese

All 215 source literals retain exact source/Japanese hashes, historical donor
records and their classification: 110 technical/format literals stay invariant;
105 presentation/dynamic strings bind to the implementing feature. All 90 catalog
strings retain source keys, hashes and donor provenance. Source Japanese and the
existing source-bound English catalog/plugin translations remain available with
credits, authors, notices and original identities. Deferred BGM metadata does not
claim playback. Source reviews retain their historical “not shipped” status;
this overlay records current feature delivery.

The generator validates 183 distinct nonempty EN/JA resource keys, including
direct component keys and indirect stop-diagnosis keys. The normal locale checks also enforce the full
key/placeholder contract and source-bound catalog translations. Semantic browser
adaptations preserve these distinctions:

| Source meaning | Delivered wording/behavior |
| --- | --- |
| Platform versus station building | Separate platform and station controls and properties |
| Actual waiting versus demand | Waiting clamps demand minus taken passengers; raw demand is separately shown |
| Train events | “Train calls” counts load/unload calls, including zero-supply calls, rather than unique trains |
| Empty stock / forwarding | Forwarding suppresses boarding; distinct from arrival Pass and zero supply |
| Passageway | Cosmetic only, free; does not connect logical hosts or start passenger service |
| Slim platform | Separate roofed/unroofed choices, four directions and source roof selectors |

No-stop guidance covers disconnected hosts, direction, formation/stop index,
actual current head position, Pass, forwarding, waiting, departure readiness and
zero supply. Help describes current confirmed state rather than future timetable
prediction, shared station/group/controller settings, decaying averages, and the
controlled-provider/P7 boundary. Historical English donor text is a reference;
accelerators, modal layouts and technical literals are not blindly copied into UI.

## Distribution and fresh execution

Fresh evidence is recorded in [execution results](parity/station-delivery-results.json)
and `tmp/p6-27-*`. The full Release backend run passes **2,304/2,304 without skips**;
locked restore/build and local server publish pass. Client tests pass **386/386**
(384 ordinary and two retention). Python passes **227/228 with one existing skip**
for the owner-supplied historical persistence sample. All seven new delivery
closure/corruption tests also pass after the final inventory refinement. The 821
independent source fixtures, source review, preparation, boundaries, generated
contracts, content, locale and Svelte checks pass (zero Svelte errors/warnings).
Production build passes with the existing bundle-size advisory.

The final focused Chromium selection passes 15 station journeys, with two bell
cases initially skipped for missing fixture configuration. A fresh real-fleet
fixture from `Generate_real_selected_bell_departure_fixtures` enables both bell
cases, which pass separately. Thus **17 distinct cases execute and pass**; the
initial skips are not counted as successes. EN/JA desktop/narrow touch cover real
station construction, all passage/stair materials, exhaustive art/picking,
controller/group changes, two-station passenger service, sorted list/diagnosis,
midnight, peers, reopen/restart and committed bells. Japanese narrow station
information and the full spring/day stair sheet were visually inspected.

The clean Docker context builds both **linux/arm64** and the documented default
**linux/amd64** images. Both pass ephemeral bundled checks: 238 assets, 505 unique
media artifacts and four notices match hashes, with canonical bootstrap readiness.
The extracted amd64 image has 854 files; all 610 static files match local
`web/dist` byte for byte. Local publish has 247 files; local/container managed
notices match all four catalog notices. Neither artifact contains `plugin-set.xml`
or `prepared-pack.json`. The unchanged bundled catalog hash is
`2c0e68ac49484cc0918a94f0b53d2f82dbb8b5ac3fab4ccdf8b3c291841c1c79`.
Arm64 container checks pass source and prepared synthetic registrations with two
packs each and the same set hash, then base-only with zero optional packs.

The host has Deno **2.9.8**, so `check-web-prototype.sh` correctly rejects its
pinned-version guard. Its remaining checks were run separately; Docker frontend
builds use the pinned **2.9.7**. No pin is changed and no host 2.9.7 run is claimed.
An initial sandbox .NET publish stalled; the authorized host publish passed.
Exploratory command-selection errors and an interrupted overly broad browser run
receive no acceptance credit. Initial Python findings were corrected: the crop
regression now expects 18 unresolved crops plus three provenance-bound corrected
recipes, and P5 delivery evidence includes the P6-22 station shared-controller key.

Recorded verification commands from the repository root:

```sh
python3 -m unittest discover -s scripts/tests
python3 scripts/review-stations.py --check
python3 scripts/station-fixtures.py --check
python3 scripts/check-project-boundaries.py
dotnet restore FreeTrain.Online.slnx --locked-mode
dotnet build FreeTrain.Online.slnx -c Release --no-restore
dotnet test FreeTrain.Online.slnx -c Release --no-build --no-restore
dotnet publish src/FreeTrain.Online.Server/FreeTrain.Online.Server.csproj -c Release --no-restore -p:UseAppHost=false -o tmp/p6-27-publish
deno task --cwd web test
deno task --cwd web build
docker build --platform linux/amd64 -f deploy/Dockerfile -t freetrain-online:p6-27-amd64 .
python3 scripts/check-bundled-deployment.py --image freetrain-online:p6-27-amd64 --platform linux/amd64
docker build --platform linux/arm64 -f deploy/Dockerfile -t freetrain-online:p6-27 .
python3 scripts/check-bundled-deployment.py --image freetrain-online:p6-27 --platform linux/arm64
python3 scripts/check-optional-deployment.py --image freetrain-online:p6-27 --platform linux/arm64
FREETRAIN_BELL_FLEET_OUTPUT="$PWD/tmp/p6-27-bell.json" dotnet test tests/FreeTrain.Online.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~Generate_real_selected_bell_departure_fixtures
```

From `web/`, run Playwright directly so file selection is explicit:

```sh
FREETRAIN_BELL_FLEET_OUTPUT="$PWD/../tmp/p6-27-bell.json" deno run -A npm:@playwright/test@1.64.1 test station-building-domain.spec.ts passage.spec.ts passenger-service.spec.ts station-controller.spec.ts station-information.spec.ts departure-bells.spec.ts --project=canonical
```

The recorded 15+2 runs used the same selection with bells enabled in the second
run. Logs and screenshots are local evidence, not bundled application assets.
The release Docker context excludes archives, optional roots, host node_modules,
compiled outputs and saved worlds. No real optional suite is accepted by synthetic
source/prepared registration tests. P2 optional repairs, native/other-engine/IME/
accessibility and original-runtime fidelity retain their existing qualifications;
P10 imports and P11 performance findings remain open.
