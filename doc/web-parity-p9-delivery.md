# P9-18 workflow delivery reconciliation

**14 December 2026, bundled browser/portable and clean distribution scope.** This step adds
no simulation, protocol, save, content or catalog change. The one player-visible change is a
sentence in the manual, explained under P9-18-F001 below.

`scripts/reconcile-p9-delivery.py` generates the [P9 delivery record](parity/p9-delivery.json).
`check-web-prototype.sh` runs it with `--check`, and `scripts/tests/test_p9_delivery.py` has 22
closure and corruption tests. The script joins four generated records:

- the P9-01 [review](parity/workflow-review.json);
- the P9-02 [fixtures](parity/workflow-fixtures.json);
- the P9-03–14 [delivery record](parity/workflow-delivery.json);
- the P9-15 [localization overlay](parity/localization-overlay.json).

It adds the P9-16/17 browser witnesses and the P9-HELP manual site. The script only reads
files. A binding names files that must exist, and does not claim that a test ran. Fresh runs
are recorded in the [results](parity/p9-delivery-results.json).

## What is bound

| Item | Count | Bound to |
| --- | --- | --- |
| Source actions | 1,406 | The **336** P9 actions (178 residue, 149 closure, 9 adaptation) are each bound exactly once. Slices P9-03–14 bind 333. P9-HELP binds the three Help actions: Help → Online help now opens the manual dialog (P9-D011). A residue action must be bound in its own step. The other 1,070 actions keep their earlier evidence: each names a record that must exist (railway, terrain, train, station, city, economy) or a decision. |
| MAN/DEV rows | 145 | Of the 43 P9 residue rows, **37 are closed**. The other 6 are closed for P9 and wait only on P10/P11 (below). The other 102 rows keep their P9-01 disposition. The script refuses a row still waiting on a P9 step. |
| Help rows | 13 | Rows left to P9-HELP are each bound to manual sections that must exist in English and Japanese, for example MAN-A21 → `saves#save`, `troubleshooting#problems`. MAN-A16 is bound to the P9-17 multi-role journey. |
| Text candidates | 3,671 | The 809 P9 residue texts are exactly the overlay's classified set (49 presentation, 15 invariant, 637 technical, 67 diagnostic, 41 inactive). All 38 bound locale keys are non-empty in EN and JA. The other 2,862 keep their slice or reference dispositions. |
| Options | 17 | 12 local, 2 world rules, 2 retired, 1 native-only. Each local option has an inventoried storage key that the client defines. |
| Effect sounds | 3 | `construction.wav`, `train.wav` and `vehiclePurchase.wav` are served byte-for-byte equal to the bundled source. |
| Menu icons | 2 | Bank and securities icons exist and are kept. The owner has still to look at them (P9-D018). |
| Manual chapters | 8 × 2 | The EN and JA chapters and their 27 sections match. Each chapter has a static page in both languages. All chapter cross-links, the three screenshots and the 13 in-game deep links resolve. The manual's Vite entry points equal the chapter list. |
| Decisions | 18 + 7 | Each P9-D decision has a disposition, all seven owner questions are answered, and each decision a slice cites exists. |

### Rows closed for P9 with a later owner

| Row | Waiting on |
| --- | --- |
| MAN-A21, MAN-E13, MAN-O10 | P10: historical import and further recovery paths |
| MAN-M01 | P10: most-recently-used files |
| MAN-A22 | P9-HELP-05 (after P10) and P11 |
| DEV-A08 | P10/P11: operator and authoring documents |

## Distribution

- **Game:** `deno task build` writes the game to `web/dist`. The image copies only `web/dist` to `wwwroot`.
- **Manual:** the manual's own Vite build writes `web/manual/dist`, which `manual-pages.yml` publishes.
- **Separation:** the generator fails if the image copies the manual, if the game build refers to manual
  sources, or if the manual's output or entry points drift.

Fresh results ([results](parity/p9-delivery-results.json), logs in `tmp/p9-18/`):

