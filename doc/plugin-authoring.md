# Writing FreeTrain Online plugins

## In short

- A plugin is a directory with one `plugin.xml` and the PNG, WAV and Opus
  files the manifest names.
- When the game server starts, it reads your XML, checks it and builds an
  internal **prepared pack**, which it serves to browsers. The prepared pack
  is temporary. It lives in memory or in a cache, and the server rebuilds it
  when your files change. Nobody edits it, and it is not a public format.
- Plugins contain no code. Each contribution `type` selects behaviour that is
  built into the game. Existing types cover buildings, stations, rail
  accessories, trains, land covers, roads, sounds, UI color schemes and more. A new kind of
  behaviour needs a change to the game itself.
- Errors stop loading. The message names your file and the contribution.
  Nothing is skipped silently.

## How loading works

```text
plugin set (authored, version-controlled)
  plugin-set.xml
  plugins/<plugin-id>/plugin.xml, *.png, *.wav, *.opus
        │
        ▼  server startup, or the offline check command
  parse → validate → order by dependencies → compile render recipes
        → derive day/night/season images
        │
        ▼
  prepared pack (temporary): typed contribution records, localized text,
  render recipes, derived media; cached under <cache>/<content-key>/
        │                                  │
        ▼                                  ▼
  server registries                  /api/content/<set>/<content-key>/…
  (gameplay, validation, saves)      → browser and any other client
```

- **One loader.** A single loader in the server reads plugin XML. The browser
  never parses plugin XML. It downloads the prepared pack for the exact content
  key that the server announces. Other clients do the same. The offline
  `check` command runs the same loader without starting a game.
- **The bundled plugins are a set too.** The game's own `plugins/` directory is
  loaded exactly like an external set passed with `--plugin-dir`.
- **The content key** is a hash of every source byte in the set plus the
  loader version. If either changes, the server builds a new key. The key
  keeps server and browser in step and names the cache entry. Saves refer to
  the set ID, the set version and contribution IDs. They do not refer to a
  hash of the generated catalog.

## Plugin sets

A plugin set is a directory that the server operator passes with
`--plugin-dir`. You can pass the option more than once.

```text
my-plugin-set/
  plugin-set.xml
  NOTICE.txt
  plugins/
    com.example.townhouses/
      plugin.xml
      townhouses.png
    com.example.commuter/
      plugin.xml
      commuter.png
      chime.wav
```

`plugin-set.xml` names the set, its version, where its plugins are, its
credits and its notices:

```xml
<?xml version="1.0" encoding="utf-8"?>
<plugin-set schemaVersion="1" id="example-townhouses" version="1.0.0">
  <plugins root="plugins" discovery="immediate-children" />
  <credits defaultLocale="en">
    <locale lang="en">
      <title>Townhouse plugin set</title>
      <text>Buildings drawn by …</text>
    </locale>
    <locale lang="ja">
      <title>タウンハウスプラグインセット</title>
      <text>…</text>
    </locale>
  </credits>
  <notice path="NOTICE.txt" />
</plugin-set>
```

- The set ID matches `[a-z0-9][a-z0-9._-]{0,95}`.
- Raise `version` whenever you publish a change.
- Help → Installed plugins shows each set’s localized `<title>`. Credit metadata is plain text.
- Every set must name at least one notice: a licence or readme file shipped
  with it. Notices are plain text in UTF-8. Convert older Shift_JIS readmes
  first.

## Plugin directories

- **The directory name is the plugin ID.** Plugin IDs must be unique across
  every set the server loads. Use reverse-domain names such as
  `com.example.townhouses`. Older IDs like `SpeedLimit` still load.
- **Never rename a published plugin or contribution ID.** Saves and other
  plugins refer to these IDs. For the bundled plugins, a test compares the
  contribution IDs with `tests/fixtures/published-ids.txt`: add new IDs there.
- The manifest must be named exactly `plugin.xml`, in lower case, directly in
  the plugin directory. Directories without one are skipped, and manifests in
  deeper directories are not read.
- Paths in the manifest are relative to the plugin directory and use forward
  slashes. Names are matched without regard to case, but two files whose names
  differ only in case are an error. `..` and absolute paths are rejected.
- To use another plugin's image, add `<depend on="…"/>` and refer to its
  picture contribution with `<picture ref="{…}"/>`. Don't reach into its
  directory by path.

## The manifest

