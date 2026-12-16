# P9 integrated acceptance — 16 December 2026

**P9 closes at bundled browser/portable workflow scope.** Every in-scope ExAV UI action
now opens a delivered panel, tool or dialog, or has a recorded adaptation or exclusion.
That covers menus, the clock, appearance, map view, train tracking, messages, sounds,
catalogs, the category tree, inspectors, content diagnostics, About and settings. English
and Japanese are complete over the P9 residue. The stand-alone manual site, also shown in
an in-game dialog, describes the delivered game in both languages. P9-19 reviewed each
master criterion against current evidence. It closed the four items P9-18 left to it and
handed the rest to later owners, listed below.

This acceptance has limits. It grants no historical import, native or original-runtime
fidelity, real-device or other-engine credit, UI performance budget, or real optional-suite
credit. P9-HELP-05 (the final manual review against P10 save, import and recovery behavior)
stays open and moves to P10.

Reviewed implementation base: `5b1b60ddb5115bb624cb73b89d2de6e656890691`.
Behavior authority is stable ExAV 2.1.1.12, archive Git
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, subtree `trunk/`. Wire **protocol 19** and
**Save 15**, from the 16 December parked-cars delivery, are unchanged by this review.

## What P9-19 changed

This review changes no protocol, save, content or simulation. It makes one accessibility fix
in the client (F006), changes one manual sentence, and updates the evidence generators, their
records and four browser specs.

- **Records brought up to date with the owner's commits from 14–16 December.** These
  commits changed the game menu, BGM, hover construction, debug UI and the DummyCar plugin.
  They left `check-web-prototype.sh` failing at four places (P9-19-F001–F004 below). The
  generators now reproduce the owner's hand edits to `workflow-delivery.json`, so the
  records follow the code again.
- **Owner decision on the menu icons.** On 16 December the owner approved the bank and
  securities icons as shown (OWNER-MENU-ICONS-2026-12-16; P9-D018 closed). The P9-03
  record now says `ownerReview: approved`, and the P9 generator fails if either icon is
  not approved.
- **An accessibility check for every panel family.** `localization-closure.spec.ts`
  checks every surface it opens, in EN and JA at 1280 and 360 px. It also covers the
  surfaces added since P9-15: Music & sound, the manual dialog, and the catalog opened from
  View → Building catalog. Details are under P9-16 in the table below.
- **The 360 px catalog toggle.** This is not reproduced at the reviewed base. The same spec
  now opens the catalog from View → Building catalog at 1280 px and then at 360 px, in EN and
  JA, after the tasks have opened and closed it. The catalog shows each time, and a second
  choice closes it. The spec keeps this path.
- **The train-information checkpoint failure.** This was a test assumption, not a product
  fault. The fixture's clock is at 01:40, and since P9-05 Day and night follows the clock
  by default, so the map correctly draws night shades. The test now sets Always day, and
  night shades keep their own test.
- **Manual (P9-19-F005).** City and economy → Read the accounts said there were "no
  buses". Road → Cars now places parked buses, so the sentence now says, in EN and JA,
  that there is no bus service and that parked cars and buses never move.

## Criterion-by-criterion exit review

The master P9 gate: *chapter help matches delivered gameplay in both languages; every
in-scope baseline UI action maps to an operable workflow or a resolved adaptation;
exclusions remain explicit; existing UX, authority, focus and draft contracts hold; no
fixture-only catalog or decorative substitute is presented as gameplay.* Each row is met at
its stated scope. A fixture or a source review alone earns no gameplay credit.

