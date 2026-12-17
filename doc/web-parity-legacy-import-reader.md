# P10-02 production inert reader — 16 December 2026

**Delivered at reader scope.** `FreeTrain.Online.Persistence.Legacy.LegacySaveReader` decodes an
ExAV `.ftgd` (BinaryFormatter) or `.ftgt` (SoapFormatter) save into an inert graph, within
fixed limits, and rejects everything else with a stable code and byte offset. Nothing calls
it yet. Profile detection and layout adapters are P10-03, typed mapping P10-04, the server
flow P10-08. Protocol 19, Save 15, content identity and the shipped EN/JA text are unchanged.

## What it reads

| Input | Behaviour |
| --- | --- |
| `UC` wrapper | Required. Two graphs follow: the BGM (a one-element `BGMContribution[]`), then the World. |
| `BZ` wrapper | Rejected: `bzipWrapperUnsupported` at byte 0, with a message that names STRETCH-OG-SAVES (D6 amendment, IMPORT-F04). Nothing is decompressed. |
| Any other wrapper | `unsupportedWrapper` (SAVE-001: ExAV accepts any two bytes; the port does not). |
| Binary or SOAP | Chosen from the content: byte 2 is `0` (an NRBF SerializationHeader) for binary, otherwise SOAP. ExAV chooses from the exact `.ftgd` extension, so a renamed binary save fails in ExAV (IMPORT-F03). The extension is left to P10-03 as a profile label. |
| Bytes after graph 2 | Accepted and reported as `TrailingOffset`/`TrailingBytes` (IMPORT-F05: ExAV's `File.OpenWrite` leaves the tail of a longer earlier save, and ExAV ignores it). SOAP line breaks right after an envelope are not counted. |

The result, `LegacySaveDocument`, holds both `LegacyGraph`s and read statistics. A graph holds
its objects by ID (`LegacyClass`, `LegacyString`, `LegacyArray`), its libraries (assembly
names), the NRBF class layouts and its byte span. Values are `LegacyValue`s: null, reference,
typed primitive, or (SOAP only) text.

- Class members keep their written order and duplicate names. Station and Commercial each
  have two `type` slots (hidden inherited fields) in the 0.4 sample.
- Fixed-width primitive arrays keep their little-endian bytes (`PrimitiveData`), row-major.
  Other arrays keep only their non-null elements, so a 20-million-element null run costs
  nothing.
- Value types keep NRBF's negative IDs. Forward, shared and cyclic references are kept as IDs
  and never followed.
- Char and Decimal stay text, as on the wire. DateTime keeps its raw 64 bits.

## Binary (NRBF)

The reader is a port of `scripts/parity_nrbf.py`, the P0 review reader, with the same
records, limits, error codes, offsets and counters. Supported records: the stream header,
class records with types (system and library), class reuse by ID, BinaryLibrary, strings,
member references, typed primitives, null and null runs, the four array records (any rank up to 8, lower bounds,
jagged), and MessageEnd. Untyped class records, method-call and return records, and any
other record fail with `unsupportedRecord:N` at the record's offset.

There is one deliberate difference from the review reader: trailing bytes are reported here
and rejected there (`trailingBytes`), as P10-01 IMPORT-F05 decided.

## SOAP

The reader was first written against SoapFormatter output from Mono 6.14 (the reader fixture
below), because no ExAV `.ftgt` existed (D7). On 16 December 2026 the owner saved one ExAV
2.1.1.12 world on Windows XP (.NET Framework 2.0) as both `.ftgd` and `.ftgt`. The
real `.ftgt` showed two differences from Mono. A second pair saved later that evening (the
same world with buildings and construction sites) showed a third. All three are now handled:

- **The BGM root array has no `id`.** .NET writes
  `<SOAP-ENC:Array SOAP-ENC:arrayType="a1:BGMContribution[1]">` with no `id`, where Mono writes
  `id="ref-1"`. The graph root may omit its `id` and then takes ID 1, the root ID that both
  formatters otherwise assign. Any other top-level element without an `id` is still
  `invalidSoapId`.
- **Jagged arrays of classes keep their element array type.** NRBF names the elements of
  `Voxel[,][]` as the class `freetrain.world.Voxel[,]`. The SOAP reader now reads the same name
  from `arrayType` instead of a bare `ObjectArray`.
- **Boolean array items are spelled `True`/`False`.** .NET writes `xsd:boolean[]` items with
  `Boolean.ToString()`, for example the `bool[] connection` of each construction-site voxel
  (146 arrays in the buildings `.ftgt`). Members stay XSD `true`/`false`. The reader accepts
  exactly `True` and `False` besides the XSD forms; `TRUE` is still `invalidSoapPrimitive`.
  Other primitive arrays (`double[]` and so on) have no real-sample evidence yet.

After these fixes, each `.ftgt` decodes to the same graph as its `.ftgd`, except where the
encodings differ by design. Those differences are left to the P10-03 adapters:

| Value | Binary (NRBF) | SOAP |
| --- | --- | --- |
| Struct (`Location`, `TimeLength`, `DataRange`, `Distance`) | Class record with its type | Inline class with an empty type name and a negative ID (339 in the sample) |
| Boxed enum (`Train+State`, `TargetType`, …) | Class with one `value__` member | Untyped text holding the **member name**, such as `TARGET` (65 in the sample). Mapping it to a number needs the ExAV enum declaration |
| `float` / `double` | IEEE-754 bits | Text: `0.72`, or 17 significant digits; parses to the same bits |
| Repeated type and assembly name strings in delegate and reflection holders | One shared string object | One string per use (31 in the sample) |
| Library IDs | NRBF library record IDs | Numbered by first appearance; compare by name |

`OwnerSoapSampleEqualsItsBinaryPair` walks both graphs from the root under these rules. It
requires every non-string, non-enum object to map to exactly one SOAP object, and the only
difference to be `World.name` (the names the owner typed: `test1`/`test2` and
`test3`/`test4`).

- The file is `UC` followed by two concatenated `SOAP-ENV:Envelope` documents. Each is cut at
  its `</SOAP-ENV:Envelope>` closing tag, which cannot occur inside well-formed character
  data, and parsed on its own.
- `XmlReaderSettings`: DTDs prohibited, no resolver, no entity expansion, document size
  bounded by the file limit. A `DOCTYPE`, an external entity or an entity-expansion bomb
  fails as `invalidXml` with line and column. A `SOAP-ENV:Header` is rejected.
- `id="ref-N"` is object N and `href="#ref-N"` a reference to it.
  `http://schemas.microsoft.com/clr/nsassem/{ns}/{assembly}`, `…/clr/ns/{ns}` (mscorlib)
  and `…/clr/assem/{assembly}` become a type name and a library. XML-encoded names
  (`Contribution_x002B_ReferenceImpl`) are decoded.
- Primitives typed with `xsi:type` (xsd or `System.*`) are parsed strictly. Untyped scalars,
  such as `<waterLevel>4</waterLevel>`, stay text: only the declared field type, known to the
  P10-03 adapters, decides how to read them. A struct written inline without `xsi:type`
  becomes a class with an empty type name and a negative ID, as NRBF gives value types.
- `SOAP-ENC:Array`: `arrayType` `T[n]`, `T[n,m]` and jagged `T[][n]`, `SOAP-ENC:offset`,
  per-item `SOAP-ENC:position`, items omitted at the end (Mono omits trailing nulls), and
  base64 byte arrays. Primitive arrays become the same little-endian bytes as NRBF. On the
  Mono fixture, `byte[]` and `int[2,3]` decode to identical bytes from both formatters.
- A typed element holding text (a boxed enum, or an item of an enum array) becomes a class
  with one `value__` member holding the text, the shape NRBF gives a boxed enum (added by
  P10-03; the owner's samples have none, so a reader unit test covers it).
- The model does not hold boxed primitives with their own ID, so a top-level `<xsd:int id=…>`
  is rejected (`unsupportedSoapBoxedPrimitive`). SoapFormatter does not write one for
  ExAV's field types.

## Limits and measured budgets

The defaults equal `parity_nrbf.Limits`. `DefaultLimitsEqualTheReviewReader` and
`review-legacy-reader.py --check` both compare them with
[the reader record](parity/legacy-import-reader.json).

| Limit | Default | 0.4 sample | 0.6.2 sample | 2.1.1.12 sample (`.ftgd`) | Highest use |
| --- | --- | --- | --- | --- | --- |
| File bytes | 64 MiB | 23,584,925 | 10,119,231 | 446,412 (`.ftgt`: 3,164,643) | 35% |
| Records | 2,000,000 | 1,289,451 | 983,281 | 19,216 | 64% |
| Objects | 500,000 | 33,367 | 195,079 | 6,851 | 39% |
| String bytes, total (each string at most 1 MiB) | 16 MiB | 223,028 | 1,403,489 | 30,827 | 8% |
| Array elements, total (each array at most 20,000,000) | 40,000,000 | 7,771,047 | 1,568,419 | 75,940 | 19% |
| Members per class / depth / rank | 256 / 100 / 8 | | | | |
| SOAP primitive bytes expanded from sparse XML | 64 MiB | — | — | | |

The 0.4 sample's records are mostly 1.2 million single `ObjectNull` records in its
1500×1090 voxel arrays, so the record limit is the one closest to its budget. A larger
stable world could reach it. The reader bounds decoding work in addition to the
[service upload limit](web-deployment.md#transfer-and-storage-limits).

In C#, the 0.4 sample decodes in about 0.12 s with 33 MiB allocated and the 0.6.2 sample in
about 0.25 s with 95 MiB (195,078 objects), and the 2.1.1.12 `.ftgt` in about 0.12 s, on the
development machine (Debug and Release test runs agree, 16 December 2026).
P11 owns the deployment memory and performance review.

## Inertness

The reader activates no CLR type, binder, surrogate, constructor or callback. It reads
names only as strings. `PersistenceAssemblyReferencesNoActivationApi` scans the Persistence
assembly's metadata. It fails on any reference to BinaryFormatter, SoapFormatter,
SerializationBinder, surrogates, FormatterServices, Activator, AssemblyLoadContext,
`Type.GetType`, `Assembly.Load*`, `GetUninitializedObject` or `XmlUrlResolver` (SAVE-002).

## Rejection codes

Binary codes are the review reader's: `truncated`, `fileLimit`, `lengthLimit`,
`stringLimit`, `objectLimit`, `recordLimit`, `arrayLimit`, `depthLimit`,
`invalidStringLength`, `invalidUtf8`, `invalidBoolean`, `unsupportedChar`, `invalidChar`,
`unsupportedPrimitive:N`, `unsupportedBinaryType:N`, `unsupportedRecord:N`,
`duplicateOrZeroObjectId`, `duplicateOrInvalidLibrary`, `duplicateClassMetadata`,
`missingClassMetadata`, `invalidArrayShape`, `invalidNullRun`, `nullRunOutsideArray`,
`unexpectedMessageEnd`, `missingStreamHeader`, `unsupportedStreamHeader`, `expectedTwoRoots`,
`danglingObjectReference` and `danglingLibraryReference`.

The wrapper adds `unsupportedWrapper` and `bzipWrapperUnsupported`. SOAP adds `invalidXml`,
`unterminatedSoapEnvelope`, `unsupportedSoapHeader`, `missingSoapBody`, `missingSoapRoot`,
`unexpectedSoapElement`, `unexpectedSoapText`, `unexpectedSoapContent`, `invalidSoapId`,
`unsupportedSoapType`, `unsupportedSoapBoxedPrimitive`, `invalidSoapPrimitive`,
`invalidSoapArrayIndex` and `memberLimit`. SOAP errors carry the document's byte offset plus a
line and column. The codes are stable so that P10-07 can localize them; the reader produces
no EN/JA text.

## Cross-check with the review reader

`scripts/review-legacy-reader.py` writes [legacy-import-reader.json](parity/legacy-import-reader.json).
For each owner sample, the record holds the counters, both graph spans, object, layout and
library counts, type counts and a SHA-256 of a canonical text of the whole graph. The
canonical text has one line per library, layout field, object and member. Strings are
length-prefixed by UTF-8 bytes, floats are IEEE-754 double hex, and large primitive arrays
are given as byte count plus SHA-256. `OwnerSamplesMatchTheReviewReaderSummary` computes the same
text from the C# graph. All four binary samples (0.4, 0.6.2 and the two 2.1.1.12 saves) match byte for byte, so the two readers agree on every
decoded value, not only on counts. Samples are found by SHA-256 at their recorded paths and
skipped when absent. The owner's 2.1.1.12 saves are committed in `tests/fixtures/legacy-samples/`,
so those checks always run; the 0.4 and 0.6.2 cities stay untracked in `tmp/`. The record then still pins the limits and the budget table.

## Fixtures and tests

`tests/fixtures/legacy-reader/` contains `generate.cs` and its output, `mono-graph.ftgd` and
`mono-graph.ftgt`. They hold one small object graph, written in ExAV's layout by Mono 6.14's
real BinaryFormatter and SoapFormatter: structs inline and boxed, a hidden inherited field,
an ISerializable `SetType` reference helper, jagged, rectangular, sparse and base64 arrays,
Hashtable, cycles, NaN and ±infinity, char, decimal, `ulong.MaxValue`, DateTime and TimeSpan.
These are controlled evidence for record and SOAP handling. The types are not ExAV's. The
ExAV-shaped Mono fixtures once planned for P10-02a were dropped (D7 amendment).

`LegacySaveReaderTests` has 53 cases:
- both fixtures decode, and the SOAP graph matches the binary one;
- every truncation of three inputs is a precise rejection;
- 3,000 seeded random corruptions give either a graph or a `LegacySaveFormatException`
  (30 distinct codes are reached);
- duplicate and zero IDs, dangling objects, libraries and metadata;
- oversized single, rectangular and declared-payload arrays, rejected before allocation;
- null runs, nesting depth, every budget, invalid values and unsupported records;
- the bad wrapper and stream-header matrix, and BZ;
- 18 hostile or malformed SOAP inputs (DTD, external entity, entity bomb, dangling `href`,
  bad IDs, unknown types, bad primitives, array bounds), SOAP structure errors and SOAP
  budgets;
- the sample cross-check, the SOAP root without an `id`, .NET's `True`/`False` boolean
  items, typed enum text (P10-03), each of the owner's `.ftgt` saves against its `.ftgd` pair, and the metadata
  inertness scan.

## Verification

```sh
python3 scripts/review-legacy-reader.py --check
python3 -m unittest scripts/tests/test_legacy_reader_review.py -v
dotnet test tests/FreeTrain.Online.Tests --filter "FullyQualifiedName~LegacySaveReaderTests"
```

`review-legacy-reader.py --check` is in `check-web-prototype.sh`. Without `--check`, it
refreshes the record from the samples it finds. To regenerate the Mono fixtures, follow the
header of `generate.cs`. No browser spec applies (no UI change).

## Left for later steps

- **P10-02a / P10-07a:** P10-02a delivered the byte-exact round-trip NRBF writer
  ([writer](web-parity-legacy-import-writer.md)). P10-07a delivered synthetic stable `.ftgd` fixtures
  written through it, which the C# reader reads ([fixtures](web-parity-legacy-import-fixtures.md);
  owner decisions, 16 December: no Mono shadow-type fixtures; SOAP is covered by the owner's real `.ftgt`). The real `.ftgt` confirms that .NET Framework 2.0, like Mono, writes
  Station's hidden inherited `type` field twice under the one element name `<type>`.
- **P10-03 (delivered 16 December 2026):** [profile detection and layout adapters](web-parity-legacy-import-profiles.md):
  the `.ftgd3`, FreeTrain Ex and original-FreeTrain rejections, and typing untyped SOAP scalars
  from the reviewed layouts.
- **P10-04:** mapping DateTime and TimeSpan, the BGM graph (dropped, IMPORT-F06) and unknown
  rail patterns (a structural error, IMPORT-F08).
- **P10-12:** [published upload and recovery limits](web-deployment.md#transfer-and-storage-limits).
- **P10-13 automated sample acceptance:** the ExAV 0.6.2 terrain imports with zero
  reported omissions and all 240,000 ground heights match the source array.
  The ExAV 0.4 city matches the bundled-content EN/JA golden reports. The stable
  binary and SOAP baseline imports have zero reported omissions, match their
  EN/JA golden reports, and save and reopen byte for byte. They produce equivalent
  worlds through three game days, accounting for the world name and per-file
  import provenance. Owner comparison against ExAV remains pending.
  [Golden reports](../tests/fixtures/legacy-samples/reports)
