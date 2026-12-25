# P12-01 optional plugin sources

Both sibling repositories have their own schema-1 `plugin-set.xml` with English
and Japanese credits, Japanese as the default locale, and notice references.
AdditionalPluginSet declares an allowlist for its local XML includes.

| Repository | Pinned source | Pack ID | Pack version |
| --- | --- | --- | --- |
| `~/dev/AdditionalPluginSet` | `55ac13e7d292b1d003cf6f97a63be1675d7202f4` | `exav-additional-v2-nonfree` | `2.1.0.10` |
| `~/dev/MelodySet` | `ed48e31ba9c41dd2a11f0aa7b0db93c43094a13b` | `exav-melody-nonfree` | `1.0.0` |

AdditionalPluginSet retains the P0-08 pack ID so the repository rename preserves
its identity in the compatibility ledger. Its metadata uses the original
collection version. MelodySet's `1.0.0` identifies the first web pack metadata
version. The source revision identifies the exact legacy collection in each case.

FreeTrain keeps both canonical inventories as source evidence for save
compatibility. The sibling repositories own the pack metadata, notices and assets.

## AdditionalPluginSet

The [P0-08 source review](web-parity-optional-plugins.md#sources-and-accounting)
and its [per-file and recipe ledger](parity/exav-optional-review.json) cover the
original `c8ec62e47a7f5089b666e57072164a0e14934466` and the UTF-8/filename
normalization at the selected pin. They account for 4,933 files, 4,399 media
files, 31 notice candidates and six allowlisted local XML fragments. The
immediate-child profile selects 450 manifests, 11,470 direct declarations and
23,273 generated IDs. The two nested manifests are historical source copies.
P0-08 records bundled and in-pack dependency resolution, source bindings,
authorship, and missing or case-mismatched resources. P12-02 owns the portable
adapters and resource repairs.

**Owner's statement, 25 December 2026:** permission is granted to distribute this set with
FreeTrain, including as a public package. The per-plugin credits and notices stay in it.

The collection acknowledgment and per-plugin notices remain in the owning
repository. P0-08 records owner-reported redistribution permission and notes
the terms found in individual source notices. Those terms vary by author.
Conversion and translated derivatives still require per-input permission
evidence. The MIDI originals and their future rendered recordings also need
a source-to-output record in the owning repository.

## MelodySet

The [MelodySet inventory](parity/melody-source-inventory.json) records SHA-256
and length for all 261 files at the pinned revision. It records declaration IDs, manifest paths, credit fields, and
resolved WAV paths. Both manifests use UTF-8 and depend on bundled `system`.

| Plugin directory | Declared departure bells | Attribution |
| --- | ---: | --- |
| `Hatsumelo` | 257 | いっちー |
| `info.hiyohiyo.riorio.freetrain.hatsubell` | 2 | りおりお |

All 259 bell IDs resolve to distinct WAV files using the exact path casing.
The Hatsumelo manifest names `toyomedialinks2h.wav` `Gota del Vient(高音)`.
The name was inferred from the neighboring Toyo Media Links tracks.

**Owner's decision, 25 December 2026:** MelodySet is for local use by individuals with their own
copy of the game. Its recordings are real departure melodies owned by Japanese railway
companies, so it has no pack image and is not loaded on hosted servers.

The pack’s `NOTICE.txt` credits the two remaining plugins using the author
fields in the original manifests. Suite-wide redistribution and conversion
permissions remain unverified in the pinned materials. Future converted outputs should record the original
path and SHA-256, converter version and settings, and output SHA-256 in
MelodySet's own distribution.

## Verification

The P0-08 review reproduced from the pinned AdditionalPluginSet and bundled
ExAV Git objects. The source scanner accepted both metadata files against
both source pins. The MelodySet scan verified all 259 WAV references. Media
preparation and gameplay validation continue in P12-02 and P12-03.
