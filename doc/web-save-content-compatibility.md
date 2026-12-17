# Save compatibility and plugin IDs

FreeTrain Online uses Save 15 and wire protocol 19 for the P10 release. Deploy
the matching server and web build. Record the server build, world rules,
save version and required pack identities (ID, version and catalog hash)
when diagnosing a load. Use About for build and protocol information and
Game → Installed plugins for the registered content, dependencies, authors,
credits and original notices.

## Diagnose an import or restore

| Input or symptom | What to check |
| --- | --- |
| ExAV `.ftgd` or `.ftgt` | The Owner can analyse UC-format files from 0.4, 0.6.x and stable 2.1.1.12, up to 64 MiB in the browser. The import uses bundled gameplay definitions. Unavailable or incompatible objects and their dependants are omitted through the family rules. Terrain and track are retained, and a missing departure bell can use the bundled default. Copy the EN/JA report to keep its plugin IDs, counts, adjustments and continuation details. |
| Save 15 JSON from another catalog revision | An upload or slot load can enter the changed-content check. It resolves pack and contribution IDs, updates compatible catalog bindings, then runs a dry-run admission check. Missing referenced IDs or failed admission block the load. An unused absent pack can be dropped from the bindings. Browser uploads are limited to 256 MiB. |
| Unsupported format or rules | Use the matching server and a compatible backup. Save-format retention and migration are deferred to POST-SAVES. Original FreeTrain and BZ input belong to STRETCH-OG-SAVES. FreeTrain Ex and `.ftgd3` are outside the P10 importer. |
| Pack fails at startup | Check the selected source or prepared directories and the logged manifest and contribution. Verify the declared dependency set and catalog hashes. Check duplicates among pack IDs, plugin directories, factories and explicit/generated contribution IDs, along with missing recipes and media. Startup validates registration before publishing the session. |
| Object still present with a red X, or sound is silent | Check Missing pictures and sounds in Installed plugins. The browser lists the set, plugin, contribution, file and whether fetching, content verification or decoding failed. Reload to retry. |
| Checkpoint failed after a restart | Check the startup error and server logs. A rejected checkpoint is discarded and fresh checkpointing can continue. Retain the named slots and independent downloads, then restore a compatible copy using the deployment procedure. |

The browser and CLI importers use the bundled world profile. Optional source
and prepared packs have a separate startup and catalog registration path.
A name in the legacy report identifies the origin of a contribution. Import
support depends on the active gameplay definitions, and full historical-suite
support remains qualified. See the [startup and packaging guide](web-parity-plugin-startup.md),
the [conversion and rebinding notes](web-parity-legacy-import-conversion.md)
and the [restore procedure](web-deployment.md#restore-and-rollback).

To inspect an ExAV file offline or write a converted Save 15 file, run the
built server with an input and separate output paths:

```sh
dotnet src/FreeTrain.Online.Server/bin/Release/net10.0/FreeTrain.Online.Server.dll \
  --import-legacy city.ftgd --report tmp/city-import.json --save tmp/city.json
```

Omit `--save` for the JSON report alone. The browser report is selectable
plain text and is shown after import. Conversion details and limits are in
the [report specification](web-parity-legacy-import-report.md).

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
  and omission. See [RESOLVE-F01 and RESOLVE-F04](web-parity-legacy-import-resolution.md#findings).

## Regenerate the identity index

Update the pinned source metadata first. The generator reads the bundled
catalog, the committed V2 review, the PluginsExtra ledger and the V1
manifest inventory. It emits the index embedded in Persistence and the
resolution evidence record. The index stores names, directories, authors,
suite membership, explicit IDs and GenericStructure parent recipes so the
import report can identify even unavailable plugins. An unresolved ID with
no index match appears as “unknown plugin” with its original ID.

```sh
python3 scripts/review-legacy-identity.py
python3 scripts/review-legacy-identity.py --check
dotnet test tests/FreeTrain.Online.Tests -c Release --filter \
  'FullyQualifiedName~LegacyContributionResolverTests|FullyQualifiedName~LegacyImportReportTests|FullyQualifiedName~SaveRebindTests'
```

Use `--v1-root /path/to/AdditionalPluginSet` when re-reading V1 manifests
and `--source-root /path/to/freetrain-exav-archive` when checking the
generator against the six archive trees. Without those roots the generator
carries forward the corresponding committed rows and source pins. Review
both generated outputs together, including changes to suite attribution,
recipe bounds and sample outcomes. Keep source media in its own set. See
the [index inputs and generated ID rules](web-parity-legacy-import-resolution.md#identity-index-d2).
