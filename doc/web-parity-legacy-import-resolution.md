# P10-05 contribution resolution and identity index — 17 December 2026

**Delivered at resolution scope.** `FreeTrain.Online.Persistence.Legacy.LegacyContributionResolver`
gives every contribution reference of a [P10-04 model](web-parity-legacy-import-model.md) one
outcome against the installed catalog. The metadata-only identity index
(OWNER-IMPORT-D2) names the plugin behind any ID, installed or not, for the report.

For current operator and authoring instructions, see
[save compatibility and plugin IDs](web-save-content-compatibility.md).

Nothing is omitted, cascaded or converted yet: P10-06 applies the family cascades, P10-07
writes the report, and P10-08 adds the server flow. Nothing calls the resolver yet. Protocol
19, Save 15, content identity and the shipped EN/JA text are unchanged.

```csharp
LegacyWorldModel model = LegacyWorldMapper.Map(LegacyImport.Read(bytes, fileName));       // P10-03, P10-04
var catalog = LegacyContributionCatalog.Create(
    LegacyContributionCatalog.FromCatalog("fto-bundled", bundledCatalogJson)
        .Concat(enabledPacks.SelectMany(p => LegacyContributionCatalog.FromCatalog(p.Id, p.Catalog))));
LegacyResolution resolution = LegacyContributionResolver.Resolve(model, catalog);
resolution.Outcomes      // one per model.Contributions entry, in order: tier, target, type, pack
resolution.Populations   // one per station listener with a population ID
resolution.Ids           // each distinct ID: identity matches, families, kept / substituted / omitted
LegacyIdentityIndex.Shipped.Name(id)   // "title (directory)", or "unknown plugin {id}"
```

The [resolution record](parity/legacy-import-resolution.json) holds the tiers, the generated-ID
rule with its source pins and profile evidence, the suites, their overlaps, the findings and
the sample measurement. The [archived generator](../attic/tools/bundled-catalog-audits/)
produced the index and record. `LegacyContributionResolverTests` checks both against the resolver.

## Tiers

Each ID is resolved in this order:

| Tier | Rule |
| --- | --- |
| `Exact` | The bundled catalog or an enabled pack registers the ID (its contributions and factories), or the ID that replaced it (`StructureContributionAliases.Replacement`). |
| `Generated` | The ID has the form `{parent}-{color}:{sprite}`. Its parent is an installed GenericStructure, with color below the parent's colors and sprite below its sprite nodes. This is the child that `GenericStructureContribution.loadSprites` registers. |
| `DefaultBell` | Departure bells only (D1): an unresolved bell becomes the bundled default bell `{9B087AEA-6E9C-48cd-A1F3-1B774500752E}`. |
| `Omitted` | Anything else. P10-06 removes the holder by its family's cascade. |

ExAV resolves an ID with a plain lookup and aborts the whole load on the first miss
(IMPORT-F01). Visiting every reference first is the OWNER-IMPORT-FALLBACK port addition.

The outcome keeps the installed **target**: the ID itself or its replacement, the GenericStructure parent with
the color and sprite, or the default bell. It also keeps the target's prepared type and pack.
P10-06 uses the type when it revalidates kept objects ("incompatible definition"). A family
whose type does not fit is not rejected here.

A station listener's **population** (`StructureContribution+PopulationReferenceImpl`) holds a
structure contribution ID outside the contribution references. It is resolved in the same tiers,
without the bell tier, and follows its structure (IMPORT-F08, RESOLVE-F06).

**Catalog.** `LegacyContributionCatalog` is the set the server can provide. `FromCatalog` reads a
pack's prepared `catalog.json`: every
contribution and factory, with the recipe of each GenericStructure. Two packs registering one ID
is an error, as in `OptionalPluginRegistry`.

## Generated IDs

The pinned tree has two contribution-ID generators (RESOLVE-F02):

- GenericStructure children, `this.id+"-"+i+":"+j`, for every color `i` and sprite node `j`. It is
  the same line (216) in all six archive trees, Release1.0 (1.0.1.0) to ALPHA3 (3.1.1.4).
- The A4 BGM factory, `{id}-{fileName}`. This plugin is excluded by the owner, and graph 1's BGM is
  read and dropped (IMPORT-F06), so the importer does not resolve this form.

The bundled catalog registers its one generated child (`null-contrib-0:0`) as a contribution.
Prepared optional packs list only GenericStructure parents (RESOLVE-F03), so the `Generated`
tier resolves their children through the installed parent's recipe.

**Per profile.** No 0.4 or 0.6 source exists. The rule is checked against the samples:

| Profile | Evidence |
| --- | --- |
| Stable 2.1.1.12 | The source, and the owner's buildings sample: 7 generated-form IDs (`-0:0`, and `-00-0:0` for the jumbojet), all within their V2 recipe |
| 0.6.x | No generated-form ID in the 0.6.2 sample. The rule is identical in every archive tree. |
| 0.4 | The city's 3 generated-form IDs (`{HEUER-…}-0:1`) are all within the stable recipe of their V2, V1 and PluginsExtra parents. 0.4 generation matches stable for every observed ID. |

