# P12-02 AdditionalPluginSet conversion

## Preflight and identity

The [P0-08 review](web-parity-optional-plugins.md) reproduced from the pinned
Git objects. Preparation scanned the 450 selected manifests from
`55ac13e7d292b1d003cf6f97a63be1675d7202f4`, with the pack metadata from
`31f0b19`, and the AdditionalPluginSet working checkout based on `75afec5`.
All 11,470 direct and 23,273 generated registrations matched the ledger by ID,
owning manifest and ordinal. Two manifest paths differ by the normalization of
`plugin.XML` to `plugin.xml`. All 36 case-folded edges resolved to the exact
targets in the P0-08 ledger. Preparation uses those paths in media records and
rejects ambiguous case matches.

The AdditionalPluginSet working checkout fixes two damaged shino filenames.
The repaired names use the full-width space present in the XML and point to
the original 384×176 and 192×176 sheets. It also fixes the default image
reference for three parks and two roads by using each declaration's authored
spring day image. All four seasons have their own day and night overrides for
those five declarations.

The red-brick station's 256×209 passage sheets came from C477's original
`stationRB.lzh`. The two station sheets already in the pack match the same
archive byte for byte. The recovered `renrakuRB.bmp` and `renrakuRB_n.bmp`
have SHA-256 hashes `104568bf44e702dd49e2a71331d505347ec1507aced4212de5b042a9e77cd2c7`
and `5df4865e35982f3aac2ab2911281399ab3d23660552f50da928ed4d98cbd5b77`.
[C477's railway facilities downloads](https://www7b.biglobe.ne.jp/~nao8140/freetrain/railroad.htm).

The current full checkout fails preparation at 18 missing bitmap references.

| Plugin | Required artwork |
|---|---|
| `com.xrea.s19.typhoon.train0` | `kiha55b.bmp` |
| `info.hiyohiyo.riorio.freetrain.fence.koubai.rekka` and `-TAKUROU2` | `101.bmp`–`104.bmp` and `129.bmp`–`132.bmp` in each plugin |
| `jp.co.tripod.hken.structure` | `gs2n.bmp` |

Full startup and full recipe validation require these assets or approved
replacements. The checkout has no published prepared pack. Reproduce with
`python3 scripts/prepare-optional-content.py --plugin-dir ../AdditionalPluginSet --output-dir /tmp/freetrain-p12-prepared`.

The [April 2010 collection](https://ftp.iij.ad.jp/pub/osdn.jp/freetrain-exav/47177/PluginSet20100427.zip)
contains the eight original `koubai` sheets. The existing V2 versions use
different ground colors from the original sheets, with the same transparency
mask on the compared samples. Both recolored variants remain unresolved.

## Portable recipes and gameplay

- GenericStructure registration preserves declaration order within color and
  sprite lists and emits the source `-color:sprite` IDs. The compiler records
  direction aliases and prepares fixed and variable-height primitives, including
  swapped footprints, color effects and variable-height overlay.
- PatternTrain uses the first direct class element, matching the ExAV factory.
  This resolves two duplicate class records. ColoredTrain continues to use the
  source template and four palette colors. Optional preparation resolves
  picture references in the picture registry and supports distinct inline
  pictures per declaration. Source scalar readers also use the first value
  for duplicate train, GenericStructure and forest fields.
- RailSignalContributionFactory binds directly to the signal adapter.
  RoadAccessory uses the two axes and the two traffic draw passes from its
  source loader. DummyCar uses the existing per-color road-axis recipes.
- **Map capture is outside this web port.** The binary-only Windows
  `freetrain.tools.capture.MenuContributionImpl` keeps its contribution ID
  `{66C11D9F-0784-4C53-8FD5-9659BD44C2E1}` as metadata with an exclusion
  diagnostic. The DLL remains inert and the contribution adds no menu action.

The source audit decoded all 4,205 available referenced images, including 86
PNGs. The 16-bit BMP decoder expands RGB555 into RGB888 and the 32-bit decoder
reads BGR with a reserved high byte. Samples from both formats match FFmpeg's
RGB output exactly. [Windows bitmap format reference](https://learn.microsoft.com/en-us/windows/win32/wmdm/-bitmapinfoheader).

An independent crop pass produced recipes for 34,742 of 34,743 declarations
and generated children. The missing KiHa 55 intermediate car sheet blocks the
remaining recipe. Of the recipes produced, 63 contain at least one source
rectangle outside the bounds of its sprite sheet.

| Recipe family | Affected recipes | Source plugins |
|---|---:|---|
| Land | 44 | Seaside (25), parking (18), Finito consignment (1) |
| Train cars | 8 | TAKUROU (5), JRH (1), `jp.dion.kei_s.freetrain.train` (1), `rk-kurann` (1) |
| Fixed structures | 7 | Keirin (3), three baseball stadium plugins (3), Hermes (1) |
| Variable-height structures | 4 | C477 structure conversion (2), C477 hotel (2) |

A temporary external sample prepared 27 original declarations and 52 generated
children with ready recipes. It exercised fixed and variable-height
GenericStructure, both duplicate-class PatternTrain declarations, a
ColoredTrain car, a road accessory, a dummy car, a signal, a HalfVoxelStructure
and a rail-stationary structure. The sample validates recipe preparation.
The managed stock probe admitted both sampled trains with their original
formation lengths (5, 6 and 7 cars, and 17 cars) and reported zero stock
diagnostics. A simulation using a profile composed from the sample bought
and placed the five-car Kaikyo and 17-car E5/E6 trains, moved both on
constructed track and placed a rail-stationary structure.
The normal server world and stock picker still use the bundled gameplay
profile. Full-pack placement and gameplay acceptance remain open.

## Music

The [render workflow](web-audio-policy.md#additionalpluginset-recordings)
produced the two Ogg Opus files and `opna-recordings.json` in
`AdditionalPluginSet/plugins/jp.ne.seikyou.Go-Ro.BGM/`. The metadata records
haru's credits, contribution IDs, render settings and MIDI and Opus checksums.

| Track | Loop start | Loop end | Decoded stereo frames at 48 kHz |
|---|---:|---:|---:|
| VALLEY TRAIN | 0.1 s | 198.4071875 s | 9,528,345 |
| 摩天楼 | 0.1 s | 211.907375 s | 10,176,354 |

Chromium used both source and prepared mounts of an AdditionalPluginSet profile
containing the original music plugin. Both tracks played in Music & sound,
showed haru's credit, and crossed the configured loop boundary at the
expected samples. Reloading preserved the track selection. Both tracks were
absent on base-only and MelodySet-only servers. The missing bitmaps prevent
repeating the browser check with the full AdditionalPluginSet.

## Verification

The Python suite passed 656 tests. The managed suite passed 3,209 tests
before the final registry and stock refinements. The rebuilt assemblies
passed 44 focused optional-content and rolling-stock tests afterward.
The web build passed, along with 721 web unit tests, two memory tests and
the focused tests for the final browser catalog changes. The Chromium optional
startup suite passed five tests with each of the source and prepared mounts.
