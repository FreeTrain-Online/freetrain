# P10-06 omission cascade and world validation — 17 December 2026

**Delivered at cascade scope.** `FreeTrain.Online.Persistence.Legacy.LegacyImportCascade` applies
the [P10-05 outcomes](web-parity-legacy-import-resolution.md) to the
[P10-04 model](web-parity-legacy-import-model.md). Each object whose plugin is missing (D1) is
removed. So is each object whose installed definition the port cannot take ("incompatible
definition"). The contract's cascades then remove or adjust whatever depended on those objects.
The result is a legacy world that holds only importable objects. It must pass the world
invariant validator.

The plan is not yet converted into the port's world. That conversion, its Save 15 bytes and the
port's own load admission belong to P10-08 (owner decision). See [Left for later](#left-for-later-steps).
Nothing calls the cascade yet. Protocol 19, Save 15, content identity and the shipped EN/JA text
are unchanged.

```csharp
LegacyWorldModel model = LegacyWorldMapper.Map(LegacyImport.Read(bytes, fileName));     // P10-03, P10-04
LegacyResolution resolution = LegacyContributionResolver.Resolve(model, catalog);       // P10-05
var definitions = LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled);           // the profile it loads into
LegacyImportPlan plan = LegacyImportCascade.Apply(model, resolution, definitions);
plan.World          // the importable world: a LegacyWorldModel with only kept objects
plan.Removals       // every removed object: kind, reason, rule, location, the ID that caused it
plan.Adjustments    // plain track, bare ground, fence hosts, default controllers, cleared hosts, listener reach
plan.Substitutions  // departure bells replaced by the default bell (D1)
plan.Incompatible   // installed IDs whose definition does not fit, with the reason
plan.Violations     // the world invariant validator's findings; empty for a valid import
plan.CanonicalBytes() / plan.Digest()   // deterministic: the same input gives the same bytes
```

The [cascade record](parity/legacy-import-cascade.json) holds the rules, reasons, adjustments,
revalidation checks, invariants, findings and the sample measurement.
`LegacyImportCascadeTests` checks the record against the code.

## Removal and the family rules

A holder is removed when one of its references:

- is **unresolved**: P10-05 omitted it under D1;
- is **incompatible**: installed, but the port does not bind it in the holder's role, or the
  object does not fit the definition (see [Revalidation](#revalidation)).

An object is also removed when it is:

- **detached** (MODEL-F05 or MODEL-F08);
- a placed construction site with no completion (`NoCompletion`);
- a P10-04 omission (`UnknownPlacedType` or `UnexpectedLayout`).

| Family | What goes | What stays or changes |
| --- | --- | --- |
| Departure bells | Nothing | An unresolved bell, or an installed bell the port does not bind, becomes the default bell (substitution). With no default bell, the platform keeps no bell. |
| Stations (both inherited slots) | The station, its voxels, its timers and its search plan | Platforms stay. A platform whose host chain no longer reaches a kept station loses its host. Listeners lose the station. |
| Signals | The signal | Plain track (`SingleRailRoad`, same pattern) |
| Electric poles, parked cars, road accessories | The accessory | Track and road stay. A parked car, road accessory or crossing whose road goes is removed with it. |
| Roads | The road | If nothing else is on the voxel, it becomes owned bare ground (CASCADE-F01) |
| Static land, creeks, plugin land | The land content and its listener | Owned → bare ground with its fences. Unowned → its fences on a fence host (land-ownership). |
| Fences | The slot | The voxel and its other fences |
| Rail-side, commercial, var-height, half-voxel, stadium structures | The structure, voxels, listener, special listener, subsidiary, market entry and timers | A half-voxel structure goes whole if either half fails |
| Construction sites | The site, its voxels, its completion and its voxel timers | No structure is created |
| Trains | The whole train if the type or any car fails: cars, group membership, clock entries | The other trains of the group |
| Manual controllers | The controller | Its trains and groups fall back (CASCADE-F02) |
| Accounting genres | The history (its recorders' timers), debts and bank instruments | Bank totals are marked stale (CASCADE-F04) |
| Land plans, plans in search plans | The plan | The search plan stays and searches again |

Cascade rules beyond the contract's (recorded in the record):

- **`detached-objects`:** MODEL-F05 and MODEL-F08 objects go with their timers, market entries and listeners.
- **`owner-voxels`:** the voxels of a removed owner go. A pier or slope voxel goes when its rail or slope entity no longer exists.
- **`clock-targets`:** a timer or queue entry goes when its target was removed. A reviewed handler
  needs a kept target of its kind: a train, site voxel, subsidiary, station or platform. A target
  that was never in the model makes the entry detached, as with the 0.4 city's site voxel.
- **`station-dependants`:** a removed station's search plan goes.
- **`population`:** a listener with an unresolved population ID goes (RESOLVE-F06).
- **`controller-fallback`:** see CASCADE-F02.

Unreviewed clock handlers are kept and listed in `Unreviewed` for the report. No sample has one.

## Revalidation

Kept objects are checked against `LegacyPortDefinitions`. These are the definitions of the
trusted `RailwayProfile` that the import loads into: the bundled profile in the default build.
Lookups go by pack and ID, and a GenericStructure child falls back to its parent.

| Family | Port definition | Check |
| --- | --- | --- |
| Stations | `StationProfile.Definitions` | The station's voxels fill `SizeX × SizeY × Height` exactly, at its base location |
| Rail-side structures | `RailwayBinding` Stationary | The voxels fill the binding's size at the base location |
| Commercial, stadium | `CityStructureDefinition` Fixed / Stadium | Footprint `SizeX × SizeY × MinimumHeight` |
| Var-height buildings | Variable | Height within range; footprint `SizeX × SizeY × height` |
| Half-voxel | Half | Both halves bound; one voxel |
| Construction sites | Fixed or Variable | The site's size is the definition's |
| Trains | `FleetProfile.Trains` | The type is bound; the car count is a permitted length; the cars are the type's formation, in order, or back to front when the train is reversed (CASCADE-F09) |
| Signals, poles | `RailwayBinding` Signal / Pole | Bound |
| Parked cars | `RailwayBinding` DummyCar | Bound; colour below the binding's colours |
| Roads | `CityProfile.Roads` | Bound |
| Land | `CityProfile.Ground` | Handler by kind: `land-0d`, `creek`, `forest`, `rice`, `vinyl` |
| Fences | `CityProfile.Ground` | Handler `fence`, and not the `FenceRemover` tool (as `CityState` validates) |
| Accounting genres | `AccountGenres` | One of the port's five genres |
| Bells | `StationProfile.Bells` | Bound; otherwise substituted |
| Road accessories, manual controllers | None | Always incompatible (CASCADE-F07, F08) |

Every kept object in the four samples fits. The 0.4 city's three bundled stations measure
1×2×1, 1×1×1 and 9×2×2, exactly their port definitions. The starter trains of the stable and
0.6.2 samples are the port's formations. The tests cover each kind of misfit with crafted cases.

## World invariant validator

`LegacyWorldValidator.Validate` checks a world. It returns violations rather than throwing, so
P10-08 can refuse an import with the full list. The cascade runs it on its result. The cascade
also checks that every reference left in the world resolves, or is the substituted default bell.

| Code | Invariant |
| --- | --- |
| `worldTooLarge` | H, V ≤ 2,048, Z ≤ 64, H × V ≤ 1,700,000 (`WorldCreationProfile`; the 0.4 city's 1500 × 1090 × 45 fits) |
| `groundLevels` | The ground array has H × V entries |
| `duplicateVoxel`, `voxelOutOfBounds`, `unknownVoxel` | One voxel per ID and per location (fence hosts included), in bounds, of a known type |
| `unindexedVoxel`, `untypedVoxel` | Typed records and index entries agree |
| `emptyTrafficVoxel`, `emptyFenceHost` | No empty traffic voxel or fence host |
| `danglingOwner` | An owned voxel names a kept owner of its kind |
| `detachedObject`, `siteWithoutCompletion` | Kept stations, structures, sites and platforms are placed; sites can complete |
| `hostChain` | A platform's host chain ends at a kept station |
| `danglingReference` | References between objects name kept objects: lanes, hosts, listeners, holders, subsidiaries, markets, groups, controllers and search plans |
| `listenerReach`, `emptyTrain` | 0.4 reaches are taken; kept trains have cars |
| `clockOrder`, `clockTarget` | The queue is in `Entry.CompareTo` order; entries and handles name kept timers; reviewed one-shots name kept targets |
| `omissionsLeft`, `unresolvedReference` | No P10-04 omission or unresolved reference is left |

The mapped 0.4 city fails the validator before the cascade. It has detached objects, a site
without a completion, 0.4 reaches and a detached clock target. Every sample passes after the
cascade.

## Determinism

The plan's canonical JSON serializes every list in model order, with enums as names. Byte and
float arrays are written as base64 of their little-endian values. The same model, resolution and
definitions give identical bytes; the tests check this. The binary and SOAP saves of each owner
world give plans of the same shape. The SOAP twin numbers its objects differently, so the bytes
differ. These are the plan's bytes. The bytes of the converted port world are left for later.

## Findings

| ID | Finding | Consequence |
| --- | --- | --- |
| CASCADE-F01 | `TrafficVoxel.isOwned` is always true (Traffic.cs:184). `LandVoxel` keeps its own `owned` flag (LandVoxel.cs:24). `LandPropertyVoxel` is owned bare ground. | An omitted road leaves owned bare ground. Omitted owned land becomes a `LandPropertyVoxel`. Omitted unowned land keeps only its fences, on a fence host (the port's `CityFenceHost`). |
| CASCADE-F02 | Deleting a controller leaves its trains pointing at it (TrainControllerDialog.cs:256, "TODO: what will happen to trains"). The constructors default to `SimpleTrainControllerImpl` (Train.cs:37) and `DelegationTrainControllerImpl` (TrainGroup.cs:14). | **Obvious gap, adapted with a code comment:** a removed or unknown controller falls back to those defaults |
| CASCADE-F03 | Listener reach comes from the creator. `PopulatedStructure` passes (size.x × size.y, size.z) and `VarHeightBuilding` passes (X × Y, Z). `HVStructure` and land use the two-argument constructor. | MODEL-F01 applied. Land and half-voxel listeners take (1, 1). Other structures take the kept box, which revalidation proved equal to the definition. The 0.4 city's 92 kept listeners take (1, 1). |
| CASCADE-F04 | `BankModule.recalcTotalAssets` sums `amountDue`: corpus plus time-dependent interest. It iterates `debts` twice (ECON-D011/D035). | Totals are not recomputed here. Removing an instrument marks them stale for the port's bank. No sample has an instrument. |
| CASCADE-F05 | A platform's host is a `PlatformHost`: a station or another platform. The host setter disconnects the whole subtree of a removed host. It only accepts a host whose chain reaches a station. The 0.4 city has a platform hosted by a platform. | **Model amended:** `LegacyPlatform.HostStationId` is renamed `HostId`. The 0.4 city clears 31 hosts: 30 under omitted stations, and 1 under a kept platform whose station is omitted. 6 platforms keep their host. |
| CASCADE-F06 | P10-05 counts 191 of the 0.4 city's references as kept. 12 of them are bells of MODEL-F08 detached platforms. | The cascaded city holds 179 references. "Resolved" and "kept" are different counts for P10-07. |
| CASCADE-F07 | The port's fleet has no manual controller kind. The manual controller plugin exists only in the obsolete prototype. | A resolved ExAV manual controller is incompatible |
| CASCADE-F08 | The port binds no road accessory. | A road accessory is always incompatible |
| CASCADE-F09 | `Train.reverse` (Train.cs:463) turns each car's state round in place, swaps the `cars` array and toggles `isReversed`. `TrainCar.index` keeps the bought position. 13 of the 0.4 city's 31 trains are saved reversed. | A reversed train's cars are compared with the formation back to front. The port's `FleetTrain` holds the same state (`Cars` head to tail, `IsReversed`, `OriginalIndex`), so order, positions and headings import as written. A mirrored list without the flag, or the flag without a mirrored list, is still incompatible. |

The model also gains `LegacyRecorder.SourceId`, so a removed history's daily timers can follow
it, and `LegacyWorldModel.FenceHosts`, which is empty in a mapped model.

## Samples

Base-only, with the shipped bundled catalog and the bundled profile:

| | 2.1.1.12 | 2.1.1.12 buildings | 0.4 city | 0.6.2 terrain |
| --- | --- | --- | --- | --- |
| Removals | 0 | 253 | 1,552 | 0 |
| Stations kept / removed | 2 / 0 | 2 / 0 | 3 / 22 (20 unresolved, 2 detached) | 0 |
| Platforms kept / detached | 2 / 0 | 2 / 0 | 37 / 12 (31 hosts cleared) | 0 |
| Structures kept / removed | 0 | 0 / 5 | 4 / 236 (213 rail-side, 13 commercial, 10 detached) | 0 |
| Sites removed | 0 | 2 (146 voxels) | 1 (detached) | 0 |
| Track | 61 single, 10 lanes | same | every rail kept; 8 signals → plain track; 44 poles, 88 roads go | — |
| Land | — | — | 128 kept (92 farmland, 36 creeks); 340 + 59 road-only voxels → owned bare ground | — |
| Listeners kept | 0 | 0 (4 go) | 92, reach (1, 1) | 0 |
| Trains kept | 4 (18 cars) | 4 (18 cars) | 0 (31 go) | 3 (15 cars) |
| Clock entries / timers kept | 19 / 18 | 21 / 20 | 55 / 55 | 10 / 10 |
| References kept | 29 | 30 | 179 | 18 |
| Valid | yes | yes | yes | yes |

The stable and 0.6.2 samples import with no removal or adjustment. The full rows, with removals
by kind, reason and rule, are in the record. The cascade takes under 70 ms per sample (Release, after mapping and resolution).

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release --filter "FullyQualifiedName~LegacyImportCascadeTests"
```

`LegacyImportCascadeTests` covers:

- the record against the code (rules, reasons, adjustments, revalidation rows for every family
  the contract omits, invariant codes);
- the four samples against the record (the 0.4 and 0.6.2 samples are skipped when absent);
- the stable and terrain samples imported whole, and the buildings sample and the 0.4 city in
  detail (the P10-01 omission table);
- crafted cases on the stable sample:
  - bell substitution (unresolved, installed but unbound, no default);
  - a station footprint misfit;
  - trains with an unknown car or another type's car, and an unknown controller;
  - reversed trains: kept back to front with the flag, removed when the order and the flag disagree or a car differs;
  - signal → plain track;
  - road → owned bare ground;
  - land → bare ground or fence host;
  - fence slots;
- the validator's rejections;
- determinism, and binary/SOAP plans of the same shape.

`LegacyPortWorldTests` builds a port world with a reversed train. It checks the train's car order,
positions and headings, and that it moves on with the old tail leading.

No browser spec applies (no UI change).

## Left for later steps

- **P10-08, port-world construction (folded into P10-08 by the owner, 17 December):**
  - convert the plan into the port's world: terrain from the ground array and mountain voxels,
    then track, stations, city, fleet and economy;
  - convert the (h, v) ground-level and land-value arrays;
  - map the reviewed clock handlers to port callbacks, and review or report the stadium and debt
    handlers the P10-07a fixtures keep (FIXTURE-F04);
  - recompute the bank totals (CASCADE-F04);
  - run the port's own admission (`SaveCodec.ReadWorld`, `MixedWire.ValidateAdmission`) on the
    result, with deterministic Save 15 bytes.

  P10-11 and P10-13 build on it.
- **P10-07 (delivered 17 December, [report](web-parity-legacy-import-report.md)):** report removals, adjustments, substitutions and incompatible definitions per plugin
  (from `Contribution` and the D2 index), with detached objects, unreviewed handlers and the
  kept-versus-resolved counts (CASCADE-F06).
- **P10-07a (delivered 17 December, [synthetic fixtures](web-parity-legacy-import-fixtures.md)):** a stable port world
  with bundled content in every stable-only family imports whole. The missing-plugin fixture gives the expected
  removals, adjustments and substitution. Its plans are byte-deterministic. A stadium's special listener is now a
  model listener, kept or removed with its stadium; before, the cascade cleared it silently (FIXTURE-F05).