```xml
<?xml version="1.0" encoding="utf-8"?>
<plug-in>
  <title>Half-tile Houses</title>
  <author>C477@2-ryome</author>
  <homepage>https://www7b.biglobe.ne.jp/~nao8140/freetrain/</homepage>

  <contribution type="picture" id="{170B8A99-4A14-42EE-C477-AA5C3FB3F387}">
    <picture src="oldhouses_hv.png" />
  </contribution>

  <contribution type="HalfVoxelStructure" id="{A5AD425E-BE10-4470-C477-204D881878E5}-0">
    <group>Half-tile buildings</group>
    <subgroup>Old houses</subgroup>
    <name>Two-story gabled house A</name>
    <price>2500000</price>
    <height>1</height>
    <population>
      <class name="freetrain.contributions.population.ResidentialPopulation" />
      <base>3</base>
    </population>
    <sprite>
      <picture ref="{170B8A99-4A14-42EE-C477-AA5C3FB3F387}" />
      <pattern direction="west"  side="either" origin="0,4" />
      <pattern direction="south" side="either" origin="24,4" />
      <pattern direction="east"  side="either" origin="48,4" />
      <pattern direction="north" side="either" origin="72,4" />
    </sprite>
    <category byid="0101" />
  </contribution>

  <localizations schemaVersion="1" sourceLocale="en">
    <locale lang="ja">
      <text field="title" source="Half-tile Houses">半ボクセル住宅</text>
      <text field="author" source="C477@2-ryome">C477@2両目</text>
      <text contribution="{A5AD425E-BE10-4470-C477-204D881878E5}-0"
            field="name" source="Two-story gabled house A">切妻二階建てA</text>
    </locale>
  </localizations>
</plug-in>
```

### File rules

- UTF-8, declared as `encoding="utf-8"`.
- No `<!DOCTYPE>`, no entities and no XInclude. This applies to every set,
  optional sets included. If several contributions share a block, such as
  `<population>` or a group of `<price>`, `<size>` and `<height>` values, write
  it out in each one.
- The root element is `<plug-in>` (`<plugin>` is also accepted for ExAV
  compatibility).
- Comments are allowed and ignored. Use them for credits and design notes.

### Plugin-level elements

| Element | Count | Meaning |
| --- | --- | --- |
| `<title>` | 1 | Plugin name, in English. Can be localized. |
| `<author>` | 1 | Author credit, in English or romanized. Can be localized. |
| `<homepage>` | 0–1 | URL. Shown as text, never fetched. |
| `<depend on="id"/>` | 0–n | Plugins to load first. A missing or cyclic dependency is an error. |
| `<contribution type="…" id="…">` | 1–n | One thing the plugin adds. |
| `<localizations>` | 0–1 | Translations, described below. |

### Contribution IDs

- An ID must be unique across all loaded plugins. Use a GUID in braces. A
  suffix such as `-0` or `-1` is fine for a family of variants.
- Contributions are registered in dependency order, then in document order.
  That order decides tie-breaks such as default selections, so don't reorder
  contributions without a reason.

### Common contribution children

| Element | Used by | Meaning |
| --- | --- | --- |
| `<name>` | almost all | Player-visible name. Can be localized. |
| `<group>`, `<subgroup>` | buildings, accessories, land | Grouping text shown in pickers. Can be localized. |
| `<design>` | `GenericStructure` | Variant name, shown after the building name in the catalog. Can be localized. |
| `<description>` | trains and others | Longer text. Can be localized. |
| `<price>` | buildable things | Integer, in yen. |
| `<category byid="…"/>` | the 12 catalog types below | Building catalog placement. At least one is required. |
| `<sprite>`, `<picture ref>` | everything drawn | Image and the crop rectangles in it. |
| `<population>` | buildings | Residents or visitors. `<class name>` selects a built-in model. |

### Categories

Contributions of the types `commercial`, `varHeightBuilding`,
`HalfVoxelStructure`, `station`, `railStationary`, `railSignal`,
`blockSystemSignal`, `passMonitorSignal`, `monitoringPoint`,
`electricPole`, `specialRail`, `road`, `DummyCar`, `land` and
`specialStructure` need one or more `<category byid="…"/>` elements. They
must be direct children of the contribution. The IDs come from the game's
category tree, `content/core/CategoryTree.xml`. It is ExAV's tree plus two
additions: `100303` (Gas Stations) and `8220` (Fences and Walls). Use `00`
for "none".
`hide="true"` registers the category without listing the contribution under
it. An unknown ID is an error. The catalog never guesses a category from
`<group>` or `<name>`.

