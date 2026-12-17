# P10-07a synthetic stable fixtures — 17 December 2026

**Delivered at fixture scope (OWNER-IMPORT-D7 tier 2).** A test-only exporter writes a port world as an
ExAV 2.1.1.12 `.ftgd` save. The import pipeline (P10-03 to P10-07) reads it back, and the result must match what
the world was written from. The world contains the families the owner's real stable samples lack. Two
fixtures are committed:

- a **port world** that uses bundled content only. It imports whole.
- a world of **deliberate missing-plugin cases**. Each case has its expected outcome.

The fixtures found two importer defects, which this step fixes (FIXTURE-F03, FIXTURE-F05). The fixtures are labelled
controlled evidence: they do not close STRETCH-STABLE-SAVES. Protocol 19, Save 15, content identity and the
shipped EN/JA UI text are unchanged. Nothing outside the tests reads the fixtures.

Owner decision (17 December 2026): the exporter takes a **declarative spec** as its port world. Building the
port's world from an import plan is P10-08 work, so this step compares worlds at model level. P10-08 adds the
round trip through the port's own world.

## How a fixture is made

```text
tests/fixtures/legacy-synthetic/<id>.spec.json          the port world, in ExAV family terms
        │  scripts/export-legacy-fixtures.py
        ▼
exav-2.1.1.12.ftgd ──lift──▶ object graph ──place objects──▶ graph ──CLR-order write──▶ <id>.ftgd
        (owner's save)    (parity_nrbf_graph.py)                  (parity_nrbf_graph.py over the P10-02a codec)
        │
        ▼  LegacySyntheticFixtureTests
LegacyImportAnalysis.Run ──▶ model, plan and report: every spec object, valid plan, golden EN/JA text
```

- **The spec** lists objects in ExAV family terms, each with its expected outcome. For example: a signal at a
  location with a bundled contribution and a direction, a road run, a TAT controller with its station handlers
  and trains, or a stadium. The coordinates are free ground of the owner's world. Track objects use its
  existing loop.
- **The base** is the owner's real save `exav-2.1.1.12.ftgd`. The exporter lifts it into an object graph:
  objects, strings and nested structs, with no IDs, record order or metadata choices. Then it places the
  spec's objects the way ExAV holds them:
  - voxels go in the isometric 8×8 block index;
  - a contribution is one shared `Contribution+ReferenceImpl` per ID;
  - delegates are single-cast `DelegateSerializationHolder`s;
  - clock entries go into the `SortedList` queue, by due time and then insertion ID (`idGen`);
  - repeated timers are `RepeatedTimer`s, each with its own handle delegate;
  - `ArrayList` capacity and version follow `Add`;
  - Hashtables keyed by `Location` use emulated .NET 2.0 bucket order.
- **The writer** (`scripts/parity_nrbf_graph.py`) writes the graph again the way .NET Framework 2.0's
  `ObjectWriter` does (FIXTURE-F01). A fixture's object IDs, record order, `BinaryLibrary` placement and
  metadata records are therefore the CLR's for that graph.

## Evidence per class

The [fixture record](parity/legacy-import-fixtures.json) labels every class a fixture writes that is not
copied from a stable sample:

