# P8-27 economy content, localization, distribution and evidence reconciliation

The 6 December 2026 audit recorded [economy delivery bindings](parity/economy-delivery.json)
and [execution results](parity/economy-delivery-results.json) alongside the P8-01 source and
translation reviews and P8-02 fixtures. The recorded build used Save 14, protocol 17
and catalog hash `0d444d7e…aa65f86f`. The [generator is archived](../attic/tools/bundled-catalog-audits/).

The generator checked that each recorded binding resolved to a file at delivery.
Execution results and git provide the point-in-time hashes and run counts.

## Content, art and controls

**Declarations (13).** The P8-01 review declares 13 contributions. Each resolves to a registered
consumer route that [P8-22](web-parity-economy-registrations.md) closes as runtime, a browser
destination registered in `web/src/lib/game-ui.ts`, and a bilingual label:

| Declaration | Delivery |
| --- | --- |
| Five `accountGenre` (Rail, Road, Subsidiaries, Others, SoccerTeam) | Closed genre set of the ledger; `accountGenre*` labels; reports route |
| Sales report, Subsidiaries (`dockingContent`) | Sales report and Subsidiary market panels |
| Bank and Stock market menu entries and docking contents | Bankbook, Stock holdings and Stock market panels (the counter and the bankbook share one source declaration) |
| Soccer stadium special structure and structure | Stadium tool, the fixed-3d stadium recipe and the special `city-stadium` listener |

**Art.** The stadium structure's recipe has 120 frames: 75 ready (each with all eight season/light
alpha masks, checked by the P7-33 closure) and 45 source-invisible. None needed a crop correction and
no fallback art is admitted; the generator fails if the stadium recipe or either sheet is missing. Two
other P8 bitmaps are converted content assets that **no browser surface draws**: the bank and stock
menu icons (`bank_icon.bmp`, `SEC_icon.bmp`). The browser menus use their shared window icon. They are
recorded as assigned to P9 menu/toolbar adaptation, not dropped and not claimed as displayed.

**Controls.** All **10** operations and **325** source control/action records bind to production
code, focused .NET and client tests, browser specs and slice reports; the integrated P8-23..26
witnesses are shared by every operation. That is **144** bound files, each required to exist. The
records reconcile semantics; they do not claim a separate web widget for every desktop control. The
34 `options-boundary` controls are not P8 controls: the bankruptcy tab is runtime (P8-08), and message
style, names/poles/bounding boxes/trees, fonts, surface allocation and day/night appearance stay with
P9 (configuration and view) and P1/P10 (native).

**Decisions.** All 32 P8-01 decisions plus 11 later ones (ECON-D033..D042 and finding ECON-F006) are
bound to their operations and delivering slices; each must still appear in the
[contract](web-parity-economy-contract.md). By status: 16 retain-source, 14 owner-directed
corrections, 10 existing-plan adaptations, two owner decisions (ECON-D041/D042) and one
owner-approved adaptation (ECON-D007). Five dependency chains, five follow-ups, five scenarios and two
difference findings are carried unchanged. Reciprocal MAN/DEV requirements may only grow.

**Data records.** All 122 stock records reconcile with the prepared catalog `stockMarket`: the 119
loaded records (39 business types, 71 companies, nine events) equal it by identity, and the three
`sample.xml` records stay inert and never distributed.

**Clock registrations and random streams.** All 15 source clock registrations resolve to a production
registration (11 scheduled handler kinds, plus the subsidiary reprice, the two status labels, which
the port derives from the clock instead of scheduling, and the lazy account rollover). All six random
streams are reserved by name in `RandomStreams.cs`. The 13 source booking calls and 17 existing booking
callers keep their source genres (P8-22).

**Resources.** All 24 P8-01 resources keep their pinned hashes: 14 desktop `.resx` files stay inert and
are never deserialized or distributed; four bitmaps are converted content assets (the two stadium sheets
and the two menu icons); six project and manifest files are inert build metadata.

## English and Japanese

All **141** catalog strings resolve through exactly one delivered mechanism:

| Mechanism | Count |
| --- | --- |
| Reviewed stock text (39 business types, 69 distinct company-name strings for the 71 companies, nine event descriptions) | 117 |
| Reviewed stock manifest strings (window, menu and plug-in names) | 3 |
| Feature UI labels (panel, tool and genre names) | 12 |
| Plugin title and author attribution (bank, stock market, stadium) | 6 |
| Inactive source (`sample.xml`, never loaded) | 3 |

The 898 source literals keep exact source and Japanese hashes: 451 technical literals stay invariant,
27 diagnostics map to typed rejections, and 420 presentation strings bind to their implementing feature
(40 of them are the reviewed stadium text, bound to the app keys by `check-stadium-localization.py`).
The UI keys used by the bound components exist and are non-empty in both EN and JA, including help,
review, cost and rejection wording. ECON-T001..T006 are unchanged and ECON-T007..T010 are carried.