### Localization

Write the manifest in English. Add other languages in one `<localizations>`
block at the end:

- `schemaVersion="1"` and `sourceLocale="en"` are required.
- One `<locale lang="…">` per language, with a BCP 47 tag such as `ja` or
  `pt-BR`. `en` is not allowed here, because English is the source.
- `<text field="…" source="…">translation</text>`, where:
  - `field` is `title`, `author` or `description` at plugin level. With
    `contribution="{id}"` it can also be `name`, `group`, `subgroup`,
    `design`, `description`, `author`, `company` or `type`.
  - `source` repeats the current English text. If you change the English text
    and forget the translation, loading fails. That catches stale translations.
- A missing translation falls back to English.
- Every player-visible string belongs in the manifest. Don't put translations
  in game code.

[Localization](localization.md) covers the game's own text and adding a whole language.

### Pictures

A `picture` contribution names an image sheet:

```xml
<contribution type="picture" id="{…}">
  <picture src="houses.png">
    <override when="night" src="houses_night.png" />
    <override when="winter" src="houses_snow.png" />
  </picture>
</contribution>
```

- `when` is `night`, `spring`, `summer`, `autumn` (or `fall`) or `winter`.
- Seasons without an override use spring.
- Night uses the automatic conversion, unless an override says `when="night"`.
  As in ExAV, only the **first** child override counts as the night image.
  Put it first.
- A seasonal override without `src` can carry its own nested night override.

### Image files

- PNG, 8-bit RGB (colour type 2), with no alpha channel. BMP is not accepted.
- **Transparency:** the colour of the sheet's top-left pixel is transparent
  everywhere in that sheet. By convention it is `#FF00FF`.
- **Automatic night:** each channel is divided by 4, except three marker
  colours that turn into lights:

  | Day colour | Night colour |
  | --- | --- |
  | `(8,0,0)` | `(255,8,8)` red light |
  | `(0,8,0)` | `(252,243,148)` warm white |
  | `(0,0,8)` | `(255,227,99)` amber |

- Transparency is applied after the night conversion. A colour whose quarter
  equals the key's quarter turns transparent at night. For `#FF00FF` that
  means any colour in `(252–255, 0–3, 252–255)`. Keep such colours out of
  your art.
- Sprites are crops of the sheet at draw time. Rectangle and anchor rules
  follow ExAV. Use the bundled plugins of the same type as worked examples.
- `colorMapped` sprite types swap exact colours (`<map from="r,g,b"
  to="r,g,b"/>`). This is how the car plugin makes paint variants from one
  sheet.

### Sound files

- `trainDepartureBell`: `<sound href="bell.wav"/>`, a PCM WAV file.
- `bgm` uses `<href metadata="recordings.json">tune.opus</href>`. Both paths
  are relative to the plugin directory. The JSON file must declare
  `"sampleRate": 48000` and a `tracks` entry with the contribution's `id`,
  the exact `recording` path, `periodFrames`, `marginFrames`, `bytes` and
  `sha256`. Both sides of the loop have the same margin. See
  [the bundled music plugin](../plugins/org.kohsuke.freetrain.music/plugin.xml)
  for an example. Legacy MIDI entries are retained as source assets. To
  enable playback, point the entry at its Opus recording and rebuild the
  prepared pack.

### Color schemes

A `colorScheme` contribution adds a choice to the web client's **UI color
scheme** menu. It changes the interface only, never the map or its sprites:

```xml
<contribution type="colorScheme" id="{…}">
  <name>Dusk</name>
  <menuBar color="215,206,198" />
  <windowBackground color="222,213,205" />
  <primaryButton color="102,59,40" />
  <alternativeButton color="243,237,232" />
  <inactiveButton color="209,199,190" />
  <titleBar color="70,40,28" />
</contribution>
```

| Element | Colors |
| --- | --- |
| `<menuBar>` | Command bar and tool strip |
| `<windowBackground>` | Panels, dialogs and menus |
| `<primaryButton>` | Enabled main action |
| `<alternativeButton>` | Other enabled buttons |
| `<inactiveButton>` | Disabled buttons |
| `<titleBar>` | Window title bars. Optional; defaults to `<primaryButton>`. |