**The plan's alias examples are explicit IDs (RESOLVE-F01).** `-2,0` and `-f0` are declared in
manifests: V2 declares 510 IDs that end in `-N,N` and 13 that end in `-fN`. They resolve in the
exact tier. `LegacyGeneratedId` accepts only plain decimals, as ExAV writes them: `-01:0` is
not a generated form.

**No PluginsExtra alias is reviewed (RESOLVE-F04).** V1 is a strict subset of V2 by explicit ID;
V2 adds 50. Of the PluginsExtra IDs, 82 are absent from V2. Some of them share a plugin and
ordinal with a different V2 ID. That is no evidence that the definitions are equal, so mapping
one to the other would be a substitution, which D1 rules out. They are omitted unless a pack
registers them, and the index still names them.

## Identity index (D2)

`src/FreeTrain.Online.Persistence/Legacy/legacy-identity-index.json` is embedded in the
Persistence assembly (949,339 bytes). It maps each ID to its plugin directory, title, author and
origin suite. It carries no art or other content. Generated IDs are stored as their parents'
recipes, not expanded.

| Suite | Source | Plugins | Explicit IDs | GenericStructure parents (children) |
| --- | --- | --- | --- | --- |
| `bundled` | The historical bundled catalog and its owner-excluded declarations | 57 | 512 | 1 (1) |
| `v2` | the P0-08 review `doc/parity/exav-optional-review.json` (`c8ec62e4…`, package 2.1.0.10, 26 September 2012), the 450 selected manifests | 450 | 11,470 | 1,318 (23,273) |
| `v1` | `AdditionalPluginSet` (6 August 2011), pinned by a file-set hash | 436 | 11,420 | 1,300 (23,238) |
| `extra` | the historical PluginsExtra ledger (`6886a0fa…`) | 228 | 6,216 | 646 (6,610) |
| `exav-releases` | the bundled plugins of 92 ExAV release packages, 0.2 to 2.1.1.12 with the beta and ALPHA builds ([historical suites](#historical-suites)) | 5 | 16 | 0 |
| `plugin-sets` | 23 plugin set packages, 2005 to 2012 | 3 | 6 | 0 |
| `melodyset-2010` | `MelodySet20100427.zip`, without Hatsumelo rev.2 | 2 | 258 | 0 |
| `freetrain-se` | every revision of the FreeTrain SE repository (378) | 17 | 59 | 1 (16) |

The index holds 1,198 plugins, 12,393 distinct explicit IDs and 1,443 distinct parents.

- `Find(id)` returns every declaring plugin, then every generating plugin, in suite order:
  bundled, V2, V1, PluginsExtra, then the historical suites.
- `Name(id)` gives the first match's title and directory. A lookup failure reads
  `unknown plugin {id}`, or `不明なプラグイン {id}` in Japanese.
- Each suite has an EN/JA name for the report.

The V1 set has no Git history and is not committed, so it is read only from an explicit
`--v1-root`. Its 436 manifests, 6 local includes and `readme.txt` are pinned by a SHA-256
over their paths and hashes. Without the root, the check carries the V1 rows over from the
committed index and says so. The other three suites are regenerated from committed files on
every check. A bundled catalog change that alters plugin metadata or IDs therefore fails the
check until the index is regenerated. Art-only changes do not. That generator is now archived
in `attic/tools/bundled-catalog-audits/`, because it read the former checked-in bundled catalog.

### Historical suites

Added 21 December 2026 by `scripts/review-legacy-history.py` (RESOLVE-F07). Four fallback suites
name IDs that early saves reference but no P10-05 suite holds. Sources, read only:

- the 116 packages on the [OSDN freetrain-exav mirror](https://ftp.iij.ad.jp/pub/osdn.jp/freetrain-exav/),
  pinned by SHA-256 in the record and passed as `--releases-root` (`{release}/{file}`);
- the FreeTrain SE Git repository, pinned by its revision-set hash and passed as
  `--freetrain-se-root`.

Rules:

- A historical suite holds only IDs that no P10-05 suite names, explicitly or as a generated
  child. Existing report groups and "Also in" lines do not change.
- A GenericStructure parent is kept only when its own ID is new. Late FreeTrain SE revisions
  redeclare 68 bundled commercial structures as GenericStructure, which no ExAV build did.
- Only files named `plugin.xml` count, as ExAV loads them. Four V2 snapshots also carry
  `コピー ～ plugin.xml` backups of the Go-Ro structure plugins; ExAV never registers their 88 IDs.
- A plugin row takes the title and author of the newest manifest of that directory that declares
  one of the suite's IDs. FreeTrain SE rows therefore carry SE's English titles.
- Local XML includes are expanded only where reviewed: the P0-08 pair (E233, AE).
- Owner-excluded directories are never read, and the record lists their manifests. The owner
  dropped every name of the Hatsumelo rev.2 bells (`1703d.Hatsumelo_rev.2.general_rc`, 21 December
  2026): its five bells, absent from the current MelodySet, stay "unknown plugin" in a report.
- A manifest the shared parser rejects is listed in the record. Each of its IDs must be named
  elsewhere, or the build fails. Seven FreeTrain SE manifest versions are skipped this way.

Without a root, `--check` carries that source's suites over from the committed index and record.

## Samples

Distinct IDs by tier. Base-only is the shipped bundled catalog. "With V2" is a hypothetical
catalog that adds every V2 ID and GenericStructure parent from the index. It is identity only,
since the optional V2 set does not yet pass startup (P2-03).

| Sample | IDs | Base-only exact / omitted | With V2: exact / generated / omitted | Named by |
| --- | --- | --- | --- | --- |
| 2.1.1.12 | 10 | 10 / 0 | 10 / 0 / 0 | bundled 10 |
| 2.1.1.12 buildings | 18 | 11 / 7 | 11 / 7 / 0 | bundled 11, V2 7 |
| 0.4 city | 150 | 12 / 138 | 147 / 3 / 0 | bundled 11, V2 138, ExAV releases 1 |
| 0.6.2 terrain | 7 | 7 / 0 | 7 / 0 / 0 | bundled 7 |

Per reference, base-only, the 0.4 city resolves as the P10-01 omission table measured, plus the two
aliased piers (RESOLVE-F05):

- of 1,295 references, 191 are kept;
- stations: 6 of 50 slots (3 stations, two slots each);
- signals: 3 of 11;
- static land: 92 of 432; creeks: 36 of 36;
- rail-side structures: 4 of 217;
- departure bells: 49 of 49;
- trains and cars: 0 of 321;
- roads (88), poles (44) and commercial slots (46): none.

The buildings sample omits the 5 commercial structures (10 slots) and 2 construction sites, and
its 4 listener populations follow them. With V2, every reference in every sample resolves.
The 0.4 city's `{556E9EC4-5751-43DA-8F08-A1484E233811}` is in no P10-05 suite and resolves by alias (RESOLVE-F05). No
sample needs the default bell: every bell in them is bundled. The tests cover the bell tier with
crafted references.

## Findings

| ID | Finding |
| --- | --- |
| RESOLVE-F01 | `-2,0` and `-f0` are explicit manifest IDs, not generated forms |
| RESOLVE-F02 | Two ID generators: GenericStructure children (resolved) and the owner-excluded A4 BGM factory (BGM dropped) |
| RESOLVE-F03 | Prepared optional packs list GenericStructure parents only, so children resolve through the parent's recipe |
| RESOLVE-F04 | No PluginsExtra alias is reviewed: V1 ⊂ V2; the 82 PluginsExtra-only IDs have no proven V2 equal |
| RESOLVE-F05 | The 0.4 city's `{556E9EC4-…}` is in no P10-05 suite. It is the second brick pier of Ayase's もっと橋脚, bundled with ExAV 0.2–0.7.1 and FreeTrain SE; 0.8 and later ship いっちー's もっともっと橋脚 there under new IDs. Its first four sprites are pixel-identical, so all four old IDs are aliased to them. The `exav-releases` suite still names the old IDs. |
| RESOLVE-F06 | Listener population IDs resolve like their structure; in every sample each equals a contribution reference |
| RESOLVE-F07 | Historical suites from the OSDN packages and FreeTrain SE name only IDs no P10-05 suite names, so they add names and change no resolution, report group or "Also in" line |

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release --filter "FullyQualifiedName~LegacyContributionResolverTests"
```

The original generation used V1 manifests and source pins from six archive trees.
The resolution record retains those provenance details.

`LegacyContributionResolverTests` (17 cases) covers:

- the record against the shipped index (hash, counts, suites, tiers);
- the bundled suite against the shipped catalog;
- naming: bundled, V2/V1, PluginsExtra-only, generated and unknown IDs (EN/JA);
- the generated-ID form;
- the tier rules: recipe bounds, exact before generated, bells with and without the default;
- catalog recipes and collisions;
- base-only and with-V2 resolution of all four samples against the record (the 0.4 and 0.6.2
  samples are skipped when absent);
- the buildings sample in detail;
- binary/SOAP equality and determinism.

No browser spec applies (no UI change).

## Left for later steps

- **P10-06 (delivered 17 December, [cascade](web-parity-legacy-import-cascade.md)):** the omission
  cascade per family from these outcomes, the default bell in place of an unresolved bell, the
  MODEL-F01 structure footprints from the resolved contributions, and the revalidation of kept
  objects against the port's definitions.
- **P10-07 (delivered 17 December, [report](web-parity-legacy-import-report.md)):** the report, grouped by plugin from `Ids` and the index. It also says when a plugin
  belongs to an optional set that is installed but disabled.
- **P10-08:** building the catalog from the bundled catalog and the enabled packs in the server flow.
