# Default FreeTrain Online plugins

This is the default plugin set included with FreeTrain Online. Each plugin is
credited to its individual author, as recorded in its `plugin.xml` manifest.
The set draws on FreeTrain (Kohsuke Kawaguchi et al.), FreeTrainEx (C477 et
al.), and FreeTrainEx-Aver (the FreeTrainEx-Aver Project et al.). The original
community also contributed images, music, and ideas. Credit for an individual
asset should follow its specific author or contribution credit where supplied.

All contents included in this plugin set are licensed under the GNU Lesser
General Public License, version 2.1, the same license as the overall FreeTrain
Online distribution. See [the distribution license](../COPYING.txt).

Each directory contains one plugin. The bundled plugins imported from the
pinned ExAV 2.1.1.12 archive (`883cf7d81cf4`) keep one expanded, inert UTF-8
manifest as `plugin.xml`.

Each converted PNG preserves the decoded RGB pixels, including the color-key
pixel and reserved night-light colors. `freetrain-plugins prepare` compiles
whole-sheet day/night and effect PNGs into `.cache/prepared-content/`.
