# Writing FreeTrain Online plugins

## In short

- A plugin is a directory with one `plugin.xml` and the assets it references,
  such as PNGs, WAVs, or Opus recordings with JSON metadata.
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
  render recipes, derived media; cached under <cache>/<set-id>/<content-key>/
        │                                  │
        ▼                                  ▼
  server registries                  /api/content/<set>/<content-key>/…
  (gameplay, validation, saves)      → browser and any other client
```

- **One loader.** A single loader in the server reads plugin XML. The browser
  never parses plugin XML. It downloads the prepared pack for the exact content
  key that the server announces. Other clients do the same. The offline
  `check` command runs the same loader without starting a game.
- **The bundled plugins are a set too.** The game's own `plugins/` directory
  has its own `plugin-set.xml` and uses the same loader as a set passed with
  `--plugin-dir`.
- **The content key** is a hash of every source byte in the set plus the
  loader version. If either changes, the server builds a new key. The key
  keeps server and browser in step and names the cache entry. Saves refer to
  the set ID, the set version and contribution IDs. They do not refer to a
  hash of the generated catalog.

## Plugin sets

A source plugin set has a `plugin-set.xml` at its root. To load another set,
pass its directory with `--plugin-dir`. You can pass the option more than
once, with dependencies before the sets that use them.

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
- Help → Plugin list shows each set’s localized `<title>`. Credit metadata is plain text.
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
- The loader rejects `<!DOCTYPE>`, custom entity declarations and XInclude in
  every set. If several contributions share a block, such as
  `<population>` or a group of `<price>`, `<size>` and `<height>` values, write
  it out in each one.
- The root element is `<plug-in>`.
- Comments are allowed and ignored. Use them for credits and design notes.

### Plugin-level elements

| Element | Count | Meaning |
| --- | --- | --- |
| `<title>` | 1 | Plugin name, in English. Can be localized. |
| `<author>` | 1 | Author credit, in English or romanized. Can be localized. The loader allows some bundled manifests to omit it. |
| `<homepage>` | 0–1 | URL. Shown as text, never fetched. |
| `<version>` | 0–1 | Optional plugin metadata. The published set version goes in `plugin-set.xml`. |
| `<description>` | 0–1 | Plugin description. Can be localized. |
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
| `<design>` | `GenericStructure` | Design name, shown with the building name in the catalog. Can be localized. |
| `<description>` | trains and others | Longer text. Can be localized. |
| `<price>` | buildable things | Integer, in yen. |
| `<category byid="…"/>` | catalog entries | Required on the 15 types listed below. |
| `<sprite>`, `<picture ref>` | everything drawn | Image and the crop rectangles in it. |
| `<population>` | buildings | Residents or visitors. `<class name>` selects a built-in model. |

### Categories

Contributions of the types `commercial`, `varHeightBuilding`,
`HalfVoxelStructure`, `station`, `railStationary`, `railSignal`,
`blockSystemSignal`, `passMonitorSignal`, `monitoringPoint`,
`electricPole`, `specialRail`, `road`, `DummyCar`, `land` and
`specialStructure` need one or more `<category byid="…"/>` elements. They
must be direct children of the contribution. The IDs come from the game's
category tree, `content/core/CategoryTree.xml`. It is FreeTrain EX-Av's tree
plus two additions: `100303` (Gas Stations) and `8220` (Fences and Walls).
Use `00` for "none". `hide="true"` registers the category without listing the
contribution under it. An unknown ID is an error. Add a visible category to
show a `GenericStructure` in the catalog. A `roadAccessory` with no category
is listed under `81` (Road Accessories).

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
  As in FreeTrain EX-Av, only the **first** child override counts as the night image.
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
  follow FreeTrain EX-Av. Use the bundled plugins of the same type as worked examples.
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

### Train colors

A `ColoredTrainCarImpl` car needs no picture of its own. It takes a livery template, which is
a `colorMapTrainPicture` contribution, and paints it in four colors:

```xml
<contribution type="trainCar" id="{…}">
  <class name="freetrain.contributions.train.ColoredTrainCarImpl" />
  <capacity>100</capacity>
  <seatedcapacity>50</seatedcapacity>
  <colorMap picture="{243D9F53-67FB-432E-B985-3B9B696D8CE0}-1"
            base="255,0,0" line1="0,0,255" line2="0,255,0" line3="255,255,0" />