| Evidence | Classes | Source |
| --- | --- | --- |
| stable sample | everything the owner's 2.1.1.12 saves hold (`Commercial`, `ConstructionSite`, clock, delegates, …; since 17 December also the stadium classes, `Time`, `ULV`, `SearchPlan`, `CommercialStructurePlan` and `Cube` from the stadium sample) | the first-instance layout in the sample |
| 0.4 sample | 23 of the 44 World-graph classes only the 0.4 city holds (25 of 47 at P10-07a, before the stadium sample measured `Cube`, `SearchPlan` and `SearchPlan+Phase`) (signals, poles, roads, static land, creeks, rail-side structures, TAT, …) | the committed [layout extract](../tests/fixtures/legacy-synthetic/layouts-exav-0.4.json); `--check` re-measures it when the sample is present. `--source-root` requires the stable source to declare the same members in the same order, with the same primitive types |
| 0.4 sample, source-adjusted | none since 17 December (was `SearchPlan`, now measured by the stadium sample) | `finalPrice` written as Int64, the stable declaration (FIXTURE-F03) |
| source-derived | 16 classes no sample holds (23 at P10-07a; the stadium sample measured `StadiumStructure`, `Game`, `OpponentTeam`, `PopulationImpl`, `SpecialStationListenerImpl`, `ULV` and `Time`, with the derived members and order): `VarHeightBuilding` and its `VoxelImpl`, `HVStructure`, `HalfDividedVoxel`, `ContributionReference`, `ForestVoxel`, `RiceFieldVoxel`, `VinylHouseVoxel`, `LandPropertyVoxel`, `DummyCar`, `RoadAccessory`, `ManualTrainController`, `Debt`, `LandPlan`, `SIZE`, the placement controller's `CompletionHandler`; and the enum `PlaceSide` | members in BinaryFormatter order from the pinned source (`scripts/parity_exav_fields.py`, FIXTURE-F02); `--source-root` checks names, order, primitive and declared types |
| library-derived | `System.Drawing.Color` (the variable-height building's `Color.Gray`) | .NET Framework 2.0 field order: `name`, `value`, `knownColor`, `state` |
| synthetic unknown type | `freetrain.world.structs.SyntheticUnportedVoxel` | the missing fixture's deliberate unported code type |

Plugin assemblies are named as the stable build would name them. The simple name is the pinned project's
`AssemblyName`. A `x.y.*` version takes the build stamp `3942.32433` of the stable samples' plugins (Bank
`1.0.3942.32433`, StockMarket `0.5.3942.32433`). A project without AssemblyInfo is `0.0.0.0`, as FreeTrain.ContribEx is
in the buildings sample. The versions are synthetic. The importer identifies the profile by layout
signatures and FreeTrain.Core 2.1.1.12, never by plugin versions.

## The fixtures

**`exav-2.1.1.12-synthetic-port`** (486,663 bytes) is the port world. It holds:

- a signal and an electric pole on the loop;
- a rail-side structure;
- a three-voxel road with a parked car;
- static land with a fence, a creek, forest, a rice field and a vinyl house;
- a land-property voxel with a fence;
- a commercial building, a variable-height building (height 3) and a half-voxel structure, each with an owned
  subsidiary and a population listener;
- a construction site for a bundled commercial building, with the clock handler of each voxel;
- the bundled 10×6×2 soccer stadium, with its special station listener, population, 30-day repeated timer,
  New Year one-shot and first game;
- a station's development search plan holding a land plan, with its ULV;
- an account debt with its due one-shot;
- a TAT controller (fixed-duration, advanced and pass handlers) assigned to train TR1.

All 28 contribution IDs resolve to bundled content, and the port binds every one in its role. The import keeps
every object and reports "Every object of the save is imported". The plan is valid. The model keeps every object
of the base save: its trains, stations, terrain, ground levels and stock market compare equal, and the spec's
objects are the only additions. That is the gate's "equal world" at model level.

**`exav-2.1.1.12-synthetic-missing`** (459,408 bytes) holds the deliberate missing-plugin cases. Optional IDs are real
V2 contributions from the [optional review](parity/exav-optional-review.json).

| Case | Spec | Import |
| --- | --- | --- |
| non-bundled train | an unplaced 3-car V2 train (`{CyberExpress1703d-E233-Keiyo}`) | the whole train is omitted, cars included |
| non-bundled road | a 2-voxel V2 road with a bundled parked car | the road is omitted and the voxels become owned bare ground; the car is removed with the road |
| road accessory | a V2 accessory on a bundled road | the accessory is omitted; the road stays |
| non-bundled bell | a platform's bell set to an unknown ID (FIXTURE-F06) | the default bell substitutes it |
| signal, pole | V2 signal and pole on the loop | the signal becomes plain track; the pole is omitted |
| building, site | a V2 commercial building and a construction site targeting one | both are omitted, with the listener and subsidiary |
| land | owned V2 land; unowned land of an unknown ID with a fence; bundled land with a V2 fence | owned bare ground; a fence host; the fence slot is cleared |
| land plan | a station's search plan holding a V2 land plan | the plan is dropped, and development searches again |
| debt | a debt under an unknown accounting genre | the debt is omitted |
| manual controller | the bundled manual controller, assigned to TR1 | an incompatible definition (the port has no manual controller); TR1 takes the default controller |
| unknown code type | a voxel of an unported plugin class | omitted as unknown plugin code |

