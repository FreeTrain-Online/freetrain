# P8 integrated acceptance — 6 December 2026

**P8 closes at bundled browser/portable economy scope.** Accounting reports and
histories, the computed balance sheet, shared bankruptcy settings, the subsidiary
market, the bank, the stock market and the soccer stadium run in production. Each
one has EN/JA browser controls. Independent models predict their balances, dates
and events, and production matches those predictions, including after save and
reopen. Every registered contribution in the bundled set has a runtime
implementation or a named owner decision. [The P8 handoff](web-parity-p8-economy-handoff.md)
gives P9 the economy action map and help-chapter facts, P10 the desktop economy
import obligations and P11 the capacity findings.

This acceptance has limits. Capacity is measured only in part: P8-26 was wrapped up
early, and its unmeasured items move to P11 with this closure. It grants no
historical economy import, native or original-runtime fidelity, real optional suite
or Chromium capacity credit. Each integrated scenario uses one seed and one command
schedule.

Reviewed implementation base: `f42df65b98d392c257785d617a767f51f5125da7`.
Behavior authority is stable ExAV 2.1.1.12, archive Git
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, subtree `trunk/`.
This review adds documentation, an execution record, one correction to the P8-26
capacity probe and one test that proves the bank instrument limit (see below). No
production code changed. Save 14, protocol 17, the
bundled catalog hash (`0d444d7e…aa65f86f`) and all runtime limits are unchanged.

## Criterion-by-criterion exit review

The master P8 gate has three parts:

1. Independently calculated economic scenarios match balances, dates and events.
2. All in-scope plugin state continues across saves.
3. No in-scope registered gameplay contribution lacks an implementation.

The ordered checklist adds the full accounting presentation, the computed balance
sheet, bankruptcy settings, each financial system's EN/JA workflow, multiplayer and
rollback, measured capacity and reconciled distribution. Each row below is met at
its stated scope. A fixture or a source review alone earns no gameplay credit.