- Colors are decimal `r,g,b`, as in the other contribution types. Every element
  except `<titleBar>` is required, and an unknown element is an error.
- Any element can repeat a bitmap instead: `<menuBar src="dots.png" />`. An
  element takes `color` or `src`, never both. The path is relative to the plugin
  directory, and the image must be an 8-bit RGB PNG that tiles without a seam. It
  is drawn as is, at one image pixel per CSS pixel: UI tiles have no transparent
  color and no night version. The tile's average color shows until it loads.
- On a tiled `<menuBar>`, bare text such as the current funds gets the average or
  plain color of `<windowBackground>` behind it. Other elements put text straight
  on the tile, so use only low-contrast patterns there.
- Text colors are fixed. Text is white on `<primaryButton>` and `<titleBar>`,
  `#182522` on the other surfaces and `#404c46` on `<inactiveButton>`. Pick
  colors that keep a contrast ratio of at least 4.5:1 with them; the loader does
  not check this.
- The menu lists the bundled schemes first, then those of each optional set. The
  first bundled scheme is the default. A player's choice is stored in the browser
  by contribution ID, and falls back to the default if the scheme is not
  installed.
- See [the bundled schemes](../plugins/online.freetrain.ui.schemes/plugin.xml)
  for a full example with translations and two tiled menu bars.

### Contribution types

The `type` attribute selects a built-in handler. Some handlers also read a
`<class name="…"/>` child. That name only **selects** built-in behaviour: no
code is loaded and `codebase` is ignored.