Both fixtures' EN/JA reports are golden text:
[`port`](../tests/fixtures/legacy-synthetic/reports/exav-2.1.1.12-synthetic-port.en.txt) and
[`missing`](../tests/fixtures/legacy-synthetic/reports/exav-2.1.1.12-synthetic-missing.en.txt) (with `.ja.txt`).

## Family coverage

| Contract family | Real samples | Synthetic fixtures |
| --- | --- | --- |
| signals, electric poles, roads, static land, creeks, rail-side structures | 0.4 only | kept (port) and omitted (missing; rail-side kept only) |
| commercial structures, construction sites | buildings sample (V2, omitted) | kept with bundled content, and omitted |
| departure bells | default bell in every sample | substituted |
| trains | bundled in every sample; V2 in 0.4 | V2 train omitted |
| stadiums | stadium sample (bundled, kept), since 17 December | kept |
| land property, var-height buildings, half-voxel structures, plugin land, parked cars, fences, land plans, account-genre instruments (`Debt`) | none (source-derived) | kept; parked car, fence, land plan and debt also omitted |
| road accessories, manual train controllers | none | omitted / incompatible (the port binds neither) |
| TAT controllers (not a contribution family) | 0.4 (6 controllers, 67 junctions) | kept with three station-handler kinds |

Not covered by a fixture:

- bank loans and deposits (`DebtEx`, `FixedDeposit`);
- TAT junction rules (the base world has no junction rail; the 0.4 city's real controllers cover them);
- slope, bridge, tunnel, garage and thin-platform track (in the 0.4 city);
- a V2 station (in the 0.4 city).

## Findings

- **FIXTURE-F01 — CLR order reproduced.** Every real binary sample is lifted to an object graph and written
  again, and the result is byte for byte the original. That holds for all of them: the 0.4 city (1,289,451
  records), the 0.6.2 terrain, both 2.1.1.12 saves and the Mono fixture. The writer follows these rules:
  - breadth-first from the root;
  - one ID counter for objects, strings, assembly names and nested structs. The counter also advances when an
    object already seen is looked up again, except for the object looked up just before;
  - nested structs get the negated counter;
  - a `BinaryLibrary` is written when a member, an element or a queued object first needs its assembly. That
    includes a null member's declared type;
  - member types come from the first instance written;
  - `DelegateSerializationHolder` metadata is written in full every time, while every other class reuses it;
  - null runs appear in single arrays only.
- **FIXTURE-F02 — source-derived member order.** `scripts/parity_exav_fields.py` applies .NET 2.0's
  `GetSerializableMembers` rule to the pinned source: own fields, then inherited public and protected fields,
  then each base's non-public fields as `Base+field`. A field-like event is a private field; an abstract event
  has none. The rule reproduces the member list of all 86 sample-measured types that have a source declaration.
- **FIXTURE-F03 — an unreviewed 0.4 → stable difference, fixed.** `SearchPlan.finalPrice` is Int32 in the 0.4 city.
  The pinned stable source declares `long`. No stable sample holds a development search plan, so P10-03 knew only
  the 0.4 layout. It rejected the stable layout as `unknownLayout`, which would have failed every stable city with
  development in progress. Fix: `review-legacy-profiles.py` gains a source-derived stable `SearchPlan` variant, and
  the 0.4 variant gets a reviewed `widen` rule, as `MountainVoxel.treePrice` has. `LegacyLayoutAdapters` mirrors the
  rule (14 adapters). Of the 47 classes only the 0.4 city holds, 35 match the stable source exactly. The
  ThinPlatform trio was already source-derived. `SearchPlan` was the one unreviewed difference. The other 8 are enums
  and `System.Drawing` types.
- **FIXTURE-F04 — unreviewed stadium and debt handlers (handoff to P10-08).** Some kept objects are scheduled with
  clock handlers that P10-04 has not reviewed: `Game.onGameDate`, `StadiumStructure.onNewYear`, the stadium's
  repeated `onClock` and `Debt.onDue`. They stay in the queue and the report lists them as "scheduled events of
  unreviewed code". P10-08 maps them to port callbacks or reports them.
- **FIXTURE-F05 — the stadium's special listener was lost, fixed.** The P10-04 mapper read only
  `StationListenerImpl`. As a result, the cascade cleared every kept stadium's `SpecialStationListenerImpl`, and a
  station's `speciallisteners` entries too, with no adjustment and no report line. Fix: the mapper maps special
  listeners as `LegacyStationListener { Special = true }`, held by their stadium. Their population is the
  stadium's own `PopulationImpl`, not a contribution. The P10-04 source-derived types grow from 31 to 32.
- **FIXTURE-F06 — no optional departure bell exists.** No indexed optional suite (V2, V1, PluginsExtra) holds a
  departure bell. So the missing-bell case uses a synthetic unknown ID, which is reported as "unknown plugin". The
  missing fixture's unknown accounting genre and one land ID are synthetic for the same reason (the port books only
  bundled genres), as is its unknown code type.
