# P10 acceptance and P11 handoff

P10 covers compatibility and recovery for the bundled gameplay profile on Save 15
and wire protocol 19. ExAV imports use the D6 profiles and the D1 omission rules.
Save 15 uses the owner's 17 December D4 decision to rebind compatible references
and verify admission before asking the Owner to replace the world.
[Import decisions](parity-legacy-import-contract.md) ·
[Conversion and rebinding](parity-legacy-import-conversion.md)

## Exit criteria

| Criterion | Acceptance evidence |
| --- | --- |
| ExAV profiles, partial import and complete diagnostics | The UC reader and profile adapters cover ExAV 0.4, 0.6.x and stable 2.1.1.12 in `.ftgd` and `.ftgt`. Real 0.4 and 0.6.2 binary files and the stable binary/SOAP pair exercise all three profiles. The 0.6.2 sample retains all 240,000 ground heights and has zero omissions. The stable pair also has zero omissions. The 0.4 city keeps terrain and track and matches both golden reports, which account for 36 unresolved plugins including one unknown. The synthetic missing-content fixture covers dependant omissions and the default bell substitution. The selectable EN/JA report includes contribution IDs, counts, adjustments and continuation limits. [Profile scope](parity-legacy-import-profiles.md) · [Golden reports](../../tests/fixtures/legacy-samples/reports) · [Report contract](parity-legacy-import-report.md) |
| Save 15 changed-content analysis | File uploads and server slots can enter the same analyse and confirm flow. A revised pack can rebind by contribution ID, and an absent pack with zero references can be dropped from the bindings. A missing referenced ID or failed dry-run admission blocks confirmation. The report lists each unresolved ID and its saved path. Save 15 object omission is assigned to POST-SAVES. [D4](parity-legacy-import-conversion.md#current-format-saves-with-changed-content-d4) · [Rebind tests](../../tests/FreeTrain.Online.Tests/SaveRebindTests.cs) |
| Explained missing media | The browser draws a pickable red X for each occupied voxel when picture loading fails. A failed sound plays silently, and other sounds can still play. Installed plugins identifies the affected content set, plugin, contribution, file and reason in EN/JA. The placeholder test compares exact save bytes and verifies that reload clears the diagnostic when the picture is available. [Browser test](../../web/tests/browser/content-diagnostics.spec.ts) · [Player and operator guidance](../developer/save-content-compatibility.md#diagnose-an-import-or-restore) |
| Continuation and recovery | The stable binary and SOAP worlds advance three identical game days, with the SOAP world reopened daily. The real stadium save continues through a game and its audience return. The 1500×1090×45 imported city advances, writes a checkpoint, recovers the checkpoint byte for byte after a server kill, and restores the earlier downloaded backup byte for byte. The current-format checks cover city growth, parked cars with colour, and train colour-test configuration. [Continuation tests](../../tests/FreeTrain.Online.Tests/LegacyPortWorldTests.cs) · [Recovery test](../../web/tests/browser/legacy-import.spec.ts) · [Transfer limits and restore procedure](../developer/deployment.md#transfer-and-storage-limits) |
| Diagnosis before replacement | The import flow is Owner-only. Analysis calculates the report without touching the world's epoch or save data. The ExAV preview shows counts by family before confirmation and offers the full report after import. Cancellation and rejected confirmations preserve the world. The recovery test checks corrupt ExAV, truncated Save 15 and retired Save 14 while the imported city is live. Unsupported historical wrappers and profiles have explicit diagnostics. [HTTP tests](../../tests/FreeTrain.Online.Tests/WorldCreationHttpTests.cs) · [Browser tests](../../web/tests/browser/legacy-import.spec.ts) |
| Save policy | Save 15 is the current write and load format. Saves 1–14 remain covered by rejection fixtures. D5 assigns retained formats and migration to POST-SAVES. D6 assigns original FreeTrain and BZ inputs to STRETCH-OG-SAVES. FreeTrain Ex and ALPHA3 `.ftgd3` are outside the importer. [Runtime policy](parity-runtime-policy.md) · [Historical rejection tests](../../tests/FreeTrain.Online.Tests/SaveRejectionTests.cs) |

## P9 and P8 handoffs received

- **P9-HELP-05 and MAN-A21/E13/M01/O10.** P10 reviewed all eight chapter pairs and closed the bundled import, compatibility and recovery workflows. Recent server saves are the browser equivalent of the desktop MRU. File drop imports supported legacy files, and native window placement belongs to the browser. The port keeps BGM per browser and reports the discarded ExAV selection. [Manual review](parity-manual-site.md#p10-14-chapter-review) · [Report contents](parity-legacy-import-report.md)
- **P8 economy state.** The conversion covers the reviewed economy roots and clock callbacks, recomputes bank totals, and reports the continuation limits that follow from omitted or unavailable source state. The P10-08 real stadium pair verifies the played and scheduled game state and the live callback handoff. [P8 economy handoff](parity-p8-economy-handoff.md#p10-desktop-economy-import) · [Conversion and source evidence](parity-legacy-import-conversion.md)
- **DEV-A08.** P10 delivered operator and authoring guidance for stable IDs, pack errors, attribution and compatibility limits. [Save compatibility and plugin IDs](../developer/save-content-compatibility.md)

## P11 handoffs

| Owner | Acceptance remaining |
| --- | --- |
| P11 integrated play and recovery | Use the P10 samples and checkpoint/backup witnesses during release acceptance. Exercise a long-running mixed city and larger legal world workloads through create, save, reopen, reconnect, checkpoint and restore. Reuse the P10-08 import measurements and P10-12 transfer ceilings in P11-PERF. The P10 record covers one max-extent historical city, with omissions recorded in its report. [Import measurements](parity-legacy-import-conversion.md#measured-budgets-local-mac-release-build-17-december-2026) · [Transfer and storage limits](../developer/deployment.md#transfer-and-storage-limits) |
| P11 release and documentation | Close MAN-A22 and the release-level part of DEV-A08 by checking the shipped EN/JA manual and operator instructions against release builds. Verify base-only and optional startup, source/prepared pack behavior, required identities, explicit notice and artifact separation, and no non-free assets in the default artifacts on both release architectures. The P10 gameplay/import profile is bundled and the legacy index carries metadata for unavailable contributions. [Manual review](parity-manual-site.md#p10-14-chapter-review) · [Optional startup and packaging](parity-plugin-startup.md) · [Identity index](parity-legacy-import-resolution.md#identity-index-d2) |

P2-03 and the EXTRA work retain the real optional-suite implementation and
preflight failures. UX3 owns real devices and other browser engines.
STRETCH-STABLE-SAVES owns additional real stable fixtures and native screenshots
for the outstanding families.
STRETCH-OG-SAVES retains original FreeTrain and BZ input. POST-SAVES owns retained
formats, migrations and the current-format omission cascade.

## Verification on 17 December 2026

- The Release solution build passed with zero warnings. All 379 focused .NET tests passed, including the locally supplied 0.4 and 0.6.2 files.
- All 721 Deno tests and two render-memory tests passed. The Svelte check reported zero errors and warnings. The game and stand-alone manual production builds passed.
- All 64 Python legacy tests passed. The import review, profile and fixture generators also passed against the pinned ExAV archive.
- All 28 distinct selected Chromium cases passed across the initial run and focused reruns. The isolated crash/restore rerun verified both exact byte comparisons, and the D4 rerun verified analysis and confirmed replacement. The map and manual regression rerun passed all three cases.

Local logs are under `tmp/p10-15/`. The Chromium summaries are in `browser/`,
`browser-recovery/`, `browser-d4/` and `browser-regressions/`. The full .NET and
Python reruns were still in progress at wrap-up. The exit decision uses the
completed checks above.

The attribution test checks the original author in Credits. The browser checks the
homepage in About. The BGM evidence points to Music & sound and License and refreshes
the input pins after the ambient-loop change. The P8 economic predictions behind the
updated dependency pin were verified against the same source model. The map tests
check clock shortcut guidance in the manual suite and compare replacement framing
with the initial camera and zoom captured from the browser. The crash/restore and D4
browser cases wait for the save panel to enable the upload field before selecting a file.