| Check | Result |
| --- | --- |
| `check-web-prototype.sh` | Passes end to end. It had stopped at its first step since `9f494f4c` (F002), and later at F003 and F004. |
| Release .NET | **3,031/3,031** |
| Client | **692** Deno tests; svelte-check 0 errors and 0 warnings over 401 files; game and manual production builds |
| Python | **576/577**, plus the existing skip (owner-supplied historical save sample). This includes 22 P9-18 tests. |
| Source checks against the pinned archive | `review-workflows.py` and `workflow-fixtures.py` with `--source-root` |
| Clean linux/arm64 image (`--no-cache`) | Builds. Its 617 `wwwroot` files equal local `web/dist`, except the build stamp: the image says `development` because the build context has no `.git`. The image contains no manual. |
| Manual artifact | 24 files in `web/manual/dist`: 16 chapter pages, the root redirect and assets |
| Local publish | 251 files; no optional pack manifests |
| Selected Chromium (canonical) | `manual.spec.ts` 1/1. `train-information.spec.ts` 4/5: the colour-template checkpoint test fails as P9-14 recorded (it looks for day-palette pixels at night) and stays open for P9-19. |

Not run: the linux/amd64 image, the synthetic optional-pack image checks and the full Chromium
suite (owner policy). The other P9 specs keep their P9-03–17 runs.

## Findings

- **P9-18-F001 (fixed):** the P9-15 glossary decision for Bus/バス promised that the manual
  would explain the RoadService account category, but no chapter did. City and economy → Read the
  accounts now says, in EN and JA, that road construction is booked under Bus (the original game's
  name) and that there are no buses or moving road vehicles. `RoadConstruction.cs` books
  `AccountGenre.RoadService` for roads. The generator fails if a glossary decision promises a manual
  explanation that has no binding.
- **P9-18-F002 (fixed):** `check-project-boundaries.py` had failed since `9f494f4c`, when the Scenarios
  library joined the solution. It is the first step of `check-web-prototype.sh`, so nothing after it
  ran. P9-15 recorded the failure as pre-existing. The allowlist now has Scenarios → Content,
  Persistence and Server → Scenarios, matching the project files.
- **P9-18-F003 (fixed):** the P9-15 overlay pinned the live EN/JA locale files and their message
  counts. Two messages added after P9-15 made `reconcile-localization.py --check` fail with no change
  in any classification. Following the P7-33 policy, the overlay now pins only the review and the
  glossary. The bound EN/JA texts it embeds still prove closure.
- **P9-18-F004 (fixed):** `test_inventory_parity` still required the historical `night` registry id,
  which P9-05 replaced with the `day-night` choice (OWNER-APPEARANCE-2026-12-06). P9-15 recorded
  this failure. The test now relocates `night` to `day-night`, as it already relocates `controller`
  to `fleet`.

## Open items and owners

**P9-19 update (16 December 2026):** the four P9-19 items below are closed, and BGM is delivered (BGM-01–06). See the
[P9 acceptance](web-parity-p9-acceptance.md).

| Item | Owner |
| --- | --- |
| P9-HELP-05: refresh the save, import and recovery chapters and accept every chapter against P10 behavior | P10 (P9-HELP-05) |
| Historical import, MRU and further recovery paths (MAN-A21, MAN-E13, MAN-M01, MAN-O10) | P10 |
| Operator and authoring documents for stable ids, pack errors and compatibility limits (DEV-A08) | P10/P11 |
| Owner look at the bank and securities menu icons (P9-D018) | P9-19 (owner) |
| An automated accessibility check per panel family. The P9-16 audit covered only menus, panels, About and EN/JA narrow touch | P9-19 |
| P9-15 observation: at 360 px, View → Building catalog closed the catalog after the 1280 px pass | P9-19 |
| P9-14 recorded failure: the train-information colour-template checkpoint expects day pixels at night | P9-19 |
| Real devices and other browser engines | UX3 |
| UI performance budgets | P11 |
| Weather | STRETCH-WEATHER |
| BGM | Deferred (OWNER-AUDIO-2026-10-27) |
| Legacy WAV/BMP sources | POST-ASSETS |

## Reproduction

```sh
python3 scripts/reconcile-p9-delivery.py --check
python3 -m unittest scripts/tests/test_p9_delivery.py
python3 scripts/review-workflows.py --check --source-root ../freetrain-exav-archive
python3 scripts/workflow-fixtures.py --check --source-root ../freetrain-exav-archive
sh scripts/check-web-prototype.sh
docker build --platform linux/arm64 -f deploy/Dockerfile -t freetrain-online:p9-18-arm64 .
```