| Criterion / P8 steps | Independent witnesses and runtime evidence | Acceptance scope |
| --- | --- | --- |
| Source contract and fixtures (01–02) | [Contract](web-parity-economy-contract.md): 13 declarations, 325 controls, 10 operations, 32 decisions. [Fixtures](web-parity-economy-fixtures.md): 364 cases in 26 families, 170 anchors, six random contracts | These are source specifications. They are immutable, and the corrections made later are recorded beside them, not written into them. ECON-Q001/Q002/Q003 are settled as ECON-D035/D036/D034. |
| Ledger, genres, scheduler, persistence and authority (03–05) | [State](web-parity-economy-state.md), [scheduler](web-parity-economy-scheduler.md), [transport](web-parity-economy-transport.md) | One detached economy successor holds the accounts, history, instruments, market, stadiums, streams and callbacks. The fifth genre (SoccerTeam) is keyed by source GUID. Saves are current-format only (Save 12, then 13, then Save 14/protocol 17 at P8-16). Money stays within Int64 (ECON-D033). |
| Reports, histories and bankruptcy (06–08) | [Report](web-parity-economy-report.md), [histories](web-parity-economy-history.md), [bankruptcy](web-parity-economy-bankruptcy.md) | Six report periods with the April fiscal year; 30-day and 12-month histories with Sales/Expenditures/Balance; a per-browser genre editor. The bankruptcy increment is Owner-only and shared; the message preference is local. The ExAV graph view and dead Close menu items are dispositioned, not ported (ECON-D004). |
| Subsidiary market (09–10) | [Domain](web-parity-economy-subsidiaries.md), [panel](web-parity-economy-market.md) | Listing at repricing on the saved `subsidiaries` stream (ECON-D009). Repricing assigns the current valuation (ECON-D010, correcting `price +=`). Buying or selling toggles development protection (ECON-D008). Quotes are revalidated in FIFO order. |
| Bank (11–12) | [Domain](web-parity-economy-bank.md), [counter and bankbook](web-parity-economy-bank-counter.md), [bank decision traces](parity/economy-bank-decisions.json) (11 traces) | 1/3/5-year loans and deposits at the source rates (ECON-D013). The limit is 5,000,000,000 − total debt (ECON-D012). The counter is gated on weekday 09:00–17:00 status at execution (ECON-D014). The 30-day warning fires (ECON-D016). A closing payment is subtracted once (ECON-D035), and a closed instrument takes its due callback with it (ECON-D036). |
| Stock market (13–16) | [Content](web-parity-economy-stock-content.md) (39/71/9), [simulation](web-parity-economy-stock-simulation.md), [trading](web-parity-economy-stock-trading.md), [panels](web-parity-economy-stock-panels.md); [seeded traces](parity/economy-stock-traces.json): 2 traces, 792 days, 6,320 updates, 799 events | Six-hourly updates, trends and economic events on the saved `stock-*` streams. The market opens lazily on every mixed world (ECON-D037). Trades use Int64 intermediates (ECON-D019) and are admitted only while the market is open (ECON-D038). Market news is saved (ECON-D039). The price log opens at the opening price (ECON-D040). |
| Soccer stadium (17–20) | [Construction](web-parity-economy-stadium-construction.md), [seasons](web-parity-economy-season.md) (3 traces, 317 games), [properties](web-parity-economy-stadium-properties.md), [passenger service](web-parity-economy-stadium-service.md) (921 rows, 291 stops, 145 fares) | Built and removed with the Soccer stadium tool (K). Completion books 330,000,000 SoccerTeam. Removal books 30,000,000 Subsidiaries, as for every fixed city structure (ECON-F006). Fixtures, attendance, scores and receipts run on the saved `stadium` stream. A December-built stadium plays its corrected fixture list (ECON-D034). Reinforce and PR cost 10,000,000 each. A real station and train serve the post-match crowds. |
| Balance sheet (21) | [Computed sheet](web-parity-economy-balance-sheet.md), [prediction](parity/economy-balance-sheet.json) | This is an owner-approved adaptation (ECON-D007), amended by ECON-D041 (the bank's running totals) and ECON-D042 (a Trains line at resale value). It replaces ExAV's static HTML sample. The sheet is read-only, with Int128 totals. |
| Registered contributions (22) | [Closure](web-parity-economy-registrations.md), [record](parity/registered-contributions.json) | All 483 contributions, 46 routes and 4 engine registrations have runtime evidence or a named owner decision: Manual removed, BGM deferred, debug window and A4/user-file music excluded. P4–P7 bookings and the P5 resale are confirmed in their source genres in every report period. **Gate part 3 is met.** |
| Integrated scenario (23) | [Integrated scenario](web-parity-economy-integrated.md), [prediction](parity/economy-integrated-scenario.json): 26 entries, 5 games, 5 milestones, 87 repricings, 10 stock events | The P7-29 city, extended by commands with a stadium, bank instruments, stock trades, a subsidiary purchase and sale and stadium investment, runs across the April 1 fiscal year end to Y1-04-10. Reports, cash, bank, market, subsidiaries, stadium and balance sheet match the model, both in production and in the EN/JA journey. **Gate part 1 is met** at one seed and one schedule. |
| Multiplayer and rollback (24) | [Regression](web-parity-economy-regression.md) | A fault injected after each of the eleven economy callback kinds fails at its first minute with byte-identical prior state. Also covered: Observer and Operator denials, eight concurrent trades applied once in FIFO order, stale reviews across 13:00 and the close, lost receipts replayed by identity, cold rejoin and world replacement. |
| Save, checkpoint and recovery (25) | [Continuation](web-parity-economy-continuation.md), [bank timers](parity/economy-bank-timers.json) | The P8-23 city runs beside a twin reopened from disk at 825 economy event minutes and 61 branches, covering 13 event classes and 11 command kinds. It matches the P8-23 saves and prediction at all five milestones. The loan warning, loan due and deposit due match an independent model. Backup, shutdown, torn write, SIGKILL and restore replay exactly. **Gate part 2 is met** for the bank, stock market, subsidiaries, stadium and accounts. |
| Capacity (26) | [Economy capacity](web-parity-economy-capacity.md), [results](parity/economy-capacity-results.json) | **Partial.** Measured: the small scene (pinned test) and 15 loaded medium days. The minimum classes on medium miss 400 ms; due bursts are linear. ECON-CAP-001..004 and the unmeasured items go to P11 (see below). No budget is met or revised here. |
| Content, localization and distribution (27) | [Economy delivery](web-parity-economy-delivery.md), [bindings](parity/economy-delivery.json) | 13 declarations, 10 operations, 325 controls, 43 decisions, 122 stock records, 15 clock registrations, 898 source literals and 141 catalog strings, bound to 144 files. Clean amd64/arm64 images pass. P8-27-F001 (the missing preparation script) is fixed. |

The independent models are Python scripts that import no production code:
`economy-integrated-scenario.py`, `economy-bank-timers.py`,
`economy-stadium-service.py`, `economy-balance-sheet.py`,
`economy-stock-traces.py`, `economy-stadium-traces.py` and
`economy-bank-decisions.py`. Each one re-derives its output on `--check`, and all
seven pass fresh in this review.

Exhaustive coverage and the integrated journeys are separate. The integrated city
holds one stadium. Its bank timers are proven on a lighter world with explicit
terms, not across a year of the city. Browser journeys cover EN Owner and JA
narrow or touch Observer/Operator for each workflow. They do not cover every
locale × role × layout combination.

## Decisions and resolved differences

All 43 [economy decisions](parity/economy-delivery.json) are implemented and bound
to runtime witnesses. P8-01's future-tense register describes its original stage;
this table is the current disposition.

| Status | Decisions |
| --- | --- |
| Retain source (16) | D001, D003, D008, D013, D015, D017, D018 (superseded by D038), D021–D023, D025–D028, D032, F006 |
| Owner-directed correction (14), each with a recorded ExAV discrepancy under ECON-POLICY-001 | D005 debts shown, D010 assigned valuation, D011 deposit totals, D012 scaled limit, D014 counter hours, D016 loan warning, D019 Int64 trades, D024 zero score, D033 Int64 money, D034 stadium fixtures, D035 single subtraction, D036 due callbacks, D038 market hours, D040 price log opening |
| Existing-plan adaptation (10) | D002 fifth genre, D004 local report preferences, D006 shared bankruptcy rule, D009 saved `subsidiaries` stream, D020 saved `stock-*` streams, D029 stadium callbacks and names, D030 typed FIFO callbacks, D031 roles and quotes, D037 lazy market, D039 saved news |
| Owner-approved adaptation (1) | D007 computed balance sheet |
| Owner decision (2) | D041 bank running totals, D042 Trains at resale value |

Findings ECON-F001–F006 and P8-27-F001 each have a recorded disposition.
ECON-F001 lists the owner-directed corrections. ECON-F002 records the undersupplied
companies at creation, and ECON-F003 the refused late partial repayment. ECON-F004
(refuse above the MAX) stands. ECON-F005 is ECON-D040. ECON-F006 corrected the P8-02 `upkeep-remove`
fixture. The EXAV-SCN-025/027/028/029 scenarios, the P8 part of SCN-026 and the
SCN-D02/D04 differences name their production witnesses in the delivery bindings.
DEV-P42/D06 proposal economics and the alpha-branch multipliers and bailout stay
excluded, as planned.

**P8-26 probe correction.** P8-26 recorded that an 8,193rd bank instrument was
admitted. That finding was wrong, and the fault was in the probe's small-mode fill
loop, not in production. The loop opened 16 instruments of each kind but advanced
its counter by 64. The rows it labelled 128, 512, 2,048 and 8,192 instruments
therefore held 32, 416, 1,952 and 8,096, and the extra instrument made 8,097,
within the limit. The medium targets were multiples of 64 and were
not affected. The loop now advances by the number it opened. A new test,
`EconomyCapacityTests.BankAssetLimitRefusesTheNextInstrument`, fills the bank to
exactly 8,192 instruments, shows that save and reopen accept them, and shows that
one more is refused by admission and by the save writer. The P8-26 small-scale
rows are relabelled; their timings are not re-measured.

## Retained qualifications and open items

Every open item has an owner. None is waived by this closure.

- **P9:** the final action map and help-chapter entries for every economy panel,
  the tool and the colour test; the stand-alone manual website (P9-HELP,
  OWNER-MANUAL-SITE-2026-12-06); the bank and stock menu icons, converted but not
  drawn; the remaining options (day/night following the clock, message style and
  duration, bounding boxes, hiding trees, surface allocation); the effect sounds
  `train.wav`, `construction.wav` and `vehiclePurchase.wav`. The P7 EN inspector
  "Owner" wrap is still open. See the [handoff](web-parity-p8-economy-handoff.md#p9-action-map-and-help).
- **P10:** desktop economy import. That covers the `World.otherObjects` roots,
  the two `[OnDeserialized]` accounting repairs, `Economy._random`, the bank,
  stock and stadium timer handles, null `boughtThisTrain` purchase times, the
  delegation-controller import, MRU and native window state. Save 14-only
  continuation accepts no historical file. See the
  [handoff](web-parity-p8-economy-handoff.md#p10-desktop-economy-import).
- **P11:** ECON-CAP-001..004 and the work P8-26 left unmeasured: the 90-day run
  and April rollover, subsidiary purchases, game days with many stations in reach,
  medium twin continuation, 8,192 instruments on medium, and
  `economy-capacity.spec.ts` (written but never run). Also: the full `stocks`
  republish (about 200–240 KB every three game hours), year-scale soak, the
  two-architecture image comparison after the Deno 2.9.8 bump, and every earlier
  measured miss (P4-CAP-001/002, FLEET-CAP-001/002, STATION-CAP-001/002/004,
  CITY-CAP-002/BUDGET, the medium midnight). P8-26 stays marked partial. Its
  remaining measurements are owned by P11-PERF and no longer block P8. See the
  [handoff](web-parity-p8-economy-handoff.md#p11-capacity-and-soak).
- **POST-BRANDS:** the romanized parody stock names (ECON-T007) and the 18 stadium
  opponents.
- **P1/P2/UX3:** original-runtime, human and native fidelity; IME, display, zoom,
  touch and accessibility on real devices; other browser engines. Chromium touch
  emulation and literal pixels do not close them.
- **Optional suites (P2-03/EXTRA-06):** no economy content beyond the bundled set
  is claimed. Synthetic source/prepared mounts grant no real optional-suite credit.

## Fresh validation and historical evidence

Fresh checks for this review are listed below. Slice counts above are dated
historical evidence; the delivery bindings tie them to current files. Selected
Chromium specs ran, by owner policy (no full suite). The other economy specs keep
their recorded P8-06..27 evidence. Capacity workloads, container builds and
optional, native or original-runtime comparisons were not rerun.

| Fresh check | Result | Evidence |
| --- | --- | --- |
| Full Release .NET suite (locked restore) | **3,013/3,013**, zero failed or skipped, including the new limit test. The run before the test was added passed 3,012/3,012. | `tmp/p8-28-dotnet-test-final.log`, `tmp/p8-28-dotnet-test.log` |
| Probe correction and limit test | `BankAssetLimitRefusesTheNextInstrument` **1/1**: 8,192 instruments admit, save and reopen byte-identically, and the 8,193rd is refused (`saveTooLarge`) by admission and by the writer. The probe builds with the corrected loop. | `tmp/p8-28-limit.log` |
| Client (Deno) | **577/577** (575 ordinary, two retention) | `tmp/p8-28-deno-test.log` |
| Python | **404/405 with one existing skip** (owner-supplied historical persistence sample) | `tmp/p8-28-python.log` |
| Source, fixtures, models and delivery | 21/21: P8-01 review, P8-02 fixtures, registered contributions, stadium and stock localization, all against the pinned archive; P5/P6/P7/P8 delivery overlays; P6/P7 reviews; bundled preparation (catalog `0d444d7e…`); the seven independent economy models; project boundaries; `git diff --check` | `tmp/p8-28-source-checks.log` |
| Generated/content/locales/browser policy/Svelte and production build | Pass; svelte-check 0 errors, 0 warnings over 375 files; the existing bundle-size advisory | `tmp/p8-28-web-build.log` |
| Selected Chromium (owner policy) | **3/3 on the first run**, zero skips or retries: `integrated-economy`, `economy-multiplayer`, `economy-continuation` | `tmp/p8-28-chromium.log`, `tmp/p8-28-browser/` |

Inspected fresh captures: `integrated-economy-april-en.png` shows the EN sales
report at Y1-04-01 00:00, the first minute of the new fiscal year: This year has
only the Railway ¥18,000 expense, and all five categories are listed.
`integrated-economy-stadium-ja-narrow.png` shows the JA narrow inspector on the
completed stadium beside ST 1 and ST 2, owned (自社), with the shared name fields.
`economy-continuation-game-ja-recovered.png` shows the JA narrow map after crash
recovery, with funds ¥9,168,051,228. These captures are current browser
presentation only, with no native or human fidelity credit. The category that
books road construction is labelled Bus/バス, from the source; the handoff
asks the manual to explain it.

Execution details are in the [results record](parity/economy-acceptance-results.json).

Reproduce from the repository root:

```sh
dotnet restore FreeTrain.Online.slnx --locked-mode
dotnet build FreeTrain.Online.slnx -c Release --no-restore
dotnet test FreeTrain.Online.slnx -c Release --no-build --no-restore
deno task --cwd web test
deno task --cwd web check
python3 -m unittest discover -s scripts/tests
python3 scripts/reconcile-economy-delivery.py --check
python3 scripts/review-economy.py --check --source-root ../freetrain-exav-archive
python3 scripts/economy-fixtures.py --check --source-root ../freetrain-exav-archive
python3 scripts/reconcile-registered-contributions.py --check --source-root ../freetrain-exav-archive
python3 scripts/economy-integrated-scenario.py --check
python3 scripts/economy-bank-timers.py --check
python3 scripts/check-project-boundaries.py
git diff --check
```

From `web/` (built Release backend and browser sockets required):

```sh
deno task build
deno run -A npm:@playwright/test@1.64.1 test integrated-economy.spec.ts economy-multiplayer.spec.ts economy-continuation.spec.ts --project=canonical --workers=1
```

P8's qualified exit is met. P9 workflows, localization and help are next. This
report and the handoff carry unresolved acceptance to the phases that own it. They
grant no import, capacity, native or optional parity here.