</contribution>
```

`base` is the body and `line1` to `line3` are the stripes. The game derives the darker shade of
each color. The bundled `system` plugin has seven templates, so add `<depend on="system" />` to
use them.

You can try the colors in the game first:

1. Open **Game → Settings → Options** and go to **Color-test train settings**, at the end.
2. Choose a template and the colors. The previews show the car by day and by night.
3. Choose **Copy colorMap XML** or **Export colorMap XML**, and put the `<colorMap>` element in
   your car.

To see the colors on the map, buy and place the **Test train with modifiable colors**, then choose
**Apply colors to this world**. That recolors every test train in the world for all players, and
is saved with it. Other trains keep their colors. Observers can preview and copy, but not apply.

### Contribution types

The `type` attribute selects a built-in handler. Some handlers also read a
`<class name="…"/>` child to select a built-in implementation. The loader
ignores `codebase`.

| Type | Adds | Notes |
| --- | --- | --- |
| `picture` | Image sheet | See [Pictures](#pictures). |
| `GenericStructure` | Fixed-size or variable-height building | Preferred for new buildings where applicable. See [GenericStructure buildings](#genericstructure-buildings). |
| `commercial` | Fixed-size building | `<size>`, `<height>`, 3D `<sprite>`. |
| `varHeightBuilding` | Building with stacked floors | `<pictures>` with `<top>` and `<bottom>`, `<minHeight>`/`<maxHeight>`. |
| `HalfVoxelStructure` | Half-tile building | See [Half-tile patterns](#half-tile-patterns). Built into core (`jp.co.tripod.chiname.lib.halfvoxel` is retired; no `<depend>` needed). |
| `station` | Station building | Same sprite model as `commercial`. |
| `railStationary` | Rail accessory or pier | Same sprite model as `commercial`. |
| `railSignal` | Signal | `<side>` left or right. Stops trains only when their diagram says so. |
| `blockSystemSignal` | Signal that waits for free track | `<side>` as above. Holds a train until the track to the next one is free. The type name is that of nanashi's BlockSystem. |
| `passMonitorSignal`, `monitoringPoint` | Signal that waits for a car, and the point it watches | `<side>` as above. Players link them in the game. |
| `electricPole` | Overhead-line pole | |
| `specialRail` | Bridge, tunnel or girder rail | |
| `road` | Road style | `<style corners="straight">` tells players that diagonal roads look right in this style: its four corner tiles are cut straight across, from corner to corner of the voxel, so a staircase of them joins into one straight band. Leave the cut-off half in the transparent colour. Omit it for rounded corners. A style can have both looks with `<diagonal>`: see [Diagonal road sheet](#diagonal-road-sheet). |
| `roadAccessory` | Roadside object | Defaults to the Road Accessories category. |
| `DummyCar` | Road traffic sprite | Colour variants via `colorMapped`. Built into core (`jp.co.tripod.chiname.lib` is retired; no `<depend>` needed). |
| `land` | Ground cover, fence, forest, field | `<class name>` selects the builder: `StaticLandBuilder`, `RandomLandBuilder`, `FenceBuilder`, `ForestBuilder`, `RiceFieldBuilder`, `XVinylHouseBuilder`/`YVinylHouseBuilder` or `CreekBuilder`. |
| `trainCar` | Rolling-stock car | `<class name>` is `SymTrainCarImpl`, `AsymTrainCarImpl`, `ReverseTrainCarImpl` or `ColoredTrainCarImpl`. Capacity, seats. See [Train colors](#train-colors) for the last one. |
| `train` | Train formation for sale | `<composition>`, `<price>`, `<speed>`, `<fare>`, `<amenity>`. Optional `<triprange>`: `short` (the default), `middle` or `long`. |
| `colorMapTrainPicture` | Train livery template | See [Train colors](#train-colors). |
| `trainDepartureBell` | Departure bell | WAV. |
| `bgm` | Background music | Ogg Opus with loop metadata. |
| `colorScheme` | Web UI color scheme | Optional PNG tiles. See [Color schemes](#color-schemes). |
| `specialStructure` | Terrace and similar | Built-in only for now. |
| `terrainOnlyNewGame` | Heightmap template for a new world | `<image href="…"/>`, `<size>`, `<height>` and `<waterLevel>`. |

The core-only types are `contribution` (factory), `menu`, `dockingContent`, `newGame`,
`trainController`, `accountGenre`, `spriteFactory`, `spriteLoader`,
`ColorLibrary` and `anonymous`. A third-party set that declares one fails
validation.

### GenericStructure buildings

Prefer `GenericStructure` for new fixed-size and variable-height buildings
where it fits. A single contribution can share a catalog entry, price and
population across multiple colours and facings. Older plugins often declared
those variants as separate contributions. FreeTrain Online continues the
building conversions begun in FreeTrain EX-Av. For example, the bundled
Osaka Castle groups two sprite variants under one contribution.
[Osaka Castle manifest](../plugins/org.kohsuke.freetrain.structure.osakaCastle/plugin.xml)

- Use `<height>` and one or more `<sprite>` elements for a fixed-size
  building. For a variable-height building, use `<minHeight>`,
  `<maxHeight>` and one or more `<pictures>` stacks with their floor sprites.
- Define colour variants with a direct `<spriteType>` or `<colorVariation>`
  for each colour. The loader makes one buildable variant per colour and
  sprite combination. C477's mid-rise mixed-use office building, for example,
  gets eight variants from four colours and two sprites.
  [C477 structure set manifest](../plugins/org.kohsuke.freetrain.structure.c477/plugin.xml)
- Generated IDs have the form `{parent-id}-0:0`. The two numbers are the
  zero-based colour and sprite indices, in declaration order. Preserve the
  parent ID and the order of published colours and sprites. Append new
  variants to keep existing IDs tied to the same artwork. When adding the
  first colour variants to a published uncoloured building, put
  `<colorVariation />` first to preserve the original colour at index 0.
- When converting a published `commercial` or `varHeightBuilding`, account
  for the old contribution IDs used in saves.
  [Save compatibility and plugin IDs](developer/save-content-compatibility.md)

### Half-tile patterns

A `HalfVoxelStructure` fills half a voxel. Each `<pattern>` in its `<sprite>`
gives the picture for one facing:

| Attribute | Value |
| --- | --- |
| `direction` | The way the building faces: `north`, `east`, `south` or `west`. |
| `side` | The half of the voxel the picture is for. `fore` is the half nearer the viewer, lower on the screen. `back` is the half behind it. `either` uses the same picture for both, and is the default. |
| `origin` | Top-left corner of the crop in the sheet. The crop is 24 pixels wide and 8 + 16 × `<height>` pixels tall. |

`side` is not the front of the building: that is `direction`. Any other value,
such as `front`, is an error. If the two halves need different pictures, write
one `fore` and one `back` pattern for the same `direction`.

For colour variants, put `<map from="0,0,*" to="{COLORLIB-PASTEL}" />` in the
`<sprite>`. `to` is the ID of a colour library and gives one variant per
colour. The `*` marks the channel to recolour: red, green or blue.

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
# Validate a set with the server's loader, without starting a game.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- check /path/to/my-plugin-set

# For a set that depends on bundled plugins, check the bundled set first.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- check plugins /path/to/my-plugin-set

# Validate and also write per-plugin sprite contact sheets + an offline index.html.
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- check /path/to/my-plugin-set --gallery /tmp/my-gallery

# Export offline sprite contact sheets directly (optional --season, --night, --zoom, --bg).
dotnet run --project src/FreeTrain.Online.Plugins.Cli -- gallery /path/to/my-plugin-set --output /tmp/my-gallery --season winter --night --zoom 2

# Render a standalone PNG preview with FreeTrain EX-Av night lighting, transparency, zoom, and <spriteType> XML.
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

Use the RELAX NG Compact schema for the file you are editing.
[`plugin.xml` schema](../content/schemas/plugin.rnc) ·
[`plugin-set.xml` schema](../content/schemas/plugin-set.rnc)

Use `check` to validate dependencies, media and other loader rules.

In development, `--watch-plugins` watches the bundled `plugins/` directory and
every `--plugin-dir` set. When a file changes, the server rebuilds the prepared
pack under its new content key, atomically swaps the live registry (keeping
prior snapshots alive for in-flight requests), and pushes a `content-reloaded`
event over `/api/content/events` (SSE). If an edit introduces a validation
error, the server logs the error and keeps serving the last valid pack.

`check` reports validation errors with the file and, where available, the line
and contribution ID. Common errors include:

- invalid XML, wrong encoding, a DOCTYPE or a custom entity declaration;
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
**Balance which buildings appear** keep FreeTrain EX-Av's window of 100% to 120%.
The report lists each building's pool and rank, price per tile, the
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

- Don't use real company names, logos or trademarks in user-facing text or assets.
  Recognizable parodies of real company or brand names are acceptable, however.
- The one exception to this rule is trains: Given the premise of this game,
  real railway companies and train model names are acceptable.
- If your plugin continues an idea by another contributor, credit the original author in
  `<author>` in the derived-set style, for example
  `FreeTrain Online contributors←C477@2両目`. Add a comment that says what is new.
- Change a published contribution's price, size or capacity only for good reasons,
  such as consistency/balance with contributions of similar types.
  Prefer adding a new contribution and raise the set `version`.

## Differences from FreeTrain EX-Av 2.1.1.12

This comparison uses the FreeTrain EX-Av 2.1.1.12 archive at commit
`883cf7d8` (`trunk/`). Most familiar contribution types and sprite
declarations carry over. The table covers what authors need to check when
porting a desktop plugin.

| Area | FreeTrain EX-Av 2.1.1.12 | FreeTrain Online |
| --- | --- | --- |
| Packaging | The desktop loader discovers plugins by their directory and `plugin.xml`. | Wrap plugin directories in a set with `plugin-set.xml`, a set ID and version, credits and at least one UTF-8 notice. |
| Manifest name and root | The desktop loader looks for `plugin.xml`. Bundled manifests use `<plug-in>` or `<plugin>`. | The filename is exactly lowercase `plugin.xml` and the root is `<plug-in>`. |
| Encoding | The pinned manifests declare Shift_JIS. | Convert the XML to UTF-8 and declare `encoding="utf-8"`. |
| DTD and entities | Custom entities can share blocks such as `&housePopulation3;` or include external XML fragments. | Write out shared blocks and include fragment contents directly. The loader rejects DTDs, custom entity declarations and XInclude. |
| Localization | Bundled manifests put Japanese text directly in the elements. | Write source text in English and translate it in `<localizations>`. Each translation carries the current English `source`. For romanized author credits, keep the original spelling in the Japanese translation. |
| Images | Bundled sprite sheets use BMP. | Use 8-bit RGB PNG for authored sprites. Preserve the top-left colour key and night markers when converting the artwork. |
| Code | `<class name codebase>`, `<implementation>` and factory contributions can load .NET DLLs. | Contribution types and class names select built-in handlers. Port missing behaviour in the game and remove dependencies on retired libraries. |
| Categories | `lib.generic` reads `<category>` with `byid` or `byname` inside the `<structure>` of `GenericStructure`. | Put `<category byid="…"/>` directly under the contribution. The loader requires it for 15 types and rejects unknown IDs. `hide` is optional. |
| Validation | Some declarations can fall back to defaults. A half-tile pattern with an unknown `side` is not drawn. | Unknown `side` and `triprange` values fail validation. Missing or cyclic dependencies, duplicate IDs, ambiguous paths, path escapes and stale translations fail validation. |
| Music | The desktop player plays MIDI. | MIDI references are kept as source data. For playback, point `<href metadata="…">` directly at an Ogg Opus recording with matching loop metadata. |
| Bells | WAV. | Use PCM WAV via `<sound href="…"/>`. |
| Picture overrides | Seasons inherit spring. Only the first child override can be the night image. | The same ordering and inheritance apply. |
| Roads and UI | The pinned manifests lack diagonal road sheets and web UI colour schemes. | Roads can add `<diagonal>` and `<style corners="straight">`. The `colorScheme` type defines web interface colours and optional PNG tiles. |
| Auxiliary data | The stock market's Shift_JIS XML files live in `financial.stockmarket`. | The bank and stock market are part of the game. Stock market XML lives in `content/core/stockmarket/` in UTF-8. |

## Design decisions

- **Single C# loader.** Both `FreeTrain.Online.Server` and the `freetrain-plugins`
  CLI tool (`src/FreeTrain.Online.Plugins.Cli`) share the loader in
  `src/FreeTrain.Online.Content/Loader/`. Browsers fetch the prepared pack
  and profiles at runtime from `/api/content`.
  Container images pre-warm `/app/plugin-cache` at build time so read-only
  production containers start from cache in under 100 ms.
- **Explicit XML blocks.** Without DTDs or entities, repeated blocks such as
  `<population>` are written out explicitly in each contribution.
- **Reserved types stay core-only.** Core framework types (`contribution`,
  `menu`, `dockingContent`, `newGame`, `trainController`, `accountGenre`,
  `spriteFactory`, `spriteLoader`, `ColorLibrary`, `anonymous`) are allowed
  only in the bundled core set and rejected in third-party sets.
- **Save identity without catalog hashes.** Saves bind set ID, set version,
  and contribution IDs. Content keys are used only for cache addressing and
  server/browser agreement.
- **Dev-mode hot reload.** `--watch-plugins` rebuilds changed plugin sets on
  disk and notifies connected browsers via `/api/content/events`, rolling back
  safely if an edit fails validation.