- **FIXTURE-F07 — a remover is not a fence.** The bundled `{1CEA6341-…}` is the fence-remover tool. Revalidation
  correctly refuses it in a fence slot ("no port fence definition"). The fixtures use the placeable
  `{3C004934-…}-0`.
- **FIXTURE-F08 — synthetic layouts are not sample evidence.** The P10-03 and P10-04 records anticipated that
  fixture layouts would replace `NoStableLayout` and the source-derived variants. They do not: a fixture layout is
  a copy of 0.4 or source evidence, so promoting it would hide the importer's "unmeasured" signal. Only real stable
  samples (STRETCH-STABLE-SAVES) can replace that evidence. The one change is `SearchPlan`, where the source proves
  a stable variant (F03). The owner's stadium sample (17 December) is such a real sample: the stadium classes,
  `Time`, `ULV` and `SearchPlan` are now measured, confirming the derived members and order.
- **FIXTURE-F09 — identity-keyed tables.** Some Hashtables are keyed by object identity, and their CLR bucket
  order is not reproducible: station listener sets, the subsidiary market, `AccountManager.debts`, development
  `stationPlans` and `ULVs`. The fixtures never extend a non-empty one. New listeners reach no station, new
  subsidiaries are owned, and the debt and search plan each go into an empty table, where one entry's order cannot
  differ.

## Verification

```sh
python3 scripts/export-legacy-fixtures.py --check
python3 scripts/export-legacy-fixtures.py --check --source-root ../freetrain-exav-archive
python3 -m unittest scripts/tests/test_legacy_fixtures.py -v
dotnet test tests/FreeTrain.Online.Tests -c Release --filter "FullyQualifiedName~LegacySyntheticFixtureTests"
FREETRAIN_LEGACY_REPORT_OUTPUT=/some/dir dotnet test … --filter "FullyQualifiedName~LegacySyntheticFixtureTests.ReportMatchesItsGoldenText"
```

`--check` (in `check-web-prototype.sh`) does the following:

- re-serializes every binary sample present and keeps the committed rows of absent ones;
- re-measures the 0.4 layout extract when the sample is present;
- regenerates both fixtures to their committed bytes;
- compares the record.

With `--source-root`, it also checks every source-derived member list, declared type and enum, and every 0.4
class a fixture writes, against the pinned tree.

The Python tests (13) cover:

- the committed saves re-serializing from their graphs;
- member types taken from the first instance, and the declared type for null;
- null-run shapes;
- the Hashtable bucket order, growth and probing;
- fixture regeneration;
- evidence labels;
- placement refusals;
- plugin versions;
- the check without the untracked samples.

`LegacySyntheticFixtureTests` (8) covers:

- the record pins;
- the stable binary profile, with exactly the source-derived classes left as unknown types;
- the port world imported whole beside the base world;
- every spec object's outcome;
- the golden EN/JA reports and plan determinism.

## Left for later steps

- **P10-08:** converts plans into the port's world, which turns the gate into "port world → save → import → equal
  port world". It also maps or reports the FIXTURE-F04 handlers.
- **P10-13:** the fixtures stand in for the stable families the real samples lack. STRETCH-STABLE-SAVES stays open.
