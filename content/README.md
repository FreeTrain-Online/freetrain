# Core content and localization inputs

This directory holds non-plugin game content shared by the C# plugin pack
compiler (`FreeTrain.Online.Plugins.Cli`) and the web client:

- `core/CategoryTree.xml` — canonical building/structure category hierarchy.
- `core/system-geometry.json` — system sprite geometry and slice definitions.
- `core/res/*.png` — core system sprite sheets (tracks, cliffs, construction
  overlays, platform/yard chips). The client draws the flat ground itself.
- `core/stockmarket/` — built-in stock market configuration (`stockmarket.xml`,
  `typelist.xml`, `companies.xml`, `events.xml`).
- `localization/fto-bundled/` — reviewed localization overlays for
  bundled content, stock market, and stadium strings.
- `schemas/*.rnc` — RELAX NG Compact schemas for `plugin.xml` and
  `plugin-set.xml`, for validation in plugin authors' XML editors. They are not
  game content: the game never loads them and they are not deployed.

Bundled plugins and their attribution live in [`../plugins/`](../plugins/).
To validate or prepare the bundled pack into
`.cache/prepared-content/`:

```sh
deno task --cwd web check:content
deno task --cwd web import:content
```

Or directly via the .NET CLI:

```sh
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- check plugins
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- prepare plugins --output .cache/prepared-content
```

After a catalog change, run `deno task --cwd web generate:contracts` to refresh
the client profiles and bindings, which include the exact catalog hash.
