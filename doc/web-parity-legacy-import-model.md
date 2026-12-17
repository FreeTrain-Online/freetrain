# P10-04 legacy world model and typed mapping — 17 December 2026

**Delivered at model scope.** `FreeTrain.Online.Persistence.Legacy.LegacyWorldMapper` reads a
world adapted by [P10-03](web-parity-legacy-import-profiles.md) into the typed
`LegacyWorldModel`. Every family of the ExAV world is typed, and every record keeps the source
object ID of the object it was read from.

Nothing is resolved, omitted by contribution, revalidated or converted yet. P10-05 resolves the
contribution references, P10-06 applies the omission cascade and builds the port world, and
P10-08 adds the server flow. Nothing calls the mapper yet. Protocol 19, Save 15, content
identity and the shipped EN/JA text are unchanged.

```csharp
LegacyWorld world = LegacyImport.Read(bytes, fileName);     // P10-03
LegacyWorldModel model = LegacyWorldMapper.Map(world);      // P10-04
model.Traffic          // track, roads and accessories per traffic voxel
model.Contributions    // every contribution reference: holder, slot, family, ID (for P10-05)
model.Clock            // queue entries with due time, insertion order and handler; repeated timers
model.Omissions        // unknown placed types (none in the samples)
model.Dropped          // current BGM, view options: read and dropped
```

The [model record](parity/legacy-import-model.json) holds the findings, the source-derived
types with their pinned source files, the reviewed clock handlers and the continuation
limits. `LegacyWorldMapperTests` checks the record and the
[contract](parity/legacy-import-contract.json) against the mapper.

## Families

| Family | Model | Read from |
| --- | --- | --- |
| World | `Name`, `Size`, `WaterLevel`, `GroundLevels` | `World` members. `groundLevels` is kept as written: (h, v)-indexed (MODEL-F02) |
| Voxel index | `Voxels`: ID, (x, y, z), kind, type, owner | `SparseVoxelArray.index`. Each position is converted with `World.toXYZ` and checked against the voxel's own `loc` |
| Terrain | `Mountains` (packed corner heights, tree price, ownership), `Terraces` | `MountainVoxel`, `TerraceVoxel` |
| Fences | `LegacyFences` on every voxel record: four slots and `showFence` | `AbstractVoxelImpl.fence` |
| Track | `Traffic[].Rail`: kind, CLR type, the rail pattern, and the kind's fields | Single, junction, slope (with its `SlopeEntity` cube), bridge, tunnel (heights, side), steel-supported, garage, signal (contribution, facing), passageway, platform lanes (platform, index; thin: outlook, roof, stair or passageway fields) |
| Derived voxels | `DerivedVoxels`: piers and slope filler/support voxels with their owner | The port rebuilds them from the owner |
| Roads and accessories | `Traffic[].Road` (contribution, both style copies, direction bits), `Traffic[].Accessory` | `RoadImpl`; electric pole, railroad crossing, parked car (`DummyCar`: index and colour), road accessory |
| Land | `Land` (static, creek, forest, rice field, vinyl house), `LandProperty` | Contribution, ownership, fences, listener; creek direction, forest patterns, vinyl-house index |
| Stations | `Stations`, `Platforms`, `Listeners` | Both station contribution slots (MODEL-F04), passenger counters, the three transport logs, listener sets and the four timer handles. Platforms: name, location, direction, length, bell, host, repeat handle, lanes, fat-platform voxels |
| Structures | `Structures`, `ConstructionSites`, `Subsidiaries` | Rail-side, commercial, variable-height, half-voxel (both halves) and stadium (its own state); construction sites with their completion target (the six ExAV creators) |
| Fleet | `Trains` (cars and car states), `TrainGroups`, `TrainControllers` | Train state, purchase time (null stays null), counters, controller reference and group. TAT controllers with junctions, rules and station handlers; manual controllers |
| Development | `Development` (cached land values, station search plans and their plans), `LandValue` | `DevelopmentAlgorithm`, `LandValue` (kept as written, (h + 1, v + 1)-indexed) |
| Economy | `Account` (debts), `Histories` (the two recorders per genre), `SubsidiaryMarkets`, `Bank` (loans, deposits, totals as written), `StockMarket`, `SpeedLimit` | `World.account` and the eight `otherObjects` roots. Stock market: companies with stock data and price logs, business types, trends, phases, the saved `System.Random` state and the two timer handles; the event tables are kept by ID |
| Clock | `Clock`: current time, next insertion ID, queue entries, repeated timers | `Clock`, `PriorityQueue`, `Clock+RepeatedTimer` |
| Contributions | `Contributions`: holder, holder type, slot, family, ID | Every contribution reference read, under its contract family |
| Dropped | `Dropped`: current BGM (ID or temporary file name), night sprite mode, voxel-change subscribers | Graph 1, `GlobalViewOptions`, `World.onVoxelChanged` |
| Port defaults | `Defaults`: growth enabled, no colour-test override | Not in ExAV saves. ExAV keeps the colour test in a static; parked cars keep their saved colour |

