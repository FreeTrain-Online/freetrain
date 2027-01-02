# Legacy port-world conversion and the server import flow (P10-08)

`LegacyPortWorldBuilder.Build` accepts a valid P10-06 import plan, the enabled contribution catalog, a trusted railway profile and the source SHA-256. It constructs terrain, rail, station, city, fleet, economy and clock state, writes Save 15, and reopens it through `SaveCodec.ReadWorld`. The admitted session and exact bytes are returned. The server passes `admit: false`, because its final `LoadSave` is the same admission; this avoids a second decode. The same inputs produce identical bytes.

The server accepts a legacy file in two owner-only requests. `POST /api/saves/legacy/analyse?expectedWorldEpoch=N&fileName=...` returns the report, English text and source digest without replacing the world. `POST /api/saves/legacy/confirm?expectedWorldEpoch=N&digest=...&fileName=...` repeats the file bytes, checks the digest and epoch before any work, converts the world, then calls the existing atomic `NetworkSession.LoadSave` path. Both requests are limited to 64 MiB.

## Progress and cancellation

With `&progress=1`, both requests (and the D4 requests below) answer with NDJSON. A `{"progress":{"phase","step","steps","fraction"}}` line is sent as each phase starts. The final line is either `{"result":…}` or `{"error":{"code",…}}`. Checks that need no work (authority, epoch, size, digest) still answer with an HTTP status before the stream starts. Without the flag the response is the plain JSON result, as before.

| Request | Phases |
| --- | --- |
| Legacy analyse | read, map, resolve, cascade, report |
| Legacy confirm | the analysis phases, then terrain, railway, stations, city, fleet, economy, encode, load, apply |
| D4 analyse | scan, verify |
| D4 confirm | scan, load, apply |

`fraction` comes from fixed phase weights: the wall times of the offline 0.4 import (`ImportProgress.Weights`). It is the share of the request's work done before the phase starts. The browser sends the file with `XMLHttpRequest`, shows upload progress, then the server phases.

Closing the request cancels the work (`RequestAborted`). The analysis checks cancellation between phases, the conversion between families, and `NetworkSession.LoadSave` before and after its decode. Once the load reports `apply`, the replacement is in the host's hands and completes; the browser disables Cancel at that point. Until then the current world is unchanged.

## Current-format saves with changed content (D4)

The owner chose the D4 scope on 17 December 2026: **rebind and verify**. Since the server's world profile is bundled-only, D4 in practice means a Save 15 file written before a bundled catalog revision changed its hash. Every such revision currently makes older saves and checkpoints `incompatibleSave`. ExAV matches contributions by ID only (`Contribution+ReferenceImpl.GetRealObject`), so a revised plugin that keeps its IDs still loads there.

`SaveRebind.Analyse` makes one `Utf8JsonReader` pass and builds no tree:

- Format 15 and a known ruleset (mixed, or terrain-only) are required. Anything else, or a save whose packs already match, stays a plain `incompatibleSave`.
- Each saved pack is classed as the same, revised (same ID, other version or catalog hash) or absent.
- Every contribution reference (`packId`, `contributionId`, `recipeId`) into a revised pack is checked by ID against the installed catalog. Port-defined IDs (`system:`, `geometry:`) need no catalog entry. A reference into an absent pack is missing.
- A building reference whose ID was replaced counts as found when its converted child is installed (`StructureContributionAliases.InstalledChild`). The rebound document keeps the saved ID. Every load, including one whose packs already match, then binds the child in the structure, its producer, a pending plan and the spatial entity, and its station listener takes the installed population.
- With nothing missing, `requiredPacks` is replaced by the installed set, and every pack-pinned train binding takes the installed version and catalog hash. Nothing else changes: rebinding a document whose hash was the only change gives back the current bytes exactly.
- The analysis then runs the load admission as a dry run (`ValidateSave`). A refusal is reported and the save is not loadable.

With anything missing, the report lists every missing ID and where in the document it is, and Import is unavailable. Omitting objects from a current-format save needs a Save 15 omission cascade. That is deferred to POST-SAVES, together with format retention.

The requests are `POST /api/saves/partial/analyse` and `/confirm`. They take the same parameters as the legacy ones, and the source is either the request body or `&slot=ID`, a server slot or the checkpoint. The browser uses them when a `.json` upload's diagnosis is a content mismatch, and when loading a slot is refused as incompatible.

For offline inspection, run the server executable with `--import-legacy IN --report OUT.json [--save OUT] [--timings]`. The report is written in the P10-07 canonical JSON form; `--save` also writes the admitted Save 15 bytes; `--timings` prints each phase's wall time, the working set and the bytes allocated to stderr.

The synthetic port fixture has two half-voxel palette indices that its bundled render definition lacks. Conversion selects the first rendered colour and writes an `UnrepresentedState` note. Stadium game payloads now carry opponent identity, date, score, audience, return audience, list membership and pending callbacks into the port's stadium state. The saved population levels and stadium clock phase are carried too. The fixture covers an upcoming game, a played game before audience return and a played game partway through return. Two source opponents share the same strength and popularity; import distinguishes them by their saved names. Unknown names fall back to attributes with a conversion note. ExAV's future-list removal bug is resolved by the port's played state and callbacks, as described in `StadiumState`. The owner's real stadium save confirms the layouts (see below).

## Subsidiary prices and timers

