# Core content and localization inputs

This directory holds non-plugin game content shared by the C# plugin pack
compiler (`FreeTrain.Online.Plugins.Cli`) and the web client:

- `core/CategoryTree.xml` — canonical building/structure category hierarchy.
- `core/system-geometry.json` — system sprite geometry and slice definitions.
- `core/res/*.bmp` — core system sprite sheets (tracks, cliffs, construction
  overlays, cursors, platform/yard chips).
- `core/stockmarket/` — built-in stock market configuration (`stockmarket.xml`,
  `typelist.xml`, `companies.xml`, `events.xml`).
- `localization/exav-stable-bundled/` — reviewed localization overlays for
  bundled content, stock market, and stadium strings.

Bundled plugins live in [`../plugins/`](../plugins/) with original ExAV notices
under `../plugins/notices/`. To validate or prepare the bundled pack into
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