| Type | Adds | Notes |
| --- | --- | --- |
| `picture` | Image sheet | See [Pictures](#pictures). |
| `commercial` | Fixed-size building | `<size>`, `<height>`, 3D `<sprite>`. |
| `varHeightBuilding` | Building with stacked floors | `<pictures>` with `<top>` and `<bottom>`, `<minHeight>`/`<maxHeight>`. |
| `HalfVoxelStructure` | Half-tile building | Built into core (`jp.co.tripod.chiname.lib.halfvoxel` is retired; no `<depend>` needed). |
| `station` | Station building | Same sprite model as `commercial`. |
| `railStationary` | Rail accessory or pier | Same sprite model as `commercial`. |
| `railSignal` | Signal | `<side>` left or right. Stops trains only when their diagram says so. |
| `blockSystemSignal` | Signal that waits for free track | `<side>` as above. Holds a train until the track to the next one is free. The type name is that of nanashi's BlockSystem. |
| `passMonitorSignal`, `monitoringPoint` | Signal that waits for a car, and the point it watches | `<side>` as above. Players link them in the game. |
| `electricPole` | Overhead-line pole | |
| `specialRail` | Bridge, tunnel or girder rail | |
| `road` | Road style | `<style corners="straight">` tells players that diagonal roads look right in this style: its four corner tiles are cut straight across, from corner to corner of the voxel, so a staircase of them joins into one straight band. Leave the cut-off half in the transparent colour. Omit it for rounded corners. A style can have both looks with `<diagonal>`: see [Diagonal road sheet](#diagonal-road-sheet). |
| `DummyCar` | Road traffic sprite | Colour variants via `colorMapped`. Built into core (`jp.co.tripod.chiname.lib` is retired; no `<depend>` needed). |
| `land` | Ground cover, fence, forest, field | `<class name>` selects the builder: `StaticLandBuilder`, `RandomLandBuilder`, `FenceBuilder`, `ForestBuilder`, `RiceFieldBuilder`, `XVinylHouseBuilder`/`YVinylHouseBuilder` or `CreekBuilder`. |
| `trainCar` | Rolling-stock car | `<class name>` is `SymTrainCarImpl`, `AsymTrainCarImpl` or `ReverseTrainCarImpl`. Capacity, seats. |
| `train` | Train formation for sale | `<composition>`, `<price>`, `<speed>`, `<fare>`, `<amenity>`. |
| `colorMapTrainPicture` | Train livery template | |
| `trainDepartureBell` | Departure bell | WAV. |
| `bgm` | Background music | Ogg Opus with loop metadata. |
| `colorScheme` | Web UI color scheme | Optional PNG tiles. See [Color schemes](#color-schemes). |
| `specialStructure` | Terrace and similar | Built-in only for now. |

These types belong to the core plugins. A third-party set that declares one
fails validation, unless the declaration matches a built-in binding exactly:
`contribution` (factory), `menu`, `dockingContent`, `newGame`,
`trainController`, `accountGenre`, `spriteFactory`, `spriteLoader`,
`ColorLibrary` and `anonymous`.

ExAV families that have no handler yet fail validation with a clear message.
These include `GenericStructure` and road accessories. See
[the full-suite boundary](parity/parity-plugin-startup.md#full-suite-conversion-boundary).

### Diagonal road sheet

A `road` contribution of class `StandardRoadContribution` can add a second
sheet, so that single bends keep their own look while diagonal roads are straight
and join the streets they meet neatly:

```xml
<picture src="road.png" size="32,16" offset="0" />
<diagonal><picture src="road-diagonal.png" size="32,16" offset="0" /></diagonal>
```

The game chooses the tile from the neighbouring roads of the same style. The
sheet has 4 columns and 7 rows, and the style is then tagged as diagonal
without `corners="straight"`. "Beyond" means the next voxel on that side.

| Rows | Tiles | Columns, left to right |
| --- | --- | --- |
| 1 | Corner in the middle of a diagonal, cut straight across | N+E, E+S, N+W, S+W |
| 2 | Corner where the diagonal goes on at the N or S side and a street joins at the other | the same |
| 3 | Corner where the diagonal goes on at the E or W side and a street joins at the other | the same |
| 4–5 | Street N–S whose N or S end, or both, meets such a corner | variants 1–4, then 5–8 |
| 6–7 | Street E–W whose W or E end, or both, meets such a corner | variants 1–4, then 5–8 |

A street variant is `a + 3·b`. `a` is for the N or W end and `b` for the S or E
end: 0 is an ordinary end, 1 means the corner beyond it turns to N or W, and 2
means it turns to S or E.

With `<diagonal junctions="shaped">` the sheet has 13 more rows, for styles whose
kerbs would stick out into the road where a diagonal leaves a dead end, a
junction or a crossing. Without it, those keep their ordinary tiles. A variant
is the set of sides where a diagonal leaves: add N = 1, E = 2, S = 4 and W = 8.
Junction and crossing tiles are in ascending order, and the last tile of each such
block stays empty.

| Rows | Tiles | Variants, left to right and down |
| --- | --- | --- |
| 8 | Dead ends open to N, E, S, W | 1, 2, 4, 8, one each |
| 9–10 | Junction N+E+S | 1–7 |
| 11–12 | Junction N+E+W | 1, 2, 3, 8, 9, 10, 11 |
| 13–14 | Junction N+S+W | 1, 4, 5, 8, 9, 12, 13 |
| 15–16 | Junction E+S+W | 2, 4, 6, 8, 10, 12, 14 |
| 17–20 | Crossing | 1–15 |

`plugins/online.freetrain.road.diagonal` is an example with soft curves,
`plugins/online.freetrain.road.diagonal-onelane` one with angular corners and
shaped junctions.

## Checking your plugin

```sh
# Validate a set without starting a game; runs the exact same C# loader as the server.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- check /path/to/my-plugin-set

# Validate and also write per-plugin sprite contact sheets + an offline index.html.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- check /path/to/my-plugin-set --gallery /tmp/my-gallery

# Export offline sprite contact sheets directly (optional --season, --night, --zoom, --bg).
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- gallery /path/to/my-plugin-set --output /tmp/my-gallery --season winter --night --zoom 2

# Render a standalone PNG preview with ExAV night lighting, transparency, zoom, and <spriteType> XML.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- preview sheet.png --output preview.png --night --season winter --zoom 2 --bg season --sprite-type '<spriteType name="colorMapped"><map from="255,0,0" to="0,128,255" /></spriteType>'

# Derive <spriteType name="colorMapped"> mappings by diffing a base sheet and a recolored variant.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- color-diff base.png variant.png

# List city buildings in automatic development order, with their population
# (--kind development|population|all, --format markdown|csv|json|html, --locale ja).
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- report plugins /path/to/my-plugin-set --format csv --output report.csv

# Pre-build a prepared pack into a cache directory (for deployment or offline tests).
# Several sets prepare in the given order; a later set may depend on an earlier one.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- prepare /path/to/my-plugin-set --output .cache/prepared-content

# Run a local server with the set enabled (add --watch-plugins for live reload on edits).
dotnet run --project src/FreeTrain.Online.Server -- --plugin-dir /path/to/my-plugin-set --watch-plugins
```

Formal RELAX NG Compact schemas for editor validation live in
[`content/schemas/plugin.rnc`](../content/schemas/plugin.rnc) (`plugin.xml`) and
[`content/schemas/plugin-set.rnc`](../content/schemas/plugin-set.rnc) (`plugin-set.xml`), kept in sync with
the loader by `tests/FreeTrain.Online.Tests/PluginSchemaSyncTests.cs`.

In development, `--watch-plugins` watches the bundled `plugins/` directory and
every `--plugin-dir` set. When a file changes, the server rebuilds the prepared
pack under its new content key, atomically swaps the live registry (keeping
prior snapshots alive for in-flight requests), and pushes a `content-reloaded`
event over `/api/content/events` (SSE). If an edit introduces a validation
error, the server logs the error and keeps serving the last valid pack.

`check` reports every error with the file, the line and the contribution ID.
Errors include:

- invalid XML, wrong encoding, a DOCTYPE or an entity;
- a duplicate plugin or contribution ID, or one that clashes with another
  loaded set;
- a missing or cyclic dependency;
- an unknown type, a reserved type, or an unknown `<class name>` selector;
- a missing, ambiguous or escaping file path, or an image that is not RGB PNG;
- a missing or unknown category;
- a stale, duplicate or empty translation;
- a missing notice, a notice that is not UTF-8, or bad credits in
  `plugin-set.xml`.

A crop rectangle that reaches outside its sheet produces a warning and the
affected frame is skipped. The [Shinjuku Mitsui art and manifest](parity/parity-variable-city.md#rendering-and-source-crop-accommodation)
show how to add transparent padding while keeping the visible pixels aligned
with their world cells.

Use `gallery` (or `check --gallery <out-dir>`) to write every sprite of a set
to per-plugin contact sheets plus a static `index.html`, so you can review the
art offline without placing it in a world. For ad-hoc checks before writing a
manifest, use `preview` / `color-diff` on the command line or open the
**Local sprite previewer & color diff** panel at `/content-gallery.html` in a
running dev server.

Use `report` to see where your buildings land in city growth. Automatic
development keeps two pools, fixed buildings with land builders and
variable-height buildings, each sorted by price per tile (price ÷ footprint;
for variable-height buildings, price per floor ÷ footprint). A site is
offered the candidates whose price per tile fits the price window of its land
value (land price = land value × 10,000 yen per tile). In a new city that window
runs from the land price ÷ 2.5 to the land price × 2.5, every design in it has the
same chance however many colours and rotations it has, and a building is replaced
once it costs less per tile than a third of the land price. Worlds without
**Balance which buildings appear** keep ExAV's window of 100% to 120%. The report lists each building's pool and rank, price per tile, the
land values where it can appear in a new city, and why it is excluded if it is
(`computerCannotBuild`, half-tile or special structures). A second table
lists every population with its parts and residents, multiplied by the floor
count for variable-height buildings. Pass the bundled `plugins` directory
before your set to rank your buildings among the bundled ones; a set on its
own is ranked by itself. The gallery's `index.html` shows the same columns
under each plugin's contact sheet, ranked within the set. Names follow
`--locale` (English by default). CSV writes the development order with every
column unless `--kind population` is given. Warnings go to stderr, so stdout
stays a clean document. `report` replaces the legacy
[`report/` XSL scripts](https://github.com/rdmark/FreeTrainSE/tree/master/FreeTrain/report) of FreeTrain SE.

## Content guidelines

- Don't use real company names, logos or trademarks in names, art or credits.
  Invent names.
- If your plugin continues an ExAV-era idea, credit the original author in
  `<author>` in the derived-set style, for example
  `FreeTrain Online contributors←C477@2両目`. Add a comment that says what is
  new.
- Changing a published contribution's price, size or capacity changes worlds
  that already use it. Saves with the old price still load. Pending city plans and
  the income of standing buildings follow the new price at once; the market value
  of a building follows at its next revaluation (two to four weeks). Prefer adding a new contribution and raise the set
  `version`.

## Differences from the ExAV plugin format

Compared with the pinned ExAV 2.1.1.12 manifests (archive commit
`883cf7d8`, `trunk/plugins/`), the element structure of the bundled manifests
has only **two additions**: direct `<category>` elements and the
`<localizations>` block. A structural comparison of all 56 imported manifests
finds no removed elements or attributes. Every other difference concerns
encoding, files or how a declaration is interpreted.

| Area | ExAV 2.1.1.12 | FreeTrain Online |
| --- | --- | --- |
| Encoding | Declared per file. The bundled manifests are Shift_JIS. | UTF-8 only (EXAV-ENC-001). |
| DTD and entities | Internal `<!DOCTYPE>` entities share blocks, such as `&housePopulation3;`. External `SYSTEM` entities pull in fragments from separate files. | Not allowed in any set, optional sets included. The loader rejects a manifest with a `<!DOCTYPE>` or `<!ENTITY>` declaration. Shared blocks and external fragments are written out in full in each contribution. |
| Source language | Japanese text in the elements. | English text in the elements. Japanese goes in `<localizations>`, and each translation is tied to its English `source`. |
| Author names | Japanese handles. | Romanized in the English source, such as `C477@2-ryome`. The original goes in the `ja` locale. |
| Images | BMP (4, 8 or 24 bit). `src="x.bmp"`. | PNG 8-bit RGB. `src="x.png"`. Pixels, the colour key and the night markers are identical, because the conversion is lossless. |
| Code | `<class name codebase>`, `<implementation>` and factory contributions (`type="contribution"`) load .NET DLLs. C# sources sit beside the manifest. | Nothing is loaded. Type and class names only select built-in handlers. An unknown selector is an error. The C# sources were removed, and some `.resx` files stay as inert resources. |
| Categories | `<category byid\|byname [hide]>` inside the `<structure>` of `GenericStructure` contributions, read by `lib.generic`. `byid` is hexadecimal. An unknown ID falls back to the root. | A direct child of the contribution, `byid` only (plus `hide`). Required on 12 types. An unknown ID is an error. `lib.generic` is retired, and its `CategoryTree.xml` is kept as the category list. |
| Validation | Lenient. Many problems fall back to defaults. | Strict. Duplicate IDs, missing or cyclic dependencies, ambiguous case-insensitive paths, path escapes and stale translations fail loading. |
| Music | MIDI, played by the desktop player. | MIDI is kept as the source. The browser plays an Opus recording with the same base name. |
| Bells | WAV. | Unchanged. |
| Picture semantics | Seasons inherit spring. Only the first child override can be the night image. | Unchanged, including the first-child quirk. |
| Auxiliary data | The stock market's `companies.xml`, `events.xml` and `typelist.xml` are Shift_JIS inside `financial.stockmarket`. | `financial.bank` and `financial.stockmarket` are retired into core; the UTF-8 (`encoding="utf-8"`) stock market XML files live under `content/core/stockmarket/` and are loaded directly by the C# loader. |
| Original plugins | None. | Port-authored plugins such as `online.freetrain.road.cars` use the same format and credit their ExAV heritage. |

## Design decisions

- **Single C# loader, zero runtime Python.** Both `FreeTrain.Online.Server`
  and `freetrain-plugins` (`src/FreeTrain.Online.Plugins.Cli`) share the
  loader in `src/FreeTrain.Online.Content/Loader/`. Browsers fetch the
  prepared pack and profiles at runtime from `/api/content`; no prepared
  catalogs, derived PNGs, or content-derived JSON profiles are committed.
  Container images pre-warm `/app/plugin-cache` at build time so read-only
  production containers start from cache in under 100 ms.
- **Explicit XML blocks.** Without DTDs or entities, repeated blocks such as
  `<population>` are written out explicitly in each contribution.
- **Reserved types stay core-only.** Core framework types (`contribution`,
  `menu`, `dockingContent`, `newGame`, `trainController`, `accountGenre`,
  `spriteFactory`, `spriteLoader`, `ColorLibrary`, `anonymous`) are allowed
  only in the bundled core set and rejected in third-party sets.
- **Core-owned category tree and stock market data.** `content/core/CategoryTree.xml`
  ships with the game as the single bilingual category taxonomy, and
  `content/core/stockmarket/` holds the core stock market configuration and
  data tables.
- **Save identity without catalog hashes.** Saves bind set ID, set version,
  and contribution IDs. Content keys are used only for cache addressing and
  server/browser agreement.
- **Dev-mode hot reload.** `--watch-plugins` rebuilds changed plugin sets on
  disk and notifies connected browsers via `/api/content/events`, rolling back
  safely if an edit fails validation.