FreeTrain and FreeTrain Ex 1.0, ExAV 0.4 and ExAV 0.6 predate the change from ¥10,000 units to yen in ExAV 2.1.0.1. The old market price also accumulated at each repricing. Multiplying that total by 10,000 would carry the accumulation error into the new world. At conversion, each retained subsidiary gets the [current valuation](parity-economy-subsidiaries.md#econ-d010-assigned-price) from its resolved building price in yen and its saved land-value sample. ExAV 2.1.1.12 already uses yen and keeps its saved price until the next repricing.

The importer preserves the due minute and queue order of each retained `freetrain.world.subsidiaries.SubsidiaryCompany.clockHandler`. If no timer exists, it schedules one using the normal 14–28 day delay and saves the advanced random stream. The saved `SubsidiaryMarketbuy` set supplies the initial listings. Each listing expires at the property's next repricing unless bought first.

These conversions apply when importing a desktop save. Loading a previously converted online save preserves its saved prices and clock queue.

## Measured budgets (local Mac, Release build, 17 December 2026)

The 0.4 city is a 22 MiB input at the maximum map size (1500×1090×45), and the largest available sample.

| Measurement | Result |
| --- | --- |
| Offline CLI, analysis + conversion + admission | 6.2–6.3 s wall (two runs); 650 MiB peak memory footprint (`/usr/bin/time -l`); identical 17.5 MiB Save 15 bytes |
| Offline phases | read 0.27 s, map 0.08, resolve 0.04, cascade 0.04, report 0.08, terrain 1.24, railway 0.02, stations 0.01, city 0.05, fleet 0.01, economy 1.17, encode 0.95, admit 1.98 |
| Server, streamed analyse | 0.6 s |
| Server, streamed confirm (warm) | 3.7 s from upload to `confirmed`: conversion 2.0 s, load 1.4 s |
| Server resident size, one import | 330 MiB idle to 870 MiB peak |
| D4 on the imported 0.4 world (17.5 MiB) | analyse 1.4 s (scan 0.1, admission dry run 1.2), confirm 1.5 s |
| Repeated loads | With `DOTNET_GCHeapHardLimit` = 1.5 GiB, 10 D4 loads and three more 0.4 imports all completed. Resident size rose and fell between 0.6 and 1.6 GiB, so this is GC retention, not a leak. Without a limit, the server GC keeps freed heap: plain uploads grow resident size by about 50 MiB each, as before P10-08. |

The recorded P10-08 budget is the 0.4 city in under 10 s and under 1 GiB of resident growth for one import. Repeated imports stay within a 1.5 GiB GC heap. Capacity limits for deployment remain with P10-12 and P11-PERF.

## Gates

- C#: six conversion fixtures pass admission and byte determinism.
- C#: the legacy HTTP tests cover analyse, wrong digest, confirm, replay and the streamed phases. The D4 HTTP test covers matching packs (refused), streamed analysis, wrong digest and confirmation.
- C#: four `SaveRebindTests` cover exact rebinding, an unknown contribution, absent packs, and other formats.
- C#: two `MultiPackContentTests` load buildings saved from retired original plugins, with the pack version unchanged and revised.
- C#: a cancelled final load keeps the world.
- Browser: four `legacy-import.spec.ts` tests and five persistence tests pass.

**Real stadium save (17 December).** The owner's ExAV 2.1.1.12 save with a built SoccerStadium is committed as
`tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd` (`1435123a…a983`, 505,844 bytes, `test5`) with its SOAP twin
`exav-2.1.1.12-stadium.ftgt` (`9f9e777a…f0da`, 3,619,785 bytes, `test6`). It is the buildings world grown further.
It adds the stadium "Muff" (team "Dark Murloc", capacity 40,000), four upcoming games and one played game (0–1,
28,020 spectators, timeout pending), plus more V2 buildings and four construction sites (水車小屋).
- **Layouts.** The real members of `StadiumStructure`, `SpecialStationListenerImpl`, `PopulationImpl`, `Game`,
  `OpponentTeam`, `Time` and `ULV` have the same names and order as the source-derived layouts. Two kinds of
  difference remain, and the importer reads neither:
  - first-instance runtime types (`ArrayList` for `IList`, the delegate holder for `ClockHandler`, `PopulationImpl`
    for `Population`);
  - the plugin build stamp, which is `FreeTrain.SoccerStadium 1.0.3942.32434`, one above the other plugins.
- **SearchPlan.** The sample also holds a stable `SearchPlan` and `CommercialStructurePlan`. `finalPrice` is Int64,
  as FIXTURE-F03 derived. The profile table now measures all of these, and the stadium classes, `SearchPlan` and
  `CommercialStructurePlan` leave the source-derived lists. The P10-07a exporter takes their real layouts, and the
  synthetic port fixture changes only in the SoccerStadium version string.
- **Migration.** `LegacyPortWorldTests` checks the import against values read from the raw graph:
  - names, levels and record;
  - population 10/10;
  - opponents by name;
  - every play and timeout callback, against the source clock entry;
  - the decay and new-year timers.
  It also checks that both encodings give equal economies. A live continuation plays game 1 at minute 150900,
  runs its 1 h and 3 h audience returns, and reopens to equal bytes. A golden report shows the base-only import:
  the bundled stadium is kept, and 8 V2 buildings (among them the 野球場 plugin) and 4 construction sites are omitted.
