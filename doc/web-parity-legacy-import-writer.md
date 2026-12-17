# P10-02a round-trip NRBF writer — 16 December 2026

**Delivered at tier-1 scope.** `scripts/parity_nrbf_writer.py` is a test-only, lossless codec
for ExAV `UC` binary saves. Decoding any real binary sample and encoding the result gives back
the original bytes exactly. This proves that the writer encodes records the way the CLR's
BinaryFormatter does, before it is used to write new saves. It is never part of the service:
the server only reads legacy saves (P10-02).

Tier 2, the exporter that writes a port world as a synthetic stable `.ftgd`, moved to
**P10-07a** (owner decision, 16 December 2026; recorded in OWNER-IMPORT-D7), after the importer
its gate needs. **Delivered 17 December 2026:** [synthetic stable fixtures](web-parity-legacy-import-fixtures.md).
`scripts/parity_nrbf_graph.py` lifts a decoded save into an object graph and writes a graph back
the way the CLR's `ObjectWriter` does: object IDs, record order, libraries and metadata reuse.
Every real binary sample re-serializes from its graph byte for byte (FIXTURE-F01). Protocol 19,
Save 15, content identity and the shipped EN/JA text are unchanged.

## The codec

`decode(bytes)` returns a record tree, and `encode(tree)` writes one. The tree keeps every
choice the CLR made when it wrote the file:

- the record kind of each class: full metadata (records 4 and 5) or reuse by ID (record 1);
- each BinaryLibrary record, at the place it was written (before the first record that needs it);
- null runs as written: a single `ObjectNull`, `ObjectNullMultiple256` or `ObjectNullMultiple`;
- the array record kind: `BinaryArray` (with rank, lengths and lower bounds) or a single array
  record (15, 16 or 17);
- boxed primitives (`MemberPrimitiveTyped`);
- bytes after the second graph (IMPORT-F05), kept as `trailing`.

Values are decoded rather than copied. Primitive arrays become value tuples, floats keep
their exact IEEE-754 value (NaN payloads and `-0.0` included), and strings are re-encoded
with minimal 7-bit length prefixes. Changing any value in the tree changes the output bytes.

The supported records are those of `scripts/parity_nrbf.py`, the P0 review reader. No CLR
type, binder or callback is activated. Unlike the review reader, the codec enforces no limits:
its inputs are the owner's samples and generated fixtures, never uploads.

## Round-trip gate

`scripts/review-legacy-writer.py --check` (in `check-web-prototype.sh`) round-trips every
known binary sample and writes [legacy-import-writer.json](parity/legacy-import-writer.json).
For each sample, the re-encoded bytes must equal the original, and the tree must hold the
same objects (IDs and types) and class layouts as the review reader. That second condition
shows that the round trip goes through decoded values.

| Sample | Bytes | Records (incl. both MessageEnds) | Result |
| --- | --- | --- | --- |
| ExAV 0.4 city (`データ０１.ftgd`, untracked) | 23,584,925 | 1,289,451 | byte-exact |
| Ex-AV 0.6.2 terrain (`チョココロネB400x600x16.ftgd`, untracked) | 10,119,231 | 983,281 | byte-exact |
| 2.1.1.12 basic world (`exav-2.1.1.12.ftgd`) | 446,412 | 19,216 | byte-exact |
| 2.1.1.12 with buildings (`exav-2.1.1.12-buildings.ftgd`) | 501,051 | 23,681 | byte-exact |

The Mono 6.14 reader fixture `tests/fixtures/legacy-reader/mono-graph.ftgd` also round-trips.
No sample has trailing bytes. Samples are found by SHA-256 at their recorded paths and skipped
when absent. The committed 2.1.1.12 saves always run.

## 0.4 → stable layout differences

Tier 2 copies class layouts from the stable 2.1.1.12 samples where a family appears there.
Otherwise it uses the 0.4 sample, adjusted by the measured differences below. The review
script compares the two samples' World-graph layouts. Of the **90 types present in both, 76
are identical**. Each of the other 14 has a reviewed explanation in the script, and a new
difference fails the check until it is reviewed.

| Type | Kind | Difference |
| --- | --- | --- |
| `Station` | field | stable adds `repeatHandler1`, `repeatHandler24`, `repeatHandler1just`, `repeatHandler24just`, `speciallisteners`; drops `OnStationChanged` |
| `Train` | field | stable adds `boughtThisTrain` |
| `FatPlatform` | field | stable adds the inherited `Platform+repeatHandler` |
| `TransportLog` | field | `lastweek` is renamed `lastweekperday` |
| `StationListenerImpl` | field | stable adds `XYSize`, `ZSize` |
| `World+StationCollection` | field | stable drops `OnStationConstruction` |
| `TransactionHistory`, `TransactionHistory+Recorder` | field | stable adds the day-ago, month-ago, yesterday, last-month and last-year totals |
| `finance.stock.Economy` | field | stable adds the two repeat handles |
| `MountainVoxel` | field | `treePrice` widens from Int32 to Int64 (the pinned source declares `long`) |
| `TrainGroup` | runtime type | `controller` |
| `ConstructionSite` | runtime type | `completionHandler` |
| `PThreeDimStructure+VoxelImpl` | runtime type | `owner` (Station in 0.4, Commercial in stable) |
| `DelegateSerializationHolder` | runtime type | `target0` |

"Runtime type" rows are not layout changes. NRBF writes a class's metadata once, with the
first instance, and records a member's type from that instance: its runtime type, or the
declared type when the value is null. For example, `TrainGroup.controller` is a
`DelegationTrainControllerImpl` reference in the 0.4 sample but null in the stable one. A
fixture's layout therefore depends on its own first instance. P10-07a reproduces this
rule: the graph writer takes a class's member types from its first instance written, and the
declared type for a null value.

Every family that the stable samples lack has a real 0.4 layout: TAT controllers and rules,
roads, static land, creeks, junctions, slopes, bridges and piers, tunnels, steel-supported
rail, garages, thin platforms, signals, electric poles, rail-side structures, terraces and
development search plans. The stadium appears in neither sample, so P10-07a takes its layout from the
pinned ExAV source and labels it source-derived. P10-07a also compared these 0.4 layouts with the stable
source. One more difference showed up there: the development `SearchPlan.finalPrice` is Int64 in stable
(FIXTURE-F03).

## Verification

```sh
python3 scripts/review-legacy-writer.py --check
python3 -m unittest scripts/tests/test_legacy_writer_review.py -v
```

13 unit tests cover:
- the committed samples and the Mono fixture round-trip;
- written documents read back through the review reader;
- a change in the tree reaches the bytes;
- string length prefixes at the 7-bit boundaries;
- null-run record kinds;
- class reuse and float bits;
- trailing bytes;
- malformed input;
- the record and layout review: an unreviewed difference fails, and a declared type change
  cannot pass as a runtime-type difference.

No C# or browser test applies: no production code changed.