| Criterion | Evidence | Scope and qualification |
| --- | --- | --- |
| **Every in-scope UI action maps to an operable workflow or a resolved adaptation** | [P9 delivery record](parity/p9-delivery.json) (`reconcile-p9-delivery.py --check`, in `check-web-prototype.sh`), over the [P9-01 review](parity/workflow-review.json), the [P9-02 fixtures](parity/workflow-fixtures.json) and the [P9-03–14 delivery](parity/workflow-delivery.json) | **Met.** All 1,406 source actions are dispositioned. The 336 P9 actions (178 residue, 149 closure, 9 adaptation) are each bound once: 333 by P9-03–14 and the three Help actions by the manual dialog (P9-D011). Of the other 1,070, 847 are delivered in earlier phases, each naming a record that must exist (railway, terrain, train, station, city, economy); the rest are infrastructure (151) or source-only or authoring references (52). Of the 43 P9 residue rows, 37 are closed. The other six are closed for P9 and wait only on P10/P11 (below). |
| **Exclusions remain explicit** | Same records; [P9-01 decisions](web-parity-workflows.md) | **Met.** Seven actions are excluded and one is stretch (weather), each with a named decision. Twelve are later-phase, owned by P10/P11. Every P9-D decision has a disposition, and all seven owner questions are answered. Native-only options (Font dialog, Windows menu chrome) and retired options are listed in the P9-14 record. |
| **Help matches delivered gameplay in both languages** | [Manual site](web-parity-manual-site.md); `manual.spec.ts`; the 13 help rows bound to EN/JA sections in the P9 record | **Met, except P10 content.** Eight chapters × EN/JA with 28 matching sections (Roads and crossings is new since P9-18), static pages, cross-links, screenshots and the 13 in-game deep links all resolve. The owner's 14–16 December changes (hover build and remove, no coordinate fields, Game options/Music & sound, city growth, parked cars) are described in EN and JA. F005 fixes the one sentence that no longer matched. Save, import and recovery chapters are accepted only after P10 (P9-HELP-05). |
| **No fixture-only catalog or decorative substitute presented as gameplay** | P9-10 catalog families and P9-11 category tree in the delivery record; `catalog-families.spec.ts`, `category-tree.spec.ts`; [P9-13 diagnostics](web-parity-workflow-diagnostics.md) | **Met.** Every catalog family lists bundled, decoded content that its tool builds. The P9-02 fixtures carry `runtimeAcceptance: false`. Parked cars (Road → Cars) are decorative by design, and the manual and the tool say so; they are an owner-directed stretch delivery, not a stand-in for road traffic. Installed plugins lists 55 bundled plugins (54 + `freetrain.online.road.cars`) and no optional content. |
| **UX, authority, focus and draft contracts hold** | P9-16 audit (`menus.spec.ts`), P9-17 journeys (`workflow-lifecycle.spec.ts`), this review's accessibility check (`localization-closure.spec.ts`) | **Met in Chromium.** Owner, Operator and Observer authority, drafts across world replacement, cold rejoin, reconnect backoff and checkpoint restart are covered by P9-17. Focus return, Escape and roving menus are covered by P9-16. After the F006 fix, the new check finds no unnamed control, dialog, image or region, no broken ARIA or label reference, no duplicate id, no positive tabindex, and no modal dialog without focus, on any of the families it opens. Contrast and target size are not measured by it. They keep the scheme and 44 px coarse-pointer checks from P1/P9-03/P9-16. Real devices and other engines are UX3. |
| **Localization closure (P9-15)** | [Localization overlay](parity/localization-overlay.json), `localization-closure.spec.ts` | **Met.** The 809 residue texts are classified; the 38 bound keys are non-empty in EN and JA. The overlay embeds the bound wording, so it was regenerated for the owner's 15 December rewording (F003). |
| **Distribution (P9-18)** | P9 record `distribution`; `deploy/Dockerfile`; `manual-pages.yml` | **Met at P9-18 scope.** The game image copies only `web/dist`, and the manual ships separately from `web/manual/dist`. The generator fails if either drifts. P9-19 did not rebuild the container image (see fresh checks). |

## Findings

All seven were fixed in this review.

- **P9-19-F001:** `reconcile-workflow-delivery.py` failed: `freetrain-online.dev.v1` (the
  developer coordinate-fields flag, 6656ab8f) was not in the client storage inventory. It is
  now listed as a read-only developer flag, not an option.
- **P9-19-F002:** the same generator still expected the menu entry `'settings'` label and the
  old Settings group order. The owner renamed the label to Game options and reordered the group
  to Game options, Display, Music & sound, City growth parameters (b9f7a119), and hand-edited
  `workflow-delivery.json` to match. The generator now produces that order, the A10 wording and
  the City growth parameters note itself. It keeps the measured `-v14` world names in the P9-04
  clock gate, because those runs measured the Save 14 files whose hashes the record holds; the
  `-v15` renames there were reverted.
- **P9-19-F003:** the localization overlay and the P4-22 railway localization review pinned
  `railHelp`, `speedHelp` and the terrain rectangle help. Those texts dropped "or enter
  coordinates" when coordinate fields became a developer aid (6656ab8f). The source meaning is
  unchanged, so the wording and digests were re-pinned.
- **P9-19-F004:** four `test_workflow_delivery` assertions pinned counts from before the DummyCar
  plugin (5b1b60dd): 13 catalog categories, 54 bundled plugins, Save 14 and no DummyCar
  contributions. They now expect 14, 55, Save 15 and 28. The sound test now finds Music & sound
  after Game options and Display. `content-diagnostics.spec.ts` pinned the same 54 plugins and
  now expects 55.
- **P9-19-F005:** the manual's "no buses" sentence (above).
- **P9-19-F006 (found by the new check):** the catalog's category toggle always set
  `aria-controls="catalog-tree"`, but that region is rendered only while the tree is open. With
  the tree closed, the reference named a missing element, in EN and JA at 1280 px.
  `CatalogTree.svelte` now sets `aria-controls` only while the region exists. The toggle's
  `aria-expanded` is unchanged, and `category-tree.spec.ts` passes.
