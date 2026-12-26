# P10-03 profile detection and layout adapters — 16 December 2026

**Delivered at adapter scope.** `FreeTrain.Online.Persistence.Legacy.LegacyImport` takes a
save decoded by the [P10-02 reader](web-parity-legacy-import-reader.md) and does three things:

- identifies its profile;
- normalizes the SOAP encoding to the binary model;
- lifts every class to the stable 2.1.1.12 layout.

The result is a `LegacyWorld`. Anything outside the import profiles is rejected with a stable
code, the byte offset, and the type concerned.

Nothing calls it yet. P10-04 maps the adapted world to the typed model, and P10-08 adds the
server flow. Protocol 19, Save 15, content identity and the shipped EN/JA text are unchanged.

```csharp
LegacyWorld world = LegacyImport.Read(bytes, fileName);   // or LegacyImport.Adapt(document, fileName)
world.Profile        // Exav04 / Exav06 / Exav21112, core version, Binary or Soap
world.World          // the adapted World graph: source object IDs, stable member order
world.Adaptations    // what the adapters did, per type and member, with instance counts
world.Normalization  // strings and enums inlined, SOAP scalars and structs typed, synthetic objects
```

## Profile table

`scripts/review-legacy-profiles.py` generates
`src/FreeTrain.Online.Persistence/Legacy/legacy-profiles.json`. The Persistence assembly embeds
it as `LegacyProfiles`. The script also writes the review record,
[legacy-import-profiles.json](parity/legacy-import-profiles.json). The table holds:

- **Layouts:** 144 types, each with one or more variants. Each variant lists the profiles it
  belongs to and its evidence (`sample` or `source-derived`). Layouts are measured from both
  graphs of the real samples: 0.4 (`データ０１`), 0.6.2 (`チョココロネ`) and the owner's two
  2.1.1.12 saves. A variant's identity is its member names, kinds and primitive types. Member
  class names are kept for reference. NRBF records a member's class from the first instance
  written, so a class name that differs between samples is a runtime type and becomes `*`.
- **One variable layout:** `System.DelegateSerializationHolder` is ISerializable and writes one
  `target{i}`/`method{i}` pair per multicast entry. Its member list therefore varies per
  instance, and it is matched against a reviewed pattern instead of a fixed layout.
- **Enums:** the 14 enums that the layouts use. Members and values are read from the pinned
  ExAV source (`883cf7d`, `trunk/`). Each has its path, line range, file SHA-256 and declaration
  excerpt SHA-256, for example `Train+State : byte` and `TargetType`. Comments are stripped
  first, so the commented-out pre-2008 `StationAction` is ignored.
