# P10-07 import report — 17 December 2026

**Delivered at report scope.** `FreeTrain.Online.Persistence.Legacy.LegacyImportReport` lists what an
ExAV import cannot take (OWNER-IMPORT-D3). Its inputs are the [P10-04 model](web-parity-legacy-import-model.md),
the [P10-05 resolution](web-parity-legacy-import-resolution.md) and the
[P10-06 plan](web-parity-legacy-import-cascade.md). The report covers:

- every plugin the import could not take, grouped by plugin as the D2 identity index names it;
- the objects removed with those plugins;
- adjustments and dropped state;
- the defaults the import applies and the continuation limits;
- the source file.

The report is not persisted (D3). Its plain text is for the read-only dialog that P10-09 adds. The JSON form
exists only for the CLI and tests. Nothing calls the report yet. Protocol 19, Save 15, content identity and
the shipped EN/JA UI text are unchanged.

```csharp
LegacyImportAnalysis a = LegacyImportAnalysis.Run(bytes, fileName, catalog, definitions, installed);   // P10-03 to P10-07
a.Report.ToText(japanese)    // plain text for the dialog (D3)
a.Report.Partial             // anything content-related lost or changed (for the confirmation)
a.Report.Kept / Removed      // counts for the confirmation (P10-09)
a.Report.Valid               // the validator found nothing; P10-08 refuses to confirm otherwise
a.Report.CanonicalBytes()    // JSON: CLI and tests only, deterministic
```

`LegacyImportAnalysis.Run` reads, maps, resolves, cascades and reports in one call. It replaces nothing:
P10-08's analyse step calls it. `catalog` is the bundled set plus the enabled packs. `installed` is
optional: it holds packs that are installed on the server but not enabled for the world.
`LegacyImportReport.Create` builds the report from the parts.

The [report record](parity/legacy-import-report.json) holds the following:

- the outcomes and the grouping rules;
- the family names (EN/JA);
- the continuation limits;
- the findings and handoffs;
- the sample measurement, with the text hashes and the JSON digest.

`LegacyImportReportTests` checks the record against the code. The buildings sample's report is committed as golden text,
in English and Japanese:
[`exav-2.1.1.12-buildings.en.txt`](../tests/fixtures/legacy-samples/reports/exav-2.1.1.12-buildings.en.txt) and
[`.ja.txt`](../tests/fixtures/legacy-samples/reports/exav-2.1.1.12-buildings.ja.txt).

**ExAV comparison.** ExAV writes no report. `Contribution+ReferenceImpl.GetRealObject` (`Contribution.cs`
131–140, pinned `883cf7d`) throws on the first missing contribution and names only that one (IMPORT-F01).
The complete report is the OWNER-IMPORT-FALLBACK port addition. D3 fixes its form.

## Contents

| Section | Source |
| --- | --- |
| File, SHA-256, size, format, world | `LegacyReportSource.From(bytes, fileName, LegacyWorld)` and the model. The format is the profile, the FreeTrain.Core version and the encoding. Trailing bytes (IMPORT-F05) and a file name that would make ExAV pick the other formatter (IMPORT-F03) are stated. |
| Summary | Plugin IDs: imported, omitted, incompatible, substituted. References: total, found, and kept in the world (CASCADE-F06: 0.4 has 191 found, 179 kept). Kept and removed counts by kind, and what was removed with them. Kept track that ends at ExAV's map edge but short of the actual one (`OldEdge`), with the advice to extend it: trains leave only at the [actual map edge](web-parity-fleet-movement.md#map-edge). |
| Plugins not imported | One group per plugin, with one entry per outcome and family (below) |
| Other removals | Removals that no plugin caused: detached objects (MODEL-F05/F08), sites that cannot complete, and P10-04 omissions with their unknown type names |
| Adjusted | `LegacyImportPlan.Adjustments` by kind: plain track, owned bare ground, fence hosts, default controllers, cleared hosts, … |
| Not imported | The current BGM, named through the index (a per-browser choice); a temporary BGM file, never opened; the view options; event subscriptions that the game rebuilds |
| Defaults | City growth enabled; train colour test off (the P9 state ExAV does not save) |
| Continuation limits | SAVE-004-QUEUE … PURCHASE, written for players (the model keeps the developer text) |
| Unreviewed handlers, validator findings | Only when present. No sample has either. |

### Plugins and entries

