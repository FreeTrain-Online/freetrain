# P10-01 legacy-import source contract — 16 December 2026

**Complete at source-specification scope.** The reviewed authority is stable ExAV
2.1.1.12/V2, Git `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, `trunk/`. This slice
changes no production code, Save 15, protocol, content identity, limits or shipped
EN/JA text. P10-02 onward owns the reader, mapping, import flow and browser work.

The [source contract](parity/legacy-import-contract.json) pins 29 source excerpts
(original Git blob hash, excerpt hash and anchor text), the owner direction, D1–D7,
ten source findings, 14 measured families and eight cascade rules. The
[sample measurement](parity/legacy-import-samples.json) reproduces the P10 plan's
sample evidence from the two owner samples. Samples are decoded with the inert
`parity_nrbf` reader: no CLR type, binder or callback runs.

## ExAV load path

| Step | Source | Behaviour the importer must account for |
| --- | --- | --- |
| Open | `MainWindow.loadGame()` 1263–1281 | Asks to save the current game first. Adds the file to the MRU list after loading, **even when the load failed**. |
| Formatter | `MainWindow.getFormatter` 1283–1291 | Exactly `.ftgd` (case-sensitive) selects `BinaryFormatter`; every other name selects `SoapFormatter`. |
| Wrapper | `MainWindow.loadGame(IFormatter, Stream)` 1294–1314 | Reads two header bytes. `BZ` is recognised, but `BZip2InputStream` is commented out (`YZ_20081119_DELETED`). The world is replaced only after both graphs load; any exception shows "ロードエラー" and keeps the current world. |
| Writer | `MainWindow.saveGame` 1248–1259 | Writes `UC` and two graphs; BZ/GZip output is commented out. `File.OpenWrite` does not truncate. |
| Graphs | `World.load` / `World.save` 645–663 | Graph 1 is `BGMContribution[1]` (the current BGM, may be null); graph 2 is the `World`. |
| Types | `PluginSerializationBinder.BindToType` 12–33 | Ignores the assembly name and version. Tries the core, then every assembly that owns a public contribution; returns null when not found. |
| IDs | `PluginManager.getContribution` 484–489 | Exact map lookup. No aliases or generated-ID normalization. |

### Custom writers, reference helpers, callbacks and repairs

The script proves each count against the whole pinned tree, ignoring commented-out
code. A new live hook anywhere in the source fails the check.

- **Nine `GetObjectData` writers** (all by reference): `Contribution` (ID string),
  `Picture` (ID), `Direction` (index 0–7), `RailPattern` (numeric ID),
  `SimpleTrainControllerImpl` and `DelegationTrainControllerImpl` (singletons),
  `ThinPlatform+PlainPlatform` (singleton), `PersistentPopulation` (its resolver),
  `BGMManager+TempBGMContribution` (a local file name).
- **Three further `IObjectReference` helpers** without writers: `CarState+Unplaced`,
  `NullSprite`, `StructureContribution+PopulationReferenceImpl`.
- **Seven `IDeserializationCallback`s**: `World`, `Station`, `Train`, `RRCrossing`,
  `FatPlatform+FatPlatformVoxel`, `PThreeDimStructure+VoxelImpl`, `SubsidiaryMarket`.
- **Two `[OnDeserialized]` repairs** in `TransactionHistory`: the recorder's
  `_dayAgoTotal` (32) and `_monthAgoTotal` (13) arrays, and five summary views.

## Owner direction and decisions

**OWNER-IMPORT-FALLBACK-2026-12-16 is a port addition.**
`Contribution+ReferenceImpl.GetRealObject` throws `SerializationException` on the
first unknown ID, so ExAV aborts the whole load and names only that one ID. The port
analyses first, lists every unmatched plugin, and after the Owner confirms it imports
the terrain and every object that resolves. The original file is never modified.

| ID | Decision | Owner steps |
| --- | --- | --- |
| D1 | Omit every unmatched object. The only stand-in is the departure bell: an unknown bell becomes the bundled default bell {9B087AEA-6E9C-48cd-A1F3-1B774500752E}, reported as substituted. Track is always kept; an omitted signal or pole leaves plain track. | P10-05, P10-06 |
| D2 | Ship a metadata-only identity index (bundled, V2 non-free, PluginsExtra, V1) that maps IDs, including generated forms, to plugin, title, author and suite. | P10-05 |
| D3 | The report is not persisted. It is shown in a popup with a read-only, copyable textarea. | P10-07, P10-09 |
| D4 | Current-format saves with missing packs or contributions use the same analyse → confirm → partial-load path. Retired formats stay rejected. | P10-08, P10-09 |
| D5 | No retained save format or migrations until after the porting project (POST-SAVES). | P10-11 |
| D6 | In scope: ExAV 0.4, 0.6.x and stable 2.1.1.12, as `.ftgd` or `.ftgt` in the `UC` wrapper. `.ftgd3` and FreeTrain Ex saves are rejected precisely. Original FreeTrain moves to STRETCH-OG-SAVES. **Amended the same day after IMPORT-F04:** BZ-wrapped files move to STRETCH-OG-SAVES too, and P10 rejects a `BZ` header with a message naming it. | P10-02, P10-03 |
| D7 | Real stable samples are STRETCH-STABLE-SAVES. Stable and SOAP profiles use labelled synthetic fixtures built with Mono 6.14. **Amended the same day after the owner's real 2.1.1.12 samples:** the Mono fixtures are dropped; the real `.ftgt` covers SOAP, and a byte-exact round-trip NRBF writer makes stable `.ftgd` fixtures for the families the samples lack. **Sequenced the same day after P10-02a delivered the writer:** the port-world exporter moves to P10-07a, after the importer its gate needs. | P10-02a, P10-07a, P10-13 |

## Source findings

| ID | Finding | Consequence for P10 |
| --- | --- | --- |
| IMPORT-F01 | ExAV aborts on the first unknown contribution. | The fallback addition above; resolution visits every reference before reporting (P10-05). |
| IMPORT-F02 | The binder never checks assembly names or versions. | Profiles are identified by layout signatures plus the `FreeTrain.Core` version, never by plugin assembly versions (P10-03). |
| IMPORT-F03 | `.FTGD` or any other extension is parsed as SOAP and fails. | The port picks binary or SOAP from the content; the extension only labels the profile. Obvious-bug adaptation with a code comment (P10-03). |
| IMPORT-F04 | No ExAV tree in the archive (trunk, Release1.0, Beta2.0.2.11, Beta2.2.0.1, ALPHA3) writes or reads BZ. The samples' core builds 0.4.3255 (29 November 2008) and 0.6.3326 (8 February 2009) postdate the removal. Only the older FreeTrain Ex-era tree still reads BZ. | Owner decision (D6 amendment): BZ decompression moves to STRETCH-OG-SAVES. P10 decompresses nothing and rejects a `BZ` header with a precise message naming that goal (P10-02). |
| IMPORT-F05 | Saving over a longer file leaves its old tail; ExAV stops after two graphs and ignores it. | The production reader accepts and reports trailing bytes, as ExAV does. The P0 review reader still rejects them with `trailingBytes` (P10-02). |
| IMPORT-F06 | Graph 1 is the current BGM, possibly a local file path. | Read and dropped; the path is never opened (P10-04). |
| IMPORT-F07 | ExAV keeps the current world on failure but still adds the file to the MRU list. | Atomic replacement after confirmation; the MRU behaviour is a P10-09 disposition, not a requirement (P10-08). |
| IMPORT-F08 | Unknown pictures throw `GraphicsException`; an unknown structure contribution fails inside the population helper with `NullReferenceException`; an unknown rail pattern returns null. | Map these by value. Population follows its structure. An unknown rail pattern ID is a structural error with its byte offset, never a null pattern (P10-04). |
| IMPORT-F09 | The callbacks only rebuild runtime state that is not serialized. | The importer runs none; the modern model derives that state (P10-04). |
| IMPORT-F10 | The repairs default accounting state that older saves lack. | The 0.4 and 0.6 adapters supply the same defaults (P10-03). |

## Per-family omission table

Base-only means the shipped `bundled-v2` catalog, no optional pack. The 0.6.2 sample
imports base-only with **zero omissions**: terrain (61,501 mountain voxels) and three
unplaced trains with 15 cars, all bundled.

| Family | Identity | Rule | 0.4 sample, base-only |
| --- | --- | --- | --- |
| Terrain | CLR type | Always imported with the ground array and water level. | 1,470 mountain voxels, 1 terrace: all kept |
| Track | CLR type and pattern ID | Always kept (D1). | 2,426 single, 90 junction, 52 slope, 40 bridge, 5 tunnel, 28 steel-supported, 12 garage, 101 piers: all kept |
| Platforms | CLR type | Always kept, also when the station is omitted. | 48 thin, 1 fat: all kept |
| Departure bells | Contribution | Unknown → default bell, reported as substituted (D1). | 49 of 49 resolve |
| Stations | Contribution (two inherited slots) | Omitted; platforms stay, listeners lose the station. | 3 kept (qra, c915, teha), 22 omitted |
| Signals | Contribution | Signal omitted, plain track stays. | 3 kept, 8 omitted (`signal2`) |
| Electric poles | Contribution | Pole omitted, track stays. | 44 omitted |
| Trains | Train and every car | Any unknown type omits the whole train from groups, controllers, TAT rules and the clock queue. | 31 trains and 290 cars omitted |
| Roads | Contribution | Omitted; bare ground, ownership preserved. | 88 omitted |
| Static land | Contribution | Omitted; bare ground, ownership and fence preserved. | 92 kept (farmland), 340 omitted (178 containers, 162 water and asphalt) |
| Creeks | Contribution | Omitted; bare ground, ownership preserved. | 36 kept |
| Rail-side structures | Contribution | Omitted with their voxels. | 2 kept, 215 omitted (2 of them the unknown ID) |
| Commercial structures | Contribution (two inherited slots) | Omitted with population, subsidiary, construction and timers. | 23 omitted (generated `GenericStructure` IDs) |
| Construction sites | Contribution held by the site's completion target (six ExAV holder types) | A site whose target is unresolved is omitted with its voxels and timers; bare ground. | none (added 16 December for the 2.1.1.12 buildings sample: 2 omitted) |
| Accounting genre history | `World.otherObjects` key | An unknown genre key is omitted with its history; string keys follow the P8 economy handoff. | 1 kept |

Cascades and other rules, recorded in the contract: station listeners, structure
dependants, fleet dependants, land ownership, dropped state (`currentBGM`,
`GlobalViewOptions`, P9 defaults), unknown placed CLR types (omitted), unknown
root-level CLR types (still blocking, with the byte offset) and revalidation of kept
objects against modern rules.

The 0.4 sample references 150 contribution IDs: 11 bundled, 135 exact optional V2,
3 generated optional V2 (`{HEUER-…-STRUCTURE-…}-0:1`) and 1 unknown
(`{556E9EC4-5751-43DA-8F08-A1484E233811}`). The measurement checks every
classification against the independent P0-08 save bindings in
[the optional review](parity/exav-optional-review.json). It also requires every
contribution reference in a sample to belong to a family, so an unlisted holder type
fails the check.

The family rows above cover what the samples contain. Stable-only holders are added by
P10-04 (below), and by P10-07a when its synthetic fixtures exercise them; the coverage check
enforces that. P10-07a ([synthetic fixtures](web-parity-legacy-import-fixtures.md)) exercises every
stable-only family except bank loans and deposits. It adds no holder type.

**Construction sites (added 16 December 2026).** The owner's 2.1.1.12 buildings sample
(`tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd`, with its SOAP twin
`exav-2.1.1.12-buildings.ftgt`) holds two sites placed with
ContribEx's `MultiSelectorController`. In ExAV, `ConstructionSite.completionHandler` is an
`EventHandler` delegate whose target holds the structure to build as a contribution
reference. The pinned tree has six `ConstructionSite` creators, so the family claims all six
target types: the `CompletionHandler` of `FixedSizeStructurePlacementController`,
`FixedSizeStructController`, `VarHeightBuildingController` and `MultiSelectorController`, and
the city's `CommercialStructurePlan` and `VarHeightBuildingPlan`. A missing target plugin
aborts the ExAV load like any other. Under D1, the port omits the site with its voxels and
timers (cascade `construction-site-dependants`). Base-only, this sample keeps everything
from the basic 2.1.1.12 world and omits 5 commercial structures and 2 construction sites.
All 7 references resolve to optional V2 plugins through generated `-0:0` IDs, which
confirms the stable generated-ID form.

## P10-04 amendment: stable-only holders (17 December 2026)

The [P10-04 typed mapping](web-parity-legacy-import-model.md) reads every contribution slot of
the pinned tree, so it added the holders no sample contains. They are added as
**source-derived** families, each naming its pinned source files (`evidence`, `sourcePaths`,
`addedBy`):

- `var-height-buildings`, `half-voxel-structures` and `stadiums`;
- `plugin-land` (forest, rice field, vinyl house);
- `parked-cars` and `road-accessories`;
- `fences`, with the new identity `contribution-array`: every element of a `Fence[]`;
- `land-plans`, `account-genre-instruments` and `manual-train-controllers`;
- the kept CLR-type family `land-property`.

`track` gains the other pier classes, `PassagewayRail` and `RRCrossing`, and a `fence-slots`
cascade is added. That makes 26 families and ten cascades. The four samples measure as before,
with zero rows for the new families. The ExAV resolution and D1 rule of each are in the
[model document](web-parity-legacy-import-model.md#contribution-references-and-the-contract-amendment).

## D6 amendment: BZ moves to STRETCH-OG-SAVES

IMPORT-F04 shows that no in-scope ExAV build writes or reads BZ; only earlier FreeTrain
and Ex-era code did. On 16 December 2026 the owner moved BZ decompression to
STRETCH-OG-SAVES, which already covers original FreeTrain saves. Until that goal is
done, P10 rejects a `BZ` header with a precise message naming it, and decompresses
nothing.

## D7 amendment: real stable samples replace the Mono fixtures

On 16 December 2026 the owner ran ExAV 2.1.1.12 on Windows XP and saved one basic world
as both `test1.ftgd` and `test2.ftgt`, committed as
`tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd` and `.ftgt` (terrain, track, two stations with
platforms, the starter trains, economy, stock market and bank). The P10-02 reader decodes
the `.ftgt` to the same graph as the `.ftgd`, except for the world name. The owner then
dropped the Mono shadow-type fixtures: real .NET Framework 2.0 output replaces Mono's
stand-in formatters as SOAP evidence. P10-02a keeps two tiers. A test-only NRBF writer
must first reproduce every real binary sample (0.4, 0.6.2, 2.1.1.12) byte for byte. A
port-world exporter then writes stable `.ftgd` fixtures through it for the families the
real samples lack, with layouts copied from those samples. No synthetic `.ftgt` is made.
STRETCH-STABLE-SAVES stays open for the missing families. P10-02a delivered the writer
([round-trip NRBF writer](web-parity-legacy-import-writer.md)); the owner then moved the
exporter to P10-07a, after the importer. The Mono-written P10-02 reader
fixtures in `tests/fixtures/legacy-reader/` stay as they are.

## Verification and reproduction

```sh
python3 scripts/review-legacy-import.py --check
python3 scripts/review-legacy-import.py --source-root ../freetrain-exav-archive --check
python3 -m unittest scripts/tests/test_legacy_import_review.py -v
```

Without `--check`, the script refreshes the computed pin hashes (with
`--source-root`), the contract digest and the measurement of every sample it finds.
Samples are looked up at `tmp/000-001-sample-save/データ０１.ftgd`,
`tmp/チョココロネB400x600x16.ftgd`, `tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd` and
`exav-2.1.1.12-buildings.ftgd` (the owner's ExAV 2.1.1.12 saves, added and committed
16 December 2026) and `exav-2.1.1.12-stadium.ftgd` (17 December), identified by SHA-256,
and skipped when absent. The two `tmp/` samples are third-party cities and stay untracked. The
2.1.1.12 SOAP save of the same world, `exav-2.1.1.12.ftgt` beside it, has no Python reader. The P10-02 C# reader checks it against
`test1.ftgd`.
Contribution IDs are classified against `src/FreeTrain.Online.Content/bundled-v2.json`
and the committed metadata-only review of `freetrain-online-plugins-nonfree`
(`c8ec62e4…`), so no plugin checkout is needed. Bundled catalog changes do not break
the check unless a sample ID's classification changes.
