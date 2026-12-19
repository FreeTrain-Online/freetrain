# Maintained plugins

Each directory contains one plugin. The 56 plugins imported from the pinned
ExAV archive keep one expanded, inert UTF-8 manifest as `plugin.xml`.
Their whole-sheet PNG image masters and non-C# reviewed resources sit alongside the manifest. The port-authored
`online.freetrain.road.cars` plugin has one manifest and its PNG master.

The 36 inert C# copies formerly here were removed after the feature parity port.
Historical copies also exist in `attic/plugins/`. The source index and review
under `content/bundled-v2/` retain the ExAV archive paths as stable provenance
identifiers. The content builder maps those identifiers to this directory and
checks generated catalog outputs against the maintained inputs. Original
manifest hashes remain in `content/bundled-v2/source-index.json` for audit.
The original BMP bytes are available at the pinned ExAV archive commit. Each
converted PNG preserves the decoded RGB pixels, including the color-key pixel
and reserved night-light colors. The index records both the historical BMP path
and hash and the maintained PNG path and hash. Preparation generates whole-sheet
day/night and effect PNGs; the browser crops regions at draw time.