Lists are in source ID order, except `Voxels`, which is in index order, and the clock queue,
which is in due order.

## Voxels are stored isometrically (MODEL-F02)

ExAV indexes `World.voxels` and `World.groundLevels` by isometric (h, v), not by (x, y):
`World.this[x, y, z]` converts with `toHV`. `LandValue` uses (h + 1, v + 1). The mapper walks
the 8 × 8 blocks of `Voxel[⌈H/8⌉, ⌈V/8⌉, Z][8, 8]`. It converts each position with `toXYZ`
and rejects a voxel whose own `loc` differs (`voxelLocationMismatch`). Ground levels and land
values are kept as written. P10-06 converts them when it builds the port world.

## Contribution references and the contract amendment

The mapper records every contribution reference it reads, under the family the
[contract](web-parity-legacy-import-contract.md) assigns to that slot. In every sample, the
number read equals the number of `Contribution+ReferenceImpl` references in the graph. The
contract only listed the holders the samples contain. P10-04 adds the stable-only holders
of the pinned tree as **source-derived** families, each with its source files (MODEL-F07):

| Family | Holder (type.member) | D1 rule |
| --- | --- | --- |
| `var-height-buildings` | `VarHeightBuilding.type` | Omitted with voxels, population, subsidiary and timers |
| `half-voxel-structures` | `hv.ContributionReference.contrib` (fore and back) | Either half unresolved: the whole structure is omitted (no partial object) |
| `stadiums` | `StadiumStructure.type` | Omitted with voxels, fixtures, timer and special listener |
| `plugin-land` | `ForestVoxel`, `RiceFieldVoxel`, `VinylHouseVoxel` `.contrib` | Bare ground, ownership and fences kept |
| `parked-cars` | `DummyCar.contrib` | Car omitted, road kept |
| `road-accessories` | `RoadAccessory.contrib` | Accessory omitted, road kept |
| `fences` | every element of a `Fence[]` (new identity `contribution-array`) | The slot is cleared; the voxel stays |
| `land-plans` | `LandPlan.contrib` | Plan dropped; development searches again |
| `account-genre-instruments` | `Debt.genre`, `DebtEx.genre`, `FixedDeposit.genre` | Instrument omitted with its timers; bank totals recomputed and reported |
| `manual-train-controllers` | `ManualTrainController.parent` | Omitted with its assignments; P10-06 states the trains' fallback |
| `land-property` (CLR type, kept) | `LandPropertyVoxel` | Owned bare ground |

The `track` family gains the five other pier classes, `PassagewayRail` and `RRCrossing`. A new
cascade `fence-slots` is added, and the structure and land-ownership cascades now cover the
new families. `scripts/review-legacy-import.py` now measures array-held families and requires
source paths for source-derived families. The four samples measure as before, with zero rows
for the new families.

## Clock queue and timers (SAVE-004)

Each queue entry keeps:

- its due time (`priority`);
- its insertion ID (`Entry.id`, the equal-time order);
- its handler: the target object, its type, the declaring type and the method name.

The queue's next ID is kept too. The mapper checks that the entries are in ExAV's
`Entry.CompareTo` order. A returned `registerRepeated` handle (on a station, platform,
stock market or bank instrument) is mapped to its `RepeatedTimer`, never registered again.

Handlers are classified against a reviewed table measured in all four samples:

- **Repeated:** 12 (declaring type, method, interval) triples. Examples: `Economy.onMajorUpdate`
  every 360 minutes, `Platform.onClockPerDay` every 1,440, and the old and aligned station
  hour/day handlers.
- **One-shot:** `Train.clockHandler`, `ConstructionSite+VoxelImpl.clockHandler` and
  `SubsidiaryCompany.clockHandler`.
- **Unreviewed:** any other pair is kept and marked, for P10-06 to map or report. Every timer
  in the samples is reviewed.

DelegateEntry's `targetTypeName` is the method's declaring type, not the target's type. For
example, a `FatPlatform` timer names `Platform` (MODEL-F06).

