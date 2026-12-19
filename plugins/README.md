# Maintained plugins

Each directory contains one plugin. The 56 plugins imported from the pinned
ExAV archive keep one expanded, inert UTF-8 manifest as `plugin.xml`.
Their media and non-C# reviewed resources sit alongside the manifest. The port-authored
`online.freetrain.road.cars` plugin has one manifest and its PNG master.

The 36 inert C# copies formerly here were removed after the feature parity port.
Historical copies also exist in `attic/plugins/`. The source index and review
under `content/bundled-v2/` retain the ExAV archive paths as stable provenance
identifiers. The content builder maps those identifiers to this directory and
checks generated catalog outputs against the maintained inputs. Original
manifest hashes remain in `content/bundled-v2/source-index.json` for audit.
The source bytes are available at the pinned ExAV archive commit.