## Distribution and fresh execution

Fresh evidence is recorded in [execution results](parity/economy-delivery-results.json) and
`tmp/p8-27-*`.

| Check | Result |
| --- | --- |
| Release .NET (locked restore, build, full test) | **3,012/3,012** |
| Client (Deno) | **577/577** (575 ordinary, two retention); generated, content, locale and browser-policy checks pass; svelte-check 0 errors/warnings over 375 files |
| Python | **404/405 with one existing skip** (owner-supplied historical persistence sample); 25 economy delivery tests pass, including the distribution guard below |
| Source and fixtures | P8-01 review, P8-02 fixtures, P8-22 registrations, stadium and stock localization against the pinned archive; P5/P6/P7/P8 delivery overlays; bundled preparation; the independent bank, stock, stadium, balance-sheet and integrated predictions; project boundaries; `git diff --check` pass |
| Selected Chromium | **5/5** on the first run, by owner direction (no full suite): stock market, bank, stadium, balance sheet and registered contributions, in EN Owner and JA narrow touch |
| Local publish | 248 files; no `plugin-set.xml` or `prepared-pack.json` |
| Containers | Clean **linux/amd64** and **linux/arm64** images pass bundled checks (238 assets, 505 unique media, four notices, catalog hash unchanged) and the synthetic source, prepared and base-after-optional checks (two, two and zero packs). All 610 static files of the amd64 image match local `web/dist` byte for byte. |

The three Chromium captures read were the EN stadium (the source-art stadium draws beside a real station), the JA stock market (fully Japanese, with the saved market news) and the JA narrow balance sheet. Account history, subsidiary market, integrated economy, continuation and multiplayer specs were not rerun: their recorded P8-06..25 evidence stands, and the generator binds their current files. `economy-capacity.spec.ts` was not run (P8-26).

**Finding P8-27-F001 (fixed).** The clean image build had failed since P8-13. `scripts/prepare-bundled-content.py` imports `content_stock_market.py`, but neither Dockerfile script copy list nor the server project's `PluginPreparation/scripts` content included it, so the frontend stage failed (`ModuleNotFoundError`) and an image that did build would have rejected every optional pack at startup. Local builds hid it because the repository has the module. `deploy/Dockerfile` (both stages) and `FreeTrain.Online.Server.csproj` now list it, and `PreparationDistributionTests` fails if an imported preparation script is missing from either list. The container Deno was 2.9.7 against the pinned 2.9.8; the frontend base image is now `denoland/deno:2.9.8` (index digest `sha256:a0d88a7f…`), `README.web.md` and `doc/web-deployment.md` agree, and the frontend stage was rebuilt on 2.9.8 (the two-architecture image comparison above predates the bump and was not rerun). Synthetic pack registration grants no real optional-suite acceptance.

## Open items and owners

Nothing in the economy is silently open. The qualifications below keep their owners.

| Item | Owner |
| --- | --- |
| P8-26 not measured: 90-day run and April rollover, subsidiary purchases, game days with many stations in reach, medium twin continuation, 8,192 instruments on medium, and `economy-capacity.spec.ts` (written, never run). P8-28 moved these to P11-PERF; P8-26 stays partial. | P11 |
| ECON-CAP-001..004 (linear per-instrument cost, burst misses above about 150 instruments in one minute, medium minute classes at or over 400 ms) | P11 |
| Bank and stock menu icons are converted but not drawn | P9 |
| Final action map, economy help-chapter facts, options and appearance | P9 |
| `otherObjects` roots, accounting repair callbacks, `Economy` random state, missing purchase dates, historical desktop economy imports and timer migration | P10 |
| Real-world brand-like stock names stay romanized parodies | POST-BRANDS |
| Native, original-runtime, human, other-engine and optional-suite fidelity | Unchanged qualifications |

## Reproduction

From the repository root:

```sh
python3 scripts/review-economy.py --check --source-root ../freetrain-exav-archive
python3 scripts/economy-fixtures.py --check --source-root ../freetrain-exav-archive
python3 scripts/reconcile-registered-contributions.py --check --source-root ../freetrain-exav-archive
python3 scripts/check-stadium-localization.py --check --source-root ../freetrain-exav-archive
python3 scripts/check-stock-market-content.py --check --source-root ../freetrain-exav-archive
python3 -m unittest discover -s scripts/tests
dotnet restore FreeTrain.Online.slnx --locked-mode
dotnet build FreeTrain.Online.slnx -c Release --no-restore
dotnet test FreeTrain.Online.slnx -c Release --no-build --no-restore
```