The model states six continuation limits:

| ID | Limit |
| --- | --- |
| `SAVE-004-QUEUE` | Due time, insertion order, next ID and interval are kept. Handlers are data; none is invoked. Unreviewed pairs are reported. |
| `SAVE-004-HANDLES` | A handle maps to its timer and is never registered again. |
| `SAVE-004-STATIONS` | 0.4 stations keep their 0.4 timer phase (MODEL-F03). |
| `SAVE-004-RANDOM` | Only the stock economy's `Random` is saved. `SingleEffect.rand`, `RandomTable.rand` and development's `Random` are unsaved statics, so their seeding is an owner decision (P8 handoff), not data. |
| `SAVE-004-DERIVED` | Callback state, cars on voxels, rail nodes, event subscriber lists and sprites are not imported; the port derives its own. |
| `SAVE-004-PURCHASE` | A null purchase time stays null (ECON-D042). |

## Omissions and rejections

A placed object of a type the port does not know is an **omission**, not a failure (cascade
`unknown-placed-type`). This covers a voxel, rail, road, accessory, controller, TAT station
handler, search plan or construction site whose completion target is not one of the six ExAV
creators. Each omission has its source ID, type, place and location. The samples have none.

**Source-derived types** are the 28 mapped types that no sample holds (31 in P10-04, plus
`SpecialStationListenerImpl` from P10-07a; the owner's stadium sample, P10-08, measured `StadiumStructure`, `Game`,
`SpecialStationListenerImpl` and `CommercialStructurePlan`). The record names each
one's pinned source file. The mapper reads them by the source's field names. If an object's
members are different, it is omitted as `UnexpectedLayout`. A sample-measured type with a
member problem is a structural error instead.

| Code | When |
| --- | --- |
| `invalidMember` | A sample-measured type is missing a member or holds the wrong kind of value; the clock queue is out of order; `groundLevels` does not fit the world |
| `unknownRailPattern` | A rail pattern ID outside 0–59. ExAV's `GetRealObject` returns null for it (IMPORT-F08) |
| `invalidDirection` | A direction index outside 0–7 |
| `invalidVoxelIndex` | The voxel index is not the 8 × 8 block layout of `World.size` |
| `voxelLocationMismatch` | A voxel's own location differs from its index position |

Every rejection is a `LegacySaveFormatException` carrying the object's byte offset, and for
SOAP its line and column.

## Findings

| ID | Finding | Consequence |
| --- | --- | --- |
| MODEL-F01 | PROFILE-F04: stable ExAV loads a 0.4 listener with `XYSize = ZSize = 0`, and `getPopulation` then caps it at 10 people whatever the land value. 0.4 had no cap. This is an obvious load defect. | **Adapted, with a code comment in `Listeners()`.** The sizes are kept as written, and `Reach` says how the port takes them. Land listeners use (1, 1), the constructor every land creator calls. Structure listeners use the resolved footprint, as `PopulatedStructure` and `VarHeightBuilding` pass it (applied after P10-05). In the 0.4 city, 270 listeners are land and 3 are structures. |
| MODEL-F02 | Voxels, ground levels and land values are stored by isometric (h, v). | Voxels are converted with `toXYZ` and checked; the arrays are kept as written |
| MODEL-F03 | 0.4 stations load with null handles. `clockHandlerHour` moves a station to the aligned handlers only when `repeatHandler1 != null`, so the 25 queued 0.4 hour/day timers keep their phase. | Kept as written (`SAVE-004-STATIONS`) |
| MODEL-F04 | Stations and commercial structures hold their contribution twice: their own `type` and the hidden `Structure.type`. | Both are recorded; P10-05 resolves both. The samples hold equal IDs. |
| MODEL-F05 | The 0.4 city has a construction site with a null completion handler. Its one voxel is no longer in the world, but the voxel's one-shot is still queued. `onFinished` calls the handler unguarded, so ExAV would throw if the site completed. | Kept with `Completion = null` and `Detached`. P10-06 drops it with the other detached objects (MODEL-F08). A placed site without a completion would remove its voxels without building, the obvious-defect reading. |
| MODEL-F06 | A delegate entry names the method's declaring type. | Handlers are keyed by declaring type and method |
| MODEL-F07 | The pinned tree has eleven holder families that no sample contains. | Contract amended (above) |
| MODEL-F08 | The 0.4 city keeps removed objects reachable outside the voxel index. 12 platforms still have their daily bell timers queued: 0.4 platforms had no handle to unregister them. 2 stations are no longer in `World.stations`. 10 commercial structures still have their subsidiaries listed for sale. The MODEL-F05 site is the last. ExAV keeps firing these timers and offering these subsidiaries. | Platforms, stations, structures and sites carry `Detached`. P10-06 drops them with their timers, market entries and listeners, and P10-07 reports them. The owner samples have none. |