- **P9-19-F007:** `content-diagnostics.spec.ts` and `content-diagnostics.test.ts` were stale
  after the parked-cars delivery:
  - About showed protocol 19 and Save 15, where the spec expected 18 and 14;
  - the older-save diagnosis now names format 15;
  - the plugin counts went from 54/56 to 55/57.

  The BGM delivery added a libOPNMIDI credit, so Credits now holds a github.com link, which
  the spec forbade. The P9-13 rule is that only About's lineage links the project's own
  repository, so the assertion now forbids only `github.com/FreeTrain-Online` in Credits and
  License. Third-party credits may link their own repositories.

## Retained qualifications and open items

Every open item has an owner. None is waived by this closure.

- **P10:**
  - P9-HELP-05: the save, import and recovery chapters, and the final review of every
    chapter against P10 behavior.
  - Historical import, MRU and further recovery paths (MAN-A21, MAN-E13, MAN-M01, MAN-O10).
  - The world state added during and since P9, which an importer must map or default:
    - the city growth switch (`growthEnabled`, absent means enabled);
    - parked cars with their colour (Save 15);
    - the train colour test settings (P5-25);
    - every P8 economy item in the [P8 handoff](web-parity-p8-economy-handoff.md#p10-desktop-economy-import).
  - BGM is not world state: ExAV saved `currentBGM` in the world, and the port keeps the
    choice per browser (BGM-A01–A05). An importer should drop it.
- **P10/P11:** DEV-A08 operator and authoring documents (stable ids, pack errors,
  compatibility limits).
- **P11:**
  - UI performance budgets, and Fastest (8×) beyond the P9-04 empirical gate.
  - The P8 capacity items (ECON-CAP-001..004 and the P8-26 unmeasured work).
  - The two-architecture image comparison. P9-18 built arm64 only; amd64 and the synthetic
    pack images were not run.
  - MAN-A22 also waits on P11.
- **UX3:** real devices, IME, display zoom and other browser engines. The P9-16 and P9-17
  exit criteria hold in Chromium only.
- **STRETCH-WEATHER:** the weather overlay.
- **POST-ASSETS / POST-BRANDS:** legacy WAV/BMP sources, and the romanized parody names.
- **Optional suites:** no content beyond the bundled set is claimed.

## Fresh validation

Selected Chromium specs ran, by owner policy (no full suite). The other P9 specs keep their
P9-03–17 runs. Logs are in `tmp/p9-19/`, and the [results](parity/p9-acceptance-results.json)
record what ran.

| Fresh check | Result | Evidence |
| --- | --- | --- |
| `check-web-prototype.sh` | Generators, Python and .NET passed in the full run. Its Deno step then failed on F007. After the fix, `deno task test` and `deno task build` passed on their own. The generator checks passed again after the last generator edits. | `tmp/p9-19/check-web-prototype.log`, `deno-test.log`, `web-build.log` |
| Release .NET | **3,049/3,049**, none skipped | same log |
| Client | **712** Deno tests plus 2 render-memory tests; svelte-check 0 errors and 0 warnings over 408 files; game and manual production builds | `tmp/p9-19/deno-test.log`, `web-build.log` |
| Python | **584/585** plus the existing skip (owner-supplied historical save sample). `test_p9_delivery.py` then passed **24/24** with its two new P9-19 tests. | check log |
| Source and generator checks | `review-workflows` and `workflow-fixtures` with `--source-root` against the archive; workflow, localization, P9, railway review, BGM and registered-contribution records current; project boundaries; `git diff --check` | `tmp/p9-19/source-checks.log` |
| Selected Chromium (canonical) | Final: `localization-closure` 2/2 (EN and JA, 1280 and 360 px, with the accessibility check and the View-menu catalog path), `category-tree` 2/2, `content-diagnostics` 2/2, `menus` 2/2, `manual` 1/1, `train-information` **5/5** (the P9-14 colour-template checkpoint now passes). The first runs failed on F006 and F007, as recorded. | `tmp/browser-run-2ebY9n`, `-mDv1V5`, `-pkCZug` (final); `-ORrcz5` (first) |

Not run: the full Chromium suite, container images (amd64 or arm64) and synthetic pack images,
capacity workloads, and native, other-engine or original-runtime comparisons. The P9-18 arm64
image and distribution checks are the latest container evidence. While .NET ran, the working
tree also held another session's uncommitted edits to four .NET test files and the
performance fixtures. They are not part of P9-19 and do not touch the files reviewed here.

## Reproduction

```sh
sh scripts/check-web-prototype.sh
python3 scripts/reconcile-p9-delivery.py --check
python3 -m unittest scripts/tests/test_p9_delivery.py
python3 scripts/review-workflows.py --check --source-root ../freetrain-exav-archive
python3 scripts/workflow-fixtures.py --check --source-root ../freetrain-exav-archive
```

From `web/` (built Release backend required):

```sh
deno task build
deno run -A npm:@playwright/test@1.64.1 test localization-closure.spec.ts category-tree.spec.ts content-diagnostics.spec.ts menus.spec.ts manual.spec.ts train-information.spec.ts --project=canonical --workers=1
```

P9's qualified exit is met. This report carries unresolved acceptance to the phases that
own it, and grants no import, capacity, native or optional parity here.
