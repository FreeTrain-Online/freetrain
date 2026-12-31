# Save compatibility and plugin IDs

FreeTrain Online uses Save 16 and wire protocol 20. Deploy
the matching server and web build. Record the server build, world rules,
save version and required pack identities (ID, version and catalog hash)
when diagnosing a load. Use About for build and protocol information and
Game → Installed plugins for the registered content, dependencies, authors,
credits and original notices.

## Diagnose an import or restore

| Input or symptom | What to check |
| --- | --- |
| Desktop `.ftgd` or `.ftgt` | The Owner can analyse files from the original FreeTrain and FreeTrain Ex (`FreeTrain.Core` 1.0.*) and from ExAV 0.4, 0.6.x and stable 2.1.1.12, also in a zip archive, up to the [size limits](deployment.md#transfer-and-storage-limits). The import uses the bundled and enabled packs. Unavailable or incompatible objects and their dependants are omitted through the family rules, or replaced by similar ones if the Owner [asks for it](#substitutes). Terrain and track are retained, and a missing departure bell can use the bundled default. Copy the EN/JA report to keep its plugin IDs, counts, adjustments and continuation details. |
| Save 16 JSON from another catalog revision | An upload or slot load can enter the changed-content check. It resolves pack and contribution IDs, updates compatible catalog bindings, then runs a dry-run admission check. A building whose original plugin was replaced by a GenericStructure conversion binds the converted building through `StructureContributionAliases`. Missing referenced IDs or failed admission block the load. An unused absent pack can be dropped from the bindings. Browser uploads are limited to 256 MiB. At startup the server does the same for its checkpoint, without asking, when the packs are loaded in other versions and nothing is missing. |
| Unsupported format or rules | Use the matching server and a compatible backup. Save-format retention and migration are deferred to POST-SAVES. ExAV Release1.0 (`FreeTrain.Core` 1.0.1.0), `.ftgd3` and other ExAV versions are not imported. |
| Pack fails at startup | Check the selected source or prepared directories and the logged manifest and contribution. Verify the declared dependency set and catalog hashes. Check duplicates among pack IDs, plugin directories, factories and explicit/generated contribution IDs, along with missing recipes and media. Startup validates registration before publishing the session. |
| Object still present with a red X, or sound is silent | Check Missing pictures and sounds in Installed plugins. The browser lists the set, plugin, contribution, file and whether fetching, content verification or decoding failed. Reload to retry. |
| Checkpoint failed after a restart | Check the startup error and server logs. A rejected checkpoint is discarded and fresh checkpointing can continue. If the server refuses to start instead, the checkpoint was kept: see [Checkpoint kept at startup](deployment.md#checkpoint-kept-at-startup) for the reasons and what to do. Retain the named slots and independent downloads, then restore a compatible copy using the deployment procedure. |

The browser and CLI importers use the bundled world profile. Optional source
and prepared packs have a separate startup and catalog registration path.
A name in the legacy report identifies the origin of a contribution. Import
support depends on the active gameplay definitions, and full historical-suite
support remains qualified. See the [startup and packaging guide](../parity/parity-plugin-startup.md),
the [conversion and rebinding notes](../parity/parity-legacy-import-conversion.md)
and the [restore procedure](deployment.md#restore-and-rollback).

To inspect a desktop save offline or write a converted Save 16 file, run the
built server with an input and separate output paths:

```sh
dotnet src/FreeTrain.Online.Server/bin/Release/net10.0/FreeTrain.Online.Server.dll \
  --import-legacy city.ftgd --report tmp/city-import.json --save tmp/city.json
```

Omit `--save` for the JSON report alone. The command reads files of up to 512 MiB;
`--max-bytes N` changes that. The browser report is selectable
plain text and is shown after import. To convert with an optional pack, add
`--plugin-dir DIR` and `--plugin-cache DIR`. `--substitute-trains` and `--substitute-objects`
turn on [substitutes](#substitutes). Conversion details and limits are in
the [report specification](../parity/parity-legacy-import-report.md).

## FreeTrain and FreeTrain Ex saves

Both programs build `FreeTrain.Core` 1.0.* with automatic build numbers, so a save does not say
which one wrote it. They share one profile, `freetrain-1.0`. Its class layouts are in
[`legacy-profiles-freetrain.json`](../../src/FreeTrain.Online.Persistence/Legacy/legacy-profiles-freetrain.json),
which extends the reviewed ExAV table for these saves only. They were measured on saves from
3 September 2005 and 4 June 2007 and on a large FreeTrain Ex world from 2008. A layout outside
the table rejects the file with `unknownLayout`; add it there after checking the source.

What these saves do differently:

- Slope track and bridge piers do not name what they belong to. The mapper finds it from the voxels
  above and below them.
- A plugin object the importer does not know in `World.otherObjects` is omitted and reported. In an
  ExAV save it rejects the file.
- A tile can hold several stacked terraces. The game keeps the top one.
- Files written on .NET 1.1 use older forms of delegates and empty lists.
- Cached land values are Int32. ExAV saves them as Int64.
- Mountain slopes and terraces can stand off the ground level. The game has one ground level per tile, so the
  converter leaves them out, with a note in the report.
- Test builds have signals of their own. Pass-monitor signals and their monitoring points
  (`signal.passmonitor.*`) are imported with their links, which are read from the test build's
  `relationlist` or the released plugin's `relations`. A link that lost an end is left out and reported,
  and a train held at such a signal stays held. Block signals (`signal.blocksystem.*`) are imported too, but the
  blocks the player marked (`BlockAreaHolder`) are left out and reported: the game finds blocks from each
  train's route. A signal type that another plugin added becomes plain track.

Many FreeTrain Ex worlds use plugins that are now in AdditionalPluginSet. Without that pack their
objects are omitted and named in the report.

## Staged imports

A legacy file can be far larger than the world it holds: the SOAP save of a 1000 × 1000 map
exceeds 300 MiB. The server therefore imports it as a job. The file is uploaded once, streamed to
disk and converted by a separate process (`--import-job`), so the live game's memory never holds it.
The Owner confirms the report, and the server loads the converted Save 16 file.

No upload may exceed 256 MiB, but the input may be a zip archive, in which such a SOAP save takes a few MiB. The
archive must hold exactly one `.ftgd`, `.ftgt` or `.json` file, unencrypted; other and hidden files are ignored. The converter
unpacks it on disk, up to `LegacyImport:MaximumBytes`, and otherwise fails the job with `saveArchive` or
`saveTooLarge`. A map with more objects than a world may hold
fails with `worldObjectLimit`. The digest is that of the save, not of the archive. The browser looks into a zip archive first
([`save-archive.ts`](../../web/src/lib/save-archive.ts)): one with a `.json` save is unpacked there, and only that save is sent, to the
ordinary save endpoints.

**Loading a map is exclusive** ([`NetworkSession.Loading.cs`](../../src/FreeTrain.Online.Server/NetworkSession.Loading.cs)),
so the server needs room for one large world, not two. When an Owner loads a slot or a file, or starts a
conversion:

1. The game stops for everyone. Commands, queries and saves are refused with `worldLoading`, and every
   browser shows a loading screen.
2. The city is written to `checkpoint.json` and leaves the server's memory; a tiny stand-in takes its place.
   A game that is over keeps its earlier checkpoint. If the city cannot be saved, it stays in memory.
3. A successful load replaces the world and starts a new epoch. After a failure, Cancel or a refused save, the
   city continues where it stopped, in the same epoch.

An import holds the city from `/start` until its map is confirmed or deleted. While the Owner reads the report,
the city waits at most 10 minutes, or one minute after that Owner disconnects; then it continues, and the map can
still be confirmed. A server that stops meanwhile starts with the city from the checkpoint. If there is not enough
memory to read the city back, the server collects what the failed load left behind and tries once more. If it still
cannot read back the city it saved, it keeps the save as `set-aside-*.json` in the save directory and starts
a new world. The upload itself does
not stop the game, and neither does the check of a `.json` save before its confirmation.

All paths are below `/api/saves/legacy/jobs` and need the Owner role.

| Request | Effect |
| --- | --- |
| `POST` with `{fileName, sizeBytes, locale, expectedWorldEpoch}` and optional `{substituteTrains, substituteObjects}` | Creates a job and returns its ID and where to upload. It replaces an earlier job that is not being worked on. |
| `PUT /{id}/upload` | Receives exactly `sizeBytes` bytes and returns their SHA-256. A failed upload can be repeated. |
| `POST /{id}/start` with an optional `{sha256}` | Stops the game and queues the conversion. |
| `GET /{id}` | The state (`created`, `uploaded`, `queued`, `running`, `ready` or `failed`) with progress, error or result. |
| `GET /{id}/events` | The same as NDJSON `progress` lines, then one `result` or `error` line. Closing it does not stop the job. |
| `POST /{id}/confirm` with `{expectedWorldEpoch, digest}` | Loads the converted save, then deletes the job. |
| `DELETE /{id}` | Stops the upload or conversion, deletes the job, and lets the game continue. |
| `DELETE /active` | The same for whatever job stopped the game, for an Owner whose page does not know it. |

The browser keeps the job ID in `sessionStorage` ([`legacy-import.ts`](../../web/src/lib/legacy-import.ts)),
so a reloaded or reconnected tab rejoins its job. The report appears when the whole conversion is
ready. Cancelling deletes the job.

The server holds one job at a time. While one is being worked on, others are refused with
`queueFull` and its `activeJobId`. A job is deleted after 24 hours. Only a `ready` job survives a
server restart, and it can be confirmed only by the same server build with the same enabled packs
(otherwise `staleCandidate`). The code is in
[`LegacyImports`](../../src/FreeTrain.Online.Server/LegacyImports); the settings are in the
[deployment guide](deployment.md#transfer-and-storage-limits).

## Forests

The original game keeps planted trees on the terrain voxel (`MountainVoxel`), on flat ground too. A save holds each
tree's position and sprite, and the IDs of the pictures to draw, but not which forest was planted. The importer
therefore finds the forest by its pair of pictures: the trees and the ground below them. Every bundled forest has a
pair of its own. Trees without an installed forest are left out and listed in the report by plugin, or by picture ID
if no known plugin has that picture; the terrain stays.

## Substitutes

By default an import removes what it has no plugin for. Before the import, the Owner can choose to replace
missing or incompatible trains, immobile objects, or both with similar installed ones. The report lists each
original with its substitute. Without the choice, imports are unchanged.

What a missing ID was is known from two sources:

- **Its place in the save.** A plugin ID says nothing about itself, but the object holding it does: the type of a
  `Train` or `TrainCar` is a train, the `_road` of a traffic voxel is a road. So a train is recognized
  even if no known plugin set has its ID. The exception is an object whose class came from the plugin itself. The
  importer cannot read it, and it is always removed.
- **[`legacy-substitution-hints.json`](../../src/FreeTrain.Online.Persistence/Legacy/legacy-substitution-hints.json).** The
  categories, population, price, size, speed and names that the known plugin sets declare. It holds no artwork.

[`LegacySubstitution.cs`](../../src/FreeTrain.Online.Persistence/Legacy/LegacySubstitution.cs) scores the installed
definitions with the evidence that both sides have. The same ID always gets the same answer; ties are shared out by a hash of the
ID, so that a street keeps some variety. A substitute never takes a voxel the original did not have.

| Object | Substitute |
| --- | --- |
| Train | A type that permits the same number of cars. Speed and name count most, then fare and price. An unknown train becomes a bundled one of medium speed. Place, name, passengers and diagram stay. The fleet limit still applies. |
| Building | One of a common [category](../../content/core/CategoryTree.xml) or with a similar name that covers at least half of the ground and is not taller. Purpose counts most, then size, population, price and name. An unknown building needs a population, and becomes a bundled one of its size. |
| Construction site | As a building, of exactly the same size. |
| Station | Any that fits, because its platforms need one. |
| Road | By the style in the save. A road without a style needs a similar name, since plugins also made ballast and water of that class. |
| Signal, fence, parked car | Always one of the same kind. |
| Forest | Always another forest, one that permits as many trees per voxel. |
| Electric pole | One of the same kind, unless its name says it was something else, such as a tunnel portal. |
| Rail-side structure, land | Only of a common narrow category or with a similar name. |
| Stadium, creek, development plan | None. |

A substitute has its own population and price. More objects are kept, so a very large map can reach the
[object limit](#staged-imports) that it would not reach without substitutes.

After adding a plugin set to the known ones, regenerate the hints. The command needs the same local archives as
the [identity index](#verify-the-identity-index):

```sh
python3 tools/legacy-import/build-substitution-hints.py --additional-root DIR \
  --releases-root DIR --freetrain-se-root DIR
```

`--check` compares the result with the committed file instead.

## Preserve contribution identity

- Preserve the exact manifest ID and contribution type of an existing
  definition across revisions. Preserve the pack ID and plugin namespace,
  and carry forward authorship and notices. A display-name change and a
  catalog version or hash change are independent of contribution identity.
- Preserve GenericStructure colour and sprite order for existing variants.
  The legacy resolver first checks the exact ID, then checks
  `{parent}-{color}:{sprite}` against the installed parent's zero-based
  recipe bounds. Keep suffixes such as `-2,0` and `-f0` as literal IDs
  where the manifest declares them.
- The generated resolution record's `explicitAliases` field is empty in
  P10. Review proposed aliases in the source evidence before changing the
  generator and regenerating the record. If an ID
  spelling looks historical, trace it to a pinned declaration or
  generator and a saved reference. Verify the old and proposed
  definitions, including type, shape and variant indices, and capture the
  expected outcome in a focused fixture. Runtime aliasing would require
  an explicit compatibility decision and resolver coverage. The P10
  resolver uses exact IDs, generated variants, the default departure bell
  and omission. See [RESOLVE-F01 and RESOLVE-F04](../parity/parity-legacy-import-resolution.md#findings).

## Verify the identity index

The [retired generator](../parity/README.md#retired-audit-tools) used the former
bundled catalog, the committed V2 review, the PluginsExtra ledger and the V1
manifest inventory to produce the index embedded in Persistence. The index stores names, directories, authors,
suite membership, explicit IDs and GenericStructure parent recipes so the
import report can identify even unavailable plugins. An unresolved ID with
no index match appears as “unknown plugin” with its original ID.

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release --filter \
  'FullyQualifiedName~LegacyContributionResolverTests|FullyQualifiedName~LegacyImportReportTests|FullyQualifiedName~SaveRebindTests'
```

The [index inputs and generated ID rules](../parity/parity-legacy-import-resolution.md#identity-index-d2)
record the provenance for the embedded index. Four historical suites
name IDs from older ExAV and plugin set packages and FreeTrain SE.
Rebuild or verify them from those sources with
`python3 tools/legacy-import/review-legacy-history.py --check --releases-root DIR --freetrain-se-root DIR`;
without the roots, `--check` verifies the committed rows. See
[historical suites](../parity/parity-legacy-import-resolution.md#historical-suites).
