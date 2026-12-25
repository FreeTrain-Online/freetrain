# P7-33 city content, localization, distribution and evidence reconciliation

The 1 December 2026 delivery audit recorded [city delivery bindings](parity/city-delivery.json)
and [execution results](parity/city-delivery-results.json) alongside the P7-01
source review, P7-02 fixtures and P7-09/P7-11 wording reviews. The recorded
build used Save11, protocol13 and bundled catalog hash `649b3654…2d981122`.
Integrated phase acceptance is recorded in [P7-34](web-parity-p7-acceptance.md).

The audit generator and its tests are [retired](parity/README.md#retired-audit-tools).
They used the retired checked-in catalog and generated profiles. The delivery
JSON remains available as historical evidence and for the downstream checks
that read it. For current bundled plugin validation, use
`deno task --cwd web check:content`.

## Content, art and controls

The inventory accounts for all **209** P7-01 city declarations:

| Delivery | Count | Declarations |
| --- | --- | --- |
| Runtime-bound | 198 | 66 fixed, 55 variable-height and 8 half-voxel structures; 66 ground/fence/tool definitions; 3 road styles |
| Browser adaptation | 5 | Generic-structure and half-voxel menus, the category tree window (all in the Buildings panel), the land value inspector and development tuning |
| Reviewed empty | 4 | Two empty road-extension menus (no instances, moving cars or bus routing claimed); two zero-volume null sentinels |
| P8-owned | 2 | Soccer stadium structures: P7 carries the controlled stadium provider contract only |

Every runtime-bound declaration resolves to its registered profile entry and
recipe. All **200** referenced recipes and **2,417** frames close: 2,262 ready
frames have a prepared surface and all eight season/light alpha masks, and 137
are source-invisible members. The 18 invalid source crops in two variable
buildings and four farmland recipes resolve only through the owner-authorized
ASSET-CROP corrections in `variable-city-art.json` and `static-ground-art.json`,
with original rectangle, anchor and sheet hashes checked. An uncorrected crop, an
unused correction or a frame missing one alpha mask fails the generator. No
fallback art is admitted. Random land resolves its selections, and the bulldoze tool and
extension menus have no drawable frames. Land-property and invisible fence-host
system definitions bind to their own art and host contracts.

All 16 operations, 215 source control/action records, 26 decisions (15
retain-source and 11 existing-plan adaptations), four dependency chains and four
follow-ups bind to production code, focused .NET/client tests, browser specs and
their slice reports. They also bind to the shared P7-29–32 integrated witnesses.
That makes 137 bound files in total, each required to exist. The records reconcile semantics; they do not
claim a separate web widget for every desktop control. The 10 EXAV scenarios and seven acceptance companions
(SCN-D01, EXAV-CITY-GROW, search phases, vertical FIFO, settings hazards, booking
callers and the gallery) name their witnesses. Inherited fixtures grant no
execution credit by themselves.

Reciprocal MAN/DEV rows may only add obligations. P7-20 added DEV-P26 sprite tags
and DEV-P28 voxel bounds to `fences`. The P7-01 checker had rejected this since
P7-20 (recorded as pre-existing in P7-27). The checker now accepts exactly that
explicit addition, and the overlay records it.

All 194 P7-01 resources keep their pinned hashes:

- 137 are converted content assets, two of them P8 stadium sheets.
- 51 desktop `.resx` files stay inert and are never deserialized or distributed.
- Four native icons, sounds and the splash image are retained as native assets.
- One readme is a distributed notice.
- One palette XML stays inert.

## English and Japanese

All 324 catalog strings resolve through exactly one delivered mechanism:

| Mechanism | Count |
| --- | --- |
| Reviewed content localization (structure names, groups, descriptions) | 150 |
| Feature UI labels (ground, fence and road names, groups and descriptions) | 108 |
| Plugin title and author attribution | 60 |
| Browser adaptation (category tree and development tuning menus) | 3 |
| Retained attribution (one plugin homepage, kept in the published source metadata) | 1 |
| Reviewed empty (second title of the empty road-extension library) | 1 |
| P8-owned (stadium name) | 1 |

Feature labels are read from the same tables the browser uses (`fence-edit.ts`,
`road-art.ts` and `land-edit.ts`), so a changed table fails closure. All 776 source
literals keep exact source and Japanese hashes:

- 400 technical literals stay invariant.
- 47 inactive references have no UI.
- 31 diagnostics map to typed rejections.
- 258 presentation strings bind to their implementing feature.
- 40 stadium strings stay with P8.

The 194 distinct UI keys used by bound components exist and are non-empty in both
EN and JA, including help, review, cost and rejection wording. All 95 P7-09/P7-11
reviewed structure keys remain reviewed. The 252 source categories are catalog
metadata for Buildings-panel browsing; DEV-D06's proposed taxonomy is not
simulation. CITY-T001–T005 meaning decisions are unchanged.

## Historical evidence

Earlier checks failed on ordinary later edits because they mixed point-in-time
evidence with live checks. The follow-up to P7-33 separates the two:

- **Source reviews** (`review-stations.py`, `review-city.py`) verify their recorded
  input hashes against the bytes at the commit that signed them: `02f66575` (P6-01,
  re-signed in P6-20) and `e80c762c` (P7-01). Live runtime-policy and handoff docs
  can change freely. A full git history is required. The P7-05 archival copies
  `p7-01-runtime-policy.txt` and `p7-01-station-handoff.txt` were removed.
- **Delivery overlays** (P5-29 train, P6-27 station, P7-33 city) stopped recording
  live-file and catalog hashes. At the time, `--check` verified that every bound
  file existed and that the city profile came from the catalog in that checkout.
  Point-in-time hashes live in the results files and git.
- Changing a bound file, the runtime policy or the station handoff now leaves all
  five checks passing, while the 46 review and delivery corruption tests still fail
  real closure breaks.
- `review-city.py` and `reconcile-train-delivery.py` now run in
  `check-web-prototype.sh`; their absence is why the earlier failures went
  unnoticed. The explicit P7-20 `fences` DEV-P26/DEV-P28 addition remains a
  reviewed allowlist entry.

The [execution results](parity/city-delivery-results.json) describe commit
`1a1b9bcd`. After this follow-up, the source/fixture checks, the archive review and
the Python suite (277/278 with the existing skip) were rerun; no runtime code changed.

## Distribution and fresh execution

Fresh evidence is recorded in [execution results](parity/city-delivery-results.json)
and `tmp/p7-33-*`.

| Check | Result |
| --- | --- |
| Release .NET (locked restore, build, full test) | **2,681/2,682**. The heightmap allocation-envelope case failed under full parallel load, as in P7-31, and passed alone (3/3). |
| Client (Deno) | **495/495** (493 ordinary, two retention); generated, content, locale and browser-policy checks pass; svelte-check 0 errors/warnings over 349 files |
| Python | **277/278 with one existing skip** (owner-supplied historical persistence sample); the 12 new city delivery closure/corruption tests pass |
| Source and fixtures | P7-01 review against the pinned archive, P6-01 review, P5/P6/P7 delivery overlays, bundled preparation, city/station/relief/coast/water/forest fixtures, project boundaries and `git diff --check` pass |
| Critical Chromium | **13/13** on the first run (owner request: critical specs only) |
| Local publish | 247 files; no `plugin-set.xml` or `prepared-pack.json` |
| Containers | Clean **linux/amd64** and **linux/arm64** images pass bundled checks: 238 assets, 505 unique media and four notices, catalog hash unchanged. The amd64 image has 854 files; all 610 static files match local `web/dist` byte for byte. Arm64 synthetic source and prepared registration each admit two packs with the same set hash; base-only then admits zero. |

The two Chromium specs cover each structure family against independent pinned-XML
pixels and alpha picks in eight appearances: all 66 fixed, 55 variable (minimum
and maximum stacks with gray cuts) and eight half-voxel structures. They also
cover construction stages, cuts at forced winter night, full scenes beside trains
and stations, and an EN/JA narrow DPR2 site that keeps its save. Buildings-panel
coverage includes EN/JA category browsing, plugin attribution that follows
language changes, keyboard and narrow layout, and Observer browsing. The
winter-night fixed gallery and the JA narrow inspector were inspected visually:
all 66 definitions draw without placeholder art, and the inspector wording is
fully Japanese. Ground, fence, road, settings and continuation specs were not
rerun. Their recorded P7-16–31 evidence stands, and the generator binds their
current files.

`.deno-version` and the host are Deno **2.9.8**, but the Dockerfile frontend stage
pins **2.9.7**. Static output still matched byte for byte. No pin is changed and
no 2.9.7 host run is claimed. The .NET SDK is 10.0.402 in both. Synthetic pack
registration grants no real optional-suite acceptance. Native, original-runtime,
human and other-engine fidelity and IME/accessibility keep their existing
qualifications. P8 stadium/market/reports, P9 action-map closure, P10 imports and
the open P11 capacity findings (CITY-CAP-002/BUDGET, P4/FLEET/STATION-CAP) are
unchanged.

## Recorded verification commands

From the repository root:

```sh
python3 scripts/review-city.py --check --source-root ../freetrain-exav-archive
python3 scripts/review-stations.py --check
python3 scripts/city-fixtures.py --check
python3 scripts/check-project-boundaries.py
python3 -m unittest discover -s scripts/tests
dotnet restore FreeTrain.Online.slnx --locked-mode
dotnet build FreeTrain.Online.slnx -c Release --no-restore
dotnet test FreeTrain.Online.slnx -c Release --no-build --no-restore
dotnet publish src/FreeTrain.Online.Server/FreeTrain.Online.Server.csproj -c Release --no-restore -p:UseAppHost=false -o tmp/p7-33-publish
deno task --cwd web test
deno task --cwd web check
deno task --cwd web build
docker build --platform linux/amd64 -f deploy/Dockerfile -t freetrain-online:p7-33-amd64 .
python3 scripts/check-bundled-deployment.py --image freetrain-online:p7-33-amd64 --platform linux/amd64
docker build --platform linux/arm64 -f deploy/Dockerfile -t freetrain-online:p7-33 .
python3 scripts/check-bundled-deployment.py --image freetrain-online:p7-33 --platform linux/arm64
python3 scripts/check-optional-deployment.py --image freetrain-online:p7-33 --platform linux/arm64
```

From `web/`, run the critical Chromium selection:

```sh
deno run -A npm:@playwright/test@1.64.1 test city-rendering.spec.ts building-catalog.spec.ts --project=canonical
```

Logs and screenshots are local evidence under `tmp/p7-33-*`, not bundled assets.
