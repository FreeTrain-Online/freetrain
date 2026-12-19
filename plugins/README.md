# Maintained plugins

Each directory contains one plugin. The bundled plugins imported from the
pinned ExAV 2.1.1.12 archive (`883cf7d81cf4`) keep one expanded, inert UTF-8
manifest as `plugin.xml`. Their whole-sheet PNG image masters and non-C#
resources sit alongside the manifest. The port-authored
`online.freetrain.road.cars` plugin has one manifest and its PNG master.

The inert C# copies formerly here were removed after the feature parity port.
Historical copies also exist in `attic/plugins/`. Original distribution notices
from FreeTrain ExAV live under `plugins/notices/`. Each converted PNG preserves
the decoded RGB pixels, including the color-key pixel and reserved night-light
colors. `freetrain-plugins prepare` compiles whole-sheet day/night and effect
PNGs into `.cache/prepared-content/`; the browser crops regions at draw time.