The **plugin** is the first identity-index match, in suite order: bundled, V2, V1, PluginsExtra,
then the [historical suites](web-parity-legacy-import-resolution.md#historical-suites). A
generated ID is named by its parent's plugin. The other suites that hold the ID are listed as "Also in".
An ID that is in no suite forms its own group, named "unknown plugin {id}" or 「不明なプラグイン {id}」
Since RESOLVE-F07 no sample has one; the 0.4 city's pier resolves by alias (RESOLVE-F05), so it is not listed.
Groups are ordered by suite, then directory, with unknown IDs last.

Each **entry** is one outcome of one family:

| Outcome | Source |
| --- | --- |
| Omitted (not installed) | P10-05 tier `Omitted`, per reference. Also a bell that the cascade cleared because no default bell is bound. |
| Incompatible definition | `LegacyImportPlan.Incompatible`, with the reason and the installed set. A bell that was substituted is not counted here (REPORT-F02). |
| Substituted | `LegacyImportPlan.Substitutions`: departure bells only (D1), with the default bell's name |

An entry lists:

- its IDs, each with its instance count (shown as ×N when N > 1);
- **instances**: the distinct holders. A station with two slots counts once, a car type counts cars and a
  train type counts trains;
- up to three sample **locations**, in source ID order. A train uses its first placed car.
- for an omitted ID that the `installed` catalog provides, a note that the optional set is "installed but
  not enabled for this world".

Families use the game's EN/JA terms from `web/src/locales/glossary.json` and `app.json`: 駅, 信号, 架線柱,
建物, 柵, ダイヤグラム, and so on.

## Findings

| ID | Finding | Consequence |
| --- | --- | --- |
| REPORT-F01 | Entries count the holders in the save, including those P10-06 dropped as detached (the 0.4 city: 22 omitted stations = 20 removed + 2 detached) | The text says that the counts include objects that are also listed under "Other removals" |
| REPORT-F02 | An installed bell that the port does not bind is both an incompatibility and a substitution | It is reported once, as Substituted, with its reason |
| REPORT-F03 | The port has no "installed but disabled" pack state yet. Every `--plugin-dir` pack is loaded, and optional catalogs are "prepared; not selected by a world profile" (P2-03). | The report takes that set as an input. P10-08 decides which packs count as enabled and which as installed. |
| REPORT-F04 | Locations are the save's ExAV (x, y, z) voxel locations (P10-04) | P10-08 states the mapping when it converts the world |
| REPORT-F05 | Population IDs equal a structure reference in every sample (RESOLVE-F06) | An unresolved population is reported only when no omitted reference holds its ID, under "population" |

## Samples

Base-only, with the shipped bundled catalog and the bundled profile:

| | 2.1.1.12 | 2.1.1.12 buildings | 0.4 city | 0.6.2 terrain |
| --- | --- | --- | --- | --- |
| Plugin IDs: imported / omitted | 10 / 0 | 11 / 7 | 12 / 138 | 7 / 0 |
| Plugins listed | 0 | 5 (V2) | 35 (V2) | 0 |
| Entries by family (instances) | — | buildings 5, construction sites 2 | trains and cars 321, land 340, railway accessories 213, roads 88, electric poles 44, buildings 23, stations 22, signals 8 | — |
| Other removals | — | — | detached: 2 stations, 12 platforms, 10 structures, 1 site, 1 event | — |
| Text lines (EN) | 29 | 75 | 326 | 29 |

The stable and 0.6.2 samples report "Every object of the save is imported". The binary and SOAP twins
give the same plugins, totals and removals. The 0.4 report is pinned by its text hashes and its digest in
the record. It is the golden report that P10-13 needs. The sample is third-party and untracked, so its
text is not committed.

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release --filter "FullyQualifiedName~LegacyImportReportTests"
FREETRAIN_LEGACY_REPORT_OUTPUT=/some/dir dotnet test … --filter "FullyQualifiedName~LegacyImportReportTests.SamplesMatchTheRecord"
```

The second command writes every sample's EN/JA text to the directory, for review and to refresh the golden
files. `LegacyImportReportTests` has 9 cases:

- the vocabulary against the contract and the record: every family it can omit, every object kind, adjustment,
  other reason and continuation limit has EN/JA text;
- the four samples against the record (the 0.4 and 0.6.2 samples are skipped when absent);
- the whole imports report nothing missing;
- the buildings sample against the golden text, the index names and its SOAP twin;
- the 0.4 city: the aliased pier is not listed, every omitted ID, instances equal to distinct holders, and resolved
  versus kept references;
- crafted cases on the stable sample:
  - an unknown bell and an unbound bell (substituted);
  - a station footprint misfit (incompatible, with its set, reason and location);
- the installed but disabled set (the V2 identity set as a hypothetical pack);
- the source, dropped state, defaults and limits, including the misnamed-file note;
- determinism of the JSON and of both texts.

No browser spec applies (no UI change).

## Left for later steps

- **P10-08:**
  - call `LegacyImportAnalysis.Run` in the owner-only analyse step, and refuse confirmation when the report is not `Valid`;
  - choose the enabled and the installed packs (REPORT-F03);
  - the CLI `--import-legacy IN --report OUT.json` writes `CanonicalBytes()`;
  - give D4 current-format saves with missing packs the same report shape.
- **P10-09:** the confirmation, with the `Kept`/`Removed` counts and Import/Cancel, and the popup with
  `ToText` in a read-only, select-all textarea.
- **P10-13:** the 0.4 golden report (record hashes) and the owner's review of the 2.1.1.12 reports.
- **P10-14:** the manual: how to read the report.