- **Root-level types:**
  - the instance types of the 15 `World` members;
  - the `BGMContribution[1]` root of graph 1;
  - the eight types ExAV stores in `World.otherObjects`: TransactionHistory, LandValue,
    SpeedLimit, SubsidiaryMarket, BankModule, Economy, RandomEx and StockCompanyModule.

  The `otherObjects` list was proved complete against the ExAV source: the files with a live
  `otherObjects` mention equalled the reviewed files plus `World.cs`. That archive reader is
  [retired](parity/README.md#retired-audit-tools); its results are frozen in the record.
- **Adapter rules:** the reviewed rules below, which the C# adapters must mirror.

The 0.4 and 0.6.2 cities are untracked. When they are absent, `--check` takes their layouts
from the committed table and says so. The committed 2.1.1.12 samples are always measured
again.

## Profiles

| Profile | FreeTrain.Core | Evidence | Types measured | Signature types (layout differs from stable) |
| --- | --- | --- | --- | --- |
| `exav-0.4` | `0.4.*` | `データ０１.ftgd`, core 0.4.3255.7465 | 136 | 13: the 12 P0 differences plus `MountainVoxel.treePrice` |
| `exav-0.6` | `0.6.*` | `チョココロネ…ftgd`, core 0.6.3326.40211 | 61 | 3: Economy, Train, MountainVoxel |
| `exav-2.1.1.12` | `2.1.1.12` exactly | owner's `test1`/`test3`, plus StockMarket 0.5.3942.32433 and Bank 1.0.3942.32433 | 100 | — |

Detection runs in this order:

1. **World root.** Graph 2's root must be `freetrain.world.World`.
2. **Core version.** The version of the root's library (`FreeTrain.Core`) gives the candidate
   profile. Plugin assembly versions are never a key (IMPORT-F02).
3. **BGM root.** Graph 1's root must be a `BGMContribution[1]`.
4. **Layout signatures.** Every class whose type the table knows must match a reviewed variant.
   Binary saves are matched on member names, kinds and primitive types from the NRBF metadata.
   SOAP saves are matched on member names. Where two variants have the same names (only
   `MountainVoxel`), the profile decides. Then:
   - a variant of another profile, where this profile's own layout is measured, is
     `layoutProfileMismatch`;
   - when the profile has no measured layout for a type (for example `Station` in 0.6), any
     reviewed variant is accepted and logged as `UnmeasuredLayout`.
5. **Root-level types.** World members and `otherObjects` keys and values must be of the
   recorded types.

A type the table does not know is kept as written and logged as `UnknownType`. P10-04 omits
unknown placed objects (cascade `unknown-placed-type`), so such a type is not a failure here.

## Rejections

| Code | When | Detail |
| --- | --- | --- |
| `unknownProfile` | No FreeTrain.Core library on the World type, or a core version outside D6. The other ExAV builds in the archive are rejected here too: Release1.0 (1.0.1.0), Beta 2.0.2.11 and β2.2.0.7. | The version, and the supported profiles |
| `alpha3SaveUnsupported` | FreeTrain.Core 3.x: ExAV ALPHA3, which saves `.ftgd3` | Names `.ftgd3` and OWNER-IMPORT-D6 |
| `freeTrainExSaveUnsupported` | FreeTrain.Core 1.0.x other than 1.0.1.0 | FreeTrain Ex is rejected (D6); original FreeTrain waits for STRETCH-OG-SAVES |
| `unknownRootType` | Graph 1 is not `BGMContribution[1]`, graph 2's root is not `World`, or a World member, `otherObjects` key or `otherObjects` value has an unknown type | `World.viewOptions holds …`, `World.otherObjects Values[5] holds …` |
| `unknownLayout` | A known type matches no reviewed variant, has two layouts in one graph, or breaks the variable pattern | The type |
| `layoutProfileMismatch` | A known type has another profile's layout where this profile's is measured. Example: a stable save relabelled as 0.4. | The type and both profiles |
| `untypedSoapValue` | SOAP text that does not parse as the declared type, text in a member that is not a scalar, or an inline value where no struct type is declared | `Type.member` |
| `invalidSoapEnum` | SOAP enum text that names no member of the pinned declaration, or combines members of a non-`[Flags]` enum | The enum and the text |
| `bzipWrapperUnsupported` | A `BZ` wrapper. The P10-02 reader rejects it; `LegacyImport.Read` passes the rejection on. | Names STRETCH-OG-SAVES |

Every rejection carries the byte offset of the object concerned. A SOAP rejection also carries
the line and column inside its envelope. All codes are stable so that P10-07 can localize them.

FreeTrain and FreeTrain Ex both build `FreeTrain.Core 1.0.*` with automatic build numbers, so
the core version cannot tell them apart. One code covers both, and its message names both
dispositions.

## Layout adapters

Stable ExAV declares none of the added fields `[OptionalField]`, except the two
`passagewayRailType` fields. It still null-guards them: `if (speciallisteners != null)`,
`if (boughtThisTrain == null)`. Its two `[OnDeserialized]` repairs then rebuild the accounting
state that an older save lacks. So when ExAV loads a 0.4 or 0.6 save, its formatter gives every
missing member its CLR default (no field initializer runs) and ignores members that stable no
longer declares.

`LegacyLayoutAdapters` reproduces that load. Each rule is explicit per type and member:

| Type | 0.4 | 0.6 | Rule | Count in the 0.4 city |
| --- | --- | --- | --- | --- |
| `Economy` | ✓ | ✓ | `repeatHandlerMajorUpdateEvent`, `repeatHandlerMinorUpdateEvent`: null | 1 |
| `World+StationCollection` | ✓ | | drop `OnStationConstruction` (static in stable) | 1 |
| `TransactionHistory` | ✓ | | repair `yesterday`, `lastmonth`, `lastyear`, `dayAgo`, `monthAgo`: a new summary view whose `history` is the owner | 1 |
| `TransactionHistory+Recorder` | ✓ | | repair `_dayAgoTotal` (zeroed `long[32]`) and `_monthAgoTotal` (`long[13]`); `_yesterdayTotal`, `_lastmonthTotal`, `_lastyearTotal`: 0 | 2 |
| `FatPlatform`, `ThinPlatform` | ✓ | | `Platform+repeatHandler`: null | 1, 48 |
| `ThinPlatform+StairPlatform`, `+PassagewayPlatform` | ✓ | | `passagewayRailType`: 0 (`pwrtConcrete`, `[OptionalField]`) | 10, 10 |
| `Station` | ✓ | | four repeat handles and `speciallisteners`: null; drop `OnStationChanged` | 25 |
| `Train` | ✓ | ✓ | `boughtThisTrain`: null, as for ExAV's own starter trains | 31 |
| `TransportLog` | ✓ | | drop `lastweek`; `lastweekperday`: 0.0. Not a rename: `lastweekperday` is a log-scaled daily figure that the next weekly update recomputes. | 75 |
| `StationListenerImpl` | ✓ | | `XYSize`, `ZSize`: 0 (readonly reach sizes) | 273 |
| `MountainVoxel` | ✓ | ✓ | widen `treePrice` Int32 → Int64, as reflection widens on load | 1,470 (0.6.2: 61,501) |
| `SearchPlan` | ✓ | | widen `finalPrice` Int32 → Int64 (P10-07a FIXTURE-F03: the stable source declares `long`) | 22 |

Adapted objects take the stable member order. Objects created by a repair get IDs above every
source ID, plus the owner's offset. Both the generator and `LegacyLayoutAdapters.Verify` check
that the rules of each type equal the difference between its two variants exactly. A test also
compares the C# list with the generated table.

**Source-derived stable layouts.** No sample holds a stable `ThinPlatform`, `StairPlatform`,
`PassagewayPlatform` or development `SearchPlan`. Their stable variants are the 0.4 layout,
changed as the pinned source declares:

- `Platform+repeatHandler` goes after `Platform+_host`. `Platform.cs` declares it there, and
  the stable sample's `FatPlatform` layout places it there.
- `passagewayRailType` goes after the outlook's own field.
- `SearchPlan.finalPrice` is Int64 (`private long finalPrice;`, `DevelopmentAlgorithm.cs`).
  Added by P10-07a (FIXTURE-F03): without it, a real stable save holding a search plan was
  rejected as `unknownLayout`.

These variants are labelled `source-derived`.

Types with no stable layout at all are kept as written and logged as `NoStableLayout`. In the
0.4 city these are 38 types, including TAT, roads, static land, creeks, signals, poles and the
slope, bridge, tunnel and garage track classes. A real stable sample would replace a 0.4 layout.
A P10-07a fixture does not, because its layouts copy 0.4 or source evidence (FIXTURE-F08).

## SOAP normalization

| SoapFormatter writes | The adapted world holds |
| --- | --- |
| A struct inline without a type (`World.size`, `Location`…) | The declared class from the reviewed layout (339 in `test2.ftgt`, 540 in `test4.ftgt`). Nested structs are typed in turn |
| Untyped scalar text (`<waterLevel>2</waterLevel>`, `0.72`) | A primitive of the declared type: 22,411 scalars in `test2.ftgt` |
| An enum member name (`TARGET`, `Unplaced`), comma-separated names for `[Flags]`, or a number | `LegacyValueKind.Enum`: the enum type, its underlying type and the value from the pinned declaration |
| A string once per use | Inline strings. Binary strings are inlined too, so neither encoding shares string objects |
| Library numbers by first appearance | Libraries in use, numbered by sorted name |

Binary saves get the same value normalization: every string becomes an inline value, and every
`value__` enum class becomes an `Enum` value. The two encodings of one world therefore adapt
to the same graph.

**Gate.** `LegacyWorld.CanonicalLines` numbers objects breadth first from the root. It ignores
IDs, offsets and encoding. The owner's `test1.ftgd` and `test2.ftgt` adapt to equal canonical
text in all 6,356 lines except the root line, and there only in the name (`test1`/`test2`). The
buildings pair (`test3`/`test4`, 7,342 lines) behaves the same way. Both BGM graphs are equal.

**Reader change.** P10-02 failed on a typed element holding text, such as a boxed enum or an
item of an enum array, with `unexpectedSoapContent`. That element now decodes to NRBF's shape:
a class with one `value__` member holding the text. The owner's samples contain no such
element, so the change is covered by a reader unit test only.

## Findings

| ID | Finding | Consequence |
| --- | --- | --- |
| PROFILE-F01 | The 0.6.2 sample differs from stable in three types, not two. `MountainVoxel.treePrice` is Int32 there, as in 0.4; the P0 summary compared field names only. | The 0.6 adapter widens it too |
| PROFILE-F02 | The 0.6.2 sample already has the stable accounting layout. Only 0.4 needs the IMPORT-F10 repairs. | Adapters apply per type variant, so a 0.6 save with the old layout would still be repaired |
| PROFILE-F03 | `TransportLog.lastweek` → `lastweekperday` is not a rename: the meaning differs, and ExAV drops one and defaults the other. | Drop plus default, as ExAV does |
| PROFILE-F04 | 0.4 `StationListenerImpl` objects get `XYSize = ZSize = 0`. ExAV's `Math.Min(p, v * XYSize * Math.Max(1, ZSize/4) + 10)` then caps each of the city's 273 listeners at 10 population. | Handed to P10-04: this looks like an obvious ExAV load bug. The port can derive the reach from the structure, recorded with a code comment, or keep it. The adapted world marks the members as defaulted. |
| PROFILE-F05 | `DelegateSerializationHolder` has a per-instance member list. | A reviewed variable pattern |
| PROFILE-F06 | FreeTrain and FreeTrain Ex share `FreeTrain.Core 1.0.*`. The other ExAV builds have their own versions: 1.0.1.0, 2.0.2.11, 2.2.0.7 and 3.x. | One FreeTrain/Ex code; the other ExAV builds are `unknownProfile`, except ALPHA3 |
| PROFILE-F07 | SOAP enums written with a type failed the P10-02 reader. | Now decoded to the boxed-enum shape |

## Limits

- **No SOAP evidence for 0.4 or 0.6.** No sample exists, so those encodings are untested. They
  would use the same name-based matching, with enum values from the stable declarations.
- **Widening and missing-field behaviour** come from source analysis of the .NET 2.0 formatter.
  They have not been confirmed by running ExAV 2.1.1.12 on an old save.
- **Source-derived stable layouts are checked strictly.** If a real stable save has a different
  `ThinPlatform`, `StairPlatform` or `PassagewayPlatform` layout, the save is rejected as
  `unknownLayout` rather than guessed at. The first such save then becomes the measured layout
  (STRETCH-STABLE-SAVES).
- **DateTime, TimeSpan, Char and Decimal** stay as text. The samples contain none; P10-04 maps
  them.
- **Accepted variants are logged, not rejected.** A layout outside a profile's measured set is
  accepted as `UnmeasuredLayout`, and a type with no stable evidence as `NoStableLayout`.
  P10-07 can report both.

## Verification

```sh
python3 scripts/review-legacy-profiles.py --check
python3 -m unittest scripts/tests/test_legacy_profiles_review.py -v
dotnet test tests/FreeTrain.Online.Tests --filter "FullyQualifiedName~LegacyImportTests"
```

`review-legacy-profiles.py --check` is in `check-web-prototype.sh`. Without `--check`, the
script rewrites the runtime table and the record. `LegacyImportTests` has 21 cases:

- the table against its record, and the C# rules against the table;
- exact rules for all 14 variant pairs (13 in P10-03, `SearchPlan` added by P10-07a);
- the four stable saves with no adapter;
- the binary/SOAP gate for both pairs, and SOAP enum values;
- determinism, and the file extension as a label only (IMPORT-F03);
- the 0.4 and 0.6.2 cities (skipped when absent);
- core version, root type, layout, mismatch, BZ and SOAP scalar rejections.

The core version, root type, layout and mismatch rejections are made by patching the
committed samples with strings of the same length. No browser spec applies (no UI change).

## Left for later steps

- **P10-04 (delivered 17 December, [typed model](web-parity-legacy-import-model.md)):** the
  typed model on top of `LegacyWorld.World`: families, clock queue and timers, dropped BGM and
  view options, unknown placed types as omissions, and PROFILE-F04 (MODEL-F01). No sample
  holds a DateTime or TimeSpan; the model has none.
- **P10-05 to P10-07:** resolution, the omission cascade and the report. The report includes the
  profile, the adaptations and any `UnmeasuredLayout` entries.
- **P10-07a (delivered 17 December, [synthetic fixtures](web-parity-legacy-import-fixtures.md)):** the
  fixtures read as stable binary saves. Their 0.4-only and source-derived classes are reported as
  `UnmeasuredLayout`/`NoStableLayout` and `UnknownType`. Fixture layouts do not replace that evidence
  (FIXTURE-F08). The one table change is the source-derived stable `SearchPlan` (FIXTURE-F03).