## Samples

| | 2.1.1.12 | 2.1.1.12 buildings | 0.4 city | 0.6.2 terrain |
| --- | --- | --- | --- | --- |
| Voxels | 171 | 357 | 5,605 | 61,501 |
| Traffic voxels | 71 (61 single, 10 lanes) | 71 | 3,076 (2,426 single, 358 lanes, 90 junction, 52 slope, 40 bridge, 28 steel, 12 garage, 11 signal, 5 tunnel; 88 roads, 44 poles) | 0 |
| Stations, platforms, listeners | 2, 2, 0 | 2, 2, 4 | 25 (2 detached), 49 (12 detached), 273 | 0 |
| Structures, sites | 0, 0 | 5 commercial, 2 | 217 rail-side, 23 commercial (10 detached); 1 (detached) | 0 |
| Trains (cars), controllers | 4 (18), 0 | 4 (18), 0 | 31 (290), 6 TAT (67 junctions, 94 handlers) | 3 (15), 0 |
| Clock entries (repeated, one-shot) | 19 (18, 1) | 72 (20, 52) | 151 (111, 40) | 10 (10, 0) |
| Contribution references | 29 | 42 | 1,295 | 18 |
| Omissions | 0 | 0 | 0 | 0 |

The families' instance counts equal the P10-01 measurement
([legacy-import-samples.json](parity/legacy-import-samples.json)) for every sample. The
binary and SOAP saves of each owner world map to equal models: after renumbering source IDs
breadth first, they differ only in the name. Mapping takes 8 ms and 1.5 MiB of allocations
for the buildings sample, 55 ms and 27 MiB for the 0.4 city, and 56 ms and 42 MiB for the
0.6.2 terrain (Release, after reading and adapting). P10-08 sets the budgets.

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release --filter "FullyQualifiedName~LegacyWorldMapperTests"
python3 scripts/review-legacy-import.py --check
python3 scripts/review-legacy-import.py --source-root ../freetrain-exav-archive --check
python3 -m unittest scripts/tests/test_legacy_import_review.py -v
```

`LegacyWorldMapperTests` has 14 cases:

- the record and the contract against the mapper;
- the family counts and reference totals against the P10-01 measurement;
- binary/SOAP equality, and determinism;
- the stable sample, the buildings sample, the 0.4 city (including its detached objects) and
  the 0.6.2 terrain in detail (the last two are skipped when absent);
- unknown voxel and rail types as omissions, and a source-derived type with other members;
- unknown rail pattern, invalid direction, location mismatch and invalid member rejections;
- the rail pattern table.

No browser spec applies (no UI change).

## Left for later steps

- **P10-05 (delivered 17 December, [resolution](web-parity-legacy-import-resolution.md)):** resolve
  `Contributions` in tiers, including the listeners' population IDs, and build the D2 identity index.
- **P10-06 (delivered 17 December, [cascade](web-parity-legacy-import-cascade.md)):**
  - the omission cascade per family, including the new families;
  - dropping the MODEL-F08 detached objects;
  - the MODEL-F01 structure footprints and the MODEL-F05 completion;
  - revalidation and the world invariant validator.

  P10-06 amended the model: `LegacyPlatform.HostStationId` is now `HostId`, because a platform's
  host can be another platform (CASCADE-F05). It also added `LegacyRecorder.SourceId` and
  `LegacyWorldModel.FenceHosts`. Mapping the reviewed clock handlers to port callbacks and
  converting the (h, v) arrays move to port-world construction in P10-08 (owner decision).
- **P10-07 (delivered 17 December, [report](web-parity-legacy-import-report.md)):** report omissions, detached objects,
  unreviewed handlers, dropped state and continuation limits.
- **P10-07a (delivered 17 December, [synthetic fixtures](web-parity-legacy-import-fixtures.md)):** stable
  fixtures exercise 23 source-derived classes. Their layouts stay source-derived evidence (FIXTURE-F08).
  P10-07a amended the model: a stadium's `SpecialStationListenerImpl` is now a listener
  (`LegacyStationListener.Special`) held by its stadium. Before, the cascade silently cleared it
  (FIXTURE-F05).
